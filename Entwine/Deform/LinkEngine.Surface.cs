using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> Where this body's skin really is, as measured from the models it shows (see <see cref="BodySurface"/>). </summary>
    public volatile BodySurface? Surface;
}

/// <summary> What follows from which ready-made place a place is and which bone it sits by. </summary>
internal sealed class SpotFacts
{
    /// <summary> The texts these answers are for: the very objects, so a setup with other texts gets its own. </summary>
    public readonly string? Template, Bone;

    /// <summary> For adults only (<see cref="PartTemplates.IsAdult"/>); along a plug's chain (<see cref="PartTemplates.Shaft"/>). </summary>
    public readonly bool Adult, Shaft, Balls, OnChest;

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
        Balls = template == PartTemplates.Balls;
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

    /// <summary> The body's measures were looked at for this place before. </summary>
    public bool Seen;

    /// <summary> How fast each number of the measure in use is changing on its way to the newest one. </summary>
    public MeasurePace Pace;

    /// <summary> How much the measure counts instead of the guess, 0 to 1: it comes in and goes softly, so a place never jumps. </summary>
    public float SurfaceMix, SurfaceMixVelocity;

    /// <summary> How much of the measure is a measured roundness, 0 to 1, eased like the rest. </summary>
    public float DomeShare, DomeVelocity;

    /// <summary> This frame: the radius of the ball this place is the cap of, in metres in the world; 0 for a place that is not round. </summary>
    public float Round;

    /// <summary> This frame: how far the place's own area follows that ball instead of lying flat, 0 to 1. </summary>
    public float Dome;

    /// <summary> This frame: how far the top of that ball stands out from the body it is part of, in metres in the world. </summary>
    public float Rise;

    /// <summary> The measured outer skin in use (see <see cref="SkinProfile"/>), the one before it while a new one comes in, and how far the new one has come, 0 to 1. </summary>
    public SkinProfile? Profile, ProfileWas;
    public float ProfileMix = 1f, ProfileMixVelocity;

    /// <summary> This frame, in the owner's model space: where the table's top is, without what giving or a larger bone moved the place by. </summary>
    public Vector3 ProfileOrigin, GiveShift;

    /// <summary> This frame, in the owner's model space: how far giving moved the place's own bone (and the place with it), how it turned that bone, and where the bone was before. </summary>
    public Vector3 GiveOff, GivePivot;
    public Quaternion GiveTurn = Quaternion.Identity;

    /// <summary> This frame, in the owner's model space: how far the body turned the table with it from how its animation has it (see LinkEngine.ReadProfiles). </summary>
    public Quaternion ProfileTurn = Quaternion.Identity;

    /// <summary> This frame: how much larger the bone that swells the place makes it, 1 at its usual size, and where that bone is (model space, before giving moved it). </summary>
    public float Swell = 1f;
    public Vector3 SwellPivot;

    /// <summary> This frame: how much the outer skin counts for hands and arms, 0 to 1; 0 where there is none or it is not used. </summary>
    public float ProfileShare;

    /// <summary> Counts up every frame the outer skin is worked out anew; and the skin round a hand on it this frame. </summary>
    public long ProfileFrame;
    public SkinPatch? Patch;
}

/// <summary> How fast each number of a place's measure is changing: see <see cref="DeformMath.Ease"/>. </summary>
internal struct MeasurePace
{
    public float Depth, AsideX, AsideY, AsideZ, Round, Rise, Swell;
}

internal sealed partial class LinkEngine
{
    /// <summary> How long a measure takes to come in or to go, and to go over into the next one, in seconds. </summary>
    public const float SurfaceTime = 0.6f;

    /// <summary> Brings each place's measure toward what its body's surface says now. </summary>
    private void EaseSurfaces(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            var surface = member.Surface;
            foreach (var spot in member.Spots)
            {
                var has = spot.NewestMeasure(surface, out var target);

                // A place that is only there for a pair's own hand was not there before, and is where the skin is from the start: nothing is on it that would jump.
                if (has && !spot.Seen && Member.IsTold(spot.Setup))
                    (spot.SurfaceMix, spot.DomeShare) = (1f, target.Round > 0f ? 1f : 0f);
                spot.Seen = true;
                if (has)
                {
                    if (!spot.HasMeasured || spot.SurfaceMix <= 0f)
                    {
                        (spot.Measured, spot.HasMeasured, spot.Pace) = (target, true, default);
                    }
                    else if (!target.Equals(spot.Measured))
                    {
                        var now = spot.Measured;
                        ref var pace = ref spot.Pace;
                        var depth = DeformMath.Ease(now.Depth, target.Depth, ref pace.Depth, dt, SurfaceTime);
                        var aside = new Vector3(
                            DeformMath.Ease(now.Aside.X, target.Aside.X, ref pace.AsideX, dt, SurfaceTime),
                            DeformMath.Ease(now.Aside.Y, target.Aside.Y, ref pace.AsideY, dt, SurfaceTime),
                            DeformMath.Ease(now.Aside.Z, target.Aside.Z, ref pace.AsideZ, dt, SurfaceTime));
                        var swell = DeformMath.Ease(now.SwellDepth, target.SwellDepth, ref pace.Swell, dt, SurfaceTime);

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

                var newest = spot.HasMeasured ? spot.Measured.Profile : null;
                if (!ReferenceEquals(newest, spot.Profile) && (newest != null || !spot.HasMeasured))
                {
                    spot.ProfileWas = spot.Profile != null && newest != null ? spot.Profile : null;
                    spot.Profile = newest;
                    (spot.ProfileMix, spot.ProfileMixVelocity) = (spot.ProfileWas != null ? 0f : 1f, 0f);
                }

                if (spot.ProfileWas != null)
                {
                    spot.ProfileMix = DeformMath.Ease(spot.ProfileMix, 1f, ref spot.ProfileMixVelocity, dt, SurfaceTime);
                    if (spot.ProfileMix >= 1f)
                        (spot.ProfileWas, spot.ProfileMix, spot.ProfileMixVelocity) = (null, 1f, 0f);
                }
            }
        }
    }

    /// <summary> Takes a place from where the guess has it to where its body's skin was measured to be, as far as the measure counts by now. </summary>
    private static Vector3 OnMeasuredSkin(SpotState spot, PoseEditor editor, ref float depth)
    {
        var guessDepth = MathF.Max(spot.Setup.Depth, 1e-4f);
        var facts = spot.Facts;
        var round = facts.RoundGuess * MathF.Max(depth / guessDepth, 1f);
        var rise = round * facts.RiseGuess;
        var world = editor.WorldPerModel;
        (spot.Round, spot.Dome, spot.Rise) = (round * world, 0f, rise * world);

        var mix = spot.SurfaceMix;
        if (!(mix > 0f) || !spot.HasMeasured)
            return Vector3.Zero;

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

    /// <summary> Hands and arms go by the outer skin a measure found round a chest (see <see cref="SkinProfile"/>): a hand on it rests on it, fingers lie on it, an arm goes round it. </summary>
    internal bool KeepToOuterSkin = true;

    /// <summary> How far beside its top a place's outer skin is gone by, in metres at the body's usual size: from the first to the second it fades out. </summary>
    private const float OuterFrom = 0.09f, OuterTo = 0.115f;

    /// <summary> How far a hand is lifted onto the outer skin at the most, in metres at the body's usual size. </summary>
    private const float OuterMost = 0.03f;
    private const int RaisePasses = 2;

    /// <summary> How far behind a place's top its outer skin still counts, past how far the place stands out of the body, in metres. </summary>
    private const float OuterBehind = 0.01f;

    /// <summary> Works out, for every chest place with a measured outer skin, where that skin is this frame. </summary>
    private void ReadProfiles(List<Member> members)
    {
        foreach (var member in members)
        {
            var editor = member.Ready ? member.Editor : null;
            foreach (var spot in member.Spots)
            {
                spot.ProfileShare = 0f;
                if (!KeepToOuterSkin || editor == null || !spot.Found || spot.Profile == null || !spot.Facts.OnChest || !(spot.Dome > 0f))
                    continue;

                var (off, turn) = (Vector3.Zero, Quaternion.Identity);
                if (member.GiveMoved)
                {
                    foreach (var give in member.Give)
                    {
                        if (give.Bone != spot.Setup.Bone)
                            continue;
                        var angle = give.Turn.Length();
                        (off, turn) = (give.Off, angle > 1e-6f ? Quaternion.CreateFromAxisAngle(give.Turn / angle, angle) : Quaternion.Identity);
                    }
                }

                var origin = editor.ToModel(spot.WorldPos) - spot.Setup.Offset - off;
                var pivot = origin;
                var leaned = Quaternion.Identity;
                if (editor.Find(spot.Setup.Bone) is { Valid: true } bone && editor.TryGet(bone, out var at))
                {
                    pivot = at.Pos - off;

                    leaned = Turned(editor, bone);
                    if (leaned != Quaternion.Identity)
                        origin = pivot + Vector3.Transform(origin - pivot, leaned);
                }
                else
                {
                    turn = Quaternion.Identity;
                }

                if (off == Vector3.Zero && turn == Quaternion.Identity)
                    pivot = origin;

                var (swell, swellAt) = (1f, pivot);
                if (spot.Measured.SwellBone.Length > 0 && editor.Find(spot.Measured.SwellBone) is { Valid: true } swells && editor.TryGet(swells, out var now))
                {
                    swell = Math.Clamp(MathF.Max(now.Scale.X, MathF.Max(now.Scale.Y, now.Scale.Z)), 0.5f, 3f);
                    swellAt = spot.Measured.SwellBone == spot.Setup.Bone ? now.Pos - off : now.Pos;
                }

                var outward = spot.Setup.Out.LengthSquared() > 1e-6f ? Vector3.Normalize(spot.Setup.Out) : Vector3.UnitZ;
                origin -= Vector3.Transform(outward, leaned) * ((swell - 1f) * spot.Measured.SwellDepth * spot.SurfaceMix);
                var arm = origin - pivot;
                var shift = off + Vector3.Transform(arm, turn) - arm + (origin - swellAt) * (swell - 1f);
                (spot.ProfileOrigin, spot.GiveShift, spot.GiveOff, spot.GivePivot, spot.GiveTurn, spot.ProfileTurn) = (origin, shift, off, pivot, turn, leaned);
                (spot.Swell, spot.SwellPivot) = (swell, swellAt);
                spot.ProfileShare = float.IsFinite(origin.X + origin.Y + origin.Z + shift.X + shift.Y + shift.Z) ? Math.Clamp(spot.Dome, 0f, 1f) : 0f;
                spot.ProfileFrame++;
            }
        }
    }

    /// <summary> How the bone a bone hangs on is turned from where the animation has it this frame, in model space: the body leaned over or into a hug. </summary>
    private static Quaternion Turned(PoseEditor editor, BoneRef bone)
    {
        var parent = editor.ParentOf(bone);
        if (!parent.Valid || !editor.TryGet(parent, out var now) || !editor.TryGetUnwritten(parent, out var was))
            return Quaternion.Identity;

        var turn = Quaternion.Normalize(now.Rot * Quaternion.Conjugate(was.Rot));
        if (turn.W < 0f)
            turn = Quaternion.Negate(turn);
        return float.IsFinite(turn.X + turn.Y + turn.Z + turn.W) && turn.W < 1f - 1e-7f ? turn : Quaternion.Identity;
    }

    /// <summary> A place's outer skin as seen from a body's model space (that of the body whose hand or arm it is), or of the newest or the one before. </summary>
    internal static bool ViewOf(SpotState spot, PoseEditor from, out SkinView view, bool before = false)
    {
        view = default;
        var profile = before ? spot.ProfileWas : spot.Profile;
        if (!(spot.ProfileShare > 0f) || profile == null || spot.Owner.Editor is not { } theirs)
            return false;

        var (outward, one, two) = spot.ProfileTurn == Quaternion.Identity
            ? (profile.Out, profile.One, profile.Two)
            : (Vector3.Transform(profile.Out, spot.ProfileTurn), Vector3.Transform(profile.One, spot.ProfileTurn), Vector3.Transform(profile.Two, spot.ProfileTurn));
        view.Profile = profile;
        if (ReferenceEquals(from, theirs))
        {
            (view.Top, view.Out, view.One, view.Two, view.ToTable) = (spot.ProfileOrigin, outward, one, two, 1f);
        }
        else
        {
            Vector3 Way(Vector3 v) => Vector3.Normalize(from.DirectionToModel(theirs.DirectionToWorld(v)));
            view.Top = from.ToModel(theirs.ToWorld(spot.ProfileOrigin));
            (view.Out, view.One, view.Two) = (Way(outward), Way(one), Way(two));
            view.ToTable = from.WorldPerModel / MathF.Max(theirs.WorldPerModel, 1e-4f);
        }

        Vector3 Local(Vector3 v) => new(Vector3.Dot(v, outward), Vector3.Dot(v, one), Vector3.Dot(v, two));
        view.Given = spot.GiveOff != Vector3.Zero || spot.GiveTurn != Quaternion.Identity || spot.Swell != 1f;
        if (view.Given)
        {
            (view.GiveOff, view.GivePivot, view.GiveAtTop) = (Local(spot.GiveOff), Local(spot.GivePivot - spot.ProfileOrigin), Local(spot.GiveShift));
            (view.Swell, view.SwellPivot) = (spot.Swell - 1f, Local(spot.SwellPivot - spot.ProfileOrigin));
            var turn = spot.GiveTurn;
            var size = MathF.Sqrt(MathF.Max(0f, 1f - turn.W * turn.W));
            view.GiveTurn = size > 1e-6f
                ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(Local(new Vector3(turn.X, turn.Y, turn.Z) / size)), 2f * MathF.Acos(Math.Clamp(turn.W, -1f, 1f)))
                : Quaternion.Identity;
        }
        else
        {
            view.GiveTurn = Quaternion.Identity;
        }

        view.Floor = spot.Rise / MathF.Max(theirs.WorldPerModel, 1e-4f) + OuterBehind;
        view.Share = spot.ProfileShare;
        return true;
    }

    /// <summary> What an arm must stay out of this frame: both bodies' chests and real skin, and the thing its hand is on.
    /// The arms of both bodies are left out. </summary>
    private ArmRoom RoomFor(HandState hand, Member? other, SpotState? touched, Vector3? toward = null, ThingRoom thing = default)
    {
        var room = default(ArmRoom);
        if (hand.Owner.Editor is not { } editor)
            return room;

        void Take(Member body)
        {
            foreach (var spot in body.Spots)
            {
                if (spot.ProfileShare > 0f && ViewOf(spot, editor, out var view))
                    room.Add(view, ReferenceEquals(spot, touched));
            }
        }

        var own = other == null || ReferenceEquals(other, hand.Owner);
        if (KeepToOuterSkin)
        {
            Take(hand.Owner);
            if (!own)
                Take(other!);
        }

        // The real skin is for every hand that goes to a body: in an act, resting on a place, or round somebody in a hug.
        if (KeepToRealSkin)
        {
            if (!own && TouchOf(other!) is { } theirs)
                room.Body = new RealSkinView { Skin = theirs, From = editor, Skip = TouchSkin.SkipArms };
            if (TouchOf(hand.Owner) is { } mine)
                room.OwnBody = new RealSkinView { Skin = mine, From = editor, Skip = TouchSkin.SkipArms };

            // The other body's skin is posed once between the shoulder and the place, as far round as the arm can go: the questions about the arm this
            // frame are then within it. Its own body's skin is only asked about where the hand is on its way, and is posed there as asked.
            if (room.Body.Skin is { } body && (toward ?? (touched is { Found: true } ? touched.WorldPos : null)) is { } there)
            {
                var shoulder = editor.ToWorld(hand.RestUpper.Pos);
                var apart = Vector3.Distance(shoulder, there);
                body.Prepare((shoulder + there) * 0.5f, apart * 0.5f + hand.ReachWorld * 0.35f + TouchSkin.Reach * body.Size);
            }
        }

        room.Thing = thing;
        if (!room.Any)
            return room;

        var perModel = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        (room.Upper, room.ForearmFrom, room.ForearmTo) = (0.29f * hand.PalmLength * perModel, 0.24f * hand.PalmLength * perModel, 0.16f * hand.PalmLength * perModel);
        room.Own = own;
        return room;
    }

    /// <summary> A place's outer skin as seen from somewhere, with the skin round a point there (in that space) worked out for this frame. </summary>
    private static SkinView WithPatch(SpotState spot, SkinView view, Vector3 point)
    {
        var local = view.Local(point);
        if (local.Y * local.Y + local.Z * local.Z > SkinProfile.Reach * SkinProfile.Reach * 1.44f)
            return view;

        var patch = spot.Patch ??= new SkinPatch();
        if (patch.Frame != spot.ProfileFrame || !patch.Covers(local.Y, local.Z))
            patch.Make(view, local.Y, local.Z, spot.ProfileFrame);
        view.Patch = patch;
        return view;
    }

    /// <summary> The other chest place of the same body that has an outer skin this frame, if any. </summary>
    private static SpotState? TwinOf(SpotState spot)
    {
        foreach (var other in spot.Owner.Spots)
        {
            if (!ReferenceEquals(other, spot) && other.ProfileShare > 0f && other.Facts.OnChest && other.Setup.Template == spot.Setup.Template)
                return other;
        }

        return null;
    }

    /// <summary> A point on a body's skin (in the world), with the way the skin faces there, lifted out onto the outer skin of any of the body's chest places it lies under. </summary>
    internal static Vector3 RaiseOntoSkin(Member body, Vector3 point, ref Vector3 normal)
    {
        if (body.Editor is not { } editor)
            return point;

        var (best, way) = (0f, Vector3.Zero);
        SpotState? from = null;
        foreach (var spot in body.Spots)
        {
            if (!(spot.ProfileShare > 0f) || Vector3.DistanceSquared(point, spot.WorldPos) > 0.0256f * spot.Scale * spot.Scale || Vector3.Dot(normal, spot.WorldOut) < 0.3f)
                continue;

            var model = editor.ToModel(point);
            var facing = MathF.Max(Vector3.Dot(editor.DirectionToModel(normal), Vector3.Transform(spot.Profile!.Out, spot.ProfileTurn)), 0.3f);
            var lift = Lift(spot, editor, model, facing, before: false, out var slope);
            if (spot.ProfileWas != null)
            {
                var mix = Math.Clamp(spot.ProfileMix, 0f, 1f);
                lift = lift * mix + Lift(spot, editor, model, facing, before: true, out _) * (1f - mix);
            }

            if (lift > best)
                (best, way, from) = (lift, slope, spot);
        }

        if (from == null || !(best > 0f))
            return point;

        var facingFrom = MathF.Max(Vector3.Dot(editor.DirectionToModel(normal), Vector3.Transform(from.Profile!.Out, from.ProfileTurn)), 0.3f);
        for (var pass = 0; pass < RaisePasses; pass++)
        {
            var at = editor.ToModel(point + normal * (MathF.Min(best, OuterMost) * editor.WorldPerModel));
            var more = Lift(from, editor, at, facingFrom, before: false, out var there, signed: true);
            if (from.ProfileWas != null)
            {
                var mix = Math.Clamp(from.ProfileMix, 0f, 1f);
                var was = Lift(from, editor, at, facingFrom, before: true, out _, signed: true);
                more = float.IsFinite(more) && float.IsFinite(was) ? more * mix + was * (1f - mix) : float.IsFinite(more) ? more : was;
            }

            if (!float.IsFinite(more) || MathF.Abs(more) < 1e-4f)
                break;

            best = Math.Clamp(MathF.Min(best, OuterMost) + more, 0f, OuterMost);
            if (there != Vector3.Zero)
                way = there;
        }

        if (!(best > 0f))
            return point;

        var world = MathF.Min(best, OuterMost) * editor.WorldPerModel;
        var lifted = point + normal * world;
        if (way != Vector3.Zero)
        {
            var turned = Vector3.Lerp(normal, editor.DirectionToWorld(way), DeformMath.SmoothStep(0f, 0.004f, world));
            if (turned.LengthSquared() > 1e-8f)
                normal = Vector3.Normalize(turned);
        }

        return lifted;
    }

    /// <summary> How far a point (model space) has to go out along a way that faces <paramref name="facing"/> of the place's way out to be on its outer skin. </summary>
    private static float Lift(SpotState spot, PoseEditor editor, Vector3 model, float facing, bool before, out Vector3 slope, bool signed = false)
    {
        slope = Vector3.Zero;
        if (!ViewOf(spot, editor, out var view, before))
            return signed ? float.NaN : 0f;

        var local = view.Local(model);
        if (local.X < -view.Floor || !view.Under(local, out var skin, out _, out var carried, out var x, out var y))
            return signed ? float.NaN : 0f;

        var under = skin.X - local.X;
        if (!signed && !(under > 0f))
            return 0f;

        slope = view.Facing(x, y, carried);
        var fade = 1f - DeformMath.SmoothStep(OuterFrom, OuterTo, MathF.Sqrt(x * x + y * y));
        return under / facing * view.Share * fade;
    }

    /// <summary> What a holding hand has under it at a place, in the hand's own body's model space. </summary>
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
        var line = TrunkOrLimb(spot);
        var (thinnest, thickest) = spot.LineWorld != Vector3.Zero ? (0.02f, 0.2f) : (0.07f, 0.25f);

        if (line != Vector3.Zero)
        {
            var axis = line - normal * Vector3.Dot(line, normal);
            if (axis.LengthSquared() > 0.04f)
            {
                surface.Axis = Vector3.Normalize(editor.DirectionToModel(axis));
                surface.Round = (template == PartTemplates.Feet ? FootRound * scale : Math.Clamp(standsOut, thinnest * scale, thickest * scale)) * perWorld;
                if (template == PartTemplates.Feet && spot.Owner.Editor is { } body)
                    (surface.Ground, surface.Up) = (editor.ToModel(body.ToWorld(Vector3.Zero)), Vector3.Normalize(editor.DirectionToModel(body.DirectionToWorld(Vector3.UnitY))));
                return surface;
            }
        }

        if (spot.Round > 0f)
        {
            surface.Round = spot.Round * perWorld;
            surface.Floor = (spot.Rise > 0f ? MathF.Min(spot.Rise, spot.Round) : spot.Round) * perWorld;
        }
        else if (template is PartTemplates.Ears or PartTemplates.Nose or PartTemplates.Lips)
        {
            surface.Round = 0.02f * scale * perWorld;
        }

        if (ViewOf(spot, editor, out var skin))
        {
            if (spot.ProfileWas != null && ViewOf(spot, editor, out var was, before: true))
            {
                var mix = Math.Clamp(spot.ProfileMix, 0f, 1f);
                (skin.Share, was.Share) = (skin.Share * mix, was.Share * (1f - mix));
                surface.SkinWas = was;
            }

            surface.Skin = WithPatch(spot, skin, surface.Point);
            if (TwinOf(spot) is { } twin && ViewOf(twin, editor, out var other))
                surface.Twin = WithPatch(twin, other, surface.Point);
        }

        return surface;
    }

    /// <summary> Which way a holding hand's fingers are to point, along the skin, in the world: on a limb or round the trunk, across it, so that they can go round. </summary>
    private static Vector3 HoldFingersWay(HandState hand, ActRun act, SpotState spot, Vector3 normal, Vector3 reach, PoseEditor editor, float dt, Vector3 along = default)
    {
        var flat = reach - normal * Vector3.Dot(reach, normal);
        var wanted = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.Zero;
        var line = along != Vector3.Zero ? along : TrunkOrLimb(spot);
        var across = Vector3.Cross(line, normal);
        if (line != Vector3.Zero && across.LengthSquared() > 0.04f)
        {
            across = Vector3.Normalize(across);
            var own = editor.DirectionToWorld(hand.IsRight ? Vector3.UnitX : -Vector3.UnitX);
            var lean = Vector3.Dot(wanted + own * 0.4f, across);
            if (act.WrapSide == 0 || MathF.Abs(lean) > 0.15f)
                act.WrapSide = lean < 0f ? -1 : 1;

            wanted = across * act.WrapSide;
        }

        if (wanted == Vector3.Zero)
            return reach;

        return TurnFingers(act, editor, editor.DirectionToModel(wanted), dt);
    }

    /// <summary> Turns a hand's fingers softly to point another way, and gives that way in the world. Kept in its own body's model space: a body that turns takes them along. </summary>
    private static Vector3 TurnFingers(ActRun act, PoseEditor editor, Vector3 wanted, float dt)
    {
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

    /// <summary> How thick a foot is taken to be for a hand that holds it, as the radius of what the fingers go round, in metres on a body of usual size. </summary>
    private const float FootRound = 0.032f;

    /// <summary> The line a holding hand's fingers go round at a place, in the world: a limb's own, or the trunk's, bottom to top, for a waist or a hip. </summary>
    private static Vector3 TrunkOrLimb(SpotState spot)
    {
        if (spot.LineWorld != Vector3.Zero)
            return spot.LineWorld;

        return spot.Setup.Template is PartTemplates.Waist or PartTemplates.Hips ? Vector3.Transform(Vector3.UnitY, spot.FrameRot) : Vector3.Zero;
    }
}
