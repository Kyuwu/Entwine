using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> What two in a round, or drawn elsewhere by Adjust, say to a pair who only watches: three real PairLive through a mailbox in memory. </summary>
internal static partial class PairLiveTests
{
    internal static void RunWatched(T t)
    {
        SpotOnTheWire(t);
        RoundForWatchers(t);
        RoundAlone(t);
        RoundNewsIsQuick(t);
        RoundWithBadLine(t);
        SpotForWatchers(t);
        SpotBudget(t);
    }

    /// <summary> Aria, whose boxes are looked at, Mira, who is with her, and Brio, who watches. </summary>
    private sealed class Third
    {
        public readonly Clock Clock = new();
        public readonly FarBox Box;
        public readonly byte[] WithMira = RandomNumberGenerator.GetBytes(32), WithBrio = RandomNumberGenerator.GetBytes(32), Between = RandomNumberGenerator.GetBytes(32);
        public readonly PairLive A, M, B;
        public readonly string ToMira, ToBrio;

        /// <summary> Said by Aria's screen every frame, as pairing does it. </summary>
        public Action? Says;

        public readonly List<RoundIn> BrioRounds = new(), MiraRounds = new();
        public readonly List<SpotIn> BrioSpots = new(), MiraSpots = new();
        public readonly List<LineUpIn> BrioLines = new();
        public int BrioIntimate, MiraIntimate;

        public Third()
        {
            Box = new FarBox(Clock);
            (A, M, B) = (new PairLive(Box, Clock.Read, Clock.Read), new PairLive(Box, Clock.Read, Clock.Read), new PairLive(Box, Clock.Read, Clock.Read));
            As(Aria);
            M.Update(Mira, RandomNumberGenerator.GetBytes(32), [Link(Aria, WithMira), Link(Brio, Between)], [Link(Aria, WithMira), Link(Brio, Between)], Everyone);
            B.Update(Brio, RandomNumberGenerator.GetBytes(32), [Link(Aria, WithBrio), Link(Mira, Between)], [Link(Aria, WithBrio), Link(Mira, Between)], Everyone);
            (ToMira, ToBrio) = (PairCrypto.LiveAddress(WithMira, Aria), PairCrypto.LiveAddress(WithBrio, Aria));
        }

        private readonly byte[] device = RandomNumberGenerator.GetBytes(32);

        /// <summary> Who is played on Aria's computer. </summary>
        public void As(string who) => A.Update(who, device, [Link(Mira, WithMira), Link(Brio, WithBrio)], [Link(Mira, WithMira), Link(Brio, WithBrio)], Everyone);

        public void Run(double seconds, int step = 100)
        {
            for (var passed = 0.0; passed < seconds * 1000.0; passed += step)
            {
                Says?.Invoke();
                A.WriteAsync(default).Wait();
                Clock.Pass(step);
                M.ReadAsync(default).Wait();
                B.ReadAsync(default).Wait();
                M.TakeRounds(MiraRounds);
                B.TakeRounds(BrioRounds);
                M.TakeSpots(MiraSpots);
                B.TakeSpots(BrioSpots);
                B.TakeLineUps(BrioLines);
                MiraIntimate += M.TakeIntimate(out _) ? 1 : 0;
                BrioIntimate += B.TakeIntimate(out _) ? 1 : 0;
            }
        }

        public List<byte> For(bool brio) => Kinds(Box, brio ? ToBrio : ToMira, brio ? WithBrio : WithMira);

        public int Boxes(bool brio, long from) => Box.Count(brio ? ToBrio : ToMira, from, long.MaxValue);
    }

    private static void SpotOnTheWire(T t)
    {
        var random = new Random(192);
        Span<byte> record = stackalloc byte[SpotWire.Bytes];
        var (worst, wrong) = (0f, 0);
        for (var i = 0; i < 2000; i++)
        {
            var said = new SpotSaid(true, i % 2 == 0, new LineUpOffset(random.NextSingle() * 10f - 5f, random.NextSingle() * 10f - 5f, random.NextSingle() * 4f - 2f, random.NextSingle() * 359.98f - 179.99f));
            var with = (uint)random.Next(1, int.MaxValue);
            SpotWire.Write(record, said, with);
            if (!SpotWire.TryRead(record, out var read, out var whom) || whom != with || read.Moves != said.Moves || !read.On)
            {
                wrong++;
                continue;
            }

            worst = MathF.Max(worst, (read.Offset.Local - said.Offset.Local).Length());
            wrong += MathF.Abs(read.Offset.Turn - said.Offset.Turn) > 0.0051f ? 1 : 0;
        }

        t.Check(FormattableString.Invariant($"the spot record comes back as written, with who moves and who it is with (2000 times, {wrong} wrong, {worst * 1000f:F2} mm at the most)"), wrong == 0 && worst < 0.001f);

        SpotWire.Write(record, new SpotSaid(true, true, new LineUpOffset(0.4f, -0.2f, 0.1f, 180f)), 77);
        var half = SpotWire.TryRead(record, out var turned, out _) && MathF.Abs(MathF.Abs(turned.Offset.Turn) - 180f) < 0.006f;
        var other = LineUpWire.TryRead(record, out _) || RoundWire.TryRead(record, out _, out _, out _, out _) || IntimateWire.TryRead(record, out _, out _, out _);
        t.Check($"turned right round it is read as well ({half}), and it is no line-up, no round and no intimate mode for anybody ({other})", half && !other);

        var plain = record.ToArray();
        bool With(int at, byte value)
        {
            var copy = (byte[])plain.Clone();
            copy[at] = value;
            return SpotWire.TryRead(copy, out _, out _);
        }

        t.Check("one of a later version, with a flag nobody writes, or 32 m away is not read", !With(5, 2) && !With(6, 4) && !With(9, 0x7F) && With(5, 1));

        var (now, pet, hold) = (1_800_000_000_000L, ActRecord(5, ActKind.Tap, 60), ActRecord(6, ActKind.Hold));
        var secret = RandomNumberGenerator.GetBytes(32);
        var round = new byte[30];
        RoundWire.Write(round, IntimateWire.Says.On, new IntimateShared(9, 2, true, 1500, SaysRock: true, Rocks: true), RoundWire.Has.All, 0xFFFFFFFF);
        var without = new Old019(Mira, secret, Everyone, () => now).Read(Content(77, now, 2, pet, hold), 40, now);
        var with2 = new Old019(Mira, secret, Everyone, () => now).Read(Content(77, now, 4, plain, pet, round, hold), 40, now);
        t.Check($"0.19 reads a box with a round and a spot for watchers exactly as the box without; 0.20.1 and socket choice skip both ({Old0201Route(plain)}, {Old0201Route(round)})",
            without == with2 && Old0201Route(plain) == "skipped" && Old0201Route(round) == "skipped" && !OldPick.TryRead(plain, out _, out _, out _) && !OldPick.TryRead(round, out _, out _, out _));
    }

    private static void RoundForWatchers(T t)
    {
        var third = new Third();
        var (flow, on, has) = (new IntimateShared(4, 2, false, 0), true, RoundWire.Has.Gives | RoundWire.Has.InStep);
        third.Says = () =>
        {
            third.A.SayIntimate(Mira, on ? IntimateWire.Says.On : IntimateWire.Says.None, flow, false);
            third.A.SayRound([Brio], has, SocketPick.Outside);
            // Both others are in the mode with her as far as their own screens go: only the one it is meant for may hear it so.
            third.M.SayIntimate(Aria, IntimateWire.Says.On, flow, false);
            third.B.SayIntimate(Aria, IntimateWire.Says.On, flow, false);
        };
        third.Run(2.0);
        var (forMira, forBrio) = (third.For(false), third.For(true));
        t.Check($"a round of two: she gets it as hers (kinds {string.Join(' ', forMira)}), who watches gets it as one to watch (kinds {string.Join(' ', forBrio)}), neither the other's",
            forMira.SequenceEqual([IntimateWire.Kind]) && forBrio.SequenceEqual([RoundWire.Kind]) && third.MiraRounds.Count == 0 && third.BrioIntimate == 0 && third.MiraIntimate > 0);
        var heard = third.BrioRounds.LastOrDefault();
        t.Check($"it says who it is with, who gives, and Outside as picked ({heard.Has}, {heard.Flow.Socket}, step {heard.Flow.Step})",
            third.BrioRounds.Count > 0 && heard is { From: Aria, With: Mira } && heard.Has == has && heard.Flow is { Socket: SocketPick.Outside, Step: 2, Rev: 4 } && heard.Says.HasFlag(IntimateWire.Says.On));

        var from = third.Clock.Now;
        third.Run(30.0);
        t.Check($"half a minute with nothing new costs {third.Boxes(true, from)} boxes for who watches", third.Boxes(true, from) is >= 9 and <= 11);

        third.BrioRounds.Clear();
        on = false;
        third.Run(1.0);
        var over = third.BrioRounds.Count(static round => (round.Says & IntimateWire.Says.On) == 0);
        third.Run(8.0);
        from = third.Clock.Now;
        third.Run(20.0);
        var after = third.BrioRounds.Count(static round => (round.Says & IntimateWire.Says.On) != 0);
        t.Check($"over, who watches hears so within a second ({over}), never again that it is on ({after}), and after a while nothing is written for it any more ({third.Boxes(true, from)} boxes in 20 s)",
            over > 0 && after == 0 && third.Boxes(true, from) == 0);

        // Ended by a switch or because the other one is gone: told all the same.
        on = true;
        third.Run(2.0);
        third.BrioRounds.Clear();
        third.Says = () =>
        {
            third.A.NoIntimate();
            third.A.SayRound(null, RoundWire.Has.None);
        };
        third.Run(1.0);
        var told = third.BrioRounds.Any(static round => (round.Says & IntimateWire.Says.On) == 0);
        third.Run(8.0);
        from = third.Clock.Now;
        third.Run(20.0);
        after = third.BrioRounds.Count(static round => (round.Says & IntimateWire.Says.On) != 0);
        t.Check($"switched off in the middle, they are told as well ({told}), never again that it is on ({after}), and then nothing more is written ({third.Boxes(true, from)} boxes in 20 s)",
            told && after == 0 && third.Boxes(true, from) == 0);
    }

    private static void RoundAlone(T t)
    {
        var third = new Third();
        var (with, has) = (PairLive.Nobody, RoundWire.Has.Gives | RoundWire.Has.Alone);
        third.Says = () =>
        {
            third.A.SayIntimate(with, IntimateWire.Says.On, new IntimateShared(1, 1, false, 0), false);
            third.A.SayRound(with == PairLive.Nobody ? [Mira, Brio] : [Brio], has);
        };
        third.Run(2.0);
        t.Check($"a round alone goes to both pairs near as one to watch, with nobody named ({third.MiraRounds.Count} and {third.BrioRounds.Count} heard), and is nobody's round",
            third.MiraRounds.Count > 0 && third.BrioRounds.Count > 0 && third.BrioRounds.Concat(third.MiraRounds).All(static round => round.With.Length == 0 && round.Has.HasFlag(RoundWire.Has.Alone))
            && third.MiraIntimate + third.BrioIntimate == 0 && third.For(false).SequenceEqual([RoundWire.Kind]));

        // She steps up: from then on it is hers, and the third keeps watching without a gap.
        third.BrioRounds.Clear();
        (with, has) = (Mira, RoundWire.Has.Gives);
        third.Run(2.0);
        var gap = third.BrioRounds.Exists(static round => (round.Says & IntimateWire.Says.On) == 0);
        t.Check($"she steps up: she gets it as hers (kinds {string.Join(' ', third.For(false))}), and the third hears who it is with, never that it was over ({gap})",
            third.For(false).SequenceEqual([IntimateWire.Kind]) && third.BrioRounds.Count > 0 && third.BrioRounds[^1].With == Mira && !gap);

        // And back again.
        third.BrioRounds.Clear();
        third.MiraRounds.Clear();
        (with, has) = (PairLive.Nobody, RoundWire.Has.Gives | RoundWire.Has.Alone);
        third.Run(2.0);
        t.Check($"she steps back: alone again for both (kinds {string.Join(' ', third.For(false))} and {string.Join(' ', third.For(true))})",
            third.MiraRounds.Count > 0 && third.BrioRounds.Count > 0 && third.BrioRounds[^1].With.Length == 0 && !third.For(false).Contains(IntimateWire.Kind));
    }

    private static void RoundNewsIsQuick(T t)
    {
        var third = new Third();
        var flow = new IntimateShared(1, 1, false, 0);
        List<string> watch = [Brio];
        var pick = SocketPick.None;
        third.Says = () =>
        {
            // Never said to be news: as a change the other one of the two made comes in.
            third.A.SayIntimate(Mira, IntimateWire.Says.On, flow, false);
            third.A.SayRound(watch, RoundWire.Has.Gives, pick);
        };
        third.Run(3.0);

        double Until(Func<RoundIn, bool> what)
        {
            third.BrioRounds.Clear();
            for (var i = 1; i <= 50; i++)
            {
                third.Run(0.1);
                if (third.BrioRounds.Exists(round => what(round)))
                    return i * 0.1;
            }

            return double.PositiveInfinity;
        }

        flow = flow with { Rev = 2, Step = 3 };
        var faster = Until(static round => round.Flow.Step == 3);
        flow = flow with { Rev = 3, HasClimax = true, ClimaxIn = 2000 };
        var climax = Until(static round => round.Flow.HasClimax);
        pick = SocketPick.Anus;
        var into = Until(static round => round.Flow.Socket == SocketPick.Anus);
        t.Check(FormattableString.Invariant($"what the other one of the two changes reaches who watches as soon as what the user changes: faster {faster:F1} s, the climax {climax:F1} s, where to {into:F1} s"),
            faster <= 0.6 && climax <= 0.6 && into <= 0.6);

        // One who comes into sight and goes again costs the others nothing.
        var from = third.Clock.Now;
        third.Says = () =>
        {
            third.A.SayIntimate(PairLive.Nobody, IntimateWire.Says.On, flow, false);
            third.A.SayRound((third.Clock.Now - from) % 400 < 200 ? [Brio] : [Brio, Mira], RoundWire.Has.Gives, pick);
        };
        third.Run(1.0);
        from = third.Clock.Now;
        third.Run(12.0);
        t.Check($"somebody who comes and goes five times in two seconds costs who stays nothing ({third.Boxes(true, from)} boxes in 12 s)", third.Boxes(true, from) <= 5);
    }

    private static void RoundWithBadLine(T t)
    {
        var third = new Third();
        var on = true;
        third.Says = () =>
        {
            third.A.SayIntimate(Mira, on ? IntimateWire.Says.On : IntimateWire.Says.None, new IntimateShared(1, 1, false, 0), false);
            third.A.SayRound([Brio], RoundWire.Has.Gives);
        };
        third.Run(3.0);
        third.BrioRounds.Clear();
        var fails = 1;
        third.Box.PutAnswer = address => address == third.ToBrio && fails-- > 0 ? PutResult.Unreachable : null;
        on = false;
        third.Run(4.0);
        t.Check($"the box that says it is over is lost on the way once: it is said again in time ({third.BrioRounds.Count(static round => (round.Says & IntimateWire.Says.On) == 0)} heard)",
            third.BrioRounds.Exists(static round => (round.Says & IntimateWire.Says.On) == 0));
    }

    private static void SpotForWatchers(T t)
    {
        var third = new Third();
        var said = new SpotSaid(true, true, new LineUpOffset(0.35f, 0.02f, 0f, 178f));
        List<string>? watch = [Brio];
        third.Says = () => third.A.SaySpot(watch, Mira, said);
        third.Run(2.0);
        var heard = third.BrioSpots.LastOrDefault();
        t.Check($"where Adjust draws her goes to who watches and not to the one it is with ({third.BrioSpots.Count} and {third.MiraSpots.Count} heard), and is no line-up with the reader ({third.BrioLines.Count})",
            third.BrioSpots.Count > 0 && third.MiraSpots.Count == 0 && third.BrioLines.Count == 0 && heard is { From: Aria, With: Mira } && heard.Said == said);

        var from = third.Clock.Now;
        third.Run(30.0);
        var quiet = third.Boxes(true, from);
        t.Check($"half a minute with nothing new costs {quiet} boxes", quiet is >= 9 and <= 11);

        from = third.Clock.Now;
        var nudge = 0;
        third.Says = () => third.A.SaySpot(watch, Mira, said = said with { Offset = (said.Offset with { Up = 0.001f * ++nudge }).Quantized() });
        third.Run(12.0);
        var often = third.Boxes(true, from);
        third.Says = () => third.A.SaySpot(watch, Mira, said);
        third.BrioSpots.Clear();
        third.Run(3.5);
        t.Check($"moved in every frame for 12 s it costs {often} boxes, and in the end it is where it was left ({(third.BrioSpots.Count > 0 ? third.BrioSpots[^1].Said.Offset.Up : -1f):F3} of {said.Offset.Up:F3} m)",
            often <= 13 && third.BrioSpots.Count > 0 && third.BrioSpots[^1].Said == said);

        third.BrioSpots.Clear();
        third.Says = () => third.A.SaySpot(null, string.Empty, default);
        third.Run(1.5);
        var off = third.BrioSpots.Exists(static spot => !spot.Said.On);
        third.Run(9.0);
        from = third.Clock.Now;
        // A box from the moment before may still be on its way: what counts is what is heard after the word that it is off.
        var on = third.BrioSpots.SkipWhile(static spot => spot.Said.On).Count(static spot => spot.Said.On);
        third.Run(20.0);
        t.Check($"switched off, they hear so ({off}), never again that it is on ({on}), and after a while nothing is written for it any more ({third.Boxes(true, from)} boxes in 20 s)",
            off && on == 0 && third.Boxes(true, from) == 0);

        // With a companion: there is nobody it is with, so everybody near who may watch gets it, and nobody takes it for a line-up with themselves.
        var alone = new SpotSaid(true, false, new LineUpOffset(0f, 0.04f, 0.06f, 12f));
        third.BrioSpots.Clear();
        third.MiraSpots.Clear();
        third.Says = () => third.A.SaySpot([Brio, Mira], PairLive.Nobody, alone);
        third.Run(2.0);
        t.Check($"with a companion Adjust has her somewhere else: both near hear it, with nobody ({third.BrioSpots.Count} and {third.MiraSpots.Count} heard)",
            third.BrioSpots.Count > 0 && third.MiraSpots.Count > 0 && third.BrioSpots[^1] is { From: Aria, With: "" } one && one.Said == alone && third.MiraSpots[^1] is { With: "" } other && other.Said == alone);
        third.Says = () => third.A.SaySpot(null, string.Empty, default);
        third.Run(9.0);

        // Somebody else is played: nothing of the first one's goes to anybody.
        third.Says = () => third.A.SaySpot(watch, Mira, said);
        third.Run(2.0);
        third.As("Somebody Else@73");
        third.Says = null;
        third.BrioSpots.Clear();
        var wrote = third.Box.Written.Count;
        third.Run(3.0);
        var later = third.Box.Written.Skip(wrote).Count(box => PairCrypto.TryOpenLive(third.WithBrio, "Somebody Else@73", box.Address, box.Data, out var plain)
                                                                 && Enumerable.Range(0, plain[16]).Any(i => plain[17 + i * 30 + 4] == SpotWire.Kind));
        t.Check($"another character is played: nothing of where the first one was drawn goes out as theirs ({later} boxes)", later == 0);
    }

    private static void SpotBudget(T t)
    {
        // The round and the spot together cost who watches no more than the round alone.
        int Cost(bool spot)
        {
            var third = new Third();
            third.Says = () =>
            {
                third.A.SayIntimate(Mira, IntimateWire.Says.On, new IntimateShared(1, 1, false, 0), false);
                third.A.SayRound([Brio], RoundWire.Has.Gives);
                if (spot)
                    third.A.SaySpot([Brio], Mira, new SpotSaid(true, true, new LineUpOffset(0.3f, 0f, 0f, 180f)));
            };
            third.Run(3.0);
            var from = third.Clock.Now;
            third.Run(30.0);
            var kinds = third.For(true);
            return kinds.Contains(RoundWire.Kind) && kinds.Contains(SpotWire.Kind) == spot ? third.Boxes(true, from) : -1;
        }

        var (alone, both) = (Cost(false), Cost(true));
        t.Check($"a round with Adjust on costs who watches as many boxes as a round without ({both} and {alone} in half a minute)", alone > 0 && both > 0 && both <= alone + 1);
    }
}
