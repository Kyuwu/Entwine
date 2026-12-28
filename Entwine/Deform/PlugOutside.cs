using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Where the cum of a pull-out is aimed: straight ahead, or at a place on the other body. </summary>
internal enum FinishAim : byte
{
    /// <summary> Straight ahead, the way the tip points. </summary>
    Auto = 0,
    Face = 1,
    Chest = 2,
    Belly = 3,
    Back = 4,
}

internal sealed partial class Member
{
    /// <summary> The body whose sockets this body's penis stays out of: the menu's Outside, or a pull-out at the climax. </summary>
    public Member? KeepOut;

    /// <summary> Where its cum is aimed while it is kept out. </summary>
    public FinishAim KeepOutAim;
}

internal sealed partial class PlugState
{
    /// <summary> The socket it lies beside this step, kept out of it; null when nothing it is kept out of is in reach. </summary>
    public SocketState? OutOf;

    /// <summary> The socket it lay beside last, for as long as any of that still shows. </summary>
    public SocketState? OutLast;

    /// <summary> How strongly it is drawn to the socket it lies beside, 0 to 1, as the socket itself would draw it in. </summary>
    public float OutEngage;

    /// <summary> How much of the lie along the body shows, 0 to 1. </summary>
    public float OutWeight, OutWeightVelocity;
    public bool OutSolved;

    /// <summary> Which side of the body it lies over: 1 the front, -1 the back; 0 while it lies on none. </summary>
    public int OutSide;

    /// <summary> Beside a mouth: which cheek it goes by, 1 the left, -1 the right, 0 not yet taken. Kept while it stays out. </summary>
    public int OutCheek;

    /// <summary> How long the other body has stood clearly on the side it does not lie over, and how long one of the two has not been drawn, in seconds. </summary>
    public float OutSideOff, OutAwayFor;

    /// <summary> How much of it lies along the body past where it meets it, in metres; and how fast that goes up and down as it rubs there, eased, in metres a second. </summary>
    public float OutAlong, OutRub;

    /// <summary> How far along its line it meets the body, in its own body's lengths: eased, so it slides and never jumps. </summary>
    public float OutJoin, OutJoinVelocity;

    /// <summary> Where it would meet the body as the two stand this step; below 0 while it lies on nothing. </summary>
    public float OutJoinWant = -1f;

    /// <summary> Where its bones (and the end past the last) are laid along the line, in its own body's space. </summary>
    public readonly Vector3[] OutLaid = new Vector3[PlugSolver.MaxBones + 1];

    /// <summary> How much of it lies on the line (beside a mouth: how much of it is past the mouth), in its own body's lengths. </summary>
    public float OutLies;

    /// <summary> The line it lies along, from beside the opening on over the body, in its own body's space; and how many points it has. </summary>
    public readonly Vector3[] OutLine = new Vector3[LinkEngine.OutLineMost];
    public int OutLineCount;

    /// <summary> At each point of that line, the way out of the body: a unit, in the same space. </summary>
    public readonly Vector3[] OutWay = new Vector3[LinkEngine.OutLineMost];

    /// <summary> That line put on the body's real skin: places a fixed step apart along it, each moved along the way out. </summary>
    public readonly Vector3[] OutSkin = new Vector3[LinkEngine.OutSkinMost];
    public int OutSkinCount;

    /// <summary> How far each of those places is moved along the way out, in metres, eased over time. </summary>
    public readonly float[] OutLift = new float[LinkEngine.OutSkinMost], OutLiftVelocity = new float[LinkEngine.OutSkinMost];

    /// <summary> Its bones as the lie has them: laid along the line, on the body's real skin where that is known. </summary>
    public readonly Xform[] OutBones = new Xform[PlugSolver.MaxBones];

    /// <summary> True while the lie goes by the body's real skin, false while by its bones alone. </summary>
    public bool OutOnSkin;

    /// <summary> True while it stays straight out of the body, laid straight from its root and turned there as a whole (beside a mouth), rather than lying
    /// along the line. </summary>
    public bool OutStraight;

    /// <summary> How far it is turned at its root to stay out, in radians, eased: up at once, down slowly, so it holds still through the strokes; and for how
    /// long it could have been turned clearly less, in seconds. </summary>
    public float OutSwing, OutSwingVelocity, OutSwingHeld;

    /// <summary> The way it points then, in its own body's space: kept, so it holds as it was while the other body is not drawn. </summary>
    public Vector3 OutGoes;

    /// <summary> True while it rests before a body's opening: as the animation has it, turned at its root as a whole only as far as keeps it out of that body's real
    /// skin (<see cref="LinkEngine.RestBefore"/>). Neither laid along the body nor bent. </summary>
    public bool OutRests;

    /// <summary> Resting so and turned by the way the other's skin faces where it is in its way: that way, in the other body's own space; nothing while it is not. </summary>
    public Vector3 OutTurnWay;

    /// <summary> Resting so: which of the ways it may turn was taken, from 1; 0 while none is. And for how long the other body's skin has not been read while it rests, in seconds. </summary>
    public int OutTurnPick;
    public float OutRestBlind;
}

internal sealed partial class EnterState
{
    /// <summary> The plug kept out of this socket that lies beside it this step. </summary>
    public PlugState? Beside;
}

internal sealed partial class LinkEngine
{
    /// <summary> How many points there is room for in the line a plug lies along: seven at the most are laid out over the body, twelve once their corners are rounded. </summary>
    public const int OutLineMost = 16;

    /// <summary> How far a shaft's skin stays off the body's own where it lies on it, in metres on a body of usual size. </summary>
    private const float OutGap = 0.003f;

    /// <summary> How long a plug takes to come to lie along a body, and to leave it again, in seconds. </summary>
    public const float OutEase = 0.3f;

    /// <summary> How many places of the line are put on the real skin at the most, and how far apart they are, in the plug's own body's lengths. </summary>
    public const int OutSkinMost = 36;
    private const float OutSkinStep = 0.0125f;

    /// <summary> How far past a plug's own reach the line is still measured, in its own body's lengths. </summary>
    private const float OutSkinPast = 0.03f;

    /// <summary> How far the line is drawn down onto real skin it would hover over, and pushed out of skin it would be under, at the most, in metres on a body of usual size. </summary>
    private const float OutPull = 0.15f, OutPush = 0.08f;

    /// <summary> How long a place on the line takes to settle down onto the real skin, and to come out of skin it would be under, in seconds:
    /// long enough that nothing jumps. </summary>
    private const float OutSettle = 0.07f, OutRise = 0.035f;

    /// <summary> How long the place where a plug meets the body takes to follow, in seconds: it keeps up with a stroke and never jumps. </summary>
    private const float OutJoinEase = 0.08f;

    /// <summary> What a place to meet the body costs: a turn at the plug's root, a turn onto the line (both by the square of the angle), and how
    /// far off it is, by the square of its share of the plug's length. Another place has to cost this much less to be gone over to. </summary>
    private const float JoinAtRoot = 0.5f, JoinOnLine = 1.5f, JoinFar = 6f, JoinMuchBetter = 0.6f;

    /// <summary> A plug never turns back on itself at its root: past this angle there, in radians, a place costs this much more by the square of the rest. </summary>
    private const float JoinBackFrom = 1.75f, JoinBack = 20f;

    /// <summary> Nor does it lie along a body the wrong way round: where the line runs back against the way the plug points, a place costs this much
    /// more, by the square of how much against it. </summary>
    private const float JoinAgainst = 8f;

    /// <summary> How many places along the line are weighed. </summary>
    private const int JoinPlaces = 48;

    /// <summary> A shaft is stiff: how much further in the line may lie from one place to the next, as a share of the way between them.
    /// A dip in the skin steeper than that it bridges. </summary>
    private const float OutKink = 0.6f;

    /// <summary> How much further off the skin than it lies on it a shaft may stand where it bridges a dip, in metres on a body of usual size: no more air than
    /// that shows under it (between a bend and the buttocks). </summary>
    private const float OutBridge = 0.015f;

    /// <summary> The step in which the real skin was last taken anew for a plug lying outside. </summary>
    private long outSkinStep = -1;

    /// <summary> How strongly a plug has to lie along a body to count as with it for intimate mode: as a plug in a socket. </summary>
    public const float OutCounts = 0.5f;

    /// <summary> Where the skin of the trunk is from its bones, in metres on a body of usual size: as the ready-made places have it. </summary>
    private const float MonsDown = 0.125f, MonsOut = 0.075f, BellyDown = 0.04f, CleftDown = 0.09f, CleftOut = 0.085f, SacrumOut = 0.1f;

    /// <summary> True for a socket of the body this plug is kept out of. A tongue is kept out of nothing. </summary>
    private static bool KeptOutOf(PlugState plug, SocketState socket)
        => plug.Owner.KeepOut is { } kept && ReferenceEquals(socket.Owner, kept) && !IsTongue(plug);

    /// <summary> The ready-made part a socket is, or failing that the one its bone says. </summary>
    private static string TemplateOf(SocketState socket)
        => socket.Setup.Template is { Length: > 0 } made ? made : PartTemplates.Infer(socket.Setup);

    /// <summary> The plug of a body that lies along another, kept out of it, as intimate mode counts it; null for none. </summary>
    public static PlugState? OutsideOf(Member body)
    {
        foreach (var plug in body.Plugs)
        {
            if (plug.OutOf != null && plug.OutSolved && plug.OutWeight >= OutCounts)
                return plug;
        }

        return null;
    }

    /// <summary> A plug kept out of a body lies along it: from beside the opening over its front or back, as far as the animation has it reach.
    /// Beside a mouth it stays straight instead, turned at its root past a cheek. </summary>
    private void StepOutside(PlugState plug, ReadOnlySpan<Xform> rest, PlugSettings settings, float blendTime, float dt)
    {
        var socket = plug.OutOf ?? (plug.OutWeight > 0f ? plug.OutLast : null);
        var (solved, onSkin, straight, rests) = (false, false, false, false);
        var tip = MathF.Max(settings.TipLength, 0f);
        if (socket is { Found: true, Owner: { Ready: true, Editor: { } body } } && plug.Owner.Editor is { } editor && plug.Found && rest.Length >= 2)
        {
            var facing = SideDot(plug.Owner, body);
            if (plug.OutSide == 0)
                plug.OutSide = facing >= 0f ? 1 : -1;

            // The two have changed sides for good (front to back): the lie fades out here and is taken anew over the other side.
            var across = TemplateOf(socket) != PartTemplates.Mouth && facing * plug.OutSide < -OutSideMargin;
            // Once the fade has begun it runs to the end; a frame back inside the margin only slows a count that has not.
            plug.OutSideOff = across || plug.OutSideOff >= OutSideAfter ? plug.OutSideOff + dt : MathF.Max(plug.OutSideOff - dt, 0f);

            // A bone is as thick as the two smaller of its three scales say (the third is its length); the shaft as its thickest bone.
            var thick = 0f;
            foreach (var bone in rest)
            {
                var (x, y, z) = (MathF.Abs(bone.Scale.X), MathF.Abs(bone.Scale.Y), MathF.Abs(bone.Scale.Z));
                thick = MathF.Max(thick, MathF.Max(MathF.Min(x, y), MathF.Min(MathF.Max(x, y), z)));
            }

            var anew = !ReferenceEquals(socket, plug.OutLast);
            straight = StaysStraight(socket);
            // Where the body's real skin is known it rests before the opening, as the animation has it. Along the body it is laid only by the bones, where it is not.
            rests = !straight && RestBefore(plug, socket, body, editor, rest, tip, thick, anew || !plug.OutRests, dt);
            var count = straight || rests ? 0 : OutsideLine(plug, socket, body, editor, plug.OutSide, plug.OutLine, plug.OutWay);
            plug.OutLineCount = count;
            if (straight)
                solved = StandOut(plug, socket, body, editor, rest, tip, thick, anew || !plug.OutStraight, dt, out onSkin);
            else if (rests)
                (solved, onSkin) = (true, true);
            else if (count >= 2)
            {
                var reach = Vector3.Distance(rest[^1].Pos, rest[^2].Pos) * tip;
                for (var i = 0; i + 1 < rest.Length; i++)
                    reach += Vector3.Distance(rest[i].Pos, rest[i + 1].Pos);

                // On the body's real skin where that is known; as its bones have it where not.
                onSkin = SkinLine(plug, socket.Owner, rest, reach, thick, anew, dt);
                var line = onSkin ? plug.OutSkin.AsSpan(0, plug.OutSkinCount) : plug.OutLine.AsSpan(0, count);

                // It joins the line where it has the least to turn and the most of it lies along the body. That place slides with the two
                // bodies; it goes over to another only when that is much the better, and then without a jump.
                var fresh = anew || plug.OutJoinWant < 0f || onSkin != plug.OutOnSkin || plug.OutStraight;
                var meets = JoinOn(line, rest[0].Pos, rest[1].Pos - rest[0].Pos, reach, fresh ? -1f : plug.OutJoinWant);
                plug.OutJoinWant = meets;
                if (fresh)
                    (plug.OutJoin, plug.OutJoinVelocity) = (meets, 0f);
                else
                    plug.OutJoin = Math.Clamp(DeformMath.Ease(plug.OutJoin, meets, ref plug.OutJoinVelocity, dt, OutJoinEase), 0f, MathF.Max(Length(line) - 0.02f, 0f));

                solved = LayAlong(plug, rest, line, plug.OutJoin, tip) && WriteLie(plug, rest, plug.OutLaid.AsSpan(0, rest.Length + 1));
            }
        }

        // One of the two is not drawn for a moment (a redraw): the lie is kept as it is, as a plug in a socket is, and goes on when both are back.
        var away = !solved && socket != null && plug.OutWeight > 0f && (!plug.Owner.Ready || !plug.Found || !socket.Owner.Ready || !socket.Found);
        plug.OutAwayFor = away ? plug.OutAwayFor + dt : 0f;
        var held = plug.OutOnSkin ? plug.OutSkin.AsSpan(0, plug.OutSkinCount) : plug.OutLine.AsSpan(0, plug.OutLineCount);
        var drawn = away && plug.Found && plug.Owner is { Ready: true, Editor: not null } && rest.Length >= 2 && (plug.OutStraight || plug.OutRests || held.Length >= 2);
        if (away && (plug.OutAwayFor < PlugAwayGrace || (drawn && plug.OutWeight >= 1e-3f)))
        {
            // Its own body drawn: it goes on lying along the line it had (or stays turned as it was), so it neither drops nor comes back at once; with the other gone for
            // good it comes off softly.
            plug.OutSolved = drawn && (plug.OutStraight
                ? LayStraight(plug, rest, plug.OutGoes, tip)
                : plug.OutRests
                    ? LayTurned(plug, rest, plug.OutSwing > 0f ? plug.OutGoes : Vector3.Zero, tip)
                    : LayAlong(plug, rest, held, plug.OutJoin, tip) && WriteLie(plug, rest, plug.OutLaid.AsSpan(0, rest.Length + 1)));
            if (plug.OutAwayFor < PlugAwayGrace)
                plug.OutWeightVelocity = 0f;
            else
                plug.OutWeight = DeformMath.Ease(plug.OutWeight, 0f, ref plug.OutWeightVelocity, dt, MathF.Max(blendTime, OutEase));
            return;
        }

        plug.OutOnSkin = solved && onSkin;
        plug.OutSolved = solved;
        plug.OutStraight = solved && straight;
        plug.OutRests = solved && rests;
        if (!solved)
        {
            ComeOff(plug);
            return;
        }

        var want = plug.OutOf != null && plug.OutSideOff < OutSideAfter ? Math.Clamp(plug.OutEngage, 0f, 1f) : 0f;
        plug.OutWeight = DeformMath.Ease(plug.OutWeight, want, ref plug.OutWeightVelocity, dt, MathF.Max(blendTime, OutEase));
        if (want <= 0f && plug.OutWeight < 1e-3f)
        {
            ComeOff(plug);
            return;
        }

        var along = plug.OutLies * plug.Owner.Editor!.WorldPerModel;
        plug.OutRub = plug.OutLast == null || dt <= 0f ? 0f : plug.OutRub + (MathF.Min(MathF.Abs(along - plug.OutAlong) / dt, 1f) - plug.OutRub) * (1f - MathF.Exp(-dt / 0.25f));
        (plug.OutLast, plug.OutAlong) = (socket, along);
        FeelOutside(plug, socket!);
    }

    /// <summary> What rubbing along the outside is felt as at its quickest, and how much of that the one whose it is feels. </summary>
    private const float OutFelt = 0.55f, OutOwnFelt = 0.7f;

    /// <summary> Both feel it rub there, as they feel a hand that strokes: the more the quicker it goes. Beside a mouth only the one whose it is does. Nothing of it while their
    /// animation stands still with nothing begun (<see cref="Member.Waits"/>): it is not felt yet, as what is in is not. </summary>
    private static void FeelOutside(PlugState plug, SocketState socket)
    {
        if (plug.Owner.Waits || socket.Owner.Waits)
            return;

        var felt = OutFelt * Math.Clamp(plug.OutWeight, 0f, 1f) * DeformMath.SmoothStep(0.02f, 0.3f, plug.OutRub);
        plug.Owner.Sensitive = MathF.Max(plug.Owner.Sensitive, OutOwnFelt * felt);
        if (TemplateOf(socket) != PartTemplates.Mouth)
            socket.Owner.Sensitive = MathF.Max(socket.Owner.Sensitive, felt);
    }

    /// <summary> How far past the middle the other body's chest has to be, in metres, and for how long, before a lie changes sides. </summary>
    private const float OutSideMargin = 0.05f, OutSideAfter = 0.5f;

    /// <summary> Nothing of a lie shows any more. </summary>
    private static void ComeOff(PlugState plug)
    {
        (plug.OutWeight, plug.OutWeightVelocity, plug.OutAlong, plug.OutRub, plug.OutSide, plug.OutCheek, plug.OutSideOff, plug.OutLast) = (0f, 0f, 0f, 0f, 0, 0, 0f, null);
        plug.OutSolved = false;
        ForgetLift(plug);
    }

    private static void ForgetLift(PlugState plug)
    {
        Array.Clear(plug.OutLift);
        Array.Clear(plug.OutLiftVelocity);
        (plug.OutJoinWant, plug.OutJoinVelocity, plug.OutSkinCount) = (-1f, 0f, 0);
        (plug.OutStraight, plug.OutSwing, plug.OutSwingVelocity, plug.OutSwingHeld, plug.OutGoes) = (false, 0f, 0f, 0f, Vector3.Zero);
        (plug.OutRests, plug.OutTurnWay, plug.OutTurnPick, plug.OutRestBlind) = (false, Vector3.Zero, 0, 0f);
    }

    /// <summary> True for a socket a plug kept out of it stays straight beside, rather than lying along the body: a mouth. </summary>
    private static bool StaysStraight(SocketState socket) => TemplateOf(socket) == PartTemplates.Mouth;

    /// <summary> How far a plug that stays straight may be turned at its root at the most, in radians: well past what a head before it asks. </summary>
    private const float StraightTurnMost = 1.4f;

    /// <summary> How long its turn takes to come up as the other comes into its way; how long the turn is held once it could be clearly less (longer than a
    /// stroke, so it holds still through them); and how long it then takes to go back, in seconds. How much less counts as clearly less, in radians. </summary>
    private const float StraightRise = 0.05f, StraightHold = 2.5f, StraightSettle = 1.5f, StraightNear = 0.035f;

    /// <summary> How far apart the places along a straight shaft are that are measured, and how much of it by its root is not, in metres on a body of usual size. </summary>
    private const float StraightStep = 0.02f, StraightFrom = 0.03f;

    /// <summary> How many places along a straight shaft are measured at the most, and in how many steps its turn is looked through. </summary>
    private const int StraightPlacesMost = 40, StraightScan = 6;

    /// <summary> How far round the middle of a mouth a straight shaft keeps, past its own thickness, in metres on a body of usual size: half a mouth's width, so it
    /// never goes back in. </summary>
    private const float MouthClear = 0.025f;

    /// <summary> How far past the ball round the head the head's own skin still counts for a straight shaft, in metres on a body of usual size: its jaw and chin. </summary>
    private const float HeadReachPast = 0.03f;

    /// <summary> What a straight shaft is measured by. In its own body's space: its editor, its root, and the two ways it points between, the first turned none
    /// and the second a right angle on from it. In the world, in metres: the mouth it keeps out of and how far, the skin it keeps off and how far, the ball round
    /// the head the bones give (what it keeps off where the skin says nothing, and never turns further than for), and how far round the ball's middle the head's
    /// own skin counts. </summary>
    private readonly record struct StraightWay(PoseEditor Editor, Vector3 Root, Vector3 Ahead, Vector3 Across, Vector3 Mouth, float MouthKeep, TouchSkin? Skin, float Want,
        Vector3 Ball, float BallKeep, float HeadReach)
    {
        /// <summary> The way it points, turned so far. </summary>
        public Vector3 Goes(float swing) => Ahead * MathF.Cos(swing) + Across * MathF.Sin(swing);
    }

    /// <summary> Keeps a plug straight beside a mouth: laid straight from its root to where the animation has its tip, as long as it is, each bone turned from
    /// the way the animation has it point; the whole turned at its root toward a cheek, as little as keeps it out of the mouth and off the face (its real skin,
    /// through the hair; a ball round the head where that says nothing). The turn comes up at once and holds through the strokes, so the shaft only goes as
    /// the animation's tip goes. </summary>
    private bool StandOut(PlugState plug, SocketState socket, PoseEditor body, PoseEditor editor, ReadOnlySpan<Xform> rest, float tip, float thick, bool fresh, float dt, out bool onSkin)
    {
        onSkin = false;
        var n = rest.Length;
        if (n < 2 || n > PlugSolver.MaxBones)
            return false;

        var root = rest[0].Pos;
        var reach = Vector3.Distance(rest[n - 1].Pos, rest[n - 2].Pos) * tip;
        for (var i = 0; i + 1 < n; i++)
            reach += Vector3.Distance(rest[i].Pos, rest[i + 1].Pos);
        var ahead = rest[n - 1].Pos + (rest[n - 1].Pos - rest[n - 2].Pos) * tip - root;
        if (reach < 1e-5f || ahead.LengthSquared() < 1e-12f)
            return false;

        ahead = Vector3.Normalize(ahead);
        var face = BodyFrame.OfFace(body, BodyFrame.Of(body));

        // The other body's real skin as it stands now, taken anew once a step.
        if (outSkinStep != stepCount)
        {
            outSkinStep = stepCount;
            touchStamp++;
        }

        var skin = KeepToRealSkin && socket.Owner.Touch != null ? TouchOf(socket.Owner) : null;
        var size = skin?.Size ?? body.WorldPerModel;
        var metres = MathF.Max(editor.WorldPerModel, 1e-4f);
        var want = SkinRadius(plug) * metres * thick + OutGap * size;
        var (ball, ballRadius) = HeadBall(body, face, socket);

        // The places along it that are measured, as how far from its root: from a little past that on to its tip, a step apart.
        var step = MathF.Max(StraightStep * size / metres, reach / (StraightPlacesMost - 1));
        Span<float> places = stackalloc float[StraightPlacesMost];
        var count = 0;
        for (var at = StraightFrom * size / metres; at < reach && count + 1 < places.Length; at += step)
            places[count++] = at;
        places[count++] = reach;
        places = places[..count];

        // Toward a cheek, square to the way it points (pointing along the cheek already, up): whichever has it turn the less, taken once and kept, for in front
        // of the face the side is too close to call anew each step.
        StraightWay Toward(int cheek)
        {
            var away = editor.DirectionToModel(body.DirectionToWorld(face.Side * cheek));
            away -= ahead * Vector3.Dot(away, ahead);
            if (away.LengthSquared() < 1e-6f)
            {
                away = editor.DirectionToModel(body.DirectionToWorld(face.Up));
                away -= ahead * Vector3.Dot(away, ahead);
            }

            return new StraightWay(editor, root, ahead, away.LengthSquared() > 1e-12f ? Vector3.Normalize(away) : Vector3.Zero, socket.WorldPos, MouthClear * size + want, skin,
                want, ball, ballRadius + want, ballRadius + HeadReachPast * size);
        }

        StraightWay way;
        (float Need, bool BySkin) asked;
        if (plug.OutCheek == 0)
        {
            var (left, right) = (NeedOf(Toward(1), places), NeedOf(Toward(-1), places));
            plug.OutCheek = left.Need < right.Need || (left.Need == right.Need && Vector3.Dot(body.ToModel(editor.ToWorld(root)) - body.ToModel(socket.WorldPos), face.Side) >= 0f) ? 1 : -1;
            (way, asked) = plug.OutCheek > 0 ? (Toward(1), left) : (Toward(-1), right);
        }
        else
        {
            way = Toward(plug.OutCheek);
            asked = NeedOf(way, places);
        }

        if (way.Across == Vector3.Zero || !float.IsFinite(way.Across.X + way.Across.Y + way.Across.Z))
            return false;

        var need = asked.Need;
        onSkin = asked.BySkin;

        SwingTo(plug, need, fresh, dt);
        plug.OutGoes = way.Goes(plug.OutSwing);
        if (!LayStraight(plug, rest, plug.OutGoes, tip))
            return false;

        // How much of it is past the mouth: from where it passes the mouth nearest on to its tip. That goes up and down with each stroke, and is the rub that is felt.
        var mouth = editor.ToModel(socket.WorldPos);
        var (nearest, past, gone) = (float.MaxValue, 0f, 0f);
        for (var i = 0; i < n; i++)
        {
            var piece = plug.OutLaid[i + 1] - plug.OutLaid[i];
            var length = piece.Length();
            var along = length > 1e-6f ? Math.Clamp(Vector3.Dot(mouth - plug.OutLaid[i], piece) / (length * length), 0f, 1f) : 0f;
            var off = Vector3.Distance(plug.OutLaid[i] + piece * along, mouth);
            if (off < nearest)
                (nearest, past) = (off, gone + along * length);
            gone += length;
        }

        plug.OutLies = MathF.Max(gone - past, 0f);
        (plug.OutJoin, plug.OutJoinVelocity, plug.OutJoinWant) = (0f, 0f, -1f);
        return true;
    }

    /// <summary> The turn at its root goes to what is needed: up at once as the other comes into its way; held while each stroke comes back near it; only well
    /// after that back down, slowly. Where nothing strokes, how long it is held and how long it takes back are given. </summary>
    private static void SwingTo(PlugState plug, float need, bool fresh, float dt, float rise = StraightRise, float hold = StraightHold, float settle = StraightSettle)
    {
        if (fresh)
            (plug.OutSwing, plug.OutSwingVelocity, plug.OutSwingHeld) = (need, 0f, 0f);
        else if (need > plug.OutSwing)
        {
            plug.OutSwingHeld = 0f;
            plug.OutSwing = DeformMath.Ease(plug.OutSwing, need, ref plug.OutSwingVelocity, dt, rise);
        }
        else
        {
            plug.OutSwingHeld = need >= plug.OutSwing - StraightNear ? 0f : plug.OutSwingHeld + dt;
            if (plug.OutSwingHeld < hold)
                plug.OutSwingVelocity = 0f;
            else
                plug.OutSwing = DeformMath.Ease(plug.OutSwing, need, ref plug.OutSwingVelocity, dt, settle);
        }
    }

    /// <summary> What a straight shaft has to turn to keep out: the least turn that keeps it off the real skin, but never more than keeps it off the ball round the
    /// head, so what the skin says wrongly (a hat its root is deep in, as the animation has it) does not throw it aside; where the skin is not known, the ball's.
    /// And whether it went by the skin. </summary>
    private static (float Need, bool BySkin) NeedOf(in StraightWay way, ReadOnlySpan<float> places)
    {
        var ball = LeastSwing(way with { Skin = null }, places);
        if (!float.IsFinite(ball))
            ball = StraightTurnMost;
        if (way.Skin == null)
            return (ball, false);

        var skin = LeastSwing(way, places);
        return float.IsFinite(skin) && skin <= ball ? (skin, true) : (ball, false);
    }

    /// <summary> The least turn at its root that keeps a straight shaft out, in radians: none where the animation has it out already; else where it first comes
    /// clear, turned ever further; where it never does, the turn that keeps it out best. Places in at no turn and still in at the most, that no turn gets out,
    /// are left out; NaN where that leaves none. </summary>
    private static float LeastSwing(in StraightWay way, ReadOnlySpan<float> places)
    {
        Span<bool> stuck = stackalloc bool[places.Length];
        var (start, most) = (way.Goes(0f), way.Goes(StraightTurnMost));
        var (clearFrom, any) = (float.MaxValue, false);
        for (var i = 0; i < places.Length; i++)
        {
            var there = StraightOff(way, way.Root + start * places[i]);
            stuck[i] = there < 0f && StraightOff(way, way.Root + most * places[i]) < 0f;
            if (stuck[i])
                continue;

            (clearFrom, any) = (MathF.Min(clearFrom, there), true);
        }

        if (!any)
            return float.NaN;
        if (clearFrom >= 0f)
            return 0f;

        var (from, best, bestClear) = (0f, StraightTurnMost, float.MinValue);
        for (var k = 1; k <= StraightScan; k++)
        {
            var to = StraightTurnMost * k / StraightScan;
            var clearTo = Clearance(way, places, stuck, to);
            if (clearTo >= 0f)
            {
                // Clear here and not a step before: where between the two, finely.
                for (var pass = 0; pass < 4; pass++)
                {
                    var middle = 0.5f * (from + to);
                    var clear = Clearance(way, places, stuck, middle);
                    if (clear >= 0f)
                        (to, clearTo) = (middle, clear);
                    else
                        (from, clearFrom) = (middle, clear);
                }

                return from + (to - from) * Math.Clamp(-clearFrom / MathF.Max(clearTo - clearFrom, 1e-6f), 0f, 1f);
            }

            if (clearTo > bestClear)
                (best, bestClear) = (to, clearTo);
            (from, clearFrom) = (to, clearTo);
        }

        return best;
    }

    /// <summary> How far a straight shaft turned this far at its root keeps out at its nearest, in metres past what it should keep: below 0 where it is too near,
    /// or in. The places no turn gets out are left out. </summary>
    private static float Clearance(in StraightWay way, ReadOnlySpan<float> places, ReadOnlySpan<bool> stuck, float swing)
    {
        var goes = way.Goes(swing);
        var least = float.MaxValue;
        for (var i = 0; i < places.Length; i++)
        {
            if (!stuck[i])
                least = MathF.Min(least, StraightOff(way, way.Root + goes * places[i]));
        }

        return least;
    }

    /// <summary> How far one place of a straight shaft keeps out, in metres past what it should: of the mouth, and of the face. </summary>
    private static float StraightOff(in StraightWay way, Vector3 at)
    {
        var world = way.Editor.ToWorld(at);
        var off = Vector3.Distance(world, way.Mouth) - way.MouthKeep;
        var byBall = Vector3.Distance(world, way.Ball) - way.BallKeep;
        if (way.Skin == null)
            return MathF.Min(off, byBall);

        // Of the head only what is about it counts, the face, the jaw and the ears: further out what is of the head is a hat's brim or long hair, that it goes
        // through, as the animation has the other body in it too; there the rest of the body still counts. Hair never does, as a hand round a neck goes under it.
        var within = Vector3.Distance(world, way.Ball) <= way.HeadReach;
        var skin = way.Skin.Distance(world, out _, TouchSkin.SkipArms | (within ? TouchSkin.SkipHair : TouchSkin.SkipHead));
        if (float.IsFinite(skin))
            return MathF.Min(off, skin - way.Want);

        // The skin says nothing here, for none of it is near: about the head that may be deep in it as well as well out of it, and the ball round it tells which.
        return within ? MathF.Min(off, byBall) : off;
    }

    /// <summary> A ball round a head, in the world, for where its real skin is not known: about the head's middle, as wide as reaches its mouth and its cheeks. </summary>
    private static (Vector3 Middle, float Radius) HeadBall(PoseEditor body, in BodyFrame face, SocketState mouth)
    {
        var at = body.ToModel(mouth.WorldPos);
        if (!BodyFrame.At(body, "j_kao", out var head))
            return (body.ToWorld(at - face.Front * 0.08f), 0.08f * body.WorldPerModel);

        var middle = head + face.Up * 0.07f;
        var radius = Vector3.Distance(at, middle);
        if (BodyFrame.At(body, "j_f_hoho_l", out var left))
            radius = MathF.Max(radius, Vector3.Distance(left, middle) + 0.015f);
        if (BodyFrame.At(body, "j_f_hoho_r", out var right))
            radius = MathF.Max(radius, Vector3.Distance(right, middle) + 0.015f);
        return (body.ToWorld(middle), radius * body.WorldPerModel);
    }

    /// <summary> A plug laid straight from its root the way given, each bone as long as it is and turned from the way the animation has it point. </summary>
    private static bool LayStraight(PlugState plug, ReadOnlySpan<Xform> rest, Vector3 goes, float tip)
    {
        var n = rest.Length;
        if (n < 2 || n > PlugSolver.MaxBones || goes.LengthSquared() < 1e-12f || !float.IsFinite(goes.X + goes.Y + goes.Z))
            return false;

        goes = Vector3.Normalize(goes);
        var laid = plug.OutLaid;
        laid[0] = rest[0].Pos;
        for (var i = 0; i < n; i++)
            laid[i + 1] = laid[i] + goes * (i + 1 < n ? Vector3.Distance(rest[i].Pos, rest[i + 1].Pos) : Vector3.Distance(rest[n - 1].Pos, rest[n - 2].Pos) * tip);

        return WriteLie(plug, rest, laid.AsSpan(0, n + 1));
    }

    /// <summary> How far along its line a plug kept out comes to lie on it: where it has the least to turn, at its root and onto the line, and is
    /// the nearest. From where it met the line last ("last", below 0 for nowhere) it goes over to another place only when that is much the better. </summary>
    private static float JoinOn(ReadOnlySpan<Vector3> line, Vector3 root, Vector3 points, float reach, float last)
    {
        var most = MathF.Max(Length(line) - 0.02f, 0f);
        if (most < 1e-4f || reach < 1e-5f)
            return 0f;

        Span<float> cost = stackalloc float[JoinPlaces];
        var step = most / (JoinPlaces - 1);
        var best = 0;
        for (var i = 0; i < JoinPlaces; i++)
        {
            var at = OnLine(line, i * step);
            var runs = OnLine(line, i * step + 0.02f) - at;
            var to = at - root;
            var far = to.Length();
            var comes = far > 1e-4f ? to : points;
            var (atRoot, onLine) = (Between(points, comes), Between(comes, runs));
            var back = MathF.Max(atRoot - JoinBackFrom, 0f);
            var against = MathF.Max(-MathF.Cos(Between(points, runs)), 0f);
            cost[i] = JoinAtRoot * atRoot * atRoot + JoinBack * back * back + JoinAgainst * against * against
                      + JoinOnLine * onLine * onLine + JoinFar * (far / reach) * (far / reach);
            if (cost[i] < cost[best])
                best = i;
        }

        var pick = best;
        if (last >= 0f)
        {
            // The dip in the cost that the place it met the line last lies in.
            var near = Math.Clamp((int)MathF.Round(last / step), 0, JoinPlaces - 1);
            while (near > 0 && cost[near - 1] < cost[near])
                near--;
            while (near + 1 < JoinPlaces && cost[near + 1] < cost[near])
                near++;
            if (cost[best] + JoinMuchBetter >= cost[near])
                pick = near;
        }

        // Between the places weighed: where a curve through the three round the best is lowest.
        var fine = 0f;
        if (pick > 0 && pick + 1 < JoinPlaces)
        {
            var bend = cost[pick - 1] - 2f * cost[pick] + cost[pick + 1];
            if (bend > 1e-9f)
                fine = Math.Clamp(0.5f * (cost[pick - 1] - cost[pick + 1]) / bend, -0.5f, 0.5f);
        }

        return Math.Clamp((pick + fine) * step, 0f, most);
    }

    /// <summary> The angle between two ways, in radians; 0 where either is none. </summary>
    private static float Between(Vector3 a, Vector3 b)
        => a.LengthSquared() < 1e-12f || b.LengthSquared() < 1e-12f ? 0f : MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f));

    /// <summary> How finely the line is searched for where it leaves a bone's reach, in its own body's lengths. </summary>
    private const float LayStep = 0.002f;

    /// <summary> Lays a plug along its line from where it meets it: each bone goes straight for that place until the line is within its reach, and
    /// lies on the line from there on, past its end if it is longer. It keeps its length, and what it does never jumps. </summary>
    private static bool LayAlong(PlugState plug, ReadOnlySpan<Xform> rest, ReadOnlySpan<Vector3> line, float join, float tip)
    {
        var n = rest.Length;
        if (n < 2 || n > PlugSolver.MaxBones || line.Length < 2)
            return false;

        var laid = plug.OutLaid;
        laid[0] = rest[0].Pos;
        var (reached, total, whole) = (join, 0f, Length(line));
        for (var i = 0; i < n; i++)
        {
            var length = i + 1 < n ? Vector3.Distance(rest[i].Pos, rest[i + 1].Pos) : Vector3.Distance(rest[n - 1].Pos, rest[n - 2].Pos) * tip;
            total += length;
            laid[i + 1] = laid[i];
            if (length < 1e-6f)
                continue;

            var to = PastLine(line, whole, reached) - laid[i];
            if (to.Length() > length)
            {
                laid[i + 1] = laid[i] + Vector3.Normalize(to) * length;
                continue;
            }

            // On along the line to where it leaves this bone's reach.
            var far = reached;
            do
                far += LayStep;
            while (Vector3.Distance(PastLine(line, whole, far), laid[i]) < length && far - reached < 4f * length + 0.05f);

            var near = far - LayStep;
            for (var pass = 0; pass < 10; pass++)
            {
                var middle = 0.5f * (near + far);
                if (Vector3.Distance(PastLine(line, whole, middle), laid[i]) < length)
                    near = middle;
                else
                    far = middle;
            }

            reached = far;
            laid[i + 1] = PastLine(line, whole, far);
        }

        plug.OutLies = MathF.Max(reached - join, 0f);
        var end = laid[n];
        return float.IsFinite(end.X + end.Y + end.Z + total);
    }

    /// <summary> The point so far along a line of that length from its first point; past its last, straight on the way its last piece runs. </summary>
    private static Vector3 PastLine(ReadOnlySpan<Vector3> line, float whole, float distance)
    {
        if (distance <= whole)
            return OnLine(line, distance);

        // The way its last stretch runs, not its last short piece alone: that one comes and goes as the line grows.
        var stretch = line[^1] - OnLine(line, MathF.Max(whole - PastStretch, 0f));
        if (stretch.LengthSquared() > 1e-12f)
            return line[^1] + Vector3.Normalize(stretch) * (distance - whole);

        for (var i = line.Length - 1; i > 0; i--)
        {
            var runs = line[i] - line[i - 1];
            if (runs.LengthSquared() > 1e-12f)
                return line[^1] + Vector3.Normalize(runs) * (distance - whole);
        }

        return line[^1];
    }

    /// <summary> How much of a line's end says which way it goes on past it. </summary>
    private const float PastStretch = 0.03f;

    /// <summary> The bones of the lie from where each joint is: each turned from the way the animation has it point to the way it lies. </summary>
    private static bool WriteLie(PlugState plug, ReadOnlySpan<Xform> rest, ReadOnlySpan<Vector3> at)
    {
        var n = rest.Length;
        Span<Xform> bones = stackalloc Xform[n];
        var (was, lies) = (Vector3.UnitZ, Vector3.UnitZ);
        for (var i = 0; i < n; i++)
        {
            if (i + 1 < n)
                was = rest[i + 1].Pos - rest[i].Pos;

            // An end of no length points the way the bone before it does.
            var segment = at[i + 1] - at[i];
            if (segment.LengthSquared() > 1e-12f)
                lies = segment;

            if (was.LengthSquared() < 1e-12f || lies.LengthSquared() < 1e-12f || !float.IsFinite(at[i].X + at[i].Y + at[i].Z + lies.X + lies.Y + lies.Z))
                return false;

            var turn = DeformMath.FromTo(Vector3.Normalize(was), Vector3.Normalize(lies));
            bones[i] = new Xform(at[i], Quaternion.Normalize(turn * rest[i].Rot), rest[i].Scale);
        }

        bones.CopyTo(plug.OutBones);
        return true;
    }

    /// <summary> Puts the line a plug lies along on the body's real skin: places a fixed step apart along it, each moved along the way out of the
    /// body until it is as far off the skin as the shaft is thick. False where the body has no real skin there: the line stays as its bones have it. </summary>
    private bool SkinLine(PlugState plug, Member body, ReadOnlySpan<Xform> rest, float reach, float thick, bool anew, float dt)
    {
        var count = plug.OutLineCount;
        if (!KeepToRealSkin || body.Touch == null || plug.Owner.Editor is not { } editor || count < 2)
            return false;

        // The body has moved since the step began (a lean, rocking hips): its skin is taken as it stands now, once a step.
        if (outSkinStep != stepCount)
        {
            outSkinStep = stepCount;
            touchStamp++;
        }

        if (TouchOf(body) is not { } skin)
            return false;

        var line = plug.OutLine.AsSpan(0, count);
        var ways = plug.OutWay.AsSpan(0, count);
        // The last place is at the line's very end, so none comes or goes at a stroke as the line grows and shrinks.
        var whole = Length(line);
        var places = Math.Min((int)MathF.Ceiling(whole / OutSkinStep) + 1, OutSkinMost);
        if (places < 2)
            return false;

        var metres = editor.WorldPerModel;
        var size = skin.Size;
        var want = SkinRadius(plug) * metres * thick + OutGap * size;
        var was = anew ? 0 : plug.OutSkinCount;
        Span<Vector3> from = stackalloc Vector3[places];
        Span<Vector3> outs = stackalloc Vector3[places];
        Span<float> wants = stackalloc float[places];
        Span<bool> known = stackalloc bool[places];
        Span<bool> measured = stackalloc bool[places];
        wants.Clear();
        known.Clear();
        measured.Clear();
        var any = false;
        var nearest = float.MaxValue;
        for (var k = 0; k < places; k++)
            nearest = MathF.Min(nearest, Vector3.Distance(OnLine(line, MathF.Min(k * OutSkinStep, whole)), rest[0].Pos));

        for (var k = 0; k < places; k++)
        {
            var along = MathF.Min(k * OutSkinStep, whole);
            var at = OnLine(line, along);
            from[k] = editor.ToWorld(at);
            var way = editor.DirectionToWorld(WayOn(line, ways, along));
            outs[k] = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : Vector3.Zero;

            // Only as much of the line as the plug can come to lie on is measured; standing further off, the nearest of it still is.
            if (outs[k] == Vector3.Zero || Vector3.Distance(at, rest[0].Pos) > MathF.Max(reach, nearest) + OutSkinPast)
                continue;

            measured[k] = true;
            var lift = k < was ? plug.OutLift[k] : k > 0 && k - 1 < was ? plug.OutLift[k - 1] : 0f;
            var lies = false;
            for (var pass = 0; pass < 2; pass++)
            {
                var off = skin.Distance(from[k] + outs[k] * lift, out var facing, TouchSkin.SkipArms);
                if (!float.IsFinite(off) || facing == Vector3.Zero)
                    break;

                // Skin that faces across the way out (the inside of a thigh) is none to lie on.
                var faces = Vector3.Dot(facing, outs[k]);
                if (faces < 0.25f)
                    break;

                lies = true;
                lift += (want - off) / MathF.Max(faces, 0.5f);
                if (MathF.Abs(want - off) < 0.0002f * size)
                    break;
            }

            if (!lies)
                continue;

            (known[k], wants[k]) = (true, Math.Clamp(lift, -OutPull * size, OutPush * size));
            any = true;
        }

        // The skin said nothing at all this step: the line stays on it as it lay, where it lay on it before.
        if (!any && was < 2)
            return false;

        for (var k = 0; !any && k < places; k++)
            wants[k] = plug.OutLift[Math.Min(k, was - 1)];

        // A place the skin said nothing for (none near, none that faces it, out of reach) goes by its neighbours that it did say something for.
        for (var k = 0; any && k < places; k++)
        {
            if (known[k])
                continue;

            var (before, after) = (k - 1, k + 1);
            while (before >= 0 && !known[before])
                before--;
            while (after < places && !known[after])
                after++;
            wants[k] = before >= 0 && after < places
                ? wants[before] + (wants[after] - wants[before]) * ((k - before) / (float)(after - before))
                : wants[before >= 0 ? before : after];
        }

        // A shaft is stiff: it bridges a dip in the skin rather than follow it down; but never so far off the skin there that air shows under it.
        var kink = OutKink * OutSkinStep * metres;
        var bridge = OutBridge * size;
        Span<float> onSkin = stackalloc float[places];
        wants.CopyTo(onSkin);
        for (var k = 1; any && k < places; k++)
            wants[k] = MathF.Max(wants[k], MathF.Min(wants[k - 1] - kink, onSkin[k] + bridge));
        for (var k = places - 2; any && k >= 0; k--)
            wants[k] = MathF.Max(wants[k], MathF.Min(wants[k + 1] - kink, onSkin[k] + bridge));

        for (var k = 0; k < places; k++)
        {
            // A place there for the first time starts where its neighbours have it; every other comes to where it is wanted softly.
            if (k >= was)
                (plug.OutLift[k], plug.OutLiftVelocity[k]) = (wants[k], 0f);
            else
                plug.OutLift[k] = DeformMath.Ease(plug.OutLift[k], wants[k], ref plug.OutLiftVelocity[k], dt, wants[k] > plug.OutLift[k] ? OutRise : OutSettle);

            var at = editor.ToModel(from[k] + outs[k] * plug.OutLift[k]);
            if (!float.IsFinite(at.X + at.Y + at.Z))
                return false;

            // The line goes on along the body: where the ways out cross (under a bust), a place never ends up behind the one before it.
            if (k > 0)
            {
                var (here, before) = (MathF.Min(k * OutSkinStep, whole), MathF.Min((k - 1) * OutSkinStep, whole));
                var runs = OnLine(line, here) - OnLine(line, before);
                if (runs.LengthSquared() > 1e-12f)
                {
                    // As far ahead as a quarter of the way between the two: the last piece is as short as what is left of the line.
                    var ahead = 0.25f * (here - before);
                    runs = Vector3.Normalize(runs);
                    var goes = Vector3.Dot(at - plug.OutSkin[k - 1], runs);
                    if (goes < ahead)
                        at += runs * (ahead - goes);
                }
            }

            plug.OutSkin[k] = at;
        }

        plug.OutSkinCount = places;
        return true;
    }

    /// <summary> The way out of the body at a place so far along the line, between the ways at its points. </summary>
    private static Vector3 WayOn(ReadOnlySpan<Vector3> line, ReadOnlySpan<Vector3> ways, float distance)
    {
        var start = 0f;
        for (var i = 0; i + 1 < line.Length; i++)
        {
            var far = Vector3.Distance(line[i], line[i + 1]);
            if (far < 1e-6f)
                continue;

            if (distance <= start + far || i + 2 == line.Length)
                return Vector3.Lerp(ways[i], ways[i + 1], Math.Clamp((distance - start) / far, 0f, 1f));
            start += far;
        }

        return ways[^1];
    }

    /// <summary> Which side of a body faces another: 1 when the other's chest is over its front, -1 when over its back. </summary>
    private static int SideFacing(Member other, PoseEditor body) => SideDot(other, body) >= 0f ? 1 : -1;

    /// <summary> How far another's chest is over a body's front, in the body's own measure: above 0 over its front, below over its back; 0 where it cannot be told. </summary>
    private static float SideDot(Member other, PoseEditor body)
    {
        if (other.Editor is not { } editor || !BodyFrame.At(body, "j_kosi", out var hips))
            return 0f;

        if (!BodyFrame.At(editor, "j_sebo_c", out var chest) && !BodyFrame.At(editor, "j_sebo_b", out chest) && !BodyFrame.At(editor, "j_kosi", out chest))
            return 0f;

        var from = body.ToModel(editor.ToWorld(chest)) - hips;
        return Vector3.Dot(from, BodyFrame.Of(body).Front);
    }

    /// <summary> The line a plug kept out of a socket lies along, in its own body's space: from beside the opening over the other's front or back.
    /// A mouth has none: beside one a plug stays straight (<see cref="StandOut"/>). </summary>
    private static int OutsideLine(PlugState plug, SocketState socket, PoseEditor body, PoseEditor editor, int side, Span<Vector3> line, Span<Vector3> way)
    {
        var template = TemplateOf(socket);
        if (template == PartTemplates.Mouth || !BodyFrame.At(body, "j_kosi", out var hips))
            return 0;

        var frame = BodyFrame.Of(body);
        var lift = SkinRadius(plug) * editor.WorldPerModel / MathF.Max(body.WorldPerModel, 1e-4f) + OutGap;
        var at = body.ToModel(socket.WorldPos);
        var into = socket.HasIntoBody ? body.DirectionToModel(socket.WorldIntoBody) : frame.Up;
        into = into.LengthSquared() > 1e-8f ? Vector3.Normalize(into) : frame.Up;
        var count = 0;
        line[count++] = at - into * lift;

        var low = BodyFrame.At(body, "j_sebo_a", out var a) ? a : hips + frame.Up * 0.08f;
        var mid = BodyFrame.At(body, "j_sebo_b", out var b) ? b : low + frame.Up * 0.1f;
        var high = BodyFrame.At(body, "j_sebo_c", out var c) ? c : mid + frame.Up * 0.1f;
        var trunk = Measured(socket.Owner, TrunkGuess, thighs: false);

        // On a body whose opening sits higher than usual the line still goes up from it, never back down.
        var least = Vector3.Dot(line[0] - hips, frame.Up) + 0.01f;
        if (side >= 0)
        {
            line[count++] = hips + frame.Up * MathF.Max(-MonsDown, least) + frame.Front * (MonsOut + lift);
            line[count++] = low - frame.Up * BellyDown + frame.Front * (trunk + lift);
            line[count++] = mid + frame.Front * (trunk + lift);
            line[count++] = high + frame.Front * (trunk + 0.01f + lift);
        }
        else
        {
            // From a vagina the way to the back goes past the anus, where the body has one.
            if (template == PartTemplates.Vagina && AnusOf(socket.Owner) is { } anus)
            {
                var anusInto = anus.HasIntoBody ? body.DirectionToModel(anus.WorldIntoBody) : frame.Up;
                line[count++] = body.ToModel(anus.WorldPos) - (anusInto.LengthSquared() > 1e-8f ? Vector3.Normalize(anusInto) : frame.Up) * lift;
                least = MathF.Max(least, Vector3.Dot(line[count - 1] - hips, frame.Up) + 0.01f);
            }

            line[count++] = hips + frame.Up * MathF.Max(-CleftDown, least) - frame.Front * (CleftOut + lift);
            line[count++] = hips - frame.Front * (SacrumOut + lift);
            line[count++] = low - frame.Front * (trunk - 0.005f + lift);
            line[count++] = mid - frame.Front * (trunk + lift);
            line[count++] = high - frame.Front * (trunk + lift);
        }

        count = Rounded(line, count);

        // Out of a trunk: square to the line, in the plane the spine and the front lie in, away from the spine.
        var tall = MathF.Max(Vector3.Dot(high - hips, frame.Up), 0f);
        for (var i = 0; i < count; i++)
        {
            var runs = line[Math.Min(i + 1, count - 1)] - line[Math.Max(i - 1, 0)];
            var square = Vector3.Cross(runs, frame.Side);
            var off = line[i] - (hips + frame.Up * Math.Clamp(Vector3.Dot(line[i] - hips, frame.Up), 0f, tall));
            way[i] = square.LengthSquared() < 1e-10f ? off : Vector3.Dot(square, off) < 0f ? -square : square;
        }

        for (var i = 0; i < count; i++)
        {
            line[i] = editor.ToModel(body.ToWorld(line[i]));
            way[i] = editor.DirectionToModel(body.DirectionToWorld(way[i]));
            if (!float.IsFinite(line[i].X + line[i].Y + line[i].Z + way[i].X + way[i].Y + way[i].Z) || way[i].LengthSquared() < 1e-12f)
                return 0;

            way[i] = Vector3.Normalize(way[i]);
        }

        return count;
    }

    private static SocketState? AnusOf(Member body)
    {
        foreach (var socket in body.Sockets)
        {
            if (socket.Found && socket.Setup.Enabled && TemplateOf(socket) == PartTemplates.Anus)
                return socket;
        }

        return null;
    }

    private static float Length(ReadOnlySpan<Vector3> line)
    {
        var length = 0f;
        for (var i = 0; i + 1 < line.Length; i++)
            length += Vector3.Distance(line[i], line[i + 1]);
        return length;
    }

    /// <summary> Rounds a line's corners: each point but its two ends becomes two, a quarter of the way to its neighbours. </summary>
    private static int Rounded(Span<Vector3> line, int count)
    {
        if (count < 3 || 2 * count - 2 > line.Length)
            return count;

        Span<Vector3> was = stackalloc Vector3[count];
        line[..count].CopyTo(was);
        var made = 1;
        for (var i = 1; i + 1 < count; i++)
        {
            line[made++] = Vector3.Lerp(was[i], was[i - 1], 0.25f);
            line[made++] = Vector3.Lerp(was[i], was[i + 1], 0.25f);
        }

        line[made++] = was[count - 1];
        return made;
    }

    /// <summary> The point so far along a line from its first point, kept to its two ends. </summary>
    private static Vector3 OnLine(ReadOnlySpan<Vector3> line, float distance)
    {
        var start = 0f;
        for (var i = 0; i + 1 < line.Length; i++)
        {
            var ab = line[i + 1] - line[i];
            var length = ab.Length();
            if (length < 1e-6f)
                continue;

            if (distance <= start + length || i + 2 == line.Length)
                return line[i] + ab * Math.Clamp((distance - start) / length, 0f, 1f);
            start += length;
        }

        return line[^1];
    }

    /// <summary> The place a pull-out is aimed at on a body, in the world: on its skin, by its bones. False for a body without them, and for straight ahead. </summary>
    public static bool AimPoint(Member body, FinishAim aim, out Vector3 at)
    {
        at = default;
        if (aim == FinishAim.Auto || body.Editor is not { } editor)
            return false;

        var frame = BodyFrame.Of(editor);
        var trunk = Measured(body, TrunkGuess, thighs: false);
        Vector3 model;
        switch (aim)
        {
            case FinishAim.Face:
                if (!BodyFrame.At(editor, "j_kao", out var head))
                    return false;

                var face = BodyFrame.OfFace(editor, frame);
                model = head + face.Up * 0.05f + face.Front * 0.1f;
                break;
            case FinishAim.Chest:
                if (BodyFrame.At(editor, "j_mune_l", out var left) && BodyFrame.At(editor, "j_mune_r", out var right))
                    model = (left + right) * 0.5f + frame.Front * 0.05f;
                else if (BodyFrame.At(editor, "j_sebo_c", out var chest))
                    model = chest + frame.Front * (trunk + 0.01f);
                else
                    return false;
                break;
            case FinishAim.Belly:
                if (!BodyFrame.At(editor, "j_sebo_a", out var belly))
                    return false;

                model = belly - frame.Up * BellyDown + frame.Front * trunk;
                break;
            default:
                if (!BodyFrame.At(editor, "j_sebo_b", out var back))
                    return false;

                model = back - frame.Front * trunk;
                break;
        }

        at = editor.ToWorld(model);
        return float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary> Where the cum of a body kept out of another is aimed, in the world; false for straight ahead, and for a place out of reach as the two are. </summary>
    public static bool AimOf(Member giver, out Vector3 at)
    {
        at = default;
        if (giver.KeepOut is not { } onto || giver.KeepOutAim == FinishAim.Auto || OutsideOf(giver) is not { OutOf: { } beside } plug)
            return false;

        return AimInReach(giver.KeepOutAim, plug.OutSide, TemplateOf(beside) == PartTemplates.Mouth) && AimPoint(onto, giver.KeepOutAim, out at);
    }

    /// <summary> True for a place a plug lying on that side of a body can be aimed at: its front for the face, chest and belly, its back for the back; from a mouth, the face and the chest. </summary>
    public static bool AimInReach(FinishAim aim, int side, bool mouth) => aim switch
    {
        FinishAim.Auto => true,
        FinishAim.Face => mouth || side > 0,
        FinishAim.Chest => mouth || side > 0,
        FinishAim.Belly => !mouth && side > 0,
        _ => !mouth && side < 0,
    };
}
