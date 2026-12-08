using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary>
    /// Where this body's skin really is, as measured from the models it shows (see <see cref="BodySurface"/>). Set
    /// by the host, from any thread, whenever a new measure is ready; null while there is none, and every place is
    /// then where the guess has it.
    /// </summary>
    public volatile BodySurface? Surface;
}

/// <summary>
/// What follows from which ready-made place a place is and which bone it sits by. Every place is asked these things
/// several times every frame, and each answer took a comparison of texts: they are worked out once, here.
/// </summary>
internal sealed class SpotFacts
{
    /// <summary> The texts these answers are for: the very objects, so a setup with other texts gets its own. </summary>
    public readonly string? Template, Bone;

    /// <summary> For adults only (<see cref="PartTemplates.IsAdult"/>); along a plug's chain (<see cref="PartTemplates.Shaft"/>); by a chest bone, which a larger chest scales. </summary>
    public readonly bool Adult, Shaft, OnChest;

    /// <summary> On the trunk (back, belly, waist) or on a thigh: what a body's rounded sticks are as thick as (PlugFree.cs). </summary>
    public readonly bool OnTrunk, OnThigh;

    /// <summary> <see cref="SurfaceRules.RoundGuess"/> and <see cref="SurfaceRules.RiseGuess"/> for this place. </summary>
    public readonly float RoundGuess, RiseGuess;

    public static readonly SpotFacts None = new(null, null);

    public SpotFacts(string? template, string? bone)
    {
        (Template, Bone) = (template, bone);
        Adult = PartTemplates.IsAdult(template);
        Shaft = template == PartTemplates.Shaft;
        OnChest = bone != null && bone.StartsWith("j_mune_", StringComparison.Ordinal);
        OnTrunk = template is PartTemplates.Back or PartTemplates.Belly or PartTemplates.Waist;
        OnThigh = template == PartTemplates.Thighs;
        RoundGuess = SurfaceRules.RoundGuess(template!);
        RiseGuess = SurfaceRules.RiseGuess(template!);
    }
}

internal sealed partial class SpotState
{
    private SpotFacts facts = SpotFacts.None;

    /// <summary> What follows from this place's kind and bone, as its setup has them now. </summary>
    public SpotFacts Facts
    {
        get
        {
            // One object swapped whole, never changed: the windows ask too, from their own thread.
            var known = facts;
            var setup = Setup;
            if (!ReferenceEquals(known.Template, setup.Template) || !ReferenceEquals(known.Bone, setup.Bone))
                facts = known = new SpotFacts(setup.Template, setup.Bone);
            return known;
        }
    }

    private SpotSetup? keyedFor;
    private string key = string.Empty;

    /// <summary> What a measure of this place goes by (<see cref="BodySurface.KeyOf"/>), worked out once per setup. </summary>
    public string SurfaceKey
    {
        get
        {
            if (!ReferenceEquals(keyedFor, Setup))
                (key, keyedFor) = (BodySurface.KeyOf(Setup), Setup);
            return key;
        }
    }

    // What the body's surface said of this place when it was last asked, and what was asked: a surface says the
    // same for as long as it is the same one, unchanged, so it is asked again only when it or the place's setup is another.
    private BodySurface? askedOf;
    private string? askedFor;
    private int askedVersion;
    private bool askedHas;
    private PlaceMeasure askedMeasure;

    /// <summary> What this body's surface has measured for this place, if anything (<see cref="BodySurface.TryGet"/>). </summary>
    public bool NewestMeasure(BodySurface? surface, out PlaceMeasure measure)
    {
        var key = SurfaceKey;
        if (!ReferenceEquals(surface, askedOf) || !ReferenceEquals(key, askedFor) || (surface != null && surface.Version != askedVersion))
        {
            (askedOf, askedFor, askedVersion) = (surface, key, surface?.Version ?? 0);
            askedMeasure = default;
            askedHas = surface != null && surface.TryGet(key, out askedMeasure);
        }

        measure = askedMeasure;
        return askedHas;
    }

    /// <summary> The measure in use, on its way to the newest one, and whether there is one. </summary>
    public PlaceMeasure Measured;
    public bool HasMeasured;

    /// <summary> How fast each number of the measure in use is changing on its way to the newest one. </summary>
    public MeasurePace Pace;

    /// <summary> How much the measure counts instead of the guess, 0 to 1: it comes in and goes softly, so a place never jumps. </summary>
    public float SurfaceMix, SurfaceMixVelocity;

    /// <summary> How much of the measure is a measured roundness, 0 to 1, eased like the rest. </summary>
    public float DomeShare, DomeVelocity;

    /// <summary> This frame: the radius of the ball this place is the cap of, in metres in the world; 0 for a place that is not round. Measured, or the guess for that part of a body. </summary>
    public float Round;

    /// <summary> This frame: how far the place's own area follows that ball instead of lying flat, 0 to 1. Only ever above 0 where the roundness was measured. </summary>
    public float Dome;

    /// <summary> This frame: how far the top of that ball stands out from the body it is part of, in metres in the world. Measured, or the guess for that part of a body. </summary>
    public float Rise;
}

/// <summary> How fast each number of a place's measure is changing: see <see cref="DeformMath.Ease"/>. </summary>
internal struct MeasurePace
{
    public float Depth, AsideX, AsideY, AsideZ, Round, Rise, Swell;
}

// The real surface of a body under a hand, where it was measured, and the fingers of a holding hand going round it.
internal sealed partial class LinkEngine
{
    /// <summary>
    /// How long a measure takes to come in or to go, and to go over into the next one, in seconds: a place glides,
    /// setting off and arriving gently, even where the new measure is many centimetres from the last.
    /// </summary>
    public const float SurfaceTime = 0.6f;

    /// <summary> Brings each place's measure toward what its body's surface says now. Once a step, before anything is read. </summary>
    private void EaseSurfaces(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            var surface = member.Surface;
            foreach (var spot in member.Spots)
            {
                var has = spot.NewestMeasure(surface, out var target);
                if (has)
                {
                    if (!spot.HasMeasured || spot.SurfaceMix <= 0f)
                    {
                        // Nothing of it shows yet: it is taken as it is, and comes in softly from here.
                        (spot.Measured, spot.HasMeasured, spot.Pace) = (target, true, default);
                    }
                    else if (!target.Equals(spot.Measured))
                    {
                        // Each number on its way as a critically damped spring: no kick as a new measure comes, no overshoot.
                        var now = spot.Measured;
                        ref var pace = ref spot.Pace;
                        var depth = DeformMath.Ease(now.Depth, target.Depth, ref pace.Depth, dt, SurfaceTime);
                        var aside = new Vector3(
                            DeformMath.Ease(now.Aside.X, target.Aside.X, ref pace.AsideX, dt, SurfaceTime),
                            DeformMath.Ease(now.Aside.Y, target.Aside.Y, ref pace.AsideY, dt, SurfaceTime),
                            DeformMath.Ease(now.Aside.Z, target.Aside.Z, ref pace.AsideZ, dt, SurfaceTime));
                        var swell = DeformMath.Ease(now.SwellDepth, target.SwellDepth, ref pace.Swell, dt, SurfaceTime);

                        // A roundness that was not measured before, or is not now, has nothing to come from: the share of it does the easing.
                        var round = now.Round > 0f && target.Round > 0f ? DeformMath.Ease(now.Round, target.Round, ref pace.Round, dt, SurfaceTime) : target.Round;
                        var rise = now.Rise > 0f && target.Rise > 0f ? DeformMath.Ease(now.Rise, target.Rise, ref pace.Rise, dt, SurfaceTime) : target.Rise;
                        var there = depth == target.Depth && aside == target.Aside && round == target.Round && rise == target.Rise && swell == target.SwellDepth;
                        spot.Measured = there ? target : target with { Depth = depth, Aside = aside, Round = round, Rise = rise, SwellDepth = swell };
                        if (there)
                            spot.Pace = default;
                    }
                }

                spot.SurfaceMix = DeformMath.Ease(spot.SurfaceMix, has ? 1f : 0f, ref spot.SurfaceMixVelocity, dt, SurfaceTime);
                spot.DomeShare = DeformMath.Ease(spot.DomeShare, has && target.Round > 0f ? 1f : 0f, ref spot.DomeVelocity, dt, SurfaceTime);
                if (!has && spot.SurfaceMix <= 0f)
                    spot.HasMeasured = false;
            }
        }
    }

    /// <summary>
    /// Takes a place from where the guess has it to where its body's skin was measured to be, as far as the measure
    /// counts by now: <paramref name="depth"/> comes in as the guess and goes out as how far the skin stands out
    /// from the place's bone; what comes back is how far the place's middle lies beside the line out from the bone.
    /// Also says how round the place is this frame, for the skin's map and for a holding hand.
    /// </summary>
    private static Vector3 OnMeasuredSkin(SpotState spot, PoseEditor editor, ref float depth)
    {
        // How round that part of a body is taken to be while nobody measured it, larger with a chest made larger as the depth is.
        var guessDepth = MathF.Max(spot.Setup.Depth, 1e-4f);
        var facts = spot.Facts;
        var round = facts.RoundGuess * MathF.Max(depth / guessDepth, 1f);
        var rise = round * facts.RiseGuess;
        var world = editor.WorldPerModel;
        (spot.Round, spot.Dome, spot.Rise) = (round * world, 0f, rise * world);

        var mix = spot.SurfaceMix;
        if (!(mix > 0f) || !spot.HasMeasured)
            return Vector3.Zero;

        // A body scaling plugin, or the game's own slider, makes the part larger by scaling the bone that carries it:
        // the skin goes out from that bone by as much.
        var measure = spot.Measured;
        var swell = 1f;
        if (measure.SwellBone.Length > 0 && editor.Find(measure.SwellBone) is { Valid: true } bone && editor.TryGet(bone, out var now))
            swell = Math.Clamp(MathF.Max(now.Scale.X, MathF.Max(now.Scale.Y, now.Scale.Z)), 0.5f, 3f);

        var measured = measure.Depth + (swell - 1f) * measure.SwellDepth;
        if (!float.IsFinite(measured) || !float.IsFinite(measure.Aside.X + measure.Aside.Y + measure.Aside.Z))
            return Vector3.Zero;

        depth += (measured - depth) * mix;
        if (measure.Round > 0f)
        {
            round += (measure.Round * swell - round) * mix;
            rise += ((measure.Rise > 0f ? measure.Rise * swell : measure.Round * swell * facts.RiseGuess) - rise) * mix;
        }

        (spot.Round, spot.Dome, spot.Rise) = (round * world, spot.DomeShare * mix, MathF.Min(rise, round) * world);
        return measure.Aside * mix;
    }

    // ---- a holding hand ----

    /// <summary> How quickly a holding hand's fingers follow what is under them, in seconds: soft enough that they never twitch as the hand glides. </summary>
    private const float GripSettle = 0.07f;

    /// <summary>
    /// What a holding hand has under it at a place, in the hand's own body's model space: a ball for a round part, a
    /// limb for an arm, a thigh or a tail, the trunk seen from its side for a waist or a hip, something flat for the rest.
    /// </summary>
    internal static GripSurface GripOf(SpotState spot, Vector3 point, Vector3 normal, PoseEditor editor)
    {
        if (spot.IsShaft)
            return ShaftGrip(spot, point, normal, editor);

        var perWorld = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        var surface = new GripSurface { Point = editor.ToModel(point), Normal = editor.DirectionToModel(normal) };
        surface.Normal = surface.Normal.LengthSquared() > 1e-8f ? Vector3.Normalize(surface.Normal) : Vector3.UnitZ;

        var scale = spot.Scale > 1e-3f && float.IsFinite(spot.Scale) ? spot.Scale : 1f;
        var standsOut = MathF.Max(Vector3.Dot(spot.WorldPos - spot.AnchorWorld, spot.WorldOut), 0f);
        var template = spot.Setup.Template;
        // A limb, or for a waist or a hip the trunk, which runs up and down and is thicker.
        var line = TrunkOrLimb(spot);
        var (thinnest, thickest) = spot.LineWorld != Vector3.Zero ? (0.02f, 0.2f) : (0.07f, 0.25f);

        if (line != Vector3.Zero)
        {
            var axis = line - normal * Vector3.Dot(line, normal);
            if (axis.LengthSquared() > 0.04f)
            {
                // A foot: the fingers go round its sides as round something about as thick as it is high, and never below
                // the ground it stands on, where its body stands.
                surface.Axis = Vector3.Normalize(editor.DirectionToModel(axis));
                surface.Round = (template == PartTemplates.Feet ? FootRound * scale : Math.Clamp(standsOut, thinnest * scale, thickest * scale)) * perWorld;
                if (template == PartTemplates.Feet && spot.Owner.Editor is { } body)
                    (surface.Ground, surface.Up) = (editor.ToModel(body.ToWorld(Vector3.Zero)), Vector3.Normalize(editor.DirectionToModel(body.DirectionToWorld(Vector3.UnitY))));
                return surface;
            }
        }

        if (spot.Round > 0f)
        {
            // As far as it stands out from the body it is part of: past that, the body is under the fingers.
            surface.Round = spot.Round * perWorld;
            surface.Floor = (spot.Rise > 0f ? MathF.Min(spot.Rise, spot.Round) : spot.Round) * perWorld;
        }
        else if (template is PartTemplates.Ears or PartTemplates.Nose)
        {
            // Small enough to close the fingers round.
            surface.Round = 0.02f * scale * perWorld;
        }

        return surface;
    }

    /// <summary>
    /// Which way a holding hand's fingers are to point, along the skin, in the world: on a limb or round the trunk,
    /// across it, so that they can go round; elsewhere the way the arm reached, as a resting hand lies.
    /// </summary>
    /// <param name="along"> The line to go round, where the place's own does not say it: for a shaft, the way it runs where the hand is. </param>
    private static Vector3 HoldFingersWay(HandState hand, ActRun act, SpotState spot, Vector3 normal, Vector3 reach, PoseEditor editor, float dt, Vector3 along = default)
    {
        var flat = reach - normal * Vector3.Dot(reach, normal);
        var wanted = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.Zero;
        var line = along != Vector3.Zero ? along : TrunkOrLimb(spot);
        var across = Vector3.Cross(line, normal);
        if (line != Vector3.Zero && across.LengthSquared() > 0.04f)
        {
            // Round the side the arm came from; where that says little, the way that hand lies by itself, toward its own body's other side.
            across = Vector3.Normalize(across);
            var own = editor.DirectionToWorld(hand.IsRight ? Vector3.UnitX : -Vector3.UnitX);
            var lean = Vector3.Dot(wanted + own * 0.4f, across);
            if (act.WrapSide == 0 || MathF.Abs(lean) > 0.15f)
                act.WrapSide = lean < 0f ? -1 : 1;

            wanted = across * act.WrapSide;
        }

        if (wanted == Vector3.Zero)
            return reach;

        // Turned softly from what it was: a hand that glides from a shoulder onto an arm does not flick round.
        wanted = editor.DirectionToModel(wanted);
        if (act.WrapWay == Vector3.Zero || !float.IsFinite(act.WrapWay.X + act.WrapWay.Y + act.WrapWay.Z))
        {
            act.WrapWay = wanted;
        }
        else
        {
            var turned = Vector3.Lerp(act.WrapWay, wanted, dt > 0f ? 1f - MathF.Exp(-dt / GripTurn) : 0f);
            act.WrapWay = turned.LengthSquared() > 1e-6f ? Vector3.Normalize(turned) : wanted;
        }

        return editor.DirectionToWorld(act.WrapWay);
    }

    /// <summary> How quickly a holding hand's fingers turn to point another way along the skin, in seconds. </summary>
    private const float GripTurn = 0.15f;

    /// <summary> How much further than usual a thumb may open to get round a shaft, in degrees. </summary>
    private const float ShaftThumbOpen = 45f;

    /// <summary> How thick a foot is taken to be for a hand that holds it, as the radius of what the fingers go round, in metres on a body of usual size: about as high as it is, so fingers round its sides stay above the floor it stands on. </summary>
    private const float FootRound = 0.032f;

    /// <summary> The line a holding hand's fingers go round at a place, in the world: a limb's own, or the trunk's, bottom to top, for a waist or a hip. Zero for a place that has none. </summary>
    private static Vector3 TrunkOrLimb(SpotState spot)
    {
        if (spot.LineWorld != Vector3.Zero)
            return spot.LineWorld;

        return spot.Setup.Template is PartTemplates.Waist or PartTemplates.Hips ? Vector3.Transform(Vector3.UnitY, spot.FrameRot) : Vector3.Zero;
    }

    /// <summary>
    /// The fingers of a holding hand: palm on the skin, each finger closed as far as it takes to lie on what is under
    /// it, a little spread, the thumb apart from them and down on the skin as well. Called after the hand has been
    /// placed. <paramref name="share"/>: how much of that shows, 0 to 1, as the hold comes and goes.
    /// <paramref name="solve"/>: the place is there to go by; otherwise the fingers stay as they last were.
    /// </summary>
    private static void HoldFingers(HandState hand, ActRun act, float share, bool solve, float dt)
    {
        var editor = hand.Owner.Editor!;
        var palm = Vector3.Transform(hand.PalmModel, hand.AppliedTurn);
        var fingers = Vector3.Transform(hand.FingersModel, hand.AppliedTurn);
        if (!float.IsFinite(palm.X + palm.Y + palm.Z + fingers.X + fingers.Y + fingers.Z) || palm.LengthSquared() < 1e-8f || fingers.LengthSquared() < 1e-8f)
            return;

        (palm, fingers) = (Vector3.Normalize(palm), Vector3.Normalize(fingers));
        if (solve)
        {
            Span<float> wanted = stackalloc float[HandGrip.Slots];
            wanted.Clear();
            // Round a shaft, which is thin and may be bent: the fingers go by the shaft itself, every piece of each is kept
            // out of it, they stay together, and the thumb is not turned away along it, where the other hand may be, but
            // may open further to get round it.
            if (act.Spot.IsShaft)
                SolveGrip(hand, editor, palm, fingers, ShaftSurface.Of(act.Spot, editor), wanted, thumbOpen: ShaftThumbOpen, spread: false, along: true, straightTips: false);
            else
                SolveGrip(hand, editor, palm, fingers, GripOf(act.Spot, act.Point, act.Normal, editor), wanted);
            // Round a shaft a finger that would be in it is out of it at once: only closing is eased.
            var follow = !act.WrapSet ? 1f : dt > 0f ? 1f - MathF.Exp(-dt / GripSettle) : 0f;
            var shaft = act.Spot.IsShaft;
            for (var i = 0; i < HandGrip.Slots; i++)
            {
                if (float.IsFinite(wanted[i]))
                    act.Wrap[i] += (wanted[i] - act.Wrap[i]) * (shaft && wanted[i] < act.Wrap[i] ? 1f : follow);
            }

            act.WrapSet = true;
        }

        // Round a shaft, a finger that would be in it is out of it whenever the hand is near, however far the rest has closed.
        var shaftNear = act.Spot.IsShaft && act.WrapSet;
        if (act.WrapSet && (share > 0f || (shaftNear && solve)))
            ApplyGrip(hand, editor, palm, act.Wrap, MathF.Min(share, 1f), spread: !act.Spot.IsShaft, openShare: shaftNear ? (solve ? 1f : MathF.Min(share * 3f, 1f)) : -1f);
    }

    /// <summary> Where one finger's joints are right now, base joint first, and where its tip is taken to be, in model space. Returns how many joints; 0 for a finger the body does not have. </summary>
    /// <param name="straight"> Past the last joint the finger goes straight on from the part before as the animation has it, turned as the last bone has been since, whatever the bones' own axes: for hands held in hands. </param>
    private static int FingerPoints(HandState hand, PoseEditor editor, int finger, Vector3 fingers, Span<Vector3> points, bool straight = false)
    {
        var joints = Math.Min(hand.FingerJoints[finger], HandGrip.Joints);
        Xform last = default, before = default;
        for (var k = 0; k < joints; k++)
        {
            if (!editor.TryGet(hand.Fingers[finger * 3 + k], out var joint))
            {
                joints = k;
                break;
            }

            points[k] = joint.Pos;
            (before, last) = (last, joint);
        }

        if (joints == 0)
            return 0;

        // The skeleton has no bone at a fingertip. Past its last joint a finger goes on the way the part before it
        // runs, bent on by as much as the last joint is turned against the one before; about as long as that part
        // where two parts are still to come (the game's own fingers have two joints), shorter after a third joint.
        var along = fingers;
        var length = hand.PalmLength / MathF.Max(editor.WorldPerModel, 1e-4f) * 0.8f;
        if (joints >= 2)
        {
            var part = points[joints - 1] - points[joints - 2];
            if (part.LengthSquared() > 1e-10f)
            {
                length = part.Length() * (joints == 2 ? 1f : 0.8f);
                var bend = Quaternion.Normalize(last.Rot * Quaternion.Conjugate(before.Rot));
                along = Vector3.Normalize(Vector3.Transform(part, bend));

                // Whatever the bones' own axes: the part before the tip as the animation has it, straight on, turned
                // as the last bone has been turned since.
                if (straight && editor.TryGetUnwritten(hand.Fingers[finger * 3 + joints - 1], out var lastThen)
                    && editor.TryGetUnwritten(hand.Fingers[finger * 3 + joints - 2], out var beforeThen) && (lastThen.Pos - beforeThen.Pos).LengthSquared() > 1e-10f)
                    along = Vector3.Normalize(Vector3.Transform(lastThen.Pos - beforeThen.Pos, Quaternion.Normalize(last.Rot * Quaternion.Conjugate(lastThen.Rot))));
            }
        }

        points[joints] = points[joints - 1] + along * length;
        return joints;
    }

    /// <summary> How far a finger turns about the way the palm faces before it closes, in radians: the thumb away from the fingers as far as the hold has it, the others spread from the middle finger. </summary>
    private static float FingerTurn(HandState hand, PoseEditor editor, int finger, ReadOnlySpan<Vector3> points, Vector3 palm, float thumbApart)
    {
        if (finger == HandState.Thumb)
            return thumbApart;

        var degrees = HandGrip.Spread(finger);
        if (degrees <= 0f || hand.FingerJoints[HandState.Middle] == 0 || !editor.TryGet(hand.Fingers[HandState.Middle * 3], out var middle))
            return 0f;

        var part = points[1] - points[0];
        return part.LengthSquared() > 1e-10f ? HandGrip.SpreadTurn(Vector3.Normalize(part), palm, points[0] - middle.Pos, degrees) : 0f;
    }

    /// <summary>
    /// Works out how far every joint of a holding hand closes for what is under it: see <see cref="HandGrip.Wrap{TSurface}"/>.
    /// Only the fingers from <paramref name="first"/> to <paramref name="last"/>; for a hand holding a hand, how much further the
    /// thumb may open to get out of the way, how far a finger and the thumb with nothing under them close, whether the
    /// fingers are spread and the thumb first turned away from them, and that every piece of a finger, not only its
    /// joints, stays out of the skin.
    /// </summary>
    /// <param name="straightTips"> Where the tips are taken to be: as for hands held in hands (see FingerPoints), or as the fingers' last joints bend; by default the first where every piece is kept out, the second otherwise. </param>
    private static void SolveGrip<TSurface>(HandState hand, PoseEditor editor, Vector3 palm, Vector3 fingers, in TSurface surface, Span<float> wanted,
        int first = HandState.Thumb, int last = HandState.Little, float thumbOpen = 0f, float reach = 1f, bool spread = true, ReadOnlySpan<float> hints = default, bool along = false, float thumbReach = 1f,
        bool? straightTips = null)
        where TSurface : struct, IGripSurface
    {
        var pad = HandGrip.PadShare * hand.PalmLength / MathF.Max(editor.WorldPerModel, 1e-4f);
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        for (var finger = first; finger <= last; finger++)
        {
            var joints = FingerPoints(hand, editor, finger, fingers, points, straight: straightTips ?? along);
            if (joints == 0)
                continue;

            if (finger == HandState.Thumb && spread)
            {
                var part = points[1] - points[0];
                wanted[HandGrip.ThumbApartSlot] = part.LengthSquared() > 1e-10f ? HandGrip.ThumbTurn(Vector3.Normalize(part), fingers, palm) : 0f;
            }

            // Spread, or the thumb turned away, first: the finger closes from where that leaves it.
            var about = spread ? FingerTurn(hand, editor, finger, points, palm, wanted[HandGrip.ThumbApartSlot]) : 0f;
            if (about != 0f)
            {
                var turn = Quaternion.CreateFromAxisAngle(palm, about);
                for (var k = 1; k <= joints; k++)
                    points[k] = points[0] + Vector3.Transform(points[k] - points[0], turn);
            }

            HandGrip.Wrap(points[..(joints + 1)], palm, fingers, surface, pad, finger == HandState.Thumb, wanted.Slice(finger * HandGrip.Joints, joints), thumbOpen, reach,
                hints.Length >= HandGrip.Slots ? hints.Slice(finger * HandGrip.Joints, joints) : default, along, thumbReach);
        }
    }

    /// <summary> Closes a holding hand's fingers by what was worked out for them, on top of where the animation has them; only those from <paramref name="from"/> to <paramref name="to"/>. </summary>
    /// <param name="spread"> Spread the fingers and turn the thumb as worked out (see FingerTurn); a hand holding a hand does neither. </param>
    /// <param name="openShare"> How much of a joint's opening to get out of what is under it shows, 0 to 1, where that is to go by itself rather than by <paramref name="share"/>: round something thin, a finger the animation has across it is out of it before the hand gets there. Below zero: by <paramref name="share"/>. </param>
    private static void ApplyGrip(HandState hand, PoseEditor editor, Vector3 palm, ReadOnlySpan<float> wrap, float share, int from = HandState.Thumb, int to = HandState.Little, bool spread = true, float openShare = -1f)
    {
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        for (var finger = from; finger <= to; finger++)
        {
            var joints = Math.Min(hand.FingerJoints[finger], HandGrip.Joints);
            if (joints == 0 || !editor.TryGet(hand.Fingers[finger * 3], out var first))
                continue;

            // The whole finger about the way the palm faces: spread, or the thumb away from the fingers.
            points[0] = first.Pos;
            points[1] = joints > 1 && editor.TryGet(hand.Fingers[finger * 3 + 1], out var second) ? second.Pos : first.Pos;
            var about = spread ? FingerTurn(hand, editor, finger, points, palm, wrap[HandGrip.ThumbApartSlot]) * share : 0f;
            if (MathF.Abs(about) > 1e-5f && float.IsFinite(about))
            {
                var turn = Quaternion.CreateFromAxisAngle(palm, about);
                var bone = hand.Fingers[finger * 3];
                editor.MoveSubtree(bone, first.Pos, first.Pos, turn, includeSelf: false, exclude: BoneRef.None);
                editor.Set(bone, new Xform(first.Pos, Quaternion.Normalize(turn * first.Rot), first.Scale));
            }

            // Then joint by joint toward the palm, as far as each was found to go; below zero it opens.
            var direction = Vector3.Zero;
            var hinge = Vector3.Zero;
            for (var k = 0; k < joints; k++)
            {
                var bone = hand.Fingers[finger * 3 + k];
                if (!editor.TryGet(bone, out var joint))
                    break;

                if (k + 1 < joints && editor.TryGet(hand.Fingers[finger * 3 + k + 1], out var next) && (next.Pos - joint.Pos).LengthSquared() > 1e-10f)
                    direction = Vector3.Normalize(next.Pos - joint.Pos);
                if (direction == Vector3.Zero)
                    break;

                var axis = HandGrip.Hinge(direction, palm, hinge);
                var found = wrap[finger * HandGrip.Joints + k];
                var angle = found * (openShare >= 0f && found < 0f ? openShare : share);
                if (axis == Vector3.Zero)
                    continue;

                hinge = axis;
                if (MathF.Abs(angle) < 1e-5f || !float.IsFinite(angle))
                    continue;

                var turn = Quaternion.CreateFromAxisAngle(axis, angle);
                editor.MoveSubtree(bone, joint.Pos, joint.Pos, turn, includeSelf: false, exclude: BoneRef.None);
                editor.Set(bone, new Xform(joint.Pos, Quaternion.Normalize(turn * joint.Rot), joint.Scale));
                direction = Vector3.Normalize(Vector3.Transform(direction, turn));
            }
        }
    }
}
