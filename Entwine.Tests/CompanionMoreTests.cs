using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> More of companions that can be judged without the game: putting a look on until it is on, looking at the user, standing in for the user in an emote, and the poses as the game's sheet has them. </summary>
internal static class CompanionMoreTests
{
    private const float Frame = 1f / 60f;
    private const float Degrees = MathF.PI / 180f;

    public static void Run(T t)
    {
        Answers(t);
        Plan(t);
        GazeAngles(t);
        GazeTurns(t);
        GazeSmooth(t);
        GazeOnASkeleton(t);
        GazeInAnAnimation(t);
        Poses(t);
        MirrorPoses(t);
        StandsIn(t);
        StandsInPlace(t);
        Settings(t);
    }

    private static void Answers(T t)
    {
        t.Check("companions, look: Glamourer's 0 and 1 are fine", LookCodes.Glamourer(0).Outcome == LookOutcome.Done && LookCodes.Glamourer(1).Outcome == LookOutcome.Done);
        t.Check("companions, look: Glamourer's 6 is a lock, worth trying again", LookCodes.Glamourer(6).Outcome == LookOutcome.Locked && LookCodes.Glamourer(6).Problem.Contains("locked"));
        t.Check("companions, look: Glamourer's 2 is \"not seen yet\", worth trying again", LookCodes.Glamourer(2).Outcome == LookOutcome.NotReady);
        t.Check("companions, look: a design that is gone fails at once and says so", LookCodes.Glamourer(4) is { Outcome: LookOutcome.Failed } gone && gone.Problem.Contains("design"));
        var all = true;
        foreach (var code in new[] { 3, 5, 7, 8, 9, 77, int.MaxValue, -1 })
            all &= LookCodes.Glamourer(code) is { Outcome: LookOutcome.Failed, Problem.Length: > 0 };
        t.Check("companions, look: every other answer of Glamourer's fails with words to show", all);

        t.Check("companions, look: Customize+'s 0 is fine, 1 is \"not seen yet\", a profile that is gone fails",
            LookCodes.Customize(0).Outcome == LookOutcome.Done && LookCodes.Customize(1).Outcome == LookOutcome.NotReady && LookCodes.Customize(3) is { Outcome: LookOutcome.Failed, Problem.Length: > 0 }
            && LookCodes.Customize(2).Outcome == LookOutcome.Failed && LookCodes.Customize(255).Outcome == LookOutcome.Failed);
        t.Check("companions, look: Penumbra's 0 and 1 are fine, a collection that is gone fails, 16 is \"not seen yet\"",
            LookCodes.Penumbra(0).Outcome == LookOutcome.Done && LookCodes.Penumbra(1).Outcome == LookOutcome.Done && LookCodes.Penumbra(2) is { Outcome: LookOutcome.Failed, Problem.Length: > 0 }
            && LookCodes.Penumbra(16).Outcome == LookOutcome.NotReady && LookCodes.Penumbra(14).Outcome == LookOutcome.Failed);

        var picked = Guid.NewGuid();
        var made = (picked, "{\"Bones\":{\"j_kosi\":1.0}}");
        t.Check("companions, Customize+ after a redraw: the picked profile unchanged and its copy still on, the copy stays",
            CustomizeCopy.Keeps(false, CompanionProfile.Chosen, picked, made, "{\"Bones\":{\"j_kosi\":1.0}}", stillOn: true));
        t.Check("companions, Customize+ after a redraw: the picked profile edited meanwhile, it is copied anew",
            !CustomizeCopy.Keeps(false, CompanionProfile.Chosen, picked, made, "{\"Bones\":{\"j_kosi\":1.2}}", stillOn: true));
        t.Check("companions, Customize+ after a redraw: another profile picked, or none to read, or the copy no longer on, it is copied anew",
            !CustomizeCopy.Keeps(false, CompanionProfile.Chosen, Guid.NewGuid(), made, "{\"Bones\":{\"j_kosi\":1.0}}", stillOn: true)
            && !CustomizeCopy.Keeps(false, CompanionProfile.Chosen, picked, made, null, stillOn: true)
            && !CustomizeCopy.Keeps(false, CompanionProfile.Chosen, picked, made, "{\"Bones\":{\"j_kosi\":1.0}}", stillOn: false));
        t.Check("companions, Customize+: a fresh look, or the user's own active profile, is always copied anew",
            !CustomizeCopy.Keeps(true, CompanionProfile.Chosen, picked, made, "{\"Bones\":{\"j_kosi\":1.0}}", stillOn: true)
            && !CustomizeCopy.Keeps(false, CompanionProfile.Mine, picked, made, "{\"Bones\":{\"j_kosi\":1.0}}", stillOn: true));
    }

    private static readonly LookResult Locked = LookCodes.Glamourer(6);

    private static void Plan(T t)
    {
        var plan = new LookPlan();
        t.Check("companions, look: before anything is wanted there is nothing to do", plan.Next(0) == LookStep.Wait && !plan.Busy && !plan.Failed);
        plan.Begin(1000);
        t.Check("companions, look: a look does not go on the moment the body appears", plan.Next(1000) == LookStep.Wait && plan.Next(1000 + LookPlan.SettleMs - 1) == LookStep.Wait);
        t.Check("companions, look: but a moment after", plan.Next(1000 + LookPlan.SettleMs) == LookStep.Apply);
        plan.Report(LookResult.Fine, 1250);
        t.Check("companions, look: taken, it is done and nothing is tried again", plan.Done && plan.Next(99999) == LookStep.Wait && plan.Problem.Length == 0 && plan.Refusals == 0);

        plan = new LookPlan();
        plan.Begin(0);
        var now = LookPlan.SettleMs;
        plan.Report(Locked, now);
        t.Check("companions, look: refused as locked, it is not given up on, and says nothing yet", plan.Busy && !plan.Failed && plan.Problem.Length == 0);
        t.Check("companions, look: and it is still to go on from scratch", plan.Fresh);
        t.Check("companions, look: nor tried again at once", plan.Next(now) == LookStep.Wait && plan.Next(now + LookPlan.RetryMs - 1) == LookStep.Wait);
        t.Check("companions, look: but half a second later", plan.Next(now + LookPlan.RetryMs) == LookStep.Apply);
        now += LookPlan.RetryMs;
        plan.Report(LookResult.Fine, now);
        t.Check("companions, look: taken the second time, it is done, with the one refusal counted", plan.Done && plan.Refusals == 1);

        plan = new LookPlan();
        plan.Begin(0);
        now = LookPlan.SettleMs;
        var tries = 0;
        var redraws = 0;
        long redrawAt = 0, failedAt = 0;
        for (var guard = 0; guard < 100 && !plan.Failed; guard++)
        {
            switch (plan.Next(now))
            {
                case LookStep.Apply:
                    tries++;
                    plan.Report(Locked, now);
                    if (plan.Failed)
                        failedAt = now;
                    break;
                case LookStep.Redraw:
                    redraws++;
                    redrawAt = now;
                    plan.RedrawBegun();
                    t.Check("companions, look: while it is being drawn again nothing is tried", plan.Next(now + 5000) == LookStep.Wait);
                    plan.Redrawn(now + 20);
                    break;
            }

            now += 50;
        }

        t.Check($"companions, look: a look that stays locked is tried {LookPlan.Retries + 1} times, then the companion is drawn again once ({tries} tries, {redraws} redraw)",
            redraws == 1 && tries == LookPlan.Retries + 1 + LookPlan.RetriesAfterRedraw + 1);
        t.Check($"companions, look: the redraw comes a few seconds in, not at once and not after long ({redrawAt} ms)", redrawAt is >= 1500 and <= 4000);
        t.Check($"companions, look: still locked after that, it is given up on within a few seconds more ({failedAt} ms), with why", plan.Failed && failedAt <= 8000 && plan.Problem == Locked.Problem);
        t.Check("companions, look: given up, nothing more is tried by itself", plan.Next(now + 60_000) == LookStep.Wait);
        plan.Begin(now);
        t.Check("companions, look: until somebody asks again, which starts it all over", plan.Busy && plan.Problem.Length == 0 && plan.Next(now + LookPlan.SettleMs) == LookStep.Apply);

        plan = new LookPlan();
        plan.Begin(0);
        now = LookPlan.SettleMs;
        var opened = false;
        for (var guard = 0; guard < 100 && !plan.Done && !plan.Failed; guard++)
        {
            switch (plan.Next(now))
            {
                case LookStep.Apply:
                    plan.Report(opened ? LookResult.Fine : Locked, now);
                    break;
                case LookStep.Redraw:
                    plan.RedrawBegun();
                    plan.Redrawn(now + 20);
                    opened = true;
                    break;
            }

            now += 50;
        }

        t.Check("companions, look: when the redraw opens the lock, the look goes on with the next try", plan.Done && opened && plan.Problem.Length == 0);

        plan = new LookPlan();
        plan.Begin(0);
        plan.Report(LookCodes.Glamourer(4), LookPlan.SettleMs);
        t.Check("companions, look: a design that is gone fails at once, with why, and is not tried again",
            plan.Failed && plan.Problem.Contains("design") && plan.Next(60_000) == LookStep.Wait);
        t.Check("companions, look: and a new body does not bring it back", plan.Redrawn(70_000) && plan.Failed && plan.Next(80_000) == LookStep.Wait);

        plan = new LookPlan();
        plan.Begin(0);
        plan.Report(LookResult.NoPlugin, LookPlan.SettleMs);
        t.Check("companions, look: a plugin that is not there leaves the look done, with nothing to say", plan.Done && plan.Problem.Length == 0);

        plan = new LookPlan();
        plan.Begin(0);
        plan.Report(LookResult.Fine, LookPlan.SettleMs);
        t.Check("companions, look: a look being put on for the first time is fresh, and no longer once it was taken", !plan.Fresh);
        t.Check("companions, look: a body made anew by somebody else gets its look again", plan.Redrawn(10_000) && plan.Busy);
        t.Check("companions, look: the same look again, not from scratch: so it changes nothing and asks for no redraw of its own", !plan.Fresh);
        t.Check("companions, look: a moment after it is back, not before", plan.Next(10_000) == LookStep.Wait && plan.Next(10_000 + LookPlan.SettleMs) == LookStep.Apply);
        plan.Report(LookResult.Fine, 10_250);

        var again = 0;
        now = 20_000;
        for (var i = 0; i < 20; i++)
        {
            if (!plan.Redrawn(now))
                break;

            again++;
            now += LookPlan.SettleMs;
            plan.Report(LookResult.Fine, now);
            now += 50;
        }

        t.Check($"companions, look: a body made anew over and over stops getting its look again by itself (after {again} times)", again == LookPlan.StormRedraws);
        t.Check("companions, look: and once it has been quiet for a while, it does again", plan.Redrawn(now + LookPlan.StormMs + 1) && plan.Busy);

        plan = new LookPlan();
        plan.Nothing();
        t.Check("companions, look: with no look to put on, a new body asks for nothing", plan.Redrawn(5) && plan.Next(99999) == LookStep.Wait && !plan.Busy);
    }

    private static readonly Quaternion SpineRest = new(0.5f, 0.5f, 0.5f, 0.5f);
    private static readonly Quaternion HeadRest = new(MathF.Sqrt(0.5f), 0f, MathF.Sqrt(0.5f), 0f);

    private static float Angle(Vector3 a, Vector3 b) => DeformMath.AngleDegrees(a, b);

    private static void GazeAngles(T t)
    {
        var chest = Gaze.ChestFrame(SpineRest);
        t.Check("companions, gaze: a spine bone at rest faces the body's front, with its up up and its left left",
            Angle(chest.Forward, Vector3.UnitZ) < 0.01f && Angle(chest.Up, Vector3.UnitY) < 0.01f && Angle(chest.Left, Vector3.UnitX) < 0.01f);
        t.Check("companions, gaze: the head bone at rest faces the front, with its top up",
            Angle(Gaze.HeadForward(HeadRest), Vector3.UnitZ) < 0.01f && Angle(Gaze.HeadUp(HeadRest), Vector3.UnitY) < 0.01f);

        var model = GazeFrame.Model;
        var (yaw, pitch) = Gaze.Angles(model, Vector3.UnitZ);
        t.Check("companions, gaze: straight ahead is no angle at all", MathF.Abs(yaw) < 1e-5f && MathF.Abs(pitch) < 1e-5f);
        (yaw, pitch) = Gaze.Angles(model, Vector3.UnitX);
        t.Near("companions, gaze: to the left is a quarter turn of yaw", yaw / Degrees, 90f, 0.01f);
        (yaw, pitch) = Gaze.Angles(model, new Vector3(-1f, 0f, 1f));
        t.Near("companions, gaze: half right is minus 45 degrees", yaw / Degrees, -45f, 0.01f);
        (yaw, pitch) = Gaze.Angles(model, new Vector3(0f, 1f, 1f));
        t.Near("companions, gaze: up at 45 degrees is 45 of pitch", pitch / Degrees, 45f, 0.01f);
        t.Check("companions, gaze: no direction is no angle, and not a number that is none", Gaze.Angles(model, Vector3.Zero) == (0f, 0f) && Gaze.Angles(model, new Vector3(float.NaN, 0f, 0f)) == (0f, 0f));

        var round = true;
        var tilted = Gaze.ChestFrame(Quaternion.CreateFromYawPitchRoll(0.4f, -0.3f, 0.2f) * SpineRest);
        foreach (var frame in new[] { model, tilted })
        {
            for (var y = -170; y <= 170; y += 20)
            {
                for (var p = -80; p <= 80; p += 20)
                {
                    var direction = Gaze.Direction(frame, y * Degrees, p * Degrees);
                    var (backYaw, backPitch) = Gaze.Angles(frame, direction);
                    round &= MathF.Abs(direction.Length() - 1f) < 1e-4f && MathF.Abs(backYaw - y * Degrees) < 1e-3f && MathF.Abs(backPitch - p * Degrees) < 1e-3f;
                }
            }
        }

        t.Check("companions, gaze: every direction comes back from its angles, against a body that leans too", round);

        t.Check("companions, gaze: somebody in front or beside is looked at fully", Gaze.Attention(0f) == 1f && Gaze.Attention(90f * Degrees) == 1f && Gaze.Attention(-90f * Degrees) == 1f);
        t.Check("companions, gaze: somebody behind is not looked at", Gaze.Attention(150f * Degrees) == 0f && Gaze.Attention(MathF.PI) == 0f && Gaze.Attention(-170f * Degrees) == 0f);
        var falls = true;
        var last = 1f;
        for (var y = 90f; y <= 150f; y += 1f)
        {
            var attention = Gaze.Attention(y * Degrees);
            falls &= attention <= last + 1e-6f && last - attention < 0.06f;
            last = attention;
        }

        t.Check("companions, gaze: and between the two it lets go little by little, never at a stroke", falls);

        var (inYaw, inPitch) = Gaze.Within(170f * Degrees, 80f * Degrees);
        t.Check("companions, gaze: a face turns no further than a neck does", inYaw == Gaze.YawMost && inPitch == Gaze.PitchUpMost && Gaze.Within(-3f, -3f) == (-Gaze.YawMost, -Gaze.PitchDownMost));
        t.Check("companions, gaze: and a turn within that is left as it is", Gaze.Within(0.3f, -0.2f) == (0.3f, -0.2f));
        t.Check("companions, gaze: the upper body stays out of a small turn", Gaze.BodyYaw(20f * Degrees) == 0f && Gaze.BodyYaw(-Gaze.BodyFrom) == 0f);
        t.Check("companions, gaze: comes round a little for a large one, to the same side", Gaze.BodyYaw(60f * Degrees) is > 0f and <= Gaze.BodyMost && Gaze.BodyYaw(-60f * Degrees) == -Gaze.BodyYaw(60f * Degrees));
        t.Check("companions, gaze: and never more than a little", Gaze.BodyYaw(3f) == Gaze.BodyMost);
    }

    /// <summary> A body standing upright at the origin with its head as the animation has it, looking at a point. </summary>
    private sealed class Looker
    {
        public readonly GazeState State = new();
        public Quaternion ChestRot = SpineRest;
        public Quaternion HeadRot = HeadRest;
        public Vector3 Head = new(0f, 1.49f, 0.04f);
        public Vector3 Eyes = new(0f, 1.565f, 0.11f);
        public Vector3 Target;
        public GazeTurn Turn = GazeTurn.None;

        public GazeInput Input => new(Gaze.ChestFrame(ChestRot), Gaze.HeadForward(HeadRot), Gaze.HeadUp(HeadRot), Head, Eyes, Target);

        public GazeTurn Step(bool wanted = true, float most = 1f, float dt = Frame) => Turn = Gaze.Step(State, Input, wanted, most, dt);

        public void Run(float seconds, bool wanted = true, float most = 1f, float dt = Frame)
        {
            for (var at = 0f; at < seconds; at += dt)
                Step(wanted, most, dt);
        }

        /// <summary> Where the face points after the turns of the last step. </summary>
        public Vector3 Face => Vector3.Normalize(Vector3.Transform(Vector3.Transform(Vector3.Transform(Gaze.HeadForward(HeadRot), Turn.Body), Turn.Neck), Turn.Head));

        /// <summary> Where the eyes point: the face, and their own turn on top. </summary>
        public Vector3 Sight => Vector3.Normalize(Vector3.Transform(Face, Turn.Eyes));

        /// <summary> Where the eyes are after the turns of the last step: they go round with the head. </summary>
        public Vector3 EyesNow => Head + Vector3.Transform(Eyes - Head, Turn.Head * Turn.Neck * Turn.Body);

        public Vector3 ToTarget => Vector3.Normalize(Target - EyesNow);

        /// <summary> A target at these angles from the body's front, this far from the eyes. </summary>
        public void TargetAt(float yawDegrees, float pitchDegrees, float distance = 2f)
            => Target = Eyes + Gaze.Direction(GazeFrame.Model, yawDegrees * Degrees, pitchDegrees * Degrees) * distance;
    }

    private static void GazeTurns(T t)
    {
        var look = new Looker();
        look.TargetAt(30f, 0f);
        look.Run(3f);
        t.Check($"companions, gaze: somebody half to the left is looked at by the head itself ({Angle(look.Face, look.ToTarget):F2} degrees off)", Angle(look.Face, look.ToTarget) < 0.5f);
        t.Check("companions, gaze: with the upper body left alone", look.Turn.Body.IsIdentity);
        t.Check($"companions, gaze: and nothing left for the eyes to do ({Angle(look.Sight, look.Face):F2} degrees)", Angle(look.Sight, look.Face) < 0.5f);
        var (faceYaw, _) = Gaze.Angles(GazeFrame.Model, look.Face);
        t.Check("companions, gaze: to the left is to the body's own left (+X)", faceYaw > 0f && look.Face.X > 0.3f);

        var neckOnly = Vector3.Transform(Gaze.HeadForward(look.HeadRot), look.Turn.Neck);
        var neckAngle = Angle(Vector3.UnitZ, neckOnly);
        t.Check($"companions, gaze: the neck does part of the turn ({neckAngle:F1} of 30 degrees), the head the rest", neckAngle is > 8f and < 16f);

        look = new Looker();
        look.TargetAt(-40f, 20f);
        look.Run(3f);
        t.Check($"companions, gaze: to the right and up it is looked at just as well ({Angle(look.Face, look.ToTarget):F2} degrees off)", Angle(look.Face, look.ToTarget) < 0.6f && look.Face.X < 0f && look.Face.Y > 0f);
        look = new Looker();
        look.TargetAt(10f, -20f);
        look.Run(3f);
        t.Check("companions, gaze: and down", Angle(look.Face, look.ToTarget) < 0.6f && look.Face.Y < 0f);

        look = new Looker();
        look.TargetAt(100f, 0f);
        look.Run(4f);
        var (yaw, pitch) = Gaze.Angles(GazeFrame.Model, look.Face);
        t.Check($"companions, gaze: far to one side the face turns as far as a neck does and no further ({yaw / Degrees:F1} degrees)", MathF.Abs(yaw - Gaze.YawMost) < 0.6f * Degrees && MathF.Abs(pitch) < 1f * Degrees);
        var bodyTurned = Angle(Vector3.UnitZ, Vector3.Transform(Vector3.UnitZ, look.Turn.Body));
        t.Check($"companions, gaze: the upper body comes round a little as well ({bodyTurned:F1} degrees), to the same side", bodyTurned is > 4f and <= 12.1f && Vector3.Transform(Vector3.UnitZ, look.Turn.Body).X > 0f);
        var eyeTurn = Angle(look.Sight, look.Face);
        t.Check($"companions, gaze: and the eyes go further than the face, as far as eyes turn ({eyeTurn:F1} degrees)", eyeTurn > 15f && eyeTurn <= Gaze.EyeYawMost / Degrees + 0.1f && Angle(look.Sight, look.ToTarget) < Angle(look.Face, look.ToTarget));

        look = new Looker();
        look.TargetAt(0f, 75f);
        look.Run(4f);
        (_, pitch) = Gaze.Angles(GazeFrame.Model, look.Face);
        t.Check($"companions, gaze: high above, the face tips up as far as a neck bends ({pitch / Degrees:F1} degrees)", MathF.Abs(pitch - Gaze.PitchUpMost) < 0.6f * Degrees);
        look = new Looker();
        look.TargetAt(0f, -75f);
        look.Run(4f);
        (_, pitch) = Gaze.Angles(GazeFrame.Model, look.Face);
        t.Check($"companions, gaze: and down no further either ({pitch / Degrees:F1} degrees)", MathF.Abs(pitch + Gaze.PitchDownMost) < 0.6f * Degrees);

        look = new Looker();
        look.TargetAt(170f, 0f);
        look.Run(3f);
        t.Check("companions, gaze: somebody behind is not looked at: the head stays as the animation has it", look.Turn.IsNone && look.State.Weight == 0f);

        look = new Looker { HeadRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -25f * Degrees) * HeadRest };
        look.TargetAt(30f, 5f);
        look.Run(3f);
        t.Check($"companions, gaze: with the head turned away by the animation, it still ends on the one looked at ({Angle(look.Face, look.ToTarget):F2} degrees off)", Angle(look.Face, look.ToTarget) < 0.6f);

        var lean = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 60f * Degrees);
        look = new Looker { ChestRot = lean * SpineRest, HeadRot = lean * HeadRest };
        look.Target = look.Eyes + Vector3.Transform(Gaze.Direction(GazeFrame.Model, 30f * Degrees, 0f), lean) * 2f;
        look.Run(3f);
        t.Check($"companions, gaze: a body that leans far over looks at somebody to its own left just the same ({Angle(look.Face, look.ToTarget):F2} degrees off)", Angle(look.Face, look.ToTarget) < 0.6f);
        look.Target = look.Eyes + Vector3.Transform(Gaze.Direction(GazeFrame.Model, 120f * Degrees, 0f), lean) * 2f;
        look.Run(4f);
        var (leanYaw, _) = Gaze.Angles(look.Input.Chest, look.Face);
        t.Check($"companions, gaze: and its neck's limit is counted from its own chest ({leanYaw / Degrees:F1} degrees)", leanYaw <= Gaze.YawMost + Gaze.BodyMost + 0.02f && leanYaw > 30f * Degrees);

        look = new Looker();
        look.TargetAt(40f, 0f);
        look.Run(2f);
        look.Run(2f, most: 0f);
        t.Check("companions, gaze: while something else has the head (a hug), the look is off altogether", look.Turn.IsNone && look.State.Weight == 0f);
        look.Run(2f);
        t.Check("companions, gaze: and on again after", Angle(look.Face, look.ToTarget) < 0.6f);

        look = new Looker { Target = new Vector3(float.NaN, 1f, 1f) };
        look.Run(1f);
        t.Check("companions, gaze: a target that is no place is not looked at, and leaves nothing behind that is no number",
            look.Turn.IsNone && float.IsFinite(look.State.Yaw) && float.IsFinite(look.State.Pitch) && look.State.Weight == 0f);
        look = new Looker { HeadRot = new Quaternion(float.NaN, 0f, 0f, 1f) };
        look.TargetAt(20f, 0f);
        look.Run(1f);
        t.Check("companions, gaze: a head that is no head is not turned", look.Turn.IsNone);
        look = new Looker();
        look.Target = look.Eyes;
        look.Run(1f);
        t.Check("companions, gaze: somebody right in the eyes' own place is not looked at", look.Turn.IsNone);
    }

    private static void GazeSmooth(T t)
    {
        foreach (var rate in new[] { 30f, 60f, 144f })
        {
            var dt = 1f / rate;
            var look = new Looker();
            look.TargetAt(60f, 15f);
            var last = Vector3.UnitZ;
            var fastest = 0f;
            var first = 0f;
            var closest = 180f;
            var away = 0f;
            var settledAt = -1f;
            for (var at = 0f; at < 3f; at += dt)
            {
                look.Step(dt: dt);
                var moved = Angle(last, look.Face);
                if (at == 0f)
                    first = moved;
                fastest = MathF.Max(fastest, moved / dt);
                var off = Angle(look.Face, look.ToTarget);
                away = MathF.Max(away, off - closest);
                closest = MathF.Min(closest, off);
                if (settledAt < 0f && off < 2f)
                    settledAt = at;
                last = look.Face;
            }

            t.Check($"companions, gaze: at {rate:F0} frames a second the first frame of looking is a small step ({first:F2} degrees)", first < 60f * dt * 2.5f + 0.05f);
            t.Check($"companions, gaze: at {rate:F0} frames a second the head never turns faster than a head does ({fastest:F0} degrees a second)", fastest <= Gaze.Fastest / Degrees + 1f);
            t.Check($"companions, gaze: at {rate:F0} frames a second it never swings past and back ({away:F3} degrees)", away < 0.05f);
            t.Check($"companions, gaze: at {rate:F0} frames a second it is on the one looked at within a second and a half ({settledAt:F2} s)", settledAt is > 0.15f and < 1.5f);
        }

        var back = new Looker();
        back.TargetAt(60f, 15f);
        back.Run(3f);
        var previous = back.Face;
        var most = 0f;
        for (var i = 0; i < 180; i++)
        {
            back.Step(wanted: false);
            most = MathF.Max(most, Angle(previous, back.Face) / Frame);
            previous = back.Face;
        }

        t.Check($"companions, gaze: no longer wanted, the head goes back smoothly ({most:F0} degrees a second at most)", most <= Gaze.Fastest / Degrees + 1f && most > 5f);
        t.Check("companions, gaze: all the way back to where the animation has it, and then nothing is turned at all", back.Turn.IsNone && back.State.Weight == 0f && Angle(back.Face, Vector3.UnitZ) < 0.001f);

        var round = new Looker();
        var worst = 0f;
        var sawNone = false;
        var sawFull = false;
        previous = Vector3.UnitZ;
        for (var i = 0; i < 60 * 12; i++)
        {
            var angle = i / (60f * 12f) * 360f;
            round.TargetAt(angle > 180f ? angle - 360f : angle, 0f, 1.5f);
            round.Step();
            worst = MathF.Max(worst, Angle(previous, round.Face) / Frame);
            previous = round.Face;
            sawNone |= round.Turn.IsNone && angle is > 150f and < 210f;
            sawFull |= angle is > 20f and < 60f && Angle(round.Face, round.ToTarget) < 8f;
        }

        t.Check($"companions, gaze: somebody walking right round is followed with the head and never snapped to ({worst:F0} degrees a second at most)", worst <= Gaze.Fastest / Degrees + 1f);
        t.Check("companions, gaze: looked at while in front, let go of while behind", sawFull && sawNone);

        var jump = new Looker();
        jump.TargetAt(60f, 0f);
        jump.Run(2f);
        jump.TargetAt(-60f, 0f);
        previous = jump.Face;
        worst = 0f;
        var frames = 0;
        while (Angle(jump.Face, jump.ToTarget) > 2f && frames < 600)
        {
            jump.Step();
            worst = MathF.Max(worst, Angle(previous, jump.Face) / Frame);
            previous = jump.Face;
            frames++;
        }

        t.Check($"companions, gaze: when the one looked at is suddenly on the other side, the head goes over at a head's pace ({worst:F0} degrees a second, {frames / 60f:F2} s)",
            worst <= Gaze.Fastest / Degrees + 1f && frames is > 30 and < 150);

        var still = new Looker();
        still.TargetAt(40f, 0f);
        still.Run(0.3f);
        var (weight, yaw) = (still.State.Weight, still.State.Yaw);
        still.Step(dt: 0f);
        still.Step(dt: float.NaN);
        t.Check("companions, gaze: a frame of no time changes nothing", still.State.Weight == weight && still.State.Yaw == yaw);
    }

    /// <summary> A body with the spine, neck, head and eyes of the game's own skeleton: the same bones, facing the same ways. </summary>
    private static FakeCharacter Body(Vector3 position, float yaw, bool eyes = true)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 1.04f, 0)
            .Add("j_kosi", 1, 0, 1.04f, 0)
            .Add("j_sebo_a", 1, 0, 1.04f, 0)
            .Add("j_sebo_b", 3, 0, 1.16f, -0.01f)
            .Add("j_sebo_c", 4, 0, 1.28f, -0.015f)
            .Add("j_kubi", 5, 0, 1.40f, -0.01f)
            .Add("j_kao", 6, 0, 1.49f, 0.04f)
            .Add("j_ude_a_l", 5, 0.18f, 1.36f, 0f)
            .Add("j_ude_a_r", 5, -0.18f, 1.36f, 0f);
        foreach (var name in new[] { "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi" })
            main.Bones[main.IndexOf(name)].Rot = SpineRest;
        main.Bones[main.IndexOf("j_kao")].Rot = HeadRest;

        var face = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 };
        face.Add("j_kao", -1, 0, 1.49f, 0.04f).Add("j_f_face", 0, 0, 1.52f, 0.06f);
        face.Bones[0].Rot = HeadRest;
        if (eyes)
            face.Add("j_f_eye_l", 1, 0.032f, 1.565f, 0.11f).Add("j_f_eye_r", 1, -0.032f, 1.565f, 0.11f);
        return new FakeCharacter(position, yaw, 1f, main, face);
    }

    private static unsafe Quaternion Facing(FakeCharacter body)
    {
        Quaternion rotation = body.Skel->Transform.Rotation;
        return rotation;
    }

    private static Vector3 FaceOf(FakeCharacter body) => Vector3.Normalize(Vector3.Transform(Gaze.HeadForward(body.Now("j_kao", 0).Rot), Facing(body)));

    private static Vector3 EyesOf(FakeCharacter body) => (body.WorldNow("j_f_eye_l") + body.WorldNow("j_f_eye_r")) * 0.5f;

    private static void GazeOnASkeleton(T t)
    {
        using var user = Body(Vector3.Zero, 0f);
        using var friend = Body(new Vector3(0.9f, 0f, 1.6f), 180f);
        var world = new World();
        var mine = world.Add(user, "Aria");
        var theirs = world.Add(friend, "Lina");
        mine.IsLocal = true;
        mine.Setup.Hands = [];
        theirs.Setup.Hands = [];
        theirs.Kin = Kin.Pair;

        world.Run(60);
        t.Check("companions, gaze: a companion that is not set to look at the user keeps its head as the animation has it", friend.PoseIsUntouched(out _) && user.PoseIsUntouched(out _));

        theirs.GazeAtLocal = true;
        var before = FaceOf(friend);
        var worst = 0f;
        var last = before;
        for (var i = 0; i < 180; i++)
        {
            world.Frame();
            var now = FaceOf(friend);
            worst = MathF.Max(worst, Angle(last, now) * 60f);
            last = now;
        }

        var toUser = Vector3.Normalize(EyesOf(user) - EyesOf(friend));
        var facing = Vector3.Transform(Vector3.UnitZ, Facing(friend));
        var asked = Angle(facing, toUser);
        var off = Angle(FaceOf(friend), toUser);
        t.Check($"companions, gaze: set to look at the user, it turns its head toward their eyes, {asked:F0} degrees to one side ({off:F2} degrees off)", asked is > 15f and < 60f && off < 2.5f);
        t.Check($"companions, gaze: smoothly ({worst:F0} degrees a second at most)", worst <= Gaze.Fastest / Degrees + 2f);
        t.Check("companions, gaze: the user's own character is not turned by it", user.PoseIsUntouched(out _));
        t.Check("companions, gaze: its face and eyes went with its head", Vector3.Distance(friend.WorldNow("j_f_face"), friend.World(friend.Rest("j_f_face").Pos)) > 0.01f
                                                                           && MathF.Abs(Vector3.Distance(friend.Now("j_f_eye_l").Pos, friend.Now("j_kao", 0).Pos) - Vector3.Distance(friend.Rest("j_f_eye_l").Pos, friend.Rest("j_kao").Pos)) < 1e-3f);
        t.Check("companions, gaze: its shoulders stayed where they were, for a turn this small", Vector3.Distance(friend.Now("j_ude_a_l").Pos, friend.Rest("j_ude_a_l").Pos) < 1e-4f);
        t.Check("companions, gaze: the log is told once that it looks, and which way", world.Notes.Count(note => note.Contains("turns its head toward you")) == 1);

        user.Place(new Vector3(2.4f, 0f, 1.45f), 0f, 1f);
        world.Run(180);
        toUser = Vector3.Normalize(EyesOf(user) - EyesOf(friend));
        asked = Angle(facing, toUser);
        var faceOff = Angle(FaceOf(friend), toUser);
        var eyeRot = friend.Now("j_f_eye_l").Rot;
        var headRot = friend.Now("j_kao", 0).Rot;
        var eyesTurned = Angle(Vector3.Transform(Vector3.UnitZ, eyeRot), Vector3.Transform(Vector3.UnitZ, headRot * Quaternion.Conjugate(HeadRest)));
        t.Check($"companions, gaze: with the user far to its side ({asked:F0} degrees) its face goes as far as a neck does ({asked - faceOff:F0} degrees)", asked > 85f && asked - faceOff is > 60f and < 82f);
        t.Check("companions, gaze: its shoulders come round a little", Vector3.Distance(friend.Now("j_ude_a_l").Pos, friend.Rest("j_ude_a_l").Pos) > 0.01f);
        t.Check($"companions, gaze: and its eyes turn in its head ({eyesTurned:F1} degrees)", eyesTurned is > 5f and < 21f);

        world.Enabled = false;
        world.Run(180);
        t.Check("companions, gaze: with Entwine switched off its head is the animation's own again", friend.PoseIsUntouched(out _));
        world.Enabled = true;
        world.Run(120);
        t.Check("companions, gaze: and switched on it looks again", Angle(FaceOf(friend), toUser) < asked - 50f);

        // In an animation of the tab it looks just the same.
        theirs.Animated = true;
        world.Run(180);
        t.Check("companions, gaze: in an animation it looks too", Angle(FaceOf(friend), toUser) < asked - 50f);
        theirs.Animated = false;

        theirs.GazeAtLocal = false;
        world.Run(180);
        t.Check("companions, gaze: no longer set to look, its head is the animation's own again", friend.PoseIsUntouched(out _) && theirs.Gaze.Weight == 0f);
        t.Check("companions, gaze: and the log is told once that it looks ahead again", world.Notes.Count(note => note.Contains("looks where its animation has it look again")) >= 1);

        theirs.GazeAtLocal = true;
        world.Away.Add(user);
        world.Run(120);
        t.Check("companions, gaze: with the user's own character not drawn, there is nobody to look at", friend.PoseIsUntouched(out _));
        world.Away.Remove(user);

        using var plain = Body(new Vector3(-0.9f, 0f, 1.6f), 180f, eyes: false);
        var other = world.Add(plain, "Tali");
        other.Setup.Hands = [];
        other.GazeAtLocal = true;
        user.Place(Vector3.Zero, 0f, 1f);
        world.Run(180);
        var plainEyes = plain.World(plain.Now("j_kao", 0).Pos + Gaze.HeadUp(plain.Now("j_kao", 0).Rot) * 0.075f + Gaze.HeadForward(plain.Now("j_kao", 0).Rot) * 0.07f);
        t.Check("companions, gaze: a body without eye bones looks with its head alone", Angle(FaceOf(plain), Vector3.Normalize(EyesOf(user) - plainEyes)) < 3f);
        t.Check("companions, gaze: and the log says its eyes stay", world.Notes.Any(note => note.StartsWith("Tali turns its head", StringComparison.Ordinal) && note.Contains("no eye bones")));

        world.Away.Add(friend);
        world.Run(30);
        world.Away.Remove(friend);
        world.Frame();
        t.Check("companions, gaze: drawn again after being away, it does not snap to the user in its first frame", Angle(FaceOf(friend), Vector3.Transform(Vector3.UnitZ, Facing(friend))) < 8f);
    }

    /// <summary> In an animation of the tab whoever plays it looks at whom they target, as the game does it. </summary>
    private static void GazeInAnAnimation(T t)
    {
        using var user = Body(Vector3.Zero, 0f);
        using var friend = Body(new Vector3(0.7f, 0f, 1.6f), 180f);
        var world = new World();
        var mine = world.Add(user, "Aria");
        var theirs = world.Add(friend, "Lina");
        mine.IsLocal = true;
        (mine.Setup.Hands, theirs.Setup.Hands) = ([], []);
        var there = EyesOf(friend);
        (mine.LookAt, mine.LookWho) = (there, theirs);
        world.Run(120);
        t.Check("target, gaze: with no animation of the tab the head stays the game's own", user.PoseIsUntouched(out _));
        mine.Animated = true;
        world.Run(180);
        var off = Angle(FaceOf(user), Vector3.Normalize(EyesOf(friend) - EyesOf(user)));
        t.Check($"target, gaze: in one the user looks at whom they target, in the eyes ({off:F2} degrees off), and that one stays as they are", off < 2.5f && friend.PoseIsUntouched(out _));
        friend.Place(new Vector3(-0.9f, 0f, 1.5f), 180f, 1f);
        world.Run(180);
        off = Angle(FaceOf(user), Vector3.Normalize(EyesOf(friend) - EyesOf(user)));
        t.Check($"target, gaze: also as they move ({off:F2} degrees off)", off < 2.5f);
        (mine.LookAt, mine.LookWho) = (new Vector3(0.6f, 1.4f, 2f), null);
        world.Run(180);
        off = Angle(FaceOf(user), Vector3.Normalize(new Vector3(0.6f, 1.4f, 2f) - EyesOf(user)));
        t.Check($"target, gaze: at somebody who is not in the scene, by where they stand ({off:F2} degrees off)", off < 2.5f);
        mine.LookAt = new Vector3(0f, 1.4f, -3f);
        world.Run(180);
        t.Check("target, gaze: not at somebody behind", user.PoseIsUntouched(out _));
        mine.LookAt = null;
        world.Run(180);
        t.Check("target, gaze: and with no target the head is the animation's own", user.PoseIsUntouched(out _) && mine.Gaze.Weight == 0f);
    }

    private static EmoteAnimation A(ushort id, string key, bool pause = false) => new(id, key, pause);

    private static EmoteAnimation[] Row(params EmoteAnimation[] animations)
    {
        var row = new EmoteAnimation[7];
        for (var i = 0; i < row.Length; i++)
            row[i] = i < animations.Length ? animations[i] : new EmoteAnimation(0, string.Empty, false);
        return row;
    }

    /// <summary> The rows of the game's Emote sheet that have to do with poses, as they stand in game version 2026.11.25.0000.0000, and a few emotes beside them. </summary>
    internal static EmoteBook SheetBook() => EmoteBook.Build(
    [
        new EmoteEntry(13, "Doze", true, 0, Row(A(703, "emote/doze"), default, A(657, "emote/j_doze"), A(646, "emote/s_doze"), A(679, "emote/u_doze"))),
        new EmoteEntry(16, "Wave", true, 0, Row(A(706, "emote/goodbye_st"), default, A(663, "emote/j_goodbye_st"), A(652, "emote/s_goodbye_st"), A(681, "emote/u_goodbye_st"))),
        new EmoteEntry(45, "Pose", true, 0, Row(A(722, "emote/posing"))),
        new EmoteEntry(50, "Sit", true, 2, Row(A(643, "emote/sit", true), A(642, "event_base/event_base_chair_start"), default, A(643, "emote/sit", true))),
        new EmoteEntry(51, "Stand Up", false, 2, Row(A(644, "event_base/event_base_chair_end"), default, default, A(644, "event_base/event_base_chair_end"))),
        new EmoteEntry(52, "Sit on Ground", true, 1, Row(A(654, "emote/jmn", true), A(653, "event_base/event_base_ground_start"), A(654, "emote/jmn", true))),
        new EmoteEntry(53, "Stand Up", false, 1, Row(A(655, "event_base/event_base_ground_end"), default, A(655, "event_base/event_base_ground_end"))),
        new EmoteEntry(88, "Sleep", false, 3, Row(A(585, "emote/bed_liedown_loop", true), A(584, "emote/bed_liedown_start"), default, default, default, A(585, "emote/bed_liedown_loop", true))),
        new EmoteEntry(89, string.Empty, false, 3, Row(A(586, "emote/bed_liedown_end"), default, default, default, default, A(586, "emote/bed_liedown_end"))),
        new EmoteEntry(90, "Change Pose", true, 0, Row()),
        new EmoteEntry(91, string.Empty, false, 0, Row(A(3124, "emote/pose01_loop", true), A(3123, "emote/pose01_start"))),
        new EmoteEntry(92, string.Empty, false, 0, Row(A(3126, "emote/pose02_loop", true), A(3125, "emote/pose02_start"))),
        new EmoteEntry(93, string.Empty, false, 0, Row(A(3128, "emote/b_pose01_loop", true), A(3127, "emote/b_pose01_start"))),
        new EmoteEntry(95, string.Empty, false, 2, Row(A(3132, "emote/s_pose01_loop", true), A(3131, "emote/s_pose01_start"), default, A(3132, "emote/s_pose01_loop", true))),
        new EmoteEntry(96, string.Empty, false, 2, Row(A(3134, "emote/s_pose02_loop", true), A(3133, "emote/s_pose02_start"), default, A(3134, "emote/s_pose02_loop", true))),
        new EmoteEntry(97, string.Empty, false, 1, Row(A(3136, "emote/j_pose01_loop", true), A(3135, "emote/j_pose01_start"), A(3136, "emote/j_pose01_loop", true))),
        new EmoteEntry(98, string.Empty, false, 1, Row(A(3138, "emote/j_pose02_loop", true), A(3137, "emote/j_pose02_start"), A(3138, "emote/j_pose02_loop", true))),
        new EmoteEntry(99, string.Empty, false, 3, Row(A(3140, "emote/l_pose02_loop", true), A(3139, "emote/l_pose02_start"), default, default, default, A(3140, "emote/l_pose02_loop", true))),
        new EmoteEntry(100, string.Empty, false, 3, Row(A(3142, "emote/l_pose01_loop", true), A(3141, "emote/l_pose01_start"), default, default, default, A(3142, "emote/l_pose01_loop", true))),
        new EmoteEntry(101, "Step Dance", true, 4, Row(A(570, "emote/dance_male_loop", true), A(569, "emote/dance_male_start"))),
        new EmoteEntry(107, string.Empty, false, 0, Row(A(3182, "emote/pose03_loop", true), A(3181, "emote/pose03_start"))),
        new EmoteEntry(108, string.Empty, false, 0, Row(A(3184, "emote/pose04_loop", true), A(3183, "emote/pose04_start"))),
        new EmoteEntry(117, string.Empty, false, 1, Row(A(3771, "emote/j_pose03_loop", true), A(3770, "emote/j_pose03_start"), A(3771, "emote/j_pose03_loop", true))),
        new EmoteEntry(218, "Change Pose", false, 0, Row(A(7405, "emote/pose05_loop", true), A(7404, "emote/pose05_start"))),
        new EmoteEntry(219, "Change Pose", false, 0, Row(A(7407, "emote/pose06_loop", true), A(7406, "emote/pose06_start"))),
        new EmoteEntry(243, string.Empty, false, 0, Row(A(8063, "ornament_sp/m6001/onm_pose01_loop", true), A(8062, "ornament_sp/m6001/onm_pose01_start"))),
        new EmoteEntry(254, string.Empty, false, 2, Row(A(8002, "emote/s_pose03_loop", true), A(8001, "emote/s_pose03_start"), default, A(8002, "emote/s_pose03_loop", true))),
        new EmoteEntry(255, string.Empty, false, 2, Row(A(8004, "emote/s_pose04_loop", true), A(8003, "emote/s_pose04_start"), default, A(8004, "emote/s_pose04_loop", true))),
    ]);

    private static void Poses(T t)
    {
        var book = SheetBook();
        var groups = string.Join("; ", book.Poses.Select(group => $"{group.Title} 1-{group.Poses.Count}"));
        t.Check($"companions, poses: the game's sheet gives standing, sitting on a chair, sitting on the ground and sleeping, each with its numbers ({groups})",
            groups == "Stand pose 1-7; Sit (chair) 1-5; Ground sit 1-4; Sleep (doze) 1-3");

        var ground = book.Poses.First(group => group.Kind == PoseKind.Ground).Poses;
        t.Check("companions, poses: ground sit 1 to 4, by name, in the game's own order",
            string.Join(",", ground.Select(pose => pose.Name)) == "Ground sit 1,Ground sit 2,Ground sit 3,Ground sit 4"
            && string.Join(",", ground.Select(pose => pose.Main)) == "654,3136,3138,3771" && string.Join(",", ground.Select(pose => pose.Intro)) == "653,3135,3137,3770");
        t.Check("companions, poses: each loops, stays put, and has the animation of getting up from the ground", ground.All(pose => pose is { Loops: true, Holds: true, Outro: 655, Pose: PoseKind.Ground }));

        var chair = book.Poses.First(group => group.Kind == PoseKind.Chair).Poses;
        t.Check("companions, poses: sitting as on a chair 1 to 5", string.Join(",", chair.Select(pose => pose.Main)) == "643,3132,3134,8002,8004" && chair.All(pose => pose is { Holds: true, Outro: 644 }) && chair[0].Intro == 642);

        var sleep = book.Poses.First(group => group.Kind == PoseKind.Sleep).Poses;
        t.Check("companions, poses: sleeping 1 to 3, in the order of their names in the game and not of their rows",
            string.Join(",", sleep.Select(pose => pose.Main)) == "585,3142,3140" && sleep.All(pose => pose is { Holds: true, Outro: 586 }) && sleep[0].Intro == 584);

        var stand = book.Poses.First(group => group.Kind == PoseKind.Stand).Poses;
        t.Check("companions, poses: ways of standing 1 to 7, the first the plain one, which is standing up",
            string.Join(",", stand.Select(pose => pose.Main)) == "0,3124,3126,3182,3184,7405,7407" && stand[0] is { StandsUp: true, Loops: false, Holds: false, Id: EmoteBook.StandPlain });
        t.Check("companions, poses: a way of standing loops and does not keep it from walking off", stand.Skip(1).All(pose => pose is { Loops: true, Holds: false, StandsUp: false, Outro: 0 }));

        t.Check("companions, poses: the emotes to pick are the emotes, without the two that are poses",
            string.Join(",", book.Choices.Select(choice => choice.Name)) == "Doze,Pose,Step Dance,Wave");
        t.Check("companions, poses: a battle stance, a pose with a parasol, and getting up are none to pick",
            !book.TryGet(93, out _) && !book.TryGet(243, out _) && !book.TryGet(51, out _) && !book.TryGet(53, out _) && !book.TryGet(89, out _) && !book.TryGet(90, out _));
        t.Check("companions, poses: a pose saved by its row is found again", book.TryGet(52, out var saved) && saved.Name == "Ground sit 1" && book.TryGet(EmoteBook.StandPlain, out var plain) && plain.Name == "Stand pose 1");
        t.Check("companions, poses: a pose is known by its loop and by what leads into it", book.ByAnimation(3136, out var byLoop) && byLoop.Name == "Ground sit 2" && book.ByAnimation(3135, out var byStart) && byStart.Id == byLoop.Id);
        t.Check("companions, poses: getting up is nothing a companion plays by itself", !book.ByAnimation(655, out _) && !book.ByAnimation(644, out _) && !book.ByAnimation(586, out _));

        t.Check("companions, poses: by the game's names: sit, s_pose, jmn, j_pose, bed_liedown, l_pose, pose",
            EmoteBook.PoseOf("emote/sit", out var n1) == PoseKind.Chair && n1 == 1 && EmoteBook.PoseOf("emote/s_pose04_loop", out var n2) == PoseKind.Chair && n2 == 5
            && EmoteBook.PoseOf("emote/jmn", out var n3) == PoseKind.Ground && n3 == 1 && EmoteBook.PoseOf("emote/j_pose03_loop", out var n4) == PoseKind.Ground && n4 == 4
            && EmoteBook.PoseOf("emote/bed_liedown_loop", out var n5) == PoseKind.Sleep && n5 == 1 && EmoteBook.PoseOf("emote/l_pose02_loop", out var n6) == PoseKind.Sleep && n6 == 3
            && EmoteBook.PoseOf("emote/pose06_loop", out var n7) == PoseKind.Stand && n7 == 7);
        t.Check("companions, poses: and nothing else is one",
            EmoteBook.PoseOf("emote/b_pose01_loop", out _) == PoseKind.None && EmoteBook.PoseOf("emote/pose01_start", out _) == PoseKind.None && EmoteBook.PoseOf("emote/pose01_center_loop", out _) == PoseKind.None
            && EmoteBook.PoseOf("emote/posing", out _) == PoseKind.None && EmoteBook.PoseOf("ornament_sp/m6001/onm_pose01_loop", out _) == PoseKind.None && EmoteBook.PoseOf("emote/pose_loop", out _) == PoseKind.None
            && EmoteBook.PoseOf(null, out _) == PoseKind.None && EmoteBook.PoseOf(string.Empty, out _) == PoseKind.None && EmoteBook.PoseOf("emote/dance_male_loop", out _) == PoseKind.None);

        t.Check("companions, poses: with no sheet there are none", EmoteBook.Empty.Poses.Count == 0 && !EmoteBook.Empty.TryGet(EmoteBook.StandPlain, out _));
        var bare = EmoteBook.Build([new EmoteEntry(16, "Wave", true, 0, Row(A(706, "emote/goodbye_st")))]);
        t.Check("companions, poses: a sheet without poses gives no group, not even for standing", bare.Poses.Count == 0 && bare.Choices.Count == 1);
    }

    private static void MirrorPoses(T t)
    {
        var book = SheetBook();
        var mirror = new EmoteMirror();
        EmoteSeen Loop(ushort id) => new(EmoteKind.Loop, "x", id, 0);

        mirror.Step(book, Loop(653), out var play);
        t.Check("companions, poses: the user sits down on the ground and the companion is to sit down", play is { Name: "Ground sit 1", Holds: true });
        mirror.Step(book, Loop(654), out play);
        t.Check("companions, poses: seated, nothing begins anew", play == null);
        mirror.Step(book, Loop(3135), out play);
        t.Check("companions, poses: the user changes pose and the companion changes with them", play is { Name: "Ground sit 2", Intro: 3135 });
        mirror.Step(book, Loop(3136), out play);
        t.Check("companions, poses: once, not again in the pose's own loop", play == null);
        mirror.Step(book, Loop(3770), out play);
        t.Check("companions, poses: and again with the next change", play is { Name: "Ground sit 4" });
        var stop = mirror.Step(book, Loop(655), out play);
        t.Check("companions, poses: the user gets up and the companion is to stop sitting", stop && play == null);

        mirror.Step(book, Loop(3123), out play);
        t.Check("companions, poses: the user changes the way they stand and the companion stands so too", play is { Name: "Stand pose 2", Holds: false });
        mirror.Step(book, Loop(7404), out play);
        t.Check("companions, poses: and through the next", play is { Name: "Stand pose 6" });
        stop = mirror.Step(book, default, out play);
        t.Check("companions, poses: back to the plain way of standing, the companion's pose ends", stop && play == null);

        mirror.Step(book, Loop(642), out play);
        t.Check("companions, poses: the user sits on a chair and the companion sits where it is", play is { Name: "Sit (chair) 1", Outro: 644 });
        mirror.Step(book, Loop(8001), out play);
        t.Check("companions, poses: and changes pose on it with them", play is { Name: "Sit (chair) 4" });
        mirror.Step(book, default, out _);
        mirror.Step(book, Loop(584), out play);
        t.Check("companions, poses: the user lies down to sleep and so does the companion", play is { Name: "Sleep (doze) 1", Pose: PoseKind.Sleep });
    }

    private static void StandsIn(T t)
    {
        var book = SheetBook();
        EmoteSeen Once(ushort id) => new(EmoteKind.Once, "x", id, 0);
        EmoteSeen Loop(ushort id) => new(EmoteKind.Loop, "x", id, 0);
        book.TryGet(101, out var dance);
        book.TryGet(16, out var wave);

        var stand = new StandIn();
        var step = stand.Step(true, true, null, book, default);
        t.Check("companions, stand-in: while the user plays nothing, the companion is not in their place", !stand.Active && !step.Began && !step.Ended);
        step = stand.Step(true, true, null, book, Once(706));
        t.Check("companions, stand-in: the frame the user's emote begins, it is put in their place", stand.Active && step.Began && !step.Ended);
        t.Check("companions, stand-in: what it copies is started by the copying, not a second time", step.Play == null);
        var again = false;
        for (var i = 0; i < 120; i++)
        {
            step = stand.Step(true, true, null, book, Once(706));
            again |= step.Began || step.Ended || !stand.Active;
        }

        t.Check("companions, stand-in: it stays there while the emote lasts, and is not put there anew every frame", !again);
        step = stand.Step(true, true, null, book, default);
        t.Check("companions, stand-in: when the user's emote is over it steps out again", !stand.Active && step.Ended && !step.Began);
        t.Check("companions, stand-in: once", !stand.Step(true, true, null, book, default).Ended);
        step = stand.Step(true, true, null, book, Once(706));
        t.Check("companions, stand-in: a second emote puts it there again", step.Began && stand.Active);
        stand.Step(true, true, null, book, default);

        step = stand.Step(true, true, null, book, Loop(569));
        t.Check("companions, stand-in: a dance puts it there from its lead-in on", step.Began);
        step = stand.Step(true, true, null, book, Loop(570));
        t.Check("companions, stand-in: going into the dance's loop begins nothing anew", !step.Began && stand.Active);
        step = stand.Step(true, true, null, book, Once(706));
        t.Check("companions, stand-in: a wave on top of the dance begins with the user's", step.Began && stand.Active);
        step = stand.Step(true, true, null, book, Loop(570));
        t.Check("companions, stand-in: back in the dance, the dance is not begun anew, which would put it out of step", !step.Began && !step.Ended && stand.Active);
        step = stand.Step(true, true, null, book, Loop(700));
        t.Check("companions, stand-in: something the companion cannot play ends it", step.Ended && !stand.Active);

        stand = new StandIn();
        step = stand.Step(true, true, null, book, Loop(653));
        t.Check("companions, stand-in: the user sits down on the ground and the companion is in their place", step.Began && stand.Active);
        step = stand.Step(true, true, null, book, Loop(3135));
        t.Check("companions, stand-in: a change of pose begins anew, with the user's", step.Began && stand.Active);
        step = stand.Step(true, true, null, book, Loop(655));
        t.Check("companions, stand-in: getting up ends it", step.Ended && !stand.Active);
        step = stand.Step(true, true, null, book, Loop(3124));
        t.Check("companions, stand-in: a way of standing never puts it in the user's place: a character keeps that for as long as it stands", !step.Began && !stand.Active);
        step = stand.Step(true, true, null, book, Loop(642));
        t.Check("companions, stand-in: a chair does", step.Began);
        step = stand.Step(true, true, null, book, Loop(584));
        t.Check("companions, stand-in: and lying down does", step.Began && stand.Active);
        stand.Reset();

        stand = new StandIn();
        step = stand.Step(true, false, dance, book, Once(706));
        t.Check("companions, stand-in: not copying, it plays the emote picked for it, begun with the user's", step.Began && step.Play is { Id: 101 } && stand.Active);
        step = stand.Step(true, false, dance, book, Once(706));
        t.Check("companions, stand-in: begun once, not every frame", !step.Began && step.Play == null);
        step = stand.Step(true, false, dance, book, default);
        t.Check("companions, stand-in: and it ends with the user's emote", step.Ended && !stand.Active);
        step = stand.Step(true, false, wave, book, Loop(653));
        t.Check("companions, stand-in: also while the user sits down", step.Began && step.Play is { Id: 16 });
        stand.Reset();

        step = stand.Step(false, true, null, book, Once(706));
        t.Check("companions, stand-in: switched off, never", !step.Began && !stand.Active);
        step = stand.Step(true, false, null, book, Once(706));
        t.Check("companions, stand-in: neither copying nor with an emote picked, never", !step.Began && !stand.Active);
        book.TryGet(EmoteBook.StandPlain, out var plain);
        step = stand.Step(true, false, plain, book, Once(706));
        t.Check("companions, stand-in: \"stand\" picked is nothing to play there", !step.Began && !stand.Active);

        stand.Step(true, true, null, book, Loop(570));
        step = stand.Step(false, true, null, book, Loop(570));
        t.Check("companions, stand-in: switched off while it stands in the user, it steps out", step.Ended && !stand.Active);

        stand = new StandIn();
        stand.Step(true, false, dance, book, Loop(653));
        var through = true;
        for (var i = 0; i < 25; i++)
        {
            step = stand.Step(true, false, dance, book, Loop(653), rebuilding: true);
            through &= !step.Began && !step.Ended && step.Play == null && stand.Active;
        }

        step = stand.Step(true, false, dance, book, Loop(653));
        t.Check("companions, stand-in: its body made anew while it stands in the user (a redraw), it stays there and plays on: nothing ends, nothing begins anew",
            through && !step.Began && !step.Ended && step.Play == null && stand.Active);

        stand.Step(true, false, dance, book, default, rebuilding: true);
        var still = stand.Active;
        step = stand.Step(true, false, dance, book, default);
        t.Check("companions, stand-in: the user's emote over meanwhile, it steps out once its body is back", still && step.Ended && !stand.Active);
    }

    /// <summary> Being put in the user's place, held there, and stepping back out: the part of it that is plain steering. </summary>
    private static void StandsInPlace(T t)
    {
        var steer = new Steering();
        steer.Place(new Vector3(3f, 0f, 4f), 1f);
        var exact = true;
        var random = new Random(7);
        for (var i = 0; i < 200; i++)
        {
            var user = new Vector3((float)(random.NextDouble() * 400 - 200), (float)(random.NextDouble() * 60 - 30), (float)(random.NextDouble() * 400 - 200));
            var facing = (float)(random.NextDouble() * 2 - 1) * MathF.PI;
            steer.Place(user, facing);
            exact &= steer.Position == user && steer.Facing == facing && steer.Speed == 0f && steer.Gait == Gait.Idle && steer.Arrived;
        }

        t.Check("companions, stand-in: put in the user's place it is there exactly, facing exactly the same way, at the same height, standing still", exact);
        steer.Place(new Vector3(1f, 2f, 3f), MathF.PI);
        t.Check("companions, stand-in: also for a user who faces straight back", steer.Facing == MathF.PI);
        steer.Place(new Vector3(1f, 2f, 3f), -MathF.PI);
        t.Check("companions, stand-in: either way round", steer.Facing == -MathF.PI);

        var seat = new Vector3(1.25f, 2.4f, 3.1f);
        steer.Place(seat, 0.5f);
        t.Check("companions, stand-in: when the user's place changes during the emote it is in the new one at once", steer.Position == seat && steer.Facing == 0.5f);

        var userAt = seat;
        var spot = FollowSpots.Spot(userAt, 0.5f, 0);
        steer.Rouse();
        var teleports = 0;
        var nearestAfterLeaving = float.MaxValue;
        var left = false;
        for (var i = 0; i < 600 && !(steer.Arrived && i > 5); i++)
        {
            steer.Follow(spot, userAt, 0.5f, Frame);
            teleports += steer.Teleported ? 1 : 0;
            var apart = Vector3.Distance(steer.Position with { Y = userAt.Y }, userAt);
            left |= apart > 0.6f;
            if (left)
                nearestAfterLeaving = MathF.Min(nearestAfterLeaving, apart);
        }

        var away = Vector3.Distance(steer.Position with { Y = spot.Y }, spot);
        t.Check($"companions, stand-in: when the emote is over it walks back out to its spot ({away * 100f:F0} cm from it)", steer.Arrived && away <= Steering.ArriveWithin + 0.01f && teleports == 0);
        t.Check($"companions, stand-in: and once out of the user it does not go back through them ({nearestAfterLeaving:F2} m)", nearestAfterLeaving > 0.55f);

        var stood = new Vector3(6f, 0f, -2f);
        steer.Place(new Vector3(0f, 0f, 0f), 0f);
        steer.Rouse();
        for (var i = 0; i < 900 && !(steer.Arrived && i > 5); i++)
            steer.Follow(stood, Vector3.Zero, steer.Facing, Frame);
        t.Check("companions, stand-in: one that stays walks back to where it stood before", steer.Arrived && Vector3.Distance(steer.Position, stood) <= Steering.ArriveWithin + 0.01f);
        var before = steer.Position;
        for (var i = 0; i < 120; i++)
            steer.Stay(Frame);
        t.Check($"companions, stand-in: and comes to a stand there ({Vector3.Distance(steer.Position, before) * 100f:F1} cm on)", Vector3.Distance(steer.Position, before) < 0.05f && steer.Gait == Gait.Idle && steer.Speed == 0f);
    }

    private static void Settings(T t)
    {
        t.Check("companions, targeting: a companion's id is the one the game gave it in the log (object #201 is 2000000C9)", CompanionTargets.IdOf(201) == 0x2000000C9 && CompanionTargets.IdOf(203) == 0x2000000CB);
        t.Check("companions, targeting: no player's id and not \"nobody\" is taken for a companion's", CompanionTargets.IdOf(201) != 201 && CompanionTargets.IdOf(201) != CompanionTargets.Nobody && CompanionTargets.IdOf(201) != 0x100000C9);
        t.Check("companions, targeting: it can be targeted when wanted and guarded", CompanionTargets.Allowed(true, true, false, false, false, false));
        t.Check("companions, targeting: never without its guards, when switched off, in a fight, a duty, PvP, GPose or a cutscene",
            !CompanionTargets.Allowed(true, false, false, false, false, false) && !CompanionTargets.Allowed(false, true, false, false, false, false)
            && !CompanionTargets.Allowed(true, true, true, false, false, false) && !CompanionTargets.Allowed(true, true, false, true, false, false)
            && !CompanionTargets.Allowed(true, true, false, false, true, false) && !CompanionTargets.Allowed(true, true, false, false, false, true));

        var fresh = new CompanionConfig();
        t.Check("companions, settings: a new companion looks at the user, and does not stand in them", fresh is { LooksAtMe: CompanionGaze.Always, StandsInMe: false });

        var odd = new CompanionConfig { Name = "Mira Sol", LooksAtMe = (CompanionGaze)9, StandsInMe = true };
        var kept = CompanionConfig.SanitizeAll([odd]);
        t.Check("companions, settings: a choice that is none becomes the usual one, a switch stays as it was set", kept.Count == 1 && kept[0] is { LooksAtMe: CompanionGaze.Always, StandsInMe: true });
        var older = CompanionConfig.SanitizeAll([new CompanionConfig { Name = "Mira Sol", LooksAtMe = CompanionGaze.WhenTargeted }]);
        t.Check("companions, settings: \"while I target it\" from before becomes on", older[0].LooksAtMe == CompanionGaze.Always);
        var always = CompanionConfig.SanitizeAll([new CompanionConfig { Name = "Mira Sol", LooksAtMe = CompanionGaze.Always }, new CompanionConfig { Name = "Nym Tavi", LooksAtMe = CompanionGaze.Never }]);
        t.Check("companions, settings: \"always\" and \"never\" stay as chosen", always[0].LooksAtMe == CompanionGaze.Always && always[1].LooksAtMe == CompanionGaze.Never);
    }
}
