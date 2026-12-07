using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What a hand does to a place on another body, of its player's own doing. The numbers go over the wire: never change them. </summary>
internal enum ActKind
{
    /// <summary>
    /// A pet: the palm settles on the skin, strokes back and forth a few times and lifts off. With a single stroke
    /// asked for (<see cref="ActAsk.Strokes"/>) it is a short pat. Called a tap since it was one.
    /// </summary>
    Tap = 0,

    /// <summary>
    /// What plugins before slapping was taken out sent for a slap. Nothing sends it any more; one that comes in from
    /// such a plugin is played as a pet. Kept so the numbers stay as they were.
    /// </summary>
    Slap = 1,

    /// <summary>
    /// The hand on the skin for as long as it is asked for: it takes hold where it was put, and goes on over the body
    /// to wherever it is asked to be next, for as far as the body's owner allows, taking the skin along a little.
    /// </summary>
    Hold = 2,
}

/// <summary> What the engine makes of an act asked for: a hold stays a hold, anything else is a pet. </summary>
internal static class ActKinds
{
    public static ActKind Played(ActKind kind) => kind == ActKind.Hold ? ActKind.Hold : ActKind.Tap;
}

/// <summary>
/// What a hand is asked to do, by the user's mouse or by what a pair's plugin sent. Whoever hosts the engine sets
/// it on the hand; the engine decides whether it may be, and does it. A pet is taken once and gone; a hold
/// stays for as long as it is asked for, and whoever asks keeps saying so, and may say another place of the same
/// body and another distance from its middle as the hand moves on.
/// </summary>
internal sealed class ActAsk
{
    /// <summary> Tells one ask from the next on the same hand. </summary>
    public int Serial;
    public ActKind Kind;

    /// <summary> Whose body, and the place on it. </summary>
    public Member Target = null!;
    public SpotState Spot = null!;

    /// <summary>
    /// Where on the place, in metres along the skin from its middle: see <see cref="LinkEngine.SkinFrame"/>. Past the
    /// place's own area the way bends over with the skin toward a neighbouring place the hand may be on as well
    /// (<see cref="SkinMap"/>); the body's owner allowing it or not, it never leaves what they allow.
    /// </summary>
    public Vector2 On;

    /// <summary> How firm, 0 to 1. A pet is never firmer than <see cref="LinkEngine.PetMost"/>. </summary>
    public float Strength;

    /// <summary> For a pet: which way it strokes along the skin; zero for the way that part of the body is stroked by itself. </summary>
    public Vector2 Way;

    /// <summary> For a pet: how many times the palm goes across, there and back counting as two. 1 is a short pat; 0 is as many as a pet usually has. </summary>
    public int Strokes;

    /// <summary> How far a hold pulls the skin, in metres, in the target's own directions (its left, up and front). </summary>
    public Vector3 Pull;

    /// <summary> How long ago whoever asks last said so, in seconds. The engine counts it up; saying so again sets it back. </summary>
    public float Quiet;
}

/// <summary> Where an act is on its way. </summary>
internal enum ActPhase
{
    /// <summary> A pet: out to just above the skin where its first stroke begins. </summary>
    Out,

    /// <summary> A pet: down onto the skin, softly. </summary>
    Down,

    /// <summary> A pet's palm going back and forth on the skin. </summary>
    Stroke,

    /// <summary> A pet lifting off the skin. </summary>
    Lift,

    /// <summary> Holding. </summary>
    Held,

    /// <summary> Back to where the animation has the hand. </summary>
    Return,
}

/// <summary> An act a hand is in the middle of. The engine's own; nothing outside it changes one. </summary>
internal sealed partial class ActRun
{
    public int Serial;
    public ActKind Kind;
    public Member Target = null!;
    public SpotState Spot = null!;
    public Vector2 On, Way;
    public float Strength;
    public Vector3 Pull;

    /// <summary> For a pet: how many times the palm goes across in all, how long once across takes, and how far to either side of where it was asked for. </summary>
    public int Strokes;
    public float StrokeFor, StrokeReach;

    /// <summary> Which way a pet strokes along the skin, once that is settled; and whether it is. </summary>
    public Vector2 Line;
    public bool LineSet;

    /// <summary> Where on the place the hand came off the skin: where its last stroke ended. </summary>
    public Vector2 EndOn;

    /// <summary>
    /// For a hold: where the hand is on the skin just now and how fast it moves, in the other body's model space, with
    /// the way the skin faces there. It follows where it is asked to be softly, so a hand moved over a body glides.
    /// </summary>
    public Vector3 SkinModel, SkinVelocity, SkinOut;
    public bool SkinSet;

    /// <summary> How far the fingers are closed just now, 0 to 1, and how fast that changes. </summary>
    public float Curl, CurlVelocity;

    /// <summary>
    /// For a hold: how far each joint of the holding hand is closed onto what is under it (<see cref="HandGrip.Wrap"/>), in
    /// radians, eased from frame to frame; whether that was worked out yet; and which way round a limb the fingers go.
    /// </summary>
    public readonly float[] Wrap = new float[HandGrip.Slots];
    public bool WrapSet;
    public int WrapSide;

    /// <summary> For a hold: the way the fingers point along the skin just now, in the hand's own body's model space, turned softly as the hand goes from one part of a body to another. Zero until settled. </summary>
    public Vector3 WrapWay;

    public ActPhase Phase;

    /// <summary> How long it has been in this phase, in seconds. </summary>
    public float Time;

    /// <summary> How long going out takes, worked out once from how far that is; 0 until then. </summary>
    public float OutTime;

    /// <summary>
    /// Where the hand was shown as the act took it, in its own body's model space: the point, the palm and the
    /// fingers. The act goes on from there, so the hand never jumps as it is taken from what had it.
    /// </summary>
    public Vector3 FromModel, FromPalm, FromFingers;

    /// <summary> How much of that still counts: 1 as the act begins, 0 once the hand is where the act has it. </summary>
    public float FromShare = 1f;

    /// <summary> Where the act last had the hand, in its own body's model space, with palm and fingers: where it comes back from. </summary>
    public Vector3 GoalModel, GoalPalm, GoalFingers;

    /// <summary>
    /// The hand's turn against its forearm as the act took it, where something had turned it (a hold, a hug), and whether
    /// so; otherwise the animation's own counts. The wrist goes over from there (see LinkEngine.SkinLie).
    /// </summary>
    public Quaternion FromJoint = Quaternion.Identity;
    public bool FromJointSet;

    /// <summary> The hand's turn against its forearm as the act last had it: what it keeps on its way back, fading to the animation's. </summary>
    public Quaternion EndJoint = Quaternion.Identity;
    public bool EndJointSet;
    public float EndForearm;

    /// <summary> The place as it was last seen, in the world: for while its owner is not drawn for a moment. </summary>
    public Vector3 Point, Normal;

    /// <summary> The furthest point from the hand's own shoulder the act takes the hand to, in the world: what its body leans over for, so it does not sway with every stroke. </summary>
    public Vector3 Furthest;

    /// <summary> How long the place has been out of the arm's reach without a break, in seconds. </summary>
    public float OutFor;

    /// <summary> The palm has got to the skin. </summary>
    public bool Landed;

    /// <summary> Why it is ending, in words for the log; null while it goes on. </summary>
    public string? Why;
}

/// <summary> What landed this frame, for a mark on screen and for whoever tells the pairs. </summary>
internal readonly record struct ActLanded(Member Actor, Member Target, SpotState Spot, ActKind Kind, float Strength, Vector3 World);

/// <summary>
/// One bone that gives under a hand: pressed in and swinging back after a pat, pulled along by a hold. Three springs,
/// for where the bone is, how it is turned and how big it is, each going back to nothing by itself.
/// </summary>
internal sealed class GiveState
{
    public readonly string Bone;
    public readonly SoftPart Part;

    /// <summary> How fast this bone swings, in turns a second: the part's own pace, or slower toward the tip of a chain. </summary>
    public readonly float Hertz;

    /// <summary> Moved by this much, in model units, and turned by this much (an axis as long as the angle in radians), both in model space. </summary>
    public Vector3 Off, OffVelocity, Turn, TurnVelocity;

    /// <summary> Grown by this share: 0.1 is a tenth bigger, below zero is squeezed. </summary>
    public float Bulge, BulgeVelocity;

    /// <summary> Where a hold wants the three, and the step it last said so. Without a word they go back to nothing. </summary>
    public Vector3 OffTarget, TurnTarget;
    public float BulgeTarget;
    public long HeldStep = -10;

    public GiveState(string bone, SoftPart part, float hertz)
    {
        Bone = bone;
        Part = part;
        Hertz = hertz;
    }

    public bool AtRest => Off.LengthSquared() < 1e-9f && OffVelocity.LengthSquared() < 1e-7f && Turn.LengthSquared() < 1e-8f && TurnVelocity.LengthSquared() < 1e-6f
                          && MathF.Abs(Bulge) < 1e-4f && MathF.Abs(BulgeVelocity) < 1e-3f;
}

/// <summary>
/// How one soft part of a body gives. Lengths in metres on a body of usual size, angles in degrees; "at a full impact"
/// is the most an impact of full strength moves it at the height of its swing (<see cref="LinkEngine.Impact"/>). A pat
/// lands at a quarter of that at the most.
/// </summary>
internal sealed class SoftPart
{
    /// <summary> The bones to try, the first one the body has being the one; <c>{s}</c> stands for the side, l or r. For a chain: all of them, base first. </summary>
    public string[] Bones { get; init; } = [];

    /// <summary> Every bone bends, each a little, the tip trailing: a tail. </summary>
    public bool Chain { get; init; }

    public float Hertz { get; init; } = 2.5f;
    public float Damping { get; init; } = 0.25f;

    /// <summary> The furthest a hold pulls it, and the furthest it turns. </summary>
    public float MostOffset { get; init; }
    public float MostTurn { get; init; }

    /// <summary> At a full impact: how far it is pushed, how far it turns, and how much it is dented in. </summary>
    public float ImpactOffset { get; init; }
    public float ImpactTurn { get; init; }
    public float ImpactDent { get; init; }

    /// <summary> How much a hold squeezes it. </summary>
    public float Squeeze { get; init; }

    /// <summary> How far a pull has to go to turn it by a radian, in metres: about the part's own size. </summary>
    public float Lever { get; init; } = 0.1f;
}

/// <summary> Which bones give at which ready-made place, and which bigger part of the body takes the knock. </summary>
internal static class SoftParts
{
    private static readonly SoftPart Chest = new()
    {
        Bones = ["j_mune_{s}"], Hertz = 2.0f, Damping = 0.22f, MostOffset = 0.05f, MostTurn = 22f,
        ImpactOffset = 0.042f, ImpactTurn = 15f, ImpactDent = 0.10f, Squeeze = 0.05f, Lever = 0.08f,
    };

    private static readonly SoftPart Butt = new()
    {
        Bones = ["iv_shiri_{s}", "ya_shiri_phys_{s}"], Hertz = 2.4f, Damping = 0.24f, MostOffset = 0.05f, MostTurn = 12f,
        ImpactOffset = 0.05f, ImpactTurn = 12f, ImpactDent = 0.12f, Squeeze = 0.05f, Lever = 0.1f,
    };

    private static readonly SoftPart Thigh = new()
    {
        Bones = ["iv_daitai_phys_{s}", "ya_daitai_phys_{s}"], Hertz = 3.5f, Damping = 0.28f, MostOffset = 0.012f, MostTurn = 8f,
        ImpactOffset = 0.014f, ImpactTurn = 8f, ImpactDent = 0.07f, Squeeze = 0.02f, Lever = 0.1f,
    };

    private static readonly SoftPart Belly = new()
    {
        Bones = ["iv_fukubu_phys", "ya_fukubu_phys"], Hertz = 2.6f, Damping = 0.3f, MostOffset = 0.012f, MostTurn = 5f,
        ImpactOffset = 0.014f, ImpactTurn = 5f, ImpactDent = 0.055f, Squeeze = 0.02f, Lever = 0.1f,
    };

    // A cheek is pinched and poked, not made bigger: bones of the face do not take kindly to that.
    private static readonly SoftPart Cheek = new()
    {
        Bones = ["j_f_hoho_{s}"], Hertz = 4f, Damping = 0.45f, MostOffset = 0.012f, MostTurn = 0f,
        ImpactOffset = 0.01f, Lever = 0.05f,
    };

    private static readonly SoftPart Ear = new()
    {
        Bones = ["j_mimi_{s}"], Hertz = 3f, Damping = 0.35f, MostOffset = 0f, MostTurn = 35f, ImpactTurn = 26f, Lever = 0.05f,
    };

    private static readonly SoftPart Shoulder = new()
    {
        Bones = ["j_sako_{s}"], Hertz = 3.5f, Damping = 0.5f, MostOffset = 0f, MostTurn = 5f, ImpactTurn = 7f, Lever = 0.15f,
    };

    private static readonly SoftPart TailChain = new()
    {
        Bones = ["n_sippo_a", "n_sippo_b", "n_sippo_c", "n_sippo_d", "n_sippo_e"], Chain = true, Hertz = 1.8f, Damping = 0.45f,
        MostOffset = 0f, MostTurn = 50f, ImpactTurn = 34f, Lever = 0.25f,
    };

    /// <summary> The head, for a knock to the face or a pat: it turns a little and comes back. </summary>
    public static readonly SoftPart Head = new()
    {
        Bones = ["j_kao"], Hertz = 3f, Damping = 0.5f, MostTurn = 12f, ImpactTurn = 22f, Lever = 0.2f,
    };

    /// <summary> The upper body, for a knock anywhere on the trunk or the legs: it leans a little and comes back. Never the hips: the feet stay where they are. </summary>
    public static readonly SoftPart Trunk = new()
    {
        Bones = ["j_sebo_a"], Hertz = 2.5f, Damping = 0.55f, MostTurn = 5f, ImpactTurn = 7.5f, Lever = 0.5f,
    };

    /// <summary> What gives at a ready-made place, or null for a place where nothing does: the hand still lands there. </summary>
    public static SoftPart? For(string template) => template switch
    {
        PartTemplates.Chest => Chest,
        PartTemplates.Butt => Butt,
        PartTemplates.Thighs or PartTemplates.InnerThighs => Thigh,
        PartTemplates.Belly => Belly,
        PartTemplates.Cheeks => Cheek,
        PartTemplates.Ears => Ear,
        PartTemplates.Shoulders => Shoulder,
        PartTemplates.Tail => TailChain,
        _ => null,
    };

    /// <summary> The bigger part that takes the rest of an impact at a ready-made place: the head for places on it, the upper body for the rest. </summary>
    public static SoftPart Carrier(string template) => template switch
    {
        PartTemplates.Head or PartTemplates.Cheeks or PartTemplates.Nose or PartTemplates.Ears => Head,
        _ => Trunk,
    };

    /// <summary> A bone name with its side filled in. </summary>
    public static string Sided(string pattern, string side) => pattern.Replace("{s}", side, StringComparison.Ordinal);

    /// <summary> The side a spot is on, from its bone's name: l, r, or empty for one in the middle. </summary>
    public static string SideOf(SpotSetup spot)
    {
        var bone = spot.Bone ?? string.Empty;
        if (bone.EndsWith("_l", StringComparison.Ordinal))
            return "l";
        if (bone.EndsWith("_r", StringComparison.Ordinal))
            return "r";

        // A place by a bone in the middle, such as a buttock by the hips, is told by which way it lies and faces.
        var across = spot.Shift.X + spot.Out.X * 0.5f;
        return across > 0.01f ? "l" : across < -0.01f ? "r" : string.Empty;
    }

    /// <summary> A pull or a turn that grows more and more slowly toward <paramref name="most"/>, and never past it. </summary>
    public static Vector3 SoftLimit(Vector3 value, float most)
    {
        var length = value.Length();
        if (!(most > 1e-6f) || length < 1e-7f || !float.IsFinite(length))
            return Vector3.Zero;

        return value * (most * MathF.Tanh(length / most) / length);
    }
}
