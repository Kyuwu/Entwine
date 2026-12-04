using System;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> A player in sight, with what pairing needs to know of them: how far from the user they stand, and whether they target the user. </summary>
internal readonly record struct Seen(int ObjectIndex, ulong GameObjectId, string Name, uint World, string WorldName, float Distance = 0f, bool TargetsMe = false)
{
    public string Identity => PairCrypto.Identity(Name, World);
}

internal enum MailboxState
{
    /// <summary> Pairing is switched off: no connection is made. </summary>
    Off,

    BadAddress,

    /// <summary> Switched on, and no answer yet either way. </summary>
    Asking,

    Reachable,
    Unreachable,
}

/// <summary>
/// Entwine's own pairing, tied to the game: it tells the mailbox work who the user is, what their setup is and
/// which of their pairs are in sight, and puts what the pairs sent on their characters. While the switch is off
/// it does nothing at all and holds no connection.
/// </summary>
internal sealed class PairService : IDisposable
{
    /// <summary> The mailbox answers a read for at most 64 boxes; this stays well under it. </summary>
    public const int MaxLinks = 48;

    /// <summary> The pause between two rounds with the mailbox. Most rounds have nothing to do and send nothing. </summary>
    public static TimeSpan RoundEvery { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary> How often the game is asked who is in sight and what the user's setup is, in milliseconds. </summary>
    private const long TickEvery = 250;

    /// <summary> Players further away than this, in yalms, are not looked up for requests or marks. </summary>
    private const float NearEnough = 50f;

    private readonly Configuration config;
    private readonly Deformer deformer;
    private readonly string version;

    // How the game is asked. The offline preview puts its own answers here.
    internal Func<Seen?> Me = GameMe;
    internal Func<List<Seen>> Players = GamePlayers;
    internal Func<Seen?> Target = GameTarget;

    /// <summary> Makes the mailbox for an address. Only the offline preview and the tests set this. </summary>
    internal Func<Uri, IMailbox>? MailboxFactory = null;

    private sealed record Applied(string Identity, ulong GameObjectId, string Code, bool Ok);

    private IMailbox? mailbox;
    private string mailboxAddress = string.Empty;
    private PairSync? sync;
    private PairRequests? requests;
    private CancellationTokenSource? stop;
    private Task? loop;
    private volatile bool knock;
    private byte[] device = [];
    private long lastTick;
    private long lastKnock;
    private bool? lastAnswer;
    private int lastHolds = -1;
    private long lastSentAt;
    private string lastIdentity = string.Empty;

    private readonly Dictionary<string, Seen> here = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Applied> applied = new();
    private readonly List<int> stale = new();

    // The players near the user, nearest first, as requests and marks are looked up for them.
    private readonly Dictionary<string, Seen> near = new(StringComparer.Ordinal);
    private readonly List<NearbyPlayer> nearList = new();

    private CancellationTokenSource? sessionStop;
    private bool sessionFailureLogged;

    // The attempt whose keys have crossed and which waits a moment before the pair is made, and since when.
    private PairingSession? settling;
    private long settlingSince;

    public PairService(Configuration config, Deformer deformer, string version)
    {
        this.config = config;
        this.deformer = deformer;
        this.version = version;
    }

    /// <summary> The attempt to pair that is going on, or the one that just failed and is still on screen. </summary>
    public PairingSession? Session { get; private set; }

    /// <summary> Who the user paired with last in this session, and when; for a word of confirmation in the window. </summary>
    public string JustPaired { get; private set; } = string.Empty;

    public long JustPairedAt { get; private set; }

    /// <summary> The three words of the pair just made; both sides get the same ones. Checked offline, no longer shown. </summary>
    public string[] JustPairedWords { get; private set; } = [];

    /// <summary> Who is asking to pair right now, oldest first. </summary>
    public List<PairRequest> Requests => requests?.Requests ?? [];

    /// <summary> True once after a request came or went. </summary>
    public bool TakeRequestNews() => requests?.TakeNews() == true;

    /// <summary> The players nearby who let Entwine users find them, nearest first; empty unless the user can be found too. </summary>
    public List<FoundPlayer> Found => requests?.Found ?? [];

    /// <summary> A player near the user as last seen, or null. </summary>
    public Seen? NearbyOf(string identity) => near.TryGetValue(identity, out var seen) ? seen : null;

    /// <summary> The user's own character as pairing knows it, or empty while nobody is logged in. </summary>
    public string Identity { get; private set; } = string.Empty;

    public bool Running => sync != null;

    public MailboxState State
    {
        get
        {
            if (!config.PairingEnabled)
                return MailboxState.Off;
            if (!HttpMailbox.TryParseAddress(config.MailboxUrl, out _))
                return MailboxState.BadAddress;

            return Answer() switch
            {
                true => MailboxState.Reachable,
                false => MailboxState.Unreachable,
                _ => MailboxState.Asking,
            };
        }
    }

    private bool? Answer() => mailbox is HttpMailbox http ? http.Answered : sync?.Reachable;

    public bool IsHere(PairLink link) => link.IsFor(Identity) && here.ContainsKey(link.Identity);

    public PairStatus StatusOf(PairLink link) => link.IsFor(Identity) ? sync?.StatusOf(link.Identity) ?? PairStatus.Nothing : PairStatus.Nothing;

    /// <summary> What went out to the pairs in sight and came in from them lately, for a word of feedback in the windows. </summary>
    public SyncActivity Activity => sync?.Activity ?? SyncActivity.Nothing;

    /// <summary> The name the user knows a pair by. </summary>
    public string NameOf(string identity)
    {
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity == identity)
                return link.Name;
        }

        var at = identity.LastIndexOf('@');
        return at > 0 ? identity[..at] : identity;
    }

    /// <summary> Every frame on the game's main thread. Most frames it does nothing; a few times a second it looks around. </summary>
    public void Tick()
    {
        var now = Environment.TickCount64;

        // What a pair just sent goes on their character now, not at the next look around.
        var fresh = sync?.TakeNews() == true;
        if (!fresh && now - lastTick < TickEvery)
            return;

        lastTick = now;

        if (!config.PairingEnabled || !HttpMailbox.TryParseAddress(config.MailboxUrl, out var address))
        {
            if (Running)
                Stop(sayGoodbye: !config.PairingEnabled);
            return;
        }

        if (Running && !string.Equals(address.ToString(), mailboxAddress, StringComparison.Ordinal))
            Stop(sayGoodbye: false);
        if (!Running)
            Start(address);

        var me = Me();
        Identity = me?.Identity ?? string.Empty;
        if (Identity.Length > 0)
            lastIdentity = Identity;

        var links = config.Links ?? [];
        var asking = config.AcceptPairRequests || config.Findable;
        var players = me != null && (links.Count > 0 || asking) ? Players() : null;
        here.Clear();
        if (players != null && links.Count > 0)
        {
            foreach (var seen in players)
            {
                var who = seen.Identity;
                if (who == Identity || here.ContainsKey(who))
                    continue;

                foreach (var link in links)
                {
                    if (link.Identity == who && link.IsFor(Identity))
                    {
                        here[who] = seen;
                        break;
                    }
                }
            }
        }

        // With the setups of pairs switched off there is no reason to look into their boxes. A change of the
        // user's own goes to whoever is in sight first, either way.
        sync!.Update(Identity, deformer.LocalCodeForLinks(), links, device, config.AcceptFromPairs ? here.Keys : [], here.Keys);
        Reconcile();
        LookAround(asking ? players : null);

        // Pressing Pair, sending a request or accepting one is the yes. Once the keys have crossed, this side's boxes
        // stay up a moment longer so the other side can read its key too; then the pair is made. A side that left
        // at once would leave the slower one without the key, and its attempt would fail.
        if (Session is { Stage: PairingStage.Compare } settled)
        {
            // Not confirmed yet: should the user cancel meanwhile, the other side is told no, not yes.
            if (!ReferenceEquals(settling, settled))
            {
                settling = settled;
                settlingSince = now;
            }

            if (settled.TheyAgreed || now - settlingSince >= (long)PairingSession.SettleTime.TotalMilliseconds)
                Confirm();
        }

        var answer = Answer();
        if (answer != lastAnswer)
        {
            lastAnswer = answer;
            if (answer != null)
                FileLog.Write(answer.Value ? "pairing: the mailbox answers" : "pairing: the mailbox cannot be reached");
        }

        // Whether a change arrives the moment it is made depends on the mailbox: a newer one holds the question.
        var holds = (mailbox as HttpMailbox)?.HoldsFor ?? -1;
        if (answer == true && holds != lastHolds)
        {
            lastHolds = holds;
            if (holds > 0)
                FileLog.Write($"pairing: this mailbox tells of a change the moment it is made (it holds a question for up to {holds} s)");
            else if (holds == 0)
                FileLog.Write($"pairing: this mailbox cannot hold a question, so a pair's box is looked into every {PairSync.FetchEvery.TotalSeconds:0.#} s");
        }

        var activity = sync.Activity;
        if (activity.SentAt != lastSentAt)
        {
            lastSentAt = activity.SentAt;
            FileLog.Write(activity.SentAfter is >= 0 and < 60_000
                ? $"pairing: your setup is in {NameOf(activity.SentTo)}'s box, {activity.SentAfter} ms after you changed it"
                : $"pairing: your setup is in {NameOf(activity.SentTo)}'s box");
        }

        // While the mailbox is silent, knock again now and then; with no pairs nothing else would.
        if (answer != true && now - lastKnock > 60_000)
            Knock();

        var session = Session;
        if (session is { Stage: PairingStage.Failed } && !sessionFailureLogged)
        {
            sessionFailureLogged = true;
            FileLog.Write($"pairing: with {session.TheirName} it did not work: {session.Problem}");
        }
    }

    /// <summary> Tells the requests and marks who is near: the nearest players first, the user left out. </summary>
    private void LookAround(List<Seen>? players)
    {
        near.Clear();
        nearList.Clear();
        if (players != null)
        {
            // Whoever targets the user comes first, however crowded it is: that is how a request is usually sent.
            players.Sort(static (a, b) => a.TargetsMe != b.TargetsMe ? (a.TargetsMe ? -1 : 1) : a.Distance.CompareTo(b.Distance));
            foreach (var seen in players)
            {
                if (nearList.Count >= PairRequests.MaxNearby || seen.Distance > NearEnough)
                    break;

                var who = seen.Identity;
                if (who == Identity || !near.TryAdd(who, seen))
                    continue;

                nearList.Add(new NearbyPlayer(who, seen.Name, seen.WorldName));
            }
        }

        var busyWith = Session is { Stage: not PairingStage.Failed } session ? session.Theirs : string.Empty;
        requests!.Update(Identity, device, nearList, config.AcceptPairRequests, config.Findable, busyWith);
    }

    /// <summary> Puts what the pairs in sight sent on their characters, and takes away what no longer holds. </summary>
    private void Reconcile()
    {
        stale.Clear();
        stale.AddRange(applied.Keys);

        foreach (var (who, seen) in here)
        {
            var code = (sync!.ReceivedOf(who) ?? string.Empty).Trim();
            if (code.Length == 0)
                continue;

            stale.Remove(seen.ObjectIndex);
            if (applied.TryGetValue(seen.ObjectIndex, out var was) && was.GameObjectId == seen.GameObjectId && was.Code == code
                && (!was.Ok || deformer.HoldsLink(seen.ObjectIndex, code)))
                continue;

            var ok = deformer.ReceiveFromLink(seen.ObjectIndex, code, out var problem);
            applied[seen.ObjectIndex] = new Applied(who, seen.GameObjectId, code, ok);
            FileLog.Write(ok
                ? $"pairing: {seen.Name}'s setup is in use (object #{seen.ObjectIndex})"
                : $"pairing: what {seen.Name} sent could not be read: {problem}");
        }

        foreach (var index in stale)
        {
            deformer.ForgetLink(index);
            applied.Remove(index);
        }
    }

    private void Start(Uri address)
    {
        device = Device();
        mailboxAddress = address.ToString();
        mailbox = MailboxFactory?.Invoke(address) ?? new HttpMailbox(address, version);
        sync = new PairSync(mailbox);
        requests = new PairRequests(mailbox);
        stop = new CancellationTokenSource();
        lastAnswer = null;
        lastHolds = -1;
        lastSentAt = 0;
        lastKnock = Environment.TickCount64;
        knock = true;
        var (work, asks, box, token) = (sync, requests, mailbox, stop.Token);
        loop = Task.Run(() => LoopAsync(work, asks, box, token));
        FileLog.Write($"pairing: switched on, mailbox {address.Host}, {Windows.Words.Count((config.Links ?? []).Count, "pair")}");
    }

    /// <summary> Ends everything. With a goodbye, each pair's box is emptied first so they stop using the user's setup. </summary>
    private void Stop(bool sayGoodbye)
    {
        EndSession();
        var (oldSync, oldRequests, oldMailbox, oldStop, oldLoop) = (sync, requests, mailbox, stop, loop);
        sync = null;
        requests = null;
        mailbox = null;
        stop = null;
        loop = null;
        mailboxAddress = string.Empty;
        Identity = string.Empty;
        here.Clear();
        near.Clear();
        nearList.Clear();
        applied.Clear();
        deformer.ForgetAllLinks();
        oldStop?.Cancel();

        if (sayGoodbye && oldSync != null)
            oldSync.Update(lastIdentity, string.Empty, [], device, []);

        // Being found ends with pairing: the mark is taken back, and noes still owed are said.
        oldRequests?.Update(lastIdentity, device, [], acceptRequests: false, letFind: false, busyWith: string.Empty);

        FileLog.Write(sayGoodbye ? "pairing: switched off" : "pairing: stopped");

        // The rest happens off the game's thread: wait for the round in flight, say the last words, let go.
        _ = Task.Run(async () =>
        {
            try
            {
                if (oldLoop != null)
                    await oldLoop.ConfigureAwait(false);

                using var brief = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                for (var tries = 0; sayGoodbye && oldSync is { GoodbyesWaiting: > 0 } && tries < 2; tries++)
                    await oldSync.PublishAsync(brief.Token).ConfigureAwait(false);

                if (oldRequests != null)
                    await oldRequests.FinishAsync(brief.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Nothing to be done about it now; the boxes run out by themselves.
            }
            finally
            {
                (oldMailbox as IDisposable)?.Dispose();
                oldStop?.Dispose();
            }
        });
    }

    /// <summary>
    /// Three rounds side by side. Asking about the pairs' boxes is held by the mailbox until something changes, and
    /// neither the user's own changes nor the look for requests must wait behind that.
    /// </summary>
    private Task LoopAsync(PairSync work, PairRequests asks, IMailbox box, CancellationToken cancel)
        => Task.WhenAll(
            RoundsAsync(async token =>
            {
                if (knock && box is HttpMailbox http)
                {
                    knock = false;
                    await http.HelloAsync(token).ConfigureAwait(false);
                }

                await work.PublishAsync(token).ConfigureAwait(false);
            }, cancel),
            RoundsAsync(work.FetchAsync, cancel),
            RoundsAsync(asks.StepAsync, cancel));

    private async Task RoundsAsync(Func<CancellationToken, Task> round, CancellationToken cancel)
    {
        var complained = false;
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                try
                {
                    await round(cancel).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    // One bad round must not end pairing for the session; say it once.
                    if (!complained)
                    {
                        complained = true;
                        FileLog.Write($"pairing: a round with the mailbox went wrong: {e.GetType().Name}: {e.Message}");
                    }
                }

                await Task.Delay(RoundEvery, cancel).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Switched off, or the plugin is going away.
        }
    }

    /// <summary> Asks the mailbox whether it is there. The answer shows up in <see cref="State"/>. </summary>
    public void Knock()
    {
        lastKnock = Environment.TickCount64;
        knock = true;
    }

    private byte[] Device()
    {
        try
        {
            var saved = Convert.FromBase64String(config.DeviceSecret ?? string.Empty);
            if (saved.Length == 32)
                return saved;
        }
        catch (FormatException)
        {
            // Made anew below.
        }

        var made = RandomNumberGenerator.GetBytes(32);
        config.DeviceSecret = Convert.ToBase64String(made);
        config.Save();
        return made;
    }

    // ---- pairing with somebody ----

    /// <summary> Who a press on "Pair" would pair with right now, and if nobody, why not. </summary>
    public Seen? Candidate(out string why)
    {
        why = string.Empty;
        if (!Running)
        {
            why = "Switch pairing on first.";
            return null;
        }

        var me = Me();
        if (me == null)
        {
            why = "Log in with a character first.";
            return null;
        }

        var target = Target();
        if (target == null)
        {
            why = "Target the player you want to pair with.";
            return null;
        }

        if (target.Value.Identity == me.Value.Identity)
        {
            why = "That is you. Target the other player.";
            return null;
        }

        // A pair is not made again while it stands: that would only swap its secret and blink both characters out of
        // the scene for a moment. One the other side has left, or whose box no longer works, may be made again.
        if (IsPaired(target.Value.Identity) && !PairBroken(target.Value.Identity))
        {
            why = $"You and {target.Value.Name} are paired already.";
            return null;
        }

        return HasRoom(me.Value.Identity, target.Value.Identity, out why) ? target : null;
    }

    /// <summary> The targeted player when the user is paired with them already and the pair stands: then there is no Pair to press. </summary>
    public Seen? PairedTarget()
    {
        if (!Running || Me() is not { } me || Target() is not { } target || target.Identity == me.Identity)
            return null;

        return IsPaired(target.Identity) && !PairBroken(target.Identity) ? target : null;
    }

    /// <summary> Whether a pair with this player fits: pairing again with somebody always does. </summary>
    private bool HasRoom(string mine, string theirs, out string why)
    {
        why = string.Empty;
        var count = 0;
        foreach (var link in config.Links ?? [])
        {
            count++;
            if (link.Identity == theirs && link.Mine == mine)
                return true;
        }

        if (count < MaxLinks)
            return true;

        why = $"You have {MaxLinks} pairs, which is as many as fit. Remove one first.";
        return false;
    }

    /// <summary> True when the user already has a pair with this player, for the character logged in. </summary>
    public bool IsPaired(string identity)
    {
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity == identity && link.IsFor(Identity))
                return true;
        }

        return false;
    }

    /// <summary>
    /// True when a pair with this player has come apart: the other side left it (its last word was an empty setup), or
    /// the pair's box is held elsewhere or no longer opens.
    /// </summary>
    private bool PairBroken(string identity)
    {
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity != identity || !link.IsFor(Identity))
                continue;

            var status = StatusOf(link);
            if (status.Received is { Length: 0 } || status.Problem.Length > 0)
                return true;
        }

        return false;
    }

    /// <summary> Whether the user can ask this player to pair right now, and if not, why not. </summary>
    public bool CanAsk(Seen them, out string why)
    {
        why = string.Empty;
        var me = Me();
        if (!Running || me == null)
        {
            why = !Running ? "Switch pairing on first." : "Log in with a character first.";
            return false;
        }

        if (them.Identity == me.Value.Identity)
        {
            why = "That is you.";
            return false;
        }

        if (IsPaired(them.Identity))
        {
            why = $"You and {them.Name} are paired already.";
            return false;
        }

        if (Session is { Stage: not PairingStage.Failed } session && session.Theirs == them.Identity)
        {
            why = $"Already asking {them.Name}.";
            return false;
        }

        return HasRoom(me.Value.Identity, them.Identity, out why);
    }

    /// <summary> Starts pairing with the targeted player: it reaches them as a request, or meets their own press of Pair. </summary>
    public bool StartPairing()
    {
        var them = Candidate(out _);
        return them != null && Begin(them.Value, "asked");
    }

    /// <summary> Asks a player nearby to pair: from the game's menu on them, or the list of players who can be found. </summary>
    public bool Ask(Seen them) => CanAsk(them, out _) && Begin(them, "asked");

    /// <summary> Says yes to a request: pairing starts back, and the pair is made once the keys have crossed. </summary>
    public bool Accept(string identity)
    {
        if (requests == null)
            return false;

        // Already pairing with them: the attempt under way is the answer.
        if (Session is { Stage: not PairingStage.Failed } session && session.Theirs == identity)
        {
            requests.Ignore(identity);
            return true;
        }

        if (!near.TryGetValue(identity, out var them) || !HasRoom(Identity, identity, out _))
        {
            requests.Ignore(identity);
            return false;
        }

        // Only a request still waiting can be accepted: a second click, or one after a no, changes nothing.
        return requests.Accept(identity) && Begin(them, "accepted the request of");
    }

    /// <summary> Says no to a request. The one who asked hears of it at once. </summary>
    public void Decline(string identity)
    {
        requests?.Decline(identity);
        FileLog.Write($"pairing: said no to {NameOf(identity)}");
    }

    /// <summary> Lets a request be without an answer: it is not shown again, and the one who asked just waits. </summary>
    public void Ignore(string identity) => requests?.Ignore(identity);

    private bool Begin(Seen them, string how)
    {
        var me = Me();
        if (me == null || mailbox == null || them.Identity == me.Value.Identity)
            return false;

        EndSession();
        var session = new PairingSession(mailbox, device, me.Value.Identity, them.Identity, them.Name, them.WorldName);
        var cancel = new CancellationTokenSource();
        sessionStop = cancel;
        sessionFailureLogged = false;
        Session = session;
        JustPaired = string.Empty;
        JustPairedWords = [];
        Task.Run(() => session.RunAsync(cancel.Token)).ContinueWith(_ => cancel.Dispose(), TaskScheduler.Default);
        FileLog.Write($"pairing: {how} {them.Name}");
        return true;
    }

    /// <summary> The keys have crossed: the pair is made and saved. Called by itself, since pressing Pair or accepting was the yes. </summary>
    public bool Confirm()
    {
        var session = Session;
        var secret = session?.Secret;
        if (session is not { Stage: PairingStage.Compare } || secret == null)
            return false;

        var link = new PairLink
        {
            Identity = session.Theirs,
            Name = session.TheirName,
            World = session.TheirWorld,
            Mine = session.Mine,
            Secret = Convert.ToBase64String(secret),
            Share = true,
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };

        var next = new List<PairLink>(config.Links ?? []);
        next.RemoveAll(old => old.Identity == link.Identity && old.Mine == link.Mine);
        next.Add(link);
        config.Links = next;
        config.Save();

        session.Confirm();
        EndSession();
        JustPaired = link.Name;
        JustPairedWords = session.Words;
        JustPairedAt = Environment.TickCount64;
        lastTick = 0;
        FileLog.Write($"pairing: paired with {link.Name}");
        return true;
    }

    /// <summary> The user walks away from the attempt, or closes the note about one that failed. </summary>
    public void CancelPairing()
    {
        if (Session is { Stage: not PairingStage.Failed } session)
            FileLog.Write($"pairing: with {session.TheirName} cancelled");

        EndSession();
    }

    private void EndSession()
    {
        // The other side's promise belonged to this attempt. Whatever it stays up for, it is no request.
        if (Session is { TheirPromise: { } promise } ended)
            requests?.Settled(ended.Theirs, promise);

        try
        {
            sessionStop?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It had ended by itself already.
        }

        sessionStop = null;
        Session = null;
        settling = null;
    }

    public void Remove(PairLink link)
    {
        var next = new List<PairLink>(config.Links ?? []);
        if (!next.Remove(link))
            return;

        config.Links = next;
        config.Save();
        lastTick = 0;
        FileLog.Write($"pairing: {link.Name} removed");
    }

    public void SetShare(PairLink link, bool share)
    {
        link.Share = share;
        config.Save();
        lastTick = 0;
    }

    public void Dispose()
    {
        if (Running)
            Stop(sayGoodbye: false);
        EndSession();
    }

    // ---- asking the game ----

    /// <summary> A player as pairing knows them; given the user's own character, also how far away they are and whether they target the user. </summary>
    internal static Seen See(IPlayerCharacter player, IPlayerCharacter? me = null)
        => new(player.ObjectIndex, player.GameObjectId, player.Name.TextValue, player.HomeWorld.RowId,
            player.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty,
            me != null ? Vector3.Distance(me.Position, player.Position) : 0f,
            me != null && player.TargetObjectId == me.GameObjectId);

    private static Seen? GameMe()
    {
        var me = Plugin.ObjectTable.LocalPlayer;
        return me == null || me.Name.TextValue.Length == 0 || me.HomeWorld.RowId == 0 ? null : See(me);
    }

    private static List<Seen> GamePlayers()
    {
        var players = new List<Seen>();
        var me = Plugin.ObjectTable.LocalPlayer;
        foreach (var actor in Plugin.ObjectTable)
        {
            // From GPoseFirst on sit the copies GPose makes; the characters themselves come before.
            if (actor.ObjectIndex >= Bones.ActorSlot.GPoseFirst)
                continue;

            if (actor is IPlayerCharacter player && player.Name.TextValue.Length > 0 && player.HomeWorld.RowId != 0)
                players.Add(See(player, me));
        }

        return players;
    }

    private static Seen? GameTarget()
    {
        if (Plugin.Targets.Target is IPlayerCharacter { ObjectIndex: < Bones.ActorSlot.GPoseFirst } player && player.HomeWorld.RowId != 0)
            return See(player);

        // In GPose the target is a copy; the character it was made from carries the same name.
        var copy = Plugin.ClientState.IsGPosing ? Plugin.Targets.GPoseTarget : null;
        if (copy == null)
            return null;

        var name = copy.Name.TextValue;
        foreach (var seen in GamePlayers())
        {
            if (seen.Name == name)
                return seen;
        }

        return null;
    }
}
