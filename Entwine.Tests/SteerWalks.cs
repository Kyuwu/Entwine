using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Walking hand in hand while steering, as a player steers: small quick direction changes (a stick, W to W+A, a flick of
/// the mouse), smooth mouse steering, street corners, backpedalling, shoulders that bob with the walk, a companion of
/// the same size and bigger ones. The scenes of the review of the natural-holds fix (0.19.1), which found holds dropping
/// on every 10 to 45 degree steering turn and a bigger companion's hold coming and going every few seconds; with that
/// review's own arm meter, apart from <see cref="ArmMeter"/>. Run with "steer [word|word] [fps=..] [grab=..] [trace]
/// [dump=N dumpfrom=A-B]"; held to <see cref="Checks"/> by HandInHandTests.
/// </summary>
internal static class SteerWalks
{
    private const float Deg = MathF.PI / 180f;

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    internal sealed class Body
    {
        public FakeCharacter C = null!;
        public Member M = null!;
        public ArmMover R = null!, L = null!;
        public float Scale = 1f;
        public Steering Steer = new();
        public bool? Side;
        public float Cycle;
        public string Label = string.Empty;
        public Arm[] Arms = null!;
    }

    internal sealed class Spec
    {
        public string Name = string.Empty;
        public float Seconds = 25f;
        public float UserScale = 1f, Scale = 1f;
        public bool StartRight = true;

        /// <summary> At time s: user speed (m/s, negative = backpedal), turn rate (deg/s). </summary>
        public Func<float, (float Speed, float Turn)> User = _ => (0f, 0f);

        public float UserSwing = 1f, CompSwing = 1f, CompPhase = 1.5f, CompRate = 1.07f;

        /// <summary> Vertical bob of the shoulders while walking, metres at walk speed (as the game's walk animations bob). </summary>
        public float Bob;

        /// <summary> Sharp turns, a street corner of 90 degrees and more in a moment: the two may let go there and take hold again once beside each other, so the walk is not held to holding on all along. </summary>
        public bool Sharp;
    }

    internal sealed class Rig
    {
        public World W = new() { HandsEnabled = true };
        public List<Body> Bodies = new();
        public float Dt, Facing, Speed;
        public Vector3 User;
        public Heading Head = new();
    }

    /// <summary> One arm, my own meter. </summary>
    internal sealed class Arm
    {
        public readonly FakeCharacter C;
        public readonly string Side, Label;
        private readonly Vector3 upperInBone, anteriorInBone;
        public Vector3 LastElbowOff, LastWristOff;
        public float LastWeight, LastHinge = float.NaN;
        public bool HasLast;

        public Arm(FakeCharacter c, string side, string label)
        {
            (C, Side, Label) = (c, side, label);
            var u = c.Rest($"j_ude_a_{side}");
            var l = c.Rest($"j_ude_b_{side}");
            var h = c.Rest($"j_te_{side}");
            var inBone = Quaternion.Conjugate(u.Rot);
            upperInBone = Vector3.Normalize(Vector3.Transform(Vector3.Normalize(l.Pos - u.Pos), inBone));
            var fore = Vector3.Normalize(Vector3.Transform(Vector3.Normalize(h.Pos - l.Pos), inBone));
            anteriorInBone = Vector3.Normalize(fore - upperInBone * Vector3.Dot(fore, upperInBone));
        }

        public (float Flex, float Hinge) Bend(bool anim)
        {
            var s = anim ? C.Rest($"j_ude_a_{Side}").Pos : C.Now($"j_ude_a_{Side}").Pos;
            var e = anim ? C.Rest($"j_ude_b_{Side}").Pos : C.Now($"j_ude_b_{Side}").Pos;
            var w = anim ? C.Rest($"j_te_{Side}").Pos : C.Now($"j_te_{Side}").Pos;
            var rot = anim ? C.Rest($"j_ude_a_{Side}").Rot : C.Now($"j_ude_a_{Side}").Rot;
            var u = Vector3.Normalize(e - s);
            var f = Vector3.Normalize(w - e);
            var flex = MathF.Acos(Math.Clamp(Vector3.Dot(u, f), -1f, 1f)) / Deg;
            var inBone = Quaternion.Conjugate(rot);
            var ub = Vector3.Normalize(Vector3.Transform(u, inBone));
            var fb = Vector3.Normalize(Vector3.Transform(f, inBone));
            var across = fb - ub * Vector3.Dot(fb, ub);
            var hinge = anteriorInBone - ub * Vector3.Dot(anteriorInBone, ub);
            if (flex < 20f || across.LengthSquared() < 1e-6f || hinge.LengthSquared() < 1e-6f)
                return (flex, float.NaN);
            across = Vector3.Normalize(across);
            hinge = Vector3.Normalize(hinge);
            return (flex, MathF.Atan2(Vector3.Dot(Vector3.Cross(hinge, across), ub), Vector3.Dot(hinge, across)) / Deg);
        }

        /// <summary> Upper arm behind the frontal plane (deg), shown and animated; inward across (deg). Model: +Z front. </summary>
        public (float Behind, float BehindAnim, float Across) Shoulder()
        {
            var u = Vector3.Normalize(C.Now($"j_ude_b_{Side}").Pos - C.Now($"j_ude_a_{Side}").Pos);
            var ua = Vector3.Normalize(C.Rest($"j_ude_b_{Side}").Pos - C.Rest($"j_ude_a_{Side}").Pos);
            var inward = Side == "r" ? 1f : -1f; // right side is -X
            return (MathF.Asin(Math.Clamp(-u.Z, -1f, 1f)) / Deg, MathF.Asin(Math.Clamp(-ua.Z, -1f, 1f)) / Deg, MathF.Asin(Math.Clamp(u.X * inward, -1f, 1f)) / Deg);
        }

        /// <summary> Wrist: metres behind the shoulder line, metres past the body's midline (toward the other side), scaled to a x1 body. </summary>
        public (float Behind, float Crossed) Wrist(float scale)
        {
            var w = C.Now($"j_te_{Side}").Pos;
            var s = C.Now($"j_ude_a_{Side}").Pos;
            var inward = Side == "r" ? 1f : -1f;
            return ((s.Z - w.Z), w.X * inward);
        }

        /// <summary> Upper arm roll about its length beyond the animation's, degrees. </summary>
        public float Roll()
        {
            var now = C.Now($"j_ude_a_{Side}");
            var anim = C.Rest($"j_ude_a_{Side}");
            var un = Vector3.Normalize(C.Now($"j_ude_b_{Side}").Pos - now.Pos);
            var ua = Vector3.Normalize(C.Rest($"j_ude_b_{Side}").Pos - anim.Pos);
            var swing = DeformMath.FromTo(ua, un);
            var twist = Quaternion.Normalize(now.Rot * Quaternion.Conjugate(Quaternion.Normalize(swing * anim.Rot)));
            var w = Math.Clamp(MathF.Abs(twist.W), 0f, 1f);
            return 2f * MathF.Acos(w) / Deg;
        }

        public (Vector3 Elbow, Vector3 Wrist) Offsets()
            => (C.WorldNow($"j_ude_b_{Side}") - C.World(C.Rest($"j_ude_b_{Side}").Pos), C.WorldNow($"j_te_{Side}") - C.World(C.Rest($"j_te_{Side}").Pos));
    }

    internal sealed class Result
    {
        public string Name = string.Empty;
        public float Fps, Grab, Seconds;
        public float Held, HeldNear, Both, Odd;
        public int Takes, LetGos, NewPairs, SameSide, WrongPair, ShortHolds, Dips, SoftDips, Segments;
        public float ElbowStep, WristStep, Pop, HingeStep;
        public string HingeStepAt = "";
        public string ElbowStepAt = "", PopAt = "";
        public float MaxFlex, MaxHinge, MaxBehind, MaxRoll, MaxWristBack, MaxCrossed;
        public string FlexAt = "", HingeAt = "", BehindAt = "", RollAt = "", BackAt = "", CrossAt = "";
        public int Wrong, Folded140, Behind50, Behind40, Roll55, BackFrames, CrossFrames, Sideways60;
        public float PalmMax, OnForearm, PalmW, OnForearmW;
        public int PalmFarW;
        public string PalmWAt = "";
        public int PalmFar;
        public string PalmAt = "";
        public float BesideMin = 9f, BesideMax, CompLateral, BesideRunMin = 9f, BesideRunMax, BesideRunMaxStep;
        public float LastBeside = -1f;
        public List<string> Log = new();
        public float WeightMinWhileFirm = 1f;

        /// <summary> Seconds the two walk beside each other (see <see cref="BesideWithin"/>) after the first hold began, and seconds of those the near pair holds firmly. </summary>
        public float BesideTime, FirmBeside;

        /// <summary> When the first hold began, in seconds (negative: never); pairs taking hold after that; pairs letting go. </summary>
        public float FirstTake = -1f;
        public int Retakes, PairLetGos;
    }

    /// <summary>
    /// Beside each other: each body's middle within this many degrees of the line of the other's shoulders, seen from its
    /// own middle, and no further off than the host walks them plus <see cref="BesideSlack"/> metres.
    /// </summary>
    public const float BesideWithin = 30f, BesideSlack = 0.25f;

    private static float TurnOf(HandState h) => h.QuickTurn / Deg;

    private static Vector3 Forward(float h) => new(MathF.Sin(h), 0f, MathF.Cos(h));

    private static void Gait(Body b, float speed, float dt, float swing, float rate, float phaseOffset, float s)
    {
        b.Cycle += (speed > 3f ? 9f : 6.5f) * rate * dt;
        var walk = Math.Clamp(MathF.Abs(speed) / Steering.WalkSpeed, 0f, 1f);
        var run = Math.Clamp((MathF.Abs(speed) - Steering.WalkSpeed) / (Steering.RunSpeed - Steering.WalkSpeed), 0f, 1f);
        foreach (var side in new[] { "r", "l" })
        {
            var ph = b.Cycle + phaseOffset + (side == "r" ? 0f : MathF.PI);
            var sw = MathF.Sin(ph);
            var seed = side == "r" ? 0.3f : 2.1f;
            (float, float, float, float) idle = (3f * MathF.Sin(s * 1.3f + seed), 2f + 2f * MathF.Sin(s * 0.9f + seed), 6f + 4f * MathF.Sin(s * 1.1f + seed), 5f * MathF.Sin(s * 0.7f + seed));
            (float, float, float, float) wk = (28f * swing * sw, 4f, 12f + 10f * sw, 12f * sw);
            (float, float, float, float) rn = (38f * swing * sw, 8f, 70f + 15f * sw, 10f * sw);
            static (float, float, float, float) Mix((float, float, float, float) a, (float, float, float, float) c, float t)
                => (a.Item1 + (c.Item1 - a.Item1) * t, a.Item2 + (c.Item2 - a.Item2) * t, a.Item3 + (c.Item3 - a.Item3) * t, a.Item4 + (c.Item4 - a.Item4) * t);
            var p = Mix(Mix(idle, wk, walk), rn, run);
            (side == "r" ? b.R : b.L).Pose(p.Item1, p.Item2, p.Item3, p.Item4, 0f);
        }
    }

    private static float BobOf(Body b, float speed, float bob)
        => bob <= 0f ? 0f : -bob * Math.Clamp(MathF.Abs(speed) / Steering.WalkSpeed, 0f, 1.6f) * 0.5f * (1f - MathF.Cos(2f * b.Cycle));

    public static Result Play(Spec spec, float fps, float grab, bool trace = false)
    {
        var rig = new Rig();
        var a = new Body { C = FakeCharacter.WithSockets(Vector3.Zero, 0f, spec.UserScale), Scale = spec.UserScale, Label = "A" };
        var beside0 = HandInHand.Beside;
        var start = HandInHand.Spot(Vector3.Zero, 0f, spec.StartRight, beside0);
        var b = new Body { C = FakeCharacter.WithSockets(start, 0f, spec.Scale), Scale = spec.Scale, Label = "B" };
        foreach (var body in new[] { a, b })
        {
            body.M = rig.W.Add(body.C, body.Label);
            body.M.Setup.Hugs = false;
            foreach (var hand in body.M.Setup.Hands!)
            {
                hand.Touch = false;
                hand.GrabDistance = grab;
            }

            body.R = new ArmMover(body.C, "r");
            body.L = new ArmMover(body.C, "l");
            body.Arms = [new Arm(body.C, "r", body.Label + "r"), new Arm(body.C, "l", body.Label + "l")];
            rig.Bodies.Add(body);
        }

        a.M.IsLocal = true;
        b.M.Kin = Kin.Pair;
        b.M.HandInHand = true;
        b.Steer.Place(start, 0f);

        var r = new Result { Name = spec.Name, Fps = fps, Grab = grab, Seconds = spec.Seconds };
        var dt = 1f / fps;
        var noted = 0;
        var prevPartner = new Dictionary<HandState, HandState?>();
        var firmSince = new Dictionary<(HandState, HandState), float>();
        var dip = new Dictionary<HandState, (float Peak, bool Low, bool SoftLow)>();
        var k = 0;
        var (settled, besideRead) = (HandInHand.Beside, false);
        var lateralPrev = float.NaN;
        var lateralSum = 0f;
        var lateralN = 0;
        for (var s = 0f; s < spec.Seconds; s += dt, k++)
        {
            rig.Dt = dt;

            // The user.
            var (speed, turn) = spec.User(s);
            rig.Speed += Math.Clamp(speed - rig.Speed, -12f * dt, 9f * dt);
            rig.Facing += turn * Deg * dt;
            rig.User += Forward(rig.Facing) * (rig.Speed * dt);
            Gait(a, rig.Speed, dt, spec.UserSwing, 1f, 0f, s);
            a.C.Place(rig.User + new Vector3(0f, BobOf(a, rig.Speed, spec.Bob), 0f), rig.Facing / Deg, spec.UserScale);
            rig.Head.Update(rig.User, rig.Facing, dt);

            // The companion, as the host steers it.
            {
                // As the host has it: read from the two bodies once both are there, then settling on what they ask for.
                var beside = HandInHand.Beside;
                if (LinkEngine.HandInHandBody(a.M, out _, out _, out _) && LinkEngine.HandInHandBody(b.M, out _, out _, out _))
                {
                    beside = settled = HandInHand.BesideSettled(settled, HandInHand.BesideFor(a.M, b.M), dt, !besideRead);
                    besideRead = true;
                }

                r.BesideMin = MathF.Min(r.BesideMin, beside);
                r.BesideMax = MathF.Max(r.BesideMax, beside);
                if (s > 2f && MathF.Abs(rig.Speed) > 1f)
                {
                    r.BesideRunMin = MathF.Min(r.BesideRunMin, beside);
                    r.BesideRunMax = MathF.Max(r.BesideRunMax, beside);
                    if (r.LastBeside > 0f)
                        r.BesideRunMaxStep = MathF.Max(r.BesideRunMaxStep, MathF.Abs(beside - r.LastBeside));
                }

                r.LastBeside = beside;
                b.Side = HandInHand.Side(true, true, b.Side ?? spec.StartRight, HandInHand.OnRight(rig.User, rig.Head.Angle, b.Steer.Position));
                b.M.HandInHandSide = (b.Side ?? spec.StartRight) ? 1 : -1;
                b.Steer.FollowBeside(HandInHand.Spot(rig.User, rig.Head.Angle, b.Side ?? spec.StartRight, beside), rig.User, rig.Head.Angle, dt, rig.Head.Speed);
                Gait(b, b.Steer.Speed, dt, spec.CompSwing, spec.CompRate, spec.CompPhase, s + 1.7f);
                b.C.Place(b.Steer.Position + new Vector3(0f, BobOf(b, b.Steer.Speed, spec.Bob), 0f), b.Steer.Facing / Deg, spec.Scale);

                // Sideways wobble of the companion against the user's heading (steady walking only).
                var right = new Vector3(-MathF.Cos(rig.Head.Angle), 0f, MathF.Sin(rig.Head.Angle));
                var lateral = Vector3.Dot(b.Steer.Position - rig.User, right);
                if (!float.IsNaN(lateralPrev) && rig.Speed > 1f)
                {
                    lateralSum += MathF.Abs(lateral - lateralPrev) / dt;
                    lateralN++;
                }

                lateralPrev = lateral;
            }

            rig.W.Frame(dt);

            // ---- pairs ----
            var aHands = a.M.Hands.Where(h => h.Standard).ToList();
            var bHands = b.M.Hands.Where(h => h.Standard).ToList();
            var nearRight = b.Side ?? spec.StartRight; // the user's hand on B's side
            var firmCount = 0;
            foreach (var ha in aHands)
            {
                foreach (var hb in bHands)
                {
                    var agreed = ReferenceEquals(ha.Partner, hb) && ReferenceEquals(hb.Partner, ha);
                    var firm = agreed && MathF.Min(ha.Weight, hb.Weight) > 0.5f;
                    var near = ha.IsRight == nearRight && hb.IsRight != nearRight;
                    if (firm)
                    {
                        firmCount++;
                        r.Held += dt;
                        if (near)
                            r.HeldNear += dt;
                        else
                            r.Odd += dt;
                        firmSince.TryAdd((ha, hb), s);
                    }
                    else if (firmSince.Remove((ha, hb), out var since))
                    {
                        r.Segments++;
                        if (s - since < 1f)
                            r.ShortHolds++;
                        if (trace)
                            r.Log.Add(N($"{s,6:F2} firm hold {ha.Owner.Label}{(ha.IsRight ? "R" : "L")}-{hb.Owner.Label}{(hb.IsRight ? "R" : "L")} ended after {s - since:F2} s"));
                    }

                    var paired = ReferenceEquals(ha.Partner, hb) || ReferenceEquals(hb.Partner, ha);
                    var wasA = prevPartner.TryGetValue(ha, out var pa) && ReferenceEquals(pa, hb);
                    var wasB = prevPartner.TryGetValue(hb, out var pb) && ReferenceEquals(pb, ha);
                    if (!paired && (wasA || wasB))
                        r.PairLetGos++;
                    if (paired && !wasA && !wasB)
                    {
                        r.NewPairs++;
                        if (r.FirstTake < 0f)
                            r.FirstTake = s;
                        else
                            r.Retakes++;
                        if (ha.IsRight == hb.IsRight)
                            r.SameSide++;
                        if (!near)
                            r.WrongPair++;
                        if (trace || r.Log.Count < 30)
                            r.Log.Add(N($"{s,6:F2} new pair A{(ha.IsRight ? "R" : "L")}-B{(hb.IsRight ? "R" : "L")}{(near ? "" : " [not near]")}"));
                    }
                }
            }

            if (firmCount >= 2)
                r.Both += dt;

            // Beside each other, once the first hold began: how much of that time the near pair holds firmly.
            if (r.FirstTake >= 0f && BesideNow(a.C, b.C, r.LastBeside))
            {
                r.BesideTime += dt;
                if (aHands.Any(ha => ha.IsRight == nearRight && ha.Partner is { } hb && hb.IsRight != nearRight && ReferenceEquals(hb.Partner, ha) && MathF.Min(ha.Weight, hb.Weight) > 0.5f))
                    r.FirmBeside += dt;
            }

            // Dips: a held hand of the user's whose weight falls and comes back while still paired.
            foreach (var h in aHands)
            {
                if (h.Partner == null || !ReferenceEquals(h.Partner.Partner, h))
                {
                    dip.Remove(h);
                    continue;
                }

                var (peak, low, softLow) = dip.TryGetValue(h, out var d) ? d : (h.Weight, false, false);
                if (h.Weight >= 0.9f)
                {
                    if (low)
                    {
                        r.Dips++;
                        if (trace || r.Log.Count < 30)
                            r.Log.Add(N($"{s,6:F2} dip (below 0.6) of A{(h.IsRight ? "R" : "L")}"));
                    }
                    else if (softLow)
                    {
                        r.SoftDips++;
                        if (trace)
                            r.Log.Add(N($"{s,6:F2} soft dip (below 0.8) of A{(h.IsRight ? "R" : "L")}"));
                    }

                    (peak, low, softLow) = (1f, false, false);
                }
                else if (peak >= 0.9f)
                {
                    low |= h.Weight < 0.6f;
                    softLow |= h.Weight < 0.8f;
                }

                dip[h] = (peak, low, softLow);
            }

            foreach (var h in aHands.Concat(bHands))
                prevPartner[h] = h.Partner;

            for (; noted < rig.W.Notes.Count; noted++)
            {
                var note = rig.W.Notes[noted];
                if (note.Contains(" takes ", StringComparison.Ordinal))
                    r.Takes++;
                else if (note.Contains(" lets go of ", StringComparison.Ordinal))
                    r.LetGos++;
                if (trace)
                    r.Log.Add(N($"{s,6:F2} note: {note}"));
            }

            // ---- arms ----
            foreach (var body in rig.Bodies)
            {
                foreach (var arm in body.Arms)
                {
                    var state = body.M.Hands.FirstOrDefault(h => h.Setup.End == $"j_te_{arm.Side}");
                    var w = state?.Weight ?? 0f;
                    var (eo, wo) = arm.Offsets();
                    if (arm.HasLast && (w > 0f || arm.LastWeight > 0f))
                    {
                        var per60 = (1f / 60f) / dt;
                        var es = Vector3.Distance(eo, arm.LastElbowOff) / body.Scale * 1000f * MathF.Min(1f, per60);
                        var ws = Vector3.Distance(wo, arm.LastWristOff) / body.Scale * 1000f * MathF.Min(1f, per60);
                        if (es > r.ElbowStep)
                            (r.ElbowStep, r.ElbowStepAt) = (es, N($"{spec.Name} {arm.Label} f{k} s{s:F2} w{arm.LastWeight:F2}->{w:F2}"));
                        r.WristStep = MathF.Max(r.WristStep, ws);
                        if (w <= 0f && arm.LastWeight > 0f)
                        {
                            var pop = MathF.Max(Vector3.Distance(eo, arm.LastElbowOff), Vector3.Distance(wo, arm.LastWristOff)) * 1000f;
                            if (pop > r.Pop)
                                (r.Pop, r.PopAt) = (pop, N($"{arm.Label} f{k} s{s:F2} last w{arm.LastWeight:F3}"));
                        }
                    }

                    var hingeNow = arm.Bend(false).Hinge;
                    if ((w > 0f || arm.LastWeight > 0f) && !float.IsNaN(hingeNow) && !float.IsNaN(arm.LastHinge))
                    {
                        var hs = MathF.Abs(hingeNow - arm.LastHinge);
                        hs = MathF.Min(hs, 360f - hs) * MathF.Min(1f, (1f / 60f) / dt);
                        if (hs > r.HingeStep && MathF.Max(w, arm.LastWeight) > 0.02f)
                            (r.HingeStep, r.HingeStepAt) = (hs, N($"{arm.Label} f{k} s{s:F2} w{arm.LastWeight:F2}->{w:F2} flex {arm.Bend(false).Flex:F0}"));
                    }

                    arm.LastHinge = hingeNow;
                    (arm.LastElbowOff, arm.LastWristOff, arm.LastWeight, arm.HasLast) = (eo, wo, w, true);
                    if (w <= 0.3f || state?.Partner == null)
                        continue;

                    var (flex, hinge) = arm.Bend(false);
                    var (flexAnim, _) = arm.Bend(true);
                    var (behind, behindAnim, across) = arm.Shoulder();
                    var (wristBack, crossed) = arm.Wrist(body.Scale);
                    var roll = arm.Roll();
                    var where = N($"{spec.Name} {arm.Label} f{k} s{s:F2} w{w:F2}");
                    if (flex > r.MaxFlex)
                        (r.MaxFlex, r.FlexAt) = (flex, where + N($" anim {flexAnim:F0}"));
                    if (flex > 140f && flex > flexAnim + 10f)
                        r.Folded140++;
                    if (!float.IsNaN(hinge))
                    {
                        if (MathF.Abs(hinge) > r.MaxHinge)
                            (r.MaxHinge, r.HingeAt) = (MathF.Abs(hinge), where + N($" flex {flex:F0}"));
                        if (MathF.Abs(hinge) > 90f && flex > 25f)
                            r.Wrong++;
                        if (MathF.Abs(hinge) > 60f && flex > 25f)
                            r.Sideways60++;
                    }

                    var beyond = behind - MathF.Max(behindAnim, 0f);
                    if (behind > r.MaxBehind && beyond > 0f)
                        (r.MaxBehind, r.BehindAt) = (behind, where + N($" anim {behindAnim:F0}"));
                    if (behind > 50f && beyond > 0f)
                        r.Behind50++;
                    if (behind > 40f && beyond > 0f)
                        r.Behind40++;
                    if (roll > r.MaxRoll)
                        (r.MaxRoll, r.RollAt) = (roll, where);
                    if (roll > 55f)
                        r.Roll55++;
                    var back = wristBack / body.Scale;
                    if (back > r.MaxWristBack)
                        (r.MaxWristBack, r.BackAt) = (back, where);
                    if (back > 0.10f)
                        r.BackFrames++;
                    var cross = crossed / body.Scale;
                    if (cross > r.MaxCrossed)
                        (r.MaxCrossed, r.CrossAt) = (cross, where);
                    if (cross > 0.03f)
                        r.CrossFrames++;
                }
            }

            if (Dump > 0 && k % Dump == 0)
            {
                var hd = aHands.FirstOrDefault(h => h.Partner != null) ?? aHands.First(h => h.IsRight == nearRight);
                var right2 = new Vector3(-MathF.Cos(rig.Facing), 0f, MathF.Sin(rig.Facing));
                var rel = b.Steer.Position - rig.User;
                var hb2 = hd.Partner;
                var palmD = -1f;
                if (hb2 != null)
                {
                    var pp = new HandBody(a.C, hd.IsRight ? "r" : "l");
                    var qq = new HandBody(b.C, hb2.IsRight ? "r" : "l");
                    palmD = Vector3.Distance((pp.Palm[0] + pp.Palm[1] + pp.Palm[2] + pp.Palm[3]) * 0.25f, (qq.Palm[0] + qq.Palm[1] + qq.Palm[2] + qq.Palm[3]) * 0.25f) * 100f;
                }

                if (s >= DumpFrom && s <= DumpTo)
                Console.WriteLine(N($"   f{k,5} s{s,6:F2} palms {palmD:F1} A{(hd.IsRight ? "R" : "L")} w{hd.Weight:F2} strain {hd.Strain * 100f:F1} heldgap {hd.HeldGap * 100f:F1} grip {(hb2 != null ? Vector3.Distance(hd.GripWorld, hb2.GripWorld) * 100f : -1f):F1} bw {(hb2?.Weight ?? 0f):F2} bstrain {(hb2 != null ? hb2.Strain : 0f) * 100f:F1} | B side {Vector3.Dot(rel, right2) * 100f:F0} fwd {Vector3.Dot(rel, Forward(rig.Facing)) * 100f:F0} cm, B facing-user {(b.Steer.Facing - rig.Facing) / Deg:F0} turnA {TurnOf(hd):F2} turnB {(hb2 != null ? TurnOf(hb2) : 0f):F2} wanted {(hd.Wanted != null)} | elbowoff {a.Arms[hd.IsRight ? 0 : 1].Offsets().Elbow.Length() * 100f:F1} wristoff {a.Arms[hd.IsRight ? 0 : 1].Offsets().Wrist.Length() * 100f:F1} flex {a.Arms[hd.IsRight ? 0 : 1].Bend(false).Flex:F0} hinge {a.Arms[hd.IsRight ? 0 : 1].Bend(false).Hinge:F0} behind {a.Arms[hd.IsRight ? 0 : 1].Shoulder().Behind:F0}"));
            }

            // ---- palms ----
            foreach (var ha in aHands)
            {
                if (ha.Partner is not { } hb || !ReferenceEquals(hb.Partner, ha) || MathF.Min(ha.Weight, hb.Weight) < 0.9f)
                    continue;
                var p = new HandBody(a.C, ha.IsRight ? "r" : "l");
                var q = new HandBody(b.C, hb.IsRight ? "r" : "l");
                var pm = (p.Palm[0] + p.Palm[1] + p.Palm[2] + p.Palm[3]) * 0.25f;
                var qm = (q.Palm[0] + q.Palm[1] + q.Palm[2] + q.Palm[3]) * 0.25f;
                var apart = Vector3.Distance(pm, qm);
                if (apart > r.PalmMax)
                    (r.PalmMax, r.PalmAt) = (apart, N($"f{k} s{s:F2}"));
                if (apart > 0.10f)
                    r.PalmFar++;
                var toFore = MathF.Min(Geo.PointSegment(pm, q.Elbow, q.Wrist - Vector3.Normalize(q.Wrist - q.Elbow) * 0.02f), 9f);
                var toFore2 = MathF.Min(Geo.PointSegment(qm, p.Elbow, p.Wrist - Vector3.Normalize(p.Wrist - p.Elbow) * 0.02f), 9f);
                r.OnForearm = MathF.Max(r.OnForearm, MathF.Max(apart - toFore, apart - toFore2));
                if (ReferenceEquals(ha.Wanted, hb) && ReferenceEquals(hb.Wanted, ha))
                {
                    if (apart > r.PalmW)
                        (r.PalmW, r.PalmWAt) = (apart, N($"f{k} s{s:F2}"));
                    if (apart > 0.10f)
                        r.PalmFarW++;
                    r.OnForearmW = MathF.Max(r.OnForearmW, MathF.Max(apart - toFore, apart - toFore2));
                }
            }
        }

        r.CompLateral = lateralN > 0 ? lateralSum / lateralN : 0f;
        a.C.Dispose();
        b.C.Dispose();
        return r;
    }

    /// <summary> The two bodies walk beside each other just now (see <see cref="BesideWithin"/>), by their shoulders as shown. </summary>
    private static bool BesideNow(FakeCharacter a, FakeCharacter b, float beside)
    {
        static (Vector3 Middle, Vector3 Side) Line(FakeCharacter c)
        {
            var (right, left) = (c.WorldNow("j_ude_a_r"), c.WorldNow("j_ude_a_l"));
            var side = right - left;
            side.Y = 0f;
            return ((right + left) * 0.5f, Vector3.Normalize(side));
        }

        var (middleA, sideA) = Line(a);
        var (middleB, sideB) = Line(b);
        var apart = middleB - middleA;
        apart.Y = 0f;
        var distance = apart.Length();
        if (distance < 1e-4f || distance > beside + BesideSlack)
            return false;

        var cos = MathF.Cos(BesideWithin * Deg);
        return MathF.Abs(Vector3.Dot(apart, sideA)) >= distance * cos && MathF.Abs(Vector3.Dot(apart, sideB)) >= distance * cos;
    }

    public static string Line(Result r)
    {
        var min = r.Seconds / 60f;
        var after = MathF.Max(1e-3f, r.Seconds - MathF.Max(0f, r.FirstTake)) / 60f;
        return N($"{r.Name} | {r.Fps:F0}fps g{r.Grab:F1} | firm beside {(r.BesideTime > 0f ? r.FirmBeside / r.BesideTime * 100f : 0f):F0}% of {r.BesideTime:F1}s, first take {r.FirstTake:F1}s, then {r.Retakes} takes ({r.Retakes / after:F1}/min), {r.PairLetGos} lets go\n     held {r.Held:F1}/{r.Seconds:F0}s near {r.HeldNear:F1} odd {r.Odd:F1} both {r.Both:F1} | takes/min {r.Takes / min:F1} letgo/min {r.LetGos / min:F1} newpairs {r.NewPairs} same {r.SameSide} notnear {r.WrongPair} segs {r.Segments} short {r.ShortHolds} dips {r.Dips} soft {r.SoftDips} | beside {r.BesideMin * 100f:F0}-{r.BesideMax * 100f:F0}cm lat {r.CompLateral * 100f:F0}cm/s moving beside {r.BesideRunMin * 100f:F1}-{r.BesideRunMax * 100f:F1}cm step {r.BesideRunMaxStep * 100f:F1}cm\n")
               + N($"     jumps: elbow {r.ElbowStep:F0} wrist {r.WristStep:F0} mm/60th, pop {r.Pop:F0} mm ({r.PopAt}) hingestep {r.HingeStep:F0} ({r.HingeStepAt}) | flex max {r.MaxFlex:F0} (>140: {r.Folded140}) hinge max {r.MaxHinge:F0} wrong {r.Wrong} side60 {r.Sideways60} | behind max {r.MaxBehind:F0} (>40 {r.Behind40}, >50 {r.Behind50}) roll {r.MaxRoll:F0} (>55 {r.Roll55}) | wrist back {r.MaxWristBack * 100f:F0}cm ({r.BackFrames}) crossed {r.MaxCrossed * 100f:F0}cm ({r.CrossFrames}) | palms {r.PalmMax * 100f:F1}cm ({r.PalmFar} fr >10) forearm {r.OnForearm * 100f:F1}cm at {r.PalmAt} | wanted palms {r.PalmW * 100f:F1}cm ({r.PalmFarW} fr >10) forearmW {r.OnForearmW * 100f:F1}cm at {r.PalmWAt}\n")
               + N($"     at: step {r.ElbowStepAt}; flex {r.FlexAt}; hinge {r.HingeAt}; behind {r.BehindAt}; roll {r.RollAt}; back {r.BackAt}; cross {r.CrossAt}");
    }

    // ---- scenes ----

    private static Func<float, (float, float)> Legs(params (float From, float Speed, float Turn)[] legs)
        => s => { var l = legs.Last(x => x.From <= s); return (l.Speed, l.Turn); };

    /// <summary> Turn by <paramref name="degrees"/> at <paramref name="rate"/> deg/s starting at each of <paramref name="at"/>, alternating sign if <paramref name="zig"/>. </summary>
    private static Func<float, (float, float)> Turns(float speed, float[] at, float degrees, float rate, bool zig, float startWalk = 1f)
        => s =>
        {
            var v = s < startWalk ? 0f : speed;
            for (var i = 0; i < at.Length; i++)
            {
                var len = MathF.Abs(degrees) / rate;
                if (s >= at[i] && s < at[i] + len)
                    return (v, rate * MathF.Sign(degrees) * (zig && i % 2 == 1 ? -1f : 1f));
            }

            return (v, 0f);
        };

    public static int Dump;
    public static float DumpFrom = 0f, DumpTo = 1e9f;

    public static List<Spec> Specs()
    {
        var specs = new List<Spec>();
        var sizes = new (float U, float C)[] { (1f, 1f), (1f, 1.33f), (0.8f, 1.33f), (1f, 1.5f), (1f, 0.75f), (1.2f, 0.85f), (1f, 1.1f) };
        var every = Enumerable.Range(0, 9).Select(i => 2.5f + i * 2.5f).ToArray();
        foreach (var (u, c) in sizes)
        {
            foreach (var right in new[] { true, false })
            {
                var side = right ? "R" : "L";
                var tag = N($"A{u:F2} B{c:F2} B{side}");

                // Zigzag 45-degree direction changes at game-like turn speeds.
                foreach (var rate in new[] { 240f, 720f })
                    specs.Add(new Spec { Name = N($"zigzag45@{rate:F0} {tag}"), UserScale = u, Scale = c, StartRight = right, User = Turns(Steering.WalkSpeed, every, 45f, rate, true) });

                // Street corners: 90 degrees every 5 s, all one way (B outside on one side, inside on the other).
                specs.Add(new Spec { Name = N($"corners90@480 {tag}"), UserScale = u, Scale = c, StartRight = right, Sharp = true, User = Turns(Steering.WalkSpeed, [4f, 9f, 14f, 19f], 90f, 480f, false) });

                // Mouse steering: smooth, varying turn (peaks 150 deg/s).
                specs.Add(new Spec { Name = N($"mouse-steer {tag}"), UserScale = u, Scale = c, StartRight = right, User = s => (s < 1f ? 0f : Steering.WalkSpeed, s < 1f ? 0f : 150f * MathF.Sin(s * 1.3f) * MathF.Sin(s * 0.37f)) });

                // Straight walk with the shoulders bobbing as the game's walk does; swing in step.
                specs.Add(new Spec { Name = N($"straight bob3 instep {tag}"), UserScale = u, Scale = c, StartRight = right, Bob = 0.03f, CompPhase = MathF.PI, CompRate = 1f, CompSwing = 1.3f, User = Legs((0f, 0f, 0f), (1f, Steering.WalkSpeed, 0f)) });

                // Run with gentle turns, then walk, stop, walk.
                specs.Add(new Spec { Name = N($"run-walk-stop {tag}"), UserScale = u, Scale = c, StartRight = right, Bob = 0.03f, User = Legs((0f, 0f, 0f), (1f, Steering.RunSpeed, 0f), (5f, Steering.RunSpeed, 25f), (8f, Steering.WalkSpeed, 0f), (12f, 0f, 0f), (13.5f, Steering.WalkSpeed, -30f), (17f, Steering.WalkSpeed, 0f), (22f, 0f, 0f)) });
            }
        }

        // Small direction changes (a gamepad stick, W to W+A), same size and the user's companion size.
        foreach (var c in new[] { 1f, 1.33f })
            foreach (var deg in new[] { 10f, 20f, 30f, 45f, 90f })
                foreach (var rate in new[] { 120f, 170f, 240f, 360f, 720f })
                    specs.Add(new Spec { Name = N($"sweep zz{deg:F0}@{rate:F0} B{c:F2}"), Scale = c, StartRight = true, Sharp = deg > 60f, User = Turns(Steering.WalkSpeed, every, deg, rate, true) });

        // Extreme sizes: a small user with a big companion and the other way round.
        foreach (var (u, c) in new[] { (0.6f, 1.5f), (1.5f, 0.6f), (0.7f, 1.33f) })
            foreach (var right in new[] { true, false })
            {
                var tag = N($"A{u:F2} B{c:F2} B{(right ? "R" : "L")}");
                specs.Add(new Spec { Name = N($"extreme straight {tag}"), UserScale = u, Scale = c, StartRight = right, Bob = 0.03f, CompRate = 1.07f, User = Legs((0f, 0f, 0f), (1f, Steering.WalkSpeed, 0f), (14f, 0f, 0f), (16f, Steering.WalkSpeed, 0f)) });
                specs.Add(new Spec { Name = N($"extreme mouse-steer {tag}"), UserScale = u, Scale = c, StartRight = right, User = s => (s < 1f ? 0f : Steering.WalkSpeed, s < 1f ? 0f : 150f * MathF.Sin(s * 1.3f) * MathF.Sin(s * 0.37f)) });
                specs.Add(new Spec { Name = N($"extreme corners90@480 {tag}"), UserScale = u, Scale = c, StartRight = right, Sharp = true, User = Turns(Steering.WalkSpeed, [4f, 9f, 14f, 19f], 90f, 480f, false) });
            }

        // Backpedal (standard-mode right-mouse S): facing stays, moving backward.
        foreach (var c in new[] { 1f, 1.33f })
            specs.Add(new Spec { Name = N($"backpedal B{c:F2}"), Scale = c, User = Legs((0f, 0f, 0f), (1f, Steering.WalkSpeed, 0f), (5f, -1.6f, 0f), (9f, Steering.WalkSpeed, 0f), (13f, 0f, 0f)), Seconds = 15f });

        return specs;
    }

    public static void Probe(string? only, float[] rates, float[] grabs, bool trace)
    {
        foreach (var spec in Specs())
        {
            if (only != null && !only.Split('|').All(w => spec.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                continue;
            foreach (var grab in grabs)
            {
                foreach (var fps in rates)
                {
                    var r = Play(spec, fps, grab, trace);
                    Console.WriteLine(Line(r));
                    foreach (var line in r.Log.Take(trace ? 100000 : 8))
                        Console.WriteLine("        " + line);
                }
            }
        }
    }

    // ---- the checks ----

    /// <summary>
    /// Walking with ordinary steering, a companion of the user's size or 1.33 times it: pairs taking hold a minute after
    /// the first, at most; and the share of the time the two walk beside each other (see <see cref="BesideWithin"/>)
    /// that the near pair holds firmly, at least. 0.19.1's fix let go and took hold again on every steering turn of 10 to
    /// 45 degrees (up to 19 takes a minute) and held a 1.33 companion firmly a third of the time.
    /// </summary>
    public const float RetakesMost = 2f, FirmBesideLeast = 0.85f;

    /// <summary> Seconds of firm holds by anything but the near pair, or of two pairs at once, at most. </summary>
    public const float OddMost = 0.5f;

    /// <summary> How far the arm jumps onto its animation as a hold ends, at most, in millimetres. </summary>
    public const float PopMost = 30f;

    /// <summary>
    /// Frames, as at 60 a second, a hold both hands want and have all but fully (0.9) may have its palms more than 10 cm
    /// apart: the moment the arms take to give way when a quick turn leaves the companion out of reach (the review of
    /// 0.19.1's fix: 27 frames at 144 a second, 11 as at 60, with a companion 1.5 times the user's size).
    /// </summary>
    public const float PalmFarMost = 9f;

    /// <summary> How far the distance the host walks the companion at changes in a frame while both move, at most, in metres as at 60 frames a second: the walk's bob does not wobble it (8.6 cm a frame before it settled). </summary>
    public const float BesideStepMost = 0.005f;

    /// <summary> The upper arm behind the line of the shoulders beyond the animation, at most, in degrees. </summary>
    public const float BehindMost = LinkEngine.WalkUpperBackMost + LinkEngine.WalkUpperBackOver + 1f;

    /// <summary> The user's size and the companion's are the ones the hold is promised for: the same, or the companion a third bigger. </summary>
    private static bool Promised(Spec spec) => MathF.Abs(spec.UserScale - 1f) < 0.01f && (MathF.Abs(spec.Scale - 1f) < 0.01f || MathF.Abs(spec.Scale - 1.33f) < 0.01f);

    /// <summary> What one run of one scene is held to; each with its name and whether it is met. </summary>
    public static IEnumerable<(string What, bool Ok)> Checks(Spec spec, Result r)
    {
        var at60 = 60f / r.Fps;
        yield return (N($"only the near pair ({r.Odd:F1} s others, {r.Both:F1} s both, {r.WrongPair} other pairs taken, {r.SameSide} same-side)"),
            r.Odd <= OddMost && r.Both <= OddMost && r.WrongPair == 0 && r.SameSide == 0);
        if (!spec.Sharp && Promised(spec))
        {
            var after = MathF.Max(1e-3f, r.Seconds - MathF.Max(0f, r.FirstTake)) / 60f;
            var firm = r.BesideTime > 0f ? r.FirmBeside / r.BesideTime : 0f;
            yield return (N($"steering keeps hold ({r.Retakes} takes after the first, {r.Retakes / after:F1} a minute, at most {RetakesMost:F0}; firm {firm * 100f:F0} % of the {r.BesideTime:F1} s beside each other, at least {FirmBesideLeast * 100f:F0})"),
                r.FirstTake >= 0f && r.Retakes / after <= RetakesMost && firm >= FirmBesideLeast && r.BesideTime > 0.5f * r.Seconds);
        }

        yield return (N($"elbows bend the right way ({r.Wrong} frames past 90 degrees off the hinge, {r.MaxHinge:F0} at most; {r.Folded140} folded past 140), the upper arm {r.MaxBehind:F0} degrees behind at most"),
            r.Wrong == 0 && r.Folded140 == 0 && r.MaxBehind <= BehindMost);
        yield return (N($"a hold ends without a jump ({r.Pop:F0} mm onto the animation, {r.PopAt})"), r.Pop <= PopMost);
        yield return (N($"hands that hold touch ({r.PalmW * 100f:F1} cm palm to palm at most in a hold both want, {r.PalmFarW} frames past 10 cm, at {r.PalmWAt})"), r.PalmFarW * at60 <= PalmFarMost);
        if (spec.Bob > 0f)
            yield return (N($"the walk's bob does not wobble how far out it walks ({r.BesideRunMaxStep * at60 * 100f:F2} cm a frame at most, {r.BesideRunMin * 100f:F1} to {r.BesideRunMax * 100f:F1} cm while moving)"), r.BesideRunMaxStep * at60 <= BesideStepMost);
    }

    /// <summary>
    /// The runs HandInHandTests holds to <see cref="Checks"/>: zigzags of 10 to 45 degrees at 240 to 720 degrees a second,
    /// mouse steering, a straight walk and a run with the shoulders bobbing, backpedalling and street corners, with a
    /// companion of the user's size and of 1.33 times it at 60 frames a second, the mouse steering and the quickest
    /// zigzag also at 30 and 144; a run with one 1.1 times the user's size, whose walking distance the bob wobbled; and
    /// bigger gaps in size, for the elbows and the palms.
    /// </summary>
    public static IEnumerable<(Spec Spec, float Fps)> Held()
    {
        var specs = Specs();
        Spec Find(string name) => specs.First(s => s.Name == name);
        foreach (var size in new[] { "B1.00", "B1.33" })
        {
            foreach (var name in new[] { $"zigzag45@240 A1.00 {size} BR", $"zigzag45@720 A1.00 {size} BR", $"zigzag45@720 A1.00 {size} BL", $"mouse-steer A1.00 {size} BR", $"mouse-steer A1.00 {size} BL", $"straight bob3 instep A1.00 {size} BR", $"run-walk-stop A1.00 {size} BL", $"corners90@480 A1.00 {size} BR", $"sweep zz10@360 {size}", $"sweep zz20@720 {size}", $"sweep zz30@240 {size}", $"backpedal {size}" })
                yield return (Find(name), 60f);
            foreach (var fps in new[] { 30f, 144f })
            {
                yield return (Find($"mouse-steer A1.00 {size} BR"), fps);
                yield return (Find($"zigzag45@720 A1.00 {size} BL"), fps);
            }
        }

        yield return (Find("run-walk-stop A1.00 B1.10 BR"), 60f);

        // A big gap in size, as a user of 0.8 with a companion of 1.33 and a companion of 1.5: the elbow never bends the
        // wrong way round (the review: past 90 degrees off its hinge), and held hands touch (27 frames apart at 144).
        foreach (var fps in new[] { 60f, 144f })
        {
            yield return (Find("mouse-steer A0.80 B1.33 BR"), fps);
            yield return (Find("mouse-steer A0.80 B1.33 BL"), fps);
        }

        yield return (Find("run-walk-stop A1.00 B1.50 BL"), 144f);
    }

    /// <summary> Runs <see cref="Held"/> and lists what is not met ("steer checks"). </summary>
    public static void ProbeChecks()
    {
        var (runs, missed) = (0, 0);
        foreach (var (spec, fps) in Held())
        {
            var r = Play(spec, fps, 0.2f);
            runs++;
            foreach (var (what, ok) in Checks(spec, r))
            {
                if (!ok)
                    missed++;
                Console.WriteLine(N($"{(ok ? "ok  " : "FAIL")}  {spec.Name} at {fps:F0}: {what}"));
            }
        }

        Console.WriteLine(N($"{runs} runs, {missed} checks not met"));
    }

    // ---- not hand in hand: which pairs hold, standing still, round a body ----
    public static void Map4(float grab, float seconds)
    {
        var rows = new List<string>();
        foreach (var radius in new[] { 0.42f, 0.55f, 0.7f })
        {
            for (var angle = 0; angle < 360; angle += 30)
            {
                for (var yaw = 0; yaw < 360; yaw += 45)
                {
                    var at = new Vector3(MathF.Sin(angle * Deg), 0f, MathF.Cos(angle * Deg)) * radius;
                    using var ca = FakeCharacter.WithSockets(Vector3.Zero, 0f, 1f);
                    using var cb = FakeCharacter.WithSockets(at, yaw, 1f);
                    var w = new World { HandsEnabled = true };
                    var ma = w.Add(ca, "A");
                    var mb = w.Add(cb, "B");
                    ma.IsLocal = true;
                    mb.Kin = Kin.Pair;
                    foreach (var m in new[] { ma, mb })
                    {
                        m.Setup.Hugs = false;
                        foreach (var h in m.Setup.Hands!)
                        {
                            h.Touch = false;
                            h.GrabDistance = grab;
                        }
                    }

                    var ra = new ArmMover(ca, "r"); var la = new ArmMover(ca, "l"); var rb = new ArmMover(cb, "r"); var lb = new ArmMover(cb, "l");
                    var held = new Dictionary<string, float>();
                    var dt = 1f / 60f;
                    for (var s = 0f; s < seconds; s += dt)
                    {
                        ra.Pose(3f * MathF.Sin(s * 1.3f), 2f, 6f + 4f * MathF.Sin(s * 1.1f), 0f, 0f);
                        la.Pose(3f * MathF.Sin(s * 1.3f + 2f), 2f, 6f + 4f * MathF.Sin(s * 1.1f + 2f), 0f, 0f);
                        rb.Pose(3f * MathF.Sin(s * 1.2f + 1f), 2f, 6f + 4f * MathF.Sin(s * 1.0f), 0f, 0f);
                        lb.Pose(3f * MathF.Sin(s * 1.2f + 3f), 2f, 6f + 4f * MathF.Sin(s * 1.0f + 3f), 0f, 0f);
                        cb.Place(at + new Vector3(0.01f * MathF.Sin(s * 1.9f), 0f, 0f), yaw + 2f * MathF.Sin(s * 0.8f), 1f);
                        w.Frame(dt);
                        foreach (var ha in ma.Hands.Where(h => h.Standard))
                            foreach (var hb in mb.Hands.Where(h => h.Standard))
                                if (ReferenceEquals(ha.Partner, hb) && ReferenceEquals(hb.Partner, ha) && MathF.Min(ha.Weight, hb.Weight) > 0.5f)
                                {
                                    var key = (ha.IsRight ? "R" : "L") + "-" + (hb.IsRight ? "R" : "L");
                                    held[key] = (held.TryGetValue(key, out var v) ? v : 0f) + dt;
                                }
                    }

                    var says = string.Join(" ", held.Where(p => p.Value > 0.5f).OrderBy(p => p.Key).Select(p => N($"{p.Key}:{p.Value:F1}")));
                    var notes = w.Notes.Count(n => n.Contains(" takes ", StringComparison.Ordinal));
                    rows.Add(N($"r{radius:F2} at{angle,3} yaw{yaw,3} | {(says.Length == 0 ? "-" : says)} | takes {notes}"));
                }
            }
        }

        foreach (var row in rows)
            Console.WriteLine(row);
    }
}
