using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// Intimate mode kept in step between two screens through their live boxes: one record in the partner's box and in
/// nobody else's, written at once on a change and once a second while it is on; what a plugin from before intimate
/// mode makes of it (nothing); who it is taken from and when; and what both screens end up with when both press,
/// whatever the order things arrive in and however long the mailbox takes. Aria and Mira are the two; Brio is
/// paired with both and stands by. Each screen has the real state of the mode on its own clock and the real live
/// work; between them stands what the plugin does each frame, which needs the game (PairService.IntimateTick,
/// IntimateService.TryShare, Told and Hear): the same few lines, here in <see cref="Screen.Tick"/>.
/// </summary>
internal static partial class PairLiveTests
{
    // ---- a mailbox a way off ----

    /// <summary>
    /// A mailbox on the test's clock that keeps every box ever written, so a check can say when each went. A write
    /// reaches it after <see cref="Up"/> milliseconds and an answer comes back after <see cref="Down"/>; neither is in
    /// the age it tells of a box, as on the real one. A box can also be made to lie there for <see cref="Lies"/>
    /// milliseconds before anybody gets to read it, which the age does tell.
    /// </summary>
    private sealed class FarBox(Clock clock) : IMailbox, ILiveMail
    {
        public int Up, Down, Lies;

        /// <summary> Every write in the order it was made: when it reached the mailbox, where to, and what. </summary>
        public readonly List<(long At, string Address, byte[] Data)> Written = new();

        public int Reads;

        public bool CarriesLive => true;

        /// <summary> Lets a test answer a write in the mailbox's place: what it returns is the answer, with nothing stored. Null: as usual. </summary>
        public Func<string, PutResult?>? PutAnswer;

        /// <summary> How many writes were asked for, taken or not. </summary>
        public int Puts;

        public Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
        {
            Puts++;
            if (PutAnswer?.Invoke(address) is { } answer)
                return Task.FromResult(answer);

            Written.Add((clock.Now + Up, address, (byte[])data.Clone()));
            return Task.FromResult(PutResult.Stored);
        }

        /// <summary> Puts something in a box as the mailbox itself would, or somebody on the way: there at once. </summary>
        public void Plant(string address, byte[] data) => Written.Add((clock.Now, address, (byte[])data.Clone()));

        /// <summary> The box the mailbox had at an address at a moment: its place in <see cref="Written"/>, or -1 for none. </summary>
        public int Latest(string address, long at)
        {
            var best = -1;
            for (var i = 0; i < Written.Count; i++)
            {
                if (Written[i].Address == address && Written[i].At <= at && (best < 0 || Written[i].At >= Written[best].At))
                    best = i;
            }

            return best;
        }

        /// <summary> How many boxes reached an address from one moment up to another. </summary>
        public int Count(string address, long from, long to) => Written.Count(w => w.Address == address && w.At >= from && w.At < to);

        public Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
        {
            Reads++;
            var at = clock.Now - Down;
            var read = new MailRead();
            foreach (var address in addresses)
            {
                var i = Latest(address, at - Lies);
                if (i < 0 || at - Written[i].At > (long)MemoryMailbox.LiveLasts.TotalMilliseconds)
                    continue;

                read.Ages[address] = (int)(at - Written[i].At);
                var tag = i.ToString();
                if (have != null && have.TryGetValue(address, out var known) && known == tag)
                    read.Same.Add(address);
                else
                    read.Found[address] = (tag, Written[i].Data);
            }

            return Task.FromResult<MailRead?>(read);
        }
    }

    // ---- two screens ----

    /// <summary> One of the two screens: the mode's real state on this screen's own clock, and the real live work. </summary>
    private sealed class Screen
    {
        public required string Me, Them;
        public required PairLive Live;
        public required byte[] Device;
        public required PairLink Partner, Other;

        public readonly IntimateState State = new();

        /// <summary> Stands in for the partner's body as this screen's engine has it. </summary>
        public readonly object Body = new();

        /// <summary> This screen's own clock against the scene's, in microseconds: every computer counts from its own start. </summary>
        public long Offset;

        public long FrameStep = 16_667, NextFrame;

        /// <summary> What this screen's engine sees: the plug is in, the partner is drawn, a loop plays. </summary>
        public bool In = true, Here = true, Loop = true, Gives;

        /// <summary> Entwine, adult content, the mode's switch and its sharing are all on. Off: nothing is said and nothing is taken. </summary>
        public bool Sharing = true;

        /// <summary> Pets and holds are on, and the setups of pairs are used. </summary>
        public bool Acts = true, AcceptFromPairs = true;

        /// <summary> The game is closed: nothing happens here any more. </summary>
        public bool Stopped;

        /// <summary> The boxes this screen reads, as of the last <see cref="Pair.Meet"/>. </summary>
        public List<string> Hears = [];

        /// <summary> Every record the live work handed on, and how many of them changed the flow here. </summary>
        public readonly List<IntimateIn> Taken = new();
        public int Changed, Asked;

        // The service knows a partner once the mode was on, and keeps naming them after it ended.
        private bool known, said;
        private int askedFor = -1;

        public long Now(Pair pair) => pair.Micros + Offset;

        public bool Press(Pair pair, IntimateButton button) => State.Press(button, Now(pair));

        public bool InStep(Pair pair) => State.InStep(Now(pair));

        /// <summary> When this screen's climax begins or began, in microseconds on the scene's clock. </summary>
        public long ClimaxAt => State.Flow.ClimaxAt - Offset;

        public void Frame(Pair pair)
        {
            if (Stopped)
                return;

            var now = Now(pair);
            State.Step(new IntimateSeen(In, In ? Body : null, Here, Loop, true), Gives, now, FrameStep / 1_000_000f);
            known |= State.Active;
            Tick(now);
            Live.WriteAsync(default).Wait();

            // The mailbox holds a question until one of its boxes is written: here it is asked once there is news.
            var news = 0;
            foreach (var address in Hears)
                news += pair.Box.Latest(address, pair.Clock.Now - pair.Box.Down - pair.Box.Lies) + 1;
            if (news == askedFor)
                return;

            var reads = pair.Box.Reads;
            Live.ReadAsync(default).Wait();
            if (pair.Box.Reads == reads)
                return;

            askedFor = news;
            Asked++;
        }

        /// <summary>
        /// What the plugin does each frame between the mode's state and the live work: PairService.IntimateTick, with
        /// IntimateService.TryShare, Told and Hear.
        /// </summary>
        private void Tick(long now)
        {
            // TryShare: nothing with its sharing off, or before there ever was a partner.
            if (!Sharing || !known || !Partner.Share)
            {
                if (said)
                {
                    said = false;
                    Live.NoIntimate();
                }

                return;
            }

            said = true;
            var dirty = State.Dirty;
            if (Live.SayIntimate(Them, State.Says, State.Share(now), dirty) && dirty)
                State.Dirty = false;

            if (!Live.TakeIntimate(out var heard))
                return;

            // Hear: only while it is on here, with exactly this character.
            Taken.Add(heard);
            if (State.Active && heard.From == Them && State.Hear(heard.Says, heard.Flow, IntimateBridge.Before(now, heard.Age), heard.TheirsWinsTies, now))
                Changed++;
        }
    }

    /// <summary> Aria's screen and Mira's, with Brio's live work beside them, on one mailbox. Aria's plug is the one in. </summary>
    private sealed class Pair
    {
        public const long Start = 1_800_000_000_000;

        public readonly Clock Clock = new() { Now = Start };
        public readonly FarBox Box;
        public readonly Screen A, M;
        public readonly PairLive B;
        public readonly byte[] AriaMira = RandomNumberGenerator.GetBytes(32), AriaBrio = RandomNumberGenerator.GetBytes(32), MiraBrio = RandomNumberGenerator.GetBytes(32);
        private readonly byte[] deviceB = RandomNumberGenerator.GetBytes(32);

        /// <summary> Microseconds since the scene began. </summary>
        public long Micros;

        public Pair(int up = 0, int down = 0)
        {
            Box = new FarBox(Clock) { Up = up, Down = down };

            // Each computer has its own clock on the wall too, a few seconds off the other's.
            A = new Screen
            {
                Me = Aria, Them = Mira, Live = new PairLive(Box, Clock.Read, Clock.Read), Device = RandomNumberGenerator.GetBytes(32),
                Partner = Link(Mira, AriaMira), Other = Link(Brio, AriaBrio), Offset = 5_000_000, Gives = true,
            };
            M = new Screen
            {
                Me = Mira, Them = Aria, Live = new PairLive(Box, Clock.Read, () => Clock.Read() + 4200), Device = RandomNumberGenerator.GetBytes(32),
                Partner = Link(Aria, AriaMira), Other = Link(Brio, MiraBrio), Offset = 987_654_321_000, FrameStep = 6_944,
            };
            B = new PairLive(Box, Clock.Read, Clock.Read);
            Meet();
        }

        /// <summary> Each screen's lists of who is told and who is heard, built as PairService.LiveUpdate builds them. </summary>
        public void Meet()
        {
            foreach (var screen in new[] { A, M })
            {
                var (tell, hear) = (new List<PairLink>(), new List<PairLink>());
                var hearActs = screen.Acts && screen.AcceptFromPairs;
                if (screen.Acts || screen.Sharing)
                {
                    foreach (var link in new[] { screen.Partner, screen.Other })
                    {
                        if (link.Share)
                            tell.Add(link);
                        if (hearActs || (screen.Sharing && link.Share))
                            hear.Add(link);
                    }
                }

                screen.Live.Update(screen.Me, screen.Device, tell, hear, Everyone, screen.Acts, hearActs);
                screen.Hears = hear.Select(link => PairCrypto.LiveAddress(link.SecretBytes()!, link.Identity)).ToList();
            }

            B.Update(Brio, deviceB, [Link(Aria, AriaBrio), Link(Mira, MiraBrio)], [Link(Aria, AriaBrio), Link(Mira, MiraBrio)], Everyone);
        }

        /// <summary> The box Aria writes for Mira, Mira's for Aria, and the two Brio would be told through. </summary>
        public string ToMira => PairCrypto.LiveAddress(AriaMira, Aria);
        public string ToAria => PairCrypto.LiveAddress(AriaMira, Mira);
        public string AriaToBrio => PairCrypto.LiveAddress(AriaBrio, Aria);
        public string MiraToBrio => PairCrypto.LiveAddress(MiraBrio, Mira);

        /// <summary> Milliseconds since the scene began. </summary>
        public double Ms => Micros / 1000.0;

        private void At(long micros)
        {
            Micros = micros;
            Clock.Now = Start + micros / 1000;
        }

        /// <summary> Time passes, each screen at its own frame rate (Aria 60 a second, Mira 144). </summary>
        public void Run(double milliseconds, Action? each = null) => Until(() => false, milliseconds, each);

        /// <summary> Goes on until something is so; how long that took in milliseconds, or NaN when it was not so within the time. </summary>
        public double Until(Func<bool> so, double most, Action? each = null)
        {
            var began = Micros;
            var until = Micros + (long)(most * 1000.0);
            while (true)
            {
                var next = A.NextFrame <= M.NextFrame ? A : M;
                if (next.NextFrame > until)
                    break;

                At(next.NextFrame);
                next.NextFrame += next.FrameStep;
                next.Frame(this);
                each?.Invoke();
                if (so())
                    return (Micros - began) / 1000.0;
            }

            At(until);
            return double.NaN;
        }

        /// <summary> The plug is in on both screens until intimate mode is on on both, and what each says has settled. </summary>
        public Pair Begin()
        {
            Until(() => A.State.Active && M.State.Active, 3000);
            Run(700);
            return this;
        }

        /// <summary> Both flows are at the same change, the same pace, and both have a climax or neither. </summary>
        public bool Agree => A.State.Flow.Rev == M.State.Flow.Rev && A.State.Flow.Step == M.State.Flow.Step && A.State.Flow.HasClimax == M.State.Flow.HasClimax;

        /// <summary> How much later Mira's climax begins than Aria's, in milliseconds. </summary>
        public double Apart => (M.ClimaxAt - A.ClimaxAt) / 1000.0;

        /// <summary> The kinds of the records in the newest box at an address, in order; null for no box. </summary>
        public List<byte>? Kinds(string address, byte[] secret, string sender)
        {
            var at = Box.Latest(address, long.MaxValue);
            if (at < 0 || !PairCrypto.TryOpenLive(secret, sender, address, Box.Written[at].Data, out var plain))
                return null;

            var kinds = new List<byte>();
            for (var i = 0; i < plain[16]; i++)
                kinds.Add(plain[17 + i * 30 + 4]);
            return kinds;
        }
    }

    // ---- boxes made by hand ----

    private static byte[] IntimateRecord(IntimateWire.Says says, IntimateShared flow)
    {
        var record = new byte[IntimateWire.Bytes];
        IntimateWire.Write(record, says, flow, default);
        return record;
    }

    private static byte[] ActRecord(uint serial, ActKind kind, ushort before = 0)
    {
        var record = new byte[30];
        BinaryPrimitives.WriteUInt32LittleEndian(record, serial);
        record[4] = (byte)kind;
        record[5] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(10), PairCrypto.PlaceTag("Head"));
        record[18] = 128;
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(27), before);
        record[29] = 2;
        return record;
    }

    /// <summary> What a live box says before it is locked: whose session, its own time, and its records. </summary>
    private static byte[] Content(ulong session, long time, int count, params byte[][] records)
    {
        var plain = new byte[PairCrypto.LiveBytes];
        BinaryPrimitives.WriteUInt64LittleEndian(plain, session);
        BinaryPrimitives.WriteInt64LittleEndian(plain.AsSpan(8), time);
        plain[16] = (byte)count;
        for (var i = 0; i < records.Length; i++)
            records[i].CopyTo(plain, 17 + i * 30);
        return plain;
    }

    // ---- Entwine 0.19 ----

    /// <summary>
    /// What Entwine 0.19.2.0 makes of a live box: its PairLive.Accept, End and Named as they stand at commit 61046b2,
    /// copied line for line. Only where its fields live differs (they are here instead of in PairLive and its In),
    /// and its three settings are written out as the numbers they have there. For showing that a plugin from before
    /// intimate mode makes of a box with the new record exactly what it makes of the same box without it.
    /// </summary>
    private sealed class Old019(string myIdentity, byte[] secret, string[] around, Func<long> wallClock)
    {
        private static readonly TimeSpan Fresh = TimeSpan.FromMilliseconds(400), HoldFresh = TimeSpan.FromSeconds(1), ClockSlack = TimeSpan.FromSeconds(60);
        private const int RecordBytes = 30, HeaderBytes = 17;

        public sealed class In
        {
            public bool Known;
            public ulong Session;
            public uint Highest;
            public readonly Dictionary<uint, (long SeenAt, LiveIn Last)> Holds = new();
        }

        public readonly In State = new();
        public readonly List<(long Due, LiveIn Act)> pending = new();
        public readonly List<LiveIn> ready = new();

        public void Accept(string from, In state, ReadOnlySpan<byte> content, int age, long now)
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
                if (record[4] > (byte)ActKind.Hold)
                    continue;

                // A slap from a plugin from before slapping was taken out is played as a pet, of as many strokes as one usually has.
                var kind = ActKinds.Played((ActKind)record[4]);
                var tag = BinaryPrimitives.ReadUInt32LittleEndian(record[6..]);
                var before = BinaryPrimitives.ReadUInt16LittleEndian(record[27..]);
                var target = tag == 0 ? myIdentity : Named(tag);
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
        private string Named(uint tag)
        {
            foreach (var identity in around)
            {
                if (identity != myIdentity && PairCrypto.TargetTag(secret, identity) == tag)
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

        /// <summary> One box in, and what it made of it, in words: what it plays at once, what a little later, and what it keeps. </summary>
        public string Read(byte[] content, int age, long now)
        {
            ready.Clear();
            pending.Clear();
            Accept(Aria, State, content, age, now);
            static string Say(LiveIn a) => $"{a.Kind} #{a.Serial} {(a.Right ? "right" : "left")} on {a.Target} place {a.Place:X8} at {a.On} strength {a.Strength:F3} way {a.Way} pull {a.Pull} strokes {a.Strokes}{(a.Ended ? " over" : string.Empty)}";
            return $"now: {string.Join("; ", ready.Select(Say))} | later: {string.Join("; ", pending.Select(p => $"+{p.Due - now} ms {Say(p.Act)}"))} | highest pet {State.Highest}, holds {string.Join(",", State.Holds.Keys.OrderBy(k => k))}";
        }
    }

    private static readonly IntimateWire.Says SaysOn = IntimateWire.Says.On;

    private static void Intimate(T t)
    {
        IntimateAndOld019(t);
        IntimateTenRecords(t);
        IntimateRoundTrip(t);
        IntimateRefused(t);
        IntimateWhoAndWhen(t);
        IntimateHowOften(t);
        IntimateAndActs(t);
        IntimateBothPress(t);
        IntimateWrap(t);
        IntimateJoinsLate(t);
        IntimateDelays(t);
    }

    // ---- a plugin from before intimate mode ----

    private static void IntimateAndOld019(T t)
    {
        // The same evening twice: Aria's hand pets Mira, takes hold, moves, lets go, pets again. Once with intimate
        // mode on with Mira and a press now and then, once without. Every box Aria's plugin writes for Mira is read
        // by 0.19's own loop.
        (List<string> Said, List<List<byte>> Kinds) Evening(bool intimate)
        {
            var clock = new Clock();
            var box = new FarBox(clock);
            var secret = RandomNumberGenerator.GetBytes(32);
            var aria = new PairLive(box, clock.Read, clock.Read);
            aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
            var old = new Old019(Mira, secret, Everyone, clock.Read);
            var address = PairCrypto.LiveAddress(secret, Aria);
            var said = new List<string>();
            var kinds = new List<List<byte>>();
            ushort rev = 3;

            void Box(int afterMs, bool press = false)
            {
                clock.Pass(afterMs);
                if (intimate)
                    aria.SayIntimate(Mira, SaysOn, new IntimateShared(press ? ++rev : rev, 1, true, 300, true), press);
                var before = box.Written.Count;
                aria.WriteAsync(default).Wait();
                if (box.Written.Count == before)
                {
                    said.Add("no box");
                    kinds.Add([]);
                    return;
                }

                PairCrypto.TryOpenLive(secret, Aria, address, box.Written[^1].Data, out var plain);
                var these = new List<byte>();
                for (var i = 0; i < plain[16]; i++)
                    these.Add(plain[17 + i * 30 + 4]);
                kinds.Add(these);
                clock.Pass(30);
                said.Add(old.Read(plain, 30, clock.Now));
            }

            aria.Did(Pet(1, Mira));
            clock.Pass(120);
            aria.Did(Hold(2, Mira));
            Box(20, press: true);
            aria.HoldOn(2, false, new Vector2(0.01f, 0f), new Vector3(0.02f, 0.02f, 0f));
            Box(300, press: true);
            Box(2500);
            aria.LetGo(2, false);
            Box(600);
            aria.Did(Pet(3, Mira, strength: 0.5f));
            Box(100);
            return (said, kinds);
        }

        var with = Evening(intimate: true);
        var without = Evening(intimate: false);
        byte tap = (byte)ActKind.Tap, hold = (byte)ActKind.Hold, mode = IntimateWire.Kind;
        t.Check("0.19: the boxes it reads here hold the new record beside a pet and a hold, beside a hold alone, alone, and beside a pet",
            with.Kinds.Count == 5 && with.Kinds[0].SequenceEqual([tap, hold, mode]) && with.Kinds[1].SequenceEqual([tap, hold, mode]) && with.Kinds[2].SequenceEqual([hold, mode])
            && with.Kinds[3].SequenceEqual([mode]) && with.Kinds[4].SequenceEqual([tap, mode]));
        t.Check("0.19: the same evening without intimate mode gives the same boxes less that record",
            without.Kinds.Count == 5 && without.Kinds[0].SequenceEqual([tap, hold]) && without.Kinds[1].SequenceEqual([tap, hold]) && without.Kinds[2].SequenceEqual([hold])
            && without.Kinds[3].Count == 0 && without.Kinds[4].SequenceEqual([tap]));
        t.Check("0.19: its record loop makes of every box with the record exactly what it makes of the box without: the same pet, the same hold, at the same moments, and nothing else",
            with.Said.SequenceEqual(without.Said) && with.Said.All(s => s != "no box"));
        t.Check("0.19: it plays the pet and takes up the hold, hears the hold move, go on and end, and plays the later pet; the record never counts as a pet",
            with.Said[0].Contains("now: Hold #2 left on Mira Sol@42") && with.Said[0].Contains("later: +0 ms Tap #1 right on Mira Sol@42") && with.Said[0].EndsWith("highest pet 1, holds 2")
            && with.Said[1].StartsWith("now: Hold #2") && with.Said[1].Contains("later:  |") && with.Said[2].StartsWith("now:  | later:  | highest pet 1, holds 2")
            && with.Said[3].Contains("Hold #2") && with.Said[3].Contains(" over") && with.Said[3].EndsWith("highest pet 1, holds ")
            && with.Said[4].Contains("Tap #3") && with.Said[4].EndsWith("highest pet 3, holds "));

        // Wherever the record sits among the others, and whatever its bytes: 0.19 reads the pet and the hold beside it.
        var secret = RandomNumberGenerator.GetBytes(32);
        long now = 1_800_000_000_000;
        var orders = new List<string>();
        var record = IntimateRecord(SaysOn | IntimateWire.Says.Left, new IntimateShared(65535, 4, true, -3_600_000, true));
        foreach (var order in new[] { "pet hold", "mode pet hold", "pet mode hold", "pet hold mode" })
        {
            var old = new Old019(Mira, secret, Everyone, () => now);
            var records = order.Split(' ').Select(what => what == "pet" ? ActRecord(5, ActKind.Tap, 60) : what == "hold" ? ActRecord(6, ActKind.Hold) : record).ToArray();
            orders.Add(old.Read(Content(77, now, records.Length, records), 40, now));
        }

        t.Check($"0.19: the record first, in the middle or last, with the largest numbers it can hold: the pet and the hold beside it are read as without it ({orders[0]})",
            orders.All(o => o == orders[0]) && orders[0].Contains("Hold #6") && orders[0].Contains("Tap #5") && orders[0].EndsWith("highest pet 5, holds 6"));
        t.Check($"0.19: the record is {IntimateWire.Bytes} bytes like any other, of kind {IntimateWire.Kind} (0.19 skips every kind above {(int)ActKind.Hold}), with 0 where a pet has its number",
            IntimateWire.Bytes == 30 && IntimateWire.Kind > (byte)ActKind.Hold && BinaryPrimitives.ReadUInt32LittleEndian(record) == 0 && record[4] == IntimateWire.Kind
            && BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(27)) == 0);
    }

    private static void IntimateTenRecords(T t)
    {
        // Eight pets inside a quarter of a second, a hold with each hand, and intimate mode: eleven things for ten places.
        (byte[] Plain, PairLive Mira, Clock Clock, byte[] Secret) Full(bool intimate)
        {
            var clock = new Clock();
            var box = new FarBox(clock);
            var secret = RandomNumberGenerator.GetBytes(32);
            var aria = new PairLive(box, clock.Read, clock.Read);
            var mira = new PairLive(box, clock.Read, clock.Read);
            aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
            mira.Update(Mira, RandomNumberGenerator.GetBytes(32), [Link(Aria, secret)], [Link(Aria, secret)], Everyone);
            for (var k = 1; k <= 8; k++)
            {
                aria.Did(Pet(k, Mira));
                clock.Pass(30);
            }

            aria.Did(Hold(9, Mira));
            aria.Did(Hold(10, Mira) with { Right = true });
            if (intimate)
                aria.SayIntimate(Mira, SaysOn, new IntimateShared(12, 4, true, 250, true), true);
            aria.WriteAsync(default).Wait();
            var address = PairCrypto.LiveAddress(secret, Aria);
            PairCrypto.TryOpenLive(secret, Aria, address, box.Written[^1].Data, out var plain);
            return (plain, mira, clock, secret);
        }

        static (List<byte> Kinds, List<uint> Serials) Listed(byte[] plain)
        {
            var (kinds, serials) = (new List<byte>(), new List<uint>());
            for (var i = 0; i < plain[16]; i++)
            {
                kinds.Add(plain[17 + i * 30 + 4]);
                serials.Add(BinaryPrimitives.ReadUInt32LittleEndian(plain.AsSpan(17 + i * 30)));
            }

            return (kinds, serials);
        }

        var full = Full(intimate: true);
        var plain = Full(intimate: false);
        var (kinds, serials) = Listed(full.Plain);
        var (plainKinds, plainSerials) = Listed(plain.Plain);
        t.Check($"ten records: a box has room for ten ({PairCrypto.LiveBytes} bytes: 17 of its own and 10 of 30), and without intimate mode it takes the eight pets and both holds as ever",
            17 + 10 * 30 <= PairCrypto.LiveBytes && plainKinds.Count == 10 && plainKinds.Count(k => k == (byte)ActKind.Tap) == 8 && plainKinds.Count(k => k == (byte)ActKind.Hold) == 2
            && plainSerials.SequenceEqual(Enumerable.Range(1, 10).Select(k => (uint)k)));
        t.Check("ten records: intimate mode's record takes one of the ten, the last one: the oldest pet is left out for it, never a hold",
            kinds.Count == 10 && kinds.Take(7).All(k => k == (byte)ActKind.Tap) && kinds[7] == (byte)ActKind.Hold && kinds[8] == (byte)ActKind.Hold && kinds[9] == IntimateWire.Kind
            && serials.SequenceEqual(new uint[] { 2, 3, 4, 5, 6, 7, 8, 9, 10, 0 }));

        // Mira's plugin of today reads all ten: seven pets, two holds, and what Aria's screen says.
        full.Clock.Pass(20);
        full.Mira.SayIntimate(Aria, SaysOn, new IntimateShared(0, 3, false, 0), true);
        full.Mira.ReadAsync(default).Wait();
        var acts = new List<LiveIn>();
        for (var k = 0; k < 20; k++)
        {
            full.Mira.Take(acts);
            full.Clock.Pass(20);
        }

        var took = full.Mira.TakeIntimate(out var heard);
        t.Check("ten records: the partner's plugin reads all ten: seven pets, two holds, and the record",
            acts.Count(a => a.Kind == ActKind.Tap) == 7 && acts.Count(a => a.Kind == ActKind.Hold && !a.Ended) == 2 && took && heard is { From: Aria, Says: IntimateWire.Says.On } && heard.Flow is { Rev: 12, Step: 4, HasClimax: true, Mine: true });

        // And 0.19 reads the nine it knows.
        var old = new Old019(Mira, full.Secret, Everyone, full.Clock.Read);
        var said = old.Read(full.Plain, 20, full.Clock.Now);
        t.Check("ten records: 0.19 reads the same box without trouble: seven pets, two holds",
            old.pending.Count == 7 && old.ready.Count == 2 && old.State.Highest == 8 && old.State.Holds.Count == 2 && said.Length > 0);
    }

    // ---- there and back ----

    private static void IntimateRoundTrip(T t)
    {
        var pair = new Pair().Begin();
        var (a, m) = (pair.A, pair.M);
        a.Press(pair, IntimateButton.Slower);
        pair.Run(40);
        a.Press(pair, IntimateButton.Slower);
        pair.Run(40);
        var pressed = a.Press(pair, IntimateButton.Climax);
        pair.Run(500);
        var heard = m.Taken.Count > 0 ? m.Taken[^1] : default;
        var kinds = pair.Kinds(pair.ToMira, pair.AriaMira, Aria);
        t.Check("round trip: what Aria's screen says is one record in the box she writes for Mira", kinds is [IntimateWire.Kind]);
        t.Check($"round trip: it arrives on Mira's screen as it was said: from whom, that it is on, the pace, the number of the change, the climax and whose it is ({heard.Flow})",
            pressed && heard is { From: Aria, Says: IntimateWire.Says.On } && heard.Flow is { Rev: 3, Step: 1, HasClimax: true, Mine: true } && heard.Age is >= 0 and < 250);
        t.Check($"round trip: and the moment of the climax with it, on a clock of Mira's own that counts from {(m.Offset - a.Offset) / 86_400_000_000.0:F0} days before Aria's: the two begin {pair.Apart:F1} ms apart",
            pair.Agree && m.State.Flow is { Rev: 3, Step: 1, HasClimax: true, ClimaxIsMine: false } && a.State.Flow.ClimaxIsMine && Math.Abs(pair.Apart) < 4);
        t.Check("round trip: the lower name wins a tie, and both screens know which that is: on Mira's, Aria's change counts; on Aria's, Mira's does not",
            string.CompareOrdinal(Aria, Mira) < 0 && m.Taken.All(h => h.TheirsWinsTies) && a.Taken.Count > 0 && a.Taken.All(h => !h.TheirsWinsTies && h.From == Mira));
        t.Check("round trip: Mira's menu says who did it", m.State is { LastBy: IntimateWho.Partner, LastDid: IntimateDid.Climax } && a.State is { LastBy: IntimateWho.Me, LastDid: IntimateDid.Climax });

        // The game hitches: nothing is said for 700 ms, and the box is written after that; and again a second later
        // without a word in between. The time to the climax has moved on each time.
        var clock = new Clock();
        var box = new FarBox(clock);
        var secret = RandomNumberGenerator.GetBytes(32);
        var aria = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
        aria.SayIntimate(Mira, SaysOn, new IntimateShared(1, 3, true, 600, true), true);
        var times = new List<int>();
        foreach (var wait in new[] { 700, 1000, 4_000_000 })
        {
            clock.Pass(wait);
            aria.WriteAsync(default).Wait();
            var address = PairCrypto.LiveAddress(secret, Aria);
            if (PairCrypto.TryOpenLive(secret, Aria, address, box.Written[^1].Data, out var plain) && IntimateWire.TryRead(plain.AsSpan(17, 30), out _, out var written, out _))
                times.Add(written.ClimaxIn);
        }

        t.Check($"round trip: a record written some time after it was said carries the time to the climax as it is at the write (said: in 600 ms; written 700 ms, 1.7 s and over an hour later: {string.Join(", ", times)})",
            times.SequenceEqual([-100, -1100, -3_600_000]));
    }

    private static void IntimateRefused(T t)
    {
        // Aria's game is closed; what is in her box from here on is made by hand, each box newer than the last.
        var pair = new Pair().Begin();
        var m = pair.M;
        pair.A.Stopped = true;
        pair.Run(200);
        var (taken, rev) = (m.Taken.Count, m.State.Flow.Rev);
        const ulong session = 4242;
        var wronglyTaken = new List<string>();

        void Try(string what, Func<byte[]> plain, byte[]? lockedWith = null)
        {
            pair.Run(120);
            pair.Box.Plant(pair.ToMira, PairCrypto.SealLive(lockedWith ?? pair.AriaMira, Aria, pair.ToMira, plain()));
            pair.Run(400);
            if (m.Taken.Count != taken || m.State.Flow.Rev != rev || m.State.Flow.HasClimax)
                wronglyTaken.Add(what);
        }

        byte[] Changed(Action<byte[]> change)
        {
            var record = IntimateRecord(SaysOn, new IntimateShared((ushort)(rev + 1), 0, true, 500, true));
            change(record);
            return Content(session, pair.Clock.Now, 1, record);
        }

        Try("a pace that is none", () => Changed(r => r[10] = (byte)IntimatePace.Speeds.Length));
        Try("a climax that is neither on nor off", () => Changed(r => r[11] = 3));
        Try("a climax more than a minute away", () => Changed(r => BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(16), 60_001)));
        Try("a climax more than an hour ago", () => Changed(r => BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(16), -3_600_001)));
        Try("a number where a pet has its own", () => Changed(r => BinaryPrimitives.WriteUInt32LittleEndian(r, 7)));
        Try("a kind nobody knows", () => Changed(r => r[4] = 17));
        Try("a box that says it holds more than fits", () => Content(session, pair.Clock.Now, 11, IntimateRecord(SaysOn, new IntimateShared((ushort)(rev + 1), 0, true, 500, true))));
        Try("a box whose own time is minutes off", () => Content(session, pair.Clock.Now + 180_000, 1, IntimateRecord(SaysOn, new IntimateShared((ushort)(rev + 1), 0, true, 500, true))));
        Try("a box locked by somebody else", () => Changed(_ => { }), RandomNumberGenerator.GetBytes(32));
        t.Check($"refused: a record that says what no flow can be is not taken, nor a box that cannot be Aria's ({(wronglyTaken.Count == 0 ? "9 of 9 refused" : "taken: " + string.Join(", ", wronglyTaken))})", wronglyTaken.Count == 0);

        // The same by hand, with nothing wrong: taken.
        pair.Run(120);
        pair.Box.Plant(pair.ToMira, PairCrypto.SealLive(pair.AriaMira, Aria, pair.ToMira, Content(session, pair.Clock.Now, 1, IntimateRecord(SaysOn, new IntimateShared((ushort)(rev + 1), 0, true, 500, true)))));
        pair.Run(400);
        t.Check("refused: the same box with nothing wrong in it is taken", m.Taken.Count == taken + 1 && m.State.Flow.Rev == rev + 1 && m.State.Flow is { Step: 0, HasClimax: true });
    }

    // ---- who it is taken from, and when ----

    private static void IntimateWhoAndWhen(T t)
    {
        // Both screens begin by themselves; each says "on" at once; "in step" follows the other's own word.
        var pair = new Pair();
        var (a, m) = (pair.A, pair.M);
        var none = !a.InStep(pair) && !m.InStep(pair);
        pair.Until(() => a.State.Active && m.State.Active, 3000);
        var began = pair.Ms;
        var soon = pair.Until(() => a.InStep(pair) && m.InStep(pair), 2000);
        t.Check($"in step: each screen begins by what its own engine sees, {began / 1000:F2} s after the plug is in; {soon:F0} ms later both have heard the other's \"on\" and say \"Same pace on both screens\"",
            none && Math.Abs(began - 1200) < 40 && soon < 250 && a.Taken.Count > 0 && m.Taken.Count > 0);

        // On Mira's screen the plug is not in: nothing Aria's screen says begins it there.
        pair = new Pair();
        (a, m) = (pair.A, pair.M);
        m.In = false;
        pair.Run(2500);
        a.Press(pair, IntimateButton.Slower);
        a.Press(pair, IntimateButton.Climax);
        pair.Run(3000);
        var toMira = pair.Box.Count(pair.ToMira, 0, long.MaxValue);
        t.Check($"never begun by a record: with the plug not in on Mira's screen, {toMira} records from Aria's (a pace, a climax) begin nothing there, and nothing of them is taken",
            a.State.Active && toMira >= 4 && !m.State.Active && m.State.Shown == 0f && m.Taken.Count == 0 && m.State.Flow.Rev == 0 && !m.State.Flow.HasClimax);
        t.Check("never begun by a record: Aria's menu says \"Only on your screen\" meanwhile, and Mira's screen writes nothing", !a.InStep(pair) && pair.Box.Count(pair.ToAria, 0, long.MaxValue) == 0);
        m.In = true;
        var on = pair.Until(() => m.State.Active, 3000);
        var took = pair.Until(() => m.InStep(pair) && pair.Agree, 500);
        t.Check($"never begun by a record: once Mira's own engine sees it ({on / 1000:F2} s after the plug is in there), her screen takes what Aria's says {took:F0} ms later and is where Aria's is",
            Math.Abs(on - 1200) < 40 && took < 60 && m.State.Flow is { Step: 2, HasClimax: true } && pair.Until(() => a.InStep(pair), 400) < 400);

        // Mira does not share with Aria: she tells her nothing, and takes nothing from her.
        pair = new Pair();
        (a, m) = (pair.A, pair.M);
        m.Partner.Share = false;
        pair.Meet();
        pair.Begin();
        a.Press(pair, IntimateButton.Slower);
        pair.Run(2500);
        var refusedByLive = !m.Live.SayIntimate(Aria, SaysOn, m.State.Share(m.Now(pair)), true) && !m.Live.TakeIntimate(out _);
        pair.Run(1500);
        t.Check("not shared with: a pair the user shares nothing with is told nothing of intimate mode, and nothing they say of it is taken, also when the live work is asked to all the same",
            a.State.Active && m.State.Active && refusedByLive && pair.Box.Count(pair.ToAria, 0, long.MaxValue) == 0 && m.Taken.Count == 0 && m.State.Flow is { Rev: 0, Step: IntimatePace.Start } && !m.InStep(pair) && !a.InStep(pair));

        // Brio's plugin says it is in intimate mode with Mira, who is in it with Aria: nobody but the partner is heard.
        pair = new Pair().Begin();
        (a, m) = (pair.A, pair.M);
        var taken = m.Taken.Count;
        pair.B.SayIntimate(Mira, SaysOn, new IntimateShared(40, 0, true, 300, true), true);
        pair.Run(2500, () =>
        {
            pair.B.SayIntimate(Mira, SaysOn, new IntimateShared(40, 0, true, 300, true), false);
            pair.B.WriteAsync(default).Wait();
        });
        var fromBrio = pair.Box.Count(PairCrypto.LiveAddress(pair.MiraBrio, Brio), 0, long.MaxValue);
        t.Check($"not the partner: {fromBrio} records from another pair, in that pair's own box, are not handed on while intimate mode is on with somebody else",
            fromBrio >= 2 && m.Taken.Count > taken && m.Taken.All(h => h.From == Aria) && m.State.Flow is { Rev: 0, HasClimax: false } && pair.Agree);

        // Aria's game closes. Her last record is in the box; Mira's screen begins four seconds later.
        pair = new Pair();
        (a, m) = (pair.A, pair.M);
        m.In = false;
        pair.Run(2000);
        a.Press(pair, IntimateButton.Climax);
        pair.Run(300);
        a.Stopped = true;
        pair.Run(2500);
        m.In = true;
        pair.Until(() => m.State.Active, 3000);
        pair.Run(1500);
        t.Check($"stale: what a screen said more than {PairLive.IntimateFresh.TotalSeconds:0} s ago is not taken when intimate mode begins here: no climax from a game that has closed, and \"Only on your screen\"",
            m.State.Active && m.Taken.Count == 0 && !m.State.Flow.HasClimax && !m.InStep(pair));

        // A box of an earlier round played back by the mailbox as if written just now.
        pair = new Pair().Begin();
        (a, m) = (pair.A, pair.M);
        a.Press(pair, IntimateButton.Faster);
        a.Press(pair, IntimateButton.Slower);
        a.Press(pair, IntimateButton.Climax);
        pair.Run(400);
        var old = pair.Box.Written[pair.Box.Latest(pair.ToMira, long.MaxValue)].Data;
        var hadClimax = m.State.Flow is { Rev: 3, HasClimax: true };
        a.In = m.In = false;
        pair.Until(() => !a.State.Active && !m.State.Active, 40_000);
        pair.Run(1000);
        a.In = m.In = true;
        pair.Begin();
        var fresh = pair.Agree && m.State.Flow is { Rev: 0, HasClimax: false };
        pair.Box.Plant(pair.ToMira, old);
        pair.Run(90);
        var replayed = m.State.Flow is { Rev: 0, HasClimax: false };
        pair.Run(2000);
        t.Check("played back: a box of an earlier round, played back by the mailbox as new, starts no climax: a box older than the last one read says nothing",
            hadClimax && fresh && replayed && m.State.Flow is { Rev: 0, HasClimax: false } && pair.Agree && m.InStep(pair));

        // A partner whose plugin is from before intimate mode, or who has it switched off: this screen goes on alone.
        pair = new Pair();
        (a, m) = (pair.A, pair.M);
        m.Sharing = false;
        pair.Meet();
        pair.Begin();
        a.Press(pair, IntimateButton.Faster);
        pair.Run(8000);
        t.Check("older partner: one who says nothing of intimate mode (Entwine 0.19, or the switch off) leaves this screen on by itself: \"Only on your screen\", and its buttons work",
            a.State.Active && !a.InStep(pair) && a.Taken.Count == 0 && a.State.Flow.Step == 4 && pair.Box.Count(pair.ToAria, 0, long.MaxValue) == 0);

        // The partner's game closes in the middle of it.
        pair = new Pair().Begin();
        (a, m) = (pair.A, pair.M);
        var last = pair.Box.Written[pair.Box.Latest(pair.ToAria, long.MaxValue)].At - Pair.Start;
        m.Stopped = true;
        var lapsed = pair.Until(() => !a.InStep(pair), 8000);
        t.Check($"in step: when the partner's screen falls silent, \"Same pace on both screens\" goes {(pair.Ms - last) / 1000:F1} s after its last word", !double.IsNaN(lapsed) && Math.Abs(pair.Ms - last - IntimateState.InStepFor * 1000) < 250);

        // Aria leaves (/entwine intimate off): one last word, and Mira's screen goes on alone at once.
        pair = new Pair().Begin();
        (a, m) = (pair.A, pair.M);
        var (before, takenBefore) = (pair.Box.Written.Count, a.Taken.Count);
        a.State.Leave();
        var alone = pair.Until(() => !m.InStep(pair), 1000);
        pair.Run(5000);
        var after = pair.Box.Written.Skip(before).Where(w => w.Address == pair.ToMira).ToList();
        var word = m.Taken.Count > 0 ? m.Taken[^1].Says : SaysOn;
        var stillSaid = pair.Box.Written.Skip(before).Count(w => w.Address == pair.ToAria);
        t.Check($"leaving: the one who leaves says so once (\"{word}\"), and the other's screen says \"Only on your screen\" {alone:F0} ms later and goes on",
            !a.State.Active && after.Count == 1 && word == IntimateWire.Says.Left && alone < 250 && m.State.Active && !m.InStep(pair));
        t.Check($"leaving: from then on nothing the other's screen says is handed on here ({stillSaid} records in 5 s, none taken)", stillSaid >= 4 && a.Taken.Count == takenBefore);
    }

    // ---- how often ----

    private static void IntimateHowOften(T t)
    {
        var pair = new Pair().Begin();
        var (a, m) = (pair.A, pair.M);
        pair.Run(2000);

        // Nothing changes for ten seconds: once a second each way.
        var from = pair.Clock.Now;
        pair.Run(10_000);
        var (toMira, toAria) = (pair.Box.Count(pair.ToMira, from, pair.Clock.Now), pair.Box.Count(pair.ToAria, from, pair.Clock.Now));
        t.Check($"how often: while it is on and nothing changes, each screen writes its record once a second ({toMira} and {toAria} writes in 10 s)", toMira is >= 9 and <= 11 && toAria is >= 9 and <= 11);

        // Twenty presses at odd moments: each is in the partner's box within the 100 ms there has to be between two writes.
        var random = new Random(11);
        var (worst, worstHeard) = (0.0, 0.0);
        for (var k = 0; k < 20; k++)
        {
            pair.Run(300 + random.Next(1000));
            var (pressedAt, written, step) = (pair.Clock.Now, pair.Box.Written.Count, a.State.Flow.Step);
            a.Press(pair, k % 2 == 0 ? IntimateButton.Slower : IntimateButton.Faster);
            var heard = pair.Until(() => m.State.Flow.Step == a.State.Flow.Step && a.State.Flow.Step != step, 1000);
            var went = pair.Box.Written.Skip(written).First(w => w.Address == pair.ToMira).At;
            (worst, worstHeard) = (Math.Max(worst, went - pressedAt), Math.Max(worstHeard, double.IsNaN(heard) ? 9999 : heard));
        }

        t.Check($"how often: a press is written for the partner at once: after {worst:F0} ms at the most over 20 presses, and on the partner's screen after {worstHeard:F0} ms at the most (a mailbox next door)",
            worst <= PairLive.NewGap.TotalMilliseconds + 20 && worstHeard <= PairLive.NewGap.TotalMilliseconds + PairLive.Gather.TotalMilliseconds + 40);

        // A burst: five presses 30 ms apart are still only a write every 100 ms, and the last one counts.
        var burst = pair.Box.Written.Count;
        for (var k = 0; k < 5; k++)
        {
            a.Press(pair, k % 2 == 0 ? IntimateButton.Slower : IntimateButton.Faster);
            pair.Run(30);
        }

        pair.Run(600);
        var gaps = new List<long>();
        long lastAt = long.MinValue;
        foreach (var write in pair.Box.Written.Where(w => w.Address == pair.ToMira))
        {
            if (lastAt != long.MinValue)
                gaps.Add(write.At - lastAt);
            lastAt = write.At;
        }

        t.Check($"how often: never two writes to the partner's box less than {PairLive.NewGap.TotalMilliseconds:0} ms apart (the least was {gaps.Min()} ms), also through five presses in 150 ms, after which both screens agree",
            gaps.Min() >= (long)PairLive.NewGap.TotalMilliseconds && pair.Box.Written.Skip(burst).Count(w => w.Address == pair.ToMira) is >= 2 and <= 4 && pair.Agree);

        // Nobody else hears of it: Brio is paired with both, in sight, and told what hands do. His boxes stay unwritten.
        t.Check("only the partner: in all of this nothing was written for the pair who stands by", pair.Box.Count(pair.AriaToBrio, 0, long.MaxValue) == 0 && pair.Box.Count(pair.MiraToBrio, 0, long.MaxValue) == 0);
        a.Live.Did(Pet(1, Mira));
        pair.Run(600);
        var forBrio = pair.Kinds(pair.AriaToBrio, pair.AriaBrio, Aria);
        var forMira = pair.Box.Written.Where(w => w.Address == pair.ToMira).Select(w => PairCrypto.TryOpenLive(pair.AriaMira, Aria, pair.ToMira, w.Data, out var plain) && plain[16] == 2 && plain[17 + 4] == (byte)ActKind.Tap && plain[17 + 30 + 4] == IntimateWire.Kind).Count(both => both);
        t.Check("only the partner: a pet Brio may watch goes into his box as ever, without the record; the partner's box holds the pet and the record",
            forBrio is [(byte)ActKind.Tap] && forMira >= 1);

        // What it costs: an evening of it, with a press every 700 ms.
        var cost = new Pair().Begin();
        var (requests, since, least) = (cost.Box.Written.Count + cost.Box.Reads, cost.Clock.Now, double.MaxValue);
        for (var k = 0; k < 85; k++)
        {
            var who = k % 2 == 0 ? cost.A : cost.M;
            if (!who.Press(cost, k % 4 < 2 ? IntimateButton.Slower : IntimateButton.Faster))
                who.Press(cost, IntimateButton.Faster);
            cost.Run(700);
            least = Math.Min(least, Math.Min(cost.A.Live.Budget, cost.M.Live.Budget));
        }

        var perSecond = (cost.Box.Written.Count + cost.Box.Reads - requests) / ((cost.Clock.Now - since) / 1000.0) / 2.0;
        t.Check($"how often: a minute with a press every 700 ms costs each screen {perSecond:F1} requests a second, under the {Relay.RelayApp.LivePerSecond} the mailbox allows, and never runs low (least left: {least:F0})",
            perSecond < Relay.RelayApp.LivePerSecond / 2.0 && least > 30 && cost.Agree);

        // It ends on both screens (the plug is out for a while): one last word each, then nothing.
        a.In = m.In = false;
        var out6 = pair.Until(() => !a.State.Active && !m.State.Active, 20_000);
        pair.Run(400);
        var ended = pair.Box.Written.Count;
        pair.Run(15_000);

        // What each box Aria wrote for Mira, and Mira for Aria, said of the mode, in order.
        List<string> Words(string address, string sender) => pair.Box.Written.Where(w => w.Address == address)
            .Select(w => PairCrypto.TryOpenLive(pair.AriaMira, sender, address, w.Data, out var plain) && plain[16] > 0 && IntimateWire.TryRead(plain.AsSpan(17 + (plain[16] - 1) * 30, 30), out var says, out _, out _) ? says.ToString() : "no record").ToList();
        var (wordsA, wordsM) = (Words(pair.ToMira, Aria), Words(pair.ToAria, Mira));
        t.Check($"stops when off: {out6 / 1000:F1} s after the plug is out it ends on both screens; each says so once (\"{wordsA[^1]}\"), and in the 15 s after neither writes anything ({pair.Box.Written.Count - ended} writes)",
            Math.Abs(out6 - 6000) < 100 && pair.Box.Written.Count == ended && wordsA[^1] == "None" && wordsM[^1] == "None" && wordsA.Count(w => w != "On") == 1 && wordsM.Count(w => w != "On") == 1);

        // Its sharing switched off in the middle: nothing more goes out, at once, and nothing is taken.
        pair = new Pair().Begin();
        (a, m) = (pair.A, pair.M);
        a.Sharing = false;
        pair.Meet();
        pair.Run(50);
        var (off, step0) = (pair.Box.Written.Count(w => w.Address == pair.ToMira), a.State.Flow.Step);
        m.Press(pair, IntimateButton.Slower);
        a.Press(pair, IntimateButton.Faster);
        pair.Run(6000);
        t.Check("stops when off: with its sharing switched off in the middle, this screen writes nothing more and takes nothing: its own buttons still work here, the partner's do nothing here",
            pair.Box.Written.Count(w => w.Address == pair.ToMira) == off && a.State.Active && a.State.Flow.Step == step0 + 1 && m.State.Flow.Step == step0 - 1 && !m.InStep(pair) && !a.InStep(pair));
    }

    // ---- pets and holds have their own switch ----

    private static void IntimateAndActs(T t)
    {
        // Aria has pets and holds off, and intimate mode shared. Mira has both on.
        var pair = new Pair();
        var (a, m) = (pair.A, pair.M);
        a.Acts = false;
        pair.Meet();
        pair.Begin();
        a.Live.Did(Pet(1, Mira));
        a.Live.Did(Hold(2, Mira));
        m.Live.Did(Pet(1, Aria));
        m.Live.Did(Hold(2, Aria));
        var (toAria, toMira) = (new List<LiveIn>(), new List<LiveIn>());
        var kindsOut = new HashSet<byte>();
        pair.Run(3200, () =>
        {
            a.Live.Take(toAria);
            m.Live.Take(toMira);
            foreach (var kind in pair.Kinds(pair.ToMira, pair.AriaMira, Aria) ?? [])
                kindsOut.Add(kind);
        });
        var miraSays = pair.Kinds(pair.ToAria, pair.AriaMira, Mira);
        t.Check("acts off: with pets and holds off and intimate mode shared, no pet or hold goes out (the box holds the record and nothing else), and nothing is written for the pair who stands by",
            kindsOut.SetEquals([IntimateWire.Kind]) && toMira.Count == 0 && pair.Box.Count(pair.AriaToBrio, 0, long.MaxValue) == 0);
        t.Check("acts off: and none plays: the partner's box holds a hold and the record, and only the record is taken",
            miraSays is [(byte)ActKind.Hold, IntimateWire.Kind] && toAria.Count == 0 && a.InStep(pair) && m.InStep(pair) && pair.Agree);
        m.Press(pair, IntimateButton.Slower);
        pair.Run(400);
        t.Check("acts off: intimate mode goes both ways all the same", pair.Agree && a.State.Flow.Step == IntimatePace.Start - 1 && a.State.LastBy == IntimateWho.Partner);

        // Switched on again: the hold Mira still has going shows, and nothing that is over is played.
        a.Acts = true;
        pair.Meet();
        pair.Run(1500, () => a.Live.Take(toAria));
        t.Check("acts on again: the hold that still goes on is taken up, and the pet from before is not played late", toAria is [{ Kind: ActKind.Hold, Ended: false }]);

        // Switched off in the middle of a hold of Aria's own: Mira is told it is over, in the box that still carries the record.
        a.Live.Did(Hold(5, Mira));
        pair.Run(600, () => m.Live.Take(toMira));
        var held = toMira is [{ Kind: ActKind.Hold, Ended: false }];
        a.Acts = false;
        pair.Meet();
        pair.Run(600, () => m.Live.Take(toMira));
        t.Check("acts off: switched off in the middle of a hold, the hand lets go on the partner's screen at once, and intimate mode stays in step",
            held && toMira is [_, { Kind: ActKind.Hold, Ended: true }] && pair.Kinds(pair.ToMira, pair.AriaMira, Aria) is [IntimateWire.Kind] && a.InStep(pair) && m.InStep(pair));

        // The other way round: pets and holds on, intimate mode's sharing off. As it was before there was any.
        pair = new Pair();
        (a, m) = (pair.A, pair.M);
        a.Sharing = m.Sharing = false;
        pair.Meet();
        pair.Begin();
        a.Live.Did(Pet(1, Mira));
        a.Live.Did(Hold(2, Mira));
        a.Press(pair, IntimateButton.Climax);
        toMira.Clear();
        var kinds = new HashSet<byte>();
        pair.Run(3000, () =>
        {
            m.Live.Take(toMira);
            foreach (var address in new[] { pair.ToMira, pair.AriaToBrio })
            {
                foreach (var kind in pair.Kinds(address, address == pair.ToMira ? pair.AriaMira : pair.AriaBrio, Aria) ?? [])
                    kinds.Add(kind);
            }
        });
        var written = pair.Box.Count(pair.ToMira, 0, long.MaxValue);
        t.Check($"sharing off: with pets and holds on and intimate mode not shared, the boxes hold pets and holds and never the record, and the hold is written about once a second as ever ({written} writes in 3 s of it)",
            kinds.SetEquals([(byte)ActKind.Tap, (byte)ActKind.Hold]) && toMira.Count == 2 && written is >= 3 and <= 6 && a.State.Flow.HasClimax && !m.State.Flow.HasClimax && m.Taken.Count == 0);

        // With the setups of pairs not used, hands are not heard of; intimate mode with a pair set up by hand still is.
        pair = new Pair();
        (a, m) = (pair.A, pair.M);
        a.AcceptFromPairs = false;
        pair.Meet();
        pair.Begin();
        m.Live.Did(Pet(1, Aria));
        toAria.Clear();
        pair.Run(800, () => a.Live.Take(toAria));
        t.Check("pairs' setups off: nothing of a pair's hands is heard, as ever; what their screen says of intimate mode is", toAria.Count == 0 && a.InStep(pair) && pair.Agree);
    }

    // ---- both press ----

    private static void IntimateBothPress(T t)
    {
        const int up = 150, down = 150;

        // Both change the pace before either has heard of the other's: the lower name's counts, on both screens.
        foreach (var ariaFirst in new[] { true, false })
        {
            var pair = new Pair(up, down).Begin();
            var (a, m) = (pair.A, pair.M);
            if (ariaFirst)
                a.Press(pair, IntimateButton.Slower);
            else
                m.Press(pair, IntimateButton.Faster);
            pair.Run(100);
            if (ariaFirst)
                m.Press(pair, IntimateButton.Faster);
            else
                a.Press(pair, IntimateButton.Slower);
            var apart = a.State.Flow.Step == 2 && m.State.Flow.Step == 4 && a.State.Flow.Rev == 1 && m.State.Flow.Rev == 1;
            pair.Run(1200);
            t.Check($"both change the pace ({(ariaFirst ? "Aria" : "Mira")} first, the other 100 ms later, the mailbox {up + down} ms away): both screens end at Aria's pace, and Mira's menu says Aria slowed down",
                apart && pair.Agree && a.State.Flow is { Step: 2, Rev: 1 } && m.State is { LastBy: IntimateWho.Partner, LastDid: IntimateDid.Slower } && a.State.LastBy == IntimateWho.Me);

            // The next press, heard before anything else is pressed, simply counts.
            m.Press(pair, IntimateButton.Faster);
            pair.Run(800);
            t.Check("both change the pace: a press after that, by whoever, counts on both", pair.Agree && a.State.Flow is { Step: 3, Rev: 2 } && a.State is { LastBy: IntimateWho.Partner, LastDid: IntimateDid.Faster });
        }

        // Both press Climax 200 ms apart, in both orders: one climax, at one moment.
        foreach (var ariaFirst in new[] { true, false })
        {
            var pair = new Pair(up, down).Begin();
            var (a, m) = (pair.A, pair.M);
            var (first, second) = ariaFirst ? (a, m) : (m, a);
            first.Press(pair, IntimateButton.Climax);
            pair.Run(200);
            var both = second.Press(pair, IntimateButton.Climax);
            var before = pair.Apart;
            pair.Run(1500);
            t.Check($"both press Climax ({(ariaFirst ? "Aria" : "Mira")} first, the other 200 ms later): the two screens were {Math.Abs(before):F0} ms apart, and end with one climax, Aria's, {pair.Apart:F0} ms apart (the {up + down} ms the mailbox is away)",
                both && Math.Abs(Math.Abs(before) - 200) < 20 && pair.Agree && a.State.Flow is { Rev: 1, HasClimax: true, ClimaxIsMine: true } && !m.State.Flow.ClimaxIsMine && pair.Apart > up + down - 10 && pair.Apart < up + down + 30);

            // Through the climax the two stay that far apart, and afterwards both are at the same place.
            var (pulsesA, pulsesM) = (new List<double>(), new List<double>());
            var (lastA, lastM) = (-1, -1);
            pair.Until(() => a.State.Now.Phase == IntimatePhase.After && m.State.Now.Phase == IntimatePhase.After, 20_000, () =>
            {
                if (a.State.Now.Climax.Pulse > lastA)
                    pulsesA.Add(pair.Ms);
                if (m.State.Now.Climax.Pulse > lastM)
                    pulsesM.Add(pair.Ms);
                (lastA, lastM) = (Math.Max(lastA, a.State.Now.Climax.Pulse), Math.Max(lastM, m.State.Now.Climax.Pulse));
            });
            var worst = pulsesA.Count == 6 && pulsesM.Count == 6 ? Enumerable.Range(0, 6).Max(k => Math.Abs(pulsesM[k] - pulsesA[k] - pair.Apart)) : 9999;
            t.Check($"both press Climax: each screen has its six pulses, once each, Mira's that far after Aria's to within {worst:F0} ms", worst < 25 && pair.Agree);
        }

        // With the mailbox next door the second press finds the climax already on, and does nothing.
        {
            var pair = new Pair(10, 10).Begin();
            pair.A.Press(pair, IntimateButton.Climax);
            pair.Run(300);
            var second = pair.M.Press(pair, IntimateButton.Climax);
            pair.Run(600);
            t.Check($"both press Climax 300 ms apart, the mailbox 20 ms away: the second press comes after the first was heard and does nothing; one climax, {pair.Apart:F0} ms apart",
                !second && pair.Agree && pair.M.State.Flow.Rev == 1 && Math.Abs(pair.Apart - 20) < 25);
        }

        // Climax on one screen against a change of pace on the other: the climax counts.
        foreach (var climaxFirst in new[] { true, false })
        {
            var pair = new Pair(up, down).Begin();
            var (a, m) = (pair.A, pair.M);
            if (climaxFirst)
                a.Press(pair, IntimateButton.Climax);
            else
                m.Press(pair, IntimateButton.Slower);
            pair.Run(100);
            if (climaxFirst)
                m.Press(pair, IntimateButton.Slower);
            else
                a.Press(pair, IntimateButton.Climax);
            pair.Run(1500);
            t.Check($"Climax against a change of pace ({(climaxFirst ? "Climax" : "Slower")} first, the other 100 ms later): the climax counts on both screens, at the pace it was pressed at",
                pair.Agree && a.State.Flow is { Rev: 1, Step: IntimatePace.Start, HasClimax: true } && m.State is { LastBy: IntimateWho.Partner, LastDid: IntimateDid.Climax } && pair.Apart > up + down - 10 && pair.Apart < up + down + 30);
        }

        // Slower on one screen calls the build-up off while the other is in the middle of it.
        foreach (var byPartner in new[] { true, false })
        {
            var pair = new Pair(up, down).Begin();
            var (a, m) = (pair.A, pair.M);
            a.Press(pair, IntimateButton.Climax);
            pair.Run(3000);
            var building = a.State.Now.Phase == IntimatePhase.Build && m.State.Now.Phase == IntimatePhase.Build;
            var (who, other) = byPartner ? (m, a) : (a, m);
            var held = who.Press(pair, IntimateButton.Slower);
            var heard = pair.Until(() => !other.State.Flow.HasClimax, 2000);
            pair.Run(300);
            t.Check($"held back ({(byPartner ? "by the one who did not press Climax" : "by the one who pressed Climax")}, 3 s into the build-up): the other screen, mid build-up, calls it off {heard:F0} ms later and goes on one step slower; its menu says who held back",
                building && held && heard < up + down + 200 && pair.Agree && a.State.Flow is { Rev: 2, Step: IntimatePace.Start - 1, HasClimax: false }
                && who.State is { LastBy: IntimateWho.Me, LastDid: IntimateDid.HeldBack } && other.State is { LastBy: IntimateWho.Partner, LastDid: IntimateDid.HeldBack }
                && a.State.Now.Phase == IntimatePhase.Flow && m.State.Now.Phase == IntimatePhase.Flow);
            t.Check("held back: Climax may be pressed again at once on both screens, with no rest to wait out",
                a.State.May(IntimateButton.Climax, a.Now(pair)) && m.State.May(IntimateButton.Climax, m.Now(pair)) && a.State.Times(a.Now(pair)).ClimaxIn == 0f && m.State.Times(m.Now(pair)).ClimaxIn == 0f);
            other.Press(pair, IntimateButton.Climax);
            pair.Run(800);
            t.Check("held back: and pressed again, it is on for both", pair.Agree && a.State.Flow is { Rev: 3, HasClimax: true });
        }

        // Both press Slower during the build-up before either hears: held back once, one step slower, not two.
        {
            var pair = new Pair(up, down).Begin();
            var (a, m) = (pair.A, pair.M);
            m.Press(pair, IntimateButton.Climax);
            pair.Run(2500);
            a.Press(pair, IntimateButton.Slower);
            pair.Run(80);
            m.Press(pair, IntimateButton.Slower);
            pair.Run(1200);
            t.Check("held back by both at once: called off once, one step slower on both screens", pair.Agree && a.State.Flow is { Rev: 2, Step: IntimatePace.Start - 1, HasClimax: false });
        }

        // Both press Again.
        foreach (var ariaFirst in new[] { true, false })
        {
            var pair = new Pair(up, down).Begin();
            var (a, m) = (pair.A, pair.M);
            m.Press(pair, IntimateButton.Climax);
            pair.Until(() => a.State.May(IntimateButton.Again, a.Now(pair)) && m.State.May(IntimateButton.Again, m.Now(pair)), 30_000);
            pair.Run(500);
            var (first, second) = ariaFirst ? (a, m) : (m, a);
            first.Press(pair, IntimateButton.Again);
            pair.Run(120);
            var both = second.Press(pair, IntimateButton.Again);
            pair.Run(1500);
            var (restA, restM) = (a.State.Times(a.Now(pair)).ClimaxIn, m.State.Times(m.Now(pair)).ClimaxIn);
            t.Check($"both press Again ({(ariaFirst ? "Aria" : "Mira")} first, the other 120 ms later): both screens go on at the pace picked, with Climax resting for the same while ({restA:F2} s and {restM:F2} s left)",
                both && pair.Agree && a.State.Flow is { Rev: 2, Step: IntimatePace.Start, HasClimax: false } && a.State.Now.Phase == IntimatePhase.Flow && m.State.Now.Phase == IntimatePhase.Flow
                && MathF.Abs(restA - restM) < 0.15f && restA is > 8f and < 8.6f);

            // One Again only, heard by the other: its rest counts from the press, not from when it was heard.
            pair.Until(() => a.State.May(IntimateButton.Climax, a.Now(pair)) && m.State.May(IntimateButton.Climax, m.Now(pair)), 12_000);
            a.Press(pair, IntimateButton.Climax);
            pair.Run(1000);
            t.Check("both press Again: ten seconds on, the next round begins for both", pair.Agree && a.State.Flow is { Rev: 3, HasClimax: true });
        }

        // Again by one, heard by the other: the rest before the next climax ends at the same moment on both screens.
        {
            var pair = new Pair(up, down).Begin();
            var (a, m) = (pair.A, pair.M);
            a.Press(pair, IntimateButton.Climax);
            pair.Until(() => m.State.May(IntimateButton.Again, m.Now(pair)), 30_000);
            pair.Run(300);
            m.Press(pair, IntimateButton.Again);
            pair.Run(1000);
            var (restA, restM) = (a.State.Times(a.Now(pair)).ClimaxIn, m.State.Times(m.Now(pair)).ClimaxIn);
            t.Check($"Again by one: the other's screen goes on with it, and Climax is ready again on both within {MathF.Abs(restA - restM) * 1000f:F0} ms of each other (the mailbox is {up + down} ms away)",
                pair.Agree && a.State is { LastBy: IntimateWho.Partner, LastDid: IntimateDid.Again } && MathF.Abs(restA - restM) < 0.03f + (up + down) / 1000f);
        }
    }

    // ---- the number of a change, past 65535 ----

    private static void IntimateWrap(T t)
    {
        // An evening of 65 532 changes, made on both screens alike.
        var pair = new Pair(40, 40).Begin();
        var (a, m) = (pair.A, pair.M);
        foreach (var screen in new[] { a, m })
        {
            for (var k = 0; k < 65_532; k++)
                screen.State.Flow.Press(k % 2 == 0 ? IntimateButton.Slower : IntimateButton.Faster, screen.Now(pair));
        }

        pair.Run(1500);
        var ready = pair.Agree && a.State.Flow is { Rev: 65_532, Step: IntimatePace.Start };
        var followed = new List<string>();
        var ok = true;
        for (var k = 0; k < 8; k++)
        {
            var who = k % 2 == 0 ? a : m;
            who.Press(pair, k % 4 < 2 ? IntimateButton.Slower : IntimateButton.Faster);
            pair.Run(500);
            ok &= pair.Agree && a.State.Flow.Rev == (ushort)(65_533 + k) && (k % 2 == 0 ? m : a).State.LastBy == IntimateWho.Partner;
            followed.Add(a.State.Flow.Rev.ToString());
        }

        t.Check($"number wrap: eight presses in turn across 65535, each followed by the other screen (numbers {string.Join(", ", followed)})",
            ready && ok && a.State.Flow is { Rev: 4, Step: IntimatePace.Start });

        // Both press at once exactly at the wrap.
        pair = new Pair(150, 150).Begin();
        (a, m) = (pair.A, pair.M);
        foreach (var screen in new[] { a, m })
        {
            for (var k = 0; k < 65_535; k++)
                screen.State.Flow.Press(k % 2 == 0 ? IntimateButton.Slower : IntimateButton.Faster, screen.Now(pair));
        }

        pair.Run(1500);
        ready = pair.Agree && a.State.Flow is { Rev: 65_535, Step: IntimatePace.Start - 1 };
        a.Press(pair, IntimateButton.Faster);
        pair.Run(60);
        m.Press(pair, IntimateButton.Slower);
        var tied = a.State.Flow is { Rev: 0, Step: 3 } && m.State.Flow is { Rev: 0, Step: 1 };
        pair.Run(1200);
        t.Check("number wrap: both pressing at once at the wrap is a tie like any other: the number is 0 on both, and Aria's pace counts", ready && tied && pair.Agree && m.State.Flow is { Rev: 0, Step: 3 });
        m.Press(pair, IntimateButton.Climax);
        pair.Run(1000);
        t.Check("number wrap: and a climax after it is taken", pair.Agree && a.State.Flow is { Rev: 1, HasClimax: true });
    }

    // ---- a screen that joins late ----

    private static void IntimateJoinsLate(T t)
    {
        // On Mira's screen the plug is not in yet (her game shows the two a step apart). Aria presses Climax.
        var pair = new Pair(30, 30);
        var (a, m) = (pair.A, pair.M);
        m.In = false;
        pair.Run(2500);
        a.Press(pair, IntimateButton.Climax);
        var pressed = pair.Ms;
        var (pulsesA, pulsesM) = (new Dictionary<int, double>(), new Dictionary<int, double>());
        var doubled = false;

        void Watch()
        {
            foreach (var (screen, pulses) in new[] { (a, pulsesA), (m, pulsesM) })
            {
                var pulse = screen.State.Now.Climax.Pulse;
                if (screen.State.Now.Phase != IntimatePhase.Climax || pulse < 0)
                    continue;

                // A pulse that begins anew after a later one began would be one played twice.
                doubled |= pulses.Keys.Any(k => k > pulse);
                pulses.TryAdd(pulse, pair.Ms);
            }
        }

        pair.Run(7800, Watch);
        m.In = true;
        pair.Until(() => m.State.Active, 3000, Watch);
        var joined = pair.Ms - pressed;
        var landed = pair.Until(() => m.State.Now.Phase == IntimatePhase.Climax, 200, Watch);
        var (pulseA, pulseM) = (a.State.Now.Climax.Pulse, m.State.Now.Climax.Pulse);
        var (timeA, timeM) = (a.State.Times(a.Now(pair)).StageTime, m.State.Times(m.Now(pair)).StageTime);
        t.Check($"joining late: Mira's screen begins {joined / 1000:F2} s after Aria pressed Climax, and {landed:F0} ms later it is in the climax, in pulse {pulseM + 1} as Aria's is, {(timeA - timeM) * 1000f:F0} ms behind",
            Math.Abs(joined - 9000) < 60 && landed < 60 && pulseA == 2 && pulseM == 2 && timeA - timeM is > -0.01f and < 0.1f && m.InStep(pair));
        pair.Until(() => a.State.Now.Phase == IntimatePhase.After && m.State.Now.Phase == IntimatePhase.After, 8000, Watch);
        var later = new[] { 3, 4, 5 }.Select(k => pulsesM.TryGetValue(k, out var at) && pulsesA.TryGetValue(k, out var there) ? at - there : 9999).ToList();
        t.Check($"joining late: it never plays a pulse that is over (its first is the third), plays none twice, and has the last three {later.Min():F0} to {later.Max():F0} ms after Aria's screen",
            !doubled && pulsesA.Count == 6 && pulsesM.Keys.OrderBy(k => k).SequenceEqual([2, 3, 4, 5]) && later.Min() > -10 && later.Max() < 90 && pair.Agree);
        pair.Until(() => m.State.May(IntimateButton.Again, m.Now(pair)), 6000);
        m.Press(pair, IntimateButton.Again);
        pair.Run(600);
        t.Check("joining late: afterwards the one who joined late presses Again, and it counts for both", pair.Agree && a.State.Flow is { HasClimax: false } && a.State is { LastBy: IntimateWho.Partner, LastDid: IntimateDid.Again });
    }

    // ---- a mailbox that takes its time ----

    private static void IntimateDelays(T t)
    {
        // What the mailbox knows of a delay (how long a box lay there before it was read) is made up for exactly. The
        // way there and back it cannot know: by that much the partner's screen is behind, and no more.
        foreach (var (up, down, lay) in new[] { (50, 50, 0), (200, 200, 0), (200, 200, 500), (0, 0, 900) })
        {
            var total = up + down + lay;
            var pair = new Pair(up, down);
            var (a, m) = (pair.A, pair.M);
            pair.Box.Lies = lay;
            pair.Begin();
            pair.Run(2000);
            var inStep = a.InStep(pair) && m.InStep(pair);
            a.Press(pair, IntimateButton.Climax);
            var pressed = pair.Ms;
            var (pulsesA, pulsesM) = (new List<double>(), new List<double>());
            var (lastA, lastM) = (-1, -1);
            double heard = double.NaN, buildA = double.NaN, buildM = double.NaN;
            var worstCount = 0f;
            pair.Until(() => a.State.Now.Phase == IntimatePhase.After && m.State.Now.Phase == IntimatePhase.After, 20_000, () =>
            {
                if (double.IsNaN(heard) && m.State.Flow.HasClimax)
                    heard = pair.Ms - pressed;
                if (double.IsNaN(buildA) && a.State.Now.Phase == IntimatePhase.Build)
                    buildA = pair.Ms;
                if (double.IsNaN(buildM) && m.State.Now.Phase == IntimatePhase.Build)
                    buildM = pair.Ms;
                if (a.State.Now.Climax.Pulse > lastA)
                    pulsesA.Add(pair.Ms);
                if (m.State.Now.Climax.Pulse > lastM)
                    pulsesM.Add(pair.Ms);
                (lastA, lastM) = (Math.Max(lastA, a.State.Now.Climax.Pulse), Math.Max(lastM, m.State.Now.Climax.Pulse));

                // The countdown the two menus show.
                var (timesA, timesM) = (a.State.Times(a.Now(pair)), m.State.Times(m.Now(pair)));
                if (timesA.Phase == timesM.Phase && timesA.Phase is IntimatePhase.Build or IntimatePhase.Climax)
                    worstCount = MathF.Max(worstCount, MathF.Abs(timesA.StageTime - timesM.StageTime));
            });
            var worst = pulsesA.Count == 6 && pulsesM.Count == 6 ? Enumerable.Range(0, 6).Max(k => Math.Abs(pulsesM[k] - pulsesA[k])) : 9999;
            var late = buildM - buildA;
            t.Check($"mailbox {total} ms away ({up} there, {lay} lying in the box, {down} back): Mira's screen hears of the press after {heard:F0} ms and its climax is {pair.Apart:F0} ms behind Aria's, the {up + down} ms the mailbox cannot know of",
                inStep && heard >= total - 5 && heard < total + PairLive.Gather.TotalMilliseconds + 60 && pair.Apart > up + down - 10 && pair.Apart < up + down + 30 && pair.Agree);
            t.Check($"mailbox {total} ms away: the build-up begins {late:F0} ms later on Mira's screen{(total > Climax.Lead * 1000f ? " (the press arrived after the 0.6 s it is given)" : string.Empty)}, the six pulses come at most {worst:F0} ms after Aria's, and the two countdowns are never more than {worstCount * 1000f:F0} ms apart",
                late > -20 && late < Math.Max(up + down, total - Climax.Lead * 1000.0) + 40 && worst < up + down + 40 && worstCount * 1000f < up + down + 30);
        }
    }
}
