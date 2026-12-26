using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Companions, as far as they can be judged without the game: how one finds its way to its spot beside the user and keeps it, that several get spots of their own, what counts as a name, what is kept of a saved list, and which emotes there are. </summary>
internal static class CompanionTests
{
    private const float Frame = 1f / 60f;

    /// <summary> A user and one companion, stepped frame by frame, with everything worth judging noted along the way. </summary>
    private sealed class Walk
    {
        public Vector3 User;
        public float Facing;
        public readonly Heading Heading = new();
        public readonly Steering Steer = new();
        public int Spot;

        public float MostSpeedStep;
        public float MostTurnStep;
        public float MostMoveStep;
        public float Nearest = float.MaxValue;

        /// <summary> The nearest it came to the user while it was itself on the move: its own doing, not the user's. </summary>
        public float NearestMoving = float.MaxValue;
        public int Teleports;
        public float PathLength;

        public Vector3 SpotNow => FollowSpots.Spot(User, Heading.Angle, Spot);

        public void Step(Vector3 velocity, float dt = Frame, bool turnWithTravel = true)
        {
            User += velocity * dt;
            if (turnWithTravel && velocity.LengthSquared() > 0.01f)
                Facing = MathF.Atan2(velocity.X, velocity.Z);

            Heading.Update(User, Facing, dt);
            var (speed, facing, position) = (Steer.Speed, Steer.Facing, Steer.Position);
            Steer.Follow(SpotNow, User, Facing, dt, Heading.Speed);
            if (Steer.Teleported)
            {
                Teleports++;
                return;
            }

            MostSpeedStep = MathF.Max(MostSpeedStep, MathF.Abs(Steer.Speed - speed) / dt);
            MostTurnStep = MathF.Max(MostTurnStep, MathF.Abs(Steering.Wrap(Steer.Facing - facing)) / dt);
            var moved = Vector3.Distance(Steer.Position, position);
            MostMoveStep = MathF.Max(MostMoveStep, moved / dt);
            PathLength += moved;
            Nearest = MathF.Min(Nearest, Flat(Steer.Position - User));
            if (moved > 0f)
                NearestMoving = MathF.Min(NearestMoving, Flat(Steer.Position - User));
        }

        public void Run(float seconds, Vector3 velocity, float dt = Frame)
        {
            for (var t = 0f; t < seconds; t += dt)
                Step(velocity, dt);
        }
    }

    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

    public static void Run(T t)
    {
        Spots(t);
        Arrives(t);
        StandsStill(t);
        Eased(t);
        KeepsUp(t);
        Teleport(t);
        Turning(t);
        Staying(t);
        Gaits(t);
        Names(t);
        Saved(t);
        Emotes(t);
        Mirror(t);
        FollowDistance(t);
        CompanionMoreTests.Run(t);
    }

    /// <summary> How far the user gets before a companion comes along, and how far it trails: the least is as it always was. </summary>
    private static void FollowDistance(T t)
    {
        // The user walks off in a straight line and stops: how far they were as it set off, the furthest it was, and how far it is once both stand.
        (float SetOff, float Furthest, float Rests, int Jumps) Walk(float distance, float speed)
        {
            var (user, heading, steer) = (Vector3.Zero, new Heading(), new Steering());
            steer.Place(FollowSpots.Spot(user, 0f, 0), 0f);
            var start = steer.Position;
            var (setOff, furthest, jumps) = (0f, 0f, 0);
            for (var k = 0; k < 60 * 20; k++)
            {
                if (k < 60 * 8)
                    user += Vector3.UnitZ * speed * Frame;
                heading.Update(user, 0f, Frame);
                steer.Follow(FollowSpots.Spot(user, heading.Angle, 0, distance), user, 0f, Frame, heading.Speed, leash: Steering.Leash(distance));
                jumps += steer.Teleported ? 1 : 0;
                var apart = Flat(steer.Position - user);
                furthest = MathF.Max(furthest, apart);
                if (setOff == 0f && steer.Position != start)
                    setOff = apart;
            }

            return (setOff, furthest, Flat(steer.Position - user), jumps);
        }

        t.Check("companions, follow distance: the least is how it was before", Steering.Leash(CompanionConfig.FollowLeast) == Steering.StayNear
            && FollowSpots.Spot(Vector3.One, 0.4f, 1, CompanionConfig.FollowLeast) == FollowSpots.Spot(Vector3.One, 0.4f, 1));
        foreach (var speed in new[] { 2.4f, 6f })
        {
            var (near, middle, far) = (Walk(2f, speed), Walk(6f, speed), Walk(10f, speed));
            t.Check($"companions, follow distance at {speed:F1} m/s: it sets off later the further it is ({near.SetOff:F1}, {middle.SetOff:F1}, {far.SetOff:F1} m)",
                near.SetOff < 2.2f && middle.SetOff is > 5.5f and < 6.5f && far.SetOff is > 9.5f and < 10.5f);
            t.Check($"companions, follow distance at {speed:F1} m/s: and it trails further behind, also once both stand ({near.Rests:F1}, {middle.Rests:F1}, {far.Rests:F1} m)",
                near.Rests < 2f && middle.Rests > near.Rests + 1f && far.Rests > middle.Rests + 1f && far.Rests < CompanionShare.RestNearOwner);
            t.Check($"companions, follow distance at {speed:F1} m/s: it walks all the way, and is never left behind ({far.Furthest:F1} m at most)",
                near.Jumps + middle.Jumps + far.Jumps == 0 && far.Furthest < 16f);
        }

        // Standing, with the user walking round it within its leash: it turns along, or with "Looks at me: Never" not at all.
        float Turns(bool faces)
        {
            var (spot, steer, most) = (FollowSpots.Spot(Vector3.Zero, 0f, 0), new Steering(), 0f);
            steer.Place(spot, 0.3f);
            for (var k = 0; k < 600; k++)
            {
                var user = spot + new Vector3(MathF.Sin(k * 0.02f), 0f, MathF.Cos(k * 0.02f)) * 1.4f;
                steer.Follow(spot, user, 0f, Frame, 0f, faces: faces);
                most = MathF.Max(most, MathF.Abs(Steering.Wrap(steer.Facing - 0.3f)));
            }

            return most;
        }

        t.Check($"companions, looks at me: standing it turns to the user, with Never it does not ({Turns(true):F2}, {Turns(false):F2} rad)", Turns(true) > 1f && Turns(false) == 0f);

        var odd = new CompanionConfig { Name = "Lina Faye", FollowDistance = float.NaN };
        odd.Sanitize();
        var wide = new CompanionConfig { Name = "Lina Faye", FollowDistance = 99f };
        wide.Sanitize();
        t.Check("companions, follow distance: a saved one that makes no sense is brought back", odd.FollowDistance == CompanionConfig.FollowLeast && wide.FollowDistance == CompanionConfig.FollowMost);
    }

    private static void Spots(T t)
    {
        var user = new Vector3(10f, 2f, -4f);
        foreach (var heading in new[] { 0f, 1.1f, -2.4f, MathF.PI })
        {
            var spots = new List<Vector3>();
            for (var i = 0; i < CompanionConfig.MaxOut; i++)
                spots.Add(FollowSpots.Spot(user, heading, i));

            var forward = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
            for (var i = 0; i < spots.Count; i++)
            {
                var away = Flat(spots[i] - user);
                t.Check($"companions: spot {i + 1} is 1 to 1.5 m from the user (heading {heading:F1}): {away:F2}", away is >= 1f and <= 1.5f);
                t.Check($"companions: spot {i + 1} is beside or behind the user, never in front (heading {heading:F1})", Vector3.Dot(spots[i] - user, forward) <= 0.01f);
                t.Near($"companions: spot {i + 1} is at the user's height", spots[i].Y, user.Y, 1e-4f);
                for (var j = i + 1; j < spots.Count; j++)
                    t.Check($"companions: spots {i + 1} and {j + 1} are at least a metre apart (heading {heading:F1}): {Vector3.Distance(spots[i], spots[j]):F2}", Vector3.Distance(spots[i], spots[j]) >= 1f);
            }
        }

        t.Check("companions: more companions than can be out at once is the count of spots", FollowSpots.Count == CompanionConfig.MaxOut);
        t.Check("companions: the first companion gets the first spot", FollowSpots.FirstFree([]) == 0);
        t.Check("companions: the next gets the lowest spot nobody has", FollowSpots.FirstFree([0, 2]) == 1);
        t.Check("companions: a spot that came free is taken again", FollowSpots.FirstFree([1, 2, 3]) == 0);

        var heading2 = new Heading();
        heading2.Update(user, 0f, Frame);
        for (var i = 0; i < 120; i++)
            heading2.Update(user, i * 0.05f, Frame);
        t.Near("companions: turning on the spot leaves the heading alone", heading2.Angle, 0f, 1e-5f);

        var at = user;
        var before = heading2.Angle;
        for (var i = 0; i < 6; i++)
        {
            at += new Vector3(3f, 0f, 0f) * Frame;
            heading2.Update(at, MathF.PI / 2f, Frame);
        }

        t.Check("companions: walking another way turns the heading, but not in one go", heading2.Angle > before + 0.2f && heading2.Angle < MathF.PI / 2f - 0.2f);
        for (var i = 0; i < 120; i++)
        {
            at += new Vector3(3f, 0f, 0f) * Frame;
            heading2.Update(at, MathF.PI / 2f, Frame);
        }

        t.Near("companions: and it ends up the way the user walks", heading2.Angle, MathF.PI / 2f, 1e-3f);

        heading2.Update(at + new Vector3(500f, 0f, 0f), 2f, Frame);
        t.Near("companions: after a jump across the map the heading is the way the user faces", heading2.Angle, 2f, 1e-5f);
        t.Near("companions: and the jump is no speed", heading2.Speed, 0f, 1e-5f);
    }

    private static Walk Begin(int spot = 0, Vector3? companionAt = null)
    {
        var walk = new Walk { User = new Vector3(0f, 0f, 0f), Facing = 0f, Spot = spot };
        walk.Heading.Update(walk.User, walk.Facing, Frame);
        walk.Steer.Place(companionAt ?? walk.SpotNow, 0f);
        if (companionAt != null)
            walk.Steer.Rouse();
        return walk;
    }

    private static void Arrives(T t)
    {
        var walk = Begin(companionAt: new Vector3(4f, 0f, -3f));
        var start = Flat(walk.SpotNow - walk.Steer.Position);
        walk.Run(6f, Vector3.Zero);
        t.Check("companions: from a few metres off it arrives on its spot", walk.Steer.Arrived);
        t.Check($"companions: it stands within {Steering.ArriveWithin * 100f:F0} cm of its spot: {Flat(walk.SpotNow - walk.Steer.Position) * 100f:F1} cm", Flat(walk.SpotNow - walk.Steer.Position) <= Steering.ArriveWithin);
        t.Near("companions: arrived, it stands still", walk.Steer.Speed, 0f, 1e-4f);
        t.Check("companions: arrived, its legs are idle", walk.Steer.Gait == Gait.Idle);
        t.Check($"companions: it went straight there (walked {walk.PathLength:F2} m for {start:F2} m)", walk.PathLength <= start + 0.02f && walk.PathLength >= start - Steering.ArriveWithin - 0.01f);
        t.Check("companions: it was not put there, it walked", walk.Teleports == 0);
        t.Check($"companions: it keeps its distance from the user (nearest {walk.Nearest:F2} m)", walk.Nearest >= 1f);

        var all = true;
        var nearest = float.MaxValue;
        for (var spot = 0; spot < FollowSpots.Count; spot++)
        {
            for (var angle = 0f; angle < MathF.Tau; angle += MathF.Tau / 12f)
            {
                var from = new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * 6f;
                var each = Begin(spot, from);
                each.Run(6f, Vector3.Zero);
                all &= each.Steer.Arrived && Flat(each.SpotNow - each.Steer.Position) <= Steering.ArriveWithin && each.Steer.Speed == 0f;
            }

            var along = Begin(spot);
            along.Run(4f, new Vector3(0f, 0f, 2.4f));
            along.Run(3f, new Vector3(6f, 0f, 0f));
            along.Run(3f, Vector3.Zero);
            all &= along.Steer.Arrived;
            nearest = MathF.Min(nearest, along.Nearest);
        }

        t.Check("companions: from every side it arrives on every spot and stands", all);
        t.Check($"companions: walking along it never crowds the user (nearest {nearest:F2} m)", nearest >= 0.9f);

        var through = float.MaxValue;
        var roundAll = true;
        for (var spot = 0; spot < FollowSpots.Count; spot++)
        {
            foreach (var pace in new[] { 0f, 2.4f, 6f })
            {
                var round = Begin(spot);
                round.Run(3f, new Vector3(0f, 0f, 2.4f));
                round.Run(2f, Vector3.Zero);
                round.NearestMoving = float.MaxValue;

                round.Run(0.6f, new Vector3(0f, 0f, -2.4f));
                round.Run(3f, new Vector3(0f, 0f, -pace));
                round.Run(4f, Vector3.Zero);
                roundAll &= round.Steer.Arrived && round.Teleports == 0;
                through = MathF.Min(through, round.NearestMoving);
            }
        }

        t.Check("companions: when the user turns right round, it still gets to its spot on their other side", roundAll);
        t.Check($"companions: and goes round the user, not through them (nearest {through:F2} m)", through >= 0.9f);

        var beside = Begin(companionAt: new Vector3(0f, 0f, 1.3f));
        beside.Run(5f, Vector3.Zero);
        t.Check($"companions: sent to the other side of a standing user it goes round at arm's length (nearest {beside.Nearest:F2} m)",
            beside.Steer.Arrived && beside.Nearest >= 0.9f);

        foreach (var rate in new[] { 20f, 30f, 144f, 240f })
        {
            var each = Begin(companionAt: new Vector3(-5f, 0f, 4f));
            var first = Flat(each.SpotNow - each.Steer.Position);
            each.Run(6f, Vector3.Zero, 1f / rate);
            t.Check($"companions: at {rate:F0} frames a second it arrives and does not overshoot (walked {each.PathLength:F2} m for {first:F2} m)",
                each.Steer.Arrived && each.PathLength <= first + 0.02f);
        }
    }

    private static void StandsStill(T t)
    {
        var walk = Begin(companionAt: new Vector3(3f, 0f, 3f));
        walk.Run(6f, Vector3.Zero);
        var (position, facing) = (walk.Steer.Position, walk.Steer.Facing);

        var moved = 0f;
        var turned = 0f;
        for (var i = 0; i < 1200; i++)
        {
            walk.Step(Vector3.Zero);
            moved = MathF.Max(moved, Vector3.Distance(walk.Steer.Position, position));
            turned = MathF.Max(turned, MathF.Abs(Steering.Wrap(walk.Steer.Facing - facing)));
        }

        t.Near("companions: while the user stands still it does not move at all", moved, 0f, 0f);
        t.Near("companions: nor does it turn", turned, 0f, 0f);
        t.Check("companions: and its legs stay idle", walk.Steer.Gait == Gait.Idle && walk.Steer.Speed == 0f);

        for (var i = 0; i < 600; i++)
        {
            walk.Facing = i * 0.02f;
            walk.Step(Vector3.Zero, turnWithTravel: false);
            moved = MathF.Max(moved, Vector3.Distance(walk.Steer.Position, position));
        }

        t.Near("companions: the user turning on the spot does not move it", moved, 0f, 0f);

        walk.Facing = walk.Heading.Angle;
        var away = 0f;
        for (var i = 0; i < 600; i++)
        {
            var sway = MathF.Sin(i * 0.05f) * 0.6f;
            walk.Step(new Vector3(sway, 0f, 0f), turnWithTravel: false);
            away = MathF.Max(away, Vector3.Distance(walk.Steer.Position, position));
        }

        t.Near("companions: the user shuffling a little does not move it", away, 0f, 0f);

        var upTo = Begin();
        upTo.Run(1f, Vector3.Zero);
        var stood = upTo.Steer.Position;
        var toIt = Vector3.Normalize(stood - upTo.User);
        var closest = float.MaxValue;
        var shifted = 0f;
        for (var i = 0; i < 400; i++)
        {
            var gap = Flat(upTo.Steer.Position - upTo.User);
            var step = gap > 0.5f && i < 200 ? toIt * 1.2f : i is >= 200 and < 260 ? new Vector3(toIt.Z, 0f, -toIt.X) * 1.2f : Vector3.Zero;
            upTo.Step(step);
            closest = MathF.Min(closest, Flat(upTo.Steer.Position - upTo.User));
            shifted = MathF.Max(shifted, Vector3.Distance(upTo.Steer.Position, stood));
        }

        t.Check($"companions: the user can walk right up to it (to {closest:F2} m) and round it, and it stays where it stands", closest < 0.55f && shifted == 0f);

        upTo.Run(3f, new Vector3(0f, 0f, 2.4f));
        upTo.Run(3f, Vector3.Zero);
        t.Check("companions: when the user then walks off, it follows again and takes its spot", Vector3.Distance(upTo.Steer.Position, stood) > 2f && upTo.Steer.Arrived
            && Flat(upTo.SpotNow - upTo.Steer.Position) <= Steering.ArriveWithin);

        walk.Run(1.5f, new Vector3(0f, 0f, 2.4f));
        t.Check("companions: when the user walks off, it comes along", Vector3.Distance(walk.Steer.Position, position) > 1f);
    }

    private static void Eased(T t)
    {
        var walk = Begin();
        walk.Run(1f, Vector3.Zero);
        walk.Run(3f, new Vector3(0f, 0f, 2.4f));
        walk.Run(4f, new Vector3(0f, 0f, 6f));
        walk.Run(3f, new Vector3(-6f, 0f, 0f));
        walk.Run(4f, new Vector3(0f, 0f, -7.8f));
        walk.Run(3f, Vector3.Zero);

        t.Check($"companions: its speed never gathers faster than {Steering.Gather:F0} m/s a second, nor drops faster than {Steering.Brake:F0} (most {walk.MostSpeedStep:F1})",
            walk.MostSpeedStep <= Steering.Brake + 0.01f);
        t.Check($"companions: it never moves faster than its top speed ({walk.MostMoveStep:F2} m/s)", walk.MostMoveStep <= Steering.TopSpeed + 0.01f);
        t.Check($"companions: it never turns faster than {Steering.TurnMoving:F0} radians a second ({walk.MostTurnStep:F2})", walk.MostTurnStep <= Steering.TurnMoving + 0.01f);
        t.Check("companions: through all of it, it was never put on its spot", walk.Teleports == 0);
        t.Check("companions: and at the end it stands on its spot", walk.Steer.Arrived && walk.Steer.Speed == 0f);

        var from = Begin(companionAt: new Vector3(0f, 0f, -8f));
        from.Step(Vector3.Zero);
        t.Check($"companions: the first frame from a stand is slow ({from.Steer.Speed:F2} m/s)", from.Steer.Speed <= Steering.Gather * Frame + 1e-4f);
        from.Run(0.3f, Vector3.Zero);
        t.Check($"companions: a third of a second later it is under way but not at speed ({from.Steer.Speed:F2} m/s)", from.Steer.Speed is > 1f and < 4f);

        var into = Begin(companionAt: new Vector3(0f, 0f, -8f));
        var fastest = 0f;
        var lastMoving = 0f;
        for (var i = 0; i < 600 && !into.Steer.Arrived; i++)
        {
            into.Step(Vector3.Zero);
            fastest = MathF.Max(fastest, into.Steer.Speed);
            if (!into.Steer.Arrived)
                lastMoving = into.Steer.Speed;
        }

        t.Check($"companions: toward a user who stands it ran, no faster (fastest {fastest:F1} m/s), and came in slowly ({lastMoving:F2} m/s)",
            MathF.Abs(fastest - Steering.RunSpeed) < 0.05f && lastMoving <= 1.2f);
    }

    private static void KeepsUp(T t)
    {
        var walking = Begin();
        walking.Run(8f, new Vector3(0f, 0f, 2.4f));
        t.Check($"companions: beside a walking user it walks ({walking.Steer.Speed:F2} m/s)", walking.Steer.Gait == Gait.Walk && MathF.Abs(walking.Steer.Speed - Steering.WalkSpeed) < 0.05f);
        t.Check($"companions: and closes up to half a metre from its spot ({walking.Steer.Distance:F2} m)", walking.Steer.Distance < 0.5f);

        var running = Begin();
        running.Run(8f, new Vector3(0f, 0f, 6f));
        t.Check($"companions: behind a running user it runs ({running.Steer.Speed:F2} m/s)", running.Steer.Gait == Gait.Run && MathF.Abs(running.Steer.Speed - 6f) < 0.1f);
        t.Check($"companions: and holds its place behind its spot ({running.Steer.Distance:F2} m)", running.Steer.Distance is > 0.5f and < 2.5f);
        var held = running.Steer.Distance;
        running.Run(4f, new Vector3(0f, 0f, 6f));
        t.Near("companions: that place does not drift while the user keeps running", running.Steer.Distance, held, 0.02f);

        var sprinting = Begin();
        sprinting.Run(10f, new Vector3(0f, 0f, 7.8f));
        t.Check($"companions: behind a sprinting user it keeps up ({sprinting.Steer.Speed:F2} m/s, {sprinting.Steer.Distance:F2} m behind its spot)",
            MathF.Abs(sprinting.Steer.Speed - 7.8f) < 0.1f && sprinting.Steer.Distance < Steering.FarBeyond && sprinting.Teleports == 0);
        t.Check("companions: sprinting along shows as a sprint", sprinting.Steer.Gait == Gait.Sprint);

        running.Run(4f, Vector3.Zero);
        t.Check("companions: when the running user stops it catches up and stands", running.Steer.Arrived && running.Teleports == 0);

        var facing = Begin();
        facing.Run(4f, new Vector3(6f, 0f, 0f));
        t.Near("companions: on the move it faces the way it goes", Steering.Wrap(facing.Steer.Facing - MathF.PI / 2f), 0f, 0.05f);
    }

    private static void Teleport(T t)
    {
        var walk = Begin();
        walk.Run(1f, Vector3.Zero);
        walk.User += new Vector3(0f, 0f, Steering.TeleportBeyond + 5f);
        walk.Step(Vector3.Zero);
        t.Check("companions: further than 20 m from its spot it is put there at once", walk.Teleports == 1 && walk.Steer.Teleported);
        t.Near("companions: put there, it is on its spot", Flat(walk.SpotNow - walk.Steer.Position), 0f, 1e-4f);
        t.Check("companions: and stands still there", walk.Steer.Speed == 0f && walk.Steer.Arrived && walk.Steer.Gait == Gait.Idle);
        t.Near("companions: facing the way the user faces", walk.Steer.Facing, walk.Facing, 1e-4f);
        walk.Step(Vector3.Zero);
        t.Check("companions: the frame after, it is simply standing", !walk.Steer.Teleported);

        var near = Begin();
        near.Run(1f, Vector3.Zero);
        near.User += new Vector3(0f, 0f, Steering.TeleportBeyond - 2f);
        near.Run(1f, Vector3.Zero);
        t.Check("companions: a little nearer than that it runs there", near.Teleports == 0 && near.Steer.Gait != Gait.Idle);
        near.Run(6f, Vector3.Zero);
        t.Check("companions: and gets there within the five seconds it has", near.Teleports == 0 && near.Steer.Arrived);

        var mount = Begin();
        var (farAt, putAt, farthest) = (-1f, -1f, 0f);
        for (var time = 0f; time < 14f && putAt < 0f; time += Frame)
        {
            mount.Step(new Vector3(0f, 0f, 11f));
            if (mount.Steer.Distance > Steering.FarBeyond && farAt < 0f)
                farAt = time;
            if (mount.Teleports > 0)
                putAt = time;
            else
                farthest = MathF.Max(farthest, mount.Steer.Distance);
        }

        t.Check($"companions: far behind a user on a mount for five seconds, it is put on its spot ({putAt - farAt:F2} s after falling behind, {farthest:F1} m back)",
            farAt > 0f && putAt - farAt is > 4.9f and < 5.2f && farthest < Steering.TeleportBeyond);

        var fast = Begin();
        farthest = 0f;
        for (var time = 0f; time < 20f; time += Frame)
        {
            fast.Step(new Vector3(0f, 0f, 25f));
            farthest = MathF.Max(farthest, Flat(fast.SpotNow - fast.Steer.Position));
        }

        t.Check($"companions: behind a user much faster than it, it never trails further than 20 m ({farthest:F1} m, put on its spot {fast.Teleports} times)",
            farthest <= Steering.TeleportBeyond + 0.5f && fast.Teleports >= 3);

        var keeping = Begin();
        keeping.Run(30f, new Vector3(0f, 0f, 7.8f));
        t.Check("companions: half a minute behind a sprinting user and it is never put anywhere", keeping.Teleports == 0);

        var odd = Begin();
        odd.Steer.Follow(new Vector3(float.NaN, 0f, 0f), odd.User, 0f, Frame);
        odd.Steer.Follow(odd.SpotNow, odd.User, float.NaN, float.NaN);
        odd.Steer.Follow(odd.SpotNow, odd.User, 0f, -1f);
        odd.Run(2f, Vector3.Zero);
        var p = odd.Steer.Position;
        t.Check("companions: a spot or a time that is no number leaves it somewhere real", float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z) && float.IsFinite(odd.Steer.Facing) && float.IsFinite(odd.Steer.Speed));
    }

    private static void Turning(T t)
    {
        var walk = Begin();
        walk.Run(1f, Vector3.Zero);
        var position = walk.Steer.Position;
        walk.User += new Vector3(-0.6f, 0f, 0.3f);
        var most = 0f;
        for (var i = 0; i < 240; i++)
        {
            var before = walk.Steer.Facing;
            walk.Step(Vector3.Zero, turnWithTravel: false);
            most = MathF.Max(most, MathF.Abs(Steering.Wrap(walk.Steer.Facing - before)) / Frame);
        }

        var to = walk.User - walk.Steer.Position;
        t.Near("companions: standing, it ends up facing the user", Steering.Wrap(walk.Steer.Facing - MathF.Atan2(to.X, to.Z)), 0f, 0.02f);
        t.Check($"companions: turning to look is unhurried ({most:F2} radians a second)", most <= Steering.TurnStanding + 0.01f && most > 0.5f);
        t.Near("companions: and it turned without taking a step", Vector3.Distance(walk.Steer.Position, position), 0f, 0f);

        var still = walk.Steer.Facing;
        walk.User += new Vector3(0.05f, 0f, 0f);
        walk.Run(2f, Vector3.Zero);
        t.Near("companions: a user who barely moves does not make it turn", walk.Steer.Facing, still, 0f);

        t.Near("companions: turning goes the short way round", Steering.TurnToward(3f, -3f, 0.1f), Steering.Wrap(3.1f), 1e-5f);
        t.Near("companions: and stops at what it turns to", Steering.TurnToward(0.2f, 0.25f, 0.1f), 0.25f, 1e-6f);
        t.Near("companions: an angle past half a turn wraps round", Steering.Wrap(MathF.PI + 0.5f), -MathF.PI + 0.5f, 1e-5f);
    }

    private static void Staying(T t)
    {
        var walk = Begin();
        walk.Run(4f, new Vector3(0f, 0f, 6f));
        var speed = walk.Steer.Speed;
        var facing = walk.Steer.Facing;
        var most = 0f;
        var at = walk.Steer.Position;
        for (var i = 0; i < 120; i++)
        {
            var before = walk.Steer.Speed;
            walk.Steer.Stay(Frame);
            most = MathF.Max(most, (before - walk.Steer.Speed) / Frame);
        }

        t.Check($"companions: told to stay while running ({speed:F1} m/s), it brakes rather than freezes", most <= Steering.Brake + 0.01f && most > 1f);
        t.Check("companions: and then stands", walk.Steer.Speed == 0f && walk.Steer.Gait == Gait.Idle);
        t.Check($"companions: having slid to a stop over {Vector3.Distance(walk.Steer.Position, at):F2} m", Vector3.Distance(walk.Steer.Position, at) is > 0.5f and < 2.5f);
        t.Near("companions: without turning", walk.Steer.Facing, facing, 0f);

        var stayed = walk.Steer.Position;
        walk.User += new Vector3(30f, 0f, 30f);
        for (var i = 0; i < 600; i++)
            walk.Steer.Stay(Frame);
        t.Near("companions: staying, it does not move however far the user goes", Vector3.Distance(walk.Steer.Position, stayed), 0f, 0f);

        var close = Begin();
        close.Run(1f, Vector3.Zero);
        close.User += new Vector3(0.4f, 0f, 0f);
        close.Run(2f, Vector3.Zero);
        var notBothered = Flat(close.SpotNow - close.Steer.Position);
        close.Steer.Rouse();
        close.Run(3f, Vector3.Zero);
        t.Check($"companions: called from close by it comes right to its spot (was {notBothered:F2} m off, now {Flat(close.SpotNow - close.Steer.Position):F2})",
            notBothered > 0.3f && Flat(close.SpotNow - close.Steer.Position) <= Steering.ArriveWithin && close.Steer.Arrived);

        var high = Begin();
        high.Steer.SetHeight(12.5f);
        high.Run(4f, new Vector3(0f, 0f, 6f));
        t.Near("companions: steering never changes its height", high.Steer.Position.Y, 12.5f, 0f);

        t.Near("companions: the ground a little lower is eased onto", Ground.Ease(1f, 0.9f, Frame), 0.974f, 0.01f);
        t.Near("companions: a drop of metres is taken at once", Ground.Ease(10f, 2f, Frame), 2f, 0f);
        // A room: the floor at 0, a bed of 0.6 m, a table of 0.8 m over it further on, a rug of 0.1 m and an unseen wall's top. The last four only stop a body.
        static WorldProbe.Met? Room(Vector3 start, Vector3 way, float reach)
        {
            (float X, float Height, ulong Material, Vector3 Normal)[] tops =
            [
                (1f, 0.6f, WorldProbe.BodyBit, Vector3.UnitY), (2f, 0.8f, WorldProbe.BodyBit, Vector3.UnitY), (3f, 0.1f, WorldProbe.BodyBit, Vector3.UnitY),
                (4f, 0.6f, WorldProbe.BodyBit | 0x11, Vector3.UnitY), (5f, 0.6f, WorldProbe.BodyBit, Vector3.Normalize(new Vector3(1f, 0.2f, 0f))), (6f, 0.6f, WorldProbe.CursorBit, Vector3.UnitY),
            ];
            var best = float.NegativeInfinity;
            var (material, normal) = ((ulong)WorldProbe.CursorBit, Vector3.UnitY);
            foreach (var one in tops)
            {
                if (MathF.Abs(start.X - one.X) < 0.4f && one.Height <= start.Y && one.Height > best)
                    (best, material, normal) = (one.Height, one.Material, one.Normal);
            }

            if (best < 0f && start.Y >= 0f)
                (best, material, normal) = (0f, WorldProbe.CursorBit, Vector3.UnitY);
            return best >= 0f && start.Y - best <= reach ? new WorldProbe.Met(start with { Y = best }, normal, default, default, default, material) : null;
        }

        static float? Stands(float x, float feet, float user) => Ground.Under(Room, new Vector3(x, 0f, 0f), feet, feet, user);
        t.Check("companions, furniture: with the user up on the bed it stands on the bed, not in it", Stands(1f, 0f, 0.6f) == 0.6f);
        t.Check("companions, furniture: with the user on the floor it does not climb a bed or a table it passes", Stands(1f, 0f, 0f) == 0f && Stands(2f, 0f, 0f) == 0f);
        t.Check("companions, furniture: up on the bed it stays up when the user steps down, and steps off onto the floor beside it", Stands(1f, 0.6f, 0f) == 0.6f && Stands(0f, 0.6f, 0f) == 0f);
        t.Check("companions, furniture: from the bed it does step onto what is as high as a step from there", Stands(2f, 0.6f, 0f) == 0.8f);
        t.Check("companions, furniture: a rug or a low step is stepped onto by itself", Stands(3f, 0f, 0f) == 0.1f);
        t.Check("companions, furniture: neither an unseen wall nor the side of a thing is stood on", Stands(4f, 0f, 0.6f) == 0f && Stands(5f, 0f, 0.6f) == 0f);
        t.Check("companions, furniture: what the game takes for ground counts whatever its height, as before", Stands(6f, 0f, 0f) == 0.6f);
        t.Check("companions, furniture: with nothing below there is no ground", Ground.Under((_, _, _) => null, Vector3.Zero, 0f, 0f, 0f) == null);
        t.Near("companions: ground that is no number is ignored", Ground.Ease(1f, float.NaN, Frame), 1f, 0f);
    }

    private static void Gaits(T t)
    {
        t.Check("companions: standing is idle", Steering.NextGait(Gait.Run, 0.05f) == Gait.Idle);
        t.Check("companions: the game's walking speed is a walk", Steering.NextGait(Gait.Idle, Steering.WalkSpeed) == Gait.Walk);
        t.Check("companions: the game's running speed is a run", Steering.NextGait(Gait.Idle, Steering.RunSpeed) == Gait.Run);
        t.Check("companions: sprinting speed is a sprint", Steering.NextGait(Gait.Idle, 7.8f) == Gait.Sprint);
        t.Check("companions: between a walk and a run it keeps the one it has (walking)", Steering.NextGait(Gait.Walk, 3.8f) == Gait.Walk);
        t.Check("companions: between a walk and a run it keeps the one it has (running)", Steering.NextGait(Gait.Run, 3.8f) == Gait.Run);
        t.Check("companions: between a run and a sprint it keeps the one it has (running)", Steering.NextGait(Gait.Run, 7.3f) == Gait.Run);
        t.Check("companions: between a run and a sprint it keeps the one it has (sprinting)", Steering.NextGait(Gait.Sprint, 7.3f) == Gait.Sprint);

        var walk = Begin();
        walk.Run(5f, new Vector3(0f, 0f, 6f));
        var changes = 0;
        var last = walk.Steer.Gait;
        for (var i = 0; i < 400; i++)
        {
            walk.Step(Vector3.Zero);
            if (walk.Steer.Gait != last)
            {
                changes++;
                last = walk.Steer.Gait;
            }
        }

        t.Check($"companions: from a run to a stand its legs change at most twice ({changes})", changes <= 2 && last == Gait.Idle);

        var steady = Begin();
        steady.Run(3f, new Vector3(0f, 0f, 6f));
        changes = 0;
        last = steady.Steer.Gait;
        for (var i = 0; i < 1200; i++)
        {
            steady.Step(new Vector3(0f, 0f, 6f));
            if (steady.Steer.Gait != last)
            {
                changes++;
                last = steady.Steer.Gait;
            }
        }

        t.Check("companions: running steadily, its legs never change", changes == 0 && last == Gait.Run);
    }

    private static void Names(T t)
    {
        t.Check("companions: a name like a character's is a name", CompanionNames.IsValid("Mira Sol"));
        t.Check("companions: with an apostrophe and a hyphen too", CompanionNames.IsValid("Y'shtola Rhul-bek"));
        t.Check("companions: one word is not", !CompanionNames.IsValid("Mira"));
        t.Check("companions: three words are not", !CompanionNames.IsValid("Mira Sol Tia"));
        t.Check("companions: a one-letter word is not", !CompanionNames.IsValid("M Sol"));
        t.Check("companions: more than twenty letters is not", !CompanionNames.IsValid("Abcdefghijklm Abcdefghi"));
        t.Check("companions: twenty letters is", CompanionNames.IsValid("Abcdefghijk Abcdefghi"));
        t.Check("companions: nothing is not", !CompanionNames.IsValid(string.Empty));
        t.Check("companions: small letters at the start are not", !CompanionNames.IsValid("mira sol"));
        t.Check("companions: a number is not", !CompanionNames.IsValid("Mira S0l"));

        t.Check("companions: what is typed is made into a name", CompanionNames.Tidy("  mira   sol ") == "Mira Sol");
        t.Check("companions: numbers and signs are dropped", CompanionNames.Tidy("M1ra_ S@ol!") == "Mra Sol");
        t.Check("companions: a word cannot begin with a hyphen", CompanionNames.Tidy("-mira 'sol") == "Mira Sol");
        t.Check("companions: nothing typed is nothing", CompanionNames.Tidy(null) == string.Empty);
        t.Check("companions: a very long text is cut", CompanionNames.Tidy(new string('a', 500)).Length <= 32);
        t.Check("companions: every problem is said in words", CompanionNames.Problem("Mira").Length > 0 && CompanionNames.Problem("Mira Sol").Length == 0);

        const NameRule one = NameRule.OneWord;
        t.Check("companions, Chinese game: one word is a name, in plain letters, Chinese or both",
            CompanionNames.IsValid("Luna", one) && CompanionNames.IsValid("\u5C0F\u6708", one) && CompanionNames.IsValid("\u5C0Fmoon\u661F", one) && CompanionNames.IsValid("Abcdef", one));
        t.Check("companions, Chinese game: two words, seven characters, a hyphen, a small first letter, a number or nothing are not",
            new[] { "Choco Choco", "Companion One", "Abcdefg", "Lu-na", "Lu'na", "luna", "Luna1", "" }.All(name => CompanionNames.Problem(name, one).Length > 0));
        t.Check("companions, Chinese game: what is typed is made into a name", CompanionNames.Tidy(" luna ") == "Luna" && CompanionNames.Tidy("\u5C0Fmoon\u661F!") == "\u5C0Fmoon\u661F");
        t.Check("companions: Chinese characters are no name in the other games", !CompanionNames.IsValid("\u5C0F\u6708 \u5C0F\u96EA") && !CompanionNames.IsValid("Mira So\u6708"));
        t.Check("companions: the game is asked which names it has", CompanionNames.RuleOf(name => CompanionNames.IsValid(name)) == NameRule.TwoWords
            && CompanionNames.RuleOf(name => CompanionNames.IsValid(name, one)) == one && CompanionNames.RuleOf(name => name[0] > 'z' && name.Length == 2) == one
            && CompanionNames.RuleOf(_ => false) == null);
        foreach (var onlyChinese in new[] { false, true })
        {
            bool Takes(string name) => CompanionNames.IsValid(name, one) && (!onlyChinese || name[0] > 'z');
            var had = new List<string>();
            for (var i = 0; i < CompanionConfig.MaxSaved; i++)
                had.Add(CompanionNames.Suggest(had, one, Takes));
            t.Check($"companions, Chinese game: twelve ready-made names it takes{(onlyChinese ? ", also where it takes no plain letters" : string.Empty)}", had.All(Takes) && had.Distinct().Count() == had.Count);
        }

        t.Check("companions: a saved list keeps names of either kind",
            CompanionConfig.SanitizeAll([new CompanionConfig { Name = "Mira Sol" }, new CompanionConfig { Name = "Luna" }, new CompanionConfig { Name = "\u5C0F\u6708" }]).Count == 3);

        var taken = new List<string>();
        var all = true;
        for (var i = 0; i < CompanionConfig.MaxSaved; i++)
        {
            var name = CompanionNames.Suggest(taken);
            all &= CompanionNames.IsValid(name) && !taken.Contains(name);
            taken.Add(name);
        }

        t.Check("companions: there is a ready-made name, a real one and a new one, for every companion that can be saved", all);
        t.Check("companions: a ready-made name somebody took is not offered again, whatever its capitals", CompanionNames.Suggest(["companion one"]) == "Companion Two");
    }

    private static void Saved(T t)
    {
        t.Check("companions: no list is an empty list", CompanionConfig.SanitizeAll(null).Count == 0);

        var list = new List<CompanionConfig>
        {
            new() { Name = "Mira Sol" },
            null!,
            new() { Name = "mira sol" },
            new() { Name = "Nobody Of Note" },
            new() { Name = "  nym   tavi ", Look = (CompanionLook)77, Collection = (CompanionCollection)(-1), Profile = (CompanionProfile)9, DesignName = new string('x', 500) },
            new() { Name = "Brio Two", Look = CompanionLook.Design, Collection = CompanionCollection.Chosen, Profile = CompanionProfile.Chosen },
            new() { Name = "Lina Faye", Look = CompanionLook.Design, Design = Guid.NewGuid(), DesignName = null!, CollectionName = null!, ProfileName = null! },
        };
        var kept = CompanionConfig.SanitizeAll(list);
        t.Check("companions: empty entries, a name twice and a name that is none are dropped from a saved list", kept.Count == 4);
        t.Check("companions: the first of two with one name stays", ReferenceEquals(kept[0], list[0]));
        t.Check("companions: a saved name is tidied", kept[1].Name == "Nym Tavi");
        t.Check("companions: choices that are none become the usual ones", kept[1] is { Look: CompanionLook.Me, Collection: CompanionCollection.Mine, Profile: CompanionProfile.Leave });
        t.Check("companions: a long name of a design is cut", kept[1].DesignName.Length <= 80);
        t.Check("companions: a design chosen without a design is the user's own look again", kept[2] is { Look: CompanionLook.Me, Collection: CompanionCollection.Mine, Profile: CompanionProfile.Leave });
        t.Check("companions: a design that is chosen stays chosen", kept[3].Look == CompanionLook.Design && kept[3].DesignName == string.Empty && kept[3].CollectionName == string.Empty);

        var many = new List<CompanionConfig>();
        for (var i = 0; i < 40; i++)
            many.Add(new CompanionConfig { Name = $"Aa{(char)('a' + i / 26)}{(char)('a' + i % 26)} Bb" });
        t.Check($"companions: no more than {CompanionConfig.MaxSaved} are kept", CompanionConfig.SanitizeAll(many).Count == CompanionConfig.MaxSaved);

        var fresh = new CompanionConfig();
        t.Check("companions: a companion config looks like the user, follows, stays through zone changes and does not copy emotes",
            fresh is { Look: CompanionLook.Me, Collection: CompanionCollection.Mine, Follows: true, Mirrors: false, Emote: 0 });
        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<CompanionConfig>("{\"Name\": \"Old Friend\"}")!;
        t.Check("companions: one saved before there was a Profile keeps Customize+'s own choice: its body does not change on update", saved.Profile == CompanionProfile.Leave && fresh.Profile == CompanionProfile.Leave);
    }

    private static EmoteAnimation A(ushort id, string key, bool pause = false) => new(id, key, pause);

    private static EmoteAnimation[] Row(params EmoteAnimation[] animations)
    {
        var row = new EmoteAnimation[7];
        for (var i = 0; i < row.Length; i++)
            row[i] = i < animations.Length ? animations[i] : new EmoteAnimation(0, string.Empty, false);
        return row;
    }

    /// <summary> A few rows as they stand in the game's Emote sheet. </summary>
    private static EmoteBook Book() => EmoteBook.Build(
    [
        new EmoteEntry(16, "Wave", true, 0, Row(A(706, "emote/goodbye_st"), default, A(663, "emote/j_goodbye_st"), A(652, "emote/s_goodbye_st"), A(681, "emote/u_goodbye_st"))),
        new EmoteEntry(11, "Dance", true, 0, Row(A(700, "emote/dance"))),
        new EmoteEntry(101, "Step Dance", true, 4, Row(A(570, "emote/dance_male_loop", true), A(569, "emote/dance_male_start"))),
        new EmoteEntry(50, "Sit", true, 2, Row(A(643, "emote/sit", true), A(642, "event_base/event_base_chair_start"), default, A(643, "emote/sit", true))),
        new EmoteEntry(5, "Bow", true, 0, Row(A(694, "emote/bow"))),
        new EmoteEntry(218, "Change Pose", false, 0, Row(A(7405, "emote/pose05_loop", true), A(7404, "emote/pose05_start"))),
        new EmoteEntry(90, "Change Pose", true, 0, Row()),
        new EmoteEntry(300, string.Empty, true, 0, Row(A(900, "emote/nameless"))),
        new EmoteEntry(301, "Smile", true, 0, Row(A(901, "facial/smile"))),
        new EmoteEntry(112, "Hug", true, 0, Row(A(3753, "emote/hug"), default, A(3756, "emote/u_hug"), A(3756, "emote/u_hug"), A(3756, "emote/u_hug"), default, A(3759, "emote_ajust/u_hug"))),
    ]);

    private static void Emotes(T t)
    {
        var book = Book();
        var names = new List<string>();
        foreach (var choice in book.Choices)
            names.Add(choice.Name);

        t.Check($"companions: the emotes to pick from are the ones players have, by name ({string.Join(", ", names)})",
            string.Join(",", names) == "Bow,Dance,Hug,Step Dance,Wave");
        t.Check("companions: a wave is over by itself, with nothing leading into it", book.TryGet(16, out var wave) && wave is { Loops: false, Main: 706, Intro: 0 });
        t.Check("companions: a bought dance loops, and something leads into it", book.TryGet(101, out var step) && step is { Loops: true, Main: 570, Intro: 569 });
        t.Check("companions: sitting loops too, and is a pose, not among the emotes", book.TryGet(50, out var sit) && sit is { Loops: true, Main: 643, Intro: 642, Pose: PoseKind.Chair });
        t.Check("companions: the plain dance loops though nothing in the sheets says so", book.TryGet(11, out var dance) && dance.Loops && dance.Intro == 0);
        t.Check("companions: an emote without a name, without an animation or of the face alone is none to pick",
            !book.TryGet(90, out _) && !book.TryGet(300, out _) && !book.TryGet(301, out _));
        t.Check("companions: a pose without a command is a pose to pick all the same", book.TryGet(218, out var pose) && pose is { Name: "Stand pose 6", Pose: PoseKind.Stand } && !names.Contains(pose.Name));

        t.Check("companions: an emote is known by its own animation", book.ByAnimation(706, out var byMain) && byMain.Id == 16);
        t.Check("companions: and by the one it plays seated", book.ByAnimation(652, out var seated) && seated.Id == 16);
        t.Check("companions: and by what leads into it", book.ByAnimation(569, out var lead) && lead.Id == 101);
        t.Check("companions: an animation of no emote is no emote", !book.ByAnimation(13, out _) && !book.ByAnimation(0, out _));
        t.Check("companions: with no sheet there is nothing to pick", EmoteBook.Empty.Choices.Count == 0 && !EmoteBook.Empty.TryGet(16, out _));
    }

    private static void Mirror(T t)
    {
        var book = Book();
        var mirror = new EmoteMirror();
        EmoteSeen None() => default;
        EmoteSeen Once(ushort id) => new(EmoteKind.Once, "x", id, 0);
        EmoteSeen Loop(ushort id) => new(EmoteKind.Loop, "x", id, 0);

        t.Check("companions: while the user plays nothing, nothing is copied", !mirror.Step(book, None(), out var play) && play == null);

        mirror.Step(book, Once(706), out play);
        t.Check("companions: the user waves and the companion is to wave", play is { Id: 16 });
        var again = false;
        for (var i = 0; i < 60; i++)
        {
            var stop = mirror.Step(book, Once(706), out play);
            again |= play != null || stop;
        }

        t.Check("companions: once, not every frame the wave shows", !again);
        t.Check("companions: a wave that is over needs no stopping", !mirror.Step(book, None(), out play) && play == null);
        mirror.Step(book, Once(706), out play);
        t.Check("companions: a second wave is copied again", play is { Id: 16 });
        mirror.Step(book, None(), out _);

        mirror.Step(book, Loop(569), out play);
        t.Check("companions: the user starts a dance and the companion is to dance", play is { Id: 101, Loops: true });
        mirror.Step(book, Loop(570), out play);
        t.Check("companions: going from the lead-in into the loop starts nothing anew", play == null);

        mirror.Step(book, Once(706), out play);
        t.Check("companions: a wave on top of the dance is copied", play is { Id: 16 });
        var stopped = mirror.Step(book, Loop(570), out play);
        t.Check("companions: back in the dance after the wave, the dance does not begin anew", play == null && !stopped);
        t.Check("companions: when the user stops dancing, so does the companion", mirror.Step(book, None(), out play) && play == null);
        t.Check("companions: and that is said once", !mirror.Step(book, None(), out _));

        mirror.Step(book, Loop(570), out _);
        mirror.Step(book, Loop(700), out play);
        t.Check("companions: from one dance straight into another, the other one is copied", play is { Id: 11 });

        t.Check("companions: an emote that is none to play ends the dance that was copied", mirror.Step(book, Loop(644), out play) && play == null);

        mirror.Step(book, Loop(570), out _);
        mirror.Reset();
        t.Check("companions: forgotten, nothing is stopped", !mirror.Step(book, None(), out _));
    }
}
