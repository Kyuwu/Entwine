using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Entwine.Companions;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The floating friend in the user's own openings: what the engine makes of it, what keeps it out, how it goes in and out, a model of the user's own and its look. </summary>
internal static class FriendTests
{
    private static readonly byte[] Sklb = CumSkeletonTests.MadeUpSklb(3);
    private static readonly byte[] Template = CumModelTests.MakeTemplate();

    private static byte[]? Game(string path) => path == CumAsset.Skeleton ? Sklb : path == CumMaterial.TemplateMaterial ? Template : null;

    public static void Run(T t)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-friend-{Environment.ProcessId}");
        try
        {
            Engine(t);
            Gates(t);
            FingersFirst(t);
            Three(t);
            Taken(t);
            Strokes(t);
            Flights(t);
            BuiltIn(t);
            OwnModel(t, Path.Combine(folder, "own"));
            OwnLook(t, Path.Combine(folder, "look"));
            RealToy(t, Path.Combine(folder, "real"));
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    // ---- the engine ----

    private static (FakeCharacter Body, World World, Member Me) Stage()
    {
        var body = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        var world = new World { Reactions = true };
        var me = world.Add(body, "Me");
        me.IsLocal = true;
        me.Setup.Sockets = [PartTemplates.NewSocket(PartTemplates.Vagina), PartTemplates.NewSocket(PartTemplates.Anus), PartTemplates.NewSocket(PartTemplates.Mouth)];
        world.Engine.MouthFaces = true;
        (me.Setup.Holding, me.Setup.Hugs, me.Setup.Kiss) = (false, false, false);
        world.Run(5);
        return (body, world, me);
    }

    private static void Ask(Member me, FriendSocket which, float depth, float radius = 0.029f, float most = 0.2f)
        => (me.Friend.Asked, me.Friend.Socket, me.Friend.Depth, me.Friend.Most, me.Friend.Radius, me.Friend.Seated) = (true, which, depth, most, radius, true);

    private static void Engine(T t)
    {
        foreach (var which in new[] { FriendSocket.Vagina, FriendSocket.Anus, FriendSocket.Mouth })
        {
            var (body, world, me) = Stage();
            using var owned = body;
            var socket = me.Sockets[(int)which - 1];
            var mouth = which == FriendSocket.Mouth;
            var what = $"friend {which}";
            Ask(me, which, -0.02f);
            world.Frame();
            var friend = me.Friend;
            t.Check($"{what}: the step says where the opening is, which way is in, and its underside square to that",
                world.Engine.FriendAnswered(me) && ReferenceEquals(friend.At, socket) && MathF.Abs(friend.Into.Length() - 1f) < 1e-3f
                && MathF.Abs(friend.Under.Length() - 1f) < 1e-3f && MathF.Abs(Vector3.Dot(friend.Under, friend.Into)) < 1e-3f
                && (mouth ? Vector3.Distance(friend.Open, socket.WorldPos) < 0.05f : Vector3.Distance(friend.Open, socket.WorldPos) < 1e-4f));
            t.Check($"{what}: outside it is not in", !world.Engine.FriendIn(me, out _, out _, out _) && !socket.Enter.Fingers);
            if (mouth && me.Editor is { } face)
            {
                var straight = -Vector3.Normalize(face.DirectionToWorld(BodyFrame.OfFace(face, BodyFrame.Of(face)).Front));
                t.Check($"{what}: it comes straight in, square to the face, as a partner's would ({MathF.Acos(Math.Clamp(Vector3.Dot(friend.Into, straight), -1f, 1f)) / DeformMath.RadiansPerDegree:F1} degrees off)",
                    Vector3.Dot(friend.Into, straight) > 0.9999f);
            }
            var across = -Vector3.UnitY - friend.Into * Vector3.Dot(-Vector3.UnitY, friend.Into);
            t.Check($"{what}: its underside, where balls hang, is never clearly the higher side ({Vector3.Dot(friend.Under, across):F2})", Vector3.Dot(friend.Under, across) > -0.15f);

            // In, a little further each frame, then to and fro.
            const float room = 0.16f;
            var (opened, bulged, reacted, felt, round, rooted) = (0f, 0f, false, 0f, 0f, 0f);
            for (var i = 0; i < 240; i++)
            {
                var depth = MathF.Min(i * 0.0015f, room * (0.8f + 0.2f * MathF.Sin(i * 0.2f)));
                Ask(me, which, depth);
                world.Frame();
                (opened, bulged, felt, round) = (MathF.Max(opened, socket.Enter.Open), MathF.Max(bulged, socket.Enter.Bulge), MathF.Max(felt, me.Sensitive), MathF.Max(round, socket.Enter.Mouth));
                if (world.Engine.FriendShaped(me))
                    rooted = MathF.Max(rooted, Vector3.Distance(friend.Bent[0], friend.Straight[0]));
                reacted |= me.React.Level > 0f;
            }

            var e = socket.Enter;
            var link = LinkEngine.IntimateLinkOf(me);
            t.Check($"{what}: in, it is a plug of its own in it, as a person's penis is, of no body of the scene", world.Engine.FriendIn(me, out var inSocket, out var inDepth, out var share)
                && ReferenceEquals(inSocket, socket) && inDepth > 0.4f * room && share > 0.3f && e.Plug is { Friend: true } && ReferenceEquals(e.Plug, friend.Plug) && !e.Fingers && socket.Occupant == null);
            t.Check($"{what}: intimate mode sees nobody in it, so the round stays one alone", !link.In && link.Partner == null && !LinkEngine.GivesInto(me, me));
            var wide = e.Plug is { } shaft ? LinkEngine.RadiusAtEntrance(shaft, e.Outside, e.Girth) : 0f;
            t.Check($"{what}: it opens for it as wide as it is ({opened:F2}; {wide * 1000f:F1} mm round)", opened > 0.5f && MathF.Abs(wide - 0.029f * e.Girth) < 1e-3f);
            t.Check($"{what}: {(mouth ? "the throat" : "the belly")} bulges at its tip ({bulged:F2})", bulged > 0.2f);
            t.Check($"{what}: the body feels it{(mouth ? ", and the lips go round it" : " and reacts")} ({felt:F2}{(mouth ? $", {round:F2}" : string.Empty)})",
                mouth ? round > 0.3f : reacted);
            t.Check($"{what}: as deep as it is, as plugs count it ({socket.Amount:F2})", socket.Amount > 0.3f);
            t.Check($"{what}: bent as a penis is, from a root that stays where it floats ({rooted * 1000f:F1} mm)", world.Engine.FriendShaped(me) && friend.Shown > 0.5f && rooted < 0.002f
                && friend.Bent.All(p => float.IsFinite(p.X + p.Y + p.Z)) && friend.Turned.All(q => float.IsFinite(q.W)) && friend.Thinned.All(k => k is > 0f and <= 1f));

            // No longer asked: it is out, and the opening closes again by itself.
            world.Run(300);
            t.Check($"{what}: no longer asked, it is out and the opening closes ({socket.Enter.Open:F2})", !world.Engine.FriendIn(me, out _, out _, out _) && socket.Enter.Open < 0.05f
                && socket.Enter.Plug == null && !world.Engine.FriendShaped(me));
            t.Check($"{what}: out, it knows nothing any more of the opening it was in, nor how deep there was room", friend.Plug is { Target: null, RoomIn: null, RoomSkin: 0f });
        }
    }

    private static void Gates(T t)
    {
        void None(string why, Action<World, Member> set, FriendSocket which = FriendSocket.Vagina)
        {
            var (body, world, me) = Stage();
            using var owned = body;
            set(world, me);
            var opened = 0f;
            for (var i = 0; i < 90; i++)
            {
                Ask(me, which, MathF.Min(i * 0.002f, 0.06f));
                world.Frame();
                opened = MathF.Max(opened, me.Sockets[0].Enter.Open);
            }

            t.Check($"friend: {why}: nothing goes in and nothing opens", !world.Engine.FriendAnswered(me) && !world.Engine.FriendIn(me, out _, out _, out _) && opened < 1e-3f
                && me.Sockets[0].Enter.Plug == null && !world.Engine.FriendShaped(me) && me.Sockets[0].Amount == 0f);
        }

        None("adult content off", (world, _) => world.Engine.AllowAdult = false);
        None("a body that takes no part", (_, me) => me.NoAdult = true);
        None("one with such a body in their arms", (_, me) => me.KeptOut = KeptOut.With);
        None("another's body", (_, me) => me.IsLocal = false);
        None("Entwine off", (world, _) => world.Enabled = false);
        None("the vagina switched off", (_, me) => me.Setup.Sockets![0].Enabled = false);
        None("no opening asked for", (_, _) => { }, FriendSocket.None);
    }

    private static void FingersFirst(T t)
    {
        var (body, world, me) = Stage();
        using var owned = body;
        var e = me.Sockets[0].Enter;
        (e.FingeredBy, e.FingeredStep) = (me.Hands[0], long.MaxValue / 2);
        for (var i = 0; i < 30; i++)
        {
            Ask(me, FriendSocket.Vagina, 0.04f);
            world.Frame();
        }

        t.Check("friend: where fingers play it does not go", !world.Engine.FriendAnswered(me) && e.Plug == null);
        (e.FingeredBy, e.FingeredStep) = (null, -10);
        for (var i = 0; i < 30; i++)
        {
            Ask(me, FriendSocket.Vagina, 0.04f);
            world.Frame();
        }

        t.Check("friend: once they are gone it does", world.Engine.FriendIn(me, out _, out _, out _));
    }

    private static void AskOf(FriendState friend, FriendSocket which, float depth, float radius = 0.018f)
        => (friend.Asked, friend.Socket, friend.Depth, friend.Most, friend.Radius, friend.Seated) = (true, which, depth, 0.2f, radius, true);

    /// <summary> Three at once, one to each opening: each is a plug of its own there. Two asked to one: the first has it. </summary>
    private static void Three(T t)
    {
        var (body, world, me) = Stage();
        using var owned = body;
        for (var i = 0; i < 180; i++)
        {
            foreach (var friend in me.Friends)
                AskOf(friend, (FriendSocket)(friend.Which + 1), MathF.Min(i * 0.0015f, 0.12f));
            world.Frame();
        }

        for (var i = 0; i < FriendState.Count; i++)
        {
            t.Check($"friends: the {(FriendSocket)(i + 1)} has the one asked there ({me.Friends[i].InDepth * 100f:F0} cm in) and opens for it ({me.Sockets[i].Enter.Open:F2})",
                world.Engine.FriendIn(me, i, out var at, out var depth, out _) && ReferenceEquals(at, me.Sockets[i]) && depth > 0.06f && ReferenceEquals(me.Sockets[i].Enter.Plug, me.Friends[i].Plug)
                && me.Sockets[i].Enter.Open > 0.4f && world.Engine.FriendShaped(me, i));
        }

        t.Check("friends: with three in, intimate mode still sees nobody", LinkEngine.IntimateLinkOf(me) is { In: false, Partner: null });
        world.Run(300);
        for (var i = 0; i < 60; i++)
        {
            foreach (var friend in me.Friends)
                AskOf(friend, FriendSocket.Anus, 0.04f);
            world.Frame();
        }

        t.Check("friends: all asked to one opening, the first has it", world.Engine.FriendIn(me, 0, out _, out _, out _) && !world.Engine.FriendIn(me, 1, out _, out _, out _) && !world.Engine.FriendIn(me, 2, out _, out _, out _));
    }

    /// <summary> An opening a person's plug comes to is theirs: the friend that was in goes out along the way it lay and counts for nothing meanwhile, the others go on, and it stays the person's for a moment after. </summary>
    private static void Taken(T t)
    {
        var (body, world, me) = Stage();
        using var owned = body;
        void Frames(int count, float depth)
        {
            for (var i = 0; i < count; i++)
            {
                foreach (var friend in me.Friends)
                    AskOf(friend, (FriendSocket)(friend.Which + 1), depth);
                world.Frame();
            }
        }

        Frames(120, 0.1f);
        using var other = FakeCharacter.WithPlug(new Vector3(0f, 0f, 0.17f), 180f);
        var them = world.Add(other, "Them");
        them.Setup.Adult = true;
        var came = -1;
        for (var i = 0; i < 300 && came < 0; i++)
        {
            Frames(1, 0.1f);
            for (var k = 0; k < 3; k++)
                came = me.Sockets[k].Taken ? k : came;
        }

        t.Check($"friends: a person's plug takes an opening ({(came >= 0 ? (FriendSocket)(came + 1) : FriendSocket.None)})", came >= 0);
        if (came < 0)
            return;

        // As the host does: on its way out from there on.
        var overlap = 0;
        for (var i = 0; i < 90; i++)
        {
            foreach (var friend in me.Friends)
                AskOf(friend, (FriendSocket)(friend.Which + 1), friend.Which == came ? 0.1f - i * 0.0033f : 0.1f);
            world.Frame();
            overlap += ReferenceEquals(me.Sockets[came].Enter.Plug, me.Friends[came].Plug) ? 1 : 0;
        }

        var link = LinkEngine.IntimateLinkOf(me);
        t.Check($"friends: from then on the plug in it is the person's ({overlap} frames the friend's), and they are the one it is with", overlap == 0 && link.In && ReferenceEquals(link.Partner, them));
        t.Check("friends: the one that was in is out, and asked again it does not go back in", !world.Engine.FriendAnswered(me, came) && !world.Engine.FriendIn(me, came, out _, out _, out _));
        t.Check("friends: the other two go on", Enumerable.Range(0, 3).Where(k => k != came).All(k => world.Engine.FriendIn(me, k, out _, out _, out _)));

        foreach (var plug in them.Setup.Plugs!)
            plug.Enabled = false;
        Frames(30, 0.02f);
        var still = me.Sockets[came].Taken;
        Frames(120, 0.02f);
        t.Check("friends: their plug gone, the opening is theirs for a moment more, and then the friend's again", still && !me.Sockets[came].Taken && world.Engine.FriendIn(me, came, out _, out _, out _));
    }

    // ---- in and out ----

    private static void Strokes(T t)
    {
        const float most = 0.2f, dt = 1f / 60f;
        var turns = new List<float>();
        foreach (var tempo in new[] { 0.4f, 1f, 2f, 3f })
        {
            var stroke = new InAndOut();
            var (low, high, fastest, began, turned) = (float.MaxValue, 0f, 0f, -1f, 0);
            var (last, way) = (0f, 0f);
            for (var i = 0; i < 60 * 20; i++)
            {
                var depth = stroke.Step(true, most, tempo, dt);
                fastest = MathF.Max(fastest, MathF.Abs(depth - last) / dt);
                if (stroke.Stroking)
                {
                    began = began < 0f ? i * dt : began;
                    (low, high) = (MathF.Min(low, depth), MathF.Max(high, depth));
                    var now = MathF.Sign(depth - last);
                    if (i * dt > began + 2f && now != 0f && now != way && way != 0f)
                        turned++;
                    if (now != 0f)
                        way = now;
                }

                last = depth;
            }

            turns.Add(turned);
            t.Check($"in and out at {tempo:F1} x: in slowly first ({began:F1} s), then {low * 100f:F1} to {high * 100f:F1} cm of {most * 100f:F0}, {fastest:F2} m/s at the most",
                began is > 1f and < 2.5f && low >= InAndOut.Shallowest * most - 1e-4f && high <= most + 1e-4f && high > 0.95f * most && fastest <= InAndOut.Fastest + 1e-3f);

            // Not to be in any more: out, never faster than it may go.
            var (from, frames, quickest) = (stroke.Depth, 0, 0f);
            while (stroke.Depth > 0f && frames < 600)
            {
                var was = stroke.Depth;
                stroke.Step(false, most, tempo, dt);
                quickest = MathF.Max(quickest, (was - stroke.Depth) / dt);
                frames++;
            }

            t.Check($"in and out at {tempo:F1} x: it comes out in {frames * dt:F1} s from {from * 100f:F1} cm", stroke.Depth == 0f && quickest <= InAndOut.EasesOut + 1e-3f && !stroke.Stroking);
        }

        t.Check($"in and out: faster with the pace ({string.Join(", ", turns.Select(n => n.ToString(CultureInfo.InvariantCulture)))} turns in 18 s)", turns[0] < turns[1] && turns[1] < turns[2] && turns[2] <= turns[3]);

        // The room inside gets smaller at once: it follows without a jump.
        var squeezed = new InAndOut();
        for (var i = 0; i < 600; i++)
            squeezed.Step(true, most, 1f, dt);
        var (before, step) = (squeezed.Depth, 0f);
        for (var i = 0; i < 120; i++)
        {
            var was = squeezed.Depth;
            squeezed.Step(true, 0.05f, 1f, dt);
            step = MathF.Max(step, MathF.Abs(squeezed.Depth - was));
        }

        t.Check($"in and out: with less room it draws back without a jump ({before * 100f:F1} to {squeezed.Depth * 100f:F1} cm, {step * 1000f:F1} mm a frame at the most)",
            squeezed.Depth <= 0.05f + 1e-4f && step <= InAndOut.Fastest * dt + 1e-4f);
        // Toward a climax: the last stroke begins where a thrust turns at its deep end, goes on from that motion slowly back to just inside; the ram as the climax begins;
        // deep then, pressing in with each pulse; strokes again after. At every pace, and whenever the climax was pressed.
        static (float Back, float Slowest, float Rammed, float Ram, float Low, float AtPulse, float After, bool Stroking, float Began, float BeganOff, float Jerk, float OutBy, float Own)
            Climax(bool pullOut, float tempo = 1.6f, int warm = 600, bool aimed = false, float hover = -0.07f)
        {
            var stroke = new InAndOut();
            for (var i = 0; i < warm; i++)
                stroke.Step(true, most, 1f, dt);
            var (back, slowest, rammed, ram, low, atPulse) = (most, 0f, float.PositiveInfinity, 0f, most, 0f);
            var (began, beganOff, jerk, outBy, lastSpeed, high, own) = (-1f, 0f, 0f, float.NaN, 0f, 0f, 0f);
            var till = Deform.Climax.Lead + Deform.Climax.BuildFor;
            for (; till > 0f; till -= dt)
            {
                var was = stroke.Depth;
                var stroking = stroke.Stroking;
                stroke.Step(true, most, tempo, dt, new StrokeCue(Coming: true, Till: till, PullOut: pullOut, Hover: hover, Aimed: aimed));
                var speed = (stroke.Depth - was) / dt;
                if (stroking && stroke.Stroking && till < Deform.Climax.Lead + Deform.Climax.BuildFor - 1f)
                    (high, own) = (MathF.Max(high, stroke.Depth), MathF.Max(own, MathF.Abs(speed - lastSpeed)));
                if (stroke.Lasting && began < 0f)
                    (began, beganOff) = (till, stroking ? MathF.Abs(lastSpeed) : 0f);

                // From the thrust it began on to the ram, nothing jerks: its speed changes by little from frame to frame.
                if (stroke.Lasting && till > 0.4f)
                    jerk = MathF.Max(jerk, MathF.Abs(speed - lastSpeed));
                if (stroke.Lasting)
                {
                    if (stroke.Depth < was)
                        slowest = MathF.Max(slowest, (was - stroke.Depth) / dt);
                    back = MathF.Min(back, stroke.Depth);
                    ram = MathF.Max(ram, speed);
                    if (aimed && float.IsNaN(outBy) && stroke.Depth <= hover + 1e-4f)
                        outBy = till;
                }

                lastSpeed = speed;
            }

            for (var since = 0f; since < Deform.Climax.ClimaxFor; since += dt)
            {
                var was = stroke.Depth;
                stroke.Step(true, most, 0.25f, dt, new StrokeCue(On: true, Since: since, PullOut: pullOut, Hover: hover, Aimed: aimed));
                ram = MathF.Max(ram, (stroke.Depth - was) / dt);
                if (rammed > 1e6f && stroke.Depth >= most - 1e-4f)
                    rammed = since;
                if (since > Deform.Climax.FirstPulse - 0.02f)
                    low = MathF.Min(low, stroke.Depth);
                if (MathF.Abs(since - Deform.Climax.PulseAt[2]) < dt * 0.5f)
                    atPulse = stroke.Depth;
            }

            for (var i = 0; i < 600; i++)
                stroke.Step(true, most, 0.3f, dt);
            return (back, slowest, rammed, ram, low, atPulse, stroke.Depth, stroke.Stroking, began, beganOff, jerk, outBy, own);
        }

        var inside = Climax(false);
        t.Check($"in and out: its last stroke begins where a thrust turns at its deep end ({inside.Began:F2} s before the climax, {inside.BeganOff:F3} m/s), between {InAndOut.LastFrom(1.6f):F1} and {InAndOut.LastLatest:F1} s",
            inside.Began <= InAndOut.LastFrom(1.6f) + 1e-3f && inside.Began >= InAndOut.LastLatest - 1e-3f && inside.BeganOff < 0.06f);
        t.Check($"in and out: it goes on from there slowly back to just inside ({inside.Back * 100f:F1} cm, at {inside.Slowest:F2} m/s), no rougher than its thrusts ({inside.Jerk:F3} m/s from frame to frame, its thrusts {inside.Own:F3})",
            inside.Back <= MathF.Max(InAndOut.BackShare * most, InAndOut.BackLeast) + 1e-3f && inside.Slowest <= InAndOut.BackFastest + 1e-3f && inside.Jerk <= inside.Own * 1.15f + 0.005f);
        t.Check($"in and out: and rams in deep as the climax begins ({inside.Ram:F1} m/s, deep {inside.Rammed:F2} s in)",
            inside.Ram > InAndOut.Fastest && inside.Ram <= InAndOut.RamFastest + 1e-3f && inside.Rammed <= 0.05f);
        t.Check($"in and out: in the climax it stays deep, pressing in with each pulse ({inside.Low * 100f:F1} to {inside.AtPulse * 100f:F1} cm), and strokes again after ({inside.After * 100f:F1} cm)",
            inside.Low >= most - InAndOut.Press - 1e-3f && inside.AtPulse >= most - 1e-3f && inside.Stroking && inside.After > InAndOut.Shallowest * most);

        // At every pace and wherever in its thrust the climax was asked for: it begins at a turn, or by the latest from where it is, as it goes; never jerking.
        var (rougher, turnedAt, tries, latest, worst) = (0f, 0, 0, true, string.Empty);
        foreach (var pace in new[] { 0.6f, 1f, 1.6f, 2.4f })
        {
            for (var warm = 600; warm < 600 + 70; warm += 7)
            {
                var one = Climax(false, pace, warm);
                if (one.Jerk / MathF.Max(one.Own, 1e-3f) > rougher)
                    (rougher, worst) = (one.Jerk / MathF.Max(one.Own, 1e-3f), FormattableString.Invariant($"pace {pace:F1}, begun {one.Began:F2} s before at {one.BeganOff:F3} m/s, {one.Jerk:F3} against {one.Own:F3}"));
                (turnedAt, tries) = (turnedAt + (one.BeganOff <= one.Own * 1.2f + 0.01f ? 1 : 0), tries + 1);
                latest &= one.Began >= InAndOut.LastLatest - 1e-3f && one.Rammed <= 0.05f;
            }
        }

        t.Check($"in and out: at every pace, wherever in a thrust the climax came, it begins at a thrust's turn ({turnedAt} of {tries}; the rest at the latest, going on as it moved) and is never rougher than its thrusts ({rougher:F2} times; {worst})",
            latest && rougher <= 1.3f && turnedAt == tries);
        var pulled = Climax(true);
        t.Check($"in and out: pulled out, it rams in as well, then hovers before the opening from the first pulse ({pulled.Low * 100f:F1} cm), and goes back in after ({pulled.After * 100f:F1} cm)",
            pulled.Rammed <= 0.05f && MathF.Abs(pulled.Low + 0.07f) < 1e-3f && pulled.Stroking && pulled.After > InAndOut.Shallowest * most);
        var aimedOut = Climax(true, aimed: true);
        t.Check($"in and out: pulled out to an aimed place, its last stroke takes it all the way out, by {aimedOut.OutBy:F2} s before the climax, to fly there; out in the climax, back in after",
            aimedOut.OutBy >= InAndOut.AimFly - 1e-3f && MathF.Abs(aimedOut.Low + 0.07f) < 1e-3f && aimedOut.Jerk <= aimedOut.Own * 1.15f + 0.005f && aimedOut.Stroking && aimedOut.After > InAndOut.Shallowest * most);

        AimedFlight(t);

        var leaving = new InAndOut();
        for (var i = 0; i < 300; i++)
            leaving.Step(true, most, 1f, dt, new StrokeCue(On: true, Since: 2f, PullOut: true));
        leaving.Step(false, most, 1f, dt);
        t.Check("in and out: pulled out when the round ends, it leaves from where it is", MathF.Abs(leaving.Depth + 0.07f) < 1e-3f);

        var odd = new InAndOut();
        t.Check("in and out: numbers that are none change nothing", float.IsFinite(odd.Step(true, float.NaN, float.NaN, float.NaN)) && float.IsFinite(odd.Step(true, most, float.PositiveInfinity, -1f)));
    }

    private static void Flights(T t)
    {
        // The user walks and turns; the opening is before their hips, and the way in goes up into the body and a little back.
        var (orbit, flight, stroke) = (new Orbit(), new Flight(), new InAndOut());
        var user = new Vector3(20f, 1f, -4f);
        var facing = 0f;
        Quaternion Facing() => Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing);
        Vector3 Front() => Vector3.Transform(Vector3.UnitZ, Facing());
        Vector3 Into() => Vector3.Normalize(Vector3.Transform(new Vector3(0f, 0.9f, -0.35f), Facing()));
        Vector3 Open() => user + Vector3.Transform(new Vector3(0f, 0.82f, 0.08f), Facing());
        var tip = new Vector3(0f, 0.11f, 0.02f);
        var (jump, turned, nearest, off, along, faced) = (0f, 0f, 99f, 0f, 1f, 1f);
        Vector3? last = null;
        var lastTurn = Quaternion.Identity;
        var deepest = 0f;
        void Frame(bool wanted, bool docks = true)
        {
            const float dt = 1f / 60f;
            user += Vector3.Transform(new Vector3(0f, 0f, 0.6f * dt), Facing());
            facing += 0.2f * dt;
            var input = new OrbitInput { Game = user, Chest = user + new Vector3(0f, 1.3f, 0f), Wanted = true, Seconds = dt, Distance = 0.85f, Height = 0.2f, Size = 1f, Speed = 1f };
            if (flight.Hurries)
                input.Speed *= Flight.Hurry;
            input.Docked = DeformMath.SmoothStep(0f, 1f, flight.Share);
            orbit.Step(input);
            Dock? dock = docks ? new Dock(Open(), -Into(), -Front(), Into: true) : null;
            var depth = stroke.Step(wanted && dock != null && flight.Seated, 0.2f, 1f, dt);
            deepest = MathF.Max(deepest, depth);
            var keep = wanted || depth > 0f;
            var (point, turn) = flight.Step(dock, user, orbit.Middle, orbit.Place + Vector3.Transform(tip, orbit.Turn), orbit.Turn, keep, dt, depth);
            if (flight.OffRound)
                orbit.Face(point - orbit.Middle);
            var from = point - user;
            if (last is { } before)
            {
                jump = MathF.Max(jump, Vector3.Distance(from, before));
                turned = MathF.Max(turned, 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(turn, lastTurn)), 0f, 1f)));
            }

            if (flight.Share < 0.9f)
                nearest = MathF.Min(nearest, new Vector2(from.X, from.Z).Length());
            if (flight.Seated && docks)
            {
                // Once it is there its tip is on the way in, as deep as it is, and it points along it with its top to the front.
                off = MathF.Max(off, Vector3.Distance(point, Open() + Into() * depth));
                along = MathF.Min(along, Vector3.Dot(Vector3.Transform(Vector3.UnitY, turn), Into()));
                faced = MathF.Min(faced, -Vector3.Dot(Vector3.Transform(Vector3.UnitZ, turn), Vector3.Normalize(Front() - Into() * Vector3.Dot(Front(), Into()))));
            }

            (last, lastTurn) = (from, turn);
        }

        for (var i = 0; i < 240; i++)
            Frame(false);
        t.Check("into: not asked for, it is on its round", !flight.Away);
        jump = turned = 0f;
        var frames = 0;
        while (!stroke.Stroking && frames < 60 * 12)
        {
            Frame(true);
            frames++;
        }

        t.Check($"into: it flies to the opening and goes in, stroking after {frames / 60f:F1} s", stroke.Stroking && frames < 60 * 10);
        for (var i = 0; i < 60 * 8; i++)
            Frame(true);
        t.Check($"into: there its tip is on the way in as deep as it goes ({off * 1000f:F2} mm off) while the user walks and turns", off < 1e-3f && deepest > 0.15f);
        t.Check($"into: it points in along the way, its top to the body's front ({along:F4}, {faced:F3})", along > 0.999f && faced > 0.95f);


        frames = 0;
        while (flight.Away && frames < 60 * 10)
        {
            Frame(false);
            frames++;
        }

        t.Check($"into: not asked for, it comes out first and is back on its round in {frames / 60f:F1} s", !flight.Away && stroke.Depth == 0f && frames < 60 * 6);
        t.Check($"into: it never jumps ({jump * 100f:F1} cm and {turned * 57.3f:F0} degrees a frame at the most)", jump < 0.075f && turned < 0.35f);
        t.Check($"into: and does not go through the user on the way ({nearest:F2} m from their middle at the nearest)", nearest > 0.12f);

        // The opening is lost while it is in: it comes out from where it was, without a jump.
        for (var i = 0; i < 60 * 9; i++)
            Frame(true);
        jump = 0f;
        frames = 0;
        while (flight.Away && frames < 60 * 10)
        {
            Frame(true, docks: false);
            frames++;
        }

        t.Check($"into: with the opening gone it comes out and back without a jump ({jump * 100f:F1} cm a frame at the most)", !flight.Away && jump < 0.075f);

        // Pulled out for a climax: before the opening, still pointing at it.
        var (offOut, frames0) = (0f, 0);
        for (var i = 0; i < 600; i++)
        {
            const float dt = 1f / 60f;
            var input = new OrbitInput { Game = user, Chest = user + new Vector3(0f, 1.3f, 0f), Wanted = true, Seconds = dt, Distance = 0.85f, Height = 0.2f, Size = 1f, Speed = 1f, Docked = 1f };
            orbit.Step(input);
            var depth = stroke.Step(flight.Seated, 0.2f, 1f, dt, new StrokeCue(On: true, Since: 1f, PullOut: true));
            var (point, _) = flight.Step(new Dock(Open(), -Into(), -Front(), Into: true), user, orbit.Middle, orbit.Place + Vector3.Transform(tip, orbit.Turn), orbit.Turn, true, dt, depth);
            offOut = Vector3.Distance(point, Open() + Into() * depth);
            frames0++;
        }

        t.Check($"into: pulled out, its tip hovers before the opening ({stroke.Depth * 100f:F1} cm, {offOut * 1000f:F2} mm off its line)", MathF.Abs(stroke.Depth + 0.07f) < 1e-3f && offOut < 1e-3f);
    }

    // ---- the dildo of Entwine's own ----

    private static void BuiltIn(T t)
    {
        var dildo = OrbiterModels.Of("dildo");
        t.Check("dildo: one of Entwine's own models, for adults only", dildo is { Id: "dildo", Adult: true, Fit: not null } && OrbiterModels.All.Count(m => m.Adult) == 1);
        t.Check("dildo: listed with adult content on, and not with it off", OrbiterModels.Allowed(true).Contains(dildo) && !OrbiterModels.Allowed(false).Contains(dildo)
            && OrbiterModels.Allowed(false).Count() == OrbiterModels.All.Count - 1 && OrbiterModels.Allowed(false).First() == OrbiterModels.All[0]);
        if (dildo.Fit is not { } fit)
            return;

        var mesh = dildo.Build();
        var along = mesh.Vertices.Select(v => Vector3.Dot(v.At - fit.Tip, fit.Way)).ToArray();
        var shaft = mesh.Vertices.Where(v => Vector3.Dot(fit.Tip - v.At, fit.Way) is var d && d > 0.3f * fit.Length && d < 0.9f * fit.Length)
            .Select(v => (v.At - fit.Tip - fit.Way * Vector3.Dot(v.At - fit.Tip, fit.Way)).Length()).ToArray();
        t.Check($"dildo: its tip is its furthest point along its way ({along.Max() * 1000f:F1} mm)", along.Max() < 2e-3f);
        t.Check($"dildo: as thick as it says on the way in ({shaft.Min() * 1000f:F1} to {shaft.Max() * 1000f:F1} mm against {fit.Radius * 1000f:F1})",
            shaft.Length > 50 && shaft.Max() < fit.Radius * 1.1f && shaft.Min() > fit.Radius * 0.85f);
        var stop = fit.Tip - fit.Way * fit.Length;
        t.Check($"dildo: below how far it goes in, its base is wider ({mesh.Vertices.Where(v => v.At.Y < stop.Y - 0.01f).Max(v => new Vector2(v.At.X, v.At.Z).Length()) * 1000f:F1} mm)",
            mesh.Vertices.Where(v => v.At.Y < stop.Y - 0.01f).Max(v => new Vector2(v.At.X, v.At.Z).Length()) > 1.6f * fit.Radius);
        t.Check($"dildo: its shaft in {OrbiterModel.Slices} slices up from where it stops going in, as a chain of bones, its base on bone 0",
            dildo is { Sliced: true, Parts: 1 + OrbiterModel.Slices } && mesh.Vertices.All(v => v.Bone == OrbiterModel.SliceOf(v.At, fit))
            && mesh.Vertices.Where(v => v.At.Y < stop.Y - 1e-4f).All(v => v.Bone == 0) && mesh.Vertices.Where(v => v.At.Y > fit.Tip.Y - 0.005f).All(v => v.Bone == OrbiterModel.Slices)
            && Enumerable.Range(1, OrbiterModel.Slices).All(b => mesh.Vertices.Any(v => v.Bone == b)));

        // Bent along a chain, as the engine leaves it: each slice's joint where the chain has it, turned as it is; none of it with none of the chain shown.
        var (pose, straight) = (new CumStandInPose(), new CumStandInPose());
        var (place, size) = (new Vector3(1f, 2f, 3f), 1.2f);
        dildo.Pose(straight, place, Quaternion.Identity, size, 0f);
        var chain = new FriendState { Shown = 1f };
        var bendAt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.3f);
        for (var k = 0; k < OrbiterModel.Slices; k++)
        {
            chain.Straight[k] = place + dildo.Joint(k) * size;
            chain.Bent[k] = chain.Straight[0] + Vector3.Transform(chain.Straight[k] - chain.Straight[0], k >= 6 ? bendAt : Quaternion.Identity) + new Vector3(0f, 0f, 0.001f);
            (chain.Turned[k], chain.Thinned[k]) = (k >= 6 ? bendAt : Quaternion.Identity, k == 11 ? 0.8f : 1f);
        }

        dildo.Pose(pose, place, Quaternion.Identity, size, 0f);
        dildo.Bend(pose, place, Quaternion.Identity, size, chain);
        Vector3 Placed(CumStandInPose p, int bone, Vector3 at) => p.Bones[bone].At + Vector3.Transform(at * p.Bones[bone].Size, p.Bones[bone].Turn);
        t.Check("dildo: bent, each slice starts where the chain's joint is, turned as the chain is there, as thin as it is left; its base follows the first joint",
            Enumerable.Range(0, OrbiterModel.Slices).All(k => Vector3.Distance(Placed(pose, 1 + k, dildo.Joint(k)), chain.Bent[k]) < 1e-4f
                && MathF.Abs(Quaternion.Dot(pose.Bones[1 + k].Turn, chain.Turned[k])) > 0.9999f)
            && MathF.Abs(pose.Bones[12].Size.X - 0.8f * size) < 1e-4f && MathF.Abs(pose.Bones[12].Size.Y - size) < 1e-4f
            && Vector3.Distance(Placed(pose, 0, dildo.Joint(0)), chain.Bent[0]) < 1e-4f);
        chain.Shown = 0f;
        dildo.Pose(pose, place, Quaternion.Identity, size, 0f);
        dildo.Bend(pose, place, Quaternion.Identity, size, chain);
        t.Check("dildo: with none of the chain shown it lies straight as it floats", Enumerable.Range(0, dildo.Parts).All(b => pose.Bones[b].At == straight.Bones[b].At && pose.Bones[b].Turn == straight.Bones[b].Turn));
    }

    // ---- a model of the user's own ----

    /// <summary> The way to an aimed place, on a body that stands with its arms down: there it hovers a hand's length out, in front and a little above, its tip pointing at the place and its underside down; nowhere on
    /// the way, there or back, does it go through the body or turn over; to another place it goes by way of the opening; and never to one under the body of who lies on it. </summary>
    private static void AimedFlight(T t)
    {
        const float dt = 1f / 120f, length = 0.18f, thick = 0.02f;
        BodyBar[] bars =
        [
            new(new Vector3(0f, 0.95f, 0f), new Vector3(0f, 1.35f, 0f), 0.12f), new(new Vector3(0f, 1.55f, 0f), new Vector3(0f, 1.55f, 0f), 0.10f),
            new(new Vector3(0.18f, 1.35f, 0f), new Vector3(0.24f, 0.85f, 0.03f), 0.04f), new(new Vector3(-0.18f, 1.35f, 0f), new Vector3(-0.24f, 0.85f, 0.03f), 0.04f),
            new(new Vector3(0.09f, 0.9f, 0f), new Vector3(0.09f, 0.1f, 0f), 0.06f), new(new Vector3(-0.09f, 0.9f, 0f), new Vector3(-0.09f, 0.1f, 0f), 0.06f),
        ];
        FriendAim To(float height, float front) => new(new Vector3(0f, height, 0.12f * front), new Vector3(0f, 0f, front), new Vector3(0f, 0.95f, 0f), new Vector3(0f, 1.55f, 0f), Vector3.UnitX, 0f);
        var places = new Dictionary<FinishAim, FriendAim> { [FinishAim.Face] = To(1.55f, 1f), [FinishAim.Chest] = To(1.3f, 1f), [FinishAim.Belly] = To(1.05f, 1f), [FinishAim.Back] = To(1.25f, -1f) };
        foreach (var (what, open, into) in new[]
                 {
                     ("below", new Vector3(0f, 0.8f, 0.01f), Vector3.UnitY), ("behind", new Vector3(0f, 0.83f, -0.13f), Vector3.Normalize(new Vector3(0f, 0.6f, 0.8f))), ("the mouth", new Vector3(0f, 1.52f, 0.1f), -Vector3.UnitZ),
                 })
        foreach (var (aim, place) in places)
        {
            var (flight, turn) = (new AimFlight(), Flight.Lies(into, -Vector3.UnitY + Vector3.UnitZ * 0.1f));
            var (deep, quick, turns, good) = (0f, 0f, 0f, false);
            (Vector3 Point, Quaternion Turn) last = (open - into * 0.07f, turn);
            for (var k = 0; k < 400; k++)
            {
                flight.Sees(aim, k == 0 ? null : place, 1f);
                flight.Step(k is > 20 and < 200, dt);
                var now = flight.Along(open - into * 0.07f, turn, 1f, bars, length, thick);
                (quick, turns) = (MathF.Max(quick, Vector3.Distance(now.Point, last.Point) / dt), MathF.Max(turns, 2f * MathF.Acos(MathF.Min(MathF.Abs(Quaternion.Dot(now.Turn, last.Turn)), 1f)) / dt));
                last = now;
                if (flight.Share is > 0.25f and <= 1f)
                {
                    for (var j = 0; j <= 8; j++)
                    {
                        foreach (var bar in bars)
                            deep = MathF.Max(deep, bar.Deep(now.Point - Vector3.Transform(Vector3.UnitY, now.Turn) * (length * j / 8f), thick));
                    }
                }

                if (k == 199)
                    good = flight.At == place.At && MathF.Abs(Vector3.Distance(now.Point, place.At) - AimFlight.Away) < 1e-3f && Vector3.Dot(now.Point - place.At, place.Out) > 0.15f && now.Point.Y > place.At.Y
                           && Vector3.Dot(Vector3.Transform(Vector3.UnitY, now.Turn), Vector3.Normalize(place.At - now.Point)) > 0.999f && Vector3.Transform(Vector3.UnitZ, now.Turn).Y < -0.9f;
            }

            t.Check($"aim: from {what} to {aim} and back: there it hovers {AimFlight.Away * 100f:F0} cm out, pointing at it, its underside down ({good}); on the way {deep * 100f:F1} cm through the body, {quick:F1} m/s and {turns:F0} rad/s at the most, and it ends where it began",
                good && deep < 0.01f && quick < 5f && turns < 16f && !flight.Off && Vector3.Distance(last.Point, open - into * 0.07f) < 1e-4f && MathF.Abs(Quaternion.Dot(last.Turn, turn)) > 0.9999f);
        }

        var moved = new AimFlight();
        var least = 1f;
        for (var k = 0; k < 600; k++)
        {
            var picked = k < 200 ? FinishAim.Face : FinishAim.Back;
            moved.Sees(picked, moved.For == FinishAim.Auto ? null : places[moved.For], 1f);
            moved.Step(moved.For == picked, dt);
            least = k > 200 ? MathF.Min(least, moved.Share) : least;
        }

        t.Check($"aim: another place picked while it is at one, it goes there by way of the opening ({least:F2} of the way left)", least == 0f && moved.At == places[FinishAim.Back].At);
        var under = new AimFlight();
        for (var k = 0; k < 60; k++)
        {
            under.Sees(FinishAim.Back, k == 0 ? null : new FriendAim(new Vector3(0f, 0.02f, 0f), -Vector3.UnitY, new Vector3(0f, 0.1f, 0f), new Vector3(0f, 0.1f, 0.6f), Vector3.UnitX, 0f), 1f);
            under.Step(true, dt);
        }

        t.Check("aim: not to the back of somebody who lies on it, for that is in the ground", !under.Known && !under.Off);
    }

    /// <summary> How far its shaft lies off a straight chain when bent along it in an opening (all of the chain shown): of each slice between its root and its head, the middle
    /// of its points as drawn, against the chain's line; at the most, and usually, in metres at its own size. </summary>
    internal static (float Most, float Usual) OffStraightChain(OrbiterModel model)
    {
        if (model is not { Fit: { } fit, Made: { } mesh, Sliced: true })
            return (float.PositiveInfinity, float.PositiveInfinity);

        var (pose, place, turn) = (new CumStandInPose(), new Vector3(0.3f, 1.1f, -0.2f), Quaternion.CreateFromYawPitchRoll(0.4f, 0.2f, -0.3f));
        var chain = new FriendState { Shown = 1f };
        var way = Vector3.Transform(fit.Way, turn);
        var root = place + Vector3.Transform(fit.Tip - fit.Way * fit.Length, turn);
        for (var k = 0; k < OrbiterModel.Slices; k++)
        {
            chain.Straight[k] = chain.Bent[k] = root + way * (fit.Length * k / OrbiterModel.Slices);
            (chain.Turned[k], chain.Thinned[k]) = (Quaternion.Identity, 1f);
        }

        model.Pose(pose, place, turn, 1f, 0f);
        model.Bend(pose, place, turn, 1f, chain);
        var one = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var two = Vector3.Cross(way, one);
        var offs = new List<float>();
        for (var k = 1; k + 1 < OrbiterModel.Slices; k++)
        {
            var b = pose.Bones[1 + k];
            var drawn = mesh.Vertices.Where(v => v.Bone == 1 + k).Select(v => b.At + Vector3.Transform(v.At * b.Size, b.Turn) - root)
                .Select(p => new Vector2(Vector3.Dot(p, one), Vector3.Dot(p, two))).ToArray();
            if (drawn.Length > 0)
                offs.Add(((drawn.Aggregate(Vector2.Min) + drawn.Aggregate(Vector2.Max)) / 2f).Length());
        }

        offs.Sort();
        return offs.Count > 0 ? (offs[^1], offs[offs.Count / 2]) : (float.PositiveInfinity, float.PositiveInfinity);
    }

    /// <summary> A small ball for an .obj, after whatever comes before it: its points and its faces, counted back from the end. </summary>
    private static string Sphere(Vector3 at, float radius, int stacks = 6, int around = 8)
    {
        var s = new StringBuilder("\n");
        var points = new List<Vector3> { at + new Vector3(0f, radius, 0f) };
        for (var i = 1; i < stacks; i++)
        {
            for (var k = 0; k < around; k++)
            {
                var (up, flat) = (MathF.Cos(MathF.PI * i / stacks), MathF.Sin(MathF.PI * i / stacks));
                points.Add(at + new Vector3(flat * MathF.Cos(MathF.Tau * k / around), up, flat * MathF.Sin(MathF.Tau * k / around)) * radius);
            }
        }

        points.Add(at - new Vector3(0f, radius, 0f));
        foreach (var p in points)
            s.Append(FormattableString.Invariant($"v {p.X:F5} {p.Y:F5} {p.Z:F5}\n"));
        int Back(int index) => index - points.Count;
        int Ring(int i, int k) => 1 + (i - 1) * around + (k % around);
        for (var k = 0; k < around; k++)
        {
            s.Append($"f {Back(0)} {Back(Ring(1, k + 1))} {Back(Ring(1, k))}\n");
            for (var i = 1; i + 1 < stacks; i++)
                s.Append($"f {Back(Ring(i, k))} {Back(Ring(i, k + 1))} {Back(Ring(i + 1, k + 1))} {Back(Ring(i + 1, k))}\n");
            s.Append($"f {Back(Ring(stacks - 1, k))} {Back(Ring(stacks - 1, k + 1))} {Back(points.Count - 1)}\n");
        }

        return s.ToString();
    }

    /// <summary> A closed cylinder standing on its base, metres, with texture points and normals: rings round it, a lid and a floor. </summary>
    internal static string Cylinder(float radius, float height, int sides = 16, int rings = 6, bool normals = true, bool texture = true)
    {
        var s = new StringBuilder("# a test toy\n");
        var c = CultureInfo.InvariantCulture;
        for (var r = 0; r <= rings; r++)
        {
            for (var k = 0; k < sides; k++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * k / sides);
                s.Append(c, $"v {radius * cos} {height * r / rings} {radius * sin}\n");
                if (texture)
                    s.Append(c, $"vt {k / (float)sides} {r / (float)rings}\n");
                if (normals)
                    s.Append(c, $"vn {cos} 0 {sin}\n");
            }
        }

        int V(int r, int k) => r * sides + (k % sides) + 1;
        string Corner(int index) => normals && texture ? $"{index}/{index}/{index}" : texture ? $"{index}/{index}" : normals ? $"{index}//{index}" : $"{index}";
        for (var r = 0; r < rings; r++)
        {
            for (var k = 0; k < sides; k++)
                s.Append($"f {Corner(V(r, k))} {Corner(V(r + 1, k))} {Corner(V(r + 1, k + 1))} {Corner(V(r, k + 1))}\n");
        }

        // Lid and floor as one face each, without texture points: their corners name only points.
        var lid = string.Join(' ', Enumerable.Range(0, sides).Select(k => $"{V(rings, sides - k)}"));
        var floor = string.Join(' ', Enumerable.Range(0, sides).Select(k => $"{V(0, k)}"));
        if (!normals && !texture)
            s.Append($"f {lid}\nf {floor}\n");
        return s.ToString();
    }

    private static void OwnModel(T t, string folder)
    {
        Directory.CreateDirectory(folder);
        var model = OwnModels.Read(Cylinder(0.02f, 0.18f), null, folder, "cylinder", 7u, out var problem);
        t.Check($"own model: an .obj is read ({problem})", model is { Made: not null, Parts: 1 + OrbiterModel.Slices, Spin: 0f, Sliced: true, Balls: -1 } && model.Id.StartsWith("own-", StringComparison.Ordinal) && model.Name == "cylinder");
        if (model is not { Made: { } mesh, Fit: { } fit })
            return;

        t.Check($"own model: {mesh.Vertices.Length} vertices and {mesh.Indices.Length / 3} triangles, quads cut in two", mesh.Vertices.Length == 7 * 16 && mesh.Indices.Length == 6 * 16 * 6
            && mesh.Indices.All(i => i < mesh.Vertices.Length));
        var (low, high) = (mesh.Vertices.Aggregate(new Vector3(9f), (m, v) => Vector3.Min(m, v.At)), mesh.Vertices.Aggregate(new Vector3(-9f), (m, v) => Vector3.Max(m, v.At)));
        t.Check($"own model: its middle is put at the origin ({(low + high).Length() * 500f:F2} mm off)", (low + high).Length() / 2f < 1e-4f);
        t.Check($"own model: with no .json it is measured: tip at its top, pointing up, {fit.Length * 100f:F1} cm long and {fit.Radius * 1000f:F1} mm round",
            MathF.Abs(fit.Tip.Y - high.Y) < 1e-4f && fit.Way == Vector3.UnitY && MathF.Abs(fit.Length - 0.18f) < 1e-3f && MathF.Abs(fit.Radius - 0.02f) < 1e-3f);
        t.Check("own model: with no look of its own it is in one paint", model.Look == null && mesh.Vertices.All(v => v.Uv == OrbiterShapes.Patch(0)) && model.Paints.Length == 1);
        t.Check("own model: normals and bitangents one long and square to each other", mesh.Vertices.All(v => MathF.Abs(v.Normal.Length() - 1f) < 1e-3f && MathF.Abs(v.Bitangent.Length() - 1f) < 1e-3f
            && MathF.Abs(Vector3.Dot(v.Normal, v.Bitangent)) < 1e-3f));
        t.Check("own model: held in a hand by its base", model.Grip.Radius is >= 0.009f and <= 0.04f && model.Grip.At.Y < fit.Tip.Y - 0.1f);

        // As the mod this was tried on keeps the texture's direction: the bitangent against normal and tangent, hand -1; and +1 where the texture is mirrored.
        List<Vector3> corners = [new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f)], normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ];
        var (usual, usualHands) = OwnModels.Tangents(corners, normals, [new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f)], [0, 1, 2]);
        var (mirrored, mirroredHands) = OwnModels.Tangents(corners, normals, [new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f)], [0, 1, 2]);
        t.Check($"own model: the texture's direction is kept as the game's own files keep it ({usual[0].Y:F2}, hand {usualHands[0]:F0}; mirrored {mirrored[0].Y:F2}, hand {mirroredHands[0]:F0})",
            Vector3.Distance(usual[0], -Vector3.UnitY) < 1e-4f && usualHands[0] == -1f && Vector3.Distance(mirrored[0], -Vector3.UnitY) < 1e-4f && mirroredHands[0] == 1f);

        // What its .json says goes before what is measured.
        const string json = """{ "name": "Test toy", "tip": [0, 0.18, 0], "stop": [0, 0.03, 0], "insertable length": 0.15, "shaft radius": 0.021 }""";
        var told = OwnModels.Read(Cylinder(0.02f, 0.18f), json, folder, "cylinder", 8u, out problem);
        t.Check($"own model: its .json says how it goes in ({problem})", told is { Name: "Test toy", Fit: { } said } && MathF.Abs(said.Length - 0.15f) < 1e-5f && MathF.Abs(said.Radius - 0.021f) < 1e-5f
            && Vector3.Distance(said.Tip, new Vector3(0f, 0.09f, 0f)) < 1e-4f && Vector3.Distance(said.Way, Vector3.UnitY) < 1e-5f && told.Id != model.Id);

        // Paints by its materials, and one that cums pumps in slices.
        var lines = Cylinder(0.02f, 0.18f).Split('\n').ToList();
        var faces = Enumerable.Range(0, lines.Count).Where(k => lines[k].StartsWith("f ", StringComparison.Ordinal)).ToArray();
        lines.Insert(faces[faces.Length / 2], "usemtl other");
        lines.Insert(faces[0], "usemtl tip");
        var halves = string.Join('\n', lines);
        const string pumping = """{ "tip": [0, 0.18, 0], "stop": [0, 0.03, 0], "shaft radius": 0.02, "cums": true, "paints": { "tip": { "colour": [1, 0.4, 0.7], "glow": 0.9 } } }""";
        var cums = OwnModels.Read(halves, pumping, folder, "pumps", 11u, out problem);
        t.Check($"own model: its materials get the paints its .json gives, the plain one the rest ({problem})", cums is { Made: { } p1 } && cums.Paints.Length == 2
            && MathF.Abs(cums.Paints[0].Glow - 0.9f) < 1e-5f && p1.Vertices.Any(v => v.Uv == OrbiterShapes.Patch(0)) && p1.Vertices.Any(v => v.Uv == OrbiterShapes.Patch(1)));
        t.Check($"own model: one that cums is in {cums?.Parts} parts, its shaft in slices up from where it stops", cums is { Cums: true, Parts: OrbiterModel.Slices + 1, Made: { } p2, Fit: { } f2 }
            && p2.Vertices.All(v => v.Bone >= 0 && v.Bone <= OrbiterModel.Slices)
            && p2.Vertices.Where(v => v.Bone > 0).All(v => Vector3.Dot(v.At - (f2.Tip - f2.Way * f2.Length), f2.Way) >= -1e-4f)
            && p2.Vertices.Where(v => v.At.Y > f2.Tip.Y - 0.01f).All(v => v.Bone == OrbiterModel.Slices));
        if (cums is { Cums: true })
        {
            var (still, swollen) = (new CumStandInPose(), new CumStandInPose());
            cums.Pose(still, new Vector3(3f, 1f, 2f), Quaternion.Identity, 1f, _ => 1f);
            cums.Pose(swollen, new Vector3(3f, 1f, 2f), Quaternion.Identity, 1f, along => along > 0.5f ? 1.2f : 1f);
            var onLine = new Vector3(cums.Line.X, 0.05f, cums.Line.Z);
            Vector3 Placed(CumStandInPose pose, int bone, Vector3 at) => pose.Bones[bone].At + Vector3.Transform(at * pose.Bones[bone].Size, pose.Bones[bone].Turn);
            t.Check("own model: swelling, its shaft gets thicker round its middle line, which stays where it is",
                Vector3.Distance(Placed(still, 10, onLine), Placed(swollen, 10, onLine)) < 1e-5f && MathF.Abs(swollen.Bones[10].Size.X - 1.2f) < 1e-5f && MathF.Abs(swollen.Bones[2].Size.X - 1f) < 1e-5f
                && MathF.Abs(swollen.Bones[10].Size.Y - 1f) < 1e-5f);
        }

        // In the Model list it goes by the name its .json gives, else its file's; a .json that cannot be read gives none.
        File.WriteAllText(Path.Combine(folder, "named.json"), """{ "name": "  Magic thing  ", "tip": [0, 1, 0] }""");
        File.WriteAllText(Path.Combine(folder, "broken.json"), "{ nope");
        File.WriteAllText(Path.Combine(folder, "unnamed.json"), """{ "name": 7 }""");
        File.WriteAllText(Path.Combine(folder, "long.json"), $$"""{ "name": "A##{{new string('b', 60)}}" }""");
        var (named, byFile, broken, unnamed, longer) = (OwnModels.NameOf(Path.Combine(folder, "named.obj")), OwnModels.NameOf(Path.Combine(folder, "plain toy.obj")),
            OwnModels.NameOf(Path.Combine(folder, "broken.obj")), OwnModels.NameOf(Path.Combine(folder, "unnamed.obj")), OwnModels.NameOf(Path.Combine(folder, "long.obj")));
        t.Check($"own model: in the list by its .json's name ({named}), else its file's ({byFile}, {broken}, {unnamed}), and never so long or with ## ({longer.Length})",
            named == "Magic thing" && byFile == "plain toy" && broken == "broken" && unnamed == "unnamed" && longer.Length == 40 && longer.StartsWith("A#b", StringComparison.Ordinal));

        // Balls its .json says it has: on a bone of their own, which swings about where they hang; the shaft stays as it is.
        var ballsObj = Cylinder(0.02f, 0.18f) + Sphere(new Vector3(0f, 0.012f, 0.05f), 0.012f);
        const string ballsJson = """{ "tip": [0, 0.18, 0], "stop": [0, 0.03, 0], "shaft radius": 0.02, "balls": true }""";
        var withBalls = OwnModels.Read(ballsObj, ballsJson, folder, "balls", 21u, out problem);
        t.Check($"own model: balls its .json says it has are on a bone of their own ({problem})", withBalls is { Balls: OrbiterModel.Slices + 1, Parts: OrbiterModel.Slices + 2, Made: { } bm }
            && bm.Vertices.Count(v => v.Bone == withBalls.Balls) >= 24 && withBalls.Fit is { } bf && bm.Vertices.Where(v => v.Bone == withBalls.Balls).All(v => v.At.Z - bf.Tip.Z > 0.025f));
        if (withBalls is { Balls: > 0 })
        {
            var swung = new CumStandInPose();
            withBalls.Pose(swung, Vector3.Zero, Quaternion.Identity, 1f, 0f);
            var middle = withBalls.BallsAt(swung);
            var from = swung.Bones[0].At + Vector3.Transform(withBalls.BallsFrom * swung.Bones[0].Size, swung.Bones[0].Turn);
            withBalls.Swing(swung, new Vector3(0.008f, 0f, 0f));
            var moved = swung.Bones[withBalls.Balls].At + Vector3.Transform(withBalls.BallsMiddle * swung.Bones[withBalls.Balls].Size, swung.Bones[withBalls.Balls].Turn) - middle;
            var still = swung.Bones[withBalls.Balls].At + Vector3.Transform(withBalls.BallsFrom * swung.Bones[withBalls.Balls].Size, swung.Bones[withBalls.Balls].Turn) - from;
            t.Check($"own model: swung, the balls' middle goes the way it is pushed ({moved.X * 1000f:F1} mm), about where they hang from ({still.Length() * 1000f:F2} mm off)",
                moved.X > 0.004f && still.Length() < 1e-4f && Enumerable.Range(1, OrbiterModel.Slices).All(b => swung.Bones[b].Turn == Quaternion.Identity));
        }

        var noBalls = OwnModels.Read(ballsObj, ballsJson.Replace("\"balls\": true", "\"balls\": false", StringComparison.Ordinal), folder, "no balls", 22u, out _);
        t.Check("own model: without the .json saying so it has no balls bone", noBalls is { Balls: -1, Parts: OrbiterModel.Slices + 1 });

        // A shaft beside the line its .json gives, and measured too thick from there: the line goes through the shaft, its slices cut along that, its thickness its own.
        var beside = string.Join('\n', Cylinder(0.02f, 0.18f).Split('\n').Select(row => row.StartsWith("v ", StringComparison.Ordinal)
            ? FormattableString.Invariant($"v {float.Parse(row.Split(' ')[1], CultureInfo.InvariantCulture)} {float.Parse(row.Split(' ')[2], CultureInfo.InvariantCulture)} {float.Parse(row.Split(' ')[3], CultureInfo.InvariantCulture) + 0.015f}")
            : row));
        const string besideJson = """{ "tip": [0, 0.18, 0], "stop": [0, 0.02, 0], "shaft radius": 0.03 }""";
        var off = OwnModels.Read(beside, besideJson, folder, "beside", 23u, out problem);
        var onAxis = off is { Fit: { } of, Made: { } om } ? Vector3.Dot(of.Way, Vector3.UnitY) : 0f;
        t.Check($"own model: a shaft beside the .json's line is found: the line through it ({onAxis:F4} along it, {(off?.Fit?.Tip.Z ?? 0f) * 1000f:F1} mm across where the shaft is), {off?.Fit?.Radius * 1000f:F1} mm round as it is ({problem})",
            off is { Fit: { } ff, Made: { } fm, Joints: { Length: OrbiterModel.Slices + 1 } js } && onAxis > 0.9999f && MathF.Abs(ff.Radius - 0.02f) < 1.5e-3f
            && fm.Vertices.Where(v => v.Bone is >= 2 and <= OrbiterModel.Slices - 1).All(v => MathF.Abs(new Vector2(v.At.X - js[v.Bone - 1].X, v.At.Z - js[v.Bone - 1].Z).Length() - 0.02f) < 2e-3f));
        var (besideOff, _) = off != null ? OffStraightChain(off) : (1f, 1f);
        t.Check($"own model: in an opening that shaft lies round the chain ({besideOff * 1000f:F2} mm off at the most)", besideOff < 5e-4f);

        // A shaft bowed like a banana, beside its line too: its chain follows the bow, and in an opening each slice is turned straight along the chain, none stepping off the next.
        static float BowAt(float y) => 0.01f + 0.006f * 4f * Math.Clamp((y - 0.02f) / 0.16f, 0f, 1f) * (1f - Math.Clamp((y - 0.02f) / 0.16f, 0f, 1f));
        var bowed = string.Join('\n', Cylinder(0.02f, 0.18f, rings: 36).Split('\n').Select(row => row.StartsWith("v ", StringComparison.Ordinal)
            && row.Split(' ') is var xyz && float.Parse(xyz[2], CultureInfo.InvariantCulture) is var y
            ? FormattableString.Invariant($"v {xyz[1]} {xyz[2]} {float.Parse(xyz[3], CultureInfo.InvariantCulture) + BowAt(y)}")
            : row));
        var banana = OwnModels.Read(bowed, besideJson, folder, "bowed", 24u, out problem);
        var points = bowed.Split('\n').Where(row => row.StartsWith("v ", StringComparison.Ordinal)).Select(row => row.Split(' '))
            .Select(xyz => new Vector3(float.Parse(xyz[1], CultureInfo.InvariantCulture), float.Parse(xyz[2], CultureInfo.InvariantCulture), float.Parse(xyz[3], CultureInfo.InvariantCulture))).ToArray();
        var centre = (points.Aggregate(Vector3.Min) + points.Aggregate(Vector3.Max)) / 2f;
        var followed = banana?.Joints is { } bj ? bj.Max(j => new Vector2(j.X + centre.X, j.Z + centre.Z - BowAt(j.Y + centre.Y)).Length()) : 1f;
        var (bananaOff, bananaUsual) = banana != null ? OffStraightChain(banana) : (1f, 1f);
        t.Check($"own model: a bowed shaft's chain follows its bow ({followed * 1000f:F2} mm off it at the most), {banana?.Fit?.Radius * 1000f:F1} mm round ({problem})",
            banana is { Fit.Radius: > 0.0185f and < 0.0215f } && followed < 1e-3f);
        t.Check($"own model: in an opening the bowed shaft lies straight round the chain ({bananaUsual * 1000f:F2} mm off usually, {bananaOff * 1000f:F2} at the most)", bananaOff < 1e-3f);

        // Odd files: none is taken, and each says why.
        static bool Refused(string obj, string? json, string folder, out string why) => OwnModels.Read(obj, json, folder, "odd", 1u, out why) == null && why.Length > 0;
        t.Check("own model: one with no faces is refused", Refused("v 0 0 0\nv 1 0 0\nv 0 1 0\n", null, folder, out _));
        t.Check("own model: one in other units than metres is refused", Refused(Cylinder(2f, 18f), null, folder, out var units) && units.Contains("metres", StringComparison.Ordinal));
        t.Check("own model: a face that names a point it does not have is refused", Refused("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 9\n", null, folder, out _));
        t.Check("own model: a point that is no number is refused", Refused("v 0 0 nan\nv 1 0 0\nv 0 1 0\nf 1 2 3\n", null, folder, out _));
        t.Check("own model: a look whose material is not there is refused", Refused(Cylinder(0.02f, 0.18f), """{ "look": { "material": "nothing.mtrl", "textures": {} } }""", folder, out var gone)
            && gone.Contains("material", StringComparison.Ordinal));
        t.Check("own model: a .json that is no json is refused", Refused(Cylinder(0.02f, 0.18f), "{ not json", folder, out _));
        var bare = OwnModels.Read(Cylinder(0.02f, 0.18f, normals: false, texture: false), null, folder, "bare", 2u, out problem);
        t.Check($"own model: one without normals or texture points has them made, and counts from the end are read ({problem})",
            bare is { Made: { } plain } && plain.Vertices.All(v => MathF.Abs(v.Normal.Length() - 1f) < 1e-3f)
            && OwnModels.Read("v 0 0 0\nv 0.1 0 0\nv 0 0.1 0\nf -3 -2 -1\n", null, folder, "back", 3u, out _) != null);

        // Written as Entwine's own model file, read back whole by two readers.
        var files = new OrbiterFiles(Path.Combine(folder, "files"), Game);
        var made = files.Prepare(model);
        t.Check($"own model files: written in one paint ({made.Problem})", made is { Ready: true } && made.Files.Count == 6 && made.Files[CumAsset.Model].EndsWith(OrbiterFiles.ModelName(model), StringComparison.Ordinal));
        if (made.Ready)
            ReadBack(t, "own model files", File.ReadAllBytes(made.Files[CumAsset.Model]), mesh);
    }

    private static void ReadBack(T t, string what, byte[] bytes, CumModelWriter.Mesh mesh)
    {
        var read = MdlGeometry.Parse(bytes, out var why);
        t.Check($"{what}: Entwine's reader reads the model ({why})", read is { Meshes.Length: 1 } && read.Meshes[0].Indices.SequenceEqual(mesh.Indices)
            && read.Meshes[0].Positions.Length == mesh.Vertices.Length && Enumerable.Range(0, mesh.Vertices.Length).All(v => Vector3.Distance(read.Meshes[0].Positions[v], mesh.Vertices[v].At) < 5e-4f));
        try
        {
            var file = CumModelTests.Load<Lumina.Data.Files.MdlFile>(bytes);
            t.Check($"{what}: Lumina reads the model", file.ModelHeader is { MeshCount: 1, MaterialCount: 1 } && file.Meshes[0].VertexCount == mesh.Vertices.Length && file.Meshes[0].IndexCount == mesh.Indices.Length);
        }
        catch (Exception e)
        {
            t.Check($"{what}: Lumina reads the model ({e.GetType().Name}: {e.Message})", false);
        }
    }

    private static void OwnLook(T t, string folder)
    {
        // A material that names three textures by game path, as a mod's does: the look gives a file for each.
        Directory.CreateDirectory(folder);
        var material = CumMaterial.Build(Template, new Vector3(0.9f, 0.6f, 0.6f), "chara/accessory/a0001/texture/test_n.tex", "chara/accessory/a0001/texture/test_m.tex", "chara/accessory/a0001/texture/test_id.tex", out _)!;
        File.WriteAllBytes(Path.Combine(folder, "look.mtrl"), material);
        var parts = CumMaterial.Read(material, out _)!;
        var textures = new Dictionary<string, string>();
        foreach (var (texture, k) in parts.Textures.Select((p, k) => (p, k)))
        {
            var file = $"t{k}.tex";
            File.WriteAllBytes(Path.Combine(folder, file), CumTex.Mask());
            textures[texture] = file;
        }

        string Json(IEnumerable<KeyValuePair<string, string>> given)
            => $$"""{ "look": { "material": "look.mtrl", "textures": { {{string.Join(", ", given.Select(p => $"\"{p.Key}\": \"{p.Value}\""))}} } } }""";
        var model = OwnModels.Read(Cylinder(0.02f, 0.18f), Json(textures), folder, "looks", 9u, out var problem);
        t.Check($"own look: read with its material and the {textures.Count} textures it names ({problem})", model is { Look: { } look } && look.Textures.Count == parts.Textures.Length
            && File.Exists(look.Material) && look.Textures.Values.All(File.Exists));
        t.Check("own look: the model keeps its own texture points, the right way up", model?.Made is { } mesh && mesh.Vertices.Any(v => MathF.Abs(v.Uv.Y - 1f) < 1e-4f) && mesh.Vertices.All(v => v.Uv.X is >= 0f and <= 1f));
        if (model is not { Look: not null })
            return;

        var made = new OrbiterFiles(Path.Combine(folder, "files"), Game).Prepare(model);
        t.Check($"own look files: the material and its textures are read from where they lie ({made.Problem})", made.Ready && made.Files[CumAsset.Material] == model.Look.Material
            && model.Look.Textures.All(p => made.Files.TryGetValue(p.Key, out var file) && file == p.Value) && !made.Files.ContainsKey(CumAsset.IdTexture) && made.Files.Count == 2 + 1 + textures.Count);
        t.Check("own look: a texture the material names but the look has no file for is refused",
            OwnModels.Read(Cylinder(0.02f, 0.18f), Json(textures.Skip(1)), folder, "looks", 9u, out var missing) == null && missing.Contains("texture", StringComparison.Ordinal));
        t.Check("own look: a texture path outside the game's folders is not taken",
            OwnModels.Read(Cylinder(0.02f, 0.18f), Json(textures.Select(p => new KeyValuePair<string, string>("../../" + p.Key, p.Value))), folder, "looks", 9u, out _) == null);
        File.Delete(Path.Combine(folder, "t0.tex"));
        t.Check("own look files: a texture that went away is said, and nothing is half written", new OrbiterFiles(Path.Combine(folder, "files2"), Game).Prepare(model) is { Ready: false, Files.Count: 0, Problem.Length: > 0 });
    }

    /// <summary> The user's own toy, where it lies on this computer: read as the game would, written and read back. Skipped where it is not there. </summary>
    private static void RealToy(T t, string folder)
    {
        foreach (var path in new[] { @"E:\Entwine toys\dildo.obj", @"E:\Entwine toys\dildo-no-balls.obj", @"E:\Entwine toys\magic-cock.obj" })
        {
            if (!File.Exists(path))
                continue;

            var what = $"real toy {Path.GetFileName(path)}";
            var model = OwnModels.Load(path, out var problem);
            var magic = path.EndsWith("magic-cock.obj", StringComparison.Ordinal);
            t.Check($"{what}: read ({problem})", model is { Made: not null, Fit: not null } && (magic ? model is { Look: null, Cums: true, Paints.Length: 6 } : model.Look != null));
            if (model is not { Made: { } mesh, Fit: { } fit })
                continue;

            t.Check($"{what}: {mesh.Vertices.Length} points, goes in {fit.Length * 100f:F1} cm and is {fit.Radius * 200f:F1} cm thick, {(model.Look is { } look ? $"in its own look of {look.Textures.Count} textures" : $"in {model.Paints.Length} paints, {model.Parts} parts")}",
                mesh.Vertices.Length > 2000 && fit.Length is > 0.15f and < 0.25f && fit.Radius is > 0.02f and < 0.04f && (model.Look?.Textures.Count ?? 4) == 4);
            t.Check($"{what}: its tip is its furthest point along its way", mesh.Vertices.All(v => Vector3.Dot(v.At - fit.Tip, fit.Way) < 2e-3f));
            var bow = model.Joints is { } joints ? joints.Max(j => (j - fit.Tip - fit.Way * Vector3.Dot(j - fit.Tip, fit.Way)).Length()) : 0f;
            var (offMost, offUsual) = OffStraightChain(model);
            t.Check($"{what}: its chain goes through its shaft, which bows {bow * 1000f:F1} mm; in an opening it lies round the chain as its own lumps let it ({offUsual * 1000f:F1} mm off usually, {offMost * 1000f:F1} at the most)",
                bow <= 0.5f * fit.Radius + 1e-4f && offUsual < 0.1f * fit.Radius && offMost < 0.15f * fit.Radius);
            var made = new OrbiterFiles(Path.Combine(folder, Path.GetFileNameWithoutExtension(path)), Game).Prepare(model);
            t.Check($"{what}: its files ({made.Problem})", made.Ready);
            if (made.Ready)
                ReadBack(t, what, File.ReadAllBytes(made.Files[CumAsset.Model]), mesh);
        }
    }
}
