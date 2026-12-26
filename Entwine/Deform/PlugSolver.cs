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

    /// <summary> How far the chain's skin lies from its line round a bone of scale 1, in the same units as the bones. 0: not known, and nothing of it is made thinner. </summary>
    public float SkinRadius;
}

internal struct SocketTarget
{
    public Vector3 Pos;

    /// <summary> Unit direction the plug arrives along and continues in. </summary>
    public Vector3 Inward;

    /// <summary> False: the plug goes straight in along its line of approach. </summary>
    public bool HasInward;

    /// <summary> Unit direction into the body. </summary>
    public Vector3 Accept;

    public bool HasAccept;

    /// <summary> The way on inside the body, as points to pass in turn: what is in keeps to the body's own line (up the spine, down the throat). Null or empty: it turns to <see cref="Accept"/> where there is one, and runs straight on otherwise. </summary>
    public Vector3[]? Channel;

    public int ChannelCount;

    /// <summary> How far the body reaches from each point of <see cref="Channel"/>, in the same units as the bones. </summary>
    public float[]? ChannelWidth;

    /// <summary> How tight the chain may turn inside this body, as the radius of the turn. 0: half a chain length. </summary>
    public float InsideRadius;

    /// <summary> 0 to 1: how far in the chain was a moment ago, at full strength. </summary>
    public float WasIn;

    /// <summary> 0 to 1: how much the chain is held in this socket, having been in it a moment ago at any depth. </summary>
    public float Held;

    /// <summary> How far beside the socket's spot the chain may cross the entrance, as half the opening's width, in the same units as the bones. 0. </summary>
    public float Opening;

    /// <summary> No deeper than this along the way in is there room, in the same units as the bones, however long the tube: what is longer is placed closer together. 0: as deep as the tube goes. </summary>
    public float RoomMost;

    /// <summary> The way in is narrow right from the opening, as a mouth is: what is too thick for the room inside is made thinner sooner. </summary>
    public bool NarrowSoon;

    /// <summary> The chain is shown this thin where it passes the opening's edge, against how thick it is (0 or 1: as it is), and how far along the chain from its first bone that is, in the same units as the bones. </summary>
    public float Squeeze, SqueezeAt;
}

/// <summary> Bends a chain of bones along a smooth curve from its first bone to a socket, and reports how deep it reaches in. </summary>
internal sealed class PlugSolver
{
    public const int MaxBones = 16;
    public const int PathPoints = 17;
    private const int Table = 32;
    private const int InsideSteps = 32;

    /// <summary> When a chain counts as in all the way, in chain lengths: the entrance lies less than <see cref="NearAhead"/> ahead of its first bone along the chain's own line (wholly so when not ahead at all), and no further from that bone than <see cref="NearFull"/> (not at all beyond <see cref="NearNone"/>): an entrance far behind the chain is simply behind it. </summary>
    private const float NearAhead = 0.35f, NearFull = 0.45f, NearNone = 0.7f;

    /// <summary> How far in a chain has to have been, a moment ago, to count as in all the way: not at all below the first, wholly from the second. </summary>
    private const float WasInFrom = 0.5f, WasInFull = 0.85f;

    /// <summary> How tight the chain turns inside a body that does not say, as the radius of the turn in chain lengths. </summary>
    private const float InsideTurn = 0.5f;

    /// <summary> Half the opening's width where the socket does not say (<see cref="SocketTarget.Opening"/>), in chain lengths. </summary>
    public const float OpeningShare = 0.08f;

    /// <summary> How far beyond the opening the animated chain may pass the socket's spot and still count as going through it, in opening half widths. </summary>
    private const float ThroughNone = 2.5f;

    /// <summary> How far beside the socket's spot the way in may begin, in opening half widths, for a first bone clearly short of the entrance. </summary>
    private const float PastSide = 1f, PastWiden = 4f;

    /// <summary> In a tube, the way in may differ from the opening's own way by the first freely, and by the second at the most, in degrees. </summary>
    private const float InwardFree = 25f, InwardMost = 35f;

    /// <summary> In a tube, what is in is as long as it is while it needs less than this share of the room there is; beyond, it is placed closer together. </summary>
    private const float RoomFree = 0.8f;

    /// <summary> In a tube, in opening half widths along the way in: how far in nothing is placed closer together, and by where a way in that begins beside the tube has come into it. </summary>
    private const float LeadIn = 3f, ThinFrom = 1f, ThinFull = 3f;

    /// <summary> The same two for a way in that is narrow right from its opening (see <see cref="SocketTarget.NarrowSoon"/>). </summary>
    private const float ThinSoonFrom = 0.3f, ThinSoonFull = 2.3f;

    /// <summary> In a way in that narrow, a bone is as thin as the tube asks sooner still: once the joint before it is this many opening half widths in. That comes over so many seconds and not over a distance, which a fast plug would pass in a frame (see <see cref="EaseThin"/>). </summary>
    private const float ThinSoonest = 0.9f;
    public const float ThinSoonTime = 0.06f;

    /// <summary> Of how far the body reaches from the tube's line, the chain's skin may use the first share; and a chain too thick for it is made as thin as the second. </summary>
    private const float TubeUse = 0.7f, ThinTo = 0.6f;

    /// <summary> In a tube, the way in is held back from the wall over the last of its room: this share of the room, or this many opening half widths where that is more. </summary>
    private const float WallShare = 0.15f, WallSoft = 0.5f;

    /// <summary> A bone held in the tube afterwards (see <see cref="Held"/>) may be this share further from the tube's line than the way in itself. </summary>
    private const float HoldOver = 0.15f;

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

    /// <summary> 0 to 1: how much the chain as the animation has it already goes in through the socket's opening, heading into the body: a body in its way it is not. </summary>
    public float Through { get; private set; }

    /// <summary> In a tube: how much room it had past the entrance, along its line, in the same units as the bones. 0 without a tube. </summary>
    public float Room { get; private set; }

    /// <summary> How far along the chain, as it is placed, the entrance is, in the same units as the bones. </summary>
    public float EntranceAt { get; private set; }

    /// <summary> In a tube: how long the part inside was placed against how long it is. 1: as long as it is. </summary>
    public float Short { get; private set; } = 1f;

    /// <summary> In a tube: how thick the thinnest bone was left against how thick it is. 1: none was made thinner. </summary>
    public float Thin { get; private set; } = 1f;

    /// <summary> In a tube: how thick each bone was left across the chain against how thick it is. </summary>
    public readonly float[] Thinned = new float[MaxBones];

    /// <summary> How near the skin of the neck it is in was found to be to each bone's line, in the chain's own units; 0 where that is not known. Set from outside; dropped by <see cref="EaseThin"/> with nothing solved. </summary>
    public readonly float[] SkinNear = new float[MaxBones];

    /// <summary> Of how near that skin is, the share the chain's skin may use. </summary>
    private const float NearUse = 0.85f;

    /// <summary> How much of what <see cref="ThinSoonest"/> asks each bone has by now, and how much it is to get. </summary>
    private readonly float[] sooner = new float[MaxBones], soonerWant = new float[MaxBones];

    /// <summary> Lets what <see cref="ThinSoonest"/> asks come and go over time: once a frame after <see cref="Solve"/>; with nothing solved it is dropped. </summary>
    public void EaseThin(bool solved, float dt)
    {
        var step = dt > 0f ? dt / ThinSoonTime : 1f;
        for (var i = 0; i < MaxBones; i++)
        {
            sooner[i] = solved ? sooner[i] + Math.Clamp(soonerWant[i] - sooner[i], -step, step) : 0f;
            if (!solved)
                SkinNear[i] = 0f;
        }
    }

    public Vector3 TipEnd { get; private set; }

    /// <summary> The bent bones, one per input bone. </summary>
    public readonly Xform[] Bones = new Xform[MaxBones];

    /// <summary> The path the chain aims for, from the first bone to the tip, for drawing. </summary>
    public readonly Vector3[] Path = new Vector3[PathPoints];

    private readonly float[] restLength = new float[MaxBones];
    private readonly Vector3[] restDir = new Vector3[MaxBones];
    private readonly int[] lengthAxis = new int[MaxBones];
    private readonly Vector3[] ideal = new Vector3[MaxBones + 1];
    private readonly Vector3[] placed = new Vector3[MaxBones + 1];
    private readonly float[] tableLength = new float[Table + 1];
    private readonly Vector3[] inside = new Vector3[Math.Max(InsideSteps, TubeSteps) + 1];
    private readonly Vector3[] line = new Vector3[2];
    private float insideStep;

    /// <summary> The most points of a tube that are used. </summary>
    private const int TubeMost = 16;

    /// <summary> How far along the tube's line, in tube widths, a place on it is evened out either way (see <see cref="EvenedAt"/>), and in how many steps the evened-out line is kept. </summary>
    private const float AnchorReach = 1f;
    private const int TubeTable = 64;

    /// <summary> The most steps the way in through a tube has. </summary>
    private const int TubeSteps = 48;

    private Vector3[]? tubeAt;
    private float[]? tubeWidth;
    private readonly float[] tubeAlong = new float[TubeMost];
    private readonly Vector3[] tubeLine = new Vector3[TubeTable + 1];
    private float tubeLineStep;
    private int tubeCount;
    private bool tubed, insideEnds;

    private float tubeSkin, tubeExtra, tubeLead, insideLead, insideRatio;

    private readonly float[] insideAlong = new float[TubeSteps + 1];
    private int insideCount;

    private readonly Vector3[] holdAt = new Vector3[MaxBones + 1];
    private readonly float[] holdRoom = new float[MaxBones + 1];
    private readonly float[] holdShare = new float[MaxBones + 1];
    private readonly float[] holdOwn = new float[MaxBones + 1];
    private readonly float[] aimShare = new float[MaxBones + 1];

    private Vector3 p0, p1, p2, p3, inward;

    private float near;
    private Vector3 acceptDir;
    private float opening;
    private bool narrowSoon;

    /// <summary> The first part of <see cref="Solve"/> on its own: how long the chain is. </summary>
    public bool Assess(ReadOnlySpan<Xform> rest, in SocketTarget socket, in PlugSettings settings)
        => MeasureChain(rest, settings) && AssessSocket(rest, socket, settings);

    private Vector3 chainRoot, chainEnd, chainPointing;

    /// <summary> How far beyond where a socket last counts for anything it has to lie to be <see cref="OutOfSight"/>: half as far again, so that rounding never decides. </summary>
    private const float OutOfSightShare = 1.5f;

    /// <summary> The part of <see cref="Assess"/> that is about the chain alone: how long it is and which way it points. </summary>
    public bool MeasureChain(ReadOnlySpan<Xform> rest, in PlugSettings settings)
    {
        Valid = false;
        Engage = 0f;
        Depth = 0f;
        Stretch = 1f;
        Girth = 1f;
        BendLimited = false;
        Through = 0f;
        Room = 0f;
        Short = 1f;
        Thin = 1f;
        Array.Fill(Thinned, 1f);
        tubed = false;

        var n = rest.Length;
        if (n < 2)
            return Fail("the chain needs at least two bones");
        if (n > MaxBones)
            return Fail($"the chain can have at most {MaxBones} bones");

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

    /// <summary> After <see cref="MeasureChain"/>: true for a socket at <paramref name="socket"/> that lies so far off that nothing about it counts but how far it is and at what angle (<see cref="AngleTo"/>): well beyond the chain's reach, beyond where it could count as in all the way, and further than the chain is long from an opening <paramref name="opening"/> wide, so the chain cannot pass through it. </summary>
    public bool OutOfSight(Vector3 socket, float opening, in PlugSettings settings, out float distance)
    {
        distance = (socket - chainRoot).Length();
        var length = Length;
        var range = MathF.Max(settings.RangeFactor, 0.01f) * length;
        var counts = MathF.Max(MathF.Max(range, NearNone * length), length + ThroughNone * MathF.Max(opening, OpeningShare * length));
        return float.IsFinite(distance) && distance >= OutOfSightShare * counts;
    }

    /// <summary> After <see cref="MeasureChain"/>, for a socket <see cref="OutOfSight"/>. </summary>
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

        acceptDir = socket.HasAccept && socket.Accept.LengthSquared() > 1e-8f ? Vector3.Normalize(socket.Accept) : Vector3.Zero;
        opening = socket.Opening > 1e-6f ? socket.Opening : OpeningShare * length;
        narrowSoon = socket.NarrowSoon;
        Through = ThroughOpening(rest, socket.Pos, restEnd);

        var upAt = acceptDir != Vector3.Zero ? 1f - DeformMath.SmoothStep(opening, ThroughNone * opening, -Vector3.Dot(root - socket.Pos, acceptDir)) : 0f;
        var ahead = Vector3.Dot(toSocket, restDir[0]);
        var held = Math.Clamp(socket.Held, 0f, 1f);
        near = (1f - DeformMath.SmoothStep(0f, NearAhead * length, ahead))
               * (1f - DeformMath.SmoothStep(NearFull * length, NearNone * length, distance))
               * MathF.Max(MathF.Max(DeformMath.SmoothStep(WasInFrom, WasInFull, socket.WasIn), held), Through * upAt);

        AngleDegrees = (distance > 1e-5f ? DeformMath.AngleDegrees(pointing, toSocket) : 0f) * (1f - near);

        var range = MathF.Max(settings.RangeFactor, 0.01f) * length;
        var byDistance = 1f - DeformMath.SmoothStep(range * 0.85f, range, distance);
        var maxAngle = MathF.Max(settings.MaxAngleDegrees, 1f);
        var byAngle = 1f - DeformMath.SmoothStep(maxAngle * 0.8f, maxAngle, AngleDegrees);

        byAngle += (1f - byAngle) * held;

        var byApproach = 1f;
        if (socket.HasAccept && distance > 1e-5f)
            byApproach = 1f - DeformMath.SmoothStep(95f, 125f, DeformMath.AngleDegrees(approach, socket.Accept));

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

        tubed = ReadTube(socket);

        inward = socket.HasInward && socket.Inward.LengthSquared() > 1e-8f ? Vector3.Normalize(socket.Inward) : approach;

        if (tubed)
            inward = KeptToOpening(inward);

        var entrance = socket.Pos;
        var measured = socket.Pos;
        if (near > 0f)
        {
            var mixed = Vector3.Lerp(inward, restDir[0], near);
            inward = mixed.LengthSquared() > 1e-6f ? Vector3.Normalize(mixed) : restDir[0];
            entrance = EntranceFor(socket.Pos, root, acceptDir);
            measured = Vector3.Lerp(socket.Pos, root, near);
        }

        BuildPath(root, measured, length);
        var crossing = tableLength[Table] + Vector3.Dot(socket.Pos - measured, inward);
        if (measured != entrance)
            BuildPath(root, entrance, length);

        var pathLength = tableLength[Table];
        EntranceAt = pathLength;
        PathLength = MathF.Max(crossing, 0f);

        var stretch = 1f;
        if (crossing > length && length > 1e-5f)
            stretch = MathF.Min(MathF.Max(settings.MaxStretch, 1f), crossing / length);
        Stretch = stretch;
        var depth = Math.Clamp(length * stretch - crossing, 0f, length);
        var need = MathF.Max(length * stretch - pathLength, 0f);
        var turnRadius = socket.InsideRadius > 1e-5f ? socket.InsideRadius : InsideTurn * length;
        if (tubed)
            BuildTube(need, turnRadius, SkinOf(rest, n, settings.SkinRadius), socket.RoomMost);
        else
            BuildInside(socket, need + 0.05f * length, turnRadius);

        var along = 0f;
        for (var i = 0; i < n; i++)
        {
            ideal[i] = tubed ? PlaceInTube(i, along * stretch, pathLength) : PointAt(along * stretch);
            along += restLength[i];
        }

        ideal[n] = tubed ? PlaceInTube(n, length * stretch, pathLength) : PointAt(length * stretch);
        ideal[0] = root;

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
            var bendMost = maxBend;
            if (tubed)
            {
                var aim = ideal[i + 1] - placed[i];
                if (aimShare[i + 1] > 0f && aim.LengthSquared() > 1e-12f)
                {
                    var mixed = Vector3.Lerp(direction, Vector3.Normalize(aim), aimShare[i + 1]);
                    if (mixed.LengthSquared() > 1e-8f)
                        direction = Vector3.Normalize(mixed);
                }

                if (bendMost > 0f && bendMost < 179f)
                    bendMost += (180f - bendMost) * holdShare[i];
            }

            if (bendMost > 0f && bendMost < 179f)
            {
                var carried = Vector3.Transform(restDir[i], followed);
                if (DeformMath.AngleDegrees(carried, direction) > bendMost)
                {
                    direction = DeformMath.TurnToward(carried, direction, bendMost);
                    BendLimited = true;
                }
            }

            placed[i + 1] = placed[i] + direction * segmentLength;
            if (tubed && holdShare[i + 1] > 0f)
            {
                for (var pass = 0; pass < 2; pass++)
                {
                    var went = HeldWithin(i + 1, placed[i + 1], holdShare[i + 1], holdRoom[i + 1]) - placed[i];
                    if (went.LengthSquared() > 1e-12f)
                        direction = Vector3.Normalize(went);
                    placed[i + 1] = placed[i] + direction * segmentLength;
                }
            }

            followed = DeformMath.FromTo(restDir[i], direction);
        }

        if (tubed)
        {
            for (var i = 0; i <= n; i++)
                holdOwn[i] = Vector3.Distance(placed[i], holdAt[i]);
            ThinInTube(rest, n, settings.SkinRadius, pathLength, socket.Pos);
        }
        else
        {
            for (var i = 0; i < n; i++)
                (Thinned[i], soonerWant[i]) = (1f, 0f);
        }

        SqueezeAtEdge(n, socket.Squeeze, socket.SqueezeAt);

        if (BendLimited)
        {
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

                if (Thinned[i] < 1f)
                {
                    var thin = Thinned[i];
                    switch (lengthAxis[i])
                    {
                        case 0: scale.Y *= thin; scale.Z *= thin; break;
                        case 1: scale.X *= thin; scale.Z *= thin; break;
                        default: scale.X *= thin; scale.Y *= thin; break;
                    }
                }
            }
            else
            {
                turn = i > 0 ? Bones[i - 1].Rot * Quaternion.Conjugate(rest[i - 1].Rot) : Quaternion.Identity;
            }

            Bones[i] = new Xform(placed[i], Quaternion.Normalize(turn * bone.Rot), scale);
            if (!Bones[i].IsFinite)
                return Fail("the result is not a valid number");
        }

        Girth = GirthAt(rest, n, stretch > 1e-5f ? PathLength / stretch : PathLength);

        var total = length * stretch;
        for (var k = 0; k < PathPoints; k++)
            Path[k] = PointAt(tubed ? AlongInTube(total * k / (PathPoints - 1), pathLength) : total * k / (PathPoints - 1));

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

    /// <summary> How much the unbent chain, from its first bone to its tip, goes in through the opening. </summary>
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

    /// <summary> Where the path goes in, for a chain that counts as in all the way by <see cref="near"/>. </summary>
    private Vector3 EntranceFor(Vector3 socket, Vector3 root, Vector3 axis)
    {
        var offset = root - socket;
        if (near <= 0f)
            return socket;

        if (axis == Vector3.Zero)
            return socket + offset * near;

        var past = Vector3.Dot(offset, axis);
        var side = offset - axis * past;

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

    /// <summary> The way on inside, from the entrance: it sets off the way the chain arrives and turns. </summary>
    private void BuildInside(in SocketTarget socket, float need, float radius)
    {
        insideEnds = false;
        insideStep = MathF.Max(need, 1e-5f) / InsideSteps;
        var turn = radius > 1e-6f ? MathF.Min(insideStep / radius * (180f / MathF.PI), 180f) : 180f;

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

    /// <summary> Which way to go from a point to follow a line: toward the place on it <paramref name="ahead"/> on from the nearest place on it. </summary>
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

    /// <summary> Takes the socket's tube for this solve, if it gives one: at least two points apart, each with a width. </summary>
    private bool ReadTube(in SocketTarget socket)
    {
        var points = socket.Channel;
        var widths = socket.ChannelWidth;
        if (points == null || widths == null)
            return false;

        var count = Math.Min(Math.Min(socket.ChannelCount, points.Length), Math.Min(widths.Length, TubeMost));
        if (count < 2)
            return false;

        tubeAlong[0] = 0f;
        for (var i = 1; i < count; i++)
            tubeAlong[i] = tubeAlong[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        if (!(tubeAlong[count - 1] > 1e-5f) || !float.IsFinite(tubeAlong[count - 1]))
            return false;

        (tubeAt, tubeWidth, tubeCount) = (points, widths, count);
        tubeLineStep = tubeAlong[count - 1] / TubeTable;
        for (var k = 0; k <= TubeTable; k++)
            tubeLine[k] = EvenedAt(k * tubeLineStep);
        return true;
    }

    /// <summary> The point so far along the tube's line from its first point, kept to its two ends. </summary>
    private Vector3 TubeAt(float along)
    {
        var points = tubeAt!;
        if (along <= 0f)
            return points[0];

        for (var i = 1; i < tubeCount; i++)
        {
            if (along <= tubeAlong[i])
            {
                var span = tubeAlong[i] - tubeAlong[i - 1];
                return span > 1e-9f ? Vector3.Lerp(points[i - 1], points[i], (along - tubeAlong[i - 1]) / span) : points[i];
            }
        }

        return points[tubeCount - 1];
    }

    /// <summary> A joint's own place on the tube's line, so far along it: on the line with its corners evened out (see <see cref="EvenedAt"/>), a curve without a corner of its own. </summary>
    private Vector3 AnchorAt(float along)
    {
        var steps = Math.Clamp(along / tubeLineStep, 0f, TubeTable);
        var k = Math.Min((int)steps, TubeTable - 1);
        var t = steps - k;
        var (b, c) = (tubeLine[k], tubeLine[k + 1]);
        var a = k > 0 ? tubeLine[k - 1] : b - (c - b);
        var d = k + 2 <= TubeTable ? tubeLine[k + 2] : c + (c - b);
        return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * (b - c) + d - a) * (t * t * t));
    }

    /// <summary> The tube's line with its corners evened out, so far along it. </summary>
    private Vector3 EvenedAt(float along)
    {
        var total = tubeAlong[tubeCount - 1];
        along = Math.Clamp(along, 0f, total);
        var reach = AnchorReach * WidthAt(along);
        var ends = MathF.Min(along, total - along);
        var half = ends < 2f * reach ? ends * (1f - ends / MathF.Max(4f * reach, 1e-9f)) : reach;
        if (!(half > 1e-6f))
            return TubeAt(along);

        var (from, to) = (along - half, along + half);
        var points = tubeAt!;
        var sum = Vector3.Zero;
        for (var i = 1; i < tubeCount; i++)
        {
            var a = MathF.Max(from, tubeAlong[i - 1]);
            var b = MathF.Min(to, tubeAlong[i]);
            if (b <= a)
                continue;

            var piece = tubeAlong[i] - tubeAlong[i - 1];
            sum += Vector3.Lerp(points[i - 1], points[i], piece > 1e-9f ? (0.5f * (a + b) - tubeAlong[i - 1]) / piece : 0f) * (b - a);
        }

        return sum / (to - from);
    }

    /// <summary> How far the chain's line may be from its own place on the tube's line, so far along the tube and so far in past the entrance. </summary>
    private float RoomAt(float along, float into)
    {
        var deep = DeformMath.SmoothStep(0f, tubeLead, into);
        var width = WidthAt(along);
        return width + (WallAt(along) - width) * deep + tubeExtra * (1f - deep);
    }

    /// <summary> How far the body reaches from the tube's line there. </summary>
    private float WidthAt(float along)
    {
        var widths = tubeWidth!;
        if (along <= 0f)
            return MathF.Max(widths[0], 0f);

        for (var i = 1; i < tubeCount; i++)
        {
            if (along <= tubeAlong[i])
            {
                var span = tubeAlong[i] - tubeAlong[i - 1];
                return MathF.Max(span > 1e-9f ? widths[i - 1] + (widths[i] - widths[i - 1]) * ((along - tubeAlong[i - 1]) / span) : widths[i], 0f);
            }
        }

        return MathF.Max(widths[tubeCount - 1], 0f);
    }

    /// <summary> How far the chain's line may be from the tube's there: the share of what the body has that the chain may use (<see cref="TubeUse"/>). </summary>
    private float WallAt(float along)
    {
        var width = WidthAt(along);
        if (!(width > 1e-9f))
            return 0f;

        return MathF.Max(TubeUse * width - tubeSkin * Fit(ThinTo * width / MathF.Max(tubeSkin, 1e-9f)), 0f);
    }

    /// <summary> How far along the tube the place on its evened-out line nearest to a point is, between two places on it. </summary>
    private float NearestOnTube(Vector3 point, float from, float to)
    {
        to = MathF.Min(to, tubeAlong[tubeCount - 1]);
        from = MathF.Max(from, 0f);
        if (to <= from)
            return from;

        var best = float.MaxValue;
        var at = from;
        var last = Math.Min((int)(to / tubeLineStep), TubeTable - 1);
        for (var k = Math.Min((int)(from / tubeLineStep), TubeTable - 1); k <= last; k++)
        {
            var a = tubeLine[k];
            var ab = tubeLine[k + 1] - a;
            var lengthSquared = ab.LengthSquared();
            var low = MathF.Max(from / tubeLineStep - k, 0f);
            var high = MathF.Min(to / tubeLineStep - k, 1f);
            var f = lengthSquared > 1e-14f ? Math.Clamp(Vector3.Dot(point - a, ab) / lengthSquared, low, MathF.Max(high, low)) : low;
            var gap = Vector3.DistanceSquared(point, a + ab * f);
            if (gap < best)
                (best, at) = (gap, (k + f) * tubeLineStep);
        }

        return at;
    }

    /// <summary> The same from a guess close by, in a few steps toward it, each the same sum. </summary>
    private float NearestOnTube(Vector3 point, float guess, float from, float to)
    {
        to = MathF.Min(to, tubeAlong[tubeCount - 1]);
        if (to <= from)
            return from;

        var at = Math.Clamp(guess, from, to);
        var reach = 0.5f * tubeLineStep;
        for (var pass = 0; pass < 3; pass++)
        {
            var way = (AnchorAt(at + reach) - AnchorAt(at - reach)) / (2f * reach);
            var lengthSquared = way.LengthSquared();
            if (!(lengthSquared > 1e-8f))
                break;

            at = Math.Clamp(at + Vector3.Dot(point - AnchorAt(at), way) / lengthSquared, from, to);
        }

        return at;
    }

    /// <summary> As it is up to <paramref name="free"/>; above that ever closer to 1 and never past it, without a step or a kink. </summary>
    private static float Eased(float x, float free)
    {
        if (x <= free)
            return x;

        var rest = 1f - free;
        return free + rest * (1f - MathF.Exp(-(x - free) / rest));
    }

    /// <summary> How thick a bone is left for the room there is, as a share of how thick it is. </summary>
    private static float Fit(float room)
    {
        if (room >= 1.2f)
            return 1f;
        if (room <= 0.8f)
            return MathF.Max(room, 0f);
        return 1f - 1.25f * (1.2f - room) * (1.2f - room);
    }

    /// <summary> How far the chain's skin lies from its line at its thickest bone, as its animation has it. </summary>
    private float SkinOf(ReadOnlySpan<Xform> rest, int n, float radius)
    {
        if (!(radius > 0f) || !float.IsFinite(radius))
            return 0f;

        var most = 0f;
        for (var i = 0; i < n; i++)
            most = MathF.Max(most, Across(rest[i].Scale, lengthAxis[i]));
        return float.IsFinite(most) ? radius * most : 0f;
    }

    /// <summary> The way in, no further off the opening's own way than a tube allows (<see cref="InwardMost"/>): as it is while it is close to that way, and held back softly beyond. </summary>
    private Vector3 KeptToOpening(Vector3 way)
    {
        var axis = acceptDir;
        for (var i = 1; axis == Vector3.Zero && i < tubeCount; i++)
        {
            var first = tubeAt![i] - tubeAt[0];
            if (first.LengthSquared() > 1e-10f)
                axis = Vector3.Normalize(first);
        }

        if (axis == Vector3.Zero)
            return way;

        var angle = DeformMath.AngleDegrees(axis, way);
        if (!(angle > InwardFree))
            return way;

        var span = InwardMost - InwardFree;
        return DeformMath.TurnToward(axis, way, InwardFree + span * (1f - MathF.Exp(-(angle - InwardFree) / span)));
    }

    /// <summary> The way on inside a tube, from the entrance: it sets off the way the chain arrives. </summary>
    private void BuildTube(float need, float radius, float skin, float most)
    {
        var total = tubeAlong[tubeCount - 1];
        var from = NearestOnTube(p3, 0f, total);
        var room = MathF.Max(total - from, 1e-5f);
        if (most > 0f)
            room = MathF.Min(room, MathF.Max(most, LeadIn * opening));
        Room = room;

        var reach = need <= RoomFree * room ? need : room * Eased(need / room, RoomFree);
        insideLead = MathF.Min(LeadIn * opening, 0.5f * reach);
        insideRatio = need - insideLead > 1e-6f ? Math.Clamp((reach - insideLead) / (need - insideLead), 0f, 1f) : 1f;
        Short = need > 1e-6f ? Math.Clamp(reach / need, 0f, 1f) : 1f;

        insideStep = MathF.Max(MathF.Max(0.5f * opening, room / TubeSteps), 1e-5f);
        insideCount = Math.Clamp((int)(reach / insideStep) + 2, 2, TubeSteps);
        insideEnds = true;

        (tubeSkin, tubeLead) = (skin, LeadIn * opening);
        tubeExtra = MathF.Max(Vector3.Distance(p3, AnchorAt(from)) - WidthAt(from), 0f);

        var position = p3;
        var direction = inward;
        var along = from;
        inside[0] = position;
        insideAlong[0] = along;
        for (var k = 1; k <= insideCount; k++)
        {
            var own = MathF.Min(radius, WidthAt(along));
            var tight = radius + (own - radius) * DeformMath.SmoothStep(0f, tubeLead, (k - 1) * insideStep);
            var ahead = tight;
            var off = position - AnchorAt(along);
            var far = off.Length();
            if (far > 1e-9f)
            {
                var outward = Vector3.Dot(direction, off) / far;
                if (outward > 0f)
                {
                    var gap = MathF.Max(RoomAt(along, (k - 1) * insideStep) - far, 0f);
                    tight = MathF.Min(tight, gap / MathF.Max(1f - MathF.Sqrt(MathF.Max(1f - outward * outward, 0f)), 1e-4f));
                }
            }

            tight = MathF.Max(tight, opening);
            var turn = MathF.Min(insideStep / tight * (180f / MathF.PI), 180f);
            var to = AnchorAt(MathF.Min(along + MathF.Max(ahead, insideStep), total)) - position;
            if (to.LengthSquared() > 1e-12f && float.IsFinite(to.X + to.Y + to.Z))
                direction = DeformMath.TurnToward(direction, Vector3.Normalize(to), turn);

            var next = position + direction * insideStep;
            along = NearestOnTube(next, along + insideStep, along, along + 3f * insideStep);
            insideAlong[k] = along;

            var anchor = AnchorAt(along);
            var wall = RoomAt(along, k * insideStep);
            var soft = Math.Clamp(WallSoft * opening, WallShare * wall, wall);
            off = next - anchor;
            far = off.Length();
            if (far > wall - soft && far > 1e-9f)
            {
                var let = soft > 1e-9f ? MathF.Exp(-(far - (wall - soft)) / soft) : 0f;
                next = anchor + off * ((wall - soft * let) / far);
                var across = off / far;
                var kept = direction - across * (MathF.Max(Vector3.Dot(direction, across), 0f) * (1f - let));
                if (kept.LengthSquared() > 1e-8f)
                    direction = Vector3.Normalize(kept);
            }

            position = next;
            inside[k] = position;
        }
    }

    /// <summary> How far along the path a place so far along the chain is put, in a tube: as far, up to a little behind the opening. </summary>
    private float AlongInTube(float distance, float entrance)
    {
        var into = distance - entrance;
        if (into <= 0.5f * insideLead || insideLead < 1e-6f)
            return distance;

        if (into >= 1.5f * insideLead)
            return entrance + insideLead + (into - insideLead) * insideRatio;

        var past = into - 0.5f * insideLead;
        return distance - (1f - insideRatio) * past * past / (2f * insideLead);
    }

    /// <summary> How far along the tube the way in is, so far past the entrance. </summary>
    private float TubeAlong(float into)
    {
        var steps = Math.Clamp(into / insideStep, 0f, insideCount);
        var k = Math.Min((int)steps, insideCount - 1);
        return insideAlong[k] + (insideAlong[k + 1] - insideAlong[k]) * (steps - k);
    }

    /// <summary> Where a joint (or the tip, the last) so far along the chain goes on the path in a tube. </summary>
    private Vector3 PlaceInTube(int joint, float distance, float entrance)
    {
        var onPath = AlongInTube(distance, entrance);
        var into = onPath - entrance;
        var along = TubeAlong(into);
        holdAt[joint] = AnchorAt(along);
        holdRoom[joint] = RoomAt(along, MathF.Max(into, 0f));
        holdShare[joint] = DeformMath.SmoothStep(0f, opening, into);
        aimShare[joint] = DeformMath.SmoothStep(-opening, opening, into);
        return PointAt(onPath);
    }

    /// <summary> How thick each bone is left in a tube: by as much thinner as the tube is narrower than it, there and on to the next joint. </summary>
    private void ThinInTube(ReadOnlySpan<Xform> rest, int n, float radius, float entrance, Vector3 spot)
    {
        var thinnest = 1f;
        var (thinFrom, thinFull) = narrowSoon ? (ThinSoonFrom, ThinSoonFull) : (ThinFrom, ThinFull);
        var known = radius > 0f && float.IsFinite(radius);
        var along = 0f;
        var before = 0f;
        for (var i = 0; i < n; i++)
        {
            (Thinned[i], soonerWant[i]) = (1f, 0f);
            var into = AlongInTube(along * Stretch, entrance) - entrance;

            var from = i == 0 ? along * Stretch - entrance : before;
            var past = acceptDir != Vector3.Zero
                ? MathF.Max(DeformMath.SmoothStep(0f, opening, Vector3.Dot(placed[Math.Max(i - 1, 0)] - spot, acceptDir)), DeformMath.SmoothStep(thinFull * opening, 1.5f * thinFull * opening, from))
                : 1f;
            before = along * Stretch - entrance;
            along += restLength[i];
            var next = AlongInTube(along * Stretch, entrance) - entrance;
            var own = known ? radius * Across(rest[i].Scale, lengthAxis[i]) : 0f;
            if (!(own > 1e-9f) || !float.IsFinite(own))
                continue;

            var room = MathF.Min(WidthAt(TubeAlong(into)), WidthAt(TubeAlong(next)));
            var share = DeformMath.SmoothStep(thinFrom * opening, thinFull * opening, from) * past;
            if (narrowSoon)
            {
                soonerWant[i] = DeformMath.SmoothStep(thinFrom * opening, ThinSoonest * opening, from) * past;
                share = MathF.Max(share, sooner[i]);
            }

            var fits = ThinTo * room;
            if (narrowSoon && SkinNear[i] > 0f)
                fits = MathF.Min(fits, NearUse * SkinNear[i]);

            var thin = 1f + (Fit(fits / own) - 1f) * share;
            Thinned[i] = Math.Clamp(thin, 0.05f, 1f);
            thinnest = MathF.Min(thinnest, Thinned[i]);
        }

        Thin = thinnest;
    }

    /// <summary> A joint this many of its own pieces short of the edge is as thin as the edge asks; one this many short is not thinner at all. </summary>
    private const float SqueezeNear = 0.8f, SqueezeFar = 2.2f;

    /// <summary> No bone's skin at an opening's edge is left thicker than the edge lets it be, nor any further in; outside, the chain gets its own thickness back over a couple of pieces. </summary>
    private void SqueezeAtEdge(int n, float squeeze, float at)
    {
        if (!(squeeze > 0f && squeeze < 1f) || !(at >= 0f))
            return;

        squeeze = Math.Clamp(squeeze, LinkEngine.MouthFitLeast, 1f);
        var along = 0f;
        for (var i = 0; i < n; i++)
        {
            var piece = MathF.Max(restLength[i] * Stretch, 1e-4f);
            var share = DeformMath.SmoothStep(at - SqueezeFar * piece, at - SqueezeNear * piece, along);
            Thinned[i] = MathF.Min(Thinned[i], 1f + (squeeze - 1f) * share);
            Thin = MathF.Min(Thin, Thinned[i]);
            along += piece;
        }
    }

    /// <summary> How far in past the opening a bone begins to be as thin as the real skin round it asks, and from where it is wholly, in opening half widths, told by the place halfway to the joint
    /// before it (the third), which is how far out it carries the chain's skin: so what is seen at the opening keeps its own thickness. </summary>
    private const float SkinFrom = 0f, SkinFull = 1.2f, SkinBack = 0.5f;

    /// <summary> Of how deep the chain's line lies under the real skin, the share the chain's own skin may take up, and how much of that depth is left free besides, in opening half widths. </summary>
    private const float SkinUse = 0.7f, SkinFree = 0.25f;

    /// <summary> After <see cref="Solve"/>: how much a bone goes by the real skin round it, 0 (outside, or at the opening) to 1. </summary>
    public float SkinShare(int bone)
    {
        if (!Valid || bone < 1)
            return 0f;

        var before = 0f;
        for (var i = 0; i < bone; i++)
            before += i + 1 < bone ? restLength[i] : SkinBack * restLength[i];
        return DeformMath.SmoothStep(SkinFrom * opening, SkinFull * opening, before * Stretch - PathLength);
    }

    /// <summary> After <see cref="Solve"/>: makes a bone thinner still where the real skin asks it. "own": how far the chain's skin stands from its line there; "under": how deep that line lies
    /// under the other body's skin (0 or less: out of it), both in the units of the bones; "counts": how much that skin counts by now, 0 to 1. </summary>
    public void ThinToSkin(int bone, float own, float under, float counts = 1f)
    {
        if (!Valid || bone < 0 || bone >= MaxBones || !(own > 1e-9f) || !float.IsFinite(own) || !float.IsFinite(under))
            return;

        var share = SkinShare(bone) * Math.Clamp(counts, 0f, 1f);
        if (!(share > 0f))
            return;

        var fits = MathF.Max(SkinUse * under - SkinFree * opening, 0f);
        var thin = Math.Clamp(1f + (Fit(fits / own) - 1f) * share, 0.05f, 1f);
        if (thin >= Thinned[bone])
            return;

        var by = thin / Thinned[bone];
        var scale = Bones[bone].Scale;
        Bones[bone].Scale = lengthAxis[bone] switch
        {
            0 => scale with { Y = scale.Y * by, Z = scale.Z * by },
            1 => scale with { X = scale.X * by, Z = scale.Z * by },
            _ => scale with { X = scale.X * by, Y = scale.Y * by },
        };
        Thinned[bone] = thin;
        Thin = MathF.Min(Thin, thin);
    }

    /// <summary> How much thicker a bone's scale makes the chain across. </summary>
    public float AcrossOf(int bone, Vector3 scale) => Across(scale, lengthAxis[bone]);

    /// <summary> True after a solve in a tube: <see cref="Held"/> has something to hold a bone to. </summary>
    public bool Tubed => Valid && tubed;

    /// <summary> After a solve in a tube: a joint of the chain (or its tip, the one after the last) that was put somewhere else than the solve has it. </summary>
    public Vector3 Held(int joint, Vector3 point, float strength)
    {
        if (!Valid || !tubed || strength <= 0f || joint < 0 || joint > MaxBones)
            return point;

        return HeldWithin(joint, point, holdShare[joint] * MathF.Min(strength, 1f), MathF.Max(holdRoom[joint], holdOwn[joint]));
    }

    /// <summary> A point brought back toward a joint's own place on the tube's line, by <paramref name="share"/>, where it is further from it than <paramref name="room"/>. </summary>
    private Vector3 HeldWithin(int joint, Vector3 point, float share, float room)
    {
        if (share <= 0f)
            return point;

        var off = point - holdAt[joint];
        var far = off.Length();
        if (far <= room || !(far > 1e-9f))
            return point;

        var over = HoldOver * room + 0.15f * opening;
        var kept = room + over * (1f - MathF.Exp(-(far - room) / over));
        return Vector3.Lerp(point, holdAt[joint] + off * (kept / far), share);
    }

    /// <summary> The point at a given distance along the path: on the curve up to the socket, on along the way inside past it. </summary>
    private Vector3 PointAt(float distance)
    {
        var total = tableLength[Table];
        if (distance >= total)
        {
            var steps = (distance - total) / insideStep;
            if (insideEnds)
            {
                if (steps >= insideCount)
                    return inside[insideCount];

                var k = (int)steps;
                var t = steps - k;
                var (b, c) = (inside[k], inside[k + 1]);
                var a = k > 0 ? inside[k - 1] : b - inward * insideStep;
                var d = k + 2 <= insideCount ? inside[k + 2] : c + (c - b);
                return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * (b - c) + d - a) * (t * t * t));
            }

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
