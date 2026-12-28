using System;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The two choices there were before the two could be moved as one, as most checks say them: the user, or the other one. </summary>
internal static class LineUpChoice
{
    public static bool SetMover(this LineUpState state, bool self) => state.SetMover(self ? LineUpWho.Me : LineUpWho.Them);

    public static bool Choose(this AnimApart apart, bool me) => apart.Choose(me ? LineUpWho.Me : LineUpWho.Them);
}

/// <summary> Adjust with the two moved as one. </summary>
internal static unsafe partial class LineUpTests
{
    private static void BothAsOne(T t)
    {
        BothPresses(t);
        BothPicked(t);
        BothScreens(t);
    }

    private static readonly LineUpOffset FaceToFace = new(0.8f, 0.1f, 0f, 172f);

    private static void Frames(LineUpState state, LineUpOffset home, int count)
    {
        for (var k = 0; k < count; k++)
        {
            state.See(home);
            state.Step(new LineUpSeen(true, Vector3.Zero, home.Local, PartnerMoves: false), 1f / 60f);
        }
    }

    /// <summary> Where the partner is against the user, wherever the two are. </summary>
    private static LineUpOffset Between(in (LineUpOffset Me, LineUpOffset Them) spots) => spots.Me.Inverse().Then(spots.Them);

    private static void BothPresses(T t)
    {
        var random = new Random(41);
        var (jumps, apart, onTheWay, over, stuck) = (0f, 0f, 0f, 0f, 0);
        for (var run = 0; run < 60; run++)
        {
            var state = new LineUpState();
            state.See(FaceToFace);
            state.Begin(FaceToFace);
            Frames(state, FaceToFace, 40);
            for (var k = 0; k < 30; k++)
            {
                var was = state.Spots(FaceToFace);
                if (random.Next(4) == 0)
                {
                    // Whoever is picked, nobody goes anywhere by it.
                    state.SetMover((LineUpWho)random.Next(3));
                    var now = state.Spots(FaceToFace);
                    jumps = MathF.Max(jumps, MathF.Max(Between(now.Me, was.Me), Between(now.Them, was.Them)));
                    continue;
                }

                var axis = (LineUpAxis)random.Next(4);
                var way = random.Next(2) * 2 - 1;
                if (!state.MoveBoth)
                {
                    state.Nudge(axis, way, (LineUpStep)random.Next(3));
                    Frames(state, FaceToFace, 30);
                    continue;
                }

                var (least, most) = state.BothRange(axis, FaceToFace);
                var big = random.Next(6) == 0;
                var to = big && axis != LineUpAxis.Turn ? way > 0 ? most : least : state.Pair.Of(axis) + way * LineUpSteps.Of(axis, (LineUpStep)random.Next(3));
                stuck += state.PlaceBoth(state.Pair.With(axis, axis == LineUpAxis.Turn ? to : Math.Clamp(to, least, most))) || big || axis == LineUpAxis.Turn ? 0 : 1;
                apart = MathF.Max(apart, Between(Between(state.Spots(FaceToFace)), Between(was)));
                var spots = state.Spots(FaceToFace);
                // One of them alone is moved here without any limit: from beyond it no press goes further.
                over = MathF.Max(over, MathF.Max(spots.Me.Local.Length() - MathF.Max(was.Me.Local.Length(), LineUpMath.MostAway), (spots.Them.Local - FaceToFace.Local).Length() - MathF.Max((was.Them.Local - FaceToFace.Local).Length(), LineUpMath.MostAway)));
                for (var frame = 0; frame < 25; frame++)
                {
                    Frames(state, FaceToFace, 1);
                    onTheWay = MathF.Max(onTheWay, Between(Between(state.Spots(FaceToFace, shown: true)), Between(was)));
                }
            }
        }

        t.Check($"adjust, both as one, 60 rounds of any presses: picking whom moves nobody ({jumps * 1000f:F2} mm), moved as one the two stay as they are to each other ({apart * 1000f:F3} mm), at every moment on the way too ({onTheWay * 1000f:F3} mm), and neither goes further off than can be drawn ({over * 1000f:F1} mm over; {stuck} presses did nothing)",
            jumps < 2.5e-3f && apart < 1e-4f && onTheWay < 1e-4f && over < 2e-3f && stuck < 40);

        var one = new LineUpState();
        one.See(FaceToFace);
        one.Begin(FaceToFace);
        Frames(one, FaceToFace, 40);
        one.SetMover(LineUpWho.Both);
        one.PlaceBoth(new LineUpOffset(0f, 0f, 0.05f, 0f));
        Frames(one, FaceToFace, 40);
        var up = one.Spots(FaceToFace, shown: true);
        var back = one.Back(FaceToFace);
        Frames(one, FaceToFace, 40);
        var home = one.Spots(FaceToFace, shown: true);
        t.Check($"adjust, both as one: 5 cm up is 5 cm up for each ({up.Me}; {up.Them}), Reset has both where they really are, and it is still both that move", MathF.Abs(up.Me.Up - 0.05f) < 1e-3f && MathF.Abs(up.Them.Up - 0.05f) < 1e-3f
            && back && Between(home.Me, default) < 1e-3f && Between(home.Them, FaceToFace) < 1.5e-3f && one.Who == LineUpWho.Both);
    }

    /// <summary> Back and forth between who moves, as fast as somebody clicks: nobody goes anywhere, and no number changes. The arrangement is that of 2026-12-28, when "Both" said 0 or 22.9 cm by whoever was picked before. </summary>
    private static void BothPicked(T t)
    {
        var home = new LineUpOffset(0.229f, -0.094f, 0f, -120.1f);
        var random = new Random(3);
        var (creep, numbers, set) = (0f, 0f, 0f);
        for (var run = 0; run < 40; run++)
        {
            var state = new LineUpState();
            var real = run == 0 ? home : new LineUpOffset(random.NextSingle() * 2f - 1f, random.NextSingle() * 2f - 1f, random.NextSingle() * 0.4f - 0.2f, random.NextSingle() * 360f - 180f);
            state.See(real);
            state.Begin(real);
            Frames(state, real, 30);
            state.SetMover(LineUpWho.Me);
            if (run % 2 == 0)
                state.LineUp();
            else
                state.Nudge(LineUpAxis.Right, 1, LineUpStep.Big);
            Frames(state, real, 30);
            var pair = LineUpOffset.Zero;
            if (run % 4 > 1)
            {
                pair = new LineUpOffset(0.05f, -0.12f, 0.03f, 25f);
                state.SetMover(LineUpWho.Both);
                state.PlaceBoth(pair);
                Frames(state, real, 30);
            }

            var was = state.Spots(real);
            for (var k = 0; k < 400; k++)
            {
                state.SetMover((LineUpWho)random.Next(3));
                Frames(state, real, random.Next(3));
                numbers = MathF.Max(numbers, Between(state.Pair, pair));
            }

            var now = state.Spots(real);
            creep = MathF.Max(creep, MathF.Max(Between(now.Me, was.Me), Between(now.Them, was.Them)));

            // Taken back, what they did as one leaves nothing behind; a drag there in small steps no more than one step.
            state.SetMover(LineUpWho.Both);
            var before = state.Spots(real);
            for (var k = 1; k <= 200; k++)
                state.PlaceBoth(pair with { Forward = pair.Forward + k * 0.001f, Turn = pair.Turn + k * 0.1f });
            state.PlaceBoth(pair);
            var back = state.Spots(real);
            set = MathF.Max(set, MathF.Max(Between(back.Me, before.Me), Between(back.Them, before.Them)));
        }

        t.Check($"adjust, 40 rounds of 400 picks back and forth: nobody creeps ({creep * 1000f:F2} mm), what Both says never changes by it ({numbers * 1000f:F2} mm), and dragged away and back in small steps the two are where they were ({set * 1000f:F2} mm)",
            creep < 1.6e-3f && numbers == 0f && set < 1.6e-3f);
    }

    private static LineUpShared Sent(in LineUpShared said, bool before)
    {
        Span<byte> record = stackalloc byte[LineUpWire.Bytes];
        LineUpWire.Write(record, said);
        // As 1.9.2 writes it: nothing of the two as one.
        if (before)
            record[5] &= 15;
        LineUpWire.TryRead(record, out var read);
        return read;
    }

    private static void BothScreens(T t)
    {
        foreach (var older in new[] { false, true })
        {
            var (a, b, homeB) = (new LineUpState(), new LineUpState(), FaceToFace.Inverse());
            var random = new Random(7);
            var (worst, lost, says) = (0f, 0, 0f);
            a.See(FaceToFace);
            b.See(homeB);
            a.Begin(FaceToFace);
            void Tell(bool wins)
            {
                b.Hear(Sent(a.Share(), before: false) is var said && older ? said with { Both = null } : Sent(a.Share(), before: false), !wins);
                a.Hear(Sent(b.Share(), older), wins);
                Frames(a, FaceToFace, 25);
                Frames(b, homeB, 25);
            }

            Tell(true);
            for (var k = 0; k < 60; k++)
            {
                // With an Entwine from before only this screen can pick both.
                var by = older || random.Next(2) == 0 ? a : b;
                if (k % 5 == 0)
                    by.SetMover((LineUpWho)random.Next(3));
                var who = a.Who;
                if (by.MoveBoth)
                    by.PlaceBoth(by.Pair.Nudged((LineUpAxis)random.Next(4), random.Next(2) * 2 - 1, LineUpStep.Small));
                else
                    by.Nudge((LineUpAxis)random.Next(4), random.Next(2) * 2 - 1, LineUpStep.Small);
                Tell(k % 2 == 0);
                if (older ? a.Who != who : a.MoveBoth != b.MoveBoth || a.MoveSelf == b.MoveSelf)
                    lost++;

                // Both screens have each of the two at one place in the world: the one's spots, seen from where the other really is.
                var (mine, theirs) = (a.Spots(FaceToFace), b.Spots(homeB));
                worst = MathF.Max(worst, MathF.Max(Between(FaceToFace.Then(theirs.Me), mine.Them), Between(FaceToFace.Then(theirs.Them), mine.Me)));

                // And both say they went as one just as far, each as they face.
                var turned = Vector3.Transform(b.Pair.Local, FaceToFace.Turning);
                says = MathF.Max(says, MathF.Max(Vector3.Distance(turned, a.Pair.Local), MathF.Abs(LineUpOffset.Wrap(a.Pair.Turn - b.Pair.Turn)) * 0.01f));
            }

            a.Back(FaceToFace);
            Tell(true);
            var none = a.Pair == LineUpOffset.Zero && b.Pair == LineUpOffset.Zero;

            t.Check($"adjust, both as one, on two screens{(older ? ", the other with 1.9.2" : string.Empty)}: 60 presses by {(older ? "this one" : "either")}, and each of the two is at the same place on both ({worst * 1000f:F2} mm); who moves is never lost ({lost}); how far they went as one is the same on both ({says * 1000f:F2} mm), and nothing after a Reset ({none})", worst < 6e-3f && lost == 0 && says < 6e-3f && none);
        }

        t.Check("adjust, both as one: the record says it, and one from before says nothing of it", Sent(new LineUpShared(1, true, FaceToFace, true, Both: true), false).Both == true && Sent(new LineUpShared(1, true, FaceToFace, true, Both: false), false).Both == false
            && Sent(new LineUpShared(1, true, FaceToFace, true, Both: true), true).Both == null);
    }
}
