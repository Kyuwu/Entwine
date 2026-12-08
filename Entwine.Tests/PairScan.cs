using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Scout scan (0.18 report "still trying weird hand holds", "breaking arms"): which pairs of hands two bodies take,
/// whether a held hand ends up across its own body or behind its own back, and how often holds come and go. Every
/// hand of both bodies is enabled, as in the game; only holding hands (no hugs, no reaching out to places). The first
/// body ("A", the user) is local; the second ("B") is a pair or the user's companion. Run with "pairscan [word]
/// [fps=30,60,144] [grab=0.2,0.6] [trace]".
/// </summary>
internal static class PairScan
{
    private const float Deg = MathF.PI / 180f;

    internal sealed class Scene
    {
        public string Name = string.Empty;
        public float Seconds = 20f;
        public float ScaleB = 1f;

        /// <summary> Above zero: B is seated, this much lower. </summary>
        public float SeatDrop;

        /// <summary> B walks hand in hand with A ("Holds my hand when walking"): <see cref="LinkEngine.WalkHolds"/> applies. </summary>
        public bool HandInHand;

        /// <summary> Walking hand in hand, which side of A the host walks B on, as it tells the engine (<see cref="Member.HandInHandSide"/>): 1 right, -1 left, 0 not said. </summary>
        public int Side;

        /// <summary> Where B starts and how it faces, for the first frame. </summary>
        public Vector3 StartB;
        public float YawB;

        public Action<Stage, float> Move = (_, _) => { };
    }

    internal sealed class Stage : IDisposable
    {
        public World World = null!;
        public FakeCharacter One = null!, Two = null!;
        public Member A = null!, B = null!;
        public readonly Dictionary<string, ArmMover> Arms = new();
        public float Fps, ScaleB, Dt;

        // For scenes that steer B as the companion does.
        public Steering? Steer;
        public Vector3 User;
        public float Heading, UserSpeed;

        public ArmMover Arm(FakeCharacter body, string side)
        {
            var key = (ReferenceEquals(body, One) ? "1" : "2") + side;
            if (!Arms.TryGetValue(key, out var arm))
                Arms[key] = arm = new ArmMover(body, side);
            return arm;
        }

        public void Dispose()
        {
            One.Dispose();
            Two.Dispose();
        }
    }

    // ---- arm motions ----

    private static (float, float, float, float, float) IdleArm(float s, float seed)
        => (3f * MathF.Sin(s * 1.3f + seed), 2f + 2f * MathF.Sin(s * 0.9f + seed), 6f + 4f * MathF.Sin(s * 1.1f + 1f + seed), 5f * MathF.Sin(s * 0.7f + seed), 3f * MathF.Sin(s * 1.9f + seed));

    /// <summary> Walking: the arm swings forward and back from the shoulder (as TwistTests.Swing). </summary>
    private static (float, float, float, float, float) WalkArm(float phase, float amp = 1f)
    {
        var swing = MathF.Sin(phase);
        return (28f * amp * swing, 4f, 12f + 10f * swing, 12f * swing, 0f);
    }

    /// <summary> Running: bent elbows, a wider swing. </summary>
    private static (float, float, float, float, float) RunArm(float phase, float amp = 1f)
    {
        var swing = MathF.Sin(phase);
        return (38f * amp * swing, 8f, 70f + 15f * swing, 10f * swing, 0f);
    }

    private static (float, float, float, float, float) Mix((float, float, float, float, float) a, (float, float, float, float, float) b, float t)
        => (a.Item1 + (b.Item1 - a.Item1) * t, a.Item2 + (b.Item2 - a.Item2) * t, a.Item3 + (b.Item3 - a.Item3) * t, a.Item4 + (b.Item4 - a.Item4) * t, a.Item5 + (b.Item5 - a.Item5) * t);

    /// <summary> Both arms of a body for a gait given by speed (0 idle, 2.4 walk, 6 run); <paramref name="cycle"/> is the walk cycle's phase. </summary>
    private static void Gait(Stage stage, FakeCharacter body, float s, float speed, float cycle, float seed, float amp = 1f)
    {
        var walk = Math.Clamp(speed / Steering.WalkSpeed, 0f, 1f);
        var run = Math.Clamp((speed - Steering.WalkSpeed) / (Steering.RunSpeed - Steering.WalkSpeed), 0f, 1f);
        foreach (var side in new[] { "r", "l" })
        {
            var phase = cycle + (side == "r" ? 0f : MathF.PI);
            var pose = Mix(Mix(IdleArm(s, seed + (side == "r" ? 0f : 2f)), WalkArm(phase, amp), walk), RunArm(phase, amp), run);
            stage.Arm(body, side).Pose(pose.Item1, pose.Item2, pose.Item3, pose.Item4, pose.Item5);
        }
    }

    private static Vector3 Forward(float heading) => new(MathF.Sin(heading), 0f, MathF.Cos(heading));

    /// <summary> Toward the body's own right, for a body heading this way. </summary>
    private static Vector3 RightOf(float heading) => new(-MathF.Cos(heading), 0f, MathF.Sin(heading));

    // ---- the scenes ----

    /// <summary>
    /// Two side by side, B on A's right (or left for a negative <paramref name="lateral"/>), <paramref name="ahead"/>
    /// metres ahead of A, turned <paramref name="turnIn"/> degrees toward A. Motion: still, walk, run, turn (walk round
    /// a circle with B outside) or turnin (B inside).
    /// </summary>
    private static string N(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static Scene Beside(string motion, float lateral, float ahead = 0f, float turnIn = 0f, float scaleB = 1f, float stepRate = 1.07f, float stepPhase = 1.5f, bool handInHand = false, float amp = 1f)
    {
        var name = N($"beside {motion}, B {(lateral > 0f ? "right" : "left")} {MathF.Abs(lateral) * 100f:F0} cm")
                   + (ahead != 0f ? N($", B {(ahead > 0 ? "ahead" : "behind")} {MathF.Abs(ahead) * 100f:F0}") : string.Empty)
                   + (turnIn != 0f ? N($", B turned {turnIn:F0} in") : string.Empty)
                   + (scaleB != 1f ? N($", B x{scaleB:F2}") : string.Empty)
                   + (stepRate == 1f ? N($", in step +{stepPhase:F1}") : string.Empty)
                   + (amp != 1f ? N($", swing x{amp:F1}") : string.Empty)
                   + (handInHand ? ", hand in hand" : string.Empty);
        var speed = motion switch { "walk" or "turn" or "turnin" => Steering.WalkSpeed, "run" => Steering.RunSpeed, _ => 0f };
        var turnRate = motion switch { "turn" => -0.8f, "turnin" => 0.8f, _ => 0f } * (lateral > 0f ? 1f : -1f);
        var hz = speed >= Steering.RunSpeed ? 9f : 6.5f;
        var start = RightOf(0f) * lateral + Forward(0f) * ahead;

        // B turned toward A: to its left when on A's right.
        var yawIn = turnIn * Deg * (lateral > 0f ? -1f : 1f);
        return new Scene
        {
            Name = name, ScaleB = scaleB, StartB = start, YawB = yawIn / Deg, HandInHand = handInHand, Side = lateral > 0f ? 1 : -1,
            Move = (stage, s) =>
            {
                var go = DeformMath.SmoothStep(1f, 2f, s);
                stage.Heading += turnRate * go * stage.Dt;
                stage.User += Forward(stage.Heading) * (speed * go * stage.Dt);
                stage.One.Place(stage.User, stage.Heading / Deg, 1f);
                var at = stage.User + RightOf(stage.Heading) * lateral + Forward(stage.Heading) * ahead;
                at += new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0.012f * MathF.Sin(s * 1.1f));
                stage.Two.Place(at, (stage.Heading + yawIn) / Deg + 3f * MathF.Sin(s * 0.8f), stage.ScaleB);
                Gait(stage, stage.One, s, speed * go, s * hz, 0f, amp);
                Gait(stage, stage.Two, s, speed * go, s * hz * stepRate + stepPhase, 1.7f, amp);
            },
        };
    }

    /// <summary> Face to face, B <paramref name="distance"/> in front, idling. </summary>
    private static Scene FaceToFace(float distance, float scaleB = 1f)
        => new()
        {
            Name = string.Create(CultureInfo.InvariantCulture, $"face to face {distance * 100f:F0} cm{(scaleB != 1f ? N($", B x{scaleB:F2}") : string.Empty)}"),
            ScaleB = scaleB, StartB = new Vector3(0f, 0f, distance), YawB = 180f,
            Move = (stage, s) =>
            {
                stage.Two.Place(new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, distance + 0.012f * MathF.Sin(s * 1.1f)), 180f + 4f * MathF.Sin(s * 0.8f), stage.ScaleB);
                Gait(stage, stage.One, s, 0f, 0f, 0f);
                Gait(stage, stage.Two, s, 0f, 0f, 1.7f);
            },
        };

    /// <summary> B in front of A at an angle round A (negative: to A's right), <paramref name="distance"/> away, facing A. </summary>
    private static Scene AtAngle(float degrees, float distance)
    {
        var at = new Vector3(MathF.Sin(degrees * Deg), 0f, MathF.Cos(degrees * Deg)) * distance;
        var yaw = degrees + 180f;
        return new Scene
        {
            Name = string.Create(CultureInfo.InvariantCulture, $"at an angle {degrees:F0} deg, {distance * 100f:F0} cm, facing A"),
            StartB = at, YawB = yaw,
            Move = (stage, s) =>
            {
                stage.Two.Place(at + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0.012f * MathF.Sin(s * 1.1f)), yaw + 4f * MathF.Sin(s * 0.8f), 1f);
                Gait(stage, stage.One, s, 0f, 0f, 0f);
                Gait(stage, stage.Two, s, 0f, 0f, 1.7f);
            },
        };
    }

    /// <summary> B seated beside A (facing the same way) or in front of A facing it. </summary>
    private static Scene Seated(bool facing)
    {
        var at = facing ? new Vector3(0f, 0f, 0.55f) : new Vector3(-0.50f, 0f, 0f);
        var yaw = facing ? 180f : 0f;
        return new Scene
        {
            Name = facing ? "seated B in front, facing A" : "seated B beside A (right), same way",
            SeatDrop = 0.40f, StartB = at, YawB = yaw,
            Move = (stage, s) =>
            {
                stage.Two.Place(at, yaw + 3f * MathF.Sin(s * 0.8f), 1f);
                Gait(stage, stage.One, s, 0f, 0f, 0f);
                foreach (var side in new[] { "r", "l" })
                    stage.Arm(stage.Two, side).Pose(20f, 8f, 50f, 0f, 0f);
            },
        };
    }

    /// <summary>
    /// "Holds my hand when walking": B is steered as the companion is (Steering.FollowBeside to HandInHand.Spot), A
    /// walks a course of standing, walking, turning, stopping and running. <paramref name="right"/>: B on A's right.
    /// </summary>
    private static Scene HandInHandWalk(bool right, float scaleB, bool handInHand)
    {
        var beside = HandInHandWalks.BesideOf(1f, scaleB);
        return new Scene
        {
            Name = string.Create(CultureInfo.InvariantCulture, $"hand in hand course, B {(right ? "right" : "left")}{(scaleB != 1f ? N($", B x{scaleB:F2}") : string.Empty)}{(handInHand ? string.Empty : ", WalkHolds off")}"),
            Seconds = 28f, ScaleB = scaleB, HandInHand = handInHand, Side = right ? 1 : -1,
            StartB = HandInHand.Spot(Vector3.Zero, 0f, right, beside), YawB = 0f,
            Move = (stage, s) =>
            {
                // The course: (until, speed, turn degrees a second).
                (float Until, float Speed, float Turn)[] course =
                [
                    (2f, 0f, 0f), (8f, Steering.WalkSpeed, 0f), (10f, Steering.WalkSpeed, 45f), (13f, Steering.WalkSpeed, 0f), (14.5f, 0f, 0f),
                    (18f, Steering.RunSpeed, 0f), (19f, Steering.RunSpeed, -60f), (21f, 0f, 0f), (21.6f, 0f, 120f), (24f, Steering.WalkSpeed, 0f), (28f, 0f, 0f),
                ];
                var (speed, turn) = (0f, 0f);
                foreach (var leg in course)
                {
                    if (s < leg.Until)
                    {
                        (speed, turn) = (leg.Speed, leg.Turn);
                        break;
                    }
                }

                // Speed eased as a body gathers pace.
                stage.UserSpeed += Math.Clamp(speed - stage.UserSpeed, -12f * stage.Dt, 9f * stage.Dt);
                stage.Heading += turn * Deg * stage.Dt;
                stage.User += Forward(stage.Heading) * (stage.UserSpeed * stage.Dt);
                stage.One.Place(stage.User, stage.Heading / Deg, 1f);

                var steer = stage.Steer!;
                steer.FollowBeside(HandInHand.Spot(stage.User, stage.Heading, right, HandInHandWalks.BesideOf(stage.A, stage.B, beside)), stage.User, stage.Heading, stage.Dt, stage.UserSpeed);
                stage.Two.Place(steer.Position, steer.Facing / Deg, stage.ScaleB);
                Gait(stage, stage.One, s, stage.UserSpeed, s * (stage.UserSpeed > 3f ? 9f : 6.5f), 0f);
                Gait(stage, stage.Two, s, steer.Speed, s * (steer.Speed > 3f ? 9f : 6.5f) * 1.07f + 1.5f, 1.7f);
            },
        };
    }

    /// <summary>
    /// "Holds my hand when walking", with the user turning as players do: reversing while walking (the character turns
    /// round and the companion's spot goes to the other side), and turning on the spot while standing (the way the user
    /// heads stays, so the companion stays where it was and ends up in front of or behind the user's own body).
    /// </summary>
    private static Scene HandInHandTurns(bool right, float scaleB, bool handInHand)
    {
        var beside = HandInHandWalks.BesideOf(1f, scaleB);
        var facing = 0f;
        return new Scene
        {
            Name = N($"hand in hand turns, B {(right ? "right" : "left")}{(scaleB != 1f ? N($", B x{scaleB:F2}") : string.Empty)}{(handInHand ? string.Empty : ", WalkHolds off")}"),
            Seconds = 30f, ScaleB = scaleB, HandInHand = handInHand, Side = right ? 1 : -1,
            StartB = HandInHand.Spot(Vector3.Zero, 0f, right, beside), YawB = 0f,
            Move = (stage, s) =>
            {
                if (s == 0f)
                    facing = 0f;

                // (until, speed, facing turn in degrees a second): turning while walking turns the heading too.
                (float Until, float Speed, float Turn)[] course =
                [
                    (2f, 0f, 0f), (6f, Steering.WalkSpeed, 0f), (6.5f, Steering.WalkSpeed, 360f), (10f, Steering.WalkSpeed, 0f), (11f, 0f, 0f),
                    (12f, 0f, right ? -90f : 90f), (14f, 0f, 0f), (15f, 0f, 180f), (17f, 0f, 0f), (21f, Steering.WalkSpeed, 0f), (22f, 0f, 0f),
                    (24f, Steering.RunSpeed, 0f), (25.5f, Steering.RunSpeed, 60f), (28f, Steering.RunSpeed, 0f), (30f, 0f, 0f),
                ];
                var (speed, turn) = (0f, 0f);
                foreach (var leg in course)
                {
                    if (s < leg.Until)
                    {
                        (speed, turn) = (leg.Speed, leg.Turn);
                        break;
                    }
                }

                stage.UserSpeed += Math.Clamp(speed - stage.UserSpeed, -12f * stage.Dt, 9f * stage.Dt);
                facing += turn * Deg * stage.Dt;
                if (stage.UserSpeed > 0.5f)
                    stage.Heading = facing;
                stage.User += Forward(facing) * (stage.UserSpeed * stage.Dt);
                stage.One.Place(stage.User, facing / Deg, 1f);

                var steer = stage.Steer!;
                steer.FollowBeside(HandInHand.Spot(stage.User, stage.Heading, right, HandInHandWalks.BesideOf(stage.A, stage.B, beside)), stage.User, stage.Heading, stage.Dt, stage.UserSpeed);
                stage.Two.Place(steer.Position, steer.Facing / Deg, stage.ScaleB);
                Gait(stage, stage.One, s, stage.UserSpeed, s * (stage.UserSpeed > 3f ? 9f : 6.5f), 0f);
                Gait(stage, stage.Two, s, steer.Speed, s * (steer.Speed > 3f ? 9f : 6.5f) * 1.07f + 1.5f, 1.7f);
            },
        };
    }

    /// <summary>
    /// Holding side by side, then A turns on the spot, once right round, at <paramref name="rate"/> degrees a second
    /// (positive: toward B), and back again; B stays. Where the twist let-go comes, and what is taken after it.
    /// </summary>
    private static Scene TurnOnSpot(float lateral, float rate, float scaleB = 1f)
    {
        var start = RightOf(0f) * lateral;
        var toward = lateral > 0f ? -1f : 1f;
        return new Scene
        {
            Name = N($"A turns on the spot {rate:F0} deg/s {(rate > 0 ? "toward" : "away from")} B, B {(lateral > 0f ? "right" : "left")} {MathF.Abs(lateral) * 100f:F0} cm{(scaleB != 1f ? N($", B x{scaleB:F2}") : string.Empty)}"),
            ScaleB = scaleB, StartB = start, Seconds = 3f + 2f * 360f / MathF.Abs(rate) + 4f,
            Move = (stage, s) =>
            {
                var turnFor = 360f / MathF.Abs(rate);
                var u = s - 3f;
                var angle = u <= 0f ? 0f : u < turnFor ? rate * u : u < 2f * turnFor ? rate * (2f * turnFor - u) : 0f;
                stage.One.Place(Vector3.Zero, toward * angle, 1f);
                stage.Two.Place(start + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0.012f * MathF.Sin(s * 1.1f)), 3f * MathF.Sin(s * 0.8f), stage.ScaleB);
                Gait(stage, stage.One, s, 0f, 0f, 0f);
                Gait(stage, stage.Two, s, 0f, 0f, 1.7f);
            },
        };
    }

    /// <summary> One behind the other, facing the same way: B <paramref name="back"/> behind and <paramref name="lateral"/> to A's right. </summary>
    private static Scene Behind(float back, float lateral, bool walk)
    {
        var speed = walk ? Steering.WalkSpeed : 0f;
        return new Scene
        {
            Name = string.Create(CultureInfo.InvariantCulture, $"B behind {back * 100f:F0} cm, {lateral * 100f:F0} cm right, {(walk ? "walk" : "still")}"),
            StartB = RightOf(0f) * lateral - Forward(0f) * back,
            Move = (stage, s) =>
            {
                var go = DeformMath.SmoothStep(1f, 2f, s);
                stage.User += Forward(stage.Heading) * (speed * go * stage.Dt);
                stage.One.Place(stage.User, 0f, 1f);
                stage.Two.Place(stage.User + RightOf(0f) * lateral - Forward(0f) * back + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0f), 3f * MathF.Sin(s * 0.8f), 1f);
                Gait(stage, stage.One, s, speed * go, s * 6.5f, 0f);
                Gait(stage, stage.Two, s, speed * go, s * 6.5f * 1.07f + 1.5f, 1.7f);
            },
        };
    }

    /// <summary>
    /// Side by side, holding: every two seconds B's near arm swings back hard for half a second, so the near pair's
    /// hands come apart past the hold's margin for a moment, as walking arms out of step or an emote do. What takes
    /// over in that moment, and what comes back?
    /// </summary>
    private static Scene NearDrop(float lateral, float scaleB, bool handInHand)
    {
        var start = RightOf(0f) * lateral;
        var near = lateral > 0f ? "l" : "r";
        return new Scene
        {
            Name = string.Create(CultureInfo.InvariantCulture, $"near hold drops, B {(lateral > 0f ? "right" : "left")} {MathF.Abs(lateral) * 100f:F0} cm, B x{scaleB:F2}{(handInHand ? ", hand in hand" : string.Empty)}"),
            ScaleB = scaleB, StartB = start, HandInHand = handInHand, Side = lateral > 0f ? 1 : -1, Seconds = 20f,
            Move = (stage, s) =>
            {
                stage.Two.Place(start + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0.012f * MathF.Sin(s * 1.1f)), 3f * MathF.Sin(s * 0.8f), stage.ScaleB);
                Gait(stage, stage.One, s, 0f, 0f, 0f);
                Gait(stage, stage.Two, s, 0f, 0f, 1.7f);
                var u = (s - 3f) % 2f;
                if (s > 3f && u < 0.6f)
                {
                    var back = MathF.Sin(MathF.PI * u / 0.6f);
                    stage.Arm(stage.Two, near).Pose(-70f * back, 10f * back, 20f * back, 0f, 0f);
                }
            },
        };
    }

    public static List<Scene> Scenes()
    {
        var scenes = new List<Scene>();
        foreach (var lateral in new[] { 0.45f, 0.62f, 0.75f })
        {
            foreach (var motion in new[] { "still", "walk", "run", "turn", "turnin" })
                scenes.Add(Beside(motion, lateral));
            scenes.Add(Beside("walk", lateral, 0.2f));
            scenes.Add(Beside("walk", lateral, -0.2f));
        }

        scenes.Add(Beside("walk", -0.62f));
        scenes.Add(Beside("walk", 0.62f, scaleB: 1.33f));
        scenes.Add(Beside("walk", 0.70f, scaleB: 1.33f));
        scenes.Add(Beside("still", 0.70f, scaleB: 1.33f));
        scenes.Add(Beside("walk", 0.55f, scaleB: 0.85f));
        scenes.Add(Beside("walk", 0.70f, scaleB: 1.45f));
        scenes.Add(Beside("run", 0.70f, scaleB: 1.45f));
        scenes.Add(Beside("still", 0.70f, scaleB: 1.45f));

        // Walking in step and out of step, with a companion of the user's size and bigger, hand in hand or not, and a
        // wider swing: the near pair is furthest apart exactly when a same-side pair is closest (in step). As far apart
        // as two of these shoulders walk, and hand in hand as far as the host walks a companion of that size too.
        foreach (var scale in new[] { 1f, 1.33f, 1.45f })
        {
            var lateral = HandInHand.BesideFor(0.36f, 0.36f * scale);
            var host = HandInHandWalks.BesideOf(1f, scale);
            foreach (var phase in new[] { 0f, MathF.PI })
            {
                foreach (var hih in new[] { true, false })
                {
                    foreach (var amp in new[] { 1f, 1.4f })
                    {
                        scenes.Add(Beside("walk", -lateral, scaleB: scale, stepRate: 1f, stepPhase: phase, handInHand: hih, amp: amp));
                        if (hih && MathF.Abs(host - lateral) > 0.005f)
                            scenes.Add(Beside("walk", -host, scaleB: scale, stepRate: 1f, stepPhase: phase, handInHand: true, amp: amp));
                    }
                }
            }

            foreach (var at in MathF.Abs(host - lateral) > 0.005f ? new[] { lateral, host } : new[] { lateral })
            {
                scenes.Add(Beside("walk", -at, scaleB: scale, handInHand: true, amp: 1.4f));
                scenes.Add(Beside("run", -at, scaleB: scale, handInHand: true));
                scenes.Add(Beside("run", -at, scaleB: scale, stepRate: 1f, stepPhase: 0f, handInHand: true));
            }
        }
        foreach (var lateral in new[] { 0.62f, -0.62f })
        {
            foreach (var hih in new[] { true, false })
            {
                scenes.Add(NearDrop(lateral, 1f, hih));
                scenes.Add(NearDrop(lateral, 1.4f, hih));
            }
        }

        foreach (var turnIn in new[] { 30f, 60f })
        {
            scenes.Add(Beside("still", 0.55f, 0f, turnIn));
            scenes.Add(Beside("walk", 0.55f, 0f, turnIn));
        }

        scenes.Add(FaceToFace(0.45f));
        scenes.Add(FaceToFace(0.55f));
        scenes.Add(FaceToFace(0.55f, 1.33f));
        scenes.Add(AtAngle(-30f, 0.5f));
        scenes.Add(AtAngle(-60f, 0.5f));
        scenes.Add(Seated(false));
        scenes.Add(Seated(true));
        foreach (var rate in new[] { 60f, -60f, 150f, -150f })
        {
            scenes.Add(TurnOnSpot(0.55f, rate));
            scenes.Add(TurnOnSpot(0.70f, rate, 1.33f));
        }

        scenes.Add(Behind(0.35f, 0.25f, false));
        scenes.Add(Behind(0.35f, 0.25f, true));
        scenes.Add(Behind(0.45f, 0f, false));
        foreach (var right in new[] { true, false })
        {
            foreach (var scale in new[] { 1f, 1.33f })
            {
                scenes.Add(HandInHandWalk(right, scale, true));
                scenes.Add(HandInHandWalk(right, scale, false));
                scenes.Add(HandInHandTurns(right, scale, true));
                scenes.Add(HandInHandTurns(right, scale, false));
            }
        }

        return scenes;
    }

    // ---- measuring ----

    /// <summary> What one run of a scene did. </summary>
    internal sealed class Result
    {
        public string Name = string.Empty;
        public float Fps, Grab, Seconds;

        /// <summary> Seconds held firmly (both weights over half) by kind of pair: near, far, A near with B far, A far with B near (see <see cref="Kind"/>). </summary>
        public readonly float[] HeldBy = new float[4];

        /// <summary> Seconds with two pairs between the two bodies held at once. </summary>
        public float BothAtOnce;

        /// <summary> Every firm hold: its kind, its pair's names, when it began, how long it lasted. </summary>
        public readonly List<(int Kind, string Names, float Start, float Length)> Holds = new();

        public int TakeNotes, LetGoNotes, TwistNotes;

        /// <summary>
        /// New pairs between the two bodies (a hand's partner set to a hand of the other body), and of those: taken with
        /// the hands further apart than the grab distance (only the stay margin allows it), where a hand would not sit by
        /// the rule for a new hold (only the margin for a hold that is on allows it), before the two had been close for
        /// <see cref="LinkEngine.TakeAfter"/>, or by a hand that held, or let go of, another a moment before (a switch).
        /// </summary>
        public int Pairs, PairsBand, PairsSits, PairsEarly, PairsSwitch, PairsSameSide;

        /// <summary> Per hand: from a hold ending (weight below half) to the next hold beginning, in seconds. </summary>
        public readonly List<float> Retakes = new();

        /// <summary> Seconds a firmly held hand spent with its wrist past the middle of its own body / behind its own back; the most of each. </summary>
        public float AcrossTime, BehindTime, MostInward, MostBehind;

        /// <summary> Arm frames with the elbow bent the wrong way or sideways while the animation's is not, in seconds of any arm; the worst angles. </summary>
        public float ElbowWrongTime, WorstFlex = float.MaxValue, WorstSide;

        public readonly List<string> Trace = new();
    }

    /// <summary> Names of pair kinds, by the index <see cref="Kind"/> gives. </summary>
    public static readonly string[] KindNames = ["near", "far", "Anear-Bfar", "Afar-Bnear"];

    /// <summary>
    /// Which kind of pair two hands are, from where the bodies stand: a hand is "near" when its shoulder is the closer
    /// of its body's two to the other body's middle. Side by side the near pair is the natural hold, the far pair would
    /// cross both bodies, the other two cross one. Face to face both straight-across pairs come out as near/far or
    /// the mixed ones by a hair, so for those the names count.
    /// </summary>
    public static int Kind(HandState a, HandState b, Member ma, Member mb)
    {
        var aNear = Near(a, ma, mb);
        var bNear = Near(b, mb, ma);
        return aNear && bNear ? 0 : !aNear && !bNear ? 1 : aNear ? 2 : 3;
    }

    private static bool Near(HandState hand, Member own, Member other)
    {
        var middle = (other.Hands[0].ShoulderWorld + other.Hands[1].ShoulderWorld) * 0.5f;
        var sibling = own.Hands[0] == hand ? own.Hands[1] : own.Hands[0];
        return Vector3.Distance(hand.ShoulderWorld, middle) <= Vector3.Distance(sibling.ShoulderWorld, middle);
    }

    private static string Names(HandState a, HandState b) => $"{(a.IsRight ? "R" : "L")}-{(b.IsRight ? "R" : "L")}";

    /// <summary> The body's own side (toward this arm), front and half shoulder width, from the bones as shown, as LinkEngine.OwnFrame does. </summary>
    private static (Vector3 Side, Vector3 Front, float Half, Vector3 Shoulder) Frame(FakeCharacter body, string side)
    {
        var mine = body.WorldNow($"j_ude_a_{side}");
        var other = body.WorldNow($"j_ude_a_{(side == "r" ? "l" : "r")}");
        var width = Vector3.Distance(mine, other);
        var s = (mine - other) / width;
        var up = (mine + other) * 0.5f - body.WorldNow("j_kosi");
        up -= s * Vector3.Dot(up, s);
        up = Vector3.Normalize(up);
        var front = side == "r" ? Vector3.Cross(up, s) : Vector3.Cross(s, up);
        return (s, front, width * 0.5f, mine);
    }

    /// <summary> How far in over its own body a held wrist is (half shoulder widths from its shoulder: 1 is the middle), and how far behind its shoulders (metres). </summary>
    private static (float Inward, float Behind) WhereHeld(FakeCharacter body, string side)
    {
        var (s, front, half, shoulder) = Frame(body, side);
        var from = body.WorldNow($"j_te_{side}") - shoulder;
        return (-Vector3.Dot(from, s) / half, -Vector3.Dot(from, front));
    }

    /// <summary>
    /// The elbow as a hinge: how far it is bent from the arm as made (positive closes it, as an elbow does; the arm as
    /// made is about 10 degrees bent, so below -10 it bends the wrong way), and how far the forearm leaves the plane the
    /// hinge allows (degrees). Read from the upper arm bone's turn and the elbow and wrist positions, in model space.
    /// </summary>
    internal static (float Flex, float Side) Elbow(Quaternion upperRot, Quaternion upperMade, Vector3 elbow, Vector3 wrist, Vector3 foreMade)
    {
        var turn = Quaternion.Normalize(upperRot * Quaternion.Conjugate(upperMade));
        var f0 = Vector3.Normalize(Vector3.Transform(foreMade, turn));
        var h = Vector3.Transform(-Vector3.UnitX, turn);
        h = Vector3.Normalize(h - f0 * Vector3.Dot(h, f0));
        var f = Vector3.Normalize(wrist - elbow);
        var flex = MathF.Atan2(Vector3.Dot(f, Vector3.Cross(h, f0)), Vector3.Dot(f, f0)) / Deg;
        var sideways = MathF.Asin(Math.Clamp(Vector3.Dot(f, h), -1f, 1f)) / Deg;
        return (flex, sideways);
    }

    public static Stage Build(Scene scene, float fps, float grab)
    {
        var stage = new Stage { Fps = fps, Dt = 1f / fps, ScaleB = scene.ScaleB, World = new World { HandsEnabled = true } };
        stage.One = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        stage.Two = scene.SeatDrop > 0f ? FakeCharacter.Seated(scene.StartB, scene.YawB, scene.SeatDrop) : FakeCharacter.WithSockets(scene.StartB, scene.YawB, scene.ScaleB);
        stage.A = stage.World.Add(stage.One, "A");
        stage.B = stage.World.Add(stage.Two, "B");
        stage.A.IsLocal = true;
        stage.B.Kin = Kin.Pair;
        stage.B.HandInHand = scene.HandInHand;
        stage.B.HandInHandSide = scene.HandInHand ? scene.Side : 0;
        foreach (var member in new[] { stage.A, stage.B })
        {
            member.Setup.Hugs = false;
            foreach (var hand in member.Setup.Hands!)
            {
                hand.Touch = false;
                hand.GrabDistance = grab;
            }
        }

        foreach (var side in new[] { "r", "l" })
        {
            stage.Arm(stage.One, side);
            stage.Arm(stage.Two, side);
        }

        if (scene.Name.StartsWith("hand in hand", StringComparison.Ordinal))
        {
            stage.Steer = new Steering();
            stage.Steer.Place(scene.StartB, 0f);
        }

        return stage;
    }

    /// <summary> Bone as made, before any arm moved: its rotation, and the forearm's direction elbow to wrist. </summary>
    private sealed class ArmMade
    {
        public string Side = "r";
        public Quaternion Upper;
        public Vector3 Fore;
        public FakeCharacter Body = null!;
        public FakePartial Main = null!;
        public int UpperIndex, LowerIndex, HandIndex;
    }

    private static readonly System.Reflection.MethodInfo SitsMethod = typeof(LinkEngine).GetMethod("Sits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

    /// <summary> The engine's own rule for where a held hand sits (LinkEngine.Sits, private). </summary>
    private static bool SitsOf(HandState hand, Vector3 meet, bool keep) => (bool)SitsMethod.Invoke(null, [hand, meet, keep])!;

    /// <summary> With "elbows": every tenth of a second, each arm's elbow as shown and as animated. </summary>
    public static bool ElbowTrace;

    public static Result Play(Scene scene, float fps, float grab, bool trace = false)
    {
        using var stage = Build(scene, fps, grab);
        var result = new Result { Name = scene.Name, Fps = fps, Grab = grab, Seconds = scene.Seconds };
        var dt = 1f / fps;
        var frames = (int)(scene.Seconds * fps);

        var arms = new List<ArmMade>();
        foreach (var body in new[] { stage.One, stage.Two })
        {
            foreach (var side in new[] { "r", "l" })
            {
                var main = body.Partials[0];
                var made = new ArmMade
                {
                    Side = side, Body = body, Main = main,
                    UpperIndex = main.IndexOf($"j_ude_a_{side}"), LowerIndex = main.IndexOf($"j_ude_b_{side}"), HandIndex = main.IndexOf($"j_te_{side}"),
                };
                made.Upper = main.Bones[made.UpperIndex].Rot;
                made.Fore = Vector3.Normalize(main.Bones[made.HandIndex].Pos - main.Bones[made.LowerIndex].Pos);
                arms.Add(made);
            }
        }

        var heldSince = new Dictionary<(int, int), (float Start, int Kind, string Names)>();
        var handFree = new float[4];
        var handHeld = new bool[4];
        Array.Fill(handFree, float.NaN);
        string lastState = string.Empty;
        var wasPaired = new HashSet<(int, int)>();
        var nearFor = new Dictionary<(int, int), float>();
        var prevPartner = new HandState?[4];

        for (var k = 0; k < frames; k++)
        {
            var s = k * dt;
            scene.Move(stage, s);
            var notesBefore = stage.World.Notes.Count;
            stage.World.Frame(dt);

            // Firm holds between the two bodies this frame.
            var firm = new List<(int I, int J, int Kind)>();
            for (var i = 0; i < 2; i++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var a = stage.A.Hands[i];
                    var b = stage.B.Hands[j];
                    var agreed = ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a);
                    var key = (i, j);
                    if (agreed && MathF.Min(a.Weight, b.Weight) > 0.5f)
                    {
                        var kind = Kind(a, b, stage.A, stage.B);
                        firm.Add((i, j, kind));
                        result.HeldBy[kind] += dt;
                        if (!heldSince.ContainsKey(key))
                            heldSince[key] = (s, kind, Names(a, b));
                    }
                    else if (heldSince.Remove(key, out var was))
                    {
                        result.Holds.Add((was.Kind, was.Names, was.Start, s - was.Start));
                    }
                }
            }

            if (firm.Count >= 2)
                result.BothAtOnce += dt;

            // New pairs, and what let them be taken.
            for (var i = 0; i < 2; i++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var a = stage.A.Hands[i];
                    var b = stage.B.Hands[j];
                    var key = (i, j);
                    var gap = Vector3.Distance(a.GripWorld, b.GripWorld);
                    var paired = ReferenceEquals(a.Partner, b) || ReferenceEquals(b.Partner, a);
                    var was = wasPaired.Contains(key);
                    if (paired && !was)
                    {
                        result.Pairs++;
                        var meet = LinkEngine.MeetingPoint(a, b, out _);
                        var sitsTake = SitsOf(a, meet, false) && SitsOf(b, meet, false);
                        var sitsKeep = SitsOf(a, meet, true) && SitsOf(b, meet, true);
                        var band = gap >= grab;
                        var early = !nearFor.TryGetValue(key, out var near) || near < LinkEngine.TakeAfter;
                        var switched = (prevPartner[i] != null && !ReferenceEquals(prevPartner[i], b)) || (prevPartner[2 + j] != null && !ReferenceEquals(prevPartner[2 + j], a));
                        result.PairsBand += band ? 1 : 0;
                        result.PairsSits += !sitsTake && sitsKeep ? 1 : 0;
                        result.PairsEarly += early ? 1 : 0;
                        result.PairsSwitch += switched ? 1 : 0;
                        result.PairsSameSide += a.IsRight == b.IsRight ? 1 : 0;
                        if (trace)
                            result.Trace.Add(string.Create(CultureInfo.InvariantCulture, $"{s,6:F2}  new pair {Names(a, b)} ({KindNames[Kind(a, b, stage.A, stage.B)]}): gap {gap:F2} of grab {grab:F2}{(band ? " [band]" : string.Empty)}, sits as new {sitsTake}, as kept {sitsKeep}, close for {near:F2} s{(early ? " [early]" : string.Empty)}{(switched ? " [switch]" : string.Empty)}"));
                    }

                    if (paired)
                        wasPaired.Add(key);
                    else
                        wasPaired.Remove(key);
                    nearFor[key] = gap < grab ? (nearFor.TryGetValue(key, out var n) ? n : 0f) + dt : 0f;
                }
            }

            for (var h = 0; h < 4; h++)
                prevPartner[h] = (h < 2 ? stage.A.Hands[h] : stage.B.Hands[h - 2]).Partner;

            // Per hand: when it last stopped holding, and how soon it holds again.
            for (var h = 0; h < 4; h++)
            {
                var holds = firm.Any(f => (h < 2 && f.I == h) || (h >= 2 && f.J == h - 2));
                if (holds && !handHeld[h] && float.IsFinite(handFree[h]))
                    result.Retakes.Add(s - handFree[h]);
                if (!holds && handHeld[h])
                    handFree[h] = s;
                handHeld[h] = holds;
            }

            // Where the firmly held hands are on their own bodies.
            foreach (var (i, j, _) in firm)
            {
                foreach (var (body, side) in new[] { (stage.One, i == 0 ? "r" : "l"), (stage.Two, j == 0 ? "r" : "l") })
                {
                    var (inward, behind) = WhereHeld(body, side);
                    result.MostInward = MathF.Max(result.MostInward, inward);
                    result.MostBehind = MathF.Max(result.MostBehind, behind);
                    if (inward > 1f)
                        result.AcrossTime += dt;
                    if (behind > 0.05f && inward > 0.4f)
                        result.BehindTime += dt;
                }
            }

            // Elbows: bent the wrong way or sideways where the animation's is not.
            foreach (var arm in arms)
            {
                var shown = Elbow(arm.Body.Now($"j_ude_a_{arm.Side}").Rot, arm.Upper, arm.Body.Now($"j_ude_b_{arm.Side}").Pos, arm.Body.Now($"j_te_{arm.Side}").Pos, arm.Fore);
                var anim = Elbow(arm.Main.Bones[arm.UpperIndex].Rot, arm.Upper, arm.Main.Bones[arm.LowerIndex].Pos, arm.Main.Bones[arm.HandIndex].Pos, arm.Fore);
                var wrong = (shown.Flex < -20f && anim.Flex > -15f) || (MathF.Abs(shown.Side) > 30f && MathF.Abs(anim.Side) < 20f);
                if (wrong)
                    result.ElbowWrongTime += dt;
                if (ElbowTrace && k % 6 == 0)
                {
                    var held = (ReferenceEquals(arm.Body, stage.One) ? stage.A : stage.B).Hands[arm.Side == "r" ? 0 : 1];
                    result.Trace.Add(string.Create(CultureInfo.InvariantCulture, $"{s,6:F2}  elbow {(ReferenceEquals(arm.Body, stage.One) ? "A" : "B")}{arm.Side}: shown flex {shown.Flex,6:F0} side {shown.Side,4:F0} | anim flex {anim.Flex,4:F0} side {anim.Side,4:F0} | weight {held.Weight:F2}{(wrong ? "  WRONG" : string.Empty)}"));
                }
                result.WorstFlex = MathF.Min(result.WorstFlex, shown.Flex);
                result.WorstSide = MathF.Max(result.WorstSide, MathF.Abs(shown.Side));
            }

            for (var n = notesBefore; n < stage.World.Notes.Count; n++)
            {
                var note = stage.World.Notes[n];
                if (note.Contains(" takes ", StringComparison.Ordinal))
                    result.TakeNotes++;
                else if (note.Contains(" lets go of ", StringComparison.Ordinal))
                    result.LetGoNotes++;
                if (note.Contains("turn too far", StringComparison.Ordinal))
                    result.TwistNotes++;
                if (trace)
                    result.Trace.Add(string.Create(CultureInfo.InvariantCulture, $"{s,6:F2}  note: {note}"));
            }

            if (trace)
            {
                var state = string.Join("  ", stage.A.Hands.Take(2).Concat(stage.B.Hands.Take(2)).Select(hand =>
                    $"{hand.Owner.Label}{(hand.IsRight ? "R" : "L")}->{(hand.Partner == null ? "-" : hand.Partner.Owner.Label + (hand.Partner.IsRight ? "R" : "L"))} {hand.Weight:F2}"));
                var coarse = string.Join("  ", stage.A.Hands.Take(2).Concat(stage.B.Hands.Take(2)).Select(hand =>
                    $"{hand.Owner.Label}{(hand.IsRight ? "R" : "L")}->{(hand.Partner == null ? "-" : hand.Partner.Owner.Label + (hand.Partner.IsRight ? "R" : "L"))} {MathF.Round(hand.Weight * 4f) / 4f:F2}"));
                if (coarse != lastState || k % (int)(fps * 0.5f) == 0)
                {
                    var geo = string.Join(" ", firm.Select(f =>
                    {
                        var (ia, ba) = WhereHeld(stage.One, f.I == 0 ? "r" : "l");
                        var (ib, bb) = WhereHeld(stage.Two, f.J == 0 ? "r" : "l");
                        return string.Create(CultureInfo.InvariantCulture, $"[{KindNames[f.Kind]} A in {ia:F2} back {bb * 0 + ba:F2} | B in {ib:F2} back {bb:F2}]");
                    }));
                    var gaps = string.Join(" ", from i in Enumerable.Range(0, 2) from j in Enumerable.Range(0, 2)
                                                 let a = stage.A.Hands[i] let b = stage.B.Hands[j]
                                                 select string.Create(CultureInfo.InvariantCulture, $"{Names(a, b)}:{Vector3.Distance(a.GripWorld, b.GripWorld):F2}"));
                    result.Trace.Add(string.Create(CultureInfo.InvariantCulture, $"{s,6:F2}  {state}  gaps {gaps} {geo}"));
                    lastState = coarse;
                }
            }
        }

        foreach (var (key, was) in heldSince)
            result.Holds.Add((was.Kind, was.Names, was.Start, scene.Seconds - was.Start));
        if (result.WorstFlex == float.MaxValue)
            result.WorstFlex = 0f;
        return result;
    }

    // ---- the map ----

    /// <summary>
    /// B stood on a grid round A (A at the middle facing up the page, its right on the left of the page), for a few
    /// seconds each, idling or with both walking on the spot, arms swinging. For each spot: how many pairs held at the
    /// end and whether a held hand was across its own body or behind its own back at any time, and the takes a minute.
    /// <paramref name="facing"/>: "same" (B faces A's way), "opposite", or "at" (B faces A).
    /// </summary>
    public static void Map(string facing, bool walk, float grab, bool handInHand, float scaleB = 1f, float fps = 60f)
    {
        const float step = 0.1f;
        Console.WriteLine(N($"map: B facing {facing}, {(walk ? "walking on the spot" : "idling")}, grab {grab:F2}, B x{scaleB:F2}{(handInHand ? ", hand in hand" : string.Empty)}, {fps:F0} fps"));
        Console.WriteLine("  legend: . none | 1 near pair only | 2 near and far pair | s one same-side pair | S two same-side pairs | B a same-side pair and the near or far pair (over the scene) | then a: a held hand across its own body, b: behind its own back | *: churn (10+ let-gos a minute or 2+ holds under 1 s)");
        Console.WriteLine("  rows: B ahead (+) / behind (-) of A in metres; columns: B to A's left (+) / right (-); A is the X");
        var header = "        ";
        for (var x = 1.0f; x >= -1.0f - 1e-3f; x -= step)
            header += N($"{x,4:+0.0;-0.0; 0.0}")[1..];
        Console.WriteLine(header);
        for (var z = 0.8f; z >= -0.8f - 1e-3f; z -= step)
        {
            var row = N($"  {z,5:+0.0;-0.0; 0.0} ");
            for (var x = 1.0f; x >= -1.0f - 1e-3f; x -= step)
            {
                if (MathF.Abs(x) < 0.25f && MathF.Abs(z) < 0.2f)
                {
                    row += MathF.Abs(x) < 0.05f && MathF.Abs(z) < 0.05f ? "  X" : "   ";
                    continue;
                }

                var at = new Vector3(x, 0f, z);
                var yaw = facing switch { "opposite" => 180f, "at" => MathF.Atan2(-x, -z) / Deg, _ => 0f };
                var scene = new Scene
                {
                    Name = "map", Seconds = walk ? 8f : 5f, ScaleB = scaleB, StartB = at, YawB = yaw, HandInHand = handInHand,
                    Move = (stage, t) =>
                    {
                        stage.Two.Place(at + new Vector3(0.015f * MathF.Sin(t * 1.9f), 0f, 0.012f * MathF.Sin(t * 1.1f)), yaw + 3f * MathF.Sin(t * 0.8f), stage.ScaleB);
                        Gait(stage, stage.One, t, walk ? Steering.WalkSpeed : 0f, t * 6.5f, 0f);
                        Gait(stage, stage.Two, t, walk ? Steering.WalkSpeed : 0f, t * 6.5f * 1.07f + 1.5f, 1.7f);
                    },
                };
                var r = Play(scene, fps, grab);
                var holds = r.Holds.Where(h => h.Length > 0.3f).ToList();
                var kinds = holds.Select(h => h.Kind).Distinct().ToList();
                var same = kinds.Count(k => k >= 2);
                var code = holds.Count == 0 ? "." : same > 0 && (kinds.Contains(0) || kinds.Contains(1)) ? "B" : same >= 2 ? "S" : same == 1 ? "s" : kinds.Count >= 2 || r.BothAtOnce > 0.5f ? "2" : "1";
                if (code != ".")
                {
                    if (r.AcrossTime > 0.1f)
                        code += "a";
                    else if (r.BehindTime > 0.1f)
                        code += "b";
                }

                if (r.LetGoNotes / (r.Seconds / 60f) >= 10f || r.Holds.Count(h => h.Length < 1f) >= 2)
                    code += "*";
                row += code.PadLeft(3);
            }

            Console.WriteLine(row);
        }

        Console.WriteLine();
    }

    // ---- the probe ----

    public static void Probe(string? only, float[] rates, float[] grabs, bool trace)
    {
        Console.WriteLine("scene | fps | grab | held s by kind near/far/AnBf/AfBn | both-at-once s | holds (<1 s) | hand takes/min, let-gos/min | new pairs (taken past grab / sits only as kept / before TakeAfter / switching / same-side) | twist let-gos | quickest re-take s (<1 s) | across s (most in) | behind s (most cm) | elbow wrong s (worst flex, side)");
        foreach (var scene in Scenes())
        {
            if (only != null && !scene.Name.Contains(only, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var grab in grabs)
            {
                foreach (var fps in rates)
                {
                    var r = Play(scene, fps, grab, trace);
                    Console.WriteLine(Line(r));
                    if (trace)
                    {
                        foreach (var line in r.Trace)
                            Console.WriteLine("    " + line);
                    }
                }
            }
        }
    }

    public static string Line(Result r)
    {
        var minutes = r.Seconds / 60f;
        var shortHolds = r.Holds.Count(h => h.Length < 1f);
        var quick = r.Retakes.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{r.Retakes.Min():F2} ({r.Retakes.Count(x => x < 1f)})");
        var holds = string.Join(",", r.Holds.GroupBy(h => h.Names).Select(g => $"{g.Key}x{g.Count()}"));
        return string.Create(CultureInfo.InvariantCulture,
            $"{r.Name} | {r.Fps:F0} | {r.Grab:F2} | {r.HeldBy[0],5:F1} {r.HeldBy[1],4:F1} {r.HeldBy[2],4:F1} {r.HeldBy[3],4:F1} | {r.BothAtOnce,4:F1} | {r.Holds.Count} ({shortHolds}) [{holds}] | {r.TakeNotes / minutes,5:F1}, {r.LetGoNotes / minutes,5:F1} | pairs {r.Pairs} (band {r.PairsBand}, sits {r.PairsSits}, early {r.PairsEarly}, switch {r.PairsSwitch}, same-side {r.PairsSameSide}) | {r.TwistNotes} | {quick} | {r.AcrossTime:F1} ({r.MostInward:F2}) | {r.BehindTime:F1} ({r.MostBehind * 100f:F0}) | {r.ElbowWrongTime:F1} ({r.WorstFlex:F0}, {r.WorstSide:F0})");
    }
}
