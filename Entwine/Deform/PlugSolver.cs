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
}

/// <summary>
/// Bends a chain of bones along a smooth curve from its first bone to a socket, and reports how deep it reaches in.
/// Pure maths in one coordinate space (the plug character's model space); nothing here touches the game.
/// </summary>
/// <remarks>
/// The path is a cubic Bezier that leaves the first bone along the chain's own direction and arrives at the socket
/// along the socket's inward direction, then runs straight on inside the socket. Bones are placed along the path at
/// the distances they have in the unbent chain, so the chain keeps its length unless it has to stretch to reach.
/// A limit on the bend per joint can stop the chain short of the path; the depth then shrinks to match.
/// </remarks>
internal sealed class PlugSolver
{
    public const int MaxBones = 16;
    public const int PathPoints = 17;
    private const int Table = 32;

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

    private Vector3 p0, p1, p2, p3, inward;

    /// <summary>
    /// The first part of <see cref="Solve"/> on its own: how long the chain is, how far away and how far off its
    /// line the socket lies, and how strongly the plug would react to it. Enough to choose between sockets. Nothing
    /// is bent: the bones and the path keep what the last full solve left in them.
    /// </summary>
    public bool Assess(ReadOnlySpan<Xform> rest, in SocketTarget socket, in PlugSettings settings)
    {
        Valid = false;
        Engage = 0f;
        Depth = 0f;
        Stretch = 1f;
        Girth = 1f;
        BendLimited = false;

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

        var root = rest[0].Pos;
        var toSocket = socket.Pos - root;
        var distance = toSocket.Length();
        Distance = distance;
        var approach = distance > 1e-5f ? toSocket / distance : restDir[0];

        var restEnd = rest[n - 1].Pos + restDir[n - 1] * tip;
        var pointing = restEnd - root;
        AngleDegrees = distance > 1e-5f ? DeformMath.AngleDegrees(pointing, toSocket) : 0f;

        // How strongly to react: full inside the range and angle, fading out smoothly toward their limits.
        var range = MathF.Max(settings.RangeFactor, 0.01f) * length;
        var byDistance = 1f - DeformMath.SmoothStep(range * 0.85f, range, distance);
        var maxAngle = MathF.Max(settings.MaxAngleDegrees, 1f);
        var byAngle = 1f - DeformMath.SmoothStep(maxAngle * 0.8f, maxAngle, AngleDegrees);

        // A plug that comes at the socket from inside the body has no business going in.
        var byApproach = 1f;
        if (socket.HasAccept && distance > 1e-5f)
            byApproach = 1f - DeformMath.SmoothStep(95f, 125f, DeformMath.AngleDegrees(approach, socket.Accept));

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

        // The path.
        inward = socket.HasInward && socket.Inward.LengthSquared() > 1e-8f ? Vector3.Normalize(socket.Inward) : approach;

        var handle = MathF.Min(0.4f * distance, 0.5f * length);
        p0 = root;
        p1 = root + restDir[0] * handle;
        p2 = socket.Pos - inward * handle;
        p3 = socket.Pos;
        BuildTable();

        var pathLength = tableLength[Table];
        PathLength = pathLength;

        var stretch = 1f;
        if (pathLength > length && length > 1e-5f)
            stretch = MathF.Min(MathF.Max(settings.MaxStretch, 1f), pathLength / length);
        Stretch = stretch;
        var depth = Math.Clamp(length * stretch - pathLength, 0f, length);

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
            var miss = DistanceToChain(socket.Pos, n);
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

        Girth = GirthAt(rest, n, stretch > 1e-5f ? pathLength / stretch : pathLength);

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

    /// <summary> The point at a given distance along the path: on the curve up to the socket, straight on inside it. </summary>
    private Vector3 PointAt(float distance)
    {
        var total = tableLength[Table];
        if (distance >= total)
            return p3 + inward * (distance - total);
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
