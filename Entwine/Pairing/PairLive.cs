using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Clothes;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> Something the user's own hand does, as it goes out to pairs: a pet, or a hold as it begins. That its place is one for <paramref name="Adult"/>s is not sent, only noted (<see cref="BoxNote"/>). </summary>
internal readonly record struct LiveOut(int Local, bool Right, ActKind Kind, string Target, string Place, Vector2 On, float Strength, Vector2 Way, Vector3 Pull, bool Watched, int Strokes = 0, bool Foot = false,
    bool Adult = false);

/// <summary> A pair's pull at the user's clothes; or, with an answer, what they say to the user's pull of that number. </summary>
internal readonly record struct PullIn(string From, byte Number, Piece Piece, bool Off, PullAnswer Answer);

/// <summary> Something a pair's hand does, as it came in: a pet, a slap or a hold. </summary>
internal readonly record struct LiveIn(string From, int Serial, bool Right, ActKind Kind, string Target, uint Place, Vector2 On, float Strength, Vector2 Way, Vector3 Pull, bool Ended, int Strokes = 0, bool Foot = false);

/// <summary> What a pair's screen says of intimate mode, as it came in: whether it is on there, and its flow (the pace, and the climax if one is on). </summary>
internal readonly record struct IntimateIn(string From, IntimateWire.Says Says, IntimateShared Flow, int Age, bool TheirsWinsTies);

/// <summary> What a pair's screen says of the line-up with the user, as it came in (see <see cref="LineUpWire"/>), with or without intimate mode. </summary>
internal readonly record struct LineUpIn(string From, LineUpShared Shared, int Age, bool TheirsWinsTies);

/// <summary> What a pair's screen says of their last press of Sync, as it came in. </summary>
internal readonly record struct PressIn(string From, byte Number, int Age, bool First);

/// <summary> A pair's cum record, heard: <paramref name="Shot"/> its event is new, <paramref name="Clean"/> they cleaned themselves since the last one; <paramref name="Age"/>: how long ago the event happened, in milliseconds. </summary>
/// <summary> What a pair said of a round of theirs with somebody else. <paramref name="With"/>: who that is, of those in sight; empty for nobody known here. </summary>
internal readonly record struct RoundIn(string From, IntimateWire.Says Says, IntimateShared Flow, RoundWire.Has Has, string With, int Age);

/// <summary> What a pair said of where Adjust draws their own body with somebody else. <paramref name="With"/>: who that is, of those in sight; empty for nobody known here. </summary>
internal readonly record struct SpotIn(string From, SpotSaid Said, string With, int Age);

/// <summary> What a pair said that their own body holds; <paramref name="Age"/>: how long ago, in milliseconds. </summary>
internal readonly record struct HeldIn(string From, Cum.HeldSaid Said, int Age);

internal readonly record struct CumIn(string From, Cum.CumNews News, int Age, bool Shot, bool Clean);

/// <summary> Tells the user's pairs what their hands are doing right now, and hears the same from them, through live boxes on the mailbox. </summary>
internal sealed class PairLive
{
    /// <summary> How often a hold that goes on is written again, so the other side knows it still does. </summary>
    public static TimeSpan HoldEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> The least time between two writes to the box of whoever is being touched: for something new, and for a hold being dragged. </summary>
    public static TimeSpan NewGap { get; set; } = TimeSpan.FromMilliseconds(100);
    public static TimeSpan DragGap { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary> The same for a pair who only watches. </summary>
    public static TimeSpan WatcherGap { get; set; } = TimeSpan.FromMilliseconds(500);
    public static TimeSpan WatcherDragGap { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> How long the mailbox is asked to hold a question about boxes in which nothing is new. </summary>
    public static TimeSpan HoldFor { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary> After an answer with news, the next question waits this long, so several writes are gathered into one answer. </summary>
    public static TimeSpan Gather { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary> After a quick answer without news the mailbox is not holding questions: it is asked this often instead. </summary>
    public static TimeSpan AskEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> How long the mailbox is left alone after it did not answer: the first time, and from the second time on. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);
    public static TimeSpan RetryLater { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary> A pet is played only if it happened no longer ago than this, by the mailbox's own clock. </summary>
    public static TimeSpan Fresh { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary> A hold is taken up only from a box written no longer ago than this. </summary>
    public static TimeSpan HoldFresh { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> A hold nothing has been heard of for this long is over. </summary>
    public static TimeSpan HoldGone { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> How often a limb kept on a thing is written again while it stays, how old a box may be to start one, and how long one nothing is heard
    /// of stays shown: longer than a hold's, as it stays for minutes and every pair in sight is told. </summary>
    public static TimeSpan ThingEvery { get; set; } = TimeSpan.FromSeconds(3);
    public static TimeSpan ThingFresh { get; set; } = TimeSpan.FromSeconds(4);
    public static TimeSpan ThingGone { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary> A limb on a thing the engine has not said is still there for this long is taken off: it lets go on pairs' screens too. </summary>
    public static TimeSpan ThingStale { get; set; } = TimeSpan.FromSeconds(1.5);

    /// <summary> A box whose own time is further than this from the time here is not believed. </summary>
    public static TimeSpan ClockSlack { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How often the partner's box is written again while intimate mode is on, so their screen knows this one still follows. </summary>
    public static TimeSpan IntimateEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> The same while an animation is on with them, or may be. </summary>
    public static TimeSpan AnimEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> And while the user only plays one alone that they see: it goes on by itself there, and this says that it still does. </summary>
    public static TimeSpan LoneEvery { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> And the least time between two boxes for news of one. What is said to a question is news, so with less anybody who asks on and on would use up what the user may write, and their holds on
    /// others would drop. </summary>
    public static TimeSpan AnimNewsGap { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary> A press of Sync that could not be written is tried again after this, not after <see cref="RetryAfter"/>: it is only acted on for 3 s (ToolsWire.PressFresh). </summary>
    public static TimeSpan PressRetryAfter { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary> What a pair's screen says of intimate mode is taken only if they wrote it no longer ago than this. </summary>
    public static TimeSpan IntimateFresh { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> A pet goes out with every write for this long, then is forgotten. </summary>
    private static readonly TimeSpan ShotKept = TimeSpan.FromSeconds(2);

    /// <summary> After intimate mode ended, its last word stays in the partner's box for this long, should the box be written again for something else. </summary>
    private static readonly TimeSpan IntimateLastKept = TimeSpan.FromSeconds(4);

    private const double BudgetMost = 50, BudgetASecond = 12;

    private const int MaxRecords = 10, MaxShots = 8, RecordBytes = 30, HeaderBytes = 17;

    /// <summary> One for each hand and foot. Where the message is full, pets give way to them. </summary>
    private const int MaxHolds = 4;

    private const long LongAgo = long.MinValue / 2;

    /// <summary> Added to a record's kind when a foot does it instead of a hand: versions from before feet do not know these kinds and leave them out. </summary>
    public const byte FootKind = 8;

    /// <summary> A record's kind as it would be for a hand; kinds that are no pet or hold stay as they are. </summary>
    private static byte WithHand(byte kind) => kind is >= FootKind and <= FootKind + (byte)ActKind.Hold ? (byte)(kind - FootKind) : kind;

    private sealed class Sent
    {
        public uint Serial;
        public int Local;
        public bool Right, Foot;
        public ActKind Kind;
        public string Target = string.Empty;
        public uint Place;
        public Vector2 On, Way;
        public float Strength;
        public Vector3 Pull;
        public bool Watched, Adult;
        public int Strokes;
        public long At;

        /// <summary> A limb kept on a thing (kind 20): every pair in sight hears of it; where is in <see cref="Thing"/>, last said at <see cref="SaidAt"/>. </summary>
        public bool OnThing;
        public ThingSaid Thing;
        public long SaidAt;
    }

    private sealed class Out
    {
        public required string Identity;
        public required string LinkSecret;
        public required byte[] Secret;
        public required string Address;
        public long WrittenAt = LongAgo, FailedAt = LongAgo;
        public bool Dirty, Urgent, HadHolds, ThingNews;

        /// <summary> A light pair with whom nothing for adults goes either way: none of it is in their box, whatever their Entwine would make of it. </summary>
        public bool Everyday;

        public bool IntimateNews;

        public bool ToolsNews;

        public bool CumNews;

        /// <summary> The user pulled at their clothes, or answers a pull of theirs. </summary>
        public bool PullNews;

        /// <summary> Something of the user's round with somebody else changed, for this one who watches. </summary>
        public bool RoundNews;

        /// <summary> Where Adjust draws the user with somebody else changed, for this one who watches. </summary>
        public bool SpotNews;

        /// <summary> What the user holds changed, or this one came in sight; and the last box had no room for it. </summary>
        public bool HeldNews, HeldLeft;

        /// <summary> What the box made last says of it: nothing at all, that they hold something, or that it is over. </summary>
        public HeldWord HeldSays;

        public bool LineUpSays, LineUpNews;
        public LineUpShared LineUpSaid;
        public long LineUpChangedAt = LongAgo;

        /// <summary> What was in the boxes that got there. </summary>
        public BoxNotes Notes;
    }

    private sealed class In
    {
        public required string LinkSecret;
        public required byte[] Secret;
        public required string Address;
        public string? Tag;
        public bool Known;
        public ulong Session;
        public uint Highest;
        public readonly Dictionary<uint, (long SeenAt, LiveIn Last)> Holds = new();

        /// <summary> The pair's limbs on things, by limb (ThingSaid.Limb), each with when a newer box last carried it. </summary>
        public readonly Dictionary<byte, (long SeenAt, ThingIn Last)> Things = new();

        public long IntimateTime = long.MinValue;
        public bool HasIntimate;
        public IntimateWire.Says IntimateSays;
        public IntimateShared IntimateFlow;
        public int IntimateAge;
        public long IntimateSeenAt;

        public ToolsWire.Knows Knows;

        public byte PressNumber;
        public bool PressNew, PressFirst;
        public long PressAge, PressSeenAt;

        public bool HasLineUp;
        public LineUpShared LineUp;
        public int LineUpAge;
        public long LineUpSeenAt;

        public bool RoundHas;
        public IntimateWire.Says RoundSays;
        public IntimateShared RoundFlow;
        public RoundWire.Has RoundFlags;
        public uint RoundTag;
        public long RoundAge, RoundSeenAt;

        public bool SpotHas;
        public SpotSaid Spot;
        public uint SpotTag;
        public long SpotAge, SpotSeenAt;

        public bool HeldHas;
        public Cum.HeldSaid Held;
        public long HeldAge, HeldSeenAt;

        public bool CumHas, CumCleansKnown;
        public Cum.CumNews CumHeard;
        public long CumAge, CumSeenAt;
        public byte CumSerialTaken, CumCleansTaken;

        /// <summary> The last pull and answer read, when, and which were handed on already. </summary>
        public bool PullHas;
        public PullSaid Pull;
        public long PullAge, PullSeenAt;
        public byte PullTaken, PullAnswerTaken;
        public PullAnswer PullAnswered;

        /// <summary> A newer box came in since the last look, with what it said of an animation and when the mailbox got it. </summary>
        public bool AnimNew;
        public AnimShared? Anim;
        public long AnimWritten;

        /// <summary> The same for what they play alone. </summary>
        public bool LoneNew;
        public LoneSaid? Lone;

        /// <summary> The least there was between the time in one of their boxes and the user's own clock: how far those two are apart, and the quickest way here. </summary>
        public long Least = long.MaxValue;

        /// <summary> What was in their boxes, and that the last one was not believed for its time. </summary>
        public BoxNotes Notes;
        public bool ClocksApart;
    }

    /// <summary> What a pair's box is to say of an animation, by name: one out of sight for a blink must not read there as over. </summary>
    private sealed class AnimOut
    {
        /// <summary> Null: it is over, and only stays here until a box without it is with them. </summary>
        public AnimShared? Said;
        public bool News;

        /// <summary> What the user plays alone, which they see. </summary>
        public LoneSaid? Lone;
        public bool Empty => Said == null && Lone == null;
    }

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly Func<long> wallClock;
    private readonly object gate = new();

    private readonly List<Sent> shots = new();
    private readonly List<Sent> holds = new();
    private readonly List<Sent> things = new();
    private readonly Dictionary<string, Out> outs = new(StringComparer.Ordinal);
    private readonly List<Out> farewells = new();
    private readonly Dictionary<string, In> ins = new(StringComparer.Ordinal);
    private readonly List<(long Due, LiveIn Act)> pending = new();
    private readonly List<LiveIn> ready = new();

    private string myIdentity = string.Empty;
    private byte[] deviceSecret = [];
    private List<string> around = [];
    private ulong session = NewSession();
    private uint nextSerial = 1;

    /// <summary> The number of the next placing of a limb on a thing: a counter of its own, begun at random each session, so the numbers every pair in sight
    /// reads say nothing of pets and holds in between. </summary>
    private uint nextThingSerial = ThingStart();

    private static uint ThingStart() => Math.Max(BinaryPrimitives.ReadUInt32LittleEndian(RandomNumberGenerator.GetBytes(4)) >> 1, 1u);

    private bool tellActs = true, hearActs = true;

    private string intimateWith = string.Empty;
    private IntimateWire.Says intimateSays;
    private IntimateShared intimateFlow;
    private long intimateAt, intimateOverAt = LongAgo;

    private readonly Dictionary<string, (byte Number, long At)> pressesOut = new(StringComparer.Ordinal);

    private readonly List<(string Pair, bool Went)> pressesSettled = new();

    /// <summary> The user's last pull at each pair's clothes, and the last answer to one of theirs. </summary>
    private readonly Dictionary<string, (byte Number, Piece Piece, bool Off, long At, byte Answers, PullAnswer Answer, long AnsweredAt)> pullsOut = new(StringComparer.Ordinal);

    private readonly Dictionary<string, ToolsWire.Knows> knowsHeard = new(StringComparer.Ordinal);

    /// <summary> What the user's boxes say this Entwine knows: all of it, but for what a switch of the user's has off (<see cref="ToolsWire.Knows.Pauses"/>). Set on the game's main thread. </summary>
    public ToolsWire.Knows Knows { get; set; } = ToolsWire.ThisBuild;

    private readonly Dictionary<string, long> lineUpHeardAt = new(StringComparer.Ordinal);

    private readonly Dictionary<string, AnimOut> animsOut = new(StringComparer.Ordinal);

    /// <summary> Half of how long the mailbox takes to answer a write, in milliseconds: so long a box is on its way there, or from there. Two screens would be that far apart in an animation otherwise. </summary>
    private double trip;
    private bool tripKnown;
    private const double TripMost = 250.0;

    /// <summary> Ends the question that is being held, when a pair came that it does not ask about. </summary>
    private CancellationTokenSource? holding;

    /// <summary> The user's newest cum news, when what it tells of happened, and when it last changed (it goes out for CumWire.Fresh after that). </summary>
    private Cum.CumNews cumNews;
    private long cumEventAt = LongAgo, cumChangedAt = LongAgo;

    /// <summary> Who is told of the user's round with somebody else, and what only this screen knows of it. </summary>
    private readonly HashSet<string> roundTo = new(StringComparer.Ordinal);
    private RoundWire.Has roundHas;
    private SocketPick roundPick;

    /// <summary> Who is told where Adjust draws the user with somebody else, who that is, what is said of it, and when that last changed. </summary>
    private readonly HashSet<string> spotTo = new(StringComparer.Ordinal);
    private string spotWith = string.Empty;
    private SpotSaid spotSaid;
    private long spotChangedAt = LongAgo;

    private enum HeldWord : byte
    {
        None,
        Holds,
        Over,
    }

    /// <summary> Who is told what the user holds, what that is, whether it is anything, and when that last changed. "Knows": who has a box that says so, and is still to hear that it is over. </summary>
    private readonly HashSet<string> heldTo = new(StringComparer.Ordinal), heldKnows = new(StringComparer.Ordinal);
    private Cum.HeldSaid heldSaid;
    private bool heldOn;
    private long heldChangedAt = LongAgo;

    /// <summary> With nothing new, what the user holds is said again this often: it goes on by itself there meanwhile, and is only forgotten after <see cref="HeldFresh"/>. </summary>
    public static TimeSpan HeldEvery { get; set; } = TimeSpan.FromSeconds(20);
    public static TimeSpan HeldFresh { get; set; } = TimeSpan.FromSeconds(Cum.CumHeld.ForgetAfter);

    /// <summary> After it ended, the word that it did stays in the boxes of those who watched for this long: two of their boxes at the least. </summary>
    private static readonly TimeSpan SpotLastKept = TimeSpan.FromSeconds(6);

    /// <summary> In place of a pair for <see cref="SayIntimate"/>: a round alone, with a companion or with somebody who is no pair. Nobody gets it as theirs; those who watch get it. And for
    /// <see cref="SaySpot"/>: Adjust with a companion. </summary>
    public const string Nobody = "\u0001";

    /// <summary> Those who watch hear of a round this often at the least, and it counts with them for this long. </summary>
    public static TimeSpan RoundEvery { get; set; } = TimeSpan.FromSeconds(3);
    public static TimeSpan RoundFresh { get; set; } = TimeSpan.FromSeconds(10);

    private double tokens = BudgetMost;
    private long budgetAt = LongAgo;
    private long nextReadAt = LongAgo;
    private int readFailures;
    private TaskCompletionSource kick = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PairLive(IMailbox mailbox, Func<long>? ticks = null, Func<long>? wallClock = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
        this.wallClock = wallClock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    private static ulong NewSession() => BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8));

    /// <summary> A plugin run as the line-up's record names it: the low four bytes of its session, never 0. </summary>
    private static uint RunOf(ulong session) => Math.Max((uint)session, 1u);

    /// <summary> True when this mailbox carries live boxes at all. </summary>
    public bool Carried => mailbox is ILiveMail { CarriesLive: true };

    /// <summary> Ends when there is something new to write, so whoever writes does not wait for its next round. </summary>
    public Task Kicked
    {
        get
        {
            lock (gate)
                return kick.Task;
        }
    }

    private void Kick()
    {
        var was = kick;
        kick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        was.TrySetResult();
    }

    /// <summary> Tells it how things are right now. </summary>
    public void Update(string identity, byte[] device, IReadOnlyList<PairLink> tell, IReadOnlyList<PairLink> hear, IEnumerable<string> inSight, bool tellActs = true, bool hearActs = true,
        IReadOnlySet<string>? everyday = null)
    {
        lock (gate)
        {
            identity ??= string.Empty;
            if (identity.Length > 0 && myIdentity.Length > 0 && !string.Equals(identity, myIdentity, StringComparison.Ordinal))
            {
                shots.Clear();
                holds.Clear();
                things.Clear();
                outs.Clear();
                farewells.Clear();
                EndAll();
                ins.Clear();
                ForgetIntimate();
                pressesOut.Clear();
                pressesSettled.Clear();
                knowsHeard.Clear();
                lineUpHeardAt.Clear();
                animsOut.Clear();
                spotTo.Clear();
                (spotWith, spotSaid, spotChangedAt) = (string.Empty, default, LongAgo);
                heldTo.Clear();
                heldKnows.Clear();
                (heldSaid, heldOn, heldChangedAt) = (default, false, LongAgo);
                session = NewSession();
                nextSerial = 1;
                nextThingSerial = ThingStart();
            }

            if (identity.Length > 0)
                myIdentity = identity;
            deviceSecret = device;
            around = new List<string>(inSight);
            if (myIdentity.Length == 0)
                return;

            if (this.tellActs && !tellActs)
            {
                foreach (var hold in holds)
                    Mark(hold, urgent: true);
                foreach (var thing in things)
                    Mark(thing, urgent: true);
                if (holds.Count > 0 || things.Count > 0)
                    Kick();
                holds.Clear();
                things.Clear();
                shots.Clear();
            }

            if (this.hearActs && !hearActs)
                EndAll();
            (this.tellActs, this.hearActs) = (tellActs, hearActs);

            List<string>? gone = null;
            foreach (var (known, state) in outs)
            {
                if (!Has(tell, known, state.LinkSecret))
                    (gone ??= []).Add(known);
            }

            foreach (var known in gone ?? [])
            {
                if (outs[known].HadHolds && farewells.Count < 16)
                    farewells.Add(outs[known]);
                outs.Remove(known);

                if (known == intimateWith)
                    ForgetIntimate();
            }

            foreach (var link in tell)
            {
                if (outs.ContainsKey(link.Identity) || link.SecretBytes() is not { } secret)
                    continue;

                // Out of sight for a blink only: a last word still waiting would empty the box that is written now.
                var address = PairCrypto.LiveAddress(secret, myIdentity);
                farewells.RemoveAll(state => state.Address == address);
                outs[link.Identity] = new Out { Identity = link.Identity, LinkSecret = link.Secret, Secret = secret, Address = address };
            }

            // Somebody with whom nothing for adults goes (any more): what is in their box of it is taken out at once.
            foreach (var (known, state) in outs)
            {
                var plain = everyday?.Contains(known) == true;
                if (state.Everyday == plain)
                    continue;

                (state.Everyday, state.Dirty, state.Urgent) = (plain, true, true);

                // Nobody says anything of the line-up with them from now on, so what was said last would stay in their box and be written again every second. With both agreed again it is news by itself.
                if (plain)
                    state.LineUpSays = state.LineUpNews = false;
                Kick();
            }

            gone = null;
            foreach (var (known, state) in ins)
            {
                if (!Has(hear, known, state.LinkSecret))
                    (gone ??= []).Add(known);
            }

            foreach (var known in gone ?? [])
            {
                End(known, ins[known]);
                ins.Remove(known);
            }

            var came = false;
            foreach (var link in hear)
            {
                if (ins.ContainsKey(link.Identity) || link.SecretBytes() is not { } secret)
                    continue;

                ins[link.Identity] = new In { LinkSecret = link.Secret, Secret = secret, Address = PairCrypto.LiveAddress(secret, link.Identity) };
                came = true;
            }

            // Whoever came into sight is not in the question that is held now, and would not be heard for as long as that is.
            if (came && holding is { } held)
            {
                holding = null;
                _ = held.CancelAsync();
            }

            if (farewells.Count > 0)
                Kick();
        }
    }

    private static bool Has(IReadOnlyList<PairLink> links, string identity, string secret)
    {
        foreach (var link in links)
        {
            if (link.Identity == identity && string.Equals(link.Secret, secret, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary> One of the user's hands did this: a pet or a slap, or a hold as it begins. </summary>
    public void Did(in LiveOut act)
    {
        lock (gate)
        {
            if (!tellActs || myIdentity.Length == 0 || string.IsNullOrEmpty(act.Target))
                return;

            var sent = new Sent
            {
                Serial = nextSerial++, Local = act.Local, Right = act.Right, Foot = act.Foot, Kind = ActKinds.Played(act.Kind), Target = act.Target, Place = PairCrypto.PlaceTag(act.Place),
                On = act.On, Way = act.Way, Strength = act.Strength, Pull = act.Pull, Watched = act.Watched, Adult = act.Adult, Strokes = act.Strokes, At = ticks(),
            };

            if (sent.Kind == ActKind.Hold)
            {
                var (right, foot) = (act.Right, act.Foot);
                holds.RemoveAll(h => h.Right == right && h.Foot == foot);
                if (holds.Count >= MaxHolds)
                    holds.RemoveAt(0);
                holds.Add(sent);
            }
            else
            {
                if (shots.Count >= MaxShots)
                    shots.RemoveAt(0);
                shots.Add(sent);
            }

            Mark(sent, urgent: true);
            Kick();
        }
    }

    /// <summary> A hold goes on: the hand is here on the skin now, and pulls like this. </summary>
    public void HoldOn(int local, bool right, Vector2 on, Vector3 pull, string? place = null, bool? adult = null)
    {
        lock (gate)
        {
            foreach (var hold in holds)
            {
                if (hold.Local != local || hold.Right != right)
                    continue;

                var tag = string.IsNullOrEmpty(place) ? hold.Place : PairCrypto.PlaceTag(place);
                if (hold.On == on && hold.Pull == pull && hold.Place == tag)
                    return;

                // Come to a place for adults, or away from one: whoever gets none of that hears of it at once, before and after.
                var turns = adult is { } now && now != hold.Adult;
                if (turns)
                    Mark(hold, urgent: true);
                (hold.On, hold.Pull, hold.Place, hold.Adult) = (on, pull, tag, adult ?? hold.Adult);
                Mark(hold, urgent: turns);
                if (turns)
                    Kick();
            }
        }
    }

    /// <summary> A hold is over, on a body or on a thing. </summary>
    public void LetGo(int local, bool right)
    {
        lock (gate)
        {
            var list = holds;
            var at = holds.FindIndex(h => h.Local == local && h.Right == right);
            if (at < 0)
                (list, at) = (things, things.FindIndex(t => t.Local == local && t.Right == right));
            if (at < 0)
                return;

            Mark(list[at], urgent: true);
            list.RemoveAt(at);
            Kick();
        }
    }

    /// <summary> One of the user's hands or feet is on a thing, or goes on being there: where, in the body's own terms from where it stands now.
    /// Every pair in sight hears of it; a move too small to see is not written, and one no limb could have takes it off. </summary>
    public void HoldOnThing(int local, ThingSaid said)
    {
        lock (gate)
        {
            if (!tellActs || myIdentity.Length == 0)
                return;

            var now = ticks();
            var at = things.FindIndex(t => t.Thing.Limb == said.Limb);
            if (!ThingWire.Fits(said))
            {
                if (at >= 0)
                {
                    Mark(things[at], urgent: true);
                    things.RemoveAt(at);
                    Kick();
                }

                return;
            }

            if (at >= 0 && things[at].Local == local)
            {
                var thing = things[at];
                thing.SaidAt = now;
                if (ThingWire.Moved(thing.Thing, said))
                {
                    thing.Thing = said;
                    Mark(thing, urgent: false);
                }

                return;
            }

            // Put somewhere new: a number of its own, so the pairs' screens put the limb there afresh.
            if (at >= 0)
                things.RemoveAt(at);
            var sent = new Sent { Serial = Math.Max(nextThingSerial++, 1u), Local = local, Right = said.Right, Foot = said.Foot, Kind = ActKind.Hold, OnThing = true, Thing = said, At = now, SaidAt = now };
            things.Add(sent);
            Mark(sent, urgent: true);
            Kick();
        }
    }

    /// <summary> Whoever is to hear of this has news waiting: the one touched, and with the owner's leave the other pairs in sight. </summary>
    private void Mark(Sent sent, bool urgent)
    {
        foreach (var state in outs.Values)
        {
            if (!Concerns(state, sent))
                continue;

            state.Dirty = true;
            state.Urgent |= urgent;
            state.ThingNews |= urgent && sent.OnThing;
        }
    }

    private static bool Concerns(Out state, Sent sent) => sent.OnThing || !(state.Everyday && sent.Adult) && (sent.Target == state.Identity || sent.Watched);

    /// <summary> One round of writing: every box that is due, and last words to pairs no longer told. </summary>
    public async Task WriteAsync(CancellationToken cancel)
    {
        if (!Carried)
            return;

        var writes = new List<Write>();
        lock (gate)
        {
            if (myIdentity.Length == 0 || deviceSecret.Length == 0)
                return;

            var now = ticks();
            shots.RemoveAll(s => now - s.At > (long)ShotKept.TotalMilliseconds);

            // A limb on a thing the engine stopped saying is there is taken off, so it lets go on pairs' screens too.
            for (var i = things.Count - 1; i >= 0; i--)
            {
                if (now - things[i].SaidAt <= (long)ThingStale.TotalMilliseconds)
                    continue;

                Mark(things[i], urgent: true);
                things.RemoveAt(i);
            }

            if (intimateWith.Length > 0 && !IntimateOn && now - intimateOverAt > (long)IntimateLastKept.TotalMilliseconds)
                ForgetIntimate();

            Refill(now);
            var low = tokens < 15;

            // The ones touched and the intimate partner first, then whoever has waited the longest: with little budget nobody is left out for their place in a list.
            var order = new List<(bool First, Out State)>(outs.Count);
            foreach (var state in outs.Values)
                order.Add((state.Identity == intimateWith || animsOut.ContainsKey(state.Identity) || holds.Exists(sent => sent.Target == state.Identity) || shots.Exists(sent => sent.Target == state.Identity), state));
            order.Sort(static (a, b) => a.First != b.First ? (a.First ? -1 : 1) : a.State.WrittenAt.CompareTo(b.State.WrittenAt));
            foreach (var (_, state) in order)
            {
                var touched = false;
                var holding = false;
                foreach (var hold in holds)
                {
                    if (!Concerns(state, hold))
                        continue;

                    holding = true;
                    touched |= hold.Target == state.Identity;
                }

                foreach (var shot in shots)
                    touched |= shot.Target == state.Identity;

                // A limb put on a thing or taken off reaches every pair in sight as soon as a touch does; moved on it, as a watcher hears a drag.
                var gap = touched || state.ThingNews ? (state.Urgent ? NewGap : DragGap) : (state.Urgent ? WatcherGap : WatcherDragGap);
                var wait = (long)gap.TotalMilliseconds * (low ? 2 : 1);

                // A pet waiting for a pair who only watches goes before it is too old for them to play: the rewrites of a limb on a thing make that come often.
                // Not when the budget runs low: then the ones touched go first.
                if (!low && state.Urgent && !touched && shots.Exists(s => Concerns(state, s)))
                    wait = Math.Min(wait, (long)(Fresh.TotalMilliseconds / 2));
                var since = now - state.WrittenAt;

                var partner = intimateWith.Length > 0 && intimateWith == state.Identity;
                var news = partner && state.IntimateNews && since >= (long)NewGap.TotalMilliseconds * (low ? 2 : 1);

                var pressWaits = state.ToolsNews && pressesOut.TryGetValue(state.Identity, out var waiting) && now - waiting.At <= ToolsWire.PressFresh;
                if (state.ToolsNews && !pressWaits)
                {
                    state.ToolsNews = false;
                    pressesSettled.Add((state.Identity, false));
                }

                var toolsNews = pressWaits && since >= (long)NewGap.TotalMilliseconds * (low ? 2 : 1);

                // Cum news is due like a press, but keeps to the budget (only the partner's goes when it runs low): a climax tells every pair in sight.
                var cumWaits = state.CumNews && now - cumChangedAt <= Cum.CumWire.Fresh;
                if (state.CumNews && !cumWaits)
                    state.CumNews = false;
                var cumDue = cumWaits && since >= (long)NewGap.TotalMilliseconds * (low ? 2 : 1);

                // A pull at their clothes, or an answer, is one word for this pair alone: due like a press.
                var pullWaits = state.PullNews && PullGoesTo(state, now);
                state.PullNews = pullWaits;
                toolsNews |= pullWaits && since >= (long)NewGap.TotalMilliseconds * (low ? 2 : 1);

                // A round with somebody else, for those who watch: its news as cum news goes, and else now and then.
                var watches = intimateWith.Length > 0 && !partner && roundTo.Contains(state.Identity);
                if (!watches)
                    state.RoundNews = false;
                var roundDue = watches && (state.RoundNews ? since >= (long)NewGap.TotalMilliseconds * (low ? 4 : 2) : since >= (long)RoundEvery.TotalMilliseconds);

                var lineUpNews = state.LineUpSays && state.LineUpNews && since >= (long)NewGap.TotalMilliseconds * (low ? 2 : 1);
                var lineUpKept = state.LineUpSays && (state.LineUpSaid.On || now - state.LineUpChangedAt < (long)IntimateLastKept.TotalMilliseconds)
                                 && since >= (long)IntimateEvery.TotalMilliseconds;

                // An animation goes on there only while they hear of it, so its word goes out with little budget too, and one that did not get there is tried again soon.
                var anim = animsOut.GetValueOrDefault(state.Identity);
                news |= lineUpNews || (anim != null && ((anim.News && since >= (long)AnimNewsGap.TotalMilliseconds) || (anim.Said != null && since >= (long)AnimEvery.TotalMilliseconds) || (anim.Lone != null && since >= (long)LoneEvery.TotalMilliseconds)));
                var due = (state.Dirty && since >= wait) || (holding && since >= (long)HoldEvery.TotalMilliseconds)
                          || (things.Count > 0 && since >= (long)ThingEvery.TotalMilliseconds)
                          || news || (partner && IntimateOn && since >= (long)IntimateEvery.TotalMilliseconds)
                          || toolsNews || cumDue || lineUpKept || roundDue;
                // Where Adjust draws the user with somebody else, for one who watches: now and then, on the same clock as a round, so with a round on no box is added. A change goes as a hold
                // that is dragged does to them, but only with half the budget left: it never takes from touches, the partner or a press.
                var spotted = SpotGoesTo(state, now);
                if (!spotted)
                    state.SpotNews = false;
                due |= spotted && (state.SpotNews || spotSaid.On) && since >= (long)(state.SpotNews && tokens - writes.Count >= BudgetMost / 2 ? WatcherDragGap : RoundEvery).TotalMilliseconds;

                // What the user holds: its news as a watcher hears of a round, and else seldom, as it goes on by itself there. That it is over, or what had no room, is tried again sooner.
                var held = HeldGoesTo(state, now);
                if (!held)
                    state.HeldNews = state.HeldLeft = false;
                due |= held && (state.HeldNews ? since >= (long)NewGap.TotalMilliseconds * (low ? 4 : 2) : since >= (long)(state.HeldLeft || !heldOn ? RoundEvery : HeldEvery).TotalMilliseconds);

                var retry = pressWaits || pullWaits || cumWaits || anim != null || (watches && (state.RoundNews || !IntimateOn)) ? PressRetryAfter : RetryAfter;
                if (!due || now - state.FailedAt < (long)retry.TotalMilliseconds || (tokens - writes.Count < 5 && !(touched && state.Urgent) && !news && !toolsNews && !(partner && cumDue)))
                    continue;

                writes.Add(new Write(state, Seal(state, now, out var note), PairCrypto.WriteToken(deviceSecret, state.Address), false, state.Urgent, holding || things.Count > 0,
                    (partner && state.IntimateNews) || (state.LineUpSays && state.LineUpNews), pressWaits, cumWaits, state.ThingNews, note, anim, state.RoundNews));
                writes[^1] = writes[^1] with { HadSpot = state.SpotNews, HadHeld = state.HeldNews, Held = state.HeldSays, HadPull = pullWaits };
                state.SpotNews = state.HeldNews = state.PullNews = false;
                state.Dirty = state.Urgent = state.ToolsNews = state.CumNews = state.ThingNews = state.RoundNews = false;
                if (partner)
                    state.IntimateNews = false;
                state.LineUpNews = false;
                if (anim != null)
                    anim.News = false;
            }

            foreach (var state in farewells)
                writes.Add(new Write(state, Seal(state, now, out var last, nothing: true), PairCrypto.WriteToken(deviceSecret, state.Address), true, true, false, false, false, false, false, last));
            farewells.Clear();
        }

        // One box to a pair, so in what order they get there says nothing: a few at a time, or with many in sight a pet made meanwhile waits for all of them.
        var each = new List<Task>(WritesAtOnce);
        foreach (var write in writes)
        {
            if (write.Farewell)
                continue;

            each.Add(PutAsync(write, cancel));
            if (each.Count < WritesAtOnce)
                continue;

            await Task.WhenAll(each).ConfigureAwait(false);
            each.Clear();
        }

        await Task.WhenAll(each).ConfigureAwait(false);
        foreach (var write in writes)
        {
            if (write.Farewell)
                await PutAsync(write, cancel).ConfigureAwait(false);
        }
    }

    /// <summary> At most this many boxes are on their way at once. </summary>
    private const int WritesAtOnce = 8;

    /// <summary> One sealed box to put: whose, its bytes and token, whether it is the last word to them, and what news it has in it. </summary>
    private readonly record struct Write(Out State, byte[] Blob, string Token, bool Farewell, bool WasUrgent, bool HasHolds, bool HadNews, bool HadPress, bool HadCum, bool HadThing, BoxNote Note,
        AnimOut? HadAnim = null, bool HadRound = false)
    {
        /// <summary> It had news of where Adjust draws the user, for one who watches. </summary>
        public bool HadSpot { get; init; }

        /// <summary> It had news of what the user holds. </summary>
        public bool HadHeld { get; init; }
        public HeldWord Held { get; init; }

        /// <summary> It had a pull at their clothes, or an answer to one. </summary>
        public bool HadPull { get; init; }
    }

    /// <summary> Puts one sealed box where its pair looks for it, if the budget has room, and notes how that went: what did not get there stays news. </summary>
    private async Task PutAsync(Write write, CancellationToken cancel)
    {
        var (state, blob, token, farewell, wasUrgent, hasHolds, hadNews, hadPress, hadCum, hadThing, note, hadAnim, hadRound) = write;
        bool may;
        long sent;
        lock (gate)
            (may, sent) = (Take(), ticks());

        var result = may ? await mailbox.PutAsync(MailKind.Live, state.Address, blob, token, cancel).ConfigureAwait(false) : PutResult.Unreachable;
        lock (gate)
        {
            if (result == PutResult.Stored)
            {
                state.WrittenAt = ticks();
                state.HadHolds = hasHolds;
                state.FailedAt = LongAgo;
                state.Notes.Take(note, state.WrittenAt);
                if (write.Held == HeldWord.Holds)
                    heldKnows.Add(state.Identity);
                else if (write.Held == HeldWord.Over && state.WrittenAt - heldChangedAt >= (long)SpotLastKept.TotalMilliseconds)
                    heldKnows.Remove(state.Identity); // Not with the first: the next box may be there before they read it.
                Timed(state.WrittenAt - sent);

                // They have a box without it now, unless there is something to say again since.
                if (hadAnim is { Empty: true, News: false } && animsOut.GetValueOrDefault(state.Identity) == hadAnim)
                    animsOut.Remove(state.Identity);
                if (hadPress && !state.ToolsNews)
                    pressesSettled.Add((state.Identity, true));
            }
            else if (!farewell)
            {
                state.Dirty = true;
                state.Urgent |= wasUrgent;
                state.ThingNews |= hadThing;
                state.IntimateNews |= hadNews;
                state.LineUpNews |= hadNews && state.LineUpSays;
                state.ToolsNews |= hadPress;
                state.CumNews |= hadCum;
                state.RoundNews |= hadRound;
                state.SpotNews |= write.HadSpot;
                state.HeldNews |= write.HadHeld;
                state.PullNews |= write.HadPull;
                if (hadAnim != null)
                    hadAnim.News = true;
                if (may)
                    state.FailedAt = ticks();
            }
        }
    }

    /// <summary> Whose body a hand is on, as the one who reads the box sees it. </summary>
    private static BoxParts PartOf(string target, string reader, string writer) => target == reader ? BoxParts.OnReader : target == writer ? BoxParts.OnSelf : BoxParts.OnOthers;

    /// <summary> The box for one pair as it stands: what concerns them of the last pets and of the holds that go on. <paramref name="note"/>: what of that is in it. </summary>
    private byte[] Seal(Out state, long now, out BoxNote note, bool nothing = false)
    {
        BoxParts had = 0, held = 0, adult = 0, left = 0;
        Span<byte> plain = stackalloc byte[PairCrypto.LiveBytes];
        plain.Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(plain, session);
        BinaryPrimitives.WriteInt64LittleEndian(plain[8..], wallClock());
        var count = 0;

        // In a last word too: the hold or the limb is over there, and an animation is not.
        var animated = animsOut.TryGetValue(state.Identity, out var anim) && anim.Said != null ? 1 : 0;
        if (animated > 0)
        {
            AnimWire.Write(plain.Slice(HeaderBytes, RecordBytes), anim!.Said!.Value, now + (long)trip);
            count++;
            had |= anim.Said is { Plays: not 0 } or { Asks: not 0 } ? BoxParts.Anim : 0;
            if (anim.Said is { Plays: not 0 and var number, Host: { } host } && host != LineUpOffset.Zero)
            {
                HostWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), number, host);
                count++;
                animated++;
            }
        }

        if (anim?.Lone is { } lone)
        {
            var record = plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes);
            if (lone.Duo is { } two)
                DuoWire.Write(record, lone, two, now + (long)trip);
            else
                LoneWire.Write(record, lone, now + (long)trip);
            count++;
            animated++;
            had |= BoxParts.Anim;
        }

        if (!nothing)
        {
            var intimate = !state.Everyday && intimateWith.Length > 0 && intimateWith == state.Identity;

            var pressed = pressesOut.TryGetValue(state.Identity, out var press);
            var pressRecord = pressed && !intimate && now - press.At <= ToolsWire.PressFresh;

            // Further off than an Entwine before 1.8.1 reads, a second word for that one goes behind it.
            var lineUp = state.LineUpSays;
            var lineUpOlder = lineUp ? LineUpWire.ForOlder(state.LineUpSaid) : null;
            var lineUps = lineUp ? lineUpOlder != null ? 2 : 1 : 0;
            var cumRecord = !state.Everyday && now - cumChangedAt <= Cum.CumWire.Fresh;
            var round = !state.Everyday && !intimate && intimateWith.Length > 0 && roundTo.Contains(state.Identity);
            var last = MaxRecords - (intimate || round ? 1 : 0) - lineUps - (pressRecord ? 1 : 0) - (cumRecord ? 1 : 0);
            var pullRecord = PullGoesTo(state, now);
            if (pullRecord)
                last--;
            var spotRecord = SpotGoesTo(state, now);
            if (spotRecord)
                last--;
            // What the user holds takes a pet's place, never that of a limb: it is said again anyway.
            var limbs = Math.Min(things.Count, 4) + animated;
            foreach (var hold in holds)
                limbs += Concerns(state, hold) ? 1 : 0;
            var heldGoes = HeldGoesTo(state, now);
            var heldRecord = heldGoes && limbs < last;
            state.HeldLeft = heldGoes && !heldRecord;
            state.HeldSays = !heldRecord ? HeldWord.None : heldOn ? HeldWord.Holds : HeldWord.Over;
            if (heldRecord)
                last--;
            var room = last - Math.Min(things.Count, 4);
            var tooMany = animated - room;
            foreach (var list in (ReadOnlySpan<List<Sent>>)[shots, holds])
            {
                foreach (var sent in list)
                {
                    if (Concerns(state, sent))
                        tooMany++;
                }
            }

            foreach (var list in (ReadOnlySpan<List<Sent>>)[shots, holds])
            {
                foreach (var sent in list)
                {
                    var part = PartOf(sent.Target, state.Identity, myIdentity);
                    if (!Concerns(state, sent) || count >= room)
                    {
                        left |= Concerns(state, sent) ? part : 0;
                        continue;
                    }

                    if (tooMany > 0 && ReferenceEquals(list, shots))
                    {
                        tooMany--;
                        left |= part;
                        continue;
                    }

                    had |= part;
                    held |= sent.Kind == ActKind.Hold ? part : 0;
                    adult |= sent.Adult ? part : 0;
                    var record = plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes);
                    BinaryPrimitives.WriteUInt32LittleEndian(record, sent.Serial);
                    record[4] = (byte)((byte)sent.Kind | (sent.Foot ? FootKind : 0));
                    record[5] = (byte)(sent.Right ? 1 : 0);
                    BinaryPrimitives.WriteUInt32LittleEndian(record[6..], sent.Target == state.Identity ? 0u : PairCrypto.TargetTag(state.Secret, sent.Target));
                    BinaryPrimitives.WriteUInt32LittleEndian(record[10..], sent.Place);
                    BinaryPrimitives.WriteInt16LittleEndian(record[14..], Short(sent.On.X, 100_000f));
                    BinaryPrimitives.WriteInt16LittleEndian(record[16..], Short(sent.On.Y, 100_000f));
                    record[18] = (byte)Math.Clamp((int)MathF.Round((float.IsFinite(sent.Strength) ? sent.Strength : 0f) * 255f), 0, 255);
                    record[19] = (byte)(sbyte)Math.Clamp((int)MathF.Round((float.IsFinite(sent.Way.X) ? sent.Way.X : 0f) * 127f), -127, 127);
                    record[20] = (byte)(sbyte)Math.Clamp((int)MathF.Round((float.IsFinite(sent.Way.Y) ? sent.Way.Y : 0f) * 127f), -127, 127);
                    BinaryPrimitives.WriteInt16LittleEndian(record[21..], Short(sent.Pull.X, 10_000f));
                    BinaryPrimitives.WriteInt16LittleEndian(record[23..], Short(sent.Pull.Y, 10_000f));
                    BinaryPrimitives.WriteInt16LittleEndian(record[25..], Short(sent.Pull.Z, 10_000f));
                    BinaryPrimitives.WriteUInt16LittleEndian(record[27..], (ushort)Math.Clamp(now - sent.At, 0, ushort.MaxValue));

                    record[29] = (byte)Math.Clamp(sent.Strokes, 0, byte.MaxValue);
                    count++;
                }
            }

            // Limbs on things go to every pair in sight and never give way to pets: one left out would come off there.
            foreach (var thing in things)
            {
                if (count >= last)
                {
                    left |= BoxParts.OnThings;
                    break;
                }

                ThingWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), thing.Thing with { Serial = thing.Serial });
                count++;
                had |= BoxParts.OnThings;
            }

            if (round)
            {
                var told = intimateFlow;
                if (told.HasClimax)
                    told = told with { ClimaxIn = (int)Math.Clamp(told.ClimaxIn - (now - intimateAt), -3_600_000, 60_000) };
                // What is picked as it is: a partner from before 1.8 is told "none" for Outside, those who watch never are from before.
                RoundWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), intimateSays, told with { Socket = roundPick }, roundHas,
                    intimateWith == Nobody ? 0u : PairCrypto.TargetTag(state.Secret, intimateWith));
                count++;
                had |= IntimateOn ? BoxParts.Intimate : 0;
            }

            if (intimate)
            {
                var flow = intimateFlow with { KnowsSync = ToolsWire.ThisBuild.HasFlag(ToolsWire.Knows.Sync), KnowsLineUp = ToolsWire.ThisBuild.HasFlag(ToolsWire.Knows.LineUp), KnowsMorePaces = true, KnowsFinish = true };
                if (flow.HasClimax)
                    flow = flow with { ClimaxIn = (int)Math.Clamp(flow.ClimaxIn - (now - intimateAt), -3_600_000, 60_000) };

                if (pressed)
                    flow = flow with { SyncNumber = press.Number, SyncAgo = (int)Math.Clamp(now - press.At, 0, ushort.MaxValue) };

                IntimateWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), intimateSays, flow, default);
                count++;

                // The last press stays in this record for as long as the mode is on: it is news only while they would act on it.
                had |= (IntimateOn ? BoxParts.Intimate : 0) | (pressed && now - press.At <= ToolsWire.PressFresh ? BoxParts.Sync : 0);
            }

            if (spotRecord)
            {
                SpotWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), spotSaid, spotWith == Nobody ? 0u : PairCrypto.TargetTag(state.Secret, spotWith));
                count++;
            }

            if (heldRecord)
            {
                Cum.HeldWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), heldSaid);
                count++;
            }

            if (lineUp)
            {
                LineUpWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), state.LineUpSaid);
                count++;
                had |= state.LineUpSaid.On ? BoxParts.Adjust : 0;
            }

            if (lineUpOlder is { } older)
            {
                LineUpWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), older);
                count++;
            }

            if (pressRecord)
            {
                ToolsWire.WritePress(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), press.Number, (int)(now - press.At), ToolsWire.ThisBuild);
                count++;
                had |= BoxParts.Sync;
            }

            if (pullRecord)
            {
                // Said for as long as it is fresh: the pull and the answer each on its own.
                var pull = pullsOut[state.Identity];
                var (asks, answers) = (now - pull.At <= PullWire.Fresh, now - pull.AnsweredAt <= PullWire.Fresh);
                PullWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), new PullSaid(asks ? pull.Number : (byte)0, pull.Piece, pull.Off, asks ? (int)(now - pull.At) : 0,
                    answers ? pull.Answers : (byte)0, answers ? pull.Answer : PullAnswer.None));
                count++;
            }

            if (cumRecord)
            {
                Cum.CumWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), cumNews with { MsAgo = (int)Math.Clamp(now - cumEventAt, 0, int.MaxValue) });
                count++;
                had |= BoxParts.Cum;
            }
        }

        // Of several hands alike one in the box is enough to say it is there: what gives way is a pet of a moment ago.
        note = new BoxNote(had, held, adult, left & ~had);
        plain[16] = (byte)count;

        // That something for adults is on here is nothing for somebody with whom nothing for adults goes.
        ToolsWire.WriteTail(plain, state.Everyday ? Knows & ~ToolsWire.Knows.Pauses : Knows);
        return PairCrypto.SealLive(state.Secret, myIdentity, state.Address, plain);
    }

    private static short Short(float value, float perUnit)
        => float.IsFinite(value) ? (short)Math.Clamp((int)MathF.Round(value * perUnit), short.MinValue, short.MaxValue) : (short)0;

    private bool IntimateOn => (intimateSays & IntimateWire.Says.On) != 0;

    /// <summary> Intimate mode as this screen has it right now, for the pair it is on with. </summary>
    public bool SayIntimate(string with, IntimateWire.Says says, in IntimateShared flow, bool news)
    {
        lock (gate)
        {
            Out? state = null;
            if (myIdentity.Length == 0 || string.IsNullOrEmpty(with) || (with != Nobody && !outs.TryGetValue(with, out state)))
            {
                if (intimateWith.Length > 0)
                    ForgetIntimate();
                return false;
            }

            var now = ticks();
            var same = intimateWith == with;

            // What the partner changed is taken in without being news for them: for those who watch it is.
            var other = same && IntimateOn && (says & IntimateWire.Says.On) != 0 && (flow.Rev != intimateFlow.Rev || flow.HasClimax != intimateFlow.HasClimax || flow.Step != intimateFlow.Step
                || flow.Socket != intimateFlow.Socket || flow.SocketRev != intimateFlow.SocketRev || flow.PullOut != intimateFlow.PullOut || flow.Aim != intimateFlow.Aim);
            if (other)
                RoundNews();
            if ((says & IntimateWire.Says.On) != 0)
            {
                news |= !same || !IntimateOn;
                // Whoever it was with until now gets a box without it right away.
                if (!same && outs.TryGetValue(intimateWith, out var left))
                    left.Dirty = true;
                if (!same)
                    ForgetIntimate();
                (intimateWith, intimateSays, intimateFlow, intimateAt, intimateOverAt) = (with, says, flow, now, LongAgo);
            }
            else if (same && IntimateOn)
            {
                (intimateSays, intimateFlow, intimateAt, intimateOverAt) = (says, flow, now, now);
                news = true;
            }
            else
            {
                if (!same && intimateWith.Length > 0)
                    ForgetIntimate();
                return true;
            }

            if (news)
            {
                if (state != null)
                    state.IntimateNews = true;
                RoundNews();
                Kick();
            }

            return true;
        }
    }

    /// <summary> Something of the round changed, for everybody who watches it. With the gate held. </summary>
    private void RoundNews()
    {
        foreach (var who in roundTo)
        {
            if (outs.TryGetValue(who, out var watcher))
                watcher.RoundNews = true;
        }

        if (roundTo.Count > 0)
            Kick();
    }

    /// <summary> Every frame after <see cref="SayIntimate"/>: which pairs in sight watch the user's round with somebody else, and what only this screen knows of it. Null for nobody. </summary>
    public void SayRound(List<string>? watchers, RoundWire.Has has, SocketPick pick = SocketPick.None)
    {
        lock (gate)
        {
            if (watchers == null || watchers.Count == 0)
            {
                // Over a moment ago: whoever watched still gets the word that it is.
                if (intimateWith.Length == 0 || IntimateOn)
                    roundTo.Clear();
                return;
            }

            var (news, kick) = ((has != roundHas || pick != roundPick) && intimateWith.Length > 0, false);
            (roundHas, roundPick) = (has, pick);
            foreach (var who in watchers)
            {
                if (roundTo.Add(who) && outs.TryGetValue(who, out var came))
                    came.RoundNews = kick = true;
            }

            if (roundTo.Count != watchers.Count)
                roundTo.RemoveWhere(who => !watchers.Contains(who));
            if (news)
                RoundNews();
            else if (kick)
                Kick();
        }
    }

    /// <summary> What pairs said of rounds of theirs with somebody else since the last call. </summary>
    public void TakeRounds(List<RoundIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (identity, state) in ins)
            {
                if (!state.RoundHas)
                    continue;

                state.RoundHas = false;
                var age = state.RoundAge + Math.Max(now - state.RoundSeenAt, 0);
                if (age <= (long)RoundFresh.TotalMilliseconds)
                    into.Add(new RoundIn(identity, state.RoundSays, state.RoundFlow, state.RoundFlags, Named(state, state.RoundTag), (int)age));
            }
        }
    }

    /// <summary> Nothing of intimate mode is said to anybody and nothing a pair said of it is kept: as with its sharing switched off. </summary>
    public void NoIntimate()
    {
        lock (gate)
        {
            // Those who watched a round that was on are told that it is over, and it is forgotten once that word had its time (WriteAsync).
            if (intimateWith.Length > 0 && IntimateOn && roundTo.Count > 0)
            {
                var now = ticks();
                (intimateSays, intimateAt, intimateOverAt) = (IntimateWire.Says.None, now, now);
                if (outs.TryGetValue(intimateWith, out var partner))
                    partner.IntimateNews = true;
                RoundNews();
            }
            else if (IntimateOn || roundTo.Count == 0)
            {
                ForgetIntimate();
            }

            foreach (var state in ins.Values)
                state.HasIntimate = false;
        }
    }

    private void ForgetIntimate()
    {
        intimateWith = string.Empty;
        intimateSays = IntimateWire.Says.None;
        intimateFlow = default;
        intimateOverAt = LongAgo;
        roundTo.Clear();
        foreach (var state in outs.Values)
            state.IntimateNews = state.RoundNews = false;
    }

    /// <summary> What the partner's screen said of intimate mode since the last call, if anything. </summary>
    public bool TakeIntimate(out IntimateIn heard)
    {
        lock (gate)
        {
            heard = default;
            if (intimateWith.Length == 0 || !IntimateOn || !outs.ContainsKey(intimateWith) || !ins.TryGetValue(intimateWith, out var state) || !state.HasIntimate)
                return false;

            state.HasIntimate = false;
            var age = state.IntimateAge + Math.Max(ticks() - state.IntimateSeenAt, 0);
            if (age > (long)IntimateFresh.TotalMilliseconds)
                return false;

            heard = new IntimateIn(intimateWith, state.IntimateSays, state.IntimateFlow, (int)age, string.CompareOrdinal(intimateWith, myIdentity) < 0);
            return true;
        }
    }

    /// <summary> What a pair's Entwine knows of Sync and Line up, from the newest box of theirs read this session: nothing from a plugin from before. </summary>
    public ToolsWire.Knows? KnowsOf(string pair)
    {
        lock (gate)
            return knowsHeard.TryGetValue(pair, out var knows) ? knows : null;
    }

    /// <summary> True when this pair's screen said anything of the line-up with the user no longer than this many milliseconds ago. </summary>
    public bool HeardLineUpWithin(string pair, long milliseconds)
    {
        lock (gate)
            return lineUpHeardAt.TryGetValue(pair, out var at) && ticks() - at <= milliseconds;
    }

    /// <summary> The presses of Sync since the last call that went into a pair's box (true) or were dropped as too old first (false). </summary>
    public void TakeSettledPresses(List<(string Pair, bool Went)> into)
    {
        lock (gate)
        {
            into.AddRange(pressesSettled);
            pressesSettled.Clear();
        }
    }

    /// <summary> The user pressed Sync for this pair this many milliseconds ago. </summary>
    public bool SayPress(string pair, byte number, int msAgo)
    {
        lock (gate)
        {
            if (myIdentity.Length == 0 || number == 0 || !outs.TryGetValue(pair, out var state))
                return false;

            pressesOut[pair] = (number, ticks() - Math.Max(msAgo, 0));
            state.ToolsNews = true;
            Kick();
            return true;
        }
    }

    /// <summary> Every pair's last press of Sync read since the last call, each once: from every pair heard, whatever the mode on either screen. </summary>
    public void TakePresses(List<PressIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (identity, state) in ins)
            {
                if (!state.PressNew && !state.PressFirst)
                    continue;

                var age = state.PressNew ? Math.Clamp(state.PressAge + Math.Max(now - state.PressSeenAt, 0), 0, int.MaxValue) : 0;
                into.Add(new PressIn(identity, state.PressNew ? state.PressNumber : (byte)0, (int)age, state.PressFirst));
                (state.PressNew, state.PressFirst) = (false, false);
            }
        }
    }

    /// <summary> The press in one record of a newer box: kept to be taken when its number is not the one taken last. </summary>
    private static void ReadPress(In state, ReadOnlySpan<byte> record, int age, long now)
    {
        if (!ToolsWire.TryReadPress(record, out var number, out var msAgo, out _) || number == 0 || number == state.PressNumber)
            return;

        (state.PressNumber, state.PressNew, state.PressAge, state.PressSeenAt) = (number, true, (long)age + msAgo, now);
    }

    /// <summary> The user pulled at this pair's clothes just now: it goes into their next box, and no one else's. </summary>
    public bool SayPull(string pair, byte number, Piece piece, bool off)
    {
        lock (gate)
        {
            if (myIdentity.Length == 0 || number == 0 || !outs.TryGetValue(pair, out var state) || state.Everyday)
                return false;

            var was = pullsOut.GetValueOrDefault(pair, (0, default, false, LongAgo, 0, PullAnswer.None, LongAgo));
            pullsOut[pair] = (number, piece, off, ticks(), was.Answers, was.Answer, was.AnsweredAt);
            state.PullNews = true;
            Kick();
            return true;
        }
    }

    /// <summary> What the user's Entwine says to a pull of this pair, by its number. </summary>
    public void SayPullAnswer(string pair, byte number, PullAnswer answer)
    {
        lock (gate)
        {
            if (number == 0 || answer == PullAnswer.None || !outs.TryGetValue(pair, out var state) || state.Everyday)
                return;

            var was = pullsOut.GetValueOrDefault(pair, (0, default, false, LongAgo, 0, PullAnswer.None, LongAgo));
            pullsOut[pair] = (was.Number, was.Piece, was.Off, was.At, number, answer, ticks());
            state.PullNews = true;
            Kick();
        }
    }

    private bool PullGoesTo(Out state, long now)
        => !state.Everyday && pullsOut.TryGetValue(state.Identity, out var pull) && now - Math.Max(pull.At, pull.AnsweredAt) <= PullWire.Fresh;

    /// <summary> What is new of pulls and answers since the last call, each once. One that took too long to get here is about a moment that is over, and is left. </summary>
    public void TakePulls(List<PullIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (identity, state) in ins)
            {
                if (!state.PullHas)
                    continue;

                state.PullHas = false;
                var said = state.Pull;
                if (said.Number != 0 && said.Number != state.PullTaken)
                {
                    state.PullTaken = said.Number;
                    if (state.PullAge + said.MsAgo + Math.Max(now - state.PullSeenAt, 0) <= PullWire.Fresh)
                        into.Add(new PullIn(identity, said.Number, said.Piece, said.Off, PullAnswer.None));
                }

                if (said.Answers == 0 || (said.Answers, said.Answer) == (state.PullAnswerTaken, state.PullAnswered))
                    continue;

                (state.PullAnswerTaken, state.PullAnswered) = (said.Answers, said.Answer);
                into.Add(new PullIn(identity, said.Answers, default, false, said.Answer));
            }
        }
    }

    /// <summary> The user's newest cum news (a shot, a push out, a climax's seed, a clean): it goes into every pair's box for CumWire.Fresh. </summary>
    public bool SayCum(in Cum.CumNews news)
    {
        lock (gate)
        {
            if (myIdentity.Length == 0)
                return false;

            var now = ticks();
            (cumNews, cumEventAt, cumChangedAt) = (news, now - Math.Max(news.MsAgo, 0), now);
            foreach (var state in outs.Values)
                state.CumNews = !state.Everyday;
            Kick();
            return true;
        }
    }

    /// <summary> What pairs' cum records said that is new since the last call: a new event, or a clean. The first record of a pair's session only says what their clean count is. </summary>
    public void TakeCum(List<CumIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (identity, state) in ins)
            {
                if (!state.CumHas)
                    continue;

                state.CumHas = false;
                var news = state.CumHeard;
                var shot = news.Serial != 0 && news.Serial != state.CumSerialTaken;
                var clean = state.CumCleansKnown && news.Cleans != state.CumCleansTaken;
                (state.CumSerialTaken, state.CumCleansTaken, state.CumCleansKnown) = (news.Serial, news.Cleans, true);
                if (shot || clean)
                    into.Add(new CumIn(identity, news, (int)Math.Clamp(state.CumAge + Math.Max(now - state.CumSeenAt, 0), 0, int.MaxValue), shot, clean));
            }
        }
    }

    /// <summary> The line-up with this pair as this screen has it right now: its record goes into their box. </summary>
    public bool SayLineUp(string with, LineUpShared? said, bool news)
    {
        lock (gate)
        {
            if (myIdentity.Length == 0 || string.IsNullOrEmpty(with) || !outs.TryGetValue(with, out var state))
                return false;

            if (said is not { } line)
            {
                state.LineUpSays = state.LineUpNews = false;
                return true;
            }

            news |= !state.LineUpSays || line with { Heard = 0 } != state.LineUpSaid with { Heard = 0 };
            (state.LineUpSays, state.LineUpSaid) = (true, line);
            if (news)
            {
                state.LineUpNews = true;
                state.LineUpChangedAt = ticks();
                Kick();
            }

            return true;
        }
    }

    /// <summary> What pairs' screens said of the line-up with the user since the last call. </summary>
    public void TakeLineUps(List<LineUpIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (identity, state) in ins)
            {
                if (!state.HasLineUp)
                    continue;

                state.HasLineUp = false;
                var age = state.LineUpAge + Math.Max(now - state.LineUpSeenAt, 0);
                if (age <= (long)IntimateFresh.TotalMilliseconds)
                {
                    var said = state.LineUp with { From = RunOf(state.Session), HeardYou = state.LineUp.Heard == RunOf(session) };
                    into.Add(new LineUpIn(identity, said, (int)age, string.CompareOrdinal(identity, myIdentity) < 0));
                }
            }
        }
    }

    /// <summary> Every frame after <see cref="SayLineUp"/>: where Adjust draws the user's own body with this one, for the pairs in sight who are not in it. With nothing that is on it is over:
    /// whoever watched is still told so, and then it is forgotten. That nobody watches for a moment, as while their setup comes anew, ends nothing. </summary>
    public void SaySpot(List<string>? watchers, string with, in SpotSaid said)
    {
        lock (gate)
        {
            var now = ticks();
            if (myIdentity.Length == 0 || watchers == null || string.IsNullOrEmpty(with) || !said.On)
            {
                if (spotWith.Length == 0)
                    return;

                if (spotSaid.On)
                {
                    (spotSaid, spotChangedAt) = (spotSaid with { On = false }, now);
                    SpotNews();
                }
                else if (now - spotChangedAt >= (long)SpotLastKept.TotalMilliseconds)
                {
                    spotWith = string.Empty;
                    spotTo.Clear();
                }

                return;
            }

            // With somebody else now is news for everybody who watches, as another offset is.
            var news = with != spotWith || said != spotSaid;
            (spotWith, spotSaid) = (with, said);
            var kick = false;
            foreach (var who in watchers)
            {
                if (spotTo.Add(who) && outs.TryGetValue(who, out var came))
                    came.SpotNews = kick = true;
            }

            if (spotTo.Count != watchers.Count)
                spotTo.RemoveWhere(who => !watchers.Contains(who));
            if (news)
            {
                spotChangedAt = now;
                SpotNews();
            }
            else if (kick)
            {
                Kick();
            }
        }
    }

    /// <summary> Where Adjust draws the user changed, for everybody who watches it. With the gate held. </summary>
    private void SpotNews()
    {
        foreach (var who in spotTo)
        {
            if (outs.TryGetValue(who, out var watcher))
                watcher.SpotNews = true;
        }

        if (spotTo.Count > 0)
            Kick();
    }

    /// <summary> This pair's box says where Adjust draws the user with somebody else: they watch it, and it is on or was until a moment ago. With the gate held. </summary>
    private bool SpotGoesTo(Out state, long now)
        => !state.Everyday && spotWith.Length > 0 && state.Identity != spotWith && spotTo.Contains(state.Identity) && (spotSaid.On || now - spotChangedAt < (long)SpotLastKept.TotalMilliseconds);

    /// <summary> Every frame: what the user's own body holds, for the pairs in sight who hear of it. With nothing it is over, and whoever was told is told so. </summary>
    public void SayHeld(List<string>? to, in Cum.HeldSaid said, bool news)
    {
        lock (gate)
        {
            var now = ticks();
            if (myIdentity.Length == 0 || to == null || said.Nothing)
            {
                if (heldOn)
                {
                    (heldSaid, heldOn, heldChangedAt) = (default, false, now);
                    HeldNews(heldKnows);
                    heldTo.Clear();
                }
                else if (heldKnows.Count > 0 && now - heldChangedAt >= (long)HeldFresh.TotalMilliseconds)
                {
                    // Whoever did not hear it by now has forgotten it.
                    heldKnows.Clear();
                }

                return;
            }

            news |= !heldOn;
            (heldSaid, heldOn) = (said, true);
            var kick = false;
            foreach (var who in to)
            {
                if (heldTo.Add(who) && outs.TryGetValue(who, out var came))
                    came.HeldNews = kick = true;
            }

            if (heldTo.Count != to.Count)
                heldTo.RemoveWhere(who => !to.Contains(who));
            if (news)
            {
                heldChangedAt = now;
                HeldNews(heldTo);
            }
            else if (kick)
            {
                Kick();
            }
        }
    }

    /// <summary> What the user holds changed, for these. With the gate held. </summary>
    private void HeldNews(HashSet<string> to)
    {
        foreach (var who in to)
        {
            if (outs.TryGetValue(who, out var state))
                state.HeldNews = true;
        }

        if (to.Count > 0)
            Kick();
    }

    /// <summary> This pair's box says what the user holds; or that it is over, until one that says so got to whoever was told. With the gate held. </summary>
    private bool HeldGoesTo(Out state, long now)
        => !state.Everyday && (heldOn ? heldTo.Contains(state.Identity) : heldKnows.Contains(state.Identity) && now - heldChangedAt < (long)HeldFresh.TotalMilliseconds);

    /// <summary> What pairs said since the last call that their own bodies hold. </summary>
    public void TakeHeld(List<HeldIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (identity, state) in ins)
            {
                if (!state.HeldHas)
                    continue;

                state.HeldHas = false;
                into.Add(new HeldIn(identity, state.Held, (int)Math.Clamp(state.HeldAge + Math.Max(now - state.HeldSeenAt, 0), 0, int.MaxValue)));
            }
        }
    }

    /// <summary> What pairs said of where Adjust draws their own body with somebody else since the last call. </summary>
    public void TakeSpots(List<SpotIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (identity, state) in ins)
            {
                if (!state.SpotHas)
                    continue;

                state.SpotHas = false;
                var age = state.SpotAge + Math.Max(now - state.SpotSeenAt, 0);
                if (age <= (long)RoundFresh.TotalMilliseconds)
                    into.Add(new SpotIn(identity, state.Spot, Named(state, state.SpotTag), (int)age));
            }
        }
    }

    /// <summary> What a pair's box says of an animation the two play or may play, from now on; null for nothing, which their next box tells them. <paramref name="news"/>: that goes out at once, and not
    /// with the next second's. Kept while they are out of sight. </summary>
    public void SayAnim(string with, in AnimShared? said, bool news)
    {
        lock (gate)
        {
            if (myIdentity.Length == 0 || string.IsNullOrEmpty(with))
                return;

            if (!animsOut.TryGetValue(with, out var state))
            {
                if (said == null)
                    return;
                animsOut[with] = state = new AnimOut();
            }

            news |= said == null != (state.Said == null);

            // The mailbox did not answer a while ago and is looked into only now and then since: the user just asked somebody, and what they say is not to wait for that.
            if (said != null && state.Said == null && readFailures > 0)
                nextReadAt = Math.Min(nextReadAt, ticks());
            state.Said = said;
            if (!news)
                return;

            state.News = true;
            Kick();
        }
    }

    /// <summary> The same for what the user plays alone, for a pair who sees it. </summary>
    public void SayLone(string with, in LoneSaid? said, bool news)
    {
        lock (gate)
        {
            if (myIdentity.Length == 0 || string.IsNullOrEmpty(with))
                return;

            if (!animsOut.TryGetValue(with, out var state))
            {
                if (said == null)
                    return;
                animsOut[with] = state = new AnimOut();
            }

            news |= said == null != (state.Lone == null);
            state.Lone = said;
            if (!news)
                return;

            state.News = true;
            Kick();
        }
    }

    /// <summary> Every pair's newer box read since the last call, with what they play alone, null for nothing. </summary>
    public void TakeLones(List<(string From, LoneSaid? Said)> into)
    {
        lock (gate)
        {
            foreach (var (identity, state) in ins)
            {
                if (!state.LoneNew)
                    continue;

                state.LoneNew = false;
                into.Add((identity, state.Lone));
            }
        }
    }

    /// <summary> Every pair's newer box read since the last call, with what it says of an animation: one that says nothing is told as well, as then nothing is on there. </summary>
    public void TakeAnims(List<AnimIn> into)
    {
        lock (gate)
        {
            foreach (var (identity, state) in ins)
            {
                if (!state.AnimNew)
                    continue;

                state.AnimNew = false;
                into.Add(new AnimIn(identity, state.Anim, state.AnimWritten, RunOf(state.Session), string.CompareOrdinal(identity, myIdentity) < 0));
            }
        }
    }

    /// <summary> How long a write took: the two ways of it are taken to be alike. </summary>
    private void Timed(long milliseconds)
    {
        var one = Math.Clamp(milliseconds / 2.0, 0.0, TripMost);
        (trip, tripKnown) = (tripKnown ? trip + (one - trip) / 4.0 : one, true);
    }

    private bool AnimOn
    {
        get
        {
            foreach (var state in animsOut.Values)
            {
                if (state.Said != null)
                    return true;
            }

            return false;
        }
    }

    /// <summary> One question to the mailbox about the live boxes of the pairs heard, held until one of them is written. </summary>
    public async Task ReadAsync(CancellationToken cancel)
    {
        if (!Carried)
            return;

        var asked = new List<(string Identity, In State)>();
        var addresses = new List<string>();
        var have = new Dictionary<string, string>(StringComparer.Ordinal);
        long began;
        CancellationTokenSource hold;
        lock (gate)
        {
            began = ticks();
            if (myIdentity.Length == 0 || ins.Count == 0 || began < nextReadAt)
                return;

            Refill(began);
            if (!Take())
                return;

            foreach (var (identity, state) in ins)
            {
                asked.Add((identity, state));
                addresses.Add(state.Address);
                if (state.Tag != null)
                    have[state.Address] = state.Tag;
            }

            holding = hold = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        }

        MailRead? read;
        try
        {
            read = await mailbox.ReadAsync(MailKind.Live, addresses, have, hold.Token, HoldFor).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            lock (gate)
            {
                if (ReferenceEquals(holding, hold))
                    holding = null;
            }

            hold.Dispose();
        }

        lock (gate)
        {
            var now = ticks();
            if (read == null)
            {
                readFailures++;
                nextReadAt = now + (long)(AnimOn ? PressRetryAfter : readFailures == 1 ? RetryAfter : RetryLater).TotalMilliseconds;
                return;
            }

            readFailures = 0;
            var news = false;
            foreach (var (identity, state) in asked)
            {
                if (!ins.TryGetValue(identity, out var current) || !ReferenceEquals(current, state) || read.Same.Contains(state.Address))
                    continue;

                if (!read.Found.TryGetValue(state.Address, out var box))
                {
                    state.Tag = null;
                    news |= End(identity, state);
                    continue;
                }

                state.Tag = box.Tag;
                news = true;
                var age = read.Ages.TryGetValue(state.Address, out var known) ? known : int.MaxValue;
                if (PairCrypto.TryOpenLive(state.Secret, identity, state.Address, box.Data, out var content))
                    Accept(identity, state, content, age, now);
            }

            nextReadAt = now + (long)(news || now - began >= (long)AskEvery.TotalMilliseconds ? Gather : AskEvery).TotalMilliseconds;
        }
    }

    /// <summary> Takes in one box of a pair's. </summary>
    private void Accept(string from, In state, ReadOnlySpan<byte> content, int age, long now)
    {
        if (content.Length < HeaderBytes)
            return;

        var theirSession = BinaryPrimitives.ReadUInt64LittleEndian(content);
        var theirTime = BinaryPrimitives.ReadInt64LittleEndian(content[8..]);
        int count = content[16];
        state.ClocksApart = Math.Abs(theirTime - wallClock()) > (long)ClockSlack.TotalMilliseconds;
        if (state.ClocksApart || HeaderBytes + count * RecordBytes > content.Length)
            return;

        BoxParts had = 0, held = 0, left = 0;
        var whyLeft = BoxWhy.None;
        var first = !state.Known || state.Session != theirSession;
        if (first)
        {
            End(from, state);
            (state.Known, state.Session, state.Highest) = (true, theirSession, 0);
            state.HasIntimate = state.HasLineUp = state.RoundHas = false;
            state.Knows = ToolsWire.Knows.None;
            state.SpotHas = false;
            state.Least = long.MaxValue;

            (state.PressNumber, state.PressNew, state.PressFirst) = (0, false, true);
            (state.CumHas, state.CumCleansKnown, state.CumSerialTaken) = (false, false, 0);
            (state.PullHas, state.PullTaken, state.PullAnswerTaken, state.PullAnswered) = (false, 0, 0, PullAnswer.None);

            // Their plugin began anew and holds nothing, unless this box says otherwise.
            (state.HeldHas, state.Held, state.HeldAge, state.HeldSeenAt) = (true, default, 0, now);
        }

        var newer = theirTime > state.IntimateTime;
        var late = false;
        if (newer)
        {
            // How old a box is says the mailbox. The time locked into it is the writer's: one that took so much longer than the quickest was kept back, however new it is said to be. The quickest is forgotten
            // slowly, a second in a hundred, so that a clock that was put back does not leave them unheard for good.
            state.Least = state.Least == long.MaxValue ? now - theirTime : Math.Min(state.Least + (theirTime - state.IntimateTime) / 100, now - theirTime);
            late = now - theirTime - state.Least > (long)IntimateFresh.TotalMilliseconds;
            (state.IntimateTime, state.HasIntimate, state.HasLineUp) = (theirTime, false, false);
            state.Knows = ToolsWire.ReadTail(content);
            knowsHeard[from] = state.Knows;
            (state.AnimNew, state.Anim, state.AnimWritten) = (age <= (long)IntimateFresh.TotalMilliseconds && !late, null, now - age - (long)trip);
            (state.LoneNew, state.Lone) = (state.AnimNew, null);
        }

        (ushort Number, LineUpOffset At) put = default;
        var highest = state.Highest;
        var stillHeld = new HashSet<uint>();
        var thingsOn = 0;
        var longest = 0;
        for (var i = 0; i < count; i++)
        {
            var record = content.Slice(HeaderBytes + i * RecordBytes, RecordBytes);
            var before = BinaryPrimitives.ReadUInt16LittleEndian(record[27..]);
            if (WithHand(record[4]) != (byte)ActKind.Hold && BinaryPrimitives.ReadUInt32LittleEndian(record) > state.Highest && (long)age + before <= (long)Fresh.TotalMilliseconds)
                longest = Math.Max(longest, before);
        }

        for (var i = 0; i < count; i++)
        {
            var record = content.Slice(HeaderBytes + i * RecordBytes, RecordBytes);
            var serial = BinaryPrimitives.ReadUInt32LittleEndian(record);

            if (newer && (record[4] == IntimateWire.Kind || record[4] == ToolsWire.PressKind))
                ReadPress(state, record, age, now);

            if (record[4] == IntimateWire.Kind)
            {
                if (newer && !state.HasIntimate && age <= (long)IntimateFresh.TotalMilliseconds && IntimateWire.TryRead(record, out var says, out var flow, out _))
                {
                    (state.HasIntimate, state.IntimateSays, state.IntimateFlow, state.IntimateAge, state.IntimateSeenAt) = (true, says, flow, age, now);
                    had |= (says & IntimateWire.Says.On) != 0 ? BoxParts.Intimate : 0;
                }

                continue;
            }

            if (record[4] == AnimWire.Kind)
            {
                if (newer && state is { AnimNew: true, Anim: null } && AnimWire.TryRead(record, state.AnimWritten, out var anim))
                {
                    state.Anim = anim;
                    had |= anim is { Plays: not 0 } or { Asks: not 0 } ? BoxParts.Anim : 0;
                }

                continue;
            }

            if (record[4] == HostWire.Kind)
            {
                if (newer && HostWire.TryRead(record, out var number, out var host))
                    put = (number, host);
                continue;
            }

            if (record[4] is LoneWire.Kind or DuoWire.Kind)
            {
                if (newer && state is { LoneNew: true, Lone: null } && (LoneWire.TryRead(record, state.AnimWritten, out var alone) || DuoWire.TryRead(record, state.AnimWritten, out alone)))
                {
                    state.Lone = alone;
                    had |= BoxParts.Anim;
                }

                continue;
            }

            if (record[4] == RoundWire.Kind)
            {
                if (newer && age <= (long)RoundFresh.TotalMilliseconds && RoundWire.TryRead(record, out var theirSays, out var theirFlow, out var theirHas, out var theirWith))
                {
                    (state.RoundHas, state.RoundSays, state.RoundFlow, state.RoundFlags, state.RoundTag, state.RoundAge, state.RoundSeenAt) = (true, theirSays, theirFlow, theirHas, theirWith, age, now);
                }

                continue;
            }

            if (record[4] == SpotWire.Kind)
            {
                if (newer && age <= (long)RoundFresh.TotalMilliseconds && SpotWire.TryRead(record, out var theirSpot, out var theirSpotWith))
                    (state.SpotHas, state.Spot, state.SpotTag, state.SpotAge, state.SpotSeenAt) = (true, theirSpot, theirSpotWith, age, now);

                continue;
            }

            if (record[4] == Cum.HeldWire.Kind)
            {
                if (newer && age <= (long)HeldFresh.TotalMilliseconds && Cum.HeldWire.TryRead(record, out var theirHeld))
                    (state.HeldHas, state.Held, state.HeldAge, state.HeldSeenAt) = (true, theirHeld, age, now);

                continue;
            }

            if (record[4] == PullWire.Kind)
            {
                // A pull held up on its way is over; an answer is said only once, so that still counts.
                if (newer && PullWire.TryRead(record, out var pull))
                    (state.PullHas, state.Pull, state.PullAge, state.PullSeenAt) = (true, late ? pull with { Number = 0 } : pull, age, now);

                continue;
            }

            if (record[4] == Cum.CumWire.Kind)
            {
                if (newer && Cum.CumWire.TryRead(record, out var cum))
                {
                    (state.CumHas, state.CumHeard, state.CumAge, state.CumSeenAt) = (true, cum, (long)age + cum.MsAgo, now);
                    had |= BoxParts.Cum;
                }

                continue;
            }

            if (record[4] == LineUpWire.Kind)
            {
                if (newer && !state.HasLineUp && age <= (long)IntimateFresh.TotalMilliseconds && LineUpWire.TryRead(record, out var lineUp))
                {
                    (state.HasLineUp, state.LineUp, state.LineUpAge, state.LineUpSeenAt) = (true, lineUp, age, now);
                    lineUpHeardAt[from] = now;
                    had |= lineUp.On ? BoxParts.Adjust : 0;
                }

                continue;
            }

            if (record[4] == ThingWire.Kind)
            {
                // A limb on a thing: taken up only from a fresh box, and kept while each newer box still carries it.
                if (newer && hearActs && ThingWire.TryRead(record, out var onThing)
                    && ((state.Things.TryGetValue(onThing.Limb, out var heardBefore) && heardBefore.Last.Said.Serial == onThing.Serial) || age <= (long)ThingFresh.TotalMilliseconds))
                {
                    thingsOn |= 1 << onThing.Limb;
                    state.Things[onThing.Limb] = (now, new ThingIn(from, onThing));
                    had |= BoxParts.OnThings;
                }

                continue;
            }

            var withHand = WithHand(record[4]);
            if (withHand > (byte)ActKind.Hold)
                continue;

            if (!hearActs)
            {
                if (withHand != (byte)ActKind.Hold)
                    highest = Math.Max(highest, serial);
                continue;
            }

            var kind = ActKinds.Played((ActKind)withHand);
            var tag = BinaryPrimitives.ReadUInt32LittleEndian(record[6..]);
            var before = BinaryPrimitives.ReadUInt16LittleEndian(record[27..]);
            var target = tag == 0 ? myIdentity : Named(state, tag);
            var act = new LiveIn(from, unchecked((int)serial), record[5] == 1, kind, target, BinaryPrimitives.ReadUInt32LittleEndian(record[10..]),
                new Vector2(BinaryPrimitives.ReadInt16LittleEndian(record[14..]) / 100_000f, BinaryPrimitives.ReadInt16LittleEndian(record[16..]) / 100_000f),
                record[18] / 255f, new Vector2((sbyte)record[19] / 127f, (sbyte)record[20] / 127f),
                new Vector3(BinaryPrimitives.ReadInt16LittleEndian(record[21..]) / 10_000f, BinaryPrimitives.ReadInt16LittleEndian(record[23..]) / 10_000f, BinaryPrimitives.ReadInt16LittleEndian(record[25..]) / 10_000f),
                false, kind != ActKind.Hold ? record[29] : 0, withHand != record[4]);
            var part = PartOf(target, myIdentity, from);

            if (kind == ActKind.Hold)
            {
                stillHeld.Add(serial);
                var known = state.Holds.TryGetValue(serial, out var already);
                if (target.Length == 0 || (!known && age > (long)HoldFresh.TotalMilliseconds))
                {
                    (left, whyLeft) = (left | part, target.Length == 0 ? BoxWhy.NotInSight : BoxWhy.TooOld);
                    continue;
                }

                (had, held) = (had | part, held | part);
                state.Holds[serial] = (now, act);
                if (!known || already.Last != act)
                    ready.Add(act);
                continue;
            }

            if (serial <= state.Highest)
                continue;

            highest = Math.Max(highest, serial);

            if (target.Length == 0 || (long)age + before > (long)Fresh.TotalMilliseconds)
            {
                (left, whyLeft) = (left | part, target.Length == 0 ? BoxWhy.NotInSight : BoxWhy.TooOld);
                continue;
            }

            had |= part;
            pending.Add((now + (longest - before), act));
        }

        // None in there of an Entwine that knows of it: where the animation has them.
        if (newer && state.Knows.HasFlag(ToolsWire.Knows.Movers) && state.Anim is { Plays: not 0, Asks: 0 } on)
            state.Anim = on with { Host = put.Number == on.Plays ? put.At : LineUpOffset.Zero };
        if (newer)
        {
            had |= state is { PressNew: true, PressAge: <= ToolsWire.PressFresh } && state.PressSeenAt == now ? BoxParts.Sync : 0;
            state.Notes.Take(new BoxNote(had, held, Left: left & ~had, Why: whyLeft), now - age);
        }

        state.Highest = highest;

        // A limb on a thing that a newer box no longer carries has come off it.
        for (byte limb = 0; newer && limb < 4; limb++)
        {
            if ((thingsOn & (1 << limb)) == 0)
                state.Things.Remove(limb);
        }

        List<uint>? over = null;
        foreach (var serial in state.Holds.Keys)
        {
            if (!stillHeld.Contains(serial))
                (over ??= []).Add(serial);
        }

        foreach (var serial in over ?? [])
        {
            ready.Add(state.Holds[serial].Last with { Ended = true });
            state.Holds.Remove(serial);
        }
    }

    /// <summary> Who a box means by a few bytes: one of those in sight, or nobody. </summary>
    private string Named(In state, uint tag)
    {
        foreach (var identity in around)
        {
            if (identity != myIdentity && PairCrypto.TargetTag(state.Secret, identity) == tag)
                return identity;
        }

        return string.Empty;
    }

    /// <summary> Everything a pair was holding is over. </summary>
    private bool End(string from, In state)
    {
        var any = state.Holds.Count > 0 || state.Things.Count > 0;
        foreach (var (_, hold) in state.Holds)
            ready.Add(hold.Last with { Ended = true });
        state.Holds.Clear();
        state.Things.Clear();
        pending.RemoveAll(p => p.Act.From == from);
        return any;
    }

    private void EndAll()
    {
        foreach (var (identity, state) in ins)
            End(identity, state);
    }

    /// <summary> What came in and is due: pets to play, holds that began or changed, and holds that are over, which includes any nothing was heard of for a while. </summary>
    public void Take(List<LiveIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (_, state) in ins)
            {
                List<uint>? silent = null;
                foreach (var (serial, hold) in state.Holds)
                {
                    if (now - hold.SeenAt > (long)HoldGone.TotalMilliseconds)
                        (silent ??= []).Add(serial);
                }

                if (silent == null)
                    continue;

                foreach (var serial in silent)
                {
                    ready.Add(state.Holds[serial].Last with { Ended = true });
                    state.Holds.Remove(serial);
                }
            }

            into.AddRange(ready);
            ready.Clear();
            for (var i = 0; i < pending.Count;)
            {
                if (pending[i].Due > now)
                {
                    i++;
                    continue;
                }

                into.Add(pending[i].Act);
                pending.RemoveAt(i);
            }
        }
    }

    /// <summary> Every pair's hand or foot on a thing heard of now; one nothing newer was heard of for <see cref="ThingGone"/> is over and left out. </summary>
    public void TakeThings(List<ThingIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (_, state) in ins)
            {
                List<byte>? silent = null;
                foreach (var (limb, heard) in state.Things)
                {
                    if (now - heard.SeenAt > (long)ThingGone.TotalMilliseconds)
                        (silent ??= []).Add(limb);
                    else
                        into.Add(heard.Last);
                }

                if (silent == null)
                    continue;

                foreach (var limb in silent)
                    state.Things.Remove(limb);
            }
        }
    }

    private void Refill(long now)
    {
        if (budgetAt != LongAgo)
            tokens = Math.Min(BudgetMost, tokens + (now - budgetAt) * (BudgetASecond / 1000.0));
        budgetAt = now;
    }

    private bool Take()
    {
        Refill(ticks());
        if (tokens < 1)
            return false;

        tokens -= 1;
        return true;
    }

    /// <summary> For the page of what pairs get: how things stand with one pair, copied out. False for one who is neither told nor heard. </summary>
    public bool Look(string identity, out LiveLook look)
    {
        look = default;
        lock (gate)
        {
            var (told, heard) = (outs.GetValueOrDefault(identity), ins.GetValueOrDefault(identity));
            (look.PressedAt, look.CumAt) = (pressesOut.TryGetValue(identity, out var press) ? press.At : BoxNotes.Never, cumChangedAt);
            if (told != null)
            {
                (look.To, look.Failed) = (told.Notes, told.FailedAt != LongAgo);
                foreach (var hold in holds)
                    look.On |= Concerns(told, hold) ? PartOf(hold.Target, identity, myIdentity) : 0;
                look.On |= things.Count > 0 ? BoxParts.OnThings : 0;
                if (IntimateOn && intimateWith == identity)
                    (look.On, look.FlowTo) = (look.On | BoxParts.Intimate, intimateFlow);
                if (told is { LineUpSays: true, LineUpSaid.On: true })
                    (look.On, look.AdjustFar) = (look.On | BoxParts.Adjust, !LineUpWire.OlderReads(told.LineUpSaid.Offset));
            }

            if (animsOut.TryGetValue(identity, out var anim) && anim.Said is { } said)
                (look.On, look.AnimTo) = (look.On | (said is { Plays: not 0 } or { Asks: not 0 } ? BoxParts.Anim : 0), said);
            if (heard != null)
                (look.From, look.ClocksApart, look.FlowFrom, look.AnimFrom, look.ReadsFar) = (heard.Notes, heard.ClocksApart, heard.IntimateFlow, heard.Anim, lineUpHeardAt.ContainsKey(identity) ? heard.LineUp.Still != null : null);
            return told != null || heard != null;
        }
    }

    /// <summary> How many requests may still be made at once. </summary>
    internal double Budget
    {
        get
        {
            lock (gate)
            {
                Refill(ticks());
                return tokens;
            }
        }
    }
}
