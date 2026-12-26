using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> A rounded stick standing in for part of a body, in the world: from A to B, as thick as the radius at each end. </summary>
internal readonly record struct BodyCapsule(Vector3 A, Vector3 B, float RadiusA, float RadiusB);

internal sealed partial class PlugState
{
    /// <summary> The free chain's bones in its own body's model space, while it shows anything else than the animation (<see cref="FreeShown"/>). </summary>
    public readonly Xform[] Free = new Xform[PlugSolver.MaxBones];
    public bool FreeShown;

    /// <summary> Where the free chain's tip is, in its own body's model space, while it shows. </summary>
    public Vector3 FreeTip;

    /// <summary> What follows is worked out from the frames before: false starts it over. </summary>
    public bool FreeValid;

    /// <summary> Where its body was, how it was turned and how fast it went, last step, in the world: a plug keeps a little of that as its body turns or changes pace. </summary>
    public Vector3 FreeRootAt, FreeRootPace;
    public Quaternion FreeRootTurn = Quaternion.Identity;
    public bool FreeRootSeen;

    /// <summary> How far the whole plug trails its body's turns, as a turn about its base (axis times angle in radians, in its body's space), and how fast that changes. </summary>
    public Vector3 LagTurn, LagSpin;

    /// <summary> Bent out of a body's way as one piece: which way its tip goes. </summary>
    public Vector3 BendNow, BendPace, BendAim, BendShaft;

    /// <summary> The way round its shaft it took when a body straight ahead met it, while it folds out of that body that way; zero otherwise. </summary>
    public Vector3 BendSeedWay;

    /// <summary> The way round its shaft it was last bent a good deal: met again soon after, it takes that way again. </summary>
    public Vector3 BendLastWay;

    /// <summary> In a body this step, by its skin, so the body pushes on it. </summary>
    public bool BendPressed;

    /// <summary> How far the whole shaft is bent, in radians. </summary>
    public float Bend => BendNow.Length();

    /// <summary> Up against a body this frame; whether the log was told, so it is told once a touch; and how long it has been free since, in seconds. </summary>
    public bool Touching, TouchNoted;
    public float FreeFor;

    /// <summary> The bodies in its way last step, in its body's space, and whose stick each was: how fast each comes at it. </summary>
    public readonly BodyCapsule[] SeenCapsules = new BodyCapsule[LinkEngine.FreeSeenMost];
    public readonly Member?[] SeenOwners = new Member?[LinkEngine.FreeSeenMost];
    public readonly int[] SeenIndex = new int[LinkEngine.FreeSeenMost];
    public int SeenCount;
}

internal sealed partial class Member
{
    /// <summary> This body as rounded sticks for plugs to bend against, in the world, worked out once a step and only when asked: the trunk, then the thighs. </summary>
    public readonly BodyCapsule[] Capsules = new BodyCapsule[3];
    public int CapsuleCount;
    public long CapsuleStep = -1;
}

internal sealed partial class LinkEngine
{
    /// <summary> How far a plug's skin lies out from its bones' line, in its body's own measure (metres on a body of usual size): it lies on a body by that, not by its middle. </summary>
    private const float PlugThickness = 0.015f;

    /// <summary> How far the trunk and the top of a thigh stand out from their bones where the body's places do not say, in metres on a body of usual size. </summary>
    private const float TrunkGuess = 0.11f, ThighGuess = 0.075f, KneeShare = 0.7f;

    /// <summary> A base that moved further than this in one step was put somewhere (a body placed elsewhere): the plug starts over there, in metres. </summary>
    private const float FreeJump = 0.3f;

    /// <summary> A body further than this beyond a plug's length from its base is not looked at, in metres. </summary>
    private const float FreeLooksFor = 0.5f;

    /// <summary> The share of a bend its base joint takes; the rest goes to the joints after it, less the nearer the tip, as a firm shaft bends under a push. </summary>
    private const float BendShare = 0.55f;

    /// <summary> However far its joints may bend, a whole plug bends no further than this, in radians (120 degrees). </summary>
    private const float BendMost = 2.0944f;

    /// <summary> The fastest a plug's tip moves, in metres a second on a body of usual size: a body coming fast moves it no faster. </summary>
    private const float BendTipSpeedMost = 0.75f;

    /// <summary> How briskly a bent plug comes back once nothing holds it there, in radians a second: a little slower the softer it is set. </summary>
    private const float BendBack = 9f, BendBackSoft = 5f;

    /// <summary> Bent less than this, not moving, and nothing in its way, a plug is as its animation has it, in radians. </summary>
    private const float BendAtRest = 1e-4f;

    /// <summary> The most a plug trails its body's turns, in radians (30 degrees). </summary>
    private const float LagMost = 0.5236f;

    /// <summary> Trailing less than this and hardly turning, a plug is as its animation has it, in radians and radians a second. </summary>
    private const float LagAtRest = 5e-4f, LagSpinAtRest = 5e-3f;

    /// <summary> How hard a body pushes back on a plug in it against how firmly the plug keeps its shape, per square metre in its body's measure. </summary>
    private const float BodyFirm = 1e5f;

    /// <summary> How far into a body a plug's skin may be right at its base without being pushed, in metres in its body's measure, less and less out to this far along it. </summary>
    private const float BaseGive = 0.025f, BaseGiveFor = 0.06f;

    /// <summary> How much more a plug resists bending to the side than up or down, and down than up: lying against a body, it leans that way. </summary>
    private const float SideStiff = 1.3f, DownStiff = 1.04f;

    /// <summary> What a way out to the side, or down, costs more than one up when a touch begins, in radians of bend: up, unless another way needs clearly less. </summary>
    private const float SeedSide = 0.35f, SeedDown = 0.02f;

    /// <summary> Met by a body straight ahead within this many seconds of being free, a plug leans to the way it was last bent. </summary>
    private const float SeedRemembers = 2f;

    /// <summary> A body pushing a plug's skin across its shaft by at least this share of the push shows it the way out by itself. </summary>
    private const float SeedAcross = 0.5f;

    /// <summary> How firmly a plug with next to no bend is pulled toward a way out of a body straight ahead, against its own stiffness: as firmly as a body pushes, so it goes at once. </summary>
    private const float SeedFirm = 5e3f;

    /// <summary> A touch begins where the plug, bent less than this (radians), would go into a body. </summary>
    private const float BendSeedBelow = 0.15f;

    private const int BendWays = 8;

    /// <summary> A way out costs this much more for every radian squared it is from the bend the plug has: of two near alike, it keeps to the one it took. </summary>
    private const float BendKeep = 1f;

    /// <summary> The least bend that clears every body one way is looked for on a fixed grid out to the most it bends: this many steps, each halved this many times. </summary>
    private const int BendSteps = 12, BendHalvings = 4;

    /// <summary> Moved less than this in a frame (radians), and hardly moving, a plug is kept just as it was, so one held still is still to the bit. </summary>
    private const float BendStill = 1e-5f;

    /// <summary> Bent its most and pressed on, a plug may turn round its shaft this many times faster than it otherwise moves: it gets out of the way the sooner. </summary>
    private const float RoundFaster = 2f;

    /// <summary> How quickly a plug gathers pace, in its fastest pace each second: from still to its fastest in a tenth of a second. </summary>
    private const float BendQuicken = 40f;

    /// <summary> How hard skin holds on skin: a plug pressed against a body slides along it only when pushed along harder than this share of how hard the body presses on it. </summary>
    private const float SkinGrip = 0.5f;

    /// <summary> How many small steps a second a plug's bend is worked out in, whatever the frame rate, so it moves the same at any. </summary>
    private const float MoveSteps = 240f;

    /// <summary> A touch begins where the plug, not bent, would be this far into a body (in metres in its body's measure), and lasts while it would be in at all. </summary>
    private const float TouchDepth = 0.001f;

    private readonly List<BodyCapsule> freeCapsules = new(), freeAhead = new();

    /// <summary> Whose stick each of <see cref="freeCapsules"/> is, and which of its sticks. </summary>
    private readonly List<(Member Owner, int Index)> freeCapsuleOwners = new();

    /// <summary> How many sticks a plug remembers from one step to the next, to tell how fast they come at it. </summary>
    internal const int FreeSeenMost = 16;

    /// <summary> How far ahead a plug looks at the bodies coming at it, in seconds. </summary>
    private const float FreeLookAhead = 0.1f, FreeSeenFastest = 4f, FreeSeenSlowest = 0.02f;

    /// <summary> The bodies a plug could go into this step, which are no obstacle for it: filled while its sockets are chosen. </summary>
    private readonly List<Member> freeSkips = new();

    /// <summary> The plug as it is when nothing holds it: a little behind its body's turns and changes of pace, and bent out of the bodies it would go into. </summary>
    private void UpdateFree(PlugState plug, List<Member> members, List<Member> skips, bool want, float dt)
    {
        plug.FreeShown = false;
        var owner = plug.Owner;
        var n = plug.Count;
        if (!want || !Bends(plug.Setup) || owner.Editor is not { } editor || n < 2 || n > PlugSolver.MaxBones || dt <= 0f)
        {
            ForgetFree(plug);
            plug.FreeRootSeen = false;
            NoteTouch(plug, false, 1f);
            return;
        }

        Span<Vector3> rest = stackalloc Vector3[n + 1];
        for (var i = 0; i < n; i++)
            rest[i] = plug.Rest[i].Pos;
        rest[n] = RestTip(plug);
        var total = 0f;
        for (var i = 0; i < n; i++)
        {
            var length = Vector3.Distance(rest[i], rest[i + 1]);
            if (!(length > 1e-5f) || !float.IsFinite(length))
            {
                ForgetFree(plug);
                return;
            }

            total += length;
        }

        var rootAt = editor.RootPosition;
        var rootTurn = editor.RootRotation;
        var rootPace = plug.FreeValid && plug.FreeRootSeen ? (rootAt - plug.FreeRootAt) / dt : Vector3.Zero;
        var jumped = plug.FreeRootSeen && Vector3.Distance(rootAt, plug.FreeRootAt) > FreeJump;
        var turnedBy = plug.FreeRootSeen ? Quaternion.Normalize(Quaternion.Conjugate(rootTurn) * plug.FreeRootTurn) : Quaternion.Identity;
        var paceChange = plug.FreeRootSeen ? rootPace - plug.FreeRootPace : Vector3.Zero;
        (plug.FreeRootAt, plug.FreeRootTurn, plug.FreeRootPace, plug.FreeRootSeen) = (rootAt, rootTurn, jumped ? Vector3.Zero : rootPace, true);

        if (plug.Weight >= 0.999f)
        {
            ForgetFree(plug);
            plug.FreeValid = true;
            NoteTouch(plug, false, 1f);
            return;
        }

        var first = !plug.FreeValid || jumped;
        if (first)
        {
            ForgetFree(plug);
            plug.FreeValid = true;
            turnedBy = Quaternion.Identity;
            paceChange = Vector3.Zero;
        }

        var on = plug.Setup.FreeBend;
        var softness = Math.Clamp(plug.Setup.Softness, 0f, 1f);
        var scale = MathF.Max(editor.WorldPerModel, 1e-4f);
        Trail(plug, rest, on ? turnedBy : Quaternion.Identity, on ? paceChange : Vector3.Zero, rootTurn, scale, softness, dt);

        Span<Vector3> pieces = stackalloc Vector3[n];
        Span<float> lengths = stackalloc float[n];
        var lag = Turn(plug.LagTurn);
        for (var i = 0; i < n; i++)
        {
            pieces[i] = Vector3.Transform(rest[i + 1] - rest[i], lag);
            lengths[i] = pieces[i].Length();
        }

        Span<float> along = stackalloc float[n];
        Shares(along);
        var maxBend = plug.Setup.MaxBend;
        var most = maxBend > 0f && maxBend < 179f ? MathF.Min(maxBend * DeformMath.RadiansPerDegree / BendShare, BendMost) : BendMost;

        var shaft = Vector3.Normalize(pieces[0]);
        if (shaft != plug.BendShaft)
        {
            plug.BendNow = KeepAcross(plug.BendNow, shaft);
            plug.BendPace = KeepAcross(plug.BendPace, shaft);
            plug.BendSeedWay = KeepAcross(plug.BendSeedWay, shaft);
            plug.BendLastWay = KeepAcross(plug.BendLastWay, shaft);
            plug.BendShaft = shaft;
        }

        var bendSpeedMost = BendTipSpeedMost / MathF.Max(total * scale, 0.02f);
        Span<Stick> sticksNow = stackalloc Stick[FreeSticksMost];
        Span<Stick> sticksSoon = stackalloc Stick[FreeSticksMost];
        int nowCount = 0, soonCount = 0;
        if (on)
        {
            var bodies = GatherCapsules(plug, members, skips, editor.ToWorld(rest[0]), total * scale);
            for (var c = 0; c < bodies.Count; c++)
            {
                var world = bodies[c];
                bodies[c] = new BodyCapsule(editor.ToModel(world.A), editor.ToModel(world.B), world.RadiusA / scale, world.RadiusB / scale);
            }

            var ahead = LookAhead(plug, bodies, first ? 0f : dt, scale);

            var reach = total + PlugThickness;
            nowCount = Sticks(bodies, rest[0], reach, sticksNow);
            soonCount = ahead != null ? Sticks(ahead, rest[0], reach, sticksSoon) : 0;
        }
        else
        {
            ForgetSeen(plug, 0);
        }

        var allowance = nowCount > 0 ? MathF.Max(0f, Depth(rest[0], sticksNow[..nowCount])) : 0f;
        var shape = new FreeShape(rest[0], pieces, lengths, along, shaft, sticksNow[..nowCount], sticksSoon[..soonCount], allowance, most);
        var bodiesNear = nowCount + soonCount > 0;
        var touching = bodiesNear && shape.Overlap(Vector3.Zero, soon: false) > (plug.Touching ? 0f : TouchDepth);

        var firm = BendBack + (BendBackSoft - BendBack) * softness;
        var seed = Vector3.Zero;
        var was = plug.BendNow;
        if (first)
        {
            (plug.BendNow, plug.BendPace) = (Vector3.Zero, Vector3.Zero);
            for (var k = 0; bodiesNear && k < 20; k++)
            {
                seed = Seed(plug, shape, plug.BendNow);
                Move(plug, shape, seed, firm, float.MaxValue, 0.05f);
            }

            plug.BendPace = Vector3.Zero;
        }
        else
        {
            if (bodiesNear)
                seed = Seed(plug, shape, plug.BendNow);
            else
                plug.BendSeedWay = Vector3.Zero;
            Move(plug, shape, seed, firm, bendSpeedMost, dt);

            if (Vector3.Distance(plug.BendNow, was) < BendStill && plug.BendPace.Length() * dt < BendStill && bodiesNear && shape.Overlap(was, soon: true) > -TouchDepth)
                (plug.BendNow, plug.BendPace) = (was, Vector3.Zero);
        }

        plug.BendAim = seed;
        plug.BendPressed = bodiesNear && shape.Overlap(plug.BendNow, soon: true) > 0f;
        if (plug.BendNow.Length() > BendSeedBelow)
            plug.BendLastWay = Vector3.Normalize(plug.BendNow);
        NoteTouch(plug, touching, dt);
        if (!plug.BendPressed && seed == Vector3.Zero && plug.BendNow.Length() < BendAtRest && plug.BendPace.Length() < BendAtRest / dt)
            (plug.BendNow, plug.BendPace) = (Vector3.Zero, Vector3.Zero);

        if (plug.BendNow == Vector3.Zero && plug.LagTurn == Vector3.Zero && plug.LagSpin == Vector3.Zero)
            return;

        var bend = plug.BendNow.Length();
        var axis = bend > 0f ? BendAxis(shaft, plug.BendNow) : Vector3.UnitX;
        var at = rest[0];
        for (var i = 0; i < n; i++)
        {
            var turn = bend > 0f ? Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis, bend * along[i]) * lag) : lag;
            var animated = plug.Rest[i];
            plug.Free[i] = new Xform(at, Quaternion.Normalize(turn * animated.Rot), animated.Scale);
            if (!PoseEditor.CanWrite(plug.Free[i]))
                return;

            at += Vector3.Transform(rest[i + 1] - rest[i], turn);
        }

        plug.FreeTip = at;
        plug.FreeShown = true;
    }

    /// <summary> With next to no bend, a body straight ahead pushes a plug back along its shaft and shows it no way out of its own. </summary>
    private static Vector3 Seed(PlugState plug, in FreeShape shape, Vector3 bend)
    {
        if (plug.BendSeedWay != Vector3.Zero)
        {
            if (shape.Overlap(Vector3.Zero, soon: true) > 0f && shape.Overlap(bend, soon: true) > 0f)
            {
                var need = shape.Need(plug.BendSeedWay);
                if (need < shape.Most)
                    return plug.BendSeedWay * need;
            }

            plug.BendSeedWay = Vector3.Zero;
        }

        if (bend.Length() >= BendSeedBelow || shape.Overlap(Vector3.Zero, soon: true) <= 0f || shape.AcrossShare(bend) >= SeedAcross)
            return Vector3.Zero;

        var target = Vector3.Zero;
        var cheapest = float.MaxValue;
        for (var k = 0; k < BendWays; k++)
        {
            var angle = MathF.Tau * k / BendWays;
            var way = shape.Up * MathF.Cos(angle) + shape.Side * MathF.Sin(angle);
            var need = shape.Need(way);
            var tried = way * need;
            var up = MathF.Cos(angle);
            var cost = need + SeedSide * (1f - MathF.Abs(up)) + SeedDown * (1f - up) + BendKeep * Vector3.DistanceSquared(tried, bend);
            if (plug.BendLastWay != Vector3.Zero && plug.FreeFor < SeedRemembers)
                cost += SeedSide * (1f - Vector3.Dot(way, plug.BendLastWay));
            if (cost < cheapest)
                (cheapest, target, plug.BendSeedWay) = (cost, tried, way);
        }

        return target;
    }

    /// <summary> A frame of the bend, in small steps of the same length at any frame rate. </summary>
    private static void Move(PlugState plug, in FreeShape shape, Vector3 toward, float firm, float speedMost, float dt)
    {
        var quickenMost = speedMost * BendQuicken;
        var steps = Math.Clamp((int)MathF.Ceiling(dt * MoveSteps), 1, 32);
        var h = dt / steps;
        var bend = plug.BendNow;
        var pace = plug.BendPace;
        for (var k = 0; k < steps; k++)
        {
            shape.Forces(bend, toward, firm * firm, out var slopeUp, out var slopeSide, out var curveUp, out var curveSide, out var curveBoth, out var pushUp, out var pushSide);
            var (holdUp, holdSide) = shape.Holding(bend, firm);
            var a = 1f + h * holdUp + h * h * curveUp;
            var c = 1f + h * holdSide + h * h * curveSide;
            var b = h * h * curveBoth;
            var paceUp = Vector3.Dot(pace, shape.Up) - h * slopeUp;
            var paceSide = Vector3.Dot(pace, shape.Side) - h * slopeSide;
            var det = a * c - b * b;
            var next = shape.Up * ((c * paceUp - b * paceSide) / det) + shape.Side * ((a * paceSide - b * paceUp) / det);

            var size = bend.Length();
            var fastest = speedMost;
            if (size >= shape.Most * 0.999f && Vector3.Dot(bend + next * h, bend) > size * shape.Most)
            {
                fastest *= RoundFaster;
                var (outUp, outSide) = (Vector3.Dot(bend, shape.Up) / size, Vector3.Dot(bend, shape.Side) / size);
                var (roundUp, roundSide) = (-outSide, outUp);
                var along = 1f + h * (holdUp * roundUp * roundUp + holdSide * roundSide * roundSide) + h * h * (curveUp * roundUp * roundUp + 2f * curveBoth * roundUp * roundSide + curveSide * roundSide * roundSide);
                var round = (roundUp * paceUp + roundSide * paceSide) / along;

                next = (shape.Up * roundUp + shape.Side * roundSide) * round;
            }
            else
            {
                var push = MathF.Sqrt(pushUp * pushUp + pushSide * pushSide);
                if (push > 0f)
                {
                    var (alongUp, alongSide) = (pushSide / push, -pushUp / push);
                    var slide = Vector3.Dot(next, shape.Up) * alongUp + Vector3.Dot(next, shape.Side) * alongSide;
                    var held = MathF.Min(MathF.Abs(slide), SkinGrip * push * h) * MathF.Sign(slide);
                    next -= (shape.Up * alongUp + shape.Side * alongSide) * held;
                }
            }

            var quickest = MathF.Min(fastest, pace.Length() + quickenMost * h);
            pace = next;
            if (pace.Length() > quickest)
                pace *= quickest / pace.Length();

            bend += pace * h;
            size = bend.Length();
            if (size > shape.Most)
            {
                bend *= shape.Most / size;
                var outward = bend / shape.Most;
                var going = Vector3.Dot(pace, outward);
                if (going > 0f)
                    pace -= outward * going;
            }
        }

        if (!float.IsFinite(bend.X + bend.Y + bend.Z + pace.X + pace.Y + pace.Z))
            (bend, pace) = (Vector3.Zero, Vector3.Zero);
        (plug.BendNow, plug.BendPace) = (bend, pace);
    }

    /// <summary> The bodies in the plug's way as they will be <see cref="FreeLookAhead"/> from now. </summary>
    private List<BodyCapsule>? LookAhead(PlugState plug, List<BodyCapsule> bodies, float dt, float scale)
    {
        freeAhead.Clear();
        var moving = false;
        var fastest = FreeSeenFastest / scale;
        var slowest = FreeSeenSlowest / scale;
        for (var c = 0; c < bodies.Count; c++)
        {
            var capsule = bodies[c];
            var (who, index) = freeCapsuleOwners[c];
            var ahead = capsule;
            for (var k = 0; dt > 0f && k < plug.SeenCount; k++)
            {
                if (!ReferenceEquals(plug.SeenOwners[k], who) || plug.SeenIndex[k] != index)
                    continue;

                var was = plug.SeenCapsules[k];
                var paceA = (capsule.A - was.A) / dt;
                var paceB = (capsule.B - was.B) / dt;
                if (paceA.Length() < fastest && paceB.Length() < fastest && (paceA.Length() > slowest || paceB.Length() > slowest))
                {
                    ahead = capsule with { A = capsule.A + paceA * FreeLookAhead, B = capsule.B + paceB * FreeLookAhead };
                    moving = true;
                }

                break;
            }

            freeAhead.Add(ahead);
        }

        var count = Math.Min(bodies.Count, FreeSeenMost);
        ForgetSeen(plug, count);
        plug.SeenCount = count;
        for (var c = 0; c < count; c++)
            (plug.SeenCapsules[c], plug.SeenOwners[c], plug.SeenIndex[c]) = (bodies[c], freeCapsuleOwners[c].Owner, freeCapsuleOwners[c].Index);
        return moving ? freeAhead : null;
    }

    /// <summary> Forgets the sticks it saw last step from the given one on, so it holds on to no body that has gone. </summary>
    private static void ForgetSeen(PlugState plug, int from)
    {
        if (plug.SeenCount > from)
            Array.Clear(plug.SeenOwners, from, plug.SeenCount - from);
        plug.SeenCount = Math.Min(plug.SeenCount, from);
    }

    /// <summary> Forgets how the free plug moved: it is as its animation has it, and starts from there. </summary>
    private static void ForgetFree(PlugState plug)
    {
        plug.FreeValid = false;
        ForgetSeen(plug, 0);
        (plug.LagTurn, plug.LagSpin) = (Vector3.Zero, Vector3.Zero);
        (plug.BendNow, plug.BendPace, plug.BendAim, plug.BendSeedWay, plug.BendLastWay) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
    }

    /// <summary> How far the plug trails its body: as its body turns or changes pace. </summary>
    private static void Trail(PlugState plug, ReadOnlySpan<Vector3> rest, Quaternion turnedBy, Vector3 paceChange, Quaternion rootTurn, float scale, float softness, float dt)
    {
        var keep = 0.35f * softness;
        if (keep > 0f)
        {
            plug.LagTurn += Spin(Quaternion.Slerp(Quaternion.Identity, turnedBy, keep));

            var middle = (rest[^1] - rest[0]) * 0.5f;
            if (middle.LengthSquared() > 1e-8f)
            {
                var push = Vector3.Transform(paceChange, Quaternion.Conjugate(rootTurn)) / scale;
                var most = 30f * dt;
                if (push.Length() > most)
                    push *= most / push.Length();
                plug.LagSpin += Vector3.Cross(middle, -push * keep) / middle.LengthSquared();
            }
        }

        if (plug.LagTurn == Vector3.Zero && plug.LagSpin == Vector3.Zero)
            return;

        DeformMath.Spring(ref plug.LagTurn, ref plug.LagSpin, Vector3.Zero, 80f * MathF.Pow(0.25f, softness), 1f - 0.5f * softness, dt);
        if (!float.IsFinite(plug.LagTurn.X + plug.LagTurn.Y + plug.LagTurn.Z + plug.LagSpin.X + plug.LagSpin.Y + plug.LagSpin.Z))
            (plug.LagTurn, plug.LagSpin) = (Vector3.Zero, Vector3.Zero);
        if (plug.LagTurn.Length() > LagMost)
            plug.LagTurn *= LagMost / plug.LagTurn.Length();
        if (plug.LagTurn.Length() < LagAtRest && plug.LagSpin.Length() < LagSpinAtRest)
            (plug.LagTurn, plug.LagSpin) = (Vector3.Zero, Vector3.Zero);
    }

    /// <summary> The share of the bend each joint takes, base first: <see cref="BendShare"/> at the base, the rest less and less toward the tip. </summary>
    private static void Shares(Span<float> along)
    {
        var n = along.Length;
        var weights = 0f;
        for (var i = 1; i < n; i++)
            weights += n - i;
        var sum = 0f;
        for (var i = 0; i < n; i++)
        {
            sum += i == 0 ? (n > 1 ? BendShare : 1f) : (1f - BendShare) * (n - i) / weights;
            along[i] = sum;
        }
    }

    /// <summary> The line a plug bends about to take its tip the given way: across both its shaft and that way. </summary>
    private static Vector3 BendAxis(Vector3 shaft, Vector3 way)
    {
        var axis = Vector3.Cross(shaft, way);
        if (axis.LengthSquared() > 1e-12f)
            return Vector3.Normalize(axis);
        return Vector3.Normalize(Vector3.Cross(shaft, Across(Vector3.Normalize(shaft), Vector3.UnitY)));
    }

    /// <summary> A way at a right angle to the shaft, as near as can be to the one given. </summary>
    private static Vector3 Across(Vector3 shaft, Vector3 way)
    {
        var across = way - shaft * Vector3.Dot(way, shaft);
        if (across.LengthSquared() > 1e-8f)
            return Vector3.Normalize(across);
        across = Vector3.UnitZ - shaft * Vector3.Dot(Vector3.UnitZ, shaft);
        return across.LengthSquared() > 1e-8f ? Vector3.Normalize(across) : Vector3.UnitX;
    }

    /// <summary> A bend kept at a right angle to a shaft that moved, as large as it was. </summary>
    private static Vector3 KeepAcross(Vector3 bend, Vector3 shaft)
    {
        var size = bend.Length();
        return size > 0f ? Across(shaft, bend / size) * size : Vector3.Zero;
    }

    /// <summary> A turn as an axis times its angle in radians, and back. </summary>
    private static Vector3 Spin(Quaternion turn)
    {
        turn = Quaternion.Normalize(turn);
        if (turn.W < 0f)
            turn = -turn;
        var axis = new Vector3(turn.X, turn.Y, turn.Z);
        var sin = axis.Length();
        return sin > 1e-9f ? axis * (2f * MathF.Atan2(sin, turn.W) / sin) : Vector3.Zero;
    }

    private static Quaternion Turn(Vector3 spin)
    {
        var angle = spin.Length();
        return angle > 1e-9f ? Quaternion.CreateFromAxisAngle(spin / angle, angle) : Quaternion.Identity;
    }

    /// <summary> At most this many sticks are looked at for one plug: as many as five bodies right up against it have. </summary>
    private const int FreeSticksMost = 16;

    /// <summary> A body's stick as a plug looks at it many times a step: where it starts. </summary>
    private struct Stick
    {
        public Vector3 A, Line;
        public float Scale, Radius, Grows;

        /// <summary> How far a point is inside the stick (less than 0 outside), and the way that takes it out fastest: straight out, less as the stick thins. </summary>
        public readonly float Into(Vector3 point, out Vector3 outward)
        {
            var along = Vector3.Dot(point - A, Line) * Scale;
            var t = Math.Clamp(along, 0f, 1f);
            var off = point - (A + Line * t);
            var distance = off.Length();
            outward = distance > 1e-9f ? off / distance : Vector3.Zero;
            if (along > 0f && along < 1f)
                outward -= Line * (Grows * Scale);
            return Radius + Grows * t - distance;
        }
    }

    /// <summary> The sticks a plug of this reach from its base could touch at all, as sticks to look at; how many. </summary>
    private static int Sticks(List<BodyCapsule> capsules, Vector3 basePoint, float reach, Span<Stick> into)
    {
        var count = 0;
        foreach (var capsule in capsules)
        {
            if (count == into.Length || Distance(basePoint, capsule, out var radius) > reach + radius)
                continue;

            var line = capsule.B - capsule.A;
            var lengthSquared = line.LengthSquared();
            into[count++] = new Stick
            {
                A = capsule.A,
                Line = line,
                Scale = lengthSquared > 1e-10f ? 1f / lengthSquared : 0f,
                Radius = capsule.RadiusA + PlugThickness,
                Grows = capsule.RadiusB - capsule.RadiusA,
            };
        }

        return count;
    }

    /// <summary> How far a point is inside any of the sticks (by a plug's thickness); less than 0 where it is clear of them all. </summary>
    private static float Depth(Vector3 point, ReadOnlySpan<Stick> sticks)
    {
        var worst = float.MinValue;
        foreach (ref readonly var stick in sticks)
            worst = MathF.Max(worst, stick.Into(point, out _));
        return worst;
    }

    /// <summary> The free chain bent one way or another as one piece, against the bodies in its way, where they are now and where they are about to be. </summary>
    private readonly ref struct FreeShape
    {
        private readonly Vector3 basePoint;
        private readonly ReadOnlySpan<Vector3> pieces;
        private readonly ReadOnlySpan<float> lengths;
        private readonly ReadOnlySpan<float> along;
        private readonly ReadOnlySpan<Stick> now, soon;
        private readonly float allowance;

        /// <summary> The most it may bend, in radians. </summary>
        public readonly float Most;
        private readonly Vector3 shaft;

        /// <summary> Up and to the side across the shaft: what the ways round it are told by. </summary>
        public readonly Vector3 Up, Side;

        public FreeShape(Vector3 basePoint, ReadOnlySpan<Vector3> pieces, ReadOnlySpan<float> lengths, ReadOnlySpan<float> along, Vector3 shaft, ReadOnlySpan<Stick> now, ReadOnlySpan<Stick> soon, float allowance, float most)
        {
            this.basePoint = basePoint;
            this.pieces = pieces;
            this.lengths = lengths;
            this.along = along;
            this.shaft = shaft;
            this.now = now;
            this.soon = soon;
            this.allowance = allowance;
            Most = most;
            Up = Across(shaft, Vector3.UnitY);
            Side = Vector3.Cross(shaft, Up);
        }

        /// <summary> How far a point this far along the plug may be in a body without being pushed: as far as its base is in, less the further along, as no bend can take a base out. </summary>
        private float Allowed(float arc) => MathF.Max(0f, allowance - arc) + BaseGive * MathF.Max(0f, 1f - arc / BaseGiveFor);

        /// <summary> The middle and the end of every piece, bent so, base first; and how far along the plug each lies. </summary>
        private void Points(Vector3 bend, Span<Vector3> points, Span<float> arcs)
        {
            var size = bend.Length();
            var axis = size > 1e-9f ? BendAxis(shaft, bend) : Vector3.UnitX;
            var at = basePoint;
            var arc = 0f;
            for (var i = 0; i < pieces.Length; i++)
            {
                var piece = size > 1e-9f ? Vector3.Transform(pieces[i], Quaternion.CreateFromAxisAngle(axis, size * along[i])) : pieces[i];
                points[2 * i] = at + piece * 0.5f;
                arcs[2 * i] = arc + lengths[i] * 0.5f;
                at += piece;
                arc += lengths[i];
                points[2 * i + 1] = at;
                arcs[2 * i + 1] = arc;
            }
        }

        /// <summary> How far the chain, bent so, goes into the bodies at the most (by its skin), where they are now and, with <paramref name="soon"/>, where they are about to be. </summary>
        public float Overlap(Vector3 bend, bool soon)
        {
            Span<Vector3> points = stackalloc Vector3[2 * pieces.Length];
            Span<float> arcs = stackalloc float[2 * pieces.Length];
            Points(bend, points, arcs);
            var worst = float.MinValue;
            for (var j = 0; j < points.Length; j++)
            {
                var allowed = Allowed(arcs[j]);
                foreach (ref readonly var stick in now)
                    worst = MathF.Max(worst, stick.Into(points[j], out _) - allowed);
                if (!soon)
                    continue;
                foreach (ref readonly var stick in this.soon)
                    worst = MathF.Max(worst, stick.Into(points[j], out _) - allowed);
            }

            return worst;
        }

        /// <summary> The slope and the curve of what bending costs, across the shaft (up, then to the side): a spring of the given strength pulls it straight, and a body pushes every point in it out more firmly still (<see cref="BodyFirm"/>). </summary>
        public void Forces(Vector3 bend, Vector3 toward, float strength, out float slopeUp, out float slopeSide, out float curveUp, out float curveSide, out float curveBoth, out float pushUp, out float pushSide)
        {
            var stiff = Vector3.Dot(bend, Up) < 0f ? DownStiff : 1f;
            var side = SideStiff;
            if (toward != Vector3.Zero)
                (stiff, side) = (SeedFirm, SeedFirm);
            slopeUp = strength * stiff * Vector3.Dot(bend - toward, Up);
            slopeSide = strength * side * Vector3.Dot(bend - toward, Side);
            curveUp = strength * stiff;
            curveSide = strength * side;
            curveBoth = 0f;

            (pushUp, pushSide) = (slopeUp, slopeSide);
            Pushes(bend, strength * BodyFirm, ref slopeUp, ref slopeSide, ref curveUp, ref curveSide, ref curveBoth);
            (pushUp, pushSide) = (slopeUp - pushUp, slopeSide - pushSide);
        }

        /// <summary> How much a bend's pace is held back, up and to the side: just enough that its stiffness alone never swings it past straight. </summary>
        public (float Up, float Side) Holding(Vector3 bend, float firm)
            => (2f * firm * MathF.Sqrt(Vector3.Dot(bend, Up) < 0f ? DownStiff : 1f), 2f * firm * MathF.Sqrt(SideStiff));

        /// <summary> How much of the bodies' push on the plug, bent so, goes across its shaft rather than along it, all of it together. </summary>
        public float AcrossShare(Vector3 bend)
        {
            float up = 0f, side = 0f, all = 0f, unused1 = 0f, unused2 = 0f;
            Pushes(bend, 1f, ref up, ref side, ref all, ref unused1, ref unused2, share: true);
            return all > 1e-12f ? MathF.Sqrt(up * up + side * side) / all : 1f;
        }

        /// <summary> Adds every point in a body, pushed straight out as a spring of the given firmness, to a slope and curve across the shaft. </summary>
        private void Pushes(Vector3 bend, float firmness, ref float slopeUp, ref float slopeSide, ref float curveUp, ref float curveSide, ref float curveBoth, bool share = false)
        {
            if (now.Length + soon.Length == 0)
                return;

            const float Nudge = 1e-3f;
            var count = 2 * pieces.Length;
            Span<Vector3> points = stackalloc Vector3[count];
            Span<Vector3> movesUp = stackalloc Vector3[count];
            Span<Vector3> movesSide = stackalloc Vector3[count];
            Span<float> arcs = stackalloc float[count];

            Points(bend - Up * Nudge, points, arcs);
            Points(bend + Up * Nudge, movesUp, arcs);
            for (var j = 0; j < count; j++)
                movesUp[j] = (movesUp[j] - points[j]) / (2f * Nudge);
            Points(bend - Side * Nudge, points, arcs);
            Points(bend + Side * Nudge, movesSide, arcs);
            for (var j = 0; j < count; j++)
                movesSide[j] = (movesSide[j] - points[j]) / (2f * Nudge);
            Points(bend, points, arcs);

            for (var j = 0; j < count; j++)
            {
                var allowed = Allowed(arcs[j]);
                for (var s = 0; s < now.Length + soon.Length; s++)
                {
                    var depth = s < now.Length
                        ? now[s].Into(points[j], out var outward) - allowed
                        : soon[s - now.Length].Into(points[j], out outward) - allowed;
                    if (depth <= 0f)
                        continue;

                    var inUp = -Vector3.Dot(outward, movesUp[j]);
                    var inSide = -Vector3.Dot(outward, movesSide[j]);
                    if (share)
                    {
                        slopeUp += depth * inUp;
                        slopeSide += depth * inSide;
                        curveUp += depth * MathF.Sqrt(MathF.Max(movesUp[j].LengthSquared(), movesSide[j].LengthSquared()));
                        continue;
                    }

                    slopeUp += firmness * depth * inUp;
                    slopeSide += firmness * depth * inSide;
                    curveUp += firmness * inUp * inUp;
                    curveSide += firmness * inSide * inSide;
                    curveBoth += firmness * inUp * inSide;
                }
            }
        }

        /// <summary> The least bend the given way that clears every body (where they are now, and where they are about to be), in radians; the most it may bend where nothing that far does. </summary>
        public float Need(Vector3 way)
        {
            const int Cells = BendSteps << BendHalvings;
            var cell = Most / Cells;
            var lowDepth = Overlap(Vector3.Zero, soon: true);
            if (lowDepth <= 0f)
                return 0f;

            int low = 0, high;
            float highDepth;
            for (var step = 1; ; step *= 2)
            {
                high = Math.Min(Cells, low + step);
                highDepth = Overlap(way * (high * cell), soon: true);
                if (highDepth <= 0f)
                    break;
                if (high == Cells)
                    return Most;

                (low, lowDepth) = (high, highDepth);
            }

            while (high - low > 1)
            {
                var middle = (low + high) / 2;
                var depth = Overlap(way * (middle * cell), soon: true);
                if (depth <= 0f)
                    (high, highDepth) = (middle, depth);
                else
                    (low, lowDepth) = (middle, depth);
            }

            return (low + lowDepth / MathF.Max(lowDepth - highDepth, 1e-9f)) * cell;
        }
    }

    /// <summary> Only the ready-made plugs bend by themselves: a plug put together from an arm or a tail keeps to its animation when nothing holds it, as before. </summary>
    private static bool Bends(PlugSetup setup) => PartTemplates.BendsFree(setup);

    /// <summary> The log is told once when a plug comes up against a body and bends out of its way, and once when it has been free again for a moment. </summary>
    private void NoteTouch(PlugState plug, bool touching, float dt)
    {
        plug.Touching = touching;
        plug.FreeFor = touching ? 0f : plug.FreeFor + dt;
        if (touching == plug.TouchNoted || (!touching && plug.FreeFor < 0.5f))
            return;

        plug.TouchNoted = touching;
        Note?.Invoke(touching
            ? $"{plug.Owner.Label} \"{plug.Setup.Name}\" comes up against a body and bends along it"
            : $"{plug.Owner.Label} \"{plug.Setup.Name}\" is free again");
    }

    /// <summary> The bodies near enough to be in a plug's way, as rounded sticks. </summary>
    private List<BodyCapsule> GatherCapsules(PlugState plug, List<Member> members, List<Member> skips, Vector3 root, float length)
    {
        freeCapsules.Clear();
        freeCapsuleOwners.Clear();
        var owner = plug.Owner;
        var going = plug.Target?.Owner;
        var coming = plug.Candidate?.Owner;
        foreach (var member in members)
        {
            if (!member.Ready || member.Editor == null || member.NoAdult
                || ReferenceEquals(member, going) || ReferenceEquals(member, coming) || skips.Contains(member))
                continue;

            var own = ReferenceEquals(member, owner);
            if (!own && !MayLink(owner, member))
                continue;

            Capsules(member);
            for (var c = own ? 1 : 0; c < member.CapsuleCount; c++)
            {
                var capsule = member.Capsules[c];
                var away = Distance(root, capsule, out var radius);
                if (away <= radius || away > length + radius + FreeLooksFor)
                    continue;

                freeCapsules.Add(own ? capsule with { RadiusA = capsule.RadiusA * 0.85f, RadiusB = capsule.RadiusB * 0.85f } : capsule);
                freeCapsuleOwners.Add((member, c));
            }
        }

        return freeCapsules;
    }

    /// <summary> A body as rounded sticks, once a step: the trunk from the hips to the chest, then each thigh from the hip to the knee, as thick as its places say. </summary>
    private void Capsules(Member member)
    {
        if (member.CapsuleStep == stepCount)
            return;

        member.CapsuleStep = stepCount;
        member.CapsuleCount = 0;
        var editor = member.Editor!;
        var scale = editor.WorldPerModel;

        var trunk = Measured(member, TrunkGuess, thighs: false) * scale;
        if (BodyFrame.At(editor, "j_kosi", out var hips)
            && (BodyFrame.At(editor, "j_sebo_c", out var chest) || BodyFrame.At(editor, "j_sebo_b", out chest) || BodyFrame.At(editor, "j_kubi", out chest)))
            member.Capsules[member.CapsuleCount++] = new BodyCapsule(editor.ToWorld(hips), editor.ToWorld(chest), trunk, trunk);

        var thigh = Measured(member, ThighGuess, thighs: true) * scale;
        for (var side = 0; side < ThighTops.Length; side++)
        {
            if (member.CapsuleCount < member.Capsules.Length && BodyFrame.At(editor, ThighTops[side], out var top) && BodyFrame.At(editor, Knees[side], out var knee))
                member.Capsules[member.CapsuleCount++] = new BodyCapsule(editor.ToWorld(top), editor.ToWorld(knee), thigh, thigh * KneeShare);
        }
    }

    private static readonly string[] ThighTops = ["j_asi_a_l", "j_asi_a_r"], Knees = ["j_asi_b_l", "j_asi_b_r"];

    /// <summary> How far a body's places on its trunk (back, belly, waist), or with <paramref name="thighs"/> on its thighs. </summary>
    private static float Measured(Member member, float guess, bool thighs)
    {
        var sum = 0f;
        var count = 0;
        foreach (var spot in member.Spots)
        {
            // Not by the places that come and go with a pair's own hand: how thick a body is does not change with that.
            if (!spot.Found || !(thighs ? spot.Facts.OnThigh : spot.Facts.OnTrunk) || spot.Scale <= 1e-4f || Member.IsTold(spot.Setup))
                continue;

            var depth = Vector3.Distance(spot.WorldPos, spot.AnchorWorld) / spot.Scale;
            if (depth is > 0.02f and < 0.3f)
            {
                sum += depth;
                count++;
            }
        }

        return count > 0 ? sum / count : guess;
    }

    /// <summary> How far a point is from a rounded stick's middle line, and how thick the stick is there. </summary>
    private static float Distance(Vector3 point, in BodyCapsule capsule, out float radius)
    {
        var line = capsule.B - capsule.A;
        var t = line.LengthSquared() > 1e-10f ? Math.Clamp(Vector3.Dot(point - capsule.A, line) / line.LengthSquared(), 0f, 1f) : 0f;
        radius = capsule.RadiusA + (capsule.RadiusB - capsule.RadiusA) * t;
        return Vector3.Distance(point, capsule.A + line * t);
    }
}
