using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Adjust as a third screen shows it: each of the two says where their own body is drawn, and that is where the third draws them. </summary>
internal static unsafe partial class LineUpTests
{
    internal static void RunWatched(T t)
    {
        WhereTheThirdHasThem(t);
        TheSpotAlone(t);
    }

    /// <summary> The two on their own screen, with the real drawing, against what a third works out from the two words alone. </summary>
    private static void WhereTheThirdHasThem(T t)
    {
        const float dt = 1f / 60f;
        var random = new Random(1925);
        var (worst, worstTurn, both, stays) = (0f, 0f, 0, 0);
        for (var round = 0; round < 24; round++)
        {
            var (mineAt, hersAt) = (new Vector3(2f, 0.06f, 3f), new Vector3(2f + random.NextSingle() - 0.5f, 0.1f, 3f + random.NextSingle() - 0.5f));
            using var mine = FakeCharacter.WithPlug(mineAt with { Y = 0.1f }, random.NextSingle() * 360f);
            using var hers = FakeCharacter.WithSockets(hersAt with { Y = 0.14f }, random.NextSingle() * 360f);
            var (state, driver, ea, eb) = (new LineUpState(), new LineUpDriver(), new PoseEditor(0, 1), new PoseEditor(1, 2));
            var (mineGame, hersGame) = (LineUpMath.AnchorOf(mine.Skel->Transform.Position, mine.Skel->Transform.Rotation, mineAt.Y), LineUpMath.AnchorOf(hers.Skel->Transform.Position, hers.Skel->Transform.Rotation, hersAt.Y));
            state.Begin(LineUpMath.Between(mineGame, hersGame));
            if (round % 2 == 1)
                state.SetMover(true);

            void Go(int frames)
            {
                for (var k = 0; k < frames; k++)
                {
                    mine.ResetPose();
                    hers.ResetPose();
                    ea.Begin(mine.Skel);
                    eb.Begin(hers.Skel);
                    driver.Place(state, ea, mineAt, eb, hersAt, false, false, dt, out _);
                    driver.Bake();
                    ea.End();
                    eb.End();
                }
            }

            Go(30);
            for (var k = 0; k < 6; k++)
            {
                state.Nudge((LineUpAxis)random.Next(4), random.Next(2) * 2 - 1, random.Next(2) == 0 ? LineUpStep.Big : LineUpStep.Small);
                Go(20);
                if (k % 2 == 1)
                    state.SetMover(!state.MoveSelf);
            }

            Go(90);

            // What each says of themself: whoever moves against the other one, whoever stays against where the game has them.
            var (stayGame, moveGame) = state.MoveSelf ? (hersGame, mineGame) : (mineGame, hersGame);
            var stay = LineUpMath.Moved(stayGame, state.Still.Clamped().Quantized());
            var move = LineUpMath.Moved(stay, state.Rows.Clamped().Quantized());
            var (stayBody, moveBody) = state.MoveSelf ? (hers, mine) : (mine, hers);
            var (stayPlace, movePlace) = state.MoveSelf ? (hersAt, mineAt) : (mineAt, hersAt);
            both += state.Still != LineUpOffset.Zero ? 1 : 0;
            stays += state.MoveSelf ? 1 : 0;

            // And as the frame does it: the offset from the game's own place, through the step and back.
            var seen = LineUpMath.Moved(moveGame, LineUpMath.Between(moveGame, move));
            foreach (var (body, place, at) in new[] { (stayBody, stayPlace, stay), (moveBody, movePlace, move), (moveBody, movePlace, seen) })
            {
                var lift = body.Skel->Transform.Position.Y - place.Y;
                worst = MathF.Max(worst, Vector3.Distance(body.WorldNow("n_root"), at.Spot + new Vector3(0f, lift, 0f)));
            }

            worstTurn = MathF.Max(worstTurn, MathF.Abs(MathF.IEEERemainder(seen.Yaw - move.Yaw, MathF.Tau)));
        }

        t.Check(FormattableString.Invariant($"Adjust on a third screen: from what each of the two says of their own body alone it has both where their own screen draws them, {worst * 1000f:F2} mm off at the most in 24 line-ups ({both} with both moved, {stays} with the user as the one who moves)"),
            worst < 0.003f && worstTurn < 1e-3f && both > 4 && stays is > 4 and < 20);
    }

    private static void TheSpotAlone(T t)
    {
        const long Second = 1_000_000;
        const float dt = 1f / 60f;
        var (there, further) = (new LineUpOffset(0.5f, 0f, 0f, 90f), new LineUpOffset(0.9f, 0f, 0f, 90f));
        var now = 100 * Second;

        bool Go(WatchedSpot spot, double seconds, bool wanted, LineUpOffset? to)
        {
            var left = true;
            for (var i = 0; i < seconds * 60; i++)
            {
                now += Second / 60;
                left = spot.Step(now, dt, wanted, to);
            }

            return left;
        }

        var one = new WatchedSpot();
        one.Hear(new SpotSaid(true, true, there), 3, 0x1003, now, now);
        Go(one, 1.0 / 60, true, there);
        var begins = one.Shown == there && one.Weight is > 0f and < 0.2f;
        Go(one, 0.5, true, there);
        t.Check($"a spot begins at what was said and comes in softly ({begins}, then {one.Weight:F2})", begins && one.Weight == 1f);

        var most = 0f;
        for (var (i, last) = (0, one.Shown); i < 120; i++, last = one.Shown)
        {
            Go(one, 1.0 / 60, true, further);
            most = MathF.Max(most, (one.Shown.Local - last.Local).Length());
        }

        t.Check(FormattableString.Invariant($"moved 40 cm at once it follows without a leap ({most * 1000f:F0} mm in a frame at the most) and is there after two seconds ({(one.Shown.Local - further.Local).Length() * 1000f:F1} mm off)"),
            most < 0.04f && (one.Shown.Local - further.Local).Length() < 0.002f);

        Go(one, 0.2, true, null);
        t.Check("with no place to go to it stays as it is drawn", (one.Shown.Local - further.Local).Length() < 0.002f && one.Weight == 1f);

        one.Hear(new SpotSaid(false, true, further), 3, 0x1003, now, now);
        var goes = Go(one, 0.1, true, further) && one.Weight is > 0f and < 1f;
        var gone = !Go(one, 0.5, true, further);
        t.Check($"said to be over it goes out softly ({goes}) and is gone after half a second ({gone})", goes && gone && !one.Showing);

        var two = new WatchedSpot();
        two.Hear(new SpotSaid(true, true, there), 3, 0x1003, now, now);
        Go(two, 1.0, true, there);
        two.Walked(now);
        var out1 = Go(two, 1.0, true, there) && !two.Showing;
        two.Hear(new SpotSaid(true, true, further), 3, 0x1003, now, now);
        Go(two, 0.5, true, further);
        t.Check($"after a walk the old word shows nothing ({out1}); one said after it does ({two.Showing})", out1 && two.Showing);

        var kept = Go(two, 9.0, true, further) && two.Showing;
        var silent = !Go(two, 2.0, true, further);
        t.Check($"ten seconds without a word and it is over ({kept}, {silent})", kept && silent);

        // Whoever moves turns in place: where they are drawn in the world stays; whoever stays turns with their own place.
        (float Off, float Turned) Turning(bool moves)
        {
            var spot = new WatchedSpot();
            spot.Hear(new SpotSaid(true, moves, there), 3, 0x1003, now, now);
            var game = new LineUpAnchor(new Vector3(4f, 0f, -2f), 0.3f);
            spot.Faces(game.Yaw);
            Go(spot, 1.0, true, there);
            var was = LineUpMath.Moved(game, spot.Shown);
            game = game with { Yaw = game.Yaw + 2.2f };
            spot.Faces(game.Yaw);
            var now2 = LineUpMath.Moved(game, spot.Shown);
            return (Vector3.Distance(was.Spot, now2.Spot), MathF.Abs(MathF.IEEERemainder(now2.Yaw - was.Yaw, MathF.Tau)));
        }

        var (mover, stayer) = (Turning(true), Turning(false));
        t.Check(FormattableString.Invariant($"turned round in place, whoever moves is drawn where they were ({mover.Off * 1000f:F2} mm, {mover.Turned:F3} rad), and whoever stays turns along ({stayer.Turned:F2} rad)"),
            mover.Off < 1e-3f && mover.Turned < 1e-3f && MathF.Abs(stayer.Turned - 2.2f) < 1e-3f);

        // Many small steps of time, none at all, and nonsense: always a number.
        var odd = new WatchedSpot();
        odd.Hear(new SpotSaid(true, false, there), -1, 0, now, now);
        foreach (var step in new[] { 0f, float.NaN, -1f, 5f, float.PositiveInfinity, 1e-9f })
            odd.Step(now, step, true, there);
        t.Check($"no time, nonsense and a very long frame leave it a number ({odd.Weight:F2})", float.IsFinite(odd.Weight) && odd.Shown.IsFinite);
    }
}
