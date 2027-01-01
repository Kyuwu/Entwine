using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Entwine.Deform;

/// <summary> One plug on one character: what is set up, what was found this frame, and what it is doing. </summary>
internal sealed partial class PlugState
{
    public readonly Member Owner;
    public PlugSetup Setup;

    /// <summary> Its solve in the socket it is in (see <see cref="SwapSolver"/> for the one it glides out of). </summary>
    public PlugSolver Solver => solvers[solverIn];

    /// <summary> Whether the log was last told this plug's body shows no erect penis (LinkEngine.Undrawn). </summary>
    public bool UndrawnSaid;

    /// <summary> Those the log was told this plug takes no socket of because of "Who my hands and parts work with", by label: once each. </summary>
    public readonly HashSet<string> NotLinkedSaid = new(StringComparer.Ordinal);

    /// <summary> How long, in seconds, its body has been measured to show no erect penis while it was in a socket (see LinkEngine.HiddenGrace). </summary>
    public float HiddenFor;

    public readonly BoneRef[] Chain = new BoneRef[PlugSolver.MaxBones];
    public readonly Xform[] Rest = new Xform[PlugSolver.MaxBones];
    public int Count;
    public bool Found;
    public string Problem = string.Empty;

    /// <summary> The body does not have the chain's first bone: the plug is not on this body at all, which is no fault. </summary>
    public bool NotOnBody;

    /// <summary> Not found because none of it is there this frame: its body is not drawn, or its part of the body has no pose or no first bone just now (being made anew, say). </summary>
    public bool Missing;

    private string bonesText = "\0";
    public string[] Names = [];

    public SocketState? Target;

    /// <summary> Sockets that came into reach, each with how long it has been in reach so far and how long it has been out of reach since, in seconds. </summary>
    public readonly (SocketState Socket, float For, float Gap)[] Waits = new (SocketState, float, float)[4];
    public int WaitCount;
    public SocketState? Candidate;
    public float Weight, WeightVelocity;
    public Vector3 SpringPos, SpringVel;
    public bool SpringValid;
    public float InsideMemory;

    /// <summary> How long its socket has been out of reach on end while still there, in seconds: it lets go only after <see cref="LinkEngine.LeaveAfter"/>. </summary>
    public float AwayFor;

    /// <summary> This frame it is on its way out of its socket's body: no socket of that body is in reach any more past the moment it waits (LinkEngine.LeaveAfter), and it eases off before it lets go. </summary>
    public bool Leaving;

    /// <summary> This frame one of the two, it or its socket, is not drawn (its body is being made anew), and it keeps its socket meanwhile, as it was. </summary>
    public bool Unseen;
    public float UnseenFor;

    /// <summary> The socket it let go of last, and how long ago, in seconds: that one it takes again at once for a while (see <see cref="LinkEngine.RetakeWithin"/>). </summary>
    public SocketState? LastTarget;
    public float SinceLetGo = float.MaxValue;

    /// <summary> The way on inside its socket's body, in this plug's own character's space: filled anew for every solve. </summary>
    public readonly Vector3[] Channel = new Vector3[SocketState.MaxChannel];

    /// <summary> How far that body reaches from each of those points, in the same space. </summary>
    public readonly float[] ChannelWidth = new float[SocketState.MaxChannel];

    /// <summary> This frame its bones were written thinner across than its animation has them, inside a body too narrow for it; and how thick each was left against how thick it is. </summary>
    public bool ThinnedNow;

    /// <summary> How thin it was when the log last said so; 1: not said yet. </summary>
    public float ThinNoted = 1f;
    public readonly float[] Thinned = new float[PlugSolver.MaxBones];

    public bool Solved;
    public float Length, Distance, Depth, DepthFraction, Stretch;
    public bool BendLimited;

    /// <summary> In a body's tube: how much room it had past the entrance, in metres. </summary>
    public float Room, Short = 1f, Thin = 1f;

    /// <summary> The closest socket on another character, in reach or not, so the window can say why nothing happens. </summary>
    public SocketState? Nearest;
    public float NearestDistance, NearestAngle, ReachWorld;

    public readonly Vector3[] PathWorld = new Vector3[PlugSolver.PathPoints];
    public readonly Vector3[] ChainWorld = new Vector3[PlugSolver.MaxBones + 1];
    public Vector3 SocketWorld, InwardWorld;

    public PlugState(Member owner, PlugSetup setup)
    {
        Owner = owner;
        Setup = setup;
    }

    public void ParseNames()
    {
        var text = Setup.Bones ?? string.Empty;
        if (ReferenceEquals(text, bonesText) || text == bonesText)
            return;

        Names = text.Split([',', ';', ' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bonesText = text;
    }

    private string? problemBone, problemAbove, problemText;

    /// <summary> "Bone not found" for <paramref name="bone"/>, or with <paramref name="above"/> given, that it does not hang below that one. </summary>
    public string BoneProblem(string bone, string? above)
    {
        if (problemText == null || !ReferenceEquals(bone, problemBone) || !ReferenceEquals(above, problemAbove))
        {
            problemBone = bone;
            problemAbove = above;
            problemText = above == null ? $"bone {bone} not found" : $"{bone} does not hang below {above}; list the bones from base to tip";
        }

        return problemText;
    }
}

/// <summary> One place on one character's body that another character's hand may rest on. </summary>
internal sealed partial class SpotState
{
    private static int nextId;

    public readonly Member Owner;
    public SpotSetup Setup;
    public readonly int Id = System.Threading.Interlocked.Increment(ref nextId);

    public bool Found;
    public string Problem = string.Empty;

    /// <summary> The body does not have the spot's bones: the spot is not on this body at all, which is no fault. </summary>
    public bool NotOnBody;

    /// <summary> The point on the skin, and the way the skin faces there, in the world. </summary>
    public Vector3 WorldPos, WorldOut;

    /// <summary> Where the spot sits inside the body before it goes out to the skin, in the world. </summary>
    public Vector3 AnchorWorld;

    /// <summary> For a spot on a limb: the way the limb runs, in the world, as a unit. </summary>
    public Vector3 LineWorld;

    /// <summary> How big the body is drawn, 1 for the usual size: what a metre on a body of usual size is on this one. </summary>
    public float Scale = 1f;

    /// <summary> How the character is turned: its own left, up and front, which a spot's offset goes along. </summary>
    public Quaternion FrameRot = Quaternion.Identity;

    /// <summary> The spot's bone, or the one it lies toward, is one of the game's two upper arms or hangs below one: it moves with that arm. </summary>
    public bool OnArm;

    /// <summary> The hand that is to rest on it this frame, if any. </summary>
    public HandState? Wanted;

    /// <summary> A place for adults only, which takes part only while adult content is on. </summary>
    public bool Adult => Facts.Adult;

    public SpotState(Member owner, SpotSetup setup)
    {
        Owner = owner;
        Setup = setup;
    }
}

/// <summary> One socket on one character. </summary>
internal sealed partial class SocketState
{
    public readonly Member Owner;
    public SocketSetup Setup;

    public bool Found;
    public string Problem = string.Empty;

    /// <summary> The body does not have the socket's bone: the socket is not on this body at all, which is no fault. </summary>
    public bool NotOnBody;
    public BoneRef Bone;
    public Xform Rest;

    /// <summary> The spot plugs aim for: the opening where the skin has it, the middle of an open mouth, or else the bone; moved by the setup's offset. </summary>
    public Vector3 WorldPos;

    /// <summary> The bone itself: it lies deeper in the body than the opening. </summary>
    public Vector3 BoneWorld;
    public Vector3 WorldIntoBody;
    public bool HasIntoBody;
    public Quaternion WorldRot = Quaternion.Identity;

    /// <summary> The most points the way on inside has. </summary>
    public const int MaxChannel = 12;

    /// <summary> The way on inside the body from this socket, as points in the world. </summary>
    public readonly Vector3[] ChannelWorld = new Vector3[MaxChannel];
    public int ChannelCount;

    /// <summary> How far the body reaches from each of those points, in metres: with them the way on inside is a tube, from the opening (its first point) to where it ends (its last). </summary>
    public readonly float[] ChannelWidth = new float[MaxChannel];

    /// <summary> How tight a chain may turn inside this body near this socket, in metres: wide in the trunk, tighter in the head. 0 when the body has no middle line to tell by. </summary>
    public float ChannelRadius;

    /// <summary> 0 to 1: how far in the deepest plug is, already faded by that plug's strength. </summary>
    public float Amount;
    public float Girth = 1f;
    public PlugState? Occupant;

    /// <summary> For the guide lines: the edge of the opening as its skin is drawn this frame, a loop of points in the world (see <see cref="RimSkin"/>). </summary>
    public readonly Vector3[] RimWorld = new Vector3[RimSkin.Most];
    public int RimCount;

    /// <summary> For the log: which measure of the body the edge was last told for. </summary>
    public RimSkin? RimSaid;

    /// <summary> How far the edge of the opening is from its middle in this pose, before anything opens it, in the world (m): by its skin, or as a usual one. </summary>
    public float EdgeHalfWorld;

    /// <summary> Where the opening leads on inside, at the level of its edge, in the world: cum shows and leaves there. WorldPos where its skin does not tell. </summary>
    public Vector3 CanalWorld => WorldPos + CanalOff;
    public Vector3 CanalOff;

    public float Weight, WeightVelocity;

    /// <summary> Not found this frame, but found a moment ago (its body is being made anew, say). </summary>
    public bool Kept;
    public float UnseenFor;

    public SocketState(Member owner, SocketSetup setup)
    {
        Owner = owner;
        Setup = setup;
    }
}

/// <summary> What a hand can be taken for besides hanging where the animation has it. </summary>
internal enum HandUse
{
    /// <summary> Nothing has the hand: it hangs as the animation has it. </summary>
    None = 0,

    /// <summary> Holding or petting, because its player does so this moment. </summary>
    Act = 1,

    /// <summary> Put on a place by the user, by dragging it there. </summary>
    Placed = 2,

    /// <summary> Round somebody in a hug: the game's own two hands. </summary>
    Hug = 3,

    /// <summary> Holding another character's hand. </summary>
    Holding = 4,

    /// <summary> Resting on a place it reached out to on its own. </summary>
    Reach = 5,
}

/// <summary> What the real skin last said of a hand that lay so: where it lay, in the space of one of the skin's bones, what came of it, and how long ago. </summary>
internal struct SkinSaid
{
    public TouchSkin? Skin;
    public int Bone;
    public Vector3 At, Palm, Fingers;
    public float Half, Thick, Value, Age;
}

/// <summary> One arm on one character whose hand can hold another character's hand. </summary>
internal sealed partial class HandState
{
    public readonly Member Owner;
    public HandSetup Setup;

    public bool Found;
    public string Problem = string.Empty;

    /// <summary> The body does not have the upper arm bone: the hand is not on this body at all, which is no fault. </summary>
    public bool NotOnBody;
    public BoneRef Upper, Lower, End;
    public Xform RestUpper, RestLower, RestEnd;

    /// <summary> The point in the hand that meets the other hand, in the owner's model space and in the world. </summary>
    public Vector3 GripModel, GripWorld;

    /// <summary> Where that point is without the setup's offset, and how the hand bone is turned, both in the world. </summary>
    public Vector3 GripBaseWorld;
    public Quaternion WristWorldRot = Quaternion.Identity;

    /// <summary> How far the setup moved the point this frame, along the hand bone's own axes. </summary>
    public Vector3 GripOffset;

    /// <summary> Where that point sits in the hand, counted from the wrist along the hand bone's own axes. </summary>
    public Vector3 GripInHand;

    /// <summary> Last frame the elbow was turned round to keep the arm out of a breast; and while no side kept it out, how many frames it waits before it looks all round again. </summary>
    public bool ArmSteered;
    public int SteerWait;

    /// <summary> How far the elbow is steered round the other body's real skin just now, in radians round the shoulder-to-wrist line, eased (see SolveArm). </summary>
    public float SteerEased;

    /// <summary> Where the wrist was to go, from the shoulder, model space, when the steering round breasts last looked, and the step that was (see LinkEngine.SteerRound). </summary>
    public Vector3 SteerTarget;
    public long SteerTargetStep = -10;

    /// <summary> What it last found round real skin, in radians, how long ago, and the way to the wrist and the elbow's own side then: an arm that stays so need not look every frame. </summary>
    public float SteerSaid, SteerAge;
    public Vector3 SteerReach, SteerGoing;
    public TouchSkin? SteerSkin;

    /// <summary> How far an act's hand is pushed out round large breasts on its way, model space, and the step that was (see LinkEngine.UpdateAct). </summary>
    public Vector3 WayPush;
    public long WayPushStep = -10;

    /// <summary> The same three on the hand as it is shown this frame: where the animation left it while it is free, where the hold has put it while it holds. </summary>
    public Vector3 ShownGripWorld, ShownGripBaseWorld;
    public Quaternion ShownWristRot = Quaternion.Identity;

    public const int Thumb = 0, Index = 1, Middle = 2, Ring = 3, Little = 4;

    /// <summary> True when the palm's direction could be read this frame. </summary>
    public bool HasPalm;

    /// <summary> Unit direction the palm faces as the animation left it, in model space and in the world. </summary>
    public Vector3 PalmModel, PalmWorld;

    /// <summary> Unit direction from the wrist to the middle finger's base, in model space. </summary>
    public Vector3 FingersModel;

    /// <summary> Unit direction of the forearm, elbow to wrist, in the world. </summary>
    public Vector3 ForearmWorld;

    /// <summary> Where the arm or leg begins and bends, in the world, as the animation has it. </summary>
    public Vector3 UpperWorld, LowerWorld;

    /// <summary> Wrist to the middle finger's base, in world metres: the hand's size. </summary>
    public float PalmLength;

    /// <summary> Up to three joints for each of the five fingers, base joint first, and how many each has. </summary>
    public readonly BoneRef[] Fingers = new BoneRef[15];
    public readonly int[] FingerJoints = new int[5];

    /// <summary> The forearm's twist bone near the wrist, if the body has one. </summary>
    public BoneRef Twist;

    /// <summary> How the hand was turned this frame, for the fingers to work from. </summary>
    public Quaternion AppliedTurn = Quaternion.Identity;

    /// <summary> How far the base of the thumb stands out beyond the palm's skin, in world metres. </summary>
    public float Thenar;

    /// <summary> The hand holds another palm to palm this frame, and its fingers close onto that hand once both arms are where they go (LinkEngine.FinishFingers). </summary>
    public float Clasp;

    /// <summary> The grip a hand holding a hand settled on, 0 flat to 1; for how long there has been more room (above zero) or less, in seconds. </summary>
    public float GripKept, GripOffFor, GripLeast;
    public long ClaspStep = -10;

    /// <summary> The fingers as they are posed (LinkEngine.PoseFingers): how far they have gone over from the animation's to the posed shape, 0 to 1. </summary>
    public float FingerShare;
    public float FingerGrip, FingerAsked, FingerGripSpeed;
    public float[]? FingerProfile;

    /// <summary> Round a shaft: how much further than the grip of all four each finger closes to be on it (by <see cref="Index"/> and so on), how far each can close, and how far this goes by now, 0 to 1. </summary>
    public readonly float[] FingerMore = new float[5], FingerRoom = new float[5];
    public float FingerClosed;

    /// <summary> The step in which what a hand round a shaft has was last worked out: in any other step it is left over and says nothing. </summary>
    public long ShaftGripStep = -1;

    /// <summary> Round a shaft: how far the thumb has gone from held off to closed over it, 0 to 1, and what it is on its way to... </summary>
    public float ThumbGrip, ThumbWanted;

    /// <summary> ...and closed over it, how far its first part stands up beside the shaft and its other parts lean over it, in radians; and what they are on their way to. </summary>
    public float ThumbStand, ThumbLean, ThumbStandWanted, ThumbLeanWanted;
    public long FingerStep = -10;

    /// <summary> How far the thumb, and the four fingers together, stand off what is under them: opened from as the skeleton has them, in radians, thumb in X; and what was last asked. </summary>
    public Vector2 FingerOff, FingerOffAsked;
    public float ThumbLessFor;

    /// <summary> Whether the thumb stands off what is under it by lifting straight back from the palm: on a body, rather than on a hand or a shaft. </summary>
    public bool ThumbLifts;

    /// <summary> The skeleton does not say how this hand's fingers lie at rest, and whether the log was told. </summary>
    public bool FingersGuessed, FingersGuessNoted;

    public Vector3 Contact, ContactFingers, ContactFingersOther;
    public HandState? ContactWith;
    public long ContactStep = -10;

    public Quaternion WristJoint = Quaternion.Identity, WristOff = Quaternion.Identity;
    public long WristStep = -10;

    /// <summary> A hand on skin, as the arm last had it (see LinkEngine.SkinLie). </summary>
    public Vector3 LiePalm, LieFingers;
    public float LieLift, LieForearm, LieForearmShown, LieRoll;

    /// <summary> Which way it lies along what it was asked to lie along, where it may lie either way (see HandShape.SkinWay), in its body's model space; zero for a hand that lies nowhere. </summary>
    public Vector3 LieAlong;
    public long LieStep = -10;

    /// <summary> How far the hand is tilted back at the wrist to keep its straight fingers out of what is under them, in radians (see LinkEngine.BackTilt),
    /// and how far the last frame asked for. </summary>
    public float LieTilt, LieTiltAsked;

    /// <summary> What the real skin last said of this hand as it lies (see LinkEngine.SaidAlready): how far off it the palm is, for each time an arm is worked out in a step;
    /// and how far it tilts back and what its fingers are short of, for the two of those that ask. </summary>
    public readonly SkinSaid[] LiftSaid = new SkinSaid[LinkEngine.ArmPasses], TiltSaid = new SkinSaid[2], NeedSaid = new SkinSaid[2];

    /// <summary> The same for its fingers: how far the four close on it, and how far the thumb stands off it. </summary>
    public SkinSaid RoomSaid, OffSaid;

    /// <summary> Where each of the four fingers begins, from the palm's point, and its three parts when straight: X the way the fingers point, Y the way the palm faces, Z across. </summary>
    public readonly Vector3[] FingerRootIn = new Vector3[4], FingerPartIn = new Vector3[4 * HandGrip.Joints];
    public bool FingersLieKnown;

    /// <summary> How fast a wrist on skin turns just now (see HandShape.Spring): an axis as long as the speed in radians a second, in the forearm's space. </summary>
    public Vector3 WristSpin;

    /// <summary> A hand holding a hand, as the arm last had it: how far its forearm takes the hand's roll round it (see LinkEngine.HeldForearmTakes). </summary>
    public float HeldForearm, HeldForearmShown;
    public long HeldForearmStep = -10;

    /// <summary> How far the forearm's twist bone was turned along with the held hand last frame, in radians. </summary>
    public float WristTwist;

    /// <summary> How far round its forearm the hold has the hand from where the animation has it, as <see cref="WristOff"/> goes, counted on through half a turn, in radians. </summary>
    public float WristRoll;

    /// <summary> How far round its own length the forearm is from where the animation has it, against the upper arm, counted on through half a turn, in radians. </summary>
    public float ForearmRoll;

    public Quaternion MadeUpper, MadeLower;
    public Vector3 MadeAlong;
    public bool Made;

    /// <summary> The arm in the skeleton's own pose at rest, in model space, whatever the animation does: how its three bones and the one it hangs from are turned, and which way the upper arm
    /// and the forearm go. False where that could not be read. </summary>
    public Quaternion BuiltRoot, BuiltUpper, BuiltEnd;
    public Vector3 BuiltArm, BuiltAlong;
    public bool Built;

    /// <summary> How fast the elbow goes round to the side that is easiest for the arm, in radians a second, and the step that said so (see LinkEngine.EasySide). </summary>
    public float EasyTurning;
    public long EasyStep = -10;

    /// <summary> The side it went to then, before anything steered the arm out of a body. </summary>
    public Vector3 EasyWas;

    /// <summary> How far the elbow is still behind that since it goes by it alone, in radians; not a number while it does not. </summary>
    public float EasyLag = float.NaN;

    /// <summary> How far the upper arm is turned about itself for its elbow to bend as elbows do, in radians, either way (see LinkEngine.HingeMade). </summary>
    public float HingeTurned;

    /// <summary> The same with its sign and not wound back at half a turn: as it is worked out this step, and as the last step had it (see LinkEngine.HingeMade). </summary>
    public float HingeNow, HingeWas;
    public long HingeStep = -10;

    /// <summary> How far a free hand is kept from where the animation has it, so it does not hang inside another body's hand, in its own body's model space (see LinkEngine.KeepClear). </summary>
    public Vector3 Clear, ClearShown;

    /// <summary> How far the place where this hand and the hand it holds meet is moved aside, in world metres, so their hold does not sit in another pair's (see LinkEngine.KeepClear). </summary>
    public Vector3 MeetAside, MeetAsideShown;

    /// <summary> How much the hand's own animation moves its arm about, in degrees a second. </summary>
    public float Restless;
    public Vector3 RestlessForearm, RestlessPalm;
    public long RestlessStep = -10;

    /// <summary> How far round the line from its shoulder to its wrist a held arm's elbow was swung last frame. </summary>
    public float ShoulderRoll;

    public Vector3 ArmSide;
    public Quaternion ArmUpper = Quaternion.Identity, ArmLower = Quaternion.Identity;

    /// <summary> How far the hold turned the upper arm from where the animation has it last frame, in degrees. </summary>
    public float Swing;
    public long ArmStep = -10;

    private string namedFor = "\0";
    public bool Standard, IsRight;

    /// <summary> This limb is a leg: the game names its foot j_asi_d_r or j_asi_d_l, and the sole stands in for the palm. </summary>
    public bool Foot;

    /// <summary> For a foot: the short bone between the knee and the shin, which takes half the knee's bend, and how the animation has it. </summary>
    public BoneRef Mid = BoneRef.None;
    public Xform RestMid;
    public string MidName = string.Empty;

    /// <summary> For a foot: its leg as read this frame, and the leg's angles as last solved and as last shown (see LegSolve). </summary>
    public LegFrame Leg;
    public bool HasLeg;

    /// <summary> Where the body stood when the leg was read: so how far the foot gets can be asked between steps too, as the mouse does. </summary>
    public ModelSpace LegSpace;
    public LegAngles LegSolved, LegShown;
    public long LegStep = -10;

    /// <summary> How much of the way this arm hangs aside for one who holds its body from behind round the waist, 0 to 1: with nothing to do, it would hang through that one's forearms. </summary>
    public float HeldAside, HeldAsideVelocity;

    /// <summary> For a foot: the way its leg is on round the other one, and how long it has been held up by that with no way round, in seconds. </summary>
    public LegWay LegWay;
    public float LegHeld;

    /// <summary> For a foot: the last point asked whether the sole gets to, and how far it stays from it, in metres. </summary>
    public readonly FootReach[] Reached = new FootReach[64];
    public int ReachedNext, LegReads;

    /// <summary> How long its leg has stood the way it does, in seconds, since it last took another way (see LinkEngine.WriteLeg). </summary>
    public float LegStays;

    /// <summary> Whether the leg gets to where the foot is to be another way than it stands, as last asked, for which place, and how long that counts yet, in seconds (see LinkEngine.StandsElse). </summary>
    public bool YieldGets;
    public Vector3 YieldAt;
    public float YieldAsk;

    /// <summary> For a foot: which way round its toes lie across what they are on. </summary>
    public int ToeSign;

    /// <summary> For a foot: its toes, as far as the body has bones for them, two to a toe. </summary>
    public readonly BoneRef[] Toes = new BoneRef[10];
    public readonly string[] ToeNames = new string[10];
    public int ToeCount;
    public float ToeCurl;
    public readonly string[] FingerNames = new string[15];
    public string TwistName = string.Empty;

    private static int nextId;

    /// <summary> Tells the two hands of a pair apart the same way every frame. </summary>
    public readonly int Id = System.Threading.Interlocked.Increment(ref nextId);

    /// <summary> The game's words for the five fingers and the five toes, the thumb and the big toe first. </summary>
    private static readonly string[] Stems = ["oya", "hito", "naka", "kusu", "ko"];

    /// <summary> The game names a hand j_te_r or j_te_l, and its fingers and twist bone after it; a foot j_asi_d_r or j_asi_d_l, and its toes. </summary>
    public void PrepareNames()
    {
        var end = Setup.End ?? string.Empty;
        if (end == namedFor)
            return;

        namedFor = end;
        Standard = end is "j_te_r" or "j_te_l";
        Foot = end is "j_asi_d_r" or "j_asi_d_l";
        MidName = string.Empty;
        if (!Standard && !Foot)
            return;

        var side = end[^2..];
        IsRight = side == "_r";
        if (Foot)
        {
            MidName = "j_asi_c" + side;
            for (var toe = 0; toe < Stems.Length; toe++)
            {
                ToeNames[toe * 2] = $"iv_asi_{Stems[toe]}_a{side}";
                ToeNames[toe * 2 + 1] = $"iv_asi_{Stems[toe]}_b{side}";
            }

            return;
        }

        for (var finger = 0; finger < Stems.Length; finger++)
        {
            FingerNames[finger * 3] = $"j_{Stems[finger]}_a{side}";
            FingerNames[finger * 3 + 1] = $"j_{Stems[finger]}_b{side}";
            FingerNames[finger * 3 + 2] = $"iv_{Stems[finger]}_c{side}";
        }

        TwistName = "n_hte" + side;
    }

    private string? missingBone, missingText;

    public string Missing(string bone)
    {
        if (missingText == null || !ReferenceEquals(bone, missingBone))
        {
            missingBone = bone;
            missingText = $"bone {bone} not found";
        }

        return missingText;
    }

    /// <summary> Where the arm starts, and how far from there the grip point can get with the arm straight. </summary>
    public Vector3 ShoulderWorld;
    public float ReachWorld;

    /// <summary> Scratch for this frame's pairing: the hand this one should be holding. </summary>
    public HandState? Wanted;

    public HandState? Partner;

    /// <summary> The hand this one held last, and how long ago, in seconds, it last wanted to go on holding it. </summary>
    public HandState? HeldLast;
    public float SinceHeld = float.MaxValue;

    /// <summary> Scratch for this frame's pairing: how its hold scores, when the hold is still to be had this frame (then <see cref="HoldStep"/> is this frame's). </summary>
    public float HoldScore;
    public long HoldStep = -10;

    /// <summary> How far this hand's body has turned in the quick turn it is making, in radians, either way (zero while it walks straight on or round a bend). </summary>
    public float QuickTurn, QuickQuiet;
    public Vector3 LastFront;
    public long LastFrontStep = -10;

    /// <summary> The spot this hand is to rest on this frame, and the one it rests on, when it touches instead of holding. </summary>
    public SpotState? WantedSpot, Spot;

    /// <summary> The spot it rests on is one the user put it on: so while it comes off that place to go to another the user chose. </summary>
    public bool SpotPinned;

    /// <summary> The hand was round somebody in a hug last frame. </summary>
    public bool Hugging;

    /// <summary> Where the arm in a hug went last, in the world: the point on the other's back, and which way the palm and the fingers went. </summary>
    public Vector3 HugTarget, HugPalm, HugFingers;
    public bool HugTargetValid;

    /// <summary> The other is drawn again after a moment away, and its back is not quite where the arm waited (it comes back without its lean, or somewhere else). </summary>
    public float HugCatchUp;

    /// <summary> Where the arm waited while the other was not drawn, in the world, for it to go over from; and how long going over takes, in seconds (0 until worked out). </summary>
    public Vector3 HugFrom, HugFromPalm, HugFromFingers;
    public float HugCatchUpTime;

    /// <summary> The same for a hand resting on a place, while the place's owner is not drawn for a moment. </summary>
    public Vector3 TouchTarget, TouchPalm, TouchFingers;
    public bool TouchTargetValid;
    public float TouchCatchUp, TouchCatchUpTime;
    public Vector3 TouchFrom, TouchFromPalm, TouchFromFingers;

    /// <summary> How much of the way over from where it waited a resting hand still has to go, 0 to 1 (see LinkEngine.SkinLie.Approach). </summary>
    public float TouchApproach;

    /// <summary> The place has come about as close to the hand's own shoulder as the arm folds (LinkEngine.FoldShare). </summary>
    public bool FoldHeld;
    public Vector3 FoldModel, FoldPalmModel, FoldFingersModel;

    /// <summary> The arm goes round with the hug as the hug comes and goes. </summary>
    public bool FollowsHug;

    /// <summary> The place the user put this hand on has it this frame, and the hand goes there as far as the arm gets. </summary>
    public bool Pinned;

    /// <summary> The place the user put this hand on, while the hand belongs to it. </summary>
    public SpotState? PinOwner;

    /// <summary> How long the place the hand belongs to has been out of reach without a break, in seconds. </summary>
    public float PinLostFor;

    /// <summary> The place has let the hand go, and the log has been told why. </summary>
    public bool PinLetGo;

    /// <summary> What moves the hand this frame, as the window shows it; None while it hangs as the animation has it. </summary>
    public HandUse Use;
    public float Weight, WeightVelocity;

    public bool Holding;
    public Vector3 MeetWorld;
    public float Gap, Shortfall;

    /// <summary> How far apart the hold takes the two hands to be, in metres; negative while there is no hold. </summary>
    public float HeldGap = -1f;

    /// <summary> How far apart the two shoulders were last frame, in metres. </summary>
    public float LastShoulders;

    /// <summary> How far the hold took the hand from where the animation has it last frame, in metres. </summary>
    public float Pull;

    /// <summary> What this hand held, or reached out and rested on, when an emote, a pet or a hold took it away: its own, or for a held hand also the other's. </summary>
    public HandState? ResumeHand;
    public SpotState? ResumeSpot;

    /// <summary> How long, in seconds, the hand still waits to take hold again once that is over. </summary>
    public float ResumeLeft;

    /// <summary> It was this hand itself that was taken away, so the log speaks of it when it cannot take hold again. </summary>
    public bool ResumeOwn;

    /// <summary> Where the hold had this hand as one of the two was taken away, or as the two turned apart walking: its palm and fingers there (model space), and how far that counts, 0 to 1.
    /// It lets go from there, not after the other hand. </summary>
    public Vector3 LetGoModel, LetGoPalm, LetGoFingers;
    public float LetGoShare, LetGoShareVelocity;

    /// <summary> Where the hold had the hand last frame, the palm and the fingers there (model space), and the step that was. </summary>
    public Vector3 HeldModel, HeldPalm, HeldFingers;
    public long HeldModelStep = -10;

    /// <summary> Walking hand in hand, how far from where both arms hold comfortably the hands meet, in metres, as the hold goes by it. </summary>
    public float Strain;

    /// <summary> A held arm as it was last written: how far past bending sideways its elbow was bent round its hinge, in degrees, and the step that was (see LinkEngine.Wrung). </summary>
    public float Wrung;
    public long WrungStep = -10;

    /// <summary> A held arm as it was last written: for how long, in seconds, its upper arm has been raised up behind the shoulder in a firm hold. </summary>
    public float UpBehindFor;
    public long UpBehindStep = -10;

    /// <summary> How long ago, in seconds, the strain as it is this moment last came up to <see cref="Strain"/>: it only falls back once that is a step ago (see LinkEngine.StrainHold). </summary>
    public float StrainFor;

    /// <summary> What this hand's player asks of it this moment: a pet or a hold on a place of another body. </summary>
    public ActAsk? Asked;

    /// <summary> The act the hand is in the middle of, from when it is taken until it is back where the animation has it. </summary>
    public ActRun? Act;

    /// <summary> The serial number of the ask last taken, so one ask is never taken twice. </summary>
    public int ActSerial = int.MinValue;

    /// <summary> How long no act has had the hand, in seconds. </summary>
    public float FreeFor;

    /// <summary> Why the last act asked of this hand could not begin, as the log was told, and how long ago that was in seconds: so the log hears of it once, not every frame. </summary>
    public string? Refused;
    public float RefusedFor;

    /// <summary> The serial number of the ask last turned down, for whatever shows that on screen. </summary>
    public int RefusedSerial = int.MinValue;

    /// <summary> Where the hand ended up last frame, in its own body's model space: the point that meets things, and which way the palm and the fingers went. </summary>
    public Vector3 ShownGripModel, ShownPalmModel, ShownFingersModel, ShownForearmModel;
    public long ShownStep = -10;

    /// <summary> The way the fingers, or a foot's toes, pointed as the hand ended up last frame, in the world. </summary>
    public Vector3 ShownFingersWorld;

    /// <summary> Where the arm starts this frame before the body leaned over for anything, in the world: what "within reach" for an act goes by. </summary>
    public Vector3 ShoulderPlain;

    /// <summary> How far a hug or a kiss carried the shoulder from there in the last step; none without one. </summary>
    public Vector3 Carried;

    public HandState(Member owner, HandSetup setup)
    {
        Owner = owner;
        Setup = setup;
    }
}

/// <summary> One character taking part. </summary>
internal sealed partial class Member
{
    public CharacterSetup Setup;
    public string Label;

    /// <summary> An animation's last thrust of this body has just landed (Anims.LastThrust): its stroke ends in this step, though its hips press on. Said by whoever plays the
    /// animation, and taken back by the step that tells the strokes. </summary>
    public bool ThrustLanded;

    /// <summary> Set by the host every frame; null while the character is not there. </summary>
    public PoseEditor? Editor;

    /// <summary> The character the user plays. </summary>
    public bool IsLocal;

    /// <summary> Set by the host every frame: one of the user's own companions, whose hands the user may touch with as with their own. </summary>
    public bool Companion;

    /// <summary> The user's mouse may move this body's hands and feet: their own character, or a companion of theirs. </summary>
    public bool Played => IsLocal || Companion;

    /// <summary> What this character is to the user. </summary>
    public Kin Kin;

    /// <summary> A pair made without a question (<see cref="Pairing.Strangers"/>): none where the user links with pairs only. </summary>
    public bool Light;

    /// <summary> One whose hands go only where anybody's may (<see cref="ClosenessRules.ForStrangers"/>): such a pair, or one the user lets no closer. </summary>
    public bool Stranger;

    /// <summary> Somebody the user lets nowhere near: nothing links the two, either way. </summary>
    public bool Apart;

    /// <summary> How far this one's cum may go on the user, as the user picked it for them; and how far the user's may go on this body, as its player picked. </summary>
    public Pairing.PairCum CumOnUser = Pairing.PairCum.Anywhere, CumFromUser = Pairing.PairCum.Anywhere;

    /// <summary> In the user's party, a light pair or not. </summary>
    public bool InParty;

    /// <summary> Set by the host every frame: the character plays an emote that is over by itself (a pet, a wave, a cheer), not one that loops (a dance, sitting). </summary>
    public bool Emoting;

    /// <summary> The emote's name, for the log; set by the host with <see cref="Emoting"/>. </summary>
    public string? EmoteName;

    /// <summary> The engine's own account of <see cref="Emoting"/>, settled once at the start of each step: only while the character is drawn. </summary>
    public bool InEmote;

    /// <summary> How long the emote has played so far, in seconds, for the log. </summary>
    public float EmoteFor;

    private static int nextId;
    public readonly int Id = System.Threading.Interlocked.Increment(ref nextId);

    /// <summary> Who this character is to hug this frame, and who it hugs. </summary>
    public Member? HugWanted, HugPartner;

    /// <summary> How far the hug has gone, 0 to 1, and how fast that changes. </summary>
    public float HugWeight, HugVelocity;

    /// <summary> How far the hug is on the way to its end, 0 to 1. </summary>
    public float HugEnding;

    /// <summary> This character's arms go over the other's shoulders; otherwise round the waist. </summary>
    public bool HugHigh;

    /// <summary> How this character holds the one it hugs (see <see cref="Deform.HugWay"/>), and how it is to hold the one it is about to. </summary>
    public HugWay HugWay, HugWayWanted;

    /// <summary> Beside each other: the other stands at this character's right, so its right arm goes round; and the same for the one it is about to hold. </summary>
    public bool HugNearRight, HugRightWanted;

    /// <summary> How far apart the chests of the two are along the ground, in metres: near what it is, but not with every breath, or the lean would rock with it. 0 before it was measured. </summary>
    public float HugApart;

    /// <summary> The head goes to this character's own left in the hug instead of its right, because the two stood a little off to that side of each other. </summary>
    public bool HugLeft;

    /// <summary> How well the two still stand for the hug, 0 to 1, eased: 1 while they stand as a hug begins. </summary>
    public float HugHold = 1f, HugHoldVelocity;

    /// <summary> How well the two stand for the hug this frame, before easing (what <see cref="HugHold"/> eases toward); kept as it was while the other is not drawn. </summary>
    public float HugStance = 1f;

    /// <summary> How far the upper body leans in toward the other in a hug, and over to its head's side, in radians, eased; and how fast each changes. </summary>
    public float HugIn, HugInVelocity, HugOver, HugOverVelocity;

    /// <summary> Which way the upper body leans, toward the other, in its own model space and flat. </summary>
    public Vector3 HugToward;

    /// <summary> Scratch for this frame: a hug with somebody is on its way, so this character's hands take nothing new. </summary>
    public bool HugPending;

    /// <summary> A hand a hug would use holds or rests on something: the hug does not show, and leaves the body free for what else it does. </summary>
    public bool HugTaken;

    /// <summary> How long the hug has looked as if it should end, in seconds, without the two having moved apart. </summary>
    public float HugDoubt;

    /// <summary> How long one of the two of a hug has not been drawn, in seconds. </summary>
    public float HugAway;

    /// <summary> Why the hug is ending, in words for the log, from the first frame it was no longer wanted; null while it is. </summary>
    public string? HugWhy;

    /// <summary> The hug was let go of and is on its way out. It comes back only when the two stand for it as two who begin one,
    /// not by swaying back over the line it ended at. </summary>
    public bool HugLetGo;

    /// <summary> Set by the host: this body takes no part in anything for adults, whatever the setups say: no plug, no socket, no adult place, neither its own nor anybody else's with it. </summary>
    public bool NoAdult;

    /// <summary> And whether it was so in the last step: the first in which it is, all that is for adults ends on it at once (see LinkEngine.OutAtOnce). </summary>
    public bool WasNoAdult;

    /// <summary> The bones of this body that give under a hand right now, each with its springs. </summary>
    public readonly List<GiveState> Give = new();

    /// <summary> Scratch for this frame: a giving bone was moved, so the body is read again before anything goes by it. </summary>
    public bool GiveMoved;

    /// <summary> How firmly this body is held right now, 0 to 1: the strongest hold on any of its places. </summary>
    public float GrabbedLevel;

    /// <summary> A pat just felt, 0 to 1 by how firm, fading within a moment; and the firmest since somebody last asked, which whoever reads it sets back to 0. </summary>
    public float PetPulse, PetPeak;

    /// <summary> How long ago each pet this character landed in the last second was, in seconds. </summary>
    public readonly List<float> ActTimes = new();

    /// <summary> How far the upper body leans over for what its own hands are at, about the lower spine, as an axis as long as the angle in radians, in model space. </summary>
    public Vector3 LeanWanted, Lean, LeanVelocity;

    /// <summary> How the upper body rocks with its hand's strokes, about the lower spine, the same way: as last asked, how much of that shows (0 to 1), and what shows. </summary>
    public Vector3 RockWanted, Rock;
    public float RockOn;

    /// <summary> Where the lower spine is this frame, in the world, before anything leaned; and whether the body has one. </summary>
    public Vector3 LeanPivot;
    public bool HasLeanPivot;

    /// <summary> How the body was turned at the end of the last step, for questions asked after it when its editor is gone; set only for a body the step had. </summary>
    public Quaternion ShownRoot = Quaternion.Identity;
    public bool ShownRootSet;

    /// <summary> The spine it leans over with this frame, before anything leaned; and how far the neck has turned back to keep the head up, the same way as <see cref="Lean"/>. </summary>
    public LeanSpine LeanSpine;
    public Vector3 LeanNeck;

    /// <summary> How low the bend of its lean is: as its reach asks for now, and as shown, which follows softly (see <see cref="Deform.LeanSpine.Low"/>). </summary>
    public float LeanLowWanted, LeanLow;

    /// <summary> How much its arms hang down out of that lean, 0 to 1: they do in one for a thing. </summary>
    public float LeanHang, LeanHangVelocity;

    /// <summary> A hold is among what it leans over for this frame: then it leans as quickly as it always did. </summary>
    public bool LeanHolds;

    /// <summary> Set by the host, from the game's main thread: this character looks at the user's own character, turning its head toward theirs (see <see cref="Gaze"/>). </summary>
    public volatile bool GazeAtLocal;

    /// <summary> While an animation of the tab plays on them: the face it asks for right now, by the game's name for it, empty for none; and where whom they target is, in the world, as the game
    /// itself has a head turn toward a target, with that character when it is in the scene. </summary>
    public string FaceCue = string.Empty;
    public Vector3? LookAt;
    public Member? LookWho;

    /// <summary> How far that look has gone. </summary>
    public readonly GazeState Gaze = new();

    public readonly List<PlugState> Plugs = new();
    public readonly List<SocketState> Sockets = new();
    public readonly List<HandState> Hands = new();
    public readonly List<SpotState> Spots = new();

    /// <summary> The two feet, as limbs that pet and hold like the hands; and hands and feet together, hands first. </summary>
    public readonly List<HandState> Feet = new();
    public readonly List<HandState> Limbs = new();

    public Member(CharacterSetup setup, string label)
    {
        Setup = setup;
        Label = label;
    }

    public bool Ready => Editor is { Ready: true };

    /// <summary> Keeps the working state in step with the setup's lists, without losing state for parts that stay. </summary>
    public void Sync()
    {
        Match(Setup.Plugs, Plugs, this, static state => state.Setup, static (state, setup) => state.Setup = setup,
            static (a, b) => SameText(a.Bones, b.Bones), static (owner, setup) => new PlugState(owner, setup));
        Match(Setup.Sockets, Sockets, this, static state => state.Setup, static (state, setup) => state.Setup = setup,
            static (a, b) => SameText(a.Bone, b.Bone), static (owner, setup) => new SocketState(owner, setup));
        Match(Setup.Hands, Hands, this, static state => state.Setup, static (state, setup) => state.Setup = setup,
            static (a, b) => SameText(a.Upper, b.Upper) && SameText(a.Lower, b.Lower) && SameText(a.End, b.End),
            static (owner, setup) => new HandState(owner, setup));
        Match(SpotsNow(), Spots, this, static state => state.Setup, static (state, setup) => state.Setup = setup,
            static (a, b) => SameText(a.Bone, b.Bone) && SameText(a.Toward, b.Toward) && SameText(a.Name, b.Name),
            static (owner, setup) => new SpotState(owner, setup));

        if (Feet.Count == 0)
        {
            Feet.Add(new HandState(this, HandSetup.RightFoot()));
            Feet.Add(new HandState(this, HandSetup.LeftFoot()));
        }

        Limbs.Clear();
        Limbs.AddRange(Hands);
        Limbs.AddRange(Feet);
    }

    /// <summary> Brings one list of working states in line with the setup's list of parts, in the same order. </summary>
    private static void Match<TSetup, TState>(List<TSetup>? setups, List<TState> states, Member owner, Func<TState, TSetup> setupOf,
        Action<TState, TSetup> assign, Func<TSetup, TSetup, bool> sameBones, Func<Member, TSetup, TState> create)
        where TSetup : class
    {
        if (setups == null)
        {
            states.Clear();
            return;
        }

        if (setups.Count == states.Count)
        {
            var same = true;
            for (var i = 0; same && i < setups.Count; i++)
                same = ReferenceEquals(setupOf(states[i]), setups[i]);

            if (same)
                return;
        }

        for (var i = 0; i < setups.Count; i++)
        {
            var setup = setups[i];

            var found = -1;
            for (var j = i; j < states.Count && found < 0; j++)
            {
                if (ReferenceEquals(setupOf(states[j]), setup))
                    found = j;
            }

            for (var j = i; j < states.Count && found < 0; j++)
            {
                var had = setupOf(states[j]);
                if (sameBones(had, setup) && !Holds(setups, had, i + 1))
                    found = j;
            }

            if (found < 0)
            {
                states.Insert(i, create(owner, setup));
                continue;
            }

            var state = states[found];
            if (found != i)
            {
                states.RemoveAt(found);
                states.Insert(i, state);
            }

            assign(state, setup);
        }

        if (states.Count > setups.Count)
            states.RemoveRange(setups.Count, states.Count - setups.Count);
    }

    /// <summary> True when the list has this very object at <paramref name="from"/> or after. </summary>
    private static bool Holds<T>(List<T> list, T item, int from)
        where T : class
    {
        for (var k = from; k < list.Count; k++)
        {
            if (ReferenceEquals(list[k], item))
                return true;
        }

        return false;
    }

    private static bool SameText(string? a, string? b)
        => string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.Ordinal);
}

/// <summary> What is shown on the body while the user moves the spot where a part takes hold, all in the world. </summary>
internal readonly struct SpotMarker
{
    /// <summary> How long the three direction lines are, in metres. </summary>
    public const float AxisLength = 0.04f;

    public readonly Vector3 From, Spot, X, Y, Z;

    private SpotMarker(Vector3 from, Vector3 spot, Quaternion turned)
    {
        From = from;
        Spot = spot;
        X = from + Vector3.Transform(Vector3.UnitX, turned) * AxisLength;
        Y = from + Vector3.Transform(Vector3.UnitY, turned) * AxisLength;
        Z = from + Vector3.Transform(Vector3.UnitZ, turned) * AxisLength;
    }

    public static SpotMarker Of(SocketState socket) => new(socket.BoneWorld, socket.WorldPos, socket.WorldRot);

    public static SpotMarker Of(HandState hand) => new(hand.ShownGripBaseWorld, hand.ShownGripWorld, hand.ShownWristRot);

    /// <summary> A place hands rest on: from inside the body out to the skin, along the character's own directions. </summary>
    public static SpotMarker Of(SpotState spot) => new(spot.AnchorWorld, spot.WorldPos, spot.FrameRot);
}

internal struct TestMotion
{
    public bool Active;
    public Member? Mover;
    public string Bone;
    public float Amplitude;
    public float Period;
}

/// <summary> Works out, once per frame, which plug goes with which socket, bends the plugs, and lets the sockets react. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> A link holds on a little past where it would be made: a pair of hands stays a pair up to this many grab distances apart. </summary>
    private const float StayFactor = 1.25f;

    /// <summary> The same walking hand in hand: how much further apart than they take hold. </summary>
    private const float WalkLagFirm = 0.25f, WalkLagMost = 0.5f;

    private static readonly string TooManyBones = $"at most {PlugSolver.MaxBones} chain bones";

    private readonly PlugSolver scratch = new();
    private readonly List<HandState> freeHands = new();
    private readonly List<(HandState Hand, Vector3 From, Vector3 To, float Radius, bool Free, bool Moves)> clearHands = new();
    private readonly List<(int First, int Second, bool Moves)> clearPairs = new();

    private float testWeight, testVelocity;
    private long stepCount;
    private double testPhase;
    private Member? testMover;

    public string TestStatus { get; private set; } = "off";

    /// <summary> Called for things worth writing down: a part found, a link made or dropped. </summary>
    public Action<string>? Note;

    /// <summary> Who the user's own character may link with. </summary>
    public LinkWith LinkWith { get; set; } = LinkWith.Everyone;

    /// <summary> Adult parts take part: plugs and sockets, and the adult places to touch. </summary>
    public bool AllowAdult { get; set; } = true;

    /// <summary> How long two parts have to stay close before they link, in seconds. </summary>
    public const float TakeAfter = 0.3f;

    /// <summary> How long a plug's socket has to be out of its reach on end before the plug lets go of it, in seconds, while the socket is still there and close. </summary>
    public const float LeaveAfter = 0.4f;

    /// <summary> How long a hand that holds one partner, or let go of one a moment ago, waits before it goes over to another, in seconds. </summary>
    public const float SwitchAfter = 0.3f;

    /// <summary> How far in from its own shoulder a held hand may be, in half shoulder widths: 1 is the middle of the body. </summary>
    public const float AcrossTake = 1.35f, AcrossKeep = 1.75f;

    /// <summary> Behind its own back: this far behind the shoulders, in arm lengths, and at once this far in over the body, in half shoulder widths. </summary>
    public const float BehindTake = 0.10f, BehindKeep = 0.16f, BehindInTake = 0.4f, BehindInKeep = 0.6f;

    /// <summary> How far two holds between the same two bodies may cross (see Crossing), in metres. </summary>
    public const float CrossTake = 0.03f, CrossKeep = 0.10f;

    /// <summary> Two face each other when their fronts are further round from each other than this, as a cosine: about 120 degrees for a hold to begin, 100 for one that is on. </summary>
    public const float FaceTake = -0.5f, FaceKeep = -0.17f;

    /// <summary> How far over on a hand's far side the other body's middle may be, in half shoulder widths, for that hand to hold it while the two do not face each other. </summary>
    public const float FarTake = 1.1f, FarKeep = 1.5f, FarAhead = 0.6f;

    /// <summary> Walking hand in hand, how far over on each hand's own side the other body's middle has to be, in half shoulder widths. </summary>
    public const float WalkSideTake = 0.6f, WalkSideKeep = 0.25f;

    /// <summary> Walking hand in hand, how long two hands that let go of each other wait before they take each other again, in seconds. </summary>
    public const float WalkRetakeAfter = 0.6f;

    /// <summary> Two bodies whose shoulders come together or go apart faster than this, in metres a second, are walking past each other. </summary>
    public const float PassingSpeed = 1f;

    /// <summary> Walking hand in hand, how much longer taking hold takes for each metre the hand reaches out from where the animation has it, in seconds, and at most. </summary>
    public const float WalkReachSlower = 1f, WalkReachSlowest = 0.5f;

    /// <summary> Walking hand in hand, how far short of each other the arms may fall, reaching as far as they go, before the hold is gone, in metres (see UpdateHand). </summary>
    public const float WalkShortTo = 0.03f;

    /// <summary> Two hands that let go of each other a moment ago (within <see cref="HandRetakeWithin"/> seconds). </summary>
    public const float RetakeShare = 0.8f, HandRetakeWithin = 2f;

    /// <summary> How fast a hold takes in that the animation swings the two hands apart, in grab distances a second. </summary>
    public const float HeldGapGrowth = 0.5f;

    /// <summary> How far a hold kept through a swing may drag a hand from where the animation has it, in metres. </summary>
    public const float DragMost = 0.4f;

    /// <summary> How long a hand that held what an emote made it let go of may still take it again once the emote is over, in seconds, without the usual wait (<see cref="TakeAfter"/>). </summary>
    public const float ResumeGrace = 1f;

    /// <summary> How long an emote's hands take at least to let go, in seconds. </summary>
    private static float LetGoForEmote(HandState hand, float blendTime) => MathF.Max(blendTime, 0.1f) + MathF.Min(hand.Pull * 0.5f, 0.25f);

    /// <summary> How far the fingers of a hand resting on a body close, at most, 0 to 1. </summary>
    public const float TouchCurl = 0.3f;

    /// <summary> How close two chests have to be for a hug, in metres. </summary>
    public const float HugDistance = 0.5f;

    /// <summary> How far the two chests are apart when they touch, in metres, at the least: the depth of two flat bodies at the chest. </summary>
    public const float HugTouching = 0.24f;

    /// <summary> How far an upper body leans in at most, and how far the head turns aside, in degrees. </summary>
    public const float HugLeanMost = 15f, HugHeadTurn = 35f;

    /// <summary> How far an upper body leans over to its head's side at most in a hug. </summary>
    public const float HugSideMost = 12f;

    /// <summary> How long a hug holds on while the two no longer look placed for one without having moved apart, in seconds. </summary>
    public const float HugLetGoAfter = 0.5f;

    /// <summary> How long a hug waits for one of the two to be drawn again, as while the game redraws a character, in seconds. </summary>
    public const float HugAwayGrace = 1f;

    /// <summary> How long a plug keeps its socket while one of the two is not drawn. </summary>
    public const float PlugAwayGrace = 1f;

    /// <summary> How long after a plug let go of a socket it takes that same socket again at once, without the usual wait (<see cref="TakeAfter"/>), in seconds. </summary>
    public const float RetakeWithin = 2f;

    /// <summary> How long a socket coming into reach may be out of it again for a moment without its waiting time starting over, in seconds. </summary>
    public const float CandidateGapMost = 0.25f;

    /// <summary> Half the width of an opening, in metres on a body of usual size: the chain goes in within this of the socket's spot. </summary>
    public const float SocketOpening = 0.012f;

    /// <summary> For a socket that finds its own way in (<see cref="WayIn.Auto"/>). </summary>
    private const float AutoInwardFrom = -0.8f, AutoInwardFull = -0.2f;

    /// <summary> How quickly the arms follow one of the two turning away from a hug, in seconds (see <see cref="Member.HugHold"/>). </summary>
    public const float HugHoldTime = 0.2f;

    private const float HeadRadius = 0.2f, HeadAbove = 0.16f;

    /// <summary> How far to one side the other has to stand, in metres, for the two heads to pass on that side. </summary>
    private const float HugAsideOffset = 0.03f;

    private readonly HashSet<SpotState> pinClaims = new();

    private readonly Dictionary<Member, HugBody> hugBodies = new();
    private readonly Dictionary<Member, HugLean> hugLeans = new();

    private readonly Dictionary<Member, HugLean> lastLeans = new();

    /// <summary> What the lean of a hug works from, in the world: the lower spine it turns about, the chest, the head and neck. </summary>
    private readonly record struct HugBody(Vector3 Pivot, Vector3 Chest, Vector3 Up, float Depth, bool CanLean, bool HasHead, Vector3 Head, Vector3 Neck, float Size, float Aside, HugWay Way = HugWay.Front, float Scale = 1f,
        float Apart = 0f);

    /// <summary> How far a body leans in toward the other and over to its head's side, in radians. </summary>
    private readonly record struct HugLean(float In, float Over, Vector3 Toward, float Aside);

    private readonly Dictionary<(int, int), (float Seconds, long Step)> hugsNear = new();
    private readonly List<(float Score, Member A, Member B, HugWay Way, bool RightA, bool RightB)> hugPairs = new();

    private readonly Dictionary<(int, int), (float Seconds, long Step, float Apart)> handsNear = new();

    private readonly Dictionary<(int, int), (float Seconds, long Step)> rivals = new();

    private readonly Dictionary<(int, int), (float Seconds, long Step)> spotsNear = new();
    private readonly List<(float Score, HandState Hand, SpotState Spot)> spotPairs = new();

    /// <summary> True when these two characters may link, as far as the user's choice goes. </summary>
    public bool MayLink(Member a, Member b)
    {
        if (a.IsLocal == b.IsLocal)
            return true;

        var other = a.IsLocal ? b : a;
        return !other.Apart && LinkWith switch
        {
            LinkWith.PairsOnly => other.Kin == Kin.Pair && !other.Light,
            LinkWith.PairsAndParty => other.Kin == Kin.Party || other.Kin == Kin.Pair && (!other.Light || other.InParty),
            _ => true,
        };
    }

    /// <summary> True while anything still has an effect that needs fading out. </summary>
    public bool HasWeight { get; private set; }

    public void Reset()
    {
        testWeight = testVelocity = 0f;
        testMover = null;
        HasWeight = false;
        TestStatus = "off";
        lastLeans.Clear();
        Landed.Clear();
        Began.Clear();
        skins.Clear();
    }

    /// <summary> Whether the step that runs now is one with everything switched on. </summary>
    private bool stepOn = true;

    public void Step(List<Member> members, bool enabled, float blendTime, in TestMotion test, float dt, bool handsEnabled = true)
    {
        stepCount++;
        stepOn = enabled;
        foreach (var member in members)
        {
            (member.BowWritten, member.BowNeck) = (Quaternion.Identity, 0f);
            member.Sync();
            if (member.Editor?.FaceAsBody(dt) is { IsIdentity: false } stays)
                StayPut(member, members, stays);
        }

        KeepSizes(members, enabled, dt);
        OutAtOnce(members);
        SetThingsAside(members);
        EaseSurfaces(members, dt);
        ReadTouchSkins(members);

        var gazing = Gazes(members, enabled, dt);

        gazing |= Leans(members, enabled, dt);

        foreach (var member in members)
            Read(member);

        DropStaleTargets(members);

        if (test.Active && test.Mover != null)
            testMover = test.Mover;

        var moverPresent = testMover != null && Contains(members, testMover);
        testWeight = DeformMath.Ease(testWeight, enabled && AllowAdult && test.Active && moverPresent && !testMover!.NoAdult ? 1f : 0f, ref testVelocity, dt, 0.5f);
        if (testWeight > 0f && moverPresent)
        {
            if (ApplyTestMotion(members, testMover!, test, dt))
            {
                foreach (var member in members)
                    Read(member);
            }
        }
        else
        {
            TestStatus = !AllowAdult && test.Active ? "needs adult content" : test.Active ? "waiting" : "off";
            if (testWeight <= 0f && !test.Active)
                testMover = null;
        }

        // What each body does for a hand far off on a thing, for the two that move it next.
        if (Begins(EnginePart.Reaching))
            HelpReach(members, enabled, dt);

        // Two who kiss and differ in height meet with their legs first; all that follows sees the bodies where that leaves them.
        if (Begins(EnginePart.Kisses))
            LiftForKisses(members, dt);

        // Feet on things draw the hips after them; all that follows sees the bodies where that leaves them too.
        if (Begins(EnginePart.Reaching))
            FollowFeet(members, enabled, dt);

        // The bodies are where the animation and all of the above have them, and nothing has answered to a stroke yet: each stroke is told here, lands, and takes the hips along.
        if (Begins(EnginePart.Thrusts))
            GoWithStrokes(members, enabled, dt);
        else
            ForgetStrokes(members);

        Begins(EnginePart.None);
        Emotes(members, enabled && handsEnabled, dt);

        SettleActs(members, enabled, dt);

        ClaimPins(members, enabled && handsEnabled, dt);

        PairHugs(members, enabled && handsEnabled, blendTime, dt);
        if (Begins(EnginePart.Kisses))
            PairKisses(members, enabled && handsEnabled, dt);
        Begins(EnginePart.None);
        var leaned = LeanForHugs(members, blendTime, dt);
        ReadSway(members, dt);
        var gave = WriteGive(members, dt);
        gave |= WriteSway(members);
        gave |= WriteReactions(members, blendTime, dt);
        // After the faces: the eyes of one who looks at somebody are on them, whatever a face had them do.
        GazeEyes(members);

        // A back that a hit has leaned or shoved, or that shivers, takes the arms with it: hands the pose has on the ground stay there all the same.
        if (gave && Begins(EnginePart.Thrusts))
            KeepPlanted(members);
        gave |= Begins(EnginePart.Kisses) && WriteKisses(members, dt);
        Begins(EnginePart.None);
        if (leaned || gave)
        {
            foreach (var member in members)
            {
                if ((leaned && member.HugWeight > 0f) || member.GiveMoved)
                    Read(member);
            }
        }

        ReadProfiles(members);

        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
                UpdatePlug(plug, members, enabled, blendTime, dt);
        }

        // Asked where the plugs are in; whoever asks from here on takes the bodies as the plugs' own bones leave them.
        if (insideSkinStep == stepCount)
            touchStamp++;

        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
                WritePump(plug);
        }

        RereadShafts(members);

        FriendSockets(members, dt);
        SenseEntering(members, enabled, dt);
        PairHands(members, enabled && handsEnabled, dt);
        PairSpots(members, enabled && handsEnabled, dt);

        KeepClear(members, enabled && handsEnabled, dt);

        // The bodies have moved as they will this frame: the real skin is taken anew for the hands. And how far a hug or a kiss has carried each shoulder is kept for who asks what it gets to.
        touchStamp++;
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
                hand.Carried = BackTaken(member) ? hand.ShoulderWorld - hand.ShoulderPlain : Vector3.Zero;
        }

        var any = testWeight > 0f || gazing;
        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
            {
                UpdateSocket(socket, enabled, blendTime, dt);
                WriteOpening(socket);
                WriteBulge(socket);
                any |= socket.Weight > 0f || socket.Enter.Active;
            }

            foreach (var plug in member.Plugs)
                any |= plug.Weight > 0f || plug.OutWeight > 0f;

            foreach (var hand in member.Hands)
            {
                hand.ClearShown = Vector3.Zero;
                if (hand.Act is { World: not null, Phase: not ActPhase.Return } && Begins(EnginePart.Things))
                    UpdateWorldAct(hand, dt);
                else if (hand.Act != null)
                    UpdateAct(hand, blendTime, dt);
                else if (InHug(hand))
                    UpdateHugHand(hand, blendTime, dt);
                else if (hand.Spot != null || (hand.Partner == null && hand.WantedSpot != null))
                    UpdateTouch(hand, blendTime, dt);
                else
                    UpdateHand(hand, blendTime, dt);

                Begins(EnginePart.None);
                if (hand.Act == null && hand.ArmStep != stepCount && hand.Clear != Vector3.Zero)
                    ShowClear(hand, dt);
                hand.Use = Moving(hand);
                RememberShown(hand);
                any |= hand.Weight > 0f || hand.Clear != Vector3.Zero;
            }

            foreach (var foot in member.Feet)
            {
                if (foot.Act is { World: not null, Phase: not ActPhase.Return } && Begins(EnginePart.Things))
                    UpdateWorldAct(foot, dt);
                else if (foot.Act != null)
                    UpdateAct(foot, blendTime, dt);
                Begins(EnginePart.None);
                NoteThing(foot);
                foot.Use = Moving(foot);
                RememberShown(foot);
                any |= foot.Weight > 0f;
            }

            any |= member.HugWeight > 0f || member.Give.Count > 0 || member.Lean != Vector3.Zero || member.React.Active || member.React.Spent > 0f || member.Climax.Shows || member.React.Peak > 0f || member.Sway.Count > 0 || member.KissLift != 0f
                   || member.KissWeight > 0f || member.KissEyes > 0f || member.KissFace > 0f || member.Stands || member.Glad > 0f || member.React.Pleased > 0f || CumEyesShow(member)
                   || member.Along != Vector3.Zero || member.AlongVelocity != Vector3.Zero || member.LateKicks.Count > 0 || member.Size is { Shows: true };
        }

        CarryThings(members, dt);
        any |= FinishFingers(members, dt);
        BeginMarkSkin(members);

        CheckHeld(members);
        ReadRims(members);

        HasWeight = any;
    }

    /// <summary> Keeps what is remembered in a body's own space in place while that space turns round after its animation.
    /// Else a hand on the body would swing off it, and soft parts would swing on a body that stands still. </summary>
    private static void StayPut(Member member, List<Member> members, Quaternion stays)
    {
        void Stay(ref Vector3 kept) => kept = Vector3.Transform(kept, stays);

        Stay(ref member.LeanWanted);
        Stay(ref member.Lean);
        Stay(ref member.LeanVelocity);
        Stay(ref member.LeanNeck);
        Stay(ref member.RockWanted);
        Stay(ref member.ReachPull);
        Stay(ref member.ReachPullVelocity);
        Stay(ref member.StanceAside);
        Stay(ref member.StanceAsideVelocity);
        Stay(ref member.HugToward);
        Stay(ref member.KissBentIn);
        Stay(ref member.KissLegsTo);
        Stay(ref member.React.Socket);
        Stay(ref member.React.Toward);
        foreach (var sway in member.Sway)
        {
            Stay(ref sway.Last);
            Stay(ref sway.Speed);
            Stay(ref sway.Lag);
            Stay(ref sway.LagVelocity);
        }

        foreach (var give in member.Give)
        {
            Stay(ref give.Off);
            Stay(ref give.OffVelocity);
            Stay(ref give.OffTarget);
            Stay(ref give.Turn);
            Stay(ref give.TurnVelocity);
            Stay(ref give.TurnTarget);
        }

        foreach (var plug in member.Plugs)
        {
            Stay(ref plug.SpringPos);
            Stay(ref plug.SpringVel);
            Stay(ref plug.LagTurn);
            Stay(ref plug.LagSpin);
            Stay(ref plug.BendNow);
            Stay(ref plug.BendPace);
            Stay(ref plug.BendShaft);
            Stay(ref plug.BendSeedWay);
            Stay(ref plug.BendLastWay);
            Stay(ref plug.OutGoes);
            plug.FreeRootTurn = Quaternion.Normalize(plug.FreeRootTurn * Quaternion.Conjugate(stays));
            foreach (ref var seen in plug.SeenCapsules.AsSpan(0, plug.SeenCount))
                seen = seen with { A = Vector3.Transform(seen.A, stays), B = Vector3.Transform(seen.B, stays) };
        }

        foreach (var socket in member.Sockets)
        {
            var e = socket.Enter;
            Stay(ref e.BulgeAt);
            Stay(ref e.BulgeAtVelocity);
            Stay(ref e.PoseTo);
            Stay(ref e.PoseWayOwn);

            // Which way the strokes have gone is kept as a table: all of it along the way they go, as when they began.
            var (way, gone) = (e.PoseWayOwn, e.WayGone.X + e.WayGone.Y + e.WayGone.Z);
            (e.WayGone, e.WayGoneMixed) = (way * way * gone, new Vector3(way.X * way.Y, way.X * way.Z, way.Y * way.Z) * gone);

            e.MouthFrame = new BodyFrame(Vector3.Transform(e.MouthFrame.Side, stays), Vector3.Transform(e.MouthFrame.Up, stays), Vector3.Transform(e.MouthFrame.Front, stays));
            Stay(ref e.MouthGuess);
            Stay(ref e.MouthOwn);
            Stay(ref e.MouthAim);
            Stay(ref e.MouthCrossAt);
            Stay(ref e.MouthCrossVelocity);
            for (var i = 0; i < e.MouthLipMove.Length; i++)
            {
                Stay(ref e.MouthLipMove[i]);
                Stay(ref e.MouthLipMoveVelocity[i]);
            }

            for (var i = 0; i < e.MouthDepthOff.Length; i++)
            {
                Stay(ref e.MouthDepthOff[i]);
                Stay(ref e.MouthDepthOffVelocity[i]);
            }
        }

        foreach (var limb in member.Limbs)
        {
            Stay(ref limb.SteerTarget);
            Stay(ref limb.SteerReach);
            Stay(ref limb.SteerGoing);
            Stay(ref limb.WayPush);
            Stay(ref limb.Clear);
            Stay(ref limb.ArmSide);
            Stay(ref limb.LiePalm);
            Stay(ref limb.LieFingers);
            Stay(ref limb.RestlessForearm);
            Stay(ref limb.RestlessPalm);
            Stay(ref limb.FoldModel);
            Stay(ref limb.FoldPalmModel);
            Stay(ref limb.FoldFingersModel);
            Stay(ref limb.LetGoModel);
            Stay(ref limb.LetGoPalm);
            Stay(ref limb.LetGoFingers);
            Stay(ref limb.HeldModel);
            Stay(ref limb.HeldPalm);
            Stay(ref limb.HeldFingers);
            Stay(ref limb.ShownGripModel);
            Stay(ref limb.ShownPalmModel);
            Stay(ref limb.ShownFingersModel);
            Stay(ref limb.ShownForearmModel);
            (limb.ArmUpper, limb.ArmLower) = (stays * limb.ArmUpper, stays * limb.ArmLower);
            if (limb.Act is not { } act)
                continue;

            Stay(ref act.FromModel);
            Stay(ref act.FromPalm);
            Stay(ref act.FromFingers);
            Stay(ref act.GoalModel);
            Stay(ref act.GoalPalm);
            Stay(ref act.GoalFingers);
            Stay(ref act.WrapWay);
        }

        // And where hands are on it, its own too.
        foreach (var other in members)
        {
            foreach (var limb in other.Limbs)
            {
                if (limb.Act is not { } act || !ReferenceEquals(act.Target, member))
                    continue;

                Stay(ref act.SkinModel);
                Stay(ref act.SkinVelocity);
                Stay(ref act.SkinOut);
                Stay(ref act.FingerTipModel);
                Stay(ref act.FingerFix);
            }
        }
    }

    private static bool Contains(List<Member> members, Member member)
    {
        for (var i = 0; i < members.Count; i++)
        {
            if (ReferenceEquals(members[i], member))
                return true;
        }

        return false;
    }

    private void Read(Member member)
    {
        var editor = member.Editor;
        var ready = member.Ready;

        foreach (var plug in member.Plugs)
        {
            var was = plug.Found;
            ReadPlug(plug, ready ? editor : null);
            if (plug.Found && !was)
            {
                var length = 0f;
                for (var i = 0; i + 1 < plug.Count; i++)
                    length += Vector3.Distance(plug.Rest[i].Pos, plug.Rest[i + 1].Pos);
                Note?.Invoke($"{member.Label}: plug \"{plug.Setup.Name}\" found, {plug.Count} bones, {length * editor!.WorldPerModel * 100f:F1} cm between first and last bone");
            }
        }

        foreach (var hand in member.Hands)
        {
            var was = hand.Found;
            ReadHand(hand, ready ? editor : null);
            if (hand.Found && !was)
            {
                var reach = Vector3.Distance(hand.RestUpper.Pos, hand.RestLower.Pos) + Vector3.Distance(hand.RestLower.Pos, hand.RestEnd.Pos);
                Note?.Invoke($"{member.Label}: hand \"{hand.Setup.Name}\" found, arm {reach * editor!.WorldPerModel * 100f:F1} cm from shoulder to wrist; {DescribePalm(hand, editor)}");
            }
        }

        foreach (var foot in member.Feet)
        {
            var was = foot.Found;
            ReadHand(foot, ready ? editor : null);
            if (member.IsLocal && foot.Found && !was)
            {
                Note?.Invoke(foot.HasPalm
                    ? FormattableString.Invariant($"{member.Label}: \"{foot.Setup.Name}\" found, leg {foot.ReachWorld * 100f:F1} cm from hip to sole, foot {foot.PalmLength * 100f:F1} cm from ankle to toes; sole check (positive agrees): faces down {-foot.PalmModel.Y:+0.00;-0.00}, toes to the front {foot.FingersModel.Z:+0.00;-0.00}")
                    : $"{member.Label}: \"{foot.Setup.Name}\" found, but its sole could not be made out: it takes no part");
            }
        }

        // Each leg knows where the other one is, so what a foot gets to can be asked between steps too.
        foreach (var foot in member.Feet)
        {
            if (editor != null && foot is { Found: true, HasLeg: true })
                SeeOtherLeg(foot, editor, -1);
        }

        foreach (var spot in member.Spots)
        {
            var was = spot.Found;
            ReadSpot(spot, ready ? editor : null);
            if (spot.Found && !was && !Member.IsTold(spot.Setup))
                Note?.Invoke($"{member.Label}: spot \"{spot.Setup.Name}\" found");
        }

        foreach (var socket in member.Sockets)
        {
            var was = socket.Found;
            ReadSocket(socket, ready ? editor : null);
            socket.Amount = 0f;
            socket.Girth = 1f;
            socket.Occupant = null;
            if (socket.Found && !was)
                Note?.Invoke($"{member.Label}: socket \"{socket.Setup.Name}\" ({socket.Setup.Bone}) found; {DescribeAxes(socket)}");
        }
    }

    /// <summary> For the log: which of the socket bone's own axes points into the body. </summary>
    private static string DescribeAxes(SocketState socket)
    {
        if (!socket.HasIntoBody)
            return "no parent bone to tell the way in";

        var x = Vector3.Dot(Vector3.Transform(Vector3.UnitX, socket.WorldRot), socket.WorldIntoBody);
        var y = Vector3.Dot(Vector3.Transform(Vector3.UnitY, socket.WorldRot), socket.WorldIntoBody);
        var z = Vector3.Dot(Vector3.Transform(Vector3.UnitZ, socket.WorldRot), socket.WorldIntoBody);
        return $"bone axes against the way into the body: X {x:+0.00;-0.00} Y {y:+0.00;-0.00} Z {z:+0.00;-0.00}";
    }

    private static void ReadPlug(PlugState plug, PoseEditor? editor)
    {
        plug.Found = false;
        plug.NotOnBody = false;
        plug.Missing = false;
        plug.Count = 0;
        plug.Solved = false;
        plug.ThinnedNow = false;

        if (editor == null)
        {
            plug.Problem = "character not here";
            plug.Missing = true;
            return;
        }

        plug.ParseNames();
        var names = plug.Names;
        if (names.Length < 2)
        {
            plug.Problem = "list at least two chain bones, base first";
            return;
        }

        if (names.Length > PlugSolver.MaxBones)
        {
            plug.Problem = TooManyBones;
            return;
        }

        for (var i = 0; i < names.Length; i++)
        {
            var bone = editor.Find(names[i]);
            if (!bone.Valid)
            {
                plug.NotOnBody = plug.Missing = i == 0;
                plug.Problem = i == 0 ? "not on this body" : plug.BoneProblem(names[i], null);
                return;
            }

            if (i > 0 && (bone.Partial != plug.Chain[i - 1].Partial || !editor.IsDescendant(bone.Partial, bone.Index, plug.Chain[i - 1].Index)))
            {
                plug.Problem = plug.BoneProblem(names[i], names[i - 1]);
                return;
            }

            if (!editor.TryGet(bone, out plug.Rest[i]))
            {
                plug.Problem = "pose not ready";
                plug.Missing = i == 0;
                return;
            }

            plug.Chain[i] = bone;
        }

        for (var i = 0; i + 1 < names.Length; i++)
        {
            if (!(Vector3.Distance(plug.Rest[i].Pos, plug.Rest[i + 1].Pos) > 1e-5f))
            {
                plug.Problem = "two chain bones sit at the same place";
                return;
            }
        }

        plug.Count = names.Length;
        plug.Found = true;
        plug.Problem = string.Empty;
    }

    /// <summary> Where a spot is on its body this frame: by its bone, or between its two, out to the skin. </summary>
    private static void ReadSpot(SpotState spot, PoseEditor? editor)
    {
        spot.Found = false;
        spot.NotOnBody = false;
        spot.OnArm = false;
        if (editor == null)
        {
            spot.Problem = "character not here";
            return;
        }

        if (spot.IsShaft)
        {
            ReadShaft(spot, editor, afterPlugs: false);
            return;
        }

        if (spot.Facts.Balls && PenisOf(spot.Owner, out var hasPenis) == null)
        {
            spot.NotOnBody = !hasPenis;
            spot.Problem = hasPenis ? "the penis is off" : "not on this body";
            return;
        }

        var bone = editor.Find(spot.Setup.Bone);
        var toward = spot.Setup.Toward.Length > 0 ? editor.Find(spot.Setup.Toward) : BoneRef.None;
        if (!bone.Valid || (spot.Setup.Toward.Length > 0 && !toward.Valid))
        {
            spot.NotOnBody = true;
            spot.Problem = "not on this body";
            return;
        }

        if (!editor.TryGet(bone, out var at))
        {
            spot.Problem = "pose not ready";
            return;
        }

        var outward = spot.Setup.Out.LengthSquared() > 1e-6f ? Vector3.Normalize(spot.Setup.Out) : Vector3.UnitZ;
        var anchor = at.Pos;
        spot.LineWorld = Vector3.Zero;
        if (toward.Valid)
        {
            if (!editor.TryGet(toward, out var end))
            {
                spot.Problem = "pose not ready";
                return;
            }

            anchor = Vector3.Lerp(at.Pos, end.Pos, spot.Setup.Along);
            var line = end.Pos - at.Pos;
            if (line.LengthSquared() > 1e-8f)
            {
                line = Vector3.Normalize(line);
                spot.LineWorld = editor.DirectionToWorld(line);
                var across = outward - line * Vector3.Dot(outward, line);
                if (across.LengthSquared() > 0.04f)
                    outward = Vector3.Normalize(across);
            }
        }

        var depth = spot.Setup.Depth;
        if (spot.Facts.OnChest)
            depth *= Math.Clamp(MathF.Max(at.Scale.X, MathF.Max(at.Scale.Y, at.Scale.Z)), 1f, 3f);

        var aside = OnMeasuredSkin(spot, editor, ref depth);
        var point = anchor + spot.Setup.Shift + aside + outward * depth + spot.Setup.Offset;
        spot.AnchorWorld = editor.ToWorld(anchor);
        spot.FrameRot = editor.RootRotation;
        spot.Scale = editor.WorldPerModel;
        spot.WorldPos = editor.ToWorld(point);
        spot.WorldOut = Vector3.Normalize(editor.DirectionToWorld(outward));
        spot.OnArm = OnArm(editor, bone) || OnArm(editor, toward);
        spot.Found = float.IsFinite(spot.WorldPos.X + spot.WorldPos.Y + spot.WorldPos.Z);
        spot.Problem = spot.Found ? string.Empty : "pose not ready";
    }

    /// <summary> The game's two upper arm bones: whatever hangs below one moves with that arm. </summary>
    private static readonly string[] UpperArmBones = ["j_ude_a_l", "j_ude_a_r"];

    /// <summary> True when a bone is one of the game's two upper arms or hangs below one. </summary>
    private static bool OnArm(PoseEditor editor, BoneRef bone)
    {
        if (!bone.Valid)
            return false;

        foreach (var name in UpperArmBones)
        {
            var arm = editor.Find(name);
            if (arm.Valid && arm.Partial == bone.Partial && (arm.Index == bone.Index || editor.IsDescendant(bone.Partial, bone.Index, arm.Index)))
                return true;
        }

        return false;
    }

    private static void ReadSocket(SocketState socket, PoseEditor? editor)
    {
        socket.Kept |= socket.Found;
        socket.Found = false;
        socket.NotOnBody = false;

        if (editor == null)
        {
            socket.Problem = "character not here";
            KeepOrForget(socket);
            return;
        }

        var name = socket.Setup.Bone;
        if (string.IsNullOrWhiteSpace(name))
        {
            socket.Problem = "no bone chosen";
            socket.Kept = false;
            KeepOrForget(socket);
            return;
        }

        var bone = editor.Find(name);
        if (!bone.Valid)
        {
            socket.NotOnBody = true;
            socket.Problem = "not on this body";
            KeepOrForget(socket);
            return;
        }

        if (!editor.TryGet(bone, out var rest))
        {
            socket.Problem = "pose not ready";
            KeepOrForget(socket);
            return;
        }

        socket.Kept = false;
        socket.HasIntoBody = false;
        socket.ChannelCount = 0;
        socket.ChannelRadius = 0f;
        socket.Rest = rest;
        socket.Bone = bone;
        socket.BoneWorld = editor.ToWorld(socket.Rest.Pos);
        socket.WorldRot = Quaternion.Normalize(editor.RootRotation * socket.Rest.Rot);

        var aim = rest.Pos;
        var half = FitRestHalf;
        var leads = Vector3.Zero;
        if (socket.Enter.MouthAim != Vector3.Zero)
            aim += socket.Enter.MouthAim;
        else if (OpeningOnSkin(socket, editor, out var opening, out var apart, out var canal))
            (aim, half, leads) = (opening, apart > 0f ? 0.5f * apart : half, canal - opening);
        socket.EdgeHalfWorld = half * editor.WorldPerModel;

        var offset = socket.Setup.Offset;
        if (offset != Vector3.Zero)
            aim += Vector3.Transform(offset, rest.Rot);
        socket.WorldPos = editor.ToWorld(aim);
        socket.CanalOff = leads == Vector3.Zero ? Vector3.Zero : editor.ToWorld(aim + leads) - socket.WorldPos;

        var parent = editor.ParentOf(bone);
        if (parent.Valid && editor.TryGet(parent, out var parentBone))
        {
            var into = editor.ToWorld(parentBone.Pos) - socket.BoneWorld;
            if (into.LengthSquared() > 1e-8f)
            {
                socket.WorldIntoBody = Vector3.Normalize(into);
                socket.HasIntoBody = true;
            }
        }

        ReadChannel(socket, editor, parent);
        socket.Found = true;
        socket.Problem = string.Empty;
    }

    /// <summary> How far from its bone the middle of an opening's edge may lie and still be believed, in the body's own space. </summary>
    internal const float OpeningFromBoneMost = 0.12f;

    /// <summary> Where a ready-made opening is on the skin now, in the body's own space: between its two edges.
    /// Its bone lies deeper inside, so aiming at the bone would miss the opening. </summary>
    private static bool OpeningOnSkin(SocketState socket, PoseEditor editor, out Vector3 opening, out float apart, out Vector3 canal)
    {
        (opening, apart, canal) = (default, 0f, default);
        if (socket.Owner.Surface is not { RimCount: > 0 } surface || !surface.TryRim(socket.Setup.Template, out var rim) || rim.Bones.Length is 0 or > 24 || rim.Count is 0 or > RimSkin.Most)
            return false;

        Span<Xform> bones = stackalloc Xform[rim.Bones.Length];
        for (var i = 0; i < bones.Length; i++)
        {
            var bone = editor.Find(rim.Bones[i]);
            if (!bone.Valid || !editor.TryGet(bone, out bones[i]))
                return false;
        }

        Span<Vector3> placed = stackalloc Vector3[rim.Count];
        rim.Place(bones, placed);
        apart = SurfaceMeasure.SidesApart(rim, placed, out var between);
        if (!(apart >= 0f))
            return false;

        opening = rim.HoleAt(placed, between);
        canal = rim.CanalAt(placed, between);
        if (!float.IsFinite(opening.X + opening.Y + opening.Z) || !float.IsFinite(canal.X + canal.Y + canal.Z))
            return false;

        return Vector3.Distance(opening, socket.Rest.Pos) <= OpeningFromBoneMost;
    }

    /// <summary> A socket not found now keeps where it was last seen while <see cref="SocketState.Kept"/>; one never seen has no way in and no way on inside. </summary>
    private static void KeepOrForget(SocketState socket)
    {
        if (socket.Kept)
            return;

        socket.HasIntoBody = false;
        socket.ChannelCount = 0;
        socket.ChannelRadius = 0f;
    }

    /// <summary> The middle line of a body of the game's own build, from the hips up to the head. </summary>
    private static readonly string[] TrunkBones = ["j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao"];

    /// <summary> How wide the tube inside a body is where nothing was measured, as shares of the trunk's length from the hips to the neck: in the neck and the head, and in the mouth. </summary>
    private const float TubeNeck = 0.10f, TubeMouth = 0.06f;

    /// <summary> How far the tube runs along the body's middle line from where it comes onto it, in trunk lengths: up from the hips, and down from the head. </summary>
    private const float TubeUp = 0.55f, TubeDown = 0.40f;

    /// <summary> The way on inside the body from a socket, as a tube: from the opening by the bones it hangs on, as far as they lead on into the body and toward its middle line. </summary>
    private static void ReadChannel(SocketState socket, PoseEditor editor, BoneRef parent)
    {
        Span<Vector3> trunk = stackalloc Vector3[TrunkBones.Length];
        var bones = 0;
        var neck = -1;
        for (var i = 0; i < TrunkBones.Length; i++)
        {
            var bone = editor.Find(TrunkBones[i]);
            if (!bone.Valid || !editor.TryGet(bone, out var here))
                continue;

            var at = editor.ToWorld(here.Pos);
            if (!float.IsFinite(at.X + at.Y + at.Z))
                continue;

            if (TrunkBones[i] == "j_kubi")
                neck = bones;
            trunk[bones++] = at;
        }

        if (bones < 3 || neck < 2)
            return;

        Span<float> trunkAlong = stackalloc float[TrunkBones.Length];
        trunkAlong[0] = 0f;
        for (var i = 1; i < bones; i++)
            trunkAlong[i] = trunkAlong[i - 1] + Vector3.Distance(trunk[i - 1], trunk[i]);
        var trunkLength = trunkAlong[neck];
        if (!(trunkLength > 1e-4f))
            return;

        var count = 0;
        var last = socket.WorldPos;
        if (!float.IsFinite(last.X + last.Y + last.Z))
            return;

        Span<float> leadAlong = stackalloc float[SocketState.MaxChannel];
        socket.ChannelWorld[count++] = last;
        leadAlong[0] = 0f;
        var lastFar = FromMiddleLine(last, trunk[..bones], out _, out _);
        for (var guard = 0; guard < 4 && parent.Valid && editor.TryGet(parent, out var above); guard++)
        {
            var higher = editor.ParentOf(parent);
            if (!higher.Valid)
                break;

            var at = editor.ToWorld(above.Pos);
            var onLine = false;
            for (var i = 0; i < bones && !onLine; i++)
                onLine = Vector3.DistanceSquared(at, trunk[i]) < 1e-4f;
            if (onLine || !float.IsFinite(at.X + at.Y + at.Z))
                break;

            if (socket.Enter.MouthAim != Vector3.Zero)
                at = editor.ToWorld(above.Pos + socket.Enter.MouthAim);

            var step = at - last;
            var far = step.Length();
            if (far > 1e-3f)
            {
                var atFar = FromMiddleLine(at, trunk[..bones], out _, out _);
                var share = DeformMath.SmoothStep(0f, 0.3f, (lastFar - atFar) / far);
                if (socket.HasIntoBody)
                    share *= DeformMath.SmoothStep(0.3f, 0.7f, Vector3.Dot(step, socket.WorldIntoBody) / far);
                if (share > 0f)
                {
                    last += step * share;
                    lastFar = FromMiddleLine(last, trunk[..bones], out _, out _);
                    leadAlong[count] = leadAlong[count - 1] + far * share;
                    socket.ChannelWorld[count++] = last;
                }
            }

            parent = higher;
        }

        var nearest = 0;
        var nearestDistance = float.MaxValue;
        for (var i = 0; i < bones; i++)
        {
            var distance = Vector3.DistanceSquared(trunk[i], last);
            if (distance < nearestDistance)
                (nearest, nearestDistance) = (i, distance);
        }

        socket.ChannelRadius = Vector3.Distance(trunk[0], trunk[neck]) * (nearest >= neck ? 0.12f : 0.22f);

        var head = nearest >= neck;
        var wide = Measured(socket.Owner, TrunkGuess, thighs: false) * editor.WorldPerModel;
        var neckWide = TubeNeck * trunkLength * (head ? 1f + ThroatRoom * Math.Clamp(socket.Enter.Bulge, 0f, CharacterSetup.MaxBulgeSize) : 1f);
        Span<float> trunkWide = stackalloc float[TrunkBones.Length];
        for (var i = 0; i < bones; i++)
            trunkWide[i] = head || i >= neck ? neckWide : wide;

        var lead = count;
        FromMiddleLine(last, trunk[..bones], out var piece, out var along);
        var joined = trunkAlong[piece] + (trunkAlong[piece + 1] - trunkAlong[piece]) * along;
        var joinedAt = Vector3.Lerp(trunk[piece], trunk[piece + 1], along);
        var joinedWide = trunkWide[piece] + (trunkWide[piece + 1] - trunkWide[piece]) * along;
        var toLine = Vector3.Distance(joinedAt, last);
        if (toLine > 1e-3f)
        {
            leadAlong[count] = leadAlong[count - 1] + toLine;
            socket.ChannelWorld[count++] = last = joinedAt;
            lead = count;
        }

        var opening = head ? TubeMouth * trunkLength : joinedWide;
        var leadLength = leadAlong[lead - 1];
        for (var i = 0; i < lead; i++)
            socket.ChannelWidth[i] = leadLength > 1e-5f ? opening + (joinedWide - opening) * (leadAlong[i] / leadLength) : joinedWide;

        var up = nearest < bones - 1 - nearest;
        var end = up ? MathF.Min(joined + TubeUp * trunkLength, trunkAlong[neck]) : MathF.Max(joined - TubeDown * trunkLength, 0f);
        for (var i = up ? piece + 1 : piece; i >= 0 && i < bones && count < SocketState.MaxChannel - 1; i += up ? 1 : -1)
        {
            if (up ? trunkAlong[i] >= end : trunkAlong[i] <= end)
                break;

            if (Vector3.DistanceSquared(trunk[i], last) > 1e-6f)
            {
                socket.ChannelWidth[count] = trunkWide[i];
                socket.ChannelWorld[count++] = last = trunk[i];
            }
        }

        for (var i = 0; i + 1 < bones; i++)
        {
            if (end < trunkAlong[i] || end > trunkAlong[i + 1] || !(trunkAlong[i + 1] - trunkAlong[i] > 1e-6f))
                continue;

            var f = (end - trunkAlong[i]) / (trunkAlong[i + 1] - trunkAlong[i]);
            var endAt = Vector3.Lerp(trunk[i], trunk[i + 1], f);
            if (Vector3.DistanceSquared(endAt, last) > 1e-6f)
            {
                socket.ChannelWidth[count] = trunkWide[i] + (trunkWide[i + 1] - trunkWide[i]) * f;
                socket.ChannelWorld[count++] = endAt;
            }

            break;
        }

        socket.ChannelCount = count >= 2 ? count : 0;
    }

    /// <summary> How far a point is from a body's middle line, on which of its pieces the nearest place lies, and how far along that piece (0 to 1). </summary>
    private static float FromMiddleLine(Vector3 point, ReadOnlySpan<Vector3> line, out int piece, out float along)
    {
        (piece, along) = (0, 0f);
        var best = float.MaxValue;
        for (var i = 0; i + 1 < line.Length; i++)
        {
            var ab = line[i + 1] - line[i];
            var lengthSquared = ab.LengthSquared();
            var f = lengthSquared > 1e-12f ? Math.Clamp(Vector3.Dot(point - line[i], ab) / lengthSquared, 0f, 1f) : 0f;
            var gap = Vector3.DistanceSquared(point, line[i] + ab * f);
            if (gap < best)
                (best, piece, along) = (gap, i, f);
        }

        return MathF.Sqrt(best);
    }

    private static void DropStaleTargets(List<Member> members)
    {
        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
            {
                // A glide out of a socket whose body left ends here, and nothing waits for one that is gone.
                if (plug.SwapFrom is { } leaving && (!Contains(members, leaving.Owner) || !leaving.Owner.Sockets.Contains(leaving)))
                    EndGlide(plug);
                if (plug.SwapTo is { } waits && (!Contains(members, waits.Owner) || !waits.Owner.Sockets.Contains(waits)))
                    (plug.SwapTo, plug.SwapWaited) = (null, 0f);

                var target = plug.Target;
                if (target == null)
                    continue;

                if (!Contains(members, target.Owner) || !target.Owner.Sockets.Contains(target))
                {
                    plug.Target = null;
                    (plug.RoomIn, plug.RoomSkin) = (null, 0f);
                    plug.SpringValid = false;
                    plug.Unseen = false;
                    plug.UnseenFor = 0f;
                    ForgetSwap(plug);
                }
            }

            foreach (var plug in member.Plugs)
            {
                if (plug.LastTarget is { } last && (!Contains(members, last.Owner) || !last.Owner.Sockets.Contains(last)))
                    plug.LastTarget = null;
                for (var i = plug.WaitCount - 1; i >= 0; i--)
                {
                    var socket = plug.Waits[i].Socket;
                    if (!Contains(members, socket.Owner) || !socket.Owner.Sockets.Contains(socket))
                        plug.Waits[i] = plug.Waits[--plug.WaitCount];
                }

                if (plug.Candidate is { } candidate && (!Contains(members, candidate.Owner) || !candidate.Owner.Sockets.Contains(candidate)))
                    plug.Candidate = null;
            }

            foreach (var hand in member.Hands)
            {
                var partner = hand.Partner;
                if (partner != null && (!Contains(members, partner.Owner) || !partner.Owner.Hands.Contains(partner)))
                {
                    hand.Partner = null;
                    hand.Weight = hand.WeightVelocity = 0f;
                }

                var spot = hand.Spot;
                if (spot != null && (!Contains(members, spot.Owner) || !spot.Owner.Spots.Contains(spot)))
                {
                    hand.Spot = null;
                    hand.Weight = hand.WeightVelocity = 0f;
                }

                var owner = hand.PinOwner;
                if (owner != null && (!Contains(members, owner.Owner) || !owner.Owner.Spots.Contains(owner)))
                    hand.PinOwner = null;

                if (hand.Act is { } act && act.World == null && (!Contains(members, act.Target) || !act.Target.Spots.Contains(act.Spot)))
                {
                    hand.Act = null;
                    hand.Weight = hand.WeightVelocity = 0f;
                }

                if (hand.Asked is { } ask && ask.World == null && (!Contains(members, ask.Target) || !ask.Target.Spots.Contains(ask.Spot)))
                    hand.Asked = null;

                if (hand.ResumeHand is { } resume && (!Contains(members, resume.Owner) || !resume.Owner.Hands.Contains(resume)))
                    hand.ResumeHand = null;
                if (hand.ResumeSpot is { } place && (!Contains(members, place.Owner) || !place.Owner.Spots.Contains(place)))
                    hand.ResumeSpot = null;
            }
        }
    }

    private static PlugSettings SettingsFor(PlugState plug)
    {
        var setup = plug.Setup;
        return new PlugSettings
        {
            TipLength = setup.TipLength,
            RangeFactor = setup.Reach,
            MaxAngleDegrees = setup.MaxAngle,
            MaxStretch = 1f + (MathF.Max(setup.MaxStretch, 1f) - 1f) * plug.InsideMemory,
            MaxBendDegrees = setup.MaxBend,
        };
    }

    /// <summary> The socket as the plug's character sees it, in that character's model space. </summary>
    private static SocketTarget TargetFor(PlugState plug, SocketState socket, Vector3 positionModel, bool inside = false)
    {
        var editor = plug.Owner.Editor!;
        var target = new SocketTarget { Pos = positionModel };

        var size = socket.Owner.Editor is { Ready: true } bodyEditor ? bodyEditor.WorldPerModel : 1f;
        target.Opening = SocketOpening * size / MathF.Max(editor.WorldPerModel, 1e-4f);
        target.NarrowSoon = InThroat(socket);
        if (socket.Enter.MouthSqueeze < 1f && socket.Enter.MouthAlong >= 0f && ReferenceEquals(socket.Enter.Plug, plug))
            (target.Squeeze, target.SqueezeAt) = (socket.Enter.MouthSqueeze, socket.Enter.MouthAlong / MathF.Max(editor.WorldPerModel, 1e-4f));
        else if (TightAt(plug, socket) is > 0f and var edge && Tightness(plug, socket) is > 0f and var tight)
            (target.Squeeze, target.SqueezeAt) = (1f - BreakSqueeze * tight, edge);

        var way = socket.Setup.WayIn;

        if (ReferenceEquals(socket, plug.Target))
        {
            target.WasIn = Math.Clamp(plug.DepthFraction * plug.Weight, 0f, 1f);
            target.Held = HeldIn(plug);
        }

        if (inside && way != WayIn.Straight && socket.Setup.Kind == SocketKind.Hole && socket.ChannelCount > 0)
        {
            var unit = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
            for (var i = 0; i < socket.ChannelCount; i++)
            {
                plug.Channel[i] = editor.ToModel(socket.ChannelWorld[i]);
                plug.ChannelWidth[i] = socket.ChannelWidth[i] * unit;
            }

            (target.Channel, target.ChannelWidth, target.ChannelCount) = (plug.Channel, plug.ChannelWidth, socket.ChannelCount);
            target.InsideRadius = socket.ChannelRadius / MathF.Max(editor.WorldPerModel, 1e-4f);
        }

        var axis = way.Axis();
        if (axis != Vector3.Zero)
        {
            var world = Vector3.Transform(axis, socket.WorldRot);
            target.Inward = target.Accept = editor.DirectionToModel(world);
            target.HasInward = target.HasAccept = true;
        }
        else if (way == WayIn.IntoBody && socket.HasIntoBody)
        {
            target.Inward = target.Accept = editor.DirectionToModel(socket.WorldIntoBody);
            target.HasInward = target.HasAccept = true;
        }
        else if (way == WayIn.Auto && socket.HasIntoBody)
        {
            var into = editor.DirectionToModel(socket.WorldIntoBody);
            target.Accept = into;
            target.HasAccept = true;

            var toSocket = positionModel - plug.Rest[0].Pos;
            if (toSocket.LengthSquared() > 1e-10f)
            {
                var approach = Vector3.Normalize(toSocket);
                var agree = DeformMath.SmoothStep(AutoInwardFrom, AutoInwardFull, Vector3.Dot(approach, into));
                var blend = approach + into;
                var halfway = blend.LengthSquared() > 1e-6f ? Vector3.Normalize(blend) : approach;
                var mixed = Vector3.Lerp(approach, halfway, agree);
                target.Inward = mixed.LengthSquared() > 1e-6f ? Vector3.Normalize(mixed) : approach;
                target.HasInward = true;
            }
        }

        return target;
    }

    /// <summary> How much a plug is held in its socket, 0 to 1: it was in a moment ago, at any depth, and shows. </summary>
    private static float HeldIn(PlugState plug) => plug.Target == null ? 0f : plug.InsideMemory * DeformMath.SmoothStep(0.05f, 0.4f, plug.Weight);

    /// <summary> How far a plug's skin lies from its bones' line where those are of scale 1, in its body's own measure. </summary>
    private static float SkinRadius(PlugState plug)
    {
        var n = plug.Count;
        if (n < 2)
            return 0f;

        var length = 0f;
        for (var i = 0; i + 1 < n; i++)
            length += Vector3.Distance(plug.Rest[i].Pos, plug.Rest[i + 1].Pos);
        length += Vector3.Distance(plug.Rest[n - 1].Pos, plug.Rest[n - 2].Pos) * MathF.Max(plug.Setup.TipLength, 0f);
        var usual = MathF.Max(ShaftRadiusUsual, ShaftRadiusShare * length);
        var surface = plug.Owner.Surface;
        if (surface == null || plug.Names.Length == 0)
            return usual;

        Span<float> measures = stackalloc float[PlugSolver.MaxBones];
        var count = Math.Min(n, plug.Names.Length);
        for (var i = 0; i < count; i++)
        {
            var name = plug.Names[i];
            measures[i] = surface.TryShaftAcross(name, out var half) ? half : surface.TryShaft(name, out var round) ? round : usual;
        }

        measures[..count].Sort();
        var middle = count % 2 == 1 ? measures[count / 2] : 0.5f * (measures[count / 2 - 1] + measures[count / 2]);
        var radius = MathF.Min(measures[count - 1], middle * ShaftMiddleMost);
        return float.IsFinite(radius) && radius > 0f ? radius : usual;
    }

    /// <summary> How long a penis plug in a socket keeps it after its body is measured to show no erect penis, in seconds. </summary>
    internal const float HiddenGrace = 3f;

    /// <summary> A penis plug whose body was measured and shows no erect penis on any of its models (BodySurface.ShaftHidden). </summary>
    private static bool Undrawn(PlugState plug)
        => plug.Setup.Template == PartTemplates.Plug && plug.Owner.Surface is { ShaftHidden: true };

    private void UpdatePlug(PlugState plug, List<Member> members, bool enabled, float blendTime, float dt)
    {
        var owner = plug.Owner;
        if (plug.SinceLetGo < float.MaxValue)
            plug.SinceLetGo += dt;

        plug.Leaving = false;
        if (KeepUnseen(plug, enabled, blendTime, dt))
            return;

        var hidden = Undrawn(plug);
        plug.HiddenFor = hidden && plug.Target != null ? plug.HiddenFor + dt : 0f;
        var undrawn = hidden && (plug.Target == null || plug.HiddenFor >= HiddenGrace);
        if (undrawn != plug.UndrawnSaid)
        {
            plug.UndrawnSaid = undrawn;
            Note?.Invoke(undrawn
                ? $"{owner.Label} \"{plug.Setup.Name}\": no erect penis is shown on the body, so it takes no part until one is"
                : $"{owner.Label} \"{plug.Setup.Name}\": an erect penis is shown on the body again");
        }

        var want = enabled && AllowAdult && owner.TakesPart && plug.Setup.Enabled && plug.Found && owner.Ready && !undrawn;
        var settings = SettingsFor(plug);
        var rest = plug.Rest.AsSpan(0, plug.Count);

        SocketState? best = null;
        var bestDistance = float.MaxValue;
        var currentDistance = float.MaxValue;
        var currentStillNear = false;
        var currentClose = false;
        var held = HeldIn(plug);
        freeSkips.Clear();
        plug.Nearest = null;
        plug.NearestDistance = float.MaxValue;

        SocketState? picked = null;
        SocketState? beside = null;
        var besideDistance = float.MaxValue;
        var besideEngage = 0f;
        BeginReach(plug, dt);
        if (want && scratch.MeasureChain(rest, settings))
        {
            var metresPerUnit = owner.Editor!.WorldPerModel;
            foreach (var other in members)
            {
                if (ReferenceEquals(other, owner) || !other.Ready || !other.TakesPart)
                    continue;

                if (!MayLink(owner, other))
                {
                    if (other.Sockets.Count > 0 && other.Editor is { } far && owner.Editor is { } near
                        && Vector3.Distance(far.RootPosition, near.RootPosition) < 2f && plug.NotLinkedSaid.Add(other.Label))
                        Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" takes no socket of {other.Label}: \"Who my hands and parts work with\" (Settings, General) leaves them out");
                    continue;
                }

                var opening = SocketOpening * other.Editor!.WorldPerModel / MathF.Max(metresPerUnit, 1e-4f);
                foreach (var socket in other.Sockets)
                {
                    if (!socket.Setup.Enabled || !socket.Found)
                        continue;

                    var at = owner.Editor!.ToModel(socket.WorldPos);
                    if (!ReferenceEquals(socket, plug.Target) && !ReferenceEquals(socket, plug.Candidate) && scratch.OutOfSight(at, opening, settings, out var far))
                    {
                        if (far * metresPerUnit < plug.NearestDistance)
                        {
                            plug.Nearest = socket;
                            plug.NearestDistance = far * metresPerUnit;
                            plug.NearestAngle = scratch.AngleTo(at);
                            plug.ReachWorld = settings.RangeFactor * scratch.Length * metresPerUnit;
                        }

                        continue;
                    }

                    var target = TargetFor(plug, socket, at);
                    if (!scratch.AssessSocket(rest, target, settings))
                        continue;

                    if (scratch.Distance * metresPerUnit < plug.NearestDistance)
                    {
                        plug.Nearest = socket;
                        plug.NearestDistance = scratch.Distance * metresPerUnit;
                        plug.NearestAngle = scratch.AngleDegrees;
                        plug.ReachWorld = settings.RangeFactor * scratch.Length * metresPerUnit;
                    }

                    if (KeptOutOf(plug, socket))
                    {
                        // Kept out of this body: it takes none of its sockets, and lies beside the one it was in or would take.
                        var keeps = (ReferenceEquals(socket, plug.Target) || ReferenceEquals(socket, plug.OutOf) || (ReferenceEquals(socket, plug.OutLast) && plug.OutWeight > 0f))
                                    && scratch.Distance <= settings.RangeFactor * scratch.Length * StayFactor;
                        if (scratch.Engage > 0f || keeps)
                        {
                            if (scratch.Engage >= PickTake || keeps)
                                Saw(plug, socket);
                            if (!freeSkips.Contains(other))
                                freeSkips.Add(other);

                            // The one it lies beside stays the one, however the strokes move the two: only without it the nearest counts.
                            var weighed = ReferenceEquals(socket, plug.OutLast) ? -1f : keeps ? scratch.Distance * 0.5f : scratch.Distance;
                            if (weighed < besideDistance)
                                (beside, besideDistance, besideEngage) = (socket, weighed, keeps ? 1f : scratch.Engage);
                        }

                        continue;
                    }

                    if (owner.Everyday && !IsPicked(plug, socket))
                        continue;

                    if (ReferenceEquals(socket, plug.Target)
                        && scratch.Distance <= settings.RangeFactor * scratch.Length * StayFactor
                        && (scratch.AngleDegrees <= settings.MaxAngleDegrees * 1.15f || held > 0.5f))
                        currentStillNear = true;

                    if (ReferenceEquals(socket, plug.Target) && scratch.Distance <= settings.RangeFactor * scratch.Length * StayFactor * 2f)
                        currentClose = true;

                    if ((scratch.Engage > 0f || scratch.Through > 0f || ReferenceEquals(socket, plug.Target) || ReferenceEquals(socket, plug.Candidate))
                        && !freeSkips.Contains(other))
                        freeSkips.Add(other);

                    if (scratch.Engage <= 0f)
                        continue;

                    picked = NoteReach(plug, socket, scratch.Engage, picked);
                    if (ReferenceEquals(socket, plug.Target))
                        currentDistance = scratch.Distance;

                    if (scratch.Distance < bestDistance)
                    {
                        best = socket;
                        bestDistance = scratch.Distance;
                    }
                }
            }

            if (plug.Target != null && !ReferenceEquals(best, plug.Target) && currentDistance < float.MaxValue && bestDistance > currentDistance * 0.85f)
                best = plug.Target;

            if (best == null && currentStillNear)
                best = plug.Target;

            best = PickNow(plug, picked, best);
        }

        (plug.OutOf, plug.OutEngage) = (beside, besideEngage);
        if (plug.Target == null && want)
        {
            var waited = Wait(plug, best, dt);
            if (best != null && waited < TakeAfter && !(ReferenceEquals(best, plug.LastTarget) && plug.SinceLetGo < RetakeWithin))
                best = null;
        }
        else
        {
            plug.WaitCount = 0;
            plug.Candidate = null;
        }

        // Over to a picked socket near the one it is in: at the far end of a stroke, by a glide.
        best = Swap(plug, best, dt);

        var waiting = false;
        if (best == null && plug.Target != null && currentClose)
        {
            plug.AwayFor += dt;
            waiting = plug.AwayFor < LeaveAfter;
        }
        else
        {
            plug.AwayFor = 0f;
        }

        if (!ReferenceEquals(plug.Target, best) && !waiting && (plug.Weight <= LetGoAt(plug) || plug.Target == null))
        {
            if (best != null)
                Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" -> {best.Owner.Label} \"{best.Setup.Name}\"{(ReferenceEquals(best, plug.LastTarget) && plug.SinceLetGo < RetakeWithin ? $" again, {plug.SinceLetGo:0.00} s after it let go" : string.Empty)}");
            else if (plug.Target != null)
                Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" let go of {plug.Target.Owner.Label} \"{plug.Target.Setup.Name}\"");

            Take(plug, best);
            settings = SettingsFor(plug);
        }

        plug.Leaving = plug.Target != null && !waiting && !ReferenceEquals(best?.Owner, plug.Target.Owner);
        UpdateFree(plug, members, freeSkips, want, dt);
        StepOutside(plug, rest, settings, blendTime, dt);

        var active = plug.Target;
        var solved = false;
        if (active != null && plug.Found && owner.Ready && active.Found && active.Owner.Ready)
        {
            settings.SkinRadius = SkinRadius(plug);
            if (plug.SwapFrom != null && plug.SwapShare >= 1f)
                EndGlide(plug);
            else if (plug.SwapFrom != null)
                SolveLeaving(plug, rest, settings, dt);

            var exact = owner.Editor!.ToModel(active.WorldPos);
            var aim = SoftenedAim(plug, exact, dt);
            solved = SolveInside(plug, active, rest, TargetFor(plug, active, aim, inside: true), settings, dt);
        }

        var solver = plug.Solver;
        solver.EaseThin(solved, dt);
        var engage = solved ? solver.Engage : 0f;
        var desired = want && solved && ReferenceEquals(active, best) ? engage : 0f;

        blendTime = PickBlend(plug, best, desired, blendTime);
        if (solved)
            plug.Weight = DeformMath.Ease(plug.Weight, desired, ref plug.WeightVelocity, dt, blendTime);
        else
            plug.Weight = plug.WeightVelocity = 0f;
        plug.Solved = solved;

        if (active == null || !solved)
        {
            EndGlide(plug);
            plug.DepthFraction = plug.Depth = 0f;
            plug.ThinNoted = 1f;
            plug.InsideMemory = MathF.Max(0f, plug.InsideMemory - dt / 0.6f);
            if (plug.FreeShown || (plug.OutWeight > 0f && plug.OutSolved))
                WriteChain(plug, 0f);
            return;
        }

        var depthFraction = ShareOfFull(active, solver);

        plug.InsideMemory = solver.Depth > 0f ? 1f : MathF.Max(0f, plug.InsideMemory - dt / 0.6f);
        plug.ToFull = depthFraction;

        if (plug.Weight > 0f || plug.FreeShown || plug.OutWeight > 0f)
            WriteChain(plug, plug.Weight);
        NoteThin(plug, active);

        // While it glides each of the two has as much of it as the glide shows there.
        var shown = Glided(plug);
        var amount = (active.Setup.Kind == SocketKind.Ring
            ? DeformMath.SmoothStep(0f, 0.08f * solver.Length, solver.Depth) * plug.Weight
            : depthFraction * plug.Weight) * shown;
        if (amount > active.Amount)
        {
            active.Amount = amount;
            active.Girth = solver.Girth;
            active.Occupant = plug;
        }

        if (plug.SwapFrom is { } leaving && plug.FromFull * plug.Weight * (1f - shown) > leaving.Amount)
            (leaving.Amount, leaving.Girth, leaving.Occupant) = (plug.FromFull * plug.Weight * (1f - shown), plug.SwapSolver.Girth, plug);

        Status(plug, active, depthFraction);

        var deep = solver.Depth * owner.Editor!.WorldPerModel;
        Loosen(plug, dt);
        if (plug.BreakIn != null)
            BreakingIn(plug, active, deep, dt);
        FollowStroke(plug, active, deep, dt);
        if (plug.SwapFrom != null)
            plug.SwapShare = MathF.Min(1f, plug.SwapShare + (float.IsFinite(dt) ? MathF.Max(dt, 0f) : 0f) / MathF.Max(plug.SwapFor, 1e-3f));
    }

    /// <summary> Says in the log that a plug is made thinner inside a body too narrow for it, again each time it gets a tenth thinner. </summary>
    private void NoteThin(PlugState plug, SocketState socket)
    {
        if (plug.Weight <= 0f)
            plug.ThinNoted = 1f;
        if (!plug.ThinnedNow || plug.Weight < 0.9f || plug.Solver.Thin > plug.ThinNoted - 0.1f)
            return;

        plug.ThinNoted = plug.Solver.Thin;
        Note?.Invoke($"{plug.Owner.Label} \"{plug.Setup.Name}\": inside {socket.Owner.Label} \"{socket.Setup.Name}\" there is less room than it is thick, so it is shown {plug.Solver.Thin * 100f:F0} % as thick at its thinnest");
    }

    /// <summary> For the window and the overlay: how the plug is in its socket this frame, as solved and written. </summary>
    private static void Status(PlugState plug, SocketState active, float depthFraction)
    {
        var solver = plug.Solver;
        var editor = plug.Owner.Editor!;
        var metres = editor.WorldPerModel;
        plug.Length = solver.Length * metres;
        plug.Distance = solver.Distance * metres;
        plug.Depth = solver.Depth * metres;
        plug.DepthFraction = depthFraction;
        plug.Stretch = solver.Stretch;
        plug.BendLimited = solver.BendLimited;
        (plug.Room, plug.Short, plug.Thin) = (solver.Room * metres, solver.Short, solver.Thin);

        // Gliding over, what it tells goes from the socket it leaves to the one it goes into as the glide shows, so nothing of it jumps.
        var shown = Glided(plug);
        var from = shown < 1f ? plug.SwapFrom : null;
        var left = plug.SwapSolver;
        if (from != null)
            (plug.Depth, plug.DepthFraction) = (plug.FromDepth + (plug.Depth - plug.FromDepth) * shown, plug.FromFull + (depthFraction - plug.FromFull) * shown);
        for (var k = 0; k < PlugSolver.PathPoints; k++)
            plug.PathWorld[k] = editor.ToWorld(from != null ? Vector3.Lerp(left.Path[k], solver.Path[k], shown) : solver.Path[k]);
        var hold = HoldInTube(plug, plug.Weight);
        var holdLeft = from != null ? HoldInTube(plug, plug.Weight, left) : 0f;
        for (var i = 0; i <= plug.Count; i++)
        {
            var at = solver.Held(i, Blended(plug, i, plug.Weight), hold);
            if (from != null)
                at = Vector3.Lerp(left.Held(i, Blended(plug, i, plug.Weight, left), holdLeft), at, shown);
            plug.ChainWorld[i] = editor.ToWorld(at);
        }

        var inward = active.HasIntoBody ? active.WorldIntoBody : Vector3.Normalize(active.WorldPos - editor.ToWorld(plug.Rest[0].Pos));
        plug.SocketWorld = active.WorldPos;
        plug.InwardWorld = inward;
        if (from == null)
            return;

        var was = from.HasIntoBody ? from.WorldIntoBody : Vector3.Normalize(from.WorldPos - editor.ToWorld(plug.Rest[0].Pos));
        var between = Vector3.Lerp(was, inward, shown);
        plug.SocketWorld = Vector3.Lerp(from.WorldPos, active.WorldPos, shown);
        plug.InwardWorld = between.LengthSquared() > 1e-8f ? Vector3.Normalize(between) : inward;
    }

    /// <summary> One step of waiting for sockets that came into reach (see <see cref="PlugState.Waits"/>). </summary>
    private static float Wait(PlugState plug, SocketState? best, float dt)
    {
        var waited = 0f;
        var found = false;
        for (var i = plug.WaitCount - 1; i >= 0; i--)
        {
            ref var wait = ref plug.Waits[i];
            if (ReferenceEquals(wait.Socket, best))
            {
                (wait.For, wait.Gap) = (wait.For + dt, 0f);
                (waited, found) = (wait.For, true);
                continue;
            }

            wait.Gap += dt;
            if (wait.Gap > CandidateGapMost)
                plug.Waits[i] = plug.Waits[--plug.WaitCount];
        }

        if (best != null && !found)
        {
            var slot = plug.WaitCount;
            if (slot == plug.Waits.Length)
            {
                slot = 0;
                for (var i = 1; i < plug.WaitCount; i++)
                {
                    if (plug.Waits[i].Gap > plug.Waits[slot].Gap)
                        slot = i;
                }
            }
            else
            {
                plug.WaitCount++;
            }

            plug.Waits[slot] = (best, 0f, 0f);
        }

        plug.Candidate = best;
        if (best == null)
        {
            var longest = -1f;
            for (var i = 0; i < plug.WaitCount; i++)
            {
                if (plug.Waits[i].For > longest)
                    (longest, plug.Candidate) = (plug.Waits[i].For, plug.Waits[i].Socket);
            }
        }

        return waited;
    }

    /// <summary> Takes a socket, or none, from nothing: at no strength yet, not in yet. </summary>
    private static void Take(PlugState plug, SocketState? socket)
    {
        // Let go of on its way over to another, picked one, it is not taken again at once.
        if (plug.Target != null && !ReferenceEquals(plug.Target, socket) && !(socket == null && (plug.Changing || PickedElsewhere(plug, plug.Target))))
            (plug.LastTarget, plug.SinceLetGo) = (plug.Target, 0f);

        if (socket == null)
            ForgetReach(plug);

        ForgetSwap(plug);
        plug.Target = socket;
        (plug.RoomIn, plug.RoomSkin) = (null, 0f);
        plug.SpringValid = false;
        plug.InsideMemory = 0f;
        plug.AwayFor = 0f;
        plug.Weight = plug.WeightVelocity = 0f;
        plug.Unseen = false;
        plug.UnseenFor = 0f;
    }

    /// <summary> It or its socket is not drawn for a moment, as while the game makes a body anew: it keeps its socket, as far in as it was, for <see cref="PlugAwayGrace"/> seconds,
    /// so it never pokes out meanwhile. True while it does, and nothing else is to be done for it this frame. </summary>
    private bool KeepUnseen(PlugState plug, bool enabled, float blendTime, float dt)
    {
        var owner = plug.Owner;
        var target = plug.Target;
        var ownAway = !owner.Ready || (!plug.Found && plug.Missing);
        var away = target != null && (ownAway || !target.Owner.Ready || !target.Found);
        var allowed = target != null && enabled && AllowAdult && owner.TakesPart && plug.Setup.Enabled
                      && target.Setup.Enabled && target.Owner.TakesPart && MayLink(owner, target.Owner);
        if (!away || !allowed)
        {
            if (plug.Unseen && target != null && allowed)
                Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" is still in {target.Owner.Label} \"{target.Setup.Name}\", both drawn again after {plug.UnseenFor * 1000f:F0} ms");
            plug.Unseen = false;
            plug.UnseenFor = 0f;
            return false;
        }

        // Drawn anew halfway over, it is in the one it glided into, and waits for nothing.
        EndGlide(plug);
        (plug.SwapTo, plug.SwapWaited) = (null, 0f);

        var who = ownAway ? owner.Label : target!.Owner.Label;
        plug.UnseenFor += dt;
        var drawn = !ownAway && owner.Editor is { } && (target!.Found || target.Kept);
        var leaving = plug.UnseenFor > PlugAwayGrace;
        if (leaving && (!drawn || plug.Weight <= 0.02f))
        {
            Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" let go of {target!.Owner.Label} \"{target.Setup.Name}\": {who} not drawn for {MathF.Min(plug.UnseenFor, 9.9f):0.0} s");
            Take(plug, null);
            return false;
        }

        if (!plug.Unseen)
            Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" stays in {target!.Owner.Label} \"{target.Setup.Name}\" while {who} is drawn anew");
        plug.Unseen = true;
        if (leaving)
            plug.Weight = DeformMath.Ease(plug.Weight, 0f, ref plug.WeightVelocity, dt, blendTime);
        else
            plug.WeightVelocity = 0f;
        plug.AwayFor = 0f;
        plug.FreeShown = false;
        plug.WaitCount = 0;
        plug.Candidate = null;
        plug.Nearest = null;

        if (!drawn || owner.Editor is not { } editor)
        {
            plug.Solved = false;
            plug.FreeValid = false;
            return true;
        }

        var aim = editor.ToModel(target!.WorldPos);
        (plug.SpringPos, plug.SpringVel, plug.SpringValid) = (aim, Vector3.Zero, true);
        var settings = SettingsFor(plug);
        settings.SkinRadius = SkinRadius(plug);
        var solved = SolveInside(plug, target, plug.Rest.AsSpan(0, plug.Count), TargetFor(plug, target, aim, inside: true), settings, dt);
        plug.Solver.EaseThin(solved, dt);
        plug.Solved = solved;
        if (!solved)
            return true;

        if (plug.Weight > 0f)
            WriteChain(plug, plug.Weight);

        Status(plug, target, ShareOfFull(target, plug.Solver));
        return true;
    }

    private static Vector3 RestTip(PlugState plug)
    {
        var n = plug.Count;
        var last = plug.Rest[n - 1].Pos - plug.Rest[n - 2].Pos;
        return plug.Rest[n - 1].Pos + last * MathF.Max(plug.Setup.TipLength, 0f);
    }

    /// <summary> Where the plug aims. </summary>
    private static Vector3 SoftenedAim(PlugState plug, Vector3 exact, float dt)
        => Sprung(plug, exact, dt, ref plug.SpringPos, ref plug.SpringVel, ref plug.SpringValid, plug.Solver.Length, plug.DepthFraction);

    /// <summary> Where a plug aims with its softness, by a spring of its own: that of the socket it is in, or of the one it glides out of. </summary>
    private static Vector3 Sprung(PlugState plug, Vector3 exact, float dt, ref Vector3 pos, ref Vector3 velocity, ref bool valid, float length, float full)
    {
        var softness = Math.Clamp(plug.Setup.Softness, 0f, 1f);
        length = MathF.Max(length, 1e-3f);

        if (softness <= 0.001f || !valid || Vector3.Distance(pos, exact) > 2f * length)
        {
            pos = exact;
            velocity = Vector3.Zero;
            valid = true;
            return exact;
        }

        var frequency = 60f + (12f - 60f) * softness;
        var damping = 1f + (0.55f - 1f) * softness;
        DeformMath.Spring(ref pos, ref velocity, exact, frequency, damping, dt);
        if (!float.IsFinite(pos.X + pos.Y + pos.Z))
        {
            pos = exact;
            velocity = Vector3.Zero;
        }

        var free = 1f - DeformMath.SmoothStep(0f, 0.15f, full);
        return Vector3.Lerp(exact, pos, free);
    }

    /// <summary> Bends the chain: from where it is when nothing holds it (the animation, or the free chain where that shows) toward where its socket has it, by <paramref name="weight"/>.
    /// Gliding over to another socket, it goes from how it is in the one it leaves to how it is in that one, as the glide shows. </summary>
    private static void WriteChain(PlugState plug, float weight)
    {
        var editor = plug.Owner.Editor!;
        var solver = plug.Solver;
        var shown = Glided(plug);
        var left = shown < 1f ? plug.SwapSolver : null;
        var hold = weight > 0f ? HoldInTube(plug, weight) : 0f;
        var holdLeft = weight > 0f && left != null ? HoldInTube(plug, weight, left) : 0f;
        var thinned = weight > 0f && (solver.Thin < 1f || left is { Thin: < 1f });
        plug.ThinnedNow = thinned;
        for (var i = 0; i < plug.Count; i++)
        {
            var animated = plug.Rest[i];
            var after = InSocket(plug, solver, i, weight, hold);
            if (left != null)
                after = Xform.Blend(InSocket(plug, left, i, weight, holdLeft), after, shown);
            if (thinned)
            {
                var thin = left != null ? left.Thinned[i] + (solver.Thinned[i] - left.Thinned[i]) * shown : solver.Thinned[i];
                plug.Thinned[i] = 1f + (thin - 1f) * MathF.Min(weight, 1f);
            }

            // Kept out of a body, it lies along it: on top of whatever else it shows.
            if (plug.OutWeight > 0f && plug.OutSolved)
                after = Xform.Blend(after, plug.OutBones[i], MathF.Min(plug.OutWeight, 1f));

            var turn = Quaternion.Normalize(after.Rot * Quaternion.Conjugate(animated.Rot));
            var next = i + 1 < plug.Count ? plug.Chain[i + 1] : BoneRef.None;

            editor.MoveSubtree(plug.Chain[i], animated.Pos, after.Pos, turn, includeSelf: false, exclude: next);
            editor.Set(plug.Chain[i], after);
        }
    }

    /// <summary> One bone of the chain as a solve has it, between where nothing holds it and where that solve's socket has it, by <paramref name="weight"/>, and kept in its tube so much. </summary>
    private static Xform InSocket(PlugState plug, PlugSolver solver, int i, float weight, float hold)
    {
        var free = plug.FreeShown;
        var animated = plug.Rest[i];
        var after = weight <= 0f ? (free ? plug.Free[i] : animated) : Xform.Blend(free ? plug.Free[i] : animated, solver.Bones[i], weight);
        if (hold > 0f)
        {
            var from = Blended(plug, i, weight, solver);
            var on = Blended(plug, i + 1, weight, solver);
            var here = solver.Held(i, from, hold);
            var was = on - from;
            var now = solver.Held(i + 1, on, hold) - here;
            if (was.LengthSquared() > 1e-12f && now.LengthSquared() > 1e-12f)
                after.Rot = Quaternion.Normalize(DeformMath.FromTo(Vector3.Normalize(was), Vector3.Normalize(now)) * after.Rot);
            after.Pos = here;
        }

        return after;
    }

    /// <summary> How far in a plug is by a solve, as a share of what counts as all the way in for that socket, 0 to 1. </summary>
    private static float ShareOfFull(SocketState socket, PlugSolver solver)
    {
        var full = MathF.Max(socket.Setup.FullDepth, 0.05f) * solver.Length;
        return full > 1e-6f ? Math.Clamp(solver.Depth / full, 0f, 1f) : 0f;
    }

    /// <summary> Where a joint of the chain (or its tip, the one after the last) is between where nothing holds it and where its socket has it, by <paramref name="weight"/>: by the solve
    /// of the socket it is in, or the one given. </summary>
    private static Vector3 Blended(PlugState plug, int joint, float weight, PlugSolver? solver = null)
    {
        var free = plug.FreeShown;
        solver ??= plug.Solver;
        return joint < plug.Count
            ? Vector3.Lerp(free ? plug.Free[joint].Pos : plug.Rest[joint].Pos, solver.Bones[joint].Pos, weight)
            : Vector3.Lerp(free ? plug.FreeTip : RestTip(plug), solver.TipEnd, weight);
    }

    /// <summary> How firmly a chain that is only partly its socket's is kept in the body's tube (see PlugSolver.Held): one that stays partly its socket's, firmly from a third of the way. </summary>
    private static float HoldInTube(PlugState plug, float weight, PlugSolver? solver = null)
        => (solver ?? plug.Solver).Tubed && weight < 1f
            ? DeformMath.SmoothStep(0f, 0.35f, weight) * (1f - DeformMath.SmoothStep(HoldSteady, HoldFading, MathF.Abs(plug.WeightVelocity)))
            : 0f;

    /// <summary> A link whose strength changes slower than the first, a second, is steady; faster than the second, it is fading. </summary>
    private const float HoldSteady = 0.4f, HoldFading = 2f;

    private static void UpdateSocket(SocketState socket, bool enabled, float blendTime, float dt)
    {
        if (socket.Found)
        {
            socket.UnseenFor = 0f;
        }
        else if (socket.Kept && enabled && socket.Setup.Enabled)
        {
            socket.UnseenFor += dt;
            if (socket.UnseenFor < PlugAwayGrace)
                return;
        }

        var on = enabled && socket.Setup.Enabled && socket.Found && socket.Owner.Ready;
        socket.Weight = DeformMath.Ease(socket.Weight, on ? 1f : 0f, ref socket.WeightVelocity, dt, blendTime);

        var amount = socket.Amount * socket.Weight;

        var enter = socket.Enter;
        var open = enter.Open * socket.Weight;
        var mix = enter.DriveMix;
        if ((amount <= 0f && open * mix <= 0f) || !socket.Found || !socket.Owner.Ready)
            return;

        // A body that takes no part from this frame on is as the game has it, not eased back to that.
        if (socket.Owner.NoAdult)
            return;

        var reactions = socket.Setup.Reactions;
        if (reactions == null)
            return;

        var editor = socket.Owner.Editor!;
        for (var i = 0; i < reactions.Count; i++)
        {
            var reaction = reactions[i];
            if (reaction == null || string.IsNullOrWhiteSpace(reaction.Bone))
                continue;

            var own = mix > 0f && reaction.Bone == socket.Setup.Bone;
            var girth = Math.Clamp(own ? socket.Girth + (enter.Girth - socket.Girth) * mix : socket.Girth, 0.25f, 4f);
            var strength = Shape(reaction, own ? amount + (open - amount) * mix : amount);
            if (strength <= 0f)
                continue;

            var bone = editor.Find(reaction.Bone);
            if (!bone.Valid || !editor.TryGet(bone, out var before))
                continue;

            var full = reaction.FollowGirth ? Vector3.One + (reaction.Scale - Vector3.One) * girth : reaction.Scale;
            full = Vector3.Clamp(full, new Vector3(CharacterSetup.MinReactionScale), new Vector3(CharacterSetup.MaxReactionScale));
            var after = before;
            after.Scale = before.Scale * Vector3.Lerp(Vector3.One, full, strength);
            after.Pos = before.Pos + Vector3.Transform(reaction.Offset * strength, before.Rot);

            if (editor.TryGetUnwritten(bone, out var unwritten))
            {
                var least = unwritten.Scale * CharacterSetup.MinReactionScale;
                var most = unwritten.Scale * CharacterSetup.MaxReactionScale;
                after.Scale = Vector3.Clamp(after.Scale, Vector3.Min(least, most), Vector3.Max(least, most));
            }

            if (!PoseEditor.CanWrite(after))
                continue;

            editor.MoveSubtree(bone, before.Pos, after.Pos, Quaternion.Identity, includeSelf: false, exclude: BoneRef.None);
            editor.Set(bone, after);
        }
    }

    /// <summary> How strongly one reaction applies at a given depth, 0 to 1. </summary>
    public static float Shape(Reaction reaction, float amount)
    {
        var from = reaction.From;
        var to = reaction.To;
        if (to <= from + 1e-4f)
            return amount >= from ? 1f : 0f;

        var u = Math.Clamp((amount - from) / (to - from), 0f, 1f);
        return reaction.Shape == ReactionShape.Bump ? MathF.Sin(u * MathF.PI) : u;
    }

    private static void ReadHand(HandState hand, PoseEditor? editor)
    {
        hand.Found = false;
        hand.NotOnBody = false;
        hand.Holding = false;
        hand.HasPalm = false;
        hand.PrepareNames();

        if (editor == null)
        {
            hand.Problem = "character not here";
            return;
        }

        var setup = hand.Setup;
        var upper = editor.Find(setup.Upper);
        if (!upper.Valid)
        {
            hand.NotOnBody = !string.IsNullOrWhiteSpace(setup.Upper);
            hand.Problem = hand.NotOnBody ? "not on this body" : "no upper arm bone chosen";
            return;
        }

        var lower = editor.Find(setup.Lower);
        var end = editor.Find(setup.End);
        if (!lower.Valid || !end.Valid)
        {
            hand.Problem = hand.Missing(lower.Valid ? setup.End : setup.Lower);
            return;
        }

        if (lower.Partial != upper.Partial || end.Partial != upper.Partial
            || !editor.IsDescendant(upper.Partial, lower.Index, upper.Index) || !editor.IsDescendant(upper.Partial, end.Index, lower.Index))
        {
            hand.Problem = "the three bones must hang below one another: upper arm, forearm, hand";
            return;
        }

        if (!editor.TryGet(upper, out hand.RestUpper) || !editor.TryGet(lower, out hand.RestLower) || !editor.TryGet(end, out hand.RestEnd))
        {
            hand.Problem = "pose not ready";
            return;
        }

        if (Vector3.Distance(hand.RestUpper.Pos, hand.RestLower.Pos) < 1e-4f || Vector3.Distance(hand.RestLower.Pos, hand.RestEnd.Pos) < 1e-4f)
        {
            hand.Problem = "two of the arm bones sit at the same place";
            return;
        }

        hand.Upper = upper;
        hand.Lower = lower;
        hand.End = end;
        if (!hand.Made)
        {
            (hand.MadeUpper, hand.MadeLower) = (hand.RestUpper.Rot, hand.RestLower.Rot);
            hand.MadeAlong = Vector3.Normalize(hand.RestEnd.Pos - hand.RestLower.Pos);
            hand.Made = true;
        }

        if (!hand.Built && !hand.Foot && editor.ParentOf(end) == lower && editor.ParentOf(lower) == upper && editor.ParentOf(upper) is { Valid: true } root
            && editor.TryGetRestModelTurn(root, out var builtRoot) && editor.TryGetRestModelTurn(upper, out var builtUpper) && editor.TryGetRestModelTurn(lower, out var builtLower)
            && editor.TryGetRestModelTurn(end, out var builtEnd) && editor.TryGetRestLocal(lower, out var atElbow) && editor.TryGetRestLocal(end, out var atWrist)
            && atElbow.Pos.Length() > 1e-4f && atWrist.Pos.Length() > 1e-4f)
        {
            (hand.BuiltRoot, hand.BuiltUpper, hand.BuiltEnd) = (builtRoot, builtUpper, builtEnd);
            (hand.BuiltArm, hand.BuiltAlong) = (Vector3.Normalize(Vector3.Transform(atElbow.Pos, builtUpper)), Vector3.Normalize(Vector3.Transform(atWrist.Pos, builtLower)));
            hand.Built = Vector3.Cross(hand.BuiltArm, hand.BuiltAlong).Length() > 0.02f;
        }

        hand.GripModel = hand.RestEnd.Pos;
        if (hand.Foot)
        {
            ReadSole(hand, editor);
        }
        else if (!string.IsNullOrWhiteSpace(setup.Grip))
        {
            var grip = editor.Find(setup.Grip);
            if (grip.Valid && editor.TryGet(grip, out var gripBone))
                hand.GripModel = (hand.RestEnd.Pos + gripBone.Pos) * 0.5f;
        }

        hand.GripBaseWorld = editor.ToWorld(hand.GripModel);
        hand.WristWorldRot = Quaternion.Normalize(editor.RootRotation * hand.RestEnd.Rot);
        hand.GripOffset = setup.Offset;
        if (hand.GripOffset != Vector3.Zero)
            hand.GripModel += Vector3.Transform(hand.GripOffset, hand.RestEnd.Rot);

        hand.GripWorld = editor.ToWorld(hand.GripModel);
        hand.GripInHand = Vector3.Transform(hand.GripModel - hand.RestEnd.Pos, Quaternion.Conjugate(hand.RestEnd.Rot));

        hand.ShownGripWorld = hand.GripWorld;
        hand.ShownGripBaseWorld = hand.GripBaseWorld;
        hand.ShownWristRot = hand.WristWorldRot;

        var forearm = Vector3.Normalize(hand.RestEnd.Pos - hand.RestLower.Pos);
        var along = Vector3.Dot(hand.GripModel - hand.RestEnd.Pos, forearm);
        var straight = (Vector3.Distance(hand.RestUpper.Pos, hand.RestLower.Pos) + Vector3.Distance(hand.RestLower.Pos, hand.RestEnd.Pos)) * ReachSolver.AlmostStraight + along;
        hand.ShoulderWorld = editor.ToWorld(hand.RestUpper.Pos);
        hand.ReachWorld = straight * editor.WorldPerModel;

        if (!hand.Foot)
            ReadPalm(hand, editor);

        if (hand.HasPalm && setup.FacePalms && along > 0f)
            hand.ReachWorld = (straight - along * 0.3f) * editor.WorldPerModel;

        hand.HasLeg = hand.Foot && hand.HasPalm && ReadLeg(hand, editor);
        if (hand.HasLeg)
            hand.LegSpace = editor.Space;

        hand.Found = true;
        hand.Problem = string.Empty;
    }

    /// <summary> Where the sole is under the toes' bone, as a share of the way from the ankle to that bone; and how far from the ankle toward the toes the middle of the arch is, as a share of that way along the ground. </summary>
    private const float SoleUnderToes = 0.12f, ArchShare = 0.4f;

    /// <summary> How wide a foot is across its arch, as a share of the way from its ankle to its toes' bone. </summary>
    public const float FootWidthShare = 0.6f;

    /// <summary> For a foot: where the middle of its sole is and which way the sole faces and the toes point, from how the foot is turned against the skeleton's own pose, in which it stands flat with the toes to the front. </summary>
    private static void ReadSole(HandState foot, PoseEditor editor)
    {
        Array.Clear(foot.FingerJoints);
        (foot.Twist, foot.Mid, foot.ToeCount) = (BoneRef.None, BoneRef.None, 0);

        var mid = editor.Find(foot.MidName);
        if (mid.Valid && mid.Partial == foot.Lower.Partial && editor.IsDescendant(mid.Partial, mid.Index, foot.Lower.Index)
            && editor.IsDescendant(mid.Partial, foot.End.Index, mid.Index) && editor.TryGet(mid, out foot.RestMid))
            foot.Mid = mid;

        var toes = editor.Find(foot.Setup.Grip);
        if (!toes.Valid || !editor.TryGet(toes, out var toeBone))
            return;

        var atRest = editor.TryGetRestModelTurn(foot.End, out var rest) ? rest : Quaternion.Identity;
        var turned = Quaternion.Normalize(foot.RestEnd.Rot * Quaternion.Conjugate(atRest));
        var toToes = Vector3.Transform(toeBone.Pos - foot.RestEnd.Pos, Quaternion.Conjugate(turned));
        var length = toToes.Length();
        var level = new Vector3(toToes.X, 0f, toToes.Z);
        if (length < 1e-4f || level.Length() < 0.2f * length || !float.IsFinite(length))
            return;

        var forward = Vector3.Normalize(level);
        var sole = forward * (ArchShare * level.Length()) - Vector3.UnitY * (SoleUnderToes * length - toToes.Y);
        foot.GripModel = foot.RestEnd.Pos + Vector3.Transform(sole, turned);
        foot.PalmModel = Vector3.Transform(-Vector3.UnitY, turned);
        foot.FingersModel = Vector3.Transform(forward, turned);
        foot.PalmWorld = editor.DirectionToWorld(foot.PalmModel);
        foot.ForearmWorld = editor.DirectionToWorld(Vector3.Normalize(foot.RestEnd.Pos - foot.RestLower.Pos));
        (foot.UpperWorld, foot.LowerWorld) = (editor.ToWorld(foot.RestUpper.Pos), editor.ToWorld(foot.RestLower.Pos));
        foot.PalmLength = length * editor.WorldPerModel;
        foot.HasPalm = true;

        if (foot.Act == null)
            return;

        foreach (var name in foot.ToeNames)
        {
            var bone = editor.Find(name);
            if (bone.Valid && bone.Partial == foot.End.Partial && editor.IsDescendant(bone.Partial, bone.Index, foot.End.Index))
                foot.Toes[foot.ToeCount++] = bone;
        }
    }

    /// <summary> Works out which way the palm faces and finds the finger bones, for the game's own hands. </summary>
    private static void ReadPalm(HandState hand, PoseEditor editor)
    {
        Array.Clear(hand.FingerJoints);
        hand.Twist = BoneRef.None;
        if (!hand.Standard)
            return;

        var index = editor.Find(hand.FingerNames[HandState.Index * 3]);
        var middle = editor.Find(hand.FingerNames[HandState.Middle * 3]);
        var little = editor.Find(hand.FingerNames[HandState.Little * 3]);
        if (!index.Valid || !middle.Valid || !little.Valid)
            return;
        if (!editor.TryGet(index, out var indexBone) || !editor.TryGet(middle, out var middleBone) || !editor.TryGet(little, out var littleBone))
            return;

        var wrist = hand.RestEnd.Pos;
        var toFingers = middleBone.Pos - wrist;
        var across = indexBone.Pos - littleBone.Pos;
        if (toFingers.LengthSquared() < 1e-8f || across.LengthSquared() < 1e-8f)
            return;

        var fingers = Vector3.Normalize(toFingers);
        var palm = hand.IsRight ? Vector3.Cross(across, fingers) : Vector3.Cross(fingers, across);
        palm -= fingers * Vector3.Dot(palm, fingers);
        if (palm.LengthSquared() < 1e-8f)
            return;

        hand.PalmModel = Vector3.Normalize(palm);
        hand.FingersModel = fingers;
        hand.PalmWorld = editor.DirectionToWorld(hand.PalmModel);
        hand.ForearmWorld = editor.DirectionToWorld(Vector3.Normalize(wrist - hand.RestLower.Pos));
        (hand.UpperWorld, hand.LowerWorld) = (editor.ToWorld(hand.RestUpper.Pos), editor.ToWorld(hand.RestLower.Pos));
        hand.PalmLength = toFingers.Length() * editor.WorldPerModel;
        hand.HasPalm = true;

        for (var finger = 0; finger < 5; finger++)
        {
            var joints = 0;
            for (var k = 0; k < 3; k++)
            {
                var bone = editor.Find(hand.FingerNames[finger * 3 + k]);
                if (!bone.Valid)
                    break;

                hand.Fingers[finger * 3 + joints++] = bone;
            }

            hand.FingerJoints[finger] = joints;
        }

        hand.Thenar = 0f;
        if (hand.FingerJoints[HandState.Thumb] > 0 && editor.TryGet(hand.Fingers[HandState.Thumb * 3], out var thumbBase))
        {
            var stands = Vector3.Dot(thumbBase.Pos - wrist, hand.PalmModel) * editor.WorldPerModel + (HandGrip.PadShare - HandShape.HalfThickness) * hand.PalmLength;
            hand.Thenar = Math.Clamp(stands, 0f, ThenarMost * hand.PalmLength);
        }

        var twist = editor.Find(hand.TwistName);
        if (twist.Valid && twist.Partial == hand.Lower.Partial
                        && editor.IsDescendant(twist.Partial, twist.Index, hand.Lower.Index)
                        && !editor.IsDescendant(twist.Partial, hand.End.Index, twist.Index))
            hand.Twist = twist;
    }

    /// <summary> The most room a thumb's base is given between two palms, as a share of the hand's length. </summary>
    private const float ThenarMost = 0.25f;

    /// <summary> How far apart two held palms are at their middles, in world metres, beyond their skins touching: room for the bigger thumb's base, once the hold is firm. </summary>
    public static float Hollow(HandState a, HandState b) => MathF.Max(a.Thenar, b.Thenar) * DeformMath.SmoothStep(HollowFrom, 1f, MathF.Min(a.Weight, b.Weight));

    /// <summary> How firmly two hands hold (HandState.Weight) before the room for the balls of their thumbs begins to open between their palms. </summary>
    private const float HollowFrom = 0.9f;

    /// <summary> For the log: three independent signs of which side of the hand is the palm, to check the reading against. </summary>
    private static string DescribePalm(HandState hand, PoseEditor editor)
    {
        if (!hand.HasPalm)
            return "no palm found, so it holds without turning or closing";

        var wrist = hand.RestEnd.Pos;

        var toBody = MathF.Abs(wrist.X) > 1e-4f ? -MathF.Sign(wrist.X) * hand.PalmModel.X : 0f;

        var thumb = 0f;
        var thumbJoints = hand.FingerJoints[HandState.Thumb];
        if (thumbJoints > 0 && editor.TryGet(hand.Fingers[HandState.Thumb * 3 + thumbJoints - 1], out var thumbBone) && (thumbBone.Pos - wrist).LengthSquared() > 1e-8f)
            thumb = Vector3.Dot(hand.PalmModel, Vector3.Normalize(thumbBone.Pos - wrist));

        var curl = 0f;
        var counted = 0;
        for (var finger = HandState.Index; finger <= HandState.Little; finger++)
        {
            if (hand.FingerJoints[finger] < 2)
                continue;
            if (!editor.TryGet(hand.Fingers[finger * 3], out var a) || !editor.TryGet(hand.Fingers[finger * 3 + 1], out var b))
                continue;
            if ((b.Pos - a.Pos).LengthSquared() < 1e-8f || (a.Pos - wrist).LengthSquared() < 1e-8f)
                continue;

            curl += Vector3.Dot(hand.PalmModel, Vector3.Normalize(b.Pos - a.Pos) - Vector3.Normalize(a.Pos - wrist));
            counted++;
        }

        if (counted > 0)
            curl /= counted;

        return $"palm check (positive agrees): faces the body {toBody:+0.00;-0.00}, thumb side {thumb:+0.00;-0.00}, finger bend {curl:+0.00;-0.00}; "
               + $"finger joints {hand.FingerJoints[1]}/{hand.FingerJoints[2]}/{hand.FingerJoints[3]}/{hand.FingerJoints[4]}, wrist twist bone {(hand.Twist.Valid ? "found" : "not found")}";
    }

    /// <summary> Where two hands meet: halfway between them, moved as little as needed so both arms can get there. </summary>
    public static Vector3 MeetingPoint(HandState a, HandState b, out float outOfReach)
    {
        var meet = (a.GripWorld + b.GripWorld) * 0.5f;
        var walk = WalkHolds(a, b);
        for (var pass = 0; pass < 24; pass++)
            meet = walk ? (Pull(Comfortable(meet, a, false), a) + Pull(Comfortable(meet, b, false), b)) * 0.5f : (Pull(meet, a) + Pull(meet, b)) * 0.5f;

        outOfReach = MathF.Max(
            MathF.Max(0f, Vector3.Distance(meet, a.ShoulderWorld) - a.ReachWorld),
            MathF.Max(0f, Vector3.Distance(meet, b.ShoulderWorld) - b.ReachWorld));
        return meet;
    }

    /// <summary> How far apart a hold takes its two hands to be: see <see cref="HandState.HeldGap"/>. </summary>
    private static float HeldGapOf(HandState a, HandState b)
        => a.HeldGap >= 0f && ReferenceEquals(a.Partner, b) ? a.HeldGap : Vector3.Distance(a.GripWorld, b.GripWorld);

    /// <summary> Walking hand in hand, the nearest point to <paramref name="point"/> where an arm holds a hand walking along. </summary>
    private static Vector3 Comfortable(Vector3 point, HandState hand, bool strict)
    {
        if (!OwnFrame(hand, out var side, out var front, out var half))
            return point;

        var own = hand.GripWorld - hand.ShoulderWorld;
        var from = point - hand.ShoulderWorld;
        var least = MathF.Min(half * WalkHeldOut, Vector3.Dot(own, side));
        var outward = Vector3.Dot(from, side);
        if (outward < least)
            from += side * (least - outward);

        var back = -Vector3.Dot(from, front);
        var most = MathF.Max(hand.ReachWorld * MathF.Sin(WalkHeldBack * DeformMath.RadiansPerDegree), -Vector3.Dot(own, front));
        var knee = strict ? 0f : hand.ReachWorld * WalkHeldSoft;
        if (knee > 1e-5f && back > most - knee)
            from += front * (back - (most - knee + knee * MathF.Tanh((back - (most - knee)) / knee)));
        else if (back > most)
            from += front * (back - most);

        var near = MathF.Min(hand.ReachWorld * WalkHeldNear, own.Length() * 0.95f);
        var distance = from.Length();
        if (strict && distance < near && distance > 1e-5f)
            from *= near / distance;
        return float.IsFinite(from.X + from.Y + from.Z) ? hand.ShoulderWorld + from : point;
    }

    /// <summary> How far, in metres, a hand held at <paramref name="point"/> is from where it holds a hand comfortably walking along (see <see cref="Comfortable"/>). </summary>
    private static float Strain(HandState hand, Vector3 point) => Vector3.Distance(point, Comfortable(point, hand, true));

    /// <summary> Walking hand in hand, how far behind the line of its shoulders an arm holds the other's hand at most, in degrees seen from its shoulder; how near its
    /// shoulder at the least, as a share of its reach; and how far out from under it at the least, in half shoulder widths (see <see cref="Comfortable"/>). </summary>
    public const float WalkHeldBack = 25f, WalkHeldNear = 0.7f, WalkHeldOut = 0.1f;

    /// <summary> Over how much of its reach, short of how far behind it an arm holds a hand walking along, it comes up to that limit, as a share (see <see cref="Comfortable"/>). </summary>
    public const float WalkHeldSoft = 0.15f;

    /// <summary> Walking hand in hand, how far from where both arms hold comfortably the hands may meet, in metres, before the hold loosens, and from how far on there is none. </summary>
    public const float StrainFrom = 0.04f, StrainTo = 0.12f;

    /// <summary> Walking hand in hand, how far past sideways a held elbow may be bent round its hinge, in degrees, before the hold loosens, and from how far on there is none. </summary>
    public const float WrungFrom = 0f, WrungTo = 10f;

    /// <summary> How that strain is taken in: it rises over about this many seconds, stays at its most for this many, as long as a step of walking takes, and then falls
    /// back by this many metres a second. </summary>
    private const float StrainRise = 0.2f, StrainHold = 1.0f, StrainFall = 0.3f;

    /// <summary> The point itself when the hand can get there, otherwise the nearest point it can get to. </summary>
    private static Vector3 Pull(Vector3 point, HandState hand)
    {
        var fromShoulder = point - hand.ShoulderWorld;
        var distance = fromShoulder.Length();
        var limit = hand.ReachWorld * 0.99f;
        return distance > limit && distance > 1e-6f ? hand.ShoulderWorld + fromShoulder * (limit / distance) : point;
    }

    /// <summary> The other of the game's two arms on the same body, when it could be read this frame. </summary>
    private static HandState? OtherArm(HandState hand)
    {
        if (hand.Foot)
            return OtherFoot(hand);
        if (!hand.Standard)
            return null;

        foreach (var other in hand.Owner.Hands)
        {
            if (!ReferenceEquals(other, hand) && other.Standard && other.Found && other.IsRight != hand.IsRight)
                return other;
        }

        return null;
    }

    /// <summary> Whether a hand held at <paramref name="meet"/> sits as a hand does: out in front of its own body or off to its own side. </summary>
    private static bool Sits(HandState hand, Vector3 meet, bool keep)
    {
        if (!OwnFrame(hand, out var side, out var front, out var half))
            return true;

        var from = meet - hand.ShoulderWorld;
        var inward = -Vector3.Dot(from, side);
        var behind = -Vector3.Dot(from, front);

        if (inward > half * (keep ? AcrossKeep : AcrossTake))
            return false;

        return !(behind > hand.ReachWorld * (keep ? BehindKeep : BehindTake) && inward > half * (keep ? BehindInKeep : BehindInTake));
    }

    /// <summary> Walking hand in hand, how far round behind the line of a body's shoulders the other body's middle may be, seen from its own middle, in degrees. </summary>
    public const float WalkBackTake = 20f, WalkBackKeep = 45f;

    /// <summary> Walking hand in hand, how far ahead of the line of a body's shoulders the other's middle may be, seen from its own middle, in degrees. </summary>
    public const float WalkAheadTake = 45f, WalkAheadKeep = 60f;

    /// <summary> Walking hand in hand, the two face the same way within this, as a cosine: about 60 degrees for a hold to begin, 80 to keep on. </summary>
    public const float WalkFaceTake = 0.5f, WalkFaceKeep = 0.17f;

    /// <summary> Walking hand in hand, a body turning faster than this, in radians a second (about 200 degrees). </summary>
    public const float WalkTurnQuick = 3.5f, WalkTurnPause = 0.15f;

    /// <summary> Walking hand in hand, how far a body may turn in one quick turn and still hold, in degrees: a flick of up to 45 degrees, as when steering, keeps hold. </summary>
    public const float WalkTurnedKeep = 55f, WalkTurnedTake = 20f;

    /// <summary> Keeps <see cref="HandState.QuickTurn"/>: how far the hand's body has turned in the quick turn it is making. </summary>
    private void MeasureTurn(HandState hand, float dt)
    {
        if (!hand.Standard || hand.Owner.Editor is not { } editor)
            return;

        var front = Vector3.Transform(Vector3.UnitZ, editor.CharacterRotation);
        front.Y = 0f;
        if (!float.IsFinite(front.X + front.Z) || front.LengthSquared() < 1e-8f)
            return;

        front = Vector3.Normalize(front);
        if (hand.LastFrontStep == stepCount - 1 && dt > 0f)
        {
            var turn = MathF.Atan2(Vector3.Cross(hand.LastFront, front).Y, Vector3.Dot(hand.LastFront, front));
            if (MathF.Abs(turn) >= WalkTurnQuick * dt)
            {
                if (MathF.Sign(turn) != MathF.Sign(hand.QuickTurn))
                    hand.QuickTurn = 0f;
                (hand.QuickTurn, hand.QuickQuiet) = (hand.QuickTurn + turn, 0f);
            }
            else if ((hand.QuickQuiet += dt) > WalkTurnPause)
            {
                hand.QuickTurn = 0f;
            }
        }
        else
        {
            (hand.QuickTurn, hand.QuickQuiet) = (0f, 0f);
        }

        if (!float.IsFinite(hand.QuickTurn + hand.QuickQuiet))
            (hand.QuickTurn, hand.QuickQuiet) = (0f, 0f);
        (hand.LastFront, hand.LastFrontStep) = (front, stepCount);
    }

    /// <summary> Walking hand in hand, this hand's body has turned too far in the quick turn it is making to hold, or to take hold (see <see cref="WalkTurnedKeep"/>). </summary>
    private static bool TurnedAway(HandState hand, bool keep)
        => MathF.Abs(hand.QuickTurn) > (keep ? WalkTurnedKeep : WalkTurnedTake) * DeformMath.RadiansPerDegree;

    /// <summary> Walking hand in hand, the other body has fallen behind this hand's. </summary>
    private static bool FallenBehind(float toward, float ahead, bool keep)
    {
        var behind = MathF.Atan2(-ahead, MathF.Max(toward, 1e-4f));
        return behind > (keep ? WalkBackKeep : WalkBackTake) * DeformMath.RadiansPerDegree || -behind > (keep ? WalkAheadKeep : WalkAheadTake) * DeformMath.RadiansPerDegree;
    }

    /// <summary> The sine of how far behind the shoulders a hand may still go for a pet or a hold: about 20 degrees to begin, 35 to keep on. </summary>
    private const float BehindActTake = 0.34f;
    private const float BehindActKeep = 0.57f;

    /// <summary> True when a point lies behind the hand's own back as an arm does not go: more than a little behind the line of the shoulders, seen from its own shoulder. </summary>
    public static bool BehindBack(HandState hand, Vector3 point, bool keep, bool thing = false)
    {
        if (!OwnFrame(hand, out _, out var front, out _, thing))
            return false;

        var from = point - (thing ? ShoulderFor(hand) : hand.ShoulderWorld);
        var distance = from.Length();
        if (distance < 1e-4f)
            return false;

        return -Vector3.Dot(from, front) / distance > (keep ? BehindActKeep : BehindActTake);
    }

    /// <summary> The sine of how far round to the other side of the body a hand may still go for a pet or a hold: about 30 degrees to begin, 45 to keep on. </summary>
    private const float AcrossActTake = 0.50f;
    private const float AcrossActKeep = 0.71f;

    /// <summary> The same for one of two hands at it together (both hands on one place, or each on one of two places side by side). </summary>
    private const float AcrossBothTake = 0.82f;
    private const float AcrossBothKeep = 0.97f;

    /// <summary> True when a point lies round on the other side of the hand's own body: seen from the middle of the chest, more than a little toward the other arm's side. </summary>
    public static bool AcrossBody(HandState hand, Vector3 point, bool keep, bool both = false, bool thing = false)
        => AcrossBy(hand, point, thing) is { } by && by.Sine > (both ? keep ? AcrossBothKeep : AcrossBothTake : keep ? AcrossActKeep : AcrossActTake);

    /// <summary> How far round to the other side of the hand's own body a point lies, seen from the middle of the chest: the sine of that turn (0 straight ahead, 1 straight
    /// toward the other arm's side), and how far the point is toward the hand's own side and ahead of the chest, in metres. Null where it cannot be told. </summary>
    internal static (float Sine, float Lateral, float Forward)? AcrossBy(HandState hand, Vector3 point, bool thing = false)
    {
        if (!OwnFrame(hand, out var side, out var front, out var half, thing))
            return null;

        var from = point - ((thing ? ShoulderFor(hand) : hand.ShoulderWorld) - side * half);
        var lateral = Vector3.Dot(from, side);
        var forward = Vector3.Dot(from, front);
        var flat = MathF.Sqrt(lateral * lateral + forward * forward);
        if (flat < 1e-4f)
            return null;

        // Further down the body a hand may lie further past the middle before it counts as reaching across: a forearm swings freely before the belly.
        // With one limit for all, a hand between its own legs was let go of for lying four centimetres past it.
        var deep = (from - side * lateral - front * forward).Length();
        return (-lateral / MathF.Max(flat, AcrossDeep * deep), lateral, forward);
    }

    /// <summary> How far from the line down the middle of the body a point counts as at the least for which way round it lies, as a share of how far down the body from
    /// the chest (or up from it) the point is: at the chest's own height nothing, between the legs about twelve centimetres. </summary>
    private const float AcrossDeep = 0.3f;

    /// <summary> Why this hand's arm does not go to a point for an act, whatever the distance: behind its own back or across its own body. </summary>
    public static string? ArmWay(HandState hand, Vector3 point, bool keep, bool both = false, bool thing = false)
        => BehindBack(hand, point, keep, thing) ? BehindItself
            : AcrossBody(hand, point, keep, both, thing) ? AcrossItself
            : null;

    /// <summary> The words for a point an arm does not go to, for one past a hand's and a foot's reach, for one on the side turned away, and for one a foot would get to but for the other leg. </summary>
    private const string BehindItself = "behind its own back", AcrossItself = "across its own body", OutOfReach = "out of reach", FootTooFar = "too far for your foot", OnFarSide = "on the far side";
    public const string LegInWay = "your other leg is in the way";

    /// <summary> Which of those a reason is: past a limb's reach, or where its arm or leg does not go. </summary>
    public static bool IsTooFar(string? why) => why is OutOfReach or FootTooFar;
    public static bool IsArmWay(string? why) => why is BehindItself or AcrossItself or LegInWay;

    /// <summary> Where an arm's rules are asked from for a <paramref name="thing"/>: the body as it stands with nothing done for its hands, or one that sits before its back leans. Bowed
    /// deep for one, what is before it would lie behind its chest, and the hand would come off for doing what it was asked. </summary>
    private static Vector3 ShoulderFor(HandState hand) => hand.Owner.ReachStands.Spine.Count > 0 ? hand.ShoulderStands : hand.ShoulderPlain;

    /// <summary> The body's own directions at one of the game's two arms: toward the hand's own side, out in front of the upper body, and half the width of the shoulders. </summary>
    private static bool OwnFrame(HandState hand, out Vector3 side, out Vector3 front, out float half, bool thing = false)
    {
        side = front = Vector3.Zero;
        half = 0f;

        // After the step, as for the marks, the turn the step left stands in for the editor.
        var owner = hand.Owner;
        if (!hand.Standard || (owner.Editor == null && !owner.ShownRootSet))
            return false;

        var root = owner.Editor?.RootRotation ?? owner.ShownRoot;

        var top = thing ? ShoulderFor(hand) : hand.ShoulderWorld;
        var pivot = thing && owner.ReachStands.Spine.Count > 0 ? owner.ReachStands.Spine.A : owner.LeanPivot;
        if (OtherArm(hand) is { } other && (thing ? ShoulderFor(other) : other.ShoulderWorld) is var across && Vector3.Distance(top, across) is > 1e-4f and var width)
        {
            side = (top - across) / width;
            half = width * 0.5f;
            top = (top + across) * 0.5f;
        }
        else
        {
            side = Vector3.Normalize(Vector3.Transform(hand.IsRight ? -Vector3.UnitX : Vector3.UnitX, root));
            half = hand.ReachWorld * 0.3f;
        }

        var up = Vector3.Transform(Vector3.UnitY, root);
        if (owner.HasLeanPivot && Vector3.DistanceSquared(top, pivot) > half * half * 0.25f)
            up = top - pivot;
        up -= side * Vector3.Dot(up, side);
        if (up.LengthSquared() < 1e-8f)
            return false;

        up = Vector3.Normalize(up);
        front = hand.IsRight ? Vector3.Cross(up, side) : Vector3.Cross(side, up);
        return true;
    }

    /// <summary> How far two holds between the same two bodies cross each other, in metres. </summary>
    private static float Crossing(HandState a, HandState b, HandState otherA, HandState otherB)
        => Vector3.Distance(a.ShoulderWorld, b.ShoulderWorld) + Vector3.Distance(otherA.ShoulderWorld, otherB.ShoulderWorld)
           - Vector3.Distance(a.ShoulderWorld, otherB.ShoulderWorld) - Vector3.Distance(otherA.ShoulderWorld, b.ShoulderWorld);

    /// <summary> Whether two hands of two bodies make a pair as people hold hands, by where the bodies stand. </summary>
    private static bool Paired(HandState a, HandState b, bool keep)
    {
        if (!Toward(a, b, out var towardA, out var aheadA, out var frontA) || !Toward(b, a, out var towardB, out var aheadB, out var frontB))
            return true;

        if (WalkHolds(a, b))
        {
            var (user, companion) = a.Owner.HandInHand && b.Owner.IsLocal ? (b, a) : (a, b);
            var onRight = companion.Owner.HandInHandSide;
            if (onRight != 0 && (user.IsRight != onRight > 0 || companion.IsRight == onRight > 0))
                return false;

            var least = keep ? WalkSideKeep : WalkSideTake;
            return towardA > least && towardB > least && Vector3.Dot(frontA, frontB) >= (keep ? WalkFaceKeep : WalkFaceTake)
                   && !FallenBehind(towardA, aheadA, keep) && !FallenBehind(towardB, aheadB, keep) && !TurnedAway(a, keep) && !TurnedAway(b, keep);
        }

        var far = keep ? BothFarKeep : BothFarTake;
        if (towardA < -far && towardB < -far)
            return false;

        if (a.IsRight == b.IsRight)
        {
            var facing = -Vector3.Dot(frontA, frontB);
            var least = MathF.Min(towardA, towardB);
            if (facing > (keep ? SameFaceKeep : SameFaceTake) && least < (keep ? SameSideKeep : SameSideTake))
                return false;

            if (facing > (keep ? ReachFaceKeep : ReachFaceTake) && least < -(keep ? ReachKeep : ReachTake))
                return false;
        }

        if (Vector3.Dot(frontA, frontB) < (keep ? FaceKeep : FaceTake))
            return true;

        var most = keep ? FarKeep : FarTake;
        return !FarSide(towardA, aheadA, most) && !FarSide(towardB, aheadB, most);
    }

    /// <summary> How far over on their far sides both hands of a pair may have the other body, in half shoulder widths, for a hold to begin and to keep on (see <see cref="Paired"/>). </summary>
    public const float BothFarTake = 0.5f, BothFarKeep = 0.8f;

    /// <summary> Two right or two left hands of two who face each other (fronts further round than the first two, as minus the cosine: 90 degrees to begin, 100 to keep on)
    /// hold only where each has the other's middle this far over on that hand's own side, in half shoulder widths (see <see cref="Paired"/>). </summary>
    public const float SameFaceTake = 0f, SameFaceKeep = 0.17f, SameSideTake = 1.1f, SameSideKeep = 0.95f;

    /// <summary> Turned toward each other further than these (60 and 70 degrees), how far a same-side pair's hands may have the other body on their far sides (see <see cref="Paired"/>). </summary>
    public const float ReachFaceTake = -0.5f, ReachFaceKeep = -0.34f, ReachTake = 0.5f, ReachKeep = 0.8f;

    /// <summary> The middle of the line of a hand's body's shoulders, or its own shoulder where the other arm is not there. </summary>
    private static Vector3 BodyMiddle(HandState hand) => OtherArm(hand) is { } other ? (hand.ShoulderWorld + other.ShoulderWorld) * 0.5f : hand.ShoulderWorld;

    /// <summary> The other body stands over on a hand's far side, further than <paramref name="most"/> half shoulder widths, and not well in front or behind (see <see cref="FarAhead"/>). </summary>
    private static bool FarSide(float toward, float ahead, float most) => toward < -most && -toward > MathF.Abs(ahead) * FarAhead;

    /// <summary> Where the other body's middle is from the middle of this hand's body, in half shoulder widths. </summary>
    private static bool Toward(HandState hand, HandState other, out float toward, out float ahead, out Vector3 front)
    {
        toward = ahead = 0f;
        if (!OwnFrame(hand, out var side, out front, out var half) || !OwnFrame(other, out var otherSide, out _, out var otherHalf))
            return false;

        var middle = hand.ShoulderWorld - side * half;
        var apart = other.ShoulderWorld - otherSide * otherHalf - middle;
        toward = Vector3.Dot(apart, side) / MathF.Max(half, 1e-4f);
        ahead = Vector3.Dot(apart, front) / MathF.Max(half, 1e-4f);
        return float.IsFinite(toward + ahead);
    }

    /// <summary> How close two hands have to come to take hold, in metres: the larger of their grab distances. </summary>
    private static float GrabOf(HandState a, HandState b)
    {
        var grab = MathF.Max(a.Setup.GrabDistance, b.Setup.GrabDistance);
        if (!WalkHolds(a, b))
            return grab;

        var apart = HangOf(b) - HangOf(a);
        var more = MoreBeside(apart, apart > 0f ? a.ReachWorld : b.ReachWorld);
        var further = MathF.Sqrt(more * more + MathF.Max(0f, MathF.Abs(apart) - HandsLevelWithin) * MathF.Max(0f, MathF.Abs(apart) - HandsLevelWithin));
        return float.IsFinite(further) ? grab + further : grab;
    }

    /// <summary> The other two arms of these two bodies are to hold each other this frame, and this hold would cross that one. </summary>
    private static bool CrossesTheOther(HandState a, HandState b)
    {
        if (OtherArm(a) is not { } otherA || OtherArm(b) is not { } otherB)
            return false;
        if (!ReferenceEquals(otherA.Wanted, otherB) || !ReferenceEquals(otherB.Wanted, otherA))
            return false;

        var holding = ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a);
        return Crossing(a, b, otherA, otherB) > (holding ? CrossKeep : CrossTake);
    }

    /// <summary> Decides which hands should hold which. </summary>
    private void PairHands(IReadOnlyList<Member> members, bool allowed, float dt)
    {
        freeHands.Clear();
        handOffers.Clear();
        handRefusals.Clear();
        pairClock += dt;
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                if (hand.Partner != null && hand.Weight > 0f)
                    hand.HeldLast = hand.Partner;
                var stillHeld = ReferenceEquals(hand.Wanted, hand.HeldLast) || (ReferenceEquals(hand.Partner, hand.HeldLast) && hand.Weight > 0f);
                hand.SinceHeld = hand.HeldLast != null && stillHeld ? 0f : MathF.Min(hand.SinceHeld + dt, float.MaxValue);

                hand.NothingFor = hand.Partner is { } with && ReferenceEquals(hand.Wanted, with) && ReferenceEquals(with.Partner, hand) && hand.Weight <= NothingBelow
                    ? MathF.Min(hand.NothingFor + dt, float.MaxValue)
                    : 0f;
                hand.Wanted = hand.Reserved = hand.Best = null;
                if (hand.ContestStep < stepCount - 1)
                    hand.ContestWith = null;
                MeasureTurn(hand, dt);
                AgeChangeOver(hand, dt);

                if (!allowed || !member.Ready || !member.Setup.Holding || !hand.Setup.Enabled || !hand.Found || !MayTake(hand, HandUse.Holding))
                    continue;

                freeHands.Add(hand);
            }
        }

        AgeWristRests(dt);
        AgeArmRests(dt);

        foreach (var hand in freeHands)
        {
            var partner = hand.Partner;
            if (partner == null || hand.Wanted != null || partner.Wanted != null || hand.Weight < 0.3f)
                continue;
            if (!ReferenceEquals(partner.Partner, hand) || !freeHands.Contains(partner) || !MayLink(hand.Owner, partner.Owner))
                continue;

            if (PledgeOf(hand, partner) < 0)
                continue;

            var limit = WalkHolds(hand, partner) ? GrabOf(hand, partner) + WalkLagMost : GrabOf(hand, partner) * StayFactor;
            if (HeldGapOf(hand, partner) >= limit)
                continue;

            var held = MeetingPoint(hand, partner, out _);
            if (UpBehind(hand) || UpBehind(partner))
                RestArms(hand, partner);
            if (!Paired(hand, partner, true) || !Sits(hand, held, true) || !Sits(partner, held, true) || TooFar(hand, partner) || ArmsRest(hand, partner))
                continue;

            hand.Wanted = partner;
            partner.Wanted = hand;
        }

        foreach (var hand in freeHands)
        {
            if (hand.Wanted is not { } partner || !CrossesTheOther(hand, partner) || OtherArm(hand) is not { } otherA || OtherArm(partner) is not { } otherB)
                continue;

            var mine = HeldGapOf(hand, partner);
            var theirs = HeldGapOf(otherA, otherB);
            var first = CompareHands(hand, otherA) <= 0 ? hand : otherA;
            if (mine > theirs || (mine == theirs && ReferenceEquals(first, hand)))
                hand.Wanted = partner.Wanted = null;
            else
                otherA.Wanted = otherB.Wanted = null;
        }

        for (var i = 0; i < freeHands.Count; i++)
        {
            for (var j = i + 1; j < freeHands.Count; j++)
            {
                var (a, b) = CompareHands(freeHands[i], freeHands[j]) <= 0 ? (freeHands[i], freeHands[j]) : (freeHands[j], freeHands[i]);
                if (ReferenceEquals(a.Owner, b.Owner) || !MayLink(a.Owner, b.Owner))
                    continue;

                var holding = ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a);
                var offer = new HandOffer { A = a, B = b, Held = holding };

                if (ReferenceEquals(a.Wanted, b))
                {
                    offer.Score = HeldGapOf(a, b) * 0.5f;
                    offer.Fixed = offer.Kept = offer.Waited = offer.Ready = true;
                    offer.Walk = WalkHolds(a, b);
                    offer.Sure = true;
                    handOffers.Add(offer);
                    continue;
                }

                var pledge = PledgeOf(a, b);
                if (pledge < 0)
                    continue;

                var busy = a.Wanted != null || b.Wanted != null;
                var resume = !holding && Resumes(a, b);
                var walks = WalkHolds(a, b);
                var walk = !holding && !resume && walks;
                var kept = holding || resume;
                if (busy && (kept || walks))
                    continue;

                var key = PairKey(a, b);
                var resting = wristRests.TryGetValue(key, out var rest);

                var again = !kept && !resting
                    && ((ReferenceEquals(a.HeldLast, b) && a.SinceHeld < HandRetakeWithin) || (ReferenceEquals(b.HeldLast, a) && b.SinceHeld < HandRetakeWithin));
                var gap = holding ? HeldGapOf(a, b) : Vector3.Distance(a.GripWorld, b.GripWorld);
                var grab = GrabOf(a, b);
                var near = !holding && !busy && gap < grab;

                if (armRests.Count > 0 && gap < grab * StayFactor && StillArmRest(a, b))
                {
                    if (near)
                        Refuse(a, b, WhyRaised);
                    continue;
                }

                if (busy && !(gap < grab * ContestShare))
                    continue;

                var limit = kept && walks ? grab + WalkLagMost : grab * (kept ? StayFactor : again ? RetakeShare : 1f);
                if (gap >= limit || (walk && again && MathF.Min(a.SinceHeld, b.SinceHeld) < WalkRetakeAfter))
                {
                    if (near)
                        Refuse(a, b, WhyAgain);
                    continue;
                }

                if (!kept && !walk && pledge == 0 && !(gap < grab * ContestShare) && (LetGoOfAnother(a, b) || LetGoOfAnother(b, a)))
                {
                    if (near)
                        Refuse(a, b, WhySwitch);
                    continue;
                }

                if (resting && !rest.Eased)
                {
                    wristRests[key] = rest with { Unseen = 0f };
                    if (holding || busy || rest.Since < WristRestLeast || !RollEased(a, b, dt))
                    {
                        if (near)
                            Refuse(a, b, WhyWrists);
                        continue;
                    }

                    wristRests[key] = new WristRest(0f, 0f, true);
                }

                if (!Paired(a, b, kept))
                {
                    if (near)
                        Refuse(a, b, WhyStand);
                    continue;
                }

                var meet = MeetingPoint(a, b, out var beyond);
                if (!Sits(a, meet, kept) || !Sits(b, meet, kept))
                {
                    if (near)
                        Refuse(a, b, WhySits);
                    continue;
                }

                if (!kept && !walk && (!ArmFits(a, meet) || !ArmFits(b, meet)))
                {
                    if (near)
                        Refuse(a, b, WhyArm);
                    continue;
                }

                if (!kept && !walk && !TakeStaysDown(a, b, meet))
                {
                    if (near)
                        Refuse(a, b, WhyUp);
                    continue;
                }

                if (!kept && !walk && !(busy ? BusyWristsFit(a, b, key, meet) : WristsFit(a, b, meet)))
                {
                    if (near)
                        Refuse(a, b, WhyWrists);
                    continue;
                }

                var waited = true;
                if (!holding)
                {
                    if (HugAhead(a.Owner, b.Owner))
                        continue;

                    if (!resume && !walk && beyond > ShortTake)
                    {
                        if (near)
                            Refuse(a, b, WhyReach);
                        continue;
                    }

                    var apart = Vector3.Distance(BodyMiddle(a), BodyMiddle(b));
                    var seconds = handsNear.TryGetValue(key, out var close) && close.Step == stepCount - 1 && !(MathF.Abs(apart - close.Apart) > PassingSpeed * dt) ? close.Seconds + dt : 0f;
                    handsNear[key] = (seconds, stepCount, apart);
                    waited = seconds >= TakeAfter || resume || walk || pledge > 0;
                }

                var score = kept ? gap * 0.5f : gap;
                if (!kept && OtherArm(a) is { } armA && OtherArm(b) is { } armB)
                    score += MathF.Max(0f, Crossing(a, b, armA, armB));

                if (holding)
                {
                    (a.HoldScore, a.HoldStep) = (score, stepCount);
                    (b.HoldScore, b.HoldStep) = (score, stepCount);
                }

                if (kept)
                    a.KeptStep = b.KeptStep = stepCount;

                offer.Score = score;
                offer.Kept = offer.Ready = kept;
                offer.Idle = holding && IdleHold(a);
                offer.Sure = kept ? !offer.Idle : walks || gap < grab * ContestShare;
                offer.Busy = busy;
                offer.Waited = waited;
                offer.Near = near;
                offer.Pledged = pledge > 0;
                offer.Walk = walks;
                handOffers.Add(offer);
            }
        }

        for (var k = 0; k < handOffers.Count; k++)
        {
            var offer = handOffers[k];
            if (offer.Fixed || offer.Busy)
                continue;

            if (offer.Pledged)
            {
                if (offer.A.Wanted == null && offer.B.Wanted == null && (offer.Held || (BackFrom(offer.A, offer.B) && BackFrom(offer.B, offer.A))))
                {
                    (offer.A.Wanted, offer.B.Wanted) = (offer.B, offer.A);
                    offer.Fixed = offer.Ready = true;
                }
            }
            else if (!offer.Kept && offer.Waited)
            {
                offer.Ready = MaySwitch(offer.A, offer.B, offer.Score, dt) & MaySwitch(offer.B, offer.A, offer.Score, dt);
            }

            handOffers[k] = offer;
        }

        if (handsNear.Count > 32)
        {
            foreach (var key in new List<(int, int)>(handsNear.Keys))
            {
                if (handsNear[key].Step < stepCount)
                    handsNear.Remove(key);
            }
        }

        if (rivals.Count > 32)
        {
            foreach (var key in new List<(int, int)>(rivals.Keys))
            {
                if (rivals[key].Step < stepCount)
                    rivals.Remove(key);
            }
        }

        ChoosePairs(dt);
        TellRefusals(dt);
    }

    /// <summary> Whether a hand may take another as its new partner this frame. </summary>
    private bool MaySwitch(HandState hand, HandState other, float score, float dt)
    {
        var holds = hand.Partner != null && !ReferenceEquals(hand.Partner, other);
        var justLet = hand.HeldLast != null && !ReferenceEquals(hand.HeldLast, other) && hand.SinceHeld < SwitchAfter;
        if (!holds && !justLet)
            return true;

        var key = (hand.Id, other.Id);
        var held = hand.HoldStep == stepCount ? hand.HoldScore : float.PositiveInfinity;
        if (!(score < held))
        {
            rivals.Remove(key);
            return false;
        }

        var seconds = rivals.TryGetValue(key, out var rival) && rival.Step == stepCount - 1 ? rival.Seconds + dt : 0f;
        rivals[key] = (seconds, stepCount);
        return seconds >= SwitchAfter && (float.IsFinite(held) || hand.SinceHeld >= SwitchAfter);
    }

    /// <summary> How a pair of hands sits together this frame: which way the first palm faces, and which way each hand's fingers point. </summary>
    private void PairContact(HandState first, HandState second, Vector3 meet, float dt)
    {
        if (first.ContactStep == stepCount && ReferenceEquals(first.ContactWith, second))
            return;

        var continued = first.ContactStep == stepCount - 1 && ReferenceEquals(first.ContactWith, second);
        var previous = continued ? first.Contact : Vector3.Zero;
        var previousFingers = continued ? first.ContactFingers : Vector3.Zero;
        var previousOther = continued ? first.ContactFingersOther : Vector3.Zero;
        var share = 1f - MathF.Exp(-MathF.Max(dt, 0f) / 0.075f);

        Expect(first, meet, dt, out var forearmA, out var palmA, out var keptA);
        Expect(second, meet, dt, out var forearmB, out var palmB, out var keptB);

        var firm = DeformMath.SmoothStep(0.5f, 0.95f, MathF.Min(first.Weight, second.Weight));
        var (movesA, movesB) = (Restless(first, dt), Restless(second, dt));
        var withA = WalkHolds(first, second) ? 0.5f : Math.Clamp((movesB + RestlessEven) / (movesA + movesB + 2f * RestlessEven), 0f, 1f);
        var keep = previous;
        if (continued && firm > 0f && keptA != Vector3.Zero && keptB != Vector3.Zero && (keptA * withA - keptB * (1f - withA)).LengthSquared() > 0.0625f)
        {
            var mixed = Vector3.Lerp(previous, Vector3.Normalize(keptA * withA - keptB * (1f - withA)), firm);
            if (mixed.LengthSquared() > 0.25f)
                keep = Vector3.Normalize(mixed);
        }

        var apart = Vector3.Lerp(second.GripWorld - first.GripWorld, second.ShoulderWorld - first.ShoulderWorld, firm);

        var rollA = continued ? HeldRoll(first, forearmA, palmA, previous) : float.NaN;
        var rollB = continued ? HeldRoll(second, forearmB, palmB, -previous) : float.NaN;
        var (helpA, helpB) = (HelpOf(first, meet), HelpOf(second, meet));
        var contact = HandShape.ContactNormal(forearmA, palmA, forearmB, palmB, apart, keep, previous, rollA, rollB, out var way, out var fits, helpA, helpB, withA);
        if (continued)
        {
            var eased = HandShape.RollToward(previous, contact, HandShape.Around(forearmA, forearmB), share, way);
            contact = float.IsFinite(eased.X + eased.Y + eased.Z) && eased.LengthSquared() > 0.25f ? eased : contact;
        }

        var wrung = TooFarRolled(first, helpA) || TooFarRolled(second, helpB);
        if ((!fits || wrung) && firm > 0f)
            RestWrists(first, second);

        var fingers = Vector3.Zero;
        var other = Vector3.Zero;
        if (HandShape.Crossing(contact, forearmA, forearmB, previousFingers, previousOther, out var wantedA, out var wantedB))
        {
            if (firm > 0f && previousFingers != Vector3.Zero && previousOther != Vector3.Zero)
            {
                var flatA = previousFingers - contact * Vector3.Dot(previousFingers, contact);
                var flatB = previousOther - contact * Vector3.Dot(previousOther, contact);
                if (flatA.LengthSquared() > 0.01f && flatB.LengthSquared() > 0.01f)
                {
                    var was = HandShape.Signed(Vector3.Normalize(flatA), Vector3.Normalize(flatB), contact);
                    var now = HandShape.Signed(wantedA, wantedB, contact);
                    var change = Wrap(now - was);
                    var kept = Math.Clamp(change, -2f * CrossKept * DeformMath.RadiansPerDegree, 2f * CrossKept * DeformMath.RadiansPerDegree) * firm;
                    if (float.IsFinite(kept) && kept != 0f)
                    {
                        wantedA = Vector3.Transform(wantedA, Quaternion.CreateFromAxisAngle(contact, 0.5f * kept));
                        wantedB = Vector3.Transform(wantedB, Quaternion.CreateFromAxisAngle(contact, -0.5f * kept));
                    }
                }
            }

            fingers = previousFingers != Vector3.Zero ? Toward(previousFingers, wantedA, share, contact) : wantedA;
            other = previousOther != Vector3.Zero ? Toward(previousOther, wantedB, share, contact) : wantedB;
        }

        first.Contact = contact;
        first.ContactFingers = fingers;
        first.ContactFingersOther = other;
        first.ContactWith = second;
        first.ContactStep = stepCount;
    }

    /// <summary> How far round its forearm a hand's palm is turned from its own way to face <paramref name="facing"/>, in radians, counted on through half a turn as its
    /// wrist has gone (<see cref="HandState.WristRoll"/>); not a number where that is not known. </summary>
    private float HeldRoll(HandState hand, Vector3 forearm, Vector3 palm, Vector3 facing)
    {
        if (hand.WristStep < stepCount - 1)
            return float.NaN;

        var roll = HandShape.Roll(forearm, palm, facing);
        var was = hand.WristRoll + (hand.HeldForearmStep >= stepCount - 1 ? hand.HeldForearmShown : 0f);
        return float.IsFinite(roll) && float.IsFinite(was) ? roll + 2f * MathF.PI * MathF.Round((was - roll) / (2f * MathF.PI)) : float.NaN;
    }

    /// <summary> A hand's wrist, as last shown, is rolled as far round as a held wrist goes (<see cref="HandShape.RollKeep"/>) and its upper arm has no more to add. </summary>
    private bool TooFarRolled(HandState hand, in HandShape.RollHelp help)
        => hand.WristStep >= stepCount - 1 && float.IsFinite(hand.WristRoll)
           && MathF.Abs(hand.WristRoll) >= HandShape.RollKeep * DeformMath.RadiansPerDegree + MathF.Max(0f, help.Most - help.Taken * MathF.Sign(hand.WristRoll));

    /// <summary> What a hand's upper arm can do for its roll, held at <paramref name="meet"/> (see <see cref="ShoulderHelps"/>). </summary>
    private HandShape.RollHelp HelpOf(HandState hand, Vector3 meet)
    {
        if (!hand.HasPalm || !hand.Setup.FacePalms || hand.Owner.Editor is not { } editor || (hand.Partner is { } beside && WalkHolds(hand, beside)))
            return default;

        var most = ShoulderHelps(hand, editor.ToModel(meet) - Vector3.Transform(hand.GripInHand, hand.RestEnd.Rot));
        return new HandShape.RollHelp(hand.ArmStep >= stepCount - 1 && hand.WristStep >= stepCount - 1 && float.IsFinite(hand.ShoulderRoll) ? hand.ShoulderRoll : 0f, most);
    }

    /// <summary> Whether two hands that do not hold yet could: where they would meet, the way they would lie palm to palm rolls neither wrist further than a wrist goes, with
    /// <paramref name="spare"/> degrees to spare. Hands without a palm, or not set to face palms, always can. </summary>
    private bool WristsFit(HandState a, HandState b, Vector3 meet, float spare = 0f)
    {
        if (!a.HasPalm || !b.HasPalm || !a.Setup.FacePalms || !b.Setup.FacePalms || a.Owner.Editor == null || b.Owner.Editor == null)
            return true;

        var (first, second) = a.Id < b.Id ? (a, b) : (b, a);
        Expect(first, meet, 0f, out var forearmA, out var palmA, out _);
        Expect(second, meet, 0f, out var forearmB, out var palmB, out _);
        HandShape.ContactNormal(forearmA, palmA, forearmB, palmB, second.GripWorld - first.GripWorld, Vector3.Zero, Vector3.Zero, float.NaN, float.NaN, out _, out var fits,
            HelpOf(first, meet) with { Taken = 0f }, HelpOf(second, meet) with { Taken = 0f }, tighter: spare);
        return fits;
    }

    /// <summary> Whether a hand's arm can hold a hand at <paramref name="meet"/> (world) as an arm does. </summary>
    internal static bool ArmFits(HandState hand, Vector3 meet)
    {
        if (!hand.Standard || hand.Owner.Editor is not { } editor || !OwnFrame(hand, out var side, out var front, out _))
            return true;
        if (!(-Vector3.Dot(meet - hand.ShoulderWorld, front) > InBehindCheck * editor.WorldPerModel))
            return true;

        var solve = SolveArm(hand, editor.ToModel(meet), Vector3.Zero, Vector3.Zero, facing: false, 1f, forHold: true);
        var upper = solve.Elbow - hand.RestUpper.Pos;
        if (!solve.IsFinite || upper.LengthSquared() < 1e-10f)
            return true;

        var way = Vector3.Normalize(editor.DirectionToWorld(upper));
        return !(-Vector3.Dot(way, front) > MathF.Sin(InBehindFrom * DeformMath.RadiansPerDegree) && -Vector3.Dot(way, side) > InBehindMost)
               && !RaisedBehind(hand, upper, hand.RestLower.Pos - hand.RestUpper.Pos);
    }

    /// <summary> See <see cref="ArmFits"/>: degrees; the sine of an angle; and how far behind the shoulder the hands have to meet for it to be looked at. </summary>
    private const float InBehindFrom = 30f, InBehindMost = 0.4f, InBehindCheck = 0.02f;

    /// <summary> Whether a hold between <paramref name="a"/> and <paramref name="b"/> at <paramref name="meet"/> (world) would leave both arms with their upper arms down. </summary>
    private bool TakeStaysDown(HandState a, HandState b, Vector3 meet)
    {
        var (lookA, lookB) = (TakeLooked(a, meet), TakeLooked(b, meet));
        if (!lookA && !lookB)
            return true;

        var key = PairKey(a, b);
        var (first, second) = a.Id < b.Id ? (a, b) : (b, a);
        var seen = new TakeLook(pairClock, false, TakeSeen.Of(first, meet), TakeSeen.Of(second, meet));
        if (takeLooks.TryGetValue(key, out var looked) && looked.Holds(seen))
            return looked.Down;

        var down = PlayTakes(a, b, meet, lookA, lookB);
        takeLooks[key] = seen with { Down = down };
        if (takeLooks.Count > TakeLooksKept)
        {
            restKeys.Clear();
            foreach (var (k, v) in takeLooks)
            {
                if (pairClock - v.At > TakeLookFor)
                    restKeys.Add(k);
            }

            foreach (var k in restKeys)
                takeLooks.Remove(k);
        }

        return down;
    }

    /// <summary> What <see cref="TakeStaysDown"/> said for a pair, when (by the pairing clock, in seconds), and how the two stood then. </summary>
    private readonly record struct TakeLook(double At, bool Down, TakeSeen First, TakeSeen Second)
    {
        public bool Holds(in TakeLook now) => now.At - At < TakeLookFor && First.Near(now.First) && Second.Near(now.Second);
    }

    /// <summary> For a <see cref="TakeLook"/>, one of the two: the meeting point, and the elbow and wrist as the animation has them, seen from its shoulder (see SeenFromShoulder). </summary>
    private readonly record struct TakeSeen(Vector3 Meet, Vector3 Elbow, Vector3 Wrist)
    {
        public static TakeSeen Of(HandState hand, Vector3 meet)
        {
            var editor = hand.Owner.Editor!;
            return new TakeSeen(SeenFromShoulder(hand, meet), SeenFromShoulder(hand, editor.ToWorld(hand.RestLower.Pos)), SeenFromShoulder(hand, editor.ToWorld(hand.RestEnd.Pos)));
        }

        public bool Near(in TakeSeen now)
            => Vector3.Distance(Meet, now.Meet) < TakeLookMoved && Vector3.Distance(Elbow, now.Elbow) < TakeLookMoved && Vector3.Distance(Wrist, now.Wrist) < TakeLookMoved;
    }

    private readonly Dictionary<(int, int), TakeLook> takeLooks = new();

    /// <summary> See <see cref="TakeLook"/>: seconds; arm's reaches; and how many pairs are kept before those older than that go. </summary>
    private const float TakeLookFor = 1f, TakeLookMoved = 0.03f;
    private const int TakeLooksKept = 32;

    /// <summary> <see cref="TakeStaysDown"/> worked out: each arm it looks at played through. </summary>
    private bool PlayTakes(HandState a, HandState b, Vector3 meet, bool lookA, bool lookB)
    {
        var (first, second) = a.Id < b.Id ? (a, b) : (b, a);
        var (contact, fingersFirst, fingersSecond) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var facing = first.HasPalm && second.HasPalm && first.Setup.FacePalms && second.Setup.FacePalms;
        if (facing)
        {
            Expect(first, meet, 0f, out var forearmA, out var palmA, out _);
            Expect(second, meet, 0f, out var forearmB, out var palmB, out _);
            contact = HandShape.ContactNormal(forearmA, palmA, forearmB, palmB, second.GripWorld - first.GripWorld, Vector3.Zero, Vector3.Zero, float.NaN, float.NaN, out _, out _,
                HelpOf(first, meet) with { Taken = 0f }, HelpOf(second, meet) with { Taken = 0f });
            facing = contact != Vector3.Zero && float.IsFinite(contact.X + contact.Y + contact.Z);
            if (facing && !HandShape.Crossing(contact, forearmA, forearmB, Vector3.Zero, Vector3.Zero, out fingersFirst, out fingersSecond))
                (fingersFirst, fingersSecond) = (Vector3.Zero, Vector3.Zero);
        }

        var hollow = MathF.Max(a.Thenar, b.Thenar);
        bool Plays(HandState hand, bool looked)
        {
            if (!looked)
                return true;

            var isFirst = ReferenceEquals(hand, first);
            var mine = facing ? (isFirst ? contact : -contact) : Vector3.Zero;
            var fingers = isFirst ? fingersFirst : fingersSecond;
            return PlayTake(hand, meet - mine * (HandShape.HalfThickness * hand.PalmLength + 0.5f * hollow), mine, fingers, facing);
        }

        return Plays(a, lookA) && Plays(b, lookB);
    }

    /// <summary> Whether <see cref="TakeStaysDown"/> looks at this hand's arm for a hold at <paramref name="meet"/> (world). </summary>
    private static bool TakeLooked(HandState hand, Vector3 meet)
        => hand.Standard && hand.Owner.Editor is { } editor && OwnFrame(hand, out _, out var front, out _)
           && Vector3.Dot(meet - hand.ShoulderWorld, front) < TakeLookFront * editor.WorldPerModel;

    /// <summary> One arm of <see cref="TakeStaysDown"/>: the take played through toward <paramref name="target"/> (world). </summary>
    private static bool PlayTake(HandState hand, Vector3 target, Vector3 palm, Vector3 fingers, bool facing)
    {
        var editor = hand.Owner.Editor!;
        var arm = (hand.ArmSide, hand.ArmUpper, hand.ArmLower, hand.ForearmRoll, hand.ShoulderRoll, hand.ArmStep);
        var wrist = (hand.WristJoint, hand.WristOff, hand.WristRoll, hand.WristTwist, hand.WristStep, hand.HeldForearm, hand.HeldForearmShown, hand.HeldForearmStep);
        try
        {
            (hand.ArmStep, hand.WristStep, hand.HeldForearmStep, hand.ForearmRoll, hand.ShoulderRoll) = (-10, -10, -10, 0f, 0f);
            var (from, to) = (editor.ToModel(ClearFrom(hand)), editor.ToModel(target));
            var (palmModel, fingersModel) = (facing ? editor.DirectionToModel(palm) : Vector3.Zero, facing && fingers != Vector3.Zero ? editor.DirectionToModel(fingers) : Vector3.Zero);
            var animated = hand.RestLower.Pos - hand.RestUpper.Pos;
            var (weight, speed, raised) = (0f, 0f, 0f);
            for (var step = 0; step < TakeSteps; step++)
            {
                weight = DeformMath.Ease(weight, 1f, ref speed, TakeStep, TakeSeconds);
                var solve = SolveArm(hand, Vector3.Lerp(from, to, weight), palmModel, fingersModel, facing, weight, step, TakeStep, forHold: true);
                if (!solve.IsFinite)
                    return true;

                raised = weight >= UpBehindHeld - TakeSpare && RaisedBehind(hand, solve.Elbow - hand.RestUpper.Pos, animated, TakeSpareDegrees) ? raised + TakeStep : 0f;
                if (raised >= TakeRaisedFor)
                    return false;

                (hand.ArmSide, hand.ForearmRoll, hand.ShoulderRoll, hand.ArmStep) = (solve.Side, solve.ForearmRoll, solve.ShoulderRoll, step);
                hand.ArmUpper = Quaternion.Normalize(solve.TurnUpper * hand.RestUpper.Rot);
                hand.ArmLower = Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot);
                if (facing)
                    (hand.WristJoint, hand.WristOff, hand.WristRoll, hand.WristTwist, hand.WristStep, hand.HeldForearm, hand.HeldForearmShown, hand.HeldForearmStep)
                        = (solve.Joint, solve.Off, solve.Roll, solve.Twist, step, solve.HeldForearm, solve.HeldForearmShown, step);
            }

            return true;
        }
        finally
        {
            (hand.ArmSide, hand.ArmUpper, hand.ArmLower, hand.ForearmRoll, hand.ShoulderRoll, hand.ArmStep) = arm;
            (hand.WristJoint, hand.WristOff, hand.WristRoll, hand.WristTwist, hand.WristStep, hand.HeldForearm, hand.HeldForearmShown, hand.HeldForearmStep) = wrist;
        }
    }

    /// <summary> See <see cref="TakeStaysDown"/>: the step it plays the take at, and how long the hold takes to come on, in seconds; how much less of a hold, and how many
    /// degrees less raised, count already; how far ahead of the shoulder, in metres, an arm is still looked at; and for how long, in seconds, it may be up. </summary>
    private const float TakeStep = 1f / 30f, TakeSeconds = 0.25f, TakeSpare = 0.1f, TakeSpareDegrees = 8f, TakeLookFront = 0.1f, TakeRaisedFor = 0.1f;
    private const int TakeSteps = 18;

    /// <summary> A firm hold does not stay where the arm holding it has had its upper arm raised up behind the shoulder for <see cref="UpBehindAfter"/> seconds (see <see cref="RaisedBehind"/>): the two let go. </summary>
    private bool UpBehind(HandState hand)
        => hand.UpBehindStep >= stepCount - 1 && hand.UpBehindFor >= UpBehindAfter && !(hand.Partner is { } with && WalkHolds(hand, with));

    /// <summary> Whether an arm's upper arm (<paramref name="upper"/>, model space, shoulder to elbow) is raised up behind the shoulder where the animation's own
    /// (<paramref name="animated"/>) is not; <paramref name="spare"/>, in degrees, has it count that much sooner. </summary>
    private static bool RaisedBehind(HandState hand, Vector3 upper, Vector3 animated, float spare = 0f)
    {
        if (!hand.Standard || hand.Owner.Editor is not { } editor || !OwnFrame(hand, out var sideWorld, out var frontWorld, out _))
            return false;
        if (upper.LengthSquared() < 1e-10f || animated.LengthSquared() < 1e-10f)
            return false;

        var side = Vector3.Normalize(editor.DirectionToModel(sideWorld));
        var front = Vector3.Normalize(editor.DirectionToModel(frontWorld));
        var up = Vector3.Normalize(hand.IsRight ? Vector3.Cross(side, front) : Vector3.Cross(front, side));
        bool Raised(Vector3 way, out float back)
        {
            way = Vector3.Normalize(way);
            var behind = -Vector3.Dot(way, front);
            back = MathF.Atan2(behind, -Vector3.Dot(way, up)) / DeformMath.RadiansPerDegree;
            return (MathF.Abs(Vector3.Dot(way, side)) < UpBehindSide && back > UpBehindFrom - spare) || (Vector3.Dot(way, up) > UpBehindHigh - spare * DeformMath.RadiansPerDegree && behind > UpBehindBack - spare * DeformMath.RadiansPerDegree);
        }

        return Raised(upper, out var mine) && !Raised(animated, out var own) && mine > own + UpBehindPast - spare && float.IsFinite(mine);
    }

    /// <summary> See <see cref="RaisedBehind"/> and <see cref="UpBehind"/>: degrees; the sine of an angle; degrees; seconds; and how much of a hold there has to be for it to count. </summary>
    private const float UpBehindFrom = 85f, UpBehindSide = 0.6f, UpBehindPast = 15f, UpBehindAfter = 0.15f, UpBehindHeld = 0.95f;

    /// <summary> See <see cref="RaisedBehind"/>: how far above the shoulder, and behind the line of the shoulders. </summary>
    private const float UpBehindHigh = 0.05f, UpBehindBack = 0.5f;

    /// <summary> A pair that would have firm holds given up for it (see <see cref="Contest"/>) has to suit both wrists with this many degrees to spare. </summary>
    private const float ContestRollSpare = 15f;

    private readonly Dictionary<(int, int), (long Step, bool Fits)> busyFits = new();

    /// <summary> <see cref="WristsFit"/> for a pair of which a hand holds another firmly (with <see cref="ContestRollSpare"/>), worked out anew every <see cref="BusyFitsEvery"/> frames. </summary>
    private bool BusyWristsFit(HandState a, HandState b, (int, int) key, Vector3 meet)
    {
        if (busyFits.TryGetValue(key, out var known) && stepCount - known.Step < BusyFitsEvery && known.Step <= stepCount)
            return known.Fits;

        var fits = WristsFit(a, b, meet, ContestRollSpare);
        busyFits[key] = (known.Step > 0 && stepCount - known.Step < 2 * BusyFitsEvery ? known.Step + BusyFitsEvery : stepCount - ((key.Item1 + key.Item2) & (BusyFitsEvery - 1)), fits);
        if (busyFits.Count > 64)
        {
            restKeys.Clear();
            foreach (var (seen, (step, _)) in busyFits)
            {
                if (stepCount - step >= BusyFitsEvery)
                    restKeys.Add(seen);
            }

            foreach (var gone in restKeys)
                busyFits.Remove(gone);
        }

        return fits;
    }

    private const int BusyFitsEvery = 4;

    /// <summary> How much a hand's own animation is moving its arm about just now, in degrees a second. </summary>
    private float Restless(HandState hand, float dt)
    {
        if (hand.RestlessStep == stepCount)
            return hand.Restless;

        var forearm = hand.RestEnd.Pos - hand.RestLower.Pos;
        forearm = forearm.LengthSquared() > 1e-12f ? Vector3.Normalize(forearm) : Vector3.Zero;
        var palm = hand.HasPalm ? hand.PalmModel : Vector3.Zero;
        var rate = 0f;
        if (hand.RestlessStep == stepCount - 1 && dt > 0f && forearm != Vector3.Zero && hand.RestlessForearm != Vector3.Zero)
        {
            rate = DeformMath.AngleDegrees(forearm, hand.RestlessForearm) / dt;
            if (palm != Vector3.Zero && hand.RestlessPalm != Vector3.Zero)
                rate = MathF.Max(rate, DeformMath.AngleDegrees(palm, hand.RestlessPalm) / dt);
        }
        else
        {
            hand.Restless = 0f;
        }

        if (!float.IsFinite(rate))
            rate = 0f;
        hand.Restless = MathF.Max(MathF.Min(rate, RestlessMost), hand.Restless * MathF.Exp(-MathF.Max(dt, 0f) / RestlessFalls));
        (hand.RestlessForearm, hand.RestlessPalm, hand.RestlessStep) = (forearm, palm, stepCount);
        return hand.Restless;
    }

    /// <summary> See <see cref="Restless"/>: seconds; the most it counts, in degrees a second. </summary>
    private const float RestlessFalls = 0.6f, RestlessMost = 720f, RestlessEven = 60f;

    /// <summary> How far each wrist of a firm hold bends sideways, in degrees. </summary>
    private const float CrossKept = 5f;

    /// <summary> How slowly a hold whose wrists would have to turn too far lets go, as <see cref="DeformMath.Ease"/> takes it, in seconds. </summary>
    private const float TooFarFade = 0.6f;

    /// <summary> A unit direction moved a share of the way to another, kept at a right angle to <paramref name="flatTo"/> when one is given. </summary>
    private static Vector3 Toward(Vector3 from, Vector3 to, float share, Vector3 flatTo)
    {
        var eased = DeformMath.TurnToward(from, to, DeformMath.AngleDegrees(from, to) * share);
        if (flatTo != Vector3.Zero)
            eased -= flatTo * Vector3.Dot(eased, flatTo);
        return eased.LengthSquared() > 1e-4f && float.IsFinite(eased.X + eased.Y + eased.Z) ? Vector3.Normalize(eased) : to;
    }

    /// <summary> Which way the forearm points and the palm faces once the arm has brought the hand to the meeting point, before any turning of the wrist. </summary>
    private void Expect(HandState hand, Vector3 meet, float dt, out Vector3 forearm, out Vector3 palm, out Vector3 keptPalm)
    {
        var editor = hand.Owner.Editor!;
        forearm = hand.ForearmWorld;
        palm = hand.PalmWorld;
        keptPalm = Vector3.Zero;

        var solve = SolveArm(hand, editor.ToModel(meet), Vector3.Zero, Vector3.Zero, facing: false, 1f, stepCount, dt, forHold: true);
        var along = solve.Wrist - solve.Elbow;
        if (!solve.IsFinite || along.LengthSquared() < 1e-10f)
            return;

        forearm = editor.DirectionToWorld(Vector3.Normalize(along));
        palm = editor.DirectionToWorld(Vector3.Normalize(Vector3.Transform(hand.PalmModel, solve.TurnLower)));
        if (hand.WristStep >= stepCount - 1)
        {
            var share = hand.HeldForearmStep >= stepCount - 1 && hand.HeldForearmShown != 0f ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(along), hand.HeldForearmShown) : Quaternion.Identity;
            var forearmBone = Quaternion.Normalize(share * solve.TurnLower * hand.RestLower.Rot);
            var held = Quaternion.Normalize(forearmBone * hand.WristJoint * Quaternion.Conjugate(hand.RestEnd.Rot));
            keptPalm = editor.DirectionToWorld(Vector3.Normalize(Vector3.Transform(hand.PalmModel, held)));
        }
    }

    /// <summary> Hands that hold nothing do not hang inside each other. </summary>
    private void KeepClear(IReadOnlyList<Member> members, bool allowed, float dt)
    {
        clearHands.Clear();
        foreach (var member in members)
        {
            if (!member.Ready || member.Editor is not { } editor)
                continue;

            foreach (var hand in member.Hands)
            {
                if (!hand.Found || !hand.Standard || !hand.HasPalm || !(hand.PalmLength > 1e-4f))
                    continue;

                var plain = hand.Act == null && !InHug(hand) && hand.Spot == null && hand.WantedSpot == null && hand.PinOwner == null;
                var free = plain && hand.Partner == null && hand.Wanted == null;
                var held = hand.Partner != null && ReferenceEquals(hand.Partner, hand.Wanted) && hand.Weight >= 0.999f;
                var moves = plain && !held && allowed && member.Setup.Holding && hand.Setup.Enabled && MayTake(hand, HandUse.Holding);
                var shown = !free && hand.ShownStep == stepCount - 1 && hand.ShownFingersModel != Vector3.Zero;
                var middle = shown ? editor.ToWorld(hand.ShownGripModel - hand.ClearShown) : hand.GripBaseWorld;
                var fingers = editor.DirectionToWorld(shown ? hand.ShownFingersModel : hand.FingersModel);
                if (!float.IsFinite(middle.X + middle.Y + middle.Z + fingers.X + fingers.Y + fingers.Z) || fingers.LengthSquared() < 0.25f)
                    continue;

                fingers = Vector3.Normalize(fingers);
                clearHands.Add((hand, middle - fingers * (ClearBack * hand.PalmLength), middle + fingers * (ClearAhead * hand.PalmLength), ClearRound * hand.PalmLength, free, moves));
            }
        }

        foreach (var (hand, from, to, radius, free, moves) in clearHands)
        {
            var editor = hand.Owner.Editor!;
            var aside = Vector3.Zero;
            if (moves)
            {
                foreach (var (other, otherFrom, otherTo, otherRadius, otherFree, otherMoves) in clearHands)
                {
                    if (ReferenceEquals(other.Owner, hand.Owner) || ReferenceEquals(other, hand.Partner) || ReferenceEquals(other, hand.Wanted))
                        continue;

                    var reach = 0.5f * (Vector3.Distance(from, to) + Vector3.Distance(otherFrom, otherTo)) + radius + otherRadius + ClearBy;
                    if (Vector3.DistanceSquared(from + to, otherFrom + otherTo) > 4f * reach * reach)
                        continue;

                    if (ReferenceEquals(other, hand.Reserved) || PledgeOf(hand, other) > 0)
                        continue;

                    if (!MayLink(hand.Owner, other.Owner) || TakenAway(other) || ReferenceEquals(hand.ResumeHand, other) || ReferenceEquals(other.ResumeHand, hand))
                        continue;
                    if (!other.Setup.Enabled || !other.Owner.Setup.Holding)
                        continue;
                    if (Vector3.DistanceSquared(BodyMiddle(hand), BodyMiddle(other)) < ClearBodies * ClearBodies)
                        continue;

                    var key = PairKey(hand, other);
                    if (otherFree && handsNear.TryGetValue(key, out var near) && near.Step == stepCount && near.Seconds < TakeAfter + ClearWaits)
                        continue;

                    Closest(from, to, otherFrom, otherTo, out var mine, out var theirs);
                    var apart = mine - theirs;
                    var gap = apart.Length() - radius - otherRadius;
                    if (!(gap < ClearBy))
                        continue;

                    if (apart.LengthSquared() < 1e-8f)
                        apart = hand.GripBaseWorld - other.GripBaseWorld;
                    if (apart.LengthSquared() < 1e-8f)
                        apart = hand.ShoulderWorld - other.ShoulderWorld;
                    if (apart.LengthSquared() < 1e-8f || !float.IsFinite(apart.X + apart.Y + apart.Z))
                        continue;

                    aside += Vector3.Normalize(apart) * ((ClearBy - gap) * (otherMoves && otherFree && free ? 0.5f : 1f));
                }

                var far = aside.Length();
                if (far > ClearMost)
                    aside *= ClearMost / far;

                if (aside != Vector3.Zero)
                    aside = OutOfBodies(members, hand, from, to, aside);
            }

            var wanted = editor.DirectionToModel(aside) / MathF.Max(editor.WorldPerModel, 1e-4f);
            var change = (wanted - hand.Clear) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / ClearSettle));
            var most = ClearFastest * MathF.Max(dt, 0f) / MathF.Max(editor.WorldPerModel, 1e-4f);
            if (change.Length() > most)
                change *= most / change.Length();

            if (change != Vector3.Zero && (hand.Clear != Vector3.Zero || wanted != Vector3.Zero))
            {
                var scale = editor.WorldPerModel;
                change = editor.DirectionToModel(StepOutOfBodies(members, hand, from, to, editor.DirectionToWorld(hand.Clear) * scale, editor.DirectionToWorld(change) * scale)) / MathF.Max(scale, 1e-4f);
            }

            hand.Clear += change;
            if (!float.IsFinite(hand.Clear.X + hand.Clear.Y + hand.Clear.Z) || (wanted == Vector3.Zero && hand.Clear.Length() * editor.WorldPerModel < 2e-4f))
                hand.Clear = Vector3.Zero;
        }

        ClearHolds(members, allowed, dt);
    }

    private readonly List<(Vector3 Hips, Vector3 Neck, float Round)> clearTorsos = new();
    private long clearTorsosStep = -10;
    private readonly Vector3[] clearPoints = new Vector3[8], clearAt = new Vector3[8], clearMoved = new Vector3[8];
    private HandState? clearHand;

    /// <summary> The way a hand would go aside to keep clear of other hands (world metres), less what of it would take the hand deeper into a body than it is already. </summary>
    private Vector3 OutOfBodies(IReadOnlyList<Member> members, HandState hand, Vector3 from, Vector3 to, Vector3 aside)
        => KeptOutOfBodies(members, hand, from, to, Vector3.Zero, aside, TorsoEase);

    /// <summary> One frame's step of a hand kept clear (see <see cref="KeepClear"/>), from <paramref name="at"/> by <paramref name="step"/> (world metres), as <see cref="OutOfBodies"/>. </summary>
    private Vector3 StepOutOfBodies(IReadOnlyList<Member> members, HandState hand, Vector3 from, Vector3 to, Vector3 at, Vector3 step)
    {
        if (Vector3.Dot(at + step, at + step) <= Vector3.Dot(at, at))
            return step;

        var kept = KeptOutOfBodies(members, hand, from, to, at, step, 0f);
        if (kept.LengthSquared() < StepStuck * StepStuck * step.LengthSquared() && at != Vector3.Zero && Deeper(clearPointsSpan, Vector3.Zero, at) > 0f)
            return -at * MathF.Min(1f, step.Length() / at.Length());
        return kept;
    }

    /// <summary> What share of a kept-clear hand's step has to be left once it keeps out of bodies, for it not to count as stuck (see <see cref="StepOutOfBodies"/>). </summary>
    private const float StepStuck = 0.3f;

    private Vector3 KeptOutOfBodies(IReadOnlyList<Member> members, HandState hand, Vector3 from, Vector3 to, Vector3 at, Vector3 move, float ease)
    {
        ReadTorsos(members);
        if (clearTorsos.Count == 0 || move == Vector3.Zero)
            return move;

        var points = ClearPointsOf(hand, from, to);
        var now = MovePoints(points, at, clearAt);
        var moved = MovePoints(points, at + move, clearMoved);
        foreach (var (hips, neck, round) in clearTorsos)
        {
            var deeper = TorsoDeeper(points, now, moved, hips, neck, round, out var deepest);
            if (!(deeper > -ease))
                continue;

            var outward = deepest - ClosestOn(deepest, hips, neck);
            if (outward.LengthSquared() < 1e-8f)
                continue;

            outward = Vector3.Normalize(outward);
            var inward = Vector3.Dot(move, outward);
            if (inward < 0f)
            {
                move -= outward * (inward * (ease > 0f ? DeformMath.SmoothStep(-ease, 0f, deeper) : 1f));
                moved = MovePoints(points, at + move, clearMoved);
            }
        }

        if (Deeper(points, at, move) <= 0f)
            return move;

        var (good, bad) = (0f, 1f);
        for (var pass = 0; pass < 8; pass++)
        {
            var middle = (good + bad) * 0.5f;
            if (Deeper(points, at, move * middle) <= 0f)
                good = middle;
            else
                bad = middle;
        }

        return move * good;
    }

    /// <summary> Each body's trunk this frame, for <see cref="OutOfBodies"/>. </summary>
    private void ReadTorsos(IReadOnlyList<Member> members)
    {
        if (clearTorsosStep != stepCount)
        {
            clearTorsosStep = stepCount;
            clearTorsos.Clear();
            for (var i = 0; i < members.Count; i++)
            {
                var member = members[i];
                if (!member.Ready || member.Editor is not { } editor)
                    continue;

                var hips = editor.Find("j_kosi");
                var neck = editor.Find("j_kubi");
                if (!hips.Valid || !neck.Valid || !editor.TryGet(hips, out var low) || !editor.TryGet(neck, out var high))
                    continue;

                var (a, b) = (editor.ToWorld(low.Pos), editor.ToWorld(high.Pos));
                if (float.IsFinite(a.X + a.Y + a.Z + b.X + b.Y + b.Z))
                    clearTorsos.Add((a, b, TorsoRound * editor.WorldPerModel));
            }
        }
    }

    /// <summary> A hand's points for <see cref="OutOfBodies"/>, where the animation has them now: the two ends of its bar, its wrist, and the last joint of each finger and the thumb. </summary>
    private ReadOnlySpan<Vector3> ClearPointsOf(HandState hand, Vector3 from, Vector3 to)
    {
        var points = clearPoints.AsSpan();
        var count = 0;
        points[count++] = from;
        points[count++] = to;
        clearHand = hand;
        if (hand.Owner.Editor is { } own)
        {
            if (own.TryGet(hand.End, out var wrist))
                points[count++] = own.ToWorld(wrist.Pos);
            for (var finger = HandState.Thumb; finger <= HandState.Little && count < points.Length; finger++)
            {
                var joints = Math.Min(hand.FingerJoints[finger], 3);
                if (joints > 0 && own.TryGet(hand.Fingers[finger * 3 + joints - 1], out var tip))
                    points[count++] = own.ToWorld(tip.Pos);
            }
        }

        clearPointsCount = count;
        return points[..count];
    }

    private int clearPointsCount;

    /// <summary> The points <see cref="ClearPointsOf"/> gave last. </summary>
    private ReadOnlySpan<Vector3> clearPointsSpan => clearPoints.AsSpan(0, clearPointsCount);

    /// <summary> How much deeper into any body's trunk a point of a hand goes, moved by <paramref name="move"/> on from <paramref name="at"/>, than it is there and than the
    /// animation has it, in metres, at the most; zero or less where none does. </summary>
    private float Deeper(ReadOnlySpan<Vector3> points, Vector3 at, Vector3 move)
    {
        var now = MovePoints(points, at, clearAt);
        var moved = MovePoints(points, at + move, clearMoved);
        var most = float.MinValue;
        foreach (var (hips, neck, round) in clearTorsos)
            most = MathF.Max(most, TorsoDeeper(points, now, moved, hips, neck, round, out _));
        return most;
    }

    /// <summary> A hand's points as they go when its grip point is moved by <paramref name="move"/> (see <see cref="MovedHand"/>), into <paramref name="into"/>. </summary>
    private ReadOnlySpan<Vector3> MovePoints(ReadOnlySpan<Vector3> points, Vector3 move, Vector3[] into)
    {
        MovedHand(move, out var wrist, out var wristNow, out var turn);
        for (var k = 0; k < points.Length; k++)
            into[k] = wristNow + Vector3.Transform(points[k] - wrist, turn);
        return into.AsSpan(0, points.Length);
    }

    /// <summary> How a kept-clear hand (the one of <see cref="ClearPointsOf"/>) is moved when its grip point is moved by <paramref name="move"/> (world metres). </summary>
    private void MovedHand(Vector3 move, out Vector3 wristWas, out Vector3 wristNow, out Quaternion turn)
    {
        (wristWas, wristNow, turn) = (Vector3.Zero, move, Quaternion.Identity);
        if (clearHand is not { } hand || hand.Owner.Editor is not { } editor)
            return;

        var (shoulder, elbow, wrist) = (hand.RestUpper.Pos, hand.RestLower.Pos, hand.RestEnd.Pos);
        wristWas = editor.ToWorld(wrist);
        wristNow = wristWas + move;
        if (move == Vector3.Zero)
            return;

        var grip = hand.GripModel + editor.DirectionToModel(move) / MathF.Max(editor.WorldPerModel, 1e-4f);
        var inHand = hand.GripModel - wrist;
        var hold = Quaternion.Identity;
        var newWrist = wrist;
        for (var pass = 0; pass < 2; pass++)
        {
            var target = grip - Vector3.Transform(inHand, hold);
            var line = ReachSolver.Direction(shoulder, wrist, target);
            var side = OwnSide(shoulder, elbow, wrist, line, out _);
            ReachSolver.Solve(shoulder, elbow, wrist, target, out var newElbow, out newWrist, side);
            var upper = DeformMath.FromTo(Vector3.Normalize(elbow - shoulder), Vector3.Normalize(newElbow - shoulder));
            var carried = Vector3.Transform(Vector3.Normalize(wrist - elbow), upper);
            hold = Quaternion.Normalize(DeformMath.FromTo(carried, Vector3.Normalize(newWrist - newElbow)) * upper);
        }

        if (!float.IsFinite(newWrist.X + newWrist.Y + newWrist.Z + hold.X + hold.Y + hold.Z + hold.W))
            return;

        wristNow = editor.ToWorld(newWrist);
        turn = Quaternion.Normalize(editor.RootRotation * hold * Quaternion.Conjugate(editor.RootRotation));
    }

    /// <summary> How much deeper into one trunk (a bar from hips to neck this thick) a point of a hand goes. </summary>
    private static float TorsoDeeper(ReadOnlySpan<Vector3> points, ReadOnlySpan<Vector3> at, ReadOnlySpan<Vector3> moved, Vector3 hips, Vector3 neck, float round, out Vector3 deepest)
    {
        var most = float.MinValue;
        deepest = Vector3.Zero;
        for (var k = 0; k < points.Length; k++)
        {
            var (point, now, then) = (points[k], at[k], moved[k]);
            var was = MathF.Max(MathF.Max(round - Vector3.Distance(point, ClosestOn(point, hips, neck)), 0f) + TorsoSlack, round - Vector3.Distance(now, ClosestOn(now, hips, neck)));
            var deeper = round - Vector3.Distance(then, ClosestOn(then, hips, neck)) - was;
            if (deeper > most)
                (most, deepest) = (deeper, then);
        }

        return most;
    }

    /// <summary> The point of a straight piece nearest a point. </summary>
    private static Vector3 ClosestOn(Vector3 point, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var t = Math.Clamp(Vector3.Dot(point - a, ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
        return a + ab * t;
    }

    /// <summary> How far round the line from hips to neck a body's trunk counts, in metres for a body of the usual size. </summary>
    private const float TorsoRound = 0.12f, TorsoEase = 0.01f;

    /// <summary> How much deeper into a body than its animation has it a point of a kept-clear hand may go, in metres. </summary>
    private const float TorsoSlack = 0.005f;

    /// <summary> Where a hand is drawn from when nothing else has it: where the animation has it, moved by what there is of keeping it clear of another (see <see cref="KeepClear"/>). </summary>
    private static Vector3 ClearFrom(HandState hand)
        => hand.Clear != Vector3.Zero && hand.Owner.Editor is { } editor ? editor.ToWorld(hand.GripModel + hand.Clear) : hand.GripWorld;

    /// <summary> Draws a hand that nothing else moved this frame where keeping it clear has it (see <see cref="KeepClear"/>). </summary>
    private void ShowClear(HandState hand, float dt)
    {
        if (!hand.Found || !hand.Owner.Ready || hand.Owner.Editor == null)
            return;

        WriteArm(hand, hand.GripModel + hand.Clear, Vector3.Zero, Vector3.Zero, facing: false, 1f, stepCount, dt);
        hand.ClearShown = hand.Clear;
    }

    /// <summary> Two holds do not sit in each other either. </summary>
    private void ClearHolds(IReadOnlyList<Member> members, bool allowed, float dt)
    {
        clearPairs.Clear();
        for (var i = 0; i < clearHands.Count; i++)
        {
            var hand = clearHands[i].Hand;
            if (hand.Partner is not { } partner || !ReferenceEquals(partner.Partner, hand))
            {
                if (hand.Partner == null)
                    hand.MeetAside = Vector3.Zero;
                continue;
            }

            if (hand.Id > partner.Id)
                continue;

            for (var j = 0; j < clearHands.Count; j++)
            {
                if (!ReferenceEquals(clearHands[j].Hand, partner))
                    continue;

                var agreed = ReferenceEquals(hand.Wanted, partner) && ReferenceEquals(partner.Wanted, hand);
                clearPairs.Add((i, j, agreed && HoldMoves(hand, allowed) && HoldMoves(partner, allowed) && !WalkHolds(hand, partner)));
                break;
            }
        }

        foreach (var (first, second, moves) in clearPairs)
        {
            var (a, b) = (clearHands[first].Hand, clearHands[second].Hand);
            if (!moves)
            {
                if (WalkHolds(a, b))
                    a.MeetAside = b.MeetAside = Vector3.Zero;
                continue;
            }

            var aside = Vector3.Zero;
            foreach (var (otherFirst, otherSecond, otherMoves) in clearPairs)
            {
                if (otherFirst == first || !HoldsNear(first, second, otherFirst, otherSecond))
                    continue;

                var along = a.ShoulderWorld + b.ShoulderWorld - clearHands[otherFirst].Hand.ShoulderWorld - clearHands[otherSecond].Hand.ShoulderWorld;
                if (along.LengthSquared() < 1e-6f || !float.IsFinite(along.X + along.Y + along.Z))
                    continue;

                along = Vector3.Normalize(along);
                if (HoldRoom(first, second, otherFirst, otherSecond, Vector3.Zero) >= ClearBy)
                    continue;

                const int steps = 8;
                var reach = 2f * HoldAsideMost;
                var (from, to) = (0f, reach);
                for (var step = 1; step <= steps; step++)
                {
                    to = reach * step / steps;
                    if (HoldRoom(first, second, otherFirst, otherSecond, along * to) >= ClearBy)
                        break;
                    from = to;
                }

                for (var pass = 0; pass < 6 && from < to; pass++)
                {
                    var middle = (from + to) * 0.5f;
                    if (HoldRoom(first, second, otherFirst, otherSecond, along * middle) >= ClearBy)
                        to = middle;
                    else
                        from = middle;
                }

                var (otherA, otherB) = (clearHands[otherFirst].Hand, clearHands[otherSecond].Hand);
                var shows = DeformMath.SmoothStep(HoldShowsFrom, HoldShowsTo, MathF.Min(otherA.Weight, otherB.Weight));
                aside += along * (to * shows * (otherMoves ? 0.5f : 1f));
            }

            var far = aside.Length();
            if (far > HoldAsideMost)
                aside *= HoldAsideMost / far;

            if (aside != Vector3.Zero)
                aside = HoldOutOfBodies(members, first, second, aside);

            var change = (aside - a.MeetAside) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / ClearSettle));
            var most = ClearFastest * MathF.Max(dt, 0f);
            if (change.Length() > most)
                change *= most / change.Length();
            var now = a.MeetAside + change;
            if (!float.IsFinite(now.X + now.Y + now.Z) || (aside == Vector3.Zero && now.Length() < 2e-4f))
                now = Vector3.Zero;
            a.MeetAside = b.MeetAside = now;
        }
    }

    /// <summary> Whether a hand that holds another may have where the two meet moved aside (see <see cref="ClearHolds"/>): nothing else has it, and hands may hold. </summary>
    private bool HoldMoves(HandState hand, bool allowed)
        => allowed && hand.Act == null && !InHug(hand) && hand.Spot == null && hand.WantedSpot == null && hand.PinOwner == null
           && hand.Owner.Setup.Holding && hand.Setup.Enabled && MayTake(hand, HandUse.Holding);

    private readonly Vector3[] holdAnim = new Vector3[6], holdAt = new Vector3[6], holdMoved = new Vector3[6];

    /// <summary> The way the place where a pair's two hands meet would go aside (see <see cref="ClearHolds"/>). </summary>
    private Vector3 HoldOutOfBodies(IReadOnlyList<Member> members, int first, int second, Vector3 aside)
    {
        ReadTorsos(members);
        if (clearTorsos.Count == 0)
            return aside;

        var count = 0;
        foreach (var index in (ReadOnlySpan<int>)[first, second])
        {
            var (hand, from, to, _, _, _) = clearHands[index];
            if (hand.Owner.Editor is not { } editor)
                return aside;

            var fingers = editor.DirectionToWorld(hand.FingersModel);
            if (fingers.LengthSquared() < 0.25f || !float.IsFinite(fingers.X + fingers.Y + fingers.Z))
                return aside;

            fingers = Vector3.Normalize(fingers);
            var middle = hand.GripBaseWorld;
            var shown = hand.MeetAsideShown;
            (holdAnim[count], holdAt[count]) = (middle - fingers * (ClearBack * hand.PalmLength), from - shown);
            (holdAnim[count + 1], holdAt[count + 1]) = (middle, (from + to) * 0.5f - shown);
            (holdAnim[count + 2], holdAt[count + 2]) = (middle + fingers * (ClearAhead * hand.PalmLength), to - shown);
            count += 3;
        }

        ReadOnlySpan<Vector3> anim = holdAnim.AsSpan(0, count);
        ReadOnlySpan<Vector3> at = holdAt.AsSpan(0, count);
        var moved = holdMoved.AsSpan(0, count);

        for (var t = 0; t < clearTorsos.Count; t++)
        {
            var (hips, neck, round) = clearTorsos[t];
            for (var k = 0; k < at.Length; k++)
                moved[k] = at[k] + aside;
            var deeper = TorsoDeeper(anim, at, moved, hips, neck, round, out var deepest);
            if (!(deeper > -TorsoEase))
                continue;

            var outward = deepest - ClosestOn(deepest, hips, neck);
            if (outward.LengthSquared() < 1e-8f)
                continue;

            outward = Vector3.Normalize(outward);
            var inward = Vector3.Dot(aside, outward);
            if (inward < 0f)
                aside -= outward * (inward * DeformMath.SmoothStep(-TorsoEase, 0f, deeper));
        }

        if (HoldDeeper(anim, at, moved, aside) <= 0f)
            return aside;

        var (good, bad) = (0f, 1f);
        for (var pass = 0; pass < 8; pass++)
        {
            var middle = (good + bad) * 0.5f;
            if (HoldDeeper(anim, at, moved, aside * middle) <= 0f)
                good = middle;
            else
                bad = middle;
        }

        return aside * good;
    }

    /// <summary> How much deeper into any trunk the points of two held hands go moved by <paramref name="way"/> than unmoved and than the animation has them. </summary>
    private float HoldDeeper(ReadOnlySpan<Vector3> anim, ReadOnlySpan<Vector3> at, Span<Vector3> moved, Vector3 way)
    {
        for (var k = 0; k < at.Length; k++)
            moved[k] = at[k] + way;
        var most = float.MinValue;
        foreach (var (hips, neck, round) in clearTorsos)
            most = MathF.Max(most, TorsoDeeper(anim, at, moved, hips, neck, round, out _));
        return most;
    }

    /// <summary> The least room, skin to skin, between a hand of one hold and a hand of another. </summary>
    private float HoldRoom(int first, int second, int otherFirst, int otherSecond, Vector3 moved)
    {
        var room = float.MaxValue;
        foreach (var mine in (ReadOnlySpan<int>)[first, second])
        {
            foreach (var theirs in (ReadOnlySpan<int>)[otherFirst, otherSecond])
            {
                var (hand, from, to, radius, _, _) = clearHands[mine];
                var (other, otherFrom, otherTo, otherRadius, _, _) = clearHands[theirs];
                if (ReferenceEquals(hand.Owner, other.Owner) || !MayLink(hand.Owner, other.Owner) || TakenAway(other) || TakenAway(hand))
                    continue;
                if (Vector3.DistanceSquared(BodyMiddle(hand), BodyMiddle(other)) < ClearBodies * ClearBodies)
                    continue;

                var shift = moved - hand.MeetAsideShown;
                Closest(from + shift, to + shift, otherFrom - other.MeetAsideShown, otherTo - other.MeetAsideShown, out var here, out var there);
                room = MathF.Min(room, Vector3.Distance(here, there) - radius - otherRadius);
            }
        }

        return room;
    }

    /// <summary> Whether a hand of one hold comes anywhere near a hand of another, as shown, with room for how far either may have been moved aside (see <see cref="ClearHolds"/>). </summary>
    private bool HoldsNear(int first, int second, int otherFirst, int otherSecond)
    {
        foreach (var mine in (ReadOnlySpan<int>)[first, second])
        {
            foreach (var theirs in (ReadOnlySpan<int>)[otherFirst, otherSecond])
            {
                var (_, from, to, radius, _, _) = clearHands[mine];
                var (_, otherFrom, otherTo, otherRadius, _, _) = clearHands[theirs];
                var reach = 0.5f * (Vector3.Distance(from, to) + Vector3.Distance(otherFrom, otherTo)) + radius + otherRadius + ClearBy + 2f * HoldAsideMost;
                if (Vector3.DistanceSquared(from + to, otherFrom + otherTo) <= 4f * reach * reach)
                    return true;
            }
        }

        return false;
    }

    /// <summary> How far the place where two held hands meet is moved aside at the most, in metres, to keep their hold out of another pair's (see <see cref="ClearHolds"/>). </summary>
    private const float HoldAsideMost = 0.08f;

    /// <summary> How much of a hold has to show (the weaker of its two hands) before another hold begins to make way for it, and from how much it makes way in full. </summary>
    private const float HoldShowsFrom = 0.1f, HoldShowsTo = 0.6f;

    /// <summary> How near two bodies' middles (see <see cref="BodyMiddle"/>) may be, in metres, for their hands to keep clear of each other: nearer, the bodies stand in each other. </summary>
    private const float ClearBodies = 0.25f;

    /// <summary> How near another body's hand a free hand may hang, skin to skin, in metres. </summary>
    private const float ClearBy = 0.045f, ClearBack = 0.5f, ClearAhead = 1.3f, ClearRound = 0.5f, ClearMost = 0.10f;

    /// <summary> How much longer than a hold waits to begin two hands that have stayed close are left to come together, in seconds, before they too keep clear. </summary>
    private const float ClearWaits = 0.2f;

    /// <summary> How a hand kept clear goes aside and comes back: most of the way within about three times this many seconds. </summary>
    private const float ClearSettle = 0.12f, ClearFastest = 0.6f;

    /// <summary> The nearest points of two straight pieces to each other. </summary>
    internal static void Closest(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
    {
        var (d1, d2, r) = (q1 - p1, q2 - p2, p1 - p2);
        var (a, e, f) = (Vector3.Dot(d1, d1), Vector3.Dot(d2, d2), Vector3.Dot(d2, r));
        float s, t;
        if (a <= 1e-12f && e <= 1e-12f)
        {
            (s, t) = (0f, 0f);
        }
        else if (a <= 1e-12f)
        {
            (s, t) = (0f, Math.Clamp(f / e, 0f, 1f));
        }
        else
        {
            var c = Vector3.Dot(d1, r);
            if (e <= 1e-12f)
            {
                (s, t) = (Math.Clamp(-c / a, 0f, 1f), 0f);
            }
            else
            {
                var b = Vector3.Dot(d1, d2);
                var denom = a * e - b * b;
                s = denom > 1e-12f ? Math.Clamp((b * f - c * e) / denom, 0f, 1f) : 0f;
                t = (b * s + f) / e;
                if (t < 0f)
                    (s, t) = (Math.Clamp(-c / a, 0f, 1f), 0f);
                else if (t > 1f)
                    (s, t) = (Math.Clamp((b - c) / a, 0f, 1f), 1f);
            }
        }

        (c1, c2) = (p1 + d1 * s, p2 + d2 * t);
    }

    /// <summary> Who has a hand right now, by <see cref="HandUse"/>: an act, the place the user put it on, a hug, a hold, or a place it reached out to; None when it is free. </summary>
    public static HandUse Owner(HandState hand)
    {
        if (ActHas(hand))
            return HandUse.Act;
        if (hand.PinOwner != null)
            return HandUse.Placed;
        if (HugOwns(hand))
            return HandUse.Hug;
        if (hand.Partner != null || hand.Wanted != null)
            return HandUse.Holding;
        if (hand.Spot != null || hand.WantedSpot != null)
            return HandUse.Reach;
        return HandUse.None;
    }

    /// <summary> The one rule for handing out hands. </summary>
    public static bool MayTake(HandState hand, HandUse use)
    {
        if (TakenAway(hand) || (use > HandUse.Placed && hand.Owner.Laid))
            return false;

        var owner = Owner(hand);
        if (owner != HandUse.None && owner < use)
            return false;

        return use <= HandUse.Hug || !HugOnItsWay(hand);
    }

    /// <summary> One of the game's own hands of a character that plays an emote that is over by itself (<see cref="Member.Emoting"/>): the emote has it. </summary>
    public static bool EmoteHas(HandState hand) => hand.Standard && hand.Owner.InEmote;

    /// <summary> Settles, before any hand is handed out, which characters play an emote this frame. </summary>
    private void Emotes(List<Member> members, bool tell, float dt)
    {
        foreach (var member in members)
        {
            var emoting = member.Emoting && member.Ready;
            if (emoting && !member.InEmote)
            {
                member.InEmote = true;
                member.EmoteFor = 0f;
                var held = false;
                foreach (var hand in member.Hands)
                {
                    if (!hand.Standard)
                        continue;

                    held |= hand.Weight > 0.01f || hand.PinOwner != null;
                    if (hand.Partner is { } partner)
                    {
                        (hand.ResumeHand, hand.ResumeSpot, hand.ResumeOwn, hand.ResumeLeft) = (partner, null, true, ResumeGrace);
                        (partner.ResumeHand, partner.ResumeSpot, partner.ResumeOwn, partner.ResumeLeft) = (hand, null, false, ResumeGrace);
                    }
                    else if (hand.Spot is { } spot && !ReferenceEquals(spot, hand.PinOwner) && !hand.SpotPinned)
                    {
                        (hand.ResumeHand, hand.ResumeSpot, hand.ResumeOwn, hand.ResumeLeft) = (null, spot, true, ResumeGrace);
                    }
                }

                if (tell)
                    Note?.Invoke($"{member.Label} plays an emote ({member.EmoteName ?? "unnamed"}): {(held ? "hands let go" : "nothing to let go of")}");
            }
            else if (!emoting && member.InEmote)
            {
                member.InEmote = false;
                var again = member.HugPartner != null;
                foreach (var hand in member.Hands)
                    again |= hand.Standard && (hand.ResumeHand != null || hand.ResumeSpot != null || hand.PinOwner != null);

                if (tell)
                    Note?.Invoke($"{member.Label}'s emote is over after {member.EmoteFor:F1} s{(again ? ": hands take hold again" : string.Empty)}");
            }

            if (member.InEmote)
                member.EmoteFor += dt;
        }

        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                if (hand.ResumeHand == null && hand.ResumeSpot == null)
                    continue;

                if (TakenAway(hand) || (hand.ResumeHand != null && TakenAway(hand.ResumeHand)))
                {
                    hand.ResumeLeft = ResumeGrace;
                    continue;
                }

                if ((hand.ResumeHand != null && ReferenceEquals(hand.Partner, hand.ResumeHand)) || (hand.ResumeSpot != null && ReferenceEquals(hand.Spot, hand.ResumeSpot)))
                {
                    (hand.ResumeHand, hand.ResumeSpot) = (null, null);
                    continue;
                }

                hand.ResumeLeft -= dt;
                if (hand.ResumeLeft > 0f)
                    continue;

                if (hand.ResumeOwn)
                {
                    var what = hand.ResumeHand != null ? $"{hand.ResumeHand.Owner.Label} \"{hand.ResumeHand.Setup.Name}\"" : $"{hand.ResumeSpot!.Owner.Label} \"{hand.ResumeSpot.Setup.Name}\"";
                    Note?.Invoke($"{member.Label} \"{hand.Setup.Name}\" does not take hold of {what} again after the emote (out of reach, or taken)");
                }

                (hand.ResumeHand, hand.ResumeSpot) = (null, null);
            }
        }
    }

    /// <summary> True while these two hands let go of each other for an emote and are to take hold again without waiting. </summary>
    private static bool Resumes(HandState a, HandState b) => ReferenceEquals(a.ResumeHand, b) && ReferenceEquals(b.ResumeHand, a);

    /// <summary> What moves a hand this frame, once it has been moved: for the window. </summary>
    private static HandUse Moving(HandState hand)
    {
        if (hand.Weight <= 0.01f || !hand.Found)
            return HandUse.None;
        if (hand.Act != null)
            return HandUse.Act;
        if (hand.Hugging)
            return HandUse.Hug;
        if (hand.Partner != null)
            return HandUse.Holding;

        if (hand.Spot != null)
            return hand.SpotPinned || ReferenceEquals(hand.Spot, hand.PinOwner) ? HandUse.Placed : HandUse.Reach;
        return HandUse.None;
    }

    /// <summary> One of the game's own hands of a character that is in a hug, about to be, or still coming out of one: not free for holding or touching. </summary>
    private static bool HugOwns(HandState hand)
        => hand.Standard && hand.PinOwner == null && (hand.Hugging || HugUses(hand))
           && (hand.Owner.HugWanted != null || (hand.Owner.HugPartner != null && hand.Owner.HugWeight > 0f));

    /// <summary> A hand that holds and touches nothing yet, of a character a hug is on its way for: it waits for the hug. </summary>
    private static bool HugOnItsWay(HandState hand) => hand.Standard && hand.Owner.HugPending && hand.Partner == null && hand.Spot == null && HugUses(hand);

    /// <summary> Settles which hands belong to the places they were put on: after the acts, and before hugs, holds and reaching out get any (see <see cref="HandUse"/>). </summary>
    private void ClaimPins(List<Member> members, bool allowed, float dt)
    {
        pinClaims.Clear();
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
                hand.Pinned = false;
        }

        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var member in members)
            {
                foreach (var hand in member.Hands)
                {
                    var owned = hand.PinOwner;
                    var holds = owned != null && !hand.PinLetGo;

                    if (TakenAway(hand))
                    {
                        if (pass == 0 && holds && !pinClaims.Contains(owned!))
                            pinClaims.Add(owned!);
                        continue;
                    }

                    if (holds != (pass == 0))
                        continue;

                    var used = hand.Setup.Enabled;

                    var why = PinMiss.None;
                    var place = allowed && used ? PinPlace(hand, members, out why) : null;
                    if (place != null && !pinClaims.Contains(place) && PinInReach(hand, place, keep: holds && ReferenceEquals(place, owned)))
                    {
                        hand.PinOwner = place;
                        hand.PinLostFor = 0f;
                        hand.PinLetGo = false;
                        hand.Pinned = true;
                        pinClaims.Add(place);
                        continue;
                    }

                    if (owned == null)
                        continue;

                    hand.PinLostFor += dt;
                    var putOn = StillPutOn(hand, owned);
                    var wait = why is PinMiss.NotDrawn or PinMiss.OtherNotDrawn ? HugAwayGrace : TakeAfter;
                    if (allowed && used && putOn && hand.PinLostFor < wait && !pinClaims.Contains(owned))
                    {
                        hand.Pinned = true;
                        pinClaims.Add(owned);
                        continue;
                    }

                    if (!hand.PinLetGo)
                    {
                        hand.PinLetGo = true;
                        var words = !allowed || !used ? "switched off" : !putOn ? "lifted or moved" : pinClaims.Contains(owned) ? "another hand has the place"
                            : MissWords(why, hand);
                        Note?.Invoke($"{member.Label} \"{hand.Setup.Name}\" comes away from {owned.Owner.Label} \"{owned.Setup.Name}\" ({words})");
                    }

                    if (!ReferenceEquals(hand.Spot, owned))
                        hand.PinOwner = null;
                }
            }
        }
    }

    /// <summary> The place the user put this hand on by dragging it there, when that place is here, offered and allowed. </summary>
    private SpotState? PinPlace(HandState hand, List<Member> members, out PinMiss why)
    {
        var setup = hand.Setup;
        if (setup.PinTo.Length == 0 || setup.PinSpot.Length == 0)
        {
            why = PinMiss.Lifted;
            return null;
        }

        if (!hand.Found || !hand.Owner.Ready)
        {
            why = PinMiss.NotDrawn;
            return null;
        }

        why = PinMiss.NotHere;
        foreach (var other in members)
        {
            if (ReferenceEquals(other, hand.Owner) || !string.Equals(other.Label, setup.PinTo, StringComparison.Ordinal))
                continue;

            if (!other.Ready)
            {
                why = PinMiss.OtherNotDrawn;
                continue;
            }

            if (!MayLink(hand.Owner, other))
            {
                why = PinMiss.NotLinking;
                continue;
            }

            why = PinMiss.PlaceOff;
            foreach (var spot in other.Spots)
            {
                if (!string.Equals(spot.Setup.Name, setup.PinSpot, StringComparison.Ordinal))
                    continue;
                if (!spot.Setup.Enabled || !spot.Found || (hand.Owner.Stranger && !ClosenessRules.ForStrangers(spot.Setup.Template)))
                    continue;

                if (spot.Adult && (!setup.PinAdult || !AdultBetween(hand.Owner, other)))
                {
                    why = PinMiss.Adult;
                    return null;
                }

                why = PinMiss.None;
                return spot;
            }
        }

        return null;
    }

    /// <summary> Why a hand put on a place cannot go there, besides reach: <see cref="PinPlace"/> says. </summary>
    private enum PinMiss
    {
        None,
        Lifted,
        NotDrawn,
        NotHere,
        OtherNotDrawn,
        NotLinking,
        PlaceOff,
        Adult,
    }

    /// <summary> The same in words, for the log. </summary>
    private static string MissWords(PinMiss why, HandState hand) => why switch
    {
        PinMiss.Lifted => "lifted or moved",
        PinMiss.NotDrawn => $"{hand.Owner.Label} is not drawn",
        PinMiss.NotHere => $"{hand.Setup.PinTo} is not here",
        PinMiss.OtherNotDrawn => $"{hand.Setup.PinTo} is not drawn",
        PinMiss.NotLinking => $"not linking with {hand.Setup.PinTo}",
        PinMiss.PlaceOff => $"{hand.Setup.PinTo} switched the place off",
        PinMiss.Adult => "adult content off",
        _ => "out of reach",
    };

    private readonly Dictionary<(Member Target, bool Adult, bool Stranger), SkinMap> restSkins = new();

    private static readonly Func<SpotState, bool> RestsAnywhere = static spot => spot.Setup.Enabled, RestsEveryday = static spot => spot.Setup.Enabled && !spot.Adult,
        RestsStranger = static spot => spot.Setup.Enabled && !spot.Adult && ClosenessRules.ForStrangers(spot.Setup.Template);

    /// <summary> The skin of a body as far as this character's hand may be put on it to rest: its places that are switched on, worked out once for each look at
    /// the bodies (touchStamp), not once a step: the pins ask before the bodies lean for a hug or a kiss, the hands after it. </summary>
    private SkinMap RestSkin(Member actor, Member target)
    {
        var key = (target, AdultBetween(actor, target), actor.Stranger);
        if (!restSkins.TryGetValue(key, out var map))
        {
            if (restSkins.Count > 64)
                restSkins.Clear();
            restSkins[key] = map = new SkinMap();
        }

        if (map.Step != touchStamp)
        {
            BuildRest(actor, target, map);
            map.Step = touchStamp;
        }

        return map;
    }

    /// <summary> Works out the skin of a body as far as this character's hand may be put on it to rest, from the places as they were last read. </summary>
    public void BuildRest(Member actor, Member target, SkinMap into) => into.Build(target.Spots, actor.Stranger ? RestsStranger : AdultBetween(actor, target) ? RestsAnywhere : RestsEveryday);

    /// <summary> Where a hand put on a place lies: the point on the skin where it was let go, with the way the skin faces there; or the place's own middle for a hand put on its middle, as before. </summary>
    private void PinPoint(HandState hand, SpotState spot, out Vector3 at, out Vector3 facing)
    {
        (at, facing) = (spot.WorldPos, spot.WorldOut);
        var on = new Vector2(hand.Setup.PinAcross, hand.Setup.PinAlong);
        if (on == Vector2.Zero || !float.IsFinite(on.X + on.Y) || !StillPutOn(hand, spot))
            return;

        var map = RestSkin(hand.Owner, spot.Owner);
        if (map.IndexOf(spot) is var node and >= 0 && map.At(node, on) is { } here && float.IsFinite(here.At.X + here.At.Y + here.At.Z))
            (at, facing) = (here.At, here.Out);
    }

    /// <summary> What a hand's body leans over for: an act on another body, less and less of it on its way back, as the hand lets go first and the body comes up after it.
    /// A hold on a thing from the step after it began: what the body does for it is worked out at the start of a step. </summary>
    private static bool LeansFor(HandState hand, Member member, out Vector3 point, out float share, out ActRun? act)
    {
        (point, share, act) = (default, 0f, null);
        if (!hand.Found || hand.Act is not { } doing || ReferenceEquals(doing.Target, member) || (doing.World != null && !(doing.Time > 0f)))
            return false;

        share = doing.Phase == ActPhase.Return ? DeformMath.SmoothStep(0.35f, 0.85f, hand.Weight) : 1f;
        (point, act) = (doing.Furthest, doing);
        return share > 0f;
    }

    /// <summary> The arm can get to the place, and need not reach through the body for it. </summary>
    private bool PinInReach(HandState hand, SpotState spot, bool keep)
    {
        PinPoint(hand, spot, out var at, out _);
        if (Vector3.Distance(hand.ShoulderWorld, at) > hand.ReachWorld * (keep ? StayFactor : 1.02f))
            return false;

        return !FarSide(spot, hand, keep ? -0.35f : -0.25f);
    }

    /// <summary> True while the hand's setup still says it was put on this place. </summary>
    private static bool StillPutOn(HandState hand, SpotState spot)
        => string.Equals(hand.Setup.PinTo, spot.Owner.Label, StringComparison.Ordinal) && string.Equals(hand.Setup.PinSpot, spot.Setup.Name, StringComparison.Ordinal);

    /// <summary> True when a hand would have to reach through the body to a place: the place faces away from the hand's shoulder by more than <paramref name="margin"/> metres. </summary>
    private static bool FarSide(SpotState spot, HandState hand, float margin)
    {
        var up = Vector3.Transform(Vector3.UnitY, spot.FrameRot);
        if (Vector3.Dot(spot.WorldOut, up) > 0.7f)
            return false;

        return Vector3.Dot(spot.WorldOut, hand.ShoulderWorld - spot.WorldPos) < margin;
    }

    /// <summary> This hand goes round somebody this frame: its character hugs, and it holds and touches nothing. </summary>
    private static bool InHug(HandState hand)
        => hand.Standard && hand.Found && hand.Owner.HugPartner != null && hand.Owner.HugWeight > 0f && hand.Partner == null && hand.Spot == null
           && (hand.Hugging
               ? (hand.Setup.Enabled && hand.PinOwner == null && !TakenAway(hand)) || hand.Weight > LetGoBelow(hand)
               : hand.Setup.Enabled && hand.PinOwner == null && !TakenAway(hand) && ReferenceEquals(hand.Owner.HugWanted, hand.Owner.HugPartner) && HugUses(hand));

    /// <summary> How long a hug takes to come in or go, in seconds. </summary>
    private static float HugFade(float blendTime) => MathF.Max(blendTime, 0.1f) * 2f;

    /// <summary> How much longer one hand takes that leaves a hug or comes back to it by itself: round the other's side it is a long way. </summary>
    private const float HugHandAlone = 1.25f;

    /// <summary> How little is left of a hug or a kiss when it is let go of for good; and how quickly one that is ending turns to going all the
    /// way to nothing, in seconds. </summary>
    private const float GoneAt = 0.02f, EndingTime = 0.1f;

    /// <summary> How far something is on the way to its end, 0 to 1, a frame on. </summary>
    private static float Ending(float ending, bool ends, float dt) => Math.Clamp(ending + ((ends ? 1f : 0f) - ending) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / EndingTime)), 0f, 1f);

    /// <summary> What shows of a hug or a kiss. One that is ending has gone all the way to nothing by the time it is let go of, so that
    /// letting go of it drops nothing: its other may be well on the way off by then. </summary>
    private static float Shown(float weight, float ending) => MathF.Max(weight - GoneAt * ending, 0f);

    /// <summary> Whether two characters stand placed for a hug: chests close, the two turned toward each other, and each chest in front of the other rather than beside or behind it. </summary>
    private static bool PlacedForHug(Vector3 chestA, Vector3 frontA, Vector3 chestB, Vector3 frontB, bool hugging, out float distance, out bool apart)
    {
        var between = chestB - chestA;
        distance = between.Length();
        apart = distance >= HugDistance * (hugging ? StayFactor : 1f);
        if (apart)
            return false;

        var (flatA, flatB) = (LevelWay(frontA), LevelWay(frontB));
        if (flatA == Vector3.Zero || flatB == Vector3.Zero || Vector3.Dot(flatA, flatB) > (hugging ? -0.17f : -0.5f))
            return false;

        var flat = new Vector3(between.X, 0f, between.Z);
        var ahead = hugging ? -0.10f : 0.05f;
        var aside = hugging ? 0.35f : 0.25f;
        var sideA = new Vector3(flatA.Z, 0f, -flatA.X);
        var sideB = new Vector3(flatB.Z, 0f, -flatB.X);
        return Vector3.Dot(flat, flatA) >= ahead && MathF.Abs(Vector3.Dot(flat, sideA)) <= aside
            && Vector3.Dot(-flat, flatB) >= ahead && MathF.Abs(Vector3.Dot(flat, sideB)) <= aside;
    }

    /// <summary> How well two in a hug still stand for it, 0 to 1 (see <see cref="Member.HugHold"/>). </summary>
    private static float HugHoldOf(Vector3 chestA, Vector3 frontA, Vector3 chestB, Vector3 frontB)
    {
        var (flatA, flatB) = (LevelWay(frontA), LevelWay(frontB));
        if (flatA == Vector3.Zero || flatB == Vector3.Zero)
            return 0f;

        var facing = 1f - DeformMath.SmoothStep(-0.5f, 0.26f, Vector3.Dot(flatA, flatB));

        var flat = chestB - chestA;
        flat.Y = 0f;
        var ahead = MathF.Min(Vector3.Dot(flat, flatA), Vector3.Dot(-flat, flatB));
        var inFront = DeformMath.SmoothStep(-0.25f, -0.10f, ahead);
        var sideA = new Vector3(flatA.Z, 0f, -flatA.X);
        var sideB = new Vector3(flatB.Z, 0f, -flatB.X);
        var aside = MathF.Max(MathF.Abs(Vector3.Dot(flat, sideA)), MathF.Abs(Vector3.Dot(flat, sideB)));
        var near = 1f - DeformMath.SmoothStep(0.35f, 0.50f, aside);
        return facing * inFront * near;
    }

    /// <summary> Two who could hug stand roughly face to face, within half as far again as a hug begins. </summary>
    private bool HugAhead(Member a, Member b)
    {
        if (!HugsOn(a) || !HugsOn(b) || ReferenceEquals(a, b) || !MayLink(a, b))
            return false;
        if (!Chest(a, out var chestA, out var frontA, out _, out _) || !Chest(b, out var chestB, out var frontB, out _, out _))
            return false;

        var between = chestB - chestA;
        if (between.Length() >= HugDistance * 1.5f)
            return false;

        var (flatA, flatB) = (LevelWay(frontA), LevelWay(frontB));
        if (flatA == Vector3.Zero || flatB == Vector3.Zero || Vector3.Dot(flatA, flatB) > -0.5f)
            return false;

        var flat = new Vector3(between.X, 0f, between.Z);
        var sideA = new Vector3(flatA.Z, 0f, -flatA.X);
        var sideB = new Vector3(flatB.Z, 0f, -flatB.X);
        return Vector3.Dot(flat, flatA) > 0f && Vector3.Dot(-flat, flatB) > 0f
            && MathF.Abs(Vector3.Dot(flat, sideA)) <= 0.35f && MathF.Abs(Vector3.Dot(flat, sideB)) <= 0.35f;
    }

    /// <summary> Another frame in which a hug looks as if it should end: how long that has gone on now, in seconds. </summary>
    private static float Doubt(Member a, Member b, float dt)
    {
        a.HugDoubt += dt;
        b.HugDoubt = a.HugDoubt;
        return a.HugDoubt;
    }

    /// <summary> A body's chest, its front and its up, in the world, where the body stands as the animation has it: what its hips and toes do for a
    /// kiss or a limb on a thing is left out, so pairing for a hug or a kiss does not change with it. False when the body has no spine to tell. </summary>
    private static bool Chest(Member member, out Vector3 chest, out Vector3 front, out Vector3 up, out float height)
    {
        chest = front = up = default;
        height = 0f;
        var editor = member.Editor;
        if (editor == null || !member.Ready)
            return false;

        var bone = editor.Find("j_sebo_b");
        if (!bone.Valid)
            bone = editor.Find("j_sebo_a");
        if (!bone.Valid || !editor.TryGet(bone, out var at))
            return false;

        chest = member.Unmoved(editor.ToWorld(at.Pos));
        front = Vector3.Normalize(editor.DirectionToWorld(Vector3.UnitZ));
        up = Vector3.Normalize(editor.DirectionToWorld(Vector3.UnitY));
        height = chest.Y;
        return true;
    }

    /// <summary> Decides who holds whom, and in which way (see <see cref="HugWay"/>): face to face, one behind the other or side by side. Both have that way switched on and
    /// have stood close in it for a moment. Each holds one other at the most, the closest first. </summary>
    private void PairHugs(List<Member> members, bool allowed, float blendTime, float dt)
    {
        foreach (var member in members)
        {
            member.HugWanted = null;
            member.HugPending = false;
        }

        if (allowed)
        {
            hugPairs.Clear();
            for (var i = 0; i < members.Count; i++)
            {
                var a = members[i];
                if (!HoldsOn(a))
                    continue;

                var hasA = Chest(a, out var chestA, out var frontA, out _, out _);
                for (var j = i + 1; j < members.Count; j++)
                {
                    var b = members[j];
                    if (!HoldsOn(b) || !MayLink(a, b))
                        continue;

                    var hugging = ReferenceEquals(a.HugPartner, b) && ReferenceEquals(b.HugPartner, a);

                    // Let go of by either: one of the two may have been taken for a hug with somebody else meanwhile.
                    var letGo = a.HugLetGo || b.HugLetGo;
                    if (!hasA || !Chest(b, out var chestB, out var frontB, out _, out _))
                    {
                        if (hugging && !letGo && WayOn(a, b, a.HugWay) && (a.HugAway = b.HugAway = a.HugAway + dt) < HugAwayGrace)
                        {
                            hugPairs.Add((0f, a, b, a.HugWay, a.HugNearRight, b.HugNearRight));
                        }
                        else if (hugging)
                        {
                            a.HugWhy = b.HugWhy ??= "one of the two was gone";
                            a.HugLetGo = b.HugLetGo = true;
                        }

                        continue;
                    }

                    if (hugging)
                        a.HugAway = b.HugAway = 0f;

                    // Two who hold each other go on as they do; two who do not yet take the first way they stand for.
                    var way = a.HugWay;
                    float distance;
                    bool placed, apart;
                    if (hugging)
                    {
                        // A way one of the two has switched off is over at once.
                        if (!WayOn(a, b, way))
                            continue;

                        // One that was let go of is held to what begins a hold; one that goes on, to the looser lines that keep it.
                        placed = PlacedFor(way, chestA, frontA, chestB, frontB, !letGo, out distance, out apart)
                                 && StandsFor(a, b, way, a.HugNearRight, b.HugNearRight, distance, staying: !letGo);

                        // Side by side, gone through each other to the other side: the arms are at the wrong sides now, so it lets go and begins anew.
                        if (placed && way == HugWay.Side && AtRight(chestA, frontA, chestB) != a.HugNearRight)
                            placed = false;
                    }
                    else
                    {
                        placed = WayFor(a, b, chestA, frontA, chestB, frontB, out way, out distance);
                        apart = !placed;
                    }

                    if (hugging)
                    {
                        a.HugStance = b.HugStance = HoldOf(way, chestA, frontA, chestB, frontB);
                        a.HugHold = DeformMath.Ease(a.HugHold, a.HugStance, ref a.HugHoldVelocity, dt, HugHoldTime);
                        (b.HugHold, b.HugHoldVelocity) = (a.HugHold, a.HugHoldVelocity);

                        if (letGo)
                        {
                            // Let go of, and not gone yet: the two have to stand for it anew, or it goes on going. Taken again only where chosen below.
                            if (!placed)
                                continue;
                        }
                        else if (placed)
                        {
                            a.HugDoubt = b.HugDoubt = 0f;
                        }
                        else if (apart || Doubt(a, b, dt) >= HugLetGoAfter)
                        {
                            a.HugWhy = b.HugWhy ??= apart
                                ? $"moved apart, chests {distance * 100f:F0} cm apart"
                                : $"no longer {StandsAs(way)} for {HugLetGoAfter:0.0} s, chests {distance * 100f:F0} cm apart";
                            a.HugLetGo = b.HugLetGo = true;
                            continue;
                        }

                        hugPairs.Add((distance * 0.5f, a, b, way, a.HugNearRight, b.HugNearRight));
                        continue;
                    }

                    if (!placed)
                        continue;

                    var (rightA, rightB) = (AtRight(chestA, frontA, chestB), AtRight(chestB, frontB, chestA));
                    if ((a.HugPartner is null || ReferenceEquals(a.HugPartner, b)) && (b.HugPartner is null || ReferenceEquals(b.HugPartner, a)))
                    {
                        a.HugPending = b.HugPending = true;
                        (a.HugWayWanted, a.HugRightWanted, b.HugWayWanted, b.HugRightWanted) = (way, rightA, Mirror(way), rightB);
                    }

                    var key = a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);
                    var seconds = hugsNear.TryGetValue(key, out var near) && near.Step == stepCount - 1 ? near.Seconds + dt : 0f;
                    hugsNear[key] = (seconds, stepCount);
                    if (seconds < TakeAfter)
                        continue;

                    // One of the two still fades from the other in another way: that pose goes first, or it would change half shown.
                    if ((ReferenceEquals(a.HugPartner, b) && a.HugWay != way) || (ReferenceEquals(b.HugPartner, a) && b.HugWay != Mirror(way)))
                        continue;

                    hugPairs.Add((distance, a, b, way, rightA, rightB));
                }
            }

            hugPairs.Sort(static (x, y) => x.Score.CompareTo(y.Score));
            foreach (var (score, a, b, way, rightA, rightB) in hugPairs)
            {
                if (a.HugWanted != null || b.HugWanted != null)
                    continue;

                a.HugWanted = b;
                b.HugWanted = a;

                // A pair that had let go is taken again here and nowhere else: only now is it sure the two have each other.
                if (a.HugLetGo || b.HugLetGo)
                {
                    if (ReferenceEquals(a.HugPartner, b) && ReferenceEquals(b.HugPartner, a))
                        Note?.Invoke($"{a.Label} and {b.Label} hold on after all, chests {score * 200f:F0} cm apart (had let go: {a.HugWhy})");
                    a.HugLetGo = b.HugLetGo = false;
                    a.HugDoubt = b.HugDoubt = 0f;
                }
                (a.HugWayWanted, a.HugRightWanted, b.HugWayWanted, b.HugRightWanted) = (way, rightA, Mirror(way), rightB);
            }

            if (hugsNear.Count > 32)
            {
                foreach (var key in new List<(int, int)>(hugsNear.Keys))
                {
                    if (hugsNear[key].Step < stepCount)
                        hugsNear.Remove(key);
                }
            }
        }

        foreach (var member in members)
        {
            if (!ReferenceEquals(member.HugPartner, member.HugWanted) && (member.HugWeight <= GoneAt || member.HugPartner == null))
            {
                member.HugEnding = 0f;
                if (member.HugWanted != null)
                    Note?.Invoke($"{member.Label} {HoldsAs(member.HugWayWanted)} {member.HugWanted.Label}");
                else if (member.HugPartner != null)
                    Note?.Invoke($"{member.Label} lets go of the hug with {member.HugPartner.Label} ({member.HugWhy ?? WhyHugEnds(member, member.HugPartner, allowed)})");

                member.HugPartner = member.HugWanted;
                member.HugWeight = member.HugVelocity = 0f;
                member.HugIn = member.HugInVelocity = member.HugOver = member.HugOverVelocity = 0f;
                member.HugDoubt = member.HugAway = 0f;
                member.HugLetGo = false;
                member.HugHold = member.HugStance = 1f;
                member.HugHoldVelocity = 0f;
                member.HugToward = Vector3.Zero;
                lastLeans.Remove(member);
                if (member.HugPartner is { } partner)
                {
                    (member.HugWay, member.HugNearRight, member.HugDepth, member.HugDepthSeen, member.HugApart) = (member.HugWayWanted, member.HugRightWanted, 0f, 0f, 0f);
                    member.HugHigh = HugsHigh(member, partner, member.HugWay);

                    // From one who has just gone straight on to the next, in another way: an arm that has no part in this one is let go of, or it would go round as well.
                    foreach (var hand in member.Hands)
                    {
                        if (hand.Standard && hand.Hugging && !UsesFor(hand, member.HugWay, member.HugNearRight))
                            (hand.Hugging, hand.FollowsHug, hand.HugTargetValid, hand.Weight, hand.WeightVelocity) = (false, false, false, 0f, 0f);
                    }

                    member.HugLeft = ReferenceEquals(partner.HugPartner, member) ? partner.HugLeft : HugsLeft(member, partner);
                }
            }

            if (ReferenceEquals(member.HugWanted, member.HugPartner))
                member.HugWhy = null;
        }

        foreach (var member in members)
        {
            var other = member.HugPartner;
            member.HugEnding = other == null ? 0f : Ending(member.HugEnding, !ReferenceEquals(member.HugWanted, other), dt);
            var free = true;
            foreach (var hand in member.Hands)
            {
                if (hand.Standard && hand.PinOwner == null && (hand.Partner != null || hand.Spot != null) && HugUses(hand))
                    free = false;
            }

            member.HugTaken = !free;

            if (other == null || !member.Ready)
            {
                member.HugWeight = member.HugVelocity = 0f;
                member.HugIn = member.HugInVelocity = member.HugOver = member.HugOverVelocity = 0f;
                member.HugToward = Vector3.Zero;
            }
            else if (!other.Ready)
            {
                if (ReferenceEquals(member.HugWanted, other))
                    member.HugVelocity = 0f;
                else
                    member.HugWeight = DeformMath.Ease(member.HugWeight, 0f, ref member.HugVelocity, dt, HugFade(blendTime));
            }
            else
            {
                var desired = ReferenceEquals(member.HugWanted, other) && ReferenceEquals(other.HugPartner, member) && free ? Math.Clamp(member.HugHold, 0f, 1f) : 0f;
                member.HugWeight = DeformMath.Ease(member.HugWeight, desired, ref member.HugVelocity, dt, HugFade(blendTime));
            }
        }
    }

    /// <summary> For the log: why a hug ended, when nothing more particular was said while it faded. </summary>
    private string WhyHugEnds(Member member, Member partner, bool allowed)
    {
        if (!allowed)
            return "hands or Entwine switched off";
        if (member.Laid || partner.Laid)
            return "an animation has their hands";
        if (!WayOn(member, partner, member.HugWay))
            return $"{(member.HugWay == HugWay.Front ? "hugs" : member.HugWay == HugWay.Side ? "side by side" : "from behind")} switched off for {(WayOn(member, member, member.HugWay) ? partner.Label : member.Label)}";
        if (!MayLink(member, partner))
            return "not one to link with";
        return member.HugWanted != null ? $"hugs {member.HugWanted.Label} instead" : "another hug came first";
    }

    /// <summary> Whether the two heads go to each one's own left in a hug: when the two stand a little off to each one's right, both heads pass on that side, which is each one's left. </summary>
    private static bool HugsLeft(Member member, Member partner)
    {
        if (!Chest(member, out var mine, out var front, out var up, out _) || !Chest(partner, out var theirs, out var theirFront, out var theirUp, out _))
            return false;

        var left = Vector3.Cross(up, front);
        var theirLeft = Vector3.Cross(theirUp, theirFront);

        // One behind the other: the head of the one behind goes past on the side the one in front does not stand to.
        if (member.HugWay is HugWay.Behind or HugWay.Held)
            return (member.HugWay == HugWay.Behind ? Vector3.Dot(theirs - mine, left) : Vector3.Dot(mine - theirs, theirLeft)) < -HugAsideOffset;

        var aside = 0.5f * (Vector3.Dot(theirs - mine, left) + Vector3.Dot(mine - theirs, theirLeft));
        return aside < -HugAsideOffset;
    }

    /// <summary> Whether a character's arms go over the other's shoulders: as chosen, or the taller one does; from behind only one who is clearly taller. </summary>
    private static bool HugsHigh(Member member, Member partner, HugWay way)
    {
        switch (member.Setup.HugArms)
        {
            case HugArms.High:
                return true;
            case HugArms.Low:
                return false;
        }

        // Who is taller goes by the bodies as the animation has them: not by what their legs do for a kiss.
        Chest(member, out _, out _, out _, out var mine);
        Chest(partner, out _, out _, out _, out var theirs);
        if (way == HugWay.Behind)
            return mine - theirs > HugTaller * (member.Editor?.WorldPerModel ?? 1f);

        // As good as the same height: by name, so both their screens show the same one.
        var names = string.CompareOrdinal(member.Label, partner.Label);
        return MathF.Abs(mine - theirs) > 0.01f ? mine > theirs : names != 0 ? names < 0 : member.Id < partner.Id;
    }

    /// <summary> Leans the upper bodies of characters in a hug toward each other until the chests meet. </summary>
    private bool LeanForHugs(List<Member> members, float blendTime, float dt)
    {
        hugBodies.Clear();
        hugLeans.Clear();
        foreach (var member in members)
        {
            if (member.HugPartner != null && member.HugWeight > 0f && HugBodyOf(member, dt, out var body))
                hugBodies[member] = body;
            else if (member.HugPartner == null)
                lastLeans.Remove(member);
        }

        if (lastLeans.Count > 16)
        {
            foreach (var gone in new List<Member>(lastLeans.Keys))
            {
                if (!Contains(members, gone))
                    lastLeans.Remove(gone);
            }
        }

        var moved = false;
        foreach (var member in members)
        {
            var partner = member.HugPartner;
            if (partner == null || member.HugWeight <= 0f || !hugBodies.TryGetValue(member, out var mine))
                continue;

            if (!ReferenceEquals(member.HugWanted, partner) && lastLeans.TryGetValue(member, out var going))
                hugLeans[member] = going;

            if (!hugLeans.TryGetValue(member, out var lean))
            {
                if (hugBodies.TryGetValue(partner, out var theirs) || HugBodyOf(partner, dt, out theirs))
                {
                    // How far apart they are is taken up softly as they go apart and at once as they come nearer: out of step breathing would rock both backs else.
                    var level = theirs.Chest - mine.Chest;
                    var apart = (level - mine.Up * Vector3.Dot(level, mine.Up)).Length();
                    member.HugApart = member.HugApart <= 0f || apart <= member.HugApart ? apart
                        : MathF.Max(member.HugApart + (apart - member.HugApart) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / HugApartTime)), apart - HugApartMost * mine.Scale);
                    if (ReferenceEquals(partner.HugPartner, member))
                        partner.HugApart = member.HugApart;
                    var (forMe, forThem) = SolveHugLean(mine with { Apart = member.HugApart }, theirs with { Apart = member.HugApart });
                    lean = forMe;
                    hugLeans[member] = forMe;
                    if (ReferenceEquals(partner.HugPartner, member) && hugBodies.ContainsKey(partner))
                        hugLeans[partner] = forThem;
                }
                else if (lastLeans.TryGetValue(member, out var last))
                {
                    lean = last;
                }
                else
                {
                    continue;
                }
            }

            lastLeans[member] = lean;

            var time = MathF.Max(blendTime, 0.1f);
            member.HugIn = DeformMath.Ease(member.HugIn, lean.In, ref member.HugInVelocity, dt, time);
            // In a kiss the heads do not pass beside each other: the body does not lean over to its head's side.
            member.HugOver = DeformMath.Ease(member.HugOver, lean.Over * (1f - Math.Clamp(member.KissWeight, 0f, 1f)), ref member.HugOverVelocity, dt, time);

            var editor = member.Editor!;

            if (lean.Toward != Vector3.Zero)
                member.HugToward = TurnFlat(member.HugToward, editor.DirectionToModel(lean.Toward), dt);

            var leaned = Quaternion.Identity;
            var spine = editor.Find("j_sebo_a");
            var shown = Shown(member.HugWeight, member.HugEnding);
            var angleIn = member.HugIn * shown;
            var angleOver = member.HugOver * shown;
            if (spine.Valid && editor.TryGet(spine, out var lower) && member.HugToward != Vector3.Zero && (angleIn > 1e-4f || angleOver > 1e-4f))
            {
                var toward = member.HugToward;
                var axis = Vector3.Cross(Vector3.UnitY, toward);
                if (axis.LengthSquared() > 1e-6f)
                {
                    leaned = Quaternion.CreateFromAxisAngle(Vector3.Normalize(toward), angleOver * lean.Aside) * Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angleIn);
                    editor.MoveSubtree(spine, lower.Pos, lower.Pos, leaned, includeSelf: true, exclude: BoneRef.None);
                    moved = true;
                }
            }

            moved |= HangAside(member, partner, editor, shown, dt);

            var head = editor.Find("j_kao");
            if (head.Valid && editor.TryGet(head, out var face))
            {
                // Face to face the cheek goes to the other; the one behind looks a little toward the one it holds, who looks back; beside each other the heads tilt together.
                var share = member.HugWay switch { HugWay.Behind => HugBehindTurn, HugWay.Held => HugHeldTurn, HugWay.Side => 0f, _ => 1f };
                var turn = member.HugWay == HugWay.Side
                    ? Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitZ, leaned), (member.HugNearRight ? 1f : -1f) * HugSideTilt * DeformMath.RadiansPerDegree * shown)
                    : Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitY, leaned), -HugHeadTurn * MathF.PI / 180f * shown * lean.Aside * (1f - Math.Clamp(member.KissWeight, 0f, 1f)) * share);
                editor.MoveSubtree(head, face.Pos, face.Pos, turn, includeSelf: true, exclude: BoneRef.None);
                moved = true;
            }
        }

        return moved;
    }

    /// <summary> How slowly two who go apart a little count as further apart, in seconds, and how much further than that they may be by then, in metres on a body of usual size. </summary>
    private const float HugApartTime = 0.6f, HugApartMost = 0.03f;

    /// <summary> How far an arm hangs aside for one who holds its body round the waist from behind, in degrees; and how soon it is there, in seconds. </summary>
    private const float HeldArms = 27f, HeldArmsTime = 0.3f;

    /// <summary> The idle arms of one held round the waist from behind hang a little aside: the other's forearms go through there. </summary>
    private static bool HangAside(Member member, Member partner, PoseEditor editor, float shown, float dt)
    {
        var moved = false;
        foreach (var hand in member.Hands)
        {
            if (!hand.Standard || !hand.Found)
                continue;

            var idle = member.HugWay == HugWay.Held && !partner.HugHigh && !hand.Hugging && hand is { Act: null, Partner: null, Spot: null, PinOwner: null };
            hand.HeldAside = DeformMath.Ease(hand.HeldAside, idle ? 1f : 0f, ref hand.HeldAsideVelocity, dt, HeldArmsTime);
            if (hand.HeldAside * shown < 1e-3f || !editor.TryGet(hand.Upper, out var shoulder) || !editor.TryGet(hand.Lower, out var elbow) || !editor.TryGet(hand.End, out var wrist))
                continue;

            // One that hangs down all but straight; an arm the animation has up or bent stays as it is.
            var (upper, lower) = (Vector3.Distance(shoulder.Pos, elbow.Pos), Vector3.Distance(elbow.Pos, wrist.Pos));
            var way = wrist.Pos - shoulder.Pos;
            var hangs = DeformMath.SmoothStep(0.72f, 0.88f, way.Length() / MathF.Max(upper + lower, 1e-4f)) * DeformMath.SmoothStep(0.7f, 0.9f, -Vector3.Normalize(way).Y);
            if (!(hangs > 0f))
                continue;

            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (hand.IsRight ? -1f : 1f) * HeldArms * DeformMath.RadiansPerDegree * hand.HeldAside * shown * hangs);
            editor.MoveSubtree(hand.Upper, shoulder.Pos, shoulder.Pos, turn, includeSelf: true, exclude: BoneRef.None);
            moved = true;
        }

        return moved;
    }

    /// <summary> How quickly the way a body leans in a hug follows the other round, in seconds, and how fast it turns at most, in degrees a second. </summary>
    private const float LeanTurnSettle = 0.08f, LeanTurnFastest = 240f;

    /// <summary> A flat direction in model space (about the model's up), turned from <paramref name="from"/> part of the way to <paramref name="to"/>. </summary>
    private static Vector3 TurnFlat(Vector3 from, Vector3 to, float dt)
    {
        to.Y = 0f;
        if (to.LengthSquared() < 1e-8f)
            return from;

        to = Vector3.Normalize(to);
        from.Y = 0f;
        if (from.LengthSquared() < 1e-8f)
            return to;

        from = Vector3.Normalize(from);
        var angle = MathF.Atan2(from.X * to.Z - from.Z * to.X, Vector3.Dot(from, to));
        var size = MathF.Abs(angle);
        if (size < 1e-5f)
            return to;

        var step = MathF.Min(size * (1f - MathF.Exp(-MathF.Max(dt, 0f) / LeanTurnSettle)), LeanTurnFastest * DeformMath.RadiansPerDegree * MathF.Max(dt, 0f));
        if (step >= size)
            return to;

        return Vector3.Normalize(Vector3.Transform(from, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.Sign(angle) * step)));
    }

    /// <summary> A body in a hug as it is now, in the world; false when it has no spine to tell. </summary>
    private bool HugBodyOf(Member member, float dt, out HugBody body)
    {
        body = default;
        if (!Chest(member, out var chest, out var front, out var up, out _))
            return false;

        // The hug leans from where the chest is now, hips' stance and all.
        chest = member.Moved(chest);

        var editor = member.Editor!;
        var pivot = chest;
        var spine = editor.Find("j_sebo_a");
        var canLean = false;
        if (spine.Valid && editor.TryGet(spine, out var lower))
        {
            pivot = editor.ToWorld(lower.Pos);
            canLean = true;
        }

        var hasHead = false;
        Vector3 head = default, neck = default;
        var size = 0f;
        var headBone = editor.Find("j_kao");
        if (canLean && headBone.Valid && editor.TryGet(headBone, out var kao))
        {
            head = editor.ToWorld(kao.Pos);
            size = Vector3.Distance(head, pivot);
            var neckBone = editor.Find("j_kubi");
            neck = neckBone.Valid && editor.TryGet(neckBone, out var kubi) ? editor.ToWorld(kubi.Pos) : Vector3.Lerp(pivot, head, 0.8f);
            hasHead = size > 0.05f;
        }

        // The side of the body the other is at: its front, its back when it is held from behind, its flank when the two stand beside each other.
        var way = member.HugWay;
        var facing = way switch { HugWay.Held => -front, HugWay.Side => Vector3.Cross(up, front) * (member.HugNearRight ? -1f : 1f), _ => front };

        // How far the chest's front is before its bone: by the real skin where it was read, so that chests meet skin to skin whatever their shape or
        // what is worn; else by the guess from the chest's bones. Taken up softly, as skin read point by point steps a little.
        var depth = way switch { HugWay.Held => HugBackDepth * editor.WorldPerModel, HugWay.Side => FlankDepth(editor, chest, facing, member.HugNearRight), _ => ChestDepth(editor, editor.ToModel(chest)) };
        // Beside each other it is the shoulders that meet, and a skin read without its arms says nothing of those.
        if (way != HugWay.Side && TouchOf(member) != null)
        {
            // From the chest's bone as high and as wide as the breasts are: they stand out further than the breastbone between them.
            var (low, high, wide) = (chest.Y, chest.Y, KissAside);
            if (way != HugWay.Held)
            {
                foreach (var name in ChestBones)
                {
                    if (BodyFrame.At(editor, name, out var at) && editor.ToWorld(at).Y is var level)
                        (low, high) = (MathF.Min(low, level), MathF.Max(high, level));
                }

                wide = BreastsWide(editor, chest, front);
            }

            // Looked for some times a second, not every frame: that alone would pose the whole chest's skin twice.
            member.HugDepthAge += MathF.Max(dt, 0f);
            if ((member.HugDepth <= 0f || member.HugDepthAge >= HugDepthAgain)
                && RealSkinAhead(member, chest with { Y = 0.5f * (low + high) }, facing, wide, 0.5f * (high - low) / editor.WorldPerModel + KissBand, out var ahead))
                (member.HugDepthSeen, member.HugDepthAge) = (ahead, 0f);
            // Taken whole at first, and while hips that went after a hand on something still come home: what it saw then is no measure to ease from.
            if (member.HugDepthSeen > 0f)
                member.HugDepth = member.HugDepth > 0f && !member.Stands ? member.HugDepth + (member.HugDepthSeen - member.HugDepth) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / HugDepthTime)) : member.HugDepthSeen;
            if (member.HugDepth > 0f)
                depth = member.HugDepth;
        }
        else
        {
            // The guess it goes by meanwhile: a skin read later is taken up from there, not in one step.
            (member.HugDepth, member.HugDepthSeen) = (way == HugWay.Side ? 0f : depth, 0f);
        }

        // A cloak or a bag on the back is no reason to stand off.
        if (way == HugWay.Held)
            depth = MathF.Min(depth, HugHeldDeep * editor.WorldPerModel);

        body = new HugBody(pivot, chest, up, depth, canLean, hasHead, head, neck, size, member.HugLeft ? -1f : 1f, way, editor.WorldPerModel);
        return true;
    }

    /// <summary> How far before the chest's bone its real skin is looked for, in metres on a body of usual size; and how slowly a new measure is taken up, and how soon it is looked for again, in seconds. </summary>
    private const float HugDepthMost = 0.3f, HugDepthTime = 0.3f, HugDepthAgain = 0.06f;

    /// <summary> How far the chest skin is in front of the chest bone, in metres. </summary>
    private static float ChestDepth(PoseEditor editor, Vector3 chestModel)
    {
        var depth = HugTouching * 0.5f * editor.WorldPerModel;
        foreach (var name in ChestBones)
        {
            var bone = editor.Find(name);
            if (!bone.Valid || !editor.TryGet(bone, out var at))
                continue;

            var size = Math.Clamp(MathF.Max(at.Scale.X, MathF.Max(at.Scale.Y, at.Scale.Z)), 0.5f, 3f);
            var front = MathF.Min(at.Pos.Z - chestModel.Z + 0.05f * size, 0.3f);
            depth = MathF.Max(depth, front * editor.WorldPerModel);
        }

        return depth;
    }

    private static readonly string[] ChestBones = ["j_mune_l", "j_mune_r"];

    /// <summary> How far each of two bodies in a hug leans in and over. </summary>
    private static (HugLean A, HugLean B) SolveHugLean(HugBody a, HugBody b)
    {
        b = b with { Aside = a.Aside };

        // The one behind leans in for most of the way, the one held leans back into it; beside each other both lean together only a little.
        var shareA = a.Way switch { HugWay.Behind => HugBehindShare, HugWay.Held => 1f - HugBehindShare, _ => 0.5f };
        var inA = ChestLean(a, b, shareA, LeanMostFor(a.Way), out var towardA);
        var inB = ChestLean(b, a, 1f - shareA, LeanMostFor(b.Way), out var towardB);
        if (a.Way is HugWay.Behind)
            inB *= HeldLeans(a, b);
        else if (a.Way is HugWay.Held)
            inA *= HeldLeans(b, a);
        if (a.Way == HugWay.Side || !a.HasHead || !b.HasHead || towardA == Vector3.Zero || towardB == Vector3.Zero)
            return (new HugLean(inA, 0f, towardA, a.Aside), new HugLean(inB, 0f, towardB, a.Aside));

        var most = HugSideMost * MathF.PI / 180f;
        float over;
        var share = 1f;
        if (HeadRoom(a, b, towardA, towardB, inA, inB, 0f) >= 0f)
        {
            over = 0f;
        }
        else if (HeadRoom(a, b, towardA, towardB, inA, inB, most) >= 0f)
        {
            float low = 0f, high = most;
            for (var k = 0; k < 16; k++)
            {
                var mid = (low + high) * 0.5f;
                if (HeadRoom(a, b, towardA, towardB, inA, inB, mid) >= 0f)
                    high = mid;
                else
                    low = mid;
            }

            over = high;
        }
        else
        {
            over = most;
            float low = 0f, high = 1f;
            if (HeadRoom(a, b, towardA, towardB, 0f, 0f, most) < 0f)
                high = 0f;

            for (var k = 0; k < 16 && high > 0f; k++)
            {
                var mid = (low + high) * 0.5f;
                if (HeadRoom(a, b, towardA, towardB, inA * mid, inB * mid, most) >= 0f)
                    low = mid;
                else
                    high = mid;
            }

            share = low;
        }

        // One behind a taller one, or no taller: its face stays off the back before it, both less far in for that.
        if (a.Way is HugWay.Behind or HugWay.Held)
        {
            bool Clear(float much) => a.Way == HugWay.Behind ? FaceRoom(a, b, towardA, towardB, inA * much, inB * much, over) >= 0f : FaceRoom(b, a, towardB, towardA, inB * much, inA * much, over) >= 0f;
            if (!Clear(share))
            {
                var (low, high) = (0f, share);
                for (var k = 0; k < 12; k++)
                {
                    var mid = (low + high) * 0.5f;
                    if (Clear(mid))
                        low = mid;
                    else
                        high = mid;
                }

                share = low;
            }
        }

        return (new HugLean(inA * share, over, towardA, a.Aside), new HugLean(inB * share, over, towardB, a.Aside));
    }

    private static float LeanMostFor(HugWay way) => (way switch { HugWay.Side => HugSideLean, HugWay.Held => HugHeldLean, _ => HugLeanMost }) * DeformMath.RadiansPerDegree;

    /// <summary> How much of its lean back into the other one held from behind keeps: none with its neck under that one's chest, where its head would go into it. </summary>
    private static float HeldLeans(in HugBody behind, in HugBody held)
        => 1f - DeformMath.SmoothStep(0f, HugHeldUnder * held.Scale, Vector3.Dot(behind.Chest - held.Neck, held.Up));

    /// <summary> How far a body leans in so its chest meets the other's, in radians, taking its share of the way, and the flat way toward the other. </summary>
    private static float ChestLean(in HugBody mine, in HugBody theirs, float share, float most, out Vector3 toward)
    {
        toward = Vector3.Zero;
        var between = theirs.Chest - mine.Chest;
        var flat = between - mine.Up * Vector3.Dot(between, mine.Up);
        var height = Vector3.Distance(mine.Pivot, mine.Chest);
        if (!mine.CanLean || flat.LengthSquared() <= 1e-6f || height <= 0.02f)
            return 0f;

        toward = Vector3.Normalize(flat);
        var gap = MathF.Max(0f, (mine.Apart > 0f ? mine.Apart : flat.Length()) - mine.Depth - theirs.Depth) * share;
        return MathF.Min(MathF.Atan2(gap, height), most);
    }

    /// <summary> How much room the two heads have once both bodies lean as given: 0 or more when neither head is in the other, nor in the other's neck. </summary>
    private static float HeadRoom(in HugBody a, in HugBody b, Vector3 towardA, Vector3 towardB, float inA, float inB, float over)
    {
        var headA = LeanedHead(a, towardA, inA, over, out var neckA);
        var headB = LeanedHead(b, towardB, inB, over, out var neckB);
        var r = HeadRadius * 0.5f * (a.Size + b.Size);

        var left = Vector3.Cross(a.Up, towardA) * a.Aside;
        var room = Room(headB - headA, towardA, left, a.Up, 3.0f * r, 2.0f * r, 2.6f * r);
        room = MathF.Min(room, Room(headB - Closest(neckA, headA, headB), towardA, left, a.Up, 2.0f * r, 1.6f * r, 1.6f * r));
        return MathF.Min(room, Room(headA - Closest(neckB, headB, headA), towardA, -left, a.Up, 2.0f * r, 1.6f * r, 1.6f * r));
    }

    /// <summary> Where the middle of a head goes, and the neck, when the body leans in and over as given about its lower spine. </summary>
    private static Vector3 LeanedHead(in HugBody body, Vector3 toward, float leanIn, float over, out Vector3 neck)
    {
        var axis = Vector3.Normalize(Vector3.Cross(body.Up, toward));
        var turn = Quaternion.CreateFromAxisAngle(toward, over * body.Aside) * Quaternion.CreateFromAxisAngle(axis, leanIn);
        neck = body.Pivot + Vector3.Transform(body.Neck - body.Pivot, turn);
        return body.Pivot + Vector3.Transform(body.Head + body.Up * (HeadAbove * body.Size) - body.Pivot, turn);
    }

    /// <summary> How far aside one head is beyond what it needs, in head widths. </summary>
    private static float Room(Vector3 apart, Vector3 front, Vector3 side, Vector3 aboveAxis, float inFront, float beside, float above)
    {
        var f = Vector3.Dot(apart, front) / inFront;
        var u = Vector3.Dot(apart, aboveAxis) / above;
        var near = 1f - (f * f + u * u);
        const float soft = 0.25f;
        var need = near <= 0f ? 0f : (MathF.Sqrt(near + soft * soft) - soft) / (MathF.Sqrt(1f + soft * soft) - soft);
        return Vector3.Dot(apart, side) / beside - need;
    }

    /// <summary> The point on the line from <paramref name="from"/> to <paramref name="to"/> closest to <paramref name="point"/>. </summary>
    private static Vector3 Closest(Vector3 from, Vector3 to, Vector3 point)
    {
        var line = to - from;
        var length = line.LengthSquared();
        return length < 1e-8f ? from : from + line * Math.Clamp(Vector3.Dot(point - from, line) / length, 0f, 1f);
    }

    /// <summary> How fast an arm goes over to where it should be after waiting for somebody who was not drawn for a moment. </summary>
    private const float CatchUpSpeed = 1f, CatchUpLeast = 0.3f;

    /// <summary> One more frame of an arm going over from where it waited (<paramref name="from"/>) to where it should be now (<paramref name="to"/>). </summary>
    private static float CatchUp(ref float left, ref float time, Vector3 from, Vector3 to, float go, float dt, float length = -1f)
    {
        time = MathF.Max(time, MathF.Max(CatchUpLeast, (length >= 0f ? length : Vector3.Distance(from, to)) / CatchUpSpeed));

        left = MathF.Max(0f, left - Math.Clamp(go, 0f, 1f) * MathF.Max(dt, 0f) / time);
        if (left <= 0f)
            time = 0f;

        return DeformMath.SmoothStep(0f, 1f, 1f - left);
    }

    /// <summary> How far a hug arm reaches at most, as a share of the straight arm, and how far in it starts to fall short of a back further away, gently. </summary>
    private const float HugReachMost = 0.98f, HugReachSoft = 0.88f;

    /// <summary> The point a wrist is to go to, or failing that the point toward it from the shoulder the arm can get to without locking straight. </summary>
    private static Vector3 WithinReach(Vector3 shoulder, Vector3 point, float length, float animated, float weight)
    {
        var from = point - shoulder;
        var distance = from.Length();
        var share = DeformMath.SmoothStep(0f, 0.5f, weight);
        var most = length * HugReachMost;
        var soft = length * HugReachSoft;
        most += (MathF.Max(most, animated) - most) * (1f - share);
        soft += (MathF.Max(soft, animated) - soft) * (1f - share);
        if (distance <= soft || distance < 1e-6f || !(length > 0f))
            return point;

        var room = most - soft;
        var kept = room > 1e-5f ? soft + room * MathF.Tanh((distance - soft) / room) : soft;
        return shoulder + from * (kept / distance);
    }

    /// <summary> One of the game's hands of a character in a hug: it goes where the way of holding has it on the other (see <see cref="HugSpot"/>), the palm flat on the
    /// real skin there if that was read, and comes out of the hug softly when something else takes the hand. </summary>
    private void UpdateHugHand(HandState hand, float blendTime, float dt)
    {
        var member = hand.Owner;
        var partner = member.HugPartner!;
        var editor = member.Editor!;
        var theirs = partner.Ready ? partner.Editor : null;
        if (!hand.Hugging)
        {
            hand.WristStep = hand.ArmStep = -10;
            hand.Hugging = true;
            hand.HugTargetValid = false;
            hand.HugCatchUp = hand.HugCatchUpTime = 0f;

            hand.FollowsHug = member.HugWeight < 0.05f;
            hand.Weight = hand.WeightVelocity = 0f;
        }

        hand.Holding = false;
        var emote = TakenAway(hand);
        if (hand.PinOwner != null || emote || !hand.Setup.Enabled)
        {
            hand.FollowsHug = false;
            hand.Weight = MathF.Min(member.HugWeight, DeformMath.Ease(hand.Weight, 0f, ref hand.WeightVelocity, dt, emote ? LetGoForEmote(hand, blendTime) : HugFade(blendTime) * HugHandAlone));
            if (hand.Weight <= LetGoBelow(hand))
            {
                hand.Weight = hand.WeightVelocity = 0f;
                hand.Hugging = false;
                return;
            }
        }
        else if (hand.FollowsHug)
        {
            hand.Weight = member.HugWeight;
            hand.WeightVelocity = 0f;
        }
        else
        {
            hand.Weight = MathF.Min(member.HugWeight, DeformMath.Ease(hand.Weight, member.HugWeight, ref hand.WeightVelocity, dt, HugFade(blendTime) * HugHandAlone));
            hand.FollowsHug = hand.Weight >= member.HugWeight - 1e-4f;
        }

        var shown = Shown(hand.Weight, member.HugEnding);
        if (shown <= 0f)
            return;

        Vector3 target, palmWorld, fingersWorld = Vector3.Zero;
        var onBack = false;
        var sideHint = new Vector3(hand.IsRight ? -1f : 1f, -0.35f, -0.1f);
        if (theirs != null)
        {
            var plain = sideHint;
            if (!HugSpot(hand, theirs, out var spot, out var outward, out sideHint))
                return;

            // An elbow that goes up over a shoulder or back behind somebody gets there as the arm does, not all at once as it sets off.
            sideHint = Vector3.Lerp(plain, sideHint, DeformMath.SmoothStep(0f, 1f, hand.Weight));

            // That is a guess at where the back is: with the real skin read, the palm goes onto the back itself, and lies as it faces.
            onBack = OnRealSkin(partner, null, hand, spot, ref outward, out var onSkin);
            if (onBack)
                spot = onSkin;

            // Over the shoulders from behind the two hands meet before the chest: the left one lies on the right, not in it.
            if (member is { HugWay: HugWay.Behind, HugHigh: true } && !hand.IsRight && OtherArm(hand) is { Hugging: true } && 1f - HugOffShoulders(member.HugApart, theirs.WorldPerModel) is > 0f and var over)
                (onBack, spot) = (onBack && over < 0.3f, spot + outward * (2f * over * HandShape.HalfThickness * hand.PalmLength));

            target = spot + outward * (HandShape.HalfThickness * hand.PalmLength);
            palmWorld = -outward;
            var on = spot - hand.ShoulderWorld;
            var flat = on - outward * Vector3.Dot(on, outward);
            if (flat.LengthSquared() > 1e-6f)
                fingersWorld = Vector3.Normalize(flat);

            if (hand.HugCatchUp > 0f && hand.HugTargetValid)
            {
                var go = ReferenceEquals(member.HugWanted, partner) ? DeformMath.SmoothStep(0.3f, 0.8f, member.HugStance) : 0f;
                var share = CatchUp(ref hand.HugCatchUp, ref hand.HugCatchUpTime, hand.HugFrom, target, go, dt);
                target = Vector3.Lerp(hand.HugFrom, target, share);
                palmWorld = Toward(hand.HugFromPalm, palmWorld, share, Vector3.Zero);
                if (fingersWorld != Vector3.Zero && hand.HugFromFingers != Vector3.Zero)
                    fingersWorld = Toward(hand.HugFromFingers, fingersWorld, share, Vector3.Zero);
            }

            hand.HugTarget = target;
            hand.HugPalm = palmWorld;
            hand.HugFingers = fingersWorld;
            hand.HugTargetValid = true;
        }
        else if (hand.HugTargetValid)
        {
            target = hand.HugTarget;
            palmWorld = hand.HugPalm;
            fingersWorld = hand.HugFingers;
            (hand.HugFrom, hand.HugFromPalm, hand.HugFromFingers) = (target, palmWorld, fingersWorld);
            hand.HugCatchUp = 1f;
            hand.HugCatchUpTime = 0f;
        }
        else
        {
            hand.Weight = hand.WeightVelocity = 0f;
            return;
        }

        var palmTarget = Vector3.Zero;
        var fingersTarget = Vector3.Zero;
        var facing = hand.HasPalm && palmWorld != Vector3.Zero;
        if (facing)
        {
            palmTarget = editor.DirectionToModel(palmWorld);
            if (fingersWorld != Vector3.Zero)
                fingersTarget = editor.DirectionToModel(fingersWorld);
        }

        // On a back that was read the palm lies on its skin, the fingers close on it and the arm stays out of both bodies, as a hand in a hold does.
        var lie = default(SkinLie);
        var room = default(ArmRoom);
        if (onBack && facing)
        {
            var palmOut = HandShape.HalfThickness * hand.PalmLength;
            lie.On = lie.Lift = true;
            lie.Normal = Vector3.Normalize(-palmTarget);
            (lie.Approach, lie.Given) = (1f - hand.Weight, true);
            lie.Out = palmOut / MathF.Max(editor.WorldPerModel, 1e-4f);
            lie.LiftShare = 1f;
            lie.Surface = WithRealSkin(new GripSurface { Point = editor.ToModel(target + palmWorld * palmOut), Normal = lie.Normal }, partner, null, hand, editor);
            room = RoomFor(hand, partner, null, target);
        }

        hand.Pull = Vector3.Distance(hand.GripWorld, target) * hand.Weight;

        var goes = theirs != null ? HugRound(hand, theirs, ClearFrom(hand), target, shown) : Vector3.Lerp(ClearFrom(hand), target, shown);
        var shortfall = WriteArm(hand, editor.ToModel(goes), palmTarget, fingersTarget, facing, shown, stepCount, dt, sideHint, softReach: true, lie: lie, room: room);
        hand.ClearShown = hand.Clear * (1f - hand.Weight);
        if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
        {
            var grip = MathF.Min(Math.Clamp(hand.Setup.FingerCurl, 0f, 1f), TouchCurl);
            if (lie.On)
                FingersOn(hand, lie.Surface, grip, HandShape.FullGrip, shown, dt, measured: lie.Surface.Measured);
            else
                PoseFingers(hand, grip, HandShape.FullGrip, shown, dt);
        }

        hand.Holding = true;
        hand.MeetWorld = target;
        hand.Shortfall = shortfall * editor.WorldPerModel;
    }

    /// <summary> Decides which hands rest on which spots: first the hands put on a place, which ClaimPins settled. </summary>
    private void PairSpots(List<Member> members, bool allowed, float dt)
    {
        foreach (var member in members)
        {
            foreach (var spot in member.Spots)
                spot.Wanted = null;
            foreach (var hand in member.Hands)
                hand.WantedSpot = null;
        }

        if (!allowed)
            return;

        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                if (!hand.Pinned || hand.PinOwner is not { } pinned || pinned.Wanted != null)
                    continue;

                hand.WantedSpot = pinned;
                pinned.Wanted = hand;
            }
        }

        spotPairs.Clear();
        foreach (var member in members)
        {
            if (!member.Ready)
                continue;

            foreach (var hand in member.Hands)
            {
                if (!hand.Setup.Enabled || !hand.Setup.Touch || !hand.Found || !MayTake(hand, HandUse.Reach))
                    continue;

                var reach = MathF.Max(hand.Setup.TouchDistance, 0.05f);
                foreach (var other in members)
                {
                    // Who is held from behind does not reach back for the one who holds: those hands stay as the animation has them.
                    if (ReferenceEquals(other, member) || !other.Ready || !MayLink(member, other) || HeldBy(member, other))
                        continue;

                    var soonHeld = SoonHeldBy(member, other);
                    foreach (var spot in other.Spots)
                    {
                        if (member.Stranger && !ClosenessRules.ForStrangers(spot.Setup.Template))
                            continue;
                        if (!spot.Setup.Enabled || !spot.Found || spot.Wanted != null || pinClaims.Contains(spot) || (spot.Adult && (!AllowAdult || !member.Setup.Adult || !member.TakesPart || !other.TakesPart)))
                            continue;

                        var touching = ReferenceEquals(hand.Spot, spot);
                        if (!touching && soonHeld)
                            continue;

                        var resume = !touching && ReferenceEquals(hand.ResumeSpot, spot);
                        var gap = touching && hand.HeldGap >= 0f ? hand.HeldGap : Vector3.Distance(hand.GripWorld, spot.WorldPos);
                        if (gap >= reach * (touching || resume ? StayFactor : 1f))
                            continue;

                        if (Vector3.Distance(hand.ShoulderWorld, spot.WorldPos) > hand.ReachWorld * (touching || resume ? 1.05f : 0.98f))
                            continue;
                        if (FarSide(spot, hand, touching || resume ? -0.15f : 0f))
                            continue;

                        if (!touching)
                        {
                            var key = (hand.Id, spot.Id);
                            var seconds = spotsNear.TryGetValue(key, out var near) && near.Step == stepCount - 1 ? near.Seconds + dt : 0f;
                            spotsNear[key] = (seconds, stepCount);
                            if (seconds < TakeAfter && !resume)
                                continue;
                        }

                        spotPairs.Add((touching || resume ? gap * 0.5f : gap, hand, spot));
                    }
                }
            }
        }

        spotPairs.Sort(static (x, y) => x.Score.CompareTo(y.Score));
        foreach (var (_, hand, spot) in spotPairs)
        {
            if (hand.WantedSpot != null || spot.Wanted != null)
                continue;

            hand.WantedSpot = spot;
            spot.Wanted = hand;
        }

        if (spotsNear.Count > 64)
        {
            restKeys.Clear();
            restKeys.AddRange(spotsNear.Keys);
            foreach (var key in restKeys)
            {
                if (spotsNear[key].Step < stepCount)
                    spotsNear.Remove(key);
            }
        }
    }

    /// <summary> A hand resting on a spot: the palm flat against the skin, the fingers pointing on the way the arm reached, closed a little over the body. </summary>
    private void UpdateTouch(HandState hand, float blendTime, float dt)
    {
        hand.Holding = false;
        hand.Hugging = false;

        if (!ReferenceEquals(hand.Spot, hand.WantedSpot) && (hand.Weight <= LetGoBelow(hand) || hand.Spot == null))
        {
            if (hand.WantedSpot != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" touches {hand.WantedSpot.Owner.Label} \"{hand.WantedSpot.Setup.Name}\"");
            else if (hand.Spot != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" stops touching {hand.Spot.Owner.Label} \"{hand.Spot.Setup.Name}\"");

            hand.Spot = hand.WantedSpot;
            if (hand.Spot != null && !ReferenceEquals(hand.Spot, hand.ResumeSpot))
                (hand.ResumeHand, hand.ResumeSpot) = (null, null);
            hand.SpotPinned = hand.Spot != null && hand.Pinned && ReferenceEquals(hand.Spot, hand.PinOwner);
            hand.Weight = hand.WeightVelocity = 0f;
            hand.WristStep = hand.ArmStep = -10;
            hand.HeldGap = -1f;

            // Forget the place before: a hand that waited or folded there would set off for the next one from that old spot.
            hand.TouchTargetValid = hand.FoldHeld = false;
            hand.TouchCatchUp = hand.TouchCatchUpTime = 0f;
        }
        else if (hand.Spot != null && ReferenceEquals(hand.Spot, hand.WantedSpot))
        {
            hand.SpotPinned = hand.Pinned && ReferenceEquals(hand.Spot, hand.PinOwner);
        }

        var spot = hand.Spot;
        if (spot == null || !hand.Found || !hand.Owner.Ready)
        {
            hand.Weight = hand.WeightVelocity = 0f;
            hand.TouchTargetValid = false;
            hand.TouchCatchUp = hand.TouchCatchUpTime = 0f;
            return;
        }

        var editor = hand.Owner.Editor!;
        var fold = hand.ReachWorld * FoldShare;
        var side = RoundSide(hand, editor);
        if (!spot.Found || !spot.Owner.Ready)
        {
            if (!hand.TouchTargetValid)
            {
                hand.Weight = hand.WeightVelocity = 0f;
                return;
            }

            if (ReferenceEquals(hand.WantedSpot, spot))
                hand.WeightVelocity = 0f;
            else
                hand.Weight = DeformMath.Ease(hand.Weight, 0f, ref hand.WeightVelocity, dt, TouchFade(hand, blendTime + MathF.Min(hand.Pull * 1.5f, 0.9f), hand.TouchTarget, side));

            (hand.TouchFrom, hand.TouchFromPalm, hand.TouchFromFingers) = (hand.TouchTarget, hand.TouchPalm, hand.TouchFingers);
            hand.TouchCatchUp = 1f;
            hand.TouchCatchUpTime = 0f;
            if (hand.Weight <= 0f)
                return;

            WriteTouch(hand, editor, hand.TouchTarget, hand.TouchPalm, hand.TouchFingers, dt);
            return;
        }

        // A hand that was put somewhere lies where it was let go on the place; one that rests by itself, on the place's middle.
        var (place, outward) = (spot.WorldPos, spot.WorldOut);
        if (hand.Pinned && ReferenceEquals(spot, hand.PinOwner))
            PinPoint(hand, spot, out place, out outward);

        var gap = Vector3.Distance(hand.GripWorld, place);
        var reach = hand.Pinned ? 10f : MathF.Max(hand.Setup.TouchDistance, 0.05f);
        var agreed = ReferenceEquals(hand.WantedSpot, spot);

        var apart = Vector3.Distance(hand.ShoulderWorld, place);
        if (!agreed || hand.HeldGap < 0f)
            hand.HeldGap = gap;
        else
            hand.HeldGap = MathF.Min(gap, hand.HeldGap + reach * HeldGapGrowth * dt + MathF.Max(0f, apart - hand.LastShoulders));
        hand.LastShoulders = apart;

        var outOfReach = MathF.Max(0f, apart - hand.ReachWorld * 0.99f);
        var stretch = 1f - DeformMath.SmoothStep(reach * 0.85f, reach, hand.HeldGap);
        var desired = agreed ? stretch * (1f - DeformMath.SmoothStep(0.02f, 0.08f, outOfReach)) : 0f;

        // Onto the real skin where the body has one, and lying as that skin faces; else onto the measured chest, as before.
        var onSkin = place;
        if (ByRealSkin(spot.Owner, spot) && OnRealSkin(spot.Owner, spot, hand, place, ref outward, out var onReal))
        {
            onSkin = onReal;
        }
        else if (spot.ProfileShare > 0f)
        {
            var raised = outward;
            onSkin = RaiseOntoSkin(spot.Owner, onSkin, ref raised);
        }

        var target = onSkin + outward * (HandShape.HalfThickness * hand.PalmLength);

        var fade = desired < hand.Weight ? TakenAway(hand) ? LetGoForEmote(hand, blendTime) : blendTime + MathF.Min(hand.Pull * 1.5f, 0.9f) : blendTime;
        var had = hand.Weight;
        hand.Weight = DeformMath.Ease(hand.Weight, desired, ref hand.WeightVelocity, dt, TouchFade(hand, fade, hand.TouchTargetValid ? hand.TouchTarget : target, side, out var way));

        if (hand.Weight > had && dt > 0f && float.IsFinite(way) && way > 0.05f && (hand.Weight - had) * way > TouchPaceMost * dt)
            (hand.Weight, hand.WeightVelocity) = (had + TouchPaceMost * dt / way, TouchPaceMost / way);
        hand.Gap = gap;
        if (hand.Weight <= 0f)
        {
            hand.TouchTargetValid = hand.FoldHeld = false;
            hand.TouchCatchUp = hand.TouchCatchUpTime = 0f;
            return;
        }

        var palm = -outward;

        var fingers = Vector3.Zero;
        var on = place - hand.ShoulderWorld;
        var flat = on - outward * Vector3.Dot(on, outward);
        if (flat.LengthSquared() > 1e-6f)
            fingers = Vector3.Normalize(flat);

        if (hand.TouchTargetValid && (apart < fold || (hand.FoldHeld && apart < fold * 1.1f)))
        {
            if (!hand.FoldHeld)
            {
                hand.FoldHeld = true;
                hand.FoldModel = editor.ToModel(hand.TouchTarget);
                hand.FoldPalmModel = editor.DirectionToModel(hand.TouchPalm);
                hand.FoldFingersModel = editor.DirectionToModel(hand.TouchFingers);
            }

            target = editor.ToWorld(hand.FoldModel);
            palm = editor.DirectionToWorld(hand.FoldPalmModel);
            fingers = editor.DirectionToWorld(hand.FoldFingersModel);
            (hand.TouchFrom, hand.TouchFromPalm, hand.TouchFromFingers) = (target, palm, fingers);
            hand.TouchCatchUp = 1f;
            hand.TouchCatchUpTime = 0f;
        }
        else
        {
            hand.FoldHeld = false;
        }

        hand.TouchApproach = hand.FoldHeld ? 1f : 0f;

        if (!hand.FoldHeld && hand.TouchCatchUp > 0f && hand.TouchTargetValid)
        {
            var length = RoundLength(hand.ShoulderWorld, hand.TouchFrom, target, fold, side);
            var share = CatchUp(ref hand.TouchCatchUp, ref hand.TouchCatchUpTime, hand.TouchFrom, target, agreed ? 1f : 0f, dt, length);
            target = Round(hand.ShoulderWorld, hand.TouchFrom, target, share, fold, side);
            hand.TouchApproach = 1f - share;
            palm = Toward(hand.TouchFromPalm, palm, share, Vector3.Zero);
            if (fingers != Vector3.Zero && hand.TouchFromFingers != Vector3.Zero)
                fingers = Toward(hand.TouchFromFingers, fingers, share, Vector3.Zero);
        }

        (hand.TouchTarget, hand.TouchPalm, hand.TouchFingers) = (target, palm, fingers);
        hand.TouchTargetValid = true;
        WriteTouch(hand, editor, target, palm, fingers, dt);
    }

    /// <summary> How close to its own shoulder a hand may be put at the least, as a share of the arm's reach: about as close as an arm folds. </summary>
    private const float FoldShare = 0.3f;

    /// <summary> Where the hand goes for a point: the point itself, or for one closer to the shoulder than <see cref="FoldShare"/> of the arm's reach, that far out the same way. </summary>
    private static Vector3 OutOfShoulder(HandState hand, Vector3 target)
    {
        var fold = hand.ReachWorld * FoldShare;
        var from = target - hand.ShoulderWorld;
        var distance = from.Length();
        return distance >= fold || distance < 1e-5f || !(fold > 0f) ? target : hand.ShoulderWorld + from * (fold / distance);
    }

    /// <summary> Where a resting hand goes for a point, and so where its way there and back ends. </summary>
    private static Vector3 InReach(HandState hand, Vector3 target)
        => WithinReach(hand.ShoulderWorld, OutOfShoulder(hand, target), hand.ReachWorld, 0f, 1f);

    /// <summary> The point <paramref name="share"/> of the way from <paramref name="from"/> to <paramref name="to"/>. </summary>
    private static Vector3 Round(Vector3 centre, Vector3 from, Vector3 to, float share, float near, Vector3 side)
    {
        share = Math.Clamp(share, 0f, 1f);
        var straight = Vector3.Lerp(from, to, share);
        var a = from - centre;
        var b = to - centre;
        var la = a.Length();
        var lb = b.Length();
        if (la < 1e-4f || lb < 1e-4f)
            return straight;

        var distance = la + (lb - la) * share;
        var first = 1f - DeformMath.SmoothStep(0f, RoundFirst, share);
        var outward = straight - centre;
        var length = outward.Length();
        if (first > 0f && length > 1e-4f)
            straight = Vector3.Lerp(straight, centre + outward * (distance / length), first);

        var round = 1f - DeformMath.SmoothStep(near * 0.5f, near, Vector3.Distance(Closest(from, to, centre), centre));
        if (round <= 0f)
            return straight;

        var way = RoundWay(a / la, b / lb, share, side);
        return Vector3.Lerp(straight, centre + way * distance, round);
    }

    /// <summary> The way from the shoulder <paramref name="share"/> of the way round from one way to another (unit directions). </summary>
    private static Vector3 RoundWay(Vector3 from, Vector3 to, float share, Vector3 side)
    {
        var across = to - from;
        var length = across.LengthSquared();
        if (length < 1e-8f)
            return to;

        var middle = from + to;
        var opposite = 1f - DeformMath.SmoothStep(-1f, -0.5f, Vector3.Dot(from, to));
        if (opposite > 0f)
        {
            var aside = side - across * (Vector3.Dot(side, across) / length);
            if (aside.LengthSquared() > 1e-6f)
                middle += Vector3.Normalize(aside) * (2f * opposite);
        }

        if (middle.LengthSquared() < 1e-8f)
            return TurnShare(from, to, share);

        var mid = Vector3.Normalize(middle);
        return TurnShare(TurnShare(from, mid, share), TurnShare(mid, to, share), share);
    }

    /// <summary> How much of the way, from where the animation has the hand, keeps its distance from the shoulder going over evenly in any case (see <see cref="Round"/>). </summary>
    private const float RoundFirst = 0.12f;

    /// <summary> Unit direction <paramref name="from"/> turned <paramref name="share"/> of the way to <paramref name="to"/>. </summary>
    private static Vector3 TurnShare(Vector3 from, Vector3 to, float share)
        => DeformMath.TurnToward(from, to, DeformMath.AngleDegrees(from, to) * share);

    /// <summary> The side a hand goes round its own shoulder on when either way would do (see <see cref="RoundWay"/>). </summary>
    private static Vector3 RoundSide(HandState hand, PoseEditor editor)
        => editor.DirectionToWorld(new Vector3(hand.IsRight ? -0.25f : 0.25f, hand.Foot ? 0.2f : 0.5f, 1f));

    /// <summary> How long the whole way <see cref="Round"/> goes from one point to the other is, measured over a few pieces. </summary>
    private static float RoundLength(Vector3 centre, Vector3 from, Vector3 to, float near, Vector3 side)
    {
        const int pieces = 8;
        var length = 0f;
        var last = from;
        for (var k = 1; k <= pieces; k++)
        {
            var next = Round(centre, from, to, k / (float)pieces, near, side);
            length += Vector3.Distance(last, next);
            last = next;
        }

        return length;
    }

    /// <summary> How fast a hand goes onto a place and off it again, in metres a second on average along the way it goes, at the most: an arm's own pace. </summary>
    private const float TouchPace = 1.5f;

    /// <summary> How long a hand takes to rest on a place or come off it, in seconds: <paramref name="fade"/>, or longer where the way is too long for that at <see cref="TouchPace"/>. </summary>
    private static float TouchFade(HandState hand, float fade, Vector3 target, Vector3 side) => TouchFade(hand, fade, target, side, out _);

    /// <summary> The same, with how long the way is, in metres (not a number where it cannot be told). </summary>
    private static float TouchFade(HandState hand, float fade, Vector3 target, Vector3 side, out float length)
    {
        length = RoundLength(hand.ShoulderWorld, hand.GripWorld, InReach(hand, target), hand.ReachWorld * FoldShare, side);
        return float.IsFinite(length) ? MathF.Max(fade, length / TouchPace) : fade;
    }

    /// <summary> How fast a hand goes onto a place at its fastest, in metres a second along the way it goes. </summary>
    private const float TouchPaceMost = 2.4f;

    /// <summary> Rests the hand on a place as worked out: the arm brings the palm there, as far as the hand has taken hold, with the palm and fingers given (world directions). </summary>
    private void WriteTouch(HandState hand, PoseEditor editor, Vector3 target, Vector3 palm, Vector3 fingers, float dt)
    {
        var palmTarget = Vector3.Zero;
        var fingersTarget = Vector3.Zero;
        var facing = hand.HasPalm && palm != Vector3.Zero;
        if (facing)
        {
            palmTarget = editor.DirectionToModel(palm);
            if (fingers != Vector3.Zero)
                fingersTarget = editor.DirectionToModel(fingers);
        }

        var lie = default(SkinLie);
        if (facing)
        {
            var palmOut = HandShape.HalfThickness * hand.PalmLength;
            var skin = target + palm * palmOut;
            lie.On = lie.Lift = true;
            lie.Normal = Vector3.Normalize(-palmTarget);
            (lie.Approach, lie.Given) = (hand.TouchApproach, true);
            lie.Out = palmOut / MathF.Max(editor.WorldPerModel, 1e-4f);
            lie.LiftShare = 1f;
            lie.Surface = hand.Spot is { Found: true } spot && spot.Owner.Ready && !hand.FoldHeld
                ? ByRealSkin(spot.Owner, spot) ? WithRealSkin(GripOf(spot, skin, -palm, editor), spot.Owner, spot, hand, editor) : GripOf(spot, skin, -palm, editor)
                : new GripSurface { Point = editor.ToModel(skin), Normal = lie.Normal };
        }

        var point = Round(hand.ShoulderWorld, ClearFrom(hand), InReach(hand, target), hand.Weight, hand.ReachWorld * FoldShare, RoundSide(hand, editor));
        hand.Pull = Vector3.Distance(hand.GripWorld, point);
        var room = hand.Spot is { Found: true } on && on.Owner.Ready ? RoomFor(hand, on.Owner, on) : RoomFor(hand, null, null);
        var shortfall = WriteArm(hand, editor.ToModel(point), palmTarget, fingersTarget, facing, hand.Weight, stepCount, dt, softReach: true, lie: lie, room: room);
        hand.ClearShown = hand.Clear * (1f - hand.Weight);

        if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
        {
            var grip = MathF.Min(Math.Clamp(hand.Setup.FingerCurl, 0f, 1f), TouchCurl);
            if (facing)
                FingersOn(hand, lie.Surface, grip, HandShape.FullGrip, hand.Weight, dt, measured: lie.Surface.Measured);
            else
                PoseFingers(hand, grip, HandShape.FullGrip, hand.Weight, dt);
        }

        hand.Holding = true;
        hand.MeetWorld = target;
        hand.Shortfall = shortfall * editor.WorldPerModel;
    }

    private void UpdateHand(HandState hand, float blendTime, float dt)
    {
        hand.Holding = false;
        hand.Hugging = false;
        hand.Clasp = 0f;
        hand.MeetAsideShown = Vector3.Zero;

        if (!ReferenceEquals(hand.Partner, hand.Wanted) && (hand.Partner == null || hand.Weight <= WalkLetGoBelow(hand, hand.Partner)))
        {
            if (hand.Wanted != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" takes {hand.Wanted.Owner.Label} \"{hand.Wanted.Setup.Name}\"");
            else if (hand.Partner != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" lets go of {hand.Partner.Owner.Label} \"{hand.Partner.Setup.Name}\"");

            hand.Partner = hand.Wanted;
            if (hand.Partner != null && !ReferenceEquals(hand.Partner, hand.ResumeHand))
                (hand.ResumeHand, hand.ResumeSpot) = (null, null);
            hand.HeldGap = -1f;
            hand.Weight = hand.WeightVelocity = 0f;
            hand.LetGoShare = hand.LetGoShareVelocity = 0f;
            hand.WristStep = hand.ArmStep = -10;
            hand.MeetAside = Vector3.Zero;
        }

        var partner = hand.Partner;
        if (partner == null || !hand.Found || !partner.Found || !hand.Owner.Ready || !partner.Owner.Ready)
        {
            hand.Weight = hand.WeightVelocity = 0f;
            return;
        }

        var gap = Vector3.Distance(hand.GripWorld, partner.GripWorld);
        var grab = GrabOf(hand, partner);
        var agreed = ReferenceEquals(partner.Partner, hand) && ReferenceEquals(hand.Wanted, partner);
        var meet = MeetingPoint(hand, partner, out var outOfReach);

        var unmoved = meet;
        if (hand.MeetAside != Vector3.Zero && ReferenceEquals(partner.Partner, hand) && hand.MeetAside == partner.MeetAside)
        {
            meet += hand.MeetAside;
            for (var pass = 0; pass < 8; pass++)
                meet = (Pull(meet, hand) + Pull(meet, partner)) * 0.5f;
        }

        var shoulders = Vector3.Distance(hand.ShoulderWorld, partner.ShoulderWorld);
        if (!agreed || hand.HeldGap < 0f)
        {
            hand.HeldGap = gap;
        }
        else
        {
            var growth = grab * HeldGapGrowth * dt + MathF.Max(0f, shoulders - hand.LastShoulders);
            hand.HeldGap = MathF.Min(gap, hand.HeldGap + growth);
        }

        hand.LastShoulders = shoulders;

        var (firmTo, looseAt) = WalkHolds(hand, partner) ? (grab + WalkLagFirm, grab + WalkLagMost) : (grab * 0.85f, grab);
        var stretch = 1f - DeformMath.SmoothStep(firmTo, looseAt, hand.HeldGap);

        if (hand.HeldGap < gap)
        {
            var dragged = MathF.Max(DeformMath.SmoothStep(DragMost * 0.7f, DragMost, hand.Pull), DeformMath.SmoothStep(90f, 130f, hand.Swing));
            stretch = MathF.Min(stretch, MathF.Max(1f - DeformMath.SmoothStep(firmTo, looseAt, gap), 1f - dragged));
        }

        var (shortFrom, shortTo) = WalkHolds(hand, partner) ? (0f, WalkShortTo) : (0.02f, 0.08f);
        var desired = agreed ? stretch * (1f - DeformMath.SmoothStep(shortFrom, shortTo, outOfReach)) : 0f;
        var wringing = false;
        if (WalkHolds(hand, partner))
        {
            var strain = MathF.Max(Strain(hand, meet), Strain(partner, meet));

            var wrung = MathF.Max(hand.WrungStep >= stepCount - 1 ? hand.Wrung : 0f, partner.WrungStep >= stepCount - 1 ? partner.Wrung : 0f);
            var wrungStrain = StrainTo * DeformMath.SmoothStep(WrungFrom, WrungTo, wrung);
            strain = MathF.Max(strain, wrungStrain);
            wringing = wrung > WrungFrom;
            if (strain >= hand.Strain)
                (hand.Strain, hand.StrainFor) = (MathF.Max(wrungStrain, hand.Strain + (strain - hand.Strain) * MathF.Min(1f, dt / StrainRise)), 0f);
            else if ((hand.StrainFor += dt) > StrainHold)
                hand.Strain = MathF.Max(strain, hand.Strain - StrainFall * dt);
            if (!float.IsFinite(hand.Strain + hand.StrainFor))
                (hand.Strain, hand.StrainFor) = (0f, 0f);
            desired *= 1f - DeformMath.SmoothStep(StrainFrom, StrainTo, hand.Strain);
        }
        else
        {
            (hand.Strain, hand.StrainFor) = (0f, 0f);
        }

        var turnedApart = !agreed && WalkHolds(hand, partner) && !Paired(hand, partner, keep: true);
        var fade = desired < hand.Weight
            ? TakenAway(hand) || TakenAway(partner) || turnedApart || wringing || ArmsRest(hand, partner) ? LetGoForEmote(hand, blendTime) : blendTime + MathF.Min(hand.Pull * 1.5f, 0.9f)
            : WalkHolds(hand, partner) ? blendTime + MathF.Min(Vector3.Distance(hand.GripWorld, meet) * WalkReachSlower, WalkReachSlowest) : blendTime;

        if (desired < hand.Weight && TooFar(hand, partner))
            fade = MathF.Max(fade, TooFarFade);
        hand.Weight = DeformMath.Ease(hand.Weight, desired, ref hand.WeightVelocity, dt, fade);
        hand.Gap = gap;
        if (hand.Weight <= 0f)
            return;

        var editor = hand.Owner.Editor!;

        var target = meet;
        var palmTarget = Vector3.Zero;
        var fingersTarget = Vector3.Zero;
        var facing = hand.HasPalm && partner.HasPalm && hand.Setup.FacePalms && partner.Setup.FacePalms;
        if (facing)
        {
            var first = hand.Id < partner.Id;
            var lead = first ? hand : partner;
            PairContact(lead, first ? partner : hand, meet, dt);

            var mine = first ? lead.Contact : -lead.Contact;
            target = meet - mine * (HandShape.HalfThickness * hand.PalmLength + 0.5f * Hollow(hand, partner));
            palmTarget = editor.DirectionToModel(mine);

            var fingers = first ? lead.ContactFingers : lead.ContactFingersOther;
            if (fingers != Vector3.Zero)
                fingersTarget = editor.DirectionToModel(fingers);
        }

        var forEmote = desired < hand.Weight && (TakenAway(hand) || TakenAway(partner) || turnedApart);
        if (forEmote && hand.LetGoShare <= 0f)
        {
            (hand.LetGoModel, hand.LetGoPalm, hand.LetGoFingers) = turnedApart && hand.HeldModelStep == stepCount - 1
                ? (hand.HeldModel, hand.HeldPalm, hand.HeldFingers)
                : (editor.ToModel(target), palmTarget, fingersTarget);
            (hand.LetGoShare, hand.LetGoShareVelocity) = (1f, 0f);
        }
        else if (hand.LetGoShare > 0f)
        {
            hand.LetGoShare = DeformMath.Ease(hand.LetGoShare, forEmote ? 1f : 0f, ref hand.LetGoShareVelocity, dt, forEmote ? MathF.Max(blendTime, 0.1f) * 0.5f : MathF.Max(blendTime, 0.1f));
        }

        if (hand.LetGoShare > 0f)
        {
            target = Vector3.Lerp(target, editor.ToWorld(hand.LetGoModel), hand.LetGoShare);
            palmTarget = MixDirection(palmTarget, hand.LetGoPalm, hand.LetGoShare);
            fingersTarget = MixDirection(fingersTarget, hand.LetGoFingers, hand.LetGoShare);
        }

        (hand.HeldModel, hand.HeldPalm, hand.HeldFingers, hand.HeldModelStep) = (editor.ToModel(target), palmTarget, fingersTarget, stepCount);

        hand.Pull = Vector3.Distance(hand.GripWorld, target) * hand.Weight;

        var shortfall = WriteArm(hand, editor.ToModel(Vector3.Lerp(ClearFrom(hand), target, hand.Weight)), palmTarget, fingersTarget, facing, hand.Weight, stepCount, dt, forHold: true);
        hand.ClearShown = hand.Clear * (1f - hand.Weight);

        if (facing)
            hand.Clasp = Math.Clamp(hand.Setup.FingerCurl / ClaspCurl, 0f, 1f) * hand.Weight;
        else if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
            PoseFingers(hand, Math.Clamp(hand.Setup.FingerCurl, 0f, 1f), HandShape.FullGrip, hand.Weight, dt);

        hand.Holding = true;
        hand.MeetWorld = meet;
        hand.MeetAsideShown = (meet - unmoved) * hand.Weight * (1f - hand.LetGoShare);
        hand.Shortfall = shortfall * editor.WorldPerModel;
    }

    /// <summary> Two unit directions mixed, <paramref name="share"/> of the way from the first to the second; either alone when the other is missing (zero). </summary>
    private static Vector3 MixDirection(Vector3 from, Vector3 to, float share)
    {
        if (from == Vector3.Zero || share >= 1f)
            return to == Vector3.Zero ? from : to;
        if (to == Vector3.Zero || share <= 0f)
            return from;

        var mixed = Vector3.Lerp(from, to, share);
        return mixed.LengthSquared() > 1e-4f ? Vector3.Normalize(mixed) : from;
    }

    /// <summary> How little of a hand's hold or touch is left when it is let go of and the next may begin. </summary>
    private static float LetGoBelow(HandState hand, HandState? partner = null)
        => TakenAway(hand) || (partner != null && TakenAway(partner)) ? 0f : 0.02f;

    /// <summary> The same for a held hand. </summary>
    private static float WalkLetGoBelow(HandState hand, HandState partner)
    {
        var below = LetGoBelow(hand, partner);
        if (below <= 0f || !(hand.Weight > 1e-5f) || !WalkHolds(hand, partner))
            return below;

        var away = hand.Pull / hand.Weight;
        return float.IsFinite(away) && away * below > WalkEndWithin ? WalkEndWithin / away : below;
    }

    /// <summary> Walking hand in hand, how far the last of a hold may still move the hand when it is let go of, in metres (see <see cref="WalkLetGoBelow"/>). </summary>
    private const float WalkEndWithin = 0.004f;

    /// <summary> An arm worked out but not yet written: where elbow and wrist go and how each part turns. </summary>
    private struct ArmSolve
    {
        /// <summary> How far the elbow is behind the side that is easiest (see HandState.EasyLag). </summary>
        public float EasyLag;

        /// <summary> The elbow was turned round to keep the arm out of a breast, and how many frames on it looks all round again (see SteerRound). </summary>
        public bool Steered, SteerTargetSet;
        public int SteerWait;
        public float SteerEased;
        public Vector3 SteerTarget;

        public Vector3 Elbow, Wrist;
        public Quaternion TurnUpper, TurnLower, HandTurn;

        /// <summary> How far the hand turned around the forearm, in radians, as the forearm's skin should follow it. </summary>
        public float Twist;

        /// <summary> The wrist as it is held now, to remember for the next frame. </summary>
        public Quaternion Joint, Off;

        /// <summary> How far round the hand and the forearm are from the animation. </summary>
        public float Roll, ForearmRoll;

        /// <summary> The side the elbow went to, unit length. </summary>
        public Vector3 Side;

        /// <summary> How far round the elbow was swung for the hand's roll, in radians. </summary>
        public float ShoulderRoll;

        /// <summary> How far the upper arm turned from where the animation has it, in degrees. </summary>
        public float Swing;

        public float Shortfall;

        /// <summary> A held arm: how far past bending sideways, in degrees, the elbow is bent round its hinge, the upper arm rolled as far as it does (see HingeTrue). </summary>
        public float Wrung;

        /// <summary> For a hand on skin (see <see cref="SkinLie"/>): the palm and fingers it was given. </summary>
        public Vector3 LiePalm, LieFingers, Spin;
        public float LieLift, LieForearm, LieForearmShown, LieRoll, LieTilt, LieTiltAsked;
        public Vector3 LieAlong;

        /// <summary> For a hand holding a hand: how far the forearm takes its roll, with the hold fully on and as shown, in radians (see <see cref="HeldForearmTakes"/>). </summary>
        public float HeldForearm, HeldForearmShown;

        public readonly bool IsFinite
            => float.IsFinite(Elbow.X + Elbow.Y + Elbow.Z + Wrist.X + Wrist.Y + Wrist.Z)
               && float.IsFinite(TurnUpper.X + TurnUpper.Y + TurnUpper.Z + TurnUpper.W)
               && float.IsFinite(TurnLower.X + TurnLower.Y + TurnLower.Z + TurnLower.W)
               && float.IsFinite(HandTurn.X + HandTurn.Y + HandTurn.Z + HandTurn.W + Twist)
               && float.IsFinite(Joint.X + Joint.Y + Joint.Z + Joint.W + Off.X + Off.Y + Off.Z + Off.W + Side.X + Side.Y + Side.Z + Roll + ForearmRoll);
    }

    /// <summary> How a hand lies on skin, for <see cref="SolveArm"/> to work out on every pass from the forearm as it then is (see HandShape.OnSkin). </summary>
    private struct SkinLie
    {
        /// <summary> On skin: the palm and fingers come from here. </summary>
        public bool On;

        /// <summary> May go round the other way when asked far enough round (see HandShape.OnSkin): an act, which is soon over; not a hand left on a place. </summary>
        public bool TurnOver;

        /// <summary> A pet, stroking with the fingers as much as the palm (see HandShape.SkinPetExtend). </summary>
        public bool Pet;

        /// <summary> The wrist goes where it should as a spring (HandShape.Spring), setting off and stopping gently, rather than as a held wrist follows (HandShape.Follow). </summary>
        public bool Spring;

        /// <summary> Out of the skin, unit length. </summary>
        public Vector3 Normal;

        /// <summary> Where the fingers are asked to point along the skin (as round a limb), or zero for on from the forearm. </summary>
        public Vector3 Wanted;

        /// <summary> How much of the hand's turn against its forearm is still the animation's, where the act took the hand from it, 0 to 1. </summary>
        public float FromShare;

        /// <summary> Lift the grip point off the skin where the palm lies tilted on it, so that no edge of it goes in (see <see cref="PalmLift"/>); what is under the hand; and how far off it the point is otherwise. </summary>
        public bool Lift;
        public GripSurface Surface;
        public float Out;

        /// <summary> How much of that lift shows, 0 to 1, as the hand comes onto the skin (the weight counts as well). </summary>
        public float LiftShare;

        /// <summary> On its way to the skin: how far it still has to go, 1 where it set off and 0 there. </summary>
        public float Approach;
        public Vector3 FromPalm, FromFingers, Toward;

        /// <summary> On the way there, the palm and fingers given to SolveArm are the ones to go by: the caller has mixed them from where they were. </summary>
        public bool Given;

        /// <summary> Not on skin, but keeping this turn against the forearm (a hand on its way back from an act). </summary>
        public bool KeepJoint;

        /// <summary> It lies on a thing and not on a body: which way it goes along that is by the wrist (HandShape.SkinWay). </summary>
        public bool OnThing;
        public Quaternion Joint;
        public float Forearm;
    }

    /// <summary> Works out the arm that puts the grip point on a target. </summary>
    private static ArmSolve SolveArm(HandState hand, Vector3 gripTarget, Vector3 palmTarget, Vector3 fingersTarget, bool facing, float weight, long step = -1, float dt = 0f, Vector3 sideHint = default, bool softReach = false, in SkinLie lie = default, bool forHold = false, in ArmRoom room = default)
    {
        var shoulder = hand.RestUpper.Pos;
        var elbow = hand.RestLower.Pos;
        var wrist = hand.RestEnd.Pos;

        var upperDirection = Vector3.Normalize(elbow - shoulder);
        var lowerDirection = Vector3.Normalize(wrist - elbow);
        var gripInHand = hand.GripInHand;

        var solve = new ArmSolve
        {
            Elbow = elbow, Wrist = wrist, TurnUpper = Quaternion.Identity, TurnLower = Quaternion.Identity, HandTurn = Quaternion.Identity,
            Joint = Quaternion.Identity, Off = Quaternion.Identity,
        };

        var armContinued = step >= 0 && dt > 0f && hand.ArmStep >= step - 1;
        var wristContinued = armContinued && hand.WristStep >= step - 1;

        var most = forHold && hand.Partner is { } walkingWith && WalkHolds(hand, walkingWith) ? 180f * MathF.Min(1f, weight / HeldSideFade) : 180f * DeformMath.SmoothStep(0f, 0.3f, weight);

        var animated = Quaternion.Normalize(Quaternion.Conjugate(hand.RestLower.Rot) * hand.RestEnd.Rot);

        var axes = facing ? WristAxes(hand, lowerDirection) : default;
        var allowed = HandShape.WristLimits.Held;
        if (facing)
        {
            var (flex, side) = HandShape.WristAngles(animated, axes.Along, axes.Fingers, axes.Palm, axes.Radial);
            allowed = allowed.Allowing(flex, side);
        }

        var halfPalm = 0.5f * hand.PalmLength / MathF.Max(hand.Owner.Editor?.WorldPerModel ?? 1f, 1e-4f);
        var lift = 0f;

        var onSkin = lie.Surface.Point + lie.Normal * lie.Out;

        var lieRoll = (lie.On || lie.KeepJoint) && lie.Spring;
        var lieContinued = wristContinued && hand.LieStep >= step - 1;

        var lieT = lie.On ? weight * (1f - Math.Clamp(lie.FromShare, 0f, 1f)) : lie.KeepJoint ? weight : 0f;
        var forearmLast = lieContinued ? hand.LieForearm : 0f;
        var lieForearm = lie.On ? forearmLast : lie.KeepJoint ? lie.Forearm : 0f;

        var shownLast = lieContinued ? hand.LieForearmShown : 0f;
        var liftLast = lieContinued ? hand.LieLift / MathF.Max(hand.Owner.Editor?.WorldPerModel ?? 1f, 1e-4f) : 0f;
        var (tiltLast, tiltWanted, fingersNeed, tiltMoves) = (wristContinued ? hand.LieTilt : 0f, 0f, 0f, Vector3.Zero);

        var heldShare = forHold && facing && !lie.On && !lie.KeepJoint && hand.HasPalm && hand.Setup.FacePalms;
        var heldWalking = hand.Partner is { } walker && WalkHolds(hand, walker);
        var heldContinued = forHold && wristContinued && hand.HeldForearmStep >= step - 1 && float.IsFinite(hand.HeldForearmShown + hand.HeldForearm);
        var heldLast = heldContinued ? hand.HeldForearmShown : 0f;
        var heldForearm = heldContinued && heldShare ? hand.HeldForearm : 0f;

        var shoulderRoll = 0f;
        if (forHold && !lie.On && !lie.KeepJoint && hand.HasPalm && hand.Setup.FacePalms && !(hand.Partner is { } beside && WalkHolds(hand, beside)))
        {
            var whole = wristContinued && float.IsFinite(hand.WristRoll + hand.ShoulderRoll) ? hand.WristRoll + hand.ShoulderRoll + heldLast : 0f;
            var help = ShoulderHelps(hand, gripTarget - Vector3.Transform(gripInHand, hand.RestEnd.Rot));
            var wantedShare = MathF.Sign(whole) * Math.Clamp(MathF.Abs(whole) - ShoulderFrom * DeformMath.RadiansPerDegree, 0f, help) * DeformMath.SmoothStep(0f, 0.5f, weight);
            if (armContinued && float.IsFinite(hand.ShoulderRoll))
            {
                shoulderRoll = MathF.Abs(wantedShare - hand.ShoulderRoll) < ShoulderStays * DeformMath.RadiansPerDegree && wantedShare != 0f
                    ? hand.ShoulderRoll
                    : HandShape.FollowAngle(hand.ShoulderRoll, wantedShare, dt, most, ShoulderSettle, ShoulderFastest);
            }

            solve.ShoulderRoll = shoulderRoll;
        }

        var steers = room.Any && armContinued && weight > 0.3f && !forHold;
        // Only a hand its player sends somewhere: one that hugs or rests goes as the hug or the rest has it.
        var sent = !forHold && hand.Act != null;
        var eases = sent && sideHint == Vector3.Zero && hand.Built && facing && (lie.On || palmTarget != Vector3.Zero);
        var (steer, sideEased, ease) = (0f, false, default(ArmEase));

        for (var pass = 0; pass < ArmPasses; pass++)
        {
            var wristTarget = gripTarget + tiltMoves + lie.Normal * lift - Vector3.Transform(gripInHand, Quaternion.Normalize(solve.HandTurn * hand.RestEnd.Rot));
            if (softReach)
                wristTarget = WithinReach(shoulder, wristTarget, Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist), Vector3.Distance(shoulder, wrist), weight);
            if (forHold && hand.Partner is { } heldBy && WalkHolds(hand, heldBy))
                wristTarget = Unfolded(shoulder, elbow, wrist, wristTarget);

            var line = ReachSolver.Direction(shoulder, wrist, wristTarget);
            float clear;
            solve.Side = forHold ? ElbowSide(shoulder, elbow, wrist, line, out clear, BehindBack(hand, wristTarget)) : OwnSide(shoulder, elbow, wrist, line, out clear);

            // Once with the hand still turned as it was, once with it turned as it goes: after that the elbow stays on that side.
            if (eases && pass < 2)
            {
                ease = new ArmEase(hand, shoulder, elbow, wrist, wristTarget, lie.On ? -lie.Normal : palmTarget);
                sideHint = EasySide(hand, ease, line, solve.Side, !armContinued ? Vector3.Zero : hand.EasyStep >= step - 1 ? hand.EasyWas : hand.ArmSide, armContinued ? dt : 0f, step, settle: pass == 1);
            }
            if (sideHint != Vector3.Zero)
            {
                var across = sideHint - line * Vector3.Dot(sideHint, line);
                if (across.LengthSquared() > 1e-4f)
                {
                    // From the side that was easiest it goes home first thing on the way back: the hand goes on after that and catches up in time.
                    // On the way out it follows the hand, as it is lifted out past the chest first.
                    var share = eases ? DeformMath.SmoothStep(EasyHome, 0.98f, weight) * (1f - DeformMath.SmoothStep(0.3f, 0.85f, lie.On ? lie.Approach : 0f)) : DeformMath.SmoothStep(0f, 0.3f, weight);
                    var angle = HandShape.Signed(solve.Side, Vector3.Normalize(across), line) * share;
                    if (float.IsFinite(angle))
                        solve.Side = Vector3.Normalize(Vector3.Transform(solve.Side, Quaternion.CreateFromAxisAngle(line, angle)));
                    clear += (1f - clear) * share;
                    sideEased = eases && share >= 0.999f;
                }
            }

            var own = solve.Side;
            if (forHold)
                solve.Side = ElbowRoom(hand, shoulder, elbow, wrist, wristTarget, line, solve.Side, armContinued ? hand.ArmSide : Vector3.Zero, weight: weight);
            if (shoulderRoll != 0f && float.IsFinite(shoulderRoll))
                solve.Side = Vector3.Normalize(Vector3.Transform(solve.Side, Quaternion.CreateFromAxisAngle(line, shoulderRoll)));

            var going = solve.Side;
            if (steers)
            {
                if (pass == SteerPass)
                {
                    var ahead = Vector3.Zero;
                    if (hand.SteerTargetStep == step - 1)
                    {
                        var move = (wristTarget - shoulder - hand.SteerTarget) * (SteerAhead / dt);
                        if (move.LengthSquared() > 1e-6f && float.IsFinite(move.X + move.Y + move.Z))
                            ahead = wristTarget + (move.Length() > SteerAheadMost ? move * (SteerAheadMost / move.Length()) : move);
                    }

                    // Round real skin the elbow goes softly anyway: while the arm stays as it is, what it found a moment ago still holds.
                    var reach = wristTarget - shoulder;
                    hand.SteerAge += dt;
                    if (room.Body.On && hand.SteerAge < SteerAgain && hand.SteerTargetStep == step - 1 && ReferenceEquals(hand.SteerSkin, room.Body.Skin)
                        && Vector3.DistanceSquared(reach, hand.SteerReach) < SteerStays * SteerStays && Vector3.Dot(going, hand.SteerGoing) > SteerTurns)
                    {
                        (steer, solve.SteerWait) = (hand.SteerSaid, hand.SteerWait);
                    }
                    else
                    {
                        steer = SteerRound(hand, room, shoulder, elbow, wrist, wristTarget, line, going, ahead, out solve.SteerWait);
                        (hand.SteerSaid, hand.SteerAge, hand.SteerReach, hand.SteerGoing, hand.SteerSkin) = (steer, 0f, reach, going, room.Body.Skin);
                    }

                    (solve.SteerTarget, solve.SteerTargetSet) = (reach, true);

                    if (eases)
                        steer = SteerWithin(ease, going, line, steer);

                    // Round another body's real skin the elbow goes softly: that skin is touched all the time, and steering at once swings the elbow at
                    // every stroke. Round a thing too.
                    if (room.Soft)
                    {
                        var was = armContinued && float.IsFinite(hand.SteerEased) ? hand.SteerEased : 0f;
                        var change = (steer - was) * (1f - MathF.Exp(-dt / SteerSettle));
                        var fastest = SteerFastest * DeformMath.RadiansPerDegree * dt;
                        steer = was + Math.Clamp(change, -fastest, fastest);
                        if (MathF.Abs(steer) < 1e-4f)
                            steer = 0f;
                    }

                    solve.SteerEased = steer;
                }

                solve.Steered = steer != 0f;
                if (steer != 0f)
                {
                    solve.Side = Vector3.Normalize(Vector3.Transform(going, Quaternion.CreateFromAxisAngle(line, steer)));
                    clear = MathF.Max(clear, 0.5f);
                }
            }

            // A side that EasySide has eased already goes on at that pace: eased once more it would never get there while an animation moves the arm. Only what it was behind as that began is
            // made up for. Round real skin and things the steering is eased too.
            solve.EasyLag = float.NaN;
            if (armContinued && sideEased && (steer == 0f || room.Soft))
            {
                var was = hand.ArmSide - line * Vector3.Dot(hand.ArmSide, line);
                var lag = float.IsFinite(hand.EasyLag) ? hand.EasyLag : was.LengthSquared() > 0.01f ? HandShape.Signed(solve.Side, Vector3.Normalize(was), line) : 0f;
                solve.EasyLag = HandShape.FollowAngle(lag, 0f, dt, 180f);
                if (float.IsFinite(solve.EasyLag) && solve.EasyLag != 0f)
                    solve.Side = Vector3.Normalize(Vector3.Transform(solve.Side, Quaternion.CreateFromAxisAngle(line, solve.EasyLag)));
            }
            else if (armContinued)
            {
                solve.Side = HandShape.FollowSide(hand.ArmSide, solve.Side, clear, line, dt, most);
            }

            if (forHold)
            {
                var ahead = armContinued && dt < CrossAhead && !heldWalking ? HandShape.FollowSide(hand.ArmSide, going, clear, line, CrossAhead, most) : Vector3.Zero;
                solve.Side = ElbowRoom(hand, shoulder, elbow, wrist, wristTarget, line, solve.Side, ahead, nearest: true);
            }

            var roomed = forHold ? DeformMath.AngleDegrees(own, solve.Side) : 0f;

            solve.Shortfall = ReachSolver.Solve(shoulder, elbow, wrist, wristTarget, out solve.Elbow, out solve.Wrist, solve.Side);

            var upperNow = Vector3.Normalize(solve.Elbow - shoulder);
            solve.TurnUpper = DeformMath.FromTo(upperDirection, upperNow);

            if (forHold)
                solve.TurnUpper = HingeTrue(solve.TurnUpper, upperDirection, lowerDirection, upperNow, Vector3.Normalize(solve.Wrist - solve.Elbow), roomed, out solve.Wrung, shoulderRoll);
            else if (sent)
                solve.TurnUpper = HingeMade(hand, solve.TurnUpper, upperDirection, upperNow, Vector3.Normalize(solve.Wrist - solve.Elbow), weight, step);
            if (armContinued)
            {
                var before = Vector3.Transform(Vector3.Transform(upperDirection, Quaternion.Conjugate(hand.RestUpper.Rot)), hand.ArmUpper);
                var bone = HandShape.FollowRoll(hand.ArmUpper, before, Quaternion.Normalize(solve.TurnUpper * hand.RestUpper.Rot), upperNow, dt, most);
                solve.Swing = DeformMath.AngleDegrees(upperDirection, upperNow);
                solve.TurnUpper = Quaternion.Normalize(bone * Quaternion.Conjugate(hand.RestUpper.Rot));
            }

            var carried = Vector3.Transform(lowerDirection, solve.TurnUpper);
            var forearmNow = Vector3.Normalize(solve.Wrist - solve.Elbow);

            var lowerTurn = DeformMath.FromTo(carried, forearmNow);
            var folded = DeformMath.SmoothStep(140f, 165f, DeformMath.AngleDegrees(carried, forearmNow));
            var hinge = Vector3.Cross(Vector3.Normalize(solve.Wrist - shoulder), solve.Side);
            if (folded > 0f && hinge.LengthSquared() > 0.04f)
                lowerTurn = Quaternion.Slerp(lowerTurn, HandShape.BendTurn(carried, forearmNow, Vector3.Normalize(hinge)), folded);
            solve.TurnLower = Quaternion.Normalize(lowerTurn * solve.TurnUpper);
            if (armContinued)
            {
                var before = Vector3.Transform(Vector3.Transform(lowerDirection, Quaternion.Conjugate(hand.RestLower.Rot)), hand.ArmLower);

                var lastShare = shownLast + heldLast;
                var last = lastShare != 0f ? Quaternion.Normalize(Quaternion.CreateFromAxisAngle(before, -lastShare) * hand.ArmLower) : hand.ArmLower;
                var bone = HandShape.FollowRoll(last, before, Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot), forearmNow, dt, most);
                solve.TurnLower = Quaternion.Normalize(bone * Quaternion.Conjugate(hand.RestLower.Rot));
            }

            solve.ForearmRoll = KeepForearm(hand, ref solve.TurnLower, solve.TurnUpper, forearmNow, armContinued);

            var (unshared, sharedMore) = (solve.TurnLower, 0f);
            if (lieRoll)
            {
                var share = ForearmShareMost * DeformMath.RadiansPerDegree;
                var shown = Math.Clamp(lieContinued ? HandShape.FollowAngle(shownLast, lieForearm * lieT, dt, most, HandShape.SkinShareSettle, HandShape.SkinShareFastest) : lieForearm * lieT, -share, share);
                if (shown != 0f)
                    solve.TurnLower = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(forearmNow, shown) * solve.TurnLower);
                (solve.LieForearm, solve.LieForearmShown) = (lieForearm, shown);
            }
            else if (heldShare)
            {
                var share = ForearmShareMost * DeformMath.RadiansPerDegree;
                var shown = Math.Clamp(heldContinued ? HandShape.FollowAngle(heldLast, heldForearm * weight, dt, most) : heldForearm * weight, -share, share);
                if (shown != 0f && float.IsFinite(shown))
                    solve.TurnLower = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(forearmNow, shown) * solve.TurnLower);
                (solve.HeldForearm, solve.HeldForearmShown) = (heldForearm, float.IsFinite(shown) ? shown : 0f);

                sharedMore = heldContinued ? solve.HeldForearmShown - heldLast : 0f;
            }

            var carrying = heldShare ? unshared : solve.TurnLower;
            solve.HandTurn = solve.TurnLower;
            solve.Twist = 0f;
            if (!facing)
                continue;

            var forearmBone = Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot);
            var carriedHand = Quaternion.Normalize(carrying * hand.RestEnd.Rot);
            var palmNow = Vector3.Normalize(Vector3.Transform(hand.PalmModel, carrying));
            var fingersNow = Vector3.Normalize(Vector3.Transform(hand.FingersModel, carrying));
            var (jointWas, rollFrom, twistWas) = sharedMore != 0f
                ? (Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axes.Along, -sharedMore) * hand.WristJoint), hand.WristRoll - sharedMore, hand.WristTwist - sharedMore)
                : (hand.WristJoint, hand.WristRoll, hand.WristTwist);
            var kept = wristContinued
                ? Vector3.Transform(hand.FingersModel, Quaternion.Normalize(forearmBone * jointWas * Quaternion.Conjugate(hand.RestEnd.Rot)))
                : Vector3.Zero;

            Quaternion wanted;
            if (lie.On)
            {
                // On its way there it may still turn over; once it lies there it keeps its way. Where it does go over, how far it is turned is counted anew: the way it goes over is a turn of about
                // half a round, and counted on from before it would come out as the long way round, which no forearm gives.
                var (wayWas, way) = (0f, 0f);
                if (lie.Wanted != Vector3.Zero)
                {
                    var asked = Vector3.Normalize(lie.Wanted);
                    if (lieContinued && !lie.TurnOver && Vector3.Dot(asked, hand.LieAlong) is var kept0 && MathF.Abs(kept0) > 0.3f)
                        wayWas = MathF.Sign(kept0);
                    var toPlace = gripTarget - solve.Elbow;
                    way = HandShape.SkinWay(toPlace.LengthSquared() > 1e-8f ? Vector3.Normalize(toPlace) : forearmNow, forearmNow, lie.Normal, palmNow, asked, wayWas, lie.OnThing);
                    solve.LieAlong = asked * way;
                }

                var rollWas = wristContinued && hand.LieStep >= step - 1 && (wayWas == 0f || wayWas == way) ? hand.LieRoll : float.NaN;
                var (palmOn, fingersOn, _, _, total) = HandShape.OnSkin(forearmNow, lie.Normal, palmNow, lie.Wanted, kept, hand.IsRight ? -1f : 1f, solve.LieForearmShown, rollWas, lie.TurnOver, lie.Wanted != Vector3.Zero,
                    lie.Given ? fingersTarget : Vector3.Zero, fingersNow, lie.Pet, way);
                (solve.LiePalm, solve.LieFingers, solve.LieRoll) = (palmOn, fingersOn, total);
                wanted = Quaternion.Normalize(Quaternion.Conjugate(forearmBone) * HandShape.TurnTo(palmNow, fingersNow, palmOn, fingersOn) * carriedHand);

                var away = DeformMath.SmoothStep(0.35f, 0.95f, lie.Approach);
                if (away > 0f && (lie.Given || (lie.FromPalm != Vector3.Zero && lie.FromFingers != Vector3.Zero)))
                {
                    var palmWay = lie.Given ? palmTarget : MixDirection(-lie.Normal, lie.FromPalm, lie.Approach);
                    var fingersWay = lie.Given ? (fingersTarget != Vector3.Zero ? fingersTarget : fingersOn)
                        : MixDirection(lie.Toward != Vector3.Zero ? lie.Toward : fingersOn, lie.FromFingers, lie.Approach);
                    var held = HandShape.HeldTurn(palmNow, fingersNow, palmWay, fingersWay, kept, hand.IsRight ? -1f : 1f);
                    var onTheWay = Quaternion.Normalize(Quaternion.Conjugate(forearmBone) * held * carriedHand);
                    wanted = Quaternion.Normalize(Quaternion.Slerp(wanted, onTheWay, away));
                }
            }
            else if (lie.KeepJoint)
            {
                wanted = lie.Joint;
            }
            else
            {
                var held = HandShape.HeldTurn(palmNow, fingersNow, palmTarget, fingersTarget, kept, hand.IsRight ? -1f : 1f);
                wanted = Quaternion.Normalize(Quaternion.Conjugate(forearmBone) * held * carriedHand);
            }

            wanted = HandShape.KeepWrist(wanted, axes.Along, axes.Fingers, axes.Palm, axes.Radial, allowed);

            var off = Quaternion.Normalize(Quaternion.Conjugate(animated) * wanted);
            var along = Vector3.Normalize(Vector3.Transform(lowerDirection, Quaternion.Conjugate(hand.RestEnd.Rot)));
            var roll = HandShape.RollOf(off, along, wrap: true);

            var byAngle = forHold && !lie.On && !lie.KeepJoint && float.IsFinite(roll);
            var bend = byAngle ? Quaternion.Normalize(off * Quaternion.CreateFromAxisAngle(along, -roll)) : Quaternion.Identity;
            if (bend.W < 0f)
                bend = Quaternion.Negate(bend);

            if (!lieRoll && wristContinued && weight > HandShape.WayAny && float.IsFinite(rollFrom) && float.IsFinite(roll))
                roll = rollFrom + Wrap(roll - Wrap(rollFrom));

            var taken = lie.On ? weight * (1f - Math.Clamp(lie.FromShare, 0f, 1f)) : weight;
            if (!lieRoll && !byAngle)
                off = HandShape.WayRound(off, hand.WristOff, wristContinued, taken, roll, along);
            var rollMost = (byAngle ? HeldRollMost : WristRollMost) * DeformMath.RadiansPerDegree;
            var rolled = Math.Clamp(roll, -rollMost, rollMost);

            var slow = DeformMath.SmoothStep(RollSlowFrom, 1f, weight);
            if (wristContinued && slow > 0f && hand.Partner != null && float.IsFinite(rollFrom) && float.IsFinite(rolled))
            {
                var rollStep = RollFastest * DeformMath.RadiansPerDegree * dt / slow;
                rolled = Math.Clamp(rolled, rollFrom - rollStep, rollFrom + rollStep);
            }

            if (byAngle)
                off = Quaternion.Normalize(bend * Quaternion.CreateFromAxisAngle(along, rolled));
            else if (rolled != roll && float.IsFinite(roll))
                off = Quaternion.Normalize(off * Quaternion.CreateFromAxisAngle(along, rolled - roll));
            (solve.Off, solve.Roll) = (off, float.IsFinite(roll) ? rolled : 0f);

            if (heldShare && byAngle && float.IsFinite(rolled))
            {
                var share = heldWalking ? 0f : HeldForearmTakes * (solve.HeldForearmShown + rolled);
                heldForearm = !heldContinued ? share
                    : MathF.Abs(share - hand.HeldForearm) < ShoulderStays * DeformMath.RadiansPerDegree && share != 0f ? hand.HeldForearm
                    : HandShape.FollowAngle(hand.HeldForearm, share, dt, most);
            }

            if (lie.On && lieRoll && float.IsFinite(rolled))
            {
                var share = ForearmTakes * (solve.LieForearmShown + rolled);
                lieForearm = lieContinued ? HandShape.FollowAngle(forearmLast, share, dt, most, HandShape.SkinShareSettle, HandShape.SkinShareFastest) : share;
            }

            var rollShown = heldShare && byAngle ? rolled * taken - solve.HeldForearmShown * (1f - taken) : rolled * taken;
            var part = byAngle
                ? Quaternion.Normalize(HandShape.Part(bend, taken) * Quaternion.CreateFromAxisAngle(along, rollShown))
                : HandShape.Part(off, taken);
            var joint = HandShape.KeepWrist(Quaternion.Normalize(animated * part), axes.Along, axes.Fingers, axes.Palm, axes.Radial, allowed);
            if (lieRoll)
            {
                var spin = wristContinued && hand.LieStep >= step - 1 ? hand.WristSpin : Vector3.Zero;
                // On its way back a hand that still has far to turn may go on turning nearly to the end, rather than make up for it in one go.
                solve.Joint = wristContinued ? HandShape.Spring(hand.WristJoint, joint, ref spin, dt, lie.KeepJoint ? 180f * DeformMath.SmoothStep(0f, 0.12f, weight) : most) : joint;
                solve.Spin = spin;
            }
            else
            {
                solve.Joint = wristContinued ? HandShape.Follow(jointWas, joint, dt, most) : joint;
            }

            // A hand lying on skin may bend back at the wrist as a pressed hand does: it lies flat, and its fingers need not bend back.
            var lieAllowed = allowed with { Extend = MathF.Max(allowed.Extend, HandShape.LieExtendMost) };
            solve.Joint = HandShape.KeepWrist(solve.Joint, axes.Along, axes.Fingers, axes.Palm, axes.Radial, lie.On ? lieAllowed : allowed);

            var turned = Quaternion.Normalize(forearmBone * solve.Joint * Quaternion.Conjugate(hand.RestEnd.Rot));
            var fingersLie = lie.On && lie.Lift && hand.FingersLieKnown;
            if (fingersLie || tiltLast > 1e-4f)
            {
                // Fingers never bend back. Where the skin rises under them the whole hand tilts back at the wrist, as far as a wrist goes.
                // A hand that leaves the skin takes the tilt back softly.
                var (palmFlat, fingersFlat) = HandFrame(Vector3.Transform(hand.PalmModel, turned), Vector3.Transform(hand.FingersModel, turned));
                if (fingersLie && pass is 0 or 3)
                {
                    ref var said = ref hand.TiltSaid[pass / 3];
                    var back = SaidAlready(ref said, lie.Surface.Real, lie.Out, onSkin, palmFlat, fingersFlat, halfPalm, dt) ? said.Value
                        : Said(ref said, lie.Surface.Real, lie.Out, onSkin, palmFlat, fingersFlat, halfPalm, BackTilt(hand, lie.Surface, lie.Normal, lie.Out, onSkin, palmFlat, fingersFlat, halfPalm));
                    tiltWanted = back * Math.Clamp(lie.LiftShare * weight, 0f, 1f);
                }

                // One frame that asks for less is not followed yet: where a hand stands steep, what it needs comes and goes.
                var tilt = wristContinued && dt > 0f ? TiltToward(tiltLast, MathF.Max(tiltWanted, hand.LieTiltAsked), dt) : tiltWanted;
                (solve.LieTilt, solve.LieTiltAsked, tiltMoves) = (tilt, tiltWanted, Vector3.Zero);
                if (tilt > 1e-4f)
                {
                    var back = Quaternion.CreateFromAxisAngle(Vector3.Cross(palmFlat, fingersFlat), tilt);
                    var tilted = HandShape.KeepWrist(Quaternion.Normalize(Quaternion.Conjugate(forearmBone) * back * turned * hand.RestEnd.Rot), axes.Along, axes.Fingers, axes.Palm, axes.Radial, lieAllowed);
                    turned = Quaternion.Normalize(forearmBone * tilted * Quaternion.Conjugate(hand.RestEnd.Rot));

                    // About the palm's own point: a palm that stood heel up comes down flat. Past flat, the hand comes up so its heel stays on the skin.
                    if (fingersLie)
                    {
                        var fingersTilted = HandFrame(Vector3.Transform(hand.PalmModel, turned), Vector3.Transform(hand.FingersModel, turned)).Fingers;
                        tiltMoves = lie.Normal * ((HeelUnder(lie.Normal, fingersTilted, halfPalm) - HeelUnder(lie.Normal, fingersFlat, halfPalm)) * Math.Clamp(lie.LiftShare * weight, 0f, 1f));
                    }
                }
            }

            solve.HandTurn = turned;

            if (lie.On && lie.Lift)
            {
                var palmShown = Vector3.Transform(hand.PalmModel, turned);
                var fingersShown = Vector3.Transform(hand.FingersModel, turned);
                var acrossShown = Vector3.Cross(palmShown, fingersShown);
                var lies = onSkin + tiltMoves;
                ref var liftSaid = ref hand.LiftSaid[pass];
                lift = SaidAlready(ref liftSaid, lie.Surface.Real, lie.Out, lies, palmShown, fingersShown, halfPalm, dt) ? liftSaid.Value
                    : Said(ref liftSaid, lie.Surface.Real, lie.Out, lies, palmShown, fingersShown, halfPalm, PalmLift(lie.Surface, lie.Out, lies, fingersShown, acrossShown, halfPalm));

                // What the wrist could not give, the hand lifts for, a little: a hand that lies, not one still turning onto the skin.
                if (fingersLie && pass is 0 or 3)
                {
                    lies += lie.Normal * MathF.Min(lift, halfPalm * 2f);
                    ref var needSaid = ref hand.NeedSaid[pass / 3];
                    var need = SaidAlready(ref needSaid, lie.Surface.Real, lie.Out, lies, palmShown, fingersShown, halfPalm, dt) ? needSaid.Value
                        : Said(ref needSaid, lie.Surface.Real, lie.Out, lies, palmShown, fingersShown, halfPalm, FingersNeed(hand, lie.Surface, lies, palmShown, fingersShown, halfPalm));
                    fingersNeed = need * Lying(lie.Normal, palmShown);
                }

                lift += Math.Clamp(fingersNeed, 0f, FingersLiftMost * 2f * halfPalm);
                lift = MathF.Min(lift, halfPalm * 2f) * Math.Clamp(lie.LiftShare * weight, 0f, 1f);
                if (lieContinued && dt > 0f)
                {
                    var perWorld = 1f / MathF.Max(hand.Owner.Editor?.WorldPerModel ?? 1f, 1e-4f);
                    if (!lie.Surface.Measured)
                    {
                        var eased = liftLast + (lift - liftLast) * (1f - MathF.Exp(-dt / LiftSettle));
                        var pace = LiftFastest * perWorld * dt;
                        lift = Math.Clamp(eased, liftLast - pace, liftLast + pace);
                    }
                    else if (lift > liftLast)
                    {
                        lift = MathF.Min(lift, liftLast + SkinLiftRises * perWorld * dt);
                    }
                    else
                    {
                        var eased = liftLast + (lift - liftLast) * (1f - MathF.Exp(-dt / SkinLiftSettle));
                        lift = MathF.Max(eased, liftLast - SkinLiftFalls * perWorld * dt);
                    }
                }

                solve.LieLift = lift;
            }
            var handTurn = Quaternion.Normalize(turned * Quaternion.Conjugate(solve.TurnLower));
            var (twistSettle, twistFastest) = heldShare && !heldWalking ? (HandShape.WristSettle, HandShape.WristFastest) : (HandShape.ArmSettle, HandShape.ArmFastest);
            solve.Twist = wristContinued && float.IsFinite(twistWas) && !lie.On && !lie.KeepJoint
                ? HandShape.FollowAngle(twistWas, HandShape.TwistNear(handTurn, forearmNow, twistWas), dt, most, twistSettle, twistFastest)
                : HandShape.TwistAbout(handTurn, forearmNow);
            if (wristContinued && (lie.On || lie.KeepJoint))
                solve.Twist = HandShape.FollowAngle(hand.WristTwist, solve.Twist, dt, most);
        }

        return solve;
    }

    private const float ArmClear = 0.003f, ArmStarts = 0.006f;

    /// <summary> How far round the shoulder-to-wrist line the elbow turns from <paramref name="going"/>, in radians, to keep the arm out of large breasts. </summary>
    private static float SteerRound(HandState hand, in ArmRoom room, Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 wristTarget, Vector3 line, Vector3 going, Vector3 ahead, out int wait)
    {
        wait = 0;
        var (upper, lower) = (Vector3.Distance(shoulder, elbow), Vector3.Distance(elbow, wrist));
        var wanted = Vector3.Distance(shoulder, wristTarget);
        var wantedAhead = ahead != Vector3.Zero ? Vector3.Distance(shoulder, ahead) : 0f;
        var lineAhead = wantedAhead > 1e-4f ? (ahead - shoulder) / wantedAhead : Vector3.Zero;
        var r = room;
        float Into(Vector3 side, float enough = float.MaxValue)
        {
            ReachSolver.ElbowAt(shoulder, upper, lower, line, wanted, side, out var at, out var w);
            var into = r.Into(shoulder, at, w, enough);
            if (lineAhead != Vector3.Zero && into <= enough)
            {
                ReachSolver.ElbowAt(shoulder, upper, lower, lineAhead, wantedAhead, side, out var there, out var wristThere);
                into = MathF.Max(into, r.Into(shoulder, there, wristThere, enough));
            }

            return into;
        }

        var intoGoing = Into(going);
        if (intoGoing < (hand.ArmSteered ? ArmClear : ArmClear + ArmStarts))
            return 0f;

        // Lately no side was worth steering to (see SteerWorthIt): it stays as it goes for some frames before looking all round again.
        if (hand.SteerWait < -1)
        {
            wait = hand.SteerWait + 1;
            return 0f;
        }

        var last = hand.ArmSide - line * Vector3.Dot(hand.ArmSide, line);
        var hasLast = last.LengthSquared() > 1e-4f;
        last = hasLast ? Vector3.Normalize(last) : going;
        Vector3 Turned(Vector3 from, float angle) => Vector3.Normalize(Vector3.Transform(from, Quaternion.CreateFromAxisAngle(line, angle)));

        float Edge(Vector3 from)
        {
            var whole = HandShape.Signed(from, going, line);
            var (low, high) = (0f, 1f);
            for (var i = 0; i < 5; i++)
            {
                var middle = 0.5f * (low + high);
                if (Into(Turned(from, whole * middle), ArmClear) < ArmClear)
                    low = middle;
                else
                    high = middle;
            }

            return HandShape.Signed(going, Turned(from, whole * low), line);
        }

        if (hasLast && Into(last, ArmClear) < ArmClear)
            return Edge(last);

        // A body still leaning over swings its own chest into the arm's way: the side found a moment ago soon no longer fits, so it looks
        // again every second frame.
        var swinging = hand.Owner.LeanVelocity.LengthSquared() > SteerLeanSwing * SteerLeanSwing;
        if (hasLast && hand.SteerWait > (swinging ? SteerLooksEvery - 1 : 1))
        {
            wait = hand.SteerWait - 1;
            return HandShape.Signed(going, last, line);
        }

        var degree = DeformMath.RadiansPerDegree;
        var (best, bestCost) = (going, float.MaxValue);
        var side = hand.IsRight ? -1f : 1f;
        for (var k = -SteerSteps; k <= SteerSteps; k++)
        {
            var candidate = Turned(last, k * SteerStep * degree);
            ReachSolver.ElbowAt(shoulder, upper, lower, line, wanted, candidate, out var at, out _);
            var cost = 0.5f * MathF.Abs(HandShape.Signed(going, candidate, line)) / (90f * degree) + 0.25f * MathF.Abs(k * SteerStep) / 90f;
            var up = (at.Y - shoulder.Y - 0.05f) * 100f;
            var behind = (shoulder.Z - at.Z - 0.08f) * 100f;
            cost += 0.5f * MathF.Max(up, 0f) + 0.5f * MathF.Max(behind, 0f);
            if (room.Own && at.X * side < 0f)
                cost += 10f;
            if (cost >= bestCost)
                continue;

            // The skin is asked last, and only until this side is known to be worse than the best so far.
            cost += MathF.Max(Into(candidate, (bestCost - cost) * 0.01f), 0f) / 0.01f;
            if (cost < bestCost)
                (best, bestCost) = (candidate, cost);
        }

        var intoBest = Into(best);
        if (intoBest < ArmClear)
            return Edge(best);

        // Bodies pressed close, so no side keeps the arm out of the skin: keep the elbow as it is unless a side is clearly better.
        // Only for real skin; a large breast still steers the arm as usual.
        if (room.Body.On && intoBest > intoGoing * (hand.ArmSteered ? SteerKeepsIt : SteerWorthIt))
        {
            ReachSolver.ElbowAt(shoulder, upper, lower, line, wanted, going, out var elbowGoing, out var wristGoing);
            if (r.IntoSlabs(shoulder, elbowGoing, wristGoing) < ArmClear)
            {
                wait = -SteerLooksEvery;
                return 0f;
            }
        }

        wait = SteerLooksEvery;
        return HandShape.Signed(going, best, line);
    }

    /// <summary> How soon an elbow steered round another body's real skin gets there, in seconds, and how fast it turns at the most, in degrees a second. </summary>
    private const float SteerSettle = 0.1f, SteerFastest = 200f;

    /// <summary> How soon an arm that stays as it is looks round real skin again, in seconds; and how little it moves for that: its wrist, in model lengths, and its elbow's side, as a cosine. </summary>
    private const float SteerAgain = 0.05f, SteerStays = 0.003f, SteerTurns = 0.9998f;

    /// <summary> Where no side is clear of the other body's real skin, how much less deep a side has to go to be steered to, as a share of how deep the arm goes as it is. </summary>
    private const float SteerWorthIt = 0.5f, SteerKeepsIt = 0.8f;

    /// <summary> How far round from the sides tried each step, in degrees, and how many steps either way. </summary>
    private const float SteerStep = 15f;
    private const int SteerSteps = 10;

    /// <summary> Every how many frames an arm that no side keeps out of a breast looks all round again (see SteerRound). </summary>
    private const int SteerLooksEvery = 6;

    /// <summary> How fast a body leans over, in radians a second, for its arm to look for a way round every second frame (see SteerRound). </summary>
    private const float SteerLeanSwing = 0.35f;

    /// <summary> Which pass of SolveArm the steering round breasts is worked out on: the second, once the hand's turn says where the wrist goes. </summary>
    private const int SteerPass = 1;

    /// <summary> How far ahead the steering looks as the wrist goes, in seconds, and how far at the most, in model lengths. </summary>
    private const float SteerAhead = 0.1f, SteerAheadMost = 0.15f;

    /// <summary> What a wrist's bend is told by (see HandShape.WristAngles): the forearm in the forearm bone's own axes, the fingers, palm and thumb's side in the hand bone's. </summary>
    private readonly record struct WristAxis(Vector3 Along, Vector3 Fingers, Vector3 Palm, Vector3 Radial);

    private static WristAxis WristAxes(HandState hand, Vector3 forearm)
    {
        var inHand = Quaternion.Conjugate(hand.RestEnd.Rot);
        var fingers = Vector3.Normalize(Vector3.Transform(hand.FingersModel, inHand));
        var palm = Vector3.Normalize(Vector3.Transform(hand.PalmModel, inHand));
        var radial = hand.IsRight ? Vector3.Cross(fingers, palm) : Vector3.Cross(palm, fingers);
        return new WristAxis(Vector3.Normalize(Vector3.Transform(forearm, Quaternion.Conjugate(hand.RestLower.Rot))), fingers, palm, radial);
    }

    /// <summary> How much of a hand on skin's whole roll round its forearm the forearm bone takes itself, as the bones of a forearm turn along its length. </summary>
    private const float ForearmTakes = 0.25f;

    /// <summary> The most of a hand on skin's roll the forearm takes, in degrees (see <see cref="ForearmTakes"/>); and of a held hand's (see <see cref="HeldForearmTakes"/>). </summary>
    private const float ForearmShareMost = 45f;

    /// <summary> How much of a held hand's whole roll round its forearm the forearm bone takes itself, as the two bones of a forearm turn along its length. </summary>
    private const float HeldForearmTakes = 1f / 3f;

    /// <summary> Half a palm's width, as a share of half its length (wrist to the middle finger's base). </summary>
    private const float PalmHalfWidth = 0.8f;

    /// <summary> How a hand on skin's lift off it (see SkinLie.Lift) follows: in seconds, and in metres a second at the most. </summary>
    private const float LiftSettle = 0.05f, LiftFastest = 0.15f;

    /// <summary> How far a hand on skin tilts back at the wrist at the most to keep its straight fingers out of what is under them, in degrees
    /// (the wrist itself no further than HandShape.LieExtendMost); how soon it comes and goes, in seconds, and how fast at the most, in degrees a second. </summary>
    private const float BackTiltMost = 45f, BackTiltSoon = 0.05f, BackTiltSettle = 0.15f, BackTiltRises = 200f;

    /// <summary> How much more than a finger's pad the tilt leaves under the fingers, so they are not right at the edge of it. </summary>
    private const float BackTiltSpare = 1.5f;

    /// <summary> How far a hand lifts off the skin at the most for fingers the wrist could not clear, as a share of the palm's length. </summary>
    private const float FingersLiftMost = 0.18f;

    /// <summary> A palm's and its fingers' directions, made square to each other. </summary>
    private static (Vector3 Palm, Vector3 Fingers) HandFrame(Vector3 palm, Vector3 fingers)
    {
        palm = Vector3.Normalize(palm);
        return (palm, Vector3.Normalize(fingers - palm * Vector3.Dot(fingers, palm)));
    }

    /// <summary> How far a hand lying so has to come off the skin for no part of its palm to be in it, in model lengths. </summary>
    private static float PalmLift(in GripSurface surface, float halfThick, Vector3 onSkin, Vector3 fingers, Vector3 across, float halfPalm)
    {
        var lift = 0f;
        for (var corner = 0; corner < 4; corner++)
        {
            var at = fingers * ((corner & 1) == 0 ? halfPalm : -halfPalm) + across * ((corner & 2) == 0 ? PalmHalfWidth * halfPalm : -PalmHalfWidth * halfPalm);
            lift = MathF.Max(lift, halfThick - surface.Distance(onSkin + at));
        }

        var skinShare = surface.SkinShare;
        if (skinShare > 0f)
        {
            var measured = lift;
            for (var at = 0; at < 9; at++)
            {
                if (at is 0 or 2 or 6 or 8)
                    continue;
                var under = fingers * ((at % 3 - 1) * halfPalm) + across * ((at / 3 - 1) * PalmHalfWidth * halfPalm);
                measured = MathF.Max(measured, halfThick - surface.Distance(onSkin + under));
            }

            lift = skinShare >= 1f ? measured : lift + (measured - lift) * skinShare;
        }

        return lift;
    }

    /// <summary> How far the nearest of a hand's four straight fingers is short of its pad's room over what is under it, the palm's point at <paramref name="grip"/>; below zero, all are clear. </summary>
    private static float FingersNeed(HandState hand, in GripSurface surface, Vector3 grip, Vector3 palm, Vector3 fingers, float halfPalm, float more = 1f)
    {
        (palm, fingers) = HandFrame(palm, fingers);
        var (across, pad, need) = (Vector3.Cross(palm, fingers), HandGrip.PadShare * 2f * halfPalm * more, float.NegativeInfinity);
        for (var i = 0; i < 4; i++)
        {
            // The middle and the far end of each part, as fingers are fitted (see GripFits).
            var at = hand.FingerRootIn[i];
            for (var k = 0; k < HandGrip.Joints; k++)
            {
                var part = hand.FingerPartIn[i * HandGrip.Joints + k];
                if (part == Vector3.Zero)
                    break;

                var (middle, end) = (at + part * 0.5f, at + part);
                need = MathF.Max(need, pad - surface.Distance(grip + fingers * middle.X + palm * middle.Y + across * middle.Z));
                need = MathF.Max(need, pad - surface.Distance(grip + fingers * end.X + palm * end.Y + across * end.Z));
                at = end;
            }
        }

        return need;
    }

    /// <summary> How far a hand lies on skin facing <paramref name="normal"/>, 0 to 1: one still turning onto it, its palm not yet to the skin, does not. </summary>
    private static float Lying(Vector3 normal, Vector3 palm) => DeformMath.SmoothStep(0.3f, 0.7f, -Vector3.Dot(normal, Vector3.Normalize(palm)));

    /// <summary> How far the heel of a palm is under its middle, on skin facing <paramref name="normal"/>: nothing while the fingers point at the skin or along it. </summary>
    private static float HeelUnder(Vector3 normal, Vector3 fingers, float halfPalm) => halfPalm * MathF.Max(0f, Vector3.Dot(normal, fingers));

    /// <summary> How often an arm is worked out in a step, each time from where the last left it. </summary>
    internal const int ArmPasses = 5;

    /// <summary> How little a hand moves on the real skin, in the skin's own bone (in metres, and as a cosine), and for how long, in seconds, for what the skin said of it to hold. </summary>
    private const float SaidStays = 0.001f, SaidTurns = 0.9999f, SaidHolds = 0.2f;

    /// <summary> How far a hand's measured size may be off what it was, as a share of it: it is measured anew every frame, and never comes out quite the same. </summary>
    private const float SaidSame = 0.01f;

    /// <summary> True while a hand lies on the real skin as it did when that was last asked about it: a hand that rests on a body that breathes would ask the same hundreds of times a frame. </summary>
    private static bool SaidAlready(ref SkinSaid said, in RealSkinView real, float halfThick, Vector3 at, Vector3 palm, Vector3 fingers, float halfPalm, float dt)
    {
        said.Age += MathF.Max(dt, 0f);
        if (said.Skin == null || !ReferenceEquals(said.Skin, real.Skin) || real.From is not { } from || said.Age >= SaidHolds
            || MathF.Abs(said.Half - halfPalm) > SaidSame * halfPalm || MathF.Abs(said.Thick - halfThick) > SaidSame * halfThick)
            return false;

        (at, palm, fingers) = (from.ToWorld(at), from.DirectionToWorld(palm), from.DirectionToWorld(fingers));
        return said.Skin.OnBone(said.Bone, ref at, ref palm, ref fingers)
               && Vector3.DistanceSquared(at, said.At) < SaidStays * SaidStays && Vector3.Dot(palm, said.Palm) > SaidTurns && Vector3.Dot(fingers, said.Fingers) > SaidTurns;
    }

    /// <summary> Keeps what the real skin said of a hand that lies so, for <see cref="SaidAlready"/>; the same comes back. </summary>
    private static float Said(ref SkinSaid said, in RealSkinView real, float halfThick, Vector3 at, Vector3 palm, Vector3 fingers, float halfPalm, float value)
    {
        said = default;
        if (real is not { Skin: { } skin, From: { } from })
            return value;

        (at, palm, fingers) = (from.ToWorld(at), from.DirectionToWorld(palm), from.DirectionToWorld(fingers));
        var bone = skin.BoneBy(at, real.Skip);
        if (skin.OnBone(bone, ref at, ref palm, ref fingers))
            said = new SkinSaid { Skin = skin, Bone = bone, At = at, Palm = palm, Fingers = fingers, Half = halfPalm, Thick = halfThick, Value = value };
        return value;
    }

    /// <summary> How far a hand lying so tilts back at the wrist for its four straight fingers to be clear of what is under them, in radians. </summary>
    private static float BackTilt(HandState hand, in GripSurface surface, Vector3 normal, float halfThick, Vector3 onSkin, Vector3 palm, Vector3 fingers, float halfPalm)
    {
        (palm, fingers) = HandFrame(palm, fingers);
        if (!float.IsFinite(palm.X + palm.Y + palm.Z + fingers.X + fingers.Y + fingers.Z))
            return 0f;

        var flat = Short(hand, surface, normal, halfThick, onSkin, palm, fingers, halfPalm, 0f);
        if (flat <= 0f)
            return 0f;

        var (low, high) = (0f, BackTiltMost * DeformMath.RadiansPerDegree);
        var most = Short(hand, surface, normal, halfThick, onSkin, palm, fingers, halfPalm, high);
        if (most > 0f)
        {
            // Not even the most clears them, as against a neck: it tilts only as far as tilting helps, so it does not rock for nothing.
            return high * DeformMath.SmoothStep(0f, HandGrip.PadShare * 4f * halfPalm, flat - most);
        }

        for (var halving = 0; halving < 7; halving++)
        {
            var middle = 0.5f * (low + high);
            if (Short(hand, surface, normal, halfThick, onSkin, palm, fingers, halfPalm, middle) <= 0f)
                high = middle;
            else
                low = middle;
        }

        return high;

        // Tilted so, its heel kept on the skin, and lifted as a palm lying so is: how far the fingers are short of being clear, with a little to spare.
        static float Short(HandState hand, in GripSurface surface, Vector3 normal, float halfThick, Vector3 onSkin, Vector3 palm, Vector3 fingers, float halfPalm, float tilt)
        {
            var (sin, cos) = MathF.SinCos(tilt);
            var (palmSo, fingersSo) = (palm * cos + fingers * sin, fingers * cos - palm * sin);
            var grip = onSkin + normal * (HeelUnder(normal, fingersSo, halfPalm) - HeelUnder(normal, fingers, halfPalm));
            var lift = MathF.Min(PalmLift(surface, halfThick, grip, fingersSo, Vector3.Cross(palm, fingers), halfPalm), halfPalm * 2f);
            return FingersNeed(hand, surface, grip + normal * lift, palmSo, fingersSo, halfPalm, BackTiltSpare);
        }
    }

    /// <summary> A hand's tilt back on its way to what is wanted: there soon, never in one step, and back softly. </summary>
    private static float TiltToward(float now, float wanted, float dt)
        => wanted > now
            ? MathF.Min(now + (wanted - now) * (1f - MathF.Exp(-dt / BackTiltSoon)), now + BackTiltRises * DeformMath.RadiansPerDegree * dt)
            : now + (wanted - now) * (1f - MathF.Exp(-dt / BackTiltSettle));

    /// <summary> Notes where a hand's four fingers begin and how far they run when straight, as the hand is shown now (see HandState.FingerRootIn). </summary>
    private static void KeepFingersLie(HandState hand, PoseEditor editor, in HandRest rest)
    {
        if (!editor.TryGet(hand.End, out var wrist))
            return;

        var turn = Quaternion.Normalize(wrist.Rot * Quaternion.Conjugate(hand.RestEnd.Rot));
        var (palm, fingers) = HandFrame(Vector3.Transform(hand.PalmModel, turn), Vector3.Transform(hand.FingersModel, turn));
        var (across, grip) = (Vector3.Cross(palm, fingers), wrist.Pos + Vector3.Transform(hand.GripInHand, wrist.Rot));
        if (!float.IsFinite(across.X + across.Y + across.Z + grip.X + grip.Y + grip.Z))
            return;

        for (var i = 0; i < 4; i++)
        {
            ref readonly var one = ref rest[HandState.Index + i];
            var from = one.Base - grip;
            hand.FingerRootIn[i] = new Vector3(Vector3.Dot(from, fingers), Vector3.Dot(from, palm), Vector3.Dot(from, across));
            for (var k = 0; k < HandGrip.Joints; k++)
            {
                var part = k < one.Joints ? one.Parts[k] : Vector3.Zero;
                hand.FingerPartIn[i * HandGrip.Joints + k] = new Vector3(Vector3.Dot(part, fingers), Vector3.Dot(part, palm), Vector3.Dot(part, across));
            }
        }

        hand.FingersLieKnown = true;
    }

    /// <summary> How a hand on skin's lift (see <see cref="LiftSettle"/>) follows over a measured skin: how fast it rises at the most, in metres a second, and how it comes down, in seconds and metres a second at the most. </summary>
    private const float SkinLiftRises = 1.2f, SkinLiftSettle = 0.02f, SkinLiftFalls = 0.6f;

    /// <summary> The most a wrist is rolled round its forearm from where the animation has it (holding a hand: <see cref="HeldRollMost"/>), and the most a forearm round its own length, in degrees. </summary>
    public const float WristRollMost = 195f, ForearmRollMost = 120f;

    /// <summary> How far round its forearm a held hand is rolled before its upper arm takes the rest, how much of that at the most, and between which bends of the elbow that fades out, in degrees. </summary>
    private const float ShoulderFrom = 95f, ShoulderMost = 55f, ShoulderBentFrom = 40f, ShoulderBentTo = 75f;

    /// <summary> How the upper arm's share follows what it should be: in seconds, and degrees a second at the most, unhurried, as an elbow drifts round; a change smaller than the last of these, in degrees, is not followed. </summary>
    private const float ShoulderSettle = 0.15f, ShoulderFastest = 120f, ShoulderStays = 0.5f;

    /// <summary> How far the upper arm of a held hand can take the hand's roll at the most (see <see cref="ShoulderFrom"/>). </summary>
    private static float ShoulderHelps(HandState hand, Vector3 wristTarget)
    {
        var (upper, lower) = (Vector3.Distance(hand.RestUpper.Pos, hand.RestLower.Pos), Vector3.Distance(hand.RestLower.Pos, hand.RestEnd.Pos));
        var reach = Math.Clamp(Vector3.Distance(hand.RestUpper.Pos, wristTarget), MathF.Abs(upper - lower) + 1e-4f, upper + lower);
        var opening = MathF.Acos(Math.Clamp((upper * upper + lower * lower - reach * reach) / MathF.Max(2f * upper * lower, 1e-8f), -1f, 1f));
        var straight = 1f - DeformMath.SmoothStep(ShoulderBentFrom, ShoulderBentTo, 180f - opening / DeformMath.RadiansPerDegree);
        return float.IsFinite(straight) ? ShoulderMost * DeformMath.RadiansPerDegree * straight : 0f;
    }

    /// <summary> The most a held hand is rolled round its forearm from where the animation has it, in degrees: under half a turn, so which way round it went is never in doubt. </summary>
    public const float HeldRollMost = 125f;

    /// <summary> How fast a held hand rolls round its forearm at most, in degrees per second, when held fully. </summary>
    private const float RollFastest = 170f, RollSlowFrom = 0.5f;

    /// <summary> How far round its own length a forearm is against its upper arm. </summary>
    private static float ForearmRollAt(HandState hand, Quaternion upper, Quaternion lower)
        => HandShape.RollOf(Quaternion.Normalize(hand.MadeUpper * Quaternion.Conjugate(upper) * lower * Quaternion.Conjugate(hand.MadeLower)), hand.MadeAlong, wrap: true);

    /// <summary> The forearm's roll round its own length beyond the animation's. </summary>
    private static float KeepForearm(HandState hand, ref Quaternion turnLower, Quaternion turnUpper, Vector3 forearmNow, bool continued)
    {
        if (!hand.Made)
            return 0f;

        var beyond = Wrap(ForearmRollAt(hand, Quaternion.Normalize(turnUpper * hand.RestUpper.Rot), Quaternion.Normalize(turnLower * hand.RestLower.Rot))
                          - ForearmRollAt(hand, hand.RestUpper.Rot, hand.RestLower.Rot));
        if (!float.IsFinite(beyond))
            return continued ? hand.ForearmRoll : 0f;

        var roll = continued && float.IsFinite(hand.ForearmRoll) ? hand.ForearmRoll + Wrap(beyond - Wrap(hand.ForearmRoll)) : beyond;
        var most = ForearmRollMost * DeformMath.RadiansPerDegree;
        var kept = Math.Clamp(roll, -most, most);

        if (kept != roll)
            turnLower = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(forearmNow, kept - roll) * turnLower);
        return kept;
    }

    /// <summary> An angle in radians brought into the range from minus half a turn to half a turn. </summary>
    private static float Wrap(float radians) => MathF.IEEERemainder(radians, 2f * MathF.PI);

    /// <summary> The side the animation has the elbow on, for an arm whose wrist is to go along <paramref name="line"/> from the shoulder (unit direction). </summary>
    private static Vector3 OwnSide(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 line, out float clear)
    {
        var side = ReachSolver.Side(shoulder, elbow, line, out clear);
        var trust = DeformMath.SmoothStep(OwnSideLeast, OwnSideEnough, clear);
        if (trust >= 1f || !CarriedSide(shoulder, elbow, wrist, line, out var carried, out var ownClear))
            return side;

        var mixed = side * MathF.Max(clear, 1e-3f) + carried * (ownClear * (1f - trust));
        if (mixed.LengthSquared() < 1e-10f)
            return side;

        clear = clear * trust + ownClear * (1f - trust);
        return Vector3.Normalize(mixed);
    }

    /// <summary> How much a held hand's wrist, going to <paramref name="wristTarget"/> (model space), is behind its own back, 0 to 1. </summary>
    private static float BehindBack(HandState hand, Vector3 wristTarget)
    {
        if (hand.Owner.Editor is not { } editor || !OwnFrame(hand, out var side, out var front, out var half) || hand.Partner is { } beside && WalkHolds(hand, beside))
            return 0f;

        var rel = editor.ToWorld(wristTarget) - hand.ShoulderWorld;
        var behind = -Vector3.Dot(rel, front) / MathF.Max(editor.WorldPerModel, 1e-4f);
        var inward = -Vector3.Dot(rel, side) / MathF.Max(half, 1e-4f);
        var share = DeformMath.SmoothStep(BehindFrom, BehindTo, behind) * DeformMath.SmoothStep(-BehindOutward, 0f, inward);
        return float.IsFinite(share) ? share : 0f;
    }

    /// <summary> See <see cref="BehindBack(HandState, Vector3, bool)"/>: metres for a body of the usual size, and half shoulder widths. </summary>
    private const float BehindFrom = 0.06f, BehindTo = 0.12f, BehindOutward = 0.25f;

    /// <summary> How far off the line to the target an elbow has to be, as a share of the upper arm. </summary>
    private const float OwnSideLeast = 0.05f, OwnSideEnough = 0.2f;

    /// <summary> The side the elbow goes to, for an arm whose wrist is to go along <paramref name="line"/> from the shoulder. </summary>
    private static Vector3 ElbowSide(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 line, out float clear, float behindBack = 0f)
    {
        var nearest = OwnSide(shoulder, elbow, wrist, line, out clear);
        if (!CarriedSide(shoulder, elbow, wrist, line, out var carried, out var carriedClear))
            return nearest;

        var share = DeformMath.SmoothStep(SideTrustedWithin, SideOwnFrom, DeformMath.AngleDegrees(nearest, carried)) * (1f - Math.Clamp(behindBack, 0f, 1f));
        if (share <= 0f)
            return nearest;

        var angle = HandShape.Signed(nearest, carried, line) * share;
        if (!float.IsFinite(angle))
            return carried;

        clear += (carriedClear - clear) * share;
        return Vector3.Normalize(Vector3.Transform(nearest, Quaternion.CreateFromAxisAngle(line, angle)));
    }

    /// <summary> The upper arm bone, swung by <paramref name="swing"/> from where the animation has it to point along <paramref name="upperNow"/>. </summary>
    private static Quaternion HingeTrue(Quaternion swing, Vector3 upperDirection, Vector3 lowerDirection, Vector3 upperNow, Vector3 forearmNow, float most, out float wrung, float share = 0f)
    {
        wrung = 0f;
        var hinge = lowerDirection - upperDirection * Vector3.Dot(lowerDirection, upperDirection);
        var bend = forearmNow - upperNow * Vector3.Dot(forearmNow, upperNow);
        var trust = DeformMath.SmoothStep(0.03f, 0.1f, hinge.Length()) * DeformMath.SmoothStep(0.05f, 0.2f, bend.Length());
        if (trust <= 0f)
            return swing;

        var carried = Vector3.Transform(Vector3.Normalize(hinge), swing);
        var angle = HandShape.Signed(carried, Vector3.Normalize(bend), upperNow);
        if (!float.IsFinite(angle))
            return swing;

        var whole = HingeRollMost * DeformMath.RadiansPerDegree;
        var own = Wrap(angle - share);
        var room = MathF.Max(0f, most * DeformMath.RadiansPerDegree - MathF.Abs(share));
        var limit = MathF.Min(MathF.Max(room, MathF.Abs(own) - HingeWithin * DeformMath.RadiansPerDegree), whole);

        var rolled = Math.Clamp(Math.Clamp(own, -limit, limit) + share, -whole, whole);
        wrung = MathF.Max(0f, MathF.Abs(angle - rolled) - HingeWithin * DeformMath.RadiansPerDegree) * trust / DeformMath.RadiansPerDegree;
        return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(upperNow, rolled * trust) * swing);
    }

    /// <summary> How far an upper arm that reaches for something is turned about itself at the most for its elbow to bend the way elbows do, in degrees from how the skeleton was made: what a
    /// shoulder does either way. </summary>
    private const float HingeTurnMost = 110f;

    /// <summary> The upper arm bone of a hand that touches, turned about its own length so that the elbow bends as the skeleton was made to: swung there by the shortest way alone, an arm
    /// that goes back or across its body folds sideways or backward at the elbow. How the animation has it says little, as its arm is often straight and rolled any way. </summary>
    private static Quaternion HingeMade(HandState hand, Quaternion swing, Vector3 upperDirection, Vector3 upperNow, Vector3 forearmNow, float weight, long step)
    {
        hand.HingeTurned = 0f;
        if (!hand.Built)
            return swing;

        var made = Vector3.Transform(Vector3.Transform(hand.BuiltAlong, Quaternion.Conjugate(hand.BuiltUpper)), hand.RestUpper.Rot);
        var hinge = made - upperDirection * Vector3.Dot(made, upperDirection);
        var bend = forearmNow - upperNow * Vector3.Dot(forearmNow, upperNow);
        var trust = DeformMath.SmoothStep(0.08f, 0.35f, bend.Length()) * DeformMath.SmoothStep(EasyHome, 0.98f, weight);
        if (!(trust > 0f) || hinge.LengthSquared() < 1e-6f)
            return swing;

        bend = Vector3.Normalize(bend);
        var angle = HandShape.Signed(Vector3.Transform(Vector3.Normalize(hinge), swing), bend, upperNow);

        // What a shoulder does is counted from the body, not from how the animation happens to have the arm rolled. Past that it is less again, down to none at half a turn, where it might as
        // well go the other way: no jump from one end to the other.
        if (MadeArm(hand, out var arm, out _, out var bends))
        {
            var turn = HandShape.Signed(Vector3.Transform(bends, DeformMath.FromTo(arm, upperNow)), bend, upperNow);
            var (most, much) = (HingeTurnMost * DeformMath.RadiansPerDegree, MathF.Abs(turn));
            if (much > most)
                angle -= MathF.CopySign(much - most * MathF.Max(MathF.PI - much, 0f) / (MathF.PI - most), turn);
        }

        // Half a turn from the animation's own roll is as near one way round as the other: it goes on the way it went, but never winds up; with all of it turned either way looks the same.
        angle = Wrap(angle);
        if (hand.HingeStep >= step - 1 && Wrap(angle - hand.HingeWas) + hand.HingeWas is var on && (trust < 0.999f || MathF.Abs(on) < 1.25f * MathF.PI))
            angle = on;
        if (!float.IsFinite(angle))
            return swing;

        (hand.HingeNow, hand.HingeTurned) = (angle, MathF.Abs(angle) * trust);
        return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(upperNow, angle * trust) * swing);
    }

    /// <summary> The arm as the skeleton was made, carried along with the chest it hangs on, in model space: which way the upper arm and the forearm go, and which way the elbow bends. </summary>
    private static bool MadeArm(HandState hand, out Vector3 arm, out Quaternion body, out Vector3 bends)
    {
        (arm, body, bends) = (default, Quaternion.Identity, default);
        if (!hand.Built || hand.Owner.Editor is not { } editor || !editor.TryGet(editor.ParentOf(hand.Upper), out var root))
            return false;

        body = Quaternion.Normalize(root.Rot * Quaternion.Conjugate(hand.BuiltRoot));
        arm = Vector3.Transform(hand.BuiltArm, body);
        var along = Vector3.Transform(hand.BuiltAlong, body);
        bends = Vector3.Normalize(along - arm * Vector3.Dot(along, arm));
        return true;
    }

    /// <summary> What an arm does with ease, in degrees: the upper arm turned about itself, the hand turned about the forearm, both from how the skeleton was made, and the hand bent back or
    /// toward the palm at the wrist. Past that it costs, a whole one at so much more. </summary>
    private const float EasyTurn = 45f, EasyRoll = 65f, EasyBend = 45f, EasyOver = 40f;

    /// <summary> How much it counts that the elbow goes elsewhere than the animation has it, and than it was a frame ago, at a quarter turn each: enough to stay where two ways are as good. </summary>
    private const float EasyAsAnimated = 0.35f, EasyAsBefore = 0.5f;

    /// <summary> And so much more for a pet, which is over in a moment: nobody moves the whole arm for that unless it would be wrung else. </summary>
    private const float EasyPet = 3f;

    /// <summary> How long an elbow takes to go over to a side that is easier, in seconds, and how fast at the most, in degrees a second. </summary>
    private const float EasyTime = 0.22f, EasyFastest = 260f;

    /// <summary> With this much of a hand's weight left on its way back the elbow and the upper arm are as the animation has them again. </summary>
    private const float EasyHome = 0.15f;

    /// <summary> How hard it is for an arm to get its hand to a place with the elbow on one side or another: the body it hangs on, how it was made, and where the hand goes with its palm which way. </summary>
    private readonly struct ArmEase
    {
        private readonly Vector3 shoulder, elbow, wrist, target, arm, bends, palm, outward, front, up;
        private readonly float rollBuilt, high;

        /// <summary> False where nothing can be told. </summary>
        public readonly bool Any;

        /// <summary> How near the place is to the arm's own shoulder, as a share of the arm. </summary>
        public readonly float Near;

        public ArmEase(HandState hand, Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 target, Vector3 palm)
        {
            this = default;
            if (palm == Vector3.Zero || hand.Owner.Editor is not { } editor || !OwnFrame(hand, out var outWorld, out var frontWorld, out _) || !MadeArm(hand, out arm, out var body, out bends))
                return;

            (this.shoulder, this.elbow, this.wrist, this.target, this.palm) = (shoulder, elbow, wrist, target, Vector3.Normalize(palm));
            var along = Vector3.Transform(hand.BuiltAlong, body);
            var palmBuilt = Vector3.Transform(Vector3.Transform(Vector3.Transform(hand.PalmModel, Quaternion.Conjugate(hand.RestEnd.Rot)), hand.BuiltEnd), body);
            rollBuilt = Roll(Vector3.Cross(arm, along), palmBuilt, along);
            (outward, front) = (Vector3.Normalize(editor.DirectionToModel(outWorld)), Vector3.Normalize(editor.DirectionToModel(frontWorld)));
            up = Vector3.Normalize(hand.IsRight ? Vector3.Cross(outward, front) : Vector3.Cross(front, outward));
            var whole = Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist);
            (high, Near, Any) = (MathF.Max(Vector3.Dot(target - shoulder, up) / whole, 0f), Vector3.Distance(shoulder, target) / whole, true);
        }

        /// <summary> What it costs with the elbow on a side: nothing for what an arm does without a thought, 1 and more for what looks wrung. </summary>
        public float Cost(Vector3 side)
        {
            ReachSolver.Solve(shoulder, elbow, wrist, target, out var elbowAt, out var wristAt, side);
            var (upperNow, forearm) = (Vector3.Normalize(elbowAt - shoulder), Vector3.Normalize(wristAt - elbowAt));
            var bend = forearm - upperNow * Vector3.Dot(forearm, upperNow);
            var cost = 0f;
            if (bend.Length() is var bent and > 0.05f)
            {
                var turn = HandShape.Signed(Vector3.Transform(bends, DeformMath.FromTo(arm, upperNow)), bend / bent, upperNow);
                cost += Over(turn, EasyTurn) * DeformMath.SmoothStep(0.05f, 0.4f, bent);
                cost += Over(Wrap(Roll(Vector3.Cross(upperNow, forearm), palm, forearm) - rollBuilt), EasyRoll) * (1f - Vector3.Dot(palm, forearm) * Vector3.Dot(palm, forearm));
            }

            cost += Over(MathF.Asin(Math.Clamp(Vector3.Dot(forearm, palm), -1f, 1f)), EasyBend);

            // An elbow is not lifted higher than what it is lifted for, nor pulled far back, nor pressed into the ribs.
            var raised = MathF.Max(Vector3.Dot(upperNow, up) - high - 0.1f, 0f);
            var back = MathF.Max(-Vector3.Dot(upperNow, front) - 0.7f, 0f);
            var into = MathF.Max(-Vector3.Dot(upperNow, outward) - 0.45f, 0f) * (1f - MathF.Max(Vector3.Dot(upperNow, front), 0f));
            return cost + 4f * raised * raised + 16f * back * back + 12f * into * into;
        }

        private static float Over(float radians, float easy)
        {
            var over = MathF.Max(MathF.Abs(radians) / DeformMath.RadiansPerDegree - easy, 0f) / EasyOver;
            return over * over;
        }

        /// <summary> How far a palm is round a forearm from the line its elbow turns about. </summary>
        private static float Roll(Vector3 axis, Vector3 palm, Vector3 forearm)
        {
            palm -= forearm * Vector3.Dot(palm, forearm);
            axis -= forearm * Vector3.Dot(axis, forearm);
            return palm.LengthSquared() > 1e-6f && axis.LengthSquared() > 1e-8f ? HandShape.Signed(Vector3.Normalize(axis), Vector3.Normalize(palm), forearm) : 0f;
        }
    }

    /// <summary> The side the elbow takes that is easiest for shoulder, forearm and wrist, in model space across "line". "own" is the animation's side,
    /// "before" that of the last step (zero for none). "settle": this is the side that shows, so it is remembered. </summary>
    private static Vector3 EasySide(HandState hand, in ArmEase ease, Vector3 line, Vector3 own, Vector3 before, float dt, long step, bool settle)
    {
        if (!ease.Any || own.LengthSquared() < 0.5f)
            return Vector3.Zero;

        before -= line * Vector3.Dot(before, line);
        before = before.LengthSquared() > 0.01f ? Vector3.Normalize(before) : Vector3.Zero;

        const int Ways = 18;
        const float Step = 2f * MathF.PI / Ways;
        // On something right by its own shoulder the arm is folded nearly all it goes: there it stays as the animation has it.
        var asAnimated = EasyAsAnimated + 6f * (1f - DeformMath.SmoothStep(0.3f, 0.5f, ease.Near)) + (hand.Act is { Kind: not ActKind.Hold } ? EasyPet : 0f);
        var (best, least) = (0f, float.MaxValue);
        for (var i = 0; i < Ways; i++)
            Try(i * Step, ease);
        for (var finer = 0.5f * Step; finer > 0.04f; finer *= 0.5f)
        {
            var at = best;
            Try(at - finer, ease);
            Try(at + finer, ease);
        }

        if (!(least < float.MaxValue))
            return Vector3.Zero;

        var goes = Turned(best);
        if (before == Vector3.Zero || !(dt > 0f))
        {
            if (settle)
                (hand.EasyTurning, hand.EasyWas, hand.EasyStep) = (0f, goes, step);
            return goes;
        }

        // It sets off and arrives softly: another side may turn out easier from one frame to the next.
        var turning = hand.EasyStep >= step - 1 ? hand.EasyTurning : 0f;
        var left = HandShape.Signed(goes, before, line);
        var stays = DeformMath.Ease(left, 0f, ref turning, dt, EasyTime);
        var fastest = EasyFastest * DeformMath.RadiansPerDegree * dt;
        stays = Math.Clamp(stays, left - fastest, left + fastest);
        if (float.IsFinite(stays))
            goes = Vector3.Transform(goes, Quaternion.CreateFromAxisAngle(line, stays));
        if (settle)
            (hand.EasyTurning, hand.EasyWas, hand.EasyStep) = (Math.Clamp(turning, -fastest / dt, fastest / dt), goes, step);
        return goes;

        Vector3 Turned(float angle) => Vector3.Transform(own, Quaternion.CreateFromAxisAngle(line, angle));

        void Try(float angle, in ArmEase of)
        {
            var side = Turned(angle);
            var cost = of.Cost(side) + asAnimated * Quarter(side, own) + (before != Vector3.Zero ? EasyAsBefore * Quarter(side, before) : 0f);
            if (cost < least)
                (best, least) = (angle, cost);
        }

        static float Quarter(Vector3 a, Vector3 b)
        {
            var apart = DeformMath.AngleDegrees(a, b) / 90f;
            return apart * apart;
        }
    }

    /// <summary> An arm is steered out of a body no further than this is what it costs the shoulder and the wrist (see ArmEase.Cost), or than it does already: a little of it in somebody's skin
    /// shows less than a forearm that is wrung. </summary>
    private const float SteerCostMost = 1.5f;

    /// <summary> As much of a turn of the elbow out of a body as an arm does. </summary>
    private static float SteerWithin(in ArmEase ease, Vector3 going, Vector3 line, float steer)
    {
        if (!ease.Any || steer == 0f)
            return steer;

        var most = MathF.Max(SteerCostMost, ease.Cost(going) + 0.1f);
        var (low, high) = (0f, 1f);
        if (Costs(1f, ease) <= most)
            return steer;
        for (var i = 0; i < 5; i++)
        {
            var middle = 0.5f * (low + high);
            if (Costs(middle, ease) <= most)
                low = middle;
            else
                high = middle;
        }

        return steer * low;

        float Costs(float share, in ArmEase of) => of.Cost(Vector3.Transform(going, Quaternion.CreateFromAxisAngle(line, steer * share)));
    }

    /// <summary> The side the elbow goes to, kept where a shoulder lets it be. </summary>
    private static Vector3 ElbowRoom(HandState hand, Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 wristTarget, Vector3 line, Vector3 side, Vector3 previous, bool nearest = false, float weight = 1f)
    {
        if (hand.Owner.Editor is not { } editor || !OwnFrame(hand, out var sideWorld, out var frontWorld, out _))
            return side;

        var upper = Vector3.Distance(shoulder, elbow);
        var lower = Vector3.Distance(elbow, wrist);
        var distance = Math.Clamp(Vector3.Distance(shoulder, wristTarget), MathF.Abs(upper - lower) + 1e-4f, (upper + lower) * ReachSolver.AlmostStraight);
        if (!(upper > 1e-5f) || !(lower > 1e-5f) || !(distance > 1e-5f))
            return side;

        var along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
        var outward = MathF.Sqrt(MathF.Max(0f, upper * upper - along * along));
        if (outward < upper * 0.05f)
            return side;

        var front = Vector3.Normalize(editor.DirectionToModel(frontWorld));
        var own = Vector3.Normalize(editor.DirectionToModel(sideWorld));
        var up = Vector3.Normalize(hand.IsRight ? Vector3.Cross(own, front) : Vector3.Cross(front, own));

        var animated = Vector3.Normalize(elbow - shoulder);
        var walking = hand.Partner is { } partner && WalkHolds(hand, partner);
        var (most, over) = walking ? (WalkUpperBackMost, WalkUpperBackOver) : (UpperBackMost, UpperBackOver);
        var backMost = MathF.Max(MathF.Sin((most + (nearest ? over : 0f)) * DeformMath.RadiansPerDegree), -Vector3.Dot(animated, front) + 0.05f);

        float Breaks(Vector3 way)
        {
            var at = shoulder + line * along + way * outward;
            return MathF.Max(0f, -Vector3.Dot(Vector3.Normalize(at - shoulder), front) - backMost);
        }

        side -= line * Vector3.Dot(side, line);
        if (side.LengthSquared() < 1e-10f || Breaks(Vector3.Normalize(side)) <= 0f)
            return side.LengthSquared() < 1e-10f ? side : Vector3.Normalize(side);

        side = Vector3.Normalize(side);
        var cross = Vector3.Cross(line, side);
        Vector3 Round(float degrees) => side * MathF.Cos(degrees * DeformMath.RadiansPerDegree) + cross * MathF.Sin(degrees * DeformMath.RadiansPerDegree);
        float Edge(float from, float to)
        {
            for (var pass = 0; pass < 12; pass++)
            {
                var middle = (from + to) * 0.5f;
                if (Breaks(Round(middle)) <= 0f)
                    to = middle;
                else
                    from = middle;
            }

            return to;
        }

        const float stepDegrees = 7.5f;
        float First(float way)
        {
            for (var step = 1; step <= 24; step++)
            {
                var angle = step * stepDegrees * way;
                if (Breaks(Round(angle)) <= 0f)
                    return Edge(angle - stepDegrees * way, angle);
            }

            return float.NaN;
        }

        var (plus, minus) = (First(1f), First(-1f));
        if (float.IsNaN(plus) && float.IsNaN(minus))
        {
            var (best, least) = (side, Breaks(side));
            for (var step = 1; step <= 24; step++)
            {
                for (var way = 1f; way >= -1f; way -= 2f)
                {
                    var broken = Breaks(Round(step * stepDegrees * way));
                    if (broken < least)
                        (best, least) = (Round(step * stepDegrees * way), broken);
                }
            }

            return best;
        }

        if (float.IsNaN(plus) || float.IsNaN(minus))
            return Round(float.IsNaN(plus) ? minus : plus);
        if (nearest && previous != Vector3.Zero)
            return Round(Vector3.Dot(Round(plus), previous) >= Vector3.Dot(Round(minus), previous) ? plus : minus);
        if (nearest)
            return Round(MathF.Abs(plus) <= MathF.Abs(minus) ? plus : minus);

        var lowersPlus = Vector3.Dot(cross, up) < 0f;
        var (sinking, rising) = lowersPlus ? (plus, minus) : (minus, plus);
        float chosen;
        if (MathF.Abs(sinking) <= MathF.Abs(rising) + SinkFirst)
            chosen = sinking;
        else if (previous != Vector3.Zero && MathF.Abs(MathF.Abs(sinking) - MathF.Abs(rising) - SinkFirst) < stepDegrees)
            chosen = Vector3.Dot(Round(sinking), previous) > Vector3.Dot(Round(rising), previous) ? sinking : rising;
        else
            chosen = rising;

        var soft = walking ? DeformMath.SmoothStep(0f, RoomSoft, Breaks(side)) * (hand.WeightVelocity < 0f ? MathF.Min(1f, weight / RoomFadeFrom) : 1f) : 1f;
        return Round(chosen * soft);
    }

    /// <summary> Walking hand in hand, a held arm's elbow folds no further than an elbow does (<see cref="HeldFoldMost"/>), unless the animation itself folds it further. </summary>
    private static Vector3 Unfolded(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 target)
    {
        var upper = Vector3.Distance(shoulder, elbow);
        var lower = Vector3.Distance(elbow, wrist);
        var opening = (180f - HeldFoldMost) * DeformMath.RadiansPerDegree;
        var shortest = MathF.Min(MathF.Sqrt(MathF.Max(0f, upper * upper + lower * lower - 2f * upper * lower * MathF.Cos(opening))), Vector3.Distance(shoulder, wrist));
        var from = target - shoulder;
        var distance = from.Length();
        if (distance >= shortest || !float.IsFinite(distance))
            return target;

        var way = distance > 1e-6f ? from / distance : wrist - shoulder;
        return way.LengthSquared() > 1e-12f ? shoulder + Vector3.Normalize(way) * shortest : target;
    }

    /// <summary> How far a held arm's elbow folds at most, in degrees (see <see cref="Unfolded"/>): an elbow stops at about 145. </summary>
    public const float HeldFoldMost = 140f;

    /// <summary> How much further round, in degrees, the elbow goes the way that lowers it before it goes the way that raises it instead (see <see cref="ElbowRoom"/>). </summary>
    private const float SinkFirst = 90f;

    /// <summary> How far ahead, in seconds, a held arm's elbow swinging round looks for which edge of where a shoulder lets it be it goes back to (see SolveArm). </summary>
    private const float CrossAhead = 1f / 30f;

    /// <summary> Walking hand in hand, how far past the edge of what a shoulder does an upper arm is, as a sine, for its elbow to be swung back all the way (see <see cref="ElbowRoom"/>). </summary>
    private const float RoomSoft = 0.2f;

    /// <summary> Walking hand in hand, how much of the hold is left, letting go, when that swing back starts to fade with it. </summary>
    private const float RoomFadeFrom = 0.4f;

    /// <summary> Walking hand in hand, how much of a held arm's weight is left, letting go, when the elbow starts having to come back to the animation's side. </summary>
    private const float HeldSideFade = 0.8f;

    /// <summary> How far round from the way its elbow bends a held arm's forearm may bend, in degrees, before the upper arm rolls along (see <see cref="HingeTrue"/>). </summary>
    public const float HingeWithin = 60f;

    /// <summary> How far a held arm's upper arm is rolled about its own length that way, at most, in degrees: about as far as a shoulder turns the arm (see <see cref="HingeTrue"/>). </summary>
    public const float HingeRollMost = 55f;

    /// <summary> How far behind the line of the shoulders an upper arm goes, in degrees: about as far as a shoulder reaches back. </summary>
    public const float UpperBackMost = 50f, UpperBackOver = 15f;

    /// <summary> The same walking hand in hand: an arm swinging along with the other's hand stays well within what a shoulder does. </summary>
    public const float WalkUpperBackMost = 40f, WalkUpperBackOver = 9f;

    /// <summary> How far round from the elbow's own way the elbow nearest the animation's may be and still be taken as it is. </summary>
    private const float SideTrustedWithin = 45f, SideOwnFrom = 85f;

    /// <summary> The elbow's own way for a wrist going along <paramref name="line"/>. </summary>
    private static bool CarriedSide(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 line, out Vector3 side, out float clear)
    {
        side = Vector3.Zero;
        clear = 0f;
        var own = wrist - shoulder;
        if (own.LengthSquared() < 1e-10f)
            return false;

        own = Vector3.Normalize(own);
        var ownSide = ReachSolver.Side(shoulder, elbow, own, out clear);
        var carried = Vector3.Transform(ownSide, DeformMath.FromTo(own, line));
        carried -= line * Vector3.Dot(carried, line);
        if (carried.LengthSquared() < 1e-8f || !float.IsFinite(carried.X + carried.Y + carried.Z))
            return false;

        side = Vector3.Normalize(carried);
        return true;
    }

    /// <summary> Bends the arm so the grip point lands on a target, and turns the hand as <see cref="SolveArm"/> says. </summary>
    private static float WriteArm(HandState hand, Vector3 gripTarget, Vector3 palmTarget, Vector3 fingersTarget, bool facing, float weight, long step, float dt, Vector3 sideHint = default, bool softReach = false, in SkinLie lie = default, bool forHold = false, in ArmRoom room = default)
    {
        if (hand.Foot)
            return WriteLeg(hand, gripTarget, palmTarget, fingersTarget, facing, weight, step, dt);

        var editor = hand.Owner.Editor!;
        var shoulder = hand.RestUpper.Pos;
        var elbow = hand.RestLower.Pos;
        var wrist = hand.RestEnd.Pos;

        hand.AppliedTurn = Quaternion.Identity;
        var solve = SolveArm(hand, gripTarget, palmTarget, fingersTarget, facing, weight, step, dt, sideHint, softReach, lie, forHold, room);
        if (!solve.IsFinite)
            return solve.Shortfall;

        if (forHold)
        {
            (hand.Wrung, hand.WrungStep) = (solve.Wrung, step);
            if (hand.UpBehindStep != step)
            {
                var raised = weight >= UpBehindHeld && RaisedBehind(hand, solve.Elbow - shoulder, elbow - shoulder);
                hand.UpBehindFor = raised ? (hand.UpBehindStep == step - 1 ? hand.UpBehindFor : 0f) + MathF.Max(dt, 0f) : 0f;
                hand.UpBehindStep = step;
            }
        }

        (hand.LiePalm, hand.LieFingers, hand.LieLift, hand.LieTilt, hand.LieTiltAsked) = (solve.LiePalm, solve.LieFingers, solve.LieLift * editor.WorldPerModel, solve.LieTilt, solve.LieTiltAsked);
        hand.LieAlong = solve.LieAlong;
        (hand.LieForearm, hand.LieForearmShown, hand.LieRoll, hand.WristSpin, hand.LieStep)
            = (solve.LieForearm, solve.LieForearmShown, solve.LieRoll, solve.Spin, lie.On || lie.KeepJoint ? step : -10);
        (hand.HeldForearm, hand.HeldForearmShown, hand.HeldForearmStep) = (solve.HeldForearm, solve.HeldForearmShown, forHold && facing ? step : -10);

        (hand.HingeWas, hand.HingeStep, hand.EasyLag) = (hand.HingeNow, hand.HingeTurned > 0f ? step : -10, solve.EasyLag);
        hand.ArmSide = solve.Side;
        (hand.ArmSteered, hand.SteerWait, hand.SteerEased) = (solve.Steered, solve.SteerWait, solve.SteerEased);
        if (solve.SteerTargetSet)
            (hand.SteerTarget, hand.SteerTargetStep) = (solve.SteerTarget, step);
        hand.ArmUpper = Quaternion.Normalize(solve.TurnUpper * hand.RestUpper.Rot);
        hand.ArmLower = Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot);
        hand.Swing = solve.Swing;
        hand.ForearmRoll = solve.ForearmRoll;
        hand.ShoulderRoll = solve.ShoulderRoll;
        hand.ArmStep = step;
        if (facing)
        {
            hand.WristJoint = solve.Joint;
            hand.WristOff = solve.Off;
            hand.WristRoll = solve.Roll;
            hand.WristTwist = solve.Twist;
            hand.WristStep = step;
        }

        editor.MoveSubtree(hand.Upper, shoulder, shoulder, solve.TurnUpper, includeSelf: false, exclude: hand.Lower);
        editor.Set(hand.Upper, new Xform(shoulder, Quaternion.Normalize(solve.TurnUpper * hand.RestUpper.Rot), hand.RestUpper.Scale));

        editor.MoveSubtree(hand.Lower, elbow, solve.Elbow, solve.TurnLower, includeSelf: false, exclude: hand.End);
        editor.Set(hand.Lower, new Xform(solve.Elbow, Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot), hand.RestLower.Scale));

        if (hand.Twist.Valid && MathF.Abs(solve.Twist) > 1e-4f && editor.TryGet(hand.Twist, out var twist))
        {
            var half = Quaternion.CreateFromAxisAngle(Vector3.Normalize(solve.Wrist - solve.Elbow), solve.Twist * 0.5f);
            editor.MoveSubtree(hand.Twist, twist.Pos, twist.Pos, half, includeSelf: false, exclude: BoneRef.None);
            editor.Set(hand.Twist, new Xform(twist.Pos, Quaternion.Normalize(half * twist.Rot), twist.Scale));
        }

        editor.MoveSubtree(hand.End, wrist, solve.Wrist, solve.HandTurn, includeSelf: false, exclude: BoneRef.None);
        var turned = Quaternion.Normalize(solve.HandTurn * hand.RestEnd.Rot);
        editor.Set(hand.End, new Xform(solve.Wrist, turned, hand.RestEnd.Scale));

        var inHand = hand.GripInHand;
        hand.ShownGripWorld = editor.ToWorld(solve.Wrist + Vector3.Transform(inHand, turned));
        hand.ShownGripBaseWorld = editor.ToWorld(solve.Wrist + Vector3.Transform(inHand - hand.GripOffset, turned));
        hand.ShownWristRot = Quaternion.Normalize(editor.RootRotation * turned);

        hand.AppliedTurn = solve.HandTurn;
        return solve.Shortfall;
    }

    /// <summary> The finger setting (HandSetup.FingerCurl) from which held fingers close all the way onto the other hand; below it they close that share of the way. </summary>
    private const float ClaspCurl = 0.6f;

    /// <summary> How fast a grip closes and opens, as a share of all of it a second: gently closing, opening quicker as something comes in under it. </summary>
    private const float GripCloses = 1.5f, GripOpens = 5f;

    /// <summary> See <see cref="GripToward"/>: seconds, and a share of the grip a second each second. </summary>
    private const float GripEase = 0.35f, GripEasePace = 12f;

    /// <summary> A held hand's grip and the room for it, as shares of all of it and seconds. </summary>
    private const float GripSlack = 0.03f, GripKeeps = 0.1f, GripOpensAtOnce = 0.3f, GripWaits = 1f, GripOpensAfter = 0.35f;

    /// <summary> How long there has to have been more room round a shaft before a hand that has closed round it closes further, in seconds. </summary>
    private const float ShaftGripWaits = 0.25f;

    /// <summary> How fast fingers go over from the animation's shape to the posed one and back, as a share a second. </summary>
    private const float FingerShareRate = 4f;

    /// <summary> How far a thumb opens at the most to stand off what is under it, in degrees. The four fingers never open back:
    /// they lie straight or close into a grip, as a hand does. </summary>
    private const float ThumbOffMost = 60f, ThumbKeeps = 0.2f;

    /// <summary> How fast fingers open out of a measured skin at the most, in degrees a second. </summary>
    private const float OffFastest = 300f;

    /// <summary> How soon a thumb stands off what came under it, in seconds; and how far a thumb stands off a shaft, in radians, from before the hand gets there:
    /// no further than a thumb opens. </summary>
    private const float OffEase = 0.12f, ThumbOffShaft = 50f * DeformMath.RadiansPerDegree;

    /// <summary> How far the fingers of a hand holding a body close where there is room, as a share of a full grip: a firm hand, as good as flat. </summary>
    private const float HoldLight = 1f;

    /// <summary> The least of the hand's grip a short finger takes (see <see cref="FingerRest.Takes"/>). </summary>
    private const float ShortFingerLeast = 0.6f;

    /// <summary> Round a shaft: how soon each finger closes on by itself and the thumb closes over, in seconds. </summary>
    private const float ThumbOverEase = 0.12f;

    /// <summary> A thumb closing over a shaft keeps this much more than a pad off it: the hand moves on under it between two frames. </summary>
    private const float ThumbPadMore = 1.25f;

    /// <summary> In how many halvings a thumb's stand and lean over a shaft are found, fine enough not to show as steps;
    /// and how soon it gives way to a shaft that got thicker under it, in seconds: quickly, never in one frame. </summary>
    private const int ThumbHalvings = 10;
    private const float ThumbClearEase = 0.03f;

    /// <summary> How soon a hand closes round a shaft, in seconds: it is closed by the time it strokes. </summary>
    private const float ShaftGripEase = 0.09f;

    /// <summary> Room for one value for each joint of a finger. </summary>
    [InlineArray(HandGrip.Joints)]
    private struct PerJoint<T>
    {
        private T first;
    }

    /// <summary> One finger with the hand where it is shown and the finger straight, as the skeleton's own pose at rest has it. </summary>
    private struct FingerRest
    {
        /// <summary> How many joints; 0 for a finger the body does not have or that cannot be read. </summary>
        public int Joints;

        /// <summary> Which finger it is: <see cref="HandState.Thumb"/> to <see cref="HandState.Little"/>. </summary>
        public int Finger;

        /// <summary> How much of the hand's grip this finger takes: a shorter finger bends less, so all four close round the same thing. </summary>
        public float Takes;

        /// <summary> Where the first joint is, the line every joint turns about to close toward the palm, and the line the whole finger turns about to stand off what is under it. </summary>
        public Vector3 Base, Hinge, Away;

        /// <summary> For the thumb closing over a shaft: the line the fingers close about, and the turn that swings the straight thumb across the palm, the way the fingers point. </summary>
        public Vector3 Over;
        public Quaternion Swing;

        /// <summary> How the bone the finger sits on is turned. </summary>
        public Quaternion Parent;

        /// <summary> The parts of the straight finger, joint to joint and the last out to the tip, and each bone's turn then. </summary>
        public PerJoint<Vector3> Parts;
        public PerJoint<Quaternion> Straight;

        /// <summary> Each bone as the animation has it against the bone before: its turn, and where it sits. </summary>
        public PerJoint<Quaternion> Animated;
        public PerJoint<Vector3> Sits;
    }

    /// <summary> A hand's five fingers at rest, thumb first. </summary>
    [InlineArray(5)]
    private struct HandRest
    {
        private FingerRest first;
    }

    /// <summary> A hand's five fingers at rest (see <see cref="FingerRest"/>) on the hand as it is shown now. </summary>
    private static bool RestOf(HandState hand, PoseEditor editor, out HandRest rest)
    {
        rest = default;
        if (!hand.HasPalm || !editor.TryGet(hand.End, out var wrist))
            return false;

        var turn = Quaternion.Normalize(wrist.Rot * Quaternion.Conjugate(hand.RestEnd.Rot));
        var palm = Vector3.Transform(hand.PalmModel, turn);
        var fingers = Vector3.Transform(hand.FingersModel, turn);
        fingers -= palm * (Vector3.Dot(fingers, palm) / MathF.Max(palm.LengthSquared(), 1e-12f));
        if (!float.IsFinite(palm.X + palm.Y + palm.Z + fingers.X + fingers.Y + fingers.Z) || palm.LengthSquared() < 1e-8f || fingers.LengthSquared() < 1e-8f)
            return false;

        var longest = 0f;
        for (var finger = HandState.Thumb; finger <= HandState.Little; finger++)
        {
            FingerAtRest(hand, editor, finger, Vector3.Normalize(palm), Vector3.Normalize(fingers), ref rest[finger]);
            rest[finger].Finger = finger;
            rest[finger].Takes = 0f;
            for (var k = 0; k < rest[finger].Joints; k++)
                rest[finger].Takes += rest[finger].Parts[k].Length();
            if (finger != HandState.Thumb)
                longest = MathF.Max(longest, rest[finger].Takes);
        }

        for (var finger = HandState.Thumb; finger <= HandState.Little; finger++)
            rest[finger].Takes = finger != HandState.Thumb && longest > 1e-6f ? Math.Clamp(rest[finger].Takes / longest, ShortFingerLeast, 1f) : 1f;
        ref var thumb = ref rest[HandState.Thumb];
        var (across, lies) = (Vector3.Normalize(fingers), thumb.Joints > 0 ? thumb.Parts[0] : default);
        var normal = Vector3.Normalize(palm);
        lies -= normal * Vector3.Dot(lies, normal);
        thumb.Over = Vector3.Normalize(Vector3.Cross(across, normal));
        thumb.Swing = lies.LengthSquared() > 1e-10f ? Quaternion.CreateFromAxisAngle(normal, HandShape.Signed(Vector3.Normalize(lies), across, normal)) : Quaternion.Identity;
        return true;
    }

    /// <summary> One finger at rest: see <see cref="FingerRest"/>. </summary>
    private static void FingerAtRest(HandState hand, PoseEditor editor, int finger, Vector3 palm, Vector3 fingers, ref FingerRest rest)
    {
        var joints = Math.Min(hand.FingerJoints[finger], HandGrip.Joints);
        var first = hand.Fingers[finger * 3];
        var sitsOn = editor.ParentOf(first);
        if (joints == 0 || !editor.TryGet(first, out var root) || !editor.TryGet(sitsOn, out var parent) || !editor.TryGetUnwritten(sitsOn, out var before))
            return;

        Span<Quaternion> own = stackalloc Quaternion[HandGrip.Joints];
        var known = true;
        for (var k = 0; k < joints; k++)
        {
            var bone = hand.Fingers[finger * 3 + k];
            if (!editor.TryGetUnwritten(bone, out var joint))
                return;

            var back = Quaternion.Conjugate(before.Rot);
            rest.Animated[k] = Quaternion.Normalize(back * joint.Rot);
            rest.Sits[k] = Vector3.Transform(joint.Pos - before.Pos, back);
            if (k > 0 && rest.Sits[k].LengthSquared() < 1e-10f)
                return;

            known = known && editor.TryGetRestTurn(bone, out own[k]) && (k == 0 || editor.ParentOf(bone) == hand.Fingers[finger * 3 + k - 1]);
            before = joint;
        }

        hand.FingersGuessed |= !known;
        var guess = Vector3.Normalize(Vector3.Cross(fingers, palm));
        var (turn, way, bend, bent) = (parent.Rot, fingers, 0f, 0f);
        for (var k = 0; k < joints; k++)
        {
            turn = Quaternion.Normalize(turn * (known ? own[k] : rest.Animated[k]));
            rest.Straight[k] = turn;
            if (known || finger == HandState.Thumb)
                continue;

            if (k + 1 < joints)
            {
                var part = Vector3.Normalize(Vector3.Transform(rest.Sits[k + 1], turn));
                bend = MathF.Atan2(Vector3.Dot(Vector3.Cross(way, part), guess), Vector3.Dot(way, part) - Vector3.Dot(way, guess) * Vector3.Dot(part, guess));
                way = part;
            }

            bent += bend;
            rest.Straight[k] = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(guess, -bent) * turn);
        }

        var along = Vector3.Zero;
        for (var k = 0; k < joints; k++)
        {
            rest.Parts[k] = k + 1 < joints ? Vector3.Transform(rest.Sits[k + 1], rest.Straight[k])
                : k > 0 ? rest.Parts[k - 1] * (joints == 2 ? 1f : 0.8f)
                : fingers * (0.8f * hand.PalmLength / MathF.Max(editor.WorldPerModel, 1e-4f));
            along += rest.Parts[k];
        }

        along -= palm * Vector3.Dot(along, palm);
        if (!(along.LengthSquared() > 1e-10f))
            return;

        along = Vector3.Normalize(along);
        if (finger != HandState.Thumb)
        {
            var together = Quaternion.CreateFromAxisAngle(palm, -(1f - HandShape.SpreadKept) * HandShape.Signed(fingers, along, palm));
            for (var k = 0; k < joints; k++)
                (rest.Parts[k], rest.Straight[k]) = (Vector3.Transform(rest.Parts[k], together), Quaternion.Normalize(together * rest.Straight[k]));
            along = Vector3.Transform(along, together);
        }

        (rest.Base, rest.Parent, rest.Hinge, rest.Joints) = (root.Pos, parent.Rot, Vector3.Normalize(Vector3.Cross(along, palm)), joints);
        rest.Away = finger == HandState.Thumb && !hand.ThumbLifts ? Vector3.Normalize(-palm * MathF.Sign(HandShape.Signed(fingers, along, palm)) - rest.Hinge) : -rest.Hinge;
    }

    /// <summary> Where a finger's joints and tip are with each joint bent <paramref name="grip"/> of the shape from straight. </summary>
    private static void FingerAt(in FingerRest rest, ReadOnlySpan<float> shape, float grip, float off, Span<Vector3> points)
    {
        points[0] = rest.Base;
        var (angle, away) = (0f, Quaternion.CreateFromAxisAngle(rest.Away, off));
        for (var k = 0; k < rest.Joints; k++)
        {
            angle += shape[Math.Min(k, shape.Length - 1)] * HandShape.BendOf(shape, rest.Finger, k) * grip * rest.Takes * DeformMath.RadiansPerDegree;
            points[k + 1] = points[k] + Vector3.Transform(rest.Parts[k], away * Quaternion.CreateFromAxisAngle(rest.Hinge, angle));
        }
    }

    /// <summary> How one part of a thumb is turned from straight: held off what is under it, or by <paramref name="share"/> closed over a shaft:
    /// swung across it, the first part standing up beside it and the others leaning over it. </summary>
    private static Quaternion ThumbTurn(in FingerRest rest, int k, float off, float share, float stand, float lean)
    {
        var away = Quaternion.CreateFromAxisAngle(rest.Away, off);
        if (!(share > 0f))
            return away;

        var angle = stand - (k == 0 ? 0f : lean * (k == 1 ? 1f : HandShape.ThumbTipMore));
        return Quaternion.Slerp(away, Quaternion.Normalize(Quaternion.CreateFromAxisAngle(rest.Over, angle) * rest.Swing), Math.Clamp(share, 0f, 1f));
    }

    /// <summary> Where a thumb's joints and tip are, turned so (see <see cref="ThumbTurn"/>). </summary>
    private static void ThumbAt(in FingerRest rest, float off, float share, float stand, float lean, Span<Vector3> points)
    {
        points[0] = rest.Base;
        for (var k = 0; k < rest.Joints; k++)
            points[k + 1] = points[k] + Vector3.Transform(rest.Parts[k], ThumbTurn(rest, k, off, share, stand, lean));
    }

    /// <summary> Whether a thumb closed over a shaft so keeps the middle and the far end of its parts from <paramref name="from"/> on a pad off the shaft. </summary>
    private static bool ThumbFits<TSurface>(in FingerRest thumb, in TSurface surface, float stand, float lean, int from, float pad)
        where TSurface : struct, IGripSurface
    {
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        ThumbAt(thumb, 0f, 1f, stand, lean, points);
        for (var k = from; k < thumb.Joints; k++)
        {
            if (surface.Distance(Vector3.Lerp(points[k], points[k + 1], 0.5f)) < pad || surface.Distance(points[k + 1]) < pad)
                return false;
        }

        return true;
    }

    /// <summary> How a thumb closes over a shaft: how far its first part has to stand up to clear it, and how far the others can lean over until they are on it. </summary>
    private static bool ThumbOver<TSurface>(HandState hand, PoseEditor editor, in FingerRest thumb, in TSurface surface, out float stand, out float lean)
        where TSurface : struct, IGripSurface
    {
        (stand, lean) = (HandShape.ThumbStandMost * DeformMath.RadiansPerDegree, 0f);
        var pad = PadOf(hand, editor) * ThumbPadMore;
        if (thumb.Joints < 2)
            return false;

        // Where even that does not clear the shaft it stands as far as a thumb goes: the search then ends there by itself.
        var (low, high) = (HandShape.ThumbStandLeast * DeformMath.RadiansPerDegree, stand);
        for (var halving = 0; halving < ThumbHalvings; halving++)
        {
            var middle = 0.5f * (low + high);
            if (ThumbFits(thumb, surface, middle, 0f, 0, pad))
                high = middle;
            else
                low = middle;
        }

        stand = high;
        (low, high) = (0f, HandShape.ThumbLeanMost * DeformMath.RadiansPerDegree);
        for (var halving = 0; halving < ThumbHalvings; halving++)
        {
            var middle = 0.5f * (low + high);
            if (ThumbFits(thumb, surface, stand, middle, 1, pad))
                low = middle;
            else
                high = middle;
        }

        lean = low;
        return true;
    }

    /// <summary> Where one finger's joints and tip are as the hand's fingers were last posed, the animation's share left out. </summary>
    private static int FingerShown(HandState hand, in FingerRest rest, int finger, Span<Vector3> points)
    {
        if (rest.Joints > 0 && finger == HandState.Thumb)
            ThumbAt(rest, hand.FingerOff.X, hand.ThumbGrip, hand.ThumbStand, hand.ThumbLean, points);
        else if (rest.Joints > 0)
            FingerAt(rest, hand.FingerProfile ?? HandShape.FullGrip, hand.FingerGrip + hand.FingerMore[finger], hand.FingerOff.Y, points);
        return rest.Joints;
    }

    /// <summary> Whether fingers closed by this much of a shape keep the middle and the far end of each part at least as far from what is under them as <paramref name="least"/> says. </summary>
    private static bool GripFits<TSurface>(ReadOnlySpan<FingerRest> rests, in TSurface surface, ReadOnlySpan<float> shape, float grip, float off, Span<float> least, bool measure = false)
        where TSurface : struct, IGripSurface
    {
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        for (var i = 0; i < rests.Length; i++)
        {
            FingerAt(rests[i], shape, grip, off, points);
            for (var k = 0; k < rests[i].Joints; k++)
            {
                var slot = (i * HandGrip.Joints + k) * 2;
                var middle = Vector3.Lerp(points[k], points[k + 1], 0.5f);
                if (measure)
                    (least[slot], least[slot + 1]) = (surface.Distance(middle), surface.Distance(points[k + 1]));
                else if (surface.Distance(points[k + 1]) < least[slot + 1] || surface.Distance(middle) < least[slot])
                    return false;
            }
        }

        return true;
    }

    /// <summary> How near a finger's bone may come to what is under it, in model lengths: its pad on it. </summary>
    private static float PadOf(HandState hand, PoseEditor editor) => HandGrip.PadShare * hand.PalmLength / MathF.Max(editor.WorldPerModel, 1e-4f);

    /// <summary> How far fingers can close in one grip, as a share of a shape and no more than <paramref name="most"/>. </summary>
    private static float GripRoom<TSurface>(HandState hand, PoseEditor editor, ReadOnlySpan<FingerRest> rests, in TSurface surface, ReadOnlySpan<float> shape, float most)
        where TSurface : struct, IGripSurface
    {
        if (!(most > 0f))
            return 0f;

        var nearest = PadOf(hand, editor);
        Span<float> slots = stackalloc float[HandGrip.Joints * 2];
        var room = most;
        for (var i = 0; i < rests.Length && room > 0f; i++)
        {
            // Clear by its whole pad it fits however it lies when open: only where not is that looked at, and what is nearer then may stay as near.
            var one = rests.Slice(i, 1);
            slots.Fill(nearest - 1e-4f);
            if (GripFits(one, surface, shape, room, 0f, slots))
                continue;

            slots.Fill(float.MaxValue);
            GripFits(one, surface, shape, 0f, 0f, slots, measure: true);
            for (var k = 0; k < slots.Length; k++)
                slots[k] = MathF.Min(nearest, slots[k]) - 1e-4f;
            if (GripFits(one, surface, shape, room, 0f, slots))
                continue;

            var (low, high) = (0f, room);
            for (var halving = 0; halving < 6; halving++)
            {
                var middle = 0.5f * (low + high);
                if (GripFits(one, surface, shape, middle, 0f, slots))
                    low = middle;
                else
                    high = middle;
            }

            room = low;
        }

        return room;
    }

    /// <summary> How far a thumb has to open from as the skeleton has it to stand off what is under it, in radians. </summary>
    private static float OffRoom<TSurface>(HandState hand, PoseEditor editor, ReadOnlySpan<FingerRest> rests, in TSurface surface, float most)
        where TSurface : struct, IGripSurface
    {
        Span<float> least = stackalloc float[rests.Length * HandGrip.Joints * 2];
        least.Fill(PadOf(hand, editor));
        if (GripFits(rests, surface, HandShape.FullGrip, 0f, 0f, least))
            return 0f;

        var (low, high) = (0f, most * DeformMath.RadiansPerDegree);
        for (var halving = 0; halving < 8; halving++)
        {
            var middle = 0.5f * (low + high);
            if (GripFits(rests, surface, HandShape.FullGrip, 0f, middle, least))
                high = middle;
            else
                low = middle;
        }

        return high;
    }

    /// <summary> A share of a grip on its way to <paramref name="wanted"/>: most of the way within <see cref="GripEase"/>. </summary>
    private static float GripToward(float now, float wanted, ref float speed, float dt, float ease = GripEase)
    {
        if (dt <= 0f || !float.IsFinite(wanted))
            return now;

        var (quicker, pace) = (GripEase / ease, GripEasePace * dt * (GripEase / ease));
        var aim = Math.Clamp((wanted - now) / ease, -GripOpens, GripCloses * quicker);
        speed += Math.Clamp(aim - speed, -pace, pace);
        var next = now + speed * dt;
        if ((wanted - now) * (wanted - next) <= 0f)
        {
            speed = 0f;
            return wanted;
        }

        return next;
    }

    /// <summary> A finger closing on a shaft: softly toward what there is room for, and back at once where the shaft under it got thicker. </summary>
    private static float CloseOn(float now, float wanted, float soon, bool atOnce) => atOnce && wanted < now ? wanted : now + (wanted - now) * soon;

    /// <summary> The one writer of fingers. </summary>
    private void PoseFingers(HandState hand, PoseEditor editor, in HandRest rest, float grip, float[] shape, float share, float dt, Vector2 off = default, float ease = GripEase, bool atOnce = false)
    {
        var was = hand.FingerOff;
        if (hand.FingerStep < stepCount - 1)
        {
            (hand.FingerShare, hand.FingerGrip, hand.FingerGripSpeed) = (0f, grip, 0f);
            (hand.FingerOff, was) = (off, off);
            (hand.ThumbGrip, hand.ThumbStand, hand.ThumbLean) = (ReferenceEquals(shape, HandShape.ShaftGrip) && hand.ShaftGripStep == stepCount ? hand.ThumbWanted : 0f, HandShape.ThumbStandMost * DeformMath.RadiansPerDegree, 0f);
            Array.Clear(hand.FingerMore);
            TakenFromThing(hand);
        }
        else if (hand.FingerStep < stepCount)
        {
            var shapeWas = hand.FingerProfile ?? shape;
            hand.FingerGrip = GripToward(hand.FingerGrip * shapeWas[1] / shape[1], grip, ref hand.FingerGripSpeed, dt, ease);
            for (var i = 0; i < 2; i++)
                hand.FingerOff[i] += (off[i] - hand.FingerOff[i]) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / (off[i] > hand.FingerOff[i] ? OffEase : GripEase)));

            // What only a hand round a shaft has: each finger closing on by itself, and the thumb over it. Off a shaft, or on its way
            // to one or from it where nothing was measured this frame, both go again.
            var round = ReferenceEquals(shape, HandShape.ShaftGrip) && hand.ShaftGripStep == stepCount;
            var soon = 1f - MathF.Exp(-MathF.Max(dt, 0f) / ThumbOverEase);
            // The thumb: stands up quickly where the shaft needs it, leans back quickly where it got thicker; all else softly.
            var thumbTo = round ? hand.ThumbWanted : 0f;
            hand.ThumbGrip = hand.FingerShare < 0.05f ? thumbTo : hand.ThumbGrip + (thumbTo - hand.ThumbGrip) * soon;
            if (round && hand.ThumbWanted > 0f)
            {
                var quick = 1f - MathF.Exp(-MathF.Max(dt, 0f) / ThumbClearEase);
                hand.ThumbStand += (hand.ThumbStandWanted - hand.ThumbStand) * (hand.ThumbStandWanted > hand.ThumbStand ? quick : soon);
                hand.ThumbLean += (hand.ThumbLeanWanted - hand.ThumbLean) * (hand.ThumbLeanWanted < hand.ThumbLean ? quick : soon);
            }

            for (var finger = HandState.Index; finger <= HandState.Little; finger++)
                hand.FingerMore[finger] = CloseOn(hand.FingerMore[finger], round ? hand.FingerClosed * MathF.Max(0f, hand.FingerRoom[finger] - hand.FingerGrip) : 0f, soon, round);
            if (!round && hand.ThumbGrip < 1e-3f)
                hand.ThumbGrip = 0f;
        }

        if (hand.FingerStep < stepCount)
        {
            TwoFrontNext(hand);
            (hand.TwoIn, hand.Tucked) = (TwoInNext(hand, dt), TuckedNext(hand, dt));
            FadeFromThing(hand, dt);
            var pace = FingerShareRate * MathF.Max(dt, 0f);
            hand.FingerShare = Math.Clamp(hand.FingerShare + Math.Clamp(Math.Clamp(share, 0f, 1f) - hand.FingerShare, -pace, pace), 0f, 1f);
            if (atOnce)
                hand.FingerOff = Vector2.Max(hand.FingerOff, Vector2.Min(off, was + new Vector2(OffFastest * DeformMath.RadiansPerDegree * MathF.Max(dt, 0f))));
            (hand.FingerAsked, hand.FingerOffAsked, hand.FingerProfile, hand.FingerStep) = (grip, off, shape, stepCount);
        }

        if (hand.FingersGuessed && !hand.FingersGuessNoted)
        {
            hand.FingersGuessNoted = true;
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\": the skeleton does not say how the fingers lie at rest; they are straightened from the animation's instead");
        }

        if (!(hand.FingerShare > 0f || hand.CarryFade > 0f) || !float.IsFinite(hand.FingerGrip + hand.FingerOff.X + hand.FingerOff.Y + hand.ThumbGrip + hand.ThumbStand + hand.ThumbLean))
            return;

        for (var finger = HandState.Thumb; finger <= HandState.Little; finger++)
        {
            ref readonly var one = ref rest[finger];
            var isThumb = finger == HandState.Thumb;
            var by = isThumb ? 0f : (hand.FingerGrip + hand.FingerMore[finger]) * one.Takes;
            var front = hand.TwoFront;
            var two = (front ? finger is HandState.Index or HandState.Middle : finger is HandState.Middle or HandState.Ring) ? hand.TwoIn : 0f;
            var twoShape = HandShape.TwoShape(front, one.Joints);
            var tuck = front && finger is HandState.Ring or HandState.Little ? hand.Tucked : 0f;
            var angle = 0f;
            var (posedBefore, shownBefore, at) = (one.Parent, one.Parent, one.Base);
            for (var k = 0; k < one.Joints; k++)
            {
                var bone = hand.Fingers[finger * 3 + k];
                if (!editor.TryGet(bone, out var now))
                    break;

                angle += (shape[Math.Min(k, shape.Length - 1)] * HandShape.BendOf(shape, finger, k) * by + twoShape[Math.Min(k, twoShape.Length - 1)] * two
                          + HandShape.Tucked[Math.Min(k, HandShape.Tucked.Length - 1)] * tuck) * DeformMath.RadiansPerDegree;
                var turned = isThumb ? ThumbTurn(one, k, hand.FingerOff.X, hand.ThumbGrip, hand.ThumbStand, hand.ThumbLean) : Quaternion.CreateFromAxisAngle(one.Hinge, angle);
                var posed = Quaternion.Normalize(turned * one.Straight[k]);
                var shown = Quaternion.Normalize(shownBefore * AsRoundThing(hand, finger * 3 + k, Quaternion.Slerp(one.Animated[k], Quaternion.Normalize(Quaternion.Conjugate(posedBefore) * posed), hand.FingerShare)));
                if (k > 0)
                    at += Vector3.Transform(one.Sits[k], shownBefore);

                editor.MoveSubtree(bone, now.Pos, at, Quaternion.Normalize(shown * Quaternion.Conjugate(now.Rot)), includeSelf: false, exclude: BoneRef.None);
                editor.Set(bone, new Xform(at, shown, now.Scale));
                (posedBefore, shownBefore) = (posed, shown);
            }
        }
    }

    /// <summary> Poses the fingers in one grip, every joint that share of the shape, with nothing under them to go by. </summary>
    private void PoseFingers(HandState hand, float grip, float[] shape, float share, float dt)
    {
        if (hand.Owner.Editor is { } editor && RestOf(hand, editor, out var rest))
            PoseFingers(hand, editor, rest, grip, shape, share, dt);
    }

    /// <summary> Poses the fingers of a hand on what is under it: closed as far as asked where there is room, less where they would go into it, flat where there is none. </summary>
    private void FingersOn<TSurface>(HandState hand, in TSurface surface, float grip, float[] shape, float share, float dt, bool shaft = false, bool measured = false, float slack = 0f)
        where TSurface : struct, IGripSurface
    {
        hand.ThumbLifts = !shaft;
        if (hand.Owner.Editor is not { } editor || !RestOf(hand, editor, out var rest))
            return;

        if (!shaft)
            KeepFingersLie(hand, editor, rest);
        ReadOnlySpan<FingerRest> all = rest;
        var four = all[HandState.Index..];
        var round = shaft && ReferenceEquals(shape, HandShape.ShaftGrip);
        var room = 0f;
        Span<float> single = stackalloc float[four.Length];
        if (round)
        {
            // Round a shaft each finger's own room is needed too: the four's is the least of those, so nothing is searched twice.
            room = Math.Clamp(grip, 0f, 1f);
            for (var i = 0; i < four.Length; i++)
                room = MathF.Min(room, single[i] = GripRoom(hand, editor, four.Slice(i, 1), surface, shape, Math.Clamp(grip, 0f, 1f)));
        }

        var off = new Vector2(ThumbOffShaft, 0f);
        if (!shaft)
        {
            // While the hand lies on real skin as it did, what that said of its fingers a moment ago still holds.
            var real = surface is GripSurface { Real: { On: true } body } && ReferenceEquals(hand.FingerProfile, shape) ? body : default;
            var (most, pad, at) = (Math.Clamp(grip, 0f, 1f), PadOf(hand, editor), all[HandState.Index].Base);
            var (palm, fingers) = (Vector3.Transform(hand.PalmModel, hand.AppliedTurn), Vector3.Transform(hand.FingersModel, hand.AppliedTurn));
            room = SaidAlready(ref hand.RoomSaid, real, most, at, palm, fingers, pad, dt) ? hand.RoomSaid.Value
                : Said(ref hand.RoomSaid, real, most, at, palm, fingers, pad, GripRoom(hand, editor, four, surface, shape, most));
            off.X = SaidAlready(ref hand.OffSaid, real, 0f, at, palm, fingers, pad, dt) ? hand.OffSaid.Value
                : Said(ref hand.OffSaid, real, 0f, at, palm, fingers, pad, OffRoom(hand, editor, all[..1], surface, ThumbOffMost));
        }

        if (shaft && hand.FingerStep >= stepCount - 1 && ReferenceEquals(hand.FingerProfile, shape) && hand.FingerGrip > room)
            (hand.FingerGrip, hand.FingerGripSpeed) = (room, 0f);

        if (round)
        {
            // Once the four have closed: each closes on until it is on the shaft itself, and the thumb, standing up until then to let the shaft in,
            // closes over it from its own side.
            var closed = room > 1e-3f && hand.FingerStep >= stepCount - 1 ? DeformMath.SmoothStep(0.45f, 0.65f, hand.FingerGrip / room) : 0f;
            // A hand that lets go opens them again before it leaves: a thumb hooked over would go through the shaft.
            closed *= DeformMath.SmoothStep(0.5f, 0.95f, grip);
            (hand.FingerClosed, hand.ShaftGripStep) = (closed, stepCount);
            var loose = 1f - Math.Clamp(slack, 0f, 0.3f);
            for (var i = 0; i < four.Length; i++)
                hand.FingerRoom[HandState.Index + i] = single[i] * loose;

            var upright = HandShape.ThumbStandMost * DeformMath.RadiansPerDegree;
            hand.ThumbWanted = ThumbOver(hand, editor, all[0], surface, out var stand, out var lean) ? 1f : 0f;
            (hand.ThumbStandWanted, hand.ThumbLeanWanted) = (upright + (stand - upright) * closed, lean * closed);
        }

        PoseFingers(hand, editor, rest, shaft ? MathF.Min(KeptGrip(hand, room, dt, grip < 1f ? 0f : ShaftGripWaits), room) * (1f - Math.Clamp(slack, 0f, 0.3f)) : room, shape, share, dt, off, shaft ? ShaftGripEase : GripEase, atOnce: measured && off.X > 0f);
    }

    /// <summary> How far a thumb stands off while what is under it moves: further at once, and back only once it has needed clearly less for a while, so it does not rock with it. </summary>
    private float KeptOff(HandState hand, float off, float dt)
    {
        var kept = hand.FingerStep >= stepCount - 1 && hand.Weight >= 1f ? hand.FingerOffAsked.X : 0f;
        hand.ThumbLessFor = off < kept - ThumbKeeps ? hand.ThumbLessFor + dt : 0f;
        return off < kept && hand.ThumbLessFor < GripWaits ? kept : off;
    }

    /// <summary> Poses the fingers as they were last asked to be, closed no further than <paramref name="most"/> and the thumb opened by <paramref name="thumbOff"/> radians at the least. </summary>
    private void KeepFingers(HandState hand, float most, float[] shape, float share, float dt, float thumbOff = 0f)
    {
        var continued = hand.FingerStep >= stepCount - 1;
        var off = continued ? hand.FingerOffAsked : default;
        if (hand.Owner.Editor is { } editor && RestOf(hand, editor, out var rest))
            PoseFingers(hand, editor, rest, continued ? MathF.Min(most, hand.FingerAsked) : 0f, shape, share, dt, off with { X = MathF.Max(thumbOff, off.X) });
    }

    /// <summary> The fingers of hands that hold each other palm to palm, once every arm has been written this frame: one clean clasp (see <see cref="ClaspFingers"/>). </summary>
    private bool FinishFingers(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                if (hand.Clasp > 0f && hand.Holding && hand.Partner is { Holding: true, Clasp: > 0f } partner && hand.Id < partner.Id)
                    ClaspFingers(hand, partner, dt);
            }
        }

        var back = false;
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                GoOn(hand);
                if (hand.FingerStep == stepCount - 1 && hand.FingerShare > 0f && hand.Found && member.Ready && hand.FingerProfile is { } shape
                    && member.Editor is { } editor && RestOf(hand, editor, out var rest))
                    PoseFingers(hand, editor, rest, hand.FingerAsked, shape, 0f, dt, hand.FingerOffAsked);
                back |= hand.FingerStep == stepCount && hand.FingerShare > 0f && hand.Weight <= 0f;
            }
        }

        return back;
    }

    /// <summary> The fingers of two hands that hold each other: each hand's four fingers in one grip. </summary>
    private void ClaspFingers(HandState first, HandState second, float dt)
    {
        (first.ThumbLifts, second.ThumbLifts) = (false, false);
        if (first.Owner.Editor is not { } one || second.Owner.Editor is not { } two || !RestOf(first, one, out var restOne) || !RestOf(second, two, out var restTwo)
            || !PalmOf(first, one, restOne, two, out var palmOne) || !PalmOf(second, two, restTwo, one, out var palmTwo))
            return;

        var (gripOne, gripTwo) = (ClaspGrip(first, one, restOne, palmTwo, dt), ClaspGrip(second, two, restTwo, palmOne, dt));
        AddFingers(ref palmOne, restOne, HandState.Index, gripOne, 0f, one, two);
        AddFingers(ref palmTwo, restTwo, HandState.Index, gripTwo, 0f, two, one);
        var off = Clasp(first, one, restOne, gripOne, palmTwo, dt);
        AddFingers(ref palmOne, restOne, HandState.Thumb, 0f, off, one, two);
        Clasp(second, two, restTwo, gripTwo, palmOne, dt);
    }

    /// <summary> How far closed the setting asks a held hand's fingers to be, the hold's own weight left out: that fades the grip in and out. </summary>
    private static float ClaspAsked(HandState hand) => hand.Weight > 1e-4f ? Math.Clamp(hand.Clasp / MathF.Min(hand.Weight, 1f), 0f, 1f) : 0f;

    /// <summary> The grip of one hand of <see cref="ClaspFingers"/> on the other hand's palm. </summary>
    private float ClaspGrip(HandState hand, PoseEditor editor, in HandRest rest, in HandSurface held, float dt)
    {
        ReadOnlySpan<FingerRest> all = rest;
        return KeptGrip(hand, GripRoom(hand, editor, all[HandState.Index..], held, HandShape.HoldGripDegrees, ClaspAsked(hand)), dt);
    }

    /// <summary> Poses one hand of <see cref="ClaspFingers"/> in its grip, the thumb onto the other hand as <paramref name="held"/> has it. </summary>
    private float Clasp(HandState hand, PoseEditor editor, in HandRest rest, float grip, in HandSurface held, float dt)
    {
        var off = KeptOff(hand, OffRoom(hand, editor, new ReadOnlySpan<FingerRest>(in rest[HandState.Thumb]), held, ThumbOffMost), dt);
        PoseFingers(hand, editor, rest, grip, HandShape.HoldGripDegrees, MathF.Min(hand.Weight, 1f), dt, new Vector2(off, 0f));
        return hand.FingerOff.X;
    }

    /// <summary> The grip a held hand keeps while the other sways under it: it opens at once where it would go well into the other hand. </summary>
    private float KeptGrip(HandState hand, float room, float dt, float waits = GripWaits)
    {
        var way = room < hand.GripKept - GripSlack ? -1 : room > hand.GripKept + GripKeeps ? 1 : 0;
        if (hand.ClaspStep < stepCount - 1 || hand.Weight < 1f || !(waits > 0f) || room < hand.GripKept - GripOpensAtOnce)
        {
            (hand.GripKept, hand.GripOffFor) = (room, 0f);
        }
        else if (way == 0)
        {
            hand.GripOffFor = 0f;
        }
        else
        {
            if (hand.GripOffFor == 0f || hand.GripOffFor > 0f != way > 0)
                (hand.GripOffFor, hand.GripLeast) = (0f, room);
            hand.GripLeast = MathF.Min(hand.GripLeast, room);
            hand.GripOffFor += way * dt;
            if (hand.GripOffFor <= -GripOpensAfter || hand.GripOffFor >= waits)
                (hand.GripKept, hand.GripOffFor) = (way < 0 ? room : hand.GripLeast, 0f);
        }

        hand.ClaspStep = stepCount;
        return hand.GripKept;
    }

    /// <summary> A held hand as a surface for the fingers of the hand that holds it, in that hand's body's model space. </summary>
    private static bool PalmOf(HandState held, PoseEditor heldEditor, in HandRest rest, PoseEditor editor, out HandSurface surface)
    {
        surface = default;
        if (!heldEditor.TryGet(held.End, out var wrist) || rest[HandState.Index].Joints == 0 || rest[HandState.Little].Joints == 0)
            return false;

        var perWorld = held.PalmLength / MathF.Max(editor.WorldPerModel, 1e-4f);
        surface = HandSurface.Of(editor.ToModel(heldEditor.ToWorld(wrist.Pos)), editor.ToModel(heldEditor.ToWorld(rest[HandState.Index].Base)),
            editor.ToModel(heldEditor.ToWorld(rest[HandState.Little].Base)), HandShape.HalfThickness * perWorld, HandGrip.PadShare * perWorld);
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        for (var finger = HandState.Index; finger <= HandState.Little; finger++)
        {
            if (FingerShown(held, rest[finger], finger, points) > 0)
                surface.Add(editor.ToModel(heldEditor.ToWorld(points[0])), editor.ToModel(heldEditor.ToWorld(points[1])));
        }

        return true;
    }

    /// <summary> Adds to a held hand's surface (see <see cref="PalmOf"/>) what the other hand's thumb has to keep off. </summary>
    private static void AddFingers(ref HandSurface surface, in HandRest rest, int from, float grip, float off, PoseEditor heldEditor, PoseEditor editor)
    {
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        for (var finger = from; finger <= (from == HandState.Thumb ? HandState.Thumb : HandState.Little); finger++)
        {
            FingerAt(rest[finger], HandShape.HoldGripDegrees, grip, off, points);
            for (var k = from == HandState.Thumb ? 0 : 1; k < rest[finger].Joints; k++)
                surface.Add(editor.ToModel(heldEditor.ToWorld(points[k])), editor.ToModel(heldEditor.ToWorld(points[k + 1])));
        }
    }

    /// <summary> Slides one character toward its nearest partner and back, along the line between plug base and socket. </summary>
    private bool ApplyTestMotion(List<Member> members, Member mover, in TestMotion test, float dt)
    {
        if (!mover.Ready)
        {
            TestStatus = $"{mover.Label} is not here";
            return false;
        }

        var found = false;
        var nearest = float.MaxValue;
        Vector3 from = default, to = default;
        foreach (var plugOwner in members)
        {
            if (!plugOwner.Ready)
                continue;

            foreach (var plug in plugOwner.Plugs)
            {
                if (!plug.Found)
                    continue;

                var baseWorld = plugOwner.Editor!.ToWorld(plug.Rest[0].Pos);
                foreach (var socketOwner in members)
                {
                    if (ReferenceEquals(socketOwner, plugOwner) || !socketOwner.Ready)
                        continue;
                    if (!ReferenceEquals(plugOwner, mover) && !ReferenceEquals(socketOwner, mover))
                        continue;

                    foreach (var socket in socketOwner.Sockets)
                    {
                        if (!socket.Found)
                            continue;

                        var distance = Vector3.Distance(baseWorld, socket.WorldPos);
                        if (distance >= nearest)
                            continue;

                        nearest = distance;
                        found = true;
                        var moverHasPlug = ReferenceEquals(plugOwner, mover);
                        from = moverHasPlug ? baseWorld : socket.WorldPos;
                        to = moverHasPlug ? socket.WorldPos : baseWorld;
                    }
                }
            }
        }

        if (!found || nearest < 1e-4f)
        {
            TestStatus = "needs a plug on one character and a socket on another";
            return false;
        }

        var editor = mover.Editor!;
        var boneName = string.IsNullOrWhiteSpace(test.Bone) ? "n_hara" : test.Bone.Trim();
        var bone = editor.Find(boneName);
        if (!bone.Valid || !editor.TryGet(bone, out var before))
        {
            TestStatus = $"bone {boneName} not found on {mover.Label}";
            return false;
        }

        testPhase += dt / MathF.Max(test.Period, 0.2f);
        testPhase -= Math.Floor(testPhase);

        var travel = 0.5f * (1f - MathF.Cos((float)(testPhase * 2.0 * Math.PI)));
        var metres = test.Amplitude * travel * testWeight;
        var offsetWorld = Vector3.Normalize(to - from) * metres;
        var offsetModel = editor.DirectionToModel(offsetWorld) / MathF.Max(editor.WorldPerModel, 1e-4f);

        editor.MoveSubtree(bone, before.Pos, before.Pos + offsetModel, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        TestStatus = $"moving {mover.Label}: {metres * 100f:F1} cm";
        return true;
    }
}
