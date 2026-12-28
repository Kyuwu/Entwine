using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What a hand does to a place on another body, of its player's own doing. </summary>
internal enum ActKind
{
    /// <summary> A pet: the palm settles on the skin, strokes back and forth a few times and lifts off. </summary>
    Tap = 0,

    /// <summary> A slap: the palm winds up off the skin, swings down onto it and comes off again. Only between adults (<see cref="LinkEngine.MaySlap"/>), a pet anywhere else.
    /// Plugins from 0.16 up to this play one as a short pat. </summary>
    Slap = 1,

    /// <summary> The hand on the skin for as long as it is asked for: it takes hold where it was put. </summary>
    Hold = 2,
}

/// <summary> What an act asked for is: a hold or a slap as it says, anything else a pet. </summary>
internal static class ActKinds
{
    public static ActKind Played(ActKind kind) => kind is ActKind.Hold or ActKind.Slap ? kind : ActKind.Tap;
}

/// <summary> What a quick click with a hand does. The settings keep the numbers. </summary>
public enum ClickDoes
{
    /// <summary> By the place: a slap where there is something to slap, a pet everywhere else. </summary>
    Auto = 0,
    Pet = 1,
    Slap = 2,
}

/// <summary> Where a click slaps and where it pets. Whether two may slap at all is for <see cref="LinkEngine.MaySlap"/>. </summary>
internal static class Clicks
{
    /// <summary> True for a place, by its ready-made one, where a click slaps: butt, hips, chest and thighs by themselves, not between the legs; never a penis. </summary>
    public static bool Slaps(ClickDoes does, string? template) => does switch
    {
        ClickDoes.Pet => false,
        ClickDoes.Slap => template != PartTemplates.Shaft,
        _ => template is PartTemplates.Butt or PartTemplates.Hips or PartTemplates.Chest or PartTemplates.Thighs,
    };
}

/// <summary> What a hand is asked to do, by the user's mouse or by what a pair's plugin sent. </summary>
internal sealed class ActAsk
{
    /// <summary> Tells one ask from the next on the same hand. </summary>
    public int Serial;
    public ActKind Kind;

    /// <summary> Whose body, and the place on it. </summary>
    public Member Target = null!;
    public SpotState Spot = null!;

    /// <summary> Where on the place, in metres along the skin from its middle: see <see cref="LinkEngine.SkinFrame"/>. </summary>
    public Vector2 On;

    /// <summary> How firm, 0 to 1. </summary>
    public float Strength;

    /// <summary> For a pet: which way it strokes along the skin; zero for the way that part of the body is stroked by itself. </summary>
    public Vector2 Way;

    /// <summary> For a pet: how many times the palm goes across, there and back counting as two. 1 is a short pat; 0 is as many as a pet usually has. </summary>
    public int Strokes;

    /// <summary> A hold: how far it pulls the skin, in metres, in the target's own directions. A pet tells its rhythm and feel here instead
    /// (<see cref="LinkEngine.RhythmSaid"/>), a hold on a penis how it goes on by itself (<see cref="HoldRhythm.Said"/>). </summary>
    public Vector3 Pull;

    /// <summary> How long ago whoever asks last said so, in seconds. </summary>
    public float Quiet;

    /// <summary> For a hold on a thing in the world rather than on a body: where on it. Then Target and Spot are only stand-ins (see LinkEngine.Things). </summary>
    public WorldPlace? World;

    /// <summary> For a pair's limb on a thing: the place as their plugin told it, in their body's own terms; put in the world anew each step, from where
    /// their body stands as this screen draws it (see <see cref="World"/>). </summary>
    public (Vector3 Point, Vector3 Normal, Vector3 Along)? Told;

    /// <summary> The word last put in the world, and where that put it: kept until the next word, so their body turning here before it does not carry the limb off. </summary>
    public (Vector3 Point, Vector3 Normal, Vector3 Along)? ToldHeard;
    public WorldPlace? ToldTarget;

    /// <summary> Where their body stood here last step, how long it has stood still and how long ago their word came, in seconds; and that their body stood once since, so the word stays put. </summary>
    public (Vector3 Root, Quaternion Turn) ToldLast;
    public float ToldStood, ToldFor;
    public bool ToldSettled;

    /// <summary> Goes on from an ask with the very same word: that counts from where it was heard. From where their body is now, as they walk off, it would put the limb on nothing. </summary>
    public void HeardAs(ActAsk before)
        => (World, ToldTarget, ToldHeard, ToldLast, ToldStood, ToldFor, ToldSettled) = (before.World, before.ToldTarget, before.ToldHeard, before.ToldLast, before.ToldStood, before.ToldFor, before.ToldSettled);
}

/// <summary> Where an act is on its way. </summary>
internal enum ActPhase
{
    /// <summary> A pet: out to just above the skin where its first stroke begins. A slap: out to where it winds up. </summary>
    Out,

    /// <summary> A pet: down onto the skin, softly. A slap: the swing, faster and faster. </summary>
    Down,

    /// <summary> A pet's palm going back and forth on the skin. </summary>
    Stroke,

    /// <summary> A pet lifting off the skin; a slap going on along it a little and coming off. </summary>
    Lift,

    /// <summary> Holding. </summary>
    Held,

    /// <summary> Back to where the animation has the hand. </summary>
    Return,
}

/// <summary> An act a hand is in the middle of. </summary>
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

    /// <summary> A slap right after another of the same hand: it winds up again from the skin, with its body already leaning for it. </summary>
    public bool Again;

    /// <summary> Which way a pet strokes along the skin, or a slap swings, once that is settled; and whether it is. </summary>
    public Vector2 Line;
    public bool LineSet;

    /// <summary> Where on the place the hand came off the skin: where its last stroke ended. </summary>
    public Vector2 EndOn;

    /// <summary> For a hold: where the hand is on the skin just now and how fast it moves, in the other body's model space, with the way the skin faces there. </summary>
    public Vector3 SkinModel, SkinVelocity, SkinOut;
    public bool SkinSet;

    /// <summary> For a hold: how long it has been asked to be at the same place, in seconds. </summary>
    public float StillFor;

    /// <summary> How far the fingers are closed just now, 0 to 1, and how fast that changes. </summary>
    public float Curl, CurlVelocity;

    /// <summary> For a hold: which way round a limb the fingers go. </summary>
    public int WrapSide;

    /// <summary> For a hold: the way the fingers point along the skin just now, in the hand's own body's model space, turned softly as the hand goes from one part of a body to another. </summary>
    public Vector3 WrapWay;

    public ActPhase Phase;

    /// <summary> How long it has been in this phase, in seconds. </summary>
    public float Time;

    /// <summary> How long going out takes, worked out once from how far that is; 0 until then. </summary>
    public float OutTime;

    /// <summary> Where the hand was shown as the act took it, in its own body's model space: the point, the palm and the fingers. </summary>
    public Vector3 FromModel, FromPalm, FromFingers;

    /// <summary> How much of that still counts: 1 as the act begins, 0 once the hand is where the act has it. </summary>
    public float FromShare = 1f;

    /// <summary> Where the act last had the hand, in its own body's model space, with palm and fingers: where it comes back from. </summary>
    public Vector3 GoalModel, GoalPalm, GoalFingers;

    /// <summary> Something (a hold, a hug) had turned the hand against its forearm as the act took it; otherwise the animation's own turn counts. </summary>
    public bool FromJointSet;

    /// <summary> The hand's turn against its forearm as the act last had it: what it keeps on its way back, fading to the animation's. </summary>
    public Quaternion EndJoint = Quaternion.Identity;
    public bool EndJointSet;
    public float EndForearm;

    /// <summary> How far its upper arm was turned about itself for the elbow then, in radians: the way back takes longer for it. </summary>
    public float EndHinge;

    /// <summary> The place as it was last seen, in the world: for while its owner is not drawn for a moment. </summary>
    public Vector3 Point, Normal;

    /// <summary> The furthest point from the hand's own shoulder the act takes the hand to, in the world: what its body leans over for, so it does not sway with every stroke. </summary>
    public Vector3 Furthest;

    /// <summary> How far the palm is slid along the skin, in the place's own directions, to keep off skin standing up beside it (see LinkEngine.RoomOnRealSkin), eased. </summary>
    public Vector2 Room;

    /// <summary> How far a held limb is slid along what it is on while its place is out of its reach, eased: in the place's own directions, and in the world on a thing (see LinkEngine.YieldOnSkin). </summary>
    public Vector2 Yield;
    public Vector3 YieldWorld;

    /// <summary> The point of the act nearest the hand's own shoulder: for a pet, the nearer end of its strokes. </summary>
    public Vector3 Nearest;

    /// <summary> The middle of the act: for a pet, the middle of its strokes, which does not change from stroke to stroke. What a body leans away from where an arm would fold too far. </summary>
    public Vector3 Middle;

    /// <summary> How long the place has been out of the arm's reach without a break, in seconds. </summary>
    public float OutFor;

    /// <summary> The palm has got to the skin. </summary>
    public bool Landed;

    /// <summary> A pet's palm came down short of the skin: nothing was felt. </summary>
    public bool Missed;

    /// <summary> For a hold: how fast the hand goes over the skin just now, in metres a second. </summary>
    public float SkinSpeed;

    /// <summary> For a hold on a thing in the world: where on it, with where its body stood when it took it; null on a body. </summary>
    public WorldPlace? World;

    /// <summary> And where on it the limb is shown just now, which way that faces and how fast it goes there, in the world: a little behind the mouse, so a drag over an edge slides. </summary>
    public Vector3 ShownAt, ShownOut, ShownVelocity;
    public bool ShownSet;

    /// <summary> For a foot put from one place on a thing to another: what it had the hips do before. </summary>
    public ThingFoot ThingWas;
}

/// <summary> What landed this frame, for a mark on screen and for whoever tells the pairs. </summary>
internal readonly record struct ActLanded(Member Actor, Member Target, SpotState Spot, ActKind Kind, float Strength, Vector3 World, Vector3 Normal);

/// <summary> One bone that gives under a hand: pressed in and swinging back after a pat, pulled along by a hold. </summary>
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

    /// <summary> How much of a slap it still wobbles from, 0 to 1: while it does it swings on for longer and may go further than by a pet or a stroke. </summary>
    public float Wobble;

    /// <summary> Where a hold wants the three, and the step it last said so. </summary>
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

/// <summary> How one soft part of a body gives. </summary>
internal sealed class SoftPart
{
    /// <summary> The bones to try, the first one the body has being the one; <c>{s}</c> stands for the side, l or r. </summary>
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

    private static readonly SoftPart Balls = new()
    {
        Bones = ["iv_kougan_l", "iv_kougan_r"], Chain = true, Hertz = 2.6f, Damping = 0.3f, MostOffset = 0.03f, MostTurn = 0f,
        ImpactOffset = 0.03f, ImpactDent = 0.08f, Squeeze = 0.05f, Lever = 0.05f,
    };

    /// <summary> The head, for a knock to the face or a pat: it turns a little and comes back. </summary>
    public static readonly SoftPart Head = new()
    {
        Bones = ["j_kao"], Hertz = 3f, Damping = 0.5f, MostTurn = 12f, ImpactTurn = 22f, Lever = 0.2f,
    };

    /// <summary> The upper body, for a knock anywhere on the trunk or the legs: it leans a little and comes back. </summary>
    public static readonly SoftPart Trunk = new()
    {
        Bones = ["j_sebo_a"], Hertz = 2.5f, Damping = 0.55f, MostTurn = 5f, ImpactTurn = 7.5f, Lever = 0.5f,
    };

    /// <summary> The middle of the back, for a hit that came up through the trunk along the spine: it is shoved along a little, with all that is on it, and comes back. </summary>
    public static readonly SoftPart MidBack = new()
    {
        Bones = ["j_sebo_b"], Hertz = 2.5f, Damping = 0.55f, MostOffset = 0.012f, Lever = 0.5f,
    };

    /// <summary> The upper back with the shoulders on it, for what is left of a hit that came up through the trunk: it nods a little, or is shoved along a little more, a moment after
    /// the trunk, and comes back. </summary>
    public static readonly SoftPart UpperBack = new()
    {
        Bones = ["j_sebo_c", "j_sebo_b"], Hertz = 3f, Damping = 0.55f, MostOffset = 0.008f, MostTurn = 3f, ImpactTurn = 4.5f, Lever = 0.4f,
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
        PartTemplates.Balls => Balls,
        _ => null,
    };

    /// <summary> The bigger part that takes the rest of an impact at a ready-made place: the head for places on it, the upper body for the rest. </summary>
    public static SoftPart Carrier(string template) => template switch
    {
        PartTemplates.Head or PartTemplates.Cheeks or PartTemplates.Nose or PartTemplates.Lips or PartTemplates.Ears => Head,
        _ => Trunk,
    };

    /// <summary> A bone name with its side filled in. </summary>
    public static string Sided(string pattern, string side) => Names.GetOrAdd((pattern, side), static key => key.Pattern.Replace("{s}", key.Side, StringComparison.Ordinal));

    /// <summary> The names made so far: a hand on a soft place asks for them every frame, and each asking made a new text. </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Pattern, string Side), string> Names = new();

    /// <summary> The side a spot is on, from its bone's name: l, r, or empty for one in the middle. </summary>
    public static string SideOf(SpotSetup spot)
    {
        if (spot.Template == PartTemplates.Balls)
            return string.Empty;

        var bone = spot.Bone ?? string.Empty;
        if (bone.EndsWith("_l", StringComparison.Ordinal))
            return "l";
        if (bone.EndsWith("_r", StringComparison.Ordinal))
            return "r";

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
