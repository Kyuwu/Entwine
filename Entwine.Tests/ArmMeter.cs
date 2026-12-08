using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The arm itself, frame by frame, as shown and as the animation has it: how far the elbow bends, which way it bends
/// against the upper arm bone's own hinge (as the skin at the elbow sees it), where the upper arm points against the
/// body (behind it, across it, up), where the wrist is against the body (behind the back, across the middle), how far
/// the upper arm bone is rolled beyond the animation, and how far the elbow jumps from one frame to the next beyond
/// what the animation does. Scout's meter for "breaking arms" (0.18).
/// </summary>
internal sealed class ArmMeter
{
    private const float Deg = 180f / MathF.PI;

    private readonly FakeCharacter body;
    private readonly string upper, lower, hand, otherUpper;
    public readonly string Side;
    public string Label { get; }

    // The upper arm bone as made: the elbow's direction and the way the forearm bends, both in the bone's own axes.
    private readonly Vector3 upperInBone, anteriorInBone;

    /// <summary> One frame of one arm. </summary>
    public struct Frame
    {
        /// <summary> Elbow flexion in degrees: 0 straight, 180 folded shut. </summary>
        public float Flex, FlexAnim;

        /// <summary>
        /// Which way the forearm bends round the upper arm bone, in degrees from the way it bends as made (its hinge): 0
        /// is the hinge's own way, 90 sideways, 180 the wrong way (backwards). NaN while the arm is almost straight.
        /// </summary>
        public float Hinge, HingeAnim;

        /// <summary> Upper arm direction against the body: behind the plane of the shoulders, toward the other side, up from horizontal; degrees. </summary>
        public float Behind, BehindAnim, Across, AcrossAnim, Elevation;

        /// <summary> The wrist against its own shoulder: metres behind the shoulders' plane, and half shoulder widths in toward the middle; shown and animated. </summary>
        public float WristBehind, WristInward, WristBehindAnim, WristInwardAnim;

        /// <summary> The elbow's way out from the shoulder-to-wrist line, against the body: up (1 straight up), front (1 straight forward). </summary>
        public float ElbowUp, ElbowFront;

        /// <summary> The upper arm bone's roll about its own length beyond the animation's, degrees. </summary>
        public float UpperRoll;

        /// <summary> The engine's own count of the forearm's roll beyond the animation (KeepForearm, held within 120) and the wrist's (within 195), degrees. </summary>
        public float ForearmRoll, WristRoll;

        /// <summary> How far the wrist and the elbow are from the spine (hips to neck), in metres (model): under the torso's own radius they are inside the body. </summary>
        public float WristToSpine, ElbowToSpine;

        /// <summary> Letting go, what-if: the wrist on an arc round the shoulder (direction turned, distance mixed) instead of the straight line, and how far that is from the spine. NaN otherwise. </summary>
        public float ArcToSpine;
        public float[] AltElbowToSpine;

        /// <summary> Elbow and wrist positions in model space, shown and animated. </summary>
        public Vector3 Elbow, ElbowAnim, Wrist, WristAnim;

        /// <summary> The body's place in the world: where its model's middle is and its model's three axes (scaled). </summary>
        public Vector3 Root, AxisX, AxisY, AxisZ;

        /// <summary> The wrist as shown, in the world; and the body of the hand it holds: where its middle is and the way it faces (zero when it holds none). </summary>
        public Vector3 WristWorld, PartnerRoot, PartnerFront;

        /// <summary> The hold's weight on this hand, and whether it rose or fell since last frame. </summary>
        public float Weight;
        public int Trend;
        public string Partner;

        /// <summary>
        /// What-ifs, for the same wrist as shown: the elbow placed by other rules (see <see cref="ArmMeter.Rules"/>), with
        /// the upper arm bone turned the shortest way from the animation's as the solver does; which way the elbow then
        /// bends against the bone's hinge, the elbow's way out (up, front) and where it is.
        /// </summary>
        public float[] AltHinge, AltUp, AltFront;
        public Vector3[] AltElbow;
    }

    /// <summary> The what-if rules for the elbow's side, in order. </summary>
    public static readonly string[] Rules = ["animation's elbow projected (the engine's own pick)", "animation's side carried with the arm's line", "the swung upper arm's own back (hinge true)", "down, back and out from the body"];

    public readonly List<Frame> Frames = new();

    public ArmMeter(FakeCharacter body, string side, string label)
    {
        this.body = body;
        Side = side;
        Label = label;
        (upper, lower, hand) = ($"j_ude_a_{side}", $"j_ude_b_{side}", $"j_te_{side}");
        otherUpper = side == "r" ? "j_ude_a_l" : "j_ude_a_r";
        var (u, l, h) = (body.Rest(upper), body.Rest(lower), body.Rest(hand));
        var inBone = Quaternion.Conjugate(u.Rot);
        upperInBone = Vector3.Normalize(Vector3.Transform(Vector3.Normalize(l.Pos - u.Pos), inBone));
        var forearm = Vector3.Normalize(Vector3.Transform(Vector3.Normalize(h.Pos - l.Pos), inBone));
        anteriorInBone = Vector3.Normalize(forearm - upperInBone * Vector3.Dot(forearm, upperInBone));
    }

    private static float Angle(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)) * Deg;

    /// <summary> Which way the forearm bends against the upper arm bone (see <see cref="Frame.Hinge"/>), and the flexion. </summary>
    private (float Flex, float Hinge) Bend(Quaternion upperRot, Vector3 s, Vector3 e, Vector3 w)
    {
        var inBone = Quaternion.Conjugate(upperRot);
        var u = Vector3.Normalize(Vector3.Transform(Vector3.Normalize(e - s), inBone));
        var f = Vector3.Normalize(Vector3.Transform(Vector3.Normalize(w - e), inBone));
        var flex = Angle(u, f);
        var across = f - u * Vector3.Dot(f, u);
        var hinge = anteriorInBone - u * Vector3.Dot(anteriorInBone, u);
        if (across.LengthSquared() < 1e-6f || hinge.LengthSquared() < 1e-6f || flex < ArmScan.HingeFrom)
            return (flex, float.NaN);

        across = Vector3.Normalize(across);
        hinge = Vector3.Normalize(hinge);
        return (flex, MathF.Atan2(Vector3.Dot(Vector3.Cross(hinge, across), u), Vector3.Dot(hinge, across)) * Deg);
    }

    /// <summary> The body's own directions at this arm, in model space: toward this arm's side, up the spine, forward; and half the shoulders' width. </summary>
    private (Vector3 Side, Vector3 Up, Vector3 Front, float Half) BodyFrame(bool animated)
    {
        Vector3 Pos(string name) => animated ? body.Rest(name).Pos : body.Now(name).Pos;
        var mine = Pos(upper);
        var other = Pos(otherUpper);
        var side = Vector3.Normalize(mine - other);
        var up = Pos("j_kubi") - Pos("j_kosi");
        up = Vector3.Normalize(up - side * Vector3.Dot(up, side));
        var front = Side == "r" ? Vector3.Cross(up, side) : Vector3.Cross(side, up);
        return (side, up, Vector3.Normalize(front), Vector3.Distance(mine, other) * 0.5f);
    }

    private static Vector3 Across(Vector3 v, Vector3 axis)
    {
        v -= axis * Vector3.Dot(v, axis);
        return v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : Vector3.Zero;
    }

    /// <summary> The elbow for each of <see cref="Rules"/>, for a wrist at <paramref name="w"/>. </summary>
    private void WhatIf(ref Frame f, Vector3 s, Vector3 ea, Vector3 wa, Vector3 w, Quaternion upperAnim, (Vector3 Side, Vector3 Up, Vector3 Front, float Half) frame)
    {
        var n = Rules.Length;
        (f.AltHinge, f.AltUp, f.AltFront, f.AltElbow) = (new float[n], new float[n], new float[n], new Vector3[n]);
        var (lu, ll) = (Vector3.Distance(s, ea), Vector3.Distance(ea, wa));
        var toW = w - s;
        var dist = toW.Length();
        if (dist < 1e-4f)
        {
            Array.Fill(f.AltHinge, float.NaN);
            return;
        }

        var line = toW / dist;
        var along = (lu * lu - ll * ll + dist * dist) / (2f * dist);
        var outward = MathF.Sqrt(MathF.Max(0f, lu * lu - along * along));
        var da = Vector3.Normalize(ea - s);
        var lineAnim = Vector3.Normalize(wa - s);

        Vector3 ElbowFor(Vector3 side) => s + line * along + side * outward;
        Quaternion UpperFor(Vector3 elbow) => Quaternion.Normalize(DeformMath.FromTo(da, Vector3.Normalize(elbow - s)) * upperAnim);

        var sides = new Vector3[n];
        sides[0] = Across(ea - s, line);
        sides[1] = Across(Vector3.Transform(Across(ea - s, lineAnim), DeformMath.FromTo(lineAnim, line)), line);

        // Hinge true: the elbow goes to the back of the upper arm bone as the shortest turn leaves it, found by going round a few times.
        var side = sides[1] == Vector3.Zero ? sides[0] : sides[1];
        for (var k = 0; k < 8 && side != Vector3.Zero; k++)
        {
            var back = -Vector3.Transform(anteriorInBone, UpperFor(ElbowFor(side)));
            var next = Across(back, line);
            if (next == Vector3.Zero)
                break;
            side = Vector3.Normalize(Vector3.Lerp(side, next, 0.7f));
        }

        sides[2] = side;
        sides[3] = Across(frame.Side * 0.35f - frame.Up * 0.45f - frame.Front * 0.82f, line);
        for (var r = 0; r < n; r++)
        {
            if (sides[r] == Vector3.Zero)
                sides[r] = Across(-frame.Up, line);
            var elbow = ElbowFor(sides[r]);
            f.AltElbow[r] = elbow;
            f.AltHinge[r] = Bend(UpperFor(elbow), s, elbow, w).Hinge;
            (f.AltUp[r], f.AltFront[r]) = (Vector3.Dot(sides[r], frame.Up), Vector3.Dot(sides[r], frame.Front));
        }
    }

    public void Sample(HandState? state, float lastWeight)
    {
        var (s, e, w) = (body.Now(upper).Pos, body.Now(lower).Pos, body.Now(hand).Pos);
        var (sa, ea, wa) = (body.Rest(upper).Pos, body.Rest(lower).Pos, body.Rest(hand).Pos);
        var upperRot = body.Now(upper).Rot;
        var upperAnim = body.Rest(upper).Rot;
        var f = new Frame { Elbow = e, ElbowAnim = ea, Wrist = w, WristAnim = wa, Partner = state?.Partner?.Owner.Label + " " + state?.Partner?.Setup.Name };
        f.Root = body.World(Vector3.Zero);
        (f.AxisX, f.AxisY, f.AxisZ) = (body.World(Vector3.UnitX) - f.Root, body.World(Vector3.UnitY) - f.Root, body.World(Vector3.UnitZ) - f.Root);
        f.WristWorld = body.World(w);
        if (state?.Partner?.Owner.Editor is { } partnerEditor)
            (f.PartnerRoot, f.PartnerFront) = (partnerEditor.RootPosition, partnerEditor.DirectionToWorld(Vector3.UnitZ));
        (f.Flex, f.Hinge) = Bend(upperRot, s, e, w);
        (f.FlexAnim, f.HingeAnim) = Bend(upperAnim, sa, ea, wa);

        var frame = BodyFrame(false);
        var frameAnim = BodyFrame(true);
        var d = Vector3.Normalize(e - s);
        var da = Vector3.Normalize(ea - sa);
        f.Behind = MathF.Asin(Math.Clamp(-Vector3.Dot(d, frame.Front), -1f, 1f)) * Deg;
        f.BehindAnim = MathF.Asin(Math.Clamp(-Vector3.Dot(da, frameAnim.Front), -1f, 1f)) * Deg;
        f.Across = MathF.Asin(Math.Clamp(-Vector3.Dot(d, frame.Side), -1f, 1f)) * Deg;
        f.AcrossAnim = MathF.Asin(Math.Clamp(-Vector3.Dot(da, frameAnim.Side), -1f, 1f)) * Deg;
        f.Elevation = MathF.Asin(Math.Clamp(Vector3.Dot(d, frame.Up), -1f, 1f)) * Deg;

        var rel = w - s;
        f.WristBehind = -Vector3.Dot(rel, frame.Front);
        f.WristInward = -Vector3.Dot(rel, frame.Side) / MathF.Max(frame.Half, 1e-4f);
        var relAnim = wa - sa;
        f.WristBehindAnim = -Vector3.Dot(relAnim, frameAnim.Front);
        f.WristInwardAnim = -Vector3.Dot(relAnim, frameAnim.Side) / MathF.Max(frameAnim.Half, 1e-4f);

        // The elbow's way out from the shoulder-to-wrist line.
        var line = w - s;
        if (line.LengthSquared() > 1e-8f)
        {
            line = Vector3.Normalize(line);
            var off = e - s;
            off -= line * Vector3.Dot(off, line);
            if (off.LengthSquared() > 1e-8f)
            {
                off = Vector3.Normalize(off);
                (f.ElbowUp, f.ElbowFront) = (Vector3.Dot(off, frame.Up), Vector3.Dot(off, frame.Front));
            }
        }

        WhatIf(ref f, s, ea, wa, w, upperAnim, frame);
        var (hips, neck) = (body.Now("j_kosi").Pos, body.Now("j_kubi").Pos);
        f.WristToSpine = Geo.PointSegment(w, hips, neck);
        f.ElbowToSpine = Geo.PointSegment(e, hips, neck);
        f.ArcToSpine = float.NaN;
        var wt = state?.Weight ?? 0f;
        if (wt > 0.1f && wt < 0.97f && state != null && wt < lastWeight)
        {
            // Back from the straight line the engine takes (wrist = animation + weight of the way to the hold) to the hold itself.
            var held = (w - (1f - wt) * wa) / wt;
            var (fromA, fromH) = (wa - s, held - s);
            if (fromA.LengthSquared() > 1e-8f && fromH.LengthSquared() > 1e-8f)
            {
                var arcTurn = DeformMath.FromTo(Vector3.Normalize(fromA), Vector3.Normalize(fromH));
                var part = Quaternion.Slerp(Quaternion.Identity, arcTurn, wt);
                var arc = s + Vector3.Transform(Vector3.Normalize(fromA), part) * (fromA.Length() + (fromH.Length() - fromA.Length()) * wt);
                f.ArcToSpine = Geo.PointSegment(arc, hips, neck);
            }
        }
        f.AltElbowToSpine = f.AltElbow.Select(a => Geo.PointSegment(a, hips, neck)).ToArray();

        // The upper arm bone's roll beyond the animation: what is left of shown-against-animated about where it points now.
        var turn = Quaternion.Normalize(upperRot * Quaternion.Conjugate(upperAnim));
        f.UpperRoll = TwistMeter.About(turn, d);

        f.Weight = state?.Weight ?? 0f;
        if (state != null)
            (f.ForearmRoll, f.WristRoll) = (state.ForearmRoll * Deg, state.WristRoll * Deg);
        f.Trend = state == null ? 0 : f.Weight > lastWeight + 1e-5f ? 1 : f.Weight < lastWeight - 1e-5f ? -1 : 0;
        Frames.Add(f);
    }
}

/// <summary> The scan of arms: every hold scene of the twist scan and the companion's walking ones, measured with <see cref="ArmMeter"/>. </summary>
internal static class ArmScan
{
    /// <summary> Below this elbow flexion, in degrees, which way the elbow bends is not read: an arm that straight has no settled hinge. </summary>
    public const float HingeFrom = 12f;

    /// <summary> Elbow folded past this, in degrees, is past what an elbow does (about 145-150). </summary>
    public const float FoldMost = 150f;

    /// <summary> Bent further round than this from its own hinge, in degrees, the elbow bends the wrong way. </summary>
    public const float WrongWay = 90f;

    /// <summary> Further round than this from its hinge, in degrees, the elbow bends sideways (the skin shows it). </summary>
    public const float Sideways = 45f;

    /// <summary> An upper arm further behind the shoulders' plane than this, in degrees, is past what a shoulder does (extension about 50). </summary>
    public const float BehindMost = 50f;

    /// <summary> An upper arm further behind than this, in degrees, is near what a shoulder does: a hold may take it there for a moment, not for long. </summary>
    public const float BehindNear = 42f;

    /// <summary> The upper arm bone rolled further than this beyond the animation, in degrees, is past what a shoulder turns the arm about its length. </summary>
    public const float RollMost = 75f;

    /// <summary>
    /// A wrist this far behind the shoulders, in metres (model), and in past the shoulder toward the middle, is behind the
    /// back; counted where the hold has it there, further behind (metres) or further in (half shoulder widths) than the
    /// animation by more than <see cref="BackBeyond"/>, <see cref="BackInwardBeyond"/>: a walking arm's own swing takes
    /// the hand back past the hip.
    /// </summary>
    public const float BackDepth = 0.06f, BackInward = 0.3f, BackBeyond = 0.03f, BackInwardBeyond = 0.15f;

    /// <summary> A wrist this many half shoulder widths in from its shoulder is past the body's middle: across the body. </summary>
    public const float AcrossMiddle = 1.0f;

    /// <summary> The torso as a round piece about the spine, hips to neck, this thick (model metres): a wrist or elbow nearer the spine is inside the body. </summary>
    public const float TorsoRadius = 0.12f;

    internal sealed class Worst
    {
        public string Name = string.Empty;
        public int Frames, HeldFrames, TakeFrames, LetGoFrames;
        public float Flex, FlexAnim;
        public int Folded;
        public float Hinge;
        public string HingeAt = string.Empty;
        public int WrongFrames, SidewaysFrames;
        public float Hyper;
        public float Behind, BehindBeyond;
        public int BehindFrames;

        /// <summary> Frames the upper arm is further behind than <see cref="ArmScan.BehindNear"/>, and further than the animation has it: near what a shoulder does. </summary>
        public int BehindNearFrames;
        public float BehindIn;
        public float WristBack;
        public int BackFrames;
        public float WristAcross;
        public int AcrossFrames;
        public float ElbowUp;
        public float UpperRoll;
        public float ElbowStep, FlexStep, HingeStep;
        public string StepAt = string.Empty, HingeStepAt = string.Empty;

        /// <summary>
        /// Every frame a hold has any share in, or had the frame before, so the frame a hold ends on counts too: how far
        /// the elbow and the wrist move in a frame beyond the animation (as at 60 frames a second, millimetres), and on the
        /// frame the hold ends, how far the arm jumps back onto its animation (millimetres, as it is: a jump is as far at
        /// any frame rate).
        /// </summary>
        public float ElbowStepAll, WristStepAll, EndPop;
        public string StepAllAt = string.Empty, EndPopAt = string.Empty;

        /// <summary> The same frames: how much the wrist's step beyond the animation changes from one frame to the next, as at 60 frames a second, millimetres. A quick but smooth move changes little; a jump changes as much as it jumps. </summary>
        public float WristJolt;
        public string JoltAt = string.Empty;

        /// <summary> Frames the upper arm bone is rolled further than <see cref="ArmScan.RollMost"/> beyond the animation. </summary>
        public int RollFrames;

        /// <summary>
        /// Hands of the two bodies holding each other firmly (both over 0.9): the most a palm's middle is from the other's,
        /// and how much nearer the other's forearm than its palm it gets (metres); frames with palms past 10 cm.
        /// </summary>
        public float PalmApart, OnForearm;
        public int PalmFar;
        public string PalmAt = string.Empty;

        /// <summary> Held hands (both over 0.5) whose hold dips below half for a moment and comes back, without letting go: how often. </summary>
        public int Dips;
        public float HingeTravel;

        // The same while letting go only.
        public float LetGoHinge, LetGoStep, LetGoFlexStep, LetGoHingeStep;
        public float ForearmRoll;
        public int ForearmAtLimit;
        public int WristInBody, ElbowInBody, LetGoWristInBody, LetGoArcInBody, LetGoMeasured;
        public readonly int[] AltElbowInBody = new int[4];
        public int LetGoWrong;

        public int Takes, LetGos, TooFar, SameSide;
        public readonly List<string> Pairs = new();
        public readonly List<string> Notes = new();
        public int WrongBent;
        public int FrontFrames, UpFrames;
        public readonly int[] AltWrong = new int[4], AltWrongBent = new int[4], AltSideways = new int[4], AltFront = new int[4], AltUp = new int[4], AltUpBehind = new int[4];
        public readonly float[] AltHinge = new float[4], AltStep = new float[4], AltHingeStep = new float[4];
        public string BehindAt = string.Empty, BackAt = string.Empty;

        public bool Wrong => WrongFrames > 0 || Folded > 0 || BehindFrames > 0 || BackFrames > 0;
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary> Plays one scene, measuring every arm; the worst of the arms that took part in a hold. </summary>
    public static Worst Play(TwistTests.Scene scene, float fps = 60f, Action<TwistTests.Stage>? setup = null, Action<TwistTests.Stage, int, List<ArmMeter>>? eachFrame = null, Func<ArmMeter, ArmMeter.Frame, bool>? only = null)
    {
        using var stage = TwistTests.Build(scene, fps);
        setup?.Invoke(stage);
        var meters = new List<ArmMeter>();
        var states = new List<HandState?>();
        foreach (var (body, member, who) in new[] { (stage.One, stage.A, "1"), (stage.Two, stage.B, "2") })
        {
            foreach (var side in new[] { "r", "l" })
            {
                meters.Add(new ArmMeter(body, side, $"{who}{side}"));
                states.Add(null);
            }
        }

        var frames = (int)(scene.Seconds * fps);
        var last = new float[meters.Count];
        var noted = 0;
        var timed = new List<string>();
        var worst = new Worst { Name = scene.Name };
        var dipping = new Dictionary<HandState, (bool Low, float Last)>();
        for (var k = 0; k < frames; k++)
        {
            scene.Move(stage, k / fps);
            if (stage.Ask != null)
                stage.Ask.Quiet = 0f;
            stage.World.Frame(1f / fps);
            for (var m = 0; m < meters.Count; m++)
            {
                var member = m < 2 ? stage.A : stage.B;
                var state = member.Hands.FirstOrDefault(h => h.Setup.End == $"j_te_{meters[m].Side}");
                meters[m].Sample(state, last[m]);
                last[m] = state?.Weight ?? 0f;
            }

            Palms(worst, stage, k);
            Dips(worst, stage, dipping);
            eachFrame?.Invoke(stage, k, meters);
            for (; noted < stage.World.Notes.Count; noted++)
                timed.Add(N($"{k / fps,6:F2}s {stage.World.Notes[noted]}"));
        }

        worst.Notes.AddRange(timed);
        foreach (var meter in meters)
            Judge(worst, meter, fps, only);

        foreach (var note in stage.World.Notes)
        {
            if (note.Contains(" takes ", StringComparison.Ordinal) && note.Contains("hand\" takes", StringComparison.Ordinal))
            {
                worst.Takes++;
                worst.Pairs.Add(note);
                var right = note.IndexOf("\"Right hand\" takes", StringComparison.Ordinal) >= 0;
                var left = note.IndexOf("\"Left hand\" takes", StringComparison.Ordinal) >= 0;
                var takesRight = note.EndsWith("\"Right hand\"", StringComparison.Ordinal);
                var takesLeft = note.EndsWith("\"Left hand\"", StringComparison.Ordinal);
                if ((right && takesRight) || (left && takesLeft))
                    worst.SameSide++;
            }
            else if (note.Contains("hand\" lets go of", StringComparison.Ordinal))
            {
                worst.LetGos++;
                if (note.Contains("turn too far", StringComparison.Ordinal))
                    worst.TooFar++;
            }
        }

        return worst;
    }

    /// <summary> Palm to palm in a firm hold between the two bodies: see <see cref="Worst.PalmApart"/>. </summary>
    private static void Palms(Worst w, TwistTests.Stage stage, int k)
    {
        var far = false;
        foreach (var a in stage.A.Hands)
        {
            if (a.Partner is not { } b || !ReferenceEquals(b.Partner, a) || !ReferenceEquals(b.Owner, stage.B) || MathF.Min(a.Weight, b.Weight) <= 0.9f || !a.Standard || !b.Standard)
                continue;
            if (!ReferenceEquals(a.Wanted, b) || !ReferenceEquals(b.Wanted, a))
                continue;

            var (ha, hb) = (new HandBody(stage.One, a.IsRight ? "r" : "l"), new HandBody(stage.Two, b.IsRight ? "r" : "l"));
            foreach (var (p, q) in new[] { (ha, hb), (hb, ha) })
            {
                var middle = (p.Palm[0] + p.Palm[1] + p.Palm[2] + p.Palm[3]) * 0.25f;
                var otherMiddle = (q.Palm[0] + q.Palm[1] + q.Palm[2] + q.Palm[3]) * 0.25f;
                var toPalm = Vector3.Distance(middle, otherMiddle);
                var toForearm = Geo.PointSegment(middle, q.Elbow, q.Wrist - Vector3.Normalize(q.Wrist - q.Elbow) * 0.02f);
                if (toPalm > w.PalmApart)
                    (w.PalmApart, w.PalmAt) = (toPalm, N($"frame {k} {a.Setup.Name}-{b.Setup.Name}"));
                w.OnForearm = MathF.Max(w.OnForearm, toPalm - toForearm);
                far |= toPalm > 0.1f;
            }
        }

        w.PalmFar += far ? 1 : 0;
    }

    /// <summary> A held hand's hold dipping below half and coming back without letting go: see <see cref="Worst.Dips"/>. </summary>
    private static void Dips(Worst w, TwistTests.Stage stage, Dictionary<HandState, (bool Low, float Last)> dipping)
    {
        foreach (var hand in stage.A.Hands)
        {
            var held = hand.Partner != null && ReferenceEquals(hand.Partner.Partner, hand);
            if (!held)
            {
                dipping.Remove(hand);
                continue;
            }

            var (low, last) = dipping.TryGetValue(hand, out var seen) ? seen : (false, 0f);
            if (hand.Weight < 0.5f && !low && last >= 0.5f)
                low = true;
            else if (hand.Weight >= 0.5f && low)
            {
                w.Dips++;
                low = false;
            }

            dipping[hand] = (low, hand.Weight);
        }
    }

    private static float Wrap(float d)
    {
        d %= 360f;
        return d > 180f ? d - 360f : d <= -180f ? d + 360f : d;
    }

    /// <summary> Where a point of the model (model units) is in the world as the body stands in frame <paramref name="f"/>, from its middle. </summary>
    private static Vector3 Placed(in ArmMeter.Frame f, Vector3 model) => f.AxisX * model.X + f.AxisY * model.Y + f.AxisZ * model.Z;

    /// <summary>
    /// How far the body turning between frames <paramref name="s"/> and <paramref name="f"/> moves a point held still in
    /// its model, the elbow (or the wrist) as shown or as animated, whichever is further out, in model units: a held hand
    /// staying with the other's while its body turns under it moves against that body by as much, and that is the body
    /// turning, not the arm jumping. Zero for a body that does not turn.
    /// </summary>
    private static Vector3 Turned(in ArmMeter.Frame f, in ArmMeter.Frame s, Vector3 model)
    {
        var scale = f.AxisX.Length();
        return scale > 1e-6f ? (Placed(f, model) - Placed(s, model)) / scale : Vector3.Zero;
    }

    /// <summary>
    /// How far the body of the hand this one holds, turning between frames <paramref name="s"/> and <paramref name="f"/>,
    /// moves the two hands where they meet, in this body's model units: half as far as it moves a point held still in
    /// that body there, as the two arms share the way. Zero while it holds none.
    /// </summary>
    private static float PartnerTurned(in ArmMeter.Frame f, in ArmMeter.Frame s)
    {
        var (now, was) = (new Vector2(f.PartnerFront.X, f.PartnerFront.Z), new Vector2(s.PartnerFront.X, s.PartnerFront.Z));
        var scale = f.AxisX.Length();
        if (now.LengthSquared() < 1e-8f || was.LengthSquared() < 1e-8f || scale < 1e-6f)
            return 0f;

        var angle = MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(now), Vector2.Normalize(was)), -1f, 1f));
        var out_ = new Vector2(s.WristWorld.X - s.PartnerRoot.X, s.WristWorld.Z - s.PartnerRoot.Z).Length();
        return float.IsFinite(angle * out_) ? angle * out_ / scale : 0f;
    }

    /// <summary> How far this body and the body of the hand it holds turned between frames <paramref name="s"/> and <paramref name="f"/>, in degrees, together: a held arm's elbow goes round its hinge by up to as much. </summary>
    private static float TurnDegrees(in ArmMeter.Frame f, in ArmMeter.Frame s)
    {
        static float Between(Vector3 now, Vector3 was)
        {
            var (a, b) = (new Vector2(now.X, now.Z), new Vector2(was.X, was.Z));
            return a.LengthSquared() < 1e-8f || b.LengthSquared() < 1e-8f ? 0f : MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)), -1f, 1f)) * (180f / MathF.PI);
        }

        var turned = Between(f.AxisZ, s.AxisZ) + Between(f.PartnerFront, s.PartnerFront);
        return float.IsFinite(turned) ? turned : 0f;
    }

    /// <summary>
    /// How far either body turning between frames <paramref name="s"/> and <paramref name="f"/> may move a point of this
    /// arm against this body (see <see cref="Turned"/>, <see cref="PartnerTurned"/>), in model units.
    /// </summary>
    private static float TurnRoom(in ArmMeter.Frame f, in ArmMeter.Frame s, Vector3 now, Vector3 anim)
        => MathF.Max(Turned(f, s, now).Length(), Turned(f, s, anim).Length()) + PartnerTurned(f, s) + PartnerMoved(f, s);

    /// <summary>
    /// How far the body of the hand this one holds moved against this body between frames <paramref name="s"/> and
    /// <paramref name="f"/>, over the ground, in this body's model units: a companion held up or catching up draws the
    /// held hand out or lets it back by as much, and that is the bodies parting, not the arm jumping. Zero while it holds
    /// none, and for two that keep their distance.
    /// </summary>
    private static float PartnerMoved(in ArmMeter.Frame f, in ArmMeter.Frame s)
    {
        var scale = f.AxisX.Length();
        if (scale < 1e-6f || f.PartnerFront.LengthSquared() < 1e-8f || s.PartnerFront.LengthSquared() < 1e-8f)
            return 0f;

        // In this body's own frame as it stood in each of the two frames, so that its turning is not counted twice.
        static Vector2 Seen(in ArmMeter.Frame at)
        {
            var apart = at.PartnerRoot - at.Root;
            return new Vector2(Vector3.Dot(apart, Vector3.Normalize(at.AxisX)), Vector3.Dot(apart, Vector3.Normalize(at.AxisZ)));
        }

        var moved = (Seen(f) - Seen(s)).Length();
        return float.IsFinite(moved) ? moved / scale : 0f;
    }

    /// <summary>
    /// How far an elbow (or the wrist) moved from frame <paramref name="s"/> to <paramref name="f"/> beyond what the
    /// animation moved it, against its own body, in model units; less however far either body turning moves it (see
    /// <see cref="TurnRoom"/>).
    /// </summary>
    private static float Beyond(in ArmMeter.Frame f, in ArmMeter.Frame s, bool wrist)
    {
        var (now, was, anim, animWas) = wrist ? (f.Wrist, s.Wrist, f.WristAnim, s.WristAnim) : (f.Elbow, s.Elbow, f.ElbowAnim, s.ElbowAnim);
        var beyond = ((now - was) - (anim - animWas)).Length();
        return MathF.Max(0f, beyond - TurnRoom(f, s, was, animWas));
    }

    /// <summary>
    /// How much the wrist's step beyond the animation changed from the step before (frames <paramref name="q"/>,
    /// <paramref name="p"/>, <paramref name="f"/>), in model units a frame; less as far as either body turned in either
    /// step. A held hand that stays with the other's while its body turns under it, and then lets go and goes with its
    /// body again, changes its step against that body by as much as the body turns in a frame; that is the body turning.
    /// </summary>
    private static float Jolt(in ArmMeter.Frame f, in ArmMeter.Frame p, in ArmMeter.Frame q)
    {
        var jolt = (((f.Wrist - f.WristAnim) - (p.Wrist - p.WristAnim)) - ((p.Wrist - p.WristAnim) - (q.Wrist - q.WristAnim))).Length();
        var room = MathF.Max(TurnRoom(f, p, p.Wrist, p.WristAnim), TurnRoom(p, q, q.Wrist, q.WristAnim));
        return MathF.Max(0f, jolt - room);
    }

    /// <summary> One arm's frames into the scene's worst, counting only frames the hold has a share in. </summary>
    public static void Judge(Worst w, ArmMeter meter, float fps, Func<ArmMeter, ArmMeter.Frame, bool>? only = null)
    {
        var frames = meter.Frames;
        var rate = fps / 60f;
        var second = Math.Max(1, (int)MathF.Round(fps));

        // Steps are measured over a sixtieth of a second at the least (two frames at 144 a second), so that one quick
        // change counts about as much at any frame rate; and given as at 60 frames a second.
        var span = Math.Max(1, (int)MathF.Round(rate));
        var perSixtieth = rate / span;
        for (var k = 0; k < frames.Count; k++)
        {
            var f = frames[k];
            if (k > 0 && (f.Weight > 0f || frames[k - 1].Weight > 0f) && (only == null || only(meter, f.Weight > 0f ? f : frames[k - 1])))
            {
                var p = frames[k - 1];
                var s = frames[Math.Max(0, k - span)];
                var elbowStep = Beyond(f, s, false) * perSixtieth * 1000f;
                var wristStep = Beyond(f, s, true) * perSixtieth * 1000f;
                var endPop = MathF.Max(Beyond(f, p, false), Beyond(f, p, true)) * 1000f;
                if (MathF.Max(elbowStep, wristStep) > MathF.Max(w.ElbowStepAll, w.WristStepAll))
                    w.StepAllAt = N($"{meter.Label} frame {k} w {p.Weight:F3} -> {f.Weight:F3}");
                (w.ElbowStepAll, w.WristStepAll) = (MathF.Max(w.ElbowStepAll, elbowStep), MathF.Max(w.WristStepAll, wristStep));
                if (f.Weight <= 0f && p.Weight > 0f && endPop > w.EndPop)
                    (w.EndPop, w.EndPopAt) = (endPop, N($"{meter.Label} frame {k}, last weight {p.Weight:F3}"));
                if (k > 1)
                {
                    var q = frames[k - 2];
                    var jolt = Jolt(f, p, q) * rate * rate * 1000f;
                    if (jolt > w.WristJolt)
                        (w.WristJolt, w.JoltAt) = (jolt, N($"{meter.Label} frame {k} w {f.Weight:F3}"));
                }
            }

            if (f.Weight <= 0.02f || (only != null && !only(meter, f)))
                continue;

            if (f.Flex > 30f && f.ElbowFront > 0.5f)
                w.FrontFrames++;
            if (f.Flex > 30f && f.ElbowUp > 0.5f)
                w.UpFrames++;
            for (var r = 0; r < ArmMeter.Rules.Length && f.AltHinge != null; r++)
            {
                var h = MathF.Abs(f.AltHinge[r]);
                if (float.IsFinite(h))
                {
                    w.AltHinge[r] = MathF.Max(w.AltHinge[r], h);
                    if (h > WrongWay)
                    {
                        w.AltWrong[r]++;
                        if (f.Flex > 30f)
                            w.AltWrongBent[r]++;
                    }
                    else if (h > Sideways)
                    {
                        w.AltSideways[r]++;
                    }
                }

                if (f.Flex > 30f && f.AltFront[r] > 0.5f)
                    w.AltFront[r]++;
                if (f.Flex > 30f && f.AltUp[r] > 0.5f)
                    { w.AltUp[r]++; if (f.Behind > 20f || f.WristBehind > 0.05f) w.AltUpBehind[r]++; }
                if (k > 0 && frames[k - 1].Weight > 0.02f && frames[k - 1].AltElbow != null)
                {
                    var p = frames[k - 1];
                    w.AltStep[r] = MathF.Max(w.AltStep[r], ((f.AltElbow[r] - p.AltElbow[r]) - (f.ElbowAnim - p.ElbowAnim)).Length() * rate * 1000f);
                    if (float.IsFinite(f.AltHinge[r]) && float.IsFinite(p.AltHinge[r]) && f.Flex > 25f && p.Flex > 25f)
                        w.AltHingeStep[r] = MathF.Max(w.AltHingeStep[r], MathF.Abs(Wrap(f.AltHinge[r] - p.AltHinge[r])) * rate);
                }
            }

            w.Frames++;
            var letGo = f.Trend < 0 && f.Weight < 0.97f;
            if (f.Weight > 0.95f)
                w.HeldFrames++;
            else if (letGo)
                w.LetGoFrames++;
            else
                w.TakeFrames++;

            var at = N($"{meter.Label} frame {k} w {f.Weight:F2}");
            if (f.Flex > w.Flex)
                (w.Flex, w.FlexAnim) = (f.Flex, f.FlexAnim);
            if (f.Flex > FoldMost && f.Flex > f.FlexAnim + 1f)
                w.Folded++;

            if (float.IsFinite(f.Hinge))
            {
                var beyond = MathF.Abs(f.Hinge) - (float.IsFinite(f.HingeAnim) ? MathF.Abs(f.HingeAnim) : 0f);
                if (MathF.Abs(f.Hinge) > w.Hinge && beyond > 1f)
                    (w.Hinge, w.HingeAt) = (MathF.Abs(f.Hinge), N($"{at} flex {f.Flex:F0} (anim {f.FlexAnim:F0}, hinge {f.HingeAnim:F0})"));
                if (MathF.Abs(f.Hinge) > WrongWay && beyond > 1f)
                {
                    w.WrongFrames++;
                    if (f.Flex > 30f)
                        w.WrongBent++;
                    if (f.Flex < 25f)
                        w.Hyper = MathF.Max(w.Hyper, f.Flex);
                }
                else if (MathF.Abs(f.Hinge) > Sideways && beyond > 1f)
                {
                    w.SidewaysFrames++;
                }

                if (letGo)
                {
                    w.LetGoHinge = MathF.Max(w.LetGoHinge, MathF.Abs(f.Hinge));
                    if (MathF.Abs(f.Hinge) > WrongWay && beyond > 1f)
                        w.LetGoWrong++;
                }
            }

            if (f.Behind > w.Behind)
                (w.Behind, w.BehindAt) = (f.Behind, N($"{at} anim {f.BehindAnim:F0} across {f.Across:F0} elev {f.Elevation:F0} -> {f.Partner}"));
            w.BehindBeyond = MathF.Max(w.BehindBeyond, f.Behind - f.BehindAnim);
            if (f.Behind > BehindMost && f.Behind > f.BehindAnim + 2f)
                w.BehindFrames++;
            if (f.Behind > BehindNear && f.Behind > f.BehindAnim + 2f)
                w.BehindNearFrames++;
            if (f.Behind > f.BehindAnim + 2f)
                w.BehindIn = MathF.Max(w.BehindIn, MathF.Min(f.Behind, f.Across));

            if (f.WristInward > BackInward && f.WristBehind > w.WristBack)
                (w.WristBack, w.BackAt) = (f.WristBehind, N($"{at} inward {f.WristInward:F2} -> {f.Partner}"));
            if (f.WristBehind > BackDepth && f.WristInward > BackInward && (f.WristBehind > f.WristBehindAnim + BackBeyond || f.WristInward > f.WristInwardAnim + BackInwardBeyond))
                w.BackFrames++;
            w.WristAcross = MathF.Max(w.WristAcross, f.WristInward);
            if (f.WristInward > AcrossMiddle)
                w.AcrossFrames++;
            if (f.Flex > 30f)
                w.ElbowUp = MathF.Max(w.ElbowUp, f.ElbowUp);
            w.UpperRoll = MathF.Max(w.UpperRoll, MathF.Abs(f.UpperRoll));
            if (MathF.Abs(f.UpperRoll) > RollMost)
                w.RollFrames++;
            w.ForearmRoll = MathF.Max(w.ForearmRoll, MathF.Abs(f.ForearmRoll));
            if (f.WristToSpine < TorsoRadius)
            {
                w.WristInBody++;
                if (letGo)
                    w.LetGoWristInBody++;
            }

            if (f.ElbowToSpine < TorsoRadius)
                w.ElbowInBody++;
            if (float.IsFinite(f.ArcToSpine))
            {
                w.LetGoMeasured++;
                if (f.ArcToSpine < TorsoRadius)
                    w.LetGoArcInBody++;
            }
            for (var r = 0; r < ArmMeter.Rules.Length && f.AltElbowToSpine != null; r++)
            {
                if (f.AltElbowToSpine[r] < TorsoRadius)
                    w.AltElbowInBody[r]++;
            }
            if (MathF.Abs(f.ForearmRoll) > 119.5f)
                w.ForearmAtLimit++;

            if (k > 0 && frames[k - 1].Weight > 0.02f && frames[Math.Max(0, k - span)].Weight > 0.02f)
            {
                var p = frames[Math.Max(0, k - span)];
                var step = Beyond(f, p, false) * perSixtieth * 1000f;
                var flexStep = MathF.Abs((f.Flex - p.Flex) - (f.FlexAnim - p.FlexAnim)) * perSixtieth;
                var hingeStep = float.IsFinite(f.Hinge) && float.IsFinite(p.Hinge) && f.Flex > 25f && p.Flex > 25f
                    ? MathF.Max(0f, MathF.Abs(Wrap(f.Hinge - p.Hinge) - (float.IsFinite(f.HingeAnim) && float.IsFinite(p.HingeAnim) ? Wrap(f.HingeAnim - p.HingeAnim) : 0f)) - TurnDegrees(f, p)) * perSixtieth
                    : 0f;
                if (step > w.ElbowStep)
                    (w.ElbowStep, w.StepAt) = (step, at);
                w.FlexStep = MathF.Max(w.FlexStep, flexStep);
                if (hingeStep > w.HingeStep)
                    (w.HingeStep, w.HingeStepAt) = (hingeStep, N($"{at} flex {f.Flex:F0}/{p.Flex:F0} hinge {f.Hinge:F0}/{p.Hinge:F0} anim {f.HingeAnim:F0}/{p.HingeAnim:F0}"));
                if (letGo)
                {
                    w.LetGoStep = MathF.Max(w.LetGoStep, step);
                    w.LetGoFlexStep = MathF.Max(w.LetGoFlexStep, flexStep);
                    w.LetGoHingeStep = MathF.Max(w.LetGoHingeStep, hingeStep);
                }
            }

            // How far the elbow's hinge swings round within a second while bent, beyond the animation.
            if (float.IsFinite(f.Hinge) && f.Flex > 25f)
            {
                for (var j = Math.Max(0, k - second); j < k; j++)
                {
                    var g = frames[j];
                    if (g.Weight <= 0.02f || !float.IsFinite(g.Hinge) || g.Flex <= 25f)
                        continue;
                    w.HingeTravel = MathF.Max(w.HingeTravel, MathF.Abs(Wrap(f.Hinge - g.Hinge)));
                }
            }
        }
    }

    public static string Line(Worst w)
        => N($"{w.Name}: frames {w.Frames} (held {w.HeldFrames}, taking {w.TakeFrames}, letting go {w.LetGoFrames}); takes {w.Takes} (same side {w.SameSide}), lets go {w.LetGos} (too far {w.TooFar})\n")
           + N($"      elbow: most flex {w.Flex:F0} (anim {w.FlexAnim:F0}), folded>{FoldMost:F0} {w.Folded} fr; hinge most {w.Hinge:F0} deg round ({w.HingeAt}); wrong-way {w.WrongFrames} fr ({w.WrongBent} bent past 30), sideways {w.SidewaysFrames} fr, hyperext at {w.Hyper:F0}\n")
           + N($"      shoulder: upper arm behind {w.Behind:F0} deg (beyond anim {w.BehindBeyond:F0}), past {BehindMost:F0}: {w.BehindFrames} fr ({w.BehindAt}); behind+inward {w.BehindIn:F0}; upper roll beyond {w.UpperRoll:F0}; forearm roll (engine) {w.ForearmRoll:F0}, at the 120 limit {w.ForearmAtLimit} fr; elbow up {w.ElbowUp:F2}\n")
           + N($"      wrist: behind back {w.WristBack * 100f:F1} cm ({w.BackFrames} fr; {w.BackAt}), inward {w.WristAcross:F2} half widths ({w.AcrossFrames} fr past middle)\n")
           + N($"      jumps (as at 60): elbow {w.ElbowStep:F1} mm/fr ({w.StepAt}), flex {w.FlexStep:F1} deg/fr, hinge {w.HingeStep:F1} deg/fr ({w.HingeStepAt}), hinge travel in 1 s {w.HingeTravel:F0}\n")
           + N($"      every frame with a share or just after: elbow {w.ElbowStepAll:F1}, wrist {w.WristStepAll:F1} mm/fr ({w.StepAllAt}); wrist jolt {w.WristJolt:F1} mm ({w.JoltAt}); hold-end pop {w.EndPop:F1} mm ({w.EndPopAt}); upper roll past {RollMost:F0}: {w.RollFrames} fr\n")
           + N($"      palms apart in firm holds {w.PalmApart * 100f:F1} cm ({w.PalmFar} fr past 10; {w.PalmAt}), nearer the other's forearm {w.OnForearm * 100f:F1} cm; dips below half {w.Dips}\n")
           + N($"      letting go: hinge {w.LetGoHinge:F0}, wrong {w.LetGoWrong} fr, elbow {w.LetGoStep:F1} mm/fr, flex {w.LetGoFlexStep:F1}, hinge {w.LetGoHingeStep:F1} deg/fr\n")
           + N($"      elbow pointing forward {w.FrontFrames} fr, up {w.UpFrames} fr (bent past 30)\n")
           + string.Join("\n", Enumerable.Range(0, ArmMeter.Rules.Length).Select(r => N($"      what-if {r}: hinge {w.AltHinge[r]:F0}, wrong {w.AltWrong[r]} fr ({w.AltWrongBent[r]} bent), sideways {w.AltSideways[r]}, elbow forward {w.AltFront[r]}, up {w.AltUp[r]}, elbow step {w.AltStep[r]:F1} mm/fr, hinge step {w.AltHingeStep[r]:F1} deg/fr, elbow in the torso {w.AltElbowInBody[r]} fr")));
}
