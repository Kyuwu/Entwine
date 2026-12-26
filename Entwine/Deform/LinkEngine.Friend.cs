using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Which of the user's own openings the floating friend is asked to go into. </summary>
internal enum FriendSocket : byte
{
    None = 0,
    Vagina = 1,
    Anus = 2,
    Mouth = 3,
}

/// <summary> What the floating friend's host asks of the engine at the user's own body each frame, and what the engine answers. The friend goes in as a person's penis does:
/// as a chain of bones of its own, bent into the opening by the same solver, and taken by the opening as a plug is. Nothing of it is in the round or goes to anybody. </summary>
internal sealed class FriendState(int which = 0)
{
    /// <summary> How many of them the user may have out at once. </summary>
    public const int Count = 3;

    /// <summary> Which of the user's it is, from 0; and what it is called in the log. </summary>
    public readonly int Which = which;
    public string Called => Which == 0 ? "Floating friend" : $"Floating friend {Which + 1}";

    /// <summary> How many bones its chain has: its shaft in as many slices, one each, from where it stops going in to its tip (see OrbiterModel). </summary>
    public const int Bones = 12;

    /// <summary> Asked by the host for this step: the opening; how far in it is to be (below 0: out before the opening), how far it goes in at the most and how thick it is, as a radius,
    /// in metres; and that it lies at the opening now, on its way in, so it may go in. </summary>
    public bool Asked;
    public FriendSocket Socket;
    public float Depth, Most, Radius;
    public bool Seated;

    /// <summary> Asked by the host: the place on the body it flies to when it pulls out, Auto for none; and the step's answer, null for a place this body does not have. </summary>
    public FinishAim Aim;
    public FriendAim? Aimed;
    public readonly BodyBar[] Bars = new BodyBar[BodyBar.Count];

    /// <summary> Answered by the step: the socket, its opening and the way in, in the world; the body's front there (at a mouth the face's up); and the side its underside is to face,
    /// where the balls of one that has them hang: whichever of the body's two sides across the way in is lower. </summary>
    public SocketState? At;
    public Vector3 Open, Into, Front, Under;
    public long Step = -10;

    /// <summary> Where its chain is aimed for, in the world: the socket's own spot, or at a mouth the point on its own line as deep as the tongue's tip (see FriendWay). </summary>
    public Vector3 AimAt;

    /// <summary> Its underside faces the body's front (rather than its back): kept until the other side is clearly the lower one, so it never turns back and forth. </summary>
    public bool UnderFront;

    /// <summary> The step it was last in an opening, and how deep, in metres. </summary>
    public long InStep = -10;
    public float InDepth;

    /// <summary> Its plug: owned by a body of its own that is in no scene, so nothing that looks for partners finds it. </summary>
    public PlugState? Plug;

    /// <summary> How the step left its chain, in the world, for the host to pose its slices by: where each bone's joint lay straight and where it lies now, the turn that took it
    /// there, how thick it is left across, its tip, and how much of all that shows (0 to 1). Fresh when <see cref="ShapeStep"/> is the step just done. </summary>
    public readonly Vector3[] Straight = new Vector3[Bones], Bent = new Vector3[Bones];
    public readonly Quaternion[] Turned = new Quaternion[Bones];
    public readonly float[] Thinned = new float[Bones];
    public Vector3 Tip;
    public float Shown;
    public long ShapeStep = -10;

    /// <summary> How far its bent chain crosses the opening off the opening's spot, in metres, and at what slant against the way in, in degrees: for the log. </summary>
    public float Miss, Slant;
}

/// <summary> A place on a body that a pull-out is aimed at, in the world: the place itself and which way is out from the body there; where the body's hips and head are, its left side, and the
/// height of the ground it is on. Worked out in the engine's step, for after it the body's pose is let go of. </summary>
internal readonly record struct FriendAim(Vector3 At, Vector3 Out, Vector3 Hips, Vector3 Head, Vector3 Side, float Ground);

/// <summary> A part of a body as a round bar, in the world: what the way to an aimed place keeps clear of. </summary>
internal readonly record struct BodyBar(Vector3 From, Vector3 To, float Round)
{
    /// <summary> Trunk, head, arms and legs by their bones, how thick each is as a radius, in metres on a body of usual size. </summary>
    private static readonly (string From, string To, float Round)[] Parts =
    [
        ("j_kosi", "j_sebo_a", 0.12f), ("j_sebo_a", "j_sebo_c", 0.12f), ("j_sebo_c", "j_kao", 0.07f), ("j_kao", "j_kao", 0.10f),
        ("j_ude_a_l", "j_ude_b_l", 0.045f), ("j_ude_b_l", "j_te_l", 0.04f), ("j_ude_a_r", "j_ude_b_r", 0.045f), ("j_ude_b_r", "j_te_r", 0.04f),
        ("j_asi_a_l", "j_asi_b_l", 0.075f), ("j_asi_b_l", "j_asi_d_l", 0.05f), ("j_asi_a_r", "j_asi_b_r", 0.075f), ("j_asi_b_r", "j_asi_d_r", 0.05f),
    ];

    public static readonly int Count = Parts.Length;

    /// <summary> All of them for a body as it is now; one whose bones it does not have is no bar at all. </summary>
    public static void Of(PoseEditor editor, BodyBar[] into)
    {
        for (var i = 0; i < Parts.Length; i++)
        {
            var (from, to, round) = Parts[i];
            into[i] = BodyFrame.At(editor, from, out var a) && BodyFrame.At(editor, to, out var b) ? new BodyBar(editor.ToWorld(a), editor.ToWorld(b), round * editor.WorldPerModel) : default;
        }
    }

    /// <summary> How deep a round thing with its middle there is in it, in metres; below zero for clear of it. </summary>
    public float Deep(Vector3 at, float round)
    {
        if (!(Round > 0f))
            return float.MinValue;

        var along = To - From;
        var near = along.LengthSquared() > 1e-8f ? From + along * Math.Clamp(Vector3.Dot(at - From, along) / along.LengthSquared(), 0f, 1f) : From;
        return Round + round - Vector3.Distance(at, near);
    }
}

internal sealed partial class Member
{
    /// <summary> The user's floating friends at this body: only the user's own, and only on their screen. Each has an opening of its own. </summary>
    public readonly FriendState[] Friends = [new(0), new(1), new(2)];

    /// <summary> The first of them. </summary>
    public FriendState Friend => Friends[0];

    /// <summary> How fast the user's floating friends go: the pace's speed in any round, alone or with somebody; 1 out of one, and for everybody else. </summary>
    public float RoundPace = 1f;
}

internal sealed partial class SocketState
{
    /// <summary> Somebody has this opening: a person's plug is in it, about to be or lies along it, fingers play there, or a kiss has the mouth. No floating friend goes there
    /// then. Seen in every step at the user's own body; a plug still counts for a moment after it left, so a friend does not slip in between two strokes. </summary>
    public bool Taken;
    public float TakenLeft;
}

internal sealed partial class PlugState
{
    /// <summary> The floating friend's: in no body of the scene. Intimate mode and the bodies' moving together pass it by. </summary>
    public bool Friend;

    /// <summary> How thick it is all along, as a radius in metres, where its body has no measure of it; 0 to go by its body's. </summary>
    public float OwnRadius;
}

internal sealed partial class LinkEngine
{
    /// <summary> How fast the friend's chain takes to the opening and lets go of it again, in seconds. </summary>
    private const float FriendBlend = 0.12f;

    /// <summary> Its underside goes to the other side once that is lower by this much, as the share of the way down that lies across the way in. </summary>
    private const float FriendUnderFlip = 0.15f;

    /// <summary> How far along the way on inside it is aimed from the opening, in metres on a body of usual size: along the start of that way, so its chain needs no bend before
    /// the opening, where it would go into the thighs. </summary>
    private const float FriendAimAlong = 0.07f;

    /// <summary> How long an opening still counts as somebody's after their plug left it, in seconds. </summary>
    private const float TakenLasts = 1.5f;

    /// <summary> True when the step just done said where this friend goes at this body. </summary>
    public bool FriendAnswered(Member member, int which = 0) => member.Friends[which].Step == stepCount;

    /// <summary> True when this friend was in one of this body's openings in the step just done, or the one before: which, how deep in metres, and how far in as a share of its length. </summary>
    public bool FriendIn(Member member, int which, out SocketState? socket, out float depth, out float share)
    {
        var friend = member.Friends[which];
        socket = friend.At;
        (depth, share) = (friend.InDepth, friend.Most > 1e-4f ? Math.Clamp(friend.InDepth / friend.Most, 0f, 1f) : 0f);
        return socket != null && friend.InStep >= stepCount - 1 && depth > 0f;
    }

    /// <summary> The same for any of them: the first that is in. </summary>
    public bool FriendIn(Member member, out SocketState? socket, out float depth, out float share)
    {
        for (var which = 0; which < FriendState.Count; which++)
        {
            if (FriendIn(member, which, out socket, out depth, out share))
                return true;
        }

        (socket, depth, share) = (null, 0f, 0f);
        return false;
    }

    /// <summary> True when the step just done left this friend's chain bent into an opening, for the host to pose it by. </summary>
    public bool FriendShaped(Member member, int which = 0) => member.Friends[which].ShapeStep >= stepCount - 1 && member.Friends[which].Shown > 0f;

    /// <summary> The ready-made socket of this body the friend is asked to go to: on, and found; null for none. </summary>
    internal static SocketState? FriendSocketOf(Member member, FriendSocket which)
    {
        var template = which switch
        {
            FriendSocket.Vagina => PartTemplates.Vagina,
            FriendSocket.Anus => PartTemplates.Anus,
            FriendSocket.Mouth => PartTemplates.Mouth,
            _ => null,
        };
        if (template == null)
            return null;

        foreach (var socket in member.Sockets)
        {
            if (socket.Setup.Template == template && socket.Setup.Enabled && socket.Found)
                return socket;
        }

        return null;
    }

    /// <summary> Right before the step senses what is in each socket: where each friend goes at the user's own body, and its chain bent into the opening there as a penis's is.
    /// Only in the user's own body, between adults, with nobody else at that opening (see <see cref="SocketState.Taken"/>) and one friend to each. </summary>
    private void FriendSockets(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            if (member.IsLocal)
                SeeTaken(members, member, dt);
            foreach (var friend in member.Friends)
                FriendAt(member, friend, dt);
        }
    }

    private void FriendAt(Member member, FriendState friend, float dt)
    {
        var asked = friend.Asked;
        friend.Asked = false;
        SocketState? socket = null;
        if (asked && member.IsLocal && stepOn && AllowAdult && member.TakesPart && member.Ready && member.Editor is { } editor
            && FriendSocketOf(member, friend.Socket) is { } found && (!found.Taken || LeavesIt(friend, found)) && !OtherFriendAt(member, friend, found))
        {
            socket = found;
            var mouth = found.Setup.Template == PartTemplates.Mouth;
            if (FriendWay(found, editor, out var open, out var into, out var up, out var aimAt))
            {
                // The body's front; at a mouth the face's up, as a partner's would lie there with its top to the nose.
                var front = mouth ? up : editor.DirectionToWorld(BodyFrame.Of(editor).Front);
                if (!ReferenceEquals(friend.At, found))
                    friend.UnderFront = found.Setup.Template == PartTemplates.Anus;
                (friend.At, friend.Open, friend.Into, friend.Front, friend.AimAt, friend.Step) = (found, open, into, front, aimAt, stepCount);
                friend.Under = UnderSide(friend, front, into);
                friend.Aimed = AimedAt(member, editor, friend.Aim);
                if (friend.Aimed != null)
                    BodyBar.Of(editor, friend.Bars);
                ShapeFriend(friend, found, editor, dt);
                return;
            }
        }

        LetFriendGo(friend, socket, dt);
    }

    /// <summary> It was in this opening when somebody else came to it: it still goes out along the way it lies, and counts for nothing there meanwhile. </summary>
    private bool LeavesIt(FriendState friend, SocketState socket) => ReferenceEquals(friend.At, socket) && friend.InStep >= stepCount - 1;

    /// <summary> Another friend of theirs was given this opening in this step already. </summary>
    private bool OtherFriendAt(Member member, FriendState friend, SocketState socket)
    {
        foreach (var other in member.Friends)
        {
            if (!ReferenceEquals(other, friend) && other.Step == stepCount && ReferenceEquals(other.At, socket))
                return true;
        }

        return false;
    }

    /// <summary> A place on this body to aim at, and what the way there goes round; null without one. Out is in front of the face, chest and belly, and behind the back. </summary>
    private static FriendAim? AimedAt(Member member, PoseEditor editor, FinishAim aim)
    {
        if (!AimPoint(member, aim, out var at) || !BodyFrame.At(editor, "j_kosi", out var hips) || !BodyFrame.At(editor, "j_kao", out var head))
            return null;

        var frame = BodyFrame.Of(editor);
        var front = aim == FinishAim.Face ? BodyFrame.OfFace(editor, frame).Front : frame.Front;
        var (outward, side) = (editor.DirectionToWorld(aim == FinishAim.Back ? -front : front), editor.DirectionToWorld(frame.Side));
        return outward.LengthSquared() > 1e-8f && side.LengthSquared() > 1e-8f
            ? new FriendAim(at, Vector3.Normalize(outward), editor.ToWorld(hips), editor.ToWorld(head), Vector3.Normalize(side), editor.GameRootPosition.Y) : null;
    }

    /// <summary> Which of the user's openings somebody has in this step: the friends leave those to them. </summary>
    private void SeeTaken(List<Member> members, Member member, float dt)
    {
        foreach (var socket in member.Sockets)
        {
            socket.TakenLeft = PlugHas(members, socket) ? TakenLasts : MathF.Max(0f, socket.TakenLeft - dt);
            var e = socket.Enter;
            socket.Taken = socket.TakenLeft > 0f || (e.FingeredBy != null && e.FingeredStep >= stepCount - 1)
                           || (socket.Setup.Template == PartTemplates.Mouth && KissHasIt(member));
        }
    }

    /// <summary> A person's plug is in this socket, about to be, or kept out of it and lying along it. </summary>
    private static bool PlugHas(List<Member> members, SocketState socket)
    {
        var e = socket.Enter;
        if ((e.Plug is { Friend: false } && (e.Depth > 0f || e.Gap < FingerPlugGap)) || e.Beside != null)
            return true;

        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
            {
                if (ReferenceEquals(plug.Target, socket) && plug.Solved && plug.Weight > 0f)
                    return true;
            }
        }

        return false;
    }

    /// <summary> Its underside to whichever of the body's two sides across the way in is lower in the world: under the shaft, as balls would hang. </summary>
    private static Vector3 UnderSide(FriendState friend, Vector3 front, Vector3 into)
    {
        var side = front - into * Vector3.Dot(front, into);
        if (!(side.LengthSquared() > 1e-6f))
            return friend.UnderFront ? front : -front;

        side = Vector3.Normalize(side);
        var down = -Vector3.UnitY - into * Vector3.Dot(-Vector3.UnitY, into);
        var lean = Vector3.Dot(side, down);
        if (lean > FriendUnderFlip)
            friend.UnderFront = true;
        else if (lean < -FriendUnderFlip)
            friend.UnderFront = false;
        return friend.UnderFront ? side : -side;
    }

    /// <summary> The friend's chain this step, by the plug solver as a person's penis is bent: straight where it floats, from where it stops going in to its tip along the way in,
    /// "depth" past the opening; bent from there into the body's own way on inside, and offered to the socket after the people's plugs (see <see cref="SenseEntering"/>). </summary>
    private void ShapeFriend(FriendState friend, SocketState socket, PoseEditor editor, float dt)
    {
        var plug = friend.Plug ??= new PlugState(new Member(new CharacterSetup(), friend.Called), new PlugSetup { Name = friend.Called, Template = PartTemplates.Plug })
        {
            Friend = true,
        };
        var holder = plug.Owner;
        (holder.Editor, holder.NoAdult) = (editor, false);
        plug.OwnRadius = MathF.Max(friend.Radius, 0.003f);
        if (!ReferenceEquals(plug.Target, socket))
        {
            (plug.Target, plug.SpringValid, plug.InsideMemory, plug.Weight, plug.WeightVelocity) = (socket, false, 0f, 0f, 0f);
            plug.Solver.EaseThin(false, dt);

            // The opening still holds the thickness of what was in it last, a person's perhaps: it goes by the friend's own from its first frame, not by that.
            if (!(socket.Enter.Plug is { } last && !ReferenceEquals(last, plug) && socket.Enter.Depth > 0f))
                socket.Enter.Girth = socket.Enter.GirthOwn = 1f;
        }

        // Straight, as it floats: its joints evenly from where it stops going in to its last slice, its tip as far again past the last.
        const int n = FriendState.Bones;
        var length = MathF.Max(friend.Most, 0.01f);
        var root = friend.Open + friend.Into * (friend.Depth - length);
        var turn = LegSolve.FrameTurn(Vector3.UnitY, Vector3.UnitZ, friend.Into, friend.Under);
        var modelTurn = Quaternion.Normalize(Quaternion.Conjugate(editor.RootRotation) * turn);
        for (var i = 0; i < n; i++)
        {
            friend.Straight[i] = root + friend.Into * (length * i / n);
            plug.Rest[i] = new Xform(editor.ToModel(friend.Straight[i]), modelTurn, Vector3.One);
        }

        (plug.Count, plug.Found) = (n, true);
        var settings = SettingsFor(plug);
        settings.SkinRadius = plug.OwnRadius / MathF.Max(editor.WorldPerModel, 1e-4f);
        var rest = plug.Rest.AsSpan(0, n);
        var target = TargetFor(plug, socket, SoftenedAim(plug, editor.ToModel(friend.AimAt), dt), inside: true);
        if (socket.Setup.Template == PartTemplates.Mouth)
        {
            // At a mouth it goes on in as it comes, square to the face, until the way down the throat takes it: not bent up toward the tongue's way before the lips.
            var straight = editor.DirectionToModel(friend.Into);
            (target.Inward, target.Accept, target.HasInward, target.HasAccept) = (straight, straight, true, true);
        }

        var solved = friend.Seated && SolveInside(plug, socket, rest, target, settings, dt);
        var solver = plug.Solver;
        solver.EaseThin(solved, dt);
        plug.Weight = solved ? DeformMath.Ease(plug.Weight, solver.Engage, ref plug.WeightVelocity, dt, FriendBlend) : 0f;
        if (!solved)
            plug.WeightVelocity = 0f;
        plug.Solved = solved;
        if (!solved || plug.Weight <= 0f)
        {
            (plug.DepthFraction, plug.Depth, friend.Shown) = (0f, 0f, 0f);
            plug.InsideMemory = MathF.Max(0f, plug.InsideMemory - dt / 0.6f);
            return;
        }

        var full = MathF.Max(socket.Setup.FullDepth, 0.05f) * solver.Length;
        var depthFraction = full > 1e-6f ? Math.Clamp(solver.Depth / full, 0f, 1f) : 0f;
        plug.InsideMemory = solver.Depth > 0f ? 1f : MathF.Max(0f, plug.InsideMemory - dt / 0.6f);
        Status(plug, socket, depthFraction);

        // How far in it is counts as a plug's would, for the body's own reactions to depth and for a real toy that is linked; the socket knows of no partner in it.
        var amount = socket.Setup.Kind == SocketKind.Ring ? DeformMath.SmoothStep(0f, 0.08f * solver.Length, solver.Depth) * plug.Weight : depthFraction * plug.Weight;
        if (amount > socket.Amount && !socket.Taken)
            (socket.Amount, socket.Girth) = (amount, solver.Girth);

        // The chain as the host is to show it, as WriteChain writes a person's into its bones.
        var hold = HoldInTube(plug, plug.Weight);
        for (var i = 0; i < n; i++)
        {
            var straight = plug.Rest[i];
            var after = Xform.Blend(straight, solver.Bones[i], plug.Weight);
            if (hold > 0f)
            {
                var from = Blended(plug, i, plug.Weight);
                var on = Blended(plug, i + 1, plug.Weight);
                var here = solver.Held(i, from, hold);
                var was = on - from;
                var now = solver.Held(i + 1, on, hold) - here;
                if (was.LengthSquared() > 1e-12f && now.LengthSquared() > 1e-12f)
                    after.Rot = Quaternion.Normalize(DeformMath.FromTo(Vector3.Normalize(was), Vector3.Normalize(now)) * after.Rot);
                after.Pos = here;
            }

            friend.Bent[i] = editor.ToWorld(after.Pos);
            friend.Turned[i] = Quaternion.Normalize(editor.RootRotation * after.Rot * Quaternion.Conjugate(turn));
            friend.Thinned[i] = solver.Thin < 1f ? 1f + (solver.Thinned[i] - 1f) * MathF.Min(plug.Weight, 1f) : 1f;
        }

        (friend.Tip, friend.Shown, friend.ShapeStep) = (plug.ChainWorld[n], plug.Weight, stepCount);
        (friend.Miss, friend.Slant) = Crossing(plug, n, friend.Open, friend.Into);
        var depth = plug.Depth * plug.Weight;
        if (depth > 0f)
            (friend.InStep, friend.InDepth) = (stepCount, depth);
    }

    /// <summary> Where a chain crosses the plane through the opening square to the way in: how far off the opening's spot, in metres, and at what slant, in degrees; NaN where it does not. </summary>
    private static (float Miss, float Slant) Crossing(PlugState plug, int n, Vector3 open, Vector3 into)
    {
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (Vector3.Dot(plug.ChainWorld[i] - open, into), Vector3.Dot(plug.ChainWorld[i + 1] - open, into));
            if (a > 0f || b < 0f || !(b - a > 1e-6f))
                continue;

            var crosses = Vector3.Lerp(plug.ChainWorld[i], plug.ChainWorld[i + 1], -a / (b - a));
            var along = Vector3.Normalize(plug.ChainWorld[i + 1] - plug.ChainWorld[i]);
            return (Vector3.Distance(crosses, open), MathF.Acos(Math.Clamp(Vector3.Dot(along, into), -1f, 1f)) / DeformMath.RadiansPerDegree);
        }

        return (float.NaN, float.NaN);
    }

    /// <summary> Nothing asked or allowed this step: its chain lets go of the opening, which then knows nothing of it. </summary>
    private static void LetFriendGo(FriendState friend, SocketState? socket, float dt)
    {
        friend.Shown = 0f;
        if (friend.Plug is not { } plug)
            return;

        (plug.Weight, plug.WeightVelocity, plug.Solved, plug.Depth, plug.DepthFraction) = (0f, 0f, false, 0f, 0f);
        plug.InsideMemory = MathF.Max(0f, plug.InsideMemory - dt / 0.6f);
        if (socket == null)
            (plug.Target, plug.RoomIn, plug.RoomSkin) = (null, null, 0f);
    }

    /// <summary> Where the friend goes in at a socket, in the world: its opening, and the way in along the start of the way on inside (or the way into the body, or up the body);
    /// at a mouth through the middle of the lips and straight in, square to the face, its face's up with it. It goes on from there as the solver bends it, as far as the body
    /// has room; "aimAt" is what its chain is aimed for. </summary>
    private static bool FriendWay(SocketState socket, PoseEditor editor, out Vector3 open, out Vector3 into, out Vector3 up, out Vector3 aimAt)
    {
        open = aimAt = socket.WorldPos;
        up = editor.DirectionToWorld(BodyFrame.Of(editor).Up);
        if (socket.Setup.Template == PartTemplates.Mouth)
        {
            // As a partner's comes: straight in through the lips, square to the face, not along the tongue (which leans up toward the palate); the solver bends it
            // on down the throat from there. So too the head has nothing to turn to meet it with.
            into = Vector3.Zero;
            var face = BodyFrame.OfFace(editor, BodyFrame.Of(editor));
            var front = editor.DirectionToWorld(face.Front);
            if (!(front.LengthSquared() > 1e-8f))
                return false;

            front = Vector3.Normalize(front);
            into = -front;
            up = editor.DirectionToWorld(face.Up);
            up -= into * Vector3.Dot(up, into);
            if (!(up.LengthSquared() > 1e-8f))
                return false;

            up = Vector3.Normalize(up);

            // Through the mouth's own way in where it passes the lips, as the mouth face measures where a plug should go, lifted as far as the mouth lifts it
            // for the lips to close round it evenly (MouthAim, which a person's plug is aimed by too): the tongue's tip, which the way in starts from, lies
            // higher behind the lips with the jaw down, and a line straight in through it would run along the upper lip and teeth.
            if (LipsAt(editor, face, out var plane) && PlugAtLips(socket, editor, face, plane, socket.Enter.MouthAim, Vector3.Zero, out _, out _, out var wayIn))
                open = editor.ToWorld(wayIn);
            else
                open = socket.WorldPos + front * (LipsAhead * editor.WorldPerModel);

            // Its chain aimed for its own line as deep as the tongue's tip, not up at the tip itself: it goes on in straight, and the way down the throat takes it from there.
            aimAt = open + into * MathF.Max(Vector3.Dot(socket.WorldPos - open, into), 0.005f * editor.WorldPerModel);
            return float.IsFinite(open.X + open.Y + open.Z + up.X + up.Y + up.Z + aimAt.X + aimAt.Y + aimAt.Z);
        }

        into = Vector3.Zero;
        if (socket.ChannelCount >= 2)
            into = AlongChannel(socket, FriendAimAlong * MathF.Max(editor.WorldPerModel, 1e-4f)) - open;
        if (!(into.LengthSquared() > 1e-8f) && socket.HasIntoBody)
            into = socket.WorldIntoBody;
        if (!(into.LengthSquared() > 1e-8f))
            into = up;
        if (!(into.LengthSquared() > 1e-8f) || !float.IsFinite(open.X + open.Y + open.Z))
            return false;

        into = Vector3.Normalize(into);
        return float.IsFinite(into.X + into.Y + into.Z);
    }

    /// <summary> The point this far along the way on inside from its opening, in the world; its end where it is shorter. </summary>
    internal static Vector3 AlongChannel(SocketState socket, float along)
    {
        var count = Math.Min(socket.ChannelCount, SocketState.MaxChannel);
        var left = along;
        for (var i = 0; i + 1 < count; i++)
        {
            var (a, b) = (socket.ChannelWorld[i], socket.ChannelWorld[i + 1]);
            var piece = Vector3.Distance(a, b);
            if (piece >= left && piece > 1e-6f)
                return Vector3.Lerp(a, b, left / piece);
            left -= piece;
        }

        return count > 0 ? socket.ChannelWorld[count - 1] : socket.WorldPos;
    }
}
