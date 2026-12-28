using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary> The line-up of intimate mode: the partner drawn on the user's spot, facing the user's way, or at a nudged offset. </summary>
internal static unsafe partial class LineUpTests
{
    private const float Deg = MathF.PI / 180f;

    public static void Run(T t)
    {
        Offsets(t);
        FromWhereTheyAre(t);
        HowFar(t);
        WhoMoves(t);
        Swapping(t);
        Targets(t);
        Mirror(t);
        Easing(t);
        Gliding(t);
        LinedStays(t);
        Ending(t);
        Wire(t);
        TwoScreens(t);
        TwoScreensShuffled(t);
        Restarts(t);
        RestartsShuffled(t);
        Writer(t);
        KeptPose(t);
        Cost(t);
        Engine(t);
        Driver(t);
        SwitchedOff(t);
        CompanionStopped(t);
        CompanionBoth(t);
        BothAsOne(t);
        Menu(t);
        PairLiveTests.RunLineUp(t);
    }

    private static void Offsets(T t)
    {
        var random = new Random(20261208);
        var worst = 0f;
        for (var i = 0; i < 2000; i++)
        {
            var o = RandomOffset(random);
            var back = o.Inverse().Inverse();
            worst = MathF.Max(worst, Distance(o, back));
        }

        t.Check($"line-up: the mirror of the mirror is the offset itself (2000 offsets, worst {worst * 1000f:F4} mm or hundredth degree)", worst < 1e-3f);

        Near(t, "line-up: 1 m ahead mirrored is 1 m behind", new LineUpOffset(1f, 0f, 0f, 0f).Inverse(), new LineUpOffset(-1f, 0f, 0f, 0f));
        Near(t, "line-up: 1 m ahead, turned round, mirrored is the same (face to face)", new LineUpOffset(1f, 0f, 0f, 180f).Inverse(), new LineUpOffset(1f, 0f, 0f, 180f));
        Near(t, "line-up: 0.5 m to the right turned 90 degrees left, mirrored is 0.5 m ahead turned 90 degrees right", new LineUpOffset(0f, 0.5f, 0f, 90f).Inverse(), new LineUpOffset(0.5f, 0f, 0f, -90f));
        Near(t, "line-up: 10 cm up mirrored is 10 cm down", new LineUpOffset(0f, 0f, 0.1f, 0f).Inverse(), new LineUpOffset(0f, 0f, -0.1f, 0f));

        var zero = LineUpOffset.Zero;
        t.Check("line-up: a click moves 1 cm forward, back, right, left, up and down",
            zero.Nudged(LineUpAxis.Forward, 1, LineUpStep.Small).Forward == 0.01f && zero.Nudged(LineUpAxis.Forward, -1, LineUpStep.Small).Forward == -0.01f
            && zero.Nudged(LineUpAxis.Right, 1, LineUpStep.Small).Right == 0.01f && zero.Nudged(LineUpAxis.Right, -1, LineUpStep.Small).Right == -0.01f
            && zero.Nudged(LineUpAxis.Up, 1, LineUpStep.Small).Up == 0.01f && zero.Nudged(LineUpAxis.Up, -1, LineUpStep.Small).Up == -0.01f);
        t.Check("line-up: Shift moves 10 cm (5 cm up or down) and turns 15 degrees; a click turns 1 degree",
            zero.Nudged(LineUpAxis.Forward, 1, LineUpStep.Big).Forward == 0.1f && zero.Nudged(LineUpAxis.Up, 1, LineUpStep.Big).Up == 0.05f
            && zero.Nudged(LineUpAxis.Turn, 1, LineUpStep.Big).Turn == 15f && zero.Nudged(LineUpAxis.Turn, -1, LineUpStep.Small).Turn == -1f);

        var walked = zero;
        for (var i = 0; i < 100; i++)
            walked = walked.Nudged(LineUpAxis.Forward, 1, LineUpStep.Small).Nudged(LineUpAxis.Turn, 1, LineUpStep.Small);
        for (var i = 0; i < 100; i++)
            walked = walked.Nudged(LineUpAxis.Forward, -1, LineUpStep.Small).Nudged(LineUpAxis.Turn, -1, LineUpStep.Small);
        t.Check($"line-up: 100 clicks forward and left and 100 back land on zero exactly ({walked})", walked == LineUpOffset.Zero);

        t.Check("line-up: Ctrl moves 1 mm and turns a tenth of a degree",
            zero.Nudged(LineUpAxis.Forward, 1, LineUpStep.Fine).Forward == 0.001f && zero.Nudged(LineUpAxis.Up, -1, LineUpStep.Fine).Up == -0.001f && zero.Nudged(LineUpAxis.Turn, 1, LineUpStep.Fine).Turn == 0.1f);

        var far = zero;
        for (var i = 0; i < 40; i++)
            far = far.Nudged(LineUpAxis.Forward, 1, LineUpStep.Big).Nudged(LineUpAxis.Right, -1, LineUpStep.Big).Nudged(LineUpAxis.Up, 1, LineUpStep.Big);
        t.Check($"line-up: 40 big nudges go all the way, past the old 1.5 m and 0.5 m ({far.Forward:F3}, {far.Right:F3}, {far.Up:F3})",
            far.Forward == 4f && far.Right == -4f && far.Up == 2f);
        var round = new LineUpOffset(0f, 0f, 0f, 175f).Nudged(LineUpAxis.Turn, 1, LineUpStep.Big);
        t.Check($"line-up: 175 degrees and 15 more is 170 degrees the other way ({round.Turn})", round.Turn == -170f);
        t.Check("line-up: -180 degrees is 180", new LineUpOffset(0f, 0f, 0f, -180f).Clamped().Turn == 180f);
        t.Check("line-up: what is no number is nothing", new LineUpOffset(float.NaN, float.PositiveInfinity, float.NaN, float.NaN).Clamped() == LineUpOffset.Zero);

        var q = new LineUpOffset(0.123456f, -0.98765f, 0.0004f, 33.333f).Quantized();
        t.Check($"line-up: on the record's steps: millimetres and hundredths of a degree ({q})",
            q.Forward == 123f / 1000f && q.Right == -988f / 1000f && q.Up == 0f && q.Turn == 3333f / 100f && q.Quantized() == q);
    }

    /// <summary> Adjust begins where the two are: the offset between them draws the partner right where the game has it. </summary>
    private static void FromWhereTheyAre(T t)
    {
        var random = new Random(20261224);
        float worst = 0f, worstTurn = 0f, worstSelf = 0f;
        for (var i = 0; i < 2000; i++)
        {
            var (userRoot, userTurn, userGround) = RandomBody(random);
            var (partnerRoot, partnerTurn, partnerGround) = RandomBody(random);
            var user = LineUpMath.AnchorOf(userRoot, userTurn, userGround);
            var partner = LineUpMath.AnchorOf(partnerRoot, partnerTurn, partnerGround);
            var state = new LineUpState();
            state.Begin(LineUpMath.Between(user, partner));
            var (at, turn) = LineUpMath.Target(user, state.View, partner, partnerRoot, partnerTurn);
            worst = MathF.Max(worst, Vector3.Distance(at, partnerRoot));
            worstTurn = MathF.Max(worstTurn, MathF.Abs(LineUpOffset.Wrap((LineUpMath.Yaw(turn) - LineUpMath.Yaw(partnerTurn)) / Deg)));
            state.SetMover(true);
            var (me, _) = LineUpMath.Target(partner, state.Rows, user, userRoot, userTurn);
            worstSelf = MathF.Max(worstSelf, Vector3.Distance(me, userRoot));
        }

        t.Check(FormattableString.Invariant($"adjust: turned on, nobody jumps: 2000 couples, the partner drawn at most {worst * 1000f:F2} mm and {worstTurn:F3} degrees from where the game has them, or the user {worstSelf * 1000f:F2} mm"),
            worst < 0.001f && worstTurn < 0.01f && worstSelf < 0.002f);

        // On a lap: 22 cm ahead of the one who sits, 12 cm up, facing them.
        var lap = LineUpMath.Between(new LineUpAnchor(new Vector3(2f, 0f, 5f), 90f * Deg), new LineUpAnchor(new Vector3(2.22f, 0.12f, 5f), -90f * Deg));
        Near(t, "adjust: on someone's lap, face to face, it starts there and turned round, not on one spot", lap, new LineUpOffset(0.22f, 0f, 0.12f, 180f));

        var state2 = new LineUpState();
        state2.Begin(lap);
        var began = state2 is { On: true, Exact: false } && state2.View.Near(lap);
        var exact = state2.LineUp() && state2 is { On: true, Exact: true } && !state2.LineUp();
        var back = state2.Place(lap) && state2.View.Near(lap) && !state2.Exact;
        var anew = new LineUpState();
        anew.Begin(lap);
        anew.Step(new LineUpSeen(true, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        t.Check($"adjust: the first frame already shows the spot it begins at, not one on its way there ({anew.Shown})", anew.Showing && anew.Shown == anew.Rows);
        t.Check("adjust: on keeps the lap, Line up puts them exactly on one spot and has nothing to do twice, Reset takes them back to the lap", began && exact && back);
    }

    /// <summary> How far the rows go: the one who moves stays where the game can draw them, wherever the two really are. </summary>
    private static void HowFar(T t)
    {
        var random = new Random(24);
        float worst = 0f, least = float.MaxValue;
        for (var i = 0; i < 2000; i++)
        {
            var real = RandomOffset(random);
            var at = real;
            foreach (var axis in new[] { LineUpAxis.Forward, LineUpAxis.Right, LineUpAxis.Up })
            {
                var (from, to) = LineUpMath.Range(axis, at, real);
                var edge = at.With(axis, random.Next(2) == 0 ? from : to);
                worst = MathF.Max(worst, Vector3.Distance(edge.Local, real.Local));
                least = MathF.Min(least, Vector3.Distance(edge.Local, real.Local));
                at = at.With(axis, at.Of(axis) + (float)(random.NextDouble() - 0.5) * 4f);
            }
        }

        t.Check(FormattableString.Invariant($"adjust: at the end of any row the one who moves is {least:F3} to {worst:F3} m from where they really are, less than the {PoseEditor.MaxDrawnAway:F0} m a body can be drawn away"),
            MathF.Abs(least - LineUpMath.MostAway) < 1e-3f && MathF.Abs(worst - LineUpMath.MostAway) < 1e-3f && LineUpMath.MostAway + LineUpSteps.Big < PoseEditor.MaxDrawnAway);

        var (behind, ahead) = LineUpMath.Range(LineUpAxis.Forward, new LineUpOffset(2f, 0f, 0f, 0f), new LineUpOffset(2f, 0f, 0f, 0f));
        t.Check($"adjust: with the partner really 2 m ahead the row goes from {behind:F1} to {ahead:F1} m, and a turn never ends",
            behind == -3.5f && ahead == 7.5f && !LineUpMath.AtEdge(LineUpAxis.Turn, 1, new LineUpOffset(0f, 0f, 0f, 180f), default)
            && LineUpMath.AtEdge(LineUpAxis.Up, 1, new LineUpOffset(0f, 0f, LineUpMath.MostAway, 0f), default) && !LineUpMath.AtEdge(LineUpAxis.Up, -1, new LineUpOffset(0f, 0f, LineUpMath.MostAway, 0f), default));
    }

    /// <summary> The rows move the one who is picked: turned, that one turns in place, and forward is forward. </summary>
    private static void WhoMoves(T t)
    {
        var lap = new LineUpOffset(0.22f, 0.05f, 0.1f, 143f);
        var user = new LineUpAnchor(new Vector3(1f, 0f, 2f), 37f * Deg);
        var partner = new LineUpAnchor(user.Spot + Vector3.Transform(lap.Local, LineUpMath.YawTurn(user.Yaw)), user.Yaw + lap.Turn * Deg);
        var state = new LineUpState();
        state.Begin(lap);
        state.SetMover(true);

        (Vector3 At, float Yaw) Me()
        {
            var (at, turn) = LineUpMath.Target(partner, state.Rows, user, user.Spot, LineUpMath.YawTurn(user.Yaw));
            return (at, LineUpMath.Yaw(turn) / Deg);
        }

        var (before, faced) = Me();
        state.Place(state.Rows.With(LineUpAxis.Turn, state.Rows.Turn + 180f));
        var (after, faces) = Me();
        t.Check(FormattableString.Invariant($"adjust, Moves: Me: the half turn turns me in place ({Vector3.Distance(before, after) * 1000f:F2} mm off, {LineUpOffset.Wrap(faces - faced):F1} degrees)"),
            Vector3.Distance(before, after) < 0.002f && MathF.Abs(MathF.Abs(LineUpOffset.Wrap(faces - faced)) - 180f) < 0.02f);

        state.Place(state.Rows.With(LineUpAxis.Turn, state.Rows.Turn + 180f));
        var start = Me().At;
        state.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
        var ahead = Vector3.Dot(Me().At - start, Vector3.Transform(Vector3.UnitZ, LineUpMath.YawTurn(partner.Yaw)));
        t.Check($"adjust, Moves: Me: forward takes me 10 cm the way the other faces ({ahead * 100f:F2} cm)", MathF.Abs(ahead - 0.1f) < 0.0015f);

        var from = state.Rows;
        for (var i = 0; i < 500; i++)
            state.Nudge(LineUpAxis.Forward, 1, LineUpStep.Fine);
        for (var i = 0; i < 500; i++)
            state.Nudge(LineUpAxis.Forward, -1, LineUpStep.Fine);
        t.Check($"adjust, Moves: Me: 500 fine steps there and 500 back, and no row drifted ({from} / {state.Rows})", state.Rows.Near(from));

        var (a, b) = (new LineUpState(), new LineUpState());
        a.Begin(lap);
        var same = b.Hear(a.Share(), false) && a.Rows == b.Rows && !a.MoveSelf && b.MoveSelf;
        b.Nudge(LineUpAxis.Right, 1, LineUpStep.Small);
        a.Hear(b.Share(), true);
        t.Check($"adjust: both screens show the same numbers, whoever presses ({a.Rows} / {b.Rows})", same && a.Rows == b.Rows && MathF.Abs(a.Rows.Right - 0.06f) < 1e-5f);

        // From one to the other while it shows: what is drawn is the same arrangement, seen from the other one.
        var still = new LineUpSeen(true, Vector3.Zero, Vector3.UnitX);
        for (var k = 0; k < 60; k++)
            a.Step(still, 1f / 60f);
        var shown = a.Shown;
        a.SetMover(true);
        a.Step(still, 1f / 60f);
        t.Check("adjust: picking who moves keeps the two as they are against each other", Distance(a.Shown, shown.Inverse()) < 1e-3f);
    }

    /// <summary> Who moves swapped, over and over, with both bodies really drawn: nobody goes anywhere, on either screen. </summary>
    private static void Swapping(T t)
    {
        var random = new Random(1224);
        var worst = 0f;
        for (var i = 0; i < 2000; i++)
        {
            var (a, b) = (RandomOffset(random), RandomOffset(random));
            worst = MathF.Max(worst, MathF.Max(Distance(a.Then(a.Inverse()), LineUpOffset.Zero), Distance(a.Then(b).Then(b.Inverse()), a)));
        }

        t.Check($"line-up: one offset after another and back again is nothing (worst {worst * 1000f:F4} mm)", worst < 1e-3f);

        // As in the game: on a lap, 33 cm behind and turned round, moved 10 cm closer.
        using var mine = FakeCharacter.WithPlug(new Vector3(2f, 0.1f, 3f), 40f);
        using var hers = FakeCharacter.WithSockets(new Vector3(1.8f, 0.14f, 2.74f), 218.8f);
        var (mineAt, hersAt) = (new Vector3(2f, 0.06f, 3f), new Vector3(1.8f, 0.1f, 2.74f));
        const float dt = 1f / 60f;

        (Vector3 Me, Vector3 Them) Frames(LineUpState state, LineUpDriver driver, PoseEditor own, PoseEditor partner, bool mirrored, int count, ref float jump, (Vector3 Me, Vector3 Them)? from)
        {
            var last = from;
            for (var k = 0; k < count; k++)
            {
                mine.ResetPose();
                hers.ResetPose();
                own.Begin(mirrored ? hers.Skel : mine.Skel);
                partner.Begin(mirrored ? mine.Skel : hers.Skel);
                driver.Place(state, own, mirrored ? hersAt : mineAt, partner, mirrored ? mineAt : hersAt, false, false, dt, out _);
                driver.Bake();
                own.End();
                partner.End();
                var now = (mine.WorldNow("n_root"), hers.WorldNow("n_root"));
                if (last is { } was)
                    jump = MathF.Max(jump, MathF.Max(Vector3.Distance(now.Item1, was.Me), Vector3.Distance(now.Item2, was.Them)));
                last = now;
            }

            return last!.Value;
        }

        var (state, driver) = (new LineUpState(), new LineUpDriver());
        var (ea, eb) = (new PoseEditor(0, 1), new PoseEditor(1, 2));
        var real = LineUpMath.Between(LineUpMath.AnchorOf(mine.Skel->Transform.Position, mine.Skel->Transform.Rotation, mineAt.Y), LineUpMath.AnchorOf(hers.Skel->Transform.Position, hers.Skel->Transform.Rotation, hersAt.Y));
        var home = ((Vector3)mine.Skel->Transform.Position, (Vector3)hers.Skel->Transform.Position);
        state.Begin(real);
        var ignored = 0f;
        Frames(state, driver, ea, eb, false, 30, ref ignored, null);
        state.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
        var put = Frames(state, driver, ea, eb, false, 60, ref ignored, null);
        var moved = Vector3.Distance(put.Them, home.Item2);

        var jumped = 0f;
        var now2 = put;
        for (var k = 0; k < 30; k++)
        {
            state.SetMover(k % 2 == 0);
            now2 = Frames(state, driver, ea, eb, false, 1 + k % 7, ref jumped, now2);
        }

        var drift = MathF.Max(Vector3.Distance(now2.Me, put.Me), Vector3.Distance(now2.Them, put.Them));
        t.Check(FormattableString.Invariant($"adjust: moved {moved * 100f:F1} cm, then who moves swapped 30 times: nobody goes more than {jumped * 1000f:F2} mm in a frame, {drift * 1000f:F2} mm in all"),
            moved is > 0.09f and < 0.11f && jumped < 0.0015f && drift < 0.004f);

        // Swapped, the arrows move me from where I am, and the partner stays where they were put.
        state.SetMover(true);
        now2 = Frames(state, driver, ea, eb, false, 30, ref ignored, null);
        state.Nudge(LineUpAxis.Up, 1, LineUpStep.Big);
        var up = Frames(state, driver, ea, eb, false, 60, ref ignored, null);
        t.Check(FormattableString.Invariant($"adjust: after the swap 5 cm up takes me up {(up.Me - now2.Me).Y * 100f:F1} cm, and the partner stays ({Vector3.Distance(up.Them, now2.Them) * 1000f:F2} mm)"),
            MathF.Abs((up.Me - now2.Me).Y - 0.05f) < 0.0015f && Vector3.Distance(up.Them, now2.Them) < 0.0005f && state.Still != LineUpOffset.Zero);

        // The partner's own screen, told of all this, draws the two at the very same places.
        var (theirs, theirDriver) = (new LineUpState(), new LineUpDriver());
        var record = new byte[LineUpWire.Bytes];
        LineUpWire.Write(record, state.Share());
        var heard = LineUpWire.TryRead(record, out var word) && theirs.Hear(word, false);
        var there = Frames(theirs, theirDriver, new PoseEditor(1, 2), new PoseEditor(0, 1), true, 60, ref ignored, null);
        t.Check(FormattableString.Invariant($"adjust: with both moved, the partner's screen shows both where this one does ({Vector3.Distance(there.Me, up.Me) * 1000f:F2} and {Vector3.Distance(there.Them, up.Them) * 1000f:F2} mm apart)"),
            heard && theirs is { MoveSelf: false } && Vector3.Distance(there.Me, up.Me) < 0.0015f && Vector3.Distance(there.Them, up.Them) < 0.0015f);
        var swapThere = 0f;
        theirs.SetMover(true);
        state.Hear(theirs.Share(), true);
        var here = Frames(state, driver, ea, eb, false, 30, ref swapThere, up);
        t.Check(FormattableString.Invariant($"adjust: swapped on the partner's screen, nobody moves on this one ({swapThere * 1000f:F2} mm in a frame, {Vector3.Distance(here.Me, up.Me) * 1000f:F2} mm in all)"),
            swapThere < 0.0015f && Vector3.Distance(here.Me, up.Me) < 0.002f && !state.MoveSelf);

        // An Entwine from before swaps: it says nothing of the one who does not move, and here nobody moves all the same.
        var oldWord = state.Share() with { Rev = (ushort)(state.Rev + 1), InSenderFrame = !state.Mine, SenderMoves = state.MoveSelf, Still = null };
        swapThere = 0f;
        var took = state.Hear(oldWord, true);
        var after = Frames(state, driver, ea, eb, false, 30, ref swapThere, here);
        t.Check(FormattableString.Invariant($"adjust: swapped by an older Entwine, nobody moves here either ({swapThere * 1000f:F2} mm in a frame)"),
            took && state.MoveSelf && swapThere < 0.0015f && Vector3.Distance(after.Me, here.Me) < 0.002f && Vector3.Distance(after.Them, here.Them) < 0.002f);
        var rev = state.Rev;
        t.Check("adjust: an older Entwine saying the same back changes nothing", !state.Hear(oldWord with { Rev = rev }, true) && state.Still != LineUpOffset.Zero);

        var back = state.Back(real);
        var reset = Frames(state, driver, ea, eb, false, 90, ref ignored, null);
        t.Check(FormattableString.Invariant($"adjust: Reset takes both back to where they really are ({Vector3.Distance(reset.Me, home.Item1) * 1000f:F2} and {Vector3.Distance(reset.Them, home.Item2) * 1000f:F2} mm off), and has nothing to do twice"),
            back && !state.Back(real) && state.Still == LineUpOffset.Zero && Vector3.Distance(reset.Me, home.Item1) < 0.0015f && Vector3.Distance(reset.Them, home.Item2) < 0.0015f);

        // Let go with both moved: both ease back, and the game's own pose is left.
        state.SetMover(!state.MoveSelf);
        state.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
        Frames(state, driver, ea, eb, false, 60, ref ignored, null);
        state.SetMover(!state.MoveSelf);
        var on = Frames(state, driver, ea, eb, false, 30, ref ignored, null);
        var bothOut = state.Still != LineUpOffset.Zero;
        state.Toggle();
        var ease = 0f;
        var gone = Frames(state, driver, ea, eb, false, 60, ref ease, on);
        t.Check(FormattableString.Invariant($"adjust: let go after a swap, both ease back (at most {ease * 100f:F1} cm in a frame) and nothing is written any more"),
            bothOut && !state.Showing && ease < 0.012f && Vector3.Distance(gone.Me, home.Item1) < 1e-4f && Vector3.Distance(gone.Them, home.Item2) < 1e-4f && mine.PoseIsUntouched(out _) && hers.PoseIsUntouched(out _));
        state.Begin(real);
        t.Check("adjust: on again it starts with neither moved", state.Still == LineUpOffset.Zero);
    }

    private static void Targets(T t)
    {
        var userRoot = new Vector3(2f, 0.10f, 5f);
        var userTurn = LineUpMath.YawTurn(90f * Deg);
        var user = LineUpMath.AnchorOf(userRoot, userTurn, 0f);
        var partnerRoot = new Vector3(-1f, 1.04f, 3f);
        var partnerTurn = LineUpMath.YawTurn(-30f * Deg);
        var partner = LineUpMath.AnchorOf(partnerRoot, partnerTurn, 1.0f);

        var (at, turn) = LineUpMath.Target(user, LineUpOffset.Zero, partner, partnerRoot, partnerTurn);
        t.Check($"line-up: lined up, the partner stands on the user's spot ({at.X:F3}, {at.Z:F3})", MathF.Abs(at.X - 2f) < 1e-5f && MathF.Abs(at.Z - 5f) < 1e-5f);
        t.Near("line-up: on the user's ground with the partner's own 4 cm heels, not the user's 10 cm", at.Y, 0.04f, 1e-5f);
        t.Near("line-up: facing the user's way", LineUpMath.Yaw(turn) / Deg, 90f, 1e-3f);

        var (ahead, _) = LineUpMath.Target(user, new LineUpOffset(1f, 0f, 0f, 0f), partner, partnerRoot, partnerTurn);
        t.NearV("line-up: 1 m ahead of a user who faces +X is 1 m along +X", ahead, new Vector3(3f, 0.04f, 5f), 1e-5f);
        var (right, _) = LineUpMath.Target(user, new LineUpOffset(0f, 1f, 0.2f, 0f), partner, partnerRoot, partnerTurn);
        t.NearV("line-up: 1 m to the right of a user who faces +X is 1 m along +Z, 20 cm up is 20 cm higher", right, new Vector3(2f, 0.24f, 6f), 1e-5f);
        var (_, turned) = LineUpMath.Target(user, new LineUpOffset(0f, 0f, 0f, 180f), partner, partnerRoot, partnerTurn);
        t.Near("line-up: turned round, the partner faces the user's way turned half round", MathF.Abs(LineUpOffset.Wrap(LineUpMath.Yaw(turned) / Deg - 270f)), 0f, 1e-3f);

        var tilted = Quaternion.Normalize(partnerTurn * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 8f * Deg));
        var (_, keptTilt) = LineUpMath.Target(user, LineUpOffset.Zero, LineUpMath.AnchorOf(partnerRoot, tilted, 1f), partnerRoot, tilted);
        var tiltAfter = Quaternion.Conjugate(LineUpMath.YawTurn(LineUpMath.Yaw(keptTilt))) * keptTilt;
        t.Near("line-up: an 8 degree tilt of the partner's root stays 8 degrees", 2f * MathF.Acos(Math.Clamp(MathF.Abs(tiltAfter.W), 0f, 1f)) / Deg, 8f, 0.01f);

        var (spot, facing) = LineUpMath.CompanionSpot(user, new LineUpOffset(0.5f, 0f, 0f, 180f));
        t.NearV("line-up: a companion 0.5 m ahead stands 0.5 m along the user's facing, on the user's ground", spot, new Vector3(2.5f, 0f, 5f), 1e-5f);
        t.Near("line-up: and faces back toward the user", MathF.Abs(LineUpMath.WrapRadians(facing - 270f * Deg)), 0f, 1e-4f);

        var (half, halfFacing) = LineUpMath.CompanionStep(new Vector3(2f, 0f, 0f), 170f * Deg, Vector3.Zero, -170f * Deg, 0.5f);
        var (there, thereFacing) = LineUpMath.CompanionStep(new Vector3(2f, 0f, 0f), 170f * Deg, Vector3.Zero, -170f * Deg, 1f);
        t.Check($"line-up: a companion half way there stands half way ({half.X:F2} m) and has turned 10 degrees the short way ({halfFacing / Deg:F1}); all the way, it is there",
            MathF.Abs(half.X - 1f) < 1e-5f && MathF.Abs(LineUpOffset.Wrap(halfFacing / Deg - 180f)) < 1e-3f && there == Vector3.Zero && MathF.Abs(LineUpOffset.Wrap(thereFacing / Deg + 170f)) < 1e-3f);

        t.Near("line-up: a root turned a quarter faces +X", LineUpMath.Yaw(LineUpMath.YawTurn(MathF.PI / 2f)) / Deg, 90f, 1e-3f);
        t.Near("line-up: a root that looks straight down still has a facing", LineUpMath.Yaw(Quaternion.Normalize(LineUpMath.YawTurn(40f * Deg) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f))) / Deg, 40f, 0.05f);
    }

    private static void Mirror(T t)
    {
        var random = new Random(7);
        float worstAcross = 0f, worstHeight = 0f, worstTurn = 0f;
        for (var i = 0; i < 1000; i++)
        {
            var o = RandomOffset(random).Quantized();
            var (aRoot, aTurn, aGround) = RandomBody(random);
            var (bRoot, bTurn, bGround) = RandomBody(random);
            var a = LineUpMath.AnchorOf(aRoot, aTurn, aGround);
            var b = LineUpMath.AnchorOf(bRoot, bTurn, bGround);

            var (bDrawn, bDrawnTurn) = LineUpMath.Target(a, o, b, bRoot, bTurn);

            var (aDrawn, aDrawnTurn) = LineUpMath.Target(b, o.Inverse(), a, aRoot, aTurn);

            var onA = Relative(aRoot, aTurn, bDrawn, bDrawnTurn);
            var onB = Relative(aDrawn, aDrawnTurn, bRoot, bTurn);
            worstAcross = MathF.Max(worstAcross, new Vector2(onA.Pos.X - onB.Pos.X, onA.Pos.Z - onB.Pos.Z).Length());
            worstHeight = MathF.Max(worstHeight, MathF.Abs(onA.Pos.Y - onB.Pos.Y));
            worstTurn = MathF.Max(worstTurn, MathF.Abs(LineUpOffset.Wrap(onA.Yaw - onB.Yaw)));
        }

        t.Check($"line-up: both screens show B against A alike (1000 cases; worst {worstAcross * 1000f:F3} mm across, {worstHeight * 1000f:F3} mm in height, {worstTurn:F4} degrees)",
            worstAcross < 0.5e-3f && worstHeight < 0.5e-3f && worstTurn < 0.01f);
    }

    private static void Easing(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var state = new LineUpState();
            var seen = new LineUpSeen(true, Vector3.Zero, new Vector3(1f, 0f, 0f));
            state.Toggle();
            var dt = 1f / fps;
            float time = 0f, half = float.NaN, full = float.NaN, biggest = 0f, last = 0f;
            for (var k = 0; k < fps; k++)
            {
                state.Step(seen, dt);
                time += dt;
                biggest = MathF.Max(biggest, state.Weight - last);
                last = state.Weight;
                if (float.IsNaN(half) && state.Weight >= 0.5f)
                    half = time;
                if (float.IsNaN(full) && state.Weight >= 1f)
                    full = time;
            }

            t.Check($"line-up at {fps:F0} fps: eases in to all the way in {full:F3} s (0.3 s), half way at {half:F3} s, never more than {biggest:F3} in a frame",
                MathF.Abs(full - 0.3f) <= dt + 1e-4f && MathF.Abs(half - 0.15f) <= dt + 1e-4f && biggest < 1.6f * dt / 0.3f);

            state.Toggle();
            for (var k = 0; k < (int)(0.15f * fps); k++)
                state.Step(seen, dt);
            var mid = state.Weight;
            state.Toggle();
            state.Step(seen, dt);
            var jump = MathF.Abs(state.Weight - mid);
            t.Check($"line-up at {fps:F0} fps: on again half way out goes on from {mid:F2} without a jump ({jump:F3})", mid is > 0.2f and < 0.8f && jump < 1.6f * dt / 0.3f);

            state.Toggle();
            for (var k = 0; k < fps; k++)
                state.Step(seen, dt);
            t.Check($"line-up at {fps:F0} fps: off eases all the way out and shows nothing", state.Weight == 0f && !state.Showing);
        }

        var nudged = new LineUpState();
        nudged.Toggle();
        var still = new LineUpSeen(true, Vector3.Zero, Vector3.UnitX);
        for (var k = 0; k < 30; k++)
            nudged.Step(still, 1f / 60f);
        nudged.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
        nudged.Step(still, 1f / 60f);
        var first = nudged.Shown.Forward;
        var took = 0f;
        while (nudged.Shown != nudged.View && took < 2f)
        {
            nudged.Step(still, 1f / 60f);
            took += 1f / 60f;
        }

        t.Check($"line-up: a 10 cm nudge shows {first * 100f:F1} cm after a frame and all of it after {took + 1f / 60f:F2} s", first is > 0f and < 0.05f && took < 0.6f);

        var across = new LineUpState();
        across.Toggle();
        for (var k = 0; k < 12; k++)
            across.Nudge(LineUpAxis.Turn, 1, LineUpStep.Big);
        for (var k = 0; k < 60; k++)
            across.Step(still, 1f / 60f);
        across.Nudge(LineUpAxis.Turn, 1, LineUpStep.Big);
        var worst = 0f;
        for (var k = 0; k < 60; k++)
        {
            var before = across.Shown.Turn;
            across.Step(still, 1f / 60f);
            worst = MathF.Max(worst, MathF.Abs(LineUpOffset.Wrap(across.Shown.Turn - before)));
        }

        t.Check($"line-up: a turn nudged from 180 to -165 degrees goes the short way (at most {worst:F2} degrees a frame)", across.Shown.Turn == -165f && worst < 15.01f);
    }

    /// <summary> Line up and Reset from 2 m off: as soft as Line up is when it is turned on, whatever is nudged on the way; on the partner's screen too. </summary>
    private static void Gliding(T t)
    {
        var real = new LineUpOffset(2f, 0f, 0f, 180f);
        var seen = new LineUpSeen(true, Vector3.Zero, new Vector3(0f, 0f, 2f));
        foreach (var fps in new[] { 60f, 144f })
        {
            var (dt, soft) = (1f / fps, 1.6f * 2f / LineUpState.EaseTime / fps);
            var (here, there) = (new LineUpState(), new LineUpState());
            here.Begin(real);
            there.Hear(here.Share() with { From = 7 }, true);
            for (var k = 0; k < fps; k++)
            {
                here.Step(seen, dt);
                there.Step(seen, dt);
            }

            (float Most, float Took, float Back) Goes(LineUpState state, float to, Action<int>? each = null)
            {
                var (most, took, back, last) = (0f, 0f, 0f, state.Shown.Forward);
                for (var k = 0; k < fps; k++)
                {
                    each?.Invoke(k);
                    state.Step(seen, dt);
                    var now = state.Shown.Forward;
                    (most, back) = (MathF.Max(most, MathF.Abs(now - last)), MathF.Max(back, (now - last) * MathF.Sign(last - to)));
                    took = now == state.Rows.Forward && last == now ? took : (k + 1) * dt;
                    last = now;
                }

                return (most, took, back);
            }

            here.LineUp();
            there.Hear(here.Share() with { From = 7, HeardYou = true }, true);
            var (up, upThere) = (Goes(here, 0f), Goes(there, 0f));
            here.Back(real);
            there.Hear(here.Share() with { From = 7, HeardYou = true }, true);
            var (back, backThere) = (Goes(here, 2f), Goes(there, 2f));
            t.Check(FormattableString.Invariant($"line-up at {fps:F0} fps: Line up from 2 m off goes at most {up.Most * 100f:F0} cm in a frame and takes {up.Took:F2} s, Reset {back.Most * 100f:F0} cm and {back.Took:F2} s; on the partner's screen {upThere.Most * 100f:F0} and {backThere.Most * 100f:F0} cm"),
                MathF.Max(MathF.Max(up.Most, back.Most), MathF.Max(upThere.Most, backThere.Most)) < soft && MathF.Abs(up.Took - LineUpState.EaseTime) < 2f * dt && MathF.Abs(back.Took - LineUpState.EaseTime) < 2f * dt
                && here.Shown == here.Rows && there.Shown == there.Rows);

            // Nudged ahead on the way, and pressed again before it is there: still soft, and it ends where it was last asked to.
            here.LineUp();
            var busy = Goes(here, 0.1f, k =>
            {
                if (k == (int)(0.1f * fps))
                    here.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
                if (k == (int)(0.2f * fps))
                    here.Back(real);
                if (k == (int)(0.3f * fps))
                    here.LineUp();
            });
            t.Check(FormattableString.Invariant($"line-up at {fps:F0} fps: nudged, Reset and Line up again before it is there, no frame goes further than {busy.Most * 100f:F0} cm"), busy.Most < soft && here.Shown == LineUpOffset.Zero);

            // Let go and pressed again before it was back: it begins somewhere else than it still shows.
            here.Back(real);
            Goes(here, 2f);
            here.Toggle();
            for (var k = 0; k < 0.1f * fps; k++)
                here.Step(seen, dt);
            here.Begin(LineUpOffset.Zero);
            var again = Goes(here, 0f);
            t.Check(FormattableString.Invariant($"line-up at {fps:F0} fps: let go and lined up again at once, at most {again.Most * 100f:F0} cm in a frame"), again.Most < soft && here.Shown == LineUpOffset.Zero);

            // Who moves swapped on the way: the one who went stays where they got to, and the other takes the rest of the way.
            here.Back(real);
            Goes(here, 2f);
            here.See(real);
            here.LineUp();
            (Vector3 Me, Vector3 Them) At() => here.MoveSelf ? (real.Then(here.StillShown).Then(here.Shown).Local, real.Then(here.StillShown).Local) : (here.StillShown.Local, here.StillShown.Then(here.Shown).Local);
            var (jump, was) = (0f, At());
            for (var k = 0; k < fps; k++)
            {
                if (k == (int)(0.15f * fps))
                    here.SetMover(true);
                here.Step(seen, dt);
                var now = At();
                (jump, was) = (MathF.Max(jump, MathF.Max(Vector3.Distance(now.Me, was.Me), Vector3.Distance(now.Them, was.Them))), now);
            }

            t.Check(FormattableString.Invariant($"line-up at {fps:F0} fps: who moves swapped half way there, neither goes further than {jump * 100f:F0} cm in a frame, and they end on one spot"), jump < soft && Vector3.Distance(was.Me, was.Them) < 0.002f);

            // Dragged on the partner's screen and heard here four times a second, in steps now over a nudge's size and now under: a small one near the end of a big one's way is no snap.
            here.SetMover(false);
            here.LineUp();
            there.Hear(here.Share() with { From = 7, HeardYou = true }, true);
            Goes(there, 0f);
            var dragged = Goes(there, 0f, k =>
            {
                if (k % (int)(0.25f * fps) != 0)
                    return;
                here.Place(here.Rows with { Forward = here.Rows.Forward + (k % (int)(0.5f * fps) == 0 ? 0.3f : 0.24f) });
                there.Hear(here.Share() with { From = 7, HeardYou = true }, true);
            });
            t.Check(FormattableString.Invariant($"line-up at {fps:F0} fps: dragged on the partner's screen in steps of 30 and 24 cm, no frame here goes further than {dragged.Most * 100f:F1} cm, as a nudge that size would"),
                dragged.Most > 0.01f && dragged.Most < 0.3f * (1f - MathF.Exp(-dt / LineUpState.NudgeEase)));
        }
    }

    /// <summary> The key that lined two up lets go of them, also once nudged; Adjust alone, or Reset, is no line-up. </summary>
    private static void LinedStays(T t)
    {
        var real = new LineUpOffset(0.6f, 0f, 0f, 180f);
        var (here, there) = (new LineUpState(), new LineUpState());
        void Told() => there.Hear(here.Share() with { From = 7, HeardYou = there.Touched }, true);

        here.Begin(LineUpOffset.Zero);
        var begun = here.Lined;
        here.Nudge(LineUpAxis.Right, 1, LineUpStep.Big);
        var nudged = here is { Lined: true, Exact: false };
        here.Back(real);
        var reset = here.Lined;
        here.Nudge(LineUpAxis.Right, 1, LineUpStep.Big);
        here.LineUp();
        Told();
        here.Nudge(LineUpAxis.Right, 1, LineUpStep.Big);
        Told();
        var both = here.Lined && there is { Lined: true, Exact: false };
        here.Toggle();
        Told();
        here.Begin(real);
        Told();
        t.Check("line-up: lined up it stays that when nudged, on both screens; not after Reset, nor when Adjust begins anew from where both are",
            begun && nudged && !reset && both && !here.Lined && !there.Lined && there.On);
    }

    private static void Ending(T t)
    {
        LineUpState On(Vector3? partnerAt = null)
        {
            var state = new LineUpState();
            state.Toggle();
            state.Step(new LineUpSeen(true, Vector3.Zero, partnerAt ?? new Vector3(1f, 0f, 0f)), 1f / 60f);
            return state;
        }

        var mode = On();
        var endedAny = false;
        for (var k = 0; k < 600; k++)
            endedAny |= mode.Step(new LineUpSeen(true, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        t.Check("line-up: 10 s standing still it stays on, whatever intimate mode does", !endedAny && mode.On && mode.Weight == 1f);

        var far = On(new Vector3(2.8f, 0f, 0f));
        far.Step(new LineUpSeen(true, Vector3.Zero, new Vector3(2.9f, 0f, 0f)), 1f / 60f);
        var stays = far.On;
        far.Step(new LineUpSeen(true, Vector3.Zero, new Vector3(3.02f, 0f, 0f)), 1f / 60f);
        t.Check($"line-up: stays at 2.9 m apart, ends past 3 m (\"{far.Ended}\")", stays && !far.On && far.Ended == "you are too far apart");

        var walked = On();
        walked.Step(new LineUpSeen(true, new Vector3(0.04f, 5f, 0f), new Vector3(1f, 0f, 0f)), 1f / 60f);
        var heightIsNoWalk = walked.On;
        var (frames, at) = (0, 0.04f);
        while (walked.On && frames < 60)
            (frames, _) = (frames + 1, walked.Step(new LineUpSeen(true, new Vector3(-(at += 2.4f / 60f), 0f, 0f), new Vector3(1f, 0f, 0f)), 1f / 60f));
        var stuck = 0;
        while (walked.Showing && stuck < 60)
            (stuck, _) = (stuck + 1, walked.Step(new LineUpSeen(true, new Vector3(-(at += 2.4f / 60f), 0f, 0f), new Vector3(1f, 0f, 0f)), 1f / 60f));
        t.Check($"line-up: 4 cm across or 5 m up is no step; it ends with the first step of the user (\"{walked.Ended}\" after {frames} frame), who is where they walk {stuck / 60f:F2} s later, and only a step off is not away",
            heightIsNoWalk && !walked.On && walked.Ended == "you moved" && frames == 1 && stuck / 60f < LineUpState.EaseTime + 0.05f && !walked.Moved);
        var ran = On();
        ran.Step(new LineUpSeen(true, new Vector3(-1.05f, 0f, 0f), new Vector3(1f, 0f, 0f)), 1f / 60f);
        t.Check("line-up: more than a metre off at once is away, and what goes with the line-up lets go too", !ran.On && ran.Ended == "you moved" && ran.Moved);

        var theyWalked = On();
        theyWalked.Step(new LineUpSeen(true, Vector3.Zero, new Vector3(1f, 0f, 0.25f)), 1f / 60f);
        var shifts = theyWalked.On;
        theyWalked.Step(new LineUpSeen(true, Vector3.Zero, new Vector3(1f, 0f, 0.35f)), 1f / 60f);
        t.Check($"line-up: ends once the partner is seen 30 cm off (\"{theyWalked.Ended}\")", shifts && !theyWalked.On && theyWalked.Ended == "they moved");

        var companion = On();
        companion.Step(new LineUpSeen(true, Vector3.Zero, new Vector3(0f, 0f, 0f), PartnerMoves: false), 1f / 60f);
        t.Check("line-up: a companion put on the user's spot by the line-up itself is no partner who moved", companion.On);

        var away = On();
        for (var k = 0; k < 60; k++)
            away.Step(new LineUpSeen(false, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        var redraw = away.On;
        away.Step(new LineUpSeen(true, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        for (var k = 0; k < 130; k++)
            away.Step(new LineUpSeen(false, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        t.Check($"line-up: a second not drawn (a redraw) is nothing; over 2 s ends it (\"{away.Ended}\")", redraw && !away.On && away.Ended == "one of you is not drawn");

        var left = On();
        for (var k = 0; k < 130; k++)
            left.Step(new LineUpSeen(false, Vector3.Zero, Vector3.UnitX, Gone: true), 1f / 60f);
        t.Check($"line-up: a partner gone from the scene for over 2 s ends it (\"{left.Ended}\")", !left.On && left.Ended == "they left" && left.Dirty);

        var stopped = On();
        for (var k = 0; k < 30; k++)
            stopped.Step(new LineUpSeen(true, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        var wasOn = stopped.Stop("zone change");
        var again2 = stopped.Stop("zone change");
        t.Check("line-up: stopped at once shows nothing more, says why, and a second stop says nothing", wasOn && !again2 && !stopped.On && !stopped.Showing && stopped.Ended == "zone change" && stopped.Dirty);

        far.Toggle();
        far.Step(new LineUpSeen(true, new Vector3(5f, 0f, 5f), new Vector3(6f, 0f, 5f)), 1f / 60f);
        far.Step(new LineUpSeen(true, new Vector3(5f, 0f, 5f), new Vector3(6f, 0f, 5f)), 1f / 60f);
        t.Check("line-up: on again somewhere else, it counts from there", far.On && far.Ended.Length == 0);

        var again = new LineUpState();
        var fresh = !again.Touched;
        again.Toggle();
        again.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
        again.Toggle();
        for (var k = 0; k < 30; k++)
            again.Step(new LineUpSeen(true, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        var kept = !again.On && !again.Showing && again.View.Forward == 0.1f;
        again.Toggle();
        t.Check("line-up: off and on again, the nudges are kept; pressed once, it is touched for the session",
            fresh && kept && again.On && again.View.Forward == 0.1f && again.Touched);
    }

    private static void Wire(T t)
    {
        var record = new byte[LineUpWire.Bytes];
        var said = new LineUpShared(65530, true, new LineUpOffset(0.123f, -5.5f, 2.5f, 180f), true);
        LineUpWire.Write(record, said);
        var read = LineUpWire.TryRead(record, out var back);
        t.Check($"line-up record: read back exactly ({back})", read && back == said);

        var off = new LineUpShared(1, false, new LineUpOffset(-0.001f, 0f, -0.5f, -179.99f), false);
        LineUpWire.Write(record, off);
        t.Check("line-up record: off, in the reader's frame, read back exactly", LineUpWire.TryRead(record, out var backOff) && backOff == off);

        var random = new Random(3);
        var exact = 0;
        for (var i = 0; i < 5000; i++)
        {
            var o = RandomOffset(random).Clamped().Quantized();
            LineUpWire.Write(record, new LineUpShared((ushort)i, true, o, true));
            if (LineUpWire.TryRead(record, out var r) && r.Offset == o)
                exact++;
        }

        t.Check($"line-up record: {exact} of 5000 offsets on the steps come back bit for bit", exact == 5000);
        t.Check("line-up record: 30 bytes, its own kind, the pet's number left at 0, and nothing after byte 15 while no run of the reader was heard",
            record.Length == 30 && record[4] == 17 && record[0] == 0 && record[1] == 0 && record[2] == 0 && record[3] == 0 && Array.TrueForAll(record[16..], b => b == 0));

        LineUpWire.Write(record, said);
        var wrongKind = (byte[])record.Clone();
        wrongKind[4] = 16;
        var pet = (byte[])record.Clone();
        pet[0] = 1;
        var tooFar = (byte[])record.Clone();
        tooFar[8] = 0x31;
        tooFar[9] = 0x75; // 30001 mm
        var tooHigh = (byte[])record.Clone();
        tooHigh[12] = 0x31;
        tooHigh[13] = 0x75; // 30001 mm
        var tooRound = (byte[])record.Clone();
        tooRound[14] = 0xB0;
        tooRound[15] = 0xB9; // -18000
        t.Check("line-up record: refuses another kind, a pet's number, 30.001 m ahead, 30.001 m up and -180.00 degrees",
            !LineUpWire.TryRead(wrongKind, out _) && !LineUpWire.TryRead(pet, out _) && !LineUpWire.TryRead(tooFar, out _) && !LineUpWire.TryRead(tooHigh, out _) && !LineUpWire.TryRead(tooRound, out _));

        t.Check("line-up record: from an Entwine that says nothing of the one who does not move, nothing is read of it", back.Still == null);
        for (var i = 0; i < 2000; i++)
        {
            var o = RandomOffset(random).Clamped().Quantized();
            var both = new LineUpShared((ushort)i, true, RandomOffset(random).Clamped().Quantized(), i % 2 == 0, Heard: 7, SenderMoves: i % 3 == 0, Still: o);
            LineUpWire.Write(record, both);
            exact += LineUpWire.TryRead(record, out var r) && r == both && record[27] == 0 && record[28] == 0 && record[0] == 0 ? 1 : 0;
        }

        t.Check($"line-up record: with the one who does not move moved too, all of it comes back bit for bit, and bytes 27 and 28 stay 0 ({exact - 5000} of 2000)", exact == 7000);
        var badStill = (byte[])record.Clone();
        (badStill[26], badStill[29]) = (0xB0, 0xB9); // -18000
        t.Check("line-up record: refuses a place of the other that nobody writes", !LineUpWire.TryRead(badStill, out _));
        LineUpWire.Write(record, said);

        var later = (byte[])record.Clone();
        later[5] |= 0x80;
        later[20] = 9;
        t.Check("line-up record: flags and bytes a later plugin may add are left unread", LineUpWire.TryRead(later, out var fromLater) && fromLater == said);
        t.Check("line-up record: intimate mode's reader does not take it for its own", !IntimateWire.TryRead(record, out _, out _, out _));
    }

    /// <summary> One screen's line-up and what it sends: the record as bytes, as pairing would carry it. </summary>
    private sealed class Screen(bool theirsWinsTies)
    {
        public readonly LineUpState State = new();
        public readonly bool TheirsWinsTies = theirsWinsTies;

        public byte[] Say()
        {
            var record = new byte[LineUpWire.Bytes];
            LineUpWire.Write(record, State.Share());
            State.Dirty = false;
            return record;
        }

        public bool Hear(byte[] record) => LineUpWire.TryRead(record, out var heard) && State.Hear(heard, TheirsWinsTies);
    }

    private static (Screen A, Screen B) Pair()
    {
        var a = new Screen(theirsWinsTies: true);
        var b = new Screen(theirsWinsTies: false);
        return (a, b);
    }

    /// <summary> True when both screens hold the same: on alike, the very same numbers, each in the other's frame where it is not its own. </summary>
    private static bool Same(Screen a, Screen b, out string why)
    {
        var sa = a.State;
        var sb = b.State;
        why = $"A {(sa.On ? "on" : "off")} rev {sa.Rev} {sa.Offset} mine {sa.Mine}; B {(sb.On ? "on" : "off")} rev {sb.Rev} {sb.Offset} mine {sb.Mine}";
        return sa.On == sb.On && sa.Rev == sb.Rev && sa.Offset == sb.Offset && sa.Mine != sb.Mine && Distance(sa.View, sb.View.Inverse()) < 1e-4f;
    }

    private static void TwoScreens(T t)
    {
        var (a, b) = Pair();
        a.State.Toggle();
        b.Hear(a.Say());
        t.Check("line-up, two screens: A lines up, B's screen lines up too", b.State.On && Same(a, b, out _));

        b.State.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
        b.State.Nudge(LineUpAxis.Turn, 1, LineUpStep.Big);
        a.Hear(b.Say());
        t.Check($"line-up, two screens: B, the one who moves, goes 10 cm forward and 15 degrees left on B's screen; A's screen draws B there ({a.State.View})",
            Same(a, b, out var why1) && Distance(a.State.View, new LineUpOffset(0.1f, 0f, 0f, 15f)) < 1e-4f);
        if (!Same(a, b, out _))
            Console.WriteLine("      " + why1);

        a.State.Nudge(LineUpAxis.Right, -1, LineUpStep.Small);
        b.Hear(a.Say());
        t.Check("line-up, two screens: A then nudges on top of what B set: both still hold the very same numbers", Same(a, b, out _));

        a.State.Nudge(LineUpAxis.Up, 1, LineUpStep.Small);
        b.State.Nudge(LineUpAxis.Up, -1, LineUpStep.Small);
        var fromA = a.Say();
        var fromB = b.Say();
        a.Hear(fromB);
        b.Hear(fromA);
        t.Check($"line-up, two screens: both nudge at once with the same number: both end up with the same", Same(a, b, out var why2));
        if (!Same(a, b, out _))
            Console.WriteLine("      " + why2);

        var old = b.Say();
        a.State.Nudge(LineUpAxis.Forward, -1, LineUpStep.Small);
        b.Hear(a.Say());
        var before = a.State.Share();
        a.Hear(old);
        t.Check("line-up, two screens: an older record played back changes nothing", a.State.Share() == before && Same(a, b, out _));

        b.State.Toggle();
        a.Hear(b.Say());
        t.Check("line-up, two screens: B lets go, A's screen lets go, the offset kept", !a.State.On && Same(a, b, out _) && a.State.Offset != LineUpOffset.Zero);

        b.State.LineUp();
        a.Hear(b.Say());
        t.Check("line-up, two screens: lined up exactly on one screen is so on both", a.State.View == LineUpOffset.Zero && Same(a, b, out _));

        t.Check("line-up: change number 2 comes after 65535", LineUpState.Newer(2, 65535) && !LineUpState.Newer(65535, 2));
    }

    /// <summary> Both screens press at random, and what each says reaches the other late, out of order, more than once or not at all, as through a mailbox. </summary>
    private static void TwoScreensShuffled(T t)
    {
        var random = new Random(99);
        var agreed = 0;
        const int rounds = 300;
        string? first = null;
        for (var round = 0; round < rounds; round++)
        {
            var (a, b) = Pair();
            var toA = new List<byte[]>();
            var toB = new List<byte[]>();
            for (var step = 0; step < 40; step++)
            {
                var screen = random.Next(2) == 0 ? a : b;
                switch (random.Next(6))
                {
                    case 0: screen.State.Toggle(); break;
                    case 1: screen.State.LineUp(); break;
                    case 2: screen.State.SetMover(random.Next(2) == 0); break;
                    default: screen.State.Nudge((LineUpAxis)random.Next(4), random.Next(2) == 0 ? 1 : -1, (LineUpStep)random.Next(3)); break;
                }

                (screen == a ? toB : toA).Add(screen.Say());

                foreach (var (box, to) in new[] { (toA, a), (toB, b) })
                {
                    while (box.Count > 0 && random.Next(3) != 0)
                    {
                        var k = random.Next(box.Count);
                        to.Hear(box[k]);
                        if (random.Next(4) != 0)
                            box.RemoveAt(k);
                    }

                    if (box.Count > 6)
                        box.RemoveAt(0);
                }
            }

            var lastA = a.Say();
            var lastB = b.Say();
            b.Hear(lastA);
            a.Hear(lastB);
            b.Hear(a.Say());
            a.Hear(b.Say());
            if (Same(a, b, out var why))
                agreed++;
            else
                first ??= why;
        }

        t.Check($"line-up, two screens through a shuffling mailbox: {agreed} of {rounds} end up with the same picture{(first != null ? $" (first not: {first})" : string.Empty)}", agreed == rounds);
    }

    /// <summary> One screen's line-up with run tags as pairing fills them in: what it says, and what it hears from the other run. </summary>
    private static LineUpShared From(LineUpShared said, uint run, uint reader) => said with { From = run, HeardYou = said.Heard != 0 && said.Heard == reader };

    private static void Restarts(T t)
    {
        var record = new byte[LineUpWire.Bytes];
        var tagged = new LineUpShared(7, true, new LineUpOffset(0.1f, 0f, 0f, 0f), true, Heard: 0xA1B2C3D4, From: 9, HeardYou: true);
        LineUpWire.Write(record, tagged);
        t.Check("line-up record: the run of the reader heard goes in bytes 16-19 and comes back; who sent it and whether they heard you are not in it",
            LineUpWire.TryRead(record, out var tagBack) && tagBack == tagged with { From = 0, HeardYou = false }
            && record[16] == 0xD4 && record[17] == 0xC3 && record[18] == 0xB2 && record[19] == 0xA1 && Array.TrueForAll(record[20..], b => b == 0));

        var aria = new LineUpState();
        aria.Hear(From(new LineUpShared(1, false, LineUpOffset.Zero, true), 7, 3), false);
        aria.Toggle();
        for (var i = 0; i < 30; i++)
            aria.Nudge(LineUpAxis.Forward, 1, LineUpStep.Small);
        aria.Toggle();
        aria.Dirty = false;
        var ariaRev = aria.Rev;

        var mira = new LineUpState();
        mira.Toggle();
        var press = From(mira.Share(), 8, 3);
        var took = aria.Hear(press, false);
        t.Check($"line-up: the partner's plugin started anew and pressed: their word is taken whatever its number ({ariaRev} here, theirs {press.Rev}), the number goes past both ({aria.Rev}), and they are told",
            took && aria.On && aria.View == LineUpOffset.Zero && aria.Rev == ariaRev + 1 && aria.Dirty && aria.Heard == 8);

        var old = From(new LineUpShared(ariaRev, false, new LineUpOffset(0.3f, 0f, 0f, 0f), true, Heard: 7), 3, 8);
        var kept = !mira.Hear(old, true);
        t.Check($"line-up: this plugin started anew, pressed, and hears an older word of the partner's: its own press stays ({(mira.On ? "on" : "off")}), the number goes past both ({mira.Rev}), and they are told",
            kept && mira.On && mira.View == LineUpOffset.Zero && mira.Rev == ariaRev + 1 && mira.Dirty && mira.Heard == 3);

        mira.Dirty = false;
        var echo = From(aria.Share(), 3, 8);
        var together = !mira.Hear(echo, true) && mira.On && mira.Rev == aria.Rev && !mira.Dirty && echo.HeardYou;
        var stale = From(new LineUpShared(5, false, LineUpOffset.Zero, true, Heard: 8), 3, 8);
        t.Check($"line-up: once each heard the other's run, numbers compare as always: the same word changes nothing, an older one neither ({mira.Rev})",
            together && !mira.Hear(stale, true) && mira.On);

        var blank = new LineUpState();
        var far = blank.Hear(From(new LineUpShared(40000, true, new LineUpOffset(0f, 0.2f, 0f, 0f), true), 3, 8), false);
        var offline = new LineUpState();
        var offlineFar = offline.Hear(new LineUpShared(40000, true, new LineUpOffset(0f, 0.2f, 0f, 0f), true), false);
        t.Check($"line-up: a screen that pressed nothing takes the first word of the partner's run whatever its number (40000: {far}, rev {blank.Rev}); offline the number still compares as it always did ({offlineFar})",
            far && blank.On && blank.Rev == 40000 && !blank.Dirty && !offlineFar);

        var same = new LineUpState();
        same.Hear(From(new LineUpShared(10, true, LineUpOffset.Zero, true), 4, 2), false);
        same.LineUp();
        same.Nudge(LineUpAxis.Up, 1, LineUpStep.Small);
        t.Check($"line-up: the same run of the partner, its word older than this screen's: nothing changes ({same.Rev})",
            !same.Hear(From(new LineUpShared(10, false, LineUpOffset.Zero, true), 4, 2), true) && same.On && same.Rows.Up == 0.01f);
    }

    /// <summary> Both screens press at random and either plugin starts anew now and then, its line-up made anew and its run new. </summary>
    private static void RestartsShuffled(T t)
    {
        var random = new Random(12345);
        const int rounds = 300;
        var agreed = 0;
        string? first = null;
        for (var round = 0; round < rounds; round++)
        {
            var two = new RunPair();
            var toward = new[] { new List<LineUpShared>(), new List<LineUpShared>() };
            for (var step = 0; step < 40; step++)
            {
                var who = random.Next(2);
                if (random.Next(8) == 0)
                {
                    two.Restart(who);
                    toward[who].RemoveAll(_ => random.Next(2) == 0);
                    continue;
                }

                two.Press(who, random);
                toward[1 - who].Add(two.Say(who));
                for (var to = 0; to < 2; to++)
                {
                    var box = toward[to];
                    while (box.Count > 0 && random.Next(3) != 0)
                    {
                        var k = random.Next(box.Count);
                        two.Hear(to, box[k]);
                        if (random.Next(4) != 0)
                            box.RemoveAt(k);
                    }

                    if (box.Count > 6)
                        box.RemoveAt(0);
                }
            }

            two.LastWords();
            if (two.Same(out var why))
                agreed++;
            else
                first ??= $"round {round}: {why}";
        }

        t.Check($"line-up, two screens, plugins starting anew at random, a mailbox that shuffles: {agreed} of {rounds} end up with the same picture{(first != null ? $" (first not: {first})" : string.Empty)}", agreed == rounds);

        var held = 0;
        var tried = 0;
        var blind = 0;
        var together = 0;
        string? notHeld = null;
        for (var round = 0; round < rounds; round++)
        {
            var two = new RunPair();
            var box = new (LineUpShared Said, int Number)?[2];
            var taken = new int[2];
            var number = 0;
            void Write(int who) => box[1 - who] = (two.Say(who), ++number);
            void Read(int to)
            {
                if (box[to] is not { } got || got.Number <= taken[to])
                    return;

                taken[to] = got.Number;
                if (two.Hear(to, got.Said))
                    Write(to);
            }

            for (var step = 0; step < 40; step++)
            {
                var who = random.Next(2);
                if (random.Next(8) == 0)
                {
                    two.Restart(who);
                    taken[who] = 0;
                }
                else
                {
                    two.Press(who, random);
                    Write(who);
                }

                for (var to = 0; to < 2; to++)
                {
                    if (random.Next(2) == 0)
                        Read(to);
                }
            }

            var fresh = random.Next(2);
            var bothBlind = two.Screens[1 - fresh] is { Heard: 0, Touched: true };
            two.Restart(fresh);
            taken[fresh] = 0;
            two.Screens[fresh].Toggle();
            var wanted = two.Screens[fresh].On;
            Write(fresh);
            for (var step = 0; step < 12; step++)
                Read(random.Next(2));
            for (var step = 0; step < 4; step++)
            {
                Write(0);
                Write(1);
                Read(0);
                Read(1);
            }

            if (two.Same(out var why))
                together++;
            if (bothBlind)
            {
                blind++;
                continue;
            }

            tried++;
            if (two.Same(out _) && two.Screens[0].On == wanted)
                held++;
            else
                notHeld ??= $"round {round}: wanted {(wanted ? "on" : "off")}; {why}";
        }

        t.Check($"line-up, two screens through a mailbox as it is: a plugin starts anew and presses; {together} of {rounds} end up alike, the press holds in {held} of {tried} ({blind} where both pressed blind){(notHeld != null ? $" (first not: {notHeld})" : string.Empty)}",
            together == rounds && held == tried && tried > rounds * 3 / 4);
    }

    /// <summary> Two screens' line-ups with the run of each plugin, as pairing fills them in. </summary>
    private sealed class RunPair
    {
        public readonly LineUpState[] Screens = [new(), new()];
        private readonly uint[] runs = [1, 2];
        private readonly uint[] heardRun = [0, 0];
        private uint nextRun = 3;

        /// <summary> This plugin starts anew: a new run, and a line-up that knows nothing. </summary>
        public void Restart(int who)
        {
            Screens[who] = new LineUpState();
            runs[who] = nextRun++;
            heardRun[who] = 0;
        }

        public void Press(int who, Random random)
        {
            var screen = Screens[who];
            switch (random.Next(6))
            {
                case 0: screen.Toggle(); break;
                case 1: screen.LineUp(); break;
                default: screen.Nudge((LineUpAxis)random.Next(4), random.Next(2) == 0 ? 1 : -1, (LineUpStep)random.Next(3)); break;
            }
        }

        public LineUpShared Say(int who)
        {
            Screens[who].Dirty = false;
            return Screens[who].Share() with { From = runs[who] };
        }

        /// <summary> One word heard; true when what the screen says changed (the run it heard aside), as pairing then writes its box at once. </summary>
        public bool Hear(int who, LineUpShared said)
        {
            if (said.From < heardRun[who])
                return false;

            heardRun[who] = said.From;
            var before = Screens[who].Share() with { Heard = 0 };
            Screens[who].Hear(said with { HeardYou = said.Heard != 0 && said.Heard == runs[who] }, who == 0);
            return Screens[who].Dirty || Screens[who].Share() with { Heard = 0 } != before;
        }

        /// <summary> Each says its last word, as a box written every second does, until both heard the other's. </summary>
        public void LastWords()
        {
            for (var k = 0; k < 3; k++)
            {
                var (fromA, fromB) = (Say(0), Say(1));
                Hear(1, fromA);
                Hear(0, fromB);
            }
        }

        public bool Same(out string why)
        {
            var (a, b) = (Screens[0], Screens[1]);
            why = $"A {(a.On ? "on" : "off")} rev {a.Rev} mine {a.Mine}; B {(b.On ? "on" : "off")} rev {b.Rev} mine {b.Mine}";
            return a.On == b.On && a.Rev == b.Rev && a.Offset == b.Offset && a.Mine != b.Mine && Distance(a.View, b.View.Inverse()) < 1e-4f;
        }
    }

    private static void Writer(T t)
    {
        foreach (var scale in new[] { 1f, 1.15f })
        {
            using var body = FakeCharacter.WithSockets(new Vector3(3f, 0.05f, -2f), 37f, scale);
            var editor = new PoseEditor(0, 1);
            var drawnAt = new Vector3(0.4f, 0.07f, 0.9f);
            var drawnTurn = LineUpMath.YawTurn(200f * Deg);

            var expected = new List<(string Name, int Partial, Vector3 World)>();
            for (var p = 0; p < body.Partials.Length; p++)
            {
                foreach (var bone in body.Partials[p].Bones)
                    expected.Add((bone.Name, p, drawnAt + Vector3.Transform(bone.Pos * scale, drawnTurn)));
            }

            body.ResetPose();
            editor.Begin(body.Skel);
            var took = editor.DrawAt(drawnAt, drawnTurn);
            var read = editor.ToWorld(body.Now("iv_omanko").Pos);
            editor.BakeDrawnAt();
            var after = editor.RootPosition;
            editor.End();

            var worst = 0f;
            foreach (var (name, partial, world) in expected)
                worst = MathF.Max(worst, Vector3.Distance(body.WorldNow(name, partial), world));

            Vector3 root = body.Skel->Transform.Position;
            t.Check($"line-up writer at scale {scale:F2}: every bone of the body, face and hair is drawn at the new root (worst {worst * 1000f:F4} mm), "
                    + "the game's own root untouched", took && worst < 1e-4f && root == new Vector3(3f, 0.05f, -2f) && after == root);
            t.Check($"line-up writer at scale {scale:F2}: while drawn there, the editor reads the body where it will show",
                Vector3.Distance(read, expected.Find(e => e.Name == "iv_omanko").World) < 1e-4f);

            body.ResetPose();
            editor.Begin(body.Skel);
            editor.End();
            t.Check($"line-up writer at scale {scale:F2}: the next frame without it, the pose is the game's own", body.PoseIsUntouched(out _));
        }

        using var other = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        var refuse = new PoseEditor(0, 1);
        other.ResetPose();
        refuse.Begin(other.Skel);
        var nan = refuse.DrawAt(new Vector3(float.NaN, 0f, 0f), Quaternion.Identity);
        var tooFar = refuse.DrawAt(new Vector3(6.5f, 0f, 0f), Quaternion.Identity);
        var badTurn = refuse.DrawAt(Vector3.UnitX, new Quaternion(0f, 0f, 0f, 0.1f));
        refuse.BakeDrawnAt();
        refuse.End();
        t.Check("line-up writer: refuses a place that is no number, 6.5 m away, or a turn that is none, and writes nothing", !nan && !tooFar && !badTurn && other.PoseIsUntouched(out _));
    }

    /// <summary> What drawing a body somewhere else costs a frame: every bone written once more, through the same ledger. </summary>
    private static void Cost(T t)
    {
        var main = new FakePartial().Add("n_root", -1, 0, 0, 0);
        for (var i = 1; i < 900; i++)
            main.Add($"b{i}", (i - 1) / 3, 0.001f * i, 0.9f, 0f);
        var face = new FakePartial { ConnectedParent = 5, ConnectedBone = 0 }.Add("f0", -1, 0, 1.4f, 0);
        for (var i = 1; i < 150; i++)
            face.Add($"f{i}", i - 1, 0, 1.4f, 0.001f * i);
        var hair = new FakePartial { ConnectedParent = 5, ConnectedBone = 0 }.Add("h0", -1, 0, 1.5f, 0);
        for (var i = 1; i < 60; i++)
            hair.Add($"h{i}", i - 1, 0, 1.5f, -0.001f * i);
        using var body = new FakeCharacter(Vector3.Zero, 0f, 1f, main, face, hair);
        var editor = new PoseEditor(0, 1);
        var turn = LineUpMath.YawTurn(1f);
        const int frames = 2000;
        double Measure(bool moved)
        {
            var watch = new System.Diagnostics.Stopwatch();
            for (var frame = 0; frame < frames + 200; frame++)
            {
                body.ResetPose();
                if (frame >= 200)
                    watch.Start();
                editor.Begin(body.Skel);
                if (moved)
                {
                    editor.DrawAt(new Vector3(0.5f, 0f, 0.5f), turn);
                    editor.BakeDrawnAt();
                }

                editor.End();
                watch.Stop();
            }

            return watch.Elapsed.TotalMilliseconds * 1000.0 / frames;
        }

        var plain = Measure(false);
        var micros = Measure(true);
        t.Check($"line-up writer: a body of 1110 bones drawn somewhere else costs {micros - plain:F1} microseconds a frame more ({plain:F1} without, {micros:F1} with)", micros - plain < 300.0);
    }

    private static void KeptPose(T t)
    {
        using var body = FakeCharacter.WithSockets(new Vector3(1f, 0f, 1f), 0f);
        var editor = new PoseEditor(0, 1);
        var drawnAt = new Vector3(0f, 0f, 0.3f);
        var drawnTurn = LineUpMath.YawTurn(MathF.PI);
        body.ResetPose();
        var worst = 0f;
        var target = drawnAt + Vector3.Transform(body.Rest("j_kao").Pos, drawnTurn);
        for (var frame = 0; frame < 120; frame++)
        {
            editor.Begin(body.Skel);
            editor.DrawAt(drawnAt, drawnTurn);
            editor.BakeDrawnAt();
            editor.End();
            worst = MathF.Max(worst, Vector3.Distance(body.WorldNow("j_kao"), target));
        }

        editor.Begin(body.Skel);
        editor.End();
        t.Check($"line-up writer, pose kept between frames: 120 frames drawn somewhere else, no drift (worst {worst * 1000f:F4} mm), and nothing left after", worst < 1e-4f && body.PoseIsUntouched(out _));
    }

    private static void Engine(T t)
    {
        foreach (var fps in new[] { 30f, 60f })
        {
            using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var socketBody = FakeCharacter.WithSockets(new Vector3(1.4f, 0.05f, 1.1f), 37f);
            var world = new World { Reactions = true };
            var own = world.Add(plugBody, "Aria");
            var partner = world.Add(socketBody, "Brio");
            var state = new LineUpState();
            var driver = new LineUpDriver();
            var on = false;
            var dt = 1f / fps;
            CompanionLineUp? asked = null;
            world.BeforeStep = () =>
            {
                if (!on)
                    return;

                driver.Place(state, world.Editors[0], Vector3.Zero, world.Editors[1], new Vector3(1.4f, 0f, 1.1f), false, false, dt, out asked);
            };
            world.AfterStep = driver.Bake;
            Vector3 realRoot = socketBody.Skel->Transform.Position;

            world.Run((int)fps, dt);
            var apart = LinkEngine.IntimateLinkOf(own).In;

            on = true;
            for (var k = 0; k < 4; k++)
                state.Nudge(LineUpAxis.Forward, 1, LineUpStep.Small);
            state.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
            for (var k = 0; k < 12; k++)
                state.Nudge(LineUpAxis.Turn, 1, LineUpStep.Big);
            state.Toggle();
            world.Run((int)(2f * fps), dt);
            var link = LinkEngine.IntimateLinkOf(own);
            Vector3 rootNow = socketBody.Skel->Transform.Position;
            var socketAt = socketBody.WorldNow("iv_omanko");
            var plugBase = plugBody.WorldNow("iv_ochinko_a");
            t.Check($"line-up, engine at {fps:F0} fps: 1.8 m apart nothing links; lined up face to face 14 cm ahead the plug is in ({link.Depth * 100f:F1} cm), "
                    + "solved against the body where it is drawn",
                !apart && link is { In: true, Gives: true } && ReferenceEquals(link.Partner, partner) && asked == null && driver.DrewThisFrame);
            t.Check($"line-up, engine at {fps:F0} fps: the socket is drawn {Vector3.Distance(socketAt, plugBase) * 100f:F1} cm from the plug's base, in front of it; the game's own root never moved",
                Vector3.Distance(socketAt, plugBase) < 0.2f && socketAt.Z > plugBase.Z - 0.02f && rootNow == realRoot);
            t.Near($"line-up, engine at {fps:F0} fps: drawn with its own 5 cm heels on the user's ground", socketBody.WorldNow("n_root").Y, 0.05f, 1e-3f);

            state.Toggle();
            world.Run((int)(3f * fps), dt);
            t.Check($"line-up, engine at {fps:F0} fps: let go, it eases out and nothing links any more", !LinkEngine.IntimateLinkOf(own).In && !state.Showing && !driver.DrewThisFrame);
        }
    }

    private static void Driver(T t)
    {
        using var a = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var b = FakeCharacter.WithSockets(new Vector3(1f, 0f, 1f), 90f);
        var ea = new PoseEditor(0, 1);
        var eb = new PoseEditor(1, 2);
        var state = new LineUpState();
        var driver = new LineUpDriver();
        var key = new object();
        state.Toggle();

        a.ResetPose();
        b.ResetPose();
        ea.Begin(a.Skel);
        eb.Begin(b.Skel);
        driver.Place(state, ea, Vector3.Zero, ea, Vector3.Zero, false, false, 0.1f, out _);
        var self = driver.DrewThisFrame || ea.DrawnElsewhere;
        driver.Bake();
        ea.End();
        eb.End();
        t.Check("line-up driver: the user's own body is never drawn anywhere else, even when handed in as the partner", !self && a.PoseIsUntouched(out _));

        a.ResetPose();
        b.ResetPose();
        ea.Begin(a.Skel);
        eb.Begin(b.Skel);
        for (var k = 0; k < 30; k++)
            driver.Place(state, ea, Vector3.Zero, eb, new Vector3(1f, 0f, 1f), true, false, 1f / 60f, out _);
        driver.Place(state, ea, Vector3.Zero, eb, new Vector3(1f, 0f, 1f), true, false, 1f / 60f, out var ask);
        driver.Bake();
        ea.End();
        eb.End();
        t.Check($"line-up driver: a companion is asked to stand on the user's spot ({ask?.Spot}), and none of its bones is written",
            ask is { Weight: 1f } spot && spot.Spot.Length() < 1e-5f && b.PoseIsUntouched(out _) && !driver.DrewThisFrame);

        driver.Place(state, ea, Vector3.Zero, null, Vector3.Zero, false, false, 1f / 60f, out _);
        t.Check("line-up driver: with the partner not drawn nothing is drawn, and it stays on for now", !driver.DrewThisFrame && state.On);

        var far = new LineUpState();
        far.Toggle();
        using var distant = FakeCharacter.WithSockets(new Vector3(9f, 0f, 0f), 0f);
        var ed = new PoseEditor(2, 3);
        var endedAt = -1;
        var worstAway = 0f;
        for (var frame = 0; frame < 60; frame++)
        {
            a.ResetPose();
            distant.ResetPose();
            ea.Begin(a.Skel);
            ed.Begin(distant.Skel);
            if (driver.Place(far, ea, Vector3.Zero, ed, new Vector3(2f, 0f, 0f), false, false, 1f / 60f, out _) && endedAt < 0)
                endedAt = frame;
            worstAway = MathF.Max(worstAway, driver.DrawnAway);
            driver.Bake();
            ea.End();
            ed.End();
        }

        distant.ResetPose();
        ed.Begin(distant.Skel);
        ed.End();
        t.Check($"line-up driver: a body that would be drawn further than 6 m from where the game has it is refused (frame {endedAt}, never past {worstAway:F2} m), the line-up ends and eases out",
            endedAt > 0 && !far.On && !far.Showing && far.Ended == "too far to draw" && worstAway <= PoseEditor.MaxDrawnAway && distant.PoseIsUntouched(out _));

        var broken = new LineUpDriver();
        broken.Fail("made up", state);
        t.Check("line-up driver: once it failed it stays off, and the line-up with it", !broken.Works && !state.On && !state.Showing);
    }

    private static void Menu(T t)
    {
        t.Check("line-up words: 3 cm ahead, 12.5 cm left, 0 cm, level, 15 and 14.5 degrees right, turned round, straight",
            LineUpView.Words(LineUpAxis.Forward, 0.03f) == "3 cm ahead" && LineUpView.Words(LineUpAxis.Right, -0.125f) == "12.5 cm left" && LineUpView.Words(LineUpAxis.Right, 0.0004f) == "0 cm"
            && LineUpView.Words(LineUpAxis.Up, 0f) == "level" && LineUpView.Words(LineUpAxis.Turn, -15f) == "15° right" && LineUpView.Words(LineUpAxis.Turn, -14.5f) == "14.5° right"
            && LineUpView.Words(LineUpAxis.Turn, 180f) == "turned round" && LineUpView.Words(LineUpAxis.Turn, 0f) == "straight");

        var view = new LineUpView { Partner = "Mira", May = true, Alone = true };
        var off = view.ButtonTip();
        var alone = view.Reach();
        (view.Both, view.Alone) = (false, false);
        var maybe = view.ButtonTip();
        var maybeReach = view.Reach();
        view.Both = true;
        var both = view.ButtonTip();
        view.On = true;
        var onBoth = view.ButtonTip();
        view.Both = false;
        var onMaybe = view.ButtonTip();
        var onMaybeReach = view.Reach();
        view.May = false;
        view.WhyNot = "Not during the climax.";
        t.Check($"line-up words: the button's tooltip off, with a pair whose screen said nothing yet, with Entwine on both, on, on with a pair not heard yet, and dim: \"{off}\" / \"{maybe}\" / \"{both}\" / \"{onBoth}\" / \"{onMaybe}\" / \"{view.ButtonTip()}\"",
            off.EndsWith("\nOnly on your screen.", StringComparison.Ordinal) && alone == "Only your screen"
            && maybe == "Moves and turns Mira, you or both, from where you both are now. Nobody really moves.\nTheir screen too, with Entwine 1.0 or newer." && maybeReach.Length == 0
            && both.EndsWith("\nTheir screen shows the same.", StringComparison.Ordinal)
            && onBoth == "On, on both screens. Click to let go." && onMaybe == "On. Click to let go.\nTheir screen too, with Entwine 1.0 or newer." && onMaybeReach.Length == 0
            && view.ButtonTip() == "Not during the climax." && view.LineUpTip() == "Not during the climax." && view.ResetTip() == "Not during the climax.");

        (view.May, view.WhyNot, view.Offset, view.Real) = (true, string.Empty, new LineUpOffset(0.22f, 0f, 0f, 180f), new LineUpOffset(0.22f, 0f, 0f, 180f));
        var (lineUp, reset) = (view.LineUpTip(), view.ResetTip());
        (view.Offset, view.Who) = (LineUpOffset.Zero, LineUpWho.Me);
        t.Check($"line-up words: Line up and Reset say what they do and when there is nothing to do: \"{lineUp}\" / \"{reset}\" / \"{view.LineUpTip()}\" / \"{view.ResetTip()}\"",
            lineUp == "Puts Mira exactly on your spot, facing your way." && reset == "You are both where you really are."
            && view.LineUpTip() == "You are exactly on Mira's spot, facing the same way. Click to go back to where you both really are." && view.ResetTip() == "Back to where you both really are.");
    }

    private static LineUpOffset RandomOffset(Random random) => new(
        (float)(random.NextDouble() * 3.0 - 1.5), (float)(random.NextDouble() * 3.0 - 1.5), (float)(random.NextDouble() - 0.5), (float)(random.NextDouble() * 360.0 - 180.0));

    private static (Vector3 Root, Quaternion Turn, float Ground) RandomBody(Random random)
    {
        var ground = (float)(random.NextDouble() * 4.0 - 2.0);
        var heel = (float)(random.NextDouble() * 0.15);
        var root = new Vector3((float)(random.NextDouble() * 6.0 - 3.0), ground + heel, (float)(random.NextDouble() * 6.0 - 3.0));
        return (root, LineUpMath.YawTurn((float)(random.NextDouble() * MathF.Tau)), ground);
    }

    /// <summary> Where one root is against another: in the first's frame, and how far it is turned against it, in degrees. </summary>
    private static (Vector3 Pos, float Yaw) Relative(Vector3 fromRoot, Quaternion fromTurn, Vector3 toRoot, Quaternion toTurn)
    {
        var back = LineUpMath.YawTurn(-LineUpMath.Yaw(fromTurn));
        return (Vector3.Transform(toRoot - fromRoot, back), LineUpOffset.Wrap((LineUpMath.Yaw(toTurn) - LineUpMath.Yaw(fromTurn)) / Deg));
    }

    private static float Distance(in LineUpOffset a, in LineUpOffset b)
        => MathF.Max(MathF.Max(MathF.Abs(a.Forward - b.Forward), MathF.Abs(a.Right - b.Right)), MathF.Max(MathF.Abs(a.Up - b.Up), MathF.Abs(LineUpOffset.Wrap(a.Turn - b.Turn)) / 10f));

    private static void Near(T t, string name, in LineUpOffset actual, in LineUpOffset expected)
    {
        var d = Distance(actual, expected);
        t.Check($"{name} (got {actual})", d < 1e-5f);
    }
}
