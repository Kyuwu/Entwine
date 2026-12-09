using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// Sync between two screens through their real live boxes, with intimate mode and pets and holds off: a press on one
/// screen moves the other body there at once and goes into the pair's box in its own record (kind 18); the other
/// screen moves the presser's body to its own loop, as long as the press is at most 3 s old by the time it is read.
/// Each screen has the real live work, its own made-up game with both bodies on it, and its one Sync with the other;
/// between them stands what the plugin does each frame, which needs the game (PartnerTools.TakePresses and HearPress,
/// PairService.SyncTick and LiveUpdate): the same few lines, here in <see cref="SyncScreen.Frame"/>. Aria and Mira
/// are the two. Run from LoopSyncTests.
/// </summary>
internal static partial class PairLiveTests
{
    /// <summary> One of the two screens: its live work, both bodies as it draws them, and its one Sync with the other. </summary>
    private sealed class SyncScreen
    {
        public required string Me, Them, TheirName;
        public required PairLive Live;
        public required byte[] Device;
        public required PairLink Partner;
        public required long Offset;
        public long FrameStep = 16_667, NextFrame;

        public readonly LoopSyncTests.Game Game = new();
        public LoopSyncTests.Body Own = null!, Other = null!;
        public readonly List<string> Lines = new();
        public readonly AnimSync Sync;
        public readonly List<PressIn> Heard = new();

        /// <summary> The box this screen reads: the partner's for it. </summary>
        public string Reads = string.Empty;

        // The last press handed to the live work, and how many boxes there were when it last asked.
        private byte handed;
        private int askedFor = -1;

        public SyncScreen() => Sync = new AnimSync(Lines.Add);

        public long Now(SyncPair pair) => pair.Micros + Offset;

        public void Frame(SyncPair pair)
        {
            var now = Now(pair);
            var dt = FrameStep / 1_000_000f;
            Game.Step(dt);

            // PartnerTools.TakePresses and PairService.SyncTick: a press made here goes into the pair's box.
            var (number, msAgo) = Sync.Presses.Share(now);
            if (number != 0 && number != handed && Live.SayPress(Them, number, msAgo))
                handed = number;

            // PairService.SyncTick and PartnerTools.HearPress: what the pair's screen pressed, to Sync here.
            var taken = new List<PressIn>();
            Live.TakePresses(taken);
            foreach (var press in taken)
            {
                Heard.Add(press);
                if (press.From == Them)
                    Sync.Hear(press.Number, press.Age, press.First, TheirName);
            }

            Sync.Frame(Game, LoopSyncTests.Target(Own, 0), LoopSyncTests.Target(Other, 1), TheirName, true, true, now, dt);
            Live.WriteAsync(default).Wait();

            // The mailbox holds a question until one of its boxes is written: here it is asked once there is news.
            var news = pair.Box.Latest(Reads, pair.Clock.Now - pair.Box.Down - pair.Box.Lies) + 1;
            if (news == askedFor)
                return;

            var reads = pair.Box.Reads;
            Live.ReadAsync(default).Wait();
            if (pair.Box.Reads != reads)
                askedFor = news;
        }
    }

    /// <summary> Aria's screen (60 frames a second) and Mira's (144), each on its own clock, on one mailbox a way off. </summary>
    private sealed class SyncPair
    {
        public const long Start = 1_800_000_000_000;

        public readonly Clock Clock = new() { Now = Start };
        public readonly FarBox Box;
        public readonly SyncScreen A, M;
        public readonly byte[] Secret = RandomNumberGenerator.GetBytes(32);

        /// <summary> Microseconds since the scene began. </summary>
        public long Micros;

        public SyncPair(int up, int lies, int down, float rate = 0.75f)
        {
            Box = new FarBox(Clock) { Up = up, Down = down, Lies = lies };
            A = new SyncScreen
            {
                Me = Aria, Them = Mira, TheirName = "Mira Sol", Live = new PairLive(Box, Clock.Read, Clock.Read), Device = RandomNumberGenerator.GetBytes(32),
                Partner = Link(Mira, Secret), Offset = 5_000_000,
            };
            M = new SyncScreen
            {
                Me = Mira, Them = Aria, TheirName = "Aria Vale", Live = new PairLive(Box, Clock.Read, () => Clock.Read() + 4200), Device = RandomNumberGenerator.GetBytes(32),
                Partner = Link(Aria, Secret), Offset = 987_654_321_000, FrameStep = 6_944,
            };

            // Each screen draws both bodies, each at its own point in the loop: the two screens never agree on where.
            (A.Own, A.Other) = (A.Game.Add(0x100, 1.0f, 4f, rate), A.Game.Add(0x200, 2.2f, 4f, rate));
            (M.Own, M.Other) = (M.Game.Add(0x100, 3.1f, 4f, rate), M.Game.Add(0x200, 0.4f, 4f, rate));
            foreach (var screen in new[] { A, M })
            {
                // As PairService.LiveUpdate has it with pets and holds and intimate mode off once a press was made on
                // either screen (the presser's tells, and the other's hears after the knock): told and heard both ways.
                screen.Live.Update(screen.Me, screen.Device, [screen.Partner], [screen.Partner], Everyone, tellActs: false, hearActs: false);
                screen.Reads = PairCrypto.LiveAddress(Secret, screen.Them);
            }
        }

        public string ToMira => PairCrypto.LiveAddress(Secret, Aria);

        private void At(long micros)
        {
            Micros = micros;
            Clock.Now = Start + micros / 1000;
        }

        public void Run(double milliseconds) => Until(() => false, milliseconds);

        /// <summary> Time passes for one screen alone: the other is not there. </summary>
        public void RunOnly(SyncScreen screen, double milliseconds)
        {
            var until = Micros + (long)(milliseconds * 1000.0);
            while (screen.NextFrame <= until)
            {
                At(screen.NextFrame);
                screen.NextFrame += screen.FrameStep;
                screen.Frame(this);
            }

            At(until);
        }

        /// <summary> Goes on until something is so; how long that took in milliseconds, or NaN when it was not so within the time. </summary>
        public double Until(Func<bool> so, double most)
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
                if (so())
                    return (Micros - began) / 1000.0;
            }

            At(until);
            return double.NaN;
        }

        /// <summary> Every record of every box Aria wrote for Mira, opened. </summary>
        public List<byte[]> AriasRecords()
        {
            var records = new List<byte[]>();
            foreach (var (_, address, data) in Box.Written)
            {
                if (address != ToMira || !PairCrypto.TryOpenLive(Secret, Aria, address, data, out var plain))
                    continue;

                for (var i = 0; i < plain[16]; i++)
                    records.Add(plain.AsSpan(17 + i * 30, 30).ToArray());
            }

            return records;
        }
    }

    internal static void SyncChecks(T t)
    {
        SyncDelays(t);
        SyncBothPress(t);
        SyncOlder(t);
        SyncStale(t);
        SyncPlaces(t);
        SyncAndLineUpPlaces(t);
        SyncRetry(t);
    }

    /// <summary>
    /// A press of Sync outside intimate mode whose box the mailbox does not take: tried again soon, until it is written
    /// or 3 s old. Then it is dropped, and said once.
    /// </summary>
    private static void SyncRetry(T t)
    {
        var clock = new Clock();
        var box = new FarBox(clock);
        var secret = RandomNumberGenerator.GetBytes(32);
        var aria = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone, tellActs: false, hearActs: false);
        var address = PairCrypto.LiveAddress(secret, Aria);
        var refused = 2;
        box.PutAnswer = _ => refused-- > 0 ? PutResult.Unreachable : null;
        var settled = new List<(string Pair, bool Went)>();

        byte PressIn(int at)
        {
            if (at < 0 || !PairCrypto.TryOpenLive(secret, Aria, address, box.Written[at].Data, out var plain))
                return 0;

            for (var i = 0; i < plain[16]; i++)
            {
                if (ToolsWire.TryReadPress(plain.AsSpan(17 + i * 30, 30), out var number, out _, out _))
                    return number;
            }

            return 0;
        }

        aria.SayPress(Mira, 1, 0);
        long wroteAt = -1;
        for (var k = 0; k < 40 && wroteAt < 0; k++)
        {
            aria.WriteAsync(default).Wait();
            if (box.Written.Count > 0)
                wroteAt = k * 100;
            clock.Pass(100);
        }

        var tries = box.Puts;
        aria.TakeSettledPresses(settled);
        t.Check($"Sync without intimate mode: the mailbox does not take the press's box twice; it is tried again and written {wroteAt} ms after the press ({tries} tries), with the press in it",
            wroteAt is >= 0 and <= 2000 && tries == 3 && PressIn(box.Written.Count - 1) == 1 && settled is [(Mira, true)]);

        // Never taken: tried again while it may be acted on, then dropped, said once, and no more tries for it.
        clock.Pass(5000);
        (box.Puts, refused) = (0, int.MaxValue);
        settled.Clear();
        aria.SayPress(Mira, 2, 0);
        int triesIn3 = 0;
        for (var k = 0; k < 60; k++)
        {
            aria.WriteAsync(default).Wait();
            if (k == 30)
                triesIn3 = box.Puts;
            clock.Pass(100);
        }

        aria.TakeSettledPresses(settled);
        t.Check($"Sync without intimate mode: a press whose box is never taken is tried {triesIn3} times in its 3 s, then dropped and said once ({string.Join(", ", settled)}), with no more tries ({box.Puts - triesIn3} after)",
            triesIn3 is >= 4 and <= 8 && box.Puts == triesIn3 && settled is [(Mira, false)] && box.Written.Count == 1);
    }

    private static void SyncDelays(T t)
    {
        // Up, lying in the box, back: only the time in the box is in the age the mailbox tells.
        foreach (var (up, lies, down) in new[] { (50, 0, 50), (100, 100, 100), (100, 1000, 100), (100, 2300, 100), (100, 3800, 100) })
        {
            var total = up + lies + down;
            var pair = new SyncPair(up, lies, down);
            var (a, m) = (pair.A, pair.M);

            // Before anybody pressed, nothing is written to the mailbox, and neither screen knows what the other's
            // Entwine can do.
            pair.Run(total + 1500);
            var (knowsA, knowsM) = (a.Live.KnowsOf(Mira), m.Live.KnowsOf(Aria));
            var writes = a.Own.Writes + a.Other.Writes + m.Own.Writes + m.Other.Writes;
            var boxes = pair.Box.Written.Count;

            // Aria presses Sync, with neither intimate mode nor pets and holds on.
            pair.Until(() => a.Sync.May, 1000);
            var pressed = a.Sync.Press(a.Now(pair));
            pair.Until(() => a.Other.Writes > 0, 200);
            var here = LoopSyncTests.Apart(a.Own, a.Other);
            var heard = pair.Until(() => m.Other.Writes > 0, 6000);
            pair.Run(1500);

            var press = m.Heard.FirstOrDefault(h => h.Number != 0);
            var records = pair.AriasRecords();
            var kinds = string.Join(",", records.Select(r => r[4]).Distinct());
            var zeroes = records.All(r => BinaryPrimitives.ReadUInt32LittleEndian(r) == 0 && r[27] == 0 && r[28] == 0);
            var where = $"Sync without intimate mode, mailbox {total} ms away ({up} there, {lies} lying in the box, {down} back)";
            t.Check($"{where}: before any press no box was written ({boxes}), neither screen has heard the other ({knowsA?.ToString() ?? "never"}; {knowsM?.ToString() ?? "never"}), and nothing was written to a body ({writes} writes); the press's box says Aria's knows both ({m.Live.KnowsOf(Aria)})",
                boxes == 0 && knowsA == null && knowsM == null && writes == 0 && m.Live.KnowsOf(Aria) == ToolsWire.ThisBuild);
            t.Check($"{where}: on Aria's screen Mira's body follows Aria's loop at once ({here * 1000f:F3} ms apart), and Aria's box carries the press record (kinds {kinds}) with bytes 0-3 and 27-28 at 0",
                pressed && here < 1e-3f && a.Own.Writes == 0 && a.Other.Writes == 1 && kinds == "18" && zeroes);
            if (press.Age <= ToolsWire.PressFresh)
            {
                var there = LoopSyncTests.Apart(m.Own, m.Other);
                t.Check($"{where}: Mira's screen hears it {heard:F0} ms after, {press.Age} ms old by the mailbox, and Aria's body there follows Mira's loop ({there * 1000f:F3} ms apart); neither screen ever wrote its own body",
                    heard >= total - 20 && heard < total + 500 && there < 1e-3f && m.Own.Writes == 0 && m.Other.Writes == 1 && a.Own.Writes == 0 && a.Sync.Count == 1 && m.Sync.Count == 1
                    && m.Lines.Any(l => l.StartsWith("animation sync: Aria Vale follows your loop (pressed on their screen", StringComparison.Ordinal)));
            }
            else
            {
                var line = m.Lines.Count(l => l.StartsWith("animation sync: a press on Aria Vale's screen", StringComparison.Ordinal) && l.EndsWith("too old, nothing done", StringComparison.Ordinal));
                t.Check($"{where}: Mira's screen reads it {press.Age} ms after the press, too old: nothing moves there, the log says so once, Aria's own screen is in step",
                    press.Number == 1 && double.IsNaN(heard) && m.Other.Writes + m.Own.Writes == 0 && line == 1 && LoopSyncTests.Apart(a.Own, a.Other) < 1e-3f);
            }
        }
    }

    private static void SyncBothPress(T t)
    {
        // Both press 80 ms apart; the mailbox is 100 ms away.
        var pair = new SyncPair(50, 0, 50, 1f);
        var (a, m) = (pair.A, pair.M);
        pair.Run(800);
        a.Sync.Press(a.Now(pair));
        pair.Run(80);
        m.Sync.Press(m.Now(pair));
        pair.Run(1500);
        var (countA, countM) = (a.Sync.Count, m.Sync.Count);
        pair.Run(5000);
        t.Check($"Sync, both press 80 ms apart: each screen synced {countA} and {countM} times, each ends with both in step ({LoopSyncTests.Apart(a.Own, a.Other) * 1000f:F3} and {LoopSyncTests.Apart(m.Own, m.Other) * 1000f:F3} ms), and five seconds on nothing more happened",
            countA is >= 1 and <= 2 && countM is >= 1 and <= 2 && a.Sync.Count == countA && m.Sync.Count == countM && a.Sync.Presses.Number == 1 && m.Sync.Presses.Number == 1
            && LoopSyncTests.Apart(a.Own, a.Other) < 1e-3f && LoopSyncTests.Apart(m.Own, m.Other) < 1e-3f && a.Own.Writes + m.Own.Writes == 0);
    }

    private static void SyncOlder(T t)
    {
        // Mira on an Entwine from before Sync: her box has nothing in its last three bytes and no press. Aria's screen
        // says only hers syncs, and still does.
        var pair = new SyncPair(50, 0, 50);
        var a = pair.A;
        var content = Content(91, pair.Clock.Now, 0);
        var address = PairCrypto.LiveAddress(pair.Secret, Mira);
        pair.Box.Plant(address, PairCrypto.SealLive(pair.Secret, Mira, address, content));
        pair.RunOnly(a, 1500);
        var knows = a.Live.KnowsOf(Mira);
        a.Sync.Press(a.Now(pair));
        pair.RunOnly(a, 200);

        t.Check($"Sync with Mira on an Entwine from before: Aria's screen reads that it knows neither ({knows}), and syncs on its own screen all the same",
            knows == ToolsWire.Knows.None && a.Sync.Count == 1 && LoopSyncTests.Apart(a.Own, a.Other) < 1e-3f && a.Own.Writes == 0);
    }

    private static void SyncStale(T t)
    {
        // Mira's screen, in intimate mode, last pressed Sync five minutes ago: her record says so (65535 ms at the most).
        // Aria's screen hears her first word: nothing moves, nothing is said. Her next press moves her body here.
        var pair = new SyncPair(50, 0, 50);
        var a = pair.A;
        var address = PairCrypto.LiveAddress(pair.Secret, Mira);
        var old = IntimateRecord(IntimateWire.Says.On, new IntimateShared(4, 3, false, 0, SyncNumber: 9, SyncAgo: 65535, KnowsSync: true, KnowsLineUp: true));
        pair.Box.Plant(address, PairCrypto.SealLive(pair.Secret, Mira, address, Content(92, pair.Clock.Now, 1, old)));
        pair.RunOnly(a, 1500);
        var first = a.Heard.FirstOrDefault(h => h.Number != 0);
        var quiet = a.Other.Writes + a.Own.Writes == 0 && a.Lines.Count == 0;

        var press = new byte[30];
        ToolsWire.WritePress(press, 10, 120, ToolsWire.ThisBuild);
        pair.Box.Plant(address, PairCrypto.SealLive(pair.Secret, Mira, address, Content(92, pair.Clock.Now, 1, press)));
        pair.RunOnly(a, 1500);
        t.Check($"Sync: a partner whose record holds a press from 5 minutes ago (heard as {first.Number}, {first.Age} ms, first word {first.First}) moves nothing and says nothing; their next press (kind 18) moves their body ({LoopSyncTests.Apart(a.Own, a.Other) * 1000f:F3} ms)",
            first is { Number: 9, First: true, Age: >= 65535 } && quiet && a.Other.Writes == 1 && a.Own.Writes == 0 && LoopSyncTests.Apart(a.Own, a.Other) < 1e-3f);
    }

    private static void SyncPlaces(T t)
    {
        // A full box: eight pets, two holds, and a press of Sync. The holds stay, the press goes, the oldest pet gives way.
        var clock = new Clock();
        var box = new MemoryMailbox { Live = true, Clock = clock.Read };
        var secret = RandomNumberGenerator.GetBytes(32);
        var aria = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
        for (var i = 0; i < 8; i++)
            aria.Did(Pet(i, Mira));
        aria.Did(Hold(20, Mira));
        aria.Did(Hold(21, Mira) with { Right = true });
        aria.SayPress(Mira, 3, 40);
        aria.WriteAsync(default).Wait();
        var address = PairCrypto.LiveAddress(secret, Aria);
        PairCrypto.TryOpenLive(secret, Aria, address, box.Peek(MailKind.Live, address)!, out var plain);
        var kinds = Enumerable.Range(0, plain[16]).Select(i => plain[17 + i * 30 + 4]).ToList();
        var pets = kinds.Count(k => k == (byte)ActKind.Tap);
        t.Check($"Sync in a full box: ten records ({string.Join(",", kinds)}): both holds, the press record last, {pets} pets (the oldest gave way)",
            kinds.Count == 10 && kinds.Count(k => k == (byte)ActKind.Hold) == 2 && kinds[^1] == ToolsWire.PressKind && pets == 7);

        // With intimate mode on with Mira, the press rides in its record instead, aged as it is written.
        clock.Pass(500);
        aria.SayIntimate(Mira, IntimateWire.Says.On, new IntimateShared(1, 3, false, 0), true);
        aria.WriteAsync(default).Wait();
        PairCrypto.TryOpenLive(secret, Aria, address, box.Peek(MailKind.Live, address)!, out plain);
        var records = Enumerable.Range(0, plain[16]).Select(i => plain.AsSpan(17 + i * 30, 30).ToArray()).ToList();
        var mode = records.FirstOrDefault(r => r[4] == IntimateWire.Kind);
        var flow = default(IntimateShared);
        var read = mode != null && IntimateWire.TryRead(mode, out _, out flow, out _);
        t.Check($"Sync with intimate mode on: the press rides in intimate mode's record (number {flow.SyncNumber}, {flow.SyncAgo} ms ago), no press record beside it",
            read && flow.SyncNumber == 3 && flow.SyncAgo is >= 540 and <= 560 && records.All(r => r[4] != ToolsWire.PressKind));

        // A pair not told (not shared with, out of sight): no press goes anywhere.
        t.Check("Sync: a pair this screen does not tell gets no press", !aria.SayPress(Brio, 1, 0));
    }

    private static void SyncAndLineUpPlaces(T t)
    {
        // A full box with the line-up on and a press of Sync: two holds, ten pets, the line-up's record and the press
        // record. The holds stay, the oldest pets give way, the line-up's record comes before the press record.
        var clock = new Clock();
        var box = new MemoryMailbox { Live = true, Clock = clock.Read };
        var secret = RandomNumberGenerator.GetBytes(32);
        var aria = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
        aria.Did(Hold(20, Mira));
        aria.Did(Hold(21, Mira) with { Right = true });
        for (var i = 0; i < 10; i++)
            aria.Did(Pet(i, Mira));
        aria.SayLineUp(Mira, new LineUpShared(2, true, new LineUpOffset(0.12f, 0f, 0.05f, 180f), true), true);
        aria.SayPress(Mira, 4, 30);
        aria.WriteAsync(default).Wait();
        var address = PairCrypto.LiveAddress(secret, Aria);

        List<byte[]> Records()
        {
            PairCrypto.TryOpenLive(secret, Aria, address, box.Peek(MailKind.Live, address)!, out var plain);
            return Enumerable.Range(0, plain[16]).Select(i => plain.AsSpan(17 + i * 30, 30).ToArray()).ToList();
        }

        static bool Clean(byte[] r) => r[0] == 0 && r[1] == 0 && r[2] == 0 && r[3] == 0 && r[27] == 0 && r[28] == 0;
        var records = Records();
        var kinds = records.Select(r => r[4]).ToList();
        var pets = kinds.Count(k => k == (byte)ActKind.Tap);
        t.Check($"Sync and Line up in a full box: ten records ({string.Join(",", kinds)}): both holds, {pets} pets (the oldest gave way), the line-up's record, then the press record; bytes 0-3 and 27-28 of both 0",
            kinds.Count == 10 && kinds.Count(k => k == (byte)ActKind.Hold) == 2 && pets == 6 && kinds[^2] == LineUpWire.Kind && kinds[^1] == ToolsWire.PressKind
            && Clean(records[^2]) && Clean(records[^1]) && records[^1][14] == 4);

        // With intimate mode on with Mira: its record and the line-up's, the press riding in intimate mode's.
        clock.Pass(300);
        aria.SayIntimate(Mira, IntimateWire.Says.On, new IntimateShared(1, 3, false, 0), true);
        aria.WriteAsync(default).Wait();
        records = Records();
        kinds = records.Select(r => r[4]).ToList();
        var mode = records.FirstOrDefault(r => r[4] == IntimateWire.Kind);
        var flow = default(IntimateShared);
        var read = mode != null && IntimateWire.TryRead(mode, out _, out flow, out _);
        t.Check($"Sync and Line up with intimate mode on: ({string.Join(",", kinds)}): both holds, intimate mode's record with the press in it (number {flow.SyncNumber}), then the line-up's; no press record",
            kinds.Count == 10 && kinds.Count(k => k == (byte)ActKind.Hold) == 2 && kinds[^2] == IntimateWire.Kind && kinds[^1] == LineUpWire.Kind
            && read && flow.SyncNumber == 4 && kinds.All(k => k != ToolsWire.PressKind) && records.Where(r => r[4] > 2).All(Clean));
    }
}
