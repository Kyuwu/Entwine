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

/// <summary> A player in sight, with what pairing needs to know of them: how far from the user they stand. </summary>
internal readonly record struct Seen(int ObjectIndex, ulong GameObjectId, string Name, uint World, string WorldName, float Distance = 0f, bool TargetsMe = false, nint Address = 0)
{
    /// <summary> Name, an @, and the number of the home world. </summary>
    public string Identity
    {
        get
        {
            if (Name == null)
                return PairCrypto.Identity(Name!, World);
            if (Identities.TryGetValue((Name, World), out var known))
                return known;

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

/// <summary> How far pairing goes; each stage does what the one before does, and more. </summary>
internal enum PairStage
{
    /// <summary> Entwine connects to nothing. </summary>
    Off,

    /// <summary> Pairs are made by asking. </summary>
    ByHand,

    /// <summary> The people a sync plugin syncs the user with are asked about too. </summary>
    AutoAsk,

    /// <summary> Everybody near who is on this stage as well is a light pair, without a question. </summary>
    Everyone,
}

/// <summary> Entwine's own pairing, tied to the game: it tells the mailbox work who the user is. </summary>
internal sealed partial class PairService : IDisposable
{
    /// <summary> The mailbox answers a read for at most 64 boxes; this stays well under it. </summary>
    public const int MaxLinks = 48;

    /// <summary> The pause between two rounds with the mailbox. </summary>
    public static TimeSpan RoundEvery { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary> How often the game is asked who is in sight and what the user's setup is, in milliseconds. </summary>
    private const long TickEvery = 250;

    /// <summary> Players further away than this, in yalms, are not looked up for requests or marks. </summary>
    private const float NearEnough = 50f;

    /// <summary> How many light pairs, the nearest, are told and heard of what hands do at the moment. </summary>
    public const int MostLiveLights = 8;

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

    internal Func<Seen?> Me = GameMe;
    internal Func<List<Seen>> Players = GamePlayers;
    internal Func<Seen?> Target = GameTarget;

    /// <summary> Asks one sync plugin, by the name of its IPC function, for the characters it syncs. </summary>
    internal Func<string, IReadOnlyList<nint>?> AskSyncPlugin = GameAskSyncPlugin;

    /// <summary> Makes the mailbox for an address. </summary>
    internal Func<Uri, IMailbox>? MailboxFactory = null;

    /// <summary> The user's companions that are out, as their pairs are told (see Companions.CompanionShare); empty for none. </summary>
    internal Func<string>? CompanionsOut = null;

    /// <summary> The user's companions' exact looks as Glamourer has them, by look box (see Companions.CompanionShare.LookSlots), each as it goes into a box; empty for none. </summary>
    internal Func<IReadOnlyList<string>>? LooksOut = null;

    private sealed record Applied(ulong GameObjectId, string Code, bool Ok, Pairs.Trust Trust, PairClose Close);

    private IMailbox? mailbox;
    private string mailboxAddress = string.Empty;
    private PairSync? sync;

    private PairSync? companionSync;

    private LookSync? lookSync;
    private readonly Dictionary<(string Owner, int Slot), (ulong Hash, long At)> lookWants = new();
    private string lookProblemSaid = string.Empty;
    private PairRequests? requests;
    private AutoPairs? autos;
    private Strangers? strangers;

    /// <summary> The light pairs as of the last look around, by identity. </summary>
    private readonly Dictionary<string, PairLink> lights = new(StringComparer.Ordinal);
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

    private readonly Dictionary<string, Seen> near = new(StringComparer.Ordinal);
    private readonly List<NearbyPlayer> nearList = new();

    private CancellationTokenSource? sessionStop;
    private bool sessionFailureLogged;

    private PairingSession? settling;
    private long settlingSince;

    private readonly List<string> autoWatch = new();
    private readonly HashSet<string> autoWant = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Seen> autoSeen = new(StringComparer.Ordinal);
    private HashSet<string> autoHidden = new(StringComparer.Ordinal);
    private HashSet<string> autoHiddenNext = new(StringComparer.Ordinal);
    private Dictionary<string, PairRequest> autoAsking = new(StringComparer.Ordinal);
    private Dictionary<string, PairRequest> autoAskingNext = new(StringComparer.Ordinal);
    private bool autoHiddenNews;
    private readonly Dictionary<string, long> autoFailedAt = new(StringComparer.Ordinal);

    private string onlineToken = string.Empty;
    private long onlineDue;
    private volatile int onlineCount = -1;
    private long onlineAt;

    public PairService(Configuration config, Deformer deformer, string version)
    {
        this.config = config;
        this.deformer = deformer;
        this.version = version;
        anims = NewAnims();

        PairLog.To = FileLog.Write;

        deformer.Acted = act => outbox.Enqueue(new Outgoing(act, 0, false, string.Empty, default, default, Ended: false));
        deformer.Held = (serial, right, place, on, pull, adult) => outbox.Enqueue(new Outgoing(null, serial, right, place, on, pull, Ended: false, Adult: adult));
        deformer.Released = (serial, right) => outbox.Enqueue(new Outgoing(null, serial, right, string.Empty, default, default, Ended: true));
        deformer.HeldThing = (serial, right, foot, point, normal, along)
            => outbox.Enqueue(new Outgoing(null, serial, right, string.Empty, default, default, Ended: false, Thing: new ThingSaid(ThingWire.LimbOf(right, foot), 0, point, normal, along)));
    }

    /// <summary> Something the engine said about the user's own hands: an act that began, or a hold that goes on or is over. </summary>
    private readonly record struct Outgoing(Deformer.LocalAct? Began, int Serial, bool Right, string Place, System.Numerics.Vector2 On, System.Numerics.Vector3 Pull, bool Ended, ThingSaid? Thing = null, bool Adult = false);

    private readonly System.Collections.Concurrent.ConcurrentQueue<Outgoing> outbox = new();
    private PairLive? live;
    private List<Seen> lastPlayers = [];
    private readonly List<LiveIn> liveIn = new();

    private readonly Dictionary<(string From, int Serial), LiveIn> remoteHolds = new();

    private readonly Dictionary<(string From, byte Limb), ThingFollow> remoteThings = new();
    private readonly List<ThingIn> thingsIn = new();
    private readonly List<(string From, byte Limb)> thingsOff = new();

    /// <summary> The engine's serials for pairs' limbs on things: counted down from -1, apart from the pairs' own, which count up from 1. </summary>
    private int thingSerial;

    private readonly AnimSession anims;
    private AnimBoxes? animBoxes;
    private readonly LoneShare lones = new();
    private readonly List<(string From, LoneSaid? Said)> lonesIn = new();
    private readonly List<(AnimPal Pal, PairLink Link)> lonePals = new();
    private readonly HashSet<string> duoPals = new(StringComparer.Ordinal);
    private readonly HashSet<string> longPals = new(StringComparer.Ordinal);
    private readonly HashSet<string> everydayPals = new(StringComparer.Ordinal);
    private readonly List<AnimPal> lightPals = new();

    /// <summary> What the user plays alone, for their pairs, and what those play. </summary>
    public ILonePairs Lones => lones;
    private readonly List<AnimIn> animsIn = new();
    private readonly List<AnimPal> animPals = new();
    private readonly Dictionary<string, string> animsWhyNot = new(StringComparer.Ordinal);
    private (string Asks, string On) animsLogged = (string.Empty, string.Empty);

    /// <summary> Playing an animation together with a pair, for the Animations tab. </summary>
    public IAnimPairs Anims => anims;

    /// <summary> Every frame: what pairs' screens say of an animation is heard, what follows from it is done, and what this one says goes into their boxes. </summary>
    private void AnimTick(PairLive work)
    {
        animsIn.Clear();
        work.TakeAnims(animsIn);
        foreach (var heard in animsIn)
            anims.Hear(heard);
        anims.Step(animBoxes);
        foreach (var identity in anims.Known)
            work.SayAnim(identity, anims.Says(identity, out var news), news);
        LogAnims();

        lonesIn.Clear();
        work.TakeLones(lonesIn);
        foreach (var (from, said) in lonesIn)
            lones.Hear(from, said);
        lones.Step();
        foreach (var identity in lones.Known)
            work.SayLone(identity, lones.Says(identity, out var news), news);
    }

    /// <summary> For the log: whose Entwine can show it to them, and whether the partner's says its half. Whether they are paired with the partner nobody here knows. </summary>
    private string WhoWatches(string partner)
    {
        var others = animPals.Where(pal => pal.Identity != partner).Select(pal => $"{pal.Name} {(duoPals.Contains(pal.Identity) ? "can watch" : "has an Entwine from before 1.9.1")}").ToArray();
        return others.Length == 0 ? string.Empty : $"; {string.Join(", ", others)}{(duoPals.Contains(partner) ? string.Empty : $"; but {NameOf(partner)} has one from before 1.9.1, so nobody sees it")}";
    }

    private void LogAnims()
    {
        var now = (Asks: anims.Question is { Show: true } asked ? asked.Pal.Identity : string.Empty, On: anims.Duet?.Pal.Identity ?? string.Empty);
        if (now == animsLogged)
            return;

        if (now.Asks.Length > 0 && now.Asks != animsLogged.Asks)
            FileLog.Write($"pairing: {NameOf(now.Asks)} {(anims.Question is { Starts: true } ? "starts an animation with you, by the yes you gave them" : "would like to play an animation with you")}");
        if (now.On != animsLogged.On)
            FileLog.Write(now.On.Length > 0 ? $"pairing: an animation is on with {NameOf(now.On)}{WhoWatches(now.On)}" : $"pairing: the animation with {NameOf(animsLogged.On)} is over");
        animsLogged = now;
    }

    /// <summary> Every look around: who of the pairs in sight an animation can be played with, and why not with the others. </summary>
    private void AnimsUpdate(PairLive work, List<PairLink> links)
    {
        animPals.Clear();
        animsWhyNot.Clear();
        everydayPals.Clear();
        lightPals.Clear();
        foreach (var (identity, seen) in here)
        {
            var pal = new AnimPal(identity, seen.Name, seen.ObjectIndex, seen.GameObjectId);

            // Playing one together takes a real pair. What is played alone goes to light ones too, and what is for adults of that where both want it.
            if (lights.ContainsKey(identity))
            {
                lightPals.Add(pal);
                if (!BothGrown(identity))
                    everydayPals.Add(identity);
                continue;
            }

            animPals.Add(pal);
            if (CloseOf(identity) < PairClose.All)
                everydayPals.Add(identity);

            // A pair who does nothing writes no live box, and one who only pets says it there: either will do.
            var (setup, box) = (sync?.KnowsOf(identity), work.KnowsOf(identity));
            if (((setup ?? 0) | (box ?? 0)).HasFlag(ToolsWire.Knows.Anims))
            {
                if (!work.Carried)
                    animsWhyNot[identity] = Answer() == true ? AnimSession.NoLive : AnimSession.NotHeard;
            }
            else
            {
                animsWhyNot[identity] = setup == null && box == null ? AnimSession.NotHeard : AnimSession.Older;
            }
        }

        longPals.Clear();
        foreach (var pal in animPals.Concat(lightPals))
        {
            if (((sync?.KnowsOf(pal.Identity) ?? 0) | (work.KnowsOf(pal.Identity) ?? 0)).HasFlag(ToolsWire.Knows.Longs))
                longPals.Add(pal.Identity);
        }

        animPals.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) is var by and not 0 ? by : string.CompareOrdinal(a.Identity, b.Identity));
        anims.See(Identity, device, links, animPals, animsWhyNot, longPals);

        lonePals.Clear();
        duoPals.Clear();
        foreach (var pal in animPals.Concat(lightPals))
        {
            var knows = (sync?.KnowsOf(pal.Identity) ?? 0) | (work.KnowsOf(pal.Identity) ?? 0);
            if (!work.Carried || !knows.HasFlag(ToolsWire.Knows.Lones) || LinkOf(pal.Identity) is not { } link)
                continue;

            lonePals.Add((pal, link));
            if (knows.HasFlag(ToolsWire.Knows.Duos) && !everydayPals.Contains(pal.Identity))
                duoPals.Add(pal.Identity);
        }

        // Whoever has it keeps it unless somebody is clearly nearer: two who walk about as far off would else take it from each other all the time.
        // And a real pair goes before a light one however far off.
        float Far(string identity) => here[identity].Distance - (lones.Has(identity) ? 5f : 0f) + (lights.ContainsKey(identity) ? 1000f : 0f);
        lonePals.Sort((a, b) => Far(a.Pal.Identity).CompareTo(Far(b.Pal.Identity)));
        lones.See(Identity, device, lonePals, duoPals, everydayPals, longPals);
    }

    /// <summary> True while the mailbox in use carries what hands are doing to pairs. </summary>
    public bool LiveCarried => live?.Carried == true;

    /// <summary> An animation for two stands still outside on this pair's screen until a place is picked, by the newest live box of theirs: an Entwine since 1.10.0 that has the switch for it,
    /// adult content and intimate mode on. Their setup box never says it. </summary>
    public bool Pauses(string identity) => live?.KnowsOf(identity) is { } knows && knows.HasFlag(ToolsWire.Knows.Pauses);

    /// <summary> Every frame: passes on what the user's own hands did since the last one, and puts what the pairs' hands do on their characters. </summary>
    private void LiveTick()
    {
        if (live is not { } work)
        {
            while (outbox.TryDequeue(out _))
            {
            }

            return;
        }

        work.Knows = config is { AnimPauses: true, AdultContent: true, IntimateMode: true } ? ToolsWire.ThisBuild : ToolsWire.ThisBuild & ~ToolsWire.Knows.Pauses;
        ActsTick(work);
        IntimateTick(work);
        RoundTick(work);
        SyncTick(work);
        LineUpTick(work);
        SpotTick(work);
        CumTick(work);
        PullTick(work);
        AnimTick(work);
    }

    private int cumSeen;
    private readonly List<CumIn> cumIn = new();

    /// <summary> Every frame: the user's cum news goes into the pairs' boxes, and a pair's is handed to the cum here (which plays it only while cum is on). </summary>
    private void CumTick(PairLive work)
    {
        if (deformer.CumService is not { } cum || !work.Carried)
            return;

        if (cum.NewsFor(ref cumSeen, out var news))
            work.SayCum(news);

        cumIn.Clear();
        work.TakeCum(cumIn);
        foreach (var heard in cumIn)
        {
            if (GrownWith(heard.From) && here.TryGetValue(heard.From, out var from))
                cum.Hear(from.ObjectIndex, from.GameObjectId, NameOf(heard.From), heard.News, heard.Age, heard.Shot, heard.Clean);
        }

        HeldTick(work, cum);
    }

    private int heldSeen;
    private readonly List<string> heldPals = new();
    private readonly List<HeldIn> heldIn = new();

    /// <summary> The newest word of a pair, until it can be handed on: whether they may share this is only known once their setup was read. </summary>
    private readonly Dictionary<string, (Cum.HeldSaid Said, long At)> heldWaits = new(StringComparer.Ordinal);

    /// <summary> Every frame: what the user's own body holds goes to the pairs near with adult content on, and what pairs say of theirs is handed to the cum here. </summary>
    private void HeldTick(PairLive work, Cum.CumService cum)
    {
        var said = cum.HeldFor(ref heldSeen, out var news);
        heldPals.Clear();
        if (!said.Nothing)
        {
            foreach (var (identity, seen) in here)
            {
                if (GrownWith(identity) && deformer.PairShows(seen.ObjectIndex, seen.GameObjectId).Adult == true)
                    heldPals.Add(identity);
            }
        }

        work.SayHeld(said.Nothing ? null : heldPals, said, news);
        heldIn.Clear();
        work.TakeHeld(heldIn);
        foreach (var heard in heldIn)
            heldWaits[heard.From] = (heard.Said, Environment.TickCount64 - heard.Age);
        foreach (var (identity, (theirs, at)) in heldWaits)
        {
            var age = Math.Max(Environment.TickCount64 - at, 0);
            var goes = here.TryGetValue(identity, out var from) && GrownWith(identity);
            if (goes)
                cum.HearHeld(from!.ObjectIndex, from.GameObjectId, theirs, (int)Math.Min(age, int.MaxValue));
            if (goes || age > (long)PairLive.HeldFresh.TotalMilliseconds)
                heldWaits.Remove(identity);
        }
    }

    /// <summary> What hands and feet do, both ways: the user's own to the pairs, and the pairs' onto their characters here. </summary>
    private void ActsTick(PairLive work)
    {
        while (outbox.TryDequeue(out var said))
        {
            if (said.Began is not { } act)
            {
                if (said.Ended)
                    work.LetGo(said.Serial, said.Right);
                else if (said.Thing is { } thing)
                    work.HoldOnThing(said.Serial, thing);
                else
                    work.HoldOn(said.Serial, said.Right, said.On, said.Pull, said.Place, said.Adult);
                continue;
            }

            // On the user's own body every pair in sight sees it, as they see what is done to it by others.
            var target = act.OnSelf ? Identity : act.FromOwnPlayer ? Named(act.TargetIndex, act.TargetId) : string.Empty;
            if (target.Length == 0)
                continue;

            work.Did(new LiveOut(act.Serial, act.Right, act.Kind, target, act.Place, act.On, act.Strength, act.Way, act.Pull, act.Watched || act.OnSelf, act.Strokes, act.Foot, act.Adult));
        }

        liveIn.Clear();
        work.Take(liveIn);
        foreach (var act in liveIn)
        {
            var key = (act.From, act.Serial);
            if (act.Kind == ActKind.Hold && act.Ended)
                remoteHolds.Remove(key);
            else if (act.Kind == ActKind.Hold)
                HoldInstead(key, act);

            Apply(act);
        }

        // One that comes to nothing yet is asked for again until it is over: whoever comes into sight with a hand on something is heard of before their setup is here, and a hand that lies still is told once.
        foreach (var hold in remoteHolds.Values)
        {
            if (!liveIn.Contains(hold))
                Apply(hold);
        }

        ThingsTick(work);
    }

    /// <summary> A hand holds one thing at a time: what is said of it last goes, or two holds of one hand would take it from each other every frame. </summary>
    private void HoldInstead((string From, int Serial) key, in LiveIn act)
    {
        foreach (var (other, hold) in remoteHolds)
        {
            // Taking one out while going through them is fine, and there is never more than one.
            if (other.From == key.From && other.Serial != key.Serial && hold.Right == act.Right && hold.Foot == act.Foot)
                remoteHolds.Remove(other);
        }

        remoteHolds[key] = act;
    }

    /// <summary> Every frame: each pair's hand or foot on a thing goes on their character, from where it stands here; one no longer heard of, out of sight,
    /// or holding a body here (skin always wins) lets go. </summary>
    private void ThingsTick(PairLive work)
    {
        thingsIn.Clear();
        work.TakeThings(thingsIn);

        thingsOff.Clear();
        foreach (var (key, shown) in remoteThings)
        {
            if (!HeardThing(key.From, key.Limb) || !here.TryGetValue(key.From, out var seen) || seen.GameObjectId != shown.ActorId || SkinHeld(key.From, shown.Right, shown.Foot))
                thingsOff.Add(key);
        }

        foreach (var key in thingsOff)
        {
            var shown = remoteThings[key];
            deformer.ThingOver(shown.ActorIndex, shown.ActorId, shown.Right, shown.Foot, shown.Serial);
            remoteThings.Remove(key);
        }

        var now = Environment.TickCount64;
        foreach (var heard in thingsIn)
        {
            var said = heard.Said;
            if (!here.TryGetValue(heard.From, out var from) || SkinHeld(heard.From, said.Right, said.Foot))
                continue;

            // Put somewhere new: the last one lets go, and the limb goes out to this one from where it is. Moved, the engine eases it there.
            var key = (heard.From, said.Limb);
            if (!remoteThings.TryGetValue(key, out var shown) || shown.Heard != said.Serial)
            {
                if (shown != null)
                    deformer.ThingOver(shown.ActorIndex, shown.ActorId, shown.Right, shown.Foot, shown.Serial);
                remoteThings[key] = shown = new ThingFollow(said, --thingSerial, from.ObjectIndex, from.GameObjectId);
            }

            if (!deformer.ThingFrom(from.ObjectIndex, from.GameObjectId, said.Right, said.Foot, shown.Serial, said.Point, said.Normal, said.Along, out var ended, out var why))
                ThingNotShown(heard, why);
            else if (ended && now >= shown.RetryAt)
                (shown.Serial, shown.RetryAt) = (--thingSerial, now + ThingFollow.RetryEvery);
        }
    }

    private bool HeardThing(string from, byte limb)
    {
        foreach (var heard in thingsIn)
        {
            if (heard.From == from && heard.Said.Limb == limb)
                return true;
        }

        return false;
    }

    /// <summary> True while a pair's hand or foot holds a body here: skin always wins over a thing. </summary>
    private bool SkinHeld(string from, bool right, bool foot)
    {
        foreach (var (key, hold) in remoteHolds)
        {
            if (key.From == from && hold.Right == right && hold.Foot == foot)
                return true;
        }

        return false;
    }

    /// <summary> A pair's limb on a thing comes to nothing here: the log is told why, at most every half minute for the same pair and reason. </summary>
    private void ThingNotShown(in ThingIn heard, string why)
    {
        var now = Environment.TickCount64;
        if (why.Length > 0)
            notShown[(heard.From, BoxParts.OnThings)] = (why, now);
        if (why.Length == 0 || (notShownAt.TryGetValue((heard.From, why), out var said) && now - said < 30_000))
            return;

        if (notShownAt.Count > 64)
            notShownAt.Clear();
        notShownAt[(heard.From, why)] = now;
        FileLog.Write($"pairing: {NameOf(heard.From)}'s {(heard.Said.Foot ? "foot" : "hand")} on a thing is not shown here ({why})");
    }

    private bool intimateSaid;
    private string intimateTold = string.Empty;
    private string intimateFollows = string.Empty;
    private long intimateFollowsAt;

    /// <summary> Every frame: what intimate mode is at on this screen goes into the partner's box, and what the partner's screen says is handed to the flow. </summary>
    private readonly List<string> roundPals = new();
    private bool roundAlone;
    private readonly List<RoundIn> roundsIn = new();

    /// <summary> A round with a pair is seen by the other pairs near: each of the two tells them of their own body in it, and what pairs tell of theirs is shown on them here. </summary>
    private void RoundTick(PairLive work)
    {
        var service = deformer.Intimate;
        var shares = service is { Sharing: true } && work.Carried;
        roundPals.Clear();
        if (shares && service!.TryShare(out var said, true))
        {
            // Alone, with a companion or with somebody who is no pair it is nobody's to hear as theirs: only those who watch get it.
            var partner = said.PartnerIndex >= 0 && Named(said.PartnerIndex, said.PartnerId) is { Length: > 0 } named && GrownWith(named) ? named : string.Empty;
            if (partner.Length == 0)
            {
                if (work.SayIntimate(PairLive.Nobody, said.Says, said.Flow, said.Dirty) && said.Dirty)
                    service.Told();
                roundAlone = true;
            }
            else
            {
                roundAlone = false;
            }

            foreach (var (identity, seen) in here)
            {
                // Not somebody from before, and not a pair who has adult content off.
                if (identity != partner && GrownWith(identity) && ((sync?.KnowsOf(identity) ?? 0) | (work.KnowsOf(identity) ?? 0)).HasFlag(ToolsWire.Knows.Rounds)
                    && deformer.PairShows(seen.ObjectIndex, seen.GameObjectId).Adult == true)
                    roundPals.Add(identity);
            }

            work.SayRound(roundPals, said.Has, said.Pick);
        }
        else
        {
            if (roundAlone)
                work.NoIntimate();
            roundAlone = false;
            work.SayRound(null, RoundWire.Has.None);
        }

        roundsIn.Clear();
        work.TakeRounds(roundsIn);
        foreach (var heard in roundsIn)
        {
            if (service is not { Watching: true } || !work.Carried || !GrownWith(heard.From) || !here.TryGetValue(heard.From, out var from))
                continue;

            var with = heard.With.Length > 0 && here.TryGetValue(heard.With, out var other) ? (other.ObjectIndex, other.GameObjectId) : (-1, 0UL);
            deformer.HearRound(from.ObjectIndex, from.GameObjectId, with.Item1, with.Item2, heard.Says, heard.Flow, heard.Has, heard.Age);
        }
    }

    private void IntimateTick(PairLive work)
    {
        var service = deformer.Intimate;
        if (service is not { Sharing: true } || !work.Carried || !service.TryShare(out var said) || Named(said.PartnerIndex, said.PartnerId) is not { Length: > 0 } partner
            || !GrownWith(partner))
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
            if (said.Dirty)
                service.Told();

            if (on && intimateTold != partner)
                FileLog.Write($"pairing: intimate mode is shared with {NameOf(partner)}");
            intimateTold = on ? partner : string.Empty;
        }

        if (!on)
            intimateFollows = string.Empty;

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

    /// <summary> How long a pair stays told and heard for Sync and Line up after the last reason to. </summary>
    public static TimeSpan ToolsQuiet { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary> A pair is knocked for again only after this long, a little less than their screen listens after a knock. </summary>
    public static TimeSpan KnockAgain { get; set; } = TimeSpan.FromSeconds(25);

    /// <summary> A line-up that is on, with a pair whose screen has said nothing of it for this long while this one tells them every second. </summary>
    public static TimeSpan LineUpUnheard { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary> How many times in a row a pair is knocked for again while their screen says nothing of the line-up: a plugin from before never answers. </summary>
    private const int KnocksUnheard = 3;

    /// <summary> A pair stays told this long after a press of Sync for them was handed over, so the box with it is written. </summary>
    private const long PressTold = ToolsWire.PressFresh + 1000;

    /// <summary> A press of Sync knocks for the pair again unless a knock went less than this ago. </summary>
    private const long PressKnockAgain = ToolsWire.PressFresh;

    private readonly HashSet<string> pressedAnew = new(StringComparer.Ordinal);

    private readonly Dictionary<string, (byte Number, long At)> pressesWaiting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> pressedFor = new(StringComparer.Ordinal), knockedAt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> knocksUnheard = new(StringComparer.Ordinal);
    private readonly List<(int Index, ulong Id, byte Number, int MsAgo)> pressesTaken = new();
    private readonly List<PressIn> pressesIn = new();
    private readonly List<string> pressesGone = new();
    private readonly List<(string Pair, bool Went)> pressesSettled = new();
    private readonly List<(int Index, ulong Id, ToolsWire.Knows? Knows)> pairsKnow = new();
    private readonly HashSet<string> toolsPairs = new(StringComparer.Ordinal), toolsWere = new(StringComparer.Ordinal);

    /// <summary> Every frame: a press of Sync on this screen goes into the pair's box, and a pair's press is handed to Sync here, whatever the mode on either screen. </summary>
    private void SyncTick(PairLive work)
    {
        var tools = deformer.Tools;
        if (tools == null || !work.Carried)
        {
            pressesWaiting.Clear();
            pressedAnew.Clear();
            return;
        }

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

        pressesSettled.Clear();
        work.TakeSettledPresses(pressesSettled);
        foreach (var (pair, went) in pressesSettled)
        {
            FileLog.Write(went
                ? $"pairing: your press of Sync went into {NameOf(pair)}'s box"
                : $"pairing: your press of Sync did not reach {NameOf(pair)}'s box in time (the mailbox did not take it)");
        }

        pressesIn.Clear();
        work.TakePresses(pressesIn);
        foreach (var press in pressesIn)
        {
            if (!SharedWith(press.From) || !here.TryGetValue(press.From, out var from))
                continue;

            if (press.Number != 0 && !(press.First && press.Age > ToolsWire.PressFresh))
                FileLog.Write($"pairing: {NameOf(press.From)} pressed Sync {press.Age} ms ago");
            tools.HearPress(from.ObjectIndex, from.GameObjectId, press.Number, press.Age, press.First);
        }
    }

    /// <summary> Knocks on a pair's screen when Sync or Line up has something to tell them, so their Entwine looks at once. </summary>
    private void KnockForTools(long now)
    {
        toolsWere.Clear();
        toolsWere.UnionWith(toolsPairs);
        toolsPairs.Clear();
        if (deformer.Tools is not { } tools || Identity.Length == 0 || sync == null)
        {
            pressedAnew.Clear();
            return;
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
    }

    /// <summary> True when the line-up with this pair is on and their screen has said nothing of it for <see cref="LineUpUnheard"/>. </summary>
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

    private readonly List<LineUpIn> lineUpsIn = new();

    /// <summary> Every frame, for each pair in sight whom the user shares with. </summary>
    private void LineUpTick(PairLive work)
    {
        var tools = deformer.Tools;
        if (tools == null || !work.Carried)
            return;

        foreach (var (identity, seen) in here)
        {
            // Somebody the user lets nowhere near hears only that it is over, and else nothing.
            var shared = tools.TryShareLineUp(seen.ObjectIndex, seen.GameObjectId, out var said, out var dirty) && (SharedWith(identity) || !said.On);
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

    private readonly List<string> spotPals = new();
    private readonly List<SpotIn> spotsIn = new();

    /// <summary> Every frame: where Adjust draws the user's own body with somebody goes to the other pairs near, and where pairs say theirs is drawn with somebody else is handed to the tools, which
    /// draw each of them there by their own word. </summary>
    private void SpotTick(PairLive work)
    {
        var tools = deformer.Tools;
        if (tools == null || !work.Carried)
            return;

        // Only with a companion of the user's, whom pairs see too, or with a pair whose Entwine knows Adjust: with anybody else it is on the user's screen alone, as the menu says.
        spotPals.Clear();
        var partner = !tools.TryShareSpot(out var withIndex, out var withId, out var companion, out var said) ? string.Empty : companion ? PairLive.Nobody : Named(withIndex, withId);
        if (partner.Length > 0 && (companion || SharedWith(partner) && ((sync?.KnowsOf(partner) ?? 0) | (work.KnowsOf(partner) ?? 0)).HasFlag(ToolsWire.Knows.LineUp)))
        {
            foreach (var (identity, seen) in here)
            {
                // Not the one it is with, not somebody from before, and not a pair who has adult content off: as for a round.
                if (identity != partner && GrownWith(identity) && ((sync?.KnowsOf(identity) ?? 0) | (work.KnowsOf(identity) ?? 0)).HasFlag(ToolsWire.Knows.Rounds)
                    && deformer.PairShows(seen.ObjectIndex, seen.GameObjectId).Adult == true)
                    spotPals.Add(identity);
            }

            work.SaySpot(spotPals, partner, said);
        }
        else
        {
            work.SaySpot(null, string.Empty, default);
        }

        spotsIn.Clear();
        work.TakeSpots(spotsIn);
        foreach (var heard in spotsIn)
        {
            if (!GrownWith(heard.From) || !here.TryGetValue(heard.From, out var from))
                continue;

            // Whoever they are with need not be a pair of the user's: anybody in sight will do, as for a hand on a third one.
            var (index, id) = (-1, 0UL);
            foreach (var player in lastPlayers)
            {
                if (heard.With.Length == 0 || player.Identity != heard.With)
                    continue;

                (index, id) = (player.ObjectIndex, player.GameObjectId);
                break;
            }

            tools.HearSpot(from.ObjectIndex, from.GameObjectId, index, id, heard.Said, heard.Age);
        }
    }

    /// <summary> True for a pair of the character played, unless it rests or the user lets them nowhere near, and for a light one as far as both want everything: whoever may take part in more than
    /// what is for everyone. </summary>
    private bool SharedWith(string identity) => lights.ContainsKey(identity) ? BothGrown(identity) : IsPaired(identity) && CloseOf(identity) > PairClose.HandsOff;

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

    /// <summary> Puts one thing a pair's hand does on that pair's character: only for a pair in sight, and on the user's own character only while the user shares with that pair. </summary>
    private bool Apply(in LiveIn act)
    {
        if (!here.TryGetValue(act.From, out var from))
            return NotShown(act, "not in sight");

        var toMe = string.Equals(act.Target, Identity, StringComparison.Ordinal);
        Seen target = default;
        if (toMe)
        {
            if (!LinkedWith(act.From) && !act.Ended)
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

        if (act.Kind != ActKind.Hold)
            petsHeard[(act.From, PartOf(act))] = new PetHeard(act.Serial, act.Right, act.Foot, false);
        return deformer.AskFrom(from.ObjectIndex, from.GameObjectId, act.Right, toMe, target.ObjectIndex, target.GameObjectId, act.Place, act.Kind, act.Serial, act.On, act.Strength, act.Way, act.Pull, act.Ended, act.Strokes, out var why, act.Foot)
               || NotShown(act, why);
    }

    /// <summary> Whose body a pair's hand is on, as the page of what pairs get tells them apart. </summary>
    private BoxParts PartOf(in LiveIn act) => act.Target == Identity ? BoxParts.OnReader : act.Target == act.From ? BoxParts.OnSelf : BoxParts.OnOthers;

    private readonly Dictionary<(string From, string Why), long> notShownAt = new();

    /// <summary> Something a pair's hand did comes to nothing here: the log is told why, at most every half minute for the same pair and reason. </summary>
    private bool NotShown(in LiveIn act, string why)
    {
        if (act.Ended || why.Length == 0)
            return false;

        var now = Environment.TickCount64;
        notShown[(act.From, PartOf(act))] = (why, now);
        if (notShownAt.TryGetValue((act.From, why), out var said) && now - said < 30_000)
            return false;

        if (notShownAt.Count > 64)
            notShownAt.Clear();
        notShownAt[(act.From, why)] = now;
        var what = act.Kind switch { ActKind.Hold => "a hold", ActKind.Slap => "a slap", _ => "a pet" };
        FileLog.Write($"pairing: {what} by {NameOf(act.From)}'s hand is not shown here ({why})");
        return false;
    }

    /// <summary> Tells the live work who is in sight: who is told what the user's hands do, whose hands are heard of, and who anybody's hand may be on. </summary>
    private void LiveUpdate(List<PairLink> links, List<Seen>? players)
    {
        lastPlayers = players ?? [];
        if (live == null)
            return;

        KnockForTools(Environment.TickCount64);

        // Every pair in sight is both told and heard.
        var inReach = new List<PairLink>();
        if (Identity.Length > 0)
        {
            // Every live box is one more to write each second: of the light pairs only the nearest have one. Whoever the user is in a round with comes before them however many stand nearer, and then
            // whoever Sync or Line up has something to tell or to hear: without a box the round would stop on their screen, and on those of everybody who watches it.
            var partner = deformer.Intimate is { } round && round.TryShare(out var told) ? Named(told.PartnerIndex, told.PartnerId) : string.Empty;
            var near = links.FindAll(link => here.ContainsKey(link.Identity) && link.IsFor(Identity));
            inReach.AddRange(near.Where(link => !link.Light));
            inReach.AddRange(near.Where(link => link.Light)
                .OrderBy(link => link.Identity == partner ? 0 : toolsPairs.Contains(link.Identity) ? 1 : 2)
                .Take(MostLiveLights));
        }

        var inSight = new List<string>(lastPlayers.Count);
        foreach (var seen in lastPlayers)
            inSight.Add(seen.Identity);
        live.Update(Identity, device, inReach, inReach, inSight, everyday: new HashSet<string>(inReach.Select(link => link.Identity).Where(who => !GrownWith(who)), StringComparer.Ordinal));
        TellToolsWhatPairsKnow(live);
        AnimsUpdate(live, links);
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
                    PairLog.Fault("what your hands are doing could not be passed on", e);
                }

                await Task.WhenAny(Task.Delay(RoundEvery, cancel), kicked).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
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
                    PairLog.Fault("what pairs' hands are doing could not be read", e);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(40), cancel).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary> The attempt to pair that is going on, or the one that just failed and is still on screen. </summary>
    public PairingSession? Session { get; private set; }

    /// <summary> For the checks: this plugin pairs with Entwine's own keys whatever the computer can do, as under Wine. </summary>
    internal bool OwnKeys { get; set; }

    /// <summary> Who the user paired with last in this session, and when; for a word of confirmation in the window. </summary>
    public string JustPaired { get; private set; } = string.Empty;

    public long JustPairedAt { get; private set; }

    /// <summary> The three words of the pair just made; both sides get the same ones. </summary>
    public string[] JustPairedWords { get; private set; } = [];

    /// <summary> Who is asking to pair right now, oldest first, then the synced players auto-pairing asks the user about (marked <see cref="PairRequest.Auto"/>), on either side. </summary>
    public List<PairRequest> Requests
    {
        get
        {
            var list = requests?.Requests ?? [];
            if (autoHidden.Count > 0)
                list.RemoveAll(request => autoHidden.Contains(request.Identity));
            list.RemoveAll(request => IsPaused(request.Identity));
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
    public int AutoNearby { get; private set; }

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

    /// <summary> The time that pairs go by, in milliseconds since 1970 (<see cref="MailClock"/>). </summary>
    public long Time => mailbox is HttpMailbox http ? http.Clock.Now : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary> How far this computer's clock was off when the log said so last; and which pairs it said that of. </summary>
    private long clockOffSaid;
    private readonly HashSet<string> clocksApartSaid = new(StringComparer.Ordinal);

    /// <summary> For the log: this computer's clock is off, or a pair's is, whose Entwine is from before it went by the mailbox's time. </summary>
    private void LogClocks()
    {
        if (mailbox is HttpMailbox { Clock.Off: not 0 and var off } && off != clockOffSaid)
        {
            clockOffSaid = off;
            FileLog.Write($"pairing: this computer's clock is {Math.Abs(off) / 1000} s {(off > 0 ? "ahead of" : "behind")} the mailbox's, so your pairs are told the mailbox's time");
        }

        foreach (var identity in here.Keys)
        {
            if (live?.Look(identity, out var look) != true || look.ClocksApart == clocksApartSaid.Contains(identity))
                continue;

            if (look.ClocksApart ? clocksApartSaid.Add(identity) : !clocksApartSaid.Remove(identity))
                FileLog.Write($"pairing: {NameOf(identity)}'s clock is over a minute off, so nothing they do live is taken in, nor an animation: a newer Entwine on their side mends it");
        }
    }

    public bool IsHere(PairLink link) => link.IsFor(Identity) && here.ContainsKey(link.Identity);

    /// <summary> The names of the pairs near the user, light ones of the stage Everyone among them, the nearest first, as of the last look around: the same list for as long as nothing of it changes.
    /// A pair the other side ended is none. </summary>
    public IReadOnlyList<string> NamesHere { get; private set; } = [];

    /// <summary> Takes down who of the pairs is near, for the number in the server info bar. </summary>
    private void NoteNamesHere(List<PairLink> links)
    {
        var names = new List<string>();
        foreach (var (who, seen) in here.OrderBy(one => one.Value.Distance))
        {
            if (links.Exists(link => link.Identity == who && link.IsFor(Identity) && StatusOf(link).Received is not { Length: 0 }))
                names.Add(seen.Name);
        }

        // Who walks past whom is no news.
        if (names.Count != NamesHere.Count || names.Exists(name => !NamesHere.Contains(name)))
            NamesHere = names;
    }

    public PairStatus StatusOf(PairLink link)
        => !link.IsFor(Identity) ? PairStatus.Nothing
            : aside.TryGetValue(link.Identity, out var ended) && ended == link.Secret ? PairStatus.Nothing with { Received = string.Empty }
            : sync?.StatusOf(link.Identity, link.Secret) ?? PairStatus.Nothing;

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

        if (lights.TryGetValue(identity, out var light))
            return light.Name;

        var at = identity.LastIndexOf('@');
        return at > 0 ? identity[..at] : identity;
    }

    /// <summary> Every frame on the game's main thread. </summary>
    public void Tick()
    {
        var now = Environment.TickCount64;

        LiveTick();

        var fresh = sync?.TakeNews() == true;
        if (!fresh && now - lastTick < TickEvery)
            return;

        lastTick = now;

        if (!config.AutoPair)
            StopAutoPairing();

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

        PausesTick();

        // Those that rest are left out here, so to everything below they are no pairs.
        var links = config.Links ?? [];
        List<PairLink>? resting = null;
        if (links.Exists(config.Rests))
            (links, resting) = (links.FindAll(link => !config.Rests(link)), links.FindAll(config.Rests));
        var asking = config.AcceptPairRequests || config.Findable;
        var players = me != null && (links.Count > 0 || asking || config.AutoPair || AnyPaused) ? Players() : null;
        NotePausedHere(players);
        var paired = links;
        links = WithLights(links, players, me);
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

        NoteArrivals();
        NoteSilentLights(now);
        NoteNamesHere(links);
        var full = deformer.LocalCodeForLinks();
        var cut = lights.Count > 0 ? deformer.LocalCodeForStrangers() : string.Empty;
        sync!.Update(Identity, full, links, device, here.Keys, here.Keys, who => (BothGrown(who) ? CodeFor(who) ?? full : CloseOf(who) <= PairClose.Friends ? CodeFor(who)! : cut, GrownHere && CloseOf(who) == PairClose.All),
            CodeFor, resting);

        var companions = Identity.Length > 0 ? CompanionsOut?.Invoke() ?? string.Empty : string.Empty;
        var everyday = lights.Count > 0 || links.Exists(link => CloseOf(link.Identity) < PairClose.All) ? Companions.CompanionShare.ForStrangers(companions) : string.Empty;
        companionSync!.Update(Identity, companions, links, device, here.Keys, here.Keys, who => BothGrown(who) ? (companions, true) : (everyday, false),
            who => CloseOf(who) < PairClose.All ? everyday : null);
        // Exact looks lie there for a month, so they are for real pairs: light ones see a companion as the game has it.
        UpdateLooks(paired, now);
        GatherOwners();
        LiveUpdate(links, players);
        Reconcile();
        LookAround(asking ? players : null);

        if (Session is { Stage: PairingStage.Compare } settled)
        {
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
            if (answer == true && lastAnswer == false)
                knock = true;
            lastAnswer = answer;
            if (answer != null)
                FileLog.Write(answer.Value ? "pairing: the mailbox answers" : "pairing: the mailbox cannot be reached");
        }

        LogClocks();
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
            players.Sort(static (a, b) => a.TargetsMe != b.TargetsMe ? (a.TargetsMe ? -1 : 1) : a.Distance.CompareTo(b.Distance));
            foreach (var seen in players)
            {
                if (nearList.Count >= PairRequests.MaxNearby)
                    break;

                // Whoever targets the user comes first, however far off: one too far away is passed over, and the near ones after them still count.
                if (seen.Distance > NearEnough)
                    continue;

                var who = seen.Identity;
                if (who == Identity || !near.TryAdd(who, seen))
                    continue;

                nearList.Add(new NearbyPlayer(who, seen.Name, seen.WorldName));
            }
        }

        var busyWith = Session is { Stage: not PairingStage.Failed } session ? session.Theirs : string.Empty;
        requests!.Update(Identity, device, nearList, config.AcceptPairRequests, config.Findable, busyWith);
    }

    /// <summary> The pairs in sight whose companion box says anything, as of the last look around. </summary>
    public IReadOnlyList<Companions.OwnerInSight> Owners { get; private set; } = [];

    /// <summary> Goes up whenever <see cref="Owners"/> changes. </summary>
    public int OwnersVersion { get; private set; }

    /// <summary> True while this pair's character is in sight, as of the last look around. </summary>
    public bool InSightNow(string identity) => here.ContainsKey(identity);

    /// <summary> When each pair in sight came into sight, in Environment.TickCount64. </summary>
    private readonly Dictionary<string, long> hereSince = new(StringComparer.Ordinal);

    /// <summary> True for a pair who came into sight less than this many milliseconds ago, or is not in sight. </summary>
    public bool JustCame(string identity, long withinMs) => !hereSince.TryGetValue(identity, out var since) || Environment.TickCount64 - since < withinMs;

    private void NoteArrivals()
    {
        foreach (var gone in new List<string>(hereSince.Keys))
        {
            if (!here.ContainsKey(gone))
                hereSince.Remove(gone);
        }

        foreach (var who in here.Keys)
            hereSince.TryAdd(who, Environment.TickCount64);
    }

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

    /// <summary> A pair's companion shown here asks for its exact look, which its owner's companion box names by its fingerprint. </summary>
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

        var looks = Identity.Length > 0 ? LooksOut?.Invoke() ?? [] : [];
        var wanted = new List<(string, int, ulong)>();
        foreach (var (key, (hash, at)) in new List<KeyValuePair<(string Owner, int Slot), (ulong Hash, long At)>>(lookWants))
        {
            if (now - at > LookWantedFor || !here.ContainsKey(key.Owner))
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

    /// <summary> Who in sight has companions out, as their boxes say, with what the companions need on this screen. </summary>
    private void GatherOwners()
    {
        List<Companions.OwnerInSight>? next = null;
        var asked = false;
        foreach (var (who, seen) in here)
        {
            var said = companionSync?.ReceivedOf(who);
            if (string.IsNullOrEmpty(said))
                continue;

            if (!asked)
            {
                asked = true;
                Sync.Poll();
            }

            (next ??= []).Add(new Companions.OwnerInSight(who, seen.Name, seen.ObjectIndex, seen.GameObjectId, seen.Distance, Sync.Handles(seen.Address), said, sync?.ReceivedOf(who), TrustOf(who), CloseOf(who)));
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
            var (trust, close) = (TrustOf(who), CloseOf(who));
            if (applied.TryGetValue(seen.ObjectIndex, out var was) && was.GameObjectId == seen.GameObjectId && was.Code == code && was.Trust == trust && was.Close == close
                && (!was.Ok || deformer.HoldsLink(seen.ObjectIndex, code)))
                continue;

            var ok = deformer.ReceiveFromLink(seen.ObjectIndex, code, out var problem, trust, close, who);
            applied[seen.ObjectIndex] = new Applied(seen.GameObjectId, code, ok, trust, close);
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
        Func<long>? time = mailbox is HttpMailbox { Clock: var clock } ? () => clock.Now : null;
        clockOffSaid = 0;
        clocksApartSaid.Clear();
        // Whether an animation stands still outside is a switch, and so only the live box says it, anew each time (LiveTick).
        sync = new PairSync(mailbox, wallClock: time) { Knows = ToolsWire.ThisBuild & ~ToolsWire.Knows.Pauses };
        companionSync = new PairSync(mailbox, wallClock: time, address: PairCrypto.CompanionAddress) { SightOnly = true, SkipEmpty = true };
        lookSync = new LookSync(mailbox, wallClock: time);
        lookWants.Clear();
        lookProblemSaid = string.Empty;
        live = new PairLive(mailbox, wallClock: time);
        animBoxes = new AnimBoxes(mailbox);
        intimateSaid = false;
        intimateTold = intimateFollows = string.Empty;
        requests = new PairRequests(mailbox);
        autos = new AutoPairs(mailbox);
        strangers = new Strangers(mailbox) { OwnKeys = OwnKeys };
        onlineToken = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        onlineDue = 0;
        onlineCount = -1;
        stop = new CancellationTokenSource();
        lastAnswer = null;
        lastHolds = -1;
        lastSentAt = 0;
        lastKnock = Environment.TickCount64;
        knock = true;
        var (work, hands, asks, auto, box, token, theirs, looks, moves, open) = (sync, live, requests, autos, mailbox, stop.Token, companionSync, lookSync, animBoxes, strangers);
        loop = Task.Run(() => Task.WhenAll(LoopAsync(work, hands, asks, auto, box, theirs, looks, moves, token), RoundsAsync("pairing with everyone near", open.StepAsync, token)));
        FileLog.Write($"pairing: switched on, mailbox {address.Host}, {Windows.Words.Count((config.Links ?? []).Count, "pair")}");
    }

    /// <summary> Ends everything. </summary>
    private void Stop(bool sayGoodbye)
    {
        EndSession();
        var (oldSync, oldRequests, oldAutos, oldMailbox, oldStop, oldLoop) = (sync, requests, autos, mailbox, stop, loop);
        var (oldToken, counted, oldCompanions, oldMoves, oldStrangers) = (onlineToken, onlineCount >= 0, companionSync, animBoxes, strangers);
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
        notShown.Clear();
        petsHeard.Clear();
        animBoxes = null;
        anims.See(string.Empty, device, [], [], animsWhyNot);
        lones.See(string.Empty, device, []);
        lones.Step();
        var oldLones = lones.HandOver();
        LogAnims();
        requests = null;
        autos = null;
        strangers = null;
        lights.Clear();
        remoteHolds.Clear();
        remoteThings.Clear();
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
        NamesHere = [];
        near.Clear();
        nearList.Clear();
        applied.Clear();
        autoWatch.Clear();
        autoWant.Clear();
        autoSeen.Clear();
        AutoNearby = 0;
        autoHiddenNews |= autoHidden.Count > 0 || autoAsking.Count > 0;
        autoHidden = new HashSet<string>(StringComparer.Ordinal);
        autoAsking = new Dictionary<string, PairRequest>(StringComparer.Ordinal);
        deformer.ForgetAllLinks();
        oldStop?.Cancel();

        if (sayGoodbye && oldSync != null)
            oldSync.Update(lastIdentity, string.Empty, [], device, []);

        if (sayGoodbye && oldCompanions != null)
            oldCompanions.Update(lastIdentity, string.Empty, [], device, []);

        oldRequests?.Update(lastIdentity, device, [], acceptRequests: false, letFind: false, busyWith: string.Empty);

        FileLog.Write(sayGoodbye ? "pairing: switched off" : "pairing: stopped");

        _ = Task.Run(async () =>
        {
            try
            {
                if (oldLoop != null)
                    await oldLoop.ConfigureAwait(false);

                using var brief = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                for (var tries = 0; sayGoodbye && oldSync is { GoodbyesWaiting: > 0 } && tries < 2; tries++)
                    await oldSync.FinishAsync(brief.Token).ConfigureAwait(false);
                for (var tries = 0; sayGoodbye && oldCompanions is { GoodbyesWaiting: > 0 } && tries < 2; tries++)
                    await oldCompanions.FinishAsync(brief.Token).ConfigureAwait(false);

                // What was sent of an animation is taken away again, whether pairing goes off or all of Entwine.
                if (oldMoves != null)
                    await oldMoves.FinishAsync(brief.Token).ConfigureAwait(false);
                if (oldMailbox != null)
                    await lones.FinishAsync(oldLones, oldMailbox, brief.Token).ConfigureAwait(false);

                if (oldRequests != null)
                    await oldRequests.FinishAsync(brief.Token).ConfigureAwait(false);

                if (oldStrangers != null)
                    await oldStrangers.FinishAsync(brief.Token).ConfigureAwait(false);
                if (oldAutos != null)
                    await oldAutos.FinishAsync(brief.Token).ConfigureAwait(false);
                if (counted && oldMailbox is IOnlineCount counter)
                    await counter.OnlineAsync(oldToken, gone: true, brief.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
            finally
            {
                (oldMailbox as IDisposable)?.Dispose();
                oldStop?.Dispose();
            }
        });
    }

    /// <summary> All the rounds with the mailbox side by side, so one that waits holds up no other. </summary>
    private Task LoopAsync(PairSync work, PairLive hands, PairRequests asks, AutoPairs auto, IMailbox box, PairSync companions, LookSync looks, AnimBoxes moves, CancellationToken cancel)
        => Task.WhenAll(
            RoundsAsync("passing on your companions", token => Greeted(box) ? companions.PublishAsync(token) : Task.CompletedTask, cancel),
            RoundsAsync("reading pairs' companions", companions.FetchAsync, cancel),
            RoundsAsync("passing on your companions' looks", token => Greeted(box) ? looks.PublishAsync(token) : Task.CompletedTask, cancel),
            RoundsAsync("reading pairs' companions' looks", looks.FetchAsync, cancel),
            RoundsAsync("passing on an animation", moves.PutAsync, cancel),
            RoundsAsync("reading a pair's animation", moves.FetchAsync, cancel),
            RoundsAsync("what is played alone", token => lones.RoundAsync(box, token), cancel),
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

    /// <summary> The first call came back, so the time is known: a box with a clock's wrong time ahead of it would keep pairs from reading the next ones. </summary>
    private static bool Greeted(IMailbox box) => box is not HttpMailbox { Answered: null };

    /// <summary> Checks in with the mailbox's count of who is online, about once a minute, when the mailbox says it counts. </summary>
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

    private static async Task RoundsAsync(string what, Func<CancellationToken, Task> round, CancellationToken cancel)
    {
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
                    PairLog.Fault($"a round with the mailbox went wrong ({what})", e);
                }

                await Task.Delay(RoundEvery, cancel).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary> Asks the mailbox whether it is there. </summary>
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
        }

        var made = RandomNumberGenerator.GetBytes(32);
        config.DeviceSecret = Convert.ToBase64String(made);
        config.SaveNow();
        return made;
    }

    /// <summary> Who a press on "Pair" would pair with right now, and if nobody, why not. </summary>
    public Seen? Candidate(out string why)
    {
        why = string.Empty;
        if (!Running)
        {
            why = "Turn pairing on first.";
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
            why = "Click the player you want to pair with.";
            return null;
        }

        if (target.Value.Identity == me.Value.Identity)
        {
            why = "That is you. Click your friend in the game.";
            return null;
        }

        if (IsPaused(target.Value.Identity))
        {
            why = $"You paused {target.Value.Name}. Resume first.";
            return null;
        }

        if (IsPaired(target.Value.Identity) && !PairBroken(target.Value.Identity))
        {
            why = $"You and {target.Value.Name} are paired already.";
            return null;
        }

        return HasRoom(me.Value.Identity, target.Value.Identity, out why) ? target : null;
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

    /// <summary> True when a pair with this player has come apart: the other side left it (its last word was an empty setup), or the pair's box is held elsewhere or no longer opens. </summary>
    private bool PairBroken(string identity)
    {
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity != identity || !link.IsFor(Identity))
                continue;

            var status = StatusOf(link);
            // A mailbox that did not take the setup is no reason to pair again: a new pair would be refused just the same.
            if (status.Received is { Length: 0 } || (status.Problem.Length > 0 && status.Problem != PairSync.NotTaken))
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
            why = !Running ? "Turn pairing on first." : "Log in with a character first.";
            return false;
        }

        if (them.Identity == me.Value.Identity)
        {
            why = "That is you.";
            return false;
        }

        if (IsPaused(them.Identity))
        {
            why = $"You paused {them.Name}. Resume first.";
            return false;
        }

        if (IsPaired(them.Identity) && !PairBroken(them.Identity))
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

        if (Session is { Stage: not PairingStage.Failed } session && session.Theirs == identity)
        {
            requests.Ignore(identity);
            return true;
        }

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

        return requests.Accept(identity) && Begin(them, "accepted the request of");
    }

    /// <summary> Says no to a request. </summary>
    public void Decline(string identity)
    {
        if (TakeAutoRequest(identity))
        {
            KeepAway(identity, KeptWhy.SaidNo);
            FileLog.Write($"pairing: said no to auto-pairing with {NameOf(identity)}");
            return;
        }

        requests?.Decline(identity);
        FileLog.Write($"pairing: said no to {NameOf(identity)}");
    }

    /// <summary> Lets a request be without an answer: it is not shown again, and the one who asked just waits. </summary>
    public void Ignore(string identity)
    {
        if (TakeAutoRequest(identity))
        {
            KeepAway(identity, KeptWhy.RanOut);
            FileLog.Write($"pairing: the auto-pair request of {NameOf(identity)} ran out");
            return;
        }

        requests?.Ignore(identity);
    }

    /// <summary> Takes an auto-pair request off the list, once answered: true when there was one. </summary>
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

    private bool Begin(Seen them, string how, bool auto = false, bool accepted = false)
    {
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

    /// <summary> The keys have crossed: the pair is made and saved. </summary>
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
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Auto = session.Auto,
        };

        var next = new List<PairLink>(config.Links ?? []);
        if (!next.Exists(old => old.Identity == link.Identity && old.IsFor(link.Mine)))
            PairRules.PairedAnew(config, link.Mine, link.Identity);
        next.RemoveAll(old => old.Identity == link.Identity && old.Mine == link.Mine);
        next.Add(link);
        config.Links = next;
        LetBack(link.Identity);
        config.SaveNow();

        session.Confirm();
        EndSession();
        lastTick = 0;
        if (session.Auto)
        {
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

        if (Session is { Auto: true } auto)
            autoFailedAt[auto.Theirs] = Environment.TickCount64;

        EndSession();
    }

    private void EndSession()
    {
        if (Session is { TheirPromise: { } promise } ended)
            requests?.Settled(ended.Theirs, promise);

        try
        {
            sessionStop?.Cancel();
        }
        catch (ObjectDisposedException)
        {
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

        // Kept away as well, or somebody near would be back at once on Everyone. Saved last: a file in use just then leaves nobody paired who was removed.
        Keep(link.Identity, KeptWhy.Removed, link.World);
        config.Links = next;
        config.SaveNow();
        lastTick = 0;
        FileLog.Write(link.Auto ? $"pairing: auto-pair with {link.Name} removed" : $"pairing: {link.Name} removed");
    }

    /// <summary> Sets how far pairing goes. Off leaves auto-pairing as it was, so pairing switched on again elsewhere is what it was before. </summary>
    public void SetStage(PairStage stage)
    {
        if (config.Stage == stage)
            return;

        config.PairingEnabled = stage != PairStage.Off;
        if (stage != PairStage.Off)
        {
            config.Everyone = stage == PairStage.Everyone;
            SetAutoPair(stage >= PairStage.AutoAsk);
            FileLog.Write($"pairing: the stage is {stage}");
        }

        config.SaveNow();
        lastTick = 0;
    }

    /// <summary> Switches auto-pairing on or off. Off, the pairs it made rest (<see cref="Configuration.Rests"/>); on again, they go on. </summary>
    public void SetAutoPair(bool on)
    {
        if (config.AutoPair == on)
            return;

        config.AutoPair = on;
        if (!on)
            StopAutoPairing();
        config.SaveNow();
        lastTick = 0;
        var made = (config.Links ?? []).Count(link => link.Auto);
        FileLog.Write((on ? "pairing: auto-pair switched on" : "pairing: auto-pair switched off")
                      + (made == 0 ? string.Empty : on ? $", its {Windows.Words.Count(made, "pair")} go on" : $", its {Windows.Words.Count(made, "pair")} rest"));
    }

    /// <summary> Ends what auto-pairing was in the middle of. </summary>
    private void StopAutoPairing()
    {
        if (Session is { Auto: true })
            EndSession();

        autoFailedAt.Clear();
    }

    /// <summary> Auto-pairing, every look around: which players nearby a sync plugin syncs the user with. </summary>
    private void AutoTick(List<Seen>? players, long now)
    {
        autoWatch.Clear();
        autoWant.Clear();
        autoSeen.Clear();
        AutoNearby = 0;
        var on = config.AutoPair && Identity.Length > 0;
        if (on && players != null)
        {
            Sync.Poll();

            // The nearest first, as only so many are watched: with requests and being found off nobody has sorted them yet.
            players.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
            var skip = config.AutoPairSkip ?? [];
            foreach (var seen in players)
            {
                var who = seen.Identity;
                if (seen.Distance > NearEnough || who == Identity || autoSeen.ContainsKey(who) || !Sync.Handles(seen.Address))
                    continue;

                // Counted whoever they are to the user, and only then those there is something to ask of.
                AutoNearby++;
                if (autoWatch.Count >= AutoPairs.MaxWatched || skip.Contains(who))
                    continue;

                var link = LinkWith(who);
                if (link is { Auto: false })
                    continue;

                autoSeen[who] = seen;
                autoWatch.Add(who);

                // Whoever is on Everyone too is paired with already, and without a question.
                if (WantsAutoPair(who, link) && strangers?.Comes(who) != true)
                    autoWant.Add(who);
            }
        }

        autos?.Update(Identity, device, autoWatch, autoWant);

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
                FileLog.Write($"pairing: auto-pairing with {session.TheirName} stopped");
                EndSession();
            }
        }

        autoAskingNext.Clear();
        var busyWith = Session is { Stage: not PairingStage.Failed } busy ? busy.Theirs : string.Empty;
        foreach (var who in autoWatch)
        {
            if (!autoWant.Contains(who) || who == busyWith || autos?.TheirMark(who) != true)
                continue;

            if (AutoPairs.Asks(Identity, who))
            {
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

    /// <summary> Whether the user would like an auto-pair with this player, so that this side's mark goes up for them. </summary>
    private bool WantsAutoPair(string who, PairLink? link)
    {
        if (IsPaused(who))
            return false;
        if (link == null)
            return AutoPairCount() < MaxAutoLinks && HasRoom(Identity, who, out _);

        return link.Auto && PairBroken(who);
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

    public void Dispose()
    {
        (deformer.Acted, deformer.Held, deformer.Released, deformer.HeldThing) = (null, null, null, null);
        if (Running)
            Stop(sayGoodbye: false);
        EndSession();
    }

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

    private static readonly KnownPlayer[] KnownPlayers = new KnownPlayer[Bones.ActorSlot.GPoseFirst];

    /// <summary> How often a name was read from the game rather than remembered. </summary>
    internal static int NamesRead;

    /// <summary> The name and home world of a player. </summary>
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

    private static readonly Dictionary<string, ICallGateSubscriber<List<nint>>> SyncGates = new(StringComparer.Ordinal);

    /// <summary> Asks a sync plugin which characters it syncs, from the game's main thread. </summary>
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
