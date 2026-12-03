using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> One plug on one character: what is set up, what was found this frame, and what it is doing. </summary>
internal sealed class PlugState
{
    public readonly Member Owner;
    public PlugSetup Setup;
    public readonly PlugSolver Solver = new();

    // This frame's unbent chain.
    public readonly BoneRef[] Chain = new BoneRef[PlugSolver.MaxBones];
    public readonly Xform[] Rest = new Xform[PlugSolver.MaxBones];
    public int Count;
    public bool Found;
    public string Problem = string.Empty;

    /// <summary> The body does not have the chain's first bone: the plug is not on this body at all, which is no fault. </summary>
    public bool NotOnBody;

    private string bonesText = "\0";
    public string[] Names = [];

    // Carried from frame to frame.
    public SocketState? Target;

    // A socket that came into reach and how long it has stayed there: it is only taken once that is long enough.
    public SocketState? Candidate;
    public float CandidateFor;
    public float Weight, WeightVelocity;
    public Vector3 SpringPos, SpringVel;
    public bool SpringValid;
    public float InsideMemory;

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
internal sealed class SpotState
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

    /// <summary> How the character is turned: its own left, up and front, which a spot's offset goes along. </summary>
    public Quaternion FrameRot = Quaternion.Identity;

    /// <summary> The hand that is to rest on it this frame, if any. </summary>
    public HandState? Wanted;

    /// <summary> A place for adults only, which takes part only while adult content is on. </summary>
    public bool Adult => PartTemplates.IsAdult(Setup.Template);

    public SpotState(Member owner, SpotSetup setup)
    {
        Owner = owner;
        Setup = setup;
    }
}

/// <summary> One socket on one character. </summary>
internal sealed class SocketState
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

    /// <summary> 0 to 1: how far in the deepest plug is, already faded by that plug's strength. </summary>
    public float Amount;
    public float Girth = 1f;
    public PlugState? Occupant;

    // Carried from frame to frame.
    public float Weight, WeightVelocity;

    public SocketState(Member owner, SocketSetup setup)
    {
        Owner = owner;
        Setup = setup;
    }
}

/// <summary> One arm on one character whose hand can hold another character's hand. </summary>
internal sealed class HandState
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

    /// <summary> How far the forearm's twist bone was turned along with the held hand last frame, in radians. </summary>
    public float WristTwist;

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

    /// <summary> The spot this hand is to rest on this frame, and the one it rests on, when it touches instead of holding. </summary>
    public SpotState? WantedSpot, Spot;

    /// <summary> The hand was round somebody in a hug last frame. </summary>
    public bool Hugging;

    /// <summary> The hand rests where the user put it by dragging, this frame. </summary>
    public bool Pinned;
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

    public HandState(Member owner, HandSetup setup)
    {
        Owner = owner;
        Setup = setup;
    }
}

/// <summary> One character taking part. </summary>
internal sealed class Member
{
    public CharacterSetup Setup;
    public string Label;

    /// <summary> Set by the host every frame; null while the character is not there. </summary>
    public PoseEditor? Editor;

    /// <summary> The character the user plays. Set by the host. </summary>
    public bool IsLocal;

    /// <summary> What this character is to the user. Set by the host. </summary>
    public Kin Kin;

    private static int nextId;
    public readonly int Id = System.Threading.Interlocked.Increment(ref nextId);

    /// <summary> Who this character is to hug this frame, and who it hugs. </summary>
    public Member? HugWanted, HugPartner;

    /// <summary> How far the hug has gone, 0 to 1, and how fast that changes. </summary>
    public float HugWeight, HugVelocity;

    /// <summary> This character's arms go over the other's shoulders; otherwise round the waist. Settled when the hug starts. </summary>
    public bool HugHigh;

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
internal sealed class LinkEngine
{
    /// <summary>
    /// A link holds on a little past where it would be made: a pair of hands stays a pair up to this many grab
    /// distances apart, and a plug keeps its socket up to this many times its reach away. Both use this one value.
    /// </summary>
    private const float StayFactor = 1.25f;

    private static readonly string TooManyBones = $"at most {PlugSolver.MaxBones} chain bones";

    private readonly PlugSolver scratch = new();
    private readonly List<HandState> freeHands = new();
    private readonly List<(float Score, HandState A, HandState B)> handPairs = new();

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
    /// How fast a hold takes in that the animation swings the two hands apart, in grab distances a second. An
    /// emote throwing an arm out for a moment is over before the hold notices; hands that stay apart loosen it
    /// gradually. Characters that walk apart loosen it as fast as they walk, as before.
    /// </summary>
    public const float HeldGapGrowth = 0.5f;

    /// <summary> How far a hold kept through a swing may drag a hand from where the animation has it, in metres. </summary>
    public const float DragMost = 0.4f;

    /// <summary> How far the fingers of a hand resting on a body close, at most, 0 to 1. </summary>
    public const float TouchCurl = 0.3f;

    /// <summary> How close two chests have to be for a hug, in metres. </summary>
    public const float HugDistance = 0.5f;

    /// <summary> How far the two chests are apart when they touch, in metres: the depth of two bodies at the chest. </summary>
    public const float HugTouching = 0.24f;

    /// <summary> How far an upper body leans in at most, and how far the head turns aside, in degrees. </summary>
    public const float HugLeanMost = 15f, HugHeadTurn = 22f;

    // The places put-on hands get this frame, in the order they get them.
    private readonly HashSet<SpotState> pinClaims = new();

    // Where each chest was before the lean of this frame, for both of two characters to lean from.
    private readonly Dictionary<Member, Vector3> chestsBefore = new();

    // How long each pair of characters has stood facing each other close, as for hands.
    private readonly Dictionary<(int, int), (float Seconds, long Step)> hugsNear = new();
    private readonly List<(float Score, Member A, Member B)> hugPairs = new();

    // How long each pair of free hands has been within reach of each other, and the step that was last seen.
    private readonly Dictionary<(int, int), (float Seconds, long Step)> handsNear = new();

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
    }

    public void Step(IReadOnlyList<Member> members, bool enabled, float blendTime, in TestMotion test, float dt, bool handsEnabled = true)
    {
        stepCount++;
        foreach (var member in members)
        {
            member.Sync();
            Read(member);
        }

        DropStaleTargets(members);

        // The test motion goes first, so the bend and the depth see the moved character.
        if (test.Active && test.Mover != null)
            testMover = test.Mover;

        var moverPresent = testMover != null && Contains(members, testMover);
        testWeight = DeformMath.Ease(testWeight, enabled && AllowAdult && test.Active && moverPresent ? 1f : 0f, ref testVelocity, dt, 0.5f);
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

        // Hugs first: leaning in moves the arms, and everything after works from where they are then.
        PairHugs(members, enabled && handsEnabled, blendTime, dt);
        if (LeanForHugs(members))
        {
            foreach (var member in members)
            {
                if (member.HugWeight > 0f)
                    Read(member);
            }
        }

        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
                UpdatePlug(plug, members, enabled, blendTime, dt);
        }

        PairHands(members, enabled && handsEnabled, dt);
        PairSpots(members, enabled && handsEnabled, dt);

        var any = testWeight > 0f;
        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
            {
                UpdateSocket(socket, enabled, blendTime, dt);
                any |= socket.Weight > 0f;
            }

            foreach (var plug in member.Plugs)
                any |= plug.Weight > 0f;

            foreach (var hand in member.Hands)
            {
                // A hand rests on a spot, or holds a hand, never both: it lets go of the one before it takes the other.
                // In a hug both of the game's hands go round the other, once they are free.
                if (InHug(hand))
                    UpdateHugHand(hand, dt);
                else if (hand.Spot != null || (hand.Partner == null && hand.WantedSpot != null))
                    UpdateTouch(hand, blendTime, dt);
                else
                    UpdateHand(hand, blendTime, dt);
                any |= hand.Weight > 0f;
            }

            // A hug fades out too, also between characters whose hands take no part.
            any |= member.HugWeight > 0f;
        }

        HasWeight = any;
    }

    private static bool Contains(IReadOnlyList<Member> members, Member member)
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
        plug.Count = 0;
        plug.Solved = false;

        if (editor == null)
        {
            plug.Problem = "character not here";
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
                plug.NotOnBody = i == 0;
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
        if (editor == null)
        {
            spot.Problem = "character not here";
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
                var across = outward - line * Vector3.Dot(outward, line);
                if (across.LengthSquared() > 0.04f)
                    outward = Vector3.Normalize(across);
            }
        }

        var point = anchor + spot.Setup.Shift + outward * spot.Setup.Depth + spot.Setup.Offset;
        spot.AnchorWorld = editor.ToWorld(anchor);
        spot.FrameRot = editor.RootRotation;
        spot.WorldPos = editor.ToWorld(point);
        spot.WorldOut = Vector3.Normalize(editor.DirectionToWorld(outward));
        spot.Found = float.IsFinite(spot.WorldPos.X + spot.WorldPos.Y + spot.WorldPos.Z);
        spot.Problem = spot.Found ? string.Empty : "pose not ready";
    }

    private static void ReadSocket(SocketState socket, PoseEditor? editor)
    {
        socket.Found = false;
        socket.NotOnBody = false;
        socket.HasIntoBody = false;

        if (editor == null)
        {
            socket.Problem = "character not here";
            return;
        }

        var name = socket.Setup.Bone;
        if (string.IsNullOrWhiteSpace(name))
        {
            socket.Problem = "no bone chosen";
            return;
        }

        // Bone names arrive trimmed, as every part's do: Sanitize and the editor see to that, so they are looked up
        // as they are.
        var bone = editor.Find(name);
        if (!bone.Valid)
        {
            socket.NotOnBody = true;
            socket.Problem = "not on this body";
            return;
        }

        if (!editor.TryGet(bone, out socket.Rest))
        {
            socket.Problem = "pose not ready";
            return;
        }

        socket.Bone = bone;
        socket.BoneWorld = editor.ToWorld(socket.Rest.Pos);
        socket.WorldRot = Quaternion.Normalize(editor.RootRotation * socket.Rest.Rot);

        // The spot plugs aim for is the bone, unless the setup moves it: along the bone's own axes, so it
        // stays where it was put on the body however the body turns.
        var offset = socket.Setup.Offset;
        socket.WorldPos = offset == Vector3.Zero ? socket.BoneWorld : editor.ToWorld(socket.Rest.Pos + Vector3.Transform(offset, socket.Rest.Rot));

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

        socket.Found = true;
        socket.Problem = string.Empty;
    }

    private static void DropStaleTargets(IReadOnlyList<Member> members)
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
                }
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
    private static SocketTarget TargetFor(PlugState plug, SocketState socket, Vector3 positionModel)
    {
        var editor = plug.Owner.Editor!;
        var target = new SocketTarget { Pos = positionModel };

        var way = socket.Setup.WayIn;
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

            // Halfway between how the plug arrives and the way into the body, unless the two disagree badly.
            var toSocket = positionModel - plug.Rest[0].Pos;
            if (toSocket.LengthSquared() > 1e-10f)
            {
                var approach = Vector3.Normalize(toSocket);
                var blend = approach + into;
                if (Vector3.Dot(approach, into) > -0.5f && blend.LengthSquared() > 1e-6f)
                {
                    target.Inward = Vector3.Normalize(blend);
                    target.HasInward = true;
                }
            }
        }

        return target;
    }

    private void UpdatePlug(PlugState plug, IReadOnlyList<Member> members, bool enabled, float blendTime, float dt)
    {
        var owner = plug.Owner;
        var want = enabled && AllowAdult && plug.Setup.Enabled && plug.Found && owner.Ready;
        var settings = SettingsFor(plug);
        var rest = plug.Rest.AsSpan(0, plug.Count);

        // Pick the nearest socket on another character that the plug can reach.
        SocketState? best = null;
        var bestDistance = float.MaxValue;
        var currentDistance = float.MaxValue;
        var currentStillNear = false;
        plug.Nearest = null;
        plug.NearestDistance = float.MaxValue;
        if (want)
        {
            var metresPerUnit = owner.Editor!.WorldPerModel;
            foreach (var other in members)
            {
                if (ReferenceEquals(other, owner) || !other.Ready || !MayLink(owner, other))
                    continue;

                foreach (var socket in other.Sockets)
                {
                    if (!socket.Setup.Enabled || !socket.Found)
                        continue;

                    // Choosing needs only how far, how far off the line and how strongly; the chain itself is only
                    // bent for the socket it goes to, further down.
                    var target = TargetFor(plug, socket, owner.Editor!.ToModel(socket.WorldPos));
                    if (!scratch.Assess(rest, target, settings))
                        continue;

                    if (scratch.Distance * metresPerUnit < plug.NearestDistance)
                    {
                        plug.Nearest = socket;
                        plug.NearestDistance = scratch.Distance * metresPerUnit;
                        plug.NearestAngle = scratch.AngleDegrees;
                        plug.ReachWorld = settings.RangeFactor * scratch.Length * metresPerUnit;
                    }

                    // The socket it already has counts as "still its socket" a little past the reach and the angle.
                    if (ReferenceEquals(socket, plug.Target)
                        && scratch.Distance <= settings.RangeFactor * scratch.Length * StayFactor
                        && scratch.AngleDegrees <= settings.MaxAngleDegrees * 1.15f)
                        currentStillNear = true;

                    if (scratch.Engage <= 0f)
                        continue;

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
        }

        // A socket that has only just come into reach is taken once it has stayed there a moment.
        if (best != null && plug.Target == null)
        {
            if (ReferenceEquals(best, plug.Candidate))
                plug.CandidateFor += dt;
            else
                (plug.Candidate, plug.CandidateFor) = (best, 0f);

            if (plug.CandidateFor < TakeAfter)
                best = null;
        }
        else
        {
            (plug.Candidate, plug.CandidateFor) = (null, 0f);
        }

        // Changing sockets: fade out of the old one first, then take the new one.
        if (!ReferenceEquals(plug.Target, best) && (plug.Weight <= 0.02f || plug.Target == null))
        {
            if (best != null)
                Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" -> {best.Owner.Label} \"{best.Setup.Name}\"");
            else if (plug.Target != null)
                Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" let go of {plug.Target.Owner.Label} \"{plug.Target.Setup.Name}\"");

            plug.Target = best;
            plug.SpringValid = false;
            plug.InsideMemory = 0f;
            plug.Weight = plug.WeightVelocity = 0f;
            settings = SettingsFor(plug);
        }

        var active = plug.Target;
        var solved = false;
        if (active != null && plug.Found && owner.Ready && active.Found && active.Owner.Ready)
        {
            var exact = owner.Editor!.ToModel(active.WorldPos);
            var aim = SoftenedAim(plug, exact, dt);
            solved = plug.Solver.Solve(rest, TargetFor(plug, active, aim), settings);
        }

        var solver = plug.Solver;
        var engage = solved ? solver.Engage : 0f;
        var desired = want && solved && ReferenceEquals(active, best) ? engage : 0f;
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
            return;
        }

        var full = MathF.Max(active!.Setup.FullDepth, 0.05f) * solver.Length;
        var depthFraction = full > 1e-6f ? Math.Clamp(solver.Depth / full, 0f, 1f) : 0f;

        plug.InsideMemory = solver.Depth > 0f ? 1f : MathF.Max(0f, plug.InsideMemory - dt / 0.6f);

        if (plug.Weight > 0f)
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

        // Status.
        var editor = owner.Editor!;
        var metres = editor.WorldPerModel;
        plug.Length = solver.Length * metres;
        plug.Distance = solver.Distance * metres;
        plug.Depth = solver.Depth * metres;
        plug.DepthFraction = depthFraction;
        plug.Stretch = solver.Stretch;
        plug.BendLimited = solver.BendLimited;
        for (var k = 0; k < PlugSolver.PathPoints; k++)
            plug.PathWorld[k] = editor.ToWorld(solver.Path[k]);
        for (var i = 0; i < plug.Count; i++)
            plug.ChainWorld[i] = editor.ToWorld(Vector3.Lerp(plug.Rest[i].Pos, solver.Bones[i].Pos, plug.Weight));
        plug.ChainWorld[plug.Count] = editor.ToWorld(Vector3.Lerp(RestTip(plug), solver.TipEnd, plug.Weight));
        plug.SocketWorld = active.WorldPos;
        plug.InwardWorld = active.HasIntoBody ? active.WorldIntoBody : Vector3.Normalize(active.WorldPos - editor.ToWorld(plug.Rest[0].Pos));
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

    /// <summary> Bends the chain. Bones hanging on a chain bone follow it as rigid pieces. </summary>
    private static void WriteChain(PlugState plug, float weight)
    {
        var editor = plug.Owner.Editor!;
        for (var i = 0; i < plug.Count; i++)
        {
            var before = plug.Rest[i];
            var after = Xform.Blend(before, plug.Solver.Bones[i], weight);
            var turn = Quaternion.Normalize(after.Rot * Quaternion.Conjugate(before.Rot));
            var next = i + 1 < plug.Count ? plug.Chain[i + 1] : BoneRef.None;

            editor.MoveSubtree(plug.Chain[i], before.Pos, after.Pos, turn, includeSelf: false, exclude: next);
            editor.Set(plug.Chain[i], after);
        }
    }

    // ---- sockets ----

    private static void UpdateSocket(SocketState socket, bool enabled, float blendTime, float dt)
    {
        var on = enabled && socket.Setup.Enabled && socket.Found && socket.Owner.Ready;
        socket.Weight = DeformMath.Ease(socket.Weight, on ? 1f : 0f, ref socket.WeightVelocity, dt, blendTime);

        var amount = socket.Amount * socket.Weight;
        if (amount <= 0f || !socket.Found || !socket.Owner.Ready)
            return;

        var reactions = socket.Setup.Reactions;
        if (reactions == null)
            return;

        var editor = socket.Owner.Editor!;
        var girth = Math.Clamp(socket.Girth, 0.25f, 4f);
        for (var i = 0; i < reactions.Count; i++)
        {
            var reaction = reactions[i];
            if (reaction == null || string.IsNullOrWhiteSpace(reaction.Bone))
                continue;

            var strength = Shape(reaction, amount);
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

        // The twist bone has to hang on the forearm beside the hand. One that carries the hand itself is left
        // alone: turning it would turn the hand a second time.
        var twist = editor.Find(hand.TwistName);
        if (twist.Valid && twist.Partial == hand.Lower.Partial
                        && editor.IsDescendant(twist.Partial, twist.Index, hand.Lower.Index)
                        && !editor.IsDescendant(twist.Partial, hand.End.Index, twist.Index))
            hand.Twist = twist;
    }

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
        for (var pass = 0; pass < 24; pass++)
            meet = (Pull(meet, a) + Pull(meet, b)) * 0.5f;

        outOfReach = MathF.Max(
            MathF.Max(0f, Vector3.Distance(meet, a.ShoulderWorld) - a.ReachWorld),
            MathF.Max(0f, Vector3.Distance(meet, b.ShoulderWorld) - b.ReachWorld));
        return meet;
    }

    /// <summary> How far apart a hold takes its two hands to be: see <see cref="HandState.HeldGap"/>. Without a hold, how far apart they are. </summary>
    private static float HeldGapOf(HandState a, HandState b)
        => a.HeldGap >= 0f && ReferenceEquals(a.Partner, b) ? a.HeldGap : Vector3.Distance(a.GripWorld, b.GripWorld);

    /// <summary> The point itself when the hand can get there, otherwise the nearest point it can get to. </summary>
    private static Vector3 Pull(Vector3 point, HandState hand)
    {
        var fromShoulder = point - hand.ShoulderWorld;
        var distance = fromShoulder.Length();
        var limit = hand.ReachWorld * 0.99f;
        return distance > limit && distance > 1e-6f ? hand.ShoulderWorld + fromShoulder * (limit / distance) : point;
    }

    /// <summary>
    /// Decides which hands should hold which. Two hands that are holding stay together; nobody else can take
    /// either of them. The rest pair up closest first, every hand in at most one pair.
    /// </summary>
    private void PairHands(IReadOnlyList<Member> members, bool allowed, float dt)
    {
        freeHands.Clear();
        handPairs.Clear();
        pinClaims.Clear();
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                hand.Wanted = null;
                if (!allowed || !member.Ready || !hand.Setup.Enabled || !hand.Found || Hugs(hand))
                    continue;

                // A hand put on a place gets it, unless an earlier hand has that place already: that one goes on
                // holding hands as usual. The same order as in PairSpots, which gives the places out.
                if (PinTarget(hand, members) is { } pin && pinClaims.Add(pin))
                    continue;

                freeHands.Add(hand);
            }
        }

        // A hold that is really there is not up for grabs: in a group, a third hand coming closer would
        // otherwise pull a held hand away, and hands would keep changing partners.
        foreach (var hand in freeHands)
        {
            var partner = hand.Partner;
            if (partner == null || hand.Wanted != null || partner.Wanted != null || hand.Weight < 0.3f)
                continue;
            if (!ReferenceEquals(partner.Partner, hand) || !freeHands.Contains(partner) || !MayLink(hand.Owner, partner.Owner))
                continue;

            // As far apart as the hold takes them to be: hands swung apart for a moment are still a pair.
            var limit = MathF.Max(hand.Setup.GrabDistance, partner.Setup.GrabDistance) * StayFactor;
            if (HeldGapOf(hand, partner) >= limit)
                continue;

            hand.Wanted = partner;
            partner.Wanted = hand;
        }

        for (var i = 0; i < freeHands.Count; i++)
        {
            for (var j = i + 1; j < freeHands.Count; j++)
            {
                var a = freeHands[i];
                var b = freeHands[j];
                if (ReferenceEquals(a.Owner, b.Owner) || a.Wanted != null || b.Wanted != null || !MayLink(a.Owner, b.Owner))
                    continue;

                // Two hands that already hold stay a pair a little past the grab distance, and count as closer
                // than they are. Hands hovering at the edge, or several hands close together, would otherwise
                // swap partners with every small movement of the animation. Past the grab distance the hold has
                // no strength left, so staying a pair there changes nothing that can be seen.
                var holding = ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a);
                var gap = holding ? HeldGapOf(a, b) : Vector3.Distance(a.GripWorld, b.GripWorld);
                var limit = MathF.Max(a.Setup.GrabDistance, b.Setup.GrabDistance) * (holding ? StayFactor : 1f);
                if (gap >= limit)
                    continue;

                // Two hands that have only just come close take hold once they have stayed close a moment.
                if (!holding)
                {
                    var key = a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);
                    var seconds = handsNear.TryGetValue(key, out var near) && near.Step == stepCount - 1 ? near.Seconds + dt : 0f;
                    handsNear[key] = (seconds, stepCount);
                    if (seconds < TakeAfter)
                        continue;
                }

                handPairs.Add((holding ? gap * 0.5f : gap, a, b));
            }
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

        handPairs.Sort(static (x, y) => x.Score.CompareTo(y.Score));
        foreach (var (_, a, b) in handPairs)
        {
            if (a.Wanted != null || b.Wanted != null)
                continue;

            a.Wanted = b;
            b.Wanted = a;
        }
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
        var firm = DeformMath.SmoothStep(0.5f, 0.95f, MathF.Min(first.Weight, second.Weight));
        var keep = previous;
        if (continued && firm > 0f && keptA != Vector3.Zero && keptB != Vector3.Zero && (keptA - keptB).LengthSquared() > 0.25f)
        {
            var mixed = Vector3.Lerp(previous, Vector3.Normalize(keptA - keptB), firm);
            if (mixed.LengthSquared() > 0.25f)
                keep = Vector3.Normalize(mixed);
        }

        // Each hand belongs on its own side of the other. Coming together, that is the side the animation has it
        // on. Held firmly, the animation's hands may be anywhere, under an emote for one, and the side each arm
        // comes from is what counts: from one shoulder toward the other.
        var apart = Vector3.Lerp(second.GripWorld - first.GripWorld, second.ShoulderWorld - first.ShoulderWorld, firm);

        var contact = HandShape.ContactNormal(forearmA, palmA, forearmB, palmB, apart, keep);
        if (continued)
        {
            // Hands that change over to another arrangement roll over about their forearms.
            var eased = HandShape.RollToward(previous, contact, HandShape.Around(forearmA, forearmB), share);
            contact = float.IsFinite(eased.X + eased.Y + eased.Z) && eased.LengthSquared() > 0.25f ? eased : contact;
        }

        var fingers = Vector3.Zero;
        var other = Vector3.Zero;
        if (HandShape.Crossing(contact, forearmA, forearmB, previousFingers, previousOther, out var wantedA, out var wantedB))
        {
            fingers = previousFingers != Vector3.Zero ? Toward(previousFingers, wantedA, share, contact) : wantedA;
            other = previousOther != Vector3.Zero ? Toward(previousOther, wantedB, share, contact) : wantedB;
        }

        first.Contact = contact;
        first.ContactFingers = fingers;
        first.ContactFingersOther = other;
        first.ContactWith = second;
        first.ContactStep = stepCount;
    }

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

        var solve = SolveArm(hand, editor.ToModel(meet), Vector3.Zero, Vector3.Zero, facing: false, 1f, stepCount, dt);
        var along = solve.Wrist - solve.Elbow;
        if (!solve.IsFinite || along.LengthSquared() < 1e-10f)
            return;

        forearm = editor.DirectionToWorld(Vector3.Normalize(along));
        palm = editor.DirectionToWorld(Vector3.Normalize(Vector3.Transform(hand.PalmModel, solve.TurnLower)));
        if (hand.WristStep >= stepCount - 1)
        {
            var forearmBone = Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot);
            var held = Quaternion.Normalize(forearmBone * hand.WristJoint * Quaternion.Conjugate(hand.RestEnd.Rot));
            keptPalm = editor.DirectionToWorld(Vector3.Normalize(Vector3.Transform(hand.PalmModel, held)));
        }
    }

    // ---- hugs ----

    /// <summary>
    /// The place the user put this hand on by dragging it there, when that place is here, offered, and within the
    /// arm's reach; otherwise null, and the hand does as it would without.
    /// </summary>
    private SpotState? PinTarget(HandState hand, IReadOnlyList<Member> members)
    {
        var setup = hand.Setup;
        if (setup.PinTo.Length == 0 || setup.PinSpot.Length == 0 || !hand.Found || !hand.Owner.Ready)
            return null;

        foreach (var other in members)
        {
            if (ReferenceEquals(other, hand.Owner) || !other.Ready || !string.Equals(other.Label, setup.PinTo, StringComparison.Ordinal) || !MayLink(hand.Owner, other))
                continue;

            foreach (var spot in other.Spots)
            {
                if (!spot.Setup.Enabled || !spot.Found || !string.Equals(spot.Setup.Name, setup.PinSpot, StringComparison.Ordinal))
                    continue;

                // An adult place takes a hand only with adult content on here, on the hand's player's side, and
                // when the hand was put there as on an adult place.
                if (spot.Adult && (!AllowAdult || !hand.Owner.Setup.Adult || !setup.PinAdult))
                    return null;

                // Within reach of the arm, and not on the far side of the body: there the hand comes away.
                var held = ReferenceEquals(hand.Spot, spot);
                if (Vector3.Distance(hand.ShoulderWorld, spot.WorldPos) > hand.ReachWorld * (held ? 1.08f : 1.02f))
                    return null;
                if (FarSide(spot, hand, -0.25f))
                    return null;

                return spot;
            }
        }

        return null;
    }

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

    /// <summary> One of the game's own hands of a character that is in a hug, or about to be: not free for anything else. </summary>
    private static bool Hugs(HandState hand) => hand.Standard && hand.Owner.HugWanted != null;

    /// <summary> This hand goes round somebody this frame: its character hugs, and it holds and touches nothing. </summary>
    private static bool InHug(HandState hand)
        => hand.Standard && hand.Setup.Enabled && hand.Found && hand.Owner.HugPartner != null && hand.Owner.HugWeight > 0f && hand.Partner == null && hand.Spot == null;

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
    /// a moment. Each character hugs one other at most, closest first. Then each hug comes in, or goes, gently; it
    /// only comes in once the character's hands have let go of whatever they held.
    /// </summary>
    private void PairHugs(IReadOnlyList<Member> members, bool allowed, float blendTime, float dt)
    {
        foreach (var member in members)
            member.HugWanted = null;

        if (allowed)
        {
            hugPairs.Clear();
            for (var i = 0; i < members.Count; i++)
            {
                var a = members[i];
                if (!a.Setup.Hugs || !Chest(a, out var chestA, out var frontA, out _, out _))
                    continue;

                for (var j = i + 1; j < members.Count; j++)
                {
                    var b = members[j];
                    if (!b.Setup.Hugs || !MayLink(a, b) || !Chest(b, out var chestB, out var frontB, out _, out _))
                        continue;

                    var hugging = ReferenceEquals(a.HugPartner, b) && ReferenceEquals(b.HugPartner, a);
                    var between = chestB - chestA;
                    var distance = between.Length();
                    if (distance >= HugDistance * (hugging ? StayFactor : 1f) || distance < 1e-4f)
                        continue;

                    // Facing each other, more or less: a hug from behind is another thing.
                    var toward = between / distance;
                    var facing = hugging ? 0.25f : 0.5f;
                    if (Vector3.Dot(frontA, toward) < facing || Vector3.Dot(frontB, -toward) < facing)
                        continue;

                    if (!hugging)
                    {
                        var key = a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);
                        var seconds = hugsNear.TryGetValue(key, out var near) && near.Step == stepCount - 1 ? near.Seconds + dt : 0f;
                        hugsNear[key] = (seconds, stepCount);
                        if (seconds < TakeAfter)
                            continue;
                    }

                    hugPairs.Add((hugging ? distance * 0.5f : distance, a, b));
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
                    Note?.Invoke($"{member.Label} lets go of the hug with {member.HugPartner.Label}");

                member.HugPartner = member.HugWanted;
                member.HugWeight = member.HugVelocity = 0f;
                if (member.HugPartner is { } partner)
                    member.HugHigh = HugsHigh(member, partner);
            }

            var other = member.HugPartner;
            var ready = other != null && member.Ready && other.Ready;
            var free = true;
            foreach (var hand in member.Hands)
            {
                if (hand.Standard && (hand.Partner != null || hand.Spot != null))
                    free = false;
            }

            var desired = ready && ReferenceEquals(member.HugWanted, other) && free ? 1f : 0f;
            if (!ready)
                member.HugWeight = member.HugVelocity = 0f;
            else
                member.HugWeight = DeformMath.Ease(member.HugWeight, desired, ref member.HugVelocity, dt, MathF.Max(blendTime, 0.1f) * 2f);
        }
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
    /// to its own right, so the two faces go past each other. Returns true when any body was moved.
    /// </summary>
    private bool LeanForHugs(IReadOnlyList<Member> members)
    {
        // Every chest as it was before anybody leaned this frame: each of the two leans half the way, whichever
        // of them comes first in the scene.
        chestsBefore.Clear();
        foreach (var member in members)
        {
            if (member.HugPartner != null && member.HugWeight > 0f && Chest(member, out var at, out _, out _, out _))
                chestsBefore[member] = at;
        }

        var moved = false;
        foreach (var member in members)
        {
            var partner = member.HugPartner;
            if (partner == null || member.HugWeight <= 0f || !Chest(member, out var chest, out _, out var up, out _))
                continue;
            if (!chestsBefore.TryGetValue(partner, out var theirs) && !Chest(partner, out theirs, out _, out _, out _))
                continue;
            if (chestsBefore.TryGetValue(member, out var mineBefore))
                chest = mineBefore;

            var editor = member.Editor!;
            var leaned = Quaternion.Identity;
            var spine = editor.Find("j_sebo_a");
            if (spine.Valid && editor.TryGet(spine, out var lower))
            {
                // Each leans half the way the two chests are apart beyond touching, about the lower spine.
                var between = theirs - chest;
                var flat = between - up * Vector3.Dot(between, up);
                var height = Vector3.Distance(editor.ToWorld(lower.Pos), chest);
                if (flat.LengthSquared() > 1e-6f && height > 0.02f)
                {
                    var gap = MathF.Max(0f, flat.Length() - HugTouching) * 0.5f;
                    var angle = MathF.Min(MathF.Atan2(gap, height), HugLeanMost * MathF.PI / 180f) * member.HugWeight;
                    var toward = editor.DirectionToModel(Vector3.Normalize(flat));
                    var axis = Vector3.Cross(Vector3.UnitY, toward);
                    if (axis.LengthSquared() > 1e-6f && angle > 1e-4f)
                    {
                        leaned = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
                        editor.MoveSubtree(spine, lower.Pos, lower.Pos, leaned, includeSelf: true, exclude: BoneRef.None);
                        moved = true;
                    }
                }
            }

            // The head turns to its own right, its front toward -X, about the leaned body's up.
            var head = editor.Find("j_kao");
            if (head.Valid && editor.TryGet(head, out var face))
            {
                var turn = Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitY, leaned), -HugHeadTurn * MathF.PI / 180f * member.HugWeight);
                editor.MoveSubtree(head, face.Pos, face.Pos, turn, includeSelf: true, exclude: BoneRef.None);
                moved = true;
            }
        }

        return moved;
    }

    /// <summary>
    /// One of the game's hands of a character in a hug: round the other's back, high or low, on the side of the
    /// other that is on this hand's side, palm flat against the back. The elbow goes round the outside of the other
    /// body, not through it.
    /// </summary>
    private void UpdateHugHand(HandState hand, float dt)
    {
        var member = hand.Owner;
        var partner = member.HugPartner!;
        var editor = member.Editor!;
        var theirs = partner.Editor!;
        if (!hand.Hugging)
        {
            hand.WristStep = hand.ArmStep = -10;
            hand.Hugging = true;
        }

        hand.Weight = member.HugWeight;
        hand.Holding = false;
        if (hand.Weight <= 0f)
            return;

        var bone = member.HugHigh ? theirs.Find("j_sebo_c") : theirs.Find("j_sebo_a");
        if (member.HugHigh && !bone.Valid)
            bone = theirs.Find("j_sebo_b");
        if (!bone.Valid || !theirs.TryGet(bone, out var at))
            return;

        // The other's side that is on this hand's side, and their back.
        var mySide = editor.DirectionToWorld(hand.IsRight ? -Vector3.UnitX : Vector3.UnitX);
        var theirLeft = theirs.DirectionToWorld(Vector3.UnitX);
        var side = Vector3.Dot(theirLeft, mySide) >= 0f ? theirLeft : -theirLeft;
        var back = theirs.DirectionToWorld(-Vector3.UnitZ);
        var scale = theirs.WorldPerModel;
        var spot = theirs.ToWorld(at.Pos) + side * (0.11f * scale) + back * (0.07f * scale);
        var outward = Vector3.Normalize(back * 0.85f + side * 0.5f);
        var target = spot + outward * (HandShape.HalfThickness * hand.PalmLength);

        var palmTarget = Vector3.Zero;
        var fingersTarget = Vector3.Zero;
        var facing = hand.HasPalm;
        if (facing)
        {
            palmTarget = editor.DirectionToModel(-outward);
            var on = spot - hand.ShoulderWorld;
            var flat = on - outward * Vector3.Dot(on, outward);
            if (flat.LengthSquared() > 1e-6f)
                fingersTarget = editor.DirectionToModel(Vector3.Normalize(flat));
        }

        // The elbow out to this arm's side and a little down, round the other body.
        var sideHint = new Vector3(hand.IsRight ? -1f : 1f, -0.35f, -0.1f);
        hand.Pull = Vector3.Distance(hand.GripWorld, target) * hand.Weight;
        var shortfall = WriteArm(hand, editor.ToModel(Vector3.Lerp(hand.GripWorld, target, hand.Weight)), palmTarget, fingersTarget, facing, hand.Weight, stepCount, dt, sideHint);
        if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
            CurlFingers(hand, MathF.Min(Math.Clamp(hand.Setup.FingerCurl, 0f, 1f), TouchCurl) * hand.Weight);

        hand.Holding = true;
        hand.MeetWorld = target;
        hand.Shortfall = shortfall * editor.WorldPerModel;
    }

    /// <summary>
    /// Decides which free hands rest on which spots. A hand that holds another hand, or is about to, is not free:
    /// holding wins. A hand reaches only for spots on characters it may link with, within its reach and on the side
    /// the skin faces, one hand to a spot, closest first; and only once it has stayed close a moment.
    /// </summary>
    private void PairSpots(IReadOnlyList<Member> members, bool allowed, float dt)
    {
        foreach (var member in members)
        {
            foreach (var spot in member.Spots)
                spot.Wanted = null;
            foreach (var hand in member.Hands)
                hand.WantedSpot = null;
        }

        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
                hand.Pinned = false;
        }

        if (!allowed)
            return;

        // A hand put somewhere by the user goes there first, and that place is taken.
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                if (hand.Wanted != null || Hugs(hand) || !hand.Setup.Enabled || !hand.Found || PinTarget(hand, members) is not { } pinned || pinned.Wanted != null)
                    continue;

                hand.WantedSpot = pinned;
                hand.Pinned = true;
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
                if (!hand.Setup.Enabled || !hand.Setup.Touch || !hand.Found || hand.Wanted != null || Hugs(hand) || hand.Pinned)
                    continue;

                var reach = MathF.Max(hand.Setup.TouchDistance, 0.05f);
                foreach (var other in members)
                {
                    if (ReferenceEquals(other, member) || !other.Ready || !MayLink(member, other))
                        continue;

                    foreach (var spot in other.Spots)
                    {
                        if (!spot.Setup.Enabled || !spot.Found || spot.Wanted != null || (spot.Adult && (!AllowAdult || !member.Setup.Adult)))
                            continue;

                        var touching = ReferenceEquals(hand.Spot, spot);
                        var gap = touching && hand.HeldGap >= 0f ? hand.HeldGap : Vector3.Distance(hand.GripWorld, spot.WorldPos);
                        if (gap >= reach * (touching ? StayFactor : 1f))
                            continue;

                        // An arm cannot rest a hand where it cannot reach, nor on the far side of a body.
                        if (Vector3.Distance(hand.ShoulderWorld, spot.WorldPos) > hand.ReachWorld * (touching ? 1.05f : 0.98f))
                            continue;
                        if (FarSide(spot, hand, touching ? -0.15f : 0f))
                            continue;

                        if (!touching)
                        {
                            var key = (hand.Id, spot.Id);
                            var seconds = spotsNear.TryGetValue(key, out var near) && near.Step == stepCount - 1 ? near.Seconds + dt : 0f;
                            spotsNear[key] = (seconds, stepCount);
                            if (seconds < TakeAfter)
                                continue;
                        }

                        spotPairs.Add((touching ? gap * 0.5f : gap, hand, spot));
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
        if (!ReferenceEquals(hand.Spot, hand.WantedSpot) && (hand.Weight <= 0.02f || hand.Spot == null))
        {
            if (hand.WantedSpot != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" touches {hand.WantedSpot.Owner.Label} \"{hand.WantedSpot.Setup.Name}\"");
            else if (hand.Spot != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" stops touching {hand.Spot.Owner.Label} \"{hand.Spot.Setup.Name}\"");

            hand.Spot = hand.WantedSpot;
            hand.Weight = hand.WeightVelocity = 0f;
            hand.WristStep = hand.ArmStep = -10;
            hand.HeldGap = -1f;
        }

        var spot = hand.Spot;
        if (spot == null || !hand.Found || !spot.Found || !hand.Owner.Ready || !spot.Owner.Ready)
        {
            hand.Weight = hand.WeightVelocity = 0f;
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
        var fade = desired < hand.Weight ? blendTime + MathF.Min(hand.Pull * 1.5f, 0.9f) : blendTime;
        hand.Weight = DeformMath.Ease(hand.Weight, desired, ref hand.WeightVelocity, dt, fade);
        hand.Gap = gap;
        if (hand.Weight <= 0f)
            return;

        var editor = hand.Owner.Editor!;

        // The palm against the skin: the hand stops half its thickness out from it, palm facing in.
        var target = spot.WorldPos + spot.WorldOut * (HandShape.HalfThickness * hand.PalmLength);
        var palmTarget = Vector3.Zero;
        var fingersTarget = Vector3.Zero;
        var facing = hand.HasPalm;
        if (facing)
        {
            palmTarget = editor.DirectionToModel(-spot.WorldOut);

            // The fingers go on the way the arm reached, laid flat on the skin.
            var on = spot.WorldPos - hand.ShoulderWorld;
            var flat = on - spot.WorldOut * Vector3.Dot(on, spot.WorldOut);
            if (flat.LengthSquared() > 1e-6f)
                fingersTarget = editor.DirectionToModel(Vector3.Normalize(flat));
        }

        hand.Pull = Vector3.Distance(hand.GripWorld, target) * hand.Weight;
        var shortfall = WriteArm(hand, editor.ToModel(Vector3.Lerp(hand.GripWorld, target, hand.Weight)), palmTarget, fingersTarget, facing, hand.Weight, stepCount, dt);

        // Fingers resting on a body close only a little.
        if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
            CurlFingers(hand, MathF.Min(Math.Clamp(hand.Setup.FingerCurl, 0f, 1f), TouchCurl) * hand.Weight);

        hand.Holding = true;
        hand.MeetWorld = target;
        hand.Shortfall = shortfall * editor.WorldPerModel;
    }

    private void UpdateHand(HandState hand, float blendTime, float dt)
    {
        hand.Holding = false;
        hand.Hugging = false;

        // Changing partners: let go of the old hand first, then take the new one.
        if (!ReferenceEquals(hand.Partner, hand.Wanted) && (hand.Weight <= 0.02f || hand.Partner == null))
        {
            if (hand.Wanted != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" takes {hand.Wanted.Owner.Label} \"{hand.Wanted.Setup.Name}\"");
            else if (hand.Partner != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" lets go of {hand.Partner.Owner.Label} \"{hand.Partner.Setup.Name}\"");

            hand.Partner = hand.Wanted;
            hand.HeldGap = -1f;
            hand.Weight = hand.WeightVelocity = 0f;
            hand.WristStep = hand.ArmStep = -10;
        }

        var partner = hand.Partner;
        if (partner == null || !hand.Found || !partner.Found || !hand.Owner.Ready || !partner.Owner.Ready)
        {
            hand.Weight = hand.WeightVelocity = 0f;
            return;
        }

        // Both hands have to agree, and the hold loosens smoothly as they drift toward the grab distance.
        var gap = Vector3.Distance(hand.GripWorld, partner.GripWorld);
        var grab = MathF.Max(hand.Setup.GrabDistance, partner.Setup.GrabDistance);
        var agreed = ReferenceEquals(partner.Partner, hand) && ReferenceEquals(hand.Wanted, partner);
        var meet = MeetingPoint(hand, partner, out var outOfReach);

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
        var stretch = 1f - DeformMath.SmoothStep(grab * 0.85f, grab, hand.HeldGap);

        // But not past what an arm can be dragged from where the animation has it and still look like an arm: not
        // too far, and not turned round against the pose, as an arm raised overhead pulled down to a hand below.
        if (hand.HeldGap < gap)
        {
            var dragged = MathF.Max(DeformMath.SmoothStep(DragMost * 0.7f, DragMost, hand.Pull), DeformMath.SmoothStep(90f, 130f, hand.Swing));
            stretch = MathF.Min(stretch, MathF.Max(1f - DeformMath.SmoothStep(grab * 0.85f, grab, gap), 1f - dragged));
        }

        // No straining: where the arms cannot bring the hands together, they do not try.
        var desired = agreed ? stretch * (1f - DeformMath.SmoothStep(0.02f, 0.08f, outOfReach)) : 0f;

        // Letting go of a hand held far from where the animation has it takes longer, so the arm swings back to
        // the animation instead of snapping to it.
        var fade = desired < hand.Weight ? blendTime + MathF.Min(hand.Pull * 1.5f, 0.9f) : blendTime;
        hand.Weight = DeformMath.Ease(hand.Weight, desired, ref hand.WeightVelocity, dt, fade);
        hand.Gap = gap;
        if (hand.Weight <= 0f)
            return;

        var editor = hand.Owner.Editor!;

        // Palm against palm: each palm turns to face the other, each hand stays on its own side of the meeting
        // point by half its thickness so the two touch instead of sitting inside each other, and the hands lie
        // across each other so the fingers have somewhere to close.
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
            target = meet - mine * (HandShape.HalfThickness * hand.PalmLength);
            palmTarget = editor.DirectionToModel(mine);

            var fingers = first ? lead.ContactFingers : lead.ContactFingersOther;
            if (fingers != Vector3.Zero)
                fingersTarget = editor.DirectionToModel(fingers);
        }

        hand.Pull = Vector3.Distance(hand.GripWorld, target) * hand.Weight;

        // Fading moves the point the hand goes to, so the arm's bones always keep their length.
        var shortfall = WriteArm(hand, editor.ToModel(Vector3.Lerp(hand.GripWorld, target, hand.Weight)), palmTarget, fingersTarget, facing, hand.Weight, stepCount, dt);

        if (hand.HasPalm && hand.Setup.FingerCurl > 0f)
            CurlFingers(hand, Math.Clamp(hand.Setup.FingerCurl, 0f, 1f) * hand.Weight);

        hand.Holding = true;
        hand.MeetWorld = meet;
        hand.Shortfall = shortfall * editor.WorldPerModel;
    }

    /// <summary> An arm worked out but not yet written: where elbow and wrist go and how each part turns. Model space. </summary>
    private struct ArmSolve
    {
        public Vector3 Elbow, Wrist;
        public Quaternion TurnUpper, TurnLower, HandTurn;

        /// <summary> How far the hand turned around the forearm, in radians, as the forearm's skin should follow it. </summary>
        public float Twist;

        /// <summary> The wrist as it is held now, to remember for the next frame. See <see cref="HandState.WristJoint"/>. </summary>
        public Quaternion Joint, Off;

        /// <summary> The side the elbow went to, unit length. See <see cref="HandState.ArmSide"/>. </summary>
        public Vector3 Side;

        /// <summary> How far the upper arm turned from where the animation has it, in degrees. </summary>
        public float Swing;

        public float Shortfall;

        public readonly bool IsFinite
            => float.IsFinite(Elbow.X + Elbow.Y + Elbow.Z + Wrist.X + Wrist.Y + Wrist.Z)
               && float.IsFinite(TurnUpper.X + TurnUpper.Y + TurnUpper.Z + TurnUpper.W)
               && float.IsFinite(TurnLower.X + TurnLower.Y + TurnLower.Z + TurnLower.W)
               && float.IsFinite(HandTurn.X + HandTurn.Y + HandTurn.Z + HandTurn.W + Twist)
               && float.IsFinite(Joint.X + Joint.Y + Joint.Z + Joint.W + Off.X + Off.Y + Off.Z + Off.W + Side.X + Side.Y + Side.Z);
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
    private static ArmSolve SolveArm(HandState hand, Vector3 gripTarget, Vector3 palmTarget, Vector3 fingersTarget, bool facing, float weight, long step = -1, float dt = 0f, Vector3 sideHint = default)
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
        var most = 180f * DeformMath.SmoothStep(0f, 0.3f, weight);

        // Where the animation has the wrist: the hand bone's turn against the forearm bone's.
        var animated = Quaternion.Normalize(Quaternion.Conjugate(hand.RestLower.Rot) * hand.RestEnd.Rot);

        // The grip point sits off the wrist and turns with the hand, so the wrist target is refined a few times.
        for (var pass = 0; pass < 5; pass++)
        {
            var wristTarget = gripTarget - Vector3.Transform(gripInHand, Quaternion.Normalize(solve.HandTurn * hand.RestEnd.Rot));

            // The elbow stays on the side the animation has it, swinging there from where it was.
            var line = ReachSolver.Direction(shoulder, wrist, wristTarget);
            solve.Side = ReachSolver.Side(shoulder, elbow, line, out var clear);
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

            if (armContinued)
                solve.Side = HandShape.FollowSide(hand.ArmSide, solve.Side, clear, line, dt, most);

            solve.Shortfall = ReachSolver.Solve(shoulder, elbow, wrist, wristTarget, out solve.Elbow, out solve.Wrist, solve.Side);

            var upperNow = Vector3.Normalize(solve.Elbow - shoulder);
            solve.TurnUpper = DeformMath.FromTo(upperDirection, upperNow);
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
                var bone = HandShape.FollowRoll(hand.ArmLower, before, Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot), forearmNow, dt, most);
                solve.TurnLower = Quaternion.Normalize(bone * Quaternion.Conjugate(hand.RestLower.Rot));
            }

            solve.HandTurn = solve.TurnLower;
            solve.Twist = 0f;
            if (!facing)
                continue;

            // The wrist turns the palm the rest of the way and lays the fingers across the other hand. That is
            // worked out as one turn of the hand against the forearm, and the wrist goes there from where it was
            // last frame: an arm swinging through an emote then carries the hand along instead of flinging it.
            var forearmBone = Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot);
            var carriedHand = Quaternion.Normalize(solve.TurnLower * hand.RestEnd.Rot);
            var palmNow = Vector3.Normalize(Vector3.Transform(hand.PalmModel, solve.TurnLower));
            var fingersNow = Vector3.Normalize(Vector3.Transform(hand.FingersModel, solve.TurnLower));
            var kept = wristContinued
                ? Vector3.Transform(hand.FingersModel, Quaternion.Normalize(forearmBone * hand.WristJoint * Quaternion.Conjugate(hand.RestEnd.Rot)))
                : Vector3.Zero;

            var held = HandShape.HeldTurn(palmNow, fingersNow, palmTarget, fingersTarget, kept);
            var wanted = Quaternion.Normalize(Quaternion.Conjugate(forearmBone) * held * carriedHand);

            // The hold takes the wrist that far from where the animation has it, by as much as it has taken
            // hold. A turn of about half a circle can be gone either way round: it keeps the way it was going.
            var off = Quaternion.Normalize(Quaternion.Conjugate(animated) * wanted);
            if (off.W < 0f)
                off = Quaternion.Negate(off);
            if (wristContinued && Quaternion.Dot(off, hand.WristOff) < 0f && off.W < 0.3f)
                off = Quaternion.Negate(off);
            solve.Off = off;

            // And the wrist goes there from where it was last frame, never faster than a wrist turns.
            var joint = Quaternion.Normalize(animated * HandShape.Part(off, weight));
            solve.Joint = wristContinued ? HandShape.Follow(hand.WristJoint, joint, dt, most) : joint;

            var turned = Quaternion.Normalize(forearmBone * solve.Joint * Quaternion.Conjugate(hand.RestEnd.Rot));
            solve.HandTurn = turned;
            // The forearm's skin follows the hand round, more gently still: it has no hurry.
            solve.Twist = HandShape.TwistAbout(Quaternion.Normalize(turned * Quaternion.Conjugate(solve.TurnLower)), forearmNow);
            if (wristContinued)
                solve.Twist = HandShape.FollowAngle(hand.WristTwist, solve.Twist, dt, most);
        }

        return solve;
    }

    /// <summary>
    /// Bends the arm so the grip point lands on a target, and turns the hand as <see cref="SolveArm"/> says.
    /// Everything hanging on the three bones (twist bones, fingers) follows as rigid pieces. Returns how far short
    /// of the target the arm stays.
    /// </summary>
    private static float WriteArm(HandState hand, Vector3 gripTarget, Vector3 palmTarget, Vector3 fingersTarget, bool facing, float weight, long step, float dt, Vector3 sideHint = default)
    {
        var editor = hand.Owner.Editor!;
        var shoulder = hand.RestUpper.Pos;
        var elbow = hand.RestLower.Pos;
        var wrist = hand.RestEnd.Pos;

        hand.AppliedTurn = Quaternion.Identity;
        var solve = SolveArm(hand, gripTarget, palmTarget, fingersTarget, facing, weight, step, dt, sideHint);
        if (!solve.IsFinite)
            return solve.Shortfall;

        // What the next frame goes on from.
        hand.ArmSide = solve.Side;
        hand.ArmUpper = Quaternion.Normalize(solve.TurnUpper * hand.RestUpper.Rot);
        hand.ArmLower = Quaternion.Normalize(solve.TurnLower * hand.RestLower.Rot);
        hand.Swing = solve.Swing;
        hand.ArmStep = step;
        if (facing)
        {
            hand.WristJoint = solve.Joint;
            hand.WristOff = solve.Off;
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

    /// <summary>
    /// Closes the four fingers toward the palm, joint by joint. Called after the hand has been placed, so it
    /// works on the fingers where they are now. The thumb stays as the animation has it.
    /// </summary>
    private static void CurlFingers(HandState hand, float amount)
    {
        if (amount <= 0f)
            return;

        var editor = hand.Owner.Editor!;
        var palm = Vector3.Normalize(Vector3.Transform(hand.PalmModel, hand.AppliedTurn));
        if (!float.IsFinite(palm.X + palm.Y + palm.Z))
            return;

        for (var finger = HandState.Index; finger <= HandState.Little; finger++)
        {
            var joints = hand.FingerJoints[finger];
            var direction = Vector3.Zero;

            for (var k = 0; k < joints; k++)
            {
                var bone = hand.Fingers[finger * 3 + k];
                if (!editor.TryGet(bone, out var joint))
                    break;

                // Which way this joint's part of the finger points: toward the next joint, or for the last one
                // the way the part before it points now.
                if (k + 1 < joints && editor.TryGet(hand.Fingers[finger * 3 + k + 1], out var next) && (next.Pos - joint.Pos).LengthSquared() > 1e-10f)
                    direction = Vector3.Normalize(next.Pos - joint.Pos);
                if (direction == Vector3.Zero)
                    break;

                var axis = Vector3.Cross(direction, palm);
                var angle = HandShape.FullGripDegrees(k) * amount * DeformMath.RadiansPerDegree;
                if (axis.LengthSquared() < 1e-8f || angle <= 0f)
                    continue;

                var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
                editor.MoveSubtree(bone, joint.Pos, joint.Pos, turn, includeSelf: false, exclude: BoneRef.None);
                editor.Set(bone, new Xform(joint.Pos, Quaternion.Normalize(turn * joint.Rot), joint.Scale));
                direction = Vector3.Normalize(Vector3.Transform(direction, turn));
            }
        }
    }

    // ---- test motion ----

    /// <summary> Slides one character toward its nearest partner and back, along the line between plug base and socket. </summary>
    private bool ApplyTestMotion(IReadOnlyList<Member> members, Member mover, in TestMotion test, float dt)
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
