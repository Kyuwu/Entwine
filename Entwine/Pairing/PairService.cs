using System;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Ipc;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary>
/// A player in sight, with what pairing needs to know of them: how far from the user they stand, whether they target
/// the user, and where their character is in the game's memory (which is how a sync plugin names who it syncs).
/// </summary>
internal readonly record struct Seen(int ObjectIndex, ulong GameObjectId, string Name, uint World, string WorldName, float Distance = 0f, bool TargetsMe = false, nint Address = 0)
{
    /// <summary> Name, an @, and the number of the home world. Asked for many times per look around, so the text is made once per character and kept. </summary>
    public string Identity
    {
        get
        {
            if (Name == null)
                return PairCrypto.Identity(Name!, World);
            if (Identities.TryGetValue((Name, World), out var known))
                return known;

            // A busy place over a long evening: start over rather than grow.
            if (Identities.Count > MostIdentities)
                Identities.Clear();
            return Identities.GetOrAdd((Name, World), static key => PairCrypto.Identity(key.Name, key.World));
        }
    }

    private const int MostIdentities = 4096;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Name, uint World), string> Identities = new();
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

    /// <summary> At most this many auto-pairs, so there is always room for pairs made by asking. </summary>
    public const int MaxAutoLinks = 24;

    /// <summary> How long the user is not asked again about auto-pairing with somebody after an accepted attempt with them failed or was cancelled. </summary>
    public static TimeSpan AutoRetryAfter { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary> How often the mailbox's count of who is online is checked in with. </summary>
    public static TimeSpan OnlineEvery { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How long a count stays on screen without a new one. </summary>
    private const long OnlineShownFor = 3 * 60_000;

    private readonly Configuration config;
    private readonly Deformer deformer;
    private readonly string version;

    // How the game is asked. The offline preview puts its own answers here.
    internal Func<Seen?> Me = GameMe;
    internal Func<List<Seen>> Players = GamePlayers;
    internal Func<Seen?> Target = GameTarget;

    /// <summary> Asks one sync plugin, by the name of its IPC function, for the characters it syncs. The offline preview puts its own answers here. </summary>
    internal Func<string, IReadOnlyList<nint>?> AskSyncPlugin = GameAskSyncPlugin;

    /// <summary> Makes the mailbox for an address. Only the offline preview and the tests set this. </summary>
    internal Func<Uri, IMailbox>? MailboxFactory = null;

    /// <summary>
    /// The user's companions that are out, as their pairs are told (see Companions.CompanionShare); empty for none.
    /// Set by the plugin; asked on the game's main thread, a few times a second.
    /// </summary>
    internal Func<string>? CompanionsOut = null;

    /// <summary>
    /// The user's companions' exact looks as Glamourer has them, by look box (see Companions.CompanionShare.LookSlots),
    /// each as it goes into a box; empty for none. Set by the plugin; asked on the game's main thread.
    /// </summary>
    internal Func<IReadOnlyList<string>>? LooksOut = null;

    private sealed record Applied(string Identity, ulong GameObjectId, string Code, bool Ok);

    private IMailbox? mailbox;
    private string mailboxAddress = string.Empty;
    private PairSync? sync;

    // The companion boxes: a second box per pair and side, beside the setup box, written only to pairs in sight and
    // only once there was something to say (see PairSync.SightOnly and SkipEmpty).
    private PairSync? companionSync;

    // The look boxes: each companion's exact look as Glamourer has it, too big for the companion box, and the looks of
    // pairs' companions shown here that the companions asked for lately (see WantLook).
    private LookSync? lookSync;
    private readonly Dictionary<(string Owner, int Slot), (ulong Hash, long At)> lookWants = new();
    private string lookProblemSaid = string.Empty;
    private PairRequests? requests;
    private AutoPairs? autos;
    private SyncPlugins? syncPlugins;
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

    // Auto-pairing: the players nearby a sync plugin syncs the user with (nearest first), those the user would like
    // to be auto-paired with, whose plain requests are not shown because they come as auto-pair requests instead,
    // the auto-pair requests waiting for the user's yes, and when an accepted attempt with somebody last failed.
    private readonly List<string> autoWatch = new();
    private readonly HashSet<string> autoWant = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Seen> autoSeen = new(StringComparer.Ordinal);
    private HashSet<string> autoHidden = new(StringComparer.Ordinal);
    private HashSet<string> autoHiddenNext = new(StringComparer.Ordinal);
    private Dictionary<string, PairRequest> autoAsking = new(StringComparer.Ordinal);
    private Dictionary<string, PairRequest> autoAskingNext = new(StringComparer.Ordinal);
    private bool autoHiddenNews;
    private readonly Dictionary<string, long> autoFailedAt = new(StringComparer.Ordinal);

    // The count of who is online: the random token this session checks in with, when it is due next, and the last answer.
    private string onlineToken = string.Empty;
    private long onlineDue;
    private volatile int onlineCount = -1;
    private long onlineAt;

    public PairService(Configuration config, Deformer deformer, string version)
    {
        this.config = config;
        this.deformer = deformer;
        this.version = version;

        // The pairing pieces say in entwine.log which crypto they use, and what went wrong when something did.
        PairLog.To = FileLog.Write;

        // What the user's own hands do is noted down as the engine says it, and passed on from the next tick.
        deformer.Acted = act => outbox.Enqueue(new Outgoing(act, 0, false, string.Empty, default, default, Ended: false));
        deformer.Held = (serial, right, place, on, pull) => outbox.Enqueue(new Outgoing(null, serial, right, place, on, pull, Ended: false));
        deformer.Released = (serial, right) => outbox.Enqueue(new Outgoing(null, serial, right, string.Empty, default, default, Ended: true));
    }

    // ---- what hands are doing right now ----

    /// <summary> Something the engine said about the user's own hands: an act that began, or a hold that goes on or is over. </summary>
    private readonly record struct Outgoing(Deformer.LocalAct? Began, int Serial, bool Right, string Place, System.Numerics.Vector2 On, System.Numerics.Vector3 Pull, bool Ended);

    private readonly System.Collections.Concurrent.ConcurrentQueue<Outgoing> outbox = new();
    private PairLive? live;
    private List<Seen> lastPlayers = [];
    private readonly List<LiveIn> liveIn = new();

    // The holds pairs' hands have going, by who and which: said again to the engine every frame, which is what keeps them.
    private readonly Dictionary<(string From, int Serial), LiveIn> remoteHolds = new();
    private readonly List<(string From, int Serial)> remoteOver = new();

    /// <summary> True while the mailbox in use carries what hands are doing to pairs. An older one does not: holds and pets then show on the user's own screen only. </summary>
    public bool LiveCarried => live?.Carried == true;

    /// <summary>
    /// Every frame: passes on what the user's own hands did since the last one, and puts what the pairs' hands do on
    /// their characters; and, apart from that, keeps intimate mode in step with the partner's screen. Cheap when
    /// nothing goes on.
    /// </summary>
    private void LiveTick()
    {
        var work = live;
        if (work == null || !config.ActsEnabled)
        {
            // Nobody to tell, or nothing to tell of: what was noted is dropped, and what pairs had going is over.
            while (outbox.TryDequeue(out _))
            {
            }

            if (remoteHolds.Count > 0)
            {
                remoteHolds.Clear();
                deformer.ForgetRemoteActs();
            }
        }
        else
        {
            ActsTick(work);
        }

        // Intimate mode has its own switches: it is shared with pets and holds off, and not shared with them on.
        if (work != null)
            IntimateTick(work);

        // Sync, with or without intimate mode and pets and holds.
        if (work != null)
            SyncTick(work);

        // Line up, with or without intimate mode, whatever pets and holds are set to.
        if (work != null)
            LineUpTick(work);
    }

    /// <summary> What hands do, both ways: only while pets and holds are switched on. </summary>
    private void ActsTick(PairLive work)
    {
        while (outbox.TryDequeue(out var said))
        {
            if (said.Began is not { } act)
            {
                if (said.Ended)
                    work.LetGo(said.Serial, said.Right);
                else
                    work.HoldOn(said.Serial, said.Right, said.On, said.Pull, said.Place);
                continue;
            }

            // Only what is done to a character whose setup came from its own player goes anywhere: one set up by hand
            // here is this screen's business alone. And only a player in sight has a name to send.
            if (!act.FromOwnPlayer || Named(act.TargetIndex, act.TargetId) is not { Length: > 0 } target)
                continue;

            work.Did(new LiveOut(act.Serial, act.Right, act.Kind, target, act.Place, act.On, act.Strength, act.Way, act.Pull, act.Watched, act.Strokes));
        }

        liveIn.Clear();
        work.Take(liveIn);
        foreach (var act in liveIn)
        {
            var key = (act.From, act.Serial);
            if (act.Kind == ActKind.Hold && act.Ended)
                remoteHolds.Remove(key);
            else if (act.Kind == ActKind.Hold)
                remoteHolds[key] = act;

            // An end is passed on whoever it was on: the hand lets go.
            if (!Apply(act) && act.Kind == ActKind.Hold && !act.Ended)
                remoteHolds.Remove(key);
        }

        // A hold goes on for as long as it is said to: every frame, until its end comes in.
        remoteOver.Clear();
        foreach (var (key, hold) in remoteHolds)
        {
            if (!liveIn.Contains(hold) && !Apply(hold))
                remoteOver.Add(key);
        }

        foreach (var key in remoteOver)
            remoteHolds.Remove(key);
    }

    // ---- intimate mode, kept in step with the partner's screen ----

    // Whether anything of intimate mode was handed to the live work, which pair this screen last began to tell of it,
    // and which pair's screen last said it is on too, and when (to say so in the log once, not every second).
    private bool intimateSaid;
    private string intimateTold = string.Empty;
    private string intimateFollows = string.Empty;
    private long intimateFollowsAt;

    /// <summary>
    /// Every frame: what intimate mode is at on this screen goes into the partner's box, and what the partner's
    /// screen says is handed to the flow. Only with adult content, the mode's own switch and its sharing all on, only
    /// with a pair in sight whom the user shares with, and only once this screen's own engine has the two in intimate
    /// mode: nothing a pair says begins it. With any of that off, or a mailbox that carries no live boxes, nothing is
    /// said and nothing is taken.
    /// </summary>
    private void IntimateTick(PairLive work)
    {
        var service = deformer.Intimate;
        if (service is not { Sharing: true } || !work.Carried || !service.TryShare(out var said) || Named(said.PartnerIndex, said.PartnerId) is not { Length: > 0 } partner
            || !SharedWith(partner))
        {
            if (intimateSaid)
            {
                intimateSaid = false;
                intimateTold = intimateFollows = string.Empty;
                work.NoIntimate();
            }

            return;
        }

        intimateSaid = true;
        var on = (said.Says & IntimateWire.Says.On) != 0;
        if (work.SayIntimate(partner, said.Says, said.Flow, said.Dirty))
        {
            // The live work has the change and writes it at once; from here it is no news.
            if (said.Dirty)
                service.Told();

            if (on && intimateTold != partner)
                FileLog.Write($"pairing: intimate mode is shared with {NameOf(partner)}");
            intimateTold = on ? partner : string.Empty;
        }

        if (!on)
            intimateFollows = string.Empty;

        // Their record was written this long ago by the mailbox's clock: the flow takes it as of that moment.
        if (!work.TakeIntimate(out var heard) || !here.TryGetValue(heard.From, out var from))
            return;

        var changed = service.Hear(from.ObjectIndex, from.GameObjectId, heard.Says, heard.Flow, heard.Age, heard.TheirsWinsTies);
        var now = Environment.TickCount64;
        if ((heard.Says & IntimateWire.Says.On) == 0)
        {
            if (intimateFollows == heard.From)
                FileLog.Write($"pairing: {NameOf(heard.From)}'s screen no longer has intimate mode on");
            intimateFollows = string.Empty;
            return;
        }

        if (intimateFollows != heard.From || now - intimateFollowsAt > 5000)
            FileLog.Write($"pairing: {NameOf(heard.From)}'s screen has intimate mode on too");
        (intimateFollows, intimateFollowsAt) = (heard.From, now);
        if (changed)
        {
            var pace = IntimatePace.Labels[IntimatePace.Clamp(heard.Flow.Step)];
            FileLog.Write($"pairing: {NameOf(heard.From)} changed intimate mode {heard.Age} ms ago (pace {pace}{(heard.Flow.HasClimax ? ", climax" : string.Empty)})");
        }
    }

    // ---- Sync, with or without intimate mode ----

    /// <summary>
    /// How long a pair stays told and heard for Sync and Line up after the last reason to: a line-up that went off
    /// with nothing changed since, or a knock from their screen (see <see cref="ToolsPairs"/>). Nothing is asked of
    /// the mailbox for Sync and Line up while nothing was pressed.
    /// </summary>
    public static TimeSpan ToolsQuiet { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary> A pair is knocked for again only after this long, a little less than their screen listens after a knock. </summary>
    public static TimeSpan KnockAgain { get; set; } = TimeSpan.FromSeconds(25);

    /// <summary>
    /// A line-up that is on, with a pair whose screen has said nothing of it for this long while this one tells them
    /// every second: their plugin may have started anew and no longer reads this one's live box, so they are knocked
    /// for again (see <see cref="ToolsPairs"/>).
    /// </summary>
    public static TimeSpan LineUpUnheard { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary> How many times in a row a pair is knocked for again while their screen says nothing of the line-up: a plugin from before never answers. </summary>
    private const int KnocksUnheard = 3;

    /// <summary> A pair stays told this long after a press of Sync for them was handed over, so the box with it is written. </summary>
    private const long PressTold = ToolsWire.PressFresh + 1000;

    /// <summary>
    /// A press of Sync knocks for the pair again unless a knock went less than this ago: their plugin may have started
    /// anew since the last one and no longer read this one's live box, and a press is acted on only this long anyway.
    /// </summary>
    private const long PressKnockAgain = ToolsWire.PressFresh;

    // Pairs a press of Sync was handed over for since the last look round: each may knock again (see PressKnockAgain).
    private readonly HashSet<string> pressedAnew = new(StringComparer.Ordinal);

    // Presses of Sync waiting to go into a pair's box, by pair: the number, and when it was pressed by the clock here.
    private readonly Dictionary<string, (byte Number, long At)> pressesWaiting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> pressedFor = new(StringComparer.Ordinal), knockedAt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> knocksUnheard = new(StringComparer.Ordinal);
    private readonly List<(int Index, ulong Id, byte Number, int MsAgo)> pressesTaken = new();
    private readonly List<PressIn> pressesIn = new();
    private readonly List<string> pressesGone = new();
    private readonly List<(string Pair, bool Went)> pressesSettled = new();
    private readonly List<(int Index, ulong Id, ToolsWire.Knows? Knows)> pairsKnow = new();
    private readonly HashSet<string> toolsPairs = new(StringComparer.Ordinal), toolsWere = new(StringComparer.Ordinal);

    /// <summary>
    /// Every frame: a press of Sync on this screen goes into the pair's box, and a pair's press is handed to Sync here,
    /// whatever the mode on either screen. Only between shared pairs, on a mailbox that carries live boxes.
    /// </summary>
    private void SyncTick(PairLive work)
    {
        var tools = deformer.Tools;
        if (tools == null || !work.Carried)
        {
            pressesWaiting.Clear();
            pressedAnew.Clear();
            return;
        }

        // Pressed here: into the pair's box once that pair is told (one just pressed for is, from the next look round).
        pressesTaken.Clear();
        tools.TakePresses(pressesTaken);
        var now = Environment.TickCount64;
        foreach (var (index, id, number, msAgo) in pressesTaken)
        {
            if (Named(index, id) is { Length: > 0 } pair && SharedWith(pair))
            {
                pressesWaiting[pair] = (number, now - msAgo);
                pressedAnew.Add(pair);
            }
        }

        pressesGone.Clear();
        foreach (var (pair, (number, at)) in pressesWaiting)
        {
            if (now - at > ToolsWire.PressFresh)
            {
                FileLog.Write($"pairing: your press of Sync did not reach {NameOf(pair)}'s screen in time (nothing was written)");
                pressesGone.Add(pair);
            }
            else if (work.SayPress(pair, number, (int)(now - at)))
            {
                pressedFor[pair] = now;
                pressesGone.Add(pair);
            }
        }

        foreach (var pair in pressesGone)
            pressesWaiting.Remove(pair);

        // What became of the presses handed over: in their box, or too old before it could be written.
        pressesSettled.Clear();
        work.TakeSettledPresses(pressesSettled);
        foreach (var (pair, went) in pressesSettled)
        {
            FileLog.Write(went
                ? $"pairing: your press of Sync went into {NameOf(pair)}'s box"
                : $"pairing: your press of Sync did not reach {NameOf(pair)}'s box in time (the mailbox did not take it)");
        }

        // Pressed on a pair's screen: to Sync here, by who they are in the game.
        pressesIn.Clear();
        work.TakePresses(pressesIn);
        foreach (var press in pressesIn)
        {
            if (!here.TryGetValue(press.From, out var from))
                continue;

            if (press.Number != 0 && !(press.First && press.Age > ToolsWire.PressFresh))
                FileLog.Write($"pairing: {NameOf(press.From)} pressed Sync {press.Age} ms ago");
            tools.HearPress(from.ObjectIndex, from.GameObjectId, press.Number, press.Age, press.First);
        }
    }

    /// <summary>
    /// The shared pairs in sight that are told and heard for Sync and Line up right now: one a press of Sync waits for
    /// or was just handed over for, one with a line-up that is on or changed less than <see cref="ToolsQuiet"/> ago
    /// (Entwine switched off included, so its end reaches them), and one whose screen knocked less than that ago.
    /// While nothing is pressed this is nobody, and the mailbox is asked nothing for Sync and Line up.
    /// A pair this screen begins to say something to is knocked for once (see PairSync.Knock): their screen reads
    /// this one's live box only after that, unless it reads it for something else already. A pair whose screen goes
    /// quiet about a line-up that is on is knocked for again (see <see cref="LineUpUnheard"/>), so a plugin started
    /// anew on either side hears it again and both screens agree.
    /// </summary>
    private HashSet<string> ToolsPairs(long now)
    {
        toolsWere.Clear();
        toolsWere.UnionWith(toolsPairs);
        toolsPairs.Clear();
        if (deformer.Tools is not { } tools || Identity.Length == 0 || sync == null)
        {
            pressedAnew.Clear();
            return toolsPairs;
        }

        var quiet = (long)ToolsQuiet.TotalMilliseconds;
        foreach (var (identity, seen) in here)
        {
            if (!SharedWith(identity))
                continue;

            var listens = tools.LineUpListens(seen.ObjectIndex, seen.GameObjectId, quiet);
            var says = listens || pressesWaiting.ContainsKey(identity) || (pressedFor.TryGetValue(identity, out var pressed) && now - pressed <= PressTold);
            if (says || sync.KnockedWithin(identity, quiet))
                toolsPairs.Add(identity);

            // Once as this screen begins to say something to them; again for a new press of Sync unless they were knocked
            // for a moment ago; again when they go quiet about a line-up that is on.
            var since = knockedAt.TryGetValue(identity, out var knocked) ? now - knocked : long.MaxValue;
            var first = says && !toolsWere.Contains(identity) && since >= (long)KnockAgain.TotalMilliseconds;
            var pressAgain = pressedAnew.Contains(identity) && since >= PressKnockAgain;
            if (first || pressAgain || (listens && since >= (long)LineUpUnheard.TotalMilliseconds && LineUpUnheardBy(identity, seen, tools)))
            {
                knockedAt[identity] = now;
                sync.Knock(identity);
            }
        }

        pressedAnew.Clear();
        return toolsPairs;
    }

    /// <summary>
    /// True when the line-up with this pair is on and their screen has said nothing of it for <see cref="LineUpUnheard"/>,
    /// at most <see cref="KnocksUnheard"/> times in a row, <see cref="LineUpUnheard"/> apart: they are to be knocked for
    /// again. A word from them starts the count anew.
    /// </summary>
    private bool LineUpUnheardBy(string identity, in Seen seen, Intimate.PartnerTools tools)
    {
        if (live is not { } work || !tools.TryShareLineUp(seen.ObjectIndex, seen.GameObjectId, out var said, out _) || !said.On)
            return false;

        if (work.HeardLineUpWithin(identity, (long)LineUpUnheard.TotalMilliseconds))
        {
            knocksUnheard.Remove(identity);
            return false;
        }

        var count = knocksUnheard.GetValueOrDefault(identity);
        if (count >= KnocksUnheard)
            return false;

        knocksUnheard[identity] = count + 1;
        FileLog.Write($"pairing: {NameOf(identity)}'s screen has said nothing of the line-up for {LineUpUnheard.TotalSeconds:F0} s; knocked for them again");
        return true;
    }

    /// <summary> The words of Sync and Line up say whether the partner's screen does the same: what each shared pair in sight knows, from their newest box. </summary>
    private void TellToolsWhatPairsKnow(PairLive work)
    {
        if (deformer.Tools is not { } tools)
            return;

        pairsKnow.Clear();
        foreach (var (identity, seen) in here)
        {
            if (SharedWith(identity))
                pairsKnow.Add((seen.ObjectIndex, seen.GameObjectId, work.KnowsOf(identity)));
        }

        tools.PairsKnow(pairsKnow);
    }

    // ---- Line up, kept in step with each pair's screen ----

    private readonly List<LineUpIn> lineUpsIn = new();

    /// <summary>
    /// Every frame, for each pair in sight whom the user shares with: the line-up with them goes into their box once
    /// either of the two pressed it, and what pairs' screens said of the line-up is handed on. With or without intimate mode, before a plug is in and
    /// with adult content off. Nothing is said to a pair the user does not share with, and nothing is taken from them.
    /// </summary>
    private void LineUpTick(PairLive work)
    {
        var tools = deformer.Tools;
        if (tools == null || !work.Carried)
            return;

        foreach (var (identity, seen) in here)
        {
            if (!SharedWith(identity))
                continue;

            var shared = tools.TryShareLineUp(seen.ObjectIndex, seen.GameObjectId, out var said, out var dirty);
            if (work.SayLineUp(identity, shared ? said : null, dirty) && shared && dirty)
                tools.LineUpTold(seen.ObjectIndex, seen.GameObjectId);
        }

        lineUpsIn.Clear();
        work.TakeLineUps(lineUpsIn);
        foreach (var heard in lineUpsIn)
        {
            if (!SharedWith(heard.From) || !here.TryGetValue(heard.From, out var from)
                || !tools.HearLineUp(from.ObjectIndex, from.GameObjectId, heard.Shared, heard.TheirsWinsTies))
                continue;

            FileLog.Write($"pairing: {NameOf(heard.From)} changed the line-up {heard.Age} ms ago ({(heard.Shared.On ? "on" : "off")}, {LineUpMath.Describe(heard.Shared.Offset)}, in {(heard.Shared.InSenderFrame ? "their" : "your")} frame)");
        }
    }

    /// <summary> True for a pair of the character played whom the user shares with. </summary>
    private bool SharedWith(string identity)
    {
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity == identity && link.IsFor(Identity) && link.Share)
                return true;
        }

        return false;
    }

    /// <summary> The player at this place in the game's memory, named as pairs are; empty when none is in sight there. </summary>
    private string Named(int objectIndex, ulong gameObjectId)
    {
        foreach (var seen in lastPlayers)
        {
            if (seen.ObjectIndex == objectIndex && seen.GameObjectId == gameObjectId)
                return seen.Identity;
        }

        return string.Empty;
    }

    /// <summary>
    /// Puts one thing a pair's hand does on that pair's character: only for a pair in sight, and on the user's own
    /// character only while the user shares with that pair. False when it comes to nothing.
    /// </summary>
    private bool Apply(in LiveIn act)
    {
        if (!here.TryGetValue(act.From, out var from))
            return NotShown(act, "not in sight");

        var toMe = string.Equals(act.Target, Identity, StringComparison.Ordinal);
        Seen target = default;
        if (toMe)
        {
            // A pair the user shares nothing with cannot see where they may be touched, and does not get to touch.
            var shared = false;
            foreach (var link in config.Links ?? [])
                shared |= link.Identity == act.From && link.IsFor(Identity) && link.Share;
            if (!shared && !act.Ended)
                return NotShown(act, "you share nothing with them");
        }
        else
        {
            var found = false;
            foreach (var seen in lastPlayers)
            {
                if (seen.Identity != act.Target)
                    continue;

                (target, found) = (seen, true);
                break;
            }

            if (!found && !act.Ended)
                return NotShown(act, "the one it is done to is not in sight");
        }

        return deformer.AskFrom(from.ObjectIndex, from.GameObjectId, act.Right, toMe, target.ObjectIndex, target.GameObjectId, act.Place, act.Kind, act.Serial, act.On, act.Strength, act.Way, act.Pull, act.Ended, act.Strokes, out var why)
               || NotShown(act, why);
    }

    // When the log was last told that something a pair's hand did could not be shown, by pair and reason.
    private readonly Dictionary<(string From, string Why), long> notShownAt = new();

    /// <summary>
    /// Something a pair's hand did comes to nothing here: the log is told why, at most every half minute for the same
    /// pair and reason. Whether the place allows it, reach and the like are the engine's to say, and it says so itself.
    /// </summary>
    private bool NotShown(in LiveIn act, string why)
    {
        if (act.Ended || why.Length == 0)
            return false;

        var now = Environment.TickCount64;
        if (notShownAt.TryGetValue((act.From, why), out var said) && now - said < 30_000)
            return false;

        if (notShownAt.Count > 64)
            notShownAt.Clear();
        notShownAt[(act.From, why)] = now;
        var what = act.Kind == ActKind.Hold ? "a hold" : "a pet";
        FileLog.Write($"pairing: {what} by {NameOf(act.From)}'s hand is not shown here ({why})");
        return false;
    }

    /// <summary> Tells the live work who is in sight: who is told what the user's hands do, whose hands are heard of, and who anybody's hand may be on. </summary>
    private void LiveUpdate(List<PairLink> links, List<Seen>? players)
    {
        lastPlayers = players ?? [];
        if (live == null)
            return;

        // The boxes are for three things: what hands do (pets and holds, with their own switch), intimate mode
        // (adult content, its own switch and its sharing all on, and only while it could begin, is on, or has just
        // ended: nothing is asked of the mailbox for it otherwise), and Sync and Line up with a shared pair close by
        // or one a line-up was pressed with. With one of them off the boxes stay for the others, and the live work is
        // told which, so pets and holds switched off still means none goes out or plays.
        var acts = config.ActsEnabled;
        var hearActs = acts && config.AcceptFromPairs;
        var intimate = deformer.Intimate is { Sharing: true, Engaged: true };
        var tools = ToolsPairs(Environment.TickCount64);
        var tell = new List<PairLink>();
        var hear = new List<PairLink>();
        if (Identity.Length > 0)
        {
            foreach (var link in links)
            {
                if (!here.ContainsKey(link.Identity) || !link.IsFor(Identity))
                    continue;

                // Sync and Line up, both ways between shared pairs, only while something was pressed (ToolsPairs).
                var forTools = tools.Contains(link.Identity);
                if (!acts && !intimate && !forTools)
                    continue;

                // A pair the user shares nothing with is told nothing, and nothing of intimate mode is taken from
                // them; with pairs' setups switched off, nothing of their hands is heard.
                if (link.Share)
                    tell.Add(link);
                if (hearActs || ((intimate || forTools) && link.Share))
                    hear.Add(link);
            }
        }

        var inSight = new List<string>(lastPlayers.Count);
        foreach (var seen in lastPlayers)
            inSight.Add(seen.Identity);
        live.Update(Identity, device, tell, hear, inSight, acts, hearActs);
        TellToolsWhatPairsKnow(live);
    }

    /// <summary> Writes what the user's hands are doing whenever there is something new, and otherwise every so often for what is due. </summary>
    private static async Task LiveWritesAsync(PairLive work, CancellationToken cancel)
    {
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                var kicked = work.Kicked;
                try
                {
                    await work.WriteAsync(cancel).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    // One bad round is no reason to stop; the next one tries again.
                    LiveFailed("what your hands are doing could not be passed on", e);
                }

                await Task.WhenAny(Task.Delay(RoundEvery, cancel), kicked).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Switched off, or the plugin is going away.
        }
    }

    // These two rounds run many times a second, so whatever goes wrong in them is told to the log the first time,
    // and then at most once a minute with how often it came (see Faults).
    private static readonly Faults LiveFaults = new();

    private static void LiveFailed(string what, Exception e)
    {
        if (LiveFaults.Due(what, out var more))
            FileLog.Write($"pairing: {Faults.Words(what, more)}: {PairLog.Describe(e)}");
    }

    /// <summary> Asks about the pairs' live boxes, one question after another; the work itself decides how soon the next one may go. </summary>
    private static async Task LiveReadsAsync(PairLive work, CancellationToken cancel)
    {
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                try
                {
                    await work.ReadAsync(cancel).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    // As above.
                    LiveFailed("what pairs' hands are doing could not be read", e);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(40), cancel).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Switched off, or the plugin is going away.
        }
    }

    /// <summary> The attempt to pair that is going on, or the one that just failed and is still on screen. </summary>
    public PairingSession? Session { get; private set; }

    /// <summary> For the checks: this plugin pairs with Entwine's own keys whatever the computer can do, as under Wine. </summary>
    internal bool OwnKeys { get; set; }

    /// <summary> Who the user paired with last in this session, and when; for a word of confirmation in the window. </summary>
    public string JustPaired { get; private set; } = string.Empty;

    public long JustPairedAt { get; private set; }

    /// <summary> The three words of the pair just made; both sides get the same ones. Checked offline; the windows do not show them. </summary>
    public string[] JustPairedWords { get; private set; } = [];

    /// <summary>
    /// Who is asking to pair right now, oldest first, then the synced players auto-pairing asks the user about (marked
    /// <see cref="PairRequest.Auto"/>), on either side. A plain request of a player auto-pairing takes care of is left
    /// out: theirs comes as an auto-pair request.
    /// </summary>
    public List<PairRequest> Requests
    {
        get
        {
            var list = requests?.Requests ?? [];
            if (autoHidden.Count > 0)
                list.RemoveAll(request => autoHidden.Contains(request.Identity));
            if (autoAsking.Count > 0)
            {
                list.RemoveAll(request => autoAsking.ContainsKey(request.Identity));
                var auto = new List<PairRequest>(autoAsking.Values);
                auto.Sort(static (a, b) => a.Since.CompareTo(b.Since));
                list.AddRange(auto);
            }

            return list;
        }
    }

    /// <summary> True once after a request came or went. </summary>
    public bool TakeRequestNews()
    {
        var news = requests?.TakeNews() == true;
        news |= autoHiddenNews;
        autoHiddenNews = false;
        return news;
    }

    /// <summary> How many Entwine users have pairing on right now, as the mailbox counts them; null while it does not say. </summary>
    public int? Online
    {
        get
        {
            var count = onlineCount;
            return Running && count >= 0 && Answer() == true && Environment.TickCount64 - Interlocked.Read(ref onlineAt) < OnlineShownFor ? count : null;
        }
    }

    private SyncPlugins Sync => syncPlugins ??= new SyncPlugins(function => AskSyncPlugin(function));

    /// <summary> The sync plugins that answered when last asked, by name; empty while auto-pairing is off. </summary>
    public IReadOnlyList<string> SyncPluginsFound => Sync.Found;

    /// <summary> Asks the sync plugins which of them are there, when that is due; from the game's main thread (the Pairs page). </summary>
    public void LookForSyncPlugins() => Sync.Poll();

    /// <summary> How many players nearby a sync plugin syncs the user with, as auto-pairing last looked. </summary>
    public int AutoNearby => autoWatch.Count;

    /// <summary> Who the user was auto-paired with last in this session; checked offline. </summary>
    public string JustAutoPaired { get; private set; } = string.Empty;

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

        // What hands are doing does not wait for the next look around.
        LiveTick();

        // What a pair just sent goes on their character now, not at the next look around.
        var fresh = sync?.TakeNews() == true;
        if (!fresh && now - lastTick < TickEvery)
            return;

        lastTick = now;

        // Auto-pairing switched off: the pairs it made go, whichever way it was switched.
        if (!config.AutoPair)
            DropAutoPairs();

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
        var players = me != null && (links.Count > 0 || asking || config.AutoPair) ? Players() : null;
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

        // The user's companions go to the pairs in sight while the user lets them; the pairs' come in while the user
        // shows them. Either switch off is the same as nothing to say.
        var companions = config.ShowCompanionsToPairs && Identity.Length > 0 ? CompanionsOut?.Invoke() ?? string.Empty : string.Empty;
        companionSync!.Update(Identity, companions, links, device, config.ShowPairsCompanions ? here.Keys : [], here.Keys);
        UpdateLooks(links, now);
        GatherOwners();
        LiveUpdate(links, players);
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

        AutoTick(players, now);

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

    // ---- the pairs' companions ----

    /// <summary> The pairs in sight whose companion box says anything, as of the last look around. Read on the game's main thread. </summary>
    public IReadOnlyList<Companions.OwnerInSight> Owners { get; private set; } = [];

    /// <summary> Goes up whenever <see cref="Owners"/> changes. </summary>
    public int OwnersVersion { get; private set; }

    /// <summary> True while this pair's character is in sight, as of the last look around. </summary>
    public bool InSightNow(string identity) => here.ContainsKey(identity);

    /// <summary> True when a player in sight goes by this name, as of the last look around. </summary>
    public bool SomeoneNamed(string name)
    {
        foreach (var seen in lastPlayers)
        {
            if (string.Equals(seen.Name, name, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary> How long a look asked for by a pair's companion stays wanted without being asked for again, in milliseconds. </summary>
    private const long LookWantedFor = 5000;

    /// <summary>
    /// A pair's companion shown here asks for its exact look, which its owner's companion box names by its fingerprint:
    /// Glamourer's own text when it is here, otherwise null, and it is fetched. Asked on the game's main thread, now and
    /// then, for as long as it is wanted.
    /// </summary>
    public string? WantLook(string owner, int slot, ulong hash)
    {
        if (hash == 0 || slot < 0 || slot >= LookSync.Slots)
            return null;

        lookWants[(owner, slot)] = (hash, Environment.TickCount64);
        return lookSync?.LookOf(owner, slot, hash);
    }

    /// <summary> Whether a look asked for is here, being fetched, or never came. </summary>
    public LookWait LookState(string owner, int slot, ulong hash) => lookSync?.StateOf(owner, slot, hash) ?? LookWait.Waiting;

    /// <summary> The look boxes: the user's own companions' looks go to the pairs in sight; the looks asked for lately come in. </summary>
    private void UpdateLooks(IReadOnlyList<PairLink> links, long now)
    {
        if (lookSync == null)
            return;

        var looks = config.ShowCompanionsToPairs && Identity.Length > 0 ? LooksOut?.Invoke() ?? [] : [];
        var wanted = new List<(string, int, ulong)>();
        foreach (var (key, (hash, at)) in new List<KeyValuePair<(string Owner, int Slot), (ulong Hash, long At)>>(lookWants))
        {
            if (now - at > LookWantedFor || !config.ShowPairsCompanions || !here.ContainsKey(key.Owner))
                lookWants.Remove(key);
            else
                wanted.Add((key.Owner, key.Slot, hash));
        }

        lookSync.Update(Identity, looks, links, device, here.Keys, wanted);
        var problem = lookSync.Problem;
        if (problem.Length > 0 && problem != lookProblemSaid)
        {
            lookProblemSaid = problem;
            FileLog.Write($"companions: {problem}; pairs see the plain look");
        }
    }

    /// <summary>
    /// Who in sight has companions out, as their boxes say, with what the companions need on this screen: where their
    /// owner's character is, whether a sync plugin syncs the user with that character, and the setup they share.
    /// </summary>
    private void GatherOwners()
    {
        List<Companions.OwnerInSight>? next = null;
        var asked = false;
        foreach (var (who, seen) in here)
        {
            var said = companionSync?.ReceivedOf(who);
            if (string.IsNullOrEmpty(said))
                continue;

            // Whether a sync plugin dresses their character here: asked only while somebody has companions out.
            if (!asked)
            {
                asked = true;
                Sync.Poll();
            }

            (next ??= []).Add(new Companions.OwnerInSight(who, seen.Name, seen.ObjectIndex, seen.GameObjectId, seen.Distance, Sync.Handles(seen.Address), said, sync?.ReceivedOf(who)));
        }

        next ??= [];
        var same = next.Count == Owners.Count;
        for (var i = 0; same && i < next.Count; i++)
            same = next[i] == Owners[i];
        if (same)
            return;

        Owners = next;
        OwnersVersion++;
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
        companionSync = new PairSync(mailbox, address: PairCrypto.CompanionAddress) { SightOnly = true, SkipEmpty = true };
        lookSync = new LookSync(mailbox);
        lookWants.Clear();
        lookProblemSaid = string.Empty;
        live = new PairLive(mailbox);
        intimateSaid = false;
        intimateTold = intimateFollows = string.Empty;
        requests = new PairRequests(mailbox);
        autos = new AutoPairs(mailbox);
        onlineToken = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        onlineDue = 0;
        onlineCount = -1;
        stop = new CancellationTokenSource();
        lastAnswer = null;
        lastHolds = -1;
        lastSentAt = 0;
        lastKnock = Environment.TickCount64;
        knock = true;
        var (work, hands, asks, auto, box, token, theirs, looks) = (sync, live, requests, autos, mailbox, stop.Token, companionSync, lookSync);
        loop = Task.Run(() => LoopAsync(work, hands, asks, auto, box, theirs, looks, token));
        FileLog.Write($"pairing: switched on, mailbox {address.Host}, {Windows.Words.Count((config.Links ?? []).Count, "pair")}");
    }

    /// <summary> Ends everything. With a goodbye, each pair's box is emptied first so they stop using the user's setup. </summary>
    private void Stop(bool sayGoodbye)
    {
        EndSession();
        var (oldSync, oldRequests, oldAutos, oldMailbox, oldStop, oldLoop) = (sync, requests, autos, mailbox, stop, loop);
        var (oldToken, counted, oldCompanions) = (onlineToken, onlineCount >= 0, companionSync);
        sync = null;
        companionSync = null;
        lookSync = null;
        lookWants.Clear();
        if (Owners.Count > 0)
        {
            Owners = [];
            OwnersVersion++;
        }

        live = null;
        requests = null;
        autos = null;
        remoteHolds.Clear();
        lastPlayers = [];
        deformer.ForgetRemoteActs();
        onlineCount = -1;
        onlineToken = string.Empty;
        mailbox = null;
        stop = null;
        loop = null;
        mailboxAddress = string.Empty;
        Identity = string.Empty;
        here.Clear();
        near.Clear();
        nearList.Clear();
        applied.Clear();
        autoWatch.Clear();
        autoWant.Clear();
        autoSeen.Clear();
        autoHiddenNews |= autoHidden.Count > 0 || autoAsking.Count > 0;
        autoHidden = new HashSet<string>(StringComparer.Ordinal);
        autoAsking = new Dictionary<string, PairRequest>(StringComparer.Ordinal);
        deformer.ForgetAllLinks();
        oldStop?.Cancel();

        if (sayGoodbye && oldSync != null)
            oldSync.Update(lastIdentity, string.Empty, [], device, []);

        // The companion boxes that said something get "none" as their last word, so pairs stop showing them now.
        if (sayGoodbye && oldCompanions != null)
            oldCompanions.Update(lastIdentity, string.Empty, [], device, []);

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
                for (var tries = 0; sayGoodbye && oldCompanions is { GoodbyesWaiting: > 0 } && tries < 2; tries++)
                    await oldCompanions.PublishAsync(brief.Token).ConfigureAwait(false);

                if (oldRequests != null)
                    await oldRequests.FinishAsync(brief.Token).ConfigureAwait(false);

                // The auto-pair marks come down, and the count of who is online is told this one is gone.
                if (oldAutos != null)
                    await oldAutos.FinishAsync(brief.Token).ConfigureAwait(false);
                if (counted && oldMailbox is IOnlineCount counter)
                    await counter.OnlineAsync(oldToken, gone: true, brief.Token).ConfigureAwait(false);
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
    /// Four rounds side by side. Asking about the pairs' boxes is held by the mailbox until something changes, and
    /// neither the user's own changes nor the look for requests and auto-pairs must wait behind that. Beside them,
    /// what hands are doing right now is written and asked about on rounds of its own, so trouble there never holds
    /// up a setup.
    /// </summary>
    private Task LoopAsync(PairSync work, PairLive hands, PairRequests asks, AutoPairs auto, IMailbox box, PairSync companions, LookSync looks, CancellationToken cancel)
        => Task.WhenAll(
            RoundsAsync("passing on your companions", companions.PublishAsync, cancel),
            RoundsAsync("reading pairs' companions", companions.FetchAsync, cancel),
            RoundsAsync("passing on your companions' looks", looks.PublishAsync, cancel),
            RoundsAsync("reading pairs' companions' looks", looks.FetchAsync, cancel),
            LiveWritesAsync(hands, cancel),
            LiveReadsAsync(hands, cancel),
            RoundsAsync("passing on your setup", async token =>
            {
                if (knock && box is HttpMailbox http)
                {
                    knock = false;
                    await http.HelloAsync(token).ConfigureAwait(false);
                }

                await CountOnlineAsync(box, token).ConfigureAwait(false);
                await work.PublishAsync(token).ConfigureAwait(false);
            }, cancel),
            RoundsAsync("reading pairs' setups", work.FetchAsync, cancel),
            RoundsAsync("looking for pair requests", asks.StepAsync, cancel),
            RoundsAsync("looking for auto-pairs", auto.StepAsync, cancel));

    /// <summary>
    /// Checks in with the mailbox's count of who is online, about once a minute, when the mailbox says it counts. An
    /// older mailbox is never asked, and a check-in that goes wrong is simply no number: no word in the log.
    /// </summary>
    private async Task CountOnlineAsync(IMailbox box, CancellationToken cancel)
    {
        var now = Environment.TickCount64;
        if (box is not IOnlineCount counter || !counter.CountsOnline || now < onlineDue || onlineToken.Length == 0)
            return;

        onlineDue = now + (long)OnlineEvery.TotalMilliseconds;
        if (await counter.OnlineAsync(onlineToken, gone: false, cancel).ConfigureAwait(false) is { } count)
        {
            onlineCount = count;
            Interlocked.Exchange(ref onlineAt, Environment.TickCount64);
        }
    }

    /// <param name="what"> What the round does, for the log. </param>
    private async Task RoundsAsync(string what, Func<CancellationToken, Task> round, CancellationToken cancel)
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
                        FileLog.Write($"pairing: a round with the mailbox went wrong ({what}): {PairLog.Describe(e)}");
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
        config.SaveNow();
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

        // An auto-pair request: the click on its toast is the yes, on either side, and the only way an auto-pair is
        // started or answered. Somebody the user already holds a pair with that stands is never paired anew.
        if (TakeAutoRequest(identity))
        {
            if (!config.AutoPair || !autoSeen.TryGetValue(identity, out var synced) || !autoWant.Contains(identity) || !HasRoom(Identity, identity, out _))
                return false;

            return Begin(synced, AutoPairs.Asks(Identity, identity) ? "accepted auto-pairing with" : "accepted the auto-pair request of", auto: true, accepted: true);
        }

        if (!near.TryGetValue(identity, out var them) || !HasRoom(Identity, identity, out _))
        {
            requests.Ignore(identity);
            return false;
        }

        // Only a request still waiting can be accepted: a second click, or one after a no, changes nothing.
        return requests.Accept(identity) && Begin(them, "accepted the request of");
    }

    /// <summary> Says no to a request. The one who asked hears of it at once. An auto-pair request is not shown again until auto-pair goes off and on. </summary>
    public void Decline(string identity)
    {
        // An auto-pair request: this side's mark for them comes down, which ends their attempt within a few seconds
        // if they had started one, and is never asked about on their side otherwise.
        // No "no" is left in the meeting box: it would stay there for minutes and spoil the next ask after the switch
        // went off and on.
        if (TakeAutoRequest(identity))
        {
            KeepAway(identity);
            FileLog.Write($"pairing: said no to auto-pairing with {NameOf(identity)}");
            return;
        }

        requests?.Decline(identity);
        FileLog.Write($"pairing: said no to {NameOf(identity)}");
    }

    /// <summary>
    /// Lets a request be without an answer: it is not shown again, and the one who asked just waits. An auto-pair
    /// request left to run out is not shown again until auto-pair goes off and on.
    /// </summary>
    public void Ignore(string identity)
    {
        if (TakeAutoRequest(identity))
        {
            KeepAway(identity);
            FileLog.Write($"pairing: the auto-pair request of {NameOf(identity)} ran out");
            return;
        }

        requests?.Ignore(identity);
    }

    /// <summary>
    /// Takes an auto-pair request off the list, once answered: true when there was one. Its promise is remembered as
    /// answered, so it does not come back as a plain request either.
    /// </summary>
    private bool TakeAutoRequest(string identity)
    {
        if (!autoAsking.Remove(identity))
            return false;

        autoHiddenNews = true;
        if (autos?.PromiseOf(identity) is { } promise)
            requests?.Settled(identity, promise);
        requests?.Ignore(identity);
        return true;
    }

    /// <summary> Keeps a player away from auto-pairing until the switch goes off and on: a no, or an auto-pair removed by hand. </summary>
    private void KeepAway(string identity)
    {
        if (!config.AutoPair || (config.AutoPairSkip ?? []).Contains(identity))
            return;

        config.AutoPairSkip = new List<string>(config.AutoPairSkip ?? []) { identity };
        config.SaveNow();
        lastTick = 0;
    }

    private bool Begin(Seen them, string how, bool auto = false, bool accepted = false)
    {
        // An auto-pair is only ever started after the user's own click on its toast.
        var me = Me();
        if (me == null || mailbox == null || them.Identity == me.Value.Identity || (auto && !accepted))
            return false;

        EndSession();
        var session = new PairingSession(mailbox, device, me.Value.Identity, them.Identity, them.Name, them.WorldName) { Auto = auto, Accepted = accepted, OwnKeys = OwnKeys };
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
        if (session is not { Stage: PairingStage.Compare } || secret == null || (session.Auto && !session.Accepted))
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
            Auto = session.Auto,
        };

        var next = new List<PairLink>(config.Links ?? []);
        next.RemoveAll(old => old.Identity == link.Identity && old.Mine == link.Mine);
        next.Add(link);
        config.Links = next;
        config.SaveNow();

        session.Confirm();
        EndSession();
        lastTick = 0;
        if (session.Auto)
        {
            // Both sides said yes on a toast, so both get the word, as for any request accepted.
            autoFailedAt.Remove(link.Identity);
            JustAutoPaired = link.Name;
            FileLog.Write($"pairing: auto-paired with {link.Name}");
        }

        JustPaired = link.Name;
        JustPairedWords = session.Words;
        JustPairedAt = Environment.TickCount64;
        FileLog.Write($"pairing: paired with {link.Name}");
        return true;
    }

    /// <summary> The user walks away from the attempt, or closes the note about one that failed. </summary>
    public void CancelPairing()
    {
        if (Session is { Stage: not PairingStage.Failed } session)
            FileLog.Write($"pairing: with {session.TheirName} cancelled");

        // An auto-pair the user cancels is not asked about again for a while.
        if (Session is { Auto: true } auto)
            autoFailedAt[auto.Theirs] = Environment.TickCount64;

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

        // An auto-pair removed by hand does not come straight back: not until auto-pairing goes off and on again.
        if (link.Auto && config.AutoPair && !(config.AutoPairSkip ?? []).Contains(link.Identity))
            config.AutoPairSkip = new List<string>(config.AutoPairSkip ?? []) { link.Identity };

        config.SaveNow();
        lastTick = 0;
        FileLog.Write(link.Auto ? $"pairing: auto-pair with {link.Name} removed" : $"pairing: {link.Name} removed");
    }

    /// <summary>
    /// Switches auto-pairing on or off. Off, the pairs it made are removed at once (each told, as a last word, that it
    /// gets nothing more), and so is the list of auto-pairs removed by hand.
    /// </summary>
    public void SetAutoPair(bool on)
    {
        if (config.AutoPair == on)
            return;

        config.AutoPair = on;
        if (!on)
            DropAutoPairs();
        config.SaveNow();
        lastTick = 0;
        FileLog.Write(on ? "pairing: auto-pair switched on" : "pairing: auto-pair switched off");
    }

    /// <summary> Removes every auto-pair and forgets the ones removed by hand; does nothing when there are none. </summary>
    private void DropAutoPairs()
    {
        if (Session is { Auto: true })
            EndSession();

        autoFailedAt.Clear();
        var links = config.Links ?? [];
        var autoCount = links.Count(link => link.Auto);
        if (autoCount == 0 && (config.AutoPairSkip ?? []).Count == 0)
            return;

        config.Links = links.Where(link => !link.Auto).ToList();
        config.AutoPairSkip = [];
        config.SaveNow();
        lastTick = 0;
        if (autoCount > 0)
            FileLog.Write($"pairing: auto-pair is off, so its {Windows.Words.Count(autoCount, "pair")} went");
    }

    /// <summary>
    /// Auto-pairing, every look around: which players nearby a sync plugin syncs the user with, which of them the
    /// user would like to be auto-paired with, and whom to ask the user about. Both sides need it on: each puts up a
    /// mark for the other. When both marks are up, the side whose name comes first asks its user; only after a click
    /// on Accept does it start pairing, which reaches the other side as an auto-pair request that pairs only when
    /// that user clicks Accept too. Each side asks only about somebody its own sync plugin syncs it with, and only
    /// while its own switch is on.
    /// </summary>
    private void AutoTick(List<Seen>? players, long now)
    {
        autoWatch.Clear();
        autoWant.Clear();
        autoSeen.Clear();
        var on = config.AutoPair && Identity.Length > 0;
        if (on && players != null)
        {
            // From the game's main thread, every few seconds.
            Sync.Poll();
            var skip = config.AutoPairSkip ?? [];
            foreach (var seen in players)
            {
                if (autoWatch.Count >= AutoPairs.MaxWatched)
                    break;

                var who = seen.Identity;
                if (seen.Distance > NearEnough || who == Identity || autoSeen.ContainsKey(who) || !Sync.Handles(seen.Address) || skip.Contains(who))
                    continue;

                // A pair made by asking stays as it is.
                var link = LinkWith(who);
                if (link is { Auto: false })
                    continue;

                autoSeen[who] = seen;
                autoWatch.Add(who);
                if (WantsAutoPair(who, link))
                    autoWant.Add(who);
            }
        }

        autos?.Update(Identity, device, autoWatch, autoWant);

        // A plain request of somebody auto-pairing takes care of is not shown as one: it comes as an auto-pair request.
        autoHiddenNext.Clear();
        foreach (var who in autoWatch)
        {
            if (autoWant.Contains(who) && autos?.TheirMark(who) != false)
                autoHiddenNext.Add(who);
        }

        if (!autoHidden.SetEquals(autoHiddenNext))
        {
            (autoHidden, autoHiddenNext) = (autoHiddenNext, autoHidden);
            autoHiddenNews = true;
        }

        // An attempt of auto-pairing ends quietly: when it failed, the user is not asked about that player for a while.
        // Before the questions below, so a failed attempt never brings its question back for a moment.
        var session = Session;
        if (session is { Auto: true })
        {
            if (session.Stage == PairingStage.Failed)
            {
                autoFailedAt[session.Theirs] = now;
                FileLog.Write($"pairing: auto-pairing with {session.TheirName} did not work: {session.Problem}");
                EndSession();
            }
            else if ((session.Stage != PairingStage.Compare && !autoWant.Contains(session.Theirs))
                     || (session.Stage is PairingStage.Starting or PairingStage.WaitingForThem && autos?.TheirMark(session.Theirs) == false))
            {
                // They walked away, or switched auto-pair off before they answered: nothing to wait for.
                FileLog.Write($"pairing: auto-pairing with {session.TheirName} stopped");
                EndSession();
            }
        }

        // Whom the user is asked about: a player this side's own sync plugin syncs it with, who has the switch on too.
        // Shown as a request with Accept and Decline, also with plain requests off, on both sides: the side whose
        // name comes first is asked as soon as both marks are up, and starts pairing only once its user accepts; the
        // other side is asked once that attempt has reached it. Nothing starts or is answered without a click, since
        // anybody who knows both names could put up a mark, and ask, under one of them.
        autoAskingNext.Clear();
        var busyWith = Session is { Stage: not PairingStage.Failed } busy ? busy.Theirs : string.Empty;
        foreach (var who in autoWatch)
        {
            if (!autoWant.Contains(who) || who == busyWith || autos?.TheirMark(who) != true)
                continue;

            if (AutoPairs.Asks(Identity, who))
            {
                // An attempt the user accepted that failed, or that they cancelled, is not asked about again at once.
                if (autoFailedAt.TryGetValue(who, out var failed) && now - failed < (long)AutoRetryAfter.TotalMilliseconds)
                    continue;
            }
            else if (!autos.TheirPromise(who))
            {
                continue;
            }

            var seen = autoSeen[who];
            autoAskingNext[who] = autoAsking.TryGetValue(who, out var was) ? was
                : new PairRequest(who, seen.Name, seen.WorldName, now, Auto: true, Via: Sync.WhoHandles(seen.Address));
        }

        if (autoAskingNext.Count != autoAsking.Count || autoAskingNext.Keys.Any(who => !autoAsking.ContainsKey(who)))
            autoHiddenNews = true;
        (autoAsking, autoAskingNext) = (autoAskingNext, autoAsking);
    }

    /// <summary>
    /// Whether the user would like an auto-pair with this player, so that this side's mark goes up for them: one with
    /// no pair yet, or whose auto-pair has come apart (they left it, or its box no longer works). A pair that stands
    /// is never made again by itself, and one that is paused stays paused. Either way nothing is made without a click.
    /// </summary>
    private bool WantsAutoPair(string who, PairLink? link)
    {
        if (link == null)
            return AutoPairCount() < MaxAutoLinks && HasRoom(Identity, who, out _);

        return link.Auto && link.Share && PairBroken(who);
    }

    private PairLink? LinkWith(string identity)
    {
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity == identity && link.IsFor(Identity))
                return link;
        }

        return null;
    }

    private int AutoPairCount()
    {
        var count = 0;
        foreach (var link in config.Links ?? [])
        {
            if (link.Auto && link.IsFor(Identity))
                count++;
        }

        return count;
    }

    public void SetShare(PairLink link, bool share)
    {
        link.Share = share;
        config.SaveNow();
        lastTick = 0;
    }

    public void Dispose()
    {
        (deformer.Acted, deformer.Held, deformer.Released) = (null, null, null);
        if (Running)
            Stop(sayGoodbye: false);
        EndSession();
    }

    // ---- asking the game ----

    /// <summary> A player as pairing knows them; given the user's own character, also how far away they are and whether they target the user. </summary>
    internal static Seen See(IPlayerCharacter player, IPlayerCharacter? me = null)
    {
        var known = Know(player);
        return new(player.ObjectIndex, player.GameObjectId, known.Name, known.World, known.WorldName,
            me != null ? Vector3.Distance(me.Position, player.Position) : 0f,
            me != null && player.TargetObjectId == me.GameObjectId,
            player.Address);
    }

    /// <summary> A character's name and home world as last read, with what tells that the same character is still there. </summary>
    private readonly record struct KnownPlayer(ulong GameObjectId, nint Address, string Name, uint World, string WorldName);

    // By place in the game's list of characters, below where GPose puts its copies. Only ever used on the game's main thread.
    private static readonly KnownPlayer[] KnownPlayers = new KnownPlayer[Bones.ActorSlot.GPoseFirst];

    /// <summary> How often a name was read from the game rather than remembered. For the offline checks. </summary>
    internal static int NamesRead;

    /// <summary>
    /// The name and home world of a player. Reading them from the game makes text anew every time, and pairing looks
    /// at every player in sight four times a second, so they are read once per character: again only when another
    /// character is at that place in the game's list, or while there is no name or world yet.
    /// </summary>
    private static KnownPlayer Know(IPlayerCharacter player)
    {
        var index = (int)player.ObjectIndex;
        var (id, address) = (player.GameObjectId, player.Address);
        if ((uint)index < (uint)KnownPlayers.Length)
        {
            ref readonly var had = ref KnownPlayers[index];
            if (had.GameObjectId == id && had.Address == address && had.Name is { Length: > 0 } && had.World != 0)
                return had;
        }

        NamesRead++;
        var world = player.HomeWorld.RowId;
        var read = new KnownPlayer(id, address, player.Name.TextValue, world, player.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty);
        if ((uint)index < (uint)KnownPlayers.Length)
            KnownPlayers[index] = read;
        return read;
    }

    // The sync plugins' IPC functions, each asked through one subscriber made the first time.
    private static readonly Dictionary<string, ICallGateSubscriber<List<nint>>> SyncGates = new(StringComparer.Ordinal);

    /// <summary>
    /// Asks a sync plugin which characters it syncs, from the game's main thread. Not there: null. Whatever else goes
    /// wrong (another signature, it throws) is thrown on, and counts as syncing nobody.
    /// </summary>
    private static IReadOnlyList<nint>? GameAskSyncPlugin(string function)
    {
        if (!SyncGates.TryGetValue(function, out var gate))
            SyncGates[function] = gate = Plugin.PluginInterface.GetIpcSubscriber<List<nint>>(function);

        return gate.HasFunction ? gate.InvokeFunc() : null;
    }

    private static Seen? GameMe()
    {
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null)
            return null;

        var seen = See(me);
        return seen.Name.Length == 0 || seen.World == 0 ? null : seen;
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

            if (actor is not IPlayerCharacter player)
                continue;

            var seen = See(player, me);
            if (seen.Name.Length > 0 && seen.World != 0)
                players.Add(seen);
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
