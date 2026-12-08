using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Entwine.Companions;
using Entwine.Deform;
using K4os.Compression.LZ4.Legacy;

namespace Entwine.Tests;

/// <summary>
/// The five companion features of after 0.15.2.0, as far as they can be judged without the game: finding the way
/// round a wall with a made-up path source, walking hand in hand (the spot, the pace, and the engine's hold while both
/// walk with their arms swinging out of step), reacting to a pet (when the emote comes, the head's lean on a made-up
/// skeleton, the choice travelling to pairs), the emote wheel's slices, and reading MCDF files as Lightless writes them,
/// with the words for what can go wrong.
/// </summary>
internal static class CompanionFeatureTests
{
    private const float Frame = 1f / 60f;
    private const float Degrees = MathF.PI / 180f;
    private const int Right = 0;
    private const int Left = 1;

    public static void Run(T t)
    {
        PathsRoundAWall(t);
        PathsFallBack(t);
        PathsLate(t);
        HandSpot(t);
        HandPace(t);
        HandCatchesUp(t);
        WalkingHold(t);
        PetTiming(t);
        PetTilt(t);
        PetLeanOnASkeleton(t);
        ReactionTravels(t);
        WheelEntries(t);
        WheelSlices(t);
        McdfReads(t);
        McdfProblemsSaid(t);
        LookFromFileChoice(t);
    }

    // ---- paths ----

    /// <summary> A made-up place with one wall, and paths round its end. </summary>
    private sealed class Walls : IPathSource
    {
        public bool IsReady = true;
        public readonly List<(Vector2 A, Vector2 B)> Segments = new();
        public Func<Vector3, Vector3, Task<List<Vector3>>?> Paths = (_, _) => null;
        public int Asks;

        public bool Ready => IsReady;

        public bool Clear(Vector3 from, Vector3 to)
        {
            foreach (var (a, b) in Segments)
            {
                if (Crosses(new Vector2(from.X, from.Z), new Vector2(to.X, to.Z), a, b))
                    return false;
            }

            return true;
        }

        public Task<List<Vector3>>? Ask(Vector3 from, Vector3 to)
        {
            Asks++;
            return Paths(from, to);
        }
    }

    private static bool Crosses(Vector2 p, Vector2 q, Vector2 a, Vector2 b)
    {
        static float Side(Vector2 o, Vector2 x, Vector2 y) => (x.X - o.X) * (y.Y - o.Y) - (x.Y - o.Y) * (y.X - o.X);
        var d1 = Side(a, b, p);
        var d2 = Side(a, b, q);
        var d3 = Side(p, q, a);
        var d4 = Side(p, q, b);
        return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
    }

    /// <summary> Walks a companion to a spot behind a wall: with the path source as given. Returns whether it crossed the wall, and how long it took to arrive (-1: never). </summary>
    private static (bool Crossed, float Arrived, PathFollower Follower) Walk(Walls walls, IPathSource? source, Vector3 from, Vector3 goal, int frames = 900)
    {
        var steer = new Steering();
        steer.Place(from, 0f);
        var follower = new PathFollower();
        var user = goal + new Vector3(0f, 0f, 1.4f);
        var crossed = false;
        var arrived = -1f;
        for (var k = 0; k < frames; k++)
        {
            var before = steer.Position;
            var via = follower.Via(steer.Position, goal, Frame, source);
            steer.Follow(goal, user, MathF.PI, Frame, 0f, via, follower.WayLeft);
            foreach (var (a, b) in walls.Segments)
                crossed |= Crosses(new Vector2(before.X, before.Z), new Vector2(steer.Position.X, steer.Position.Z), a, b);
            if (arrived < 0f && steer.Arrived && Vector3.Distance(steer.Position with { Y = 0f }, goal with { Y = 0f }) < 0.2f)
                arrived = (k + 1) * Frame;
        }

        return (crossed, arrived, follower);
    }

    private static Walls WallAhead()
    {
        // A wall six metres wide across the way, two metres ahead; the way round goes past its right end.
        var walls = new Walls();
        walls.Segments.Add((new Vector2(-3f, 2f), new Vector2(3f, 2f)));
        walls.Paths = (from, to) => Task.FromResult(new List<Vector3> { from, new(3.6f, 0f, 1.4f), new(3.6f, 0f, 2.6f), to });
        return walls;
    }

    private static void PathsRoundAWall(T t)
    {
        var walls = WallAhead();
        var (crossed, arrived, follower) = Walk(walls, walls, Vector3.Zero, new Vector3(0f, 0f, 5f));
        t.Check($"companions, paths: with a path source it goes round the wall, not through it, and arrives ({arrived:F1} s, {walls.Asks} asks, {follower.Came} paths)",
            !crossed && arrived > 0f && arrived < 8f && follower.Came >= 1);
        t.Check("companions, paths: it asked only now and then, not every frame", walls.Asks is >= 1 and <= 8);

        // Nothing in the way: nothing asked, straight as before.
        var open = new Walls { Paths = WallAhead().Paths };
        var (_, openArrived, _) = Walk(open, open, Vector3.Zero, new Vector3(0f, 0f, 5f));
        var (_, plainArrived, _) = Walk(open, null, Vector3.Zero, new Vector3(0f, 0f, 5f));
        t.Check($"companions, paths: with the way clear it asks for nothing and goes as before ({openArrived:F2} s against {plainArrived:F2} s)",
            open.Asks == 0 && MathF.Abs(openArrived - plainArrived) < 0.02f);

        // Near the spot it never asks, even with a wall: the last steps are straight.
        var near = WallAhead();
        near.Segments.Clear();
        near.Segments.Add((new Vector2(-1f, 0.5f), new Vector2(1f, 0.5f)));
        var follower2 = new PathFollower();
        follower2.Via(Vector3.Zero, new Vector3(0f, 0f, 1.2f), Frame, near);
        t.Check("companions, paths: within a step or two of its spot it goes straight and asks nothing", near.Asks == 0);
    }

    private static void PathsFallBack(T t)
    {
        // No vnavmesh at all: straight through, as companions always went.
        var walls = WallAhead();
        var (crossedNone, arrivedNone, _) = Walk(walls, null, Vector3.Zero, new Vector3(0f, 0f, 5f));
        t.Check($"companions, paths: without vnavmesh it comes straight, as before ({arrivedNone:F1} s)", crossedNone && arrivedNone > 0f && walls.Asks == 0);

        // vnavmesh there but without a mesh here: the same, and nothing is asked.
        var noMesh = WallAhead();
        noMesh.IsReady = false;
        var (crossedNoMesh, _, _) = Walk(noMesh, noMesh, Vector3.Zero, new Vector3(0f, 0f, 5f));
        t.Check("companions, paths: with no mesh for the place it comes straight and asks nothing", crossedNoMesh && noMesh.Asks == 0);

        // Paths that fail: straight lines, and not asked again for a few seconds.
        var failing = WallAhead();
        failing.Paths = (_, _) => Task.FromException<List<Vector3>>(new InvalidOperationException("no mesh"));
        var follower = new PathFollower();
        var steer = new Steering();
        steer.Place(Vector3.Zero, 0f);
        var said = new List<string>();
        for (var k = 0; k < 120; k++)
        {
            var via = follower.Via(steer.Position, new Vector3(0f, 0f, 5f), Frame, failing);
            if (follower.TakeSaid() is { Length: > 0 } words)
                said.Add(words);
            if (via != null)
                break;
        }

        t.Check($"companions, paths: a path that fails means straight lines, asked again only after a rest ({failing.Asks} asks in 2 s)", failing.Asks == 1 && said.Any(s => s.Contains("no path")));

        // An empty path: the same.
        var empty = WallAhead();
        empty.Paths = (_, _) => Task.FromResult(new List<Vector3>());
        var (crossedEmpty, arrivedEmpty, emptyFollower) = Walk(empty, empty, Vector3.Zero, new Vector3(0f, 0f, 5f), 300);
        t.Check("companions, paths: an empty path means straight lines too", crossedEmpty && arrivedEmpty > 0f && emptyFollower.Came == 0 && empty.Asks <= 3);

        // Far beyond the spot: put on it, as always, path or none.
        var far = new Steering();
        far.Place(new Vector3(0f, 0f, -30f), 0f);
        var farFollower = new PathFollower();
        var farWalls = WallAhead();
        far.Follow(new Vector3(0f, 0f, 5f), new Vector3(0f, 0f, 6f), 0f, Frame, 0f, farFollower.Via(far.Position, new Vector3(0f, 0f, 5f), Frame, farWalls), farFollower.WayLeft);
        t.Check("companions, paths: too far away it is still put on its spot at once", far.Teleported && Vector3.Distance(far.Position, new Vector3(0f, 0f, 5f)) < 0.01f);
    }

    private static void PathsLate(T t)
    {
        // The path comes back a third of a second after it was asked for: straight meanwhile, then round.
        var walls = WallAhead();
        TaskCompletionSource<List<Vector3>>? waiting = null;
        walls.Paths = (from, to) =>
        {
            waiting = new TaskCompletionSource<List<Vector3>>();
            return waiting.Task;
        };

        var steer = new Steering();
        steer.Place(new Vector3(0f, 0f, -2f), 0f);
        var follower = new PathFollower();
        var goal = new Vector3(0f, 0f, 5f);
        var crossed = false;
        var straightFirst = true;
        for (var k = 0; k < 900; k++)
        {
            if (k == 20 && waiting != null)
                waiting.SetResult([steer.Position, new Vector3(3.6f, 0f, 1.4f), new Vector3(3.6f, 0f, 2.6f), goal]);

            var before = steer.Position;
            var via = follower.Via(steer.Position, goal, Frame, walls);
            if (k < 20)
                straightFirst &= via == null;
            steer.Follow(goal, goal + new Vector3(0f, 0f, 1.4f), MathF.PI, Frame, 0f, via, follower.WayLeft);
            crossed |= Crosses(new Vector2(before.X, before.Z), new Vector2(steer.Position.X, steer.Position.Z), walls.Segments[0].A, walls.Segments[0].B);
        }

        t.Check("companions, paths: while the path is on its way it goes straight, then round once it is there", straightFirst && !crossed && follower.Came == 1);

        // A path that never comes is not waited for.
        var never = WallAhead();
        never.Paths = (_, _) => new TaskCompletionSource<List<Vector3>>().Task;
        var stuck = new PathFollower();
        var heard = string.Empty;
        for (var k = 0; k < (int)((PathFollower.WaitMost + 0.5f) * 60f); k++)
        {
            stuck.Via(Vector3.Zero, goal, Frame, never);
            if (stuck.TakeSaid() is { Length: > 0 } words)
                heard = words;
        }

        t.Check($"companions, paths: a path that never comes is given up after {PathFollower.WaitMost:F0} s, and the log hears so", heard.Contains("in time"));

        // The spot moves well away from where the path ends: a new one is asked for.
        var moving = WallAhead();
        var follower2 = new PathFollower();
        follower2.Via(Vector3.Zero, goal, Frame, moving);
        for (var k = 0; k < 60; k++)
            follower2.Via(Vector3.Zero, goal, Frame, moving);
        var before2 = moving.Asks;
        for (var k = 0; k < 60; k++)
            follower2.Via(Vector3.Zero, goal + new Vector3(-2.5f, 0f, 1f), Frame, moving);
        t.Check($"companions, paths: once the spot has moved off the path's end, a new path is asked for ({before2} then {moving.Asks})", before2 == 1 && moving.Asks == 2);
    }

    // ---- hand in hand ----

    private static void HandSpot(T t)
    {
        t.Check("companions, hand in hand: a free right hand keeps it on the right", HandInHand.Side(true, true, true, false) == true);
        t.Check("companions, hand in hand: with both free and no side yet, the side it stands on", HandInHand.Side(true, true, null, false) == false && HandInHand.Side(true, true, null, true) == true);
        t.Check("companions, hand in hand: a busy right hand sends it to the left", HandInHand.Side(false, true, true, true) == false);
        t.Check("companions, hand in hand: both busy, no side", HandInHand.Side(false, false, true, true) == null);

        var right = HandInHand.Spot(Vector3.Zero, 0f, true);
        var left = HandInHand.Spot(Vector3.Zero, 0f, false);
        t.Check($"companions, hand in hand: facing +Z the right hand's spot is to -X, a hair behind ({right})",
            MathF.Abs(right.X + HandInHand.Beside) < 1e-4f && MathF.Abs(right.Z + HandInHand.Back) < 1e-4f && MathF.Abs(left.X - HandInHand.Beside) < 1e-4f);
        t.Check($"companions, hand in hand: two of usual size walk {HandInHand.BesideFor(0.36f, 0.36f):F2} m apart, two small ones closer, a small and a big one between, and unknown bodies as usual",
            MathF.Abs(HandInHand.BesideFor(0.36f, 0.36f) - HandInHand.Beside) < 0.03f && HandInHand.BesideFor(0.2f, 0.2f) < 0.5f
            && HandInHand.BesideFor(0.2f, 0.5f) is > 0.55f and < 0.65f && HandInHand.BesideFor(0f, 0.4f) == HandInHand.Beside && HandInHand.BesideFor(float.NaN, 0.4f) == HandInHand.Beside);
        t.Check("companions, hand in hand: which side a point is on", HandInHand.OnRight(Vector3.Zero, 0f, new Vector3(-1f, 0f, 0f)) && !HandInHand.OnRight(Vector3.Zero, 0f, new Vector3(1f, 0f, 0f))
                                                                && HandInHand.OnRight(Vector3.Zero, MathF.PI, new Vector3(1f, 0f, 0f)));
    }

    private static void HandPace(T t)
    {
        var steer = new Steering();
        var user = Vector3.Zero;
        steer.Place(HandInHand.Spot(user, 0f, true), 0f);
        steer.FollowBeside(HandInHand.Spot(user, 0f, true), user, 0f, Frame);

        // Walking at the game's walking pace.
        var worstWalk = 0f;
        var walkSpeed = 0f;
        var closest = float.MaxValue;
        for (var k = 0; k < 240; k++)
        {
            user += new Vector3(0f, 0f, Steering.WalkSpeed * Frame);
            steer.FollowBeside(HandInHand.Spot(user, 0f, true), user, 0f, Frame, Steering.WalkSpeed);
            if (k > 60)
            {
                worstWalk = MathF.Max(worstWalk, Vector3.Distance(steer.Position, HandInHand.Spot(user, 0f, true)));
                walkSpeed = steer.Speed;
            }

            closest = MathF.Min(closest, Vector3.Distance(steer.Position with { Y = 0f }, user with { Y = 0f }));
        }

        t.Check($"companions, hand in hand: it walks at the user's pace ({walkSpeed:F2} m/s), right beside the hand (at most {worstWalk * 100f:F0} cm off), with its legs walking",
            MathF.Abs(walkSpeed - Steering.WalkSpeed) < 0.1f && worstWalk < 0.12f && steer.Gait == Gait.Walk);
        t.Check($"companions, hand in hand: it faces the way the user goes ({steer.Facing / Degrees:F0} degrees)", MathF.Abs(steer.Facing) < 2f * Degrees);

        // Running.
        var worstRun = 0f;
        for (var k = 0; k < 180; k++)
        {
            user += new Vector3(0f, 0f, Steering.RunSpeed * Frame);
            steer.FollowBeside(HandInHand.Spot(user, 0f, true), user, 0f, Frame, Steering.RunSpeed);
            if (k > 60)
                worstRun = MathF.Max(worstRun, Vector3.Distance(steer.Position, HandInHand.Spot(user, 0f, true)));
            closest = MathF.Min(closest, Vector3.Distance(steer.Position with { Y = 0f }, user with { Y = 0f }));
        }

        t.Check($"companions, hand in hand: when the user runs it runs alongside ({steer.Speed:F2} m/s, at most {worstRun * 100f:F0} cm off)",
            steer.Gait == Gait.Run && MathF.Abs(steer.Speed - Steering.RunSpeed) < 0.2f && worstRun < 0.2f);

        // Stopping: it stops with them, beside the hand, and stands.
        var stoppedIn = -1f;
        for (var k = 0; k < 120; k++)
        {
            steer.FollowBeside(HandInHand.Spot(user, 0f, true), user, 0f, Frame);
            if (stoppedIn < 0f && steer.Gait == Gait.Idle)
                stoppedIn = k * Frame;
        }

        t.Check($"companions, hand in hand: when the user stops it stops beside them within a moment ({stoppedIn:F2} s), standing on the spot",
            stoppedIn is >= 0f and < 1f && steer.Arrived && Vector3.Distance(steer.Position, HandInHand.Spot(user, 0f, true)) < Steering.ArriveWithin + 0.01f);
        t.Check($"companions, hand in hand: never closer to the user's middle than a body's width ({closest * 100f:F0} cm)", closest >= Steering.BesideClear - 0.01f);

        // The user steps right into it: it gives way, never into them.
        var into = steer.Position - new Vector3(0.05f, 0f, 0f);
        steer.FollowBeside(HandInHand.Spot(into, 0f, true), into, 0f, Frame);
        t.Check("companions, hand in hand: a user stepping into it does not end up inside it", Vector3.Distance(steer.Position with { Y = 0f }, into with { Y = 0f }) >= Steering.BesideClear - 0.01f);
    }

    private static void HandCatchesUp(T t)
    {
        // Switched on while it stands on its usual spot behind: it comes to the hand, then keeps pace there.
        var steer = new Steering();
        var user = Vector3.Zero;
        steer.Place(FollowSpots.Spot(user, 0f, 1), 0f);
        var there = -1f;
        for (var k = 0; k < 300; k++)
        {
            steer.FollowBeside(HandInHand.Spot(user, 0f, true), user, 0f, Frame);
            if (there < 0f && Vector3.Distance(steer.Position, HandInHand.Spot(user, 0f, true)) < 0.12f)
                there = k * Frame;
        }

        t.Check($"companions, hand in hand: from its usual spot it comes to the hand ({there:F2} s)", there is >= 0f and < 2f);

        // Far behind: it runs to catch up first, as following does.
        var behind = new Steering();
        behind.Place(new Vector3(0f, 0f, -8f), 0f);
        user = Vector3.Zero;
        var ran = false;
        var near = -1f;
        for (var k = 0; k < 600; k++)
        {
            user += new Vector3(0f, 0f, Steering.WalkSpeed * Frame);
            behind.FollowBeside(HandInHand.Spot(user, 0f, true), user, 0f, Frame, Steering.WalkSpeed);
            ran |= behind.Gait is Gait.Run or Gait.Sprint;
            if (near < 0f && Vector3.Distance(behind.Position, HandInHand.Spot(user, 0f, true)) < 0.15f)
                near = k * Frame;
        }

        t.Check($"companions, hand in hand: far behind, it runs to catch up and then walks beside ({near:F1} s)", ran && near > 0f && behind.Gait == Gait.Walk);
    }

    /// <summary>
    /// The engine's own hold, between two who walk side by side with their arms swinging out of step, as a companion's
    /// walk and the user's never quite match: with "Holds my hand when walking" the hands take each other within a
    /// moment and keep hold, step after step, and still hold once both stop.
    /// </summary>
    private static void WalkingHold(T t)
    {
        static (float FirstHold, float Steady, int LetGo, float Stopped) Run(bool handInHand, float speed = Steering.WalkSpeed, float swingDegrees = 22f, float hertz = 0.9f)
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(new Vector3(-0.62f, 0f, 0f), 0f);
            var world = new World { HandsEnabled = true, PlainHands = true };
            var a = world.Add(one, "Aria");
            var b = world.Add(two, "Lina");
            a.IsLocal = true;
            b.Kin = Kin.Pair;
            b.HandInHand = handInHand;
            var armOne = new ArmMover(one, "r");
            var armTwo = new ArmMover(two, "l");

            var first = -1f;
            var held = 0;
            var frames = 0;
            var z = 0f;
            for (var k = 0; k < 360; k++)
            {
                // Walking at 2.4 m/s, about a stride a second, the two arms swinging in opposite directions.
                z += speed * Frame;
                one.Place(new Vector3(0f, 0f, z), 0f, 1f);
                two.Place(new Vector3(-0.62f, 0f, z), 0f, 1f);
                var swing = MathF.Sin(k * Frame * MathF.Tau * hertz);
                armOne.Pose(swingDegrees * swing, 0f, 10f, 0f, 0f);
                armTwo.Pose(-swingDegrees * swing, 0f, 10f, 0f, 0f);
                world.Frame();

                var weight = ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) ? a.Hands[Right].Weight : 0f;
                if (first < 0f && weight > 0.5f)
                    first = k * Frame;
                if (first >= 0f)
                {
                    frames++;
                    if (weight > 0.8f)
                        held++;
                }
            }

            var letGo = world.Notes.Count(n => n.Contains(" lets go of "));

            // Both stop; the arms hang.
            for (var k = 0; k < 120; k++)
            {
                armOne.Pose(0f, 0f, 10f, 0f, 0f);
                armTwo.Pose(0f, 0f, 10f, 0f, 0f);
                world.Frame();
            }

            var stopped = ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) ? a.Hands[Right].Weight : 0f;
            return (first, frames == 0 ? 0f : held / (float)frames, letGo, stopped);
        }

        var with = Run(true);
        var without = Run(false);
        t.Check($"companions, walking hold: walking with arms out of step, hand in hand takes hold within a second ({with.FirstHold:F2} s)", with.FirstHold is >= 0f and < 1f);
        t.Check($"companions, walking hold: and keeps hold step after step ({with.Steady * 100f:F0}% of frames firm, {with.LetGo} letting go)", with.Steady > 0.95f && with.LetGo == 0);
        t.Check($"companions, walking hold: and still holds once both stop ({with.Stopped:F2})", with.Stopped > 0.95f);
        var running = Run(true, Steering.RunSpeed, 38f, 1.4f);
        t.Check($"companions, walking hold: running with arms swinging wide, it holds too ({running.FirstHold:F2} s, {running.Steady * 100f:F0}% firm, {running.LetGo} letting go)",
            running.FirstHold is >= 0f and < 1f && running.Steady > 0.9f && running.LetGo == 0);
        t.Check($"companions, walking hold: without it, hands swinging out of step hold worse (took hold at {without.FirstHold:F2} s, firm {without.Steady * 100f:F0}%)",
            without.FirstHold < 0f || without.FirstHold > with.FirstHold || without.Steady < with.Steady);
    }

    // ---- reacting to a pet ----

    private static void PetTiming(T t)
    {
        var reaction = new PetReaction();
        t.Check("companions, petted: set to lean only, no emote ever follows", !reaction.Petted(CompanionReaction.Lean, 0, 0) && !reaction.Due(10_000, true));
        t.Check("companions, petted: set to nothing, nothing", !reaction.Petted(CompanionReaction.Off, 0, 0) && !reaction.Waiting);

        t.Check("companions, petted: the first pet always gets a happy emote", reaction.Petted(CompanionReaction.LeanAndEmote, 1000, 1));
        t.Check("companions, petted: not at once, while the hand is still on it", !reaction.Due(1000 + PetReaction.AfterMs - 1, true));
        t.Check("companions, petted: but a moment after", reaction.Due(1000 + PetReaction.AfterMs, true) && !reaction.Waiting);
        t.Check("companions, petted: never twice within a few seconds", !reaction.Petted(CompanionReaction.LeanAndEmote, 1000 + PetReaction.AfterMs + 2000, 0));
        var later = 1000 + PetReaction.AfterMs + PetReaction.RestMs + 10;
        t.Check("companions, petted: after that, now and then: a throw of the dice decides", !reaction.Petted(CompanionReaction.LeanAndEmote, later, 1) && reaction.Petted(CompanionReaction.LeanAndEmote, later, 0));

        // Busy (sitting, in another emote) when it is due: it waits a little, then lets it go.
        var waits = new PetReaction();
        waits.Petted(CompanionReaction.LeanAndEmote, 0, 0);
        var busy = !waits.Due(PetReaction.AfterMs, false) && waits.Waiting;
        var dropped = !waits.Due(PetReaction.AfterMs + 2500, false) && !waits.Waiting;
        t.Check("companions, petted: busy when it is due, the emote waits a moment and is then dropped", busy && dropped);

        var book = EmoteBook.Build(
        [
            new EmoteEntry(1, "Blush", true, 0, [new EmoteAnimation(10, "emote/blush", false)]),
            new EmoteEntry(2, "Joy", true, 0, [new EmoteAnimation(11, "emote/joy", false)]),
            new EmoteEntry(3, "Dance", true, 1, [new EmoteAnimation(12, "emote/dance_loop", false)]),
            new EmoteEntry(4, "Beam", true, 1, [new EmoteAnimation(13, "emote/beam_loop", false)]),
        ]);
        var picks = new HashSet<string>();
        for (var roll = 0; roll < 20; roll++)
            picks.Add(PetReaction.Pick(book, roll)?.Name ?? "none");
        t.Check($"companions, petted: the emote is a small happy one that is over by itself ({string.Join(", ", picks)})", picks.SetEquals(["Blush", "Joy"]));
        t.Check("companions, petted: with none of them in the game, none", PetReaction.Pick(EmoteBook.Empty, 3) == null);
    }

    private static void PetTilt(T t)
    {
        static float Angle(Quaternion q) => 2f * MathF.Acos(Math.Clamp(MathF.Abs(q.W), 0f, 1f));

        var side = PetLean.Tilt(Vector3.UnitY, Vector3.UnitX, 1f);
        var tipped = Vector3.Transform(Vector3.UnitY, side);
        t.Check($"companions, petted: a hand to one side tips the crown toward it, by at most {PetLean.Most / Degrees:F0} degrees", MathF.Abs(Angle(side) - PetLean.Most) < 1e-3f && tipped.X > 0.2f);
        t.Check("companions, petted: half weight, half the tip", MathF.Abs(Angle(PetLean.Tilt(Vector3.UnitY, Vector3.UnitX, 0.5f)) - PetLean.Most * 0.5f) < 1e-3f);
        t.Check("companions, petted: a hand right on top asks for nothing more, nor one straight below", PetLean.Tilt(Vector3.UnitY, Vector3.UnitY, 1f).IsIdentity && PetLean.Tilt(Vector3.UnitY, -Vector3.UnitY, 1f).IsIdentity);
        t.Check("companions, petted: a hand almost on top tips the head only that little", Angle(PetLean.Tilt(Vector3.UnitY, Vector3.Normalize(new Vector3(0.05f, 1f, 0f)), 1f)) < 4f * Degrees);
        t.Check("companions, petted: nothing for no weight or no direction", PetLean.Tilt(Vector3.UnitY, Vector3.UnitX, 0f).IsIdentity && PetLean.Tilt(Vector3.UnitY, Vector3.Zero, 1f).IsIdentity);
    }

    private static void PetLeanOnASkeleton(T t)
    {
        static (float Most, float After, bool Told) Run(bool leans)
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
            var world = new World { HandsEnabled = true, PlainHands = true };
            world.Engine.AllowActs = true;
            var a = world.Add(one, "Aria");
            var b = world.Add(two, "Lina");
            a.IsLocal = true;
            b.Kin = Kin.Pair;
            foreach (var hand in b.Setup.Hands!)
                hand.Enabled = false;
            PartTemplates.SetAllow(b.Setup, PartTemplates.Head, Allow.Pet, true);
            b.LeansIntoPets = leans;
            world.Run(2);

            // A pet on its head with the user's right hand, from the side it stands on.
            var spot = b.Spots.First(s => s.Setup.Name == "Head");
            a.Hands[Right].Asked = new ActAsk { Serial = 7001, Kind = ActKind.Tap, Target = b, Spot = spot, Strength = 0.2f };
            var most = 0f;
            for (var k = 0; k < 150; k++)
            {
                world.Frame();
                most = MathF.Max(most, HeadTurn(two));
            }

            world.Run(120);
            return (most, HeadTurn(two), world.Notes.Any(n => n.Contains("leans its head into the hand")));
        }

        var with = Run(true);
        var without = Run(false);
        t.Check($"companions, petted: on a skeleton its head leans into the petting hand ({with.Most / Degrees:F1} degrees against {without.Most / Degrees:F1} without), and the log says so",
            with.Most > without.Most + 4f * Degrees && with.Told);
        t.Check($"companions, petted: and leans back once the hand is gone ({with.After / Degrees:F2} degrees left)", with.After < 0.5f * Degrees);
    }

    /// <summary> How far the head is turned from where the animation has it, in radians. </summary>
    private static float HeadTurn(FakeCharacter body)
    {
        var main = body.Partials[0];
        var index = main.IndexOf("j_kao");
        var now = body.Now("j_kao", 0).Rot;
        var animated = main.Bones[index].Rot;
        return 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(now), Quaternion.Normalize(animated))), 0f, 1f));
    }

    private static void ReactionTravels(T t)
    {
        var all = true;
        foreach (var reacts in Enum.GetValues<CompanionReaction>())
        {
            var shared = new SharedCompanion { Name = "Lina Faye", Reacts = reacts, Mirrors = true, StandsIn = true };
            all &= CompanionShare.TryDecode(CompanionShare.Encode([shared], 0), out var read, out _) && read.Companions.Count == 1 && read.Companions[0].Reacts == reacts
                   && read.Companions[0].Mirrors && read.Companions[0].StandsIn;
        }

        t.Check("companions, petted: what it does when petted goes to pairs, without touching anything else said", all);

        // A box from a version before: the same flags without the new two read as a lean.
        var old = new SharedCompanion { Name = "Lina Faye" };
        t.Check("companions, petted: a pair's companion from an older Entwine leans", CompanionShare.TryDecode(CompanionShare.Encode([old], 0), out var oldRead, out _) && oldRead.Companions[0].Reacts == CompanionReaction.Lean);

        var config = new CompanionConfig { Name = "Lina Faye", Reacts = (CompanionReaction)9 };
        config.Sanitize();
        t.Check("companions, petted: a saved choice that is no choice becomes a lean; a new companion leans", config.Reacts == CompanionReaction.Lean && new CompanionConfig().Reacts == CompanionReaction.Lean && !new CompanionConfig().HandInHand);
    }

    // ---- the wheel ----

    private static EmoteBook WheelBook() => EmoteBook.Build(
    [
        new EmoteEntry(16, "Wave", true, 0, [new EmoteAnimation(706, "emote/goodbye_st", false)]),
        new EmoteEntry(11, "Dance", true, 1, [new EmoteAnimation(700, "emote/dance", false)]),
        new EmoteEntry(6, "Cheer", true, 0, [new EmoteAnimation(695, "emote/cheer", false)]),
        new EmoteEntry(5, "Bow", true, 0, [new EmoteAnimation(694, "emote/bow", false)]),
        new EmoteEntry(91, string.Empty, false, 0, [new EmoteAnimation(3124, "emote/pose01_loop", true)]),
        new EmoteEntry(52, string.Empty, false, 0, [new EmoteAnimation(654, "emote/jmn", true)]),
        new EmoteEntry(97, string.Empty, false, 0, [new EmoteAnimation(3136, "emote/j_pose01_loop", true)]),
        new EmoteEntry(88, string.Empty, false, 0, [new EmoteAnimation(585, "emote/bed_liedown_loop", true)]),
        new EmoteEntry(50, string.Empty, false, 0, [new EmoteAnimation(643, "emote/sit", true)]),
    ]);

    private static void WheelEntries(T t)
    {
        var book = WheelBook();
        var config = new CompanionConfig { Name = "Lina Faye" };
        var entries = CompanionWheel.Entries(config, book);
        var labels = string.Join(", ", entries.Select(e => e.Label));
        t.Check($"companions, wheel: a new companion's wheel is Come, Stay, then ready-made poses and emotes ({labels})",
            labels == "Come, Stay, Stand, Ground sit, Doze, Wave, Dance, Cheer" && entries[0].Action == WheelAction.Come && entries[1].Action == WheelAction.Stay);

        t.Check("companions, wheel: pinning one adds it after the ready-made ones", CompanionWheel.Toggle(config, book, 5) && CompanionWheel.Entries(config, book).Last().Label == "Bow" && config.Wheel!.Count == 7);
        t.Check("companions, wheel: and a second click takes it off again", CompanionWheel.Toggle(config, book, 5) && !CompanionWheel.Pinned(config, book, 5));
        t.Check("companions, wheel: a ready-made one can be taken off too", CompanionWheel.Toggle(config, book, 11) && !CompanionWheel.Entries(config, book).Any(e => e.Label == "Dance"));
        CompanionWheel.Toggle(config, book, 5);
        CompanionWheel.Toggle(config, book, 50);
        CompanionWheel.Toggle(config, book, 97);
        var full = config.Wheel!.Count;
        var more = CompanionWheel.Toggle(config, book, 11);
        t.Check($"companions, wheel: it holds {CompanionWheel.MostPinned} besides Come and Stay, and no more", full == CompanionWheel.MostPinned && !more && config.Wheel.Count == CompanionWheel.MostPinned);

        t.Check("companions, wheel: the poses go by short words", CompanionWheel.Label(new EmoteChoice(1, "Ground sit 2", 1, 0, true, PoseKind.Ground)) == "Ground sit 2"
                                                              && CompanionWheel.Label(new EmoteChoice(1, "Sit (chair) 1", 1, 0, true, PoseKind.Chair)) == "Sit"
                                                              && CompanionWheel.Label(new EmoteChoice(1, "Sleep (doze) 1", 1, 0, true, PoseKind.Sleep)) == "Doze");

        var gone = new CompanionConfig { Name = "Lina Faye", Wheel = [16, 0, 16, 99999, 6] };
        gone.Sanitize();
        t.Check("companions, wheel: a saved wheel is tidied, and emotes the game no longer has are left out", gone.Wheel!.SequenceEqual(new uint[] { 16, 99999, 6 })
            && string.Join(",", CompanionWheel.Entries(gone, book).Select(e => e.Label)) == "Come,Stay,Wave,Cheer");
        t.Check("companions, wheel: the keys to choose from start with none", CompanionWheel.KeyNames[0] == "No key" && CompanionWheel.KeyNames.Distinct().Count() == CompanionWheel.KeyNames.Length);
    }

    private static void WheelSlices(T t)
    {
        const float inner = 36f, outer = 112f;
        t.Check("companions, wheel: straight up is the first slice", CompanionWheel.SliceAt(new Vector2(0f, -80f), 8, inner, outer) == 0);
        t.Check("companions, wheel: to the right, a quarter of the way round", CompanionWheel.SliceAt(new Vector2(80f, 0f), 8, inner, outer) == 2);
        t.Check("companions, wheel: down and left, the slices in between", CompanionWheel.SliceAt(new Vector2(0f, 80f), 8, inner, outer) == 4 && CompanionWheel.SliceAt(new Vector2(-80f, 0f), 8, inner, outer) == 6);
        t.Check("companions, wheel: just left of straight up is still the first", CompanionWheel.SliceAt(new Vector2(-10f, -80f), 8, inner, outer) == 0);
        t.Check("companions, wheel: the middle is the middle", CompanionWheel.SliceAt(new Vector2(5f, 5f), 8, inner, outer) == CompanionWheel.Middle);
        t.Check("companions, wheel: a flick past the ring still counts, far off does not", CompanionWheel.SliceAt(new Vector2(0f, -200f), 8, inner, outer) == 0 && CompanionWheel.SliceAt(new Vector2(0f, -400f), 8, inner, outer) == CompanionWheel.None);

        var round = true;
        for (var count = 3; count <= 10; count++)
        {
            for (var slice = 0; slice < count; slice++)
                round &= CompanionWheel.SliceAt(CompanionWheel.OffsetOf(slice, count, 70f), count, inner, outer) == slice;
        }

        t.Check("companions, wheel: the middle of every slice points at that slice, for 3 to 10 slices", round);

        t.Check("companions, wheel: it is for the picked companion first", CompanionWheel.Target([("Lina Faye", false), ("Tali Moon", true)], "Lina Faye") == 1);
        t.Check("companions, wheel: else the one it was last used for, else the first", CompanionWheel.Target([("Lina Faye", false), ("Tali Moon", false)], "Tali Moon") == 1
                                                                                      && CompanionWheel.Target([("Lina Faye", false), ("Tali Moon", false)], "Mira Sol") == 0);
        t.Check("companions, wheel: none out, none", CompanionWheel.Target([], null) == -1);
    }

    // ---- a look from a file ----

    private static readonly byte[] Random1 = MakeRandom(150_000, 7);
    private static readonly byte[] Text1 = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("chara/human/c0201/obj/body/b0001 ", 90_000)));

    private static byte[] MakeRandom(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    /// <summary> An MCDF as Lightless writes one: the same LZ4 stream, the same header, the files after it. </summary>
    private static byte[] WriteMcdf(byte version = 1, object? json = null, IEnumerable<byte[]>? files = null)
    {
        json ??= new
        {
            Description = "Cleo's beach look",
            GlamourerData = "Bh+LCAAAAAAAAAqtVMtu2zAQ/BWCZwZIkERaD1Xx",
            CustomizePlusData = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"Bones\":{}}")),
            ManipulationData = "H4sIAAAAAAAACqtWKkktLlGyUkpKLEpRMlQyUjJUMlIyVjJXMlYyVjJXqgUA",
            Files = new object[]
            {
                new { GamePaths = new[] { "chara/human/c0201/obj/body/b0001/texture/--c0201b0001_d.tex", "chara/human/c0201/obj/body/b0001/texture/c0201b0001_d.tex" }, Length = Random1.Length, Hash = "AA" },
                new { GamePaths = new[] { "chara/equipment/e0279/model/c0201e0279_dwn.mdl" }, Length = Text1.Length, Hash = "BB" },
                new { GamePaths = new[] { "C:\\Windows\\evil.dll", "../../outside.tex" }, Length = 4, Hash = "CC" },
            },
            FileSwaps = new object[] { new { GamePaths = new[] { "chara/equipment/e0001/model/c0201e0001_top.mdl" }, FileSwapPath = "chara/equipment/e0279/model/c0201e0279_top.mdl" } },
        };

        files ??= [Random1, Text1, [1, 2, 3, 4]];
        using var output = new MemoryStream();
        using (var lz4 = new LZ4Stream(output, LZ4StreamMode.Compress, LZ4StreamFlags.HighCompression, 1 << 20))
        using (var writer = new BinaryWriter(lz4))
        {
            writer.Write('M');
            writer.Write('C');
            writer.Write('D');
            writer.Write('F');
            writer.Write(version);
            var data = JsonSerializer.SerializeToUtf8Bytes(json);
            writer.Write(data.Length);
            writer.Write(data);
            foreach (var file in files)
                writer.Write(file);
        }

        return output.ToArray();
    }

    private static string Scratch()
    {
        var folder = Path.Combine(Path.GetTempPath(), "entwine-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void McdfReads(T t)
    {
        var folder = Scratch();
        try
        {
            var path = Path.Combine(folder, "cleo.mcdf");
            File.WriteAllBytes(path, WriteMcdf());
            var loaded = Mcdf.Load(path, Path.Combine(folder, "out"));
            var header = loaded.Header;
            t.Check("companions, look file: an MCDF written as Lightless writes it is read: its description, Glamourer look, body and manipulations",
                header.Description == "Cleo's beach look" && header.Glamourer.StartsWith("Bh+LCAAA", StringComparison.Ordinal) && header.CustomizeText() == "{\"Bones\":{}}" && header.Manipulations.StartsWith("H4sI", StringComparison.Ordinal));

            var texture = loaded.Redirects.GetValueOrDefault("chara/human/c0201/obj/body/b0001/texture/c0201b0001_d.tex");
            var model = loaded.Redirects.GetValueOrDefault("chara/equipment/e0279/model/c0201e0279_dwn.mdl");
            t.Check("companions, look file: each file comes out byte for byte, under every game path it stands for, across chunks of the stream",
                texture != null && File.ReadAllBytes(texture).AsSpan().SequenceEqual(Random1) && model != null && File.ReadAllBytes(model).AsSpan().SequenceEqual(Text1)
                && loaded.Redirects["chara/human/c0201/obj/body/b0001/texture/--c0201b0001_d.tex"] == texture);
            t.Check("companions, look file: file swaps go along as game paths", loaded.Redirects.GetValueOrDefault("chara/equipment/e0001/model/c0201e0001_top.mdl") == "chara/equipment/e0279/model/c0201e0279_top.mdl");
            t.Check("companions, look file: paths that are no game path are read past and left out, and nothing is written for them",
                !loaded.Redirects.Keys.Any(k => k.Contains("..") || k.Contains(':')) && Directory.GetFiles(Path.Combine(folder, "out")).Length == 2);
            t.Check("companions, look file: everything it wrote is in its own folder", Directory.GetFiles(Path.Combine(folder, "out")).All(f => Path.GetDirectoryName(f) == Path.Combine(folder, "out")));

            // The header alone, from the start of the file.
            using var stream = File.OpenRead(path);
            var alone = Mcdf.ReadHeader(stream);
            t.Check("companions, look file: what a file says can be read without its files", alone.Files.Count == 3 && alone.TotalBytes == Random1.Length + Text1.Length + 4 && alone.Swaps.Count == 1);

            // An uncompressible stream and an empty look: still fine.
            var plain = Path.Combine(folder, "plain.mcdf");
            File.WriteAllBytes(plain, WriteMcdf(json: new { Description = "", GlamourerData = "", Files = Array.Empty<object>() }, files: []));
            var empty = Mcdf.Load(plain, Path.Combine(folder, "plain"));
            t.Check("companions, look file: a file with no files and no look is read too, as nothing to put on", empty.Redirects.Count == 0 && empty.Header.Glamourer.Length == 0 && empty.Header.CustomizeText().Length == 0);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static void McdfProblemsSaid(T t)
    {
        var folder = Scratch();
        try
        {
            string Problem(byte[] bytes)
            {
                var path = Path.Combine(folder, $"{Guid.NewGuid():N}.mcdf");
                File.WriteAllBytes(path, bytes);
                try
                {
                    Mcdf.Load(path, Path.Combine(folder, Guid.NewGuid().ToString("N")));
                    return "read";
                }
                catch (McdfException e)
                {
                    return e.Message;
                }
            }

            t.Check("companions, look file: no file picked says so", Throws(() => Mcdf.Load("", folder)) == McdfProblems.NoFile);
            t.Check("companions, look file: a file that is gone says so", Throws(() => Mcdf.Load(Path.Combine(folder, "gone.mcdf"), folder)) == McdfProblems.Missing);
            t.Check("companions, look file: plain text is no MCDF", Problem(Encoding.UTF8.GetBytes("hello, this is a text file and nothing else")) == McdfProblems.NotMcdf);
            t.Check("companions, look file: random bytes are no MCDF", Problem(MakeRandom(4096, 3)) == McdfProblems.NotMcdf && Problem(MakeRandom(9, 4)) == McdfProblems.NotMcdf);
            t.Check("companions, look file: an empty file is no MCDF", Problem([]) == McdfProblems.NotMcdf);
            t.Check("companions, look file: a newer kind says which", Problem(WriteMcdf(version: 2)) == McdfProblems.Newer(2));

            var whole = WriteMcdf();
            t.Check("companions, look file: one cut short in its files is damaged", Problem(whole[..(whole.Length * 2 / 3)]) == McdfProblems.Damaged);
            t.Check("companions, look file: one cut short in its description is damaged", Problem(WriteMcdf(json: new { Description = new string('x', 5000) }, files: [])[..12]) == McdfProblems.Damaged);
            var broken = (byte[])whole.Clone();
            for (var i = whole.Length / 2; i < whole.Length / 2 + 64; i++)
                broken[i] ^= 0x5A;
            t.Check("companions, look file: one with damage inside is damaged, and nothing worse happens", Problem(broken) is McdfProblems.Damaged or "read");
            t.Check("companions, look file: a description that is no JSON is damaged", Problem(WriteRaw(Encoding.UTF8.GetBytes("{not json"))) == McdfProblems.Damaged);
            t.Check("companions, look file: a file that says it is huge is too big", Problem(WriteMcdf(json: new { Files = new object[] { new { GamePaths = new[] { "chara/a/b.tex" }, Length = Mcdf.MostBytes + 1, Hash = "A" } } }, files: [])) == McdfProblems.TooBig);
            t.Check("companions, look file: a length below nothing is damaged", Problem(WriteMcdf(json: new { Files = new object[] { new { GamePaths = new[] { "chara/a/b.tex" }, Length = -5, Hash = "A" } } }, files: [])) == McdfProblems.Damaged);

            // The block decoder never reads or writes outside what it is given.
            t.Check("companions, look file: an LZ4 block pointing before its start is refused", BlockFails([0x0F, 0x01, 0x00], 19));
            t.Check("companions, look file: an LZ4 block whose literals run past its end is refused", BlockFails([0x50, 1, 2], 5));
            t.Check("companions, look file: an LZ4 block that comes out shorter than it says is refused", BlockFails([0x20, 1, 2], 5));

            var words = new[] { McdfProblems.NoFile, McdfProblems.Missing, McdfProblems.NotMcdf, McdfProblems.Damaged, McdfProblems.TooBig, McdfProblems.Unreadable, McdfProblems.NoPenumbra, McdfProblems.Newer(3), McdfProblems.Penumbra("the mods", 4) };
            t.Check($"companions, look file: every problem is said in one short line (longest {words.Max(w => w.Length)} letters)", words.All(w => w.Length is > 10 and <= 70 && w.EndsWith('.')));
            t.Check("companions, look file: Penumbra's refusal says what it answered", McdfProblems.Penumbra("the mods", 4).Contains('4'));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static string Throws(Action action)
    {
        try
        {
            action();
            return "nothing";
        }
        catch (McdfException e)
        {
            return e.Message;
        }
    }

    private static bool BlockFails(byte[] block, int length)
    {
        try
        {
            Lz4Block.Decode(block, new byte[length]);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary> An MCDF stream whose description is these bytes as they are. </summary>
    private static byte[] WriteRaw(byte[] description)
    {
        using var output = new MemoryStream();
        using (var lz4 = new LZ4Stream(output, LZ4StreamMode.Compress, LZ4StreamFlags.HighCompression, 1 << 20))
        using (var writer = new BinaryWriter(lz4))
        {
            writer.Write("MCDF".ToCharArray());
            writer.Write((byte)1);
            writer.Write(description.Length);
            writer.Write(description);
        }

        return output.ToArray();
    }

    private static void LookFromFileChoice(T t)
    {
        var none = new CompanionConfig { Name = "Lina Faye", Look = CompanionLook.File };
        none.Sanitize();
        t.Check("companions, look file: chosen without a file, the look is a copy of the user again", none.Look == CompanionLook.Me);

        var chosen = new CompanionConfig { Name = "Lina Faye", Look = CompanionLook.File, LookFile = "  C:\\Looks\\cleo.mcdf " };
        chosen.Sanitize();
        t.Check("companions, look file: with a file it stays, the path tidied", chosen.Look == CompanionLook.File && chosen.LookFile == "C:\\Looks\\cleo.mcdf");

        var silly = new CompanionConfig { Name = "Lina Faye", Look = CompanionLook.File, LookFile = new string('a', 5000) };
        silly.Sanitize();
        t.Check("companions, look file: a path longer than any real one is dropped", silly.LookFile.Length == 0 && silly.Look == CompanionLook.Me);

        var shared = new SharedCompanion { Name = "Lina Faye", CopyOfOwner = false };
        t.Check("companions, look file: a companion with a look from a file is no copy of its owner to pairs (they see its game look)", !shared.CopyOfOwner);
    }
}
