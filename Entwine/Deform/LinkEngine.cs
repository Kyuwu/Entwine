using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> One plug on one character: what is set up, what was found this frame, and what it is doing. </summary>
internal sealed partial class PlugState
{
    public readonly Member Owner;
    public PlugSetup Setup;
    public readonly PlugSolver Solver = new();

    /// <summary> Whether the log was last told this plug's body shows no erect penis (LinkEngine.Undrawn). </summary>
    public bool UndrawnSaid;

    /// <summary> Those the log was told this plug takes no socket of because of "Who can link with me", by label: once each. </summary>
    public readonly HashSet<string> NotLinkedSaid = new(StringComparer.Ordinal);

    /// <summary> How long, in seconds, its body has been measured to show no erect penis while it was in a socket (see LinkEngine.HiddenGrace). </summary>
    public float HiddenFor;

    // This frame's unbent chain.
    public readonly BoneRef[] Chain = new BoneRef[PlugSolver.MaxBones];
    public readonly Xform[] Rest = new Xform[PlugSolver.MaxBones];
    public int Count;
    public bool Found;
    public string Problem = string.Empty;

    /// <summary> The body does not have the chain's first bone: the plug is not on this body at all, which is no fault. </summary>
    public bool NotOnBody;

    /// <summary> Not found because none of it is there this frame: its body is not drawn, or its part of the body has no pose or no first bone just now (being made anew, say). A chain cut short is not that. </summary>
    public bool Missing;

    private string bonesText = "\0";
    public string[] Names = [];

    // Carried from frame to frame.
    public SocketState? Target;

    /// <summary>
    /// Sockets that came into reach, each with how long it has been in reach so far and how long it has been out of
    /// reach since, in seconds: one is only taken once it has been in reach long enough, and a moment out of reach,
    /// or another socket in reach for a moment, does not start that over (see <see cref="LinkEngine.CandidateGapMost"/>):
    /// a thrust takes a socket out of reach a few times a second. <see cref="Candidate"/> is the one about to be
    /// taken: in reach this frame, or the one in reach for longest.
    /// </summary>
    public readonly (SocketState Socket, float For, float Gap)[] Waits = new (SocketState, float, float)[4];
    public int WaitCount;
    public SocketState? Candidate;
    public float Weight, WeightVelocity;
    public Vector3 SpringPos, SpringVel;
    public bool SpringValid;
    public float InsideMemory;

    /// <summary> How long its socket has been out of reach on end while still there, in seconds: it lets go only after <see cref="LinkEngine.LeaveAfter"/>. </summary>
    public float AwayFor;

    /// <summary>
    /// This frame one of the two, it or its socket, is not drawn (its body is being made anew), and it keeps its
    /// socket meanwhile, as it was; for how long so far, in seconds (see <see cref="LinkEngine.PlugAwayGrace"/>).
    /// </summary>
    public bool Unseen;
    public float UnseenFor;

    /// <summary> The socket it let go of last, and how long ago, in seconds: that one it takes again at once for a while (see <see cref="LinkEngine.RetakeWithin"/>). </summary>
    public SocketState? LastTarget;
    public float SinceLetGo = float.MaxValue;

    /// <summary> The way on inside its socket's body, in this plug's own character's space: filled anew for every solve. </summary>
    public readonly Vector3[] Channel = new Vector3[SocketState.MaxChannel];

    // For the window and the overlay. Lengths in world metres.
    public bool Solved;
    public float Length, Distance, Depth, DepthFraction, Stretch, Engage;
    public bool BendLimited;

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

    // A problem is set again every frame for as long as it lasts; its words are only put together again when it
    // is about other bones.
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

    // This frame.
    public bool Found;
    public string Problem = string.Empty;

    /// <summary> The body does not have the spot's bones: the spot is not on this body at all, which is no fault. </summary>
    public bool NotOnBody;

    /// <summary> The point on the skin, and the way the skin faces there, in the world. </summary>
    public Vector3 WorldPos, WorldOut;

    /// <summary> Where the spot sits inside the body before it goes out to the skin, in the world. </summary>
    public Vector3 AnchorWorld;

    /// <summary> For a spot on a limb: the way the limb runs, in the world, as a unit. Zero for one by a single bone. </summary>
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

    // This frame.
    public bool Found;
    public string Problem = string.Empty;

    /// <summary> The body does not have the socket's bone: the socket is not on this body at all, which is no fault. </summary>
    public bool NotOnBody;
    public BoneRef Bone;
    public Xform Rest;

    /// <summary> The spot plugs aim for: the bone, moved by the setup's offset. </summary>
    public Vector3 WorldPos;

    /// <summary> The bone itself, which is where the spot is without an offset. </summary>
    public Vector3 BoneWorld;
    public Vector3 WorldIntoBody;
    public bool HasIntoBody;
    public Quaternion WorldRot = Quaternion.Identity;

    /// <summary>
    /// The way on inside the body from this socket, as points in the world: the bones it hangs on, then the body's
    /// own middle line away from it (up the spine from below, down the neck and spine from the mouth). What goes in
    /// keeps to it, so it stays in the body instead of coming out through the other side.
    /// </summary>
    public const int MaxChannel = 12;
    public readonly Vector3[] ChannelWorld = new Vector3[MaxChannel];
    public int ChannelCount;

    /// <summary> How tight a chain may turn inside this body near this socket, in metres: wide in the trunk, tighter in the head. 0 when the body has no middle line to tell by. </summary>
    public float ChannelRadius;

    /// <summary> 0 to 1: how far in the deepest plug is, already faded by that plug's strength. </summary>
    public float Amount;
    public float Girth = 1f;
    public PlugState? Occupant;

    // Carried from frame to frame.
    public float Weight, WeightVelocity;

    /// <summary>
    /// Not found this frame, but found a moment ago (its body is being made anew, say): where it was, which way into
    /// the body and the way on inside are kept as they were last seen, for a plug that keeps it meanwhile; and for how
    /// long so far, in seconds.
    /// </summary>
    public bool Kept;
    public float UnseenFor;

    public SocketState(Member owner, SocketSetup setup)
    {
        Owner = owner;
        Setup = setup;
    }
}

/// <summary>
/// What a hand can be taken for besides hanging where the animation has it. A hand does one thing at a time, and
/// when two of these want the same hand, the one earlier in this list gets it: this order is the only thing that
/// decides it (<see cref="LinkEngine.MayTake"/> applies it, the window numbers its rows by it).
/// </summary>
internal enum HandUse
{
    /// <summary> Nothing has the hand: it hangs as the animation has it. </summary>
    None = 0,

    /// <summary> Holding or petting, because its player does so this moment. It takes the hand at once, and gives it back after. </summary>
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

/// <summary> One arm on one character whose hand can hold another character's hand. </summary>
internal sealed partial class HandState
{
    public readonly Member Owner;
    public HandSetup Setup;

    // This frame's arm as the animation left it.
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

    /// <summary> Where that point sits in the hand, counted from the wrist along the hand bone's own axes. It turns with the hand. </summary>
    public Vector3 GripInHand;

    /// <summary> Last frame the elbow was turned round to keep the arm out of a breast; and while no side kept it out, how many frames it waits before it looks all round again. </summary>
    public bool ArmSteered;
    public int SteerWait;

    /// <summary> Where the wrist was to go, from the shoulder, model space, when the steering round breasts last looked, and the step that was (see LinkEngine.SteerRound). </summary>
    public Vector3 SteerTarget;
    public long SteerTargetStep = -10;

    /// <summary> How far an act's hand is pushed out round large breasts on its way, model space, and the step that was (see LinkEngine.UpdateAct). </summary>
    public Vector3 WayPush;
    public long WayPushStep = -10;

    /// <summary> A hand resting on a chest's measured outer skin: how far each finger joint is opened to keep out of it (see LinkEngine.FingersOffSkin), and whether that was worked out a moment ago. </summary>
    public readonly float[] SkinWrap = new float[HandGrip.Slots];
    public bool SkinWrapSet;

    /// <summary>
    /// The same three on the hand as it is shown this frame: where the animation left it while it is free, where
    /// the hold has put it while it holds. What is drawn on the body goes by these.
    /// </summary>
    public Vector3 ShownGripWorld, ShownGripBaseWorld;
    public Quaternion ShownWristRot = Quaternion.Identity;

    // The game's own hands also have a palm side and fingers. Finger order: thumb, index, middle, ring, little.
    public const int Thumb = 0, Index = 1, Middle = 2, Ring = 3, Little = 4;

    /// <summary> True when the palm's direction could be read this frame. </summary>
    public bool HasPalm;

    /// <summary> Unit direction the palm faces as the animation left it, in model space and in the world. </summary>
    public Vector3 PalmModel, PalmWorld;

    /// <summary> Unit direction from the wrist to the middle finger's base, in model space. </summary>
    public Vector3 FingersModel;

    /// <summary> Unit direction of the forearm, elbow to wrist, in the world. </summary>
    public Vector3 ForearmWorld;

    /// <summary> Wrist to the middle finger's base, in world metres: the hand's size. </summary>
    public float PalmLength;

    /// <summary> Up to three joints for each of the five fingers, base joint first, and how many each has. </summary>
    public readonly BoneRef[] Fingers = new BoneRef[15];
    public readonly int[] FingerJoints = new int[5];

    /// <summary> The forearm's twist bone near the wrist, if the body has one. </summary>
    public BoneRef Twist;

    /// <summary> How the hand was turned this frame, for the fingers to work from. </summary>
    public Quaternion AppliedTurn = Quaternion.Identity;

    /// <summary>
    /// How far the base of the thumb stands out beyond the palm's skin, in world metres: two palms held together leave
    /// that much room between them, so neither thumb's base ends up inside the other hand.
    /// </summary>
    public float Thenar;

    /// <summary>
    /// The hand holds another palm to palm this frame, and its fingers close onto that hand once both arms are where
    /// they go (LinkEngine.CloseHeldFingers): how much of that shows, 0 to 1. Zero for any other hold.
    /// </summary>
    public float Clasp;

    /// <summary> How far each joint of the hand is closed onto the other hand, eased from frame to frame (see HandGrip.Wrap), how far it was found to go, how fast it moves, and the step that was for. </summary>
    public readonly float[] ClaspWrap = new float[HandGrip.Slots], ClaspFound = new float[HandGrip.Slots], ClaspSpeed = new float[HandGrip.Slots];

    /// <summary> How much of the holding grip each of the four fingers shows, index first, 0 flat to 1 all of it: one shape for all, eased from frame to frame (see LinkEngine.ClaspFingers). </summary>
    public readonly float[] GripNow = new float[4];

    /// <summary> How much of the grip each finger's hold settled on, which <see cref="GripNow"/> goes to; and for how long the room has been well over it. </summary>
    public readonly float[] GripTarget = new float[4], GripOffFor = new float[4];

    /// <summary> How far the fingers have gone over from the animation's to the grip's shape, eased toward the hold's weight. </summary>
    public float GripShare;

    /// <summary> How fast each finger's <see cref="GripNow"/> changes, as a share of the grip a second, kept from frame to frame. </summary>
    public readonly float[] GripSpeed = new float[4];
    public long ClaspStep = -10;

    /// <summary> <see cref="ClaspWrap"/> as it was last shown: evened out between neighbouring fingers (see LinkEngine.EvenFingers). </summary>
    public readonly float[] ClaspShown = new float[HandGrip.Slots];

    /// <summary> Where each joint was last found to close to, before a firm hold kept it where it was: where the next look starts from (see LinkEngine.ClaspFingers). </summary>
    public readonly float[] ClaspHint = new float[HandGrip.Slots];

    /// <summary>
    /// The fingers of a firm hold keep to where they closed (see LinkEngine.ClaspLooks): set once the hold has been firm
    /// for a moment, until it loosens. Meanwhile where they close to is only looked for again once the other hand has
    /// clearly moved against this one: from where its palm's middle was, in this hand bone's own axes (world metres),
    /// and how it was turned against this hand, when it was last looked for.
    /// </summary>
    public bool ClaspKept;
    public Vector3 ClaspAt;
    public Quaternion ClaspTurn = Quaternion.Identity;

    /// <summary> How long the hold has been firm, how long ago its fingers last looked for where to close, in seconds; and how much further than usual the other hand has to move before they look again (1 or more: a hold that keeps being moved about keeps its fingers still). </summary>
    public float ClaspFirmFor, ClaspSince, ClaspLoose = 1f;

    /// <summary> Scratch for this frame: 0 the fingers keep to where they closed, 1 they look for it as a hold coming together does, 2 they look for it now. </summary>
    public int ClaspLook = 1;

    /// <summary>
    /// Since its fingers last looked: one of them had to open as the other hand came into it; the two hands have moved
    /// against each other further than they look again for at rest; and for how long they have lain still, in seconds, with where the other hand
    /// was and how it was turned as that began (as <see cref="ClaspAt"/> and <see cref="ClaspTurn"/>). The last three are kept on the first hand of the pair.
    /// </summary>
    public bool ClaspOpened, ClaspShifted;
    public float ClaspStillFor;
    public Vector3 ClaspStillAt;
    public Quaternion ClaspStillTurn = Quaternion.Identity;

    // The arrangement of a held pair, kept on the hand with the lower Id: from this palm to the other, and
    // which way this hand's and the other hand's fingers point. World directions.
    public Vector3 Contact, ContactFingers, ContactFingersOther;
    public HandState? ContactWith;
    public long ContactStep = -10;

    // The wrist of a held hand as it was shown last frame: how the hand bone was turned against the forearm
    // bone. And the whole turn the hold asks of the wrist, counted from where the animation has it, which may
    // go the long way round. Only an unbroken run of frames counts as history.
    public Quaternion WristJoint = Quaternion.Identity, WristOff = Quaternion.Identity;
    public long WristStep = -10;

    /// <summary> A hand on skin, as the arm last had it (see LinkEngine.SkinLie): the palm and fingers, model space, how far its grip point was lifted off the skin, in the world, how far its forearm was rolled for it, in radians, and the step that was. </summary>
    public Vector3 LiePalm, LieFingers;
    public float LieLift, LieForearm, LieForearmShown, LieRoll;
    public long LieStep = -10;

    /// <summary> How fast a wrist on skin turns just now (see HandShape.Spring): an axis as long as the speed in radians a second, in the forearm's space. </summary>
    public Vector3 WristSpin;

    /// <summary>
    /// A hand holding a hand, as the arm last had it: how far its forearm takes the hand's roll round it (see
    /// LinkEngine.HeldForearmTakes), with the hold fully on and as shown, in radians, and the step that was.
    /// </summary>
    public float HeldForearm, HeldForearmShown;
    public long HeldForearmStep = -10;

    /// <summary> How far the forearm's twist bone was turned along with the held hand last frame, in radians. </summary>
    public float WristTwist;

    /// <summary>
    /// How far round its forearm the hold has the hand from where the animation has it, as <see cref="WristOff"/> goes,
    /// counted on through half a turn, in radians. A wrist only goes so far round, either way.
    /// </summary>
    public float WristRoll;

    /// <summary>
    /// How far round its own length the forearm is from where the animation has it, against the upper arm, counted on
    /// through half a turn, in radians: kept within <see cref="ForearmRollMost"/>. Goes with <see cref="ArmStep"/>.
    /// </summary>
    public float ForearmRoll;

    // The upper arm and forearm as they were first seen, and the forearm's direction then, in model space: the
    // forearm's roll is counted against the upper arm from there. Any pose of the arm will do: the count only loses
    // its way where the forearm points straight back the way it pointed then, against the upper arm.
    public Quaternion MadeUpper, MadeLower;
    public Vector3 MadeAlong;
    public bool Made;

    /// <summary>
    /// How far a free hand is kept from where the animation has it, so it does not hang inside another body's hand, in
    /// its own body's model space (see LinkEngine.KeepClear). Zero most of the time. And how much of it showed last
    /// frame: all of it on a free hand, what the hold, touch or hug had not yet taken on one that is held.
    /// </summary>
    public Vector3 Clear, ClearShown;

    /// <summary>
    /// How far the place where this hand and the hand it holds meet is moved aside, in world metres, so their hold does
    /// not sit in another pair's (see LinkEngine.KeepClear): the same on both hands of the pair. And how much of it
    /// showed on this hand last frame.
    /// </summary>
    public Vector3 MeetAside, MeetAsideShown;

    /// <summary> How much the hand's own animation moves its arm about, in degrees a second, with the forearm's and the palm's directions (model space) and the step that goes with (see LinkEngine.Restless). </summary>
    public float Restless;
    public Vector3 RestlessForearm, RestlessPalm;
    public long RestlessStep = -10;

    /// <summary>
    /// How far round the line from its shoulder to its wrist a held arm's elbow was swung last frame, in radians, so the
    /// upper arm takes a share of the hand's roll (see LinkEngine.ShoulderFrom). Goes with <see cref="ArmStep"/>.
    /// </summary>
    public float ShoulderRoll;

    // The arm of a holding hand as it was written last frame, in model space: which side of the shoulder-to-wrist
    // line the elbow was on, and how the upper arm and forearm bones were turned. An arm goes on from there.
    public Vector3 ArmSide;
    public Quaternion ArmUpper = Quaternion.Identity, ArmLower = Quaternion.Identity;

    /// <summary> How far the hold turned the upper arm from where the animation has it last frame, in degrees. </summary>
    public float Swing;
    public long ArmStep = -10;

    // Bone names that follow from the hand bone's name, worked out once.
    private string namedFor = "\0";
    public bool Standard, IsRight;
    public readonly string[] FingerNames = new string[15];
    public string TwistName = string.Empty;

    private static int nextId;

    /// <summary> Tells the two hands of a pair apart the same way every frame. </summary>
    public readonly int Id = System.Threading.Interlocked.Increment(ref nextId);

    /// <summary> The game names a hand j_te_r or j_te_l, and its fingers and twist bone after it. </summary>
    public void PrepareNames()
    {
        var end = Setup.End ?? string.Empty;
        if (end == namedFor)
            return;

        namedFor = end;
        Standard = end is "j_te_r" or "j_te_l";
        if (!Standard)
            return;

        var side = end[^2..];
        IsRight = side == "_r";
        string[] stems = ["oya", "hito", "naka", "kusu", "ko"];
        for (var finger = 0; finger < 5; finger++)
        {
            FingerNames[finger * 3] = $"j_{stems[finger]}_a{side}";
            FingerNames[finger * 3 + 1] = $"j_{stems[finger]}_b{side}";
            FingerNames[finger * 3 + 2] = $"iv_{stems[finger]}_c{side}";
        }

        TwistName = "n_hte" + side;
    }

    // As for plugs: "bone not found" is only put into words again when it is about another bone.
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

    /// <summary> Where the arm starts, and how far from there the grip point can get with the arm straight. World metres. </summary>
    public Vector3 ShoulderWorld;
    public float ReachWorld;

    /// <summary> Scratch for this frame's pairing: the hand this one should be holding. </summary>
    public HandState? Wanted;

    // Carried from frame to frame.
    public HandState? Partner;

    /// <summary>
    /// The hand this one held last, and how long ago, in seconds, it last wanted to go on holding it: a hand that holds
    /// one, or let go of one a moment ago, goes over to another only once that one has been clearly better for a moment
    /// (see LinkEngine.SwitchAfter).
    /// </summary>
    public HandState? HeldLast;
    public float SinceHeld = float.MaxValue;

    /// <summary> Scratch for this frame's pairing: how its hold scores, when the hold is still to be had this frame (then <see cref="HoldStep"/> is this frame's). </summary>
    public float HoldScore;
    public long HoldStep = -10;

    /// <summary>
    /// How far this hand's body has turned in the quick turn it is making, in radians, either way (zero while it walks
    /// straight on or round a bend); how long ago it last turned quickly, in seconds; and the way it faced last frame,
    /// with the step that was (see LinkEngine.MeasureTurn).
    /// </summary>
    public float QuickTurn, QuickQuiet;
    public Vector3 LastFront;
    public long LastFrontStep = -10;

    /// <summary> The spot this hand is to rest on this frame, and the one it rests on, when it touches instead of holding. </summary>
    public SpotState? WantedSpot, Spot;

    /// <summary>
    /// The spot it rests on is one the user put it on: so while it comes off that place to go to another the user
    /// chose, it is still a placed hand, not one reaching out on its own.
    /// </summary>
    public bool SpotPinned;

    /// <summary> The hand was round somebody in a hug last frame. </summary>
    public bool Hugging;

    /// <summary>
    /// Where the arm in a hug went last, in the world: the point on the other's back, and which way the palm and the
    /// fingers went. While the other is not drawn for a moment the arm stays there instead of dropping.
    /// </summary>
    public Vector3 HugTarget, HugPalm, HugFingers;
    public bool HugTargetValid;

    /// <summary>
    /// The other is drawn again after a moment away, and its back is not quite where the arm waited (it comes back
    /// without its lean, or somewhere else): 1 while the arm goes over from where it waited, falling to 0 as it gets
    /// there, at an arm's own pace (see LinkEngine.CatchUp).
    /// </summary>
    public float HugCatchUp;

    /// <summary> Where the arm waited while the other was not drawn, in the world, for it to go over from; and how long going over takes, in seconds (0 until worked out). </summary>
    public Vector3 HugFrom, HugFromPalm, HugFromFingers;
    public float HugCatchUpTime;

    /// <summary>
    /// The same for a hand resting on a place, while the place's owner is not drawn for a moment: where the hand
    /// last went, in the world, the palm and fingers there, whether that is known, and how the hand goes back onto
    /// the place once its owner is drawn again.
    /// </summary>
    public Vector3 TouchTarget, TouchPalm, TouchFingers;
    public bool TouchTargetValid;
    public float TouchCatchUp, TouchCatchUpTime;
    public Vector3 TouchFrom, TouchFromPalm, TouchFromFingers;

    /// <summary> How much of the way over from where it waited a resting hand still has to go, 0 to 1 (see LinkEngine.SkinLie.Approach). </summary>
    public float TouchApproach;

    /// <summary>
    /// The place has come about as close to the hand's own shoulder as the arm folds (LinkEngine.FoldShare): the hand
    /// stays where it last went, held in its own body's model space (the point, the palm and the fingers), and goes
    /// over to the place again once that is further off.
    /// </summary>
    public bool FoldHeld;
    public Vector3 FoldModel, FoldPalmModel, FoldFingersModel;

    /// <summary>
    /// The arm goes round with the hug as the hug comes and goes. An arm that joins a hug already in, or comes back
    /// to it, eases in at the hug's own pace first.
    /// </summary>
    public bool FollowsHug;

    /// <summary> The place the user put this hand on has it this frame, and the hand goes there as far as the arm gets. </summary>
    public bool Pinned;

    /// <summary>
    /// The place the user put this hand on, while the hand belongs to it: from when the place is within reach until
    /// the user lifts the hand, or the place has stayed well out of reach for a moment and the hand has come off
    /// it. Meanwhile nothing else takes the hand. Carried from frame to frame.
    /// </summary>
    public SpotState? PinOwner;

    /// <summary> How long the place the hand belongs to has been out of reach without a break, in seconds. </summary>
    public float PinLostFor;

    /// <summary> The place has let the hand go, and the log has been told why. </summary>
    public bool PinLetGo;

    /// <summary> What moves the hand this frame, as the window shows it; None while it hangs as the animation has it. </summary>
    public HandUse Use;
    public float Weight, WeightVelocity;

    // For the window and the overlay. Lengths in world metres.
    public bool Holding;
    public Vector3 MeetWorld;
    public float Gap, Shortfall;

    /// <summary>
    /// How far apart the hold takes the two hands to be, in metres; negative while there is no hold. It follows the
    /// distance the animation puts between them at once when that shrinks, but grows only slowly, unless the two
    /// characters themselves move apart. See <see cref="LinkEngine.HeldGapGrowth"/>.
    /// </summary>
    public float HeldGap = -1f;

    /// <summary> How far apart the two shoulders were last frame, in metres. </summary>
    public float LastShoulders;

    /// <summary> How far the hold took the hand from where the animation has it last frame, in metres. </summary>
    public float Pull;

    /// <summary>
    /// What this hand held, or reached out and rested on, when an emote made it let go: its own character's emote, or
    /// for a held hand also the other's. It takes that again the moment the emote is over, without the wait a new link
    /// has (<see cref="LinkEngine.TakeAfter"/>), and forgets it <see cref="LinkEngine.ResumeGrace"/> after the emote if
    /// it could not. A place the user put the hand on needs none of this: the hand keeps belonging to it.
    /// </summary>
    public HandState? ResumeHand;

    /// <inheritdoc cref="ResumeHand"/>
    public SpotState? ResumeSpot;

    /// <summary> How long, in seconds, the hand still waits to take hold again once the emote is over. </summary>
    public float ResumeLeft;

    /// <summary> The emote was this hand's own character's, so the log speaks of this hand when it cannot take hold again. </summary>
    public bool ResumeOwn;

    /// <summary>
    /// While an emote makes a held hand let go, its own or the other's, the hand goes back to the animation from where
    /// the hold had it as the emote began, kept in its own body's model space, instead of following the other hand,
    /// which the emote swings away: that point, the palm and the fingers there (model space), and how far that counts
    /// instead of the meeting point: 1 while letting go for an emote, easing back to 0 when the hold comes back instead.
    /// </summary>
    public Vector3 LetGoModel, LetGoPalm, LetGoFingers;
    public float LetGoShare, LetGoShareVelocity;

    /// <summary>
    /// Where the hold had the hand last frame, the palm and the fingers there (model space), and the step that was: two
    /// walking hand in hand that turn apart let go from there, so a body snapping round in a frame does not throw the arm
    /// round with it first.
    /// </summary>
    public Vector3 HeldModel, HeldPalm, HeldFingers;
    public long HeldModelStep = -10;

    /// <summary> Walking hand in hand, how far from where both arms hold comfortably the hands meet, in metres, as the hold goes by it: rising quickly, falling back slowly (see LinkEngine.StrainRise). </summary>
    public float Strain;

    /// <summary> A held arm as it was last written: how far past bending sideways its elbow was bent round its hinge, in degrees, and the step that was (see LinkEngine.Wrung). </summary>
    public float Wrung;
    public long WrungStep = -10;

    /// <summary> A held arm as it was last written: for how long, in seconds, its upper arm has been raised up behind the shoulder in a firm hold, and the step that was (see LinkEngine.UpBehind). </summary>
    public float UpBehindFor;
    public long UpBehindStep = -10;

    /// <summary> How long ago, in seconds, the strain as it is this moment last came up to <see cref="Strain"/>: it only falls back once that is a step ago (see LinkEngine.StrainHold). </summary>
    public float StrainFor;

    /// <summary>
    /// What this hand's player asks of it this moment: a pet or a hold on a place of another body. Set by
    /// whoever hosts the engine; see <see cref="ActAsk"/>. Null for nothing.
    /// </summary>
    public ActAsk? Asked;

    /// <summary> The act the hand is in the middle of, from when it is taken until it is back where the animation has it. The engine's own. </summary>
    public ActRun? Act;

    /// <summary> The serial number of the ask last taken, so one ask is never taken twice. </summary>
    public int ActSerial = int.MinValue;

    /// <summary> Why the last act asked of this hand could not begin, as the log was told, and how long ago that was in seconds: so the log hears of it once, not every frame. </summary>
    public string? Refused;
    public float RefusedFor;

    /// <summary>
    /// Where the hand ended up last frame, in its own body's model space: the point that meets things, and which way
    /// the palm and the fingers went. Valid for the step noted; an act that takes the hand goes on from there.
    /// </summary>
    public Vector3 ShownGripModel, ShownPalmModel, ShownFingersModel;
    public long ShownStep = -10;

    /// <summary> Where the arm starts this frame before the body leaned over for anything, in the world: what "within reach" for an act goes by. </summary>
    public Vector3 ShoulderPlain;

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

    /// <summary> Set by the host every frame; null while the character is not there. </summary>
    public PoseEditor? Editor;

    /// <summary> The character the user plays. Set by the host. </summary>
    public bool IsLocal;

    /// <summary> What this character is to the user. Set by the host. </summary>
    public Kin Kin;

    /// <summary>
    /// Set by the host every frame: the character plays an emote that is over by itself (a pet, a wave, a cheer), not
    /// one that loops (a dance, sitting). Meanwhile its own two hands let go of whatever they hold and do what the
    /// emote does, and take hold again right after it.
    /// </summary>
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

    /// <summary> This character's arms go over the other's shoulders; otherwise round the waist. Settled when the hug starts. </summary>
    public bool HugHigh;

    /// <summary>
    /// The head goes to this character's own left in the hug instead of its right, because the two stood a little
    /// off to that side of each other. Settled once for the two when the hug starts, the same for both, by a rule that
    /// gives the same answer from either side; it never changes during the hug.
    /// </summary>
    public bool HugLeft;

    /// <summary>
    /// How well the two still stand for the hug, 0 to 1, eased: 1 while they stand as a hug begins, falling off smoothly
    /// as one of them turns away or steps aside (see LinkEngine.HugHoldOf). The hug's strength goes no higher, so the
    /// arms come away while somebody turns, instead of staying round in full until the hug ends.
    /// </summary>
    public float HugHold = 1f, HugHoldVelocity;

    /// <summary>
    /// How well the two stand for the hug this frame, before easing (what <see cref="HugHold"/> eases toward); kept
    /// as it was while the other is not drawn. An arm that waited for the other only goes over to where it is now as
    /// far as the two still stand for the hug.
    /// </summary>
    public float HugStance = 1f;

    /// <summary> How far the upper body leans in toward the other in a hug, and over to its head's side, in radians, eased; and how fast each changes. </summary>
    public float HugIn, HugInVelocity, HugOver, HugOverVelocity;

    /// <summary>
    /// Which way the upper body leans, toward the other, in its own model space and flat: turned round at no more
    /// than a body's own pace from where it leaned last frame, so the lean never swings round in one frame, as when
    /// the other is drawn again somewhere else. Zero until the lean has begun.
    /// </summary>
    public Vector3 HugToward;

    /// <summary> Scratch for this frame: a hug with somebody is on its way, so this character's hands take nothing new. </summary>
    public bool HugPending;

    /// <summary> How long the hug has looked as if it should end, in seconds, without the two having moved apart. </summary>
    public float HugDoubt;

    /// <summary> Why the hug is ending, in words for the log, from the first frame it was no longer wanted; null while it is. </summary>
    public string? HugWhy;

    /// <summary>
    /// Set by the host: this body takes no part in anything for adults, whatever the setups say: no plug, no socket,
    /// no adult place, neither its own nor anybody else's with it. Everyday touches are not affected.
    /// </summary>
    public bool NoAdult;

    /// <summary> The bones of this body that give under a hand right now, each with its springs. Empty most of the time. </summary>
    public readonly List<GiveState> Give = new();

    /// <summary> Scratch for this frame: a giving bone was moved, so the body is read again before anything goes by it. </summary>
    public bool GiveMoved;

    /// <summary> How firmly this body is held right now, 0 to 1: the strongest hold on any of its places. Worked out anew each frame. </summary>
    public float GrabbedLevel;

    /// <summary> A pat just felt, 0 to 1 by how firm, fading within a moment; and the firmest since somebody last asked, which whoever reads it sets back to 0. </summary>
    public float PetPulse, PetPeak;

    /// <summary> How long ago each pet this character landed in the last second was, in seconds. </summary>
    public readonly List<float> ActTimes = new();

    /// <summary>
    /// How far the upper body leans over for what its own hands are at, about the lower spine, as an axis as long as
    /// the angle in radians, in model space: what it is to be this frame, what it is, and how fast that changes.
    /// </summary>
    public Vector3 LeanWanted, Lean, LeanVelocity;

    /// <summary> Where the lower spine is this frame, in the world, before anything leaned; and whether the body has one. </summary>
    public Vector3 LeanPivot;
    public bool HasLeanPivot;

    /// <summary>
    /// Set by the host, from the game's main thread: this character looks at the user's own character, turning its
    /// head toward theirs (see <see cref="Gaze"/>). A companion that looks at the user has it set.
    /// </summary>
    public volatile bool GazeAtLocal;

    /// <summary> How far that look has gone. </summary>
    public readonly GazeState Gaze = new();

    public readonly List<PlugState> Plugs = new();
    public readonly List<SocketState> Sockets = new();
    public readonly List<HandState> Hands = new();
    public readonly List<SpotState> Spots = new();

    public Member(CharacterSetup setup, string label)
    {
        Setup = setup;
        Label = label;
    }

    public bool Ready => Editor is { Ready: true };

    /// <summary>
    /// Keeps the working state in step with the setup's lists, without losing state for parts that stay. A part
    /// stays when it is the same object, and also when a fresh copy of the setup has a part on the same bones,
    /// wherever it now sits in the list: a pair's setup arrives as a fresh copy every time they change anything,
    /// holding only the parts they have switched on, and a hand that is being held should not be dropped and taken
    /// again because another part was switched on or off.
    /// </summary>
    public void Sync()
    {
        Match(Setup.Plugs, Plugs, this, static state => state.Setup, static (state, setup) => state.Setup = setup,
            static (a, b) => SameText(a.Bones, b.Bones), static (owner, setup) => new PlugState(owner, setup));
        Match(Setup.Sockets, Sockets, this, static state => state.Setup, static (state, setup) => state.Setup = setup,
            static (a, b) => SameText(a.Bone, b.Bone), static (owner, setup) => new SocketState(owner, setup));
        Match(Setup.Hands, Hands, this, static state => state.Setup, static (state, setup) => state.Setup = setup,
            static (a, b) => SameText(a.Upper, b.Upper) && SameText(a.Lower, b.Lower) && SameText(a.End, b.End),
            static (owner, setup) => new HandState(owner, setup));
        Match(Setup.Spots, Spots, this, static state => state.Setup, static (state, setup) => state.Setup = setup,
            static (a, b) => SameText(a.Bone, b.Bone) && SameText(a.Toward, b.Toward) && SameText(a.Name, b.Name),
            static (owner, setup) => new SpotState(owner, setup));
    }

    /// <summary>
    /// Brings one list of working states in line with the setup's list of parts, in the same order. Each part
    /// takes over the state that has it already, or failing that a state on the same bones whose own part has
    /// gone; only a part that matches neither starts afresh, and states left over at the end are dropped.
    /// </summary>
    private static void Match<TSetup, TState>(List<TSetup>? setups, List<TState> states, Member owner, Func<TState, TSetup> setupOf,
        Action<TState, TSetup> assign, Func<TSetup, TSetup, bool> sameBones, Func<Member, TSetup, TState> create)
        where TSetup : class
    {
        if (setups == null)
        {
            states.Clear();
            return;
        }

        // Nothing changed, as on almost every frame.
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

            // The states before i are spoken for, so each of the others is taken once at most.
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

/// <summary>
/// What is shown on the body while the user moves the spot where a part takes hold, all in the world: the point
/// the bones give, the bone's own three directions from there (the ones the sliders move along), and the spot.
/// </summary>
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

/// <summary>
/// Works out, once per frame, which plug goes with which socket, bends the plugs, and lets the sockets react.
/// Knows nothing about the game beyond <see cref="PoseEditor"/>, so it can be run against a made-up skeleton.
/// </summary>
internal sealed partial class LinkEngine
{
    /// <summary>
    /// A link holds on a little past where it would be made: a pair of hands stays a pair up to this many grab
    /// distances apart, and a plug keeps its socket up to this many times its reach away. Both use this one value.
    /// </summary>
    private const float StayFactor = 1.25f;

    /// <summary>
    /// The same walking hand in hand: how much further apart than they take hold, in metres, the two hands beside each
    /// other still hold firmly, and from how much further there is no hold. One of the two half a step behind or ahead
    /// for a moment, as the user steers (a flick of 45 degrees leaves a companion 40 cm behind until it has come round),
    /// has the hands that much further apart where the animation has them; the arms reach that far with ease, and what
    /// arms do not do is for <see cref="Strain"/> and how far they reach to say. Letting go at half the grab distance
    /// more would let go on every such turn.
    /// </summary>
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

    /// <summary> Called for things worth writing down: a part found, a link made or dropped. Never per frame. </summary>
    public Action<string>? Note;

    /// <summary> Who the user's own character may link with. Links between two other characters are not affected. </summary>
    public LinkWith LinkWith { get; set; } = LinkWith.Everyone;

    /// <summary> Adult parts take part: plugs and sockets, and the adult places to touch. Off, they are left alone entirely. </summary>
    public bool AllowAdult { get; set; } = true;

    /// <summary>
    /// How long two parts have to stay close before they link, in seconds. Somebody who walks past is gone
    /// before then, and a hand swinging by in an animation does not catch.
    /// </summary>
    public const float TakeAfter = 0.3f;

    /// <summary>
    /// How long a plug's socket has to be out of its reach on end before the plug lets go of it, in seconds, while the
    /// socket is still there and close: it relaxes meanwhile, and takes hold again without a new start if the socket
    /// comes back. Without the wait, a plug can let go and take hold again within half a second as a pose changes.
    /// </summary>
    public const float LeaveAfter = 0.4f;

    /// <summary>
    /// How long a hand that holds one partner, or let go of one a moment ago, waits before it goes over to another, in
    /// seconds: the other has to stay clearly better for this long on end (better than the hold, which counts as half
    /// as far apart as it is). Without it, a hand between two others to hold can change between them five times in
    /// under half a second.
    /// </summary>
    public const float SwitchAfter = 0.3f;

    // Where a held hand still sits as a hand does (see Sits). Each has a figure for a hold to begin and a wider
    // one for a hold that is on, so a hold at the edge does not come and go.

    /// <summary> How far in from its own shoulder a held hand may be, in half shoulder widths: 1 is the middle of the body. </summary>
    public const float AcrossTake = 1.35f, AcrossKeep = 1.75f;

    /// <summary> Behind its own back: this far behind the shoulders, in arm lengths, and at once this far in over the body, in half shoulder widths. </summary>
    public const float BehindTake = 0.10f, BehindKeep = 0.16f, BehindInTake = 0.4f, BehindInKeep = 0.6f;

    /// <summary> How far two holds between the same two bodies may cross (see Crossing), in metres. </summary>
    public const float CrossTake = 0.03f, CrossKeep = 0.10f;

    // Which hands of two bodies hold each other, by where the two stand (see Paired).

    /// <summary> Two face each other when their fronts are further round from each other than this, as a cosine: about 120 degrees for a hold to begin, 100 for one that is on. </summary>
    public const float FaceTake = -0.5f, FaceKeep = -0.17f;

    /// <summary>
    /// How far over on a hand's far side the other body's middle may be, in half shoulder widths, for that hand to hold
    /// it while the two do not face each other: about as far as somebody standing almost straight behind; further for a
    /// hold that is on. Side by side the other is three half widths and more over, so only the near hands hold. One
    /// standing well behind (more than <see cref="FarAhead"/> as far behind as over to the side) may be further over.
    /// </summary>
    public const float FarTake = 1.1f, FarKeep = 1.5f, FarAhead = 0.6f;

    /// <summary>
    /// Walking hand in hand, how far over on each hand's own side the other body's middle has to be, in half shoulder
    /// widths: clearly beside it for a hold to begin, on its side at all for one that is on.
    /// </summary>
    public const float WalkSideTake = 0.6f, WalkSideKeep = 0.25f;

    /// <summary>
    /// Walking hand in hand, how long two hands that let go of each other wait before they take each other again, in
    /// seconds: one turning round lets go and takes hold again once beside the other, not a moment later.
    /// </summary>
    public const float WalkRetakeAfter = 0.6f;

    /// <summary> Two bodies whose shoulders come together or go apart faster than this, in metres a second, are walking past each other: their hands have not stayed close to take hold (see TakeAfter). </summary>
    public const float PassingSpeed = 1f;

    /// <summary> Walking hand in hand, how much longer taking hold takes for each metre the hand reaches out from where the animation has it, in seconds, and at most. </summary>
    public const float WalkReachSlower = 1f, WalkReachSlowest = 0.5f;

    /// <summary> Walking hand in hand, how far short of each other the arms may fall, reaching as far as they go, before the hold is gone, in metres (see UpdateHand). </summary>
    public const float WalkShortTo = 0.03f;

    /// <summary>
    /// Two hands that let go of each other a moment ago (within <see cref="HandRetakeWithin"/> seconds), not for an emote,
    /// take each other again only this much closer than the grab distance, as a share of it: hands at the edge of the
    /// grab distance otherwise take and let go of each other every second or two. Back close, they take hold as ever.
    /// </summary>
    public const float RetakeShare = 0.8f, HandRetakeWithin = 2f;

    /// <summary>
    /// How fast a hold takes in that the animation swings the two hands apart, in grab distances a second. An
    /// emote throwing an arm out for a moment is over before the hold notices; hands that stay apart loosen it
    /// gradually. Characters that walk apart loosen it as fast as they walk, as before.
    /// </summary>
    public const float HeldGapGrowth = 0.5f;

    /// <summary> How far a hold kept through a swing may drag a hand from where the animation has it, in metres. </summary>
    public const float DragMost = 0.4f;

    /// <summary>
    /// How long a hand that held what an emote made it let go of may still take it again once the emote is over, in
    /// seconds, without the usual wait (<see cref="TakeAfter"/>): the game blends back out of the emote meanwhile.
    /// </summary>
    public const float ResumeGrace = 1f;

    /// <summary>
    /// How long an emote's hands take at least to let go, in seconds: as quick as the user's blend time, and a little
    /// longer for a hand held far from where the emote has it, but never as long as an ordinary letting go, which
    /// would leave a quick emote such as a pet nowhere near the head.
    /// </summary>
    private static float LetGoForEmote(HandState hand, float blendTime) => MathF.Max(blendTime, 0.1f) + MathF.Min(hand.Pull * 0.5f, 0.25f);

    /// <summary> How far the fingers of a hand resting on a body close, at most, 0 to 1. </summary>
    public const float TouchCurl = 0.3f;

    /// <summary> How close two chests have to be for a hug, in metres. </summary>
    public const float HugDistance = 0.5f;

    /// <summary>
    /// How far the two chests are apart when they touch, in metres, at the least: the depth of two flat bodies at the
    /// chest. A fuller chest stands out further in front of its chest bone, and is taken as deeper.
    /// </summary>
    public const float HugTouching = 0.24f;

    /// <summary> How far an upper body leans in at most, and how far the head turns aside, in degrees. </summary>
    public const float HugLeanMost = 15f, HugHeadTurn = 35f;

    /// <summary>
    /// How far an upper body leans over to its head's side at most in a hug, in degrees, so that the two heads go
    /// past each other, cheek beside cheek, instead of into each other. It only leans over as far as the heads need.
    /// </summary>
    public const float HugSideMost = 12f;

    /// <summary>
    /// How long a hug holds on while the two no longer look placed for one without having moved apart, in seconds:
    /// an idle sway or a moment of an emote, the other turning a little. Moving apart ends it at once.
    /// </summary>
    public const float HugLetGoAfter = 0.5f;

    /// <summary> How long a hug waits for one of the two to be drawn again, as while the game redraws a character, in seconds. </summary>
    public const float HugAwayGrace = 1f;

    /// <summary>
    /// How long a plug keeps its socket while one of the two is not drawn, as while the game makes a body anew (a
    /// redraw, which Penumbra's "Redraw All" does to every character at once), in seconds. In the game a body is back
    /// after 0.2 to 0.45 s. Back within that time, it goes on as it was, at the strength it had.
    /// </summary>
    public const float PlugAwayGrace = 1f;

    /// <summary>
    /// How long after a plug let go of a socket it takes that same socket again at once, without the usual wait
    /// (<see cref="TakeAfter"/>), in seconds: a quick thrust has the socket out of reach for a moment at a time.
    /// </summary>
    public const float RetakeWithin = 2f;

    /// <summary>
    /// How long a socket coming into reach may be out of it again for a moment without its waiting time starting
    /// over, in seconds: a quick thrust takes it out of reach a few times a second, and somebody walking past is
    /// gone for longer.
    /// </summary>
    public const float CandidateGapMost = 0.25f;

    /// <summary> Half the width of an opening, in metres on a body of usual size: the chain goes in within this of the socket's spot. In the game: 2.1 to 2.4 cm across. </summary>
    public const float SocketOpening = 0.012f;

    /// <summary>
    /// For a socket that finds its own way in (<see cref="WayIn.Auto"/>): how far the way a plug arrives and the way into
    /// the body may disagree, as the cosine of the angle between them, for it to arrive halfway between the two (wholly
    /// from the second, not at all below the first; then it arrives straight the way it comes).
    /// </summary>
    private const float AutoInwardFrom = -0.8f, AutoInwardFull = -0.2f;

    /// <summary> How quickly the arms follow one of the two turning away from a hug, in seconds (see <see cref="Member.HugHold"/>). </summary>
    public const float HugHoldTime = 0.2f;

    // A head, for keeping two of them apart, measured in lengths from the lower spine to the head bone: its radius,
    // and how far its middle is above the head bone.
    private const float HeadRadius = 0.2f, HeadAbove = 0.16f;

    /// <summary> How far to one side the other has to stand, in metres, for the two heads to pass on that side. </summary>
    private const float HugAsideOffset = 0.03f;

    // The places put-on hands have this frame.
    private readonly HashSet<SpotState> pinClaims = new();

    // Each body in a hug as it was before anybody leaned this frame, for both of two characters to lean from, and
    // how far each leans in and over this frame.
    private readonly Dictionary<Member, HugBody> hugBodies = new();
    private readonly Dictionary<Member, HugLean> hugLeans = new();

    // How far each body in a hug leaned last, for while the other is not drawn for a moment.
    private readonly Dictionary<Member, HugLean> lastLeans = new();

    /// <summary> What the lean of a hug works from, in the world: the lower spine it turns about, the chest, the head and neck. </summary>
    private readonly record struct HugBody(Vector3 Pivot, Vector3 Chest, Vector3 Up, float Depth, bool CanLean, bool HasHead, Vector3 Head, Vector3 Neck, float Size, float Aside);

    /// <summary>
    /// How far a body leans in toward the other and over to its head's side, in radians; which way is toward the
    /// other; and the head's side: 1 for its own right, -1 for its own left.
    /// </summary>
    private readonly record struct HugLean(float In, float Over, Vector3 Toward, float Aside);

    // How long each pair of characters has stood facing each other close, as for hands.
    private readonly Dictionary<(int, int), (float Seconds, long Step)> hugsNear = new();
    private readonly List<(float Score, Member A, Member B)> hugPairs = new();

    // How long each pair of free hands has been within reach of each other, the step that was last seen, and how far
    // apart the two shoulders were then.
    private readonly Dictionary<(int, int), (float Seconds, long Step, float Apart)> handsNear = new();

    // How long a hand that holds one partner, or just let go of one, has had another, clearly better one within reach:
    // by the hand and that other, and the step that was last seen. See MaySwitch.
    private readonly Dictionary<(int, int), (float Seconds, long Step)> rivals = new();

    // The same for a hand and a spot it could rest on.
    private readonly Dictionary<(int, int), (float Seconds, long Step)> spotsNear = new();
    private readonly List<(float Score, HandState Hand, SpotState Spot)> spotPairs = new();

    /// <summary> True when these two characters may link, as far as the user's choice goes. </summary>
    public bool MayLink(Member a, Member b)
    {
        if (a.IsLocal == b.IsLocal)
            return true;

        var other = a.IsLocal ? b : a;
        return LinkWith switch
        {
            LinkWith.PairsOnly => other.Kin == Kin.Pair,
            LinkWith.PairsAndParty => other.Kin is Kin.Pair or Kin.Party,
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

    public void Step(List<Member> members, bool enabled, float blendTime, in TestMotion test, float dt, bool handsEnabled = true)
    {
        stepCount++;
        foreach (var member in members)
            member.Sync();

        EaseSurfaces(members, dt);

        // Whoever looks at the user turns its head first of all: everything after goes by the body as it is then.
        var gazing = Gazes(members, enabled, dt);

        // And a head under a petting hand leans into it, on top of the look (see LinkEngine.Companion).
        gazing |= Leans(members, enabled, dt);

        foreach (var member in members)
            Read(member);

        DropStaleTargets(members);

        // The test motion goes first, so the bend and the depth see the moved character.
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

        // A character playing an emote has its hands to itself first of all (see EmoteHas).
        Emotes(members, enabled && handsEnabled, dt);

        // Then what a hand's own player has it do this moment: a hold or a pet takes the hand from whatever has it.
        SettleActs(members, enabled, dt);

        // Who has each hand goes by HandUse, first to last: an act, a hand put on a place, a hug, holding hands,
        // reaching out. Each step below hands out only what the steps before it left (see MayTake).
        ClaimPins(members, enabled && handsEnabled, dt);

        // Hugs next: leaning in moves the arms, and everything after works from where they are then. The same goes
        // for a body giving under a hand: a knock leans it, a hold pulls its skin, and plugs, places and hands all
        // go by the body as it is after that. Nothing is read again once the plugs are worked out below.
        PairHugs(members, enabled && handsEnabled, blendTime, dt);
        var leaned = LeanForHugs(members, blendTime, dt);
        var gave = WriteGive(members, dt);
        gave |= WriteReactions(members, blendTime, dt);
        if (leaned || gave)
        {
            foreach (var member in members)
            {
                if ((leaned && member.HugWeight > 0f) || member.GiveMoved)
                    Read(member);
            }
        }

        // Where each measured chest's outer skin is now, for hands and arms.
        ReadProfiles(members);

        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
                UpdatePlug(plug, members, enabled, blendTime, dt);
        }

        // A plug in its climax swells where it has just been bent (see Climax.cs).
        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
                WritePump(plug);
        }

        // A place along a plug goes where the plug has just been bent (see Stroke.cs).
        RereadShafts(members);

        SenseEntering(members, enabled, dt);
        PairHands(members, enabled && handsEnabled, dt);
        PairSpots(members, enabled && handsEnabled, dt);

        // Hands that hold nothing keep clear of other bodies' hands, before any arm is moved.
        KeepClear(members, enabled && handsEnabled, dt);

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
                any |= plug.Weight > 0f;

            foreach (var hand in member.Hands)
            {
                // A hand rests on a spot, or holds a hand, never both: it lets go of the one before it takes the other.
                // In a hug both of the game's hands go round the other, once they are free; a hand put on a place
                // comes out of the hug first.
                // An act has the hand before any of them, and is then the only thing that moves the arm.
                hand.ClearShown = Vector3.Zero;
                if (hand.Act != null)
                    UpdateAct(hand, blendTime, dt);
                else if (InHug(hand))
                    UpdateHugHand(hand, blendTime, dt);
                else if (hand.Spot != null || (hand.Partner == null && hand.WantedSpot != null))
                    UpdateTouch(hand, blendTime, dt);
                else
                    UpdateHand(hand, blendTime, dt);

                // A hand that nothing above moved, kept clear of another's (see KeepClear) or on its way back from
                // that, is drawn where that has it: also one whose hold, touch or hug shows nothing just now, so the
                // hand does not drop onto its animation and jump back as that hold goes on or is let go of.
                if (hand.Act == null && hand.ArmStep != stepCount && hand.Clear != Vector3.Zero)
                    ShowClear(hand, dt);
                hand.Use = Moving(hand);
                RememberShown(hand);
                any |= hand.Weight > 0f || hand.Clear != Vector3.Zero;
            }

            // A hug fades out too, also between characters whose hands take no part; and a body goes on swinging
            // after the hand that petted it has gone.
            any |= member.HugWeight > 0f || member.Give.Count > 0 || member.Lean != Vector3.Zero || member.React.Active || member.Climax.Shows || member.React.Peak > 0f;
        }

        // Hands held palm to palm close their fingers onto each other once both arms are where they go.
        CloseHeldFingers(members, dt);

        // Last of all: what the bones hold of the opening and the reactions, for the log.
        CheckHeld(members);

        HasWeight = any;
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

    // ---- reading ----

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

        foreach (var spot in member.Spots)
        {
            var was = spot.Found;
            ReadSpot(spot, ready ? editor : null);
            if (spot.Found && !was)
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

        // A chain squeezed into one spot, as a part hidden by scaling it to nothing is, has no way to bend. Said
        // here, where it shows, rather than left to every socket refusing it.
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

            // On a limb the skin faces away from the limb's line, whichever way the limb points just now.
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

        // A chest made larger, by the game's own slider or by a body scaling plugin, stands out further from its
        // bone by as much as the bone is scaled: the place goes out with the skin instead of staying inside it.
        var depth = spot.Setup.Depth;
        if (spot.Facts.OnChest)
            depth *= Math.Clamp(MathF.Max(at.Scale.X, MathF.Max(at.Scale.Y, at.Scale.Z)), 1f, 3f);

        // Where the body's own models were measured, the place lies on the skin they show instead of on the guess.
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
        // Found a moment ago, and not now: where it was is kept, for a plug that keeps it while its body is made anew.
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

        // Bone names arrive trimmed, as every part's do: Sanitize and the editor see to that, so they are looked up
        // as they are.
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

        // The spot plugs aim for is the bone, unless the setup moves it: along the bone's own axes, so it
        // stays where it was put on the body however the body turns.
        var offset = socket.Setup.Offset;
        socket.WorldPos = offset == Vector3.Zero ? socket.BoneWorld : editor.ToWorld(socket.Rest.Pos + Vector3.Transform(offset, socket.Rest.Rot));

        // Mouth face (MouthFace.cs): a mouth gone round a thick plug has it aim higher than the tip of the tongue, and as
        // deep as with the jaw opened only by itself.
        if (socket.Enter.MouthAim != Vector3.Zero)
            socket.WorldPos = editor.ToWorld(socket.Rest.Pos + (offset == Vector3.Zero ? Vector3.Zero : Vector3.Transform(offset, socket.Rest.Rot)) + socket.Enter.MouthAim);

        // The bone a socket hangs on lies inside the body, so the line toward it is the way in. That is told
        // from the bone itself: moving the spot sideways should not tilt the way in.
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

    /// <summary>
    /// The way on inside the body from a socket: first the bones it hangs on, which lie in the body, then the body's
    /// middle line from the part of it nearest by toward its far end. A body without that line has only the first.
    /// </summary>
    private static void ReadChannel(SocketState socket, PoseEditor editor, BoneRef parent)
    {
        // The middle line, as much of it as this body has. Without hips, a neck and something between, there is
        // none to follow: what goes in then simply turns the way into the body.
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

        // First the bones the socket hangs on, which lie in the body, up to where they meet the middle line. The
        // root of a skeleton is not among them: that one stands on the floor.
        var count = 0;
        var last = socket.BoneWorld;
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

            // Mouth face (MouthFace.cs): with the plug's aim moved, the way on through the mouth is moved with it.
            if (socket.Enter.MouthAim != Vector3.Zero)
                at = editor.ToWorld(above.Pos + socket.Enter.MouthAim);

            if (Vector3.DistanceSquared(at, last) > 1e-6f)
                socket.ChannelWorld[count++] = last = at;
            parent = higher;
        }

        // Then the middle line, from the part of it nearest to where the way has got to, toward its end further off.
        var nearest = 0;
        var nearestDistance = float.MaxValue;
        for (var i = 0; i < bones; i++)
        {
            var distance = Vector3.DistanceSquared(trunk[i], last);
            if (distance < nearestDistance)
                (nearest, nearestDistance) = (i, distance);
        }

        // A turn as wide as the body has room for: about a fifth of the trunk's length in the trunk, half that in the head and neck.
        socket.ChannelRadius = Vector3.Distance(trunk[0], trunk[neck]) * (nearest >= neck ? 0.12f : 0.22f);

        var up = nearest < bones - 1 - nearest;
        for (var i = nearest; i >= 0 && i < bones && count < SocketState.MaxChannel; i += up ? 1 : -1)
        {
            if (Vector3.DistanceSquared(trunk[i], last) > 1e-6f)
                socket.ChannelWorld[count++] = last = trunk[i];
        }

        socket.ChannelCount = count;
    }

    private static void DropStaleTargets(List<Member> members)
    {
        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
            {
                var target = plug.Target;
                if (target == null)
                    continue;

                if (!Contains(members, target.Owner) || !target.Owner.Sockets.Contains(target))
                {
                    plug.Target = null;
                    plug.SpringValid = false;
                    plug.Unseen = false;
                    plug.UnseenFor = 0f;
                }
            }

            // Whatever else it remembers of a socket that is gone is forgotten with it.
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

                // An act on a place that is gone is over at once, and so is the asking for one.
                if (hand.Act is { } act && (!Contains(members, act.Target) || !act.Target.Spots.Contains(act.Spot)))
                {
                    hand.Act = null;
                    hand.Weight = hand.WeightVelocity = 0f;
                }

                if (hand.Asked is { } ask && (!Contains(members, ask.Target) || !ask.Target.Spots.Contains(ask.Spot)))
                    hand.Asked = null;

                if (hand.ResumeHand is { } resume && (!Contains(members, resume.Owner) || !resume.Owner.Hands.Contains(resume)))
                    hand.ResumeHand = null;
                if (hand.ResumeSpot is { } place && (!Contains(members, place.Owner) || !place.Owner.Spots.Contains(place)))
                    hand.ResumeSpot = null;
            }
        }
    }

    // ---- plugs ----

    private static PlugSettings SettingsFor(PlugState plug)
    {
        var setup = plug.Setup;
        return new PlugSettings
        {
            TipLength = setup.TipLength,
            RangeFactor = setup.Reach,
            MaxAngleDegrees = setup.MaxAngle,
            // The chain only stretches for a moment after it was inside: it clings on the way out, then lets go.
            MaxStretch = 1f + (MathF.Max(setup.MaxStretch, 1f) - 1f) * plug.InsideMemory,
            MaxBendDegrees = setup.MaxBend,
        };
    }

    /// <summary> The socket as the plug's character sees it, in that character's model space. </summary>
    /// <param name="inside"> Also the way on inside the body, for a solve: choosing between sockets has no use for it. </param>
    private static SocketTarget TargetFor(PlugState plug, SocketState socket, Vector3 positionModel, bool inside = false)
    {
        var editor = plug.Owner.Editor!;
        var target = new SocketTarget { Pos = positionModel };

        // The opening is as wide as the body it is on is large, in the plug's own body's measure.
        var size = socket.Owner.Editor is { Ready: true } bodyEditor ? bodyEditor.WorldPerModel : 1f;
        target.Opening = SocketOpening * size / MathF.Max(editor.WorldPerModel, 1e-4f);

        var way = socket.Setup.WayIn;

        // How far in it was a moment ago: only a plug that was well in can be in all the way. And one that is in at
        // all is held there through small moves (see SocketTarget.Held).
        if (ReferenceEquals(socket, plug.Target))
        {
            target.WasIn = Math.Clamp(plug.DepthFraction * plug.Weight, 0f, 1f);
            target.Held = HeldIn(plug);
        }

        // A hole in a body leads on along the body's own line. A ring has nothing behind it, and neither has a
        // socket that was told it has no direction of its own.
        if (inside && way != WayIn.Straight && socket.Setup.Kind == SocketKind.Hole && socket.ChannelCount > 0)
        {
            for (var i = 0; i < socket.ChannelCount; i++)
                plug.Channel[i] = editor.ToModel(socket.ChannelWorld[i]);
            (target.Channel, target.ChannelCount) = (plug.Channel, socket.ChannelCount);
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

            // Halfway between how the plug arrives and the way into the body, unless the two disagree badly: then
            // simply the way it arrives. From the one to the other little by little, as the chain moves: a first bone
            // passing close by the socket turns the way it arrives quickly, and the chain is not to jump with it.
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

        // It or its socket not drawn for a moment: it keeps its socket meanwhile, and nothing else is done.
        if (KeepUnseen(plug, enabled, blendTime, dt))
            return;

        // A penis plug on a body that shows no erect penis takes no part: no socket, no opening, no intimate mode. One in a
        // socket lets go only once that has held a moment: a body being drawn anew may be measured before all of it is
        // there, and the next measure, a second or two later, tells right.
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

        var want = enabled && AllowAdult && !owner.NoAdult && plug.Setup.Enabled && plug.Found && owner.Ready && !undrawn;
        var settings = SettingsFor(plug);
        var rest = plug.Rest.AsSpan(0, plug.Count);

        // Pick the nearest socket on another character that the plug can reach.
        SocketState? best = null;
        var bestDistance = float.MaxValue;
        var currentDistance = float.MaxValue;
        var currentStillNear = false;
        var currentClose = false;
        var held = HeldIn(plug);
        freeSkips.Clear();
        plug.Nearest = null;
        plug.NearestDistance = float.MaxValue;

        // The socket picked in intimate mode's menu, once it counts as in reach (LinkEngine.Choice.cs).
        SocketState? picked = null;
        BeginReach(plug, dt);
        if (want && scratch.MeasureChain(rest, settings))
        {
            var metresPerUnit = owner.Editor!.WorldPerModel;
            foreach (var other in members)
            {
                if (ReferenceEquals(other, owner) || !other.Ready || other.NoAdult)
                    continue;

                if (!MayLink(owner, other))
                {
                    // Said once, when the two are near: otherwise nothing at all would tell why nothing goes in.
                    if (other.Sockets.Count > 0 && other.Editor is { } far && owner.Editor is { } near
                        && Vector3.Distance(far.RootPosition, near.RootPosition) < 2f && plug.NotLinkedSaid.Add(other.Label))
                        Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" takes no socket of {other.Label}: \"Who can link with me\" (Settings, General) leaves them out");
                    continue;
                }

                // How wide an opening on this body is, in the plug's own body's measure (as in TargetFor).
                var opening = SocketOpening * other.Editor!.WorldPerModel / MathF.Max(metresPerUnit, 1e-4f);
                foreach (var socket in other.Sockets)
                {
                    if (!socket.Setup.Enabled || !socket.Found)
                        continue;

                    // One far out of reach (most of them, among many characters) counts for nothing but being the
                    // nearest one for the window to name: how far and at what angle, and no more is worked out.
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

                    // Choosing needs only how far, how far off the line and how strongly; the chain itself is only
                    // bent for the socket it goes to, further down.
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

                    // The socket it already has counts as "still its socket" a little past the reach and the angle,
                    // and whatever the angle while the plug is in it.
                    if (ReferenceEquals(socket, plug.Target)
                        && scratch.Distance <= settings.RangeFactor * scratch.Length * StayFactor
                        && (scratch.AngleDegrees <= settings.MaxAngleDegrees * 1.15f || held > 0.5f))
                        currentStillNear = true;

                    // Close enough to wait a moment for before letting go (see LeaveAfter).
                    if (ReferenceEquals(socket, plug.Target) && scratch.Distance <= settings.RangeFactor * scratch.Length * StayFactor * 2f)
                        currentClose = true;

                    // A body it could go into is no obstacle for it (see PlugFree.cs): one whose socket it has, is about
                    // to take (in reach a moment ago, see Wait), could take, or that the animation has it go into
                    // already. One it only left a moment ago is an obstacle like any other: pressed against it
                    // elsewhere, it folds against it.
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

            // Stay with the current socket unless another one is clearly closer, so it does not flip back and forth.
            if (plug.Target != null && !ReferenceEquals(best, plug.Target) && currentDistance < float.MaxValue && bestDistance > currentDistance * 0.85f)
                best = plug.Target;

            // Nothing in reach, but its socket is only just out of it: keep the link, at no strength. A plug that
            // hovers at the edge of its reach would otherwise link and let go with every sway of the animation.
            if (best == null && currentStillNear)
                best = plug.Target;

            // The picked socket wins over both while it is in reach, or was a moment ago.
            best = PickNow(plug, picked, best);
        }

        // A socket that has only just come into reach is taken once it has stayed there a moment; a moment out of reach
        // does not start that over (a thrust has the socket go in and out of reach a few times a second). The socket it
        // let go of a moment ago it takes again at once.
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

        // Its socket out of reach, but still there and close: it relaxes, and lets go only once that has lasted.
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

        // Changing sockets: fade out of the old one first, then take the new one. Going over to a picked socket it
        // fades out all but a trace first, so nothing steps as it takes the new one (LinkEngine.Choice.cs).
        if (!ReferenceEquals(plug.Target, best) && !waiting && (plug.Weight <= LetGoAt(plug) || plug.Target == null))
        {
            if (best != null)
                Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" -> {best.Owner.Label} \"{best.Setup.Name}\"{(ReferenceEquals(best, plug.LastTarget) && plug.SinceLetGo < RetakeWithin ? $" again, {plug.SinceLetGo:0.00} s after it let go" : string.Empty)}");
            else if (plug.Target != null)
                Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" let go of {plug.Target.Owner.Label} \"{plug.Target.Setup.Name}\"");

            Take(plug, best);
            settings = SettingsFor(plug);
        }

        // As it is when nothing holds it: what the socket's pull starts from.
        UpdateFree(plug, members, freeSkips, want, dt);

        var active = plug.Target;
        var solved = false;
        if (active != null && plug.Found && owner.Ready && active.Found && active.Owner.Ready)
        {
            var exact = owner.Editor!.ToModel(active.WorldPos);
            var aim = SoftenedAim(plug, exact, dt);
            solved = plug.Solver.Solve(rest, TargetFor(plug, active, aim, inside: true), settings);
        }

        var solver = plug.Solver;
        var engage = solved ? solver.Engage : 0f;
        var desired = want && solved && ReferenceEquals(active, best) ? engage : 0f;

        // Going over to a picked socket takes a little longer each way (LinkEngine.Choice.cs).
        blendTime = PickBlend(plug, best, desired, blendTime);
        if (solved)
            plug.Weight = DeformMath.Ease(plug.Weight, desired, ref plug.WeightVelocity, dt, blendTime);
        else
            plug.Weight = plug.WeightVelocity = 0f;
        plug.Solved = solved;
        plug.Engage = engage;

        if (!solved)
        {
            plug.DepthFraction = plug.Depth = 0f;
            plug.InsideMemory = MathF.Max(0f, plug.InsideMemory - dt / 0.6f);
            if (plug.FreeShown)
                WriteChain(plug, 0f);
            return;
        }

        var full = MathF.Max(active!.Setup.FullDepth, 0.05f) * solver.Length;
        var depthFraction = full > 1e-6f ? Math.Clamp(solver.Depth / full, 0f, 1f) : 0f;

        plug.InsideMemory = solver.Depth > 0f ? 1f : MathF.Max(0f, plug.InsideMemory - dt / 0.6f);

        if (plug.Weight > 0f || plug.FreeShown)
            WriteChain(plug, plug.Weight);

        // Tell the socket how far in this plug is. The deepest plug wins.
        var amount = active.Setup.Kind == SocketKind.Ring
            ? DeformMath.SmoothStep(0f, 0.08f * solver.Length, solver.Depth) * plug.Weight
            : depthFraction * plug.Weight;
        if (amount > active.Amount)
        {
            active.Amount = amount;
            active.Girth = solver.Girth;
            active.Occupant = plug;
        }

        Status(plug, active, depthFraction);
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
        for (var k = 0; k < PlugSolver.PathPoints; k++)
            plug.PathWorld[k] = editor.ToWorld(solver.Path[k]);
        var free = plug.FreeShown;
        for (var i = 0; i < plug.Count; i++)
            plug.ChainWorld[i] = editor.ToWorld(Vector3.Lerp(free ? plug.Free[i].Pos : plug.Rest[i].Pos, solver.Bones[i].Pos, plug.Weight));
        plug.ChainWorld[plug.Count] = editor.ToWorld(Vector3.Lerp(free ? plug.FreeTip : RestTip(plug), solver.TipEnd, plug.Weight));
        plug.SocketWorld = active.WorldPos;
        plug.InwardWorld = active.HasIntoBody ? active.WorldIntoBody : Vector3.Normalize(active.WorldPos - editor.ToWorld(plug.Rest[0].Pos));
    }

    /// <summary>
    /// One step of waiting for sockets that came into reach (see <see cref="PlugState.Waits"/>): the one in reach this
    /// frame counts on, every other one waits out of reach, and one out of reach for longer than
    /// <see cref="CandidateGapMost"/> is forgotten. How long the one in reach has been so, in seconds.
    /// </summary>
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
            // Full: the one out of reach longest makes room.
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

        // The one about to be taken: in reach now, or the one in reach for longest.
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

    /// <summary> Takes a socket, or none, from nothing: at no strength yet, not in yet. The one it had is remembered for a while (see <see cref="RetakeWithin"/>). </summary>
    private static void Take(PlugState plug, SocketState? socket)
    {
        // The socket it lets go of is taken again at once should it come back, unless the plug was on its way out of
        // it to a picked one: then that waits like any other, and the picked one has the moment to come into reach.
        if (plug.Target != null && !ReferenceEquals(plug.Target, socket) && !(socket == null && plug.Changing))
            (plug.LastTarget, plug.SinceLetGo) = (plug.Target, 0f);

        // Out of everything: what it noted while choosing is of no use for the next socket (LinkEngine.Choice.cs).
        if (socket == null)
            ForgetReach(plug);

        plug.Target = socket;
        plug.SpringValid = false;
        plug.InsideMemory = 0f;
        plug.AwayFor = 0f;
        plug.Weight = plug.WeightVelocity = 0f;
        plug.Unseen = false;
        plug.UnseenFor = 0f;
    }

    /// <summary>
    /// It or its socket not drawn for a moment, as while the game makes a body anew (a redraw: Penumbra's "Redraw All"
    /// does that to every character at once): the plug keeps its socket, at the strength it had and as far in as it
    /// was, for up to <see cref="PlugAwayGrace"/>. Its own body not drawn, nothing of it is written. Its socket's body
    /// not drawn, it stays in that socket as it was last seen. Back within that time, it goes on as it was: no new
    /// start, no wait to take hold again, and it never pokes out meanwhile. Not back by then, it lets go: at once if
    /// its own body is not drawn, and otherwise as smoothly as it takes hold, out of the socket as it was last seen.
    /// True while it is so kept, and nothing else is to be done for it this frame.
    /// </summary>
    private bool KeepUnseen(PlugState plug, bool enabled, float blendTime, float dt)
    {
        var owner = plug.Owner;
        var target = plug.Target;
        var ownAway = !owner.Ready || (!plug.Found && plug.Missing);
        var away = target != null && (ownAway || !target.Owner.Ready || !target.Found);
        var allowed = target != null && enabled && AllowAdult && !owner.NoAdult && plug.Setup.Enabled
                      && target.Setup.Enabled && !target.Owner.NoAdult && MayLink(owner, target.Owner);
        if (!away || !allowed)
        {
            if (plug.Unseen && target != null && allowed)
                Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" is still in {target.Owner.Label} \"{target.Setup.Name}\", both drawn again after {plug.UnseenFor * 1000f:F0} ms");
            plug.Unseen = false;
            plug.UnseenFor = 0f;
            return false;
        }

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

        // Its own body is not there: nothing of it to write.
        if (!drawn || owner.Editor is not { } editor)
        {
            plug.Solved = false;
            plug.FreeValid = false;
            return true;
        }

        // Its socket's body is not there: in that socket as it was last seen.
        var aim = editor.ToModel(target!.WorldPos);
        (plug.SpringPos, plug.SpringVel, plug.SpringValid) = (aim, Vector3.Zero, true);
        var settings = SettingsFor(plug);
        var solved = plug.Solver.Solve(plug.Rest.AsSpan(0, plug.Count), TargetFor(plug, target, aim, inside: true), settings);
        plug.Solved = solved;
        plug.Engage = solved ? plug.Solver.Engage : 0f;
        if (!solved)
            return true;

        if (plug.Weight > 0f)
            WriteChain(plug, plug.Weight);

        var full = MathF.Max(target.Setup.FullDepth, 0.05f) * plug.Solver.Length;
        Status(plug, target, full > 1e-6f ? Math.Clamp(plug.Solver.Depth / full, 0f, 1f) : 0f);
        return true;
    }

    private static Vector3 RestTip(PlugState plug)
    {
        var n = plug.Count;
        var last = plug.Rest[n - 1].Pos - plug.Rest[n - 2].Pos;
        return plug.Rest[n - 1].Pos + last * MathF.Max(plug.Setup.TipLength, 0f);
    }

    /// <summary>
    /// Where the plug aims. With some softness it trails the socket and settles, which reads as weight; once it is
    /// going in it aims exactly, or it would poke beside the entrance.
    /// </summary>
    private static Vector3 SoftenedAim(PlugState plug, Vector3 exact, float dt)
    {
        var softness = Math.Clamp(plug.Setup.Softness, 0f, 1f);
        var length = MathF.Max(plug.Solver.Length, 1e-3f);

        if (softness <= 0.001f || !plug.SpringValid || Vector3.Distance(plug.SpringPos, exact) > 2f * length)
        {
            plug.SpringPos = exact;
            plug.SpringVel = Vector3.Zero;
            plug.SpringValid = true;
            return exact;
        }

        var frequency = 60f + (12f - 60f) * softness;
        var damping = 1f + (0.55f - 1f) * softness;
        DeformMath.Spring(ref plug.SpringPos, ref plug.SpringVel, exact, frequency, damping, dt);
        if (!float.IsFinite(plug.SpringPos.X + plug.SpringPos.Y + plug.SpringPos.Z))
        {
            plug.SpringPos = exact;
            plug.SpringVel = Vector3.Zero;
        }

        var free = 1f - DeformMath.SmoothStep(0f, 0.15f, plug.DepthFraction);
        return Vector3.Lerp(exact, plug.SpringPos, free);
    }

    /// <summary>
    /// Bends the chain: from where it is when nothing holds it (the animation, or the free chain where that shows,
    /// see PlugFree.cs) toward where its socket has it, by <paramref name="weight"/>. Bones hanging on a chain bone
    /// follow it as rigid pieces.
    /// </summary>
    private static void WriteChain(PlugState plug, float weight)
    {
        var editor = plug.Owner.Editor!;
        var free = plug.FreeShown;
        for (var i = 0; i < plug.Count; i++)
        {
            var animated = plug.Rest[i];
            var after = weight <= 0f ? (free ? plug.Free[i] : animated) : Xform.Blend(free ? plug.Free[i] : animated, plug.Solver.Bones[i], weight);
            var turn = Quaternion.Normalize(after.Rot * Quaternion.Conjugate(animated.Rot));
            var next = i + 1 < plug.Count ? plug.Chain[i + 1] : BoneRef.None;

            editor.MoveSubtree(plug.Chain[i], animated.Pos, after.Pos, turn, includeSelf: false, exclude: next);
            editor.Set(plug.Chain[i], after);
        }
    }

    // ---- sockets ----

    private static void UpdateSocket(SocketState socket, bool enabled, float blendTime, float dt)
    {
        // Its body not drawn for a moment, as while it is made anew: it stays as it was (nothing of it is written
        // meanwhile), so it is no different once it is back.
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

        // A ready-made socket that opens by itself widens its own bone as far as it is open instead (Entering.cs).
        var enter = socket.Enter;
        var open = enter.Open * socket.Weight;
        var mix = enter.DriveMix;
        if ((amount <= 0f && open * mix <= 0f) || !socket.Found || !socket.Owner.Ready)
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

            // A thicker plug widens a widening reaction further and narrows a narrowing one further, but never past
            // what one reaction may ask for: a narrowing one would otherwise shrink the bone to nothing and beyond.
            var full = reaction.FollowGirth ? Vector3.One + (reaction.Scale - Vector3.One) * girth : reaction.Scale;
            full = Vector3.Clamp(full, new Vector3(CharacterSetup.MinReactionScale), new Vector3(CharacterSetup.MaxReactionScale));
            var after = before;
            after.Scale = before.Scale * Vector3.Lerp(Vector3.One, full, strength);
            after.Pos = before.Pos + Vector3.Transform(reaction.Offset * strength, before.Rot);

            // Reactions on the same bone build on one another. Together they stay within that range too, measured
            // from the bone as it was before anything wrote it this frame.
            if (editor.TryGetUnwritten(bone, out var unwritten))
            {
                var least = unwritten.Scale * CharacterSetup.MinReactionScale;
                var most = unwritten.Scale * CharacterSetup.MaxReactionScale;
                after.Scale = Vector3.Clamp(after.Scale, Vector3.Min(least, most), Vector3.Max(least, most));
            }

            // A bone that would refuse the value keeps the bones hanging on it where they are as well.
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

    // ---- hands ----

    private static void ReadHand(HandState hand, PoseEditor? editor)
    {
        hand.Found = false;
        hand.NotOnBody = false;
        hand.Holding = false;
        hand.HasPalm = false;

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

        // What meets the other hand is the middle of the palm, not the wrist.
        hand.GripModel = hand.RestEnd.Pos;
        if (!string.IsNullOrWhiteSpace(setup.Grip))
        {
            var grip = editor.Find(setup.Grip);
            if (grip.Valid && editor.TryGet(grip, out var gripBone))
                hand.GripModel = (hand.RestEnd.Pos + gripBone.Pos) * 0.5f;
        }

        // The setup can move that point, along the hand bone's own axes: it stays part of the hand.
        hand.GripBaseWorld = editor.ToWorld(hand.GripModel);
        hand.WristWorldRot = Quaternion.Normalize(editor.RootRotation * hand.RestEnd.Rot);
        hand.GripOffset = setup.Offset;
        if (hand.GripOffset != Vector3.Zero)
            hand.GripModel += Vector3.Transform(hand.GripOffset, hand.RestEnd.Rot);

        hand.GripWorld = editor.ToWorld(hand.GripModel);
        hand.GripInHand = Vector3.Transform(hand.GripModel - hand.RestEnd.Pos, Quaternion.Conjugate(hand.RestEnd.Rot));

        // Until a hold moves the arm, the hand is shown where the animation has it.
        hand.ShownGripWorld = hand.GripWorld;
        hand.ShownGripBaseWorld = hand.GripBaseWorld;
        hand.ShownWristRot = hand.WristWorldRot;

        // How far the grip point gets from the shoulder with the arm straight. The hand keeps its angle to the
        // forearm, so only the part of the grip point's offset that runs along the forearm adds to the reach;
        // the part across it points wherever the arm's turn leaves it and cannot be counted on.
        var forearm = Vector3.Normalize(hand.RestEnd.Pos - hand.RestLower.Pos);
        var along = Vector3.Dot(hand.GripModel - hand.RestEnd.Pos, forearm);
        var straight = (Vector3.Distance(hand.RestUpper.Pos, hand.RestLower.Pos) + Vector3.Distance(hand.RestLower.Pos, hand.RestEnd.Pos)) * ReachSolver.AlmostStraight + along;
        hand.ShoulderWorld = editor.ToWorld(hand.RestUpper.Pos);
        hand.ReachWorld = straight * editor.WorldPerModel;

        ReadPalm(hand, editor);

        // A hand that turns at the wrist carries its grip point round with it, so less of that offset can be
        // counted on. Without this, arms hanging almost straight would come up a little short of each other.
        if (hand.HasPalm && setup.FacePalms && along > 0f)
            hand.ReachWorld = (straight - along * 0.3f) * editor.WorldPerModel;

        hand.Found = true;
        hand.Problem = string.Empty;
    }

    /// <summary>
    /// Works out which way the palm faces and finds the finger bones, for the game's own hands. Any other limb
    /// set up as a hand simply has no palm: it still holds, without turning or closing.
    /// </summary>
    private static void ReadPalm(HandState hand, PoseEditor editor)
    {
        Array.Clear(hand.FingerJoints);
        hand.Twist = BoneRef.None;
        hand.PrepareNames();
        if (!hand.Standard)
            return;

        var index = editor.Find(hand.FingerNames[HandState.Index * 3]);
        var middle = editor.Find(hand.FingerNames[HandState.Middle * 3]);
        var little = editor.Find(hand.FingerNames[HandState.Little * 3]);
        if (!index.Valid || !middle.Valid || !little.Valid)
            return;
        if (!editor.TryGet(index, out var indexBone) || !editor.TryGet(middle, out var middleBone) || !editor.TryGet(little, out var littleBone))
            return;

        // Fingers point from the wrist to the middle finger's base; the index finger lies to one side of the
        // little finger. Which side tells palm from back, mirrored between a right and a left hand.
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

        // The thumb's base sits in the ball of the thumb, out on the palm's side of it.
        hand.Thenar = 0f;
        if (hand.FingerJoints[HandState.Thumb] > 0 && editor.TryGet(hand.Fingers[HandState.Thumb * 3], out var thumbBase))
        {
            var stands = Vector3.Dot(thumbBase.Pos - wrist, hand.PalmModel) * editor.WorldPerModel + (HandGrip.PadShare - HandShape.HalfThickness) * hand.PalmLength;
            hand.Thenar = Math.Clamp(stands, 0f, ThenarMost * hand.PalmLength);
        }

        // The twist bone has to hang on the forearm beside the hand. One that carries the hand itself is left
        // alone: turning it would turn the hand a second time.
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

    /// <summary> How firmly two hands hold (HandState.Weight) before the room for the balls of their thumbs begins to open between their palms: a hold being dragged about makes no room, so the arms go as they would without it. </summary>
    private const float HollowFrom = 0.9f;

    /// <summary> For the log: three independent signs of which side of the hand is the palm, to check the reading against. </summary>
    private static string DescribePalm(HandState hand, PoseEditor editor)
    {
        if (!hand.HasPalm)
            return "no palm found, so it holds without turning or closing";

        var wrist = hand.RestEnd.Pos;

        // A hanging hand's palm faces the body's middle.
        var toBody = MathF.Abs(wrist.X) > 1e-4f ? -MathF.Sign(wrist.X) * hand.PalmModel.X : 0f;

        // The thumb sits on the palm side of the hand.
        var thumb = 0f;
        var thumbJoints = hand.FingerJoints[HandState.Thumb];
        if (thumbJoints > 0 && editor.TryGet(hand.Fingers[HandState.Thumb * 3 + thumbJoints - 1], out var thumbBone) && (thumbBone.Pos - wrist).LengthSquared() > 1e-8f)
            thumb = Vector3.Dot(hand.PalmModel, Vector3.Normalize(thumbBone.Pos - wrist));

        // Relaxed fingers bend toward the palm.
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

    /// <summary>
    /// Where two hands meet: halfway between them, moved as little as needed so both arms can get there. Arms that
    /// hang almost straight cannot move their hands sideways without also raising them. The answer is the same
    /// whichever hand asks. <paramref name="outOfReach"/> is how far the point still lies beyond the worse arm.
    /// </summary>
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

    /// <summary> How far apart a hold takes its two hands to be: see <see cref="HandState.HeldGap"/>. Without a hold, how far apart they are. </summary>
    private static float HeldGapOf(HandState a, HandState b)
        => a.HeldGap >= 0f && ReferenceEquals(a.Partner, b) ? a.HeldGap : Vector3.Distance(a.GripWorld, b.GripWorld);

    /// <summary>
    /// Walking hand in hand, the nearest point to <paramref name="point"/> where an arm holds a hand walking along: out
    /// at its own side, at least <see cref="WalkHeldOut"/> half shoulder widths out from under its shoulder, and no
    /// further behind its shoulder than an arm <see cref="WalkHeldBack"/> degrees back reaches, so the arm hangs and
    /// swings at its side instead of being wrung back or pulled in behind the hip to a hand that hangs higher or lower
    /// than its own. Both are flat limits, so where the hands meet moves smoothly as the bodies move. Judging how
    /// strained a hold is (<paramref name="strict"/>, see <see cref="Strain"/>) it also keeps no nearer the shoulder
    /// than <see cref="WalkHeldNear"/> of its reach, as an arm folded up; that is no limit where the hands meet, as
    /// two such limits at once would leave the meeting point jumping between them. None of it is ever tighter than
    /// the animation's own arm: one swung back, bent up as it runs or brought in is as comfortable as the animation has it.
    /// </summary>
    private static Vector3 Comfortable(Vector3 point, HandState hand, bool strict)
    {
        if (!OwnFrame(hand, out var side, out var front, out var half))
            return point;

        // Never less than the animation itself has the hand: an arm swung back, bent up as it runs or brought in.
        var own = hand.GripWorld - hand.ShoulderWorld;
        var from = point - hand.ShoulderWorld;
        var least = MathF.Min(half * WalkHeldOut, Vector3.Dot(own, side));
        var outward = Vector3.Dot(from, side);
        if (outward < least)
            from += side * (least - outward);

        // Where the hands meet, the arm comes up to that limit gently, over the last WalkHeldSoft of its reach: the other
        // arm takes over the way that is left little by little, not all at once in the frame this one stops.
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

    /// <summary>
    /// Walking hand in hand, how far behind the line of its shoulders an arm holds the other's hand at most, in degrees
    /// seen from its shoulder; how near its shoulder at the least, as a share of its reach (an elbow bent to about a right
    /// angle, as the smaller of two holds a much bigger one's hand); and how far out from under its shoulder at the
    /// least, in half shoulder widths (see <see cref="Comfortable"/>). The bigger companion, standing a little short of
    /// its spot, held its hand loosely at 0.8 of the reach.
    /// </summary>
    public const float WalkHeldBack = 25f, WalkHeldNear = 0.7f, WalkHeldOut = 0.1f;

    /// <summary> Over how much of its reach, short of how far behind it an arm holds a hand walking along, it comes up to that limit, as a share (see <see cref="Comfortable"/>). </summary>
    public const float WalkHeldSoft = 0.15f;

    /// <summary>
    /// Walking hand in hand, how far from where both arms hold comfortably the hands may meet, in metres, before the hold
    /// loosens, and from how far on there is none: hands that hang too far apart in height for both, as with one much
    /// bigger, do not strain the arms to meet.
    /// </summary>
    public const float StrainFrom = 0.04f, StrainTo = 0.12f;

    /// <summary> Walking hand in hand, how far past sideways a held elbow may be bent round its hinge, in degrees, before the hold loosens, and from how far on there is none (see <see cref="Strain"/>). </summary>
    public const float WrungFrom = 0f, WrungTo = 10f;

    /// <summary>
    /// How that strain is taken in: it rises over about this many seconds; it stays at the most it came to for as long as
    /// a step of walking takes (two swings of the arms), so a hold strained at one moment of every step stays as loose as
    /// that all along instead of loosening and tightening with every swing; and then it falls back at this many metres a
    /// second, so once the arms are at ease again, as a companion that fell behind on a bend is beside its user once more,
    /// the hold is firm again within about a second (falling back at 0.03 would keep a hand off for 3.5 s).
    /// </summary>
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
        if (!hand.Standard)
            return null;

        foreach (var other in hand.Owner.Hands)
        {
            if (!ReferenceEquals(other, hand) && other.Standard && other.Found && other.IsRight != hand.IsRight)
                return other;
        }

        return null;
    }

    /// <summary>
    /// Whether a hand held at <paramref name="meet"/> sits as a hand does: out in front of its own body or off to
    /// its own side. Not across the body past its middle, as a left hand taken to the right hip, and not behind
    /// its own back, as when the one it holds stands behind or the two have turned since they took hold. A hand
    /// out to its own side may well be behind: that is being led by the hand. Measured from the shoulder along the
    /// body's own side and front, which go by the two shoulders and the spine, so sitting, lying and a twisted
    /// upper body count as they look. A hold that is on keeps on a little further than a new one begins
    /// (<paramref name="keep"/>). Only the game's own arms have a side to tell; any other limb always sits.
    /// </summary>
    private static bool Sits(HandState hand, Vector3 meet, bool keep)
    {
        if (!OwnFrame(hand, out var side, out var front, out var half))
            return true;

        var from = meet - hand.ShoulderWorld;
        var inward = -Vector3.Dot(from, side);
        var behind = -Vector3.Dot(from, front);

        // Across: the middle of the body is half a shoulder width in from the shoulder.
        if (inward > half * (keep ? AcrossKeep : AcrossTake))
            return false;

        // Behind the back: behind the shoulders and in over the body at once.
        return !(behind > hand.ReachWorld * (keep ? BehindKeep : BehindTake) && inward > half * (keep ? BehindInKeep : BehindInTake));
    }

    /// <summary>
    /// Walking hand in hand, how far round behind the line of a body's shoulders the other body's middle may be, seen
    /// from its own middle, in degrees: about 20 for a hold to begin, 45 to keep on, so a flick of 45 degrees away from
    /// the other, as when steering, keeps hold while the other catches up (see <see cref="FallenBehind"/>).
    /// </summary>
    public const float WalkBackTake = 20f, WalkBackKeep = 45f;

    /// <summary> Walking hand in hand, how far ahead of the line of a body's shoulders the other's middle may be, seen from its own middle, in degrees: for a hold to begin, and to keep on (see <see cref="FallenBehind"/>). </summary>
    public const float WalkAheadTake = 45f, WalkAheadKeep = 60f;

    /// <summary>
    /// Walking hand in hand, the two face the same way within this, as a cosine: about 60 degrees for a hold to begin, 80
    /// to keep on. One turned right round beside the other is not walking with it, whichever hands are nearest.
    /// </summary>
    public const float WalkFaceTake = 0.5f, WalkFaceKeep = 0.17f;

    /// <summary>
    /// Walking hand in hand, a body turning faster than this, in radians a second (about 200 degrees), is making a quick
    /// turn, as with a key or the stick, the mouse flicked, or snapping round; walking round a bend, mouse-steered too, is
    /// slower. A quick turn is over once the body has turned slower than that for <see cref="WalkTurnPause"/> seconds.
    /// </summary>
    public const float WalkTurnQuick = 3.5f, WalkTurnPause = 0.15f;

    /// <summary>
    /// Walking hand in hand, how far a body may turn in one quick turn and still hold, in degrees: a flick of up to 45
    /// degrees, as when steering, keeps hold; a street corner, turning round or snapping about lets go as it gets past
    /// this, before the arms are wrung round with the turn (see <see cref="WalkTurnQuick"/>). A new hold does not begin
    /// once a quick turn has gone further than <see cref="WalkTurnedTake"/>.
    /// </summary>
    public const float WalkTurnedKeep = 55f, WalkTurnedTake = 20f;

    /// <summary>
    /// Keeps <see cref="HandState.QuickTurn"/>: how far the hand's body has turned in the quick turn it is making, from the
    /// way its model faces, so the sway of the shoulders as it walks does not count (see <see cref="WalkTurnQuick"/>).
    /// </summary>
    private void MeasureTurn(HandState hand, float dt)
    {
        if (!hand.Standard || hand.Owner.Editor is not { } editor)
            return;

        var front = editor.DirectionToWorld(Vector3.UnitZ);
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

    /// <summary>
    /// Walking hand in hand, the other body has fallen behind this hand's, or this one has turned away from it, by its
    /// middle as seen from this body's middle (<paramref name="toward"/>, <paramref name="ahead"/>; see Toward): further
    /// round behind the line of the shoulders than <see cref="WalkBackTake"/> or <see cref="WalkBackKeep"/>, or ahead of
    /// it than <see cref="WalkAheadTake"/> or <see cref="WalkAheadKeep"/>. That is how far a body has turned away from the
    /// other, or let it fall behind, however quickly: a flick of the stick or the mouse while walking on turns a body
    /// quickly but not far, and the two walk on hand in hand. The arms' own swing has no say in it either, so a hold does
    /// not come and go with every step.
    /// </summary>
    private static bool FallenBehind(float toward, float ahead, bool keep)
    {
        var behind = MathF.Atan2(-ahead, MathF.Max(toward, 1e-4f));
        return behind > (keep ? WalkBackKeep : WalkBackTake) * DeformMath.RadiansPerDegree || -behind > (keep ? WalkAheadKeep : WalkAheadTake) * DeformMath.RadiansPerDegree;
    }

    /// <summary> The sine of how far behind the shoulders a hand may still go for a pet or a hold: about 20 degrees to begin, 35 to keep on. </summary>
    private const float BehindActTake = 0.34f;
    private const float BehindActKeep = 0.57f;

    /// <summary>
    /// True when a point lies behind the hand's own back as an arm does not go: more than a little behind the line
    /// of the shoulders, seen from its own shoulder. Out to the side and a little back is still fine. For acts,
    /// where the hand goes to the place by itself: nobody pets or holds somebody standing behind them.
    /// </summary>
    public static bool BehindBack(HandState hand, Vector3 point, bool keep)
    {
        if (!OwnFrame(hand, out _, out var front, out _))
            return false;

        var from = point - hand.ShoulderWorld;
        var distance = from.Length();
        if (distance < 1e-4f)
            return false;

        return -Vector3.Dot(from, front) / distance > (keep ? BehindActKeep : BehindActTake);
    }

    /// <summary> The sine of how far round to the other side of the body a hand may still go for a pet or a hold: about 30 degrees to begin, 45 to keep on. </summary>
    private const float AcrossActTake = 0.50f;
    private const float AcrossActKeep = 0.71f;

    /// <summary>
    /// The same for one of two hands at it together (both hands on one place, or each on one of two places side by side):
    /// out in front either hand crosses over that far, about 55 degrees to begin and 75 to keep on, so the two go
    /// together to somebody standing a little to one side, and stay on as they shift.
    /// </summary>
    private const float AcrossBothTake = 0.82f;
    private const float AcrossBothKeep = 0.97f;

    /// <summary>
    /// True when a point lies round on the other side of the hand's own body: seen from the middle of the chest, more
    /// than a little toward the other arm's side. The right hand on somebody standing to the left would go straight
    /// through its own chest; that is the left hand's to do. Right in front, either hand goes; with <paramref name="both"/>
    /// (both hands at it together) further round.
    /// </summary>
    public static bool AcrossBody(HandState hand, Vector3 point, bool keep, bool both = false)
    {
        if (!OwnFrame(hand, out var side, out var front, out var half))
            return false;

        var from = point - (hand.ShoulderWorld - side * half);
        var lateral = Vector3.Dot(from, side);
        var forward = Vector3.Dot(from, front);
        var flat = MathF.Sqrt(lateral * lateral + forward * forward);
        if (flat < 1e-4f)
            return false;

        return -lateral / flat > (both ? keep ? AcrossBothKeep : AcrossBothTake : keep ? AcrossActKeep : AcrossActTake);
    }

    /// <summary> Why this hand's arm does not go to a point for an act, whatever the distance: behind its own back or across its own body. Null when it does. See <see cref="AcrossBody"/> for <paramref name="both"/>. </summary>
    public static string? ArmWay(HandState hand, Vector3 point, bool keep, bool both = false)
        => BehindBack(hand, point, keep) ? "behind its own back"
            : AcrossBody(hand, point, keep, both) ? "across its own body"
            : null;

    /// <summary>
    /// The body's own directions at one of the game's two arms: toward the hand's own side, out in front of the
    /// upper body, and half the width of the shoulders. False for any other limb, which has no side to tell.
    /// </summary>
    private static bool OwnFrame(HandState hand, out Vector3 side, out Vector3 front, out float half)
    {
        side = front = Vector3.Zero;
        half = 0f;
        if (!hand.Standard || hand.Owner.Editor is not { } editor)
            return false;

        // Toward the hand's own side: along the line of the two shoulders, or the body's own when only one arm is there.
        var top = hand.ShoulderWorld;
        if (OtherArm(hand) is { } other && Vector3.Distance(hand.ShoulderWorld, other.ShoulderWorld) is > 1e-4f and var width)
        {
            side = (hand.ShoulderWorld - other.ShoulderWorld) / width;
            half = width * 0.5f;
            top = (hand.ShoulderWorld + other.ShoulderWorld) * 0.5f;
        }
        else
        {
            side = Vector3.Normalize(editor.DirectionToWorld(hand.IsRight ? -Vector3.UnitX : Vector3.UnitX));
            half = hand.ReachWorld * 0.3f;
        }

        // Up along the upper body, lower spine to shoulders, where the body has a spine; otherwise as the body stands.
        var up = editor.DirectionToWorld(Vector3.UnitY);
        if (hand.Owner.HasLeanPivot && Vector3.DistanceSquared(top, hand.Owner.LeanPivot) > half * half * 0.25f)
            up = top - hand.Owner.LeanPivot;
        up -= side * Vector3.Dot(up, side);
        if (up.LengthSquared() < 1e-8f)
            return false;

        up = Vector3.Normalize(up);
        front = hand.IsRight ? Vector3.Cross(up, side) : Vector3.Cross(side, up);
        return true;
    }

    /// <summary>
    /// How far two holds between the same two bodies cross each other, in metres: how much further apart the
    /// shoulders of the hands that hold are than they would be the other way round. Above zero the arms make an X,
    /// as right hand in right and left in left between two who face each other; face to face each hand belongs in
    /// the one straight across, and one behind the other each in the one on its own side.
    /// </summary>
    private static float Crossing(HandState a, HandState b, HandState otherA, HandState otherB)
        => Vector3.Distance(a.ShoulderWorld, b.ShoulderWorld) + Vector3.Distance(otherA.ShoulderWorld, otherB.ShoulderWorld)
           - Vector3.Distance(a.ShoulderWorld, otherB.ShoulderWorld) - Vector3.Distance(otherA.ShoulderWorld, b.ShoulderWorld);

    /// <summary>
    /// Whether two hands of two bodies make a pair as people hold hands, by where the bodies stand. Face to face any
    /// pair may (which ones is for <see cref="Crossing"/> and <see cref="Sits"/> to say). Otherwise each hand holds
    /// the other body only from its own side: side by side only the two hands nearest each other hold, never a hand
    /// reaching across its own body or round behind its back for one further off, and never both pairs at once. One
    /// standing almost straight behind the other may hold either hand, each the one on its own side (see
    /// <see cref="Crossing"/>). Walking hand in hand (<see cref="WalkHolds"/>) only the two hands beside each other
    /// hold, and only while the two walk beside each other, facing the same way, neither fallen behind nor turned away
    /// (see <see cref="FallenBehind"/>), nor right in a quick turn of more than a flick (see <see cref="TurnedAway"/>):
    /// how far the bodies turn decides, not how fast. A hold that is on keeps on a little further than a new one
    /// begins (<paramref name="keep"/>). Any limb but the game's two arms always pairs.
    /// </summary>
    private static bool Paired(HandState a, HandState b, bool keep)
    {
        if (!Toward(a, b, out var towardA, out var aheadA, out var frontA) || !Toward(b, a, out var towardB, out var aheadB, out var frontB))
            return true;

        if (WalkHolds(a, b))
        {
            // The user's hand on the side the host walks the companion on, and the companion's hand toward the user.
            var (user, companion) = a.Owner.HandInHand && b.Owner.IsLocal ? (b, a) : (a, b);
            var onRight = companion.Owner.HandInHandSide;
            if (onRight != 0 && (user.IsRight != onRight > 0 || companion.IsRight == onRight > 0))
                return false;

            var least = keep ? WalkSideKeep : WalkSideTake;
            return towardA > least && towardB > least && Vector3.Dot(frontA, frontB) >= (keep ? WalkFaceKeep : WalkFaceTake)
                   && !FallenBehind(towardA, aheadA, keep) && !FallenBehind(towardB, aheadB, keep) && !TurnedAway(a, keep) && !TurnedAway(b, keep);
        }

        // Each reaching across its own body to the other, who stands on its far side: the arms cross, as the wrong way
        // round a ring of three (my left in the right hand of the one on my right). Face to face a mirror pair never is.
        var far = keep ? BothFarKeep : BothFarTake;
        if (towardA < -far && towardB < -far)
            return false;

        if (a.IsRight == b.IsRight)
        {
            // Face to face a same-side pair (right in right, left in left) reaches across in front of both, unless the
            // other stands well over on that side: there the mirror pair is the one. Judged with less of a turn for a
            // hold to begin than to keep on, so a hold that began is not let go the next moment.
            var facing = -Vector3.Dot(frontA, frontB);
            var least = MathF.Min(towardA, towardB);
            if (facing > (keep ? SameFaceKeep : SameFaceTake) && least < (keep ? SameSideKeep : SameSideTake))
                return false;

            // Turned well toward each other (not one behind the other), no same-side hold where either hand reaches to
            // the other body on its far side: in a ring that is the neighbour's far hand.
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

    /// <summary>
    /// Face to face (fronts further round from each other than these, as minus the cosine: 90 degrees for a hold to begin,
    /// 100 to keep on), how far over on each hand's own side the other body's middle has to be, in half shoulder widths,
    /// for a same-side pair to hold (see <see cref="Paired"/>).
    /// </summary>
    public const float SameFaceTake = 0f, SameFaceKeep = 0.17f, SameSideTake = 1.1f, SameSideKeep = 0.95f;

    /// <summary> Turned toward each other further than these (60 and 70 degrees), how far a same-side pair's hands may have the other body on their far sides (see <see cref="Paired"/>). </summary>
    public const float ReachFaceTake = -0.5f, ReachFaceKeep = -0.34f, ReachTake = 0.5f, ReachKeep = 0.8f;

    /// <summary> The middle of the line of a hand's body's shoulders, or its own shoulder where the other arm is not there. </summary>
    private static Vector3 BodyMiddle(HandState hand) => OtherArm(hand) is { } other ? (hand.ShoulderWorld + other.ShoulderWorld) * 0.5f : hand.ShoulderWorld;

    /// <summary> The other body stands over on a hand's far side, further than <paramref name="most"/> half shoulder widths, and not well in front or behind (see <see cref="FarAhead"/>). </summary>
    private static bool FarSide(float toward, float ahead, float most) => toward < -most && -toward > MathF.Abs(ahead) * FarAhead;

    /// <summary>
    /// Where the other body's middle is from the middle of this hand's body, in half shoulder widths: how far over on
    /// the hand's own side (below zero: on its far side), along the line of the shoulders, and how far in front; and
    /// the front of the hand's own upper body. False for a limb that has no side.
    /// </summary>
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

    /// <summary>
    /// How close two hands have to come to take hold, in metres: the larger of their grab distances. Walking hand in
    /// hand with a companion whose hands hang higher or lower than the user's, it walks further out (see
    /// <see cref="MoreBeside"/>) and the two hands hang that much further apart: that much more, so its hand is held as
    /// one of the same size is.
    /// </summary>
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

    /// <summary>
    /// Decides which hands should hold which. Two hands that are holding firmly stay together; nobody else can take
    /// either of them, unless a whole other set of pairs would hold more (see <see cref="Contest"/>). The rest pair up
    /// together, every hand in at most one pair: as many pairs well within reach as there can be, then as many pairs,
    /// and of those the nearest (see <see cref="ChoosePairs"/>), so three in a ring each hold a neighbour's hand
    /// instead of two holding both of each other's and the third left out. No hold is taken, and none kept, that has a
    /// hand across its own body or behind its own back (see <see cref="Sits"/>), and two bodies never hold both hands
    /// with their arms crossed (see <see cref="Crossing"/>). None of it goes by the order the members or their hands
    /// come in: the same people standing the same way hold the same hands on every client.
    /// </summary>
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
                // The hand it held last (by last frame's hold), and how long ago it last wanted it or still held it at
                // all: last frame's choice, before it is made anew. A hand letting go has let go once it has come all
                // the way back, its wrist too.
                if (hand.Partner != null && hand.Weight > 0f)
                    hand.HeldLast = hand.Partner;
                var stillHeld = ReferenceEquals(hand.Wanted, hand.HeldLast) || (ReferenceEquals(hand.Partner, hand.HeldLast) && hand.Weight > 0f);
                hand.SinceHeld = hand.HeldLast != null && stillHeld ? 0f : MathF.Min(hand.SinceHeld + dt, float.MaxValue);

                // And how long the hold it wanted and had has shown nothing (see NothingAfter).
                hand.NothingFor = hand.Partner is { } with && ReferenceEquals(hand.Wanted, with) && ReferenceEquals(with.Partner, hand) && hand.Weight <= NothingBelow
                    ? MathF.Min(hand.NothingFor + dt, float.MaxValue)
                    : 0f;
                hand.Wanted = hand.Reserved = hand.Best = null;
                if (hand.ContestStep < stepCount - 1)
                    hand.ContestWith = null;
                MeasureTurn(hand, dt);
                AgeChangeOver(hand, dt);

                // Not a hand a placed hand or a hug has, or is still letting go of: "stayed close a moment" only
                // starts counting once it is free (see MayTake).
                if (!allowed || !member.Ready || !member.Setup.Holding || !hand.Setup.Enabled || !hand.Found || !MayTake(hand, HandUse.Holding))
                    continue;

                freeHands.Add(hand);
            }
        }

        AgeWristRests(dt);
        AgeArmRests(dt);

        // A hold that is really there is not up for grabs: in a group, a third hand coming closer would
        // otherwise pull a held hand away, and hands would keep changing partners.
        foreach (var hand in freeHands)
        {
            var partner = hand.Partner;
            if (partner == null || hand.Wanted != null || partner.Wanted != null || hand.Weight < 0.3f)
                continue;
            if (!ReferenceEquals(partner.Partner, hand) || !freeHands.Contains(partner) || !MayLink(hand.Owner, partner.Owner))
                continue;

            // Unless the two are changing over to other hands (see Contest).
            if (PledgeOf(hand, partner) < 0)
                continue;

            // As far apart as the hold takes them to be: hands swung apart for a moment are still a pair.
            var limit = WalkHolds(hand, partner) ? GrabOf(hand, partner) + WalkLagMost : GrabOf(hand, partner) * StayFactor;
            if (HeldGapOf(hand, partner) >= limit)
                continue;

            // Nor does a hold stay that no longer sits: one of the two turned round, or stepped behind the other; or an
            // arm holding it has its upper arm up behind the shoulder (see UpBehind).
            var held = MeetingPoint(hand, partner, out _);
            if (UpBehind(hand) || UpBehind(partner))
                RestArms(hand, partner);
            if (!Paired(hand, partner, true) || !Sits(hand, held, true) || !Sits(partner, held, true) || TooFar(hand, partner) || ArmsRest(hand, partner))
                continue;

            hand.Wanted = partner;
            partner.Wanted = hand;
        }

        // Two firm holds between the same two bodies that have come to cross each other: the one whose hands are
        // further apart is no longer settled, whichever came first in the list.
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
                // The same way round whatever order the hands come in.
                var (a, b) = CompareHands(freeHands[i], freeHands[j]) <= 0 ? (freeHands[i], freeHands[j]) : (freeHands[j], freeHands[i]);
                if (ReferenceEquals(a.Owner, b.Owner) || !MayLink(a.Owner, b.Owner))
                    continue;

                var holding = ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a);
                var offer = new HandOffer { A = a, B = b, Held = holding };

                // A firm hold, settled above.
                if (ReferenceEquals(a.Wanted, b))
                {
                    offer.Score = HeldGapOf(a, b) * 0.5f;
                    offer.Fixed = offer.Kept = offer.Waited = offer.Ready = true;
                    offer.Walk = WalkHolds(a, b);
                    offer.Sure = true;
                    handOffers.Add(offer);
                    continue;
                }

                // Hands changing over to a set of pairs chosen together take only the hand they were given (see Contest).
                var pledge = PledgeOf(a, b);
                if (pledge < 0)
                    continue;

                // Two hands that already hold stay a pair a little past the grab distance, and count as closer
                // than they are. Hands hovering at the edge, or several hands close together, would otherwise
                // swap partners with every small movement of the animation.
                // Two hands that let go of each other for an emote count as still holding, as far as how far apart
                // they may be goes, and take hold again without waiting (see Emotes).
                // Walking hand in hand the two hands beside each other take hold the moment they meet, but no further
                // off than any two hands take hold, and only as any new hold does: as the hands sit for a hold to
                // begin, and a hand that holds another, or let go of one a moment ago, goes over only once this one is
                // clearly better (see MaySwitch). Only the pair beside each other is let through at all (see Paired).
                // With one of the two in a firm hold with another hand, the pair only counts for whether another set
                // of pairs would hold more (see Contest).
                var busy = a.Wanted != null || b.Wanted != null;
                var resume = !holding && Resumes(a, b);
                var walks = WalkHolds(a, b);
                var walk = !holding && !resume && walks;
                var kept = holding || resume;
                if (busy && (kept || walks))
                    continue;

                var key = PairKey(a, b);
                var resting = wristRests.TryGetValue(key, out var rest);

                // Two that let go because their wrists would have to turn too far wait for the wrists, not for
                // being closer as well.
                var again = !kept && !resting
                    && ((ReferenceEquals(a.HeldLast, b) && a.SinceHeld < HandRetakeWithin) || (ReferenceEquals(b.HeldLast, a) && b.SinceHeld < HandRetakeWithin));
                var gap = holding ? HeldGapOf(a, b) : Vector3.Distance(a.GripWorld, b.GripWorld);
                var grab = GrabOf(a, b);
                var near = !holding && !busy && gap < grab;

                // Two that let go a moment ago as an arm went up behind its shoulder, and stand as they did (see UpBehind).
                if (armRests.Count > 0 && gap < grab * StayFactor && StillArmRest(a, b))
                {
                    if (near)
                        Refuse(a, b, WhyRaised);
                    continue;
                }

                // One that only counts for whether another set of pairs would hold more counts only well within reach.
                if (busy && !(gap < grab * ContestShare))
                    continue;

                var limit = kept && walks ? grab + WalkLagMost : grab * (kept ? StayFactor : again ? RetakeShare : 1f);
                if (gap >= limit || (walk && again && MathF.Min(a.SinceHeld, b.SinceHeld) < WalkRetakeAfter))
                {
                    if (near)
                        Refuse(a, b, WhyAgain);
                    continue;
                }

                // A hand that held another a moment ago, or still does at nothing, goes over to this one only well
                // within reach: hands at the edge of their grab distances would otherwise go from one to the next.
                if (!kept && !walk && pledge == 0 && !(gap < grab * ContestShare) && (LetGoOfAnother(a, b) || LetGoOfAnother(b, a)))
                {
                    if (near)
                        Refuse(a, b, WhySwitch);
                    continue;
                }

                if (resting && !rest.Eased)
                {
                    // Still letting go, or the wrists would be as far round again: they go on resting.
                    wristRests[key] = rest with { Unseen = 0f };
                    if (holding || busy || rest.Since < WristRestLeast || !RollEased(a, b, dt))
                    {
                        if (near)
                            Refuse(a, b, WhyWrists);
                        continue;
                    }

                    wristRests[key] = new WristRest(0f, 0f, true);
                }

                // Only as people hold hands: by where the two bodies stand, and where both hands would sit as hands
                // do, neither across its own body nor behind its own back.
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

                // Nor one that would take an upper arm in behind its own back (see ArmFits): the pair is not on offer.
                if (!kept && !walk && (!ArmFits(a, meet) || !ArmFits(b, meet)))
                {
                    if (near)
                        Refuse(a, b, WhyArm);
                    continue;
                }

                // Nor one whose arm the hold itself would take up behind its shoulder (see TakeStaysDown): taken, it would
                // only be let go of again a moment later (see UpBehind).
                if (!kept && !walk && !TakeStaysDown(a, b, meet))
                {
                    if (near)
                        Refuse(a, b, WhyUp);
                    continue;
                }

                // Nor is a hold begun that would ask a wrist to roll further than a wrist goes: the pair is not on offer
                // at all then, so the hands are free for another that does sit (see WristsFit, and ChoosePairs).
                if (!kept && !walk && !(busy ? BusyWristsFit(a, b, key, meet) : WristsFit(a, b, meet)))
                {
                    if (near)
                        Refuse(a, b, WhyWrists);
                    continue;
                }

                // Two hands that have only just come close take hold once they have stayed close a moment; and not at
                // all between two about to hug, as the hug comes first (see HugAhead).
                var waited = true;
                if (!holding)
                {
                    if (HugAhead(a.Owner, b.Owner))
                        continue;

                    // Nor where the arms do not reach: the hold would show nothing, and only keep both hands from others.
                    if (!resume && !walk && beyond > ShortTake)
                    {
                        if (near)
                            Refuse(a, b, WhyReach);
                        continue;
                    }

                    // Two bodies walking past each other have not stayed close, however long their hands were near.
                    // By the two bodies, not these two shoulders: walking straight up, the shoulders straight across come
                    // together fastest, and only the crossed pair would seem to have stayed close.
                    var apart = Vector3.Distance(BodyMiddle(a), BodyMiddle(b));
                    var seconds = handsNear.TryGetValue(key, out var close) && close.Step == stepCount - 1 && !(MathF.Abs(apart - close.Apart) > PassingSpeed * dt) ? close.Seconds + dt : 0f;
                    handsNear[key] = (seconds, stepCount, apart);
                    waited = seconds >= TakeAfter || resume || walk || pledge > 0;
                }

                // Between two bodies with both arms free, each hand goes for the one it does not have to cross over
                // for: the other one counts as further off by as much as the arms would cross.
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

                // A hold that has shown nothing for a moment does not count when sets of pairs are compared (see
                // NothingAfter); any other hold that is on counts as solid, as does a new pair well within reach.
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
                // The pair of a set being changed over to: settled, as a firm hold is, once each hand has let go of
                // the one it held and been back where the animation has it for a moment (see ChangePause).
                if (offer.A.Wanted == null && offer.B.Wanted == null && (offer.Held || (BackFrom(offer.A, offer.B) && BackFrom(offer.B, offer.A))))
                {
                    (offer.A.Wanted, offer.B.Wanted) = (offer.B, offer.A);
                    offer.Fixed = offer.Ready = true;
                }
            }
            else if (!offer.Kept && offer.Waited)
            {
                // A new pair waits until every hold of this frame is known: a hand that holds another, or let go of
                // one a moment ago, only goes over to it once it is clearly better (see MaySwitch). Both are asked,
                // so each keeps its own count.
                offer.Ready = MaySwitch(offer.A, offer.B, offer.Score, dt) & MaySwitch(offer.B, offer.A, offer.Score, dt);
            }

            handOffers[k] = offer;
        }

        // Pairs no longer close are forgotten.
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

    /// <summary>
    /// Whether a hand may take another as its new partner this frame. A hand that holds nobody, and let go of nobody a
    /// moment ago, may: the closest pair wins, as ever. One that holds another hand, or is letting go of one, or let go
    /// of one less than <see cref="SwitchAfter"/> ago, goes over only once the new one has been clearly better (closer
    /// than the hold, which counts as half as far apart as it is) for <see cref="SwitchAfter"/> on end; a hold that
    /// cannot be kept this frame counts as no hold at all, but even then the hand waits <see cref="SwitchAfter"/> after
    /// it last wanted it. Taking the same hand back is never held up here.
    /// </summary>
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

    /// <summary>
    /// How a pair of hands sits together this frame: which way the first palm faces, and which way each hand's
    /// fingers point. Worked out once per pair, kept on the first hand, and eased from frame to frame so a change
    /// of arrangement turns the hands instead of snapping them.
    /// </summary>
    private void PairContact(HandState first, HandState second, Vector3 meet, float dt)
    {
        if (first.ContactStep == stepCount && ReferenceEquals(first.ContactWith, second))
            return;

        // Only an unbroken run of frames with the same partner counts as history.
        var continued = first.ContactStep == stepCount - 1 && ReferenceEquals(first.ContactWith, second);
        var previous = continued ? first.Contact : Vector3.Zero;
        var previousFingers = continued ? first.ContactFingers : Vector3.Zero;
        var previousOther = continued ? first.ContactFingersOther : Vector3.Zero;
        var share = 1f - MathF.Exp(-MathF.Max(dt, 0f) / 0.075f);

        // What counts is where the arms will be once the hands have met, not where the animation has them.
        Expect(first, meet, dt, out var forearmA, out var palmA, out var keptA);
        Expect(second, meet, dt, out var forearmB, out var palmB, out var keptB);

        // What a firm hold keeps is the way the two hands sit together, not a direction in the room: when an arm
        // swings, the arrangement goes with the hands. Only once the hands have been turned over into a much
        // worse fit do they turn back. Hands still coming together go by the direction they were given.
        // Where one of the two arms is moved about by its animation, an emote for one, and the other is calm, the
        // arrangement stays with the calm one's hand: the moving arm's own wrist takes up its moving, and the calm
        // one's is not rolled back and forth by it.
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

        // Each hand belongs on its own side of the other. Coming together, that is the side the animation has it
        // on. Held firmly, the animation's hands may be anywhere, under an emote for one, and the side each arm
        // comes from is what counts: from one shoulder toward the other.
        var apart = Vector3.Lerp(second.GripWorld - first.GripWorld, second.ShoulderWorld - first.ShoulderWorld, firm);

        // How far round each wrist is now, counted on through half a turn: the arrangement goes on from there, and
        // no further round than a wrist goes (see HandShape.ContactNormal).
        var rollA = continued ? HeldRoll(first, forearmA, palmA, previous) : float.NaN;
        var rollB = continued ? HeldRoll(second, forearmB, palmB, -previous) : float.NaN;
        var (helpA, helpB) = (HelpOf(first, meet), HelpOf(second, meet));
        var contact = HandShape.ContactNormal(forearmA, palmA, forearmB, palmB, apart, keep, previous, rollA, rollB, out var way, out var fits, helpA, helpB, withA);
        if (continued)
        {
            // Hands that change over to another arrangement roll over about their forearms, the way back round.
            var eased = HandShape.RollToward(previous, contact, HandShape.Around(forearmA, forearmB), share, way);
            contact = float.IsFinite(eased.X + eased.Y + eased.Z) && eased.LengthSquared() > 0.25f ? eased : contact;
        }

        // Where no arrangement suits both wrists any more, as when one walks right round the other, the hold lets go
        // (see PairHands) rather than wring them round.
        var wrung = TooFarRolled(first, helpA) || TooFarRolled(second, helpB);
        if ((!fits || wrung) && firm > 0f)
            RestWrists(first, second);

        var fingers = Vector3.Zero;
        var other = Vector3.Zero;
        if (HandShape.Crossing(contact, forearmA, forearmB, previousFingers, previousOther, out var wantedA, out var wantedB))
        {
            // Held firmly, the two hands keep the way they lie across each other while the forearms sway a little
            // under them: the wrists take that up, each bending sideways by half of it, as far as CrossKept. Past that
            // the hands turn against each other by what is over.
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

    /// <summary>
    /// How far round its forearm a hand's palm, facing <paramref name="facing"/>, is from its own palm, counted on
    /// through half a turn as the hand's wrist has gone (<see cref="HandState.WristRoll"/>); NaN where that is not known.
    /// </summary>
    private float HeldRoll(HandState hand, Vector3 forearm, Vector3 palm, Vector3 facing)
    {
        if (hand.WristStep < stepCount - 1)
            return float.NaN;

        var roll = HandShape.Roll(forearm, palm, facing);
        // Counted on from the hand's whole roll last frame: the wrist's and what its forearm took of it (see HeldForearmTakes).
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

    /// <summary>
    /// Whether two hands that do not hold yet could: where they would meet, some way of lying palm to palm asks neither
    /// wrist to roll further than a wrist goes (see <see cref="HandShape.RollTake"/>). Hands without a palm always can.
    /// </summary>
    /// <param name="spare"> How much short of that both wrists have to stay, in degrees. </param>
    private bool WristsFit(HandState a, HandState b, Vector3 meet, float spare = 0f)
    {
        if (!a.HasPalm || !b.HasPalm || !a.Setup.FacePalms || !b.Setup.FacePalms || a.Owner.Editor == null || b.Owner.Editor == null)
            return true;

        // What the upper arms can add is all still to come: neither hand holds this one yet, whatever it holds now.
        var (first, second) = a.Id < b.Id ? (a, b) : (b, a);
        Expect(first, meet, 0f, out var forearmA, out var palmA, out _);
        Expect(second, meet, 0f, out var forearmB, out var palmB, out _);
        HandShape.ContactNormal(forearmA, palmA, forearmB, palmB, second.GripWorld - first.GripWorld, Vector3.Zero, Vector3.Zero, float.NaN, float.NaN, out _, out var fits,
            HelpOf(first, meet) with { Taken = 0f }, HelpOf(second, meet) with { Taken = 0f }, tighter: spare);
        return fits;
    }

    /// <summary>
    /// Whether a hand's arm can hold a hand at <paramref name="meet"/> (world) as an arm does: bent afresh for it, its
    /// upper arm kept within what a shoulder does (see ElbowRoom), the upper arm is not behind the line of the shoulders
    /// and in toward the back at once (further behind than <see cref="InBehindFrom"/> degrees, and further in than
    /// <see cref="InBehindMost"/> as the sine of the angle): a shoulder takes an elbow back out to its own side, never in
    /// behind the back. Seated with the standing one beside her and a little behind, the hands could only meet just
    /// behind her shoulder and a little lower, with her upper arm in behind her back and the elbow up behind her
    /// shoulder. Nor one that would raise the upper arm up behind the shoulder (see RaisedBehind). Only
    /// looked at where the hands would meet behind the shoulder.
    /// </summary>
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

    /// <summary> See <see cref="ArmFits"/>: degrees; the sine of an angle; and how far behind the shoulder the hands have to meet for it to be looked at, in metres for a body of the usual size. </summary>
    private const float InBehindFrom = 30f, InBehindMost = 0.4f, InBehindCheck = 0.02f;

    /// <summary>
    /// Whether a hold between <paramref name="a"/> and <paramref name="b"/> at <paramref name="meet"/> (world) would leave
    /// both arms with their upper arms down, as the hold itself would bend them: the take played through ahead, each
    /// hand going from where the animation has it to where the hold puts it, palm to palm, as the hold comes on, the
    /// elbow going on from where it was at each step, as it does in a hold (see SolveArm). An arm bent afresh for the
    /// meeting point alone (see <see cref="ArmFits"/>) can have its elbow low where the hold's own elbow, coming up with
    /// the hand, ends up behind the shoulder and above it: seated, with the meeting point beside or behind her shoulder,
    /// the hold would be taken, her elbow would go up behind her shoulder, and 0.45 s later the two would let go again
    /// (see UpBehind), more often the higher the frame rate. The answer goes by this frame's animation alone, played at a fixed
    /// step of its own, so it is the same at any frame rate and every time. Only looked at for an arm whose hand would
    /// be held no more than <see cref="TakeLookFront"/> in front of its shoulder.
    /// </summary>
    private bool TakeStaysDown(HandState a, HandState b, Vector3 meet)
    {
        var (lookA, lookB) = (TakeLooked(a, meet), TakeLooked(b, meet));
        if (!lookA && !lookB)
            return true;

        // Played through once, and the answer kept while the two stand as they did (see TakeLook).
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

    /// <summary>
    /// What <see cref="TakeStaysDown"/> said for a pair, when (by the pairing clock, in seconds), and how the two stood
    /// then. It holds for <see cref="TakeLookFor"/> seconds while nothing of that moved by more than
    /// <see cref="TakeLookMoved"/> of an arm's reach: a play-through takes 0.1 to 0.7 ms, which a pair that stays close
    /// and is not taken would otherwise cost on every frame.
    /// </summary>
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
        // Palm to palm, the way the two would first lie together (see PairContact), each hand half its thickness to its side.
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

    /// <summary>
    /// One arm of <see cref="TakeStaysDown"/>: the take played through toward <paramref name="target"/> (world), the
    /// palm turned to <paramref name="palm"/> and the fingers along <paramref name="fingers"/> where the hands face.
    /// The arm's own state from frame to frame stands in for the steps played here, and is given back after.
    /// </summary>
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

                // As the let-go counts it (see UpBehind), with some to spare: raised for a moment while the elbow comes
                // round, as an arm swings up behind the back to a hand there, is not up behind.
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

    /// <summary>
    /// See <see cref="TakeStaysDown"/>: the step it plays the take at, in seconds; how long a take it plays, as a hold
    /// comes on with the usual blend; how much less of a hold than the let-go counts (see UpBehindHeld), and how many
    /// degrees less raised (see RaisedBehind), already count here, so a take that would only just go up is not begun
    /// either; how far in front of the shoulder, at most, a hand is held for its arm to be looked at, in metres for a body
    /// of the usual size; and how many steps it plays, through the take and a moment after it while the elbow settles.
    /// </summary>
    private const float TakeStep = 1f / 30f, TakeSeconds = 0.25f, TakeSpare = 0.1f, TakeSpareDegrees = 8f, TakeLookFront = 0.1f, TakeRaisedFor = 0.1f;
    private const int TakeSteps = 18;

    /// <summary>
    /// A firm hold does not stay where the arm holding it has had its upper arm raised up behind the shoulder for
    /// <see cref="UpBehindAfter"/> seconds (see <see cref="RaisedBehind"/>): the two let go. ArmFits keeps such a hold
    /// from beginning; this is for one that came to it after it began. Seated with a hand held at her side, turning
    /// away from the other until he is behind her shoulder takes her elbow up behind her shoulder, 118 degrees back
    /// from hanging, with the hold still on. Not walking hand in hand.
    /// </summary>
    private bool UpBehind(HandState hand)
        => hand.UpBehindStep >= stepCount - 1 && hand.UpBehindFor >= UpBehindAfter && !(hand.Partner is { } with && WalkHolds(hand, with));

    /// <summary>
    /// Whether an arm's upper arm, <paramref name="upper"/> (model space, shoulder to elbow), is raised up behind the
    /// shoulder where the animation's (<paramref name="animated"/>) is not: further than <see cref="UpBehindFrom"/>
    /// degrees back from hanging, seen from the side, while not out to the side (less than <see cref="UpBehindSide"/> of
    /// it, as the sine of the angle); or the elbow above the shoulder (by <see cref="UpBehindHigh"/>) and behind it (by
    /// <see cref="UpBehindBack"/>), as sines of the angles. And <see cref="UpBehindPast"/> degrees further back than the
    /// animation has it. A shoulder takes an arm back to about 60 degrees.
    /// </summary>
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

    /// <summary>
    /// See <see cref="RaisedBehind"/>: how far above the shoulder, and behind the line of the shoulders, an elbow is up
    /// behind it, as the sines of the angles (about 1.5 cm above, and 30 degrees behind). An arm raised out to the side
    /// goes a little behind that line easily, as in a wave.
    /// </summary>
    private const float UpBehindHigh = 0.05f, UpBehindBack = 0.5f;

    /// <summary>
    /// A pair that would have firm holds given up for it (see <see cref="Contest"/>) has to suit both wrists with this
    /// many degrees to spare: hands that let go of others for a hold their wrists then turn out not to reach would be
    /// left holding nothing, and change back.
    /// </summary>
    private const float ContestRollSpare = 15f;

    private readonly Dictionary<(int, int), (long Step, bool Fits)> busyFits = new();

    /// <summary>
    /// <see cref="WristsFit"/> for a pair of which a hand holds another firmly (with <see cref="ContestRollSpare"/>),
    /// worked out anew every <see cref="BusyFitsEvery"/> frames: such a pair only counts for whether another set of
    /// pairs would hold more, which takes a second to decide. Worked out every frame, in eight standing close in a
    /// ring, the pairs between hands that hold others take 80 microseconds a frame.
    /// </summary>
    private bool BusyWristsFit(HandState a, HandState b, (int, int) key, Vector3 meet)
    {
        if (busyFits.TryGetValue(key, out var known) && stepCount - known.Step < BusyFitsEvery && known.Step <= stepCount)
            return known.Fits;

        // Pairs met at once take their turns on different frames.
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

    /// <summary>
    /// How much a hand's own animation is moving its arm about just now, in degrees a second: how fast its forearm and
    /// its palm turn in its own body's model space, taken in at once as it rises and falling back over
    /// <see cref="RestlessFalls"/> seconds, so an arm stays the moving one through the still moments of an emote. Kept
    /// up once a frame.
    /// </summary>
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

    /// <summary> See <see cref="Restless"/>: seconds; the most it counts, in degrees a second; and how much both arms of a pair are taken to move anyway, so two calm arms share the arrangement evenly. </summary>
    private const float RestlessFalls = 0.6f, RestlessMost = 720f, RestlessEven = 60f;

    /// <summary> How far each wrist of a firm hold bends sideways, in degrees, to keep the two hands lying across each other as they do while the forearms sway under them (see <see cref="PairContact"/>). </summary>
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
    /// <param name="keptPalm"> Which way the palm faces there if the wrist stays turned as it was shown last frame, or zero when it was not held. </param>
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
            // With the share of the hand's roll its forearm took last frame (see HeldForearmTakes): the wrist's turn is against that.
            var share = hand.HeldForearmStep >= stepCount - 1 && hand.HeldForearmShown != 0f ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(along), hand.HeldForearmShown) : Quaternion.Identity;
            var forearmBone = Quaternion.Normalize(share * solve.TurnLower * hand.RestLower.Rot);
            var held = Quaternion.Normalize(forearmBone * hand.WristJoint * Quaternion.Conjugate(hand.RestEnd.Rot));
            keptPalm = editor.DirectionToWorld(Vector3.Normalize(Vector3.Transform(hand.PalmModel, held)));
        }
    }

    // ---- keeping clear ----

    /// <summary>
    /// Hands that hold nothing do not hang inside each other. Without it, three in a small ring have the hands that
    /// have not taken hold sitting in each other, or in a pair that has. One of the game's own hands that is free, and
    /// nearer the hand of another body than <see cref="ClearBy"/>, skin to skin, goes aside along the line between the
    /// two until it is not: half of the way where the other is free to go the other half, all of it from a hand that
    /// holds, rests on a place or is not for moving. Each hand as a rounded bar from wrist to fingertips. Two hands
    /// that are about to take hold of each other are left alone (they have stayed close and wait out <see cref="TakeAfter"/>).
    /// </summary>
    /// <remarks>
    /// Where a hand goes follows from where the animation has both this frame, not from where the hands were moved to
    /// last frame, so two hands never chase each other; it goes there eased, no faster than <see cref="ClearFastest"/>,
    /// and comes back the same way. A hand that is taken for anything meanwhile lets what is left of it fade: a hold
    /// begins from where the hand was (see UpdateHand).
    /// </remarks>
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

                // Where it is: a free hand where the animation has it, any other where it was last shown.
                // A hand that holds another's counts too, for as much as its hold has not taken it yet: a hold begins,
                // and ends, where the hand was kept clear (see UpdateHand), so one that shows little keeps clear as well.
                // (One whose hold has it in full shows nothing of that: it is left be.)
                var plain = hand.Act == null && !InHug(hand) && hand.Spot == null && hand.WantedSpot == null && hand.PinOwner == null;
                var free = plain && hand.Partner == null && hand.Wanted == null;
                var held = hand.Partner != null && ReferenceEquals(hand.Partner, hand.Wanted) && hand.Weight >= 0.999f;
                var moves = plain && !held && allowed && member.Setup.Holding && hand.Setup.Enabled && MayTake(hand, HandUse.Holding);
                // Never with what showed of its own keeping clear, so a hand does not go by where it went itself.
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
            // (The arm itself is moved in UpdateHand, with every other arm.)
            var editor = hand.Owner.Editor!;
            var aside = Vector3.Zero;
            if (moves)
            {
                foreach (var (other, otherFrom, otherTo, otherRadius, otherFree, otherMoves) in clearHands)
                {
                    if (ReferenceEquals(other.Owner, hand.Owner) || ReferenceEquals(other, hand.Partner) || ReferenceEquals(other, hand.Wanted))
                        continue;

                    // Nowhere near: the two middles further apart than the two hands are long and thick, with the room to leave.
                    var reach = 0.5f * (Vector3.Distance(from, to) + Vector3.Distance(otherFrom, otherTo)) + radius + otherRadius + ClearBy;
                    if (Vector3.DistanceSquared(from + to, otherFrom + otherTo) > 4f * reach * reach)
                        continue;

                    // Nor from the hand it was given this frame and still waits for, or is changing over to (see
                    // ChoosePairs and Contest): those two are about to hold, and come together as they are.
                    if (ReferenceEquals(other, hand.Reserved) || PledgeOf(hand, other) > 0)
                        continue;

                    // Only between two who may link at all. Not from a hand an emote or an act has, which is soon
                    // back, nor from the one it let go of for that and takes again after. And not between two bodies
                    // that stand in each other, as a companion standing in its user: there the hands are meant to be.
                    // Nor from a hand that is switched off, or whose body does not hold hands: nothing of hands goes on with those.
                    if (!MayLink(hand.Owner, other.Owner) || TakenAway(other) || ReferenceEquals(hand.ResumeHand, other) || ReferenceEquals(other.ResumeHand, hand))
                        continue;
                    if (!other.Setup.Enabled || !other.Owner.Setup.Holding)
                        continue;
                    if (Vector3.DistanceSquared(BodyMiddle(hand), BodyMiddle(other)) < ClearBodies * ClearBodies)
                        continue;

                    // Two about to take hold of each other come together as they are: they have stayed close, and
                    // not yet for as long as a hold waits to begin.
                    var key = hand.Id < other.Id ? (hand.Id, other.Id) : (other.Id, hand.Id);
                    if (otherFree && handsNear.TryGetValue(key, out var near) && near.Step == stepCount && near.Seconds < TakeAfter + ClearWaits)
                        continue;

                    Closest(from, to, otherFrom, otherTo, out var mine, out var theirs);
                    var apart = mine - theirs;
                    var gap = apart.Length() - radius - otherRadius;
                    if (!(gap < ClearBy))
                        continue;

                    // Along the line between the nearest points; where they are in the same place, from palm to palm, or shoulder to shoulder.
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

                // Never deeper into a body than the animation has it.
                if (aside != Vector3.Zero)
                    aside = OutOfBodies(members, hand, from, to, aside);
            }

            // Eased there in its own body's space, and back, never faster than a hand drifts.
            var wanted = editor.DirectionToModel(aside) / MathF.Max(editor.WorldPerModel, 1e-4f);
            var change = (wanted - hand.Clear) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / ClearSettle));
            var most = ClearFastest * MathF.Max(dt, 0f) / MathF.Max(editor.WorldPerModel, 1e-4f);
            if (change.Length() > most)
                change *= most / change.Length();

            // And on the way there, which goes straight from where it was and could cut through a body that both ends
            // of the way keep out of: round it instead, a step at a time.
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

    /// <summary>
    /// The way a hand would go aside to keep clear of other hands (world metres), less what of it would take the hand
    /// deeper into a body than it is already: each body's trunk as a bar from the hips to the neck,
    /// <see cref="TorsoRound"/> thick; the hand by its wrist, its fingertips and the two ends of its bar
    /// (<paramref name="from"/>, <paramref name="to"/>), each moved by that way. The part of the way that goes into a
    /// trunk is left out, as much more as the hand would go deeper, so it goes round the body instead; what still goes
    /// deeper after that is shortened. Without it, in made-up rings of three, a free hand is pushed 5 cm further into a
    /// neighbour's chest than its animation has it.
    /// </summary>
    private Vector3 OutOfBodies(IReadOnlyList<Member> members, HandState hand, Vector3 from, Vector3 to, Vector3 aside)
        => KeptOutOfBodies(members, hand, from, to, Vector3.Zero, aside, TorsoEase);

    /// <summary>
    /// One frame's step of a hand kept clear (see <see cref="KeepClear"/>), from <paramref name="at"/> by
    /// <paramref name="step"/> (world metres), as <see cref="OutOfBodies"/>: no point of the hand deeper into a body
    /// than both the animation and the step before have it. A step is a centimetre at the most, so what is taken off
    /// it never shows as a jump.
    /// </summary>
    private Vector3 StepOutOfBodies(IReadOnlyList<Member> members, HandState hand, Vector3 from, Vector3 to, Vector3 at, Vector3 step)
    {
        // Coming back toward the animation, as it is: that is where the hand belongs, and the way there was let be.
        if (Vector3.Dot(at + step, at + step) <= Vector3.Dot(at, at))
            return step;

        // Where the way out is all into a body, and the hand is deeper in one than the animation has it already (the
        // body came closer meanwhile): back toward the animation instead, rather than stay there.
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

        // What still takes the hand deeper into any body: shortened until it does not.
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

    /// <summary> How much deeper into any body's trunk a point of a hand, moved by <paramref name="at"/> and <paramref name="move"/>, goes than it is unmoved and moved by <paramref name="at"/> alone, in metres, at the most; zero or less where none does. </summary>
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

    /// <summary>
    /// How a kept-clear hand (the one of <see cref="ClearPointsOf"/>) is moved when its grip point is moved by
    /// <paramref name="move"/> (world metres): where its wrist goes, and how it turns, in the world, as its arm is bent
    /// for it (see SolveArm, for an arm that holds nothing). The hand is not turned of its own, so it swings round
    /// with the forearm: moving the grip 4 cm turns a hand 9 degrees and takes its fingertips 2 cm further than 4 cm.
    /// </summary>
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

    /// <summary>
    /// How much deeper into one trunk (a bar from hips to neck this thick) a point of a hand goes, where it is
    /// <paramref name="moved"/> to, than it is unmoved (with <see cref="TorsoSlack"/>) and where it is <paramref name="at"/>
    /// now, in metres, at the most, and which point that is, moved; point by point, and only inside the trunk.
    /// </summary>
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

    /// <summary> How far round the line from hips to neck a body's trunk counts, in metres for a body of the usual size; and from how far short of going deeper into it the way aside is turned round it. </summary>
    private const float TorsoRound = 0.12f, TorsoEase = 0.01f;

    /// <summary> How much deeper into a body than its animation has it a point of a kept-clear hand may go, in metres: room to get out of another hand where a trunk is close by, which the bodies' own sway is about as much as. </summary>
    private const float TorsoSlack = 0.005f;

    /// <summary> Where a hand is drawn from when nothing else has it: where the animation has it, moved by what there is of keeping it clear of another (see <see cref="KeepClear"/>). A hold, touch or hug begins from there. </summary>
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

    /// <summary>
    /// Two holds do not sit in each other either. Without it, in made-up rings of three with the hands in front, the
    /// ring closes and the two holds of the one in the middle sit in the same place, four hands in a clump. Where a
    /// hand of one hold is nearer a hand of another hold than <see cref="ClearBy"/> (each hand as in
    /// <see cref="KeepClear"/>), the place where each pair meets goes aside, half of the way each, at the most
    /// <see cref="HoldAsideMost"/>: both hands of a pair move together, so the hold stays a hold. Each pair goes to the
    /// side its own two arms come from: along the line from the middle of the other pair's two shoulders to the middle
    /// of its own, which stays the same while the hands sway, so two holds lying in each other do not go now one way
    /// and now the other.
    /// </summary>
    /// <remarks>
    /// Worked out from where the hands would be without it (where they were shown, less what of it showed), so two
    /// holds never chase each other. Which hands hold which never goes by it: PairHands goes by where the animation
    /// has the hands. Not walking hand in hand.
    /// </remarks>
    private void ClearHolds(IReadOnlyList<Member> members, bool allowed, float dt)
    {
        // The pairs that hold: both hands agreed on this frame, and each hand once.
        clearPairs.Clear();
        for (var i = 0; i < clearHands.Count; i++)
        {
            var hand = clearHands[i].Hand;
            if (hand.Partner is not { } partner || !ReferenceEquals(partner.Partner, hand))
            {
                // Holding nothing: nothing to keep.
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

                // One that is being let go of keeps what it has until it is over; one walking hand in hand has none.
                // A firm hold goes on being kept clear: frozen once firm, as it was, a hold kept the way aside it had
                // then however the bodies swayed after, into a body as well.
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

                // How far apart along that line the two holds have to go: the least that leaves room between them,
                // looked for a step at a time and then to the millimetre, so it changes smoothly as the hands move.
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

                // Half of the way where the other pair goes the other half. And only as far as the other hold shows:
                // hands whose hold shows little are all but where the animation has them, and keep clear themselves
                // (see KeepClear); a hold that is there does not make way for one that is not.
                var (otherA, otherB) = (clearHands[otherFirst].Hand, clearHands[otherSecond].Hand);
                var shows = DeformMath.SmoothStep(HoldShowsFrom, HoldShowsTo, MathF.Min(otherA.Weight, otherB.Weight));
                aside += along * (to * shows * (otherMoves ? 0.5f : 1f));
            }

            var far = aside.Length();
            if (far > HoldAsideMost)
                aside *= HoldAsideMost / far;

            // Never deeper into a body than the hold has the hands without it, or the animation has them.
            if (aside != Vector3.Zero)
                aside = HoldOutOfBodies(members, first, second, aside);

            // Eased there, and back, never faster than a hand drifts.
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

    /// <summary>
    /// The way the place where a pair's two hands meet would go aside (see <see cref="ClearHolds"/>), world metres, less
    /// what of it would take either hand deeper into a body's trunk than the hold has it without going aside, or than the
    /// animation has it (as <see cref="OutOfBodies"/> does for a free hand: the part that goes into a trunk left out, so the
    /// hold goes round the body instead, and what still goes deeper shortened). Each hand by the two ends and the middle
    /// of its bar (see <see cref="KeepClear"/>). Without it, in made-up rings of five with the hands in front, every
    /// pair holding straight across, each hold goes 5 cm aside toward the one standing between the two, held hands
    /// 46 mm inside her chest where the animation has them 19 mm outside it.
    /// </summary>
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

        // The part that goes into a trunk left out, trunk by trunk, from as close as TorsoEase short of going deeper.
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

        // What still takes a hand deeper: shortened until it does not.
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

    /// <summary> How much deeper into any trunk the points of two held hands go moved by <paramref name="way"/> than unmoved and than the animation has them, at the most (see <see cref="HoldOutOfBodies"/>). </summary>
    private float HoldDeeper(ReadOnlySpan<Vector3> anim, ReadOnlySpan<Vector3> at, Span<Vector3> moved, Vector3 way)
    {
        for (var k = 0; k < at.Length; k++)
            moved[k] = at[k] + way;
        var most = float.MinValue;
        foreach (var (hips, neck, round) in clearTorsos)
            most = MathF.Max(most, TorsoDeeper(anim, at, moved, hips, neck, round, out _));
        return most;
    }

    /// <summary>
    /// The least room, skin to skin, between a hand of one hold and a hand of another, with the first hold moved by
    /// <paramref name="moved"/> from where both would be were neither moved aside (see <see cref="ClearHolds"/>);
    /// plenty where no two of their hands count for it (the same body's, or bodies that stand in each other).
    /// </summary>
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

    /// <summary>
    /// How near another body's hand a free hand may hang, skin to skin, in metres; a hand as a rounded bar: how far back
    /// from the middle of its palm and how far ahead it reaches, and how thick it is, as shares of its length (wrist to
    /// the middle finger's base); and how far a hand is moved aside for it at the most, in metres.
    /// </summary>
    private const float ClearBy = 0.045f, ClearBack = 0.5f, ClearAhead = 1.3f, ClearRound = 0.5f, ClearMost = 0.10f;

    /// <summary> How much longer than a hold waits to begin two hands that have stayed close are left to come together, in seconds, before they too keep clear. </summary>
    private const float ClearWaits = 0.2f;

    /// <summary> How a hand kept clear goes aside and comes back: most of the way within about three times this many seconds, never faster than this many metres a second (1 cm a frame at 60 frames a second). </summary>
    private const float ClearSettle = 0.12f, ClearFastest = 0.6f;

    /// <summary> The nearest points of two straight pieces to each other. </summary>
    private static void Closest(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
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

    // ---- who has a hand ----

    /// <summary> The uses of a hand in the order they get it, first to last, as <see cref="HandUse"/> lists them. The window numbers its rows by this. </summary>
    public static readonly HandUse[] HandOrder = Array.FindAll(Enum.GetValues<HandUse>(), static use => use != HandUse.None);

    /// <summary>
    /// Who has a hand right now, by <see cref="HandUse"/>: the place the user put it on, a hug, a hold, or a place it
    /// reached out to; None when it is free. A use that is still letting go of the hand has it until it has, so the
    /// hand is back where the animation has it before anything later in the order may count it as free.
    /// </summary>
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

    /// <summary>
    /// The one rule for handing out hands. A use may count a hand as its own when nothing earlier in the order of
    /// <see cref="HandUse"/> has it. So it may take a hand from a later use, which then lets go smoothly before the
    /// hand moves on, but never from an earlier one, nor while an earlier one is still letting go of it: nothing
    /// grabs a hand the moment an earlier use lets go, because "stayed close a moment" only starts counting once
    /// the hand is free. While a hug is on its way, nothing new takes a hand the hug would only take away again.
    /// Each use keeps a hand it has until its own end, with a margin, as its own step works out.
    /// </summary>
    public static bool MayTake(HandState hand, HandUse use)
    {
        // An emote comes before all of them: nothing takes a hand of a character that plays one (see EmoteHas).
        if (TakenAway(hand))
            return false;

        var owner = Owner(hand);
        if (owner != HandUse.None && owner < use)
            return false;

        return use <= HandUse.Hug || !HugOnItsWay(hand);
    }

    /// <summary>
    /// One of the game's own hands of a character that plays an emote that is over by itself (<see cref="Member.Emoting"/>):
    /// the emote has it. Whatever held it lets go smoothly, so the emote plays as it is animated, and nothing else takes
    /// it meanwhile. Other limbs set up as hands are left alone: an emote moves the arms.
    /// </summary>
    public static bool EmoteHas(HandState hand) => hand.Standard && hand.Owner.InEmote;

    /// <summary>
    /// Settles, before any hand is handed out, which characters play an emote this frame. As one begins, its hands
    /// remember what they held or reached out to, and so does each hand they held; as it ends they take that again at
    /// once (see PairHands and PairSpots), or forget it once <see cref="ResumeGrace"/> has gone by. A place the user put
    /// a hand on, and a hug, keep the hand by themselves and take it back by themselves.
    /// </summary>
    /// <param name="tell"> Hands are on: the log is told as emotes begin and end. </param>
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

                    // A hand still taking hold again after an emote just before keeps what it remembered.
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

                // Still under the emote, its own or the other hand's: it waits.
                if (TakenAway(hand) || (hand.ResumeHand != null && TakenAway(hand.ResumeHand)))
                {
                    hand.ResumeLeft = ResumeGrace;
                    continue;
                }

                // Holding it again, or still letting go of it when an emote shorter than that ended: done.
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

        // A hand the user put on one place and is moving to another comes off the first as a placed hand still.
        if (hand.Spot != null)
            return hand.SpotPinned || ReferenceEquals(hand.Spot, hand.PinOwner) ? HandUse.Placed : HandUse.Reach;
        return HandUse.None;
    }

    /// <summary>
    /// One of the game's own hands of a character that is in a hug, about to be, or still coming out of one: not
    /// free for holding or touching. A hand the user put on a place is not the hug's: it stays where it was put, and
    /// the hug makes do with the other.
    /// </summary>
    private static bool HugOwns(HandState hand)
        => hand.Standard && hand.PinOwner == null
           && (hand.Owner.HugWanted != null || (hand.Owner.HugPartner != null && hand.Owner.HugWeight > 0f));

    /// <summary> A hand that holds and touches nothing yet, of a character a hug is on its way for: it waits for the hug. </summary>
    private static bool HugOnItsWay(HandState hand) => hand.Standard && hand.Owner.HugPending && hand.Partner == null && hand.Spot == null;

    /// <summary>
    /// Settles, before anything else is handed out, which hands belong to the places they were put on: the first
    /// of the four things a hand can do. A place takes one hand and keeps the one it has. A hand belongs to its place
    /// from when that is within reach until the user lifts it, or the place has stayed well out of reach for
    /// <see cref="TakeAfter"/>, and the hand has come off it. An arm round somebody in a hug comes out of the hug
    /// first (see <see cref="UpdateHugHand"/>).
    /// </summary>
    private void ClaimPins(List<Member> members, bool allowed, float dt)
    {
        pinClaims.Clear();
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
                hand.Pinned = false;
        }

        // Hands that belong to a place already go first, so a place keeps the hand it has. A hand that has let go of
        // its place, and is still coming off it, does not: it goes with the fresh claims, so once another hand has
        // taken the place it cannot take it back, whatever the order of the scene.
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var member in members)
            {
                foreach (var hand in member.Hands)
                {
                    var owned = hand.PinOwner;
                    var holds = owned != null && !hand.PinLetGo;

                    // Under an emote the hand comes off its place, but goes on belonging to it, and nobody else's hand
                    // takes the place meanwhile: once the emote is over it goes straight back.
                    if (TakenAway(hand))
                    {
                        if (pass == 0 && holds && !pinClaims.Contains(owned!))
                            pinClaims.Add(owned!);
                        continue;
                    }

                    if (holds != (pass == 0))
                        continue;

                    // With placed hands switched off for this character, its hands are as if lifted; the places stay saved.
                    var used = hand.Setup.Enabled && member.Setup.PlacedHands;

                    // PinPlace says why there is no place to be had, also while this character itself is not drawn
                    // (as while the game redraws it for a new glamour), so the log never blames reach for that.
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

                    // The place it belongs to is not to be had this frame. Lifted by the user, put on another place,
                    // or switched off, it comes away at once. Well out of reach, or gone for a frame, it is kept a
                    // moment: an arm swinging past, or a frame without a pose, does not free it. While one of the two
                    // is not drawn, as while the game redraws a character for a new glamour, it waits as long as a
                    // hug does.
                    hand.PinLostFor += dt;
                    var putOn = StillPutOn(hand, owned);
                    var wait = why is PinMiss.NotDrawn or PinMiss.OtherNotDrawn ? HugAwayGrace : TakeAfter;
                    if (allowed && used && putOn && hand.PinLostFor < wait && !pinClaims.Contains(owned))
                    {
                        hand.Pinned = true;
                        pinClaims.Add(owned);
                        continue;
                    }

                    // It lets go: the hand comes off the place, and only once it is off is it free.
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

    /// <summary>
    /// The place the user put this hand on by dragging it there, when that place is here, offered and allowed;
    /// otherwise null, with <paramref name="why"/> saying in a few words what stands in the way. Whether the arm can
    /// get there is <see cref="PinInReach"/>.
    /// </summary>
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
                if (!spot.Setup.Enabled || !spot.Found)
                    continue;

                // An adult place takes a hand only with adult content on here, on the hand's player's side, and
                // when the hand was put there as on an adult place.
                if (spot.Adult && (!AllowAdult || !hand.Owner.Setup.Adult || !setup.PinAdult || hand.Owner.NoAdult || other.NoAdult))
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

    /// <summary>
    /// The arm can get to the place, and need not reach through the body for it. A hand takes a place only within
    /// reach; once it belongs there (<paramref name="keep"/>) it stays until the place is a good way out of reach,
    /// so the sway of an idle animation at the edge of reach never takes it away. In between the hand rests there as
    /// far as the arm gets, or hangs as the animation has it until the place comes back.
    /// </summary>
    private static bool PinInReach(HandState hand, SpotState spot, bool keep)
    {
        if (Vector3.Distance(hand.ShoulderWorld, spot.WorldPos) > hand.ReachWorld * (keep ? StayFactor : 1.02f))
            return false;

        return !FarSide(spot, hand, keep ? -0.35f : -0.25f);
    }

    /// <summary> True while the hand's setup still says it was put on this place. </summary>
    private static bool StillPutOn(HandState hand, SpotState spot)
        => string.Equals(hand.Setup.PinTo, spot.Owner.Label, StringComparison.Ordinal) && string.Equals(hand.Setup.PinSpot, spot.Setup.Name, StringComparison.Ordinal);

    /// <summary>
    /// True when a hand would have to reach through the body to a place: the place faces away from the hand's
    /// shoulder by more than <paramref name="margin"/> metres. A place on top, such as the head or a shoulder, is
    /// reached over and never counts as the far side, also from below.
    /// </summary>
    private static bool FarSide(SpotState spot, HandState hand, float margin)
    {
        var up = Vector3.Transform(Vector3.UnitY, spot.FrameRot);
        if (Vector3.Dot(spot.WorldOut, up) > 0.7f)
            return false;

        return Vector3.Dot(spot.WorldOut, hand.ShoulderWorld - spot.WorldPos) < margin;
    }

    // ---- hugs ----

    /// <summary>
    /// This hand goes round somebody this frame: its character hugs, and it holds and touches nothing. A hand put on
    /// a place during the hug stays in it until it has come out, and then goes to the place. A hand that is not round
    /// the other yet only joins a hug that is wanted, not one that is going.
    /// </summary>
    private static bool InHug(HandState hand)
        => hand.Standard && hand.Setup.Enabled && hand.Found && hand.Owner.HugPartner != null && hand.Owner.HugWeight > 0f && hand.Partner == null && hand.Spot == null
           && (hand.Hugging
               ? (hand.PinOwner == null && !TakenAway(hand)) || hand.Weight > LetGoBelow(hand)
               : hand.PinOwner == null && !TakenAway(hand) && ReferenceEquals(hand.Owner.HugWanted, hand.Owner.HugPartner));

    /// <summary> How long a hug takes to come in or go, in seconds. </summary>
    private static float HugFade(float blendTime) => MathF.Max(blendTime, 0.1f) * 2f;

    /// <summary>
    /// Whether two characters stand placed for a hug: chests close, the two turned toward each other, and each
    /// chest in front of the other rather than beside or behind it. Measured flat, in metres along each one's own
    /// front and side, and with the way each body faces as a whole rather than the line between two chest bones:
    /// that line swings round with every sway of an idle animation when two stand close, and two who walked right
    /// into each other would fall in and out of the hug with it. A hug in progress keeps on with a margin.
    /// </summary>
    /// <param name="apart"> True when they are too far apart even for a hug in progress: that ends it at once. </param>
    private static bool PlacedForHug(Vector3 chestA, Vector3 frontA, Vector3 chestB, Vector3 frontB, bool hugging, out float distance, out bool apart)
    {
        var between = chestB - chestA;
        distance = between.Length();
        apart = distance >= HugDistance * (hugging ? StayFactor : 1f);
        if (apart)
            return false;

        var flatA = new Vector3(frontA.X, 0f, frontA.Z);
        var flatB = new Vector3(frontB.X, 0f, frontB.Z);
        if (flatA.LengthSquared() < 1e-6f || flatB.LengthSquared() < 1e-6f)
            return false;

        flatA = Vector3.Normalize(flatA);
        flatB = Vector3.Normalize(flatB);

        // Turned toward each other: at most 60 degrees from face to face to begin, 80 to keep on.
        if (Vector3.Dot(flatA, flatB) > (hugging ? -0.17f : -0.5f))
            return false;

        // Each chest in front of the other's, give or take, and not off to one side.
        var flat = new Vector3(between.X, 0f, between.Z);
        var ahead = hugging ? -0.10f : 0.05f;
        var aside = hugging ? 0.35f : 0.25f;
        var sideA = new Vector3(flatA.Z, 0f, -flatA.X);
        var sideB = new Vector3(flatB.Z, 0f, -flatB.X);
        return Vector3.Dot(flat, flatA) >= ahead && MathF.Abs(Vector3.Dot(flat, sideA)) <= aside
            && Vector3.Dot(-flat, flatB) >= ahead && MathF.Abs(Vector3.Dot(flat, sideB)) <= aside;
    }

    /// <summary>
    /// How well two in a hug still stand for it, 0 to 1 (see <see cref="Member.HugHold"/>): 1 while they stand as a
    /// hug may begin, falling off smoothly as one turns away (from 60 degrees off face to face, gone by 105), and
    /// beyond the room <see cref="PlacedForHug"/> keeps a hug on in as one steps behind the other or off to one side.
    /// Turning is told by how each body faces as a whole, and stepping by a margin past what a hug keeps on through,
    /// so an idle sway changes nothing; how far apart the two are is left to the hug's own end.
    /// </summary>
    private static float HugHoldOf(Vector3 chestA, Vector3 frontA, Vector3 chestB, Vector3 frontB)
    {
        var flatA = new Vector3(frontA.X, 0f, frontA.Z);
        var flatB = new Vector3(frontB.X, 0f, frontB.Z);
        if (flatA.LengthSquared() < 1e-6f || flatB.LengthSquared() < 1e-6f)
            return 0f;

        flatA = Vector3.Normalize(flatA);
        flatB = Vector3.Normalize(flatB);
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

    /// <summary>
    /// Two who could hug stand roughly face to face, within half as far again as a hug begins: a hug between them is
    /// about to happen, and the hug comes before holding hands, so no new hold starts between them only to be let go
    /// again a moment later as the arms go round. Two side by side, facing the same way, or with hugs off on either
    /// side are not held back.
    /// </summary>
    private bool HugAhead(Member a, Member b)
    {
        if (!a.Setup.Hugs || !b.Setup.Hugs || ReferenceEquals(a, b) || !MayLink(a, b))
            return false;
        if (!Chest(a, out var chestA, out var frontA, out _, out _) || !Chest(b, out var chestB, out var frontB, out _, out _))
            return false;

        var between = chestB - chestA;
        if (between.Length() >= HugDistance * 1.5f)
            return false;

        var flatA = new Vector3(frontA.X, 0f, frontA.Z);
        var flatB = new Vector3(frontB.X, 0f, frontB.Z);
        if (flatA.LengthSquared() < 1e-6f || flatB.LengthSquared() < 1e-6f)
            return false;

        flatA = Vector3.Normalize(flatA);
        flatB = Vector3.Normalize(flatB);
        if (Vector3.Dot(flatA, flatB) > -0.5f)
            return false;

        // Each in front of the other, not beside.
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

    /// <summary> A body's chest, its front and its up, in the world; false when the body has no spine to tell. </summary>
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

        chest = editor.ToWorld(at.Pos);
        front = Vector3.Normalize(editor.DirectionToWorld(Vector3.UnitZ));
        up = Vector3.Normalize(editor.DirectionToWorld(Vector3.UnitY));
        height = chest.Y;
        return true;
    }

    /// <summary>
    /// Decides who hugs whom: two characters who both have hugs on, facing each other with their chests close, for
    /// a moment. Each character hugs one other at most, closest first. A hug that is on goes on while the two stay
    /// close: through an idle sway, a moment turned a little, or one of them not drawn for a moment; moving apart or
    /// switching hugs off ends it at once. Then each hug comes in, or goes, gently; it only comes in once the hands
    /// it has taken have let go of whatever they held.
    /// </summary>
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
                if (!a.Setup.Hugs)
                    continue;

                var hasA = Chest(a, out var chestA, out var frontA, out _, out _);
                for (var j = i + 1; j < members.Count; j++)
                {
                    // Switched off on either side, or not allowed: that ends a hug at once.
                    var b = members[j];
                    if (!b.Setup.Hugs || !MayLink(a, b))
                        continue;

                    var hugging = ReferenceEquals(a.HugPartner, b) && ReferenceEquals(b.HugPartner, a);
                    if (!hasA || !Chest(b, out var chestB, out var frontB, out _, out _))
                    {
                        // One of the two is not drawn for a moment, as while the game redraws a character: the hug
                        // waits for it a little instead of ending and beginning again.
                        if (hugging && Doubt(a, b, dt) < HugAwayGrace)
                            hugPairs.Add((0f, a, b));
                        else if (hugging)
                            a.HugWhy = b.HugWhy ??= "one of the two was gone";
                        continue;
                    }

                    var placed = PlacedForHug(chestA, frontA, chestB, frontB, hugging, out var distance, out var apart);
                    if (hugging)
                    {
                        // The arms come away as far as one of the two has turned away or stepped aside, before the
                        // hug itself ends; inside the room a hug keeps on in, this stays whole.
                        // Eased, so a quick turn takes the arms off over a moment rather than within a frame or two.
                        a.HugStance = b.HugStance = HugHoldOf(chestA, frontA, chestB, frontB);
                        a.HugHold = DeformMath.Ease(a.HugHold, a.HugStance, ref a.HugHoldVelocity, dt, HugHoldTime);
                        (b.HugHold, b.HugHoldVelocity) = (a.HugHold, a.HugHoldVelocity);

                        // A hug goes on through an idle sway or a moment of an emote; moving apart ends it at once.
                        if (placed)
                        {
                            a.HugDoubt = b.HugDoubt = 0f;
                        }
                        else if (apart || Doubt(a, b, dt) >= HugLetGoAfter)
                        {
                            a.HugWhy = b.HugWhy ??= apart
                                ? $"moved apart, chests {distance * 100f:F0} cm apart"
                                : $"no longer face to face for {HugLetGoAfter:0.0} s, chests {distance * 100f:F0} cm apart";
                            continue;
                        }

                        hugPairs.Add((distance * 0.5f, a, b));
                        continue;
                    }

                    if (!placed)
                        continue;

                    // On its way: from now on these two's hands take nothing new; the hug would only take it away.
                    if ((a.HugPartner is null || ReferenceEquals(a.HugPartner, b)) && (b.HugPartner is null || ReferenceEquals(b.HugPartner, a)))
                        a.HugPending = b.HugPending = true;

                    var key = a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);
                    var seconds = hugsNear.TryGetValue(key, out var near) && near.Step == stepCount - 1 ? near.Seconds + dt : 0f;
                    hugsNear[key] = (seconds, stepCount);
                    if (seconds < TakeAfter)
                        continue;

                    hugPairs.Add((distance, a, b));
                }
            }

            hugPairs.Sort(static (x, y) => x.Score.CompareTo(y.Score));
            foreach (var (_, a, b) in hugPairs)
            {
                if (a.HugWanted != null || b.HugWanted != null)
                    continue;

                a.HugWanted = b;
                b.HugWanted = a;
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
            // Changing whom it hugs: out of the old hug first, then into the new one.
            if (!ReferenceEquals(member.HugPartner, member.HugWanted) && (member.HugWeight <= 0.02f || member.HugPartner == null))
            {
                if (member.HugWanted != null)
                    Note?.Invoke($"{member.Label} hugs {member.HugWanted.Label}");
                else if (member.HugPartner != null)
                    Note?.Invoke($"{member.Label} lets go of the hug with {member.HugPartner.Label} ({member.HugWhy ?? WhyHugEnds(member, member.HugPartner, allowed)})");

                member.HugPartner = member.HugWanted;
                member.HugWeight = member.HugVelocity = 0f;
                member.HugIn = member.HugInVelocity = member.HugOver = member.HugOverVelocity = 0f;
                member.HugDoubt = 0f;
                member.HugHold = member.HugStance = 1f;
                member.HugHoldVelocity = 0f;
                member.HugToward = Vector3.Zero;
                hugLeans.Remove(member);
                lastLeans.Remove(member);
                if (member.HugPartner is { } partner)
                {
                    member.HugHigh = HugsHigh(member, partner);

                    // One head side for the two: the other's, when it has settled on this hug already; otherwise
                    // worked out by a rule that gives the same from either side, so who comes first does not matter.
                    member.HugLeft = ReferenceEquals(partner.HugPartner, member) ? partner.HugLeft : HugsLeft(member, partner);
                }
            }

            if (ReferenceEquals(member.HugWanted, member.HugPartner))
                member.HugWhy = null;
        }

        foreach (var member in members)
        {
            // The hug comes in once the hands it has taken have let go of what they held, and once the other has
            // come out of any hug before and into this one: a hug goes both ways or not at all. A hand put on a
            // place is not its, and stays where it was put.
            var other = member.HugPartner;
            var free = true;
            foreach (var hand in member.Hands)
            {
                if (hand.Standard && hand.PinOwner == null && (hand.Partner != null || hand.Spot != null))
                    free = false;
            }

            if (other == null || !member.Ready)
            {
                member.HugWeight = member.HugVelocity = 0f;
                member.HugIn = member.HugInVelocity = member.HugOver = member.HugOverVelocity = 0f;
                member.HugToward = Vector3.Zero;
            }
            else if (!other.Ready)
            {
                // The other is not drawn for a moment, as while the game redraws a character: while the hug waits for
                // it, this one's hug stays as it is, arms where they last went; once the wait is over, it goes at the
                // hug's own pace from there. It never drops in one frame.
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
        if (!member.Setup.Hugs || !partner.Setup.Hugs)
            return $"hugs switched off for {(!member.Setup.Hugs ? member.Label : partner.Label)}";
        if (!MayLink(member, partner))
            return "not one to link with";
        return member.HugWanted != null ? $"hugs {member.HugWanted.Label} instead" : "another hug came first";
    }

    /// <summary>
    /// Whether the two heads go to each one's own left in a hug: when the two stand a little off to each one's right,
    /// both heads pass on that side, which is each one's left. Otherwise both go to the right. How far off they stand
    /// is the mean of how far each stands to the other's side, which is the same seen from either of the two: so the
    /// two always settle on the same side, even when one stands turned.
    /// </summary>
    private static bool HugsLeft(Member member, Member partner)
    {
        if (!Chest(member, out var mine, out var front, out var up, out _) || !Chest(partner, out var theirs, out var theirFront, out var theirUp, out _))
            return false;

        var left = Vector3.Cross(up, front);
        var theirLeft = Vector3.Cross(theirUp, theirFront);
        var aside = 0.5f * (Vector3.Dot(theirs - mine, left) + Vector3.Dot(mine - theirs, theirLeft));
        return aside < -HugAsideOffset;
    }

    /// <summary> Whether a character's arms go over the other's shoulders: as chosen, or the taller one does. </summary>
    private static bool HugsHigh(Member member, Member partner)
    {
        switch (member.Setup.HugArms)
        {
            case HugArms.High:
                return true;
            case HugArms.Low:
                return false;
        }

        Chest(member, out _, out _, out _, out var mine);
        Chest(partner, out _, out _, out _, out var theirs);
        return MathF.Abs(mine - theirs) > 0.01f ? mine > theirs : member.Id < partner.Id;
    }

    /// <summary>
    /// Leans the upper bodies of characters in a hug toward each other until the chests meet, and turns each head
    /// to its own right (or both to their left, see <see cref="Member.HugLeft"/>), so the two faces go past each
    /// other. Where the two heads would come into each other, each body leans over to that side as well, so the
    /// heads pass cheek beside cheek; and where even that is not enough room, the two lean in less. Returns true
    /// when any body was moved.
    /// </summary>
    private bool LeanForHugs(List<Member> members, float blendTime, float dt)
    {
        // Every body as it was before anybody leaned this frame: each of the two leans half the way, whichever of
        // them comes first in the scene, and both work out the room for the heads from the same places.
        hugBodies.Clear();
        hugLeans.Clear();
        foreach (var member in members)
        {
            if (member.HugPartner != null && member.HugWeight > 0f && HugBodyOf(member, out var body))
                hugBodies[member] = body;
            else if (member.HugPartner == null)
                lastLeans.Remove(member);
        }

        // Characters gone from the scene are forgotten.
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

            // A hug on its way out leans no further, as when the other is drawn again too far off for a hug: the body
            // stays leaned as it was and straightens up as the hug fades.
            if (!ReferenceEquals(member.HugWanted, partner) && lastLeans.TryGetValue(member, out var going))
                hugLeans[member] = going;

            if (!hugLeans.TryGetValue(member, out var lean))
            {
                if (hugBodies.TryGetValue(partner, out var theirs) || HugBodyOf(partner, out theirs))
                {
                    var (forMe, forThem) = SolveHugLean(mine, theirs);
                    lean = forMe;
                    hugLeans[member] = forMe;
                    if (ReferenceEquals(partner.HugPartner, member) && hugBodies.ContainsKey(partner))
                        hugLeans[partner] = forThem;
                }
                else if (lastLeans.TryGetValue(member, out var last))
                {
                    // The other is not drawn for a moment: this body stays leaned as it was.
                    lean = last;
                }
                else
                {
                    continue;
                }
            }

            lastLeans[member] = lean;

            // Eased, so the lean follows smoothly as the two move, and never jumps.
            var time = MathF.Max(blendTime, 0.1f);
            member.HugIn = DeformMath.Ease(member.HugIn, lean.In, ref member.HugInVelocity, dt, time);
            member.HugOver = DeformMath.Ease(member.HugOver, lean.Over, ref member.HugOverVelocity, dt, time);

            var editor = member.Editor!;

            // Which way it leans turns round at a body's own pace too: the other drawn again a step to one side, or
            // beside or behind, would otherwise swing the upper body and the head round in one frame.
            if (lean.Toward != Vector3.Zero)
                member.HugToward = TurnFlat(member.HugToward, editor.DirectionToModel(lean.Toward), dt);

            var leaned = Quaternion.Identity;
            var spine = editor.Find("j_sebo_a");
            var angleIn = member.HugIn * member.HugWeight;
            var angleOver = member.HugOver * member.HugWeight;
            if (spine.Valid && editor.TryGet(spine, out var lower) && member.HugToward != Vector3.Zero && (angleIn > 1e-4f || angleOver > 1e-4f))
            {
                // In toward the other about the lower spine, and over to its head's side about the line toward the other.
                var toward = member.HugToward;
                var axis = Vector3.Cross(Vector3.UnitY, toward);
                if (axis.LengthSquared() > 1e-6f)
                {
                    leaned = Quaternion.CreateFromAxisAngle(Vector3.Normalize(toward), angleOver * lean.Aside) * Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angleIn);
                    editor.MoveSubtree(spine, lower.Pos, lower.Pos, leaned, includeSelf: true, exclude: BoneRef.None);
                    moved = true;
                }
            }

            // The head turns to its side, the right with its front toward -X, about the leaned body's up.
            var head = editor.Find("j_kao");
            if (head.Valid && editor.TryGet(head, out var face))
            {
                var turn = Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitY, leaned), -HugHeadTurn * MathF.PI / 180f * member.HugWeight * lean.Aside);
                editor.MoveSubtree(head, face.Pos, face.Pos, turn, includeSelf: true, exclude: BoneRef.None);
                moved = true;
            }
        }

        return moved;
    }

    /// <summary> How quickly the way a body leans in a hug follows the other round, in seconds, and how fast it turns at most, in degrees a second. </summary>
    private const float LeanTurnSettle = 0.08f, LeanTurnFastest = 240f;

    /// <summary>
    /// A flat direction in model space (about the model's up), turned from <paramref name="from"/> part of the way to
    /// <paramref name="to"/>: most of the way within a few times <see cref="LeanTurnSettle"/>, never faster than
    /// <see cref="LeanTurnFastest"/>. From nothing, it is <paramref name="to"/> at once.
    /// </summary>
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

        // Atan2 above is measured from +X toward +Z, which is a turn of minus that angle about +Y.
        return Vector3.Normalize(Vector3.Transform(from, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.Sign(angle) * step)));
    }

    /// <summary> A body in a hug as it is now, in the world; false when it has no spine to tell. </summary>
    private static bool HugBodyOf(Member member, out HugBody body)
    {
        body = default;
        if (!Chest(member, out var chest, out _, out var up, out _))
            return false;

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

        body = new HugBody(pivot, chest, up, ChestDepth(editor, editor.ToModel(chest)), canLean, hasHead, head, neck, size, member.HugLeft ? -1f : 1f);
        return true;
    }

    /// <summary>
    /// How far the chest skin is in front of the chest bone, in metres: at least half of <see cref="HugTouching"/>,
    /// more for a chest that stands out, which the chest bones in front of the spine tell, by where they are and
    /// how large they are made.
    /// </summary>
    private static float ChestDepth(PoseEditor editor, Vector3 chestModel)
    {
        var depth = HugTouching * 0.5f;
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

    /// <summary>
    /// How far each of two bodies in a hug leans in and over. Each leans in half the way the two chests are apart
    /// beyond touching. When the two heads would then come into each other, both lean over to their head's side
    /// (their own right, or both their left) just as far as gives the heads room; and when leaning over as far as it
    /// goes is not enough, both lean in less.
    /// Every step of this follows smoothly from where the two bodies are, so nothing jumps from frame to frame.
    /// </summary>
    private static (HugLean A, HugLean B) SolveHugLean(HugBody a, HugBody b)
    {
        // Both heads go to the same side of their own, so they pass each other. The two settle on one side together
        // when the hug starts (HugsLeft); this only matters for a hug that goes one way, as while one of the two is
        // still coming out of another.
        b = b with { Aside = a.Aside };
        var inA = ChestLean(a, b, out var towardA);
        var inB = ChestLean(b, a, out var towardB);
        if (!a.HasHead || !b.HasHead || towardA == Vector3.Zero || towardB == Vector3.Zero)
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
            // The least leaning over that gives the heads room.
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
            // Over as far as it goes, and in only as far as leaves the heads room.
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

        return (new HugLean(inA * share, over, towardA, a.Aside), new HugLean(inB * share, over, towardB, a.Aside));
    }

    /// <summary> How far a body leans in so its chest meets the other's halfway, in radians, and the flat way toward the other. </summary>
    private static float ChestLean(in HugBody mine, in HugBody theirs, out Vector3 toward)
    {
        toward = Vector3.Zero;
        var between = theirs.Chest - mine.Chest;
        var flat = between - mine.Up * Vector3.Dot(between, mine.Up);
        var height = Vector3.Distance(mine.Pivot, mine.Chest);
        if (!mine.CanLean || flat.LengthSquared() <= 1e-6f || height <= 0.02f)
            return 0f;

        toward = Vector3.Normalize(flat);
        var gap = MathF.Max(0f, flat.Length() - mine.Depth - theirs.Depth) * 0.5f;
        return MathF.Min(MathF.Atan2(gap, height), HugLeanMost * MathF.PI / 180f);
    }

    /// <summary>
    /// How much room the two heads have once both bodies lean as given: 0 or more when neither head is in the other,
    /// nor in the other's neck. A head needs more room straight in front of the other, where the faces are, than
    /// beside it, cheek by cheek, or above it; and the closer the two are in front and above, the further aside, to
    /// each one's head's side, they have to be. It grows steadily as the bodies lean over, and as they lean in less.
    /// </summary>
    private static float HeadRoom(in HugBody a, in HugBody b, Vector3 towardA, Vector3 towardB, float inA, float inB, float over)
    {
        var headA = LeanedHead(a, towardA, inA, over, out var neckA);
        var headB = LeanedHead(b, towardB, inB, over, out var neckB);
        var r = HeadRadius * 0.5f * (a.Size + b.Size);

        // The other's head is to be on this one's left, which is where both go when they lean over to their right;
        // or on its right, when both go to their left.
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

    /// <summary>
    /// How far aside one head is beyond what it needs, in head widths: the closer it is in front and above, the
    /// further aside it has to be, up to a whole <paramref name="beside"/> when it is in the same place. The need
    /// eases off to nothing at the edge of the room in front and above, without a sudden end that would make the
    /// heads jump as the two come closer or move apart.
    /// </summary>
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

    /// <summary>
    /// How fast an arm goes over to where it should be after waiting for somebody who was not drawn for a moment, in
    /// metres a second on average at the most, and the least time that takes, in seconds. It starts and ends gently,
    /// so at its fastest it goes half as fast again.
    /// </summary>
    private const float CatchUpSpeed = 1f, CatchUpLeast = 0.3f;

    /// <summary>
    /// One more frame of an arm going over from where it waited (<paramref name="from"/>) to where it should be now
    /// (<paramref name="to"/>): <paramref name="left"/> falls from 1 to 0 over a time set by how far that is (see
    /// <see cref="CatchUpSpeed"/>), slowed by <paramref name="go"/> (0 to 1, 0 holds it where it is).
    /// Returns the share of the way from one to the other, starting and ending gently.
    /// </summary>
    /// <param name="length"> How long the way it goes is, when that is not straight across; negative: straight across. </param>
    private static float CatchUp(ref float left, ref float time, Vector3 from, Vector3 to, float go, float dt, float length = -1f)
    {
        // Longer if what it goes to moves further off meanwhile, never shorter.
        time = MathF.Max(time, MathF.Max(CatchUpLeast, (length >= 0f ? length : Vector3.Distance(from, to)) / CatchUpSpeed));

        left = MathF.Max(0f, left - Math.Clamp(go, 0f, 1f) * MathF.Max(dt, 0f) / time);
        if (left <= 0f)
            time = 0f;

        return DeformMath.SmoothStep(0f, 1f, 1f - left);
    }

    /// <summary> How far a hug arm reaches at most, as a share of the straight arm, and how far in it starts to fall short of a back further away, gently. </summary>
    private const float HugReachMost = 0.98f, HugReachSoft = 0.88f;

    /// <summary>
    /// The point a wrist is to go to, or failing that the point toward it from the shoulder the arm can get to
    /// without locking straight: from <see cref="HugReachSoft"/> of <paramref name="length"/> (the straight arm) on
    /// it gets there less and less, and never past <see cref="HugReachMost"/>. An arm held out straight toward a back
    /// beyond its reach, as while the other turns away, would otherwise lock, and then bend all at once the moment
    /// the back came within reach again. An arm the animation itself holds straighter than that keeps that much room
    /// as the hold fades (<paramref name="weight"/>), so it ends exactly where the animation has it. Any space, as
    /// long as all the points are in the same one.
    /// </summary>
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

    /// <summary>
    /// One of the game's hands of a character in a hug: round the other's back, high or low, on the side of the
    /// other that is on this hand's side, palm flat against the back. The elbow goes round the outside of the other
    /// body, not through it.
    /// </summary>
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

            // An arm that goes round as the hug begins goes with it; one that comes to a hug already in eases in.
            hand.FollowsHug = member.HugWeight < 0.05f;
            hand.Weight = hand.WeightVelocity = 0f;
        }

        hand.Holding = false;
        var emote = TakenAway(hand);
        if (hand.PinOwner != null || emote)
        {
            // Put on a place during the hug: the arm comes out of the hug as a hug fades, and only then goes there. Under
            // an emote it comes out sooner, and joins the hug again once the emote is over.
            hand.FollowsHug = false;
            hand.Weight = MathF.Min(member.HugWeight, DeformMath.Ease(hand.Weight, 0f, ref hand.WeightVelocity, dt, emote ? LetGoForEmote(hand, blendTime) : HugFade(blendTime)));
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
            // Coming to the hug late, or back to it: in at the hug's own pace, then along with it.
            hand.Weight = MathF.Min(member.HugWeight, DeformMath.Ease(hand.Weight, member.HugWeight, ref hand.WeightVelocity, dt, HugFade(blendTime)));
            hand.FollowsHug = hand.Weight >= member.HugWeight - 1e-4f;
        }

        if (hand.Weight <= 0f)
            return;

        Vector3 target, palmWorld = Vector3.Zero, fingersWorld = Vector3.Zero;
        if (theirs != null)
        {
            var bone = member.HugHigh ? theirs.Find("j_sebo_c") : theirs.Find("j_sebo_a");
            if (member.HugHigh && !bone.Valid)
                bone = theirs.Find("j_sebo_b");
            if (!bone.Valid || !theirs.TryGet(bone, out var at))
                return;

            // The other's side on this hand's side when the two face each other, and their back: the right hand goes
            // to their left. It stays on that side of their body however the two turn, so it never swaps sides in
            // one frame; turned well away, the hug has let the arms go by then (HugHold).
            var theirLeft = theirs.DirectionToWorld(Vector3.UnitX);
            var side = hand.IsRight ? theirLeft : -theirLeft;
            var back = theirs.DirectionToWorld(-Vector3.UnitZ);
            var scale = theirs.WorldPerModel;
            var spot = theirs.ToWorld(at.Pos) + side * (0.11f * scale) + back * (0.07f * scale);
            var outward = Vector3.Normalize(back * 0.85f + side * 0.5f);
            target = spot + outward * (HandShape.HalfThickness * hand.PalmLength);
            palmWorld = -outward;
            var on = spot - hand.ShoulderWorld;
            var flat = on - outward * Vector3.Dot(on, outward);
            if (flat.LengthSquared() > 1e-6f)
                fingersWorld = Vector3.Normalize(flat);

            // Back from a moment away: over from where the arm waited at an arm's own pace, however far the other
            // is now. Only as far as the hug is still wanted and the two still stand for it: drawn again turned
            // away, beside or far off, the arm stays where it waited and goes with the hug as it fades.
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
            // The other is not drawn for a moment: the arm stays where it last went, and goes over from there once
            // the other is drawn again.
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

        // The elbow out to this arm's side and a little down, round the other body.
        var sideHint = new Vector3(hand.IsRight ? -1f : 1f, -0.35f, -0.1f);
        hand.Pull = Vector3.Distance(hand.GripWorld, target) * hand.Weight;
        // Never locked straight (see WithinReach), so it never bends all at once either. From where the hand was kept
        // clear of another, while that still fades (see KeepClear).
        var shortfall = WriteArm(hand, editor.ToModel(Vector3.Lerp(ClearFrom(hand), target, hand.Weight)), palmTarget, fingersTarget, facing, hand.Weight, stepCount, dt, sideHint, softReach: true);
        hand.ClearShown = hand.Clear * (1f - hand.Weight);
        if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
            CurlFingers(hand, MathF.Min(Math.Clamp(hand.Setup.FingerCurl, 0f, 1f), TouchCurl) * hand.Weight);

        hand.Holding = true;
        hand.MeetWorld = target;
        hand.Shortfall = shortfall * editor.WorldPerModel;
    }

    /// <summary>
    /// Decides which hands rest on which spots: first the hands put on a place, which ClaimPins settled; then free
    /// hands that reach out on their own, last of the four (see MayTake). A hand reaches only for spots on characters
    /// it may link with, within its reach and on the side the skin faces, one hand to a spot, closest first; and only
    /// once it has stayed close a moment.
    /// </summary>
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

        // A hand put somewhere by the user goes there first, and that place is taken.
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
                    if (ReferenceEquals(other, member) || !other.Ready || !MayLink(member, other))
                        continue;

                    foreach (var spot in other.Spots)
                    {
                        if (!spot.Setup.Enabled || !spot.Found || spot.Wanted != null || pinClaims.Contains(spot) || (spot.Adult && (!AllowAdult || !member.Setup.Adult || member.NoAdult || other.NoAdult)))
                            continue;

                        // A spot it let go of for an emote counts as still touched, and is taken again without waiting.
                        var touching = ReferenceEquals(hand.Spot, spot);
                        var resume = !touching && ReferenceEquals(hand.ResumeSpot, spot);
                        var gap = touching && hand.HeldGap >= 0f ? hand.HeldGap : Vector3.Distance(hand.GripWorld, spot.WorldPos);
                        if (gap >= reach * (touching || resume ? StayFactor : 1f))
                            continue;

                        // An arm cannot rest a hand where it cannot reach, nor on the far side of a body.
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
            foreach (var key in new List<(int, int)>(spotsNear.Keys))
            {
                if (spotsNear[key].Step < stepCount)
                    spotsNear.Remove(key);
            }
        }
    }

    /// <summary>
    /// A hand resting on a spot: the palm flat against the skin, the fingers pointing on the way the arm reached,
    /// closed a little over the body. It takes hold and lets go as a hold does, through the same arm.
    /// </summary>
    private void UpdateTouch(HandState hand, float blendTime, float dt)
    {
        hand.Holding = false;
        hand.Hugging = false;

        // Changing spots: lift the hand off the old one first, then rest it on the new one.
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
        }
        else if (hand.Spot != null && ReferenceEquals(hand.Spot, hand.WantedSpot))
        {
            // Reached out to on its own and then put there by the user, it is placed from now on; lifted by the user
            // and kept there by reaching out, it is no longer.
            hand.SpotPinned = hand.Pinned && ReferenceEquals(hand.Spot, hand.PinOwner);
        }

        var spot = hand.Spot;
        if (spot == null || !hand.Found || !hand.Owner.Ready)
        {
            hand.Weight = hand.WeightVelocity = 0f;
            hand.TouchTargetValid = hand.SkinWrapSet = false;
            return;
        }

        var editor = hand.Owner.Editor!;
        var fold = hand.ReachWorld * FoldShare;
        var side = RoundSide(hand, editor);
        if (!spot.Found || !spot.Owner.Ready)
        {
            // The place's owner is not drawn for a moment, as while the game redraws a character for a new glamour.
            // While the place keeps the hand, it stays where it last went, as strong as it was; once the place lets
            // go of it, it comes away from there at the pace of letting go. It never drops in one frame.
            if (!hand.TouchTargetValid)
            {
                hand.Weight = hand.WeightVelocity = 0f;
                hand.SkinWrapSet = false;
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

        var gap = Vector3.Distance(hand.GripWorld, spot.WorldPos);
        var reach = hand.Pinned ? 10f : MathF.Max(hand.Setup.TouchDistance, 0.05f);
        var agreed = ReferenceEquals(hand.WantedSpot, spot);

        // As with a hold: a swing of the arm counts only slowly, the other character moving away at once.
        var apart = Vector3.Distance(hand.ShoulderWorld, spot.WorldPos);
        if (!agreed || hand.HeldGap < 0f)
            hand.HeldGap = gap;
        else
            hand.HeldGap = MathF.Min(gap, hand.HeldGap + reach * HeldGapGrowth * dt + MathF.Max(0f, apart - hand.LastShoulders));
        hand.LastShoulders = apart;

        var outOfReach = MathF.Max(0f, apart - hand.ReachWorld * 0.99f);
        var stretch = 1f - DeformMath.SmoothStep(reach * 0.85f, reach, hand.HeldGap);
        var desired = agreed ? stretch * (1f - DeformMath.SmoothStep(0.02f, 0.08f, outOfReach)) : 0f;

        // The palm against the skin: the hand stops half its thickness out from it, palm facing in. On a chest's measured
        // outer skin, on that.
        var onSkin = spot.WorldPos;
        if (spot.ProfileShare > 0f)
        {
            var facing = spot.WorldOut;
            onSkin = RaiseOntoSkin(spot.Owner, onSkin, ref facing);
        }

        var target = onSkin + spot.WorldOut * (HandShape.HalfThickness * hand.PalmLength);

        var fade = desired < hand.Weight ? TakenAway(hand) ? LetGoForEmote(hand, blendTime) : blendTime + MathF.Min(hand.Pull * 1.5f, 0.9f) : blendTime;
        var had = hand.Weight;
        hand.Weight = DeformMath.Ease(hand.Weight, desired, ref hand.WeightVelocity, dt, TouchFade(hand, fade, hand.TouchTargetValid ? hand.TouchTarget : target, side, out var way));

        // Going onto the place, never faster along the way than a hand goes (see TouchPaceMost).
        if (hand.Weight > had && dt > 0f && float.IsFinite(way) && way > 0.05f && (hand.Weight - had) * way > TouchPaceMost * dt)
            (hand.Weight, hand.WeightVelocity) = (had + TouchPaceMost * dt / way, TouchPaceMost / way);
        hand.Gap = gap;
        if (hand.Weight <= 0f)
        {
            hand.TouchTargetValid = hand.FoldHeld = hand.SkinWrapSet = false;
            hand.TouchCatchUp = hand.TouchCatchUpTime = 0f;
            return;
        }

        var palm = -spot.WorldOut;

        // The fingers go on the way the arm reached, laid flat on the skin.
        var fingers = Vector3.Zero;
        var on = spot.WorldPos - hand.ShoulderWorld;
        var flat = on - spot.WorldOut * Vector3.Dot(on, spot.WorldOut);
        if (flat.LengthSquared() > 1e-6f)
            fingers = Vector3.Normalize(flat);

        // A place that comes about as close to the hand's own shoulder as the arm folds, as when two stand inside each
        // other, cannot be followed: the way to it may turn right round from one frame to the next as it goes by. The
        // hand stays where it last went, moving with its own body, instead of following it round; once the place is
        // further off again, it goes over to it as after a moment away, round the shoulder rather than through it.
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

        // Waiting where it went, or going over from there, the hand keeps the palm and fingers it had in its own body's
        // space as far as it has still to go, rather than lying as on the skin from wherever the forearm points meanwhile.
        hand.TouchApproach = hand.FoldHeld ? 1f : 0f;

        // Back from a moment while the place's owner was not drawn, or from close by the shoulder: over from where
        // the hand waited at an arm's own pace, however far the place is now; while the place no longer wants it,
        // it stays where it waited.
        if (!hand.FoldHeld && hand.TouchCatchUp > 0f && hand.TouchTargetValid)
        {
            // Timed by the way it goes, which may be round the shoulder, not by the line straight across.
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

    /// <summary>
    /// How close to its own shoulder a hand may be put at the least, as a share of the arm's reach: about as close as
    /// an arm folds. Closer, which way the arm points has no settled answer, and a place passing by there would turn
    /// the arm right round from one frame to the next.
    /// </summary>
    private const float FoldShare = 0.3f;

    /// <summary>
    /// Where the hand goes for a point: the point itself, or for one closer to the shoulder than
    /// <see cref="FoldShare"/> of the arm's reach, that far out the same way.
    /// </summary>
    private static Vector3 OutOfShoulder(HandState hand, Vector3 target)
    {
        var fold = hand.ReachWorld * FoldShare;
        var from = target - hand.ShoulderWorld;
        var distance = from.Length();
        return distance >= fold || distance < 1e-5f || !(fold > 0f) ? target : hand.ShoulderWorld + from * (fold / distance);
    }

    /// <summary>
    /// Where a resting hand goes for a point, and so where its way there and back ends: <see cref="OutOfShoulder"/>,
    /// and for a point near the edge of the arm's reach or beyond it, the point toward it the arm gets to without
    /// locking straight, as a hug's arm (see <see cref="WithinReach"/>). The way from where the animation has the hand
    /// then stays within reach all along, so the arm never locks straight on the way and bends all at once as the
    /// hand comes back within reach, as when a place is carried off out of reach and the hand lets go.
    /// </summary>
    private static Vector3 InReach(HandState hand, Vector3 target)
        => WithinReach(hand.ShoulderWorld, OutOfShoulder(hand, target), hand.ReachWorld, 0f, 1f);

    /// <summary>
    /// The point <paramref name="share"/> of the way from <paramref name="from"/> to <paramref name="to"/>: straight
    /// across, as a hand goes, unless that passes close by <paramref name="centre"/> (the hand's own shoulder), within
    /// <paramref name="near"/>; then more and more round it instead, the way from the centre and the distance
    /// from it each going over by that share. A hand going from one side of its shoulder to the other so never passes
    /// through it, where the way from the shoulder would turn right round in a frame. Which way round: see
    /// <see cref="RoundWay"/>, with <paramref name="side"/> from <see cref="RoundSide"/>.
    /// </summary>
    /// <remarks>
    /// On the first bit of the way, nearest <paramref name="from"/> (where the animation has the hand), the hand also
    /// keeps its distance from the shoulder going over evenly rather than coming nearer at once, as straight across
    /// it would: an arm the animation holds almost straight bends a lot for a little of that, so a hand all but let go
    /// would still have its elbow well off the animation's, and drop it there in one frame as the hand is handed over.
    /// </remarks>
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

        // Straight across never comes further from the centre than that distance, only nearer.
        var distance = la + (lb - la) * share;
        var first = 1f - DeformMath.SmoothStep(0f, RoundFirst, share);
        var outward = straight - centre;
        var length = outward.Length();
        if (first > 0f && length > 1e-4f)
            straight = Vector3.Lerp(straight, centre + outward * (distance / length), first);

        // How close the straight way passes by the centre.
        var round = 1f - DeformMath.SmoothStep(near * 0.5f, near, Vector3.Distance(Closest(from, to, centre), centre));
        if (round <= 0f)
            return straight;

        var way = RoundWay(a / la, b / lb, share, side);
        return Vector3.Lerp(straight, centre + way * distance, round);
    }

    /// <summary>
    /// The way from the shoulder <paramref name="share"/> of the way round from one way to another (unit
    /// directions): the shorter way round, unless the two are close to opposite. Then which way is shorter has no
    /// settled answer, and the smallest change to either could send the hand round the other side, behind the back as
    /// readily as in front; so the closer to opposite they are, the more it goes round on <paramref name="side"/>
    /// instead (in front of the body), and wholly so once they are opposite.
    /// </summary>
    private static Vector3 RoundWay(Vector3 from, Vector3 to, float share, Vector3 side)
    {
        var across = to - from;
        var length = across.LengthSquared();
        if (length < 1e-8f)
            return to;

        // The middle of the way round: half way round the shorter way, pulled over to the side given as the two come
        // close to opposite. Both lie at a right angle to the line across, so the middle is as far from each end.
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

        // Through the middle without a corner: turned toward the middle and from it on, and from one of those to the
        // other, each by the same share. With the middle half way round the shorter way, that is the shorter way at
        // an even pace.
        var mid = Vector3.Normalize(middle);
        return TurnShare(TurnShare(from, mid, share), TurnShare(mid, to, share), share);
    }

    /// <summary> How much of the way, from where the animation has the hand, keeps its distance from the shoulder going over evenly in any case (see <see cref="Round"/>). </summary>
    private const float RoundFirst = 0.12f;

    /// <summary> Unit direction <paramref name="from"/> turned <paramref name="share"/> of the way to <paramref name="to"/>. </summary>
    private static Vector3 TurnShare(Vector3 from, Vector3 to, float share)
        => DeformMath.TurnToward(from, to, DeformMath.AngleDegrees(from, to) * share);

    /// <summary>
    /// The side a hand goes round its own shoulder on when either way would do (see <see cref="RoundWay"/>): in front
    /// of its body, a little up and out to the hand's own side, as an arm swings. World direction.
    /// </summary>
    private static Vector3 RoundSide(HandState hand, PoseEditor editor)
        => editor.DirectionToWorld(new Vector3(hand.IsRight ? -0.25f : 0.25f, 0.5f, 1f));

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

    /// <summary>
    /// How fast a hand goes onto a place and off it again, in metres a second on average along the way it goes, at
    /// the most: an arm's own pace. At its fastest (see DeformMath.Ease) it goes about 1.75 times as fast.
    /// </summary>
    private const float TouchPace = 1.5f;

    /// <summary>
    /// How long a hand takes to rest on a place or come off it: <paramref name="fade"/>, or longer when the way
    /// between where the animation has the hand and the place is long, as round its own shoulder, so it never goes
    /// faster than <see cref="TouchPace"/> on average however far that is.
    /// </summary>
    private static float TouchFade(HandState hand, float fade, Vector3 target, Vector3 side) => TouchFade(hand, fade, target, side, out _);

    /// <summary> The same, with how long the way is, in metres (not a number where it cannot be told). </summary>
    private static float TouchFade(HandState hand, float fade, Vector3 target, Vector3 side, out float length)
    {
        length = RoundLength(hand.ShoulderWorld, hand.GripWorld, InReach(hand, target), hand.ReachWorld * FoldShare, side);
        return float.IsFinite(length) ? MathF.Max(fade, length / TouchPace) : fade;
    }

    /// <summary>
    /// How fast a hand goes onto a place at its fastest, in metres a second along the way it goes: a little under what
    /// its easing alone comes to (see <see cref="TouchPace"/>), so the middle of a long reach, as up from a hanging arm
    /// to the head of somebody walking past, is not the one frame the hand goes 8 cm in.
    /// </summary>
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

        // Fading moves the point the hand goes to, so the arm's bones always keep their length; never into the
        // shoulder. Never locked straight either, as a hug's arm (see WithinReach): a place going out of reach would
        // otherwise lock the arm in one frame, and bend it all at once as it came back.
        // The palm on the skin as a hand on skin lies (see HandShape.OnSkin): fingers on from the forearm, the wrist as a
        // wrist goes, rather than fingers on the way the arm reached and the wrist bent back to get them there.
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
                ? GripOf(spot, skin, -palm, editor)
                : new GripSurface { Point = editor.ToModel(skin), Normal = lie.Normal };
        }

        // From where the hand was kept clear of another, while that still fades (see KeepClear).
        var point = Round(hand.ShoulderWorld, ClearFrom(hand), InReach(hand, target), hand.Weight, hand.ReachWorld * FoldShare, RoundSide(hand, editor));
        hand.Pull = Vector3.Distance(hand.GripWorld, point);
        // Kept out of large breasts, its own body's and those of the body it rests on, as an act's arm is.
        var room = hand.Spot is { Found: true } on && on.Owner.Ready ? RoomFor(hand, on.Owner, on) : RoomFor(hand, null, null);
        var shortfall = WriteArm(hand, editor.ToModel(point), palmTarget, fingersTarget, facing, hand.Weight, stepCount, dt, softReach: true, lie: lie, room: room);
        hand.ClearShown = hand.Clear * (1f - hand.Weight);

        // Fingers resting on a body close only a little; on a chest's measured outer skin, opened where they would be in it.
        // While that skin is not there to go by (its owner redrawn, the hand waiting or on its way over), what was opened
        // closes back softly.
        if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
            CurlFingers(hand, MathF.Min(Math.Clamp(hand.Setup.FingerCurl, 0f, 1f), TouchCurl) * hand.Weight);
        if (hand.HasPalm && facing && hand.Spot is { Found: true, ProfileShare: > 0f } rested && rested.Owner.Ready && !hand.FoldHeld && hand.TouchApproach <= 0f)
            FingersOffSkin(hand, rested, target + palm * (HandShape.HalfThickness * hand.PalmLength), -palm, hand.SkinWrap, ref hand.SkinWrapSet, hand.Weight * rested.ProfileShare, dt);
        else if (hand.HasPalm)
            FadeSkinWrap(hand, hand.SkinWrap, ref hand.SkinWrapSet, hand.Weight, dt);
        else
            hand.SkinWrapSet = false;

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

        // Changing partners: let go of the old hand first, then take the new one. Under an emote all the way, as the
        // emote's arm may be far from the hold by then.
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
        // (A hand that holds nothing is drawn where KeepClear has it: see Step.)
        if (partner == null || !hand.Found || !partner.Found || !hand.Owner.Ready || !partner.Owner.Ready)
        {
            hand.Weight = hand.WeightVelocity = 0f;
            return;
        }

        // Both hands have to agree, and the hold loosens smoothly as they drift toward the grab distance.
        var gap = Vector3.Distance(hand.GripWorld, partner.GripWorld);
        var grab = GrabOf(hand, partner);
        var agreed = ReferenceEquals(partner.Partner, hand) && ReferenceEquals(hand.Wanted, partner);
        var meet = MeetingPoint(hand, partner, out var outOfReach);

        // Aside from another pair's hold (see ClearHolds), as far as both arms still reach. Only where the hands
        // go: which hands hold, and how firmly, goes by where the animation has them.
        var unmoved = meet;
        if (hand.MeetAside != Vector3.Zero && ReferenceEquals(partner.Partner, hand) && hand.MeetAside == partner.MeetAside)
        {
            meet += hand.MeetAside;
            for (var pass = 0; pass < 8; pass++)
                meet = (Pull(meet, hand) + Pull(meet, partner)) * 0.5f;
        }

        // The hold loosens as the hands get further apart than it allows. How far apart counts follows the
        // animation at once when the hands come closer, but takes in only slowly that an arm swings away: an
        // emote throwing an arm out for a moment does not drop the hold. When the two characters move apart,
        // that counts straight away.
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

        // Walking hand in hand, the hold stays firm all the way to the grab distance and loosens in the margin a hold
        // that is on keeps (see WalkLagFirm), so arms swinging wide as both walk, or one a step behind round a bend, do
        // not loosen it every step.
        var (firmTo, looseAt) = WalkHolds(hand, partner) ? (grab + WalkLagFirm, grab + WalkLagMost) : (grab * 0.85f, grab);
        var stretch = 1f - DeformMath.SmoothStep(firmTo, looseAt, hand.HeldGap);

        // But not past what an arm can be dragged from where the animation has it and still look like an arm: not
        // too far, and not turned round against the pose, as an arm raised overhead pulled down to a hand below.
        if (hand.HeldGap < gap)
        {
            var dragged = MathF.Max(DeformMath.SmoothStep(DragMost * 0.7f, DragMost, hand.Pull), DeformMath.SmoothStep(90f, 130f, hand.Swing));
            stretch = MathF.Min(stretch, MathF.Max(1f - DeformMath.SmoothStep(firmTo, looseAt, gap), 1f - dragged));
        }

        // No straining: where the arms cannot bring the hands together, they do not try; nor walking hand in hand where
        // they could only meet with an arm folded up or wrung back (see Comfortable). Walking hand in hand they loosen at
        // once as the arms fall short: a companion walking further out for its size holds on that much further apart (see
        // GrabOf), and only how far the arms reach then says when the hands part.
        var (shortFrom, shortTo) = WalkHolds(hand, partner) ? (0f, WalkShortTo) : (0.02f, 0.08f);
        var desired = agreed ? stretch * (1f - DeformMath.SmoothStep(shortFrom, shortTo, outOfReach)) : 0f;
        var wringing = false;
        if (WalkHolds(hand, partner))
        {
            var strain = MathF.Max(Strain(hand, meet), Strain(partner, meet));

            // An arm that could only hold on with its elbow bent round the wrong way, a much smaller one holding a much
            // bigger one's hand behind it, is as strained as any.
            var wrung = MathF.Max(hand.WrungStep >= stepCount - 1 ? hand.Wrung : 0f, partner.WrungStep >= stepCount - 1 ? partner.Wrung : 0f);
            // That counts at once, not over a moment: the arm is wrung this frame.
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

        // Letting go of a hand held far from where the animation has it takes longer, so the arm swings back to
        // the animation instead of snapping to it.
        // Under an emote, its own or the other's, both hands let go at the emote's quicker pace, and together. Just so
        // walking hand in hand, when one of the two turns away or falls behind (see Paired): each hand goes back with its
        // own body, as it turns, not after the other's.
        // And an arm being wrung eases off at that pace too, before it is wrung further; so does one that went up
        // behind its shoulder (see UpBehind).
        // Walking hand in hand, an arm that reaches further out for the other hand, as to a bigger companion's, takes
        // hold the longer for it, as it lets go the longer, so it goes there instead of snapping there.
        var turnedApart = !agreed && WalkHolds(hand, partner) && !Paired(hand, partner, keep: true);
        var fade = desired < hand.Weight
            ? TakenAway(hand) || TakenAway(partner) || turnedApart || wringing || ArmsRest(hand, partner) ? LetGoForEmote(hand, blendTime) : blendTime + MathF.Min(hand.Pull * 1.5f, 0.9f)
            : WalkHolds(hand, partner) ? blendTime + MathF.Min(Vector3.Distance(hand.GripWorld, meet) * WalkReachSlower, WalkReachSlowest) : blendTime;

        // Wrists that would have to turn too far come back round unhurried, the way they went.
        if (desired < hand.Weight && TooFar(hand, partner))
            fade = MathF.Max(fade, TooFarFade);
        hand.Weight = DeformMath.Ease(hand.Weight, desired, ref hand.WeightVelocity, dt, fade);
        hand.Gap = gap;
        if (hand.Weight <= 0f)
            return;

        var editor = hand.Owner.Editor!;

        // Palm against palm: each palm turns to face the other, each hand stays on its own side of the meeting
        // point by half its thickness so the two touch instead of sitting inside each other, and by half the room
        // the balls of the thumbs take between them, and the hands lie across each other so the fingers have
        // somewhere to close.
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

        // Letting go for an emote: from where the hold had the hand as it began, not after the other hand. Just as when
        // the two walking hand in hand turn apart: the arm does not follow the other hand round behind on its way back.
        var forEmote = desired < hand.Weight && (TakenAway(hand) || TakenAway(partner) || turnedApart);
        if (forEmote && hand.LetGoShare <= 0f)
        {
            // Two that turned apart: from where the hold had the hand last frame, before a body snapped round.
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

        // Fading moves the point the hand goes to, so the arm's bones always keep their length.
        // (From where the hand was kept clear of another, while that still fades: see KeepClear.)
        var shortfall = WriteArm(hand, editor.ToModel(Vector3.Lerp(ClearFrom(hand), target, hand.Weight)), palmTarget, fingersTarget, facing, hand.Weight, stepCount, dt, forHold: true);
        hand.ClearShown = hand.Clear * (1f - hand.Weight);

        // Palm to palm the fingers close onto the other hand once its arm too is where it goes (CloseHeldFingers);
        // otherwise as far as they are set to.
        if (facing)
            hand.Clasp = Math.Clamp(hand.Setup.FingerCurl / ClaspCurl, 0f, 1f) * hand.Weight;
        else if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
            CurlFingers(hand, Math.Clamp(hand.Setup.FingerCurl, 0f, 1f) * hand.Weight);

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

    /// <summary>
    /// How little of a hand's hold or touch is left when it is let go of and the next may begin: a sliver as a rule, but
    /// nothing at all under an emote, whose arm may be far from the hold by then, so that last sliver would show.
    /// </summary>
    private static float LetGoBelow(HandState hand, HandState? partner = null)
        => TakenAway(hand) || (partner != null && TakenAway(partner)) ? 0f : 0.02f;

    /// <summary>
    /// The same for a held hand. Walking hand in hand the hold may have the hand far from where the animation has it, as
    /// up at a bigger companion's: there it is let go of only once what is left of the hold moves the hand less than
    /// <see cref="WalkEndWithin"/>, so the arm does not drop onto its animation at the end (else up to 32 mm).
    /// </summary>
    private static float WalkLetGoBelow(HandState hand, HandState partner)
    {
        var below = LetGoBelow(hand, partner);
        if (below <= 0f || !(hand.Weight > 1e-5f) || !WalkHolds(hand, partner))
            return below;

        // How far from the animation the hold had the hand last frame, at full strength.
        var away = hand.Pull / hand.Weight;
        return float.IsFinite(away) && away * below > WalkEndWithin ? WalkEndWithin / away : below;
    }

    /// <summary> Walking hand in hand, how far the last of a hold may still move the hand when it is let go of, in metres (see <see cref="WalkLetGoBelow"/>). </summary>
    private const float WalkEndWithin = 0.004f;

    /// <summary> An arm worked out but not yet written: where elbow and wrist go and how each part turns. Model space. </summary>
    private struct ArmSolve
    {
        /// <summary> The elbow was turned round to keep the arm out of a breast, and how many frames on it looks all round again (see SteerRound); where the wrist was to go then, from the shoulder. </summary>
        public bool Steered, SteerTargetSet;
        public int SteerWait;
        public Vector3 SteerTarget;

        public Vector3 Elbow, Wrist;
        public Quaternion TurnUpper, TurnLower, HandTurn;

        /// <summary> How far the hand turned around the forearm, in radians, as the forearm's skin should follow it. </summary>
        public float Twist;

        /// <summary> The wrist as it is held now, to remember for the next frame. See <see cref="HandState.WristJoint"/>. </summary>
        public Quaternion Joint, Off;

        /// <summary> How far round the hand and the forearm are from the animation. See <see cref="HandState.WristRoll"/> and <see cref="HandState.ForearmRoll"/>. </summary>
        public float Roll, ForearmRoll;

        /// <summary> The side the elbow went to, unit length. See <see cref="HandState.ArmSide"/>. </summary>
        public Vector3 Side;

        /// <summary> How far round the elbow was swung for the hand's roll, in radians. See <see cref="HandState.ShoulderRoll"/>. </summary>
        public float ShoulderRoll;

        /// <summary> How far the upper arm turned from where the animation has it, in degrees. </summary>
        public float Swing;

        public float Shortfall;

        /// <summary> A held arm: how far past bending sideways, in degrees, the elbow is bent round its hinge, the upper arm rolled as far as it does (see HingeTrue). </summary>
        public float Wrung;

        /// <summary> For a hand on skin (see <see cref="SkinLie"/>): the palm and fingers it was given, model space, how far the grip point was lifted off the skin, and how far the forearm was rolled for it, in radians. </summary>
        public Vector3 LiePalm, LieFingers, Spin;
        public float LieLift, LieForearm, LieForearmShown, LieRoll;

        /// <summary> For a hand holding a hand: how far the forearm takes its roll, with the hold fully on and as shown, in radians (see <see cref="HeldForearmTakes"/>). </summary>
        public float HeldForearm, HeldForearmShown;

        public readonly bool IsFinite
            => float.IsFinite(Elbow.X + Elbow.Y + Elbow.Z + Wrist.X + Wrist.Y + Wrist.Z)
               && float.IsFinite(TurnUpper.X + TurnUpper.Y + TurnUpper.Z + TurnUpper.W)
               && float.IsFinite(TurnLower.X + TurnLower.Y + TurnLower.Z + TurnLower.W)
               && float.IsFinite(HandTurn.X + HandTurn.Y + HandTurn.Z + HandTurn.W + Twist)
               && float.IsFinite(Joint.X + Joint.Y + Joint.Z + Joint.W + Off.X + Off.Y + Off.Z + Off.W + Side.X + Side.Y + Side.Z + Roll + ForearmRoll);
    }

    /// <summary>
    /// How a hand lies on skin, for <see cref="SolveArm"/> to work out on every pass from the forearm as it then is (see
    /// HandShape.OnSkin): the palm toward the skin and the fingers on from the forearm, so the wrist stays natural. Model
    /// space. Default: not on skin; the palm and fingers given to SolveArm count.
    /// </summary>
    private struct SkinLie
    {
        /// <summary> On skin: the palm and fingers come from here. </summary>
        public bool On;

        /// <summary> May go round the other way when asked far enough round (see HandShape.OnSkin): an act, which is soon over; not a hand left on a place. </summary>
        public bool TurnOver;

        /// <summary> A pet, stroking with the fingers as much as the palm (see HandShape.SkinPetExtend), and how far it closes them, 0 to 1 of a grip (see CurlFingers). </summary>
        public bool Pet;
        public float Curl;

        /// <summary>
        /// The wrist goes where it should as a spring (HandShape.Spring), setting off and stopping gently, rather than as
        /// a held wrist follows (HandShape.Follow): for an act, whose arm swings out and back by itself.
        /// </summary>
        public bool Spring;

        /// <summary> Out of the skin, unit length. </summary>
        public Vector3 Normal;

        /// <summary> Where the fingers are asked to point along the skin (as round a limb), or zero for on from the forearm. </summary>
        public Vector3 Wanted;

        /// <summary>
        /// How much of the hand's turn against its forearm is still the animation's, where the act took the hand from it,
        /// 0 to 1: the wrist goes over from there to the one for the skin, not by a palm turned through the world. A hand
        /// taken from a hold goes on from last frame's wrist instead (HandShape.Follow).
        /// </summary>
        public float FromShare;

        /// <summary>
        /// Lift the grip point off the skin by as much as a palm that does not lie flat on it (tilted, turned, not yet
        /// there) would go into it, so the hand touches with its lowest part: the skin as <see cref="Surface"/> has it,
        /// the palm's middle <see cref="Out"/> above it when flat.
        /// </summary>
        public bool Lift;
        public GripSurface Surface;
        public float Out;

        /// <summary> How much of that lift shows, 0 to 1, as the hand comes onto the skin (the weight counts as well). </summary>
        public float LiftShare;

        /// <summary>
        /// On its way to the skin: how far it still has to go, 1 where it set off and 0 there, with the palm and fingers it
        /// had then and the way the fingers are to point once there, model space; see SolveArm.
        /// </summary>
        public float Approach;
        public Vector3 FromPalm, FromFingers, Toward;

        /// <summary> On the way there, the palm and fingers given to SolveArm are the ones to go by: the caller has mixed them from where they were. </summary>
        public bool Given;

        /// <summary> Not on skin, but keeping this turn against the forearm (a hand on its way back from an act), fading to the animation's with the weight, and the forearm's own roll that went with it (see <see cref="ForearmTakes"/>). </summary>
        public bool KeepJoint;
        public Quaternion Joint;
        public float Forearm;
    }

    /// <summary>
    /// Works out the arm that puts the grip point on a target. With <paramref name="facing"/> the hand also turns
    /// at the wrist so its palm faces <paramref name="palmTarget"/> and, when given, its fingers point along
    /// <paramref name="fingersTarget"/> as far as a wrist bends sideways. Writes nothing.
    /// </summary>
    /// <remarks>
    /// Where the hand goes follows from this frame alone. How the arm gets it there does not: which side the elbow
    /// is on, how each bone is rolled about its own length and how the wrist is turned have no single good answer
    /// once the arm is bent far from the pose it came from, as under an emote, and working them out afresh every
    /// frame would have them leap from one answer to another. So with <paramref name="step"/> given, an arm that
    /// was written last frame goes on from there, at no more than an arm's own speed.
    /// </remarks>
    /// <param name="step"> The engine's step, to go on from the arm as it was last frame. Negative: work from this frame alone. </param>
    /// <param name="sideHint"> Where the elbow should go instead of the side the animation has it, in model space; zero for the animation's. </param>
    /// <param name="lie"> For a hand on skin: how it lies there, worked out on every pass instead of <paramref name="palmTarget"/> and <paramref name="fingersTarget"/>. </param>
    /// <param name="forHold">
    /// A hand holding another: the elbow bends the way an elbow bends (<see cref="ElbowSide"/>), the upper arm stays
    /// within what a shoulder does (<see cref="ElbowRoom"/>), rolled along where the elbow had to go round; walking hand
    /// in hand the elbow folds no further than an elbow does (<see cref="Unfolded"/>).
    /// </param>
    /// <param name="room"> Large breasts the arm keeps out of (see <see cref="ArmRoom"/>): the elbow goes round them. None by default. </param>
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

        // A hold that has all but let go leaves no room for a difference: the arm ends exactly on its animation.
        // Walking hand in hand an arm closes that difference evenly over the whole of letting go (see HeldSideFade), so
        // the elbow does not swing round in the last moment of it as a body turns away.
        var most = forHold && hand.Partner is { } walkingWith && WalkHolds(hand, walkingWith) ? 180f * MathF.Min(1f, weight / HeldSideFade) : 180f * DeformMath.SmoothStep(0f, 0.3f, weight);

        // Where the animation has the wrist: the hand bone's turn against the forearm bone's.
        var animated = Quaternion.Normalize(Quaternion.Conjugate(hand.RestLower.Rot) * hand.RestEnd.Rot);

        // How far the wrist may bend: as far as a wrist goes, or as far as the animation itself bends it.
        var axes = facing ? WristAxes(hand, lowerDirection) : default;
        var allowed = HandShape.WristLimits.Held;
        if (facing)
        {
            var (flex, side) = HandShape.WristAngles(animated, axes.Along, axes.Fingers, axes.Palm, axes.Radial);
            allowed = allowed.Allowing(flex, side);
        }

        // How far a palm tilted off the skin would go into it at its lowest, half a palm from the grip point: the grip point is that much further out.
        var halfPalm = 0.5f * hand.PalmLength / MathF.Max(hand.Owner.Editor?.WorldPerModel ?? 1f, 1e-4f);
        var lift = 0f;

        // Where the grip point is when the palm lies flat on the skin, whatever the act's way there has it doing now.
        var onSkin = lie.Surface.Point + lie.Normal * lie.Out;

        // A pet on a measured outer skin: where its fingers will be against the grip point, in the hand bone's own frame, as
        // the pet closes them (see the lift below).
        Span<Vector3> fingerPoints = stackalloc Vector3[12];
        var fingerCount = lie.On && lie.Lift && lie.Pet && lie.Surface.Skin.Profile != null ? FingerPointsInHand(hand, lie.Curl, fingerPoints) : 0;

        // A hand on skin turned far round its forearm: the forearm itself takes a share of that, as the bones of a
        // forearm turn along its length, so the wrist's skin is not wrung (see ForearmTakes). Goes on from last frame's.
        // An act's hand: the forearm takes a share of its roll, its roll is settled by the lie itself, and the wrist goes
        // as a spring (SkinLie.Spring). A hand resting on a place lies as on skin but otherwise goes as a held hand does.
        var lieRoll = (lie.On || lie.KeepJoint) && lie.Spring;
        var lieContinued = wristContinued && hand.LieStep >= step - 1;

        // Kept as it would be with the hand fully on the skin, and shown by as much as it is (on its way there, letting
        // go, coming back after an act): the share of the hand's roll the forearm takes.
        var lieT = lie.On ? weight * (1f - Math.Clamp(lie.FromShare, 0f, 1f)) : lie.KeepJoint ? weight : 0f;
        var forearmLast = lieContinued ? hand.LieForearm : 0f;
        var lieForearm = lie.On ? forearmLast : lie.KeepJoint ? lie.Forearm : 0f;

        // What of the forearm's roll was shown last frame (to take back out before it is added anew), and how far the
        // grip point was lifted, model space: each goes on from there, so an act that takes over from another moves
        // neither in a frame.
        var shownLast = lieContinued ? hand.LieForearmShown : 0f;
        var liftLast = lieContinued ? hand.LieLift / MathF.Max(hand.Owner.Editor?.WorldPerModel ?? 1f, 1e-4f) : 0f;

        // A hand holding a hand turns along the whole arm, as a real arm turns: the forearm bone takes a share of the
        // hand's roll round it (see HeldForearmTakes), the twist bone at the wrist half of what is left (see WriteArm),
        // and the wrist the rest; past what a forearm turns, the upper arm as well (below). Goes on from last frame's.
        // Not walking hand in hand, where the arm swings at its side as it is: a share there goes back to none.
        // What it showed last frame is taken out of the forearm's turn first in any case, so an arm worked out without the
        // hand's turn (see Expect) has the forearm as it would be without it.
        var heldShare = forHold && facing && !lie.On && !lie.KeepJoint && hand.HasPalm && hand.Setup.FacePalms;
        var heldWalking = hand.Partner is { } walker && WalkHolds(hand, walker);
        var heldContinued = forHold && wristContinued && hand.HeldForearmStep >= step - 1 && float.IsFinite(hand.HeldForearmShown + hand.HeldForearm);
        var heldLast = heldContinued ? hand.HeldForearmShown : 0f;
        var heldForearm = heldContinued && heldShare ? hand.HeldForearm : 0f;

        // A held hand rolled further round its forearm than a forearm turns easily: the upper arm takes what is over, as
        // a shoulder turns an arm that is fairly straight, by the elbow swinging round the line from shoulder to wrist
        // (see ShoulderHelps). Worked out from last frame's wrist and forearm, and going on from last frame's share.
        var shoulderRoll = 0f;
        if (forHold && !lie.On && !lie.KeepJoint && hand.HasPalm && hand.Setup.FacePalms && !(hand.Partner is { } beside && WalkHolds(hand, beside)))
        {
            var whole = wristContinued && float.IsFinite(hand.WristRoll + hand.ShoulderRoll) ? hand.WristRoll + hand.ShoulderRoll + heldLast : 0f;
            var help = ShoulderHelps(hand, gripTarget - Vector3.Transform(gripInHand, hand.RestEnd.Rot));
            var wantedShare = MathF.Sign(whole) * Math.Clamp(MathF.Abs(whole) - ShoulderFrom * DeformMath.RadiansPerDegree, 0f, help) * DeformMath.SmoothStep(0f, 0.5f, weight);
            if (armContinued && float.IsFinite(hand.ShoulderRoll))
            {
                // Left as it is for a change too small to see, so an arm at rest is at rest.
                shoulderRoll = MathF.Abs(wantedShare - hand.ShoulderRoll) < ShoulderStays * DeformMath.RadiansPerDegree && wantedShare != 0f
                    ? hand.ShoulderRoll
                    : HandShape.FollowAngle(hand.ShoulderRoll, wantedShare, dt, most, ShoulderSettle, ShoulderFastest);
            }

            solve.ShoulderRoll = shoulderRoll;
        }

        // Kept out of large breasts: how far the elbow turns round the shoulder-to-wrist line from where it would go, worked
        // out on the second pass, once the hand's turn says where the wrist goes, and kept for the rest.
        var steers = room.Count > 0 && armContinued && weight > 0.3f && !forHold;
        var steer = 0f;

        // The grip point sits off the wrist and turns with the hand, so the wrist target is refined a few times.
        for (var pass = 0; pass < 5; pass++)
        {
            var wristTarget = gripTarget + lie.Normal * lift - Vector3.Transform(gripInHand, Quaternion.Normalize(solve.HandTurn * hand.RestEnd.Rot));
            if (softReach)
                wristTarget = WithinReach(shoulder, wristTarget, Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist), Vector3.Distance(shoulder, wrist), weight);
            if (forHold && hand.Partner is { } heldBy && WalkHolds(hand, heldBy))
                wristTarget = Unfolded(shoulder, elbow, wrist, wristTarget);

            // The elbow stays on the side the animation has it, swinging there from where it was; a held arm's bends
            // the way an elbow bends (see ElbowSide).
            var line = ReachSolver.Direction(shoulder, wrist, wristTarget);
            float clear;
            solve.Side = forHold ? ElbowSide(shoulder, elbow, wrist, line, out clear, BehindBack(hand, wristTarget)) : OwnSide(shoulder, elbow, wrist, line, out clear);
            if (sideHint != Vector3.Zero)
            {
                var across = sideHint - line * Vector3.Dot(sideHint, line);
                if (across.LengthSquared() > 1e-4f)
                {
                    // Turned round the shoulder-to-wrist line toward the hint as far as the hold has come, so at no
                    // strength the elbow is where the animation has it, at the start of a hug and at its end.
                    var share = DeformMath.SmoothStep(0f, 0.3f, weight);
                    var angle = HandShape.Signed(solve.Side, Vector3.Normalize(across), line) * share;
                    if (float.IsFinite(angle))
                        solve.Side = Vector3.Normalize(Vector3.Transform(solve.Side, Quaternion.CreateFromAxisAngle(line, angle)));
                    clear += (1f - clear) * share;
                }
            }

            // A held arm keeps its upper arm within what a shoulder does, and goes there from where it was.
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
                    // And a moment ahead, as the wrist is going: an arm that swings in fast is turned round before it is in.
                    var ahead = Vector3.Zero;
                    if (hand.SteerTargetStep == step - 1)
                    {
                        var move = (wristTarget - shoulder - hand.SteerTarget) * (SteerAhead / dt);
                        if (move.LengthSquared() > 1e-6f && float.IsFinite(move.X + move.Y + move.Z))
                            ahead = wristTarget + (move.Length() > SteerAheadMost ? move * (SteerAheadMost / move.Length()) : move);
                    }

                    steer = SteerRound(hand, room, shoulder, elbow, wrist, wristTarget, line, going, ahead, out solve.SteerWait);
                    (solve.SteerTarget, solve.SteerTargetSet) = (wristTarget - shoulder, true);
                }

                solve.Steered = steer != 0f;
                if (steer != 0f)
                {
                    solve.Side = Vector3.Normalize(Vector3.Transform(going, Quaternion.CreateFromAxisAngle(line, steer)));
                    clear = MathF.Max(clear, 0.5f);
                }
            }

            if (armContinued)
                solve.Side = HandShape.FollowSide(hand.ArmSide, solve.Side, clear, line, dt, most);

            // Where the elbow could not swing round in time, as far round as it takes, no further: back to the edge of
            // where a shoulder lets it be that is nearer where it is going to be a moment on (CrossAhead), so it gets past
            // a narrow stretch it may not be in as it swings round, as it does in a frame at 30 frames a second, however
            // many frames a second there are. Back to the edge nearer where it is now, the small steps at 144 frames a
            // second never get past it: seated beside her with her hand on the seat, the elbow would go up behind her
            // shoulder at 144 and stay down at 30 and 60.
            // Not walking hand in hand: there the elbow swings round the nearer way over several frames and the hold comes
            // out the same, where looking ahead would make it cross in one frame (50 to 70 mm at 60 and 144 frames a second).
            if (forHold)
            {
                var ahead = armContinued && dt < CrossAhead && !heldWalking ? HandShape.FollowSide(hand.ArmSide, going, clear, line, CrossAhead, most) : Vector3.Zero;
                solve.Side = ElbowRoom(hand, shoulder, elbow, wrist, wristTarget, line, solve.Side, ahead, nearest: true);
            }

            var roomed = forHold ? DeformMath.AngleDegrees(own, solve.Side) : 0f;

            solve.Shortfall = ReachSolver.Solve(shoulder, elbow, wrist, wristTarget, out solve.Elbow, out solve.Wrist, solve.Side);

            var upperNow = Vector3.Normalize(solve.Elbow - shoulder);
            solve.TurnUpper = DeformMath.FromTo(upperDirection, upperNow);

            // Where the elbow is round from its own way, kept within the shoulder's reach or still swinging there, the
            // upper arm rolls about its own length along with it, so the elbow still bends the forearm the way an
            // elbow bends; and a held arm's never bends it further round than HingeWithin from that way.
            if (forHold)
                solve.TurnUpper = HingeTrue(solve.TurnUpper, upperDirection, lowerDirection, upperNow, Vector3.Normalize(solve.Wrist - solve.Elbow), roomed, out solve.Wrung, shoulderRoll);
            if (armContinued)
            {
                var before = Vector3.Transform(Vector3.Transform(upperDirection, Quaternion.Conjugate(hand.RestUpper.Rot)), hand.ArmUpper);
                var bone = HandShape.FollowRoll(hand.ArmUpper, before, Quaternion.Normalize(solve.TurnUpper * hand.RestUpper.Rot), upperNow, dt, most);
                solve.Swing = DeformMath.AngleDegrees(upperDirection, upperNow);
                solve.TurnUpper = Quaternion.Normalize(bone * Quaternion.Conjugate(hand.RestUpper.Rot));
            }

            var carried = Vector3.Transform(lowerDirection, solve.TurnUpper);
            var forearmNow = Vector3.Normalize(solve.Wrist - solve.Elbow);

            // The shortest turn for the forearm, except where it is close to half a circle: there it has no
            // settled axis, so the forearm swings about the elbow's hinge instead, at a right angle to the
            // shoulder-to-wrist line and the side the elbow went to, which stays settled however far it folds.
            var lowerTurn = DeformMath.FromTo(carried, forearmNow);
            var folded = DeformMath.SmoothStep(140f, 165f, DeformMath.AngleDegrees(carried, forearmNow));
            var hinge = Vector3.Cross(Vector3.Normalize(solve.Wrist - shoulder), solve.Side);
            if (folded > 0f && hinge.LengthSquared() > 0.04f)
                lowerTurn = Quaternion.Slerp(lowerTurn, HandShape.BendTurn(carried, forearmNow, Vector3.Normalize(hinge)), folded);
            solve.TurnLower = Quaternion.Normalize(lowerTurn * solve.TurnUpper);
            if (armContinued)
            {
                var before = Vector3.Transform(Vector3.Transform(lowerDirection, Quaternion.Conjugate(hand.RestLower.Rot)), hand.ArmLower);

                // Last frame's share of a hand's roll on skin, or of a held hand's, taken back out first: it is added anew below.
                var lastShare = shownLast + heldLast;
                var last = lastShare != 0f ? Quaternion.Normalize(Quaternion.CreateFromAxisAngle(before, -lastShare) * hand.ArmLower) : hand.ArmLower;
                var bone = HandShape.FollowRoll(last, before, Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot), forearmNow, dt, most);
                solve.TurnLower = Quaternion.Normalize(bone * Quaternion.Conjugate(hand.RestLower.Rot));
            }

            // However the arm has swung, the forearm is never rolled round its own length further than a forearm goes.
            solve.ForearmRoll = KeepForearm(hand, ref solve.TurnLower, solve.TurnUpper, forearmNow, armContinued);

            // The forearm as it would be without a held hand's share of the roll (see below), and how much further than
            // last frame the forearm takes it.
            var (unshared, sharedMore) = (solve.TurnLower, 0f);
            if (lieRoll)
            {
                // Never more than a forearm's own share, whatever the arm's roll is besides: cut back to make room for that
                // as the arm swings, it would come and go in a jolt.
                var share = ForearmShareMost * DeformMath.RadiansPerDegree;
                var shown = Math.Clamp(lieContinued ? HandShape.FollowAngle(shownLast, lieForearm * lieT, dt, most, HandShape.SkinShareSettle, HandShape.SkinShareFastest) : lieForearm * lieT, -share, share);
                if (shown != 0f)
                    solve.TurnLower = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(forearmNow, shown) * solve.TurnLower);
                (solve.LieForearm, solve.LieForearmShown) = (lieForearm, shown);
            }
            else if (heldShare)
            {
                // As much as the hold has taken, and never faster than an arm bone rolls.
                var share = ForearmShareMost * DeformMath.RadiansPerDegree;
                var shown = Math.Clamp(heldContinued ? HandShape.FollowAngle(heldLast, heldForearm * weight, dt, most) : heldForearm * weight, -share, share);
                if (shown != 0f && float.IsFinite(shown))
                    solve.TurnLower = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(forearmNow, shown) * solve.TurnLower);
                (solve.HeldForearm, solve.HeldForearmShown) = (heldForearm, float.IsFinite(shown) ? shown : 0f);

                // The wrist goes on from where it held the hand last frame less what the forearm took over since, so the
                // hand itself goes on as it would have (see below).
                sharedMore = heldContinued ? solve.HeldForearmShown - heldLast : 0f;
            }

            var carrying = heldShare ? unshared : solve.TurnLower;
            solve.HandTurn = solve.TurnLower;
            solve.Twist = 0f;
            if (!facing)
                continue;

            // The wrist turns the palm the rest of the way and lays the fingers across the other hand. That is
            // worked out as one turn of the hand against the forearm, and the wrist goes there from where it was
            // last frame: an arm swinging through an emote then carries the hand along instead of flinging it.
            // A held hand turns to where it would without the forearm's share of its roll (see HeldForearmTakes), from
            // the forearm as it would be without it: the share only changes how the arm gets the hand there.
            var forearmBone = Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot);
            var carriedHand = Quaternion.Normalize(carrying * hand.RestEnd.Rot);
            var palmNow = Vector3.Normalize(Vector3.Transform(hand.PalmModel, carrying));
            var fingersNow = Vector3.Normalize(Vector3.Transform(hand.FingersModel, carrying));
            // Last frame's wrist, against the forearm as it is now: less what the forearm took over of the hand's roll.
            var (jointWas, rollFrom, twistWas) = sharedMore != 0f
                ? (Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axes.Along, -sharedMore) * hand.WristJoint), hand.WristRoll - sharedMore, hand.WristTwist - sharedMore)
                : (hand.WristJoint, hand.WristRoll, hand.WristTwist);
            var kept = wristContinued
                ? Vector3.Transform(hand.FingersModel, Quaternion.Normalize(forearmBone * jointWas * Quaternion.Conjugate(hand.RestEnd.Rot)))
                : Vector3.Zero;

            Quaternion wanted;
            if (lie.On)
            {
                // On skin: palm to it and fingers on from the forearm as it is now, tilted off it rather than bent too far.
                var rollWas = wristContinued && hand.LieStep >= step - 1 ? hand.LieRoll : float.NaN;
                var (palmOn, fingersOn, tilt, edge, total) = HandShape.OnSkin(forearmNow, lie.Normal, palmNow, lie.Wanted, kept, hand.IsRight ? -1f : 1f, solve.LieForearmShown, rollWas, lie.TurnOver, lie.Wanted != Vector3.Zero,
                    lie.Given ? fingersTarget : Vector3.Zero, fingersNow, lie.Pet);
                (solve.LiePalm, solve.LieFingers, solve.LieRoll) = (palmOn, fingersOn, total);
                wanted = Quaternion.Normalize(Quaternion.Conjugate(forearmBone) * HandShape.TurnTo(palmNow, fingersNow, palmOn, fingersOn) * carriedHand);

                // On the way there the arm swings through all sorts, and a hand laid as for the skin from wherever the
                // forearm points on the way would turn about with it: there the palm and fingers go over in the body's
                // own space from where they were to the skin's, as the arm brings them, and only near the skin lie as on it.
                var away = DeformMath.SmoothStep(0.35f, 0.95f, lie.Approach);
                if (away > 0f && (lie.Given || (lie.FromPalm != Vector3.Zero && lie.FromFingers != Vector3.Zero)))
                {
                    // As given, where the caller has mixed them already; otherwise mixed here.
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


            // Never bent further than a wrist goes, however the hold would have the hand: what is left over is the
            // arrangement's to find (see HandShape.ContactNormal), not the wrist's to break.
            wanted = HandShape.KeepWrist(wanted, axes.Along, axes.Fingers, axes.Palm, axes.Radial, allowed);

            // The hold takes the wrist that far from where the animation has it, by as much as it has taken
            // hold. Which way round that is goes on from last frame (see HandShape.WayRound); and however far round
            // the hold would have it, never further than a wrist goes.
            var off = Quaternion.Normalize(Quaternion.Conjugate(animated) * wanted);
            var along = Vector3.Normalize(Vector3.Transform(lowerDirection, Quaternion.Conjugate(hand.RestEnd.Rot)));
            var roll = HandShape.RollOf(off, along, wrap: true);

            // A hand holding a hand: that turn as a roll about the forearm and the bend that is left (under half a turn,
            // the short way), so the roll can be taken as the angle it is, however far round, and given back as one.
            var byAngle = forHold && !lie.On && !lie.KeepJoint && float.IsFinite(roll);
            var bend = byAngle ? Quaternion.Normalize(off * Quaternion.CreateFromAxisAngle(along, -roll)) : Quaternion.Identity;
            if (bend.W < 0f)
                bend = Quaternion.Negate(bend);

            // A hand on skin has had its roll settled already, which way round included (HandShape.OnSkin), and one on its
            // way back from the skin keeps the turn it had: the shorter way to it is the way. Otherwise counted on from
            // last frame's, and gone round the way it went.
            if (!lieRoll && wristContinued && weight > HandShape.WayAny && float.IsFinite(rollFrom) && float.IsFinite(roll))
                roll = rollFrom + Wrap(roll - Wrap(rollFrom));

            // A hand on skin taken from where the animation had it goes over from there as the act comes on: the wrist
            // turns from the animation's by as much, not through the world.
            var taken = lie.On ? weight * (1f - Math.Clamp(lie.FromShare, 0f, 1f)) : weight;
            if (!lieRoll && !byAngle)
                off = HandShape.WayRound(off, hand.WristOff, wristContinued, taken, roll, along);
            var rollMost = (byAngle ? HeldRollMost : WristRollMost) * DeformMath.RadiansPerDegree;
            var rolled = Math.Clamp(roll, -rollMost, rollMost);

            // Held all but fully, a hand rolls over no faster than a wrist rolls: hands that turn over to another
            // arrangement, half a turn, take a good second over it, and the palm catches up with the other's after.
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
                // The forearm's share for the next pass, of the whole roll: what the forearm shows and what is left to the
                // hand (counted as the angle it is, the way it went). Left as it is for a change too small to see, so an
                // arm at rest is at rest (as the upper arm's, see ShoulderStays).
                var share = heldWalking ? 0f : HeldForearmTakes * (solve.HeldForearmShown + rolled);
                heldForearm = !heldContinued ? share
                    : MathF.Abs(share - hand.HeldForearm) < ShoulderStays * DeformMath.RadiansPerDegree && share != 0f ? hand.HeldForearm
                    : HandShape.FollowAngle(hand.HeldForearm, share, dt, most);
            }

            if (lie.On && lieRoll && float.IsFinite(rolled))
            {
                // The forearm's share for the next pass: of the whole roll, its own and what is left to the hand, never
                // faster than an arm bone rolls.
                var share = ForearmTakes * (solve.LieForearmShown + rolled);
                lieForearm = lieContinued ? HandShape.FollowAngle(forearmLast, share, dt, most, HandShape.SkinShareSettle, HandShape.SkinShareFastest) : share;
            }

            // And the wrist goes there from where it was last frame, never faster than a wrist turns. A held hand's as
            // much of its roll as the hold has taken, counted as the angle it is, and as much of the bend: let go of, a
            // hand rolled past half a turn comes back the way it went instead of on round the short way of the turn.
            // With the forearm taking a share as the hold comes on (see HeldForearmTakes), the hand's own share is what
            // that leaves of the whole roll the hold has taken, so the hand turns as it would by itself.
            var rollShown = heldShare && byAngle ? rolled * taken - solve.HeldForearmShown * (1f - taken) : rolled * taken;
            var part = byAngle
                ? Quaternion.Normalize(HandShape.Part(bend, taken) * Quaternion.CreateFromAxisAngle(along, rollShown))
                : HandShape.Part(off, taken);
            var joint = HandShape.KeepWrist(Quaternion.Normalize(animated * part), axes.Along, axes.Fingers, axes.Palm, axes.Radial, allowed);
            if (lieRoll)
            {
                // On skin, as a spring: it sets off and stops gently however the place moves under it.
                var spin = wristContinued && hand.LieStep >= step - 1 ? hand.WristSpin : Vector3.Zero;
                solve.Joint = wristContinued ? HandShape.Spring(hand.WristJoint, joint, ref spin, dt, most) : joint;
                solve.Spin = spin;
            }
            else
            {
                solve.Joint = wristContinued ? HandShape.Follow(jointWas, joint, dt, most) : joint;
            }

            solve.Joint = HandShape.KeepWrist(solve.Joint, axes.Along, axes.Fingers, axes.Palm, axes.Radial, allowed);

            var turned = Quaternion.Normalize(forearmBone * solve.Joint * Quaternion.Conjugate(hand.RestEnd.Rot));
            solve.HandTurn = turned;

            // A hand on skin whose palm does not lie flat on it, tilted or turned or not there yet, has its grip point
            // further out by as much as the palm's lowest corner would otherwise go in: the next pass puts it there.
            if (lie.On && lie.Lift)
            {
                var palmShown = Vector3.Transform(hand.PalmModel, turned);
                var fingersShown = Vector3.Transform(hand.FingersModel, turned);
                var acrossShown = Vector3.Cross(palmShown, fingersShown);
                lift = 0f;
                for (var corner = 0; corner < 4; corner++)
                {
                    var at = fingersShown * ((corner & 1) == 0 ? halfPalm : -halfPalm) + acrossShown * ((corner & 2) == 0 ? PalmHalfWidth * halfPalm : -PalmHalfWidth * halfPalm);
                    lift = MathF.Max(lift, lie.Out - lie.Surface.Distance(onSkin + at));
                }

                // On a measured outer skin, which may rise anywhere under the palm: its middle and the middles of its edges too,
                // as far as that skin counts yet.
                var skinShare = lie.Surface.SkinShare;
                if (skinShare > 0f)
                {
                    var measured = lift;
                    for (var at = 0; at < 9; at++)
                    {
                        if (at is 0 or 2 or 6 or 8)
                            continue;
                        var under = fingersShown * ((at % 3 - 1) * halfPalm) + acrossShown * ((at / 3 - 1) * PalmHalfWidth * halfPalm);
                        measured = MathF.Max(measured, lie.Out - lie.Surface.Distance(onSkin + under));
                    }

                    // A petting hand tilted fingers first rests on its fingertips there, the heel of the hand a little off the
                    // skin: its fingers as the pet closes them, turned with the hand. Only a little: past that its fingers open
                    // out of the skin instead (see FingersOffSkin), rather than the palm standing off it.
                    if (lie.Pet && fingerCount > 0)
                    {
                        var pad = HandGrip.PadShare * 2f * halfPalm;
                        var fingersTurn = Quaternion.Normalize(turned * hand.RestEnd.Rot);
                        var palmOnly = measured;
                        for (var at = 0; at < fingerCount; at++)
                            measured = MathF.Max(measured, pad - lie.Surface.Distance(onSkin + Vector3.Transform(fingerPoints[at], fingersTurn)));
                        measured = MathF.Min(measured, palmOnly + PetTipsLift * 2f * halfPalm);
                    }

                    lift = skinShare >= 1f ? measured : lift + (measured - lift) * skinShare;
                }

                // Only as far as the hand has come onto the skin, and going on from last frame's at a hand's pace. Over a
                // measured outer skin, which rises and falls under a stroking palm as fast as it strokes, quickly either
                // way: it would stand off the skin where it comes down more slowly than it goes up.
                lift = MathF.Min(lift, halfPalm * 2f) * Math.Clamp(lie.LiftShare * weight, 0f, 1f);
                if (lieContinued && dt > 0f)
                {
                    var perWorld = 1f / MathF.Max(hand.Owner.Editor?.WorldPerModel ?? 1f, 1e-4f);
                    if (lie.Surface.Skin.Profile == null)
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
            // The forearm's skin follows the hand round, more gently still: it has no hurry. Going on from last frame,
            // it follows the hand however far round it is, the way it went: near half a turn the twist bone would
            // otherwise let go of it and leave the whole of it to the wrist's skin, wrung.
            var handTurn = Quaternion.Normalize(turned * Quaternion.Conjugate(solve.TurnLower));
            // (A hand on skin is never turned that far round: its own share is kept within what a forearm turns.)
            // A held hand whose forearm takes a share of its roll keeps up with the wrist itself: the third of the roll left
            // to the twist bone, lagging behind as the hold comes on, would have the skin there wrung 60 degrees and more.
            var (twistSettle, twistFastest) = heldShare && !heldWalking ? (HandShape.WristSettle, HandShape.WristFastest) : (HandShape.ArmSettle, HandShape.ArmFastest);
            solve.Twist = wristContinued && float.IsFinite(twistWas) && !lie.On && !lie.KeepJoint
                ? HandShape.FollowAngle(twistWas, HandShape.TwistNear(handTurn, forearmNow, twistWas), dt, most, twistSettle, twistFastest)
                : HandShape.TwistAbout(handTurn, forearmNow);
            if (wristContinued && (lie.On || lie.KeepJoint))
                solve.Twist = HandShape.FollowAngle(hand.WristTwist, solve.Twist, dt, most);
        }

        return solve;
    }

    /// <summary>
    /// Where a petting hand's fingers will be shown, against its grip point, in the hand bone's own frame: closed by
    /// <paramref name="grip"/> from straight, as CurlFingers puts them whatever the animation has. The second and last
    /// joints of each finger from the index to the little finger, and its tip. Returns how many.
    /// </summary>
    private static int FingerPointsInHand(HandState hand, float grip, Span<Vector3> into)
    {
        if (hand.Owner.Editor is not { } editor)
            return 0;

        var back = Quaternion.Conjugate(hand.RestEnd.Rot);
        var palm = Vector3.Transform(hand.PalmModel, back);
        var straight = Vector3.Transform(hand.FingersModel, back);
        if (!(palm.LengthSquared() > 1e-8f) || !(straight.LengthSquared() > 1e-8f))
            return 0;

        (palm, straight) = (Vector3.Normalize(palm), Vector3.Normalize(straight));
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        var count = 0;
        for (var finger = HandState.Index; finger <= HandState.Little && count + 3 <= into.Length; finger++)
        {
            var joints = Math.Min(hand.FingerJoints[finger], HandGrip.Joints);
            var known = joints >= 2;
            for (var k = 0; k < joints && known; k++)
            {
                known = editor.TryGetUnwritten(hand.Fingers[finger * 3 + k], out var joint);
                points[k] = Vector3.Transform(joint.Pos - hand.RestEnd.Pos, back);
            }

            if (!known)
                continue;

            // The tip straight on from the last part, as far as FingerPoints takes it; then the whole finger bent as the shape bends it.
            var part = points[joints - 1] - points[joints - 2];
            points[joints] = points[joints - 1] + part * (joints == 2 ? 1f : 0.8f);
            ShapePoints(points[..(joints + 1)], joints, palm, straight, HandShape.FullGrip, grip);
            into[count++] = points[joints - 2] - hand.GripInHand;
            into[count++] = points[joints - 1] - hand.GripInHand;
            into[count++] = points[joints] - hand.GripInHand;
        }

        return count;
    }

    /// <summary> How deep an arm may go into a breast (see <see cref="ArmRoom"/>) and still count as clear of it, and how much deeper before an elbow not turned round one already is, in model lengths. </summary>
    private const float ArmClear = 0.003f, ArmStarts = 0.006f;

    /// <summary>
    /// How far round the shoulder-to-wrist line the elbow turns from <paramref name="going"/>, in radians, to keep the arm
    /// out of large breasts: none where it is out of them already; else to the edge of where it is out of them nearest
    /// <paramref name="going"/>, from last frame's side where that was out of them; else to the side round from last frame's
    /// that goes in least, turns least, keeps the elbow down and in front and on its own side of the body. Each side counts
    /// for the arm as it is to be now and, where given, for the wrist at <paramref name="ahead"/> as well. <paramref name="wait"/>:
    /// where no side keeps it out, how many frames on it looks all round again (see <see cref="SteerLooksEvery"/>).
    /// </summary>
    private static float SteerRound(HandState hand, in ArmRoom room, Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 wristTarget, Vector3 line, Vector3 going, Vector3 ahead, out int wait)
    {
        wait = 0;
        var (upper, lower) = (Vector3.Distance(shoulder, elbow), Vector3.Distance(elbow, wrist));
        var wanted = Vector3.Distance(shoulder, wristTarget);
        var wantedAhead = ahead != Vector3.Zero ? Vector3.Distance(shoulder, ahead) : 0f;
        var lineAhead = wantedAhead > 1e-4f ? (ahead - shoulder) / wantedAhead : Vector3.Zero;
        var r = room;
        float Into(Vector3 side, out Vector3 at)
        {
            ReachSolver.ElbowAt(shoulder, upper, lower, line, wanted, side, out at, out var w);
            var into = r.Into(shoulder, at, w);
            if (lineAhead != Vector3.Zero)
            {
                ReachSolver.ElbowAt(shoulder, upper, lower, lineAhead, wantedAhead, side, out var there, out var wristThere);
                into = MathF.Max(into, r.Into(shoulder, there, wristThere));
            }

            return into;
        }

        // Once turned round a breast it stays turned until the arm is well out without; not turned for an arm only grazing one.
        if (Into(going, out _) < (hand.ArmSteered ? ArmClear : ArmClear + ArmStarts))
            return 0f;

        var last = hand.ArmSide - line * Vector3.Dot(hand.ArmSide, line);
        var hasLast = last.LengthSquared() > 1e-4f;
        last = hasLast ? Vector3.Normalize(last) : going;
        Vector3 Turned(Vector3 from, float angle) => Vector3.Normalize(Vector3.Transform(from, Quaternion.CreateFromAxisAngle(line, angle)));

        // From a side that is out of them toward going, as far as it stays out.
        float Edge(Vector3 from)
        {
            var whole = HandShape.Signed(from, going, line);
            var (low, high) = (0f, 1f);
            for (var i = 0; i < 5; i++)
            {
                var middle = 0.5f * (low + high);
                if (Into(Turned(from, whole * middle), out _) < ArmClear)
                    low = middle;
                else
                    high = middle;
            }

            return HandShape.Signed(going, Turned(from, whole * low), line);
        }

        if (hasLast && Into(last, out _) < ArmClear)
            return Edge(last);

        // No side kept it out when it last looked all round: it stays on the side it went to, and looks again only now and then.
        if (hasLast && hand.SteerWait > 1)
        {
            wait = hand.SteerWait - 1;
            return HandShape.Signed(going, last, line);
        }

        // Sides round from last frame's, in steps, within what an elbow swings round to without going the long way.
        var degree = DeformMath.RadiansPerDegree;
        var (best, bestCost) = (going, float.MaxValue);
        var side = hand.IsRight ? -1f : 1f;
        for (var k = -SteerSteps; k <= SteerSteps; k++)
        {
            var candidate = Turned(last, k * SteerStep * degree);
            var into = Into(candidate, out var at);
            var cost = MathF.Max(into, 0f) / 0.01f + 0.5f * MathF.Abs(HandShape.Signed(going, candidate, line)) / (90f * degree) + 0.25f * MathF.Abs(k * SteerStep) / 90f;
            var up = (at.Y - shoulder.Y - 0.05f) * 100f;
            var behind = (shoulder.Z - at.Z - 0.08f) * 100f;
            cost += 0.5f * MathF.Max(up, 0f) + 0.5f * MathF.Max(behind, 0f);
            if (room.Own && at.X * side < 0f)
                cost += 10f;
            if (cost < bestCost)
                (best, bestCost) = (candidate, cost);
        }

        if (Into(best, out _) < ArmClear)
            return Edge(best);

        wait = SteerLooksEvery;
        return HandShape.Signed(going, best, line);
    }

    /// <summary> How far round from the sides tried each step, in degrees, and how many steps either way. </summary>
    private const float SteerStep = 15f;
    private const int SteerSteps = 10;

    /// <summary> Every how many frames an arm that no side keeps out of a breast looks all round again (see SteerRound). </summary>
    private const int SteerLooksEvery = 6;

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

    /// <summary>
    /// How much of a hand on skin's whole roll round its forearm the forearm bone takes itself, as the bones of a forearm
    /// turn along its length: with the twist bone at the wrist taking half of the rest (WriteArm), the skin from the
    /// elbow to the hand turns in three even parts instead of all at the wrist.
    /// </summary>
    private const float ForearmTakes = 0.25f;

    /// <summary> The most of a hand on skin's roll the forearm takes, in degrees (see <see cref="ForearmTakes"/>); and of a held hand's (see <see cref="HeldForearmTakes"/>). </summary>
    private const float ForearmShareMost = 45f;

    /// <summary>
    /// How much of a held hand's whole roll round its forearm the forearm bone takes itself, as the two bones of a forearm
    /// turn along its length: with the twist bone at the wrist taking half of the rest (WriteArm), the forearm's skin
    /// turns in three even steps from the elbow to the hand, a third each, instead of the hand alone turning and the
    /// skin at the wrist wrung. Without it, a held hand turns at the wrist with the arm behind it not turning at all.
    /// </summary>
    private const float HeldForearmTakes = 1f / 3f;

    /// <summary> Half a palm's width, as a share of half its length (wrist to the middle finger's base). </summary>
    private const float PalmHalfWidth = 0.8f;

    /// <summary> How a hand on skin's lift off it (see SkinLie.Lift) follows: in seconds, and in metres a second at the most. </summary>
    private const float LiftSettle = 0.05f, LiftFastest = 0.15f;

    /// <summary> The same over a measured outer skin: how fast it rises at the most, in metres a second, and how it comes down, in seconds and metres a second at the most. </summary>
    private const float SkinLiftRises = 1.2f, SkinLiftSettle = 0.02f, SkinLiftFalls = 0.6f;

    /// <summary> How far a petting hand is lifted onto its fingertips at the most, past where its palm lies, as a share of a palm's length. </summary>
    private const float PetTipsLift = 0.125f;


    /// <summary> The most a held wrist is rolled round its forearm from where the animation has it, and the most a forearm round its own length, in degrees. </summary>
    public const float WristRollMost = 195f, ForearmRollMost = 120f;

    /// <summary>
    /// From how far round its forearm a held hand is rolled, in degrees, the upper arm takes what is over, by the elbow
    /// swinging round the line from shoulder to wrist with the upper arm rolling along (see <see cref="HingeTrue"/>);
    /// how far at the most, in degrees: about what a shoulder adds to a forearm's turn; and from how far bent an elbow
    /// takes less of it, to none: a bent arm's elbow would swing out wide. Not walking hand in hand, where the arm swings
    /// at its side as it is.
    /// </summary>
    private const float ShoulderFrom = 95f, ShoulderMost = 55f, ShoulderBentFrom = 40f, ShoulderBentTo = 75f;

    /// <summary> How that share follows what it should be: in seconds, and degrees a second at the most, unhurried, as an elbow drifts round; and how small a change of it, in degrees, is left be. </summary>
    private const float ShoulderSettle = 0.15f, ShoulderFastest = 120f, ShoulderStays = 0.5f;

    /// <summary> How far the upper arm of a held hand can take the hand's roll at the most (see <see cref="ShoulderFrom"/>), in radians, for the arm that brings its wrist to <paramref name="wristTarget"/> (model space). </summary>
    private static float ShoulderHelps(HandState hand, Vector3 wristTarget)
    {
        var (upper, lower) = (Vector3.Distance(hand.RestUpper.Pos, hand.RestLower.Pos), Vector3.Distance(hand.RestLower.Pos, hand.RestEnd.Pos));
        var reach = Math.Clamp(Vector3.Distance(hand.RestUpper.Pos, wristTarget), MathF.Abs(upper - lower) + 1e-4f, upper + lower);
        var opening = MathF.Acos(Math.Clamp((upper * upper + lower * lower - reach * reach) / MathF.Max(2f * upper * lower, 1e-8f), -1f, 1f));
        var straight = 1f - DeformMath.SmoothStep(ShoulderBentFrom, ShoulderBentTo, 180f - opening / DeformMath.RadiansPerDegree);
        return float.IsFinite(straight) ? ShoulderMost * DeformMath.RadiansPerDegree * straight : 0f;
    }

    /// <summary> The same for a hand holding a hand: under half a turn, so which way round it went is never in doubt. </summary>
    public const float HeldRollMost = 125f;

    /// <summary>
    /// How fast a held hand rolls round its forearm at most, in degrees per second, when held fully; from
    /// <see cref="RollSlowFrom"/> of the way held on that comes in, so it never starts or stops with a jolt.
    /// </summary>
    private const float RollFastest = 170f, RollSlowFrom = 0.5f;

    /// <summary>
    /// How far round its own length a forearm is against its upper arm, counted from the arm as it was first seen
    /// (see <see cref="HandState.MadeUpper"/>), in radians from minus half a turn to half a turn.
    /// </summary>
    private static float ForearmRollAt(HandState hand, Quaternion upper, Quaternion lower)
        => HandShape.RollOf(Quaternion.Normalize(hand.MadeUpper * Quaternion.Conjugate(upper) * lower * Quaternion.Conjugate(hand.MadeLower)), hand.MadeAlong, wrap: true);

    /// <summary>
    /// The forearm's roll round its own length beyond the animation's, counted on from last frame's
    /// (<see cref="HandState.ForearmRoll"/>), and the forearm bone rolled back within <see cref="ForearmRollMost"/>
    /// where it would go further: an arm swung round a held hand, as under a fast dance, otherwise takes the forearm
    /// on round with it, right round. Returns the roll.
    /// </summary>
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

        // Rolling the bone round its own length rolls it against the upper arm by just as much.
        if (kept != roll)
            turnLower = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(forearmNow, kept - roll) * turnLower);
        return kept;
    }

    /// <summary> An angle in radians brought into the range from minus half a turn to half a turn. </summary>
    private static float Wrap(float radians) => MathF.IEEERemainder(radians, 2f * MathF.PI);

    /// <summary>
    /// The side the animation has the elbow on, for an arm whose wrist is to go along <paramref name="line"/> from the
    /// shoulder (unit direction): the way the elbow is off that line, which gives the elbow nearest the animation's.
    /// An elbow hardly off that line says little that way, though, and what it says turns right round as the line
    /// goes by it, as while an arm the animation holds almost straight is let go: an elbow following that would swing
    /// from one side to the other from frame to frame. There it is the way the elbow is off the animation's own
    /// shoulder-to-wrist line instead, carried over to the line given, which changes only as the animation does. Once
    /// the wrist goes where the animation has it, the two are the same. <paramref name="clear"/> as for
    /// <see cref="ReachSolver.Side"/>, of whichever counts.
    /// </summary>
    private static Vector3 OwnSide(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 line, out float clear)
    {
        var side = ReachSolver.Side(shoulder, elbow, line, out clear);
        var trust = DeformMath.SmoothStep(OwnSideLeast, OwnSideEnough, clear);
        var own = wrist - shoulder;
        if (trust >= 1f || own.LengthSquared() < 1e-10f)
            return side;

        own = Vector3.Normalize(own);
        var ownSide = ReachSolver.Side(shoulder, elbow, own, out var ownClear);
        var carried = Vector3.Transform(ownSide, DeformMath.FromTo(own, line));
        carried -= line * Vector3.Dot(carried, line);
        if (carried.LengthSquared() < 1e-8f)
            return side;

        var mixed = side * MathF.Max(clear, 1e-3f) + Vector3.Normalize(carried) * (ownClear * (1f - trust));
        if (mixed.LengthSquared() < 1e-10f)
            return side;

        clear = clear * trust + ownClear * (1f - trust);
        return Vector3.Normalize(mixed);
    }

    /// <summary>
    /// How much a held hand's wrist, going to <paramref name="wristTarget"/> (model space), is behind its own back, 0 to
    /// 1: further behind its shoulder than <see cref="BehindFrom"/> (in full from <see cref="BehindTo"/>), and no further out
    /// to the side than <see cref="BehindOutward"/> half shoulder widths beyond the shoulder (in full from in line with it).
    /// A hand held beside the body as two walk hand in hand, even a step behind, is out to the side by 0.45 and more.
    /// </summary>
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

    /// <summary> See <see cref="BehindBack"/>: metres for a body of the usual size, and half shoulder widths. </summary>
    private const float BehindFrom = 0.06f, BehindTo = 0.12f, BehindOutward = 0.25f;

    /// <summary>
    /// How far off the line to the target an elbow has to be, as a share of the upper arm, for the side it is on to
    /// count alone, and below which the animation's own side counts as much as the elbow is off its own line (see
    /// <see cref="OwnSide"/>).
    /// </summary>
    private const float OwnSideLeast = 0.05f, OwnSideEnough = 0.2f;

    /// <summary>
    /// The side the elbow goes to, for an arm whose wrist is to go along <paramref name="line"/> from the shoulder: the
    /// elbow nearest the animation's (<see cref="OwnSide"/>), as long as that bends the arm the way an elbow bends.
    /// An arm hanging almost straight has its elbow only a few centimetres off its own line, so the elbow nearest the
    /// animation's turns right round as soon as the line tilts a little: raised out to the side it would point down
    /// and in, lifted to a taller one's hand into the ribs, reached back or across forward, the forearm bending
    /// sideways or backwards against the upper arm. The elbow's own way, the side the animation has it on off its own
    /// shoulder-to-wrist line carried along as that line swings to the new one (see <see cref="CarriedSide"/>), never
    /// does. So the further the nearest elbow is round from the elbow's own way, from <see cref="SideTrustedWithin"/>
    /// on, the more the elbow goes its own way instead, all the way from <see cref="SideOwnFrom"/> on.
    /// But not for a hand held behind its own back (<paramref name="behindBack"/>, see <see cref="BehindBack"/>): there
    /// the forearm lies across the back with the elbow low, as an arm reaches behind it, which is the wanted look
    /// seated, left hand in left hand. Its own way would have the upper arm up level with the shoulder and as far back
    /// as a shoulder goes, the elbow pointing up, 33 cm off that look.
    /// </summary>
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

    /// <summary>
    /// The upper arm bone, swung by <paramref name="swing"/> from where the animation has it to point along
    /// <paramref name="upperNow"/>, rolled about its own length so that its elbow bends the forearm toward
    /// <paramref name="forearmNow"/> the way the animation's elbow bends it: as far as <paramref name="most"/> degrees,
    /// and in any case so far that it bends it no more than <see cref="HingeWithin"/> round from that way; never further
    /// than <see cref="HingeRollMost"/>.
    /// </summary>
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

        // Where the elbow was swung round for the hand's roll (see ShoulderFrom), the upper arm rolls along by all of
        // that, on top of what it rolls for the elbow as it would be without: the elbow bends as true as it did.
        var whole = HingeRollMost * DeformMath.RadiansPerDegree;
        var own = Wrap(angle - share);
        var room = MathF.Max(0f, most * DeformMath.RadiansPerDegree - MathF.Abs(share));
        var limit = MathF.Min(MathF.Max(room, MathF.Abs(own) - HingeWithin * DeformMath.RadiansPerDegree), whole);

        // How far round its hinge the elbow is still bent once the upper arm has rolled as far as it does.
        var rolled = Math.Clamp(Math.Clamp(own, -limit, limit) + share, -whole, whole);
        wrung = MathF.Max(0f, MathF.Abs(angle - rolled) - HingeWithin * DeformMath.RadiansPerDegree) * trust / DeformMath.RadiansPerDegree;
        return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(upperNow, rolled * trust) * swing);
    }

    /// <summary>
    /// The side the elbow goes to, kept where a shoulder lets it be: the upper arm no further behind the line of the
    /// shoulders than <see cref="UpperBackMost"/> degrees, walking hand in hand <see cref="WalkUpperBackMost"/> (or than the
    /// animation has it). Where <paramref name="side"/>
    /// would go further, the elbow goes round the shoulder-to-wrist line until it does not: the way round that lowers
    /// it, unless the other way is nearer by more than <see cref="SinkFirst"/> degrees (near that edge, whichever is
    /// nearer <paramref name="previous"/>); with <paramref name="nearest"/>, simply the nearer way round, or the way round
    /// that ends nearer <paramref name="previous"/> where one is given. The wrist
    /// stays where it goes. Model space throughout. Any limb but the game's two arms is left as it is.
    /// </summary>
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

        // As far as the animation itself goes, never less.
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

        // Round the line a step at a time each way until one side does; then just as far round as it takes, so the
        // elbow goes along the edge of where it may be as the arm moves, not from step to step.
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

        // Each way round, how far round it takes; the way that lowers the elbow goes first, as an elbow sinks rather
        // than rises, unless the other is much the nearer.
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
                foreach (var way in new[] { 1f, -1f })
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

        // Walking hand in hand, barely past the edge, only as far round as that is past it: a moment past the edge is room
        // the shoulder has (the nearest pass allows a little more), and the elbow does not swing a long way round for a
        // sliver of it, only to swing back the moment the arm is within it again. Nor at the very end of letting go, when
        // the arm is all but back on its animation (see RoomFadeFrom).
        // A hold that is only beginning goes round all the way from the start: left for later, the elbow would have to
        // swing round all at once the moment the upper arm came to the very edge (46 degrees in a frame at 0.15 of a hold).
        var soft = walking ? DeformMath.SmoothStep(0f, RoomSoft, Breaks(side)) * (hand.WeightVelocity < 0f ? MathF.Min(1f, weight / RoomFadeFrom) : 1f) : 1f;
        return Round(chosen * soft);
    }

    /// <summary>
    /// Walking hand in hand, a held arm's elbow folds no further than an elbow does (<see cref="HeldFoldMost"/>), unless the animation itself
    /// folds it further: a wrist target nearer the shoulder than that leaves it goes out from the shoulder along its line
    /// as far as that, and the hand falls that much short. Model space.
    /// </summary>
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

    /// <summary>
    /// How far ahead, in seconds, a held arm's elbow swinging round looks for which edge of where a shoulder lets it be
    /// it goes back to (see SolveArm): a frame at 30 frames a second, so at 60 and 144 it goes round as at 30. Not used
    /// walking hand in hand.
    /// </summary>
    private const float CrossAhead = 1f / 30f;

    /// <summary>
    /// Walking hand in hand, how far past the edge of what a shoulder does an upper arm is, as the sine of the angle, before
    /// the elbow goes all the way round to the side it goes to (see <see cref="ElbowRoom"/>); less past it, only that share
    /// of the way.
    /// </summary>
    private const float RoomSoft = 0.2f;

    /// <summary> Walking hand in hand, how much of the hold is left, letting go, when the elbow stops going round for the shoulder's sake but for the nearest pass (see <see cref="ElbowRoom"/>): a hold that has all but let go has its arm all but on its animation. </summary>
    private const float RoomFadeFrom = 0.4f;

    /// <summary>
    /// Walking hand in hand, how much of a held arm's weight is left, letting go, when the elbow starts having to come back
    /// to the animation's side: from there on, the further it has let go, the nearer (see SolveArm). Any other arm leaves
    /// it until 0.3; walking, that would swing the elbow round in the last frames as a body turns away.
    /// </summary>
    private const float HeldSideFade = 0.8f;

    /// <summary> How far round from the way its elbow bends a held arm's forearm may bend, in degrees, before the upper arm rolls along (see <see cref="HingeTrue"/>). </summary>
    public const float HingeWithin = 60f;

    /// <summary> How far a held arm's upper arm is rolled about its own length that way, at most, in degrees: about as far as a shoulder turns the arm (see <see cref="HingeTrue"/>). </summary>
    public const float HingeRollMost = 55f;

    /// <summary>
    /// How far behind the line of the shoulders an upper arm goes, in degrees: about as far as a shoulder reaches back;
    /// and how much further it may be for a moment while it swings round there from where it was.
    /// </summary>
    public const float UpperBackMost = 50f, UpperBackOver = 15f;

    /// <summary> The same walking hand in hand: an arm swinging along with the other's hand stays well within what a shoulder does. </summary>
    public const float WalkUpperBackMost = 40f, WalkUpperBackOver = 9f;

    /// <summary> How far round from the elbow's own way the elbow nearest the animation's may be and still be taken as it is, and from how far round the elbow goes its own way alone, in degrees (see <see cref="ElbowSide"/>). </summary>
    private const float SideTrustedWithin = 45f, SideOwnFrom = 85f;

    /// <summary>
    /// The elbow's own way for a wrist going along <paramref name="line"/>: the side the animation has the elbow on, off
    /// the animation's own shoulder-to-wrist line, carried to the new line by the shortest turn between the two, as the
    /// upper arm swings. <paramref name="clear"/> as for <see cref="ReachSolver.Side"/>. False where the animation's
    /// arm says nothing.
    /// </summary>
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

    /// <summary>
    /// Bends the arm so the grip point lands on a target, and turns the hand as <see cref="SolveArm"/> says.
    /// Everything hanging on the three bones (twist bones, fingers) follows as rigid pieces. Returns how far short
    /// of the target the arm stays.
    /// </summary>
    private static float WriteArm(HandState hand, Vector3 gripTarget, Vector3 palmTarget, Vector3 fingersTarget, bool facing, float weight, long step, float dt, Vector3 sideHint = default, bool softReach = false, in SkinLie lie = default, bool forHold = false, in ArmRoom room = default)
    {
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

        (hand.LiePalm, hand.LieFingers, hand.LieLift) = (solve.LiePalm, solve.LieFingers, solve.LieLift * editor.WorldPerModel);
        (hand.LieForearm, hand.LieForearmShown, hand.LieRoll, hand.WristSpin, hand.LieStep)
            = (solve.LieForearm, solve.LieForearmShown, solve.LieRoll, solve.Spin, lie.On || lie.KeepJoint ? step : -10);
        (hand.HeldForearm, hand.HeldForearmShown, hand.HeldForearmStep) = (solve.HeldForearm, solve.HeldForearmShown, forHold && facing ? step : -10);

        // What the next frame goes on from.
        hand.ArmSide = solve.Side;
        (hand.ArmSteered, hand.SteerWait) = (solve.Steered, solve.SteerWait);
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

        // The forearm's twist bone near the wrist goes half of the way round with the hand, as the skin there
        // expects: without it the wrist would wring like a towel.
        if (hand.Twist.Valid && MathF.Abs(solve.Twist) > 1e-4f && editor.TryGet(hand.Twist, out var twist))
        {
            var half = Quaternion.CreateFromAxisAngle(Vector3.Normalize(solve.Wrist - solve.Elbow), solve.Twist * 0.5f);
            editor.MoveSubtree(hand.Twist, twist.Pos, twist.Pos, half, includeSelf: false, exclude: BoneRef.None);
            editor.Set(hand.Twist, new Xform(twist.Pos, Quaternion.Normalize(half * twist.Rot), twist.Scale));
        }

        editor.MoveSubtree(hand.End, wrist, solve.Wrist, solve.HandTurn, includeSelf: false, exclude: BoneRef.None);
        var turned = Quaternion.Normalize(solve.HandTurn * hand.RestEnd.Rot);
        editor.Set(hand.End, new Xform(solve.Wrist, turned, hand.RestEnd.Scale));

        // Where the point that meets the other hand has ended up with the hand, for what is drawn on the body.
        var inHand = hand.GripInHand;
        hand.ShownGripWorld = editor.ToWorld(solve.Wrist + Vector3.Transform(inHand, turned));
        hand.ShownGripBaseWorld = editor.ToWorld(solve.Wrist + Vector3.Transform(inHand - hand.GripOffset, turned));
        hand.ShownWristRot = Quaternion.Normalize(editor.RootRotation * turned);

        hand.AppliedTurn = solve.HandTurn;
        return solve.Shortfall;
    }

    /// <summary> The finger setting (HandSetup.FingerCurl) from which held fingers close all the way onto the other hand; below it they close that share of the way. </summary>
    private const float ClaspCurl = 0.6f;

    /// <summary> How much further than usual a holding thumb may open, in degrees, to come out of the other hand's way. </summary>
    private const float ClaspThumbOpen = 45f;

    /// <summary>
    /// A held finger's joint on its way to where it closes onto the other hand, in radians: most of the way within
    /// <see cref="ClaspSettle"/>, never faster than <see cref="ClaspCloses"/> closing or <see cref="ClaspOpens"/>
    /// opening, and changing pace no faster than <see cref="ClaspPace"/> (and no more in one frame than in a sixtieth of
    /// a second), so it neither snaps nor flicks back and forth however the other hand moves under it, at any frame
    /// rate. <paramref name="speed"/> is the joint's own, kept from frame to frame.
    /// </summary>
    private static float FingerToward(float angle, float wanted, ref float speed, float dt)
    {
        if (dt <= 0f)
            return angle;

        var degree = DeformMath.RadiansPerDegree;
        var aim = Math.Clamp((wanted - angle) / ClaspSettle, -ClaspOpens * degree, ClaspCloses * degree);
        var pace = ClaspPace * degree * MathF.Min(dt, 1f / 60f);
        speed += Math.Clamp(aim - speed, -pace, pace);
        var next = angle + speed * dt;
        if ((wanted - angle) * (wanted - next) <= 0f)
        {
            // Not past where it goes, and still once there.
            speed = 0f;
            return wanted;
        }

        return next;
    }

    /// <summary> See <see cref="FingerToward"/>: seconds, degrees a second, and degrees a second each second. </summary>
    private const float ClaspSettle = 0.1f, ClaspCloses = 120f, ClaspOpens = 200f, ClaspPace = 3500f;

    /// <summary> How far, in radians, where a held finger closes to has to move before the finger follows: less is let be, a little inside the other hand if so, so the fingers rest instead of chasing every move. </summary>
    private const float ClaspRest = 12f * DeformMath.RadiansPerDegree;

    /// <summary> How far a finger of a holding hand closes where nothing of the other hand comes under it, as a share of how far it can. </summary>
    private const float ClaspReach = 0.7f;

    /// <summary>
    /// The fingers of hands that hold each other palm to palm, once every arm has been written this frame: each closes
    /// onto the other hand as it is now, its pad on the skin, not inside, as a hand closes round a hand. Thumbs first,
    /// opened out of the other hand's way where they are in it and otherwise left as the animation has them, on the
    /// outside; then the fingers of the hand of each pair that keeps the arrangement, which find the other hand's thumb
    /// where that went and its fingers as they were closed a moment ago; then the other hand's fingers, which find
    /// those fingers closed. Eased from frame to frame, so a finger never snaps: one the other hand comes down on opens
    /// quickly, one with room closes gently.
    /// </summary>
    private void CloseHeldFingers(IReadOnlyList<Member> members, float dt)
    {
        // First, whether each pair's fingers look for where they close to this frame, or keep to where they closed.
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                if (hand.Clasp > 0f && hand.Holding && hand.Partner is { } partner && partner.Holding && partner.Clasp > 0f && hand.Id < partner.Id)
                    ClaspLooks(hand, partner, dt);
            }
        }

        for (var phase = 0; phase < 3; phase++)
        {
            foreach (var member in members)
            {
                foreach (var hand in member.Hands)
                {
                    if (hand.Clasp <= 0f || !hand.Holding || hand.Partner is not { } partner || !partner.Holding || partner.Clasp <= 0f
                        || hand.Owner.Editor is not { } editor || partner.Owner.Editor is not { } other)
                        continue;

                    // The second phase is for the first hand of a pair, the third for the second.
                    if (phase > 0 && (phase == 1) != (hand.Id < partner.Id))
                        continue;

                    ClaspFingers(hand, editor, partner, other, phase, dt);
                }
            }
        }
    }

    /// <summary> One phase of <see cref="CloseHeldFingers"/> for one hand: 0 its thumb, 1 or 2 its fingers. </summary>
    private void ClaspFingers(HandState hand, PoseEditor editor, HandState partner, PoseEditor other, int phase, float dt)
    {
        var palm = Vector3.Transform(hand.PalmModel, hand.AppliedTurn);
        var fingers = Vector3.Transform(hand.FingersModel, hand.AppliedTurn);
        if (!float.IsFinite(palm.X + palm.Y + palm.Z + fingers.X + fingers.Y + fingers.Z) || palm.LengthSquared() < 1e-8f || fingers.LengthSquared() < 1e-8f)
            return;

        (palm, fingers) = (Vector3.Normalize(palm), Vector3.Normalize(fingers));
        var thumb = phase == 0;
        if (!thumb)
        {
            // The four fingers take one shape, all the same: a hand's grip, counted from straight, whatever the
            // animation does with them, so a hand the animation has closed already does not close twice, and no finger
            // goes its own way. The hold's own weight fades it in and out.
            var share = MathF.Min(hand.Weight, 1f);
            var grip = share > 1e-4f ? Math.Clamp(hand.Clasp / share, 0f, 1f) : 0f;

            // Each finger in the one shape, as far as the setting asks, but no further than it goes before it comes
            // onto the other hand's palm, thumb or knuckles, so none goes through it. Its fingers past their first part
            // are left out: two hands that each made room for the other's fingers would chase each other.
            Span<float> room = stackalloc float[4];
            room.Fill(grip);
            if (grip > 0f && PalmAndThumb(partner, other, editor, out var held))
                GripRoom(hand, editor, palm, fingers, held, HandShape.HoldGripDegrees, room);

            // Neighbours close about as far as each other: none closed right up beside one that lies open.
            for (var pass = 0; pass < 2; pass++)
            {
                for (var i = 0; i < 4; i++)
                {
                    room[i] = MathF.Min(room[i], grip);
                    if (i > 0)
                        room[i] = MathF.Min(room[i], room[i - 1] + GripApart);
                    if (i < 3)
                        room[i] = MathF.Min(room[i], room[i + 1] + GripApart);
                }
            }

            // The hold keeps what it settled on while the hands sway against each other: a finger opens at once where
            // it would go well into the other hand, and closes further only once there has been room for a while.
            var going = hand.ClaspStep >= stepCount - 1;
            Span<float> shown = stackalloc float[4];
            for (var i = 0; i < 4; i++)
            {
                if (!going)
                {
                    (hand.GripTarget[i], hand.GripOffFor[i]) = (room[i], 0f);
                }
                else if (room[i] < hand.GripTarget[i] - 2f * GripKeeps)
                {
                    (hand.GripTarget[i], hand.GripOffFor[i]) = (room[i], 0f);
                }
                else if (MathF.Abs(room[i] - hand.GripTarget[i]) > GripKeeps)
                {
                    // Opening a little waits a moment, closing further longer: a sway back and forth changes nothing.
                    hand.GripOffFor[i] += dt;
                    if (hand.GripOffFor[i] >= (room[i] < hand.GripTarget[i] ? GripOpensAfter : GripWaits))
                        (hand.GripTarget[i], hand.GripOffFor[i]) = (room[i], 0f);
                }
                else
                {
                    hand.GripOffFor[i] = 0f;
                }

            }

            // What they settled on keeps neighbours together too, by closing the one well past the others less.
            for (var pass = 0; pass < 2; pass++)
            {
                for (var i = 0; i < 4; i++)
                {
                    if (i > 0)
                        hand.GripTarget[i] = MathF.Min(hand.GripTarget[i], hand.GripTarget[i - 1] + GripApart);
                    if (i < 3)
                        hand.GripTarget[i] = MathF.Min(hand.GripTarget[i], hand.GripTarget[i + 1] + GripApart);
                }
            }

            for (var i = 0; i < 4; i++)
            {
                if (going)
                    hand.GripNow[i] = GripToward(hand.GripNow[i], hand.GripTarget[i], ref hand.GripSpeed[i], dt);
                else
                    (hand.GripNow[i], hand.GripSpeed[i]) = (0f, 0f);
                shown[i] = hand.GripNow[i];
            }

            // From the animation's fingers over to the shape, never in a jump, also where the hold is already part way in.
            hand.GripShare = going ? hand.GripShare + Math.Clamp(share - hand.GripShare, -GripShareRate * dt, GripShareRate * dt) : 0f;
            ShapeFingers(hand, editor, palm, fingers, HandShape.HoldGripDegrees, shown, hand.GripShare, hand.ClaspShown, MathF.Min(hand.Clasp, 1f));
            hand.ClaspStep = stepCount;
            return;
        }

        var (from, to) = (HandState.Thumb, HandState.Thumb);
        Span<float> wanted = stackalloc float[HandGrip.Slots];
        wanted.Clear();
        var continued = hand.ClaspStep >= stepCount - 1;

        // Where the fingers close to is worked out every other frame, the two hands of a pair taking turns; in between
        // they go on toward what was found, which they reach no quicker than that anyway. A firm hold's fingers keep
        // to where they closed (see ClaspLooks): there what is worked out only counts where it opens a finger.
        var kept = continued && hand.ClaspLook == 0;
        var looked = !continued || hand.ClaspLook == 2 || ((stepCount + hand.Id) & 1) == 0;
        if (!looked)
        {
            hand.ClaspFound.AsSpan().CopyTo(wanted);
        }
        else
        {
            if (!HeldSurface(partner, other, editor, closed: phase == 2, out var surface))
                return;
            // A firm hold's fingers look from where they were last found to close to, not from where the hold keeps them:
            // the look is then a step or two, as quick as with fingers that are not kept (in eight holding hands round,
            // 4 microseconds a hand rather than 16).
            SolveGrip(hand, editor, palm, fingers, surface, wanted, from, to, ClaspThumbOpen, ClaspReach, spread: false, continued ? kept ? hand.ClaspHint : hand.ClaspFound : default, along: true, thumbReach: 0f);
        }

        for (var i = from * HandGrip.Joints; looked && i < (to + 1) * HandGrip.Joints; i++)
        {
            if (!float.IsFinite(wanted[i]))
                continue;

            // A finger only ever closes from where the animation has it, never bends back to keep out of the other
            // hand: a little inside it is fine.
            if (!thumb)
                wanted[i] = MathF.Max(wanted[i], 0f);
            hand.ClaspHint[i] = wanted[i];
            if (kept)
            {
                // Fingers that have closed stay as they are while the other hand shifts a little under them. Only one
                // the other hand has come well into opens, and stays that far open: it never closes and opens in turn.
                // Not while the hold is loose: the hands are apart then, and the fingers open with it as it is.
                if (wanted[i] < hand.ClaspFound[i] - ClaspOpensOver && hand.ClaspFirmFor > 0f)
                    hand.ClaspOpened = partner.ClaspOpened = true;
                else
                    wanted[i] = hand.ClaspFound[i];
            }
            else if (continued && hand.ClaspWrap[i] == hand.ClaspFound[i] && MathF.Abs(wanted[i] - hand.ClaspFound[i]) < ClaspRest)
            {
                // And on their way there they stay put for small changes.
                wanted[i] = hand.ClaspFound[i];
            }
        }

        // No finger closed right up beside one that lies open on the other hand.
        if (looked && !thumb)
            EvenFingers(hand, editor, palm, fingers, wanted);

        // Each joint goes there as a finger moves, softly starting and stopping, never snapping: closing gently,
        // opening as the other hand comes closer quicker, so a finger is inside the other hand no longer than a moment.
        for (var i = from * HandGrip.Joints; i < (to + 1) * HandGrip.Joints; i++)
        {
            if (!float.IsFinite(wanted[i]))
                continue;

            // A finger only ever closes from where the animation has it, never bends back to keep out of the other
            // hand: a little inside it is fine. Fingers that have closed stay put for small changes.
            if (!thumb)
                wanted[i] = MathF.Max(wanted[i], 0f);
            if (continued && hand.ClaspWrap[i] == hand.ClaspFound[i] && MathF.Abs(wanted[i] - hand.ClaspFound[i]) < ClaspRest)
                wanted[i] = hand.ClaspFound[i];

            if (continued)
                hand.ClaspWrap[i] = FingerToward(hand.ClaspWrap[i], wanted[i], ref hand.ClaspSpeed[i], dt);
            else
            {
                // A hold that has just begun closes the fingers from where the animation has them.
                hand.ClaspWrap[i] = 0f;
                hand.ClaspSpeed[i] = 0f;
            }

            hand.ClaspFound[i] = wanted[i];
        }

        // On their way there too, no finger stands closed right up beside one that lies open: what shows is evened out
        // as where they go to was.
        hand.ClaspWrap.AsSpan(from * HandGrip.Joints, (to + 1 - from) * HandGrip.Joints).CopyTo(hand.ClaspShown.AsSpan(from * HandGrip.Joints));
        if (!thumb)
            EvenFingers(hand, editor, palm, fingers, hand.ClaspShown);
        ApplyGrip(hand, editor, palm, hand.ClaspShown, MathF.Min(hand.Clasp, 1f), from, to, spread: false);
        if (!thumb)
            hand.ClaspStep = stepCount;
    }

    /// <summary>
    /// Whether the fingers of a pair of held hands look for where they close to this frame (<see cref="HandState.ClaspLook"/>).
    /// A hold coming together, or one that has loosened, looks all the time, as its hands are still on their way to each
    /// other. Once it has been firm for <see cref="ClaspFirmAfter"/> the fingers keep to where they closed: held hands
    /// shift and turn against each other a little with every sway of an arm, and fingers that follow each of those
    /// moves never rest. From then on a finger only opens, where the other hand comes well into it, and stays that far
    /// open. They all look again, once, going there as a finger moves, when the other hand has moved further against
    /// this one than <see cref="ClaspStays"/> or turned further than <see cref="ClaspStaysTurned"/> since they last
    /// did; and when the hands have come to rest again after moving and a finger had to open meanwhile. A hold that
    /// keeps being moved about, as walking hand in hand, makes them look less readily each time
    /// (<see cref="ClaspLooser"/>), so they settle on one way of closing and stay with it; that eases off again as the
    /// hold comes to rest.
    /// </summary>
    private void ClaspLooks(HandState first, HandState second, float dt)
    {
        var continued = first.ClaspStep >= stepCount - 1 && second.ClaspStep >= stepCount - 1;
        var firm = MathF.Min(first.Weight, second.Weight);
        if (!continued || firm < ClaspKeptFrom)
        {
            foreach (var hand in (ReadOnlySpan<HandState>)[first, second])
            {
                (hand.ClaspKept, hand.ClaspFirmFor, hand.ClaspSince, hand.ClaspLoose, hand.ClaspLook) = (false, 0f, 0f, 1f, 1);
                (hand.ClaspOpened, hand.ClaspShifted, hand.ClaspStillFor) = (false, false, 0f);
            }

            return;
        }

        var look = 0;
        first.ClaspFirmFor = firm >= ClaspFirm ? first.ClaspFirmFor + dt : 0f;
        if (!first.ClaspKept)
        {
            look = first.ClaspFirmFor >= ClaspFirmAfter ? 2 : 1;
        }
        else
        {
            // How long the two hands have lain still against each other.
            var (at, turn) = ClaspSeen(first, second);
            if (Vector3.Distance(at, first.ClaspStillAt) > ClaspStill * first.PalmLength
                || 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(turn, first.ClaspStillTurn)))) > ClaspStillTurned * DeformMath.RadiansPerDegree)
                (first.ClaspStillAt, first.ClaspStillTurn, first.ClaspStillFor) = (at, turn, 0f);
            else
                first.ClaspStillFor += dt;

            // Not while the hold is loose: its hands are apart then, and come back to where they were.
            first.ClaspSince += dt;
            var ready = first.ClaspFirmFor >= ClaspFirmAfter && first.ClaspSince >= ClaspAgain;
            if (ready && (ClaspMoved(first, second) || ClaspMoved(second, first)))
            {
                look = 2;
                first.ClaspLoose = MathF.Min(first.ClaspLoose * ClaspLooser, ClaspLoosest);
            }
            else
            {
                // At rest again after being moved about further than they would usually look again for, with a finger
                // left open by it: closed onto the other hand anew.
                // (Not for a finger that opened under a hand that only sways a little: closing those again every few
                // seconds would keep the fingers of a hold at rest moving 23 to 27 degrees a second.)
                first.ClaspShifted |= first.ClaspLoose > 1f && (ClaspMoved(first, second, 1f) || ClaspMoved(second, first, 1f));
                if (ready && first.ClaspShifted && (first.ClaspOpened || second.ClaspOpened) && first.ClaspStillFor >= ClaspStillAfter)
                    look = 2;
                first.ClaspLoose = 1f + (first.ClaspLoose - 1f) * MathF.Exp(-MathF.Max(dt, 0f) / ClaspTighten);
            }
        }

        if (!float.IsFinite(first.ClaspLoose + first.ClaspSince + first.ClaspFirmFor + first.ClaspStillFor))
            (first.ClaspLoose, first.ClaspSince, first.ClaspFirmFor, first.ClaspStillFor) = (1f, 0f, 0f, 0f);
        if (look == 2)
        {
            // Where the other hand is now is where the fingers close to: they keep to that until it has clearly moved.
            (first.ClaspKept, first.ClaspSince) = (true, 0f);
            (first.ClaspOpened, second.ClaspOpened, first.ClaspShifted, first.ClaspStillFor) = (false, false, false, 0f);
            ClaspNote(first, second);
            ClaspNote(second, first);
            (first.ClaspStillAt, first.ClaspStillTurn) = (first.ClaspAt, first.ClaspTurn);
        }

        (second.ClaspKept, second.ClaspFirmFor, second.ClaspSince, second.ClaspLoose) = (first.ClaspKept, first.ClaspFirmFor, first.ClaspSince, first.ClaspLoose);
        first.ClaspLook = second.ClaspLook = look;
    }

    /// <summary> Where the other hand of a hold is as this one sees it: its palm's middle in this hand bone's own axes (world metres), and its turn against this hand. </summary>
    private static (Vector3 At, Quaternion Turn) ClaspSeen(HandState hand, HandState other)
    {
        var own = Quaternion.Conjugate(hand.ShownWristRot);
        return (Vector3.Transform(other.ShownGripBaseWorld - hand.ShownGripBaseWorld, own), Quaternion.Normalize(own * other.ShownWristRot));
    }

    private static void ClaspNote(HandState hand, HandState other) => (hand.ClaspAt, hand.ClaspTurn) = ClaspSeen(hand, other);

    /// <summary> The other hand has clearly moved against this one since its fingers last looked for where to close (see <see cref="ClaspLooks"/>). </summary>
    private static bool ClaspMoved(HandState hand, HandState other, float loose = 0f)
    {
        if (!(loose > 0f))
            loose = hand.ClaspLoose;
        var (at, turn) = ClaspSeen(hand, other);
        var turned = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(turn, hand.ClaspTurn))));
        var moved = Vector3.Distance(at, hand.ClaspAt);
        if (!float.IsFinite(turned + moved))
            return true;

        return moved > ClaspStays * hand.PalmLength * loose || turned > ClaspStaysTurned * DeformMath.RadiansPerDegree * loose;
    }

    /// <summary> How firm a hold has to be (the weaker of its two hands), and for how long in seconds, before its fingers keep to where they closed; and below what they look all the time again (see <see cref="ClaspLooks"/>). </summary>
    private const float ClaspFirm = 0.93f, ClaspFirmAfter = 0.3f, ClaspKeptFrom = 0.25f;

    /// <summary>
    /// How far the other hand has to move against this one, as a share of this hand's length (wrist to the middle
    /// finger's base: about 2 cm), or turn against it, in degrees, before held fingers look again for where they close
    /// to; and no sooner after they last did than this, in seconds.
    /// </summary>
    private const float ClaspStays = 0.25f, ClaspStaysTurned = 25f, ClaspAgain = 0.5f;

    /// <summary> How far the other hand has to have come into a finger of a firm hold, as the angle the finger would have to open, in radians, before it opens (see <see cref="ClaspLooks"/>). </summary>
    private const float ClaspOpensOver = 2.5f * DeformMath.RadiansPerDegree;

    /// <summary> Two held hands lie still against each other while one moves less than this against the other, as a share of the hand's length, and turns less than this, in degrees; and for how long, in seconds, before fingers that had to open close onto the other hand anew. </summary>
    private const float ClaspStill = 0.08f, ClaspStillTurned = 8f, ClaspStillAfter = 0.6f;


    /// <summary> Each time held fingers have to look again, the other hand has to move this much further before the next; no more than <see cref="ClaspLoosest"/> times as far in all; and that eases off over about this many seconds of rest. </summary>
    private const float ClaspLooser = 1.6f, ClaspLoosest = 4f, ClaspTighten = 4f;

    /// <summary> How much less a finger may be closed than its neighbours, over its first two joints, in degrees (see <see cref="EvenFingers"/>). </summary>
    private const float ClaspEven = 36f;

    /// <summary>
    /// Evens out how far a holding hand's four fingers close, as worked out in <paramref name="wanted"/>: a finger with
    /// nothing under it closes right up while the one beside it, lying on the other hand, stays open, and stands out
    /// from the rest (a little finger standing straight up out of a hold). No finger ends up closed
    /// less than its neighbours by more than <see cref="ClaspEven"/> (the one beside it for the index and the little
    /// finger, the two beside it together for the others), over its first two joints with the closing in full: the
    /// neighbours open to that, so the fingers fan out from the one that lies on the other hand instead of leaving
    /// it standing. Nothing is closed further for it, so no finger goes into the other hand for it.
    /// </summary>
    private static void EvenFingers(HandState hand, PoseEditor editor, Vector3 palm, Vector3 fingers, Span<float> wanted)
    {
        // How far each finger is bent already, as the animation has it, over its first two joints, and how far it closes.
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        Span<float> curl = stackalloc float[4];
        Span<float> before = stackalloc float[4];
        for (var finger = HandState.Index; finger <= HandState.Little; finger++)
        {
            var slot = finger * HandGrip.Joints;
            var joints = FingerPoints(hand, editor, finger, fingers, points, straight: true);
            if (joints < 2 || !float.IsFinite(wanted[slot]) || !float.IsFinite(wanted[slot + 1]))
                return;

            var own = 0f;
            var hinge = Vector3.Zero;
            for (var k = 0; k < 2; k++)
            {
                var part = points[k + 1] - points[k];
                if (part.LengthSquared() < 1e-12f)
                    continue;
                var direction = Vector3.Normalize(part);
                hinge = HandGrip.Hinge(direction, palm, hinge);
                if (hinge == Vector3.Zero)
                    continue;
                var from = k == 0 ? fingers : points[k] - points[k - 1];
                from -= hinge * Vector3.Dot(from, hinge);
                var flat = direction - hinge * Vector3.Dot(direction, hinge);
                if (from.LengthSquared() > 1e-10f && flat.LengthSquared() > 1e-10f)
                    own += HandShape.Signed(Vector3.Normalize(from), Vector3.Normalize(flat), hinge);
            }

            curl[finger - 1] = own + MathF.Max(wanted[slot], 0f) + MathF.Max(wanted[slot + 1], 0f);
            before[finger - 1] = curl[finger - 1];
        }

        // Each finger in turn: where its neighbours are closed too far past it, they open, the one closed furthest first.
        var most = ClaspEven * DeformMath.RadiansPerDegree;
        for (var pass = 0; pass < 6; pass++)
        {
            for (var f = 0; f < 4; f++)
            {
                if (f is 0 or 3)
                {
                    var beside = f == 0 ? 1 : 2;
                    curl[beside] = MathF.Min(curl[beside], curl[f] + most);
                    continue;
                }

                var over = 0.5f * (curl[f - 1] + curl[f + 1]) - most - curl[f];
                if (over <= 0f)
                    continue;

                var (high, low) = curl[f - 1] > curl[f + 1] ? (f - 1, f + 1) : (f + 1, f - 1);
                var first = MathF.Min(2f * over, curl[high] - curl[low]);
                curl[high] -= first;
                over -= 0.5f * first;
                if (over > 0f)
                    (curl[high], curl[low]) = (curl[high] - over, curl[low] - over);
            }
        }

        for (var finger = HandState.Index; finger <= HandState.Little; finger++)
        {
            var f = finger - 1;
            if (!(curl[f] < before[f] - 1e-4f))
                continue;

            // Every joint by the same share of how far it closes, the last one along with them.
            var slot = finger * HandGrip.Joints;
            var (a, b) = (MathF.Max(wanted[slot], 0f), MathF.Max(wanted[slot + 1], 0f));
            var keep = a + b > 1e-5f ? MathF.Max(0f, 1f - (before[f] - curl[f]) / (a + b)) : 1f;
            (wanted[slot], wanted[slot + 1]) = (a * keep, b * keep);
            if (float.IsFinite(wanted[slot + 2]))
                wanted[slot + 2] = MathF.Max(wanted[slot + 2], 0f) * keep;
        }
    }

    /// <summary>
    /// The other hand as it is shown now, for this hand's fingers to close onto, in this hand's body's model space: its
    /// palm, its thumb, and its four fingers as they are once <paramref name="closed"/>, until then as they were closed a
    /// moment ago (or only the parts of them nearest the palm, which closing hardly moves). False where its bones
    /// cannot be read.
    /// </summary>
    private bool HeldSurface(HandState held, PoseEditor heldEditor, PoseEditor editor, bool closed, out HandSurface surface)
    {
        surface = default;
        if (!heldEditor.TryGet(held.End, out var wrist) || held.FingerJoints[HandState.Index] == 0 || held.FingerJoints[HandState.Little] == 0
            || !heldEditor.TryGet(held.Fingers[HandState.Index * 3], out var index) || !heldEditor.TryGet(held.Fingers[HandState.Little * 3], out var little))
            return false;

        Vector3 Here(Vector3 there) => editor.ToModel(heldEditor.ToWorld(there));
        var perWorld = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        surface = HandSurface.Of(Here(wrist.Pos), Here(index.Pos), Here(little.Pos), HandShape.HalfThickness * held.PalmLength * perWorld, HandGrip.PadShare * held.PalmLength * perWorld);
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        var way = Vector3.Transform(held.FingersModel, held.AppliedTurn);
        way = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : held.FingersModel;
        var palm = Vector3.Transform(held.PalmModel, held.AppliedTurn);
        palm = palm.LengthSquared() > 1e-8f ? Vector3.Normalize(palm) : held.PalmModel;

        // Fingers not closed yet this frame go where they were closed to a moment ago; where that is not known, only
        // the parts nearest the palm count, which closing hardly moves.
        var before = !closed && held.ClaspStep == stepCount - 1;
        for (var finger = HandState.Thumb; finger <= HandState.Little; finger++)
        {
            var joints = FingerPoints(held, heldEditor, finger, way, points, straight: true);
            if (before && finger != HandState.Thumb)
                CloseAsBefore(held, finger, points[..(joints + 1)], palm);
            for (var k = 0; k < (closed || before || finger == HandState.Thumb ? joints : Math.Min(joints, 1)); k++)
                surface.Add(Here(points[k]), Here(points[k + 1]));
        }

        return true;
    }

    /// <summary> A finger's joints and tip (see FingerPoints) moved as ApplyGrip would close them by the hand's last held closing, without writing anything. </summary>
    private static void CloseAsBefore(HandState hand, int finger, Span<Vector3> points, Vector3 palm)
    {
        var joints = points.Length - 1;
        if (joints < 1)
            return;

        var share = MathF.Min(hand.Clasp, 1f);
        var hinge = Vector3.Zero;
        for (var k = 0; k < joints; k++)
        {
            var part = points[k + 1] - points[k];
            if (part.LengthSquared() < 1e-12f)
                continue;
            hinge = HandGrip.Hinge(Vector3.Normalize(part), palm, hinge);
            var angle = hand.ClaspShown[finger * HandGrip.Joints + k] * share;
            if (hinge != Vector3.Zero && float.IsFinite(angle))
                HandGrip.Bend(points, k, hinge, angle);
        }
    }

    /// <summary>
    /// The four fingers of a hand on a body, all in one shape: as good as flat, closed only as far as
    /// <paramref name="amount"/> of a grip, counted from straight rather than from the animation, so a hand the
    /// animation has closed opens flat onto the body. Called after the hand has been placed. The thumb stays as the
    /// animation has it. <paramref name="amount"/> carries the hand's weight, which fades the shape in.
    /// </summary>
    private static void CurlFingers(HandState hand, float amount)
    {
        if (amount <= 0f || hand.Owner.Editor is not { } editor)
            return;

        var palm = Vector3.Transform(hand.PalmModel, hand.AppliedTurn);
        var fingers = Vector3.Transform(hand.FingersModel, hand.AppliedTurn);
        if (!float.IsFinite(palm.X + palm.Y + palm.Z + fingers.X + fingers.Y + fingers.Z) || palm.LengthSquared() < 1e-8f || fingers.LengthSquared() < 1e-8f)
            return;

        var share = Math.Clamp(hand.Weight, 0f, 1f);
        var grip = share > 1e-4f ? Math.Clamp(amount / share, 0f, 1f) : 0f;
        ShapeFingers(hand, editor, Vector3.Normalize(palm), Vector3.Normalize(fingers), HandShape.FullGrip, [grip], share, default, 1f);
    }

    /// <summary> How fast the holding grip closes and opens, as a share of all of it a second: gently closing, opening quicker as the other hand comes in. </summary>
    private const float GripCloses = 1.5f, GripOpens = 5f;

    /// <summary> How far the room may be off the grip a finger settled on, as a share of all of it, before the grip follows; and for how long there has to be more room, in seconds. </summary>
    private const float GripKeeps = 0.15f, GripWaits = 1f, GripOpensAfter = 0.35f;

    /// <summary> How much further than its neighbour a held finger may close, as a share of the grip. </summary>
    private const float GripApart = 0.2f;

    /// <summary> How fast the fingers go over from the animation's shape to the grip's, as a share a second. </summary>
    private const float GripShareRate = 3f;

    /// <summary> The other hand as a surface for a holding hand's fingers: its palm and its thumb, not its fingers (see HeldSurface). </summary>
    private static bool PalmAndThumb(HandState held, PoseEditor heldEditor, PoseEditor editor, out HandSurface surface)
    {
        surface = default;
        if (!heldEditor.TryGet(held.End, out var wrist) || held.FingerJoints[HandState.Index] == 0 || held.FingerJoints[HandState.Little] == 0
            || !heldEditor.TryGet(held.Fingers[HandState.Index * 3], out var index) || !heldEditor.TryGet(held.Fingers[HandState.Little * 3], out var little))
            return false;

        Vector3 Here(Vector3 there) => editor.ToModel(heldEditor.ToWorld(there));
        var perWorld = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        surface = HandSurface.Of(Here(wrist.Pos), Here(index.Pos), Here(little.Pos), HandShape.HalfThickness * held.PalmLength * perWorld, HandGrip.PadShare * held.PalmLength * perWorld);
        var way = Vector3.Transform(held.FingersModel, held.AppliedTurn);
        way = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : held.FingersModel;
        Span<Vector3> points = stackalloc Vector3[HandGrip.Joints + 1];
        var joints = FingerPoints(held, heldEditor, HandState.Thumb, way, points, straight: true);
        for (var k = 0; k < joints; k++)
            surface.Add(Here(points[k]), Here(points[k + 1]));

        // And the first part of each of its fingers, which its own grip hardly moves.
        for (var finger = HandState.Index; finger <= HandState.Little; finger++)
        {
            if (FingerPoints(held, heldEditor, finger, way, points, straight: true) > 0)
                surface.Add(Here(points[0]), Here(points[1]));
        }

        return true;
    }

    /// <summary> How far a finger's bone may come nearer the other hand than its pad, in metres: a finger rests on the other hand, a little in at the most. </summary>
    private const float GripSinks = 0.002f;

    /// <summary>
    /// A finger's share of the grip on its way to <paramref name="wanted"/>: most of the way within <see cref="GripEase"/>,
    /// no faster than <see cref="GripCloses"/> or <see cref="GripOpens"/>, and changing pace no faster than
    /// <see cref="GripEasePace"/>, so it starts and stops softly and never flicks. <paramref name="speed"/> is kept from frame to frame.
    /// </summary>
    private static float GripToward(float now, float wanted, ref float speed, float dt)
    {
        if (dt <= 0f || !float.IsFinite(wanted))
            return now;

        var aim = Math.Clamp((wanted - now) / GripEase, -GripOpens, GripCloses);
        speed += Math.Clamp(aim - speed, -GripEasePace * dt, GripEasePace * dt);
        var next = now + speed * dt;
        if ((wanted - now) * (wanted - next) <= 0f)
        {
            speed = 0f;
            return wanted;
        }

        return next;
    }

    /// <summary> See <see cref="GripToward"/>: seconds, and a share of the grip a second each second. </summary>
    private const float GripEase = 0.15f, GripEasePace = 12f;

    /// <summary>
    /// For each of the four fingers, index first, the most of the shape (0 flat, 1 all of it) it can take before a part
    /// of it comes nearer the other hand than its pad, less <see cref="GripSinks"/>, or nearer than it already is lying
    /// flat; never more than <paramref name="rooms"/> holds already.
    /// </summary>
    private static void GripRoom(HandState hand, PoseEditor editor, Vector3 palm, Vector3 straight, in HandSurface surface, ReadOnlySpan<float> degrees, Span<float> rooms)
    {
        var perWorld = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        var nearest = (HandGrip.PadShare * hand.PalmLength - GripSinks) * perWorld;
        const int Stride = HandGrip.Joints + 1;
        Span<Vector3> start = stackalloc Vector3[4 * Stride];
        Span<int> joints = stackalloc int[4];
        for (var i = 0; i < 4; i++)
            joints[i] = FingerPoints(hand, editor, HandState.Index + i, straight, start.Slice(i * Stride, Stride), straight: true);

        // How near each part of a finger may come: no nearer than its pad, or where it is nearer already lying flat,
        // no nearer than that (a little slack, so a finger that lies on the other hand may still close round it).
        Span<Vector3> points = stackalloc Vector3[Stride];
        Span<float> least = stackalloc float[4 * 2 * HandGrip.Joints];
        least.Fill(nearest);
        GripFits(0f, surface, start, joints, points, palm, straight, degrees, least, measure: true);
        var slack = 0.0005f * perWorld;
        for (var i = 0; i < least.Length; i++)
            least[i] = MathF.Min(nearest, least[i]) - slack;

        Span<int> one = stackalloc int[4];
        for (var i = 0; i < 4; i++)
        {
            // One finger at a time: the others count as having no joints.
            one.Clear();
            one[i] = joints[i];
            if (one[i] == 0 || GripFits(rooms[i], surface, start, one, points, palm, straight, degrees, least))
                continue;

            var (low, high) = (0f, rooms[i]);
            for (var step = 0; step < 6; step++)
            {
                var middle = 0.5f * (low + high);
                if (GripFits(middle, surface, start, one, points, palm, straight, degrees, least))
                    low = middle;
                else
                    high = middle;
            }

            rooms[i] = low;
        }
    }

    /// <summary>
    /// For <see cref="GripRoom"/>: whether all four fingers in the shape by this much keep each part's middle and far end
    /// at least as far from the other hand as <paramref name="least"/> says for it. With <paramref name="measure"/>, writes
    /// how far each is into <paramref name="least"/> instead, and says true.
    /// </summary>
    private static bool GripFits(float grip, in HandSurface held, ReadOnlySpan<Vector3> start, ReadOnlySpan<int> joints, Span<Vector3> points, Vector3 palm, Vector3 straight,
        ReadOnlySpan<float> degrees, Span<float> least, bool measure = false)
    {
        const int Stride = HandGrip.Joints + 1;
        for (var i = 0; i < joints.Length; i++)
        {
            var count = joints[i];
            if (count == 0)
                continue;
            start.Slice(i * Stride, count + 1).CopyTo(points);
            ShapePoints(points[..(count + 1)], count, palm, straight, degrees, grip);
            for (var k = 0; k < count; k++)
            {
                var slot = (i * HandGrip.Joints + k) * 2;
                var (middle, end) = (held.Distance(Vector3.Lerp(points[k], points[k + 1], 0.5f)), held.Distance(points[k + 1]));
                if (measure)
                    (least[slot], least[slot + 1]) = (middle, end);
                else if (middle < least[slot] || end < least[slot + 1])
                    return false;
            }
        }

        return true;
    }

    /// <summary> A finger's joints and tip (see FingerPoints) moved as ShapeFingers would bend them, without writing anything. </summary>
    private static void ShapePoints(Span<Vector3> points, int joints, Vector3 palm, Vector3 straight, ReadOnlySpan<float> degrees, float grip)
    {
        var before = straight;
        var hinge = Vector3.Zero;
        for (var k = 0; k < joints; k++)
        {
            var part = points[k + 1] - points[k];
            if (part.LengthSquared() < 1e-12f)
                continue;

            var direction = Vector3.Normalize(part);
            var axis = HandGrip.Hinge(before, palm, hinge);
            if (axis == Vector3.Zero)
            {
                before = direction;
                continue;
            }

            hinge = axis;

            // The last part has no bone of its own after it: FingerPoints put it straight on, and ShapeFingers bends
            // it to the shape from what it reckons the animation had (see TipFollows), so here it bends by the shape.
            var bend = k == joints - 1 ? 0f : MathF.Atan2(Vector3.Dot(Vector3.Cross(before, direction), axis), Vector3.Dot(before, direction));
            var turnBy = degrees[Math.Min(k, degrees.Length - 1)] * grip * DeformMath.RadiansPerDegree - bend;
            if (float.IsFinite(turnBy))
                HandGrip.Bend(points, k, axis, turnBy);
            before = Vector3.Normalize(points[k + 1] - points[k]);
        }
    }

    /// <summary>
    /// How far the animation bends a finger's last joint, which has no bone after it to show it, reckoned as this
    /// share of how far it bends the joint before it: fingers curl together. Every bone of the game has axes of its own,
    /// so a bone's turn alone cannot tell.
    /// </summary>
    private const float TipFollows = 0.8f;

    /// <summary>
    /// Puts the four fingers in one shape: every joint bent <paramref name="degrees"/> times the finger's share of it
    /// in <paramref name="grips"/> (index first; one value for all) from straight, toward the palm, whatever the
    /// animation has; 0 is flat. How far the animation bends a joint is read from where its part of the finger points,
    /// against the part before it (for the first joint, against the way the fingers point when straight); the last
    /// part has no bone after it, so its bend is reckoned from the joint before (see TipFollows).
    /// <paramref name="share"/> fades from the animation's fingers (0) to the shape (1). Where <paramref name="shown"/>
    /// is given, each joint's turn is kept there in the measure ApplyGrip uses, as a share <paramref name="shownShare"/> of it.
    /// </summary>
    private static void ShapeFingers(HandState hand, PoseEditor editor, Vector3 palm, Vector3 straight, ReadOnlySpan<float> degrees, ReadOnlySpan<float> grips, float share,
        Span<float> shown, float shownShare)
    {
        if (share <= 0f)
            return;

        for (var finger = HandState.Index; finger <= HandState.Little; finger++)
        {
            var joints = Math.Min(hand.FingerJoints[finger], HandGrip.Joints);
            var before = straight;
            var hinge = Vector3.Zero;
            var bentBefore = 0f;
            for (var k = 0; k < joints; k++)
            {
                var bone = hand.Fingers[finger * 3 + k];
                if (!editor.TryGet(bone, out var joint))
                    break;

                // Where the part of the finger after this joint points: toward the next joint. The last part has no
                // bone after it; it is taken to go on from the part before (TipFollows reckons the animation's bend).
                var last = k + 1 >= joints;
                var direction = before;
                if (!last)
                {
                    if (!editor.TryGet(hand.Fingers[finger * 3 + k + 1], out var next) || (next.Pos - joint.Pos).LengthSquared() <= 1e-10f)
                        break;
                    direction = Vector3.Normalize(next.Pos - joint.Pos);
                }

                var axis = HandGrip.Hinge(before, palm, hinge);
                if (axis == Vector3.Zero)
                {
                    before = direction;
                    continue;
                }

                hinge = axis;
                var bend = last ? TipFollows * bentBefore : MathF.Atan2(Vector3.Dot(Vector3.Cross(before, direction), axis), Vector3.Dot(before, direction));
                bentBefore = bend;
                var turnBy = degrees[Math.Min(k, degrees.Length - 1)] * grips[Math.Min(finger - HandState.Index, grips.Length - 1)] * DeformMath.RadiansPerDegree - bend;
                if (!float.IsFinite(turnBy))
                    break;

                if (shown.Length >= HandGrip.Slots)
                    shown[finger * HandGrip.Joints + k] = shownShare > 1e-4f ? turnBy * share / shownShare : 0f;

                var angle = turnBy * share;
                if (MathF.Abs(angle) > 1e-5f)
                {
                    var turn = Quaternion.CreateFromAxisAngle(axis, angle);
                    editor.MoveSubtree(bone, joint.Pos, joint.Pos, turn, includeSelf: false, exclude: BoneRef.None);
                    editor.Set(bone, new Xform(joint.Pos, Quaternion.Normalize(turn * joint.Rot), joint.Scale));
                    direction = Vector3.Normalize(Vector3.Transform(direction, turn));
                }

                before = direction;
            }
        }
    }

    // ---- test motion ----

    /// <summary> Slides one character toward its nearest partner and back, along the line between plug base and socket. </summary>
    private bool ApplyTestMotion(List<Member> members, Member mover, in TestMotion test, float dt)
    {
        if (!mover.Ready)
        {
            TestStatus = $"{mover.Label} is not here";
            return false;
        }

        // The nearest plug-and-socket pair that involves the mover, whatever the reach.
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

        // 0 at rest, 1 at the closest point, and back; eased at both ends.
        var travel = 0.5f * (1f - MathF.Cos((float)(testPhase * 2.0 * Math.PI)));
        var metres = test.Amplitude * travel * testWeight;
        var offsetWorld = Vector3.Normalize(to - from) * metres;
        var offsetModel = editor.DirectionToModel(offsetWorld) / MathF.Max(editor.WorldPerModel, 1e-4f);

        editor.MoveSubtree(bone, before.Pos, before.Pos + offsetModel, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        TestStatus = $"moving {mover.Label}: {metres * 100f:F1} cm";
        return true;
    }
}
