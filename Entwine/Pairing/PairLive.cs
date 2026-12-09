using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> Something the user's own hand does, as it goes out to pairs: a pet, or a hold as it begins. </summary>
/// <param name="Local"> The number the hand's own ask goes by, to speak of the same hold again. </param>
/// <param name="Target"> Whose body: that character's name and world, as pairs are named. </param>
/// <param name="Watched"> That body's owner lets their other pairs see it; otherwise only they are told. </param>
/// <param name="Strokes"> For a pet: how many times the palm goes across; 1 for a short pat, 0 for as many as a pet usually has. </param>
internal readonly record struct LiveOut(int Local, bool Right, ActKind Kind, string Target, string Place, Vector2 On, float Strength, Vector2 Way, Vector3 Pull, bool Watched, int Strokes = 0);

/// <summary> Something a pair's hand does, as it came in: a pet or a hold, never a slap. For a hold: said again whenever it changes, and once with <paramref name="Ended"/> when it is over. </summary>
/// <param name="From"> The pair whose hand it is. </param>
/// <param name="Target"> Whose body, named as pairs are named; the user's own for "you". </param>
/// <param name="Place"> The place on that body, as <see cref="PairCrypto.PlaceTag"/> of its name. For a hold: the place the hand is on by now, which changes as it moves over the body. </param>
/// <param name="Strokes"> For a pet: how many times the palm goes across; 0 from a plugin that does not say. </param>
internal readonly record struct LiveIn(string From, int Serial, bool Right, ActKind Kind, string Target, uint Place, Vector2 On, float Strength, Vector2 Way, Vector3 Pull, bool Ended, int Strokes = 0);

/// <summary>
/// What a pair's screen says of intimate mode, as it came in: whether it is on there, and its flow (the pace, and the
/// climax if one is on). Only ever from the pair this screen says it is in intimate mode with.
/// </summary>
/// <param name="Age"> How long ago they wrote it, in milliseconds: the mailbox's own age of their box, and the wait here since. </param>
/// <param name="TheirsWinsTies"> Their name and world come before the user's own: of two changes made at the same moment, theirs counts. True on exactly one of the two screens. </param>
internal readonly record struct IntimateIn(string From, IntimateWire.Says Says, IntimateShared Flow, int Age, bool TheirsWinsTies);

/// <summary>
/// What a pair's screen says of the line-up with the user, as it came in (see <see cref="LineUpWire"/>), with or
/// without intimate mode. Which run of their plugin said it, and whether it heard this run's word, is filled in
/// (<see cref="LineUpShared.From"/>, <see cref="LineUpShared.HeardYou"/>), so a plugin started anew is known by it.
/// </summary>
/// <param name="Age"> How long ago they wrote it, in milliseconds. </param>
/// <param name="TheirsWinsTies"> As for <see cref="IntimateIn"/>. </param>
internal readonly record struct LineUpIn(string From, LineUpShared Shared, int Age, bool TheirsWinsTies);

/// <summary>
/// What a pair's screen says of their last press of Sync, as it came in: from intimate mode's record or from the press
/// record (ToolsWire), whatever the mode on either screen.
/// </summary>
/// <param name="Number"> The press's number, 1 to 255; 0 with <paramref name="First"/> for "nothing pressed there yet". </param>
/// <param name="Age"> How long ago they pressed, in milliseconds: the age the record says, the mailbox's age of the box, and the wait here since. </param>
/// <param name="First"> The first word from that screen since its plugin or this one started: it only sets where counting starts. </param>
internal readonly record struct PressIn(string From, byte Number, int Age, bool First);

/// <summary>
/// Tells the user's pairs what their hands are doing right now, and hears the same from them, through live boxes
/// on the mailbox: one small box per pair and direction, locked with the pair's secret, gone seconds after it was
/// last written. A box holds a picture of the moment (the last few pets, each with a number, and the holds
/// that go on), so one written over before it was read loses nothing. Knows nothing of the game: it is told who
/// the user is, who is in sight, and what the user's hands do.
/// Between two who are in intimate mode with each other the same boxes carry one more record: where that is at on
/// the sender's screen (IntimateWire). It goes in the partner's box and in nobody else's, and a plugin from before
/// intimate mode skips it.
/// </summary>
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

    /// <summary> A box whose own time is further than this from the time here is not believed. </summary>
    public static TimeSpan ClockSlack { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How often the partner's box is written again while intimate mode is on, so their screen knows this one still follows. </summary>
    public static TimeSpan IntimateEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// A press of Sync that could not be written is tried again after this, not after <see cref="RetryAfter"/>: it is
    /// only acted on for 3 s (ToolsWire.PressFresh).
    /// </summary>
    public static TimeSpan PressRetryAfter { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary> What a pair's screen says of intimate mode is taken only if they wrote it no longer ago than this. While it is on they say it every second. </summary>
    public static TimeSpan IntimateFresh { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> A pet goes out with every write for this long, then is forgotten. </summary>
    private static readonly TimeSpan ShotKept = TimeSpan.FromSeconds(2);

    /// <summary> After intimate mode ended, its last word stays in the partner's box for this long, should the box be written again for something else. </summary>
    private static readonly TimeSpan IntimateLastKept = TimeSpan.FromSeconds(4);

    // The requests this may make: as many at once, and as many a second after, a little under what the mailbox allows.
    private const double BudgetMost = 50, BudgetASecond = 12;

    // A box has room for ten records: the last pets and the holds that go on, less one while intimate mode's record is in it.
    private const int MaxShots = 8, MaxHolds = 2, MaxRecords = MaxShots + MaxHolds, RecordBytes = 30, HeaderBytes = 17;
    private const long LongAgo = long.MinValue / 2;

    private sealed class Sent
    {
        public uint Serial;
        public int Local;
        public bool Right;
        public ActKind Kind;
        public string Target = string.Empty;
        public uint Place;
        public Vector2 On, Way;
        public float Strength;
        public Vector3 Pull;
        public bool Watched;
        public int Strokes;
        public long At;
    }

    private sealed class Out
    {
        public required string Identity;
        public required string LinkSecret;
        public required byte[] Secret;
        public required string Address;
        public long WrittenAt = LongAgo, FailedAt = LongAgo;
        public bool Dirty, Urgent, HadHolds;

        // Intimate mode changed and this pair, the partner, has not been told.
        public bool IntimateNews;

        // A press of Sync waits to go into this pair's box.
        public bool ToolsNews;

        // Line up with this pair (kind 17): whether anything of it is said (once either of the two pressed it), what,
        // when that last changed, and a change they have not been told of.
        public bool LineUpSays, LineUpNews;
        public LineUpShared LineUpSaid;
        public long LineUpChangedAt = LongAgo;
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

        // What their screen last said of intimate mode, until it is taken: the box's own time (a box played back is
        // an older one), what it said, how old the mailbox said the box was, and when it was read here.
        public long IntimateTime = long.MinValue;
        public bool HasIntimate;
        public IntimateWire.Says IntimateSays;
        public IntimateShared IntimateFlow;
        public int IntimateAge;
        public long IntimateSeenAt;

        // What their Entwine knows of Sync and Line up, from the last three bytes of their newest box.
        public ToolsWire.Knows Knows;

        // Their last press of Sync as read and not yet taken: its number, how old it was then, when that was, and
        // whether it is the first word from their screen since either plugin started.
        public byte PressNumber;
        public bool PressNew, PressFirst;
        public long PressAge, PressSeenAt;

        // What their screen last said of the line-up with the user (kind 17), read from each newer box once, until taken.
        public bool HasLineUp;
        public LineUpShared LineUp;
        public int LineUpAge;
        public long LineUpSeenAt;
    }

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly Func<long> wallClock;
    private readonly object gate = new();

    private readonly List<Sent> shots = new();
    private readonly List<Sent> holds = new();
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

    // Pets and holds go out, and those of pairs are taken in. Off, the boxes may still be there for intimate mode.
    private bool tellActs = true, hearActs = true;

    // Intimate mode as this screen says it: to which pair (empty: nothing is said), what, and when that was so, from
    // which the time to the climax counts on. And when it stopped being on, for the last word.
    private string intimateWith = string.Empty;
    private IntimateWire.Says intimateSays;
    private IntimateShared intimateFlow;
    private long intimateAt, intimateOverAt = LongAgo;

    // The user's last press of Sync per pair: its number and when it was. It rides in intimate mode's record while
    // that goes to the pair, and otherwise in a press record for as long as it may be acted on.
    private readonly Dictionary<string, (byte Number, long At)> pressesOut = new(StringComparer.Ordinal);

    // Presses of Sync that went into a pair's box (true), or were dropped as too old before they could (false), not yet taken.
    private readonly List<(string Pair, bool Went)> pressesSettled = new();

    // What each pair's Entwine knows of Sync and Line up, from the newest box read of theirs this session, kept after
    // their box is no longer read. A pair missing here was never heard.
    private readonly Dictionary<string, ToolsWire.Knows> knowsHeard = new(StringComparer.Ordinal);

    // When each pair's screen last said anything of the line-up with the user (a fresh record), by this screen's clock.
    private readonly Dictionary<string, long> lineUpHeardAt = new(StringComparer.Ordinal);

    private double tokens = BudgetMost;
    private long budgetAt = LongAgo;
    private long nextReadAt = LongAgo;
    private int readFailures;
    private TaskCompletionSource kick = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="ticks"> Milliseconds that only ever go up, for "how long ago". </param>
    /// <param name="wallClock"> Milliseconds since 1970, written into each box. </param>
    public PairLive(IMailbox mailbox, Func<long>? ticks = null, Func<long>? wallClock = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
        this.wallClock = wallClock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    private static ulong NewSession() => BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8));

    /// <summary> A plugin run as the line-up's record names it: the low four bytes of its session, never 0. </summary>
    private static uint RunOf(ulong session) => Math.Max((uint)session, 1u);

    /// <summary> True when this mailbox carries live boxes at all. One that does not is never asked or written to. </summary>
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

    /// <summary> Tells it how things are right now. Cheap; call as often as you like. </summary>
    /// <param name="tell"> The pairs in sight who are shared with: they are told what the user's hands do, and the one of them the user is in intimate mode with is told of that. </param>
    /// <param name="hear"> The pairs in sight whose boxes are read. </param>
    /// <param name="inSight"> Everybody in sight, pair or not, named as pairs are: who a pair's hand may be on. </param>
    /// <param name="tellActs"> Pets and holds of the user's own hands go out. Off, none does, whoever is told: the boxes are then for intimate mode alone. </param>
    /// <param name="hearActs"> Pets and holds of pairs' hands are taken in. Off, none is, whoever is heard. </param>
    public void Update(string identity, byte[] device, IReadOnlyList<PairLink> tell, IReadOnlyList<PairLink> hear, IEnumerable<string> inSight, bool tellActs = true, bool hearActs = true)
    {
        lock (gate)
        {
            identity ??= string.Empty;
            if (identity.Length > 0 && myIdentity.Length > 0 && !string.Equals(identity, myIdentity, StringComparison.Ordinal))
            {
                // Another character logged in: everything known belongs to the one before.
                shots.Clear();
                holds.Clear();
                outs.Clear();
                farewells.Clear();
                EndAll();
                ins.Clear();
                ForgetIntimate();
                pressesOut.Clear();
                pressesSettled.Clear();
                knowsHeard.Clear();
                lineUpHeardAt.Clear();
                session = NewSession();
                nextSerial = 1;
            }

            if (identity.Length > 0)
                myIdentity = identity;
            deviceSecret = device;
            around = new List<string>(inSight);
            if (myIdentity.Length == 0)
                return;

            // Pets and holds switched off while the boxes stay for intimate mode: whoever was shown a hold gets one
            // more box without it, nothing of the user's hands is kept to be told later, and whatever a pair's hand
            // was doing is over.
            if (this.tellActs && !tellActs)
            {
                foreach (var hold in holds)
                    Mark(hold, urgent: true);
                if (holds.Count > 0)
                    Kick();
                holds.Clear();
                shots.Clear();
            }

            if (this.hearActs && !hearActs)
                EndAll();
            (this.tellActs, this.hearActs) = (tellActs, hearActs);

            // Who is told. A pair no longer told (out of sight, paused, removed) who was shown a hold gets one last
            // box without it, so the hand lets go on their screen now rather than after a while.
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

                // Nothing more of intimate mode is said to them, and nothing they said of it is taken.
                if (known == intimateWith)
                    ForgetIntimate();
            }

            foreach (var link in tell)
            {
                if (outs.ContainsKey(link.Identity) || link.SecretBytes() is not { } secret)
                    continue;

                outs[link.Identity] = new Out { Identity = link.Identity, LinkSecret = link.Secret, Secret = secret, Address = PairCrypto.LiveAddress(secret, myIdentity) };
            }

            // Who is heard. Whatever a pair no longer heard was doing is over.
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

            foreach (var link in hear)
            {
                if (ins.ContainsKey(link.Identity) || link.SecretBytes() is not { } secret)
                    continue;

                ins[link.Identity] = new In { LinkSecret = link.Secret, Secret = secret, Address = PairCrypto.LiveAddress(secret, link.Identity) };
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

    // ---- what the user's own hands do ----

    /// <summary> One of the user's hands did this: a pet, or a hold as it begins. </summary>
    public void Did(in LiveOut act)
    {
        lock (gate)
        {
            if (!tellActs || myIdentity.Length == 0 || string.IsNullOrEmpty(act.Target))
                return;

            // Nothing goes out as a slap: anything but a hold is a pet.
            var sent = new Sent
            {
                Serial = nextSerial++, Local = act.Local, Right = act.Right, Kind = ActKinds.Played(act.Kind), Target = act.Target, Place = PairCrypto.PlaceTag(act.Place),
                On = act.On, Way = act.Way, Strength = act.Strength, Pull = act.Pull, Watched = act.Watched, Strokes = act.Strokes, At = ticks(),
            };

            if (sent.Kind == ActKind.Hold)
            {
                var right = act.Right;
                holds.RemoveAll(h => h.Right == right);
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

    /// <summary> A hold goes on: the hand is here on the skin now, and pulls like this. With a place named, it has moved on to that place of the same body. </summary>
    public void HoldOn(int local, bool right, Vector2 on, Vector3 pull, string? place = null)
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

                (hold.On, hold.Pull, hold.Place) = (on, pull, tag);
                Mark(hold, urgent: false);
            }
        }
    }

    /// <summary> A hold is over. </summary>
    public void LetGo(int local, bool right)
    {
        lock (gate)
        {
            var at = holds.FindIndex(h => h.Local == local && h.Right == right);
            if (at < 0)
                return;

            Mark(holds[at], urgent: true);
            holds.RemoveAt(at);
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
        }
    }

    private static bool Concerns(Out state, Sent sent) => sent.Target == state.Identity || sent.Watched;

    /// <summary> One round of writing: every box that is due, and last words to pairs no longer told. </summary>
    public async Task WriteAsync(CancellationToken cancel)
    {
        if (!Carried)
            return;

        var writes = new List<(Out State, byte[] Blob, string Token, bool Farewell, bool WasUrgent, bool HasHolds, bool HadNews, bool HadPress)>();
        lock (gate)
        {
            if (myIdentity.Length == 0 || deviceSecret.Length == 0)
                return;

            var now = ticks();
            shots.RemoveAll(s => now - s.At > (long)ShotKept.TotalMilliseconds);

            // Intimate mode's last word has been there long enough: nothing more is said of it.
            if (intimateWith.Length > 0 && !IntimateOn && now - intimateOverAt > (long)IntimateLastKept.TotalMilliseconds)
                ForgetIntimate();

            Refill(now);
            var low = tokens < 15;
            foreach (var state in outs.Values)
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

                // Something new goes soon, a drag a little later, a watcher's box later still; a hold that goes on
                // is said again now and then. With little left to spend, everything waits twice as long.
                var gap = touched ? (state.Urgent ? NewGap : DragGap) : (state.Urgent ? WatcherGap : WatcherDragGap);
                var wait = (long)gap.TotalMilliseconds * (low ? 2 : 1);
                var since = now - state.WrittenAt;

                // Intimate mode is between the two alone: a change of it goes into the partner's box as soon as
                // anything new may, and while it is on the box is written again every second.
                var partner = intimateWith.Length > 0 && intimateWith == state.Identity;
                var news = partner && state.IntimateNews && since >= (long)NewGap.TotalMilliseconds * (low ? 2 : 1);

                // A press of Sync goes as soon as anything new may, and is tried again soon while it may still be
                // acted on. Once it is too old it is dropped, said once.
                var pressWaits = state.ToolsNews && pressesOut.TryGetValue(state.Identity, out var waiting) && now - waiting.At <= ToolsWire.PressFresh;
                if (state.ToolsNews && !pressWaits)
                {
                    state.ToolsNews = false;
                    pressesSettled.Add((state.Identity, false));
                }

                var toolsNews = pressWaits && since >= (long)NewGap.TotalMilliseconds * (low ? 2 : 1);

                // Line up, with or without intimate mode: a change goes as soon as anything new may; while it is on,
                // and for a few seconds after a change, the box is written again every second.
                var lineUpNews = state.LineUpSays && state.LineUpNews && since >= (long)NewGap.TotalMilliseconds * (low ? 2 : 1);
                var lineUpKept = state.LineUpSays && (state.LineUpSaid.On || now - state.LineUpChangedAt < (long)IntimateLastKept.TotalMilliseconds)
                                 && since >= (long)IntimateEvery.TotalMilliseconds;
                news |= lineUpNews;
                var due = (state.Dirty && since >= wait) || (holding && since >= (long)HoldEvery.TotalMilliseconds)
                          || news || (partner && IntimateOn && since >= (long)IntimateEvery.TotalMilliseconds)
                          || toolsNews || lineUpKept;
                var retry = pressWaits ? PressRetryAfter : RetryAfter;
                if (!due || now - state.FailedAt < (long)retry.TotalMilliseconds || (tokens < 5 && !(touched && state.Urgent) && !news && !toolsNews))
                    continue;

                writes.Add((state, Seal(state, now), PairCrypto.WriteToken(deviceSecret, state.Address), false, state.Urgent, holding, (partner && state.IntimateNews) || (state.LineUpSays && state.LineUpNews), pressWaits));
                state.Dirty = state.Urgent = state.ToolsNews = false;
                if (partner)
                    state.IntimateNews = false;
                state.LineUpNews = false;
            }

            foreach (var state in farewells)
                writes.Add((state, Seal(state, now, nothing: true), PairCrypto.WriteToken(deviceSecret, state.Address), true, true, false, false, false));
            farewells.Clear();
        }

        foreach (var (state, blob, token, farewell, wasUrgent, hasHolds, hadNews, hadPress) in writes)
        {
            bool may;
            lock (gate)
                may = Take();

            var result = may ? await mailbox.PutAsync(MailKind.Live, state.Address, blob, token, cancel).ConfigureAwait(false) : PutResult.Unreachable;
            lock (gate)
            {
                if (result == PutResult.Stored)
                {
                    state.WrittenAt = ticks();
                    state.HadHolds = hasHolds;
                    state.FailedAt = LongAgo;
                    if (hadPress && !state.ToolsNews)
                        pressesSettled.Add((state.Identity, true));
                }
                else if (!farewell)
                {
                    // Not there yet: what it was to say is still to be said, a little later. A press of Sync is tried
                    // again while it may still be acted on.
                    state.Dirty = true;
                    state.Urgent |= wasUrgent;
                    state.IntimateNews |= hadNews;
                    state.LineUpNews |= hadNews && state.LineUpSays;
                    state.ToolsNews |= hadPress;
                    if (may)
                        state.FailedAt = ticks();
                }
            }
        }
    }

    /// <summary> The box for one pair as it stands: what concerns them of the last pets and of the holds that go on. </summary>
    private byte[] Seal(Out state, long now, bool nothing = false)
    {
        Span<byte> plain = stackalloc byte[PairCrypto.LiveBytes];
        plain.Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(plain, session);
        BinaryPrimitives.WriteInt64LittleEndian(plain[8..], wallClock());
        var count = 0;
        if (!nothing)
        {
            // Intimate mode's record takes one of the ten places, in the partner's box and in nobody else's. Should
            // that leave one place too few, the oldest pets are left out, never a hold.
            var intimate = intimateWith.Length > 0 && intimateWith == state.Identity;

            // A press of Sync rides in intimate mode's record while that goes to the pair; otherwise it has a record
            // of its own for as long as it may be acted on, after the line-up's (see ToolsSeam.cs).
            var pressed = pressesOut.TryGetValue(state.Identity, out var press);
            var pressRecord = pressed && !intimate && now - press.At <= ToolsWire.PressFresh;

            // The line-up's record (kind 17) takes one more, after intimate mode's, once either of the two pressed it.
            var lineUp = state.LineUpSays;
            var room = MaxRecords - (intimate ? 1 : 0) - (lineUp ? 1 : 0) - (pressRecord ? 1 : 0);
            var tooMany = -room;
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
                    if (!Concerns(state, sent) || count >= room)
                        continue;

                    if (tooMany > 0 && ReferenceEquals(list, shots))
                    {
                        tooMany--;
                        continue;
                    }

                    var record = plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes);
                    BinaryPrimitives.WriteUInt32LittleEndian(record, sent.Serial);
                    record[4] = (byte)sent.Kind;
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

                    // The last byte was left empty by plugins from before pets, which so say "as many strokes as a pet usually has".
                    record[29] = (byte)Math.Clamp(sent.Strokes, 0, byte.MaxValue);
                    count++;
                }
            }

            if (intimate)
            {
                // The time to the climax (or since) was so when the flow was last said: it has moved on since.
                var flow = intimateFlow with { KnowsSync = ToolsWire.ThisBuild.HasFlag(ToolsWire.Knows.Sync), KnowsLineUp = ToolsWire.ThisBuild.HasFlag(ToolsWire.Knows.LineUp), KnowsMorePaces = true };
                if (flow.HasClimax)
                    flow = flow with { ClimaxIn = (int)Math.Clamp(flow.ClimaxIn - (now - intimateAt), -3_600_000, 60_000) };

                // So has the time since the last press of Sync, which is worked out as the record is written.
                if (pressed)
                    flow = flow with { SyncNumber = press.Number, SyncAgo = (int)Math.Clamp(now - press.At, 0, ushort.MaxValue) };

                IntimateWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), intimateSays, flow, default);
                count++;
            }

            if (lineUp)
            {
                // Its own kind of record: plugins from before the line-up skip it.
                LineUpWire.Write(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), state.LineUpSaid);
                count++;
            }

            if (pressRecord)
            {
                ToolsWire.WritePress(plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes), press.Number, (int)(now - press.At), ToolsWire.ThisBuild);
                count++;
            }
        }

        plain[16] = (byte)count;

        // What this Entwine knows of Sync and Line up, after the room for ten records, where plugins from before never read.
        ToolsWire.WriteTail(plain, ToolsWire.ThisBuild);
        return PairCrypto.SealLive(state.Secret, myIdentity, state.Address, plain);
    }

    private static short Short(float value, float perUnit)
        => float.IsFinite(value) ? (short)Math.Clamp((int)MathF.Round(value * perUnit), short.MinValue, short.MaxValue) : (short)0;

    // ---- intimate mode, between the two it is on with ----

    private bool IntimateOn => (intimateSays & IntimateWire.Says.On) != 0;

    /// <summary>
    /// Intimate mode as this screen has it right now, for the pair it is on with: it goes into that pair's box, at
    /// once when it changed and again every second while it is on, and once more as it ends. Call every frame while
    /// its sharing is on; cheap. False when that pair is told nothing (not in sight, or not shared with): then
    /// nothing is written, and whoever asks keeps the news for later.
    /// </summary>
    /// <param name="with"> The partner, named as pairs are; after it ended, whoever it was on with. </param>
    /// <param name="says"> On while it is on with them; otherwise that it is over, or that the user left. </param>
    /// <param name="flow"> The flow as it is at this moment. </param>
    /// <param name="news"> Something changed that the partner has not been told. </param>
    public bool SayIntimate(string with, IntimateWire.Says says, in IntimateShared flow, bool news)
    {
        lock (gate)
        {
            if (myIdentity.Length == 0 || string.IsNullOrEmpty(with) || !outs.TryGetValue(with, out var state))
            {
                // Whatever was being said, to them or to somebody it was on with before, is no longer so.
                if (intimateWith.Length > 0)
                    ForgetIntimate();
                return false;
            }

            var now = ticks();
            var same = intimateWith == with;
            if ((says & IntimateWire.Says.On) != 0)
            {
                // On with them: newly so, or changed, is news; otherwise only the moment is kept up.
                news |= !same || !IntimateOn;
                if (!same)
                    ForgetIntimate();
                (intimateWith, intimateSays, intimateFlow, intimateAt, intimateOverAt) = (with, says, flow, now, LongAgo);
            }
            else if (same && IntimateOn)
            {
                // It was on with them a moment ago: one last word, that it is over.
                (intimateSays, intimateFlow, intimateAt, intimateOverAt) = (says, flow, now, now);
                news = true;
            }
            else
            {
                // Over, and they were told so or never told it was on: there is nothing to say.
                if (!same && intimateWith.Length > 0)
                    ForgetIntimate();
                return true;
            }

            if (news)
            {
                state.IntimateNews = true;
                Kick();
            }

            return true;
        }
    }

    /// <summary> Nothing of intimate mode is said to anybody and nothing a pair said of it is kept: as with its sharing switched off. </summary>
    public void NoIntimate()
    {
        lock (gate)
        {
            ForgetIntimate();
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
        foreach (var state in outs.Values)
            state.IntimateNews = false;
    }

    /// <summary>
    /// What the partner's screen said of intimate mode since the last call, if anything. Only from the pair this
    /// screen itself says it is on with (<see cref="SayIntimate"/>), who is told and heard, and only while what they
    /// said is fresh: what anybody else says is never handed on, and neither is anything while it is not on here, so
    /// nothing a pair says can begin it. Call every frame.
    /// </summary>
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

            // Of two changes made at the same moment one has to give way on both screens alike: the one of whoever's
            // name and world come later.
            heard = new IntimateIn(intimateWith, state.IntimateSays, state.IntimateFlow, (int)age, string.CompareOrdinal(intimateWith, myIdentity) < 0);
            return true;
        }
    }

    /// <summary>
    /// What a pair's Entwine knows of Sync and Line up, from the newest box of theirs read this session: nothing from
    /// a plugin from before. Null while no box of theirs was read.
    /// </summary>
    /// <param name="pair"> Named as pairs are. </param>
    public ToolsWire.Knows? KnowsOf(string pair)
    {
        lock (gate)
            return knowsHeard.TryGetValue(pair, out var knows) ? knows : null;
    }

    /// <summary> True when this pair's screen said anything of the line-up with the user no longer than this many milliseconds ago. </summary>
    /// <param name="pair"> Named as pairs are. </param>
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

    // ---- Sync, in and out of intimate mode ----

    /// <summary>
    /// The user pressed Sync for this pair this many milliseconds ago: it goes into their box at once, in intimate
    /// mode's record while that goes to them and otherwise in a press record. False when that pair is told nothing
    /// (not in sight, or not shared with): then nothing is written, and whoever asks may try again.
    /// </summary>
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

    /// <summary>
    /// Every pair's last press of Sync read since the last call, each once: from every pair heard, whatever the mode
    /// on either screen. Whether it is fresh enough to act on is the caller's to say (Deform.SyncPress). Call every frame.
    /// </summary>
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

    // ---- Line up, with each pair, with or without intimate mode ----

    /// <summary>
    /// The line-up with this pair as this screen has it right now: its record goes into their box, at once when it
    /// changed, every second while it is on and for a few seconds after a change. Null: nothing of it is said (it was
    /// never pressed on either screen), and the box is as it always was. Call every frame for each pair in sight; cheap.
    /// False when that pair is told nothing (not in sight, not shared with, or nothing calls for their box).
    /// </summary>
    /// <param name="news"> Something changed that the pair has not been told. </param>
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

            // Which run of theirs it heard is not news by itself: it rides along in the next box.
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

    /// <summary>
    /// What pairs' screens said of the line-up with the user since the last call, from every pair heard, whatever
    /// this screen's own mode, and only while it is fresh by the mailbox's own clock. Call every frame.
    /// </summary>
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

    // ---- what the pairs' hands do ----

    /// <summary>
    /// One question to the mailbox about the live boxes of the pairs heard, held until one of them is written. It
    /// asks again at once only after news or an answer that was held a while; a mailbox that answers quickly with
    /// nothing is asked only now and then, and one that does not answer is left alone for a moment.
    /// </summary>
    public async Task ReadAsync(CancellationToken cancel)
    {
        if (!Carried)
            return;

        var asked = new List<(string Identity, In State)>();
        var addresses = new List<string>();
        var have = new Dictionary<string, string>(StringComparer.Ordinal);
        long began;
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
        }

        var read = await mailbox.ReadAsync(MailKind.Live, addresses, have, cancel, HoldFor).ConfigureAwait(false);
        lock (gate)
        {
            var now = ticks();
            if (read == null)
            {
                readFailures++;
                nextReadAt = now + (long)(readFailures == 1 ? RetryAfter : RetryLater).TotalMilliseconds;
                return;
            }

            readFailures = 0;
            var news = false;
            foreach (var (identity, state) in asked)
            {
                // Forgotten or made anew while the question was out: the answer is for a state that is gone.
                if (!ins.TryGetValue(identity, out var current) || !ReferenceEquals(current, state) || read.Same.Contains(state.Address))
                    continue;

                if (!read.Found.TryGetValue(state.Address, out var box))
                {
                    // Their box ran out: whatever it said went on has stopped.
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

    /// <summary>
    /// Takes in one box of a pair's. Only what is new is played, and only while it is fresh by the mailbox's own
    /// clock: a box from an earlier session, an old box played back, or one read late shows no pet that is over, and
    /// at worst a hold for a moment.
    /// </summary>
    private void Accept(string from, In state, ReadOnlySpan<byte> content, int age, long now)
    {
        if (content.Length < HeaderBytes)
            return;

        var theirSession = BinaryPrimitives.ReadUInt64LittleEndian(content);
        var theirTime = BinaryPrimitives.ReadInt64LittleEndian(content[8..]);
        int count = content[16];
        if (Math.Abs(theirTime - wallClock()) > (long)ClockSlack.TotalMilliseconds || HeaderBytes + count * RecordBytes > content.Length)
            return;

        var first = !state.Known || state.Session != theirSession;
        if (first)
        {
            // A plugin started anew counts from one again: nothing of before is carried over.
            End(from, state);
            (state.Known, state.Session, state.Highest) = (true, theirSession, 0);
            state.HasIntimate = state.HasLineUp = false;
            state.Knows = ToolsWire.Knows.None;

            // Their presses of Sync count from one again too: the next word only sets where counting starts.
            (state.PressNumber, state.PressNew, state.PressFirst) = (0, false, true);
        }

        // What their screen says of intimate mode is read from each box once, and never from a box older than the
        // last one read: a box played back says nothing. A newer box without a word takes back one not yet taken.
        var newer = theirTime > state.IntimateTime;
        if (newer)
        {
            (state.IntimateTime, state.HasIntimate, state.HasLineUp) = (theirTime, false, false);
            state.Knows = ToolsWire.ReadTail(content);
            knowsHeard[from] = state.Knows;
        }

        var highest = state.Highest;
        var stillHeld = new HashSet<uint>();
        var longest = 0;
        for (var i = 0; i < count; i++)
        {
            // The oldest of the pets that are to be played: the others are timed from it.
            var record = content.Slice(HeaderBytes + i * RecordBytes, RecordBytes);
            var before = BinaryPrimitives.ReadUInt16LittleEndian(record[27..]);
            if (record[4] != (byte)ActKind.Hold && BinaryPrimitives.ReadUInt32LittleEndian(record) > state.Highest && (long)age + before <= (long)Fresh.TotalMilliseconds)
                longest = Math.Max(longest, before);
        }

        for (var i = 0; i < count; i++)
        {
            var record = content.Slice(HeaderBytes + i * RecordBytes, RecordBytes);
            var serial = BinaryPrimitives.ReadUInt32LittleEndian(record);

            // A press of Sync, in intimate mode's record or in its own: read from every newer box, whatever the mode
            // on either screen. The press record is skipped below as any kind this plugin does not play.
            if (newer && (record[4] == IntimateWire.Kind || record[4] == ToolsWire.PressKind))
                ReadPress(state, record, age, now);

            if (record[4] == IntimateWire.Kind)
            {
                // Kept until this screen is in intimate mode with them (see TakeIntimate), and only while it is fresh
                // by the mailbox's own clock. A record that says what no flow can be is not read at all.
                if (newer && !state.HasIntimate && age <= (long)IntimateFresh.TotalMilliseconds && IntimateWire.TryRead(record, out var says, out var flow, out _))
                    (state.HasIntimate, state.IntimateSays, state.IntimateFlow, state.IntimateAge, state.IntimateSeenAt) = (true, says, flow, age, now);
                continue;
            }

            if (record[4] == LineUpWire.Kind)
            {
                // The line-up's own record: kept until taken, only while it is fresh by the mailbox's own clock.
                if (newer && !state.HasLineUp && age <= (long)IntimateFresh.TotalMilliseconds && LineUpWire.TryRead(record, out var lineUp))
                {
                    (state.HasLineUp, state.LineUp, state.LineUpAge, state.LineUpSeenAt) = (true, lineUp, age, now);
                    lineUpHeardAt[from] = now;
                }

                continue;
            }

            if (record[4] > (byte)ActKind.Hold)
                continue;

            if (!hearActs)
            {
                // Pets and holds are not taken in. A pet is counted all the same, so it is not played later.
                if (record[4] != (byte)ActKind.Hold)
                    highest = Math.Max(highest, serial);
                continue;
            }

            // A slap from a plugin from before slapping was taken out is played as a pet, of as many strokes as one usually has.
            var kind = ActKinds.Played((ActKind)record[4]);
            var tag = BinaryPrimitives.ReadUInt32LittleEndian(record[6..]);
            var before = BinaryPrimitives.ReadUInt16LittleEndian(record[27..]);
            var target = tag == 0 ? myIdentity : Named(state, tag);
            var act = new LiveIn(from, unchecked((int)serial), record[5] == 1, kind, target, BinaryPrimitives.ReadUInt32LittleEndian(record[10..]),
                new Vector2(BinaryPrimitives.ReadInt16LittleEndian(record[14..]) / 100_000f, BinaryPrimitives.ReadInt16LittleEndian(record[16..]) / 100_000f),
                record[18] / 255f, new Vector2((sbyte)record[19] / 127f, (sbyte)record[20] / 127f),
                new Vector3(BinaryPrimitives.ReadInt16LittleEndian(record[21..]) / 10_000f, BinaryPrimitives.ReadInt16LittleEndian(record[23..]) / 10_000f, BinaryPrimitives.ReadInt16LittleEndian(record[25..]) / 10_000f),
                false, kind == ActKind.Tap ? record[29] : 0);

            if (kind == ActKind.Hold)
            {
                // One already going goes on; a new one only from a box written just now.
                stillHeld.Add(serial);
                var known = state.Holds.TryGetValue(serial, out var had);
                if (target.Length == 0 || (!known && age > (long)HoldFresh.TotalMilliseconds))
                    continue;

                state.Holds[serial] = (now, act);
                if (!known || had.Last != act)
                    ready.Add(act);
                continue;
            }

            if (serial <= state.Highest)
                continue;

            highest = Math.Max(highest, serial);

            // Not what is over by the mailbox's clock, and not on somebody who is not to be found. A pet in the
            // first box seen of a session is played like any other, as long as it is fresh.
            if (target.Length == 0 || (long)age + before > (long)Fresh.TotalMilliseconds)
                continue;

            // Several in one box keep the time there was between them.
            pending.Add((now + (longest - before), act));
        }

        state.Highest = highest;

        // A hold the newer box no longer has is over.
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

    /// <summary> Everything a pair was holding is over. True when there was anything. </summary>
    private bool End(string from, In state)
    {
        var any = state.Holds.Count > 0;
        foreach (var (_, hold) in state.Holds)
            ready.Add(hold.Last with { Ended = true });
        state.Holds.Clear();
        pending.RemoveAll(p => p.Act.From == from);
        return any;
    }

    private void EndAll()
    {
        foreach (var (identity, state) in ins)
            End(identity, state);
    }

    /// <summary>
    /// What came in and is due: pets to play, holds that began or changed, and holds that are over, which
    /// includes any nothing was heard of for a while. Call often; it is cheap when nothing is there.
    /// </summary>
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

                foreach (var serial in silent ?? [])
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

    // ---- the budget ----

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

    /// <summary> How many requests may still be made at once. For the tests. </summary>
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
