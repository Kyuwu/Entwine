using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary>
/// The line-up of intimate mode: the partner drawn on the user's spot, facing the user's way, or at a nudged offset.
/// The maths in the user's frame and its mirror for the partner's screen, the nudges and their limits, the 0.3 s ease
/// in and out, the rules for when it ends by itself, the record that keeps two screens on the same picture whatever
/// order things arrive in, the bone writer drawing a body somewhere else (and leaving no trace), and the real engine
/// linking a plug into a body that is only drawn lined up. Run alone with the word "lineup".
/// </summary>
internal static unsafe partial class LineUpTests
{
    private const float Deg = MathF.PI / 180f;

    public static void Run(T t)
    {
        Offsets(t);
        Targets(t);
        Mirror(t);
        Easing(t);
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
        Menu(t);
        PairLiveTests.RunLineUp(t);
    }

    // ---- the offset ----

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

        // Steps: a click, a Shift-click, every way.
        var zero = LineUpOffset.Zero;
        t.Check("line-up: a click moves 1 cm forward, back, right, left, up and down",
            zero.Nudged(LineUpAxis.Forward, 1, false).Forward == 0.01f && zero.Nudged(LineUpAxis.Forward, -1, false).Forward == -0.01f
            && zero.Nudged(LineUpAxis.Right, 1, false).Right == 0.01f && zero.Nudged(LineUpAxis.Right, -1, false).Right == -0.01f
            && zero.Nudged(LineUpAxis.Up, 1, false).Up == 0.01f && zero.Nudged(LineUpAxis.Up, -1, false).Up == -0.01f);
        t.Check("line-up: Shift moves 10 cm (5 cm up or down) and turns 15 degrees; a click turns 1 degree",
            zero.Nudged(LineUpAxis.Forward, 1, true).Forward == 0.1f && zero.Nudged(LineUpAxis.Up, 1, true).Up == 0.05f
            && zero.Nudged(LineUpAxis.Turn, 1, true).Turn == 15f && zero.Nudged(LineUpAxis.Turn, -1, false).Turn == -1f);

        // A hundred clicks one way and a hundred back land exactly on zero again: the steps do not drift.
        var walked = zero;
        for (var i = 0; i < 100; i++)
            walked = walked.Nudged(LineUpAxis.Forward, 1, false).Nudged(LineUpAxis.Turn, 1, false);
        for (var i = 0; i < 100; i++)
            walked = walked.Nudged(LineUpAxis.Forward, -1, false).Nudged(LineUpAxis.Turn, -1, false);
        t.Check($"line-up: 100 clicks forward and left and 100 back land on zero exactly ({walked})", walked == LineUpOffset.Zero);

        // Limits: 1.5 m ahead, behind or to a side, 0.5 m up or down; the turn goes on round.
        var far = zero;
        for (var i = 0; i < 40; i++)
            far = far.Nudged(LineUpAxis.Forward, 1, true).Nudged(LineUpAxis.Right, -1, true).Nudged(LineUpAxis.Up, 1, true);
        t.Check($"line-up: nudges stop at 1.5 m ahead, 1.5 m to the left and 0.5 m up ({far.Forward:F3}, {far.Right:F3}, {far.Up:F3})",
            far.Forward == 1.5f && far.Right == -1.5f && far.Up == 0.5f);
        var round = new LineUpOffset(0f, 0f, 0f, 175f).Nudged(LineUpAxis.Turn, 1, true);
        t.Check($"line-up: 175 degrees and 15 more is 170 degrees the other way ({round.Turn})", round.Turn == -170f);
        t.Check("line-up: -180 degrees is 180", new LineUpOffset(0f, 0f, 0f, -180f).Clamped().Turn == 180f);
        t.Check("line-up: what is no number is nothing", new LineUpOffset(float.NaN, float.PositiveInfinity, float.NaN, float.NaN).Clamped() == LineUpOffset.Zero);

        // On the record's steps, and staying there.
        var q = new LineUpOffset(0.123456f, -0.98765f, 0.0004f, 33.333f).Quantized();
        t.Check($"line-up: on the record's steps: millimetres and hundredths of a degree ({q})",
            q.Forward == 123f / 1000f && q.Right == -988f / 1000f && q.Up == 0f && q.Turn == 3333f / 100f && q.Quantized() == q);
    }

    // ---- where the partner is drawn ----

    private static void Targets(T t)
    {
        // The user on the ground at (2, 0, 5), facing a quarter turn (toward +X), with 10 cm heels. The partner far
        // off, on higher ground, facing another way, with 4 cm heels.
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

        // A tilt the partner's root has besides its facing (a plugin that tilts the body) stays.
        var tilted = Quaternion.Normalize(partnerTurn * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 8f * Deg));
        var (_, keptTilt) = LineUpMath.Target(user, LineUpOffset.Zero, LineUpMath.AnchorOf(partnerRoot, tilted, 1f), partnerRoot, tilted);
        var tiltAfter = Quaternion.Conjugate(LineUpMath.YawTurn(LineUpMath.Yaw(keptTilt))) * keptTilt;
        t.Near("line-up: an 8 degree tilt of the partner's root stays 8 degrees", 2f * MathF.Acos(Math.Clamp(MathF.Abs(tiltAfter.W), 0f, 1f)) / Deg, 8f, 0.01f);

        // A companion stands on the ground: the user's spot moved by the offset, facing the user's way turned by it.
        var (spot, facing) = LineUpMath.CompanionSpot(user, new LineUpOffset(0.5f, 0f, 0f, 180f));
        t.NearV("line-up: a companion 0.5 m ahead stands 0.5 m along the user's facing, on the user's ground", spot, new Vector3(2.5f, 0f, 5f), 1e-5f);
        t.Near("line-up: and faces back toward the user", MathF.Abs(LineUpMath.WrapRadians(facing - 270f * Deg)), 0f, 1e-4f);

        // On its way there, a companion goes part of the way across and turns the short way round.
        var (half, halfFacing) = LineUpMath.CompanionStep(new Vector3(2f, 0f, 0f), 170f * Deg, Vector3.Zero, -170f * Deg, 0.5f);
        var (there, thereFacing) = LineUpMath.CompanionStep(new Vector3(2f, 0f, 0f), 170f * Deg, Vector3.Zero, -170f * Deg, 1f);
        t.Check($"line-up: a companion half way there stands half way ({half.X:F2} m) and has turned 10 degrees the short way ({halfFacing / Deg:F1}); all the way, it is there",
            MathF.Abs(half.X - 1f) < 1e-5f && MathF.Abs(LineUpOffset.Wrap(halfFacing / Deg - 180f)) < 1e-3f && there == Vector3.Zero && MathF.Abs(LineUpOffset.Wrap(thereFacing / Deg + 170f)) < 1e-3f);

        // The facing is read as the game counts it: 0 is +Z, a quarter turn is +X.
        t.Near("line-up: a root turned a quarter faces +X", LineUpMath.Yaw(LineUpMath.YawTurn(MathF.PI / 2f)) / Deg, 90f, 1e-3f);
        t.Near("line-up: a root that looks straight down still has a facing", LineUpMath.Yaw(Quaternion.Normalize(LineUpMath.YawTurn(40f * Deg) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f))) / Deg, 40f, 0.05f);
    }

    // ---- both screens show the same picture ----

    private static void Mirror(T t)
    {
        // Two players in random places on uneven ground with their own heels; a random offset. On A's screen B is drawn
        // onto A by the offset; on B's screen A is drawn onto B by its mirror. Where B is against A must come out the
        // same on both screens: across, in height and in facing.
        var random = new Random(7);
        float worstAcross = 0f, worstHeight = 0f, worstTurn = 0f;
        for (var i = 0; i < 1000; i++)
        {
            var o = RandomOffset(random).Quantized();
            var (aRoot, aTurn, aGround) = RandomBody(random);
            var (bRoot, bTurn, bGround) = RandomBody(random);
            var a = LineUpMath.AnchorOf(aRoot, aTurn, aGround);
            var b = LineUpMath.AnchorOf(bRoot, bTurn, bGround);

            // A's screen: A as the game has A, B drawn.
            var (bDrawn, bDrawnTurn) = LineUpMath.Target(a, o, b, bRoot, bTurn);

            // B's screen: B as the game has B, A drawn.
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

    // ---- easing ----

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

            // Off again half way out: back from where it is, without a jump.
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

        // A nudge is followed in about a sixth of a second, not in one jump.
        var nudged = new LineUpState();
        nudged.Toggle();
        var still = new LineUpSeen(true, Vector3.Zero, Vector3.UnitX);
        for (var k = 0; k < 30; k++)
            nudged.Step(still, 1f / 60f);
        nudged.Nudge(LineUpAxis.Forward, 1, true);
        nudged.Step(still, 1f / 60f);
        var first = nudged.Shown.Forward;
        var took = 0f;
        while (nudged.Shown != nudged.View && took < 2f)
        {
            nudged.Step(still, 1f / 60f);
            took += 1f / 60f;
        }

        t.Check($"line-up: a 10 cm nudge shows {first * 100f:F1} cm after a frame and all of it after {took + 1f / 60f:F2} s", first is > 0f and < 0.05f && took < 0.6f);

        // A turn nudged across 180 goes the short way round.
        var across = new LineUpState();
        across.Toggle();
        for (var k = 0; k < 12; k++)
            across.Nudge(LineUpAxis.Turn, 1, true);
        for (var k = 0; k < 60; k++)
            across.Step(still, 1f / 60f);
        across.Nudge(LineUpAxis.Turn, 1, true);
        var worst = 0f;
        for (var k = 0; k < 60; k++)
        {
            var before = across.Shown.Turn;
            across.Step(still, 1f / 60f);
            worst = MathF.Max(worst, MathF.Abs(LineUpOffset.Wrap(across.Shown.Turn - before)));
        }

        t.Check($"line-up: a turn nudged from 180 to -165 degrees goes the short way (at most {worst:F2} degrees a frame)", across.Shown.Turn == -165f && worst < 15.01f);
    }

    // ---- when it ends by itself ----

    private static void Ending(T t)
    {
        LineUpState On(Vector3? partnerAt = null)
        {
            var state = new LineUpState();
            state.Toggle();
            state.Step(new LineUpSeen(true, Vector3.Zero, partnerAt ?? new Vector3(1f, 0f, 0f)), 1f / 60f);
            return state;
        }

        // Intimate mode is nothing to it: it has no notion of the mode, so the mode starting or ending changes nothing.
        var mode = On();
        var endedAny = false;
        for (var k = 0; k < 600; k++)
            endedAny |= mode.Step(new LineUpSeen(true, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        t.Check("line-up: 10 s standing still it stays on, whatever intimate mode does", !endedAny && mode.On && mode.Weight == 1f);

        var far = On(new Vector3(2.5f, 0f, 0f));
        far.Step(new LineUpSeen(true, Vector3.Zero, new Vector3(2.9f, 0f, 0f)), 1f / 60f);
        var stays = far.On;
        far.Step(new LineUpSeen(true, Vector3.Zero, new Vector3(2.9f, 0f, 0.9f)), 1f / 60f);
        t.Check($"line-up: stays at 2.9 m apart, ends past 3 m (\"{far.Ended}\")", stays && !far.On && far.Ended == "you are too far apart");

        var walked = On();
        walked.Step(new LineUpSeen(true, new Vector3(0.9f, 5f, 0f), new Vector3(1f, 0f, 0f)), 1f / 60f);
        var heightIsNoWalk = walked.On;
        walked.Step(new LineUpSeen(true, new Vector3(-1.05f, 0f, 0f), new Vector3(1f, 0f, 0f)), 1f / 60f);
        t.Check($"line-up: 0.9 m across or 5 m up is no walk; ends once the user moved past 1 m (\"{walked.Ended}\")", heightIsNoWalk && !walked.On && walked.Ended == "you moved");

        var theyWalked = On();
        theyWalked.Step(new LineUpSeen(true, Vector3.Zero, new Vector3(1f, 0f, 1.1f)), 1f / 60f);
        t.Check($"line-up: ends once the partner moved past 1 m (\"{theyWalked.Ended}\")", !theyWalked.On && theyWalked.Ended == "they moved");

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

        // Stopped at once (Entwine off, a zone change): nothing left to ease, and why is kept.
        var stopped = On();
        for (var k = 0; k < 30; k++)
            stopped.Step(new LineUpSeen(true, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        var wasOn = stopped.Stop("zone change");
        var again2 = stopped.Stop("zone change");
        t.Check("line-up: stopped at once shows nothing more, says why, and a second stop says nothing", wasOn && !again2 && !stopped.On && !stopped.Showing && stopped.Ended == "zone change" && stopped.Dirty);

        // Back on, the word of why it ended goes; the places count from where they are now.
        far.Toggle();
        far.Step(new LineUpSeen(true, new Vector3(5f, 0f, 5f), new Vector3(6f, 0f, 5f)), 1f / 60f);
        far.Step(new LineUpSeen(true, new Vector3(5f, 0f, 5f), new Vector3(6f, 0f, 5f)), 1f / 60f);
        t.Check("line-up: on again somewhere else, it counts from there", far.On && far.Ended.Length == 0);

        // Off and on again: the offset is still there, for the session.
        var again = new LineUpState();
        var fresh = !again.Touched;
        again.Toggle();
        again.Nudge(LineUpAxis.Forward, 1, true);
        again.Toggle();
        for (var k = 0; k < 30; k++)
            again.Step(new LineUpSeen(true, Vector3.Zero, Vector3.UnitX), 1f / 60f);
        var kept = !again.On && !again.Showing && again.View.Forward == 0.1f;
        again.Toggle();
        t.Check("line-up: off and on again, the nudges are kept; pressed once, it is touched for the session",
            fresh && kept && again.On && again.View.Forward == 0.1f && again.Touched);
    }

    // ---- the record ----

    private static void Wire(T t)
    {
        var record = new byte[LineUpWire.Bytes];
        var said = new LineUpShared(65530, true, new LineUpOffset(0.123f, -1.5f, 0.5f, 180f), true);
        LineUpWire.Write(record, said);
        var read = LineUpWire.TryRead(record, out var back);
        t.Check($"line-up record: read back exactly ({back})", read && back == said);

        var off = new LineUpShared(1, false, new LineUpOffset(-0.001f, 0f, -0.5f, -179.99f), false);
        LineUpWire.Write(record, off);
        t.Check("line-up record: off, in the reader's frame, read back exactly", LineUpWire.TryRead(record, out var backOff) && backOff == off);

        // Quantized offsets come back as the very same numbers, bit for bit, for every value on the steps tried.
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

        // What a reader refuses: another kind, a pet's number, numbers past the limits.
        LineUpWire.Write(record, said);
        var wrongKind = (byte[])record.Clone();
        wrongKind[4] = 16;
        var pet = (byte[])record.Clone();
        pet[0] = 1;
        var tooFar = (byte[])record.Clone();
        tooFar[8] = 0xDD;
        tooFar[9] = 0x05; // 1501 mm
        var tooHigh = (byte[])record.Clone();
        tooHigh[12] = 0xF5;
        tooHigh[13] = 0x01; // 501 mm
        var tooRound = (byte[])record.Clone();
        tooRound[14] = 0xB0;
        tooRound[15] = 0xB9; // -18000
        t.Check("line-up record: refuses another kind, a pet's number, 1501 mm ahead, 501 mm up and -180.00 degrees",
            !LineUpWire.TryRead(wrongKind, out _) && !LineUpWire.TryRead(pet, out _) && !LineUpWire.TryRead(tooFar, out _) && !LineUpWire.TryRead(tooHigh, out _) && !LineUpWire.TryRead(tooRound, out _));

        var later = (byte[])record.Clone();
        later[5] |= 0x80;
        later[20] = 9;
        t.Check("line-up record: flags and bytes a later plugin may add are left unread", LineUpWire.TryRead(later, out var fromLater) && fromLater == said);
        t.Check("line-up record: intimate mode's reader does not take it for its own", !IntimateWire.TryRead(record, out _, out _, out _));
    }

    // ---- two screens ----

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
        // Exactly one of the two gives way on a tie: A's partner wins ties on A's screen, not on B's.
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

        b.State.Nudge(LineUpAxis.Forward, 1, true);
        b.State.Nudge(LineUpAxis.Turn, 1, true);
        a.Hear(b.Say());
        t.Check($"line-up, two screens: B nudges A 10 cm forward and 15 degrees left on B's screen; A's screen draws B the mirror way ({a.State.View})",
            Same(a, b, out var why1) && Distance(a.State.View, new LineUpOffset(0.1f, 0f, 0f, 15f).Inverse()) < 1e-4f);
        if (!Same(a, b, out _))
            Console.WriteLine("      " + why1);

        a.State.Nudge(LineUpAxis.Right, -1, false);
        b.Hear(a.Say());
        t.Check("line-up, two screens: A then nudges on top of what B set: both still hold the very same numbers", Same(a, b, out _));

        // Both nudge at the same moment, with the same number: one gives way, the same one on both screens.
        a.State.Nudge(LineUpAxis.Up, 1, false);
        b.State.Nudge(LineUpAxis.Up, -1, false);
        var fromA = a.Say();
        var fromB = b.Say();
        a.Hear(fromB);
        b.Hear(fromA);
        t.Check($"line-up, two screens: both nudge at once with the same number: both end up with the same", Same(a, b, out var why2));
        if (!Same(a, b, out _))
            Console.WriteLine("      " + why2);

        // An old record played back changes nothing.
        var old = b.Say();
        a.State.Nudge(LineUpAxis.Forward, -1, false);
        b.Hear(a.Say());
        var before = a.State.Share();
        a.Hear(old);
        t.Check("line-up, two screens: an older record played back changes nothing", a.State.Share() == before && Same(a, b, out _));

        // One lets go: the other's screen lets go too, the offset kept for next time.
        b.State.Toggle();
        a.Hear(b.Say());
        t.Check("line-up, two screens: B lets go, A's screen lets go, the offset kept", !a.State.On && Same(a, b, out _) && a.State.Offset != LineUpOffset.Zero);

        b.State.Reset();
        a.Hear(b.Say());
        t.Check("line-up, two screens: reset on one screen is reset on both", a.State.View == LineUpOffset.Zero && Same(a, b, out _));

        // Numbers past 65535 go round.
        t.Check("line-up: change number 2 comes after 65535", LineUpState.Newer(2, 65535) && !LineUpState.Newer(65535, 2));
    }

    /// <summary>
    /// Both screens press at random, and what each says reaches the other late, out of order, more than once or not
    /// at all, as through a mailbox. Once both have said their last word and heard the other's, both hold the same.
    /// </summary>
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
                    case 1: screen.State.Reset(); break;
                    default: screen.State.Nudge((LineUpAxis)random.Next(4), random.Next(2) == 0 ? 1 : -1, random.Next(3) == 0); break;
                }

                (screen == a ? toB : toA).Add(screen.Say());

                // Some of what is on the way arrives, in any order; some arrives twice; some never.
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

            // The last word of each, heard by the other (as the box written again every second makes sure).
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

    // ---- a plugin started anew ----

    /// <summary> One screen's line-up with run tags as pairing fills them in: what it says, and what it hears from the other run. </summary>
    private static LineUpShared From(LineUpShared said, uint run, uint reader) => said with { From = run, HeardYou = said.Heard != 0 && said.Heard == reader };

    private static void Restarts(T t)
    {
        // The run tag of the reader goes in bytes 16-19; what pairing fills in on the reading side is not in the record.
        var record = new byte[LineUpWire.Bytes];
        var tagged = new LineUpShared(7, true, new LineUpOffset(0.1f, 0f, 0f, 0f), true, Heard: 0xA1B2C3D4, From: 9, HeardYou: true);
        LineUpWire.Write(record, tagged);
        t.Check("line-up record: the run of the reader heard goes in bytes 16-19 and comes back; who sent it and whether they heard you are not in it",
            LineUpWire.TryRead(record, out var tagBack) && tagBack == tagged with { From = 0, HeardYou = false }
            && record[16] == 0xD4 && record[17] == 0xC3 && record[18] == 0xB2 && record[19] == 0xA1 && Array.TrueForAll(record[20..], b => b == 0));

        // Aria's screen goes on: lined up with Mira's run 7, nudged, off again, at change 32.
        var aria = new LineUpState();
        aria.Hear(From(new LineUpShared(1, false, LineUpOffset.Zero, true), 7, 3), false);
        aria.Toggle();
        for (var i = 0; i < 30; i++)
            aria.Nudge(LineUpAxis.Forward, 1, false);
        aria.Toggle();
        aria.Dirty = false;
        var ariaRev = aria.Rev;

        // Mira's plugin starts anew (run 8): her first press, numbered 1, heard nothing of Aria's yet.
        var mira = new LineUpState();
        mira.Toggle();
        var press = From(mira.Share(), 8, 3);
        var took = aria.Hear(press, false);
        t.Check($"line-up: the partner's plugin started anew and pressed: their word is taken whatever its number ({ariaRev} here, theirs {press.Rev}), the number goes past both ({aria.Rev}), and they are told",
            took && aria.On && aria.View == LineUpOffset.Zero && aria.Rev == ariaRev + 1 && aria.Dirty && aria.Heard == 8);

        // Mira's screen meanwhile hears a word Aria wrote before the press reached her: Mira keeps her press.
        var old = From(new LineUpShared(ariaRev, false, new LineUpOffset(0.3f, 0f, 0f, 0f), true, Heard: 7), 3, 8);
        var kept = !mira.Hear(old, true);
        t.Check($"line-up: this plugin started anew, pressed, and hears an older word of the partner's: its own press stays ({(mira.On ? "on" : "off")}), the number goes past both ({mira.Rev}), and they are told",
            kept && mira.On && mira.View == LineUpOffset.Zero && mira.Rev == ariaRev + 1 && mira.Dirty && mira.Heard == 3);

        // From here on both count together: Aria's word now says it heard run 8, and an older word changes nothing.
        mira.Dirty = false;
        var echo = From(aria.Share(), 3, 8);
        var together = !mira.Hear(echo, true) && mira.On && mira.Rev == aria.Rev && !mira.Dirty && echo.HeardYou;
        var stale = From(new LineUpShared(5, false, LineUpOffset.Zero, true, Heard: 8), 3, 8);
        t.Check($"line-up: once each heard the other's run, numbers compare as always: the same word changes nothing, an older one neither ({mira.Rev})",
            together && !mira.Hear(stale, true) && mira.On);

        // A fresh screen that pressed nothing takes the partner's word, even with a number past half the counter.
        var blank = new LineUpState();
        var far = blank.Hear(From(new LineUpShared(40000, true, new LineUpOffset(0f, 0.2f, 0f, 0f), true), 3, 8), false);
        var offline = new LineUpState();
        var offlineFar = offline.Hear(new LineUpShared(40000, true, new LineUpOffset(0f, 0.2f, 0f, 0f), true), false);
        t.Check($"line-up: a screen that pressed nothing takes the first word of the partner's run whatever its number (40000: {far}, rev {blank.Rev}); offline the number still compares as it always did ({offlineFar})",
            far && blank.On && blank.Rev == 40000 && !blank.Dirty && !offlineFar);

        // The same run of the partner, back after a while out of sight: an older number changes nothing, even when
        // their word does not say it heard this run.
        var same = new LineUpState();
        same.Hear(From(new LineUpShared(10, true, LineUpOffset.Zero, true), 4, 2), false);
        same.Reset();
        same.Nudge(LineUpAxis.Up, 1, false);
        t.Check($"line-up: the same run of the partner, its word older than this screen's: nothing changes ({same.Rev})",
            !same.Hear(From(new LineUpShared(10, false, LineUpOffset.Zero, true), 4, 2), true) && same.On && same.View.Up == 0.01f);
    }

    /// <summary>
    /// Both screens press at random and either plugin starts anew now and then, its line-up made anew and its run
    /// new. What each says reaches the other late, out of order, twice or not at all, except that a run's word stops
    /// once a newer run of the same plugin has been heard (pairing drops a box older than one it read). Once both
    /// said their last word and heard the other's, both hold the same.
    /// </summary>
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

        // As the mailbox is: one box each way, written again whenever what a screen says changed, read now and then,
        // and only a newer box than the one read last is taken. One plugin starts anew and presses before it heard
        // anything: with nothing pressed after it, the press holds on both screens. Only when the other screen too
        // pressed since its own start without ever hearing this plugin were both presses made blind, and the rule
        // for a tie, the same on both screens, says which holds.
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
                case 1: screen.Reset(); break;
                default: screen.Nudge((LineUpAxis)random.Next(4), random.Next(2) == 0 ? 1 : -1, random.Next(3) == 0); break;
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
            // A word of an older run than one already heard from that plugin is never handed on.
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

    // ---- the bone writer ----

    private static void Writer(T t)
    {
        foreach (var scale in new[] { 1f, 1.15f })
        {
            using var body = FakeCharacter.WithSockets(new Vector3(3f, 0.05f, -2f), 37f, scale);
            var editor = new PoseEditor(0, 1);
            var drawnAt = new Vector3(0.4f, 0.07f, 0.9f);
            var drawnTurn = LineUpMath.YawTurn(200f * Deg);

            // Where every bone would be with the root drawn there.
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

            // The next frame the game builds the pose anew and nothing of it is left.
            body.ResetPose();
            editor.Begin(body.Skel);
            editor.End();
            t.Check($"line-up writer at scale {scale:F2}: the next frame without it, the pose is the game's own", body.PoseIsUntouched(out _));
        }

        // Refused: no number, or further than any line-up goes.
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
        // A body as large as a modded one gets: 900 bones in the main skeleton, 150 in the face, 60 in the hair.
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
                // The game's own rebuild of the pose is not counted; the first 200 frames warm up.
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
        // A posing tool keeps the pose between frames: the move is put back first every frame, so it never piles up,
        // and once the line-up is off the pose is exactly as the tool left it.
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

    // ---- the real engine against a body only drawn lined up ----

    private static void Engine(T t)
    {
        foreach (var fps in new[] { 30f, 60f })
        {
            // The plug's owner stands at the origin facing +Z. The other stands 1.8 m away, turned 37 degrees, with
            // 5 cm heels: nothing can link from there. Lined up face to face 12 cm ahead, the socket is at the plug.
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

                // The game's own places: the ground under each, where they really stand.
                driver.Place(state, world.Editors[0], Vector3.Zero, world.Editors[1], new Vector3(1.4f, 0f, 1.1f), false, false, dt, out asked);
            };
            world.AfterStep = driver.Bake;
            Vector3 realRoot = socketBody.Skel->Transform.Position;

            world.Run((int)fps, dt);
            var apart = LinkEngine.IntimateLinkOf(own).In;

            on = true;
            for (var k = 0; k < 4; k++)
                state.Nudge(LineUpAxis.Forward, 1, false);
            state.Nudge(LineUpAxis.Forward, 1, true);
            for (var k = 0; k < 12; k++)
                state.Nudge(LineUpAxis.Turn, 1, true);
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

            // Let go: it eases out, the plug comes out, and the pose is the game's own again.
            state.Toggle();
            world.Run((int)(3f * fps), dt);
            t.Check($"line-up, engine at {fps:F0} fps: let go, it eases out and nothing links any more", !LinkEngine.IntimateLinkOf(own).In && !state.Showing && !driver.DrewThisFrame);
        }
    }

    // ---- the driver's rules ----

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

        // A companion: a spot to stand on is asked, and no bone is written.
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

        // Not drawn: nothing is written, it waits.
        driver.Place(state, ea, Vector3.Zero, null, Vector3.Zero, false, false, 1f / 60f, out _);
        t.Check("line-up driver: with the partner not drawn nothing is drawn, and it stays on for now", !driver.DrewThisFrame && state.On);

        // Drawn further than any line-up goes (here a game place that says 2 m with a body 9 m off): refused by the
        // writer once it would be past 6 m, and it ends and eases out.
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

    // ---- the menu's side ----

    private static void Menu(T t)
    {
        t.Check("line-up words: 3 cm ahead, 12.5 cm left, 0 cm, level, 15 degrees right, turned round, straight",
            LineUpView.Words(LineUpAxis.Forward, 0.03f) == "3 cm ahead" && LineUpView.Words(LineUpAxis.Right, -0.125f) == "12.5 cm left" && LineUpView.Words(LineUpAxis.Right, 0.0004f) == "0 cm"
            && LineUpView.Words(LineUpAxis.Up, 0f) == "level" && LineUpView.Words(LineUpAxis.Turn, -15f) == "15° right"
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
            && maybe == "Draws Mira on your spot, facing your way. Nobody really moves.\nTheir screen too, with Entwine 1.0 or newer." && maybeReach.Length == 0
            && both.EndsWith("\nTheir screen draws you on theirs.", StringComparison.Ordinal)
            && onBoth == "Lined up on both screens. Click to let go." && onMaybe == "Lined up. Click to let go.\nTheir screen too, with Entwine 1.0 or newer." && onMaybeReach.Length == 0
            && view.ButtonTip() == "Not during the climax.");
    }

    // ---- helpers ----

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
