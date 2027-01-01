using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class EnterState
{
    /// <summary> How much of the mouth face shows, 0 to 1, and how fast that changes. </summary>
    public float Mouth, MouthVelocity;

    /// <summary> The gap to the tip at the last step (below 0 for none), and how fast it grows, eased, in metres a second: the mouth only opens ahead for a tip that comes. </summary>
    public float MouthGapWas = -1f, MouthGapSpeed;

    /// <summary> How thick the plug is at the lips, as a radius against <see cref="LinkEngine.ShaftRadiusUsual"/>, eased; kept once the plug is out, for closing. </summary>
    public float MouthWide = 1f, MouthWideVelocity;

    /// <summary> How far the cheeks are drawn in, 0 to 1, and how fast that changes. </summary>
    public float Hollow, HollowVelocity;

    /// <summary> How thick the plug is shown where it passes the lips, against how thick it is: below 1 for one thicker than the mouth opens (see <see cref="LinkEngine.MouthWidest"/>); and the same before the mouth face's own level. </summary>
    public float MouthSqueeze = 1f, MouthFit = 1f;

    /// <summary> As deep as counts as fully in (<see cref="LinkEngine.MouthInFull"/>) from when the plug has been in until it is out from between the lips, so the mouth stays round its tip on the way out; 0 otherwise. </summary>
    public float MouthPast;

    /// <summary> True from when the plug has been in the mouth as deep as counts as fully in, until it no longer passes the front of the lips. </summary>
    public bool MouthWasIn;

    /// <summary> A plug that is not in yet has come between the lips; kept until it is out from between them again. </summary>
    public bool MouthBetween;

    /// <summary> The plug is in at all: from a little way in until it is all the way out again, so a tip that rests at the mouth's spot does not switch it. </summary>
    public bool MouthIn;

    /// <summary> Where the mouth's own way in passes the lips with the jaw as the animation has it, whatever comes: in the body's model space. And how far behind the lips its spot is, in metres. </summary>
    public Vector3 MouthOwn;
    public float MouthSpotBehind;

    /// <summary> How the plug's skin lies round the line of its bones where it passes the lips, as this face sees it, eased: how much taller than wide it is (1: round), and how far its middle is off that line along the face's side and up, in half widths. </summary>
    public float MouthOval = 1f, MouthOvalVelocity;
    public Vector2 MouthOff, MouthOffVelocity;

    /// <summary> How far the plug's shape at the lips goes by where its skin is this frame, 0 to 1, and what that skin has against what was worked out: as wide, as tall for its width, and its middle that much further off (see LinkEngine.FollowSkin). </summary>
    public float MouthSkinBy;
    public float MouthSkin, MouthSkinWide = 1f, MouthSkinWideVelocity, MouthSkinTall = 1f, MouthSkinTallVelocity;
    public Vector2 MouthSkinOff, MouthSkinOffVelocity;

    /// <summary> Where the points of its body's <see cref="NeckSample"/> are this frame, with the bones they were placed by, in its body's model space (see LinkEngine.NeckRoom). </summary>
    public Vector3[] NeckAt = [];
    public Xform[] NeckBones = [];

    /// <summary> How much further along the plug the edges of the lips are than where it crosses the front of the lips, on average, in metres: as last placed, and eased. </summary>
    public float MouthLipsDeepNow, MouthLipsDeep, MouthLipsDeepVelocity;

    /// <summary> How fast the plug draws back out of the mouth, in metres a second, smoothed; last frame's depth (below 0 for none), and the plug it was of. </summary>
    public float DrawBack, MouthLastDepth = -1f;
    public PlugState? MouthPlug;

    /// <summary> How much of the eyes and brows the mouth face may have, 0 to 1. </summary>
    public float EyesShare = 1f, EyesShareVelocity;

    /// <summary> Written to the log that the mouth goes round a plug, so it is said once until it is closed again. </summary>
    public bool MouthNoted;

    /// <summary> How long the mouth face has been fully on, in seconds, and whether the log has said how it stands round the plug. </summary>
    public float MouthFullFor;
    public bool MouthShapeNoted;

    /// <summary> Where the plug's chain last crossed the front of the lips, as how far along it from its base, in metres (below 0: not found yet). </summary>
    public float MouthAlong = -1f, MouthAcross, MouthAcrossBefore;
    public int MouthAcrossBone = -1;

    /// <summary> How far the jaw was turned the last time the mouth face was written, in radians, against where the animation has it. </summary>
    public float MouthJawAt;

    /// <summary> How far the whole jaw has come down round a very thick plug, in model space: what it goes for, where it is (eased, with how fast that changes), and what of it shows this frame. </summary>
    public float JawDropWant, JawDropNow, JawDropVelocity, JawDropShown;

    /// <summary> Where the plug's chain really crossed the front of the lips, in this body's model space, eased. </summary>
    public Vector3 MouthCrossAt, MouthCrossVelocity;
    public float MouthCrossShare, MouthCrossShareVelocity;
    public bool MouthCrossed;

    /// <summary> The plug's chain as it was bent the last time it was seen, in this body's model space, and how many points of it there are (0 for none). </summary>
    public readonly Vector3[] MouthLine = new Vector3[PlugSolver.MaxBones + 1];
    public int MouthLineCount;

    /// <summary> For each lip bone as the mouth face reads them (see LinkEngine.ReadLips). </summary>
    public readonly Vector3[] MouthLipMove = new Vector3[LinkEngine.MostLips], MouthLipMoveVelocity = new Vector3[LinkEngine.MostLips];
    public readonly bool[] MouthLipSet = new bool[LinkEngine.MostLips];

    /// <summary> For each lip as the mouth face reads them, the two corners after them. </summary>
    public readonly Vector3[] MouthDepthOff = new Vector3[LinkEngine.MostLips + 2], MouthDepthOffVelocity = new Vector3[LinkEngine.MostLips + 2];
    public readonly float[] MouthTall = new float[LinkEngine.MostLips + 2], MouthTallVelocity = new float[LinkEngine.MostLips + 2];
    public readonly bool[] MouthDepthSet = new bool[LinkEngine.MostLips + 2];

    /// <summary> How far the jaw opens for the lower lip to reach the plug's underside (see LinkEngine.MouthJaw), in radians, eased. </summary>
    public float MouthReach, MouthReachVelocity;
    public bool MouthReachSet;

    /// <summary> How far the plug is in for the jaw to go by <see cref="MouthReach"/>, 0 to 1, eased. </summary>
    public float MouthReachIn, MouthReachInVelocity;

    /// <summary> How far the mouth face turns the jaw, in radians, eased a little (see LinkEngine.MouthJaw); whether that has been set since the mouth face last came. </summary>
    public float MouthJawEased, MouthJawEasedVelocity;
    public bool MouthJawEasedSet;

    /// <summary> How far the plug's aim goes up from the tip of the tongue, so the plug passes the middle of the open mouth rather than low against the lower lip, in metres on this body. </summary>
    public float MouthLift, MouthLiftVelocity, MouthLiftWant;
    public Vector3 MouthAim;

    /// <summary> The lift as it was the last time the plug went where it aims for (see LinkEngine.Follows), in metres on this body. </summary>
    public float MouthLiftHeld;

    /// <summary> How far the plug really passed the lips from where the way in has it (see PlugAtLips), along the face's side and up, in metres, eased. </summary>
    public Vector2 MouthMiss, MouthMissVelocity;
    public BodyFrame MouthFrame;
    public float MouthLipsAt;
    public Vector3 MouthGuess;
    public bool MouthGuessed;

    /// <summary> How much steeper (up or down) the plug really passes the lips than the way in has it, as the share of its line that goes up, eased. </summary>
    public float MouthSlopeMiss, MouthSlopeMissVelocity, MouthSlope;

    /// <summary> How near the jaw is to opening no further for the plug this frame, 0 to 1: at 1 the upper lip has only what is left above it. </summary>
    public float MouthJawFull;

    /// <summary> How much the plug still goes where it aims for at the lips (see LinkEngine.Follows). </summary>
    public float MouthFollows = 1f, MouthFollowsVelocity, MouthFollowsWant = 1f, MouthDt;
    public bool MouthFollowsDone;

    /// <summary> How far in the plug is as a share of all the way, for the jaw's last few degrees: as <see cref="Full"/> while a plug is in, kept once it is out. </summary>
    public float MouthDeep, MouthDeepVelocity;

    /// <summary> How far the mouth face is switched on, 0 to 1: up over <see cref="LinkEngine.MouthSwitchOn"/> while it may show, down as quickly while it may not, so a face switched on with a plug already in does not come all at once. </summary>
    public float MouthAllowed;
}

internal sealed partial class PlugState
{
    /// <summary> Where the points of its body's <see cref="ShaftSample"/> are this frame (see LinkEngine.PlaceSkin): with what an opening squeezes it by left out, in its body's model space; as shown, in the model space of the body it is in; and that along its face's side, up and front. </summary>
    public Vector3[] SkinAt = [], SkinShown = [], SkinFace = [];
    public Xform[] SkinBones = [];
    public bool SkinPlaced, SkinFaced;

    /// <summary> The triangles of the sample that lie by the lips this frame. </summary>
    public int[] SkinNear = [];
    public int SkinNearCount;
}

internal sealed partial class LinkEngine
{
    /// <summary> Adult content and intimate mode's own switch are on, as the host says before every step: only then does a mouth go round a plug by itself. That switch is for the user's own
    /// rounds: see <see cref="MouthMay"/> for those of others. </summary>
    public bool MouthFaces { get; set; } = true;

    /// <summary> This body's mouth may go round a plug here: by the switch, or because somebody else's body is in a round of theirs that this screen shows (Deformer.WatchRounds), which
    /// needs adult content alone. Never the user's own body by that. </summary>
    private bool MouthMay(Member owner) => MouthFaces || (AllowAdult && !owner.IsLocal && owner.Climax.Shown > 0f);

    /// <summary> How long the mouth face takes to come and to go again, in seconds: as quick as a mouth opens, a little slower to close. </summary>
    private const float MouthRise = 0.15f, MouthFall = 0.35f;

    /// <summary> How fast the tip goes away, in metres a second, from where the mouth opens ahead for it less, to where it does not at all; and how quickly that speed is read. </summary>
    private const float MouthLeavesFrom = 0.02f, MouthLeavesFull = 0.1f, MouthGapTime = 0.06f;

    /// <summary> How long the mouth face takes to come in when it is switched on with a plug already in, in seconds (see <see cref="EnterState.MouthAllowed"/>). </summary>
    public const float MouthSwitchOn = 0.3f;

    /// <summary> How much of the mouth face shows at the most while the tip is about to come in; and how far in the tip is once all of it shows, in metres. </summary>
    public const float MouthAhead = 0.35f, MouthInFull = 0.0075f;

    /// <summary> On a face of usual size, in metres: the widest the lips open either side of the middle of what is in the mouth. A plug thicker than that is shown as thin as this where it passes them. </summary>
    public const float MouthWidest = 0.033f;

    /// <summary> The thinnest a plug is shown where it passes the lips, against how thick it is. </summary>
    public const float MouthFitLeast = 0.6f;

    /// <summary> On a face of usual size, in metres: how far the skin of a corner of the mouth lies inside its bones, toward the middle of the mouth; and how far the whole mouth may go to a side with a plug that passes beside its middle. </summary>
    public const float CornerInside = 0.005f, CornerAside = 0.006f;

    /// <summary> How closely the lips follow a plug getting thicker or thinner along its length, in seconds; and a plug swelling in its climax as it widens. </summary>
    private const float MouthWideTime = 0.08f, MouthSwells = 0.025f;

    /// <summary> On a face of usual size, in metres: how far the inside of the upper and of the lower lip lies from its bone, and how much wider than the plug the mouth opens either side. </summary>
    public const float UpperLipHalf = 0.003f, LowerLipHalf = 0.004f, MouthRoom = 0.004f;

    /// <summary> On a face of usual size, in metres, for a plug of usual thickness. </summary>
    public const float UpperLipMost = 0.02f, LowerLipMost = 0.012f, CornerMost = 0.008f, CornerStretch = 0.0015f, LipsForward = 0.0015f, CornersBack = 0.001f;

    /// <summary> On a face of usual size, in metres: the furthest the upper lip goes up by itself while the jaw can still open for it (see MouthJaw); past that only where the jaw cannot. </summary>
    private const float UpperLipByItself = 0.006f;

    /// <summary> On a face of usual size, in metres, for a plug of usual thickness: the furthest the upper lip goes up beside the plug, where it only closes round its side. </summary>
    private const float UpperLipAside = 0.012f;

    /// <summary> How much of the way to the top of the plug the upper lip goes up by itself: the jaw opens for the rest. </summary>
    private const float UpperLipShare = 0.3f;

    /// <summary> How much of the way down to the middle of the plug the corners go, as they hang on both lips and the lower one drops with the jaw. </summary>
    private const float CornersDown = 0.45f;

    /// <summary> How far the jaw opens at the most round a plug, the least as a share of <see cref="JawMost"/>, and how much further all the way in, in degrees. </summary>
    public const float MouthJawMost = 30f, MouthJawLeast = 0.85f, MouthJawDeep = 3f;

    /// <summary> On a face of usual size, in metres: how far the whole jaw may come down round a very thick plug once it has turned open all it can, for what the upper lip still lacks; and how thick against the face's usual a plug is for that to begin and to be all of it. Turning the jaw further would swing the chin back under the plug instead. </summary>
    public const float JawDrop = 0.022f, ThickFrom = 1.2f, ThickFull = 2.1f;

    /// <summary> How long the jaw takes to come down or back up, in seconds. </summary>
    private const float JawDropTime = 0.15f;

    /// <summary> The upper lip goes no further up round a thicker plug than round one this thick against the face's usual: beyond, the jaw makes the room, and the lip stays under the nose. </summary>
    public const float UpperLipReach = 1.4f;

    /// <summary> How much further out the corners may go round a very thick plug than its thickness alone lets them. </summary>
    private const float CornersThick = 0.3f;

    /// <summary> How far the cheeks draw in and back at the most as the plug draws back, in metres on a face of usual size, and at what speed that begins and is full, in metres a second. </summary>
    public const float CheekIn = 0.0025f, CheekBack = 0.001f, DrawBackFrom = 0.03f, DrawBackFull = 0.12f;

    /// <summary> How long the cheeks take to draw in and to let go again, and the eyes to be handed over to a face chosen or put away, in seconds. </summary>
    private const float HollowRise = 0.12f, HollowFall = 0.22f, EyesHandOver = 0.5f;

    /// <summary> How far the cheeks stay drawn in while a plug is in the mouth and not drawing back, 0 to 1: the mouth sucks on it. A very thick plug leaves the cheeks no room to draw in. </summary>
    public const float SuckRest = 0.4f;

    /// <summary> How far apart the cheeks of a face of usual size are, in metres: faces are measured against it. </summary>
    private const float UsualCheeks = 0.09f;

    /// <summary> Over how much a lip, a corner or the jaw eases into its least or its most rather than stopping there at once: metres on a face of usual size, and degrees. </summary>
    private const float SoftLips = 0.002f, SoftJaw = 1.5f;

    /// <summary> Over how many degrees short of its most the jaw counts more and more as opening no further (see <see cref="EnterState.MouthJawFull"/>). </summary>
    private const float JawFullFrom = 3f;

    /// <summary> On a face of usual size, in metres: how far the lower lip goes down round the plug before the plug's aim goes up instead (the rest of <see cref="LowerLipMost"/> is room for a plug swelling in its climax faster than the aim follows), and how far the aim goes up at the most. </summary>
    public const float LowerLipEasy = 0.006f, MouthLiftMost = 0.025f;

    /// <summary> On a face of usual size, in metres: how far the inside of a lip is taken to lie from the bone at its edge at the least and the most (half the gap to the other lip's edge where they meet, as the face has it), so a face whose animation holds its mouth open does not make the lips stand off the shaft. </summary>
    public const float LipInsideLeast = 0.001f, LipInsideMost = 0.005f;

    /// <summary> How far into the plug's skin the inside of a lip rests, in metres on a face of usual size: the lips press on it a little, never stand off it. </summary>
    public const float LipPress = 0.0004f;

    /// <summary> On a face of usual size, in metres: lip bones of the same lip no further apart across the face than this are one row and its edge. </summary>
    private const float RowWide = 0.0025f;

    /// <summary> On a face of usual size, in metres: the outermost upper and lower lip bones on a side are a corner when no further apart across than the first and up and down than the second. </summary>
    private const float CornerApart = 0.003f, CornerTall = 0.008f;

    /// <summary> How far the outer row of a lip goes up or down with its edge, as a share of the edge's way: the lip is stretched a little as it closes round the shaft. </summary>
    public const float OuterFollows = 0.5f;

    /// <summary> How much of the gap between the outer row of a lip and its edge is kept at the least however far the edge goes: the lip is squashed, never turned inside out. </summary>
    public const float RowsKeep = 0.5f;

    /// <summary> On a face of usual size, in metres: how far the upper lip comes down onto a shaft that passes lower than it is. </summary>
    public const float UpperLipDown = 0.005f, LowerLipRise = 0.004f, CornerRise = 0.002f;

    /// <summary> As <see cref="UpperLipDown"/>, onto a plug whose skin is seen there this frame (see <see cref="SkinBy"/>). </summary>
    public const float UpperLipDownSeen = 0.012f;

    /// <summary> On a face of usual size, in metres: how near a corner can come to the shaft's middle and still spread the lip bones beside it in proportion. </summary>
    private const float CornerLeast = 0.004f;

    /// <summary> Over how much of its radius squared the shaft's round eases into its sides, so a lip just at its side never moves with a jerk. </summary>
    private const float RoundSoft = 0.15f;

    /// <summary> How much thicker than the middle of its chain a plug is taken to be at the lips at the most (see RadiusAtLips). </summary>
    public const float ShaftMiddleMost = 1.25f;

    /// <summary> How far in a plug is when the log says the mouth goes round it even if it was not seen crossing the lips, in metres. </summary>
    private const float NoteDeep = 0.02f;

    /// <summary> How long the plug's aim takes to go up and down again, and how quickly the measured miss is taken on, in seconds. </summary>
    private const float MouthLiftTime = 0.12f, MouthMissTime = 0.1f;

    /// <summary> How much the plug has to go where it aims for before the lift it keeps once its base is up at the lips begins to follow the lift, and is the lift. </summary>
    private const float HeldFrom = 0.9f, HeldFull = 0.97f, HeldTime = 0.02f;

    /// <summary> The furthest the plug is taken to pass from where the way in has it, in metres: past that the measure is not trusted. </summary>
    private const float MouthMissMost = 0.06f;

    /// <summary> The furthest the spot plugs aim for is moved along the way in to keep it as deep as without the mouth face (see AsDeep), in metres. </summary>
    private const float AsDeepMost = 0.03f;

    internal static readonly string[] UpperLips =
    [
        "j_f_ulip_01_l", "j_f_ulip_01_r", "j_f_ulip_02_l", "j_f_ulip_02_r", "j_f_umlip_01_l", "j_f_umlip_01_r", "j_f_umlip_02_l", "j_f_umlip_02_r",
        "j_f_uslip_l", "j_f_uslip_r", "j_f_ulip_a", "j_f_ulip_b",
    ];

    internal static readonly string[] LowerLips =
    [
        "j_f_dlip_01_l", "j_f_dlip_01_r", "j_f_dlip_02_l", "j_f_dlip_02_r", "j_f_dmlip_01_l", "j_f_dmlip_01_r", "j_f_dmlip_02_l", "j_f_dmlip_02_r",
        "j_f_dslip_l", "j_f_dslip_r", "j_f_dlip_a", "j_f_dlip_b",
    ];

    internal static readonly string[] Corners = ["j_f_lip_l", "j_f_lip_r"];

    /// <summary> The lower cheeks, where a face draws in; a face without them has only the cheeks. </summary>
    internal static readonly string[] LowerCheeks = ["j_f_dhoho_l", "j_f_dhoho_r"], Cheeks = ["j_f_hoho_l", "j_f_hoho_r"];

    /// <summary> Every bone the mouth face moves but the jaw, at the most at once. </summary>
    private const int MouthBones = 32;

    /// <summary> The eyes and brows of the mouth face: lids a little lower, inner brows up. </summary>
    internal static readonly Expression MouthEyes = new("mouth-full", "Mouth full", "Eyes soft, brows a little up.",
    [
        new("j_f_mabup_01_{s}", new Vector3(0f, -0.0018f, 0f)),
        new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0005f, 0f)),
        new("j_f_mmayu_{s}", new Vector3(0f, 0.0020f, 0f)),
        new("j_f_mayu_{s}", new Vector3(0f, 0.0008f, 0f)),
    ]);

    /// <summary> How much of the mouth face a socket shows this frame, with the socket's own fade. 0 for any but a mouth. </summary>
    internal static float MouthShows(SocketState socket) => socket.Setup.Template == PartTemplates.Mouth ? socket.Enter.Mouth * socket.Weight : 0f;

    /// <summary> How much of the mouth face a body shows: the most of its mouths. </summary>
    internal static float MouthShown(Member member)
    {
        var most = 0f;
        foreach (var socket in member.Sockets)
            most = MathF.Max(most, MouthShows(socket));
        return Math.Clamp(most, 0f, 1f);
    }

    /// <summary> How much of a body's mouth is taken by what is in it, by the face for that or by how far it opens. </summary>
    internal static float MouthFilled(Member member)
    {
        var most = MouthShown(member);
        foreach (var socket in member.Sockets)
        {
            if (socket.Setup.Template == PartTemplates.Mouth)
                most = MathF.Max(most, DeformMath.SmoothStep(0f, 0.2f, socket.Enter.Open * socket.Enter.DriveMix * socket.Weight));
        }

        return Math.Clamp(most, 0f, 1f);
    }

    /// <summary> A bone a face's mouth is made of: the jaw, a lip or the tongue. </summary>
    internal static bool IsMouthBone(string bone)
        => bone == "j_f_ago" || bone.Contains("lip", StringComparison.Ordinal) || bone.Contains("bero", StringComparison.Ordinal);

    /// <summary> The mouth face is on for this mouth: it may (<see cref="MouthMay"/>), the body's own "Mouth face", and "Opens up" (a mouth that does not open up stays shut). </summary>
    private bool GoesRound(SocketState socket)
        => socket.Setup.Template == PartTemplates.Mouth && MouthMay(socket.Owner) && socket.Owner.Setup is { Faces: true, MouthFace: true } && !socket.Owner.NoAdult && OpensBySelf(socket) && !socket.Enter.Light;

    /// <summary> How far a mouth opens by itself with a plug in it (Settle), from how far it would (<paramref name="opened"/>). </summary>
    private float MouthOpening(SocketState socket, float opened) => MouthOpening(socket, opened, MathF.Max(socket.Enter.Depth, socket.Enter.MouthPast));

    /// <summary> The same for what is so far in past the lips, in metres: a plug, or fingers. </summary>
    private float MouthOpening(SocketState socket, float opened, float inLips)
        => GoesRound(socket) ? Anticipation + (opened - Anticipation) * DeformMath.SmoothStep(0f, MouthInFull, inLips) : opened;

    /// <summary> Two fingers side by side pass the lips flatter than a plug: at the least this much as tall as they are wide together. And how much of a plug's depth theirs counts as for the jaw. </summary>
    private const float FingersFlat = 0.5f, FingersDeep = 0.4f;

    /// <summary> How wide the mouth goes for what passes the lips so thick, by this body's own setting and by what a face can open. </summary>
    private void MouthFits(SocketState socket, float radius, bool swelling, float dt)
    {
        var e = socket.Enter;
        e.MouthAcross = radius;
        var round = radius * FitOf(socket);
        if (socket.Owner.Editor is { Ready: true } faced)
            round = MathF.Min(round, MouthWidest * FaceScale(faced) * faced.WorldPerModel);
        e.MouthFit = radius > 1e-5f && float.IsFinite(round) ? Math.Clamp(round / radius, MouthFitLeast, 1f) : 1f;
        var wide = round / ShaftRadiusUsual;
        if (float.IsFinite(wide))
            e.MouthWide = e.Mouth > 0f ? SpringTo(e.MouthWide, wide, ref e.MouthWideVelocity, dt, swelling && wide > e.MouthWide ? MouthSwells : MouthWideTime) : wide;
    }

    /// <summary> How much of the mouth face shows, how thick the plug is at the lips, and how far the cheeks draw in. </summary>
    private void SettleMouth(SocketState socket, bool ready, float dt)
    {
        if (socket.Setup.Template != PartTemplates.Mouth)
            return;

        var e = socket.Enter;
        var owner = socket.Owner;
        if (owner.NoAdult)
        {
            (e.Mouth, e.MouthVelocity, e.Hollow, e.HollowVelocity, e.DrawBack, e.MouthLastDepth, e.MouthPlug, e.MouthAllowed) = (0f, 0f, 0f, 0f, 0f, -1f, null, 0f);
            ForgetLift(e);
            return;
        }

        var plug = e.Plug;

        // Fingers at the mouth and no plug: the mouth goes round them instead, by where their hand has them.
        var fingers = plug == null && e.FingerStep >= stepCount - 1 && e.FingerStrength > 0f && (e.FingerDepth > 0f || e.FingerOnLips > 0f);
        if (fingers)
            (e.Light, e.MouthStill) = (false, true);
        else if (plug != null || e.Mouth <= 0f)
            e.MouthStill = false;
        e.MouthIn = plug != null && (e.MouthIn ? e.Depth > 0f : e.Depth >= InAtAll);
        var allowed = GoesRound(socket);
        var on = ready && (plug != null || fingers) && allowed;
        var want = 0f;
        if (!on)
            e.MouthSkin = 0f;

        if (dt > 0f && float.IsFinite(dt))
            e.MouthAllowed = Math.Clamp(e.MouthAllowed + (allowed ? dt : -dt) / MouthSwitchOn, 0f, 1f);

        var gap = on && float.IsFinite(e.Gap) ? e.Gap : -1f;
        if (gap >= 0f && e.MouthGapWas >= 0f && dt > 0f)
            e.MouthGapSpeed += ((gap - e.MouthGapWas) / dt - e.MouthGapSpeed) * (1f - MathF.Exp(-dt / MouthGapTime));
        else if (gap < 0f || e.Depth > 0f)
            e.MouthGapSpeed = 0f;
        e.MouthGapWas = gap;

        if (on && fingers)
        {
            want = e.FingerDepth > 0f ? MouthAhead + (1f - MouthAhead) * DeformMath.SmoothStep(0f, MouthInFull, e.FingerDepth) : MouthAhead * e.FingerOnLips;
            want *= e.FingerStrength * DeformMath.SmoothStep(0f, 1f, e.MouthAllowed);

            var radius = Math.Clamp(e.FingerHalf, 0.004f, 0.1f);
            var oval = e.FingerThick > 0f ? Math.Clamp(e.FingerThick / radius, FingersFlat, 1f) : 1f;
            if (e.Mouth > 0f)
            {
                e.MouthOval = SpringTo(e.MouthOval, oval, ref e.MouthOvalVelocity, dt, ShapeTime);
                e.MouthOff = new Vector2(SpringTo(e.MouthOff.X, 0f, ref e.MouthOffVelocity.X, dt, ShapeTime), SpringTo(e.MouthOff.Y, 0f, ref e.MouthOffVelocity.Y, dt, ShapeTime));
            }
            else
            {
                (e.MouthOval, e.MouthOvalVelocity, e.MouthOff, e.MouthOffVelocity) = (oval, 0f, Vector2.Zero, Vector2.Zero);
            }

            // Fingers go where their hand puts them, not where the mouth aims: the lips go by where they pass.
            (e.MouthSkin, e.MouthAcrossBone, e.MouthAcrossBefore) = (0f, -1, 0f);
            e.MouthFollows = Math.Clamp(SpringTo(e.MouthFollows, 0f, ref e.MouthFollowsVelocity, dt, FollowsTime), 0f, 1f);
            MouthFits(socket, radius, false, dt);
        }
        else if (on)
        {
            var inLips = MathF.Max(e.Depth, e.MouthPast);
            want = inLips > 0f || e.MouthBetween
                ? MouthAhead + (1f - MouthAhead) * DeformMath.SmoothStep(0f, MouthInFull, inLips)
                : MouthAhead * (1f - DeformMath.SmoothStep(0f, AnticipateFrom, e.Gap)) * (1f - DeformMath.SmoothStep(MouthLeavesFrom, MouthLeavesFull, e.MouthGapSpeed));
            want *= e.Strength * DeformMath.SmoothStep(0f, 1f, e.MouthAllowed);

            var swelling = e.PumpIn > 1f && e.GirthOwn > 0f;
            var girth = swelling ? Math.Clamp(e.GirthOwn * MathF.Max(e.PumpIn, e.PumpShown), 0.25f, 4f)
                : e.Depth > 0f || plug is not { Solved: true } ? e.Girth : Math.Clamp(plug.Solver.Girth, 0.25f, 4f);

            var radius = RadiusAtLips(plug!, e.MouthAlong >= 0f ? e.MouthAlong : e.Outside, girth, out e.MouthAcrossBone, out e.MouthAcrossBefore);
            var (oval, off) = (1f, Vector2.Zero);
            if (owner.Editor is { Ready: true } own && e.MouthFrame.Front != Vector3.Zero && ShapeAtLips(plug!, e.MouthAlong >= 0f ? e.MouthAlong : e.Outside, own, e.MouthFrame, out oval, out var wider, out off))
                radius = Math.Clamp(radius * wider, 0.004f, 0.1f);
            FollowSkin(e, plug!, owner.Editor, dt, ref radius, ref oval, ref off);
            NeckRoom(socket, plug!);
            if (e.Mouth > 0f)
            {
                e.MouthOval = SpringTo(e.MouthOval, oval, ref e.MouthOvalVelocity, dt, ShapeTime);
                e.MouthOff = new Vector2(SpringTo(e.MouthOff.X, off.X, ref e.MouthOffVelocity.X, dt, ShapeTime), SpringTo(e.MouthOff.Y, off.Y, ref e.MouthOffVelocity.Y, dt, ShapeTime));
            }
            else
            {
                (e.MouthOval, e.MouthOvalVelocity, e.MouthOff, e.MouthOffVelocity) = (oval, 0f, off, Vector2.Zero);
            }

            MouthFits(socket, radius, swelling, dt);
        }

        e.Mouth = DeformMath.Ease(e.Mouth, want, ref e.MouthVelocity, dt, want > e.Mouth ? MouthRise : MouthFall);
        e.MouthSqueeze = 1f + (e.MouthFit - 1f) * Math.Clamp(e.Mouth, 0f, 1f);

        var deepNow = plug != null ? Math.Clamp(e.Full, 0f, 1f) : fingers ? FingersDeep * Math.Clamp(e.FingerFull, 0f, 1f) : e.MouthDeep;
        e.MouthDeep = Math.Clamp(SpringTo(e.MouthDeep, deepNow, ref e.MouthDeepVelocity, dt, DeepTime), 0f, 1f);
        (e.MouthDt, e.MouthFollowsDone) = (dt, false);

        var eyes = Expressions.During(owner.Setup) == null ? 1f : 0f;
        if (e.Mouth > 0f)
            e.EyesShare = DeformMath.Ease(e.EyesShare, eyes, ref e.EyesShareVelocity, dt, EyesHandOver);
        else
            (e.EyesShare, e.EyesShareVelocity) = (eyes, 0f);

        // What is in draws the cheeks in as it draws back: a plug. Fingers lie still in a mouth that is only held open for them.
        var (inDepth, inStrength) = fingers ? (e.FingerDepth, e.FingerStrength) : (e.Depth, e.Strength);
        var shown = inDepth * inStrength;
        if (!ReferenceEquals(plug, e.MouthPlug) || fingers != e.MouthFingers)
            (e.MouthLastDepth, e.MouthPlug, e.MouthFingers) = (-1f, plug, fingers);
        if (on && inDepth > 0f && e.MouthLastDepth >= 0f && dt > 0f)
            e.DrawBack += ((e.MouthLastDepth - shown) / dt - e.DrawBack) * (1f - MathF.Exp(-dt / 0.08f));
        else
            e.DrawBack *= MathF.Exp(-dt / 0.1f);
        e.MouthLastDepth = on && inDepth > 0f ? shown : -1f;

        var sucked = on && !e.MouthStill && inDepth > 0f;
        var hollow = sucked ? DeformMath.SmoothStep(DrawBackFrom, DrawBackFull, e.DrawBack) * inStrength : 0f;
        if (sucked)
        {
            var sucks = SuckRest * DeformMath.SmoothStep(0f, MouthInFull, inDepth) * inStrength;
            hollow = (sucks + (1f - sucks) * hollow) * (owner.Editor is { Ready: true } sized ? 1f - Thick(MouthRadius(e, sized), FaceScale(sized)) : 1f);
        }
        e.Hollow = DeformMath.Ease(e.Hollow, hollow, ref e.HollowVelocity, dt, hollow > e.Hollow ? HollowRise : HollowFall);

        var (miss, slopeMiss) = (e.MouthMiss, e.MouthSlopeMiss);
        if (plug == null)
            e.MouthAlong = -1f;
        e.MouthCrossed = false;
        e.MouthPast = 0f;
        if (plug is { Solved: true } && owner.Editor is { Ready: true } bent)
        {
            e.MouthLineCount = Math.Min(Math.Min(plug.Count, plug.ChainWorld.Length - 1) + 1, e.MouthLine.Length);
            for (var i = 0; i < e.MouthLineCount; i++)
                e.MouthLine[i] = bent.ToModel(plug.ChainWorld[i]);
        }

        if (on && fingers && owner.Editor is { Ready: true } faceOf)
        {
            // The line the lips go by is the fingers' own, from the knuckles to the tips; where it passes the lips is where the mouth goes round it.
            (e.MouthLineCount, e.MouthLine[0], e.MouthLine[1]) = (2, e.FingerKnuckleModel, e.FingerEndModel);
            var (before, after) = (Vector3.Dot(e.FingerKnuckleModel, e.MouthFrame.Front) - e.MouthLipsAt, Vector3.Dot(e.FingerEndModel, e.MouthFrame.Front) - e.MouthLipsAt);
            if (e.MouthGuessed && before > 0f && after < 0f)
            {
                var line = e.FingerEndModel - e.FingerKnuckleModel;
                var passes = e.FingerKnuckleModel + line * (before / (before - after));
                (e.MouthAlong, e.MouthCrossed) = (Vector3.Distance(e.FingerKnuckleModel, passes) * faceOf.WorldPerModel, true);
                e.MouthCrossAt = e.MouthCrossShare <= 0f
                    ? passes
                    : new Vector3(
                        SpringTo(e.MouthCrossAt.X, passes.X, ref e.MouthCrossVelocity.X, dt, MouthMissTime),
                        SpringTo(e.MouthCrossAt.Y, passes.Y, ref e.MouthCrossVelocity.Y, dt, MouthMissTime),
                        SpringTo(e.MouthCrossAt.Z, passes.Z, ref e.MouthCrossVelocity.Z, dt, MouthMissTime));
                var away = passes - e.MouthGuess;
                miss = e.MouthMiss + new Vector2(Vector3.Dot(away, e.MouthFrame.Side), Vector3.Dot(away, e.MouthFrame.Up));
                if (!(miss.Length() <= MouthMissMost))
                    miss = float.IsFinite(miss.X + miss.Y) ? miss * (MouthMissMost / miss.Length()) : Vector2.Zero;
                slopeMiss = Math.Clamp(e.MouthSlopeMiss + Vector3.Dot(SafeNormal(line), e.MouthFrame.Up) - e.MouthSlope, -0.8f, 0.8f);
            }
        }

        var more = plug is { Solved: true } ? SkinPastChain(plug) : 0f;
        if (e.MouthGuessed && plug is { Solved: true } && !e.Light && owner.Editor is { Ready: true } editor
            && ChainCrosses(plug, editor, e.MouthFrame.Front, e.MouthLipsAt, more, out var at, out var along, out var fromBase))
        {
            e.MouthAlong = fromBase * editor.WorldPerModel;
            e.MouthCrossed = true;
            var whole = more;
            for (var i = 0; i < Math.Min(plug.Count, plug.ChainWorld.Length - 1); i++)
                whole += Vector3.Distance(plug.ChainWorld[i], plug.ChainWorld[i + 1]);
            e.MouthWasIn |= e.Depth >= MouthInFull;
            if (e.MouthWasIn && whole > e.MouthAlong)
                e.MouthPast = MouthInFull;
            if (!e.MouthBetween)
                e.MouthBetween = whole - e.MouthAlong >= TipBetween && Aside(e, editor, at) <= BetweenLips && e.Gap <= e.MouthSpotBehind + more + TipNear;
            e.MouthCrossAt = e.MouthCrossShare <= 0f
                ? at
                : new Vector3(
                    SpringTo(e.MouthCrossAt.X, at.X, ref e.MouthCrossVelocity.X, dt, MouthMissTime),
                    SpringTo(e.MouthCrossAt.Y, at.Y, ref e.MouthCrossVelocity.Y, dt, MouthMissTime),
                    SpringTo(e.MouthCrossAt.Z, at.Z, ref e.MouthCrossVelocity.Z, dt, MouthMissTime));
            if (e.MouthIn)
            {
                var off = at - e.MouthGuess;
                miss = e.MouthMiss + new Vector2(Vector3.Dot(off, e.MouthFrame.Side), Vector3.Dot(off, e.MouthFrame.Up));
                if (!(miss.Length() <= MouthMissMost))
                    miss = float.IsFinite(miss.X + miss.Y) ? miss * (MouthMissMost / miss.Length()) : Vector2.Zero;
                slopeMiss = Math.Clamp(e.MouthSlopeMiss + Vector3.Dot(along, e.MouthFrame.Up) - e.MouthSlope, -0.8f, 0.8f);
            }
        }

        if (!e.MouthCrossed && !(e.Depth > 0f))
            e.MouthWasIn = false;
        if (e.MouthBetween)
        {
            var n = plug is { Solved: true } ? Math.Min(plug.Count, plug.ChainWorld.Length - 1) : 0;
            if (n >= 2 && !e.Light && owner.Editor is { Ready: true } mine)
            {
                var tip = mine.ToModel(plug!.ChainWorld[n] + SafeNormal(plug.ChainWorld[n] - plug.ChainWorld[n - 1]) * more);
                var outside = (Vector3.Dot(tip, e.MouthFrame.Front) - e.MouthLipsAt) * mine.WorldPerModel;
                e.MouthBetween = outside <= TipLeaves && Aside(e, mine, tip) <= 2f * BetweenLips;
            }
            else
            {
                e.MouthBetween = false;
            }

            if (e.MouthBetween)
                e.MouthPast = MouthInFull;
        }

        e.MouthGuessed = false;
        e.MouthMiss = new Vector2(
            SpringTo(e.MouthMiss.X, miss.X, ref e.MouthMissVelocity.X, dt, MouthMissTime),
            SpringTo(e.MouthMiss.Y, miss.Y, ref e.MouthMissVelocity.Y, dt, MouthMissTime));
        e.MouthSlopeMiss = SpringTo(e.MouthSlopeMiss, slopeMiss, ref e.MouthSlopeMissVelocity, dt, MouthMissTime);
        e.MouthCrossShare = Math.Clamp(SpringTo(e.MouthCrossShare, e.MouthCrossed ? 1f : 0f, ref e.MouthCrossShareVelocity, dt, MouthMissTime), 0f, 1f);

        e.MouthLift = MathF.Max(0f, SpringTo(e.MouthLift, e.Mouth > 0f ? e.MouthLiftWant : 0f, ref e.MouthLiftVelocity, dt, MouthLiftTime));
        if (e.Mouth <= 0f)
            ForgetLift(e);
        else if (MouthShows(socket) <= 1e-4f)
            e.MouthAim = Vector3.Zero;

        if (e.Mouth <= 0f && e.MouthNoted)
        {
            (e.MouthNoted, e.MouthShapeNoted, e.MouthFullFor) = (false, false, 0f);
            Note?.Invoke($"{owner.Label} \"{socket.Setup.Name}\": the mouth face has gone again");
        }
    }

    /// <summary> Toward a goal that keeps moving, as a critically damped spring: about 95 % of the way after <paramref name="time"/> seconds. </summary>
    private static float SpringTo(float current, float target, ref float velocity, float dt, float time)
    {
        if (!(dt > 0f))
            return current;

        var omega = 4.74f / MathF.Max(time, 1e-3f);
        var x = omega * dt;
        var decay = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        var change = current - target;
        var temp = (velocity + omega * change) * dt;
        velocity = (velocity - omega * temp) * decay;
        var next = target + (change + temp) * decay;
        if (float.IsFinite(next) && float.IsFinite(velocity))
            return next;

        velocity = 0f;
        return float.IsFinite(target) ? target : 0f;
    }

    /// <summary> The plug's aim back on the tip of the tongue, and nothing measured: as when the mouth face never showed. </summary>
    private static void ForgetLift(EnterState e)
    {
        (e.MouthLift, e.MouthLiftVelocity, e.MouthLiftWant, e.MouthLiftHeld, e.MouthAim, e.MouthGuessed) = (0f, 0f, 0f, 0f, Vector3.Zero, false);
        (e.MouthFollows, e.MouthFollowsVelocity, e.MouthFollowsWant, e.MouthDeep, e.MouthDeepVelocity) = (1f, 0f, 1f, 0f, 0f);
        (e.MouthMiss, e.MouthMissVelocity, e.MouthSlopeMiss, e.MouthSlopeMissVelocity, e.MouthSlope) = (Vector2.Zero, Vector2.Zero, 0f, 0f, 0f);
        (e.MouthAlong, e.MouthJawAt, e.MouthCrossed, e.MouthCrossShare, e.MouthCrossShareVelocity, e.MouthCrossVelocity) = (-1f, 0f, false, 0f, 0f, Vector3.Zero);
        (e.MouthLineCount, e.MouthReachSet, e.MouthReachVelocity, e.MouthReachIn, e.MouthReachInVelocity) = (0, false, 0f, 0f, 0f);
        (e.MouthJawEasedSet, e.MouthJawEasedVelocity) = (false, 0f);
        Array.Clear(e.MouthLipSet);
        Array.Clear(e.MouthDepthSet);
    }

    /// <summary> A way as a unit, nothing for none. </summary>
    private static Vector3 SafeNormal(Vector3 v) => v.LengthSquared() > 1e-14f ? Vector3.Normalize(v) : Vector3.Zero;

    /// <summary> Half the length of the plug's line round the lips that tells which way it goes there, in metres: longer than a bend of its chain is sharp. </summary>
    private const float SlopeAlong = 0.015f;

    /// <summary> How much of a plug has to be past the lips before the mouth is all the way round it, in metres; and how far from the middle of the mouth it may pass them and still be between them, in model space on a face of usual size. </summary>
    private const float TipBetween = 0.004f, BetweenLips = 0.025f;

    /// <summary> How much further from the mouth's spot than the lips are a plug's tip may be and still count as come between them, in metres; and how far back out of the lips it has to be before it no longer does. </summary>
    private const float TipNear = 0.005f, TipLeaves = 0.01f;

    /// <summary> How deep a plug has to be before it counts as in at all (<see cref="EnterState.MouthIn"/>), in metres. </summary>
    private const float InAtAll = 0.0015f;

    /// <summary> How far from the mouth's own middle a point is, across the way in: in model space on a face of usual size. </summary>
    private static float Aside(EnterState e, PoseEditor editor, Vector3 at)
    {
        var aside = at - e.MouthOwn;
        aside -= e.MouthFrame.Front * Vector3.Dot(aside, e.MouthFrame.Front);
        return aside.Length() / FaceScale(editor);
    }

    /// <summary> How much further a penis's own skin goes on than its chain has it end, in metres; 0 where that is not measured. </summary>
    private static float SkinPastChain(PlugState plug)
    {
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        return n >= 2 ? SkinPastChain(plug, Vector3.Distance(plug.ChainWorld[n], plug.ChainWorld[n - 1])) : 0f;
    }

    /// <summary> As <see cref="SkinPastChain(PlugState)"/>, for a chain whose last piece, past its last bone, is so long in metres. </summary>
    private static float SkinPastChain(PlugState plug, float lastPiece)
    {
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        if (n < 2 || plug.Owner.Surface is not { ShaftTip: > 0f } surface || plug.Owner.Editor is not { Ready: true } theirs
            || plug.Names.Length != n || plug.Names[n - 1] != SurfaceRules.ShaftChain[^1])
            return 0f;

        if (!theirs.TryGet(plug.Chain[n - 1], out var last) || !theirs.TryGet(plug.Chain[n - 2], out var before))
            return 0f;

        var lengthwise = DeformMath.DominantAxis(Vector3.Transform(last.Pos - before.Pos, Quaternion.Conjugate(last.Rot))) switch
        {
            0 => MathF.Abs(last.Scale.X),
            1 => MathF.Abs(last.Scale.Y),
            _ => MathF.Abs(last.Scale.Z),
        };
        var more = surface.ShaftTip * theirs.WorldPerModel * Math.Clamp(lengthwise, 0.2f, 5f) - lastPiece;
        return float.IsFinite(more) ? Math.Clamp(more, 0f, 0.2f) : 0f;
    }

    /// <summary> Where a plug's chain as it is bent now first crosses a plane of a body (all in that body's model space); the chain goes on <paramref name="more"/> metres past its end. </summary>
    private static bool ChainCrosses(PlugState plug, PoseEditor editor, Vector3 normal, float plane, float more, out Vector3 at, out Vector3 along, out float fromBase)
    {
        (at, along, fromBase) = (default, default, 0f);
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        if (n < 1)
            return false;

        Span<Vector3> points = stackalloc Vector3[n + 1];
        Span<float> from = stackalloc float[n + 1];
        var onward = more > 0f ? SafeNormal(plug.ChainWorld[n] - plug.ChainWorld[n - 1]) * more : Vector3.Zero;
        for (var i = 0; i <= n; i++)
        {
            points[i] = editor.ToModel(i == n ? plug.ChainWorld[i] + onward : plug.ChainWorld[i]);
            from[i] = i == 0 ? 0f : from[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        }

        for (var i = 0; i < n; i++)
        {
            var (dp, dq) = (Vector3.Dot(points[i], normal) - plane, Vector3.Dot(points[i + 1], normal) - plane);
            if (dp * dq > 0f || MathF.Abs(dq - dp) <= 1e-7f)
                continue;

            var share = dp / (dp - dq);
            at = points[i] + (points[i + 1] - points[i]) * share;
            var here = from[i] + (from[i + 1] - from[i]) * share;
            fromBase = here;
            var half = SlopeAlong / MathF.Max(editor.WorldPerModel, 1e-4f);
            var way = AlongChain(points, from, here + half) - AlongChain(points, from, here - half);
            if (way.LengthSquared() < 1e-12f)
                way = points[i + 1] - points[i];
            along = Vector3.Normalize(way);
            return float.IsFinite(at.X + at.Y + at.Z + along.X + along.Y + along.Z);
        }

        return false;
    }

    /// <summary> The point so far along a chain from its base, kept to its two ends. </summary>
    private static Vector3 AlongChain(ReadOnlySpan<Vector3> points, ReadOnlySpan<float> from, float distance)
    {
        if (distance <= 0f)
            return points[0];

        for (var i = 1; i < points.Length; i++)
        {
            if (distance <= from[i])
            {
                var piece = from[i] - from[i - 1];
                return piece > 1e-9f ? points[i - 1] + (points[i] - points[i - 1]) * ((distance - from[i - 1]) / piece) : points[i];
            }
        }

        return points[^1];
    }

    /// <summary> How thick a plug is where it passes the entrance, as a radius in metres (see <see cref="RadiusAtLips"/>). </summary>
    internal static float RadiusAtEntrance(PlugState plug, float outside, float girth) => RadiusAtLips(plug, outside, girth, out _, out _);

    /// <summary> How thick a plug is so far along it from its base, as a radius in metres, times its girth there. </summary>
    internal static float RadiusAtLips(PlugState plug, float along, float girth, out int bone, out float before)
    {
        var owner = plug.Owner;
        var world = owner.Editor?.WorldPerModel ?? 1f;
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        var length = 0f;
        for (var i = 0; i < n; i++)
            length += Vector3.Distance(plug.ChainWorld[i], plug.ChainWorld[i + 1]);

        if (plug.Solved && plug.Short < 1f)
            length = MathF.Max(length, plug.Length);
        var usual = MathF.Max(ShaftRadiusUsual * world, ShaftRadiusShare * length);
        var surface = owner.Surface;
        float At(int i)
        {
            if (plug.OwnRadius > 0f)
                return plug.OwnRadius;
            var name = plug.Names.Length == 0 ? string.Empty : plug.Names[Math.Min(i, plug.Names.Length - 1)];
            if (surface == null || name.Length == 0)
                return usual;
            return surface.TryShaftAcross(name, out var half) ? half * world : surface.TryShaft(name, out var round) ? round * world : usual;
        }

        var radius = At(0);
        var (from, nearest) = (0f, 0);
        for (var i = 0; i < n; i++)
        {
            var piece = Vector3.Distance(plug.ChainWorld[i], plug.ChainWorld[i + 1]);
            if (from + piece >= along || i == n - 1)
            {
                var share = piece > 1e-6f ? Math.Clamp((along - from) / piece, 0f, 1f) : 0f;
                radius = At(i) + (At(i + 1) - At(i)) * share;
                nearest = share < 0.5f ? i : i + 1;
                break;
            }

            from += piece;
        }

        var bones = Math.Max(1, Math.Min(n + 1, Math.Max(plug.Names.Length, 1)));
        Span<float> measures = stackalloc float[bones];
        var count = 0;
        for (var i = 0; i < bones; i++)
            measures[count++] = At(i);
        measures[..count].Sort();
        var middle = count == 0 ? usual : (count % 2 == 1 ? measures[count / 2] : 0.5f * (measures[count / 2 - 1] + measures[count / 2]));

        var swell = Math.Clamp(girth, 0.25f, 4f);
        (bone, before) = (n > 0 ? nearest : -1, radius * swell);
        return Math.Clamp(MathF.Min(radius, middle * ShaftMiddleMost) * swell, 0.004f, 0.1f);
    }

    /// <summary> In how many steps along each bone of a plug the skin of the neck it is in is looked for (see <see cref="NeckRoom"/>). </summary>
    private const int NearSteps = 2;

    /// <summary> Tells the plug's solver how near the skin of the neck it is in is to each of its bones, as they stand this frame: with the room a throat that bulges gives on top. </summary>
    private void NeckRoom(SocketState socket, PlugState plug)
    {
        var near = plug.Solver.SkinNear;
        Array.Clear(near);
        var n = Math.Min(Math.Min(plug.Count, plug.ChainWorld.Length - 1), near.Length);
        if (!SkinLive || socket.Owner.Surface?.NeckSample is not { } sample || socket.Owner.Editor is not { Ready: true } own
            || plug.Owner.Editor is not { Ready: true } theirs || n < 1 || !(theirs.WorldPerModel > 1e-4f))
            return;

        var e = socket.Enter;
        if (e.NeckBones.Length != sample.Bones.Length)
            e.NeckBones = new Xform[sample.Bones.Length];
        if (e.NeckAt.Length != sample.Count)
            e.NeckAt = new Vector3[sample.Count];
        for (var b = 0; b < sample.Bones.Length; b++)
        {
            var bone = own.Find(sample.Bones[b]);
            if (!bone.Valid || !own.TryGet(bone, out e.NeckBones[b]))
                return;
        }

        sample.Place(e.NeckBones, e.NeckAt);
        var units = own.WorldPerModel / theirs.WorldPerModel * (1f + ThroatRoom * Math.Clamp(e.Bulge, 0f, CharacterSetup.MaxBulgeSize));
        for (var i = 0; i < n; i++)
        {
            var (from, to) = (own.ToModel(plug.ChainWorld[i]), own.ToModel(plug.ChainWorld[i + 1]));
            var least = float.MaxValue;
            for (var s = 0; s <= NearSteps; s++)
                least = MathF.Min(least, NeckSample.Near(e.NeckAt, Vector3.Lerp(from, to, s / (float)NearSteps)));
            near[i] = least * units;
        }
    }

    /// <summary> How far either side of the lips along the plug, as it lies at rest, its skin counts: for <see cref="SkinAtLips"/>, and for <see cref="SkinBy"/>; in metres. </summary>
    private const float SkinNearLips = 0.03f, SkinNearFace = 0.07f;

    /// <summary> In how many places the plug's skin has to cross the lips for <see cref="SkinAtLips"/> to go by it. </summary>
    private const int SkinCrossings = 8;

    /// <summary> Works out where the plug's skin is this frame, from the sample kept of it and its bones as they are now. </summary>
    private static void PlaceSkin(PlugState plug, PoseEditor own)
    {
        (plug.SkinPlaced, plug.SkinFaced, plug.SkinNearCount) = (false, false, 0);
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        if (plug.Owner.Surface?.ShaftSample is not { Count: > 0 } sample || plug.Owner.Editor is not { Ready: true } theirs || n < 1)
            return;

        if (plug.SkinBones.Length != sample.Bones.Length)
            plug.SkinBones = new Xform[sample.Bones.Length];
        if (plug.SkinAt.Length != sample.Count)
            (plug.SkinAt, plug.SkinShown, plug.SkinFace) = (new Vector3[sample.Count], new Vector3[sample.Count], new Vector3[sample.Count]);
        if (plug.SkinNear.Length != sample.Triangles.Length / 3)
            plug.SkinNear = new int[sample.Triangles.Length / 3];
        for (var b = 0; b < sample.Bones.Length; b++)
        {
            var bone = theirs.Find(sample.Bones[b]);
            if (!bone.Valid || !theirs.TryGet(bone, out plug.SkinBones[b]))
                return;
        }

        sample.Place(plug.SkinBones, plug.SkinShown);
        for (var v = 0; v < plug.SkinShown.Length; v++)
            plug.SkinShown[v] = own.ToModel(theirs.ToWorld(plug.SkinShown[v]));

        for (var b = 0; b < sample.Bones.Length && plug.ThinnedNow; b++)
        {
            var link = Array.IndexOf(plug.Names, sample.Bones[b]);
            if (link < 0 || link >= n || plug.Thinned[link] is not (> 1e-3f and < 1f))
                continue;

            ref var now = ref plug.SkinBones[b];
            var onward = theirs.ToModel(plug.ChainWorld[link + 1]) - theirs.ToModel(plug.ChainWorld[link]);
            var back = 1f / plug.Thinned[link];
            now.Scale *= DeformMath.DominantAxis(Vector3.Transform(onward, Quaternion.Conjugate(now.Rot))) switch
            {
                0 => new Vector3(1f, back, back),
                1 => new Vector3(back, 1f, back),
                _ => new Vector3(back, back, 1f),
            };
        }

        sample.Place(plug.SkinBones, plug.SkinAt);
        plug.SkinPlaced = true;
    }

    /// <summary> How high the plug's skin as shown this frame is straight above or below a point of the face, along the face's up: its upper side, or its under side. False where none of it is there. </summary>
    private static bool SkinBy(PlugState plug, in BodyFrame face, Vector3 at, bool upper, out float height)
    {
        height = 0f;
        if (!plug.SkinPlaced || plug.SkinNearCount == 0 || plug.Owner.Surface?.ShaftSample is not { } sample || plug.SkinFace.Length != sample.Count)
            return false;

        if (!plug.SkinFaced)
        {
            for (var v = 0; v < plug.SkinFace.Length; v++)
                plug.SkinFace[v] = new Vector3(Vector3.Dot(plug.SkinShown[v], face.Side), Vector3.Dot(plug.SkinShown[v], face.Up), Vector3.Dot(plug.SkinShown[v], face.Front));
            plug.SkinFaced = true;
        }

        var (x, z) = (Vector3.Dot(at, face.Side), Vector3.Dot(at, face.Front));
        var (best, found) = (float.MinValue, false);
        for (var k = 0; k < plug.SkinNearCount; k++)
        {
            var t = plug.SkinNear[k] * 3;
            var (a, b, c) = (plug.SkinFace[sample.Triangles[t]], plug.SkinFace[sample.Triangles[t + 1]], plug.SkinFace[sample.Triangles[t + 2]]);
            var area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
            if (MathF.Abs(area) < 1e-12f)
                continue;

            var u = ((x - a.X) * (c.Z - a.Z) - (c.X - a.X) * (z - a.Z)) / area;
            var w = ((b.X - a.X) * (z - a.Z) - (x - a.X) * (b.Z - a.Z)) / area;
            if (u < 0f || w < 0f || u + w > 1f)
                continue;

            var high = a.Y + (b.Y - a.Y) * u + (c.Y - a.Y) * w;
            (best, found) = (MathF.Max(best, upper ? high : -high), true);
        }

        height = upper ? best : -best;
        return found && float.IsFinite(height);
    }

    /// <summary> The plug's skin where it passes the lips, so far along it from its base, as it is this frame with what an opening squeezes it by left out: half as wide as it is across the face in metres, how much taller than wide, and how far its middle is off the line of its bones in half widths (see ShapeAtLips). False for a plug whose skin was not kept, or with too little of it there. </summary>
    private static bool SkinAtLips(PlugState plug, float along, PoseEditor own, in BodyFrame face, out float half, out float tall, out Vector2 off)
    {
        (half, tall, off) = (0f, 1f, Vector2.Zero);
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        if (!plug.SkinPlaced || plug.Owner.Surface?.ShaftSample is not { } sample || plug.Owner.Editor is not { Ready: true } theirs || n < 1)
            return false;

        var (from, at) = (0f, n - 1);
        for (var i = 0; i < n - 1; i++)
        {
            var piece = Vector3.Distance(plug.ChainWorld[i], plug.ChainWorld[i + 1]);
            if (from + piece >= along)
            {
                at = i;
                break;
            }

            from += piece;
        }

        var (start, end) = (theirs.ToModel(plug.ChainWorld[at]), theirs.ToModel(plug.ChainWorld[at + 1]));
        var axis = SafeNormal(end - start);
        var metres = theirs.WorldPerModel;
        if (axis == Vector3.Zero || !(metres > 1e-4f) || at >= plug.Names.Length || !sample.TryAlong(plug.Names[at], out var rested))
            return false;

        var span = Vector3.Distance(plug.ChainWorld[at], plug.ChainWorld[at + 1]);
        rested = at + 1 < n && at + 1 < plug.Names.Length && sample.TryAlong(plug.Names[at + 1], out var next) && span > 1e-6f
            ? rested + (next - rested) * Math.Clamp((along - from) / span, 0f, 1f)
            : rested + (along - from) / metres;

        Vector3 Across(Vector3 direction)
        {
            var turned = theirs.ToModel(own.ToWorld(direction)) - theirs.ToModel(own.ToWorld(Vector3.Zero));
            return SafeNormal(turned - axis * Vector3.Dot(turned, axis));
        }

        var (up, side) = (Across(face.Up), Across(face.Side));
        if (up == Vector3.Zero || side == Vector3.Zero)
            return false;

        var centre = start + axis * (along - from) / metres;
        var (near, wide) = (SkinNearLips / metres, SkinNearFace / metres);
        var (top, bottom, left, right, crossings) = (float.MinValue, float.MinValue, float.MinValue, float.MinValue, 0);
        void Cross(Vector3 p, float s, Vector3 q, float r)
        {
            if (s < 0f == r < 0f)
                return;

            var x = p + (q - p) * (s / (s - r));
            var (high, aside) = (Vector3.Dot(x, up), Vector3.Dot(x, side));
            (top, bottom, left, right) = (MathF.Max(top, high), MathF.Max(bottom, -high), MathF.Max(left, aside), MathF.Max(right, -aside));
            crossings++;
        }

        for (var t = 0; t + 2 < sample.Triangles.Length; t += 3)
        {
            var (a, b, c) = (sample.Triangles[t], sample.Triangles[t + 1], sample.Triangles[t + 2]);
            var far = MathF.Max(MathF.Abs(sample.Along[a] - rested), MathF.Max(MathF.Abs(sample.Along[b] - rested), MathF.Abs(sample.Along[c] - rested)));
            if (far < wide)
                plug.SkinNear[plug.SkinNearCount++] = t / 3;
            if (!(far < near))
                continue;

            var (pa, pb, pc) = (plug.SkinAt[a] - centre, plug.SkinAt[b] - centre, plug.SkinAt[c] - centre);
            var (sa, sb, sc) = (Vector3.Dot(pa, axis), Vector3.Dot(pb, axis), Vector3.Dot(pc, axis));
            Cross(pa, sa, pb, sb);
            Cross(pb, sb, pc, sc);
            Cross(pc, sc, pa, sa);
        }

        if (crossings < SkinCrossings || !(left + right > 1e-5f) || !(top + bottom > 1e-5f) || !float.IsFinite(top + bottom + left + right))
            return false;

        var width = 0.5f * (left + right);
        (half, tall, off) = (width * metres, (top + bottom) / (left + right), new Vector2(0.5f * (left - right), 0.5f * (top - bottom)) / width);
        return true;
    }

    /// <summary> The plug's shape at the lips goes by where its skin is (see <see cref="SkinAtLips"/>); off, only by what was measured of it at rest. </summary>
    internal bool SkinLive = true;

    /// <summary> What is in a body is made as thin as the real skin round it asks (see <see cref="KeepUnderSkin"/>); off, only by the measured width of that body. </summary>
    internal bool SkinInside = true;

    /// <summary> How long the shape takes to go over to the plug's skin once it is seen at the lips, and how quickly it follows it then, in seconds. </summary>
    private const float SkinTrust = 0.12f, SkinTime = 0.04f;

    /// <summary> How far in the plug is when its shape at the lips begins to go by its skin, and when it does all the way, in metres: its tip is left as it was measured at rest. </summary>
    private const float SkinInFrom = 0.02f, SkinInFull = 0.06f;

    /// <summary> How much further along the plug than its crossing the lips' edges are taken to be at the most, in metres on a face of usual size. </summary>
    private const float LipsDeepMost = 0.03f;

    /// <summary> How much wider or narrower, and taller or flatter, than worked out the plug's skin is taken to be at the most, and how far its middle off, in half widths. </summary>
    private const float SkinWideLeast = 0.7f, SkinWideMost = 1.3f, SkinTallLeast = 0.6f, SkinTallMost = 1.5f, SkinOffMost = 0.5f;

    /// <summary> Takes the plug's shape at the lips over to what its skin has there this frame, eased; a plug whose skin was not kept stays as worked out. </summary>
    private void FollowSkin(EnterState e, PlugState plug, PoseEditor? own, float dt, ref float radius, ref float oval, ref Vector2 off)
    {
        e.MouthLipsDeep = e.MouthSkin > 0f ? SpringTo(e.MouthLipsDeep, e.MouthLipsDeepNow, ref e.MouthLipsDeepVelocity, dt, ShapeTime) : e.MouthLipsDeepNow;
        e.MouthSkinBy = 0f;
        plug.SkinPlaced = false;
        if (SkinLive && own is { Ready: true })
            PlaceSkin(plug, own);
        var seen = SkinLive && own is { Ready: true } && e.MouthFrame.Front != Vector3.Zero && radius > 1e-5f && oval > 1e-3f
                   && SkinAtLips(plug, (e.MouthAlong >= 0f ? e.MouthAlong : e.Outside) + e.MouthLipsDeep, own, e.MouthFrame, out var half, out var tall, out var middle)
            ? (Wide: Math.Clamp(half / radius, SkinWideLeast, SkinWideMost), Tall: Math.Clamp(tall / oval, SkinTallLeast, SkinTallMost),
                Off: Vector2.Clamp(middle - off, new Vector2(-SkinOffMost), new Vector2(SkinOffMost)))
            : ((float Wide, float Tall, Vector2 Off)?)null;
        if (seen is { } skin)
        {
            if (e.MouthSkin <= 0f)
            {
                (e.MouthSkinWide, e.MouthSkinTall, e.MouthSkinOff) = (skin.Wide, skin.Tall, skin.Off);
                (e.MouthSkinWideVelocity, e.MouthSkinTallVelocity, e.MouthSkinOffVelocity) = (0f, 0f, Vector2.Zero);
            }
            else
            {
                e.MouthSkinWide = SpringTo(e.MouthSkinWide, skin.Wide, ref e.MouthSkinWideVelocity, dt, SkinTime);
                e.MouthSkinTall = SpringTo(e.MouthSkinTall, skin.Tall, ref e.MouthSkinTallVelocity, dt, SkinTime);
                e.MouthSkinOff = new Vector2(SpringTo(e.MouthSkinOff.X, skin.Off.X, ref e.MouthSkinOffVelocity.X, dt, SkinTime), SpringTo(e.MouthSkinOff.Y, skin.Off.Y, ref e.MouthSkinOffVelocity.Y, dt, SkinTime));
            }
        }

        if (dt > 0f && float.IsFinite(dt))
            e.MouthSkin = Math.Clamp(e.MouthSkin + (seen != null ? dt : -dt) / SkinTrust, 0f, 1f);
        var by = DeformMath.SmoothStep(0f, 1f, e.MouthSkin) * DeformMath.SmoothStep(SkinInFrom, SkinInFull, e.Depth);
        e.MouthSkinBy = by;
        if (!(by > 0f))
            return;

        radius = Math.Clamp(radius * (1f + (e.MouthSkinWide - 1f) * by), 0.004f, 0.1f);
        oval = Math.Clamp(oval * (1f + (e.MouthSkinTall - 1f) * by), 0.6f, 1.6f);
        off += e.MouthSkinOff * by;
    }

    /// <summary> How quickly the lips take on the plug's shape changing along its length or with its turn, in seconds. </summary>
    private const float ShapeTime = 0.15f;

    /// <summary> How a plug's skin lies round the line of its bones so far along it from its base, as a face sees it: how much taller than wide, how much wider than it was measured from side to side (it may be turned), and how far its middle is off that line along the face's side and up, in half widths. False where its skin was not measured over and under the line. </summary>
    private static bool ShapeAtLips(PlugState plug, float along, PoseEditor own, in BodyFrame face, out float tall, out float wider, out Vector2 off)
    {
        (tall, wider, off) = (1f, 1f, Vector2.Zero);
        var surface = plug.Owner.Surface;
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        if (surface == null || plug.Owner.Editor is not { Ready: true } theirs || n < 1 || plug.Names.Length == 0)
            return false;

        var (from, at, share) = (0f, 0, 0f);
        for (var i = 0; i < n; i++)
        {
            var piece = Vector3.Distance(plug.ChainWorld[i], plug.ChainWorld[i + 1]);
            if (from + piece >= along || i == n - 1)
            {
                (at, share) = (i, piece > 1e-6f ? Math.Clamp((along - from) / piece, 0f, 1f) : 0f);
                break;
            }

            from += piece;
        }

        bool At(int i, out float over, out float under, out float half, out Vector3 way)
        {
            (over, under, half, way) = (0f, 0f, 0f, Vector3.Zero);
            i = Math.Min(i, Math.Min(plug.Count, plug.Names.Length) - 1);
            if (i < 0 || !surface.TryShaftTall(plug.Names[i], out over, out under, out var local) || !surface.TryShaftAcross(plug.Names[i], out half) || !(half > 1e-5f)
                || !theirs.TryGet(plug.Chain[i], out var now))
                return false;

            var turned = Vector3.Transform(local, now.Rot);
            way = own.ToModel(theirs.ToWorld(now.Pos + turned)) - own.ToModel(theirs.ToWorld(now.Pos));
            return way.LengthSquared() > 1e-10f;
        }

        var first = At(at, out var over0, out var under0, out var half0, out var way0);
        var second = At(at + 1, out var over1, out var under1, out var half1, out var way1);
        if (!first && !second)
            return false;
        if (!first)
            (over0, under0, half0, way0) = (over1, under1, half1, way1);
        if (!second)
            (over1, under1, half1, way1) = (over0, under0, half0, way0);

        var (over2, under2, half2) = (over0 + (over1 - over0) * share, under0 + (under1 - under0) * share, half0 + (half1 - half0) * share);
        var measured = half2;
        var last = Math.Min(plug.Count, plug.Names.Length) - 1;
        if (at >= 0 && (at < last
                ? surface.TryShaftShape(plug.Names[at], plug.Names[at + 1], share, out var overThere, out var underThere, out var halfThere)
                : at >= 1 && at == last && surface.TryShaftShape(plug.Names[at - 1], plug.Names[at], 1f, out overThere, out underThere, out halfThere)))
            (over2, under2, half2) = (overThere, underThere, halfThere);
        if (at == n - 1 && n >= 2 && plug.Names.Length == n)
        {
            var tip = Vector3.Distance(plug.ChainWorld[n], plug.ChainWorld[n - 1]) + SkinPastChain(plug);
            if (tip > 1e-5f)
                surface.TryShaftTipShape((along - from) / tip, over2, under2, half2, out over2, out under2, out half2);
        }
        var axis = SafeNormal(own.ToModel(plug.ChainWorld[at + 1]) - own.ToModel(plug.ChainWorld[at]));
        Vector3 Across(Vector3 v) => SafeNormal(v - axis * Vector3.Dot(v, axis));
        var upper = Across(Vector3.Lerp(way0, way1, share));
        var (up, side) = (Across(face.Up), Across(face.Side));
        if (axis == Vector3.Zero || upper == Vector3.Zero || up == Vector3.Zero || side == Vector3.Zero)
            return false;

        var (toUp, toSide) = (Vector3.Dot(upper, up), Vector3.Dot(upper, side));
        var high = 0.5f * (over2 + under2);
        var reachUp = MathF.Sqrt(high * high * toUp * toUp + half2 * half2 * MathF.Max(0f, 1f - toUp * toUp));
        var reachSide = MathF.Sqrt(high * high * toSide * toSide + half2 * half2 * MathF.Max(0f, 1f - toSide * toSide));
        if (!(reachSide > 1e-5f) || !float.IsFinite(reachUp + reachSide))
            return false;

        var middle = 0.5f * (over2 - under2);
        (tall, wider, off) = (Math.Clamp(reachUp / reachSide, 0.6f, 1.6f), Math.Clamp(reachSide / measured, 0.6f, 1.6f), new Vector2(middle * toSide, middle * toUp) / reachSide);
        return true;
    }

    /// <summary> How far the middle of the plug's skin is off the line of its bones where it passes the lips, in this body's model space. </summary>
    private static Vector3 OffLine(EnterState e, in BodyFrame face, float r) => (face.Side * e.MouthOff.X + face.Up * e.MouthOff.Y) * r;

    /// <summary> How wide the mouth goes round what is in it, as its "How wide" setting says: 1 is just as wide. </summary>
    private static float FitOf(SocketState socket) => Math.Clamp(socket.Setup.FitWidth, CharacterSetup.MinFitWidth, CharacterSetup.MaxFitWidth);

    /// <summary> How big a face is against one of usual size, by how far apart its cheeks are; 1 for a face without them. </summary>
    private static float FaceScale(PoseEditor editor)
        => BodyFrame.At(editor, Cheeks[0], out var left) && BodyFrame.At(editor, Cheeks[1], out var right) && Vector3.Distance(left, right) > 1e-4f
            ? Math.Clamp(Vector3.Distance(left, right) / UsualCheeks, 0.6f, 1.6f)
            : 1f;

    /// <summary> The plug's radius at the lips, in the mouth's own body's model space. </summary>
    private static float MouthRadius(EnterState e, PoseEditor editor)
        => Math.Clamp(e.MouthWide * ShaftRadiusUsual / MathF.Max(editor.WorldPerModel, 1e-4f), 0.004f, 0.05f);

    /// <summary> <paramref name="x"/> well above 0, 0 well below it, and a smooth bend over <paramref name="k"/> either side: never a kink in how fast it changes. </summary>
    private static float Ramp(float x, float k) => x >= k ? x : x <= -k ? 0f : (x + k) * (x + k) / (4f * k);

    /// <summary> The larger of two, bending smoothly from the one to the other over <paramref name="k"/>, so which one it is never makes a kink; float.MinValue for none yet. </summary>
    private static float Furthest(float so, float x, float k) => so == float.MinValue ? x : so + Ramp(x - so, k);

    /// <summary> <paramref name="x"/> kept between 0 and <paramref name="most"/>, bending smoothly into both. </summary>
    private static float Soft(float x, float most, float k)
    {
        k = MathF.Min(k, 0.25f * most);
        return k > 0f ? most - Ramp(most - Ramp(x, k), k) : Math.Clamp(x, 0f, most);
    }

    /// <summary> How high the skin of a shaft of radius <paramref name="r"/> is above its middle, <paramref name="x"/> to the side of it. </summary>
    private static float SkinAt(float x, float r) => r > 1e-6f ? MathF.Sqrt(Ramp(r * r - x * x, RoundSoft * r * r)) : 0f;

    /// <summary> How long the mouth face is fully on before the log says how it stands round the plug, in seconds. </summary>
    private const float ShapeNoteAfter = 1f;

    /// <summary> How much further than on a plug of usual thickness the lips and corners may go round one of radius <paramref name="r"/> (this body's model space) on a face of this size. </summary>
    private static float Reach(float r, float scale) => Math.Clamp(r / (ShaftRadiusUsual * scale), 1f, 2.5f);

    /// <summary> How very thick a plug of radius <paramref name="r"/> (this body's model space) is for a face of this size, 0 to 1. </summary>
    private static float Thick(float r, float scale) => DeformMath.SmoothStep(ThickFrom, ThickFull, r / (ShaftRadiusUsual * scale));

    /// <summary> How far back of the head's own up the line of the neck runs, in degrees: more than at rest when the head is tipped back on the neck. For the log. </summary>
    private static float HeadTip(PoseEditor editor, in BodyFrame face)
    {
        if (!BodyFrame.At(editor, "j_kubi", out var neck) || !BodyFrame.At(editor, "j_kao", out var head) || !((head - neck).LengthSquared() > 1e-8f))
            return 0f;

        var along = Vector3.Normalize(head - neck);
        return MathF.Atan2(Vector3.Dot(along, face.Front), Vector3.Dot(along, face.Up)) * 180f / MathF.PI;
    }

    /// <summary> How far the whole jaw may come down round a plug of radius <paramref name="r"/> on a face of this size, in model space. </summary>
    public static float JawDropFor(float r, float scale) => JawDrop * scale * Thick(r, scale);

    /// <summary> Before the jaw turns: the whole jaw comes down by what the upper lip lacked a frame ago with the jaw open all it can, eased. Returns how far, in model space. </summary>
    private static float JawDrops(EnterState e, PoseEditor editor, float mouth)
    {
        var most = mouth > 1e-4f && !e.MouthStill ? JawDropFor(MouthRadius(e, editor), FaceScale(editor)) : 0f;
        e.JawDropNow = SpringTo(e.JawDropNow, Math.Clamp(e.JawDropWant, 0f, most), ref e.JawDropVelocity, e.MouthDt, JawDropTime);
        if (!float.IsFinite(e.JawDropNow))
            (e.JawDropNow, e.JawDropVelocity) = (0f, 0f);
        return e.JawDropShown = MathF.Max(e.JawDropNow, 0f) * Math.Clamp(mouth, 0f, 1f);
    }

    /// <summary> <paramref name="x"/> kept between <paramref name="least"/> (below 0) and <paramref name="most"/>, bending smoothly into both. </summary>
    private static float Between(float x, float least, float most, float k) => least + Soft(x - least, most - least, k);

    /// <summary> How far a turn made about <paramref name="axis"/> turns, in radians, with its sign. </summary>
    private static float TurnAbout(Quaternion turn, Vector3 axis)
    {
        var angle = 2f * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W);
        return float.IsFinite(angle) ? angle : 0f;
    }

    /// <summary> The line the middle of the plug takes past the lips and on into the mouth, in this body's model space: its chain as it was bent the last time it was seen. </summary>
    private static ReadOnlySpan<Vector3> PlugLine(EnterState e) => e.MouthLineCount >= 2 ? e.MouthLine.AsSpan(0, e.MouthLineCount) : ReadOnlySpan<Vector3>.Empty;

    /// <summary> Where a line of points crosses a plane facing <paramref name="normal"/> at <paramref name="plane"/>. </summary>
    private static bool AlongLine(ReadOnlySpan<Vector3> line, Vector3 normal, float plane, out Vector3 at, out Vector3 way) => AlongLine(line, normal, plane, out at, out way, out _);

    private static bool AlongLine(ReadOnlySpan<Vector3> line, Vector3 normal, float plane, out Vector3 at, out Vector3 way, out float past)
    {
        (at, way, past) = (default, default, -1f);
        if (line.Length < 2)
            return false;

        Span<float> from = stackalloc float[line.Length];
        from[0] = 0f;
        for (var i = 1; i < line.Length; i++)
            from[i] = from[i - 1] + Vector3.Distance(line[i - 1], line[i]);

        for (var i = 0; i + 1 < line.Length; i++)
        {
            var (dp, dq) = (Vector3.Dot(line[i], normal) - plane, Vector3.Dot(line[i + 1], normal) - plane);
            if (dp * dq <= 0f && MathF.Abs(dq - dp) > 1e-7f)
            {
                var share = dp / (dp - dq);
                var here = from[i] + (from[i + 1] - from[i]) * share;
                at = line[i] + (line[i + 1] - line[i]) * share;
                past = from[^1] - here;

                Vector3 Way(ReadOnlySpan<Vector3> points, int k)
                {
                    var before = k > 0 ? points[k] - points[k - 1] : points[1] - points[0];
                    var after = k + 1 < points.Length ? points[k + 1] - points[k] : before;
                    return SafeNormal(before) + SafeNormal(after);
                }

                way = Vector3.Lerp(Way(line, i), Way(line, i + 1), share);
                if (way.LengthSquared() < 1e-12f)
                    way = line[i + 1] - line[i];
                return float.IsFinite(at.X + at.Y + at.Z);
            }
        }

        var first = MathF.Abs(Vector3.Dot(line[0], normal) - plane) <= MathF.Abs(Vector3.Dot(line[^1], normal) - plane);
        var (a, b) = first ? (line[0], line[1]) : (line[^2], line[^1]);
        var (da, db) = (Vector3.Dot(a, normal) - plane, Vector3.Dot(b, normal) - plane);
        if (MathF.Abs(db - da) <= 1e-7f)
            return false;

        (at, way) = (a + (b - a) * (da / (da - db)), b - a);
        return float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary> Where the middle of the plug is at the depth of a point of the face (<paramref name="at"/>). </summary>
    private static Vector3 MiddleBy(ReadOnlySpan<Vector3> line, in BodyFrame face, float lips, Vector3 middle, Vector3 at, ref float stretch)
    {
        if (!AlongLine(line, face.Front, lips, out var front, out _) || !AlongLine(line, face.Front, Vector3.Dot(at, face.Front), out var here, out var way))
            return middle;

        if (way.LengthSquared() > 1e-12f)
            stretch = Stretch(Vector3.Dot(Vector3.Normalize(way), face.Up));
        return middle + here - front;
    }

    /// <summary> How far the mouth face moves a lip bone at full (its place among those read, see <see cref="ReadLips"/>), eased over <see cref="LipTime"/>: taken as it is the first time. </summary>
    private static Vector3 EaseLip(EnterState e, int slot, Vector3 move)
    {
        if (slot < 0 || slot >= e.MouthLipMove.Length || !float.IsFinite(move.X + move.Y + move.Z))
            return move;

        ref var was = ref e.MouthLipMove[slot];
        ref var speed = ref e.MouthLipMoveVelocity[slot];
        if (!e.MouthLipSet[slot])
        {
            (was, speed, e.MouthLipSet[slot]) = (move, Vector3.Zero, true);
            return move;
        }


        was = new Vector3(SpringTo(was.X, move.X, ref speed.X, e.MouthDt, LipTime), SpringTo(was.Y, move.Y, ref speed.Y, e.MouthDt, LipTime), SpringTo(was.Z, move.Z, ref speed.Z, e.MouthDt, LipTime));
        return was;
    }

    /// <summary> How long a lip takes to follow where the mouth face puts it, in seconds (see <see cref="EnterState.MouthLipMove"/>). </summary>
    private const float LipTime = 0.02f;

    /// <summary> <see cref="MiddleBy"/> for a corner of the mouth (<paramref name="slot"/>: its place, after those of the lips), eased over <see cref="DepthTime"/>: where the plug's middle is at its depth, and how much taller than thick it is there. </summary>
    private static Vector3 MiddleAt(EnterState e, int slot, ReadOnlySpan<Vector3> line, in BodyFrame face, float lips, Vector3 middle, Vector3 at, ref float stretch)
    {
        var tall = stretch;
        var off = MiddleBy(line, face, lips, middle, at, ref tall) - middle;
        EaseDepth(e, slot, ref off, ref tall);
        stretch = tall;
        return middle + off;
    }

    /// <summary> Eases, for one lip or corner, how far the plug's middle at its depth is from where it passes the front of the lips. </summary>
    private static void EaseDepth(EnterState e, int slot, ref Vector3 off, ref float value)
    {
        if (slot < 0 || slot >= e.MouthDepthOff.Length || !float.IsFinite(off.X + off.Y + off.Z + value))
            return;

        if (!e.MouthDepthSet[slot])
        {
            (e.MouthDepthOff[slot], e.MouthDepthOffVelocity[slot], e.MouthTall[slot], e.MouthTallVelocity[slot], e.MouthDepthSet[slot]) = (off, Vector3.Zero, value, 0f, true);
            return;
        }

        ref var was = ref e.MouthDepthOff[slot];
        ref var speed = ref e.MouthDepthOffVelocity[slot];
        was = new Vector3(SpringTo(was.X, off.X, ref speed.X, e.MouthDt, DepthTime), SpringTo(was.Y, off.Y, ref speed.Y, e.MouthDt, DepthTime), SpringTo(was.Z, off.Z, ref speed.Z, e.MouthDt, DepthTime));
        e.MouthTall[slot] = SpringTo(e.MouthTall[slot], value, ref e.MouthTallVelocity[slot], e.MouthDt, DepthTime);
        (off, value) = (was, e.MouthTall[slot]);
    }

    /// <summary> How long the plug's middle at a lip's depth takes to follow its chain, in seconds (see <see cref="EnterState.MouthDepthOff"/>). </summary>
    private const float DepthTime = 0.1f;

    /// <summary> How high a lip's inside has to be to rest on the skin of the plug, from a first guess of it (<paramref name="height"/>, along <paramref name="up"/>). </summary>
    private static float OnSkin(ReadOnlySpan<Vector3> line, Vector3 shift, Vector3 at, Vector3 up, float height, float r, bool upper)
    {
        var y = height;
        for (var k = 0; k < 3; k++)
        {
            var p = at + up * (y - Vector3.Dot(at, up));
            var (best, near) = (float.MaxValue, Vector3.Zero);
            for (var i = 0; i + 1 < line.Length; i++)
            {
                var (a, b) = (line[i] + shift, line[i + 1] + shift);
                var ab = b - a;
                var t = Math.Clamp(Vector3.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
                var d = Vector3.DistanceSquared(p, a + ab * t);
                if (d < best)
                    (best, near) = (d, a + ab * t);
            }

            var off = p - near;
            var length = off.Length();
            var slope = length > 1e-6f ? Vector3.Dot(off, up) / length * (upper ? 1f : -1f) : 0f;
            var step = (length - r) * MathF.Max(slope, 0f) / MathF.Max(slope * slope, 0.25f);
            if (!float.IsFinite(step))
                break;
            y += upper ? -step : step;
        }

        var change = y - height;
        var most = 0.3f * r;
        return height + (float.IsFinite(change) ? MathF.Sign(change) * Soft(MathF.Abs(change), most, 0.25f * most) : 0f);
    }

    /// <summary> How much of the plug has to go on past a lip, in metres, before the lip goes by its bent line at all, and all the way (see OnSkin). </summary>
    private const float OnSkinFrom = 0.005f, OnSkinFull = 0.02f;

    /// <summary> One lip bone as the mouth face reads it each frame (see <see cref="ReadLips"/>). </summary>
    private struct Lip
    {
        public BoneRef Bone;

        /// <summary> Where it is, with the jaw's turn of this frame taken off a bone that hangs on the jaw: as the animation has it. </summary>
        public Vector3 Rest;

        /// <summary> How far across the face from the middle of the lips, toward the face's left, before anything moved. </summary>
        public float Across;

        /// <summary> For a bone at the edge of a lip: how far the inside of the lip lies from it, toward the other lip. </summary>
        public float Inside;

        /// <summary> Which bone is at the edge of its lip where it is, itself for one at the edge; -1 for one of a corner. </summary>
        public int Edge;

        /// <summary> Which corner it is one of, 0 the face's left and 1 its right; -1 for none. </summary>
        public int Corner;

        public bool Upper;
    }

    /// <summary> As many lip bones as the mouth face reads at the most. </summary>
    internal const int MostLips = 24;

    /// <summary> The face's lip bones as they lie now, told apart by where they are rather than by name alone: how far each is across from the middle of the lips. </summary>
    private static int ReadLips(PoseEditor editor, in BodyFrame face, BoneRef jaw, Vector3 pivot, Quaternion back, float scale, Span<Lip> lips)
    {
        var count = 0;
        foreach (var upper in (ReadOnlySpan<bool>)[true, false])
        {
            foreach (var name in upper ? UpperLips : LowerLips)
            {
                var bone = editor.Find(name);
                if (count >= lips.Length || !bone.Valid || !editor.TryGet(bone, out var now))
                    continue;

                var onJaw = jaw.Valid && bone.Partial == jaw.Partial && editor.IsDescendant(bone.Partial, bone.Index, jaw.Index);
                var rest = onJaw && back != Quaternion.Identity ? Vector3.Transform(now.Pos - pivot, back) + pivot : now.Pos;
                lips[count++] = new Lip { Bone = bone, Rest = rest, Upper = upper, Edge = -1, Corner = -1 };
            }
        }

        if (count == 0)
            return 0;

        var middle = Vector3.Zero;
        for (var i = 0; i < count; i++)
            middle += lips[i].Rest;
        middle /= count;
        for (var i = 0; i < count; i++)
            lips[i].Across = Vector3.Dot(lips[i].Rest - middle, face.Side);

        if (!editor.Find(Corners[0]).Valid && !editor.Find(Corners[1]).Valid)
        {
            for (var side = 0; side < 2; side++)
            {
                var sign = side == 0 ? 1f : -1f;
                var (up, down) = (-1, -1);
                for (var i = 0; i < count; i++)
                {
                    var out1 = lips[i].Across * sign;
                    if (out1 <= 0f)
                        continue;
                    if (lips[i].Upper && (up < 0 || out1 > lips[up].Across * sign))
                        up = i;
                    else if (!lips[i].Upper && (down < 0 || out1 > lips[down].Across * sign))
                        down = i;
                }

                if (up >= 0 && down >= 0 && MathF.Abs(lips[up].Across - lips[down].Across) <= CornerApart * scale
                    && MathF.Abs(Vector3.Dot(lips[up].Rest - lips[down].Rest, face.Up)) <= CornerTall * scale)
                    lips[up].Corner = lips[down].Corner = side;
            }
        }

        var row = RowWide * scale;
        for (var i = 0; i < count; i++)
        {
            if (lips[i].Corner >= 0)
                continue;

            var edge = i;
            for (var j = 0; j < count; j++)
            {
                if (j == i || lips[j].Corner >= 0 || lips[j].Upper != lips[i].Upper || MathF.Abs(lips[j].Across - lips[i].Across) > row
                    || (lips[j].Across * lips[i].Across < 0f && MathF.Min(MathF.Abs(lips[j].Across), MathF.Abs(lips[i].Across)) > 0.5f * row))
                    continue;

                var (y, best) = (Vector3.Dot(lips[j].Rest, face.Up), Vector3.Dot(lips[edge].Rest, face.Up));
                if (lips[i].Upper ? y < best : y > best)
                    edge = j;
            }

            lips[i].Edge = edge;
        }

        for (var i = 0; i < count; i++)
        {
            var edge = lips[i].Edge;
            for (var k = 0; k < 4 && edge >= 0 && lips[edge].Edge != edge; k++)
                edge = lips[edge].Edge;
            lips[i].Edge = edge;
        }

        for (var i = 0; i < count; i++)
        {
            if (lips[i].Edge != i)
                continue;

            var other = -1;
            for (var j = 0; j < count; j++)
            {
                if (lips[j].Edge == j && lips[j].Upper != lips[i].Upper && MathF.Abs(lips[j].Across - lips[i].Across) <= 2f * row
                    && (other < 0 || MathF.Abs(lips[j].Across - lips[i].Across) < MathF.Abs(lips[other].Across - lips[i].Across)))
                    other = j;
            }

            lips[i].Inside = other >= 0
                ? Math.Clamp(0.5f * MathF.Abs(Vector3.Dot(lips[i].Rest - lips[other].Rest, face.Up)), LipInsideLeast * scale, LipInsideMost * scale)
                : (lips[i].Upper ? UpperLipHalf : LowerLipHalf) * scale;
        }

        return count;
    }

    /// <summary> Where the middle of the plug passes the lips: from the entrance (lifted by <paramref name="aim"/>) out along the way in, to as far forward as the lips are, and off that by <paramref name="miss"/>. False when the socket is not found. </summary>
    private static bool PlugAtLips(SocketState socket, PoseEditor editor, in BodyFrame face, float lips, Vector3 aim, Vector3 miss, out Vector3 entrance, out Vector3 inward, out Vector3 middle)
    {
        (entrance, inward, middle) = (default, -face.Front, default);
        if (!socket.Bone.Valid || !editor.TryGet(socket.Bone, out var bone))
            return false;

        var offset = socket.Setup.Offset;
        entrance = offset == Vector3.Zero ? bone.Pos : bone.Pos + Vector3.Transform(offset, bone.Rot);
        var parent = editor.ParentOf(socket.Bone);
        if (parent.Valid && editor.TryGet(parent, out var up) && (up.Pos - bone.Pos).LengthSquared() > 1e-10f)
            inward = Vector3.Normalize(up.Pos - bone.Pos);
        middle = AtLips(entrance + aim, inward, face, lips) + miss;
        return true;
    }

    /// <summary> How much taller than it is thick a plug is where it passes the lips at a slant. </summary>
    private static float Stretch(float slope) => 1f / MathF.Sqrt(MathF.Max(0.25f, 1f - slope * slope));

    /// <summary> How far the plug's aim is moved (as far as the mouth face shows, <paramref name="level"/>), in model space. </summary>
    private static Vector3 Aim(EnterState e, in BodyFrame face, float level)
    {
        var lift = e.MouthLift * Math.Clamp(level, 0f, 1f);
        if (lift <= 0f)
            return Vector3.Zero;

        var s = Math.Clamp(e.MouthSlope, -0.8f, 0.8f);
        var c = MathF.Sqrt(1f - s * s);
        return (face.Front * s + face.Up * c) * (lift * c);
    }

    /// <summary> How far along the way in to move the spot plugs aim for, in model space. </summary>
    private static Vector3 AsDeep(SocketState socket, PoseEditor editor, in BodyFrame face, float lips, Vector3 aim, BoneRef jaw, Vector3 pivot, float beyond)
    {
        if (!socket.Bone.Valid || !editor.TryGet(socket.Bone, out var bone))
            return Vector3.Zero;

        var parent = editor.ParentOf(socket.Bone);
        if (!parent.Valid || !editor.TryGet(parent, out var up) || (up.Pos - bone.Pos).LengthSquared() <= 1e-10f)
            return Vector3.Zero;

        var inward = Vector3.Normalize(up.Pos - bone.Pos);
        var offset = socket.Setup.Offset;
        var entrance = offset == Vector3.Zero ? bone.Pos : bone.Pos + Vector3.Transform(offset, bone.Rot);
        var (plain, plainInward) = (entrance, inward);
        if (jaw.Valid && beyond != 0f && socket.Bone.Partial == jaw.Partial && editor.IsDescendant(jaw.Partial, socket.Bone.Index, jaw.Index))
        {
            var back = Quaternion.CreateFromAxisAngle(face.Side, -beyond);
            (plain, plainInward) = (Vector3.Transform(entrance - pivot, back) + pivot, Vector3.Transform(inward, back));
        }

        var aimed = entrance + aim;
        var (along, plainAlong) = (-Vector3.Dot(inward, face.Front), -Vector3.Dot(plainInward, face.Front));
        float deeper;
        if (float.IsFinite(lips) && along > 0.25f && plainAlong > 0.25f)
        {
            var (ahead, plainAhead) = ((lips - Vector3.Dot(aimed, face.Front)) / along, (lips - Vector3.Dot(plain, face.Front)) / plainAlong);
            deeper = ahead - plainAhead;
            if (socket.Enter.Plug != null)
            {
                var (passes, plainPasses, from) = (aimed - inward * ahead, plain - plainInward * plainAhead, socket.Enter.BaseModel);
                deeper += Vector3.Distance(passes, from) - Vector3.Distance(plainPasses, from);
            }
        }
        else
        {
            deeper = Vector3.Dot(aimed - plain, inward);
        }

        deeper = Math.Clamp(deeper, -AsDeepMost, AsDeepMost);
        return float.IsFinite(deeper) ? -inward * deeper : Vector3.Zero;
    }

    /// <summary> How much the plug still goes where it aims for where it passes the lips, 0 to 1. </summary>
    private static float Follows(EnterState e, in BodyFrame face, float lips, float scale)
    {
        if (e.Plug == null || e.MouthFollowsDone)
            return e.MouthFollows;

        e.MouthFollowsWant = DeformMath.SmoothStep(FollowsFrom * scale, FollowsFull * scale, Vector3.Dot(e.BaseModel, face.Front) - lips);
        e.MouthFollows = Math.Clamp(SpringTo(e.MouthFollows, e.MouthFollowsWant, ref e.MouthFollowsVelocity, e.MouthDt, FollowsTime), 0f, 1f);
        e.MouthFollowsDone = true;
        return e.MouthFollows;
    }

    /// <summary> Where the middle of the plug passes the lips: where the way in has it (<paramref name="guess"/>) as far as the plug still goes where it aims for. </summary>
    private static Vector3 PlugMiddle(EnterState e, Vector3 guess, float follows)
        => Vector3.Lerp(guess, e.MouthCrossAt, (1f - Math.Clamp(follows, 0f, 1f)) * e.MouthCrossShare);

    /// <summary> How long the jaw takes to follow where the lower lip reaches the plug's underside (see <see cref="EnterState.MouthReach"/>), in seconds. </summary>
    private const float ReachTime = 0.08f;

    /// <summary> How long the jaw takes to go over to the lower lip's reach as the plug comes in, and back as it goes, in seconds (see <see cref="EnterState.MouthReachIn"/>). </summary>
    private const float ReachInTime = 0.3f;

    /// <summary> How long the jaw takes to follow where the mouth face turns it, in seconds (see <see cref="EnterState.MouthJawEased"/>). </summary>
    private const float JawTime = 0.05f;

    /// <summary> How long <see cref="EnterState.MouthFollows"/> takes to follow, in seconds. </summary>
    private const float FollowsTime = 0.06f;

    /// <summary> How long <see cref="EnterState.MouthDeep"/> takes to follow how deep the plug is, in seconds. </summary>
    private const float DeepTime = 0.06f;

    /// <summary> How far in front of the lips the plug's base is when the plug begins to go where it aims for, and when it goes there all the way, in metres on a face of usual size. </summary>
    private const float FollowsFrom = 0.01f, FollowsFull = 0.04f;

    /// <summary> How far off the way in the plug was measured to pass the lips, in model space. </summary>
    private static Vector3 Miss(EnterState e, in BodyFrame face) => face.Side * e.MouthMiss.X + face.Up * e.MouthMiss.Y;

    private static Vector3 AtLips(Vector3 entrance, Vector3 inward, in BodyFrame face, float lips)
    {
        var outward = -inward;
        var along = Vector3.Dot(outward, face.Front);
        var ahead = Math.Clamp(lips - Vector3.Dot(entrance, face.Front), -0.04f, 0.06f);
        return along > 0.25f ? entrance + outward * (ahead / along) : entrance + face.Front * ahead;
    }

    /// <summary> How far forward a face's lips are: the most forward of those it has, along the face's front; false for none. </summary>
    private static bool LipsAt(PoseEditor editor, in BodyFrame face, out float lips)
    {
        lips = float.MinValue;
        foreach (var names in (ReadOnlySpan<string[]>)[UpperLips, LowerLips, Corners])
        {
            foreach (var name in names)
            {
                if (BodyFrame.At(editor, name, out var at))
                    lips = MathF.Max(lips, Vector3.Dot(at, face.Front));
            }
        }

        return lips > float.MinValue;
    }

    /// <summary> How far the jaw opens for fingers, in radians: as far as they are thick, by how far in front of its hinge the lips are, and no further however they lie. </summary>
    private static float StillJaw(EnterState e, PoseEditor editor, in BodyFrame face, Vector3 pivot)
    {
        const float rad = DeformMath.RadiansPerDegree;
        var ahead = LipsAt(editor, face, out var lips) ? lips - Vector3.Dot(pivot, face.Front) : 0f;
        var tall = 2f * StillJawRoom * e.FingerThick / MathF.Max(editor.WorldPerModel, 1e-4f);
        return ahead > 0.02f && float.IsFinite(tall) ? Math.Clamp(MathF.Atan(tall / ahead), StillJawLeast * rad, StillJawMost * rad) : 0.5f * (StillJawLeast + StillJawMost) * rad;
    }

    /// <summary> How far the jaw opens with the mouth face at full, in radians. </summary>
    private static float MouthJaw(SocketState socket, PoseEditor editor, in BodyFrame face, BoneRef jaw, Vector3 pivot)
    {
        var e = socket.Enter;
        const float rad = DeformMath.RadiansPerDegree;
        var scale = FaceScale(editor);
        var r = MouthRadius(e, editor);
        var least = JawMost * rad * MouthJawLeast * Math.Clamp(r / (ShaftRadiusUsual * scale), 0.6f, 1.5f);
        var deep = MouthJawDeep * rad * e.MouthDeep;
        var most = MouthJawMost * rad;

        (e.MouthJawFull, e.JawDropWant) = (1f, 0f);
        if (e.MouthStill)
        {
            var still = StillJaw(e, editor, face, pivot);
            if (!e.MouthJawEasedSet)
                (e.MouthJawEased, e.MouthJawEasedVelocity, e.MouthJawEasedSet) = (still, 0f, true);
            return e.MouthJawEased = SpringTo(e.MouthJawEased, still, ref e.MouthJawEasedVelocity, e.MouthDt, ShapeTime);
        }

        var (aim, miss) = (Aim(e, face, MouthShows(socket)), Miss(e, face));
        if (!LipsAt(editor, face, out var lips) || !PlugAtLips(socket, editor, face, lips, aim, miss, out var entrance, out var inward, out var guess)
            || !socket.Bone.Valid || socket.Bone.Partial != jaw.Partial || !editor.IsDescendant(jaw.Partial, socket.Bone.Index, jaw.Index))
            return least + deep;

        var follows = Follows(e, face, lips, scale);
        var offLine = OffLine(e, face, r);
        var middle = PlugMiddle(e, guess, follows) + offLine;

        Span<Lip> read = stackalloc Lip[MostLips];
        var found = ReadLips(editor, face, jaw, pivot, Quaternion.Identity, scale, read);
        Span<(float Y, float X)> uppers = stackalloc (float, float)[MostLips];
        Span<(Vector3 At, float Inside)> lowers = stackalloc (Vector3, float)[MostLips];
        var (count, under) = (0, 0);
        for (var i = 0; i < found; i++)
        {
            if (read[i].Edge != i)
                continue;

            if (read[i].Upper)
                uppers[count++] = (Vector3.Dot(read[i].Rest, face.Up) - read[i].Inside, Vector3.Dot(read[i].Rest - middle, face.Side));
            else
                lowers[under++] = (read[i].Rest, read[i].Inside);
        }

        if (count == 0)
        {
            e.MouthJawFull = 0f;
            return least + deep;
        }

        var frame = face;
        var stretch = Stretch(e.MouthSlope) * e.MouthOval;
        var soft = SoftLips * scale;
        float Height(float angle)
        {
            var turn = Quaternion.CreateFromAxisAngle(frame.Side, angle);
            var way = Vector3.Transform(inward, turn);
            return Vector3.Dot(AtLips(Vector3.Transform(entrance - pivot, turn) + pivot + aim, way, frame, lips) + miss + offLine, frame.Up);
        }

        float Need(float angle, ReadOnlySpan<(float Y, float X)> lipsUp)
        {
            var height = Height(angle);
            var furthest = float.MinValue;
            foreach (var (y, x) in lipsUp)
                furthest = Furthest(furthest, height + SkinAt(x, r) * stretch - y, soft);
            return furthest;
        }

        var tops = uppers[..count];
        var need = Need(0f, tops);
        var fit = 0f;
        var top = most + SoftJaw * rad;
        var lacking = need;
        if (need > 0f)
        {
            var goal = MathF.Min(UpperLipShare * need, UpperLipByItself * scale);
            lacking = Need(most, tops) - goal;
            if (Need(top, tops) > goal)
            {
                fit = top;
            }
            else
            {
                var (low, high) = (0f, top);
                for (var k = 0; k < 14; k++)
                {
                    var half = 0.5f * (low + high);
                    if (Need(half, tops) > goal)
                        low = half;
                    else
                        high = half;
                }

                fit = high;
            }

            fit = most - Ramp(most - fit, SoftJaw * rad);
        }

        e.JawDropWant = MathF.Max(e.JawDropShown + lacking, 0f) * follows;
        e.MouthJawFull = MathF.Max(DeformMath.SmoothStep(most - JawFullFrom * rad, most, fit), 1f - follows);
        var following = least + Ramp(fit - least, SoftJaw * rad) + deep;

        var reach = least + deep;
        if (under > 0)
        {
            var crossing = Vector3.Lerp(guess + face.Up * (Height(e.MouthJawAt) - Vector3.Dot(guess, face.Up)) + face.Side * Vector3.Dot(offLine, face.Side), e.MouthCrossAt + offLine, e.MouthCrossShare);
            var easy = LowerLipEasy * scale;
            for (var i = 0; i < under; i++)
            {
                var (at, inside) = lowers[i];
                lowers[i] = (at, inside - (Vector3.Dot(crossing, face.Up) - SkinAt(Vector3.Dot(at - crossing, face.Side), r) * e.MouthOval));
            }

            var bottoms = lowers[..under];
            float Over(float angle, ReadOnlySpan<(Vector3 At, float Inside)> lipsDown)
            {
                var turn = Quaternion.CreateFromAxisAngle(frame.Side, angle);
                var furthest = float.MinValue;
                foreach (var (at, above) in lipsDown)
                    furthest = Furthest(furthest, Vector3.Dot(Vector3.Transform(at - pivot, turn) + pivot, frame.Up) + above, soft);
                return furthest;
            }

            var opened = 0f;
            if (Over(top, bottoms) > easy)
            {
                opened = top;
            }
            else if (Over(0f, bottoms) > easy)
            {
                var (low, high) = (0f, top);
                for (var k = 0; k < 14; k++)
                {
                    var half = 0.5f * (low + high);
                    if (Over(half, bottoms) > easy)
                        low = half;
                    else
                        high = half;
                }

                opened = high;
            }

            opened = Furthest(least, opened, SoftJaw * rad);
            opened = most - Ramp(most - Ramp(opened, SoftJaw * rad), SoftJaw * rad);
            if (!e.MouthReachSet)
                (e.MouthReach, e.MouthReachVelocity, e.MouthReachSet) = (opened, 0f, true);
            if (e.MouthIn || !(e.MouthPast > 0f))
                e.MouthReach = SpringTo(e.MouthReach, opened, ref e.MouthReachVelocity, e.MouthDt, ReachTime);
            else
                e.MouthReachVelocity = 0f;

            var inLips = MathF.Max(MathF.Max(e.Depth, e.MouthPast), e.MouthFingers ? e.FingerDepth : 0f);
            e.MouthReachIn = Math.Clamp(SpringTo(e.MouthReachIn, DeformMath.SmoothStep(0f, MouthInFull, inLips), ref e.MouthReachInVelocity, e.MouthDt, ReachInTime), 0f, 1f);
            reach += (e.MouthReach - reach) * e.MouthReachIn;
        }

        var angle = reach + (following - reach) * follows;
        angle = float.IsFinite(angle) ? Math.Clamp(angle, 0f, most + deep) : least + deep;

        if (!e.MouthJawEasedSet)
            (e.MouthJawEased, e.MouthJawEasedVelocity, e.MouthJawEasedSet) = (angle, 0f, true);
        e.MouthJawEased = SpringTo(e.MouthJawEased, angle, ref e.MouthJawEasedVelocity, e.MouthDt, JawTime);
        return e.MouthJawEased;
    }

    /// <summary> After the jaw: the lips close round the plug where it passes them and rest on its skin. </summary>
    private bool WriteMouthFace(Member member, SocketState socket, PoseEditor editor, in BodyFrame face, float level, BoneRef jaw, Vector3 pivot, Quaternion turn, float beyond)
    {
        var e = socket.Enter;
        var scale = FaceScale(editor);
        var r = MouthRadius(e, editor);
        var half = r + MouthRoom * scale;
        Span<BoneRef> bones = stackalloc BoneRef[MouthBones];
        Span<Vector3> moves = stackalloc Vector3[MouthBones];
        var count = 0;
        int lipsMoved = 0, cornersMoved = 0;

        float upNeed = float.MinValue, downNeed = float.MinValue;
        if (!jaw.Valid)
            e.MouthJawFull = 1f;
        e.MouthLiftWant = 0f;
        e.MouthJawAt = jaw.Valid ? TurnAbout(turn, face.Side) : 0f;

        var aim = Aim(e, face, level);
        var hasLips = LipsAt(editor, face, out var lips);
        e.MouthAim = aim + AsDeep(socket, editor, face, hasLips ? lips : float.NaN, aim, jaw, pivot, beyond);
        var crossed = e.MouthAlong >= 0f;
        if (hasLips && PlugAtLips(socket, editor, face, lips, aim, Miss(e, face), out _, out var inward, out var guess))
        {
            e.MouthSlope = Vector3.Dot(inward, face.Up) + e.MouthSlopeMiss;
            (e.MouthFrame, e.MouthLipsAt, e.MouthGuess, e.MouthGuessed) = (face, lips, guess, true);
            (e.MouthOwn, e.MouthSpotBehind) = (guess, 0f);
            if (PlugAtLips(socket, editor, face, lips, Vector3.Zero, Vector3.Zero, out var spot, out var into, out var own))
            {
                var hangs = jaw.Valid && socket.Bone.Partial == jaw.Partial && (socket.Bone.Index == jaw.Index || editor.IsDescendant(jaw.Partial, socket.Bone.Index, jaw.Index));
                var back = Quaternion.Conjugate(turn);
                if (hangs)
                    (spot, own) = (Vector3.Transform(spot - pivot, back) + pivot, AtLips(Vector3.Transform(spot - pivot, back) + pivot, Vector3.Transform(into, back), face, lips));
                (e.MouthOwn, e.MouthSpotBehind) = (own, Vector3.Distance(own, spot) * editor.WorldPerModel);
            }
            var follows = Follows(e, face, lips, scale);
            var middle = PlugMiddle(e, guess, follows) + OffLine(e, face, r);
            var stretch = Stretch(e.MouthSlope);
            var oval = e.MouthOval;
            var soft = SoftLips * scale;
            var reach = scale * Reach(r, scale);
            var press = LipPress * scale;
            Span<Lip> read = stackalloc Lip[MostLips];
            var found = ReadLips(editor, face, jaw, pivot, Quaternion.Conjugate(turn), scale, read);
            var shaft = PlugLine(e);

            Vector3 Base(in Lip lip) => lip.Upper || !jaw.Valid ? lip.Rest : Vector3.Transform(lip.Rest - pivot, turn) + pivot;

            Span<float> outBy = stackalloc float[2];
            Span<float> outFrom = stackalloc float[2];
            for (var side = 0; side < 2; side++)
            {
                var (first, second) = (-1, -1);
                for (var i = 0; i < found; i++)
                {
                    if (read[i].Corner != side)
                        continue;
                    if (first < 0)
                        first = i;
                    else
                        second = i;
                }

                if (second < 0 || count + 2 > MouthBones)
                    continue;

                var sign = side == 0 ? 1f : -1f;
                var corner = 0.5f * (read[first].Rest + read[second].Rest);
                var tall = stretch;
                var by0 = MiddleAt(e, MostLips + side, shaft, face, lips, middle, corner, ref tall);
                var from = Vector3.Dot(corner - by0, face.Side) * sign;
                var high = Vector3.Dot(corner - by0, face.Up);
                var cornerMost = CornerMost * reach * (1f + CornersThick * Thick(r, scale));
                var by = Between(-high, -cornerMost, CornerRise * scale, soft);
                var wide = SkinAt((high + by) / (tall * oval), r) + CornerInside * scale;
                var widest = MathF.Max(cornerMost, (MouthWidest + CornerInside + CornerAside) * scale - 0.5f * MathF.Abs(read[first].Across + read[second].Across));
                var out1 = Soft(Ramp(wide - from, soft), widest, soft);
                if (e.MouthStill)
                    (by, out1) = (0f, 0f);
                (outBy[side], outFrom[side]) = (out1, from);
                var move = face.Side * (sign * out1) + face.Up * by - face.Front * (CornersBack * scale);
                foreach (var i in (ReadOnlySpan<int>)[first, second])
                {
                    if (!editor.TryGet(read[i].Bone, out var now))
                        continue;
                    var shift = (read[i].Rest + EaseLip(e, i, move) - now.Pos) * level;
                    if (shift.LengthSquared() < 1e-14f || !float.IsFinite(shift.X + shift.Y + shift.Z))
                        continue;
                    (bones[count], moves[count]) = (read[i].Bone, shift);
                    count++;
                    lipsMoved++;
                }

                cornersMoved++;
            }

            Span<Vector3> edgeMove = stackalloc Vector3[MostLips];
            var (deeper, deeperOf) = (0f, 0);
            for (var i = 0; i < found; i++)
            {
                if (read[i].Edge != i)
                    continue;

                var lip = read[i];
                var at = Base(lip);
                var tall = stretch;
                var here = MiddleBy(shaft, face, lips, middle, at, ref tall);
                var across = Vector3.Dot(at - here, face.Side);
                var side = across >= 0f ? 0 : 1;
                var outward = outBy[side] * Math.Clamp(MathF.Abs(across) / MathF.Max(outFrom[side], CornerLeast * scale), 0f, 1f);
                var aside = across + (side == 0 ? outward : -outward);

                var (y, mid) = (Vector3.Dot(at, face.Up), Vector3.Dot(here, face.Up));
                var skin = SkinAt(aside, r) * tall * oval;
                if (AlongLine(shaft, face.Front, lips, out var front, out _, out var pastLips) && AlongLine(shaft, face.Front, Vector3.Dot(at, face.Front), out _, out _, out var past))
                {
                    if (pastLips >= 0f && past >= 0f)
                        (deeper, deeperOf) = (deeper + pastLips - past, deeperOf + 1);
                    var trust = DeformMath.SmoothStep(OnSkinFrom, OnSkinFull, past) * (1f - DeformMath.SmoothStep(0.6f * r, 0.9f * r, MathF.Abs(aside))) * DeformMath.SmoothStep(0f, MouthInFull, e.Depth);
                    if (trust > 0f)
                    {
                        var bent = OnSkin(shaft, middle - front, at + face.Side * (aside - across), face.Up, lip.Upper ? mid + skin : mid - skin, r * oval, lip.Upper);
                        skin += ((lip.Upper ? bent - mid : mid - bent) - skin) * trust;
                    }
                }

                if (e.MouthSkinBy > 0f && e.Plug is { } shown && SkinBy(shown, face, at + face.Side * (aside - across), lip.Upper, out var real))
                    skin += (MathF.Max(lip.Upper ? real - mid : mid - real, 0f) - skin) * e.MouthSkinBy;

                var now0 = lip.Upper ? mid + skin + lip.Inside - press - y : y - (mid - skin - lip.Inside + press);
                if (lip.Upper)
                    upNeed = Furthest(upNeed, now0, soft);
                else
                    downNeed = Furthest(downNeed, now0, soft);

                var off = here - middle;
                var shape = r > 1e-6f ? skin / r : 0f;
                EaseDepth(e, i, ref off, ref shape);
                skin = shape * r;
                mid = Vector3.Dot(middle + off, face.Up);
                var need = lip.Upper ? mid + skin + lip.Inside - press - y : y - (mid - skin - lip.Inside + press);

                var toSide = r > 1e-6f ? Math.Clamp(MathF.Abs(aside) / r, 0f, 1f) : 0f;
                var round0 = CornerMost * reach * toSide * toSide;
                var round = r > 1e-6f ? Math.Clamp(skin / (r * tall * oval), 0f, 1f) : 0f;
                var by = lip.Upper
                    ? Between(need, -(UpperLipDown + (UpperLipDownSeen - UpperLipDown) * e.MouthSkinBy) * scale - round0, (UpperLipAside + (UpperLipMost - UpperLipAside) * round) * MathF.Min(reach, UpperLipReach), soft)
                    : -Between(need, -LowerLipRise * scale - round0, LowerLipMost * reach, soft);
                if (e.MouthStill)
                    (by, outward) = (Between(lip.Upper ? need : -need, -StillLipMost * scale, StillLipMost * scale, soft), 0f);
                edgeMove[i] = face.Up * by + face.Side * (side == 0 ? outward : -outward) + face.Front * (LipsForward * scale * round);
            }

            for (var i = 0; i < found; i++)
            {
                var edge = read[i].Edge;
                if (edge < 0 || count >= MouthBones || !editor.TryGet(read[i].Bone, out var now))
                    continue;

                var way = edgeMove[edge];
                if (edge != i)
                {
                    var (up, sign) = (Vector3.Dot(way, face.Up), read[i].Upper ? 1f : -1f);
                    var away = up * sign;
                    var gap = Vector3.Dot(read[i].Rest - read[edge].Rest, face.Up) * sign;
                    var follow = OuterFollows * away + Ramp((1f - OuterFollows) * away - (1f - RowsKeep) * MathF.Max(gap, 0f), soft);
                    way -= face.Up * (up - follow * sign);
                }
                var move = (Base(read[i]) + EaseLip(e, i, way) - now.Pos) * level;
                if (move.LengthSquared() < 1e-14f || !float.IsFinite(move.X + move.Y + move.Z))
                    continue;

                (bones[count], moves[count]) = (read[i].Bone, move);
                count++;
                lipsMoved++;
            }

            for (var i = 0; i < Corners.Length; i++)
            {
                var bone = editor.Find(Corners[i]);
                if (!bone.Valid || !editor.TryGet(bone, out var now) || count >= MouthBones)
                    continue;

                var sign = i == 0 ? 1f : -1f;
                var x = MathF.Abs(Vector3.Dot(now.Pos - middle, face.Side));
                var out1 = Soft(CornerStretch * r / ShaftRadiusUsual + Ramp(half + UpperLipHalf * scale - x, SoftLips * scale), CornerMost * scale, SoftLips * scale);
                var down = Soft(CornersDown * Vector3.Dot(now.Pos - middle, face.Up), CornerMost * scale, SoftLips * scale);
                if (e.MouthStill)
                    (out1, down) = (0f, 0f);
                (bones[count], moves[count]) = (bone, (face.Side * (sign * out1) - face.Up * down - face.Front * (CornersBack * scale)) * level);
                count++;
                cornersMoved++;
            }

            e.MouthLipsDeepNow = deeperOf > 0 ? Math.Clamp(deeper / deeperOf, 0f, LipsDeepMost * scale) * editor.WorldPerModel : 0f;
            var holds = DeformMath.SmoothStep(HeldFrom, HeldFull, follows);
            var take = holds >= 1f ? 1f : holds <= 0f || !(e.MouthDt > 0f) ? 0f : 1f - MathF.Exp(-e.MouthDt * holds / (HeldTime * (1f - holds)));
            e.MouthLiftHeld += (e.MouthLift - e.MouthLiftHeld) * take;
            e.MouthLiftWant = follows * LiftWant(e, e.MouthLift * Math.Clamp(level, 0f, 1f), upNeed, downNeed, scale, reach) + (1f - follows) * e.MouthLiftHeld;
        }

        var hollow = level * e.Hollow;
        var cheeks = editor.Find(LowerCheeks[0]).Valid ? LowerCheeks : Cheeks;
        for (var i = 0; i < cheeks.Length && hollow > 1e-4f; i++)
        {
            var bone = editor.Find(cheeks[i]);
            if (!bone.Valid || count >= MouthBones)
                continue;

            var sign = i == 0 ? 1f : -1f;
            (bones[count], moves[count]) = (bone, (-face.Side * (sign * CheekIn * scale) - face.Front * (CheekBack * scale)) * hollow);
            count++;
        }

        var moved = MoveFaceBones(editor, bones[..count], moves[..count]);

        var eyes = level * (0.6f + 0.4f * e.MouthDeep) * Moving(e.MouthFingers ? e.FingerMotion : e.Motion) * e.EyesShare * (1f - Math.Clamp(member.React.Peak, 0f, 1f));
        if (eyes > 1e-4f)
        {
            // Eyes a kiss has shut are the kiss's: the lids of this face give way, as every other face's do.
            var shut = member.Setup.KissEyes ? Math.Clamp(member.KissEyes, 0f, 1f) * (1f - Math.Clamp(member.React.Peak, 0f, 1f)) : 0f;
            moved |= WriteExpression(editor, face, MouthEyes, eyes, 1f, 1f - shut);
        }

        if (!e.MouthNoted && e.Mouth > 0.05f && e.MouthFingers && e.Plug == null && crossed && e.FingerDepth > 0f)
        {
            e.MouthNoted = true;
            Note?.Invoke($"{member.Label} \"{socket.Setup.Name}\": the mouth is held open for two fingers, {2f * e.MouthAcross * 100f:F1} cm across and {2f * e.FingerThick * 100f:F1} cm thick, and stays so, the jaw at {e.MouthJawAt / DeformMath.RadiansPerDegree:F0} degrees: "
                         + (lipsMoved > 0 ? $"{lipsMoved} lip bones, {cornersMoved} corners" : "no lip bones on this face, only the jaw"));
        }
        else if (!e.MouthNoted && e.Mouth > 0.05f && ((crossed && e.Depth > 0f) || !hasLips || e.Depth > NoteDeep))
        {
            e.MouthNoted = true;
            var plug = e.Plug;
            var where = plug != null && e.MouthAcrossBone >= 0 && e.MouthAcrossBone < plug.Names.Length ? plug.Names[e.MouthAcrossBone] : "the plug";
            var kept = e.MouthAcrossBefore > e.MouthAcross + 1e-4f ? $", kept from {2f * e.MouthAcrossBefore * 100f:F1} cm to what its middle allows" : string.Empty;
            var set = MathF.Abs(FitOf(socket) - 1f) > 0.005f ? $", set to open {FitOf(socket) * 100f:F0} % as wide as that" : string.Empty;
            Note?.Invoke($"{member.Label} \"{socket.Setup.Name}\": the mouth goes round the plug, {2f * e.MouthAcross * 100f:F1} cm across where it passes the lips{set}"
                         + (crossed ? $" (at {where}, {e.MouthAlong * 100f:F1} cm from its base{kept})" : kept.Length > 0 ? $" ({kept[2..]})" : string.Empty) + ": "
                         + (lipsMoved > 0 ? $"{lipsMoved} lip bones, {cornersMoved} corners" : "no lip bones on this face, only the jaw")
                         + (editor.Find(MouthEyes.Moves[0].Bone.Replace("{s}", "l", StringComparison.Ordinal)).Valid ? ", eyes and brows" : string.Empty));
        }

        e.MouthFullFor = level > 0.95f && crossed && hasLips ? e.MouthFullFor + MathF.Max(e.MouthDt, 0f) : 0f;
        if (!e.MouthShapeNoted && e.MouthFullFor > ShapeNoteAfter)
        {
            e.MouthShapeNoted = true;
            float up = 0f, down = 0f, apart = 0f;
            for (var i = 0; i < count; i++)
            {
                up = MathF.Max(up, Vector3.Dot(moves[i], face.Up));
                down = MathF.Max(down, -Vector3.Dot(moves[i], face.Up));
                apart = MathF.Max(apart, MathF.Abs(Vector3.Dot(moves[i], face.Side)));
            }

            var slope = MathF.Asin(Math.Clamp(e.MouthSlope, -1f, 1f)) * 180f / MathF.PI;
            Note?.Invoke($"{member.Label} \"{socket.Setup.Name}\": round the plug the mouth stands like this: it fits a plug {2f * r * 100f:F1} cm across by this body's own measure "
                         + $"(face {scale:F2} of usual size, body {editor.WorldPerModel:F2}); the plug passes the lips {MathF.Abs(slope):F0} degrees {(slope >= 0f ? "upward" : "downward")} of straight in, "
                         + $"{e.MouthMiss.Y * 1000f:F0} mm up and {e.MouthMiss.X * 1000f:F0} mm aside of where the way in has it, following its aim {e.MouthFollows * 100f:F0} %; "
                         + $"the lip bones go at the most {up * 1000f:F0} mm up, {down * 1000f:F0} mm down and {apart * 1000f:F0} mm to the side by themselves; "
                         + $"the jaw is at {e.MouthJawFull * 100f:F0} % of what it may open and {e.JawDropShown * 1000f:F0} mm down as a whole; "
                         + $"the head stands {HeadTip(editor, face):F0} degrees back of the line of the neck and has turned {e.HeadMeets.X * 180f / MathF.PI:F0} up and {e.HeadMeets.Y * 180f / MathF.PI:F0} to its left for the plug");
        }

        return moved;
    }

    /// <summary> How far the plug's aim is to go up, in metres on this body. </summary>
    private static float LiftWant(EnterState e, float lifted, float up, float down, float scale, float reach)
    {
        if (down == float.MinValue)
            return 0f;

        var soft = SoftLips * scale;
        var (down0, up0) = (down + lifted, up == float.MinValue ? float.MinValue : up - lifted);
        var want = Ramp(down0 - LowerLipEasy * scale, soft);
        if (e.MouthJawFull > 0f && up0 != float.MinValue)
        {
            var upMost = UpperLipAside * MathF.Min(reach, UpperLipReach);
            var room = upMost - up0;
            var even = 0.5f * (down0 - LowerLipMost * reach + upMost - up0);
            var allowed = room + Ramp(even - room, soft);
            want -= Ramp(want - allowed, soft) * e.MouthJawFull;
        }

        return float.IsFinite(want) ? Soft(want, MouthLiftMost * scale, soft) : 0f;
    }

    /// <summary> Moves face bones by so much each, with what hangs on them: a bone below another of them first gets as far as that one moved it. </summary>
    private static bool MoveFaceBones(PoseEditor editor, ReadOnlySpan<BoneRef> bones, ReadOnlySpan<Vector3> moves)
    {
        var n = bones.Length;
        Span<int> above = stackalloc int[n];
        for (var i = 0; i < n; i++)
        {
            above[i] = 0;
            for (var k = 0; k < n; k++)
            {
                if (k != i && bones[k].Partial == bones[i].Partial && editor.IsDescendant(bones[i].Partial, bones[i].Index, bones[k].Index))
                    above[i]++;
            }
        }

        var moved = false;
        for (var depth = 0; depth < n; depth++)
        {
            for (var i = 0; i < n; i++)
            {
                if (above[i] != depth)
                    continue;

                var move = moves[i];
                var nearest = -1;
                for (var k = 0; k < n; k++)
                {
                    if (k != i && above[k] < depth && bones[k].Partial == bones[i].Partial && editor.IsDescendant(bones[i].Partial, bones[i].Index, bones[k].Index)
                        && (nearest < 0 || above[k] > above[nearest]))
                        nearest = k;
                }

                if (nearest >= 0)
                    move -= moves[nearest];
                if (move.LengthSquared() < 1e-14f || !editor.TryGet(bones[i], out var now))
                    continue;

                editor.MoveSubtree(bones[i], now.Pos, now.Pos + move, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
                moved = true;
            }
        }

        return moved;
    }
}
