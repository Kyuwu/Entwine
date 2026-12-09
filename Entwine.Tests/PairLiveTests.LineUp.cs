using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// The line-up between two screens through their live boxes, with and without intimate mode: its own record (kind
/// 17) in a pair's box once either of the two pressed it, nothing before; the two screens end up drawing the same
/// picture the mirror way; it goes on through intimate mode starting and ending; every pair's own line-up is heard
/// apart from the others; a pair close by is sent one box, so their screen knows what this Entwine knows before
/// anything is pressed; the box keeps its holds; and a plugin from 0.19 reads such a box as it reads one without the
/// record. Run from LineUpTests, with the word "lineup".
/// </summary>
internal static partial class PairLiveTests
{
    internal static void RunLineUp(T t)
    {
        LineUpPairs(t);
        LineUpEveryPair(t);
        LineUpGreeting(t);
        LineUpRoom(t);
        LineUpOld019(t);
        LineUpRestart(t);
    }

    /// <summary> Two screens, each with its line-up with the other, carried by the real PairLive through a mailbox in memory. </summary>
    private sealed class LineUpTwo
    {
        public readonly Clock Clock = new();
        public readonly FarBox Box;
        public readonly byte[] Secret = RandomNumberGenerator.GetBytes(32);
        public PairLive Aria, Mira;
        public LineUpState LineA = new(), LineM = new();
        public readonly string ToMira;

        // Intimate mode on both screens, or off; and whether each screen says anything of the line-up yet.
        public bool Intimate;

        // Each screen's device, kept over a plugin starting anew as the real one is.
        private readonly byte[] ariaDevice = RandomNumberGenerator.GetBytes(32), miraDevice = RandomNumberGenerator.GetBytes(32);

        public LineUpTwo()
        {
            Box = new FarBox(Clock);
            Aria = Make(PairLiveTests.Aria, PairLiveTests.Mira, ariaDevice);
            Mira = Make(PairLiveTests.Mira, PairLiveTests.Aria, miraDevice);
            ToMira = PairCrypto.LiveAddress(Secret, PairLiveTests.Aria);
        }

        private PairLive Make(string me, string them, byte[] device)
        {
            var live = new PairLive(Box, Clock.Read, Clock.Read);
            live.Update(me, device, [Link(them, Secret)], [Link(them, Secret)], Everyone, tellActs: false, hearActs: false);
            return live;
        }

        /// <summary> One screen's plugin starts anew while the other's goes on: new live work, and a line-up that knows nothing yet. </summary>
        public void Restart(bool mira)
        {
            if (mira)
                (Mira, LineM) = (Make(PairLiveTests.Mira, PairLiveTests.Aria, miraDevice), new LineUpState());
            else
                (Aria, LineA) = (Make(PairLiveTests.Aria, PairLiveTests.Mira, ariaDevice), new LineUpState());
        }

        /// <summary> Either screen, by whether it is Mira's. </summary>
        public LineUpState Line(bool mira) => mira ? LineM : LineA;

        public PairLive Live(bool mira) => mira ? Mira : Aria;

        public void Rounds(int count)
        {
            for (var k = 0; k < count; k++)
                Round();
        }

        /// <summary> Both screens, in a few words for a check. </summary>
        public string Says() => $"Aria {(LineA.On ? "on" : "off")} rev {LineA.Rev}, Mira {(LineM.On ? "on" : "off")} rev {LineM.Rev}";

        /// <summary> One round, as pairing does every frame: each says what it has, writes, and reads; what is heard goes to the line-up. </summary>
        public void Round()
        {
            Say(Aria, PairLiveTests.Mira, LineA);
            Say(Mira, PairLiveTests.Aria, LineM);
            Aria.WriteAsync(default).Wait();
            Mira.WriteAsync(default).Wait();
            Clock.Pass(150);
            Aria.ReadAsync(default).Wait();
            Mira.ReadAsync(default).Wait();
            Hear(Aria, LineA);
            Hear(Mira, LineM);
            Clock.Pass(150);
        }

        private void Say(PairLive live, string to, LineUpState line)
        {
            live.SayIntimate(to, Intimate ? SaysOn : IntimateWire.Says.None, new IntimateShared(1, 2, false, 0), false);
            if (live.SayLineUp(to, line.Touched ? line.Share() : null, line.Dirty))
                line.Dirty = false;
        }

        private static void Hear(PairLive live, LineUpState line)
        {
            var heard = new List<LineUpIn>();
            live.TakeLineUps(heard);
            foreach (var one in heard)
                line.Hear(one.Shared, one.TheirsWinsTies);
        }

        /// <summary> Both screens hold the same: on alike, the same change, the very same numbers, each in the other's frame. </summary>
        public bool Agree() => LineA.On == LineM.On && LineA.Rev == LineM.Rev && LineA.Offset == LineM.Offset && LineA.Mine != LineM.Mine;

        /// <summary> Rounds until both agree, at most 20; how long that took in seconds. </summary>
        public float Settle()
        {
            var rounds = 0;
            while (!Agree() && rounds < 20)
            {
                Round();
                rounds++;
            }

            return rounds * 0.3f;
        }

        public List<byte> Kinds() => PairLiveTests.Kinds(Box, ToMira, Secret);
    }

    private static void LineUpPairs(T t)
    {
        var two = new LineUpTwo();

        // Nothing pressed yet, with and without intimate mode: no record of the line-up in any box.
        two.Round();
        var before = two.Kinds();
        two.Intimate = true;
        two.Round();
        var beforeInMode = two.Kinds();
        two.Intimate = false;
        for (var k = 0; k < 20; k++)
            two.Round();
        t.Check($"line-up through pairing: nothing pressed, no box carries its record (out of intimate mode: [{string.Join(",", before)}], in it: [{string.Join(",", beforeInMode)}])",
            !before.Contains(LineUpWire.Kind) && beforeInMode.SequenceEqual(new[] { IntimateWire.Kind }));

        // Out of intimate mode, before any plug: Aria lines up and nudges; Mira's screen lines up the mirror way.
        two.LineA.Toggle();
        two.LineA.Nudge(LineUpAxis.Forward, 1, true);
        two.LineA.Nudge(LineUpAxis.Turn, 1, true);
        var tookOn = two.Settle();
        var kinds = two.Kinds();
        t.Check($"line-up through pairing, intimate mode off: after {tookOn:F1} s Mira's screen lines up the mirror way ({two.LineM.View}); the box holds the line-up's record alone ([{string.Join(",", kinds)}])",
            two.Agree() && tookOn <= 2.4f && two.LineM.On && two.LineM.View == two.LineA.View.Inverse() && kinds.SequenceEqual(new[] { LineUpWire.Kind }));

        two.LineM.Nudge(LineUpAxis.Right, 1, false);
        var tookNudge = two.Settle();
        t.Check($"line-up through pairing, intimate mode off: Mira nudges on top; after {tookNudge:F1} s Aria's screen holds the very same numbers", two.Agree() && tookNudge <= 2.4f);

        two.LineA.Nudge(LineUpAxis.Up, 1, false);
        two.LineM.Nudge(LineUpAxis.Up, -1, false);
        var tookBoth = two.Settle();
        t.Check($"line-up through pairing: both nudge at the same moment: after {tookBoth:F1} s both screens hold the same", two.Agree() && tookBoth <= 2.4f);

        // Intimate mode starts: both records go, the line-up's after intimate mode's, and it stays on.
        two.Intimate = true;
        for (var k = 0; k < 5; k++)
            two.Round();
        var inMode = two.Kinds();
        var onInMode = two.LineA.On && two.LineM.On && two.Agree();

        // And ends: the line-up stays on, and its record still goes, every second.
        two.Intimate = false;
        for (var k = 0; k < 20; k++)
            two.Round();
        var afterMode = two.Kinds();
        var written = two.Box.Written.Count;
        for (var k = 0; k < 10; k++)
            two.Round();
        var keptUp = two.Box.Written.Count - written;
        t.Check($"line-up through pairing: intimate mode starts ([{string.Join(",", inMode)}]) and ends ([{string.Join(",", afterMode)}]); the line-up stays on on both screens; while on, each box is written again every second ({keptUp} writes in 3 s)",
            onInMode && inMode.SequenceEqual(new[] { IntimateWire.Kind, LineUpWire.Kind }) && afterMode.SequenceEqual(new[] { LineUpWire.Kind })
            && two.LineA.On && two.LineM.On && two.Agree() && keptUp is >= 4 and <= 8);

        // Let go on one screen: the other lets go too, and a few seconds later nothing is written any more.
        two.LineM.Toggle();
        var tookOff = two.Settle();
        for (var k = 0; k < 20; k++)
            two.Round();
        written = two.Box.Written.Count;
        for (var k = 0; k < 10; k++)
            two.Round();
        t.Check($"line-up through pairing: Mira lets go; after {tookOff:F1} s Aria's screen lets go too, the nudges kept; once it settled, nothing more is written ({two.Box.Written.Count - written} writes in 3 s)",
            !two.LineA.On && two.Agree() && two.LineA.Offset != LineUpOffset.Zero && two.Box.Written.Count == written);
    }

    /// <summary> Aria is paired with Mira and Brio: each pair's line-up is its own, heard from that pair alone, whatever intimate mode does. </summary>
    private static void LineUpEveryPair(T t)
    {
        var clock = new Clock();
        var box = new FarBox(clock);
        var withMira = RandomNumberGenerator.GetBytes(32);
        var withBrio = RandomNumberGenerator.GetBytes(32);
        var aria = new PairLive(box, clock.Read, clock.Read);
        var mira = new PairLive(box, clock.Read, clock.Read);
        var brio = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, withMira), Link(Brio, withBrio)], [Link(Mira, withMira), Link(Brio, withBrio)], Everyone, tellActs: false, hearActs: false);
        mira.Update(Mira, RandomNumberGenerator.GetBytes(32), [Link(Aria, withMira)], [Link(Aria, withMira)], Everyone, tellActs: false, hearActs: false);
        brio.Update(Brio, RandomNumberGenerator.GetBytes(32), [Link(Aria, withBrio)], [Link(Aria, withBrio)], Everyone, tellActs: false, hearActs: false);

        // Intimate mode on with Mira; Brio lines up with Aria, Mira too, each with an offset of their own.
        mira.SayIntimate(Aria, SaysOn, new IntimateShared(1, 2, false, 0), true);
        aria.SayIntimate(Mira, SaysOn, new IntimateShared(1, 2, false, 0), true);
        brio.SayLineUp(Aria, new LineUpShared(9, true, new LineUpOffset(0.5f, 0f, 0f, 0f), true), true);
        mira.SayLineUp(Aria, new LineUpShared(3, true, new LineUpOffset(0f, 0.2f, 0f, 90f), true), true);
        brio.WriteAsync(default).Wait();
        mira.WriteAsync(default).Wait();
        clock.Pass(100);
        aria.ReadAsync(default).Wait();
        var heard = new List<LineUpIn>();
        aria.TakeLineUps(heard);
        var fromBrio = heard.FirstOrDefault(h => h.From == Brio);
        var fromMira = heard.FirstOrDefault(h => h.From == Mira);
        t.Check($"line-up through pairing: each pair's line-up is heard as theirs, the one intimate mode is on with or not ({heard.Count} heard: Brio {fromBrio.Shared.Offset.Forward} m ahead, Mira turned {fromMira.Shared.Offset.Turn} deg)",
            heard.Count == 2 && fromBrio.Shared is { Rev: 9, On: true } && fromBrio.Shared.Offset.Forward == 0.5f && fromMira.Shared is { Rev: 3 } && fromMira.Shared.Offset.Turn == 90f);

        // Read once: the same box read again says nothing new; a box read too late (past 3 s) is not taken.
        aria.ReadAsync(default).Wait();
        heard.Clear();
        aria.TakeLineUps(heard);
        brio.SayLineUp(Aria, new LineUpShared(10, false, new LineUpOffset(0.5f, 0f, 0f, 0f), true), true);
        brio.WriteAsync(default).Wait();
        clock.Pass(3500);
        aria.ReadAsync(default).Wait();
        var late = new List<LineUpIn>();
        aria.TakeLineUps(late);
        t.Check($"line-up through pairing: a box is read once ({heard.Count} again), and one read 3.5 s after it was written is not taken ({late.Count})", heard.Count == 0 && late.Count == 0);
    }

    /// <summary>
    /// Told and heard both ways but nothing pressed: no box goes, and neither screen knows what the other's Entwine can
    /// do. The first box written for something else (a press of Sync) says it, and nothing more goes after.
    /// </summary>
    private static void LineUpGreeting(T t)
    {
        var two = new LineUpTwo();
        for (var k = 0; k < 20; k++)
            two.Round();
        var idle = two.Box.Written.Count;
        var unknown = two.Mira.KnowsOf(Aria);
        two.Aria.SayPress(Mira, 1, 0);
        for (var k = 0; k < 20; k++)
            two.Round();
        var pressed = two.Box.Written.Count - idle;
        var knows = two.Mira.KnowsOf(Aria);
        t.Check($"line-up through pairing: told and heard but nothing pressed, 6 s: {idle} boxes, and Mira's screen knows nothing of Aria's ({(unknown?.ToString() ?? "never heard")}); a press of Sync writes one box ({pressed}), which says Aria's knows both ({knows})",
            idle == 0 && unknown == null && pressed == 1 && knows == ToolsWire.ThisBuild);
    }

    /// <summary> A box full of pets and two holds, with intimate mode's record and the line-up's: the oldest pets give way, never a hold. </summary>
    private static void LineUpRoom(T t)
    {
        var clock = new Clock();
        var box = new FarBox(clock);
        var secret = RandomNumberGenerator.GetBytes(32);
        var aria = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
        aria.Did(Hold(1, Mira));
        aria.Did(Hold(2, Mira) with { Right = !Hold(1, Mira).Right });
        for (var k = 3; k <= 12; k++)
        {
            aria.Did(Pet(k, Mira));
            clock.Pass(20);
        }

        aria.SayIntimate(Mira, SaysOn, new IntimateShared(3, 4, false, 0), true);
        aria.SayLineUp(Mira, new LineUpShared(4, true, new LineUpOffset(0.1f, -0.02f, 0f, 15f), true), true);
        aria.WriteAsync(default).Wait();
        var kinds = Kinds(box, PairCrypto.LiveAddress(secret, Aria), secret);
        var holds = kinds.Count(k => k == (byte)ActKind.Hold);
        var pets = kinds.Count(k => k == (byte)ActKind.Tap);
        t.Check($"line-up through pairing: a full box with intimate mode's record and the line-up's keeps both holds and gives up the oldest pets ([{string.Join(",", kinds)}]: {holds} holds, {pets} pets)",
            kinds.Count == 10 && holds == 2 && pets == 6 && kinds[^2] == IntimateWire.Kind && kinds[^1] == LineUpWire.Kind);

        // Every record written keeps bytes 0-3 and 27-28 at 0 where it is not a pet or a hold.
        var at = box.Latest(PairCrypto.LiveAddress(secret, Aria), long.MaxValue);
        PairCrypto.TryOpenLive(secret, Aria, PairCrypto.LiveAddress(secret, Aria), box.Written[at].Data, out var plain);
        var zero = true;
        for (var i = 0; i < plain[16]; i++)
        {
            var record = plain.AsSpan(17 + i * 30, 30);
            if (record[4] is IntimateWire.Kind or LineUpWire.Kind)
                zero &= record[0] == 0 && record[1] == 0 && record[2] == 0 && record[3] == 0 && record[27] == 0 && record[28] == 0;
        }

        var made = new byte[30];
        LineUpWire.Write(made, new LineUpShared(65535, true, new LineUpOffset(1.5f, -1.5f, 0.5f, 180f), true));
        t.Check("line-up record: bytes 0-3 and 27-28 are 0 in every record of intimate mode and of the line-up written; the record at its edges is the layout's byte for byte",
            zero && made.AsSpan().SequenceEqual(LineUpRecord()));
    }

    /// <summary> A plugin from 0.19 reads a box with pets, intimate mode's record and the line-up's as it reads one without. </summary>
    private static void LineUpOld019(T t)
    {
        var clock = new Clock();
        var box = new FarBox(clock);
        var secret = RandomNumberGenerator.GetBytes(32);
        var aria = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
        for (var k = 1; k <= 3; k++)
        {
            aria.Did(Pet(k, Mira));
            clock.Pass(30);
        }

        aria.SayIntimate(Mira, SaysOn, new IntimateShared(3, 4, false, 0), true);
        aria.SayLineUp(Mira, new LineUpShared(4, true, new LineUpOffset(0.1f, -0.02f, 0f, 15f), true), true);
        aria.WriteAsync(default).Wait();
        var address = PairCrypto.LiveAddress(secret, Aria);
        PairCrypto.TryOpenLive(secret, Aria, address, box.Written[^1].Data, out var plain);
        var kinds = Kinds(box, address, secret);
        var old = new Old019(Mira, secret, Everyone, clock.Read);
        var heard = old.Read(plain, 20, clock.Now);
        t.Check($"line-up through pairing: 0.19 reads a box of three pets, intimate mode's record and the line-up's as three pets and nothing else ({string.Join(",", kinds)})",
            kinds.SequenceEqual(new byte[] { (byte)ActKind.Tap, (byte)ActKind.Tap, (byte)ActKind.Tap, IntimateWire.Kind, LineUpWire.Kind }) && old.pending.Count == 3 && old.ready.Count == 0 && old.State.Highest == 3 && heard.Length > 0);
    }

    /// <summary>
    /// One screen's plugin starts anew (a reload, a game restart) while the other's goes on, each telling and hearing
    /// the other as pairing does once a line-up was pressed. The fresh screen counts its changes from one again, far
    /// behind the other's: its press still counts on both screens, and a word the other screen said before never turns
    /// it back later. Both ways round, as a tie between the two goes the other way.
    /// </summary>
    private static void LineUpRestart(T t)
    {
        foreach (var fresh in new[] { true, false })
        {
            var (who, other) = fresh ? ("Mira", "Aria") : ("Aria", "Mira");

            // Lined up on the screen that goes on, nudged 30 times, then off: its change number is far ahead.
            var two = new LineUpTwo();
            var keeps = two.Line(!fresh);
            keeps.Toggle();
            for (var i = 0; i < 30; i++)
                keeps.Nudge(LineUpAxis.Forward, 1, false);
            two.Rounds(10);
            var agreed = two.Agree() && two.LineA.On;
            keeps.Toggle();
            two.Rounds(30);
            var offBoth = two.Agree() && !two.LineA.On && !two.LineM.On;

            // The plugin starts anew and the line-up is pressed there.
            two.Restart(fresh);
            two.Rounds(5);
            two.Line(fresh).Toggle();
            two.Rounds(20);
            var soon = two.Agree() && two.LineA.On && two.LineM.On;
            var saidSoon = two.Says();

            // A long while later neither screen has turned the other back.
            two.Rounds(60);
            t.Check($"line-up through pairing: {who}'s plugin starts anew and {who} presses Line up; {other}'s screen follows and both stay on (before {agreed}, off on both {offBoth}; after 6 s {saidSoon}; after 24 s {two.Says()})",
                agreed && offBoth && soon && two.Agree() && two.LineA.On && two.LineM.On);

            // The same, while the line-up is still on there: the fresh screen is lined up by the other's, and its off counts.
            var on = new LineUpTwo();
            var going = on.Line(!fresh);
            going.Toggle();
            for (var i = 0; i < 30; i++)
                going.Nudge(LineUpAxis.Forward, 1, false);
            on.Rounds(10);
            on.Restart(fresh);
            on.Rounds(10);
            var taken = on.Agree() && on.Line(fresh).On && on.Line(fresh).View == going.View.Inverse();
            on.Line(fresh).Toggle();
            on.Rounds(20);
            var offSoon = on.Agree() && !on.LineA.On && !on.LineM.On;
            on.Rounds(60);
            t.Check($"line-up through pairing: {who}'s plugin starts anew while the line-up is on; {who}'s screen is lined up by {other}'s ({taken}), and {who}'s off counts on both (after 6 s {offSoon}, after 24 s {on.Says()})",
                taken && offSoon && on.Agree() && !on.LineA.On && !on.LineM.On);

            // In the same moment as the fresh press, the other screen writes its box for another reason (a press of
            // Sync), still with its old word: the fresh press counts all the same.
            var race = new LineUpTwo();
            var old = race.Line(!fresh);
            old.Toggle();
            for (var i = 0; i < 30; i++)
                old.Nudge(LineUpAxis.Forward, 1, false);
            race.Rounds(10);
            old.Toggle();
            race.Rounds(30);
            race.Restart(fresh);
            race.Rounds(5);
            race.Line(fresh).Toggle();
            race.Live(!fresh).SayPress(fresh ? Mira : Aria, 1, 0);
            race.Round();
            var crossed = race.Says();
            race.Rounds(80);
            t.Check($"line-up through pairing: {who}'s fresh press crosses a box of {other}'s with its old word; the press counts on both ({crossed} at once, after 24 s {race.Says()})",
                race.Agree() && race.LineA.On && race.LineM.On);
        }

        // No plugin starts anew; Mira is only out of sight a while, and Aria resets the nudges meanwhile: once back,
        // the change numbers still say which came later, and Aria's reset holds on both screens.
        var away = new LineUpTwo();
        away.LineA.Toggle();
        for (var i = 0; i < 30; i++)
            away.LineA.Nudge(LineUpAxis.Forward, 1, false);
        away.Rounds(10);
        away.LineA.Toggle();
        away.Rounds(20);
        away.Aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [], [], Everyone, tellActs: false, hearActs: false);
        away.Mira.Update(Mira, RandomNumberGenerator.GetBytes(32), [], [], Everyone, tellActs: false, hearActs: false);
        away.Rounds(10);
        away.LineA.Reset();
        away.Rounds(70);
        away.Aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, away.Secret)], [Link(Mira, away.Secret)], Everyone, tellActs: false, hearActs: false);
        away.Mira.Update(Mira, RandomNumberGenerator.GetBytes(32), [Link(Aria, away.Secret)], [Link(Aria, away.Secret)], Everyone, tellActs: false, hearActs: false);
        away.Rounds(80);
        t.Check($"line-up through pairing: Mira out of sight a while, no plugin started anew; Aria's reset made meanwhile holds on both screens once she is back ({away.Says()}, Mira's view {away.LineM.View})",
            away.Agree() && away.LineA.Offset == LineUpOffset.Zero && away.LineM.View == LineUpOffset.Zero && !away.LineM.On);
    }

    /// <summary> The kinds of the records in the newest box at an address, in order. </summary>
    private static List<byte> Kinds(FarBox box, string address, byte[] secret)
    {
        var at = box.Latest(address, long.MaxValue);
        var kinds = new List<byte>();
        if (at < 0 || !PairCrypto.TryOpenLive(secret, Aria, address, box.Written[at].Data, out var plain))
            return kinds;

        for (var i = 0; i < plain[16]; i++)
            kinds.Add(plain[17 + i * 30 + 4]);
        return kinds;
    }
}
