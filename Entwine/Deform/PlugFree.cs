using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

// A plug that is not in a socket is no spear: it lags a little behind its own body's moves, as soft as its owner set
// it ("Softness"), and where it would go into a body (another's, or its own thighs) its bones are pushed out to the
// skin and it bends along it, folding up against the body for as long as that lasts and easing back after. Bodies are
// a few rounded sticks along their bones, as thick as their places are. Going into a socket is left as it was: the
// body whose socket it goes for is not in the way, and a plug all the way in is where its socket has it. Only ever
// the plug's own bones are written, and only with adult content on, as all plug work.

/// <summary> A rounded stick standing in for part of a body, in the world: from A to B, as thick as the radius at each end. </summary>
internal readonly record struct BodyCapsule(Vector3 A, Vector3 B, float RadiusA, float RadiusB);

internal sealed partial class PlugState
{
    /// <summary> The free chain, base to tip (one point more than there are bones), in its body's space: where each point is now, how fast it goes, and where it was last frame. </summary>
    public readonly Vector3[] FreeAt = new Vector3[PlugSolver.MaxBones + 1];
    public readonly Vector3[] FreeVelocity = new Vector3[PlugSolver.MaxBones + 1];
    public readonly Vector3[] FreeWas = new Vector3[PlugSolver.MaxBones + 1];
    public bool FreeValid;

    /// <summary> Where its body was, how it was turned and how fast it went, last step, in the world: a plug keeps a little of that as its body turns or changes pace. </summary>
    public Vector3 FreeRootAt, FreeRootPace;
    public Quaternion FreeRootTurn = Quaternion.Identity;
    public bool FreeRootSeen;

    /// <summary> The free chain's bones in its own body's model space, while it shows anything else than the animation (<see cref="FreeShown"/>). </summary>
    public readonly Xform[] Free = new Xform[PlugSolver.MaxBones];
    public bool FreeShown;

    /// <summary> Where the free chain's tip is, in its own body's model space, while it shows. </summary>
    public Vector3 FreeTip;

    /// <summary> Up against a body this frame; whether the log was told, so it is told once a touch; and how long it has been free since, in seconds. </summary>
    public bool Touching, TouchNoted;
    public float FreeFor;

    /// <summary> Which way along a body it folds while it touches, chosen when the touch begins and kept till it is free: 1 toward a stick's far end (up a trunk, down a thigh), -1 the other way, 0 not chosen yet. </summary>
    public float FoldWay;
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

    /// <summary>
    /// How far the trunk and the top of a thigh stand out from their bones where the body's places do not say, in
    /// metres on a body of usual size: as the back, belly and thigh places are set. A knee is this share of a thigh.
    /// </summary>
    private const float TrunkGuess = 0.11f, ThighGuess = 0.075f, KneeShare = 0.7f;

    /// <summary> The fastest a free plug's bone turns, in degrees a second: it never jumps, whatever pushes it. And the fastest it goes, in metres a second. </summary>
    private const float FreeTurnMost = 600f, FreeSpeedMost = 4f;

    /// <summary> Closer than this to the animation, and hardly moving, a free chain is taken to be just where the animation has it, in metres. </summary>
    private const float FreeAtRest = 0.0003f;

    /// <summary> A base that moved further than this in one step was put somewhere (a body placed elsewhere): the chain starts over there, in metres. </summary>
    private const float FreeJump = 0.3f;

    /// <summary> How many times over the pieces are kept to their length and the points put out on the skin, each step. </summary>
    private const int FreePasses = 8;

    /// <summary> A body further than this beyond a plug's length from its base is not looked at, in metres. </summary>
    private const float FreeLooksFor = 0.5f;

    private readonly List<BodyCapsule> freeCapsules = new();

    /// <summary> The bodies a plug could go into this step, which are no obstacle for it: filled while its sockets are chosen. </summary>
    private readonly List<Member> freeSkips = new();

    /// <summary>
    /// The plug as it is when nothing holds it: a little behind its body's turns and changes of pace, and pushed out
    /// of the bodies it would go into, bent along them. Worked out in its own body's space, so a body that walks on
    /// at a steady pace does not leave it trailing. Before the socket is worked out; what this leaves is what the
    /// socket's pull starts from (see <see cref="WriteChain"/>), so a plug all the way in shows only that.
    /// </summary>
    private void UpdateFree(PlugState plug, List<Member> members, List<Member> skips, bool want, float dt)
    {
        plug.FreeShown = false;
        var owner = plug.Owner;
        var n = plug.Count;
        if (!want || !Bends(plug.Setup) || owner.Editor is not { } editor || n < 2 || n > PlugSolver.MaxBones || dt <= 0f)
        {
            plug.FreeValid = plug.FreeRootSeen = false;
            NoteTouch(plug, false, 1f);
            return;
        }

        // Where the animation has the chain, in its body's space, and how long each piece of it is.
        Span<Vector3> rest = stackalloc Vector3[n + 1];
        Span<float> lengths = stackalloc float[n];
        for (var i = 0; i < n; i++)
            rest[i] = plug.Rest[i].Pos;
        rest[n] = RestTip(plug);
        var total = 0f;
        for (var i = 0; i < n; i++)
        {
            lengths[i] = Vector3.Distance(rest[i], rest[i + 1]);
            if (!(lengths[i] > 1e-5f) || !float.IsFinite(lengths[i]))
            {
                plug.FreeValid = false;
                return;
            }

            total += lengths[i];
        }

        var at = plug.FreeAt.AsSpan(0, n + 1);
        var velocity = plug.FreeVelocity.AsSpan(0, n + 1);
        var was = plug.FreeWas.AsSpan(0, n + 1);
        var rootAt = editor.RootPosition;
        var rootTurn = editor.RootRotation;
        var rootPace = plug.FreeValid && plug.FreeRootSeen ? (rootAt - plug.FreeRootAt) / dt : Vector3.Zero;
        var jumped = plug.FreeRootSeen && Vector3.Distance(rootAt, plug.FreeRootAt) > FreeJump;
        var turnedBy = plug.FreeRootSeen ? Quaternion.Normalize(Quaternion.Conjugate(rootTurn) * plug.FreeRootTurn) : Quaternion.Identity;
        var paceChange = plug.FreeRootSeen ? rootPace - plug.FreeRootPace : Vector3.Zero;
        (plug.FreeRootAt, plug.FreeRootTurn, plug.FreeRootPace, plug.FreeRootSeen) = (rootAt, rootTurn, jumped ? Vector3.Zero : rootPace, true);

        // All the way in a socket, it is where the socket has it: from there it goes on when it lets go.
        if (plug.Solved && plug.Weight >= 0.999f)
        {
            for (var i = 0; i <= n; i++)
            {
                var shown = editor.ToModel(plug.ChainWorld[i]);
                (at[i], was[i], velocity[i]) = (shown, shown, Vector3.Zero);
            }

            plug.FreeValid = true;
            NoteTouch(plug, false, 1f);
            return;
        }

        if (!plug.FreeValid || jumped || Vector3.Distance(at[0], rest[0]) > FreeJump || !float.IsFinite(at[n].X + at[n].Y + at[n].Z))
        {
            for (var i = 0; i <= n; i++)
                (at[i], was[i], velocity[i]) = (rest[i], rest[i], Vector3.Zero);
            plug.FreeValid = true;
            turnedBy = Quaternion.Identity;
            paceChange = Vector3.Zero;
        }

        for (var i = 0; i <= n; i++)
            was[i] = at[i];

        // As its body turns or changes pace, the plug keeps a little of where and how fast it was going, the more the
        // softer it is set; then each point goes back to where the animation has it, as a spring as soft. Set to 0 it
        // keeps nothing and follows at once.
        var softness = Math.Clamp(plug.Setup.Softness, 0f, 1f);
        var keep = 0.35f * softness;
        var scale = MathF.Max(editor.WorldPerModel, 1e-4f);
        if (keep > 0f)
        {
            var turn = Quaternion.Slerp(Quaternion.Identity, turnedBy, keep);
            var push = Vector3.Transform(paceChange, Quaternion.Conjugate(rootTurn)) / scale;
            var most = 30f * dt;
            if (push.Length() > most)
                push *= most / push.Length();
            for (var i = 1; i <= n; i++)
            {
                at[i] = rest[0] + Vector3.Transform(at[i] - at[0], turn);
                velocity[i] -= push * keep;
            }
        }
        else
        {
            for (var i = 1; i <= n; i++)
                at[i] += rest[0] - at[0];
        }

        var frequency = 80f * MathF.Pow(0.25f, softness);
        var damping = 1f - 0.5f * softness;
        at[0] = rest[0];
        velocity[0] = Vector3.Zero;
        for (var i = 1; i <= n; i++)
            DeformMath.Spring(ref at[i], ref velocity[i], rest[i], frequency, damping, dt);

        // The bodies in the way, in this body's space: what it is going into is not in the way of that.
        var bodies = GatherCapsules(plug, members, skips, editor.ToWorld(rest[0]), total * scale);
        for (var c = 0; c < bodies.Count; c++)
        {
            var world = bodies[c];
            bodies[c] = new BodyCapsule(editor.ToModel(world.A), editor.ToModel(world.B), world.RadiusA / scale, world.RadiusB / scale);
        }

        // Every piece kept to its length, both its ends giving (the base never), and every point put out on the
        // skin, over and over: a push at the tip turns the whole chain, which folds along the body instead of
        // poking into it.
        var maxBend = plug.Setup.MaxBend;
        var limitBend = maxBend > 0f && maxBend < 179f;
        var touching = false;
        if (bodies.Count > 0)
        {
            // How far apart the two points either side of a joint are at the least: the same in every pass.
            Span<float> leastApart = stackalloc float[n];
            if (limitBend)
            {
                for (var i = 1; i < n; i++)
                    leastApart[i] = MathF.Sqrt(lengths[i - 1] * lengths[i - 1] + lengths[i] * lengths[i] + 2f * lengths[i - 1] * lengths[i] * MathF.Cos(maxBend * DeformMath.RadiansPerDegree));
            }

            Span<Vector3> before = stackalloc Vector3[n + 1];
            for (var pass = 0; pass < FreePasses; pass++)
            {
                at.CopyTo(before);
                var foldBefore = plug.FoldWay;
                for (var i = 1; i <= n; i++)
                {
                    var piece = at[i] - at[i - 1];
                    var length = piece.Length();
                    if (length < 1e-6f)
                    {
                        at[i] = at[i - 1] + Vector3.Normalize(rest[i] - rest[i - 1]) * lengths[i - 1];
                        continue;
                    }

                    var fix = piece * ((length - lengths[i - 1]) / length);
                    if (i == 1)
                    {
                        at[i] -= fix;
                    }
                    else
                    {
                        at[i - 1] += fix * 0.5f;
                        at[i] -= fix * 0.5f;
                    }
                }

                // No joint bent further than the plug's joints bend: the two points either side of it at least so far apart.
                if (limitBend)
                {
                    for (var i = 1; i < n; i++)
                    {
                        var span = at[i + 1] - at[i - 1];
                        var apart = span.Length();
                        var least = leastApart[i];
                        if (apart >= least || apart < 1e-6f)
                            continue;

                        var fix = span * ((least - apart) / apart);
                        if (i == 1)
                        {
                            at[i + 1] += fix;
                        }
                        else
                        {
                            at[i - 1] -= fix * 0.5f;
                            at[i + 1] += fix * 0.5f;
                        }
                    }
                }

                for (var i = 1; i <= n; i++)
                    touching |= PushOut(ref at[i], bodies, PlugThickness, at[0], ref plug.FoldWay);

                // A pass that moved nothing: every pass after it would find the same and move nothing either.
                if (Unmoved(at, before) && plug.FoldWay.Equals(foldBefore))
                    break;
            }
        }

        // Put together again from the base, every piece as long as it is, no joint bent further than the plug's
        // joints bend, and no piece turned faster than it may in one step.
        var mostTurn = FreeTurnMost * dt;
        var followed = Quaternion.Identity;
        for (var i = 0; i < n; i++)
        {
            var restWay = Vector3.Normalize(rest[i + 1] - rest[i]);
            var piece = at[i + 1] - at[i];
            var way = piece.LengthSquared() > 1e-12f ? Vector3.Normalize(piece) : restWay;
            if (limitBend)
            {
                var carried = Vector3.Normalize(Vector3.Transform(restWay, followed));
                if (DeformMath.AngleDegrees(carried, way) > maxBend)
                    way = DeformMath.TurnToward(carried, way, maxBend);
            }

            var before = was[i + 1] - was[i];
            if (before.LengthSquared() > 1e-12f)
                way = DeformMath.TurnToward(Vector3.Normalize(before), way, mostTurn);

            at[i + 1] = at[i] + way * lengths[i];
            followed = DeformMath.FromTo(restWay, way);
        }

        // How fast each point goes now, for the next step: a push leaves it moving, so it gives a little.
        var off = 0f;
        var fastest = 0f;
        for (var i = 1; i <= n; i++)
        {
            var moved = (at[i] - was[i]) / dt;
            var speed = moved.Length();
            velocity[i] = speed > FreeSpeedMost ? moved * (FreeSpeedMost / speed) : moved;
            off = MathF.Max(off, Vector3.Distance(at[i], rest[i]));
            fastest = MathF.Max(fastest, velocity[i].Length());
        }

        NoteTouch(plug, touching, dt);
        if (!touching && plug.FreeFor > 0.5f)
            plug.FoldWay = 0f;
        if (!touching && off < FreeAtRest && fastest < 0.003f)
        {
            // Where the animation has it: nothing to write.
            for (var i = 0; i <= n; i++)
                (at[i], velocity[i]) = (rest[i], Vector3.Zero);
            return;
        }

        // As bones: each turned from where the animation has it to where its piece points now.
        for (var i = 0; i < n; i++)
        {
            var animated = plug.Rest[i];
            var restWay = rest[i + 1] - rest[i];
            var way = at[i + 1] - at[i];
            var turn = way.LengthSquared() > 1e-12f ? DeformMath.FromTo(Vector3.Normalize(restWay), Vector3.Normalize(way)) : Quaternion.Identity;
            plug.Free[i] = new Xform(at[i], Quaternion.Normalize(turn * animated.Rot), animated.Scale);
            if (!PoseEditor.CanWrite(plug.Free[i]))
                return;
        }

        plug.FreeTip = at[n];
        plug.FreeShown = true;
    }

    /// <summary> Every point exactly where it was, to the bit (so not-a-number counts as moved only if it was a number before). </summary>
    private static bool Unmoved(ReadOnlySpan<Vector3> now, ReadOnlySpan<Vector3> before)
        => System.Runtime.InteropServices.MemoryMarshal.AsBytes(now).SequenceEqual(System.Runtime.InteropServices.MemoryMarshal.AsBytes(before));

    /// <summary>
    /// Only the ready-made plugs bend by themselves: a plug put together from an arm or a tail keeps to its animation
    /// when nothing holds it, as before.
    /// </summary>
    private static bool Bends(PlugSetup setup)
    {
        var template = setup.Template.Length > 0 ? setup.Template : PartTemplates.Infer(setup);
        return template is PartTemplates.Plug or PartTemplates.SoftPlug;
    }

    /// <summary> The log is told once when a plug comes up against a body and lies along it, and once when it has been free again for a moment. </summary>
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

    /// <summary>
    /// The bodies near enough to be in a plug's way, as rounded sticks: its own thighs (not its own trunk, which it
    /// grows out of), and the trunk and thighs of every other body it may link with that is near, except the one
    /// whose socket it has, is about to take, or could go into right now. A stick that already holds the plug's base is left out: there is no
    /// way out of that.
    /// </summary>
    private List<BodyCapsule> GatherCapsules(PlugState plug, List<Member> members, List<Member> skips, Vector3 root, float length)
    {
        freeCapsules.Clear();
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

    // Asked for every step: the names are made once, left side first as in Sides.
    private static readonly string[] ThighTops = ["j_asi_a_l", "j_asi_a_r"], Knees = ["j_asi_b_l", "j_asi_b_r"];

    /// <summary>
    /// How far a body's places on its trunk (back, belly, waist), or with <paramref name="thighs"/> on its thighs,
    /// stand out from their bones, on the average, in metres on a body of usual size; the guess where it has none of them.
    /// </summary>
    private static float Measured(Member member, float guess, bool thighs)
    {
        var sum = 0f;
        var count = 0;
        foreach (var spot in member.Spots)
        {
            if (!spot.Found || !(thighs ? spot.Facts.OnThigh : spot.Facts.OnTrunk) || spot.Scale <= 1e-4f)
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

    /// <summary>
    /// Puts a point that is inside any of the sticks out on its skin, straight out from its middle line, and slides
    /// it a little along the stick, one way for as long as the touch lasts (<paramref name="foldWay"/>, chosen at its
    /// start: away from where the plug's base is level with it, up the body where it is level): a plug pushed straight
    /// at a body folds one way, up along it, instead of buckling this way and that. True when it had to.
    /// </summary>
    private static bool PushOut(ref Vector3 point, List<BodyCapsule> capsules, float thickness, Vector3 root, ref float foldWay)
    {
        var pushed = false;
        foreach (var capsule in capsules)
        {
            var line = capsule.B - capsule.A;
            var lengthSquared = line.LengthSquared();
            if (lengthSquared < 1e-10f)
                continue;

            var t = Math.Clamp(Vector3.Dot(point - capsule.A, line) / lengthSquared, 0f, 1f);
            var middle = capsule.A + line * t;
            var radius = capsule.RadiusA + (capsule.RadiusB - capsule.RadiusA) * t + thickness;
            var out_ = point - middle;
            var distance = out_.Length();
            if (distance >= radius)
                continue;

            var way = distance > 1e-5f ? out_ / distance : AnyAcross(line);
            var along = line / MathF.Sqrt(lengthSquared);
            if (foldWay == 0f)
                foldWay = t >= Vector3.Dot(root - capsule.A, line) / lengthSquared - 0.05f ? 1f : -1f;
            var slide = along * (foldWay * (radius - distance) * 0.5f);
            point = middle + way * radius + slide;
            pushed = true;
        }

        return pushed;
    }

    private static Vector3 AnyAcross(Vector3 line)
    {
        var helper = MathF.Abs(line.X) < 0.9f * line.Length() ? Vector3.UnitX : Vector3.UnitZ;
        var across = Vector3.Cross(line, helper);
        return across.LengthSquared() > 1e-12f ? Vector3.Normalize(across) : Vector3.UnitZ;
    }
}
