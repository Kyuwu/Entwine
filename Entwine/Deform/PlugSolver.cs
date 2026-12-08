using System;
using System.Numerics;

namespace Entwine.Deform;

internal struct PlugSettings
{
    /// <summary> Length of the part past the last bone, as a multiple of the last segment. </summary>
    public float TipLength;

    /// <summary> The plug reacts while the socket is within this many chain lengths of the chain's first bone. </summary>
    public float RangeFactor;

    /// <summary> The plug reacts while the socket is within this angle of where the chain points. </summary>
    public float MaxAngleDegrees;

    /// <summary> How far the chain may stretch right now to reach the socket; 1 = not at all. </summary>
    public float MaxStretch;

    /// <summary> Most bend per joint in degrees; 179 or more, or 0 or less, means no limit. </summary>
    public float MaxBendDegrees;
}

internal struct SocketTarget
{
    public Vector3 Pos;

    /// <summary> Unit direction the plug arrives along and continues in. Only used when <see cref="HasInward"/> is set. </summary>
    public Vector3 Inward;

    /// <summary> False: the plug goes straight in along its line of approach. </summary>
    public bool HasInward;

    /// <summary> Unit direction into the body. A plug coming from behind it does not react. Only used when <see cref="HasAccept"/> is set. </summary>
    public Vector3 Accept;

    public bool HasAccept;

    /// <summary>
    /// The way on inside the body, as points to pass in turn: what is in keeps to the body's own line (up the spine,
    /// down the throat) instead of running straight on and out through the other side. Null or empty: it turns to
    /// <see cref="Accept"/> where there is one, and runs straight on otherwise.
    /// </summary>
    public Vector3[]? Channel;

    public int ChannelCount;

    /// <summary> How tight the chain may turn inside this body, as the radius of the turn. 0: half a chain length. </summary>
    public float InsideRadius;

    /// <summary>
    /// 0 to 1: how far in the chain was a moment ago, at full strength. Only a chain that was well in can be in all
    /// the way; one that merely comes near the entrance beside its base is not in at all.
    /// </summary>
    public float WasIn;

    /// <summary>
    /// 0 to 1: how much the chain is held in this socket, having been in it a moment ago at any depth. A chain that is
    /// in stays in through small moves: which way its own unbent bones point says nothing then, and once its first
    /// bone comes up to the entrance (a body put right where the other one is) it is in all the way.
    /// </summary>
    public float Held;

    /// <summary>
    /// How far beside the socket's spot the chain may cross the entrance, as half the opening's width, in the same
    /// units as the bones. 0: <see cref="PlugSolver.OpeningShare"/> of the chain's length.
    /// </summary>
    public float Opening;
}

/// <summary>
/// Bends a chain of bones along a smooth curve from its first bone to a socket, and reports how deep it reaches in.
/// Pure maths in one coordinate space (the plug character's model space); nothing here touches the game.
/// </summary>
/// <remarks>
/// The path is a cubic Bezier that leaves the first bone along the chain's own direction and arrives at the socket
/// along the socket's inward direction. Inside it turns, in a gentle curve, the way that leads on into the body,
/// and follows the body's own line where the socket gives one. Bones are placed along the path at the distances
/// they have in the unbent chain, so the chain keeps its length unless it has to stretch to reach.
/// A limit on the bend per joint can stop the chain short of the path; the depth then shrinks to match.
///
/// A chain whose first bone is at the entrance, or past it, is in all the way: there is no line of approach left
/// to tell anything by, so the chain simply runs on into the body from where its first bone is. A first bone
/// clearly short of the entrance never moves where the chain goes in by more than the opening is wide: the chain
/// still goes in through the opening, never past it on the outside of the body.
///
/// A chain the animation has through the entrance already (two bodies in a paired animation) counts as in all the
/// way as it is, without having been in a moment ago: it is taken where the animation has it, not refused because
/// its first bone has gone past the entrance.
/// </remarks>
internal sealed class PlugSolver
{
    public const int MaxBones = 16;
    public const int PathPoints = 17;
    private const int Table = 32;
    private const int InsideSteps = 32;

    /// <summary>
    /// When a chain counts as in all the way, in chain lengths: the entrance lies less than <see cref="NearAhead"/>
    /// ahead of its first bone along the chain's own line (wholly so when not ahead at all), and no further from
    /// that bone than <see cref="NearFull"/> (not at all beyond <see cref="NearNone"/>): an entrance far behind
    /// the chain is simply behind it.
    /// </summary>
    private const float NearAhead = 0.35f, NearFull = 0.45f, NearNone = 0.7f;

    /// <summary> How far in a chain has to have been, a moment ago, to count as in all the way: not at all below the first, wholly from the second. </summary>
    private const float WasInFrom = 0.5f, WasInFull = 0.85f;

    /// <summary> How tight the chain turns inside a body that does not say, as the radius of the turn in chain lengths. </summary>
    private const float InsideTurn = 0.5f;

    /// <summary> Half the opening's width where the socket does not say (<see cref="SocketTarget.Opening"/>), in chain lengths. </summary>
    public const float OpeningShare = 0.08f;

    /// <summary>
    /// How far beyond the opening the animated chain may pass the socket's spot and still count as going through it,
    /// in opening half widths: wholly within one, not at all from this many.
    /// </summary>
    private const float ThroughNone = 2.5f;

    /// <summary>
    /// How far beside the socket's spot the way in may begin, in opening half widths, for a first bone clearly short
    /// of the entrance; and how much wider for every unit it comes up closer than an opening to the entrance, and past it.
    /// The limit comes on softly, and widens softly, so where the chain goes in moves as smoothly as its first bone.
    /// </summary>
    private const float PastSide = 1f, PastWiden = 4f;

    // Result of the last Solve call.
    public bool Valid { get; private set; }
    public string Problem { get; private set; } = string.Empty;

    /// <summary> Unbent length from the first bone to the tip. </summary>
    public float Length { get; private set; }

    /// <summary> Straight distance from the first bone to the socket. </summary>
    public float Distance { get; private set; }

    /// <summary> Angle between where the unbent chain points and the socket. </summary>
    public float AngleDegrees { get; private set; }

    /// <summary> 0 to 1: how much the socket's place and direction call for bending, before any smoothing over time. </summary>
    public float Engage { get; private set; }

    /// <summary> Length of the curve from the first bone to the socket's entrance. </summary>
    public float PathLength { get; private set; }

    /// <summary> 1 = unstretched. </summary>
    public float Stretch { get; private set; }

    /// <summary> Length of the plug that lies past the socket's entrance, in the same units as the bones. </summary>
    public float Depth { get; private set; }

    /// <summary> How thick the chain is where it crosses the entrance, relative to an unscaled bone (1 = unscaled). </summary>
    public float Girth { get; private set; } = 1f;

    /// <summary> True when the bend limit kept the chain off the path. </summary>
    public bool BendLimited { get; private set; }

    /// <summary> 0 to 1: how much the chain counts as in all the way (see the remarks), as the last call worked it out. </summary>
    public float Near => near;

    /// <summary>
    /// 0 to 1: how much the chain as the animation has it already goes in through the socket's opening, heading into
    /// the body: a body in its way it is not.
    /// </summary>
    public float Through { get; private set; }

    public Vector3 TipEnd { get; private set; }

    /// <summary> The bent bones, one per input bone. Valid up to the input count. </summary>
    public readonly Xform[] Bones = new Xform[MaxBones];

    /// <summary> The path the chain aims for, from the first bone to the tip, for drawing. </summary>
    public readonly Vector3[] Path = new Vector3[PathPoints];

    private readonly float[] restLength = new float[MaxBones];
    private readonly Vector3[] restDir = new Vector3[MaxBones];
    private readonly int[] lengthAxis = new int[MaxBones];
    private readonly Vector3[] ideal = new Vector3[MaxBones + 1];
    private readonly Vector3[] placed = new Vector3[MaxBones + 1];
    private readonly float[] tableLength = new float[Table + 1];
    private readonly Vector3[] inside = new Vector3[InsideSteps + 1];
    private readonly Vector3[] line = new Vector3[2];
    private float insideStep;

    private Vector3 p0, p1, p2, p3, inward;

    // From Assess, for Solve: how much the chain counts as in all the way, the way into the body, and half the
    // opening's width.
    private float near;
    private Vector3 acceptDir;
    private float opening;

    /// <summary>
    /// The first part of <see cref="Solve"/> on its own: how long the chain is, how far away and how far off its
    /// line the socket lies, and how strongly the plug would react to it. Enough to choose between sockets. Nothing
    /// is bent: the bones and the path keep what the last full solve left in them.
    /// </summary>
    public bool Assess(ReadOnlySpan<Xform> rest, in SocketTarget socket, in PlugSettings settings)
        => MeasureChain(rest, settings) && AssessSocket(rest, socket, settings);

    // From MeasureChain, for AssessSocket: the first bone, the tip's end and the way from the one to the other.
    private Vector3 chainRoot, chainEnd, chainPointing;

    /// <summary>
    /// How far beyond where a socket last counts for anything it has to lie to be <see cref="OutOfSight"/>: half as
    /// far again, so that rounding never decides.
    /// </summary>
    private const float OutOfSightShare = 1.5f;

    /// <summary>
    /// The part of <see cref="Assess"/> that is about the chain alone: how long it is and which way it points. One
    /// plug choosing among many sockets does this once, then <see cref="AssessSocket"/> for each (or, for one far
    /// off, only <see cref="OutOfSight"/>).
    /// </summary>
    public bool MeasureChain(ReadOnlySpan<Xform> rest, in PlugSettings settings)
    {
        Valid = false;
        Engage = 0f;
        Depth = 0f;
        Stretch = 1f;
        Girth = 1f;
        BendLimited = false;
        Through = 0f;

        var n = rest.Length;
        if (n < 2)
            return Fail("the chain needs at least two bones");
        if (n > MaxBones)
            return Fail($"the chain can have at most {MaxBones} bones");

        // Unbent geometry: one segment per bone, the last one being the tip past the final bone.
        var length = 0f;
        for (var i = 0; i < n - 1; i++)
        {
            var d = rest[i + 1].Pos - rest[i].Pos;
            var l = d.Length();
            if (!(l > 1e-5f))
                return Fail("two chain bones sit at the same place");

            restLength[i] = l;
            restDir[i] = d / l;
            length += l;
        }

        var tip = MathF.Max(settings.TipLength, 0f) * restLength[n - 2];
        restLength[n - 1] = tip;
        restDir[n - 1] = restDir[n - 2];
        length += tip;
        Length = length;

        chainRoot = rest[0].Pos;
        chainEnd = rest[n - 1].Pos + restDir[n - 1] * tip;
        chainPointing = chainEnd - chainRoot;
        return true;
    }

    /// <summary>
    /// After <see cref="MeasureChain"/>: true for a socket at <paramref name="socket"/> that lies so far off that
    /// nothing about it counts but how far it is and at what angle (<see cref="AngleTo"/>): well beyond the chain's
    /// reach, beyond where it could count as in all the way, and further than the chain is long from an opening
    /// <paramref name="opening"/> wide, so the chain cannot pass through it. <see cref="AssessSocket"/> would find
    /// no pull toward it (<see cref="Engage"/> 0) and the chain not going through it (<see cref="Through"/> 0), and
    /// the same distance and angle. Not to be asked for the socket a plug has or is about to take.
    /// </summary>
    public bool OutOfSight(Vector3 socket, float opening, in PlugSettings settings, out float distance)
    {
        distance = (socket - chainRoot).Length();
        var length = Length;
        var range = MathF.Max(settings.RangeFactor, 0.01f) * length;
        var counts = MathF.Max(MathF.Max(range, NearNone * length), length + ThroughNone * MathF.Max(opening, OpeningShare * length));
        return float.IsFinite(distance) && distance >= OutOfSightShare * counts;
    }

    /// <summary> After <see cref="MeasureChain"/>, for a socket <see cref="OutOfSight"/>: the angle between where the unbent chain points and the socket, as <see cref="AngleDegrees"/> would have it. </summary>
    public float AngleTo(Vector3 socket) => DeformMath.AngleDegrees(chainPointing, socket - chainRoot);

    /// <summary> The rest of <see cref="Assess"/>, after <see cref="MeasureChain"/> has said the chain is one: how the socket lies to it, and how strongly the plug would react. </summary>
    public bool AssessSocket(ReadOnlySpan<Xform> rest, in SocketTarget socket, in PlugSettings settings)
    {
        Engage = 0f;
        Through = 0f;

        var length = Length;
        var root = chainRoot;
        var toSocket = socket.Pos - root;
        var distance = toSocket.Length();
        Distance = distance;
        var approach = distance > 1e-5f ? toSocket / distance : restDir[0];

        var restEnd = chainEnd;
        var pointing = chainPointing;

        // With the entrance no longer ahead of its first bone, and still close by, the chain is in all the way: its
        // base has come up to the other body, or gone into it. The line from the first bone to the entrance says
        // nothing then: it is short, and points anywhere, sideways or back.
        acceptDir = socket.HasAccept && socket.Accept.LengthSquared() > 1e-8f ? Vector3.Normalize(socket.Accept) : Vector3.Zero;
        opening = socket.Opening > 1e-6f ? socket.Opening : OpeningShare * length;
        Through = ThroughOpening(rest, socket.Pos, restEnd);

        // Going through the opening as the animation has it counts as in all the way only with the first bone up at
        // the entrance: one further off simply points into the socket.
        var upAt = acceptDir != Vector3.Zero ? 1f - DeformMath.SmoothStep(opening, ThroughNone * opening, -Vector3.Dot(root - socket.Pos, acceptDir)) : 0f;
        var ahead = Vector3.Dot(toSocket, restDir[0]);
        var held = Math.Clamp(socket.Held, 0f, 1f);
        near = (1f - DeformMath.SmoothStep(0f, NearAhead * length, ahead))
               * (1f - DeformMath.SmoothStep(NearFull * length, NearNone * length, distance))
               * MathF.Max(MathF.Max(DeformMath.SmoothStep(WasInFrom, WasInFull, socket.WasIn), held), Through * upAt);

        // In all the way the socket is where the chain begins: there is no angle to it left.
        AngleDegrees = (distance > 1e-5f ? DeformMath.AngleDegrees(pointing, toSocket) : 0f) * (1f - near);

        // How strongly to react: full inside the range and angle, fading out smoothly toward their limits.
        var range = MathF.Max(settings.RangeFactor, 0.01f) * length;
        var byDistance = 1f - DeformMath.SmoothStep(range * 0.85f, range, distance);
        var maxAngle = MathF.Max(settings.MaxAngleDegrees, 1f);
        var byAngle = 1f - DeformMath.SmoothStep(maxAngle * 0.8f, maxAngle, AngleDegrees);

        // Held in, the chain bends whichever way its bones point: only coming at it from inside the body counts.
        byAngle += (1f - byAngle) * held;

        // A plug that comes at the socket from inside the body has no business going in.
        var byApproach = 1f;
        if (socket.HasAccept && distance > 1e-5f)
            byApproach = 1f - DeformMath.SmoothStep(95f, 125f, DeformMath.AngleDegrees(approach, socket.Accept));

        // In all the way there is no line of approach to judge by: it is which way the chain points that tells one
        // that is in from one that comes out of the body from inside.
        var byPointing = acceptDir != Vector3.Zero ? 1f - DeformMath.SmoothStep(95f, 125f, DeformMath.AngleDegrees(pointing, acceptDir)) : 1f;
        byApproach += (byPointing - byApproach) * near;

        Engage = byDistance * byAngle * byApproach;
        return true;
    }

    public bool Solve(ReadOnlySpan<Xform> rest, in SocketTarget socket, in PlugSettings settings)
    {
        if (!Assess(rest, socket, settings))
            return false;

        var n = rest.Length;
        var length = Length;
        var root = rest[0].Pos;
        var distance = Distance;
        var approach = distance > 1e-5f ? (socket.Pos - root) / distance : restDir[0];

        for (var i = 0; i < n; i++)
            lengthAxis[i] = DeformMath.DominantAxis(Vector3.Transform(restDir[i], Quaternion.Conjugate(rest[i].Rot)));

        // The path. In all the way, it begins where the first bone is, the way the chain points itself, and turns
        // into the body from there as any part that is inside does: the base of the chain is left as it is. A first
        // bone short of the entrance still has the path go in through the opening (see EntranceFor).
        inward = socket.HasInward && socket.Inward.LengthSquared() > 1e-8f ? Vector3.Normalize(socket.Inward) : approach;
        var entrance = socket.Pos;
        var measured = socket.Pos;
        if (near > 0f)
        {
            var mixed = Vector3.Lerp(inward, restDir[0], near);
            inward = mixed.LengthSquared() > 1e-6f ? Vector3.Normalize(mixed) : restDir[0];
            entrance = EntranceFor(socket.Pos, root, acceptDir);
            measured = Vector3.Lerp(socket.Pos, root, near);
        }

        // How far along the way in the entrance itself is crossed: behind the first bone when that is past it already.
        // Measured as for a path that goes in where the chain counts as going in (see near), as straight as it comes,
        // whichever way the path itself then takes through the opening: how much shows, the knocks at the base and
        // how far the opening opens go by how close the first bone has come, not by where beside the spot it goes in.
        BuildPath(root, measured, length);
        var crossing = tableLength[Table] + Vector3.Dot(socket.Pos - measured, inward);
        if (measured != entrance)
            BuildPath(root, entrance, length);

        var pathLength = tableLength[Table];
        PathLength = MathF.Max(crossing, 0f);

        var stretch = 1f;
        if (crossing > length && length > 1e-5f)
            stretch = MathF.Min(MathF.Max(settings.MaxStretch, 1f), crossing / length);
        Stretch = stretch;
        var depth = Math.Clamp(length * stretch - crossing, 0f, length);
        BuildInside(socket, MathF.Max(length * stretch - pathLength, 0f) + 0.05f * length, socket.InsideRadius > 1e-5f ? socket.InsideRadius : InsideTurn * length);

        // Place every bone on the path at its own distance along the unbent chain.
        var along = 0f;
        for (var i = 0; i < n; i++)
        {
            ideal[i] = PointAt(along * stretch);
            along += restLength[i];
        }

        ideal[n] = PointAt(length * stretch);
        ideal[0] = root;

        // Joints only bend so far. A chain held back by that follows the path as well as it can.
        var maxBend = settings.MaxBendDegrees;
        placed[0] = root;
        var followed = Quaternion.Identity;
        for (var i = 0; i < n; i++)
        {
            var segment = ideal[i + 1] - ideal[i];
            var segmentLength = segment.Length();
            if (segmentLength < 1e-6f)
            {
                placed[i + 1] = placed[i];
                continue;
            }

            var direction = segment / segmentLength;
            if (maxBend > 0f && maxBend < 179f)
            {
                // Where this segment points if its bone simply follows the one before it.
                var carried = Vector3.Transform(restDir[i], followed);
                if (DeformMath.AngleDegrees(carried, direction) > maxBend)
                {
                    direction = DeformMath.TurnToward(carried, direction, maxBend);
                    BendLimited = true;
                }
            }

            placed[i + 1] = placed[i] + direction * segmentLength;
            followed = DeformMath.FromTo(restDir[i], direction);
        }

        if (BendLimited)
        {
            // The chain may have ended up beside the entrance instead of in it.
            var miss = DistanceToChain(p3, n);
            depth *= 1f - DeformMath.SmoothStep(0.08f * length, 0.25f * length, miss);
        }

        Depth = depth;
        TipEnd = placed[n];

        for (var i = 0; i < n; i++)
        {
            var bone = rest[i];
            var segment = placed[i + 1] - placed[i];
            var segmentLength = segment.Length();

            Quaternion turn;
            var scale = bone.Scale;

            if (restLength[i] > 1e-5f && segmentLength > 1e-6f)
            {
                turn = DeformMath.FromTo(restDir[i], segment / segmentLength);

                // Stretch along whichever of the bone's own axes runs down the chain.
                var ratio = segmentLength / restLength[i];
                if (MathF.Abs(ratio - 1f) > 1e-4f)
                {
                    switch (lengthAxis[i])
                    {
                        case 0: scale.X *= ratio; break;
                        case 1: scale.Y *= ratio; break;
                        default: scale.Z *= ratio; break;
                    }
                }
            }
            else
            {
                // No tip length to aim with: the last bone turns like the one before it.
                turn = i > 0 ? Bones[i - 1].Rot * Quaternion.Conjugate(rest[i - 1].Rot) : Quaternion.Identity;
            }

            Bones[i] = new Xform(placed[i], Quaternion.Normalize(turn * bone.Rot), scale);
            if (!Bones[i].IsFinite)
                return Fail("the result is not a valid number");
        }

        Girth = GirthAt(rest, n, stretch > 1e-5f ? PathLength / stretch : PathLength);

        var total = length * stretch;
        for (var k = 0; k < PathPoints; k++)
            Path[k] = PointAt(total * k / (PathPoints - 1));

        Problem = string.Empty;
        Valid = true;
        return true;
    }

    private bool Fail(string problem)
    {
        Problem = problem;
        Valid = false;
        return false;
    }

    /// <summary>
    /// How much the unbent chain, from its first bone to its tip, goes in through the opening: it passes the socket's
    /// spot within the opening (not at all from <see cref="ThroughNone"/> openings away), heading into the body there.
    /// 0 for a socket that does not say which way is into the body.
    /// </summary>
    private float ThroughOpening(ReadOnlySpan<Xform> rest, Vector3 socket, Vector3 restEnd)
    {
        if (acceptDir == Vector3.Zero || opening <= 1e-6f)
            return 0f;

        var n = rest.Length;
        var miss = float.MaxValue;
        var heading = Vector3.Zero;
        for (var i = 0; i < n; i++)
        {
            var a = rest[i].Pos;
            var b = i + 1 < n ? rest[i + 1].Pos : restEnd;
            var ab = b - a;
            var lengthSquared = ab.LengthSquared();
            if (lengthSquared < 1e-12f)
                continue;

            var t = Math.Clamp(Vector3.Dot(socket - a, ab) / lengthSquared, 0f, 1f);
            var gap = Vector3.Distance(socket, a + ab * t);
            if (gap < miss)
                (miss, heading) = (gap, ab);
        }

        if (heading == Vector3.Zero)
            return 0f;

        return (1f - DeformMath.SmoothStep(opening, ThroughNone * opening, miss))
               * (1f - DeformMath.SmoothStep(70f, 100f, DeformMath.AngleDegrees(heading, acceptDir)));
    }

    /// <summary>
    /// Where the path goes in, for a chain that counts as in all the way by <see cref="near"/>. A first bone past the
    /// entrance: where that is. A first bone short of the entrance: in the entrance, beside the spot toward the first
    /// bone, no further than the opening is wide while the first bone is clearly short of it; so the chain still goes
    /// in through the opening, never past it on the outside of the body. See <see cref="PastWiden"/>. It moves as
    /// smoothly as the first bone does, whichever way the chain points: a chain that runs almost along the entrance
    /// does not throw it far out to one side.
    /// </summary>
    private Vector3 EntranceFor(Vector3 socket, Vector3 root, Vector3 axis)
    {
        var offset = root - socket;
        if (near <= 0f)
            return socket;

        if (axis == Vector3.Zero)
            return socket + offset * near;

        // Beside the spot as far as the first bone is, in the plane of the entrance.
        var past = Vector3.Dot(offset, axis);
        var side = offset - axis * past;

        // Within the opening while the first bone is clearly short of the entrance; wider as it comes up to it and
        // goes past, where it is in the body beside the opening, and the way in begins where it is. Never all at
        // once: the limit holds back a little before it is reached, and widens from a little before the first bone
        // comes up, so where the chain goes in never turns back sharply as the first bone comes on.
        var sideMost = opening * PastSide + SoftRamp(past + opening, opening) * PastWiden;
        var sideLength = side.Length();
        if (sideLength > 1e-9f)
            side *= sideMost / MathF.Sqrt(sideLength * sideLength + sideMost * sideMost);

        return socket + (axis * SoftRamp(past, 0.5f * opening) + side) * near;
    }

    /// <summary> Nothing up to <paramref name="soft"/> below 0, as much as <paramref name="x"/> from <paramref name="soft"/> above it, and a smooth bend between. </summary>
    private static float SoftRamp(float x, float soft)
    {
        if (x <= -soft)
            return 0f;
        if (x >= soft)
            return x;
        return (x + soft) * (x + soft) / (4f * soft);
    }

    /// <summary> Thickness of the chain at a distance from its base, read from the bones' scale across the chain. </summary>
    private float GirthAt(ReadOnlySpan<Xform> rest, int n, float distanceFromBase)
    {
        var start = 0f;
        for (var i = 0; i < n; i++)
        {
            var end = start + restLength[i];
            if (distanceFromBase < end || i == n - 1)
            {
                var here = Across(rest[i].Scale, lengthAxis[i]);
                var next = i + 1 < n ? Across(rest[i + 1].Scale, lengthAxis[i + 1]) : here;
                var f = restLength[i] > 1e-6f ? Math.Clamp((distanceFromBase - start) / restLength[i], 0f, 1f) : 0f;
                var girth = here + (next - here) * f;
                return float.IsFinite(girth) ? Math.Clamp(girth, 0.1f, 10f) : 1f;
            }

            start = end;
        }

        return 1f;
    }

    private static float Across(Vector3 scale, int lengthAxis) => lengthAxis switch
    {
        0 => 0.5f * (MathF.Abs(scale.Y) + MathF.Abs(scale.Z)),
        1 => 0.5f * (MathF.Abs(scale.X) + MathF.Abs(scale.Z)),
        _ => 0.5f * (MathF.Abs(scale.X) + MathF.Abs(scale.Y)),
    };

    private float DistanceToChain(Vector3 point, int n)
    {
        var best = float.MaxValue;
        for (var i = 0; i < n; i++)
        {
            var a = placed[i];
            var ab = placed[i + 1] - a;
            var lengthSquared = ab.LengthSquared();
            var t = lengthSquared > 1e-12f ? Math.Clamp(Vector3.Dot(point - a, ab) / lengthSquared, 0f, 1f) : 0f;
            best = MathF.Min(best, Vector3.Distance(point, a + ab * t));
        }

        return best;
    }

    private Vector3 Bezier(float t)
    {
        var u = 1f - t;
        return p0 * (u * u * u) + p1 * (3f * u * u * t) + p2 * (3f * u * t * t) + p3 * (t * t * t);
    }

    /// <summary> The path from the first bone to where it goes in: it leaves the first bone the way the chain points, and arrives along <see cref="inward"/>. </summary>
    private void BuildPath(Vector3 root, Vector3 entrance, float length)
    {
        var handle = MathF.Min(0.4f * Vector3.Distance(entrance, root), 0.5f * length);
        p0 = root;
        p1 = root + restDir[0] * handle;
        p2 = entrance - inward * handle;
        p3 = entrance;
        BuildTable();
    }

    private void BuildTable()
    {
        tableLength[0] = 0f;
        var previous = p0;
        for (var k = 1; k <= Table; k++)
        {
            var point = Bezier(k / (float)Table);
            tableLength[k] = tableLength[k - 1] + Vector3.Distance(previous, point);
            previous = point;
        }
    }

    /// <summary>
    /// The way on inside, from the entrance: it sets off the way the chain arrives and turns, no tighter than
    /// <paramref name="radius"/>, onto the socket's own line through the body, or the way into the body where the
    /// socket gives no line. It aims, all along, at the place on that line a turn's width on from the nearest place
    /// on it, so it comes onto the line smoothly and keeps to it, and nothing about it changes all at once.
    /// </summary>
    private void BuildInside(in SocketTarget socket, float need, float radius)
    {
        insideStep = MathF.Max(need, 1e-5f) / InsideSteps;
        var turn = radius > 1e-6f ? MathF.Min(insideStep / radius * (180f / MathF.PI), 180f) : 180f;

        // The body's line: as the socket gives it, or from the entrance to its one point.
        ReadOnlySpan<Vector3> path = ReadOnlySpan<Vector3>.Empty;
        var count = socket.Channel != null ? Math.Clamp(socket.ChannelCount, 0, socket.Channel.Length) : 0;
        if (count >= 2)
        {
            path = socket.Channel.AsSpan(0, count);
        }
        else if (count == 1)
        {
            (line[0], line[1]) = (p3, socket.Channel![0]);
            path = line;
        }

        var position = p3;
        var direction = inward;
        inside[0] = position;
        for (var k = 1; k <= InsideSteps; k++)
        {
            var want = path.Length >= 2 ? Pursue(path, position, MathF.Max(radius, insideStep)) : acceptDir;
            if (want != Vector3.Zero)
                direction = DeformMath.TurnToward(direction, want, turn);

            position += direction * insideStep;
            inside[k] = position;
        }
    }

    /// <summary>
    /// Which way to go from a point to follow a line: toward the place on it <paramref name="ahead"/> on from the
    /// nearest place on it. The line runs on straight past both of its ends.
    /// </summary>
    private static Vector3 Pursue(ReadOnlySpan<Vector3> path, Vector3 from, float ahead)
    {
        var best = float.MaxValue;
        var at = 0f;
        var start = 0f;
        var last = path.Length - 1;
        for (var i = 0; i < last; i++)
        {
            var a = path[i];
            var ab = path[i + 1] - a;
            var length = ab.Length();
            if (length < 1e-6f)
                continue;

            var along = Vector3.Dot(from - a, ab) / length;
            if (i > 0 && along < 0f)
                along = 0f;
            if (i < last - 1 && along > length)
                along = length;

            var gap = Vector3.DistanceSquared(from, a + ab * (along / length));
            if (gap < best)
                (best, at) = (gap, start + along);
            start += length;
        }

        var to = OnPath(path, at + ahead) - from;
        return to.LengthSquared() > 1e-12f && float.IsFinite(to.X + to.Y + to.Z) ? Vector3.Normalize(to) : Vector3.Zero;
    }

    /// <summary> The point a distance along a line from its first point, before it or past its end along its first or last piece. </summary>
    private static Vector3 OnPath(ReadOnlySpan<Vector3> path, float distance)
    {
        var start = 0f;
        var last = path.Length - 1;
        for (var i = 0; i < last; i++)
        {
            var ab = path[i + 1] - path[i];
            var length = ab.Length();
            if (length < 1e-6f)
                continue;

            if (distance <= start + length || i == last - 1 || (distance < start && i == 0))
                return path[i] + ab * ((distance - start) / length);
            start += length;
        }

        return path[last];
    }

    /// <summary> The point at a given distance along the path: on the curve up to the socket, on along the way inside past it. </summary>
    private Vector3 PointAt(float distance)
    {
        var total = tableLength[Table];
        if (distance >= total)
        {
            var steps = (distance - total) / insideStep;
            if (steps >= InsideSteps)
                return inside[InsideSteps] + (inside[InsideSteps] - inside[InsideSteps - 1]) * (steps - InsideSteps);

            var at = (int)steps;
            return Vector3.Lerp(inside[at], inside[at + 1], steps - at);
        }
        if (distance <= 0f)
            return p0;

        var lo = 0;
        var hi = Table;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (tableLength[mid] <= distance)
                lo = mid;
            else
                hi = mid;
        }

        var span = tableLength[hi] - tableLength[lo];
        var f = span > 1e-9f ? (distance - tableLength[lo]) / span : 0f;
        return Bezier((lo + f) / Table);
    }
}
