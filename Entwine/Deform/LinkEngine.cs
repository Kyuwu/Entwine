using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> One plug on one character: what is set up, what was found this frame, and what it is doing. </summary>
internal sealed class PlugState
{
    public readonly Member Owner;
    public readonly PlugSetup Setup;
    public readonly PlugSolver Solver = new();

    // This frame's unbent chain.
    public readonly BoneRef[] Chain = new BoneRef[PlugSolver.MaxBones];
    public readonly Xform[] Rest = new Xform[PlugSolver.MaxBones];
    public int Count;
    public bool Found;
    public string Problem = string.Empty;

    private string bonesText = "\0";
    public string[] Names = [];

    // Carried from frame to frame.
    public SocketState? Target;
    public float Weight, WeightVelocity;
    public Vector3 SpringPos, SpringVel;
    public bool SpringValid;
    public float InsideMemory;

    // For the window and the overlay. Lengths in world metres.
    public bool Solved;
    public float Length, Distance, Angle, Depth, DepthFraction, Stretch, Engage;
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
}

/// <summary> One socket on one character. </summary>
internal sealed class SocketState
{
    public readonly Member Owner;
    public readonly SocketSetup Setup;

    // This frame.
    public bool Found;
    public string Problem = string.Empty;
    public BoneRef Bone;
    public Xform Rest;
    public Vector3 WorldPos;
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
    public readonly HandSetup Setup;

    // This frame's arm as the animation left it.
    public bool Found;
    public string Problem = string.Empty;
    public BoneRef Upper, Lower, End;
    public Xform RestUpper, RestLower, RestEnd;

    /// <summary> The point in the hand that meets the other hand, in the owner's model space and in the world. </summary>
    public Vector3 GripModel, GripWorld;

    /// <summary> Where the arm starts, and how far from there the grip point can get with the arm straight. World metres. </summary>
    public Vector3 ShoulderWorld;
    public float ReachWorld;

    /// <summary> Scratch for this frame's pairing: the hand this one should be holding. </summary>
    public HandState? Wanted;

    // Carried from frame to frame.
    public HandState? Partner;
    public float Weight, WeightVelocity;

    // For the window and the overlay. Lengths in world metres.
    public bool Holding;
    public Vector3 MeetWorld;
    public float Gap, Shortfall;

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

    public readonly List<PlugState> Plugs = new();
    public readonly List<SocketState> Sockets = new();
    public readonly List<HandState> Hands = new();

    public Member(CharacterSetup setup, string label)
    {
        Setup = setup;
        Label = label;
    }

    public bool Ready => Editor is { Ready: true };

    /// <summary> Keeps the working state in step with the setup's lists, without losing state for parts that stay. </summary>
    public void Sync()
    {
        var plugs = Setup.Plugs;
        var sockets = Setup.Sockets;

        var same = plugs != null && plugs.Count == Plugs.Count;
        for (var i = 0; same && i < Plugs.Count; i++)
            same = ReferenceEquals(Plugs[i].Setup, plugs![i]);

        if (!same)
        {
            Plugs.Clear();
            if (plugs != null)
            {
                foreach (var plug in plugs)
                    Plugs.Add(new PlugState(this, plug));
            }
        }

        same = sockets != null && sockets.Count == Sockets.Count;
        for (var i = 0; same && i < Sockets.Count; i++)
            same = ReferenceEquals(Sockets[i].Setup, sockets![i]);

        if (!same)
        {
            Sockets.Clear();
            if (sockets != null)
            {
                foreach (var socket in sockets)
                    Sockets.Add(new SocketState(this, socket));
            }
        }

        var hands = Setup.Hands;
        same = hands != null && hands.Count == Hands.Count;
        for (var i = 0; same && i < Hands.Count; i++)
            same = ReferenceEquals(Hands[i].Setup, hands![i]);

        if (!same)
        {
            Hands.Clear();
            if (hands != null)
            {
                foreach (var hand in hands)
                    Hands.Add(new HandState(this, hand));
            }
        }
    }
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
    /// <summary> A pair of hands stays a pair up to this many grab distances apart. </summary>
    private const float StayFactor = 1.25f;

    private readonly PlugSolver scratch = new();
    private readonly List<HandState> freeHands = new();
    private readonly List<(float Score, HandState A, HandState B)> handPairs = new();

    private float testWeight, testVelocity;
    private double testPhase;
    private Member? testMover;

    public string TestStatus { get; private set; } = "off";

    /// <summary> Called for things worth writing down: a part found, a link made or dropped. Never per frame. </summary>
    public Action<string>? Note;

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
        testWeight = DeformMath.Ease(testWeight, enabled && test.Active && moverPresent ? 1f : 0f, ref testVelocity, dt, 0.5f);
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
            TestStatus = test.Active ? "waiting" : "off";
            if (testWeight <= 0f && !test.Active)
                testMover = null;
        }

        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
                UpdatePlug(plug, members, enabled, blendTime, dt);
        }

        PairHands(members, enabled && handsEnabled);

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
                UpdateHand(hand, blendTime, dt);
                any |= hand.Weight > 0f;
            }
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
                Note?.Invoke($"{member.Label}: hand \"{hand.Setup.Name}\" found, arm {reach * editor!.WorldPerModel * 100f:F1} cm from shoulder to wrist");
            }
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
            plug.Problem = $"at most {PlugSolver.MaxBones} chain bones";
            return;
        }

        for (var i = 0; i < names.Length; i++)
        {
            var bone = editor.Find(names[i]);
            if (!bone.Valid)
            {
                plug.Problem = i == 0 ? "not on this body" : $"bone {names[i]} not found";
                return;
            }

            if (i > 0 && (bone.Partial != plug.Chain[i - 1].Partial || !editor.IsDescendant(bone.Partial, bone.Index, plug.Chain[i - 1].Index)))
            {
                plug.Problem = $"{names[i]} does not hang below {names[i - 1]}; list the bones from base to tip";
                return;
            }

            if (!editor.TryGet(bone, out plug.Rest[i]))
            {
                plug.Problem = "pose not ready";
                return;
            }

            plug.Chain[i] = bone;
        }

        plug.Count = names.Length;
        plug.Found = true;
        plug.Problem = string.Empty;
    }

    private static void ReadSocket(SocketState socket, PoseEditor? editor)
    {
        socket.Found = false;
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

        var bone = editor.Find(name.Trim());
        if (!bone.Valid)
        {
            socket.Problem = "not on this body";
            return;
        }

        if (!editor.TryGet(bone, out socket.Rest))
        {
            socket.Problem = "pose not ready";
            return;
        }

        socket.Bone = bone;
        socket.WorldPos = editor.ToWorld(socket.Rest.Pos);
        socket.WorldRot = Quaternion.Normalize(editor.RootRotation * socket.Rest.Rot);

        // The bone a socket hangs on lies inside the body, so the line toward it is the way in.
        var parent = editor.ParentOf(bone);
        if (parent.Valid && editor.TryGet(parent, out var parentBone))
        {
            var into = editor.ToWorld(parentBone.Pos) - socket.WorldPos;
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
        var want = enabled && plug.Setup.Enabled && plug.Found && owner.Ready;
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
                if (ReferenceEquals(other, owner) || !other.Ready)
                    continue;

                foreach (var socket in other.Sockets)
                {
                    if (!socket.Setup.Enabled || !socket.Found)
                        continue;

                    var target = TargetFor(plug, socket, owner.Editor!.ToModel(socket.WorldPos));
                    if (!scratch.Solve(rest, target, settings))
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
        plug.Angle = solver.AngleDegrees;
        plug.Depth = solver.Depth * metres;
        plug.DepthFraction = depthFraction;
        plug.Stretch = solver.Stretch;
        plug.BendLimited = solver.BendLimited;
        for (var k = 0; k < PlugSolver.PathPoints; k++)
            plug.PathWorld[k] = editor.ToWorld(solver.Path[k]);
        for (var i = 0; i < plug.Count; i++)
            plug.ChainWorld[i] = editor.ToWorld(Xform.Blend(plug.Rest[i], solver.Bones[i], plug.Weight).Pos);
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

            var bone = editor.Find(reaction.Bone.Trim());
            if (!bone.Valid || !editor.TryGet(bone, out var before))
                continue;

            var full = reaction.FollowGirth ? Vector3.One + (reaction.Scale - Vector3.One) * girth : reaction.Scale;
            var after = before;
            after.Scale = before.Scale * Vector3.Lerp(Vector3.One, full, strength);
            after.Pos = before.Pos + Vector3.Transform(reaction.Offset * strength, before.Rot);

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
        hand.Holding = false;

        if (editor == null)
        {
            hand.Problem = "character not here";
            return;
        }

        var setup = hand.Setup;
        var upper = editor.Find(setup.Upper);
        if (!upper.Valid)
        {
            hand.Problem = string.IsNullOrWhiteSpace(setup.Upper) ? "no upper arm bone chosen" : "not on this body";
            return;
        }

        var lower = editor.Find(setup.Lower);
        var end = editor.Find(setup.End);
        if (!lower.Valid || !end.Valid)
        {
            hand.Problem = $"bone {(lower.Valid ? setup.End : setup.Lower)} not found";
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
            var grip = editor.Find(setup.Grip.Trim());
            if (grip.Valid && editor.TryGet(grip, out var gripBone))
                hand.GripModel = (hand.RestEnd.Pos + gripBone.Pos) * 0.5f;
        }

        hand.GripWorld = editor.ToWorld(hand.GripModel);

        // How far the grip point gets from the shoulder with the arm straight. The hand keeps its angle to the
        // forearm, so only the part of the grip point's offset that runs along the forearm adds to the reach;
        // the part across it points wherever the arm's turn leaves it and cannot be counted on.
        var forearm = Vector3.Normalize(hand.RestEnd.Pos - hand.RestLower.Pos);
        var along = Vector3.Dot(hand.GripModel - hand.RestEnd.Pos, forearm);
        var straight = (Vector3.Distance(hand.RestUpper.Pos, hand.RestLower.Pos) + Vector3.Distance(hand.RestLower.Pos, hand.RestEnd.Pos)) * 0.998f + along;
        hand.ShoulderWorld = editor.ToWorld(hand.RestUpper.Pos);
        hand.ReachWorld = straight * editor.WorldPerModel;

        hand.Found = true;
        hand.Problem = string.Empty;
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

    /// <summary> The point itself when the hand can get there, otherwise the nearest point it can get to. </summary>
    private static Vector3 Pull(Vector3 point, HandState hand)
    {
        var fromShoulder = point - hand.ShoulderWorld;
        var distance = fromShoulder.Length();
        var limit = hand.ReachWorld * 0.99f;
        return distance > limit && distance > 1e-6f ? hand.ShoulderWorld + fromShoulder * (limit / distance) : point;
    }

    /// <summary>
    /// Decides which hands should hold which: the closest pairs first, every hand in at most one pair, and a pair
    /// that already holds is kept unless another is clearly closer.
    /// </summary>
    private void PairHands(IReadOnlyList<Member> members, bool allowed)
    {
        freeHands.Clear();
        handPairs.Clear();
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                hand.Wanted = null;
                if (allowed && member.Ready && hand.Setup.Enabled && hand.Found)
                    freeHands.Add(hand);
            }
        }

        for (var i = 0; i < freeHands.Count; i++)
        {
            for (var j = i + 1; j < freeHands.Count; j++)
            {
                var a = freeHands[i];
                var b = freeHands[j];
                if (ReferenceEquals(a.Owner, b.Owner))
                    continue;

                // Two hands that already hold stay a pair a little past the grab distance, and count as closer
                // than they are. Hands hovering at the edge, or several hands close together, would otherwise
                // swap partners with every small movement of the animation. Past the grab distance the hold has
                // no strength left, so staying a pair there changes nothing that can be seen.
                var holding = ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a);
                var gap = Vector3.Distance(a.GripWorld, b.GripWorld);
                var limit = MathF.Max(a.Setup.GrabDistance, b.Setup.GrabDistance) * (holding ? StayFactor : 1f);
                if (gap >= limit)
                    continue;

                handPairs.Add((holding ? gap * 0.5f : gap, a, b));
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

    private void UpdateHand(HandState hand, float blendTime, float dt)
    {
        hand.Holding = false;

        // Changing partners: let go of the old hand first, then take the new one.
        if (!ReferenceEquals(hand.Partner, hand.Wanted) && (hand.Weight <= 0.02f || hand.Partner == null))
        {
            if (hand.Wanted != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" takes {hand.Wanted.Owner.Label} \"{hand.Wanted.Setup.Name}\"");
            else if (hand.Partner != null)
                Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" lets go of {hand.Partner.Owner.Label} \"{hand.Partner.Setup.Name}\"");

            hand.Partner = hand.Wanted;
            hand.Weight = hand.WeightVelocity = 0f;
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

        // No straining: where the arms cannot bring the hands together, they do not try.
        var desired = agreed ? (1f - DeformMath.SmoothStep(grab * 0.85f, grab, gap)) * (1f - DeformMath.SmoothStep(0.02f, 0.08f, outOfReach)) : 0f;
        hand.Weight = DeformMath.Ease(hand.Weight, desired, ref hand.WeightVelocity, dt, blendTime);
        hand.Gap = gap;
        if (hand.Weight <= 0f)
            return;

        // Fading moves the point the hand goes to, so the arm's bones always keep their length.
        var editor = hand.Owner.Editor!;
        var shortfall = WriteArm(hand, editor.ToModel(Vector3.Lerp(hand.GripWorld, meet, hand.Weight)));

        hand.Holding = true;
        hand.MeetWorld = meet;
        hand.Shortfall = shortfall * editor.WorldPerModel;
    }

    /// <summary>
    /// Bends the arm so the grip point lands on a target. The hand keeps its angle to the forearm, and everything
    /// hanging on the three bones (twist bones, fingers) follows as rigid pieces. Returns how far short it stays.
    /// </summary>
    private static float WriteArm(HandState hand, Vector3 gripTarget)
    {
        var editor = hand.Owner.Editor!;
        var shoulder = hand.RestUpper.Pos;
        var elbow = hand.RestLower.Pos;
        var wrist = hand.RestEnd.Pos;

        var upperDirection = Vector3.Normalize(elbow - shoulder);
        var lowerDirection = Vector3.Normalize(wrist - elbow);
        var gripInHand = Vector3.Transform(hand.GripModel - wrist, Quaternion.Conjugate(hand.RestEnd.Rot));

        var handRotation = hand.RestEnd.Rot;
        var newElbow = elbow;
        var newWrist = wrist;
        var turnUpper = Quaternion.Identity;
        var turnLower = Quaternion.Identity;
        var shortfall = 0f;

        // The grip point sits off the wrist and turns with the hand, so the wrist target is refined a few times.
        for (var pass = 0; pass < 4; pass++)
        {
            var wristTarget = gripTarget - Vector3.Transform(gripInHand, handRotation);
            shortfall = ReachSolver.Solve(shoulder, elbow, wrist, wristTarget, out newElbow, out newWrist);

            turnUpper = DeformMath.FromTo(upperDirection, Vector3.Normalize(newElbow - shoulder));
            var carried = Vector3.Transform(lowerDirection, turnUpper);
            turnLower = Quaternion.Normalize(DeformMath.FromTo(carried, Vector3.Normalize(newWrist - newElbow)) * turnUpper);
            handRotation = Quaternion.Normalize(turnLower * hand.RestEnd.Rot);
        }

        if (!float.IsFinite(newElbow.X + newElbow.Y + newElbow.Z + newWrist.X + newWrist.Y + newWrist.Z))
            return shortfall;

        editor.MoveSubtree(hand.Upper, shoulder, shoulder, turnUpper, includeSelf: false, exclude: hand.Lower);
        editor.Set(hand.Upper, new Xform(shoulder, Quaternion.Normalize(turnUpper * hand.RestUpper.Rot), hand.RestUpper.Scale));

        editor.MoveSubtree(hand.Lower, elbow, newElbow, turnLower, includeSelf: false, exclude: hand.End);
        editor.Set(hand.Lower, new Xform(newElbow, Quaternion.Normalize(turnLower * hand.RestLower.Rot), hand.RestLower.Scale));

        editor.MoveSubtree(hand.End, wrist, newWrist, turnLower, includeSelf: false, exclude: BoneRef.None);
        editor.Set(hand.End, new Xform(newWrist, handRotation, hand.RestEnd.Scale));
        return shortfall;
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
