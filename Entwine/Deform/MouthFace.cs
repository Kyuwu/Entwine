using System;
using System.Numerics;

namespace Entwine.Deform;

// The face a body makes by itself while a plug is in its mouth: the lips part and go round the shaft as thick as it is
// (upper lip up, lower lip down, the corners out), the jaw opens with them, the cheeks hollow a little each time the
// plug draws back, the eyes soften and the brows go up a little. All of it eased in and out with how far the plug is in
// and how it moves, and gone again once it is out. Only with adult content and intimate mode's own switch on, while the
// body's own "Mouth face" (CharacterSetup.MouthFace) is on and its mouth opens up by itself ("Opens up"); off, the mouth
// is as before: only the jaw drops (Entering.cs, WriteJaw), or with "Opens up" off it stays shut.
//
// A plug aims for the tip of the tongue, which hangs on the jaw low in the mouth like the lower lip, so opening the jaw
// makes room only above the plug. Once the lower lip has gone down as far as it easily can, the plug's aim goes up
// instead (LinkEngine.ReadSocket and ReadChannel add it), into the room the jaw makes. Where the plug really passes the
// lips, and at what slant, is measured each frame from its bent chain, and the next frame's lips go by that. A plug
// whose base is up at the lips passes them as high as its base, so the jaw and the aim stop going after it then.
//
// The jaw opened wider takes the tip of the tongue back with it, and the aim goes up: so the spot plugs aim for is also
// moved along the way in, to lie as far behind the lips as with the jaw opened only by itself (AsDeep). How far in a
// plug counts, for intimate mode, the bulge and the reactions, is then the same with the mouth face on as off.
//
// Which part of the face is whose while the mouth is full, so no bone is written by two at once:
//   - jaw (j_f_ago), lips, lip corners and cheeks: the mouth face, as far as it shows. The chosen face and the face of a
//     climax keep only the rest of them (the climax face none at all while the jaw is open, as before).
//   - tongue (j_f_bero_*): never the mouth face. A tongue plug bends it; the chosen face may put it out only as far as
//     the mouth face does not show.
//   - eyes, lids and brows: the chosen face, with the climax face over it. With no face chosen, the mouth face softens
//     the eyes and lifts the brows a little, as far as the climax face leaves them.
//   - trembling moves no bone of the face.

internal sealed partial class EnterState
{
    /// <summary> How much of the mouth face shows, 0 to 1, and how fast that changes. Only ever above 0 on a mouth. </summary>
    public float Mouth, MouthVelocity;

    /// <summary> How thick the plug is at the lips, as a radius against <see cref="LinkEngine.ShaftRadiusUsual"/>, eased; kept once the plug is out, for closing. </summary>
    public float MouthWide = 1f, MouthWideVelocity;

    /// <summary> How far the cheeks are drawn in, 0 to 1, and how fast that changes. </summary>
    public float Hollow, HollowVelocity;

    /// <summary> How fast the plug draws back out of the mouth, in metres a second, smoothed; last frame's depth (below 0 for none), and the plug it was of. </summary>
    public float DrawBack, MouthLastDepth = -1f;
    public PlugState? MouthPlug;

    /// <summary>
    /// How much of the eyes and brows the mouth face may have, 0 to 1: all of them while no face is chosen, none while one
    /// is (that one has them), eased so a face chosen or put away in the middle never makes the eyes jump.
    /// </summary>
    public float EyesShare = 1f, EyesShareVelocity;

    /// <summary> Written to the log that the mouth goes round a plug, so it is said once until it is closed again. </summary>
    public bool MouthNoted;

    /// <summary>
    /// How far the plug's aim goes up from the tip of the tongue, so the plug passes the middle of the open mouth rather
    /// than low against the lower lip, in metres on this body: eased, and what the lips last asked for. And that lift as
    /// last written, with the move along the way in that keeps the spot as deep (see LinkEngine.AsDeep), in this body's
    /// model space: the spot plugs aim for goes by it (LinkEngine.ReadSocket).
    /// </summary>
    public float MouthLift, MouthLiftVelocity, MouthLiftWant;
    public Vector3 MouthAim;

    /// <summary>
    /// How far the plug really passed the lips from where the way in has it (see PlugAtLips), along the face's side and
    /// up, in metres, eased: the lips and the lift go by it the next frame. And, from the last time the lips were
    /// written, the face's frame, where the lips' front was and where the plug's middle was taken to be, in model space,
    /// to measure that against once the plug is bent.
    /// </summary>
    public Vector2 MouthMiss, MouthMissVelocity;
    public BodyFrame MouthFrame;
    public float MouthLipsAt;
    public Vector3 MouthGuess;
    public bool MouthGuessed;

    /// <summary>
    /// How much steeper (up or down) the plug really passes the lips than the way in has it, as the share of its line
    /// that goes up, eased; and how steep it was taken to be when the lips were last written. A plug that passes the
    /// lips at a slant is that much taller where it meets them.
    /// </summary>
    public float MouthSlopeMiss, MouthSlopeMissVelocity, MouthSlope;

    /// <summary>
    /// How near the jaw is to opening no further for the plug this frame, 0 to 1: at 1 the upper lip has only what is
    /// left above it. Eased in over the last few degrees, so the plug's aim is never cut off at once; and 1 while the
    /// plug's base is up at the lips, where opening the jaw makes it no room.
    /// </summary>
    public float MouthJawFull;

    /// <summary>
    /// How much the plug still goes where it aims for at the lips (see LinkEngine.Follows): eased a little, so the jaw
    /// does not change speed with a jerk where the plug's base comes up to the lips; kept as it was once the plug is out,
    /// so the jaw and the lips close from where they were. Back to 1 once the mouth face has gone. Eased once a frame,
    /// with the frame's time.
    /// </summary>
    public float MouthFollows = 1f, MouthFollowsVelocity, MouthFollowsWant = 1f, MouthDt;
    public bool MouthFollowsDone;

    /// <summary> How far in the plug is as a share of all the way, for the jaw's last few degrees: as <see cref="Full"/> while a plug is in, kept once it is out. </summary>
    public float MouthDeep, MouthDeepVelocity;

    /// <summary>
    /// How far the mouth face is switched on, 0 to 1: up over <see cref="LinkEngine.MouthSwitchOn"/> while it may show
    /// (its switch, intimate mode's switch, a pair's setup), down as quickly while it may not. Switched on with a plug
    /// already in, the face comes in over that time rather than all at once.
    /// </summary>
    public float MouthAllowed;
}

internal sealed partial class LinkEngine
{
    /// <summary> Adult content and intimate mode's own switch are on, as the host says before every step: only then does a mouth go round a plug by itself. On in the checks. </summary>
    public bool MouthFaces { get; set; } = true;

    /// <summary> How long the mouth face takes to come and to go again, in seconds: as quick as a mouth opens, a little slower to close. </summary>
    private const float MouthRise = 0.15f, MouthFall = 0.6f;

    /// <summary> How long the mouth face takes to come in when it is switched on with a plug already in, in seconds (see <see cref="EnterState.MouthAllowed"/>). </summary>
    public const float MouthSwitchOn = 0.3f;

    /// <summary> How much of the mouth face shows at the most while the tip is about to come in; and how far in the tip is once all of it shows, in metres. </summary>
    public const float MouthAhead = 0.35f, MouthInFull = 0.0075f;

    /// <summary> How closely the lips follow a plug getting thicker or thinner along its length, in seconds; and a plug swelling in its climax as it widens. </summary>
    private const float MouthWideTime = 0.08f, MouthSwells = 0.05f;

    /// <summary>
    /// On a face of usual size, in metres: how far the inside of the upper and of the lower lip lies from its bone, and
    /// how much wider than the plug the mouth opens either side.
    /// </summary>
    public const float UpperLipHalf = 0.003f, LowerLipHalf = 0.004f, MouthRoom = 0.004f;

    /// <summary>
    /// On a face of usual size, in metres, for a plug of usual thickness: the furthest the upper lip goes up, the lower lip
    /// down and a corner out; how far the upper lip curls up and each corner goes out however much room there is already,
    /// how far the lips come forward round the plug and the corners go back.
    /// </summary>
    public const float UpperLipMost = 0.008f, LowerLipMost = 0.012f, CornerMost = 0.008f, UpperLipCurl = 0.0012f, CornerStretch = 0.0015f, LipsForward = 0.0015f, CornersBack = 0.001f;

    /// <summary> How much of the way to the top of the plug the upper lip goes up by itself: the jaw opens for the rest. </summary>
    private const float UpperLipShare = 0.3f;

    /// <summary> How much of the way down to the middle of the plug the corners go, as they hang on both lips and the lower one drops with the jaw. </summary>
    private const float CornersDown = 0.45f;

    /// <summary> How far the jaw opens at the most round a plug, the least as a share of <see cref="JawMost"/>, and how much further all the way in, in degrees. </summary>
    public const float MouthJawMost = 30f, MouthJawLeast = 0.85f, MouthJawDeep = 3f;

    /// <summary> How far the cheeks draw in and back at the most as the plug draws back, in metres on a face of usual size, and at what speed that begins and is full, in metres a second. </summary>
    public const float CheekIn = 0.0025f, CheekBack = 0.001f, DrawBackFrom = 0.03f, DrawBackFull = 0.12f;

    /// <summary> How long the cheeks take to draw in and to let go again, and the eyes to be handed over to a face chosen or put away, in seconds. </summary>
    private const float HollowRise = 0.12f, HollowFall = 0.22f, EyesHandOver = 0.5f;

    /// <summary> How far apart the cheeks of a face of usual size are, in metres: faces are measured against it. </summary>
    private const float UsualCheeks = 0.09f;

    /// <summary> Over how much a lip, a corner or the jaw eases into its least or its most rather than stopping there at once: metres on a face of usual size, and degrees. </summary>
    private const float SoftLips = 0.002f, SoftJaw = 1.5f;

    /// <summary> Over how many degrees short of its most the jaw counts more and more as opening no further (see <see cref="EnterState.MouthJawFull"/>). </summary>
    private const float JawFullFrom = 3f;

    /// <summary>
    /// On a face of usual size, in metres: how far the lower lip goes down round the plug before the plug's aim goes up
    /// instead (the rest of <see cref="LowerLipMost"/> is room for a plug swelling in its climax faster than the aim
    /// follows), and how far the aim goes up at the most.
    /// </summary>
    public const float LowerLipEasy = 0.006f, MouthLiftMost = 0.025f;

    /// <summary> How far clear of the plug's skin the lips keep, in metres on a face of usual size: the plug bends and turns a little more than the lips can tell. </summary>
    public const float MouthMargin = 0.002f;

    /// <summary> How long the plug's aim takes to go up and down again, and how quickly the measured miss is taken on, in seconds. </summary>
    private const float MouthLiftTime = 0.12f, MouthMissTime = 0.1f;

    /// <summary>
    /// The furthest the plug is taken to pass from where the way in has it, in metres: past that the measure is not
    /// trusted. All the way in, the plug passes the lips about as high as its base, while the way in drops with the
    /// jaw: some 4 cm apart on a face of usual size.
    /// </summary>
    private const float MouthMissMost = 0.06f;

    /// <summary> The furthest the spot plugs aim for is moved along the way in to keep it as deep as without the mouth face (see AsDeep), in metres. </summary>
    private const float AsDeepMost = 0.03f;

    // The face's bones as every face skeleton of the game names them; whichever a face has are used.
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

    /// <summary> A bone a face's mouth is made of: the jaw, a lip or the tongue. </summary>
    internal static bool IsMouthBone(string bone)
        => bone == "j_f_ago" || bone.Contains("lip", StringComparison.Ordinal) || bone.Contains("bero", StringComparison.Ordinal);

    // ---- each frame, once the plugs have said what they do ----

    /// <summary>
    /// The mouth face is on for this mouth: adult content and intimate mode's own switch, the body's own "Mouth face",
    /// and "Opens up" (a mouth that does not open up stays shut). A tongue in it only makes the jaw drop a little, as before.
    /// </summary>
    private bool GoesRound(SocketState socket)
        => socket.Setup.Template == PartTemplates.Mouth && MouthFaces && socket.Owner.Setup.MouthFace && !socket.Owner.NoAdult && OpensBySelf(socket) && !socket.Enter.Light;

    /// <summary>
    /// How far a mouth opens by itself with a plug in it (Settle), from how far it would (<paramref name="opened"/>): while
    /// its face goes round the plug, eased up from what it opens ahead of the tip over the first <see cref="MouthInFull"/>,
    /// so a tip resting right at the lips does not drop and raise the jaw over and over; otherwise as it would.
    /// </summary>
    private float MouthOpening(SocketState socket, float opened)
        => GoesRound(socket) ? Anticipation + (opened - Anticipation) * DeformMath.SmoothStep(0f, MouthInFull, socket.Enter.Depth) : opened;

    /// <summary> How much of the mouth face shows, how thick the plug is at the lips, and how far the cheeks draw in. Called from Settle. </summary>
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
        var allowed = GoesRound(socket);
        var on = ready && plug != null && allowed;
        var want = 0f;

        // Switched on with a plug already in, the goal would jump from nothing to all of it, and the face and the plug's
        // aim would start harder the higher the frame rate: the goal comes in smoothly instead. Switched on long before
        // a plug comes, as usual, this is 1 by then and changes nothing.
        if (dt > 0f && float.IsFinite(dt))
            e.MouthAllowed = Math.Clamp(e.MouthAllowed + (allowed ? dt : -dt) / MouthSwitchOn, 0f, 1f);

        if (on)
        {
            // Ahead of the tip a little, and all of it once the tip is in by MouthInFull: no step at the lips, so a
            // plug resting with its tip right there does not open and shut the mouth over and over.
            want = e.Depth > 0f
                ? MouthAhead + (1f - MouthAhead) * DeformMath.SmoothStep(0f, MouthInFull, e.Depth)
                : MouthAhead * (1f - DeformMath.SmoothStep(0f, AnticipateFrom, e.Gap));
            want *= e.Strength * DeformMath.SmoothStep(0f, 1f, e.MouthAllowed);

            // A plug in its climax: the lips go round its swelling as it comes, not a moment behind as an opening does
            // (Climax.cs, FollowPump), and widen quickly with it. Without a climax both are as ever.
            var swelling = e.PumpIn > 1f && e.GirthOwn > 0f;
            var girth = swelling ? Math.Clamp(e.GirthOwn * MathF.Max(e.PumpIn, e.PumpShown), 0.25f, 4f) : e.Girth;
            var wide = RadiusAtEntrance(plug!, e.Outside, girth) / ShaftRadiusUsual;
            if (float.IsFinite(wide))
                e.MouthWide = e.Mouth > 0f ? SpringTo(e.MouthWide, wide, ref e.MouthWideVelocity, dt, swelling && wide > e.MouthWide ? MouthSwells : MouthWideTime) : wide;
        }

        e.Mouth = DeformMath.Ease(e.Mouth, want, ref e.MouthVelocity, dt, want > e.Mouth ? MouthRise : MouthFall);

        // How deep the plug is, for the jaw's last few degrees, eased; and with how much it still goes where it aims for,
        // kept once it is out. Pulled out fast, the tip may be in and out of the lips on turns for a few frames.
        e.MouthDeep = Math.Clamp(SpringTo(e.MouthDeep, plug != null ? Math.Clamp(e.Full, 0f, 1f) : e.MouthDeep, ref e.MouthDeepVelocity, dt, DeepTime), 0f, 1f);
        (e.MouthDt, e.MouthFollowsDone) = (dt, false);

        // A chosen face has the eyes and brows; with none chosen they are the mouth face's. Nothing to hand over while it does not show.
        var eyes = Expressions.Find(owner.Setup.Expression) == null ? 1f : 0f;
        if (e.Mouth > 0f)
            e.EyesShare = DeformMath.Ease(e.EyesShare, eyes, ref e.EyesShareVelocity, dt, EyesHandOver);
        else
            (e.EyesShare, e.EyesShareVelocity) = (eyes, 0f);

        // Drawing back: how fast it comes out, from frame to frame, for the same plug only.
        var shown = e.Depth * e.Strength;
        if (!ReferenceEquals(plug, e.MouthPlug))
            (e.MouthLastDepth, e.MouthPlug) = (-1f, plug);
        if (on && e.Depth > 0f && e.MouthLastDepth >= 0f && dt > 0f)
            e.DrawBack += ((e.MouthLastDepth - shown) / dt - e.DrawBack) * (1f - MathF.Exp(-dt / 0.08f));
        else
            e.DrawBack *= MathF.Exp(-dt / 0.1f);
        e.MouthLastDepth = on && e.Depth > 0f ? shown : -1f;

        var hollow = on && e.Depth > 0f ? DeformMath.SmoothStep(DrawBackFrom, DrawBackFull, e.DrawBack) * e.Strength : 0f;
        e.Hollow = DeformMath.Ease(e.Hollow, hollow, ref e.HollowVelocity, dt, hollow > e.Hollow ? HollowRise : HollowFall);

        // Where the plug really passed the lips this frame, against where they took it to be: the next frame goes by it.
        // Also while the mouth face lets go, so it goes on round the plug where it is. Nothing measured, it stays as it was.
        var (miss, slopeMiss) = (e.MouthMiss, e.MouthSlopeMiss);
        if (e.MouthGuessed && e.Depth > 0f && plug is { Solved: true } && !e.Light && owner.Editor is { Ready: true } editor
            && ChainCrosses(plug, editor, e.MouthFrame.Front, e.MouthLipsAt, out var at, out var along))
        {
            var off = at - e.MouthGuess;
            miss = e.MouthMiss + new Vector2(Vector3.Dot(off, e.MouthFrame.Side), Vector3.Dot(off, e.MouthFrame.Up));
            if (!(miss.Length() <= MouthMissMost))
                miss = float.IsFinite(miss.X + miss.Y) ? miss * (MouthMissMost / miss.Length()) : Vector2.Zero;
            slopeMiss = Math.Clamp(e.MouthSlopeMiss + Vector3.Dot(along, e.MouthFrame.Up) - e.MouthSlope, -0.8f, 0.8f);
        }

        e.MouthGuessed = false;
        e.MouthMiss = new Vector2(
            SpringTo(e.MouthMiss.X, miss.X, ref e.MouthMissVelocity.X, dt, MouthMissTime),
            SpringTo(e.MouthMiss.Y, miss.Y, ref e.MouthMissVelocity.Y, dt, MouthMissTime));
        e.MouthSlopeMiss = SpringTo(e.MouthSlopeMiss, slopeMiss, ref e.MouthSlopeMissVelocity, dt, MouthMissTime);

        // The plug's aim goes up as far as the lips last asked, eased; it is only lifted as far as the mouth face shows
        // (see Aim), so it comes down with the mouth face as that lets go.
        e.MouthLift = MathF.Max(0f, SpringTo(e.MouthLift, e.Mouth > 0f ? e.MouthLiftWant : 0f, ref e.MouthLiftVelocity, dt, MouthLiftTime));
        if (e.Mouth <= 0f)
            ForgetLift(e);
        else if (MouthShows(socket) <= 1e-4f)
            e.MouthAim = Vector3.Zero;

        if (e.Mouth <= 0f && e.MouthNoted)
        {
            e.MouthNoted = false;
            Note?.Invoke($"{owner.Label} \"{socket.Setup.Name}\": the mouth face has gone again");
        }
    }

    /// <summary>
    /// Toward a goal that keeps moving, as a critically damped spring: about 95 % of the way after <paramref name="time"/>
    /// seconds. Unlike DeformMath.Ease it never stops dead on the goal, which would be a jerk each time the goal comes
    /// within half a thousandth or turns back, as a swelling plug's thickness does at the top of each pulse.
    /// </summary>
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
        (e.MouthLift, e.MouthLiftVelocity, e.MouthLiftWant, e.MouthAim, e.MouthGuessed) = (0f, 0f, 0f, Vector3.Zero, false);
        (e.MouthFollows, e.MouthFollowsVelocity, e.MouthFollowsWant, e.MouthDeep, e.MouthDeepVelocity) = (1f, 0f, 1f, 0f, 0f);
        (e.MouthMiss, e.MouthMissVelocity, e.MouthSlopeMiss, e.MouthSlopeMissVelocity, e.MouthSlope) = (Vector2.Zero, Vector2.Zero, 0f, 0f, 0f);
    }

    /// <summary> Half the length of the plug's line round the lips that tells which way it goes there, in metres: longer than a bend of its chain is sharp. </summary>
    private const float SlopeAlong = 0.015f;

    /// <summary>
    /// Where a plug's chain as it is bent now first crosses a plane of a body (all in that body's model space), from its
    /// base on, and which way it goes there: from a little before to a little after along the chain, so that way does not
    /// jump as the crossing moves from one bone of the chain to the next. False where it does not cross.
    /// </summary>
    private static bool ChainCrosses(PlugState plug, PoseEditor editor, Vector3 normal, float plane, out Vector3 at, out Vector3 along)
    {
        (at, along) = (default, default);
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        if (n < 1)
            return false;

        Span<Vector3> points = stackalloc Vector3[n + 1];
        Span<float> from = stackalloc float[n + 1];
        for (var i = 0; i <= n; i++)
        {
            points[i] = editor.ToModel(plug.ChainWorld[i]);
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

    /// <summary>
    /// How thick a plug is where it passes the entrance, as a radius in metres: as its skin was measured round the bones
    /// there (see SurfaceMeasure.Shaft), or as an unmeasured one is taken to be (as in Stroke.cs); times its girth there.
    /// </summary>
    /// <param name="outside"> How much of it is outside, from its base to the entrance along the way it goes, in metres. </param>
    internal static float RadiusAtEntrance(PlugState plug, float outside, float girth)
    {
        var owner = plug.Owner;
        var world = owner.Editor?.WorldPerModel ?? 1f;
        var n = Math.Min(plug.Count, plug.ChainWorld.Length - 1);
        var length = 0f;
        for (var i = 0; i < n; i++)
            length += Vector3.Distance(plug.ChainWorld[i], plug.ChainWorld[i + 1]);

        var usual = MathF.Max(ShaftRadiusUsual * world, ShaftRadiusShare * length);
        var surface = owner.Surface;
        float At(int i)
        {
            var name = plug.Names.Length == 0 ? string.Empty : plug.Names[Math.Min(i, plug.Names.Length - 1)];
            return surface != null && name.Length > 0 && surface.TryShaft(name, out var round) ? round * world : usual;
        }

        // Along the chain as it is bent now, to where the entrance is.
        var radius = At(0);
        var from = 0f;
        for (var i = 0; i < n; i++)
        {
            var piece = Vector3.Distance(plug.ChainWorld[i], plug.ChainWorld[i + 1]);
            if (from + piece >= outside || i == n - 1)
            {
                var share = piece > 1e-6f ? Math.Clamp((outside - from) / piece, 0f, 1f) : 0f;
                radius = At(i) + (At(i + 1) - At(i)) * share;
                break;
            }

            from += piece;
        }

        return Math.Clamp(radius * Math.Clamp(girth, 0.25f, 4f), 0.004f, 0.1f);
    }

    // ---- writing ----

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

    /// <summary> How high the plug's skin is at the top of a circle of radius 1 that a lip <paramref name="x"/> to the side of its middle meets: 1 in the middle, 0 from <paramref name="half"/> on. </summary>
    private static float Arc(float x, float half) => half > 1e-6f ? MathF.Sqrt(MathF.Max(0f, 1f - x * x / (half * half))) : 0f;

    /// <summary>
    /// Where the middle of the plug passes the lips: from the entrance (as the socket has it, with its offset, lifted by
    /// <paramref name="aim"/>) out along the way in, to as far forward as the lips are; and as far off that as the plug
    /// was measured to pass (<paramref name="miss"/>). False when the socket is not found. The entrance and the way in
    /// are as the socket has them, without the lift.
    /// </summary>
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

    /// <summary>
    /// How much taller than it is thick a plug is where it passes the lips at a slant: 1 straight in, more the steeper
    /// it goes up or down (<paramref name="slope"/>, the share of its line that goes up), at most twice.
    /// </summary>
    private static float Stretch(float slope) => 1f / MathF.Sqrt(MathF.Max(0.25f, 1f - slope * slope));

    /// <summary>
    /// How far the plug's aim is moved (as far as the mouth face shows, <paramref name="level"/>), in model space: square
    /// to the plug's line where it passes the lips (as slanted as it was last taken to be), so the plug passes the lips
    /// <see cref="EnterState.MouthLift"/> higher without coming any further out of the mouth.
    /// </summary>
    private static Vector3 Aim(EnterState e, in BodyFrame face, float level)
    {
        var lift = e.MouthLift * Math.Clamp(level, 0f, 1f);
        if (lift <= 0f)
            return Vector3.Zero;

        // A line going up by s for each length passes a plane facing the front higher by 1 / sqrt(1 - s^2) for each length it moves square to itself.
        var s = Math.Clamp(e.MouthSlope, -0.8f, 0.8f);
        var c = MathF.Sqrt(1f - s * s);
        return (face.Front * s + face.Up * c) * (lift * c);
    }

    /// <summary>
    /// How far along the way in to move the spot plugs aim for, in model space, so that it lies as far behind the lips
    /// along the plug's line as it would with the jaw opened only as far as it opens by itself and the aim not lifted.
    /// A jaw opened wider takes the tip of the tongue back with it; without this a plug as far past the lips would count
    /// as less far in (for intimate mode, the bulge and the reactions), and the mouth face would change how far in it
    /// counts. Moved along the way in, the plug still passes the lips where it did.
    /// </summary>
    /// <param name="lips"> How far forward the lips are (see <see cref="LipsAt"/>); NaN for a face without them, which goes by the way in alone. </param>
    /// <param name="aim"> How far the aim is lifted (see <see cref="Aim"/>). </param>
    /// <param name="beyond"> How much further than it opens by itself the mouth face turned the jaw, in radians. </param>
    private static Vector3 AsDeep(SocketState socket, PoseEditor editor, in BodyFrame face, float lips, Vector3 aim, BoneRef jaw, Vector3 pivot, float beyond)
    {
        if (!socket.Bone.Valid || !editor.TryGet(socket.Bone, out var bone))
            return Vector3.Zero;

        // The way in as the socket reads it (LinkEngine.ReadSocket): from its bone toward the one it hangs on.
        var parent = editor.ParentOf(socket.Bone);
        if (!parent.Valid || !editor.TryGet(parent, out var up) || (up.Pos - bone.Pos).LengthSquared() <= 1e-10f)
            return Vector3.Zero;

        // Where the spot and the way in would be with the jaw turned back by what the mouth face added.
        var inward = Vector3.Normalize(up.Pos - bone.Pos);
        var offset = socket.Setup.Offset;
        var entrance = offset == Vector3.Zero ? bone.Pos : bone.Pos + Vector3.Transform(offset, bone.Rot);
        var (plain, plainInward) = (entrance, inward);
        if (jaw.Valid && beyond != 0f && socket.Bone.Partial == jaw.Partial && editor.IsDescendant(jaw.Partial, socket.Bone.Index, jaw.Index))
        {
            var back = Quaternion.CreateFromAxisAngle(face.Side, -beyond);
            (plain, plainInward) = (Vector3.Transform(entrance - pivot, back) + pivot, Vector3.Transform(inward, back));
        }

        // How much further behind the lips the spot is along its line than the plain one along its own, and how much
        // further the plug has to come to pass the lips where the lifted line does than where the plain one does;
        // without lips, how much deeper along the way in.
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

    /// <summary>
    /// How much the plug still goes where it aims for where it passes the lips, 0 to 1: all of it while its base is well
    /// in front of the lips, so it has the length to bend toward the spot it aims for; none once its base is up at
    /// them, where it passes the lips as high as its base whatever the jaw and the aim do. Eased a little; with no plug
    /// it stays as it last was, so the jaw closes from there.
    /// </summary>
    private static float Follows(EnterState e, in BodyFrame face, float lips, float scale)
    {
        if (e.Plug == null || e.MouthFollowsDone)
            return e.MouthFollows;

        // Eased once a frame, the first time it is asked for.
        e.MouthFollowsWant = DeformMath.SmoothStep(FollowsFrom * scale, FollowsFull * scale, Vector3.Dot(e.BaseModel, face.Front) - lips);
        e.MouthFollows = Math.Clamp(SpringTo(e.MouthFollows, e.MouthFollowsWant, ref e.MouthFollowsVelocity, e.MouthDt, FollowsTime), 0f, 1f);
        e.MouthFollowsDone = true;
        return e.MouthFollows;
    }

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

    /// <summary>
    /// How far the jaw opens with the mouth face at full, in radians: so far that the upper lip with the furthest to go
    /// goes up only a share of the way to the top of the plug, at least <see cref="MouthJawLeast"/> of what a plug that thick opens it
    /// by itself, at the most <see cref="MouthJawMost"/>; a little more all the way in. A face without an upper lip, or a
    /// mouth that does not hang on the jaw, opens by that least.
    /// </summary>
    private static float MouthJaw(SocketState socket, PoseEditor editor, in BodyFrame face, BoneRef jaw, Vector3 pivot)
    {
        var e = socket.Enter;
        const float rad = DeformMath.RadiansPerDegree;
        var scale = FaceScale(editor);
        var r = MouthRadius(e, editor);
        var least = JawMost * rad * MouthJawLeast * Math.Clamp(r / (ShaftRadiusUsual * scale), 0.6f, 1.5f);
        var deep = MouthJawDeep * rad * e.MouthDeep;
        var most = MouthJawMost * rad;

        // Opening it further makes no room unless the mouth hangs on the jaw; with no upper lip there is nothing to make room for.
        e.MouthJawFull = 1f;
        var (aim, miss) = (Aim(e, face, MouthShows(socket)), Miss(e, face));
        if (!LipsAt(editor, face, out var lips) || !PlugAtLips(socket, editor, face, lips, aim, miss, out var entrance, out var inward, out var middle)
            || !socket.Bone.Valid || socket.Bone.Partial != jaw.Partial || !editor.IsDescendant(jaw.Partial, socket.Bone.Index, jaw.Index))
            return least + deep;

        // Each upper lip bone, as high as it is and as high as the plug's skin is where it meets it: the one that has the
        // furthest to go counts, so the lips at the sides clear the plug as well as the middle.
        Span<(float Y, float Top)> uppers = stackalloc (float, float)[UpperLips.Length];
        var count = 0;
        foreach (var name in UpperLips)
        {
            if (!BodyFrame.At(editor, name, out var at))
                continue;

            var x = Vector3.Dot(at - middle, face.Side);
            uppers[count++] = (Vector3.Dot(at, face.Up), Arc(x, r + MouthRoom * scale) * r + UpperLipHalf * scale + MouthMargin * scale);
        }

        if (count == 0)
        {
            e.MouthJawFull = 0f;
            return least + deep;
        }

        var frame = face;
        // As tall as the plug was last taken to be where it passes the lips, whatever the angle tried: a plug coming up
        // steeply would otherwise seem to grow taller as the jaw opens, and the jaw would swing between two angles.
        var stretch = Stretch(e.MouthSlope);
        var soft = SoftLips * scale;
        float Need(float angle, ReadOnlySpan<(float Y, float Top)> lipsUp)
        {
            var turn = Quaternion.CreateFromAxisAngle(frame.Side, angle);
            var way = Vector3.Transform(inward, turn);
            var height = Vector3.Dot(AtLips(Vector3.Transform(entrance - pivot, turn) + pivot + aim, way, frame, lips) + miss, frame.Up);
            var furthest = float.MinValue;
            foreach (var (y, top) in lipsUp)
                furthest = Furthest(furthest, height + top * stretch - y, soft);
            return furthest;
        }

        var found = uppers[..count];
        var need = Need(0f, found);
        var fit = 0f;
        if (need > 0f)
        {
            // Looked for a little past the most, and bent into the most smoothly: stopped there at once, the jaw would
            // change speed with a jerk as the plug comes to need more than it opens, or less again.
            var top = most + SoftJaw * rad;
            var goal = MathF.Min(UpperLipShare * need, 0.75f * UpperLipMost * scale);
            if (Need(top, found) > goal)
            {
                fit = top;
            }
            else
            {
                // The upper lip has less to go the further the jaw drops: halved down to the angle where it is just so much.
                var (low, high) = (0f, top);
                for (var k = 0; k < 14; k++)
                {
                    var half = 0.5f * (low + high);
                    if (Need(half, found) > goal)
                        low = half;
                    else
                        high = half;
                }

                fit = high;
            }

            fit = most - Ramp(most - fit, SoftJaw * rad);
        }

        // A plug whose base is up at the lips no longer goes where it aims for: opening the jaw makes it no room then.
        var follows = Follows(e, face, lips, scale);
        e.MouthJawFull = MathF.Max(DeformMath.SmoothStep(most - JawFullFrom * rad, most, fit), 1f - follows);
        if (fit > least)
            fit = least + (fit - least) * follows;

        var angle = least + Ramp(fit - least, SoftJaw * rad) + deep;
        return float.IsFinite(angle) ? Math.Clamp(angle, 0f, most + deep) : least + deep;
    }

    /// <summary>
    /// After the jaw: the lips go round the plug where it passes them, the corners out, the cheeks in as it draws back,
    /// and the eyes and brows as far as no other face has them. All as far as the mouth face shows (<paramref name="level"/>).
    /// A face without some of these bones simply has none of that. True when anything moved.
    /// </summary>
    /// <param name="jaw"> The jaw, none for a face without one; where it turned about, and by how much just now. </param>
    /// <param name="beyond"> How much further than it opens by itself the mouth face turned the jaw just now, in radians. </param>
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

        // How far the lips need to go to clear the plug, as it passes them with its aim lifted as far as it is: the
        // most for any upper and any lower lip bone. With no jaw, opening further can make no room.
        float upNeed = float.MinValue, downNeed = float.MinValue;
        if (!jaw.Valid)
            e.MouthJawFull = 1f;
        e.MouthLiftWant = 0f;

        var aim = Aim(e, face, level);
        var hasLips = LipsAt(editor, face, out var lips);
        e.MouthAim = aim + AsDeep(socket, editor, face, hasLips ? lips : float.NaN, aim, jaw, pivot, beyond);
        if (hasLips && PlugAtLips(socket, editor, face, lips, aim, Miss(e, face), out _, out var inward, out var middle))
        {
            e.MouthSlope = Vector3.Dot(inward, face.Up) + e.MouthSlopeMiss;
            (e.MouthFrame, e.MouthLipsAt, e.MouthGuess, e.MouthGuessed) = (face, lips, middle, true);
            var height = Vector3.Dot(middle, face.Up);
            var stretch = Stretch(e.MouthSlope);
            foreach (var upper in (ReadOnlySpan<bool>)[true, false])
            {
                foreach (var name in upper ? UpperLips : LowerLips)
                {
                    var bone = editor.Find(name);
                    if (!bone.Valid || !editor.TryGet(bone, out var now) || count >= MouthBones)
                        continue;

                    // A lower lip that does not hang on the jaw goes with it all the same, as on the faces where it does.
                    var carried = Vector3.Zero;
                    if (!upper && jaw.Valid && (bone.Partial != jaw.Partial || !editor.IsDescendant(bone.Partial, bone.Index, jaw.Index)))
                        carried = Vector3.Transform(now.Pos - pivot, turn) + pivot - now.Pos;

                    // Out to the plug's skin above or below it, as round as the plug is where this bone meets it; the upper lip
                    // curls up a little more in the middle however much room the jaw made.
                    var at = now.Pos + carried;
                    var arc = Arc(Vector3.Dot(at - middle, face.Side), half);
                    var y = Vector3.Dot(at, face.Up);
                    var soft = SoftLips * scale;
                    var need = upper
                        ? height + (arc * r + (UpperLipHalf + MouthMargin) * scale) * stretch - y
                        : y - (height - (arc * r + (LowerLipHalf + MouthMargin) * scale) * stretch);
                    if (upper)
                        upNeed = Furthest(upNeed, need, soft);
                    else
                        downNeed = Furthest(downNeed, need, soft);

                    var by = upper
                        ? Soft(Ramp(need, soft) + UpperLipCurl * arc * r / ShaftRadiusUsual, UpperLipMost * scale, soft)
                        : -Soft(need, LowerLipMost * scale, soft);
                    var move = (carried + face.Up * by + face.Front * (LipsForward * scale * arc)) * level;
                    if (move.LengthSquared() < 1e-14f || !float.IsFinite(move.X + move.Y + move.Z))
                        continue;

                    (bones[count], moves[count]) = (bone, move);
                    count++;
                    lipsMoved++;
                }
            }

            for (var i = 0; i < Corners.Length; i++)
            {
                var bone = editor.Find(Corners[i]);
                if (!bone.Valid || !editor.TryGet(bone, out var now) || count >= MouthBones)
                    continue;

                // Stretched a little by any plug, more by a thicker one, and out past its side where it is wider than the mouth;
                // and down part of the way to the plug's middle, so the mouth goes round it.
                var sign = i == 0 ? 1f : -1f;
                var x = MathF.Abs(Vector3.Dot(now.Pos - middle, face.Side));
                var out1 = Soft(CornerStretch * r / ShaftRadiusUsual + Ramp(half + UpperLipHalf * scale - x, SoftLips * scale), CornerMost * scale, SoftLips * scale);
                var down = Soft(CornersDown * Vector3.Dot(now.Pos - middle, face.Up), CornerMost * scale, SoftLips * scale);
                (bones[count], moves[count]) = (bone, (face.Side * (sign * out1) - face.Up * down - face.Front * (CornersBack * scale)) * level);
                count++;
                cornersMoved++;
            }

            // Nor does lifting its aim move it then: the lift stays as it was, for when the plug draws back and goes by it again.
            var follows = Follows(e, face, lips, scale);
            e.MouthLiftWant = follows * LiftWant(e, e.MouthLift * Math.Clamp(level, 0f, 1f), upNeed, downNeed, scale) + (1f - follows) * e.MouthLift;
        }

        // The cheeks draw in a little as the plug draws back.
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

        // The eyes and brows, only while no face is chosen, and as far as the climax face leaves them.
        var eyes = level * (0.6f + 0.4f * e.MouthDeep) * Moving(e.Motion) * e.EyesShare * (1f - Math.Clamp(member.React.Peak, 0f, 1f));
        if (eyes > 1e-4f)
            moved |= WriteExpression(editor, face, MouthEyes, eyes, 1f);

        if (!e.MouthNoted && e.Mouth > 0.05f)
        {
            e.MouthNoted = true;
            Note?.Invoke($"{member.Label} \"{socket.Setup.Name}\": the mouth goes round the plug, {2f * r * editor.WorldPerModel * 100f:F1} cm across: "
                         + (lipsMoved > 0 ? $"{lipsMoved} lip bones, {cornersMoved} corners" : "no lip bones on this face, only the jaw")
                         + (editor.Find(MouthEyes.Moves[0].Bone.Replace("{s}", "l", StringComparison.Ordinal)).Valid ? ", eyes and brows" : string.Empty));
        }

        return moved;
    }

    /// <summary>
    /// How far the plug's aim is to go up, in metres on this body. The plug aims for the tip of the tongue, which hangs on
    /// the jaw low in the mouth as the lower lip does, so opening the jaw makes room only above the plug: the lower lip
    /// goes down round it as far as it easily can (<see cref="LowerLipEasy"/>), and past that the aim goes up instead,
    /// where the jaw makes room. Once the jaw can open no further, only as far as the upper lip still has room; with too
    /// little room for both, as far as has the two lips short by as much.
    /// </summary>
    /// <param name="lifted"> How much higher the plug passes the lips now for its lifted aim. </param>
    /// <param name="up"> How far the upper lip has to go up to clear the plug as its aim is lifted now; float.MinValue for a face without one. </param>
    /// <param name="down"> How far the lower lip has to go down, the same way. </param>
    private static float LiftWant(EnterState e, float lifted, float up, float down, float scale)
    {
        if (down == float.MinValue)
            return 0f;

        // As the two would need with the aim not lifted at all. Every limit bends in smoothly, so the aim never jerks.
        var soft = SoftLips * scale;
        var (down0, up0) = (down + lifted, up == float.MinValue ? float.MinValue : up - lifted);
        var want = Ramp(down0 - LowerLipEasy * scale, soft);
        if (e.MouthJawFull > 0f && up0 != float.MinValue)
        {
            var room = UpperLipMost * scale - up0;
            var even = 0.5f * (down0 - LowerLipMost * scale + UpperLipMost * scale - up0);
            var allowed = room + Ramp(even - room, soft);
            want -= Ramp(want - allowed, soft) * e.MouthJawFull;
        }

        return float.IsFinite(want) ? Soft(want, MouthLiftMost * scale, soft) : 0f;
    }

    /// <summary>
    /// Moves face bones by so much each, with what hangs on them: a bone below another of them first gets as far as that
    /// one moved it, then only the rest, so nothing is moved twice. Every move is along, never a turn.
    /// </summary>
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

        // The ones nothing else here hangs over go first, then those below one of them, and so on.
        var moved = false;
        for (var depth = 0; depth < n; depth++)
        {
            for (var i = 0; i < n; i++)
            {
                if (above[i] != depth)
                    continue;

                // As far as the nearest of them it hangs below has gone already.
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
