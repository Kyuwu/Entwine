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

    /// <summary> The measured outer skin in use (see <see cref="SkinProfile"/>), the one before it while a new one comes in, and how far the new one has come, 0 to 1. </summary>
    public SkinProfile? Profile, ProfileWas;
    public float ProfileMix = 1f, ProfileMixVelocity;

    /// <summary>
    /// This frame, in the owner's model space: where the table's top is, without what giving or a larger bone moved the
    /// place by; and how far the skin there has moved by those, as far as the bone carries it in full.
    /// </summary>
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

                // A new outer skin (other clothes) comes in over the one before, so a hand on it never jumps; the first one
                // comes in as the measure does.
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

    // ---- the measured outer skin ----

    /// <summary>
    /// Hands and arms go by the outer skin a measure found round a chest (see <see cref="SkinProfile"/>): a hand on it
    /// rests on it, fingers lie on it, an arm goes round it. Off only in the checks and the bench, for comparison: hands
    /// and arms then go as on a chest with no measured outer skin.
    /// </summary>
    internal bool KeepToOuterSkin = true;

    /// <summary> How far beside its top a place's outer skin is gone by, in metres at the body's usual size: from the first to the second it fades out. </summary>
    private const float OuterFrom = 0.09f, OuterTo = 0.115f;

    /// <summary> How far a hand is lifted onto the outer skin at the most, in metres at the body's usual size; and how many times more the skin is looked at beside where it rose to (see RaiseOntoSkin). </summary>
    private const float OuterMost = 0.03f;
    private const int RaisePasses = 2;

    /// <summary> How far behind a place's top its outer skin still counts, past how far the place stands out of the body, in metres. </summary>
    private const float OuterBehind = 0.01f;

    /// <summary>
    /// Works out, for every chest place with a measured outer skin, where that skin is this frame: its top in the owner's
    /// model space without what giving moved the place by, how giving moved the skin its bone carries, and how much it
    /// counts. Once a frame, after the places were last read.
    /// </summary>
    private void ReadProfiles(List<Member> members)
    {
        foreach (var member in members)
        {
            var editor = member.Ready ? member.Editor : null;
            foreach (var spot in member.Spots)
            {
                spot.ProfileShare = 0f;
                if (!KeepToOuterSkin || editor == null || !spot.Found || spot.Profile is not { } profile || !spot.Facts.OnChest || !(spot.Dome > 0f))
                    continue;

                // What giving wrote on the place's own bone this frame, which moved the place along with it.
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

                // Where the bone was before giving moved it: what it turned about.
                var origin = editor.ToModel(spot.WorldPos) - spot.Setup.Offset - off;
                var pivot = origin;
                var leaned = Quaternion.Identity;
                if (editor.Find(spot.Setup.Bone) is { Valid: true } bone && editor.TryGet(bone, out var at))
                {
                    pivot = at.Pos - off;

                    // The body turned from how its animation has it, as the bone the place's bone hangs on shows (leaning over
                    // for a hand, a hug): its skin turned with it, about the place's bone, though the place's way out did not.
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

                // A chest made larger by its bone's scale: its skin goes out from that bone as far as the bone carries it.
                // The place went out by that at its top (see OnMeasuredSkin); the table's top is where it was without.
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

    /// <summary>
    /// How the bone a bone hangs on is turned from where the animation has it this frame, in model space: the body leaned
    /// over or into a hug. None where nothing turned it.
    /// </summary>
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

    /// <summary> A place's outer skin as seen from a body's model space (that of the body whose hand or arm it is), or of the newest or the one before. False where it has none this frame. </summary>
    internal static bool ViewOf(SpotState spot, PoseEditor from, out SkinView view, bool before = false)
    {
        view = default;
        var profile = before ? spot.ProfileWas : spot.Profile;
        if (!(spot.ProfileShare > 0f) || profile == null || spot.Owner.Editor is not { } theirs)
            return false;

        // The table's ways in its owner's model space, turned as far as the body turned this frame (see ReadProfiles).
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

        // Giving in the table's own frame, which turns only as the body did: its ways are the body's.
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

    /// <summary>
    /// The large breasts an arm keeps out of this frame (see <see cref="ArmRoom"/>): its own body's measured chests, and
    /// those of the body it touches; <paramref name="touched"/> is the place the hand is on. None while this is switched off.
    /// </summary>
    private ArmRoom RoomFor(HandState hand, Member? other, SpotState? touched)
    {
        var room = default(ArmRoom);
        if (!KeepToOuterSkin || hand.Owner.Editor is not { } editor)
            return room;

        void Take(Member body)
        {
            foreach (var spot in body.Spots)
            {
                // From the first bit it counts: how deep an arm is in it goes by that.
                if (spot.ProfileShare > 0f && ViewOf(spot, editor, out var view))
                    room.Add(view, ReferenceEquals(spot, touched));
            }
        }

        Take(hand.Owner);
        var own = other == null || ReferenceEquals(other, hand.Owner);
        if (!own)
            Take(other!);
        if (room.Count == 0)
            return room;

        var perModel = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        (room.Upper, room.ForearmFrom, room.ForearmTo) = (0.29f * hand.PalmLength * perModel, 0.24f * hand.PalmLength * perModel, 0.16f * hand.PalmLength * perModel);
        room.Own = own;
        return room;
    }

    /// <summary> A place's outer skin as seen from somewhere, with the skin round a point there (in that space) worked out for this frame: made once, and again only for a point further off. </summary>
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

    /// <summary>
    /// A point on a body's skin (in the world), with the way the skin faces there, lifted out onto the outer skin of any
    /// of the body's chest places it lies under: never further in, at most <see cref="OuterMost"/>, and never on the
    /// underside of a place, which faces away from it. Returns the point as it was where nothing lifts it.
    /// </summary>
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

        // On a slope the point goes sideways as it goes out, to where the skin is higher or lower than under where it was:
        // looked at again from there, so it ends on the skin rather than above it or in it; never further in than it was.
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

    /// <summary>
    /// How far a point (model space) has to go out along a way that faces <paramref name="facing"/> of the place's way out to
    /// be on its outer skin, in model lengths, as far as the skin counts there; and which way that skin faces. With
    /// <paramref name="signed"/>, below zero for a point above the skin, and not a number where the skin is not known.
    /// </summary>
    private static float Lift(SpotState spot, PoseEditor editor, Vector3 model, float facing, bool before, out Vector3 slope, bool signed = false)
    {
        slope = Vector3.Zero;
        if (!ViewOf(spot, editor, out var view, before))
            return signed ? float.NaN : 0f;

        // Height straight out, not along the skin's way out: that is how far the point is from the skin's height there.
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

        // Where the outer skin was measured, it is wherever that or the ball is further out; the other breast's too. A new
        // one (other clothes) comes in over the one before as the place's measure does, so palm and fingers never jump.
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

    /// <summary> How much further than usual a thumb may open to lie on a chest's measured outer skin rather than in it, in degrees: a thumb at rest points into the palm's way. </summary>
    private const float SkinThumbOpen = 45f;

    /// <summary> How much further than usual a finger's base joint may bend back on a chest's measured outer skin, in degrees, as fingers pressed on something round do. </summary>
    private const float SkinFingerOpen = 25f;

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
                SolveGrip(hand, editor, palm, fingers, GripOf(act.Spot, act.Point, act.Normal, editor), wanted, thumbOpen: SkinThumbOpen * Math.Clamp(act.Spot.ProfileShare, 0f, 1f),
                    fingerOpen: SkinFingerOpen * Math.Clamp(act.Spot.ProfileShare, 0f, 1f), hints: act.Spot.ProfileShare > 0f && act.WrapSet ? act.Wrap : default);
            // Round a shaft, or on a measured outer skin, a finger that would be in it is out of it at once: only closing is eased.
            var follow = !act.WrapSet ? 1f : dt > 0f ? 1f - MathF.Exp(-dt / GripSettle) : 0f;
            var shaft = act.Spot.IsShaft || act.Spot.ProfileShare > 0f;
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
        bool? straightTips = null, float fingerOpen = 0f)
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
                hints.Length >= HandGrip.Slots ? hints.Slice(finger * HandGrip.Joints, joints) : default, along, thumbReach, fingerOpen);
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
