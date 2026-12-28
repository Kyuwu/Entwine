using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A whole body whose hips, knees and toes help its hands get to things, in the cases that could make it shake or let go: right at the edge, with both
/// hands, while it idles, with a foot on a thing as well, and as somebody takes hold of it. </summary>
internal static class ReachBodyTests
{
    private const float Yaw = 50f;
    private static readonly Quaternion Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw * DeformMath.RadiansPerDegree);
    private static readonly Vector3 Root = new(3f, 0f, -2f);
    private static int serial = 97000;

    public static void Run(T t)
    {
        AtTheVeryEdge(t);
        BothHands(t);
        WhileIdling(t);
        WithAFootOn(t);
        SomebodyTakesHold(t);
        ASecondHandComesAndGoes(t);
        AnyTwoPlaces(t);
        ToldToAPair(t);
        ToldButNotTheSameHere(t);
        InHeels(t);
    }

    /// <summary> One hand leans the back well over; the other is put on something nearer and taken off again, and later hovers at the edge of needing the back at all: the back
    /// never comes up and nods down again for it. </summary>
    private static void ASecondHandComesAndGoes(T t)
    {
        using var body = FakeCharacter.Soft(Root, Yaw);
        var (world, me) = Scene(body);
        var (right, left) = (StrokeTests.HandOf(me, right: true), StrokeTests.HandOf(me, right: false));
        var first = Ask(world, right, From(right, new Vector3(0f, -0.55f, 1f), 1.30f), Vector3.UnitY);
        Keep(world, 150, first);
        float Lean() => me.Lean.Length() / DeformMath.RadiansPerDegree;
        var alone = Lean();
        var second = Ask(world, left, From(left, new Vector3(0f, -0.55f, 1f), 1.08f), Vector3.UnitY);
        var (least, was, quickest) = (float.MaxValue, alone, 0f);
        void Watch(int frames, params ActAsk[] asks)
        {
            for (var k = 0; k < frames; k++)
            {
                Keep(world, 1, asks);
                quickest = MathF.Max(quickest, MathF.Abs(Lean() - was));
                (was, least) = (Lean(), MathF.Min(least, Lean()));
            }
        }

        Watch(150, first, second);
        var both = Lean();
        left.Asked = null;
        Watch(150, first);
        var again = Lean();

        // Right at the edge of the arm, drawn a few millimetres to and fro as breathing does.
        var edge = From(left, new Vector3(0f, -0.55f, 1f), 0.93f);
        var third = Ask(world, left, edge, Vector3.UnitY);
        Keep(world, 120, first, third);
        var (low, high) = (float.MaxValue, 0f);
        for (var k = 0; k < 240; k++)
        {
            third.World = new WorldPlace(edge + Vector3.Transform(Vector3.UnitZ, Turn) * (0.004f * MathF.Sin(k / 60f * 2f)), Vector3.UnitY, Vector3.Zero);
            Keep(world, 1, first, third);
            (low, high) = (MathF.Min(low, Lean()), MathF.Max(high, Lean()));
        }

        t.Check($"reach, a second hand comes and goes: the back bows {alone:F1} degrees for one hand, {both:F1} with the second on something nearer, {again:F1} once that is off, never less than {least:F1} on the way and at most {quickest:F2} a frame; "
                + $"with the second right at its arm's edge it moves {high - low:F1} degrees",
            least > MathF.Min(alone, MathF.Min(both, again)) - 1f && quickest < 1f && high - low < 1.5f && MathF.Abs(again - alone) < 1f);
    }

    /// <summary> Any two places the mouse lets a hand onto, one after the other: both palms end up lying there, whatever the two ask of the one body. </summary>
    private static void AnyTwoPlaces(T t)
    {
        var random = new Random(8);
        var (tried, both, worst, slid, where) = (0, 0, 0f, 0f, string.Empty);
        for (var n = 0; n < 60; n++)
        {
            using var body = FakeCharacter.Soft(Root, Yaw);
            var (world, me) = Scene(body);
            var asks = new List<ActAsk>();
            var said = new List<string>();
            foreach (var right in n % 2 == 0 ? new[] { true, false } : [false, true])
            {
                var hand = StrokeTests.HandOf(me, right);
                for (var tries = 0; tries < 30; tries++)
                {
                    var way = new Vector3((right ? -1f : 1f) * random.NextSingle() * 0.9f, random.NextSingle() * 2f - 1f, random.NextSingle());
                    var facing = way.Y < -0.35f ? Vector3.UnitY : Vector3.Transform(-Vector3.UnitZ, Turn);
                    var (share, point) = (0.8f + random.NextSingle() * 0.8f, Vector3.Zero);
                    point = From(hand, way, share);
                    if (LinkEngine.ThingWhyNot(hand, point, facing, 1f) != null)
                        continue;

                    asks.Add(Ask(world, hand, point, facing));
                    said.Add($"{(right ? "right" : "left")} {way.X:F2} {way.Y:F2} {way.Z:F2} at {share:F2}");
                    break;
                }

                Keep(world, 110, [.. asks]);
            }

            tried++;
            both += me.Hands.Count(h => h.Act is { World: not null, Phase: ActPhase.Held }) == 2 ? 1 : 0;
            foreach (var hand in me.Hands)
            {
                if (hand.Act is not { World: { } on, Phase: ActPhase.Held } act)
                    continue;

                // One that does not quite get there slides along the thing toward itself and lies on it there, rather than hang in the air before its place.
                slid = MathF.Max(slid, act.YieldWorld.Length());
                if (Off(hand, on.Point + act.YieldWorld, on.Normal) is var off && off > worst)
                    (worst, where) = (off, string.Join(" and ", said));
            }
        }

        t.Check($"reach, any two places: of {tried} pairs of places taken one after the other {both} have both hands on, no palm more than {worst * 100f:F1} cm off its place ({where}) or slid more than {slid * 100f:F1} cm along the thing", both > tried / 3 && worst < 0.04f && slid < 0.04f);
    }

    /// <summary> The furthest and lowest a hand gets with its whole body, told to a pair's body of the same build: it is shown there too. </summary>
    private static void ToldToAPair(T t)
    {
        var said = new List<string>();
        var good = true;
        foreach (var (name, way, facing) in new[] { ("low aside", new Vector3(-0.30f, -0.90f, 0.20f), Vector3.UnitY), ("floor ahead", new Vector3(-0.05f, -1f, 0.45f), Vector3.UnitY),
                     ("far wall", new Vector3(0f, -0.1f, 1f), -Vector3.UnitZ), ("high wall", new Vector3(-0.05f, 1f, 0.3f), -Vector3.UnitZ) })
        {
            using var body = FakeCharacter.Soft(Root, Yaw);
            var (world, me) = Scene(body);
            var hand = StrokeTests.HandOf(me, right: true);
            var outward = Vector3.Transform(facing, Turn);
            var far = Furthest(hand, way, outward);
            var point = From(hand, way, far * 0.99f);
            (me.IsLocal, me.Kin) = (false, Kin.Pair);
            var told = new WorldPlace(point, outward, Vector3.Zero).From(Root, Turn);
            var ask = Ask(world, hand, point, outward);
            (ask.Told, ask.World) = (told, WorldPlace.FromOwn(Vector3.Zero, Quaternion.Identity, told.Point, told.Normal, told.Along));
            Keep(world, 180, ask);
            var off = hand.Act is { Phase: ActPhase.Held } ? Off(hand, point, outward) : 1f;
            good &= off < 0.03f;
            said.Add($"{name}, {far:F2} arms: {(off < 1f ? $"{off * 100f:F1} cm off" : $"not shown, {hand.Refused}")}");
        }

        t.Check($"reach, for a pair: as far as their own screen lets a hand go, it shows on yours ({string.Join("; ", said)})", good);
    }

    /// <summary> A pair's word on a screen where their body is a little smaller, stands a little off, walks away or is far from the place: the body goes after it as far as it can and no further, the
    /// palm lies on the wall that is there, and a word heard again is not counted from where they have gone. </summary>
    private static void ToldButNotTheSameHere(T t)
    {
        static ActAsk Tell(World world, HandState limb, WorldPlace own)
        {
            var ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, Told = (own.Point, own.Normal, own.Along), Strength = 1f };
            ask.World = WorldPlace.FromOwn(Vector3.Zero, Quaternion.Identity, own.Point, own.Normal, own.Along);
            limb.Asked = ask;
            return ask;
        }

        static WorldPlace Own(Vector3 point, Vector3 facing) => new(point, facing, Vector3.Zero);

        // As far as a body of the usual size gets to a wall; the same word for smaller ones.
        float limit;
        using (var body = FakeCharacter.Soft(Root, Yaw))
        {
            var (_, me) = Scene(body);
            var hand = StrokeTests.HandOf(me, right: true);
            var wall = Vector3.Transform(-Vector3.UnitZ, Turn);
            limit = Vector3.Dot(From(hand, new Vector3(0f, 0f, 1f), Furthest(hand, new Vector3(0f, 0f, 1f), wall) * 0.98f) - Root, -wall);
        }

        var said = new List<string>();
        var (wasShort, bowed, good) = (-1f, 0f, true);
        foreach (var size in new[] { 1f, 0.95f, 0.9f, 0.75f, 0.5f })
        {
            using var body = FakeCharacter.Soft(Root, Yaw, size);
            var (world, me) = Scene(body);
            (me.IsLocal, me.Kin) = (false, Kin.Pair);
            var hand = StrokeTests.HandOf(me, right: true);
            var ask = Tell(world, hand, Own(new Vector3(-0.17f, 1.2f, limit), -Vector3.UnitZ));
            Keep(world, 180, ask);
            var lean = me.Lean.Length() / DeformMath.RadiansPerDegree;
            var off = hand.Act == null ? 0f : Off(hand, hand.Act.Point, hand.Act.Normal);
            said.Add($"{size * 100f:F0} %: {(hand.Act == null ? $"not shown, {hand.Refused}" : $"{off * 100f:F0} cm short")}, back {lean:F0} degrees");
            good &= size < 1f || off < 0.03f;
            good &= size > 0.5f || lean < 12f;
            (wasShort, bowed) = (MathF.Max(wasShort, off), MathF.Max(bowed, lean));
        }

        t.Check($"reach, told to a pair whose body is smaller here: it goes after the wall as far as it can and gives up softly ({string.Join("; ", said)})", good);

        // The wall stands 4 cm nearer on this screen, as their body does not stand quite where it does on theirs.
        using var near = FakeCharacter.Soft(Root, Yaw);
        var (there, they) = Scene(near);
        (they.IsLocal, they.Kin) = (false, Kin.Pair);
        there.Engine.SurfaceRay = new Room().Add(Root + Vector3.Transform(new Vector3(0f, 1.5f, 0.46f), Turn), new Vector3(5f, 3f, 0.2f), Yaw).Ray;
        var palm = StrokeTests.HandOf(they, right: true);
        var word = Tell(there, palm, Own(new Vector3(-0.17f, 1.2f, 0.40f), -Vector3.UnitZ));
        Keep(there, 120, word);
        var lies = Vector3.Dot(palm.ShownGripWorld - Root, Vector3.Transform(Vector3.UnitZ, Turn));

        // They walk off at once, and the word is given again under another number: the place stays where it was.
        var placed = palm.Act!.Point;
        near.Place(Root + Vector3.Transform(new Vector3(0f, 0f, -3f), Turn), Yaw, 1f);
        Keep(there, 150, word);
        var gone = palm.Act == null;
        var again = Tell(there, palm, Own(word.Told!.Value.Point, word.Told.Value.Normal));
        again.HeardAs(word);
        Keep(there, 60, again);
        var stays = again.ToldTarget is { } target && Vector3.Distance(target.Point, placed) < 0.02f && palm.Act == null;
        t.Check($"reach, told to a pair: the palm lies on the wall that is there, not 4 cm inside it (its middle {(0.36f - lies) * 100f:F1} cm before the wall); and as they walk off, a word heard again is not laid out anew before them ({gone}, {stays})",
            lies is < 0.36f and > 0.32f && gone && stays);

        // A sole told 1.2, 1.8 and 2.6 legs off: shown where the leg gets there, else the leg stays as it stands.
        var soles = new List<string>();
        var fine = true;
        foreach (var ahead in new[] { 0.45f, 1.3f, 2.1f })
        {
            using var body = FakeCharacter.Soft(Root, Yaw);
            var (world, me) = Scene(body);
            (me.IsLocal, me.Kin) = (false, Kin.Pair);
            var foot = me.Feet.First(f => !f.IsRight);
            var ask = Tell(world, foot, Own(new Vector3(0.12f, 0f, ahead), Vector3.UnitY));
            Keep(world, 120, ask);
            var high = foot.ShownGripWorld.Y;
            fine &= ahead < 0.5f ? foot.Act is { Phase: ActPhase.Held } && foot.Gap < 0.03f : foot.Act == null && high < 0.05f;
            soles.Add($"{ahead * 100f:F0} cm: {(foot.Act != null ? $"there, {foot.Gap * 100f:F1} cm off" : foot.Refused)}");
        }

        t.Check($"reach, told to a pair: a sole goes where the leg and the hips bring it, and no leg is held out in the air for one further off ({string.Join("; ", soles)})", fine);
    }

    /// <summary> Shoes that lift a body: the sole of a foot put on the floor or a step stays as high over it as the other one's over the ground. </summary>
    private static void InHeels(T t)
    {
        const float Heel = 0.08f;
        using var body = FakeCharacter.Soft(Root + Vector3.UnitY * Heel, Yaw);
        var (world, me) = Scene(body);
        me.Lift = Heel;
        world.Run(2);
        var foot = me.Feet.First(f => f.IsRight);
        var said = new List<string>();
        var good = true;
        foreach (var high in new[] { 0f, 0.2f })
        {
            var ask = Ask(world, foot, Root + Vector3.Transform(new Vector3(-0.25f, high, 0.3f), Turn), Vector3.UnitY);
            Keep(world, 120, ask);
            var over = foot.ShownGripWorld.Y - high;
            good &= MathF.Abs(over - Heel) < 0.01f && LinkEngine.AtThing(foot);
            said.Add($"{over * 100f:F1} cm over {(high > 0f ? "a step" : "the floor")}");
        }

        t.Check($"reach, in heels of 8 cm: the sole stays that far off what the foot is put on ({string.Join(", ", said)})", good);
    }

    private static (World World, Member Me) Scene(FakeCharacter body)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var me = world.Add(body, "Aria");
        (me.IsLocal, me.Setup.Sockets, me.Setup.Plugs) = (true, [], []);
        world.Run(3);
        return (world, me);
    }

    /// <summary> A point this many arms away from a shoulder, the way given in the body's own terms. </summary>
    private static Vector3 From(HandState hand, Vector3 way, float share) => hand.ShoulderPlain + Vector3.Transform(Vector3.Normalize(way), Turn) * hand.ReachWorld * share;

    private static ActAsk Ask(World world, HandState limb, Vector3 point, Vector3 facing)
    {
        var ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = new WorldPlace(point, facing, Vector3.Zero), Strength = 1f };
        limb.Asked = ask;
        return ask;
    }

    /// <summary> How many arms away the mouse says this hand still gets that way. </summary>
    private static float Furthest(HandState hand, Vector3 way, Vector3 outward)
    {
        var (low, high) = (0.9f, 3.6f);
        for (var i = 0; i < 20; i++)
        {
            var middle = 0.5f * (low + high);
            (low, high) = LinkEngine.ThingWhyNot(hand, From(hand, way, middle), outward, 1f) == null ? (middle, high) : (low, middle);
        }

        return low;
    }

    private static float Off(HandState hand, Vector3 point, Vector3 facing)
        => Vector3.Distance(hand.ShownGripWorld, point + facing * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift));

    /// <summary> As far as the mouse says the hand gets: it is there, not a few centimetres short; a touch further, as when the body draws back a little, it still is. </summary>
    private static void AtTheVeryEdge(T t)
    {
        var said = new List<string>();
        var worst = 0f;
        foreach (var (name, way, facing) in new[] { ("wall", new Vector3(0f, -0.1f, 1f), -Vector3.UnitZ), ("high wall", new Vector3(-0.05f, 1f, 0.3f), -Vector3.UnitZ), ("floor", new Vector3(-0.05f, -1f, 0.45f), Vector3.UnitY) })
        {
            using var body = FakeCharacter.Soft(Root, Yaw);
            var (world, me) = Scene(body);
            var hand = StrokeTests.HandOf(me, right: true);
            var outward = Vector3.Transform(facing, Turn);
            var low = Furthest(hand, way, outward);
            var shoulder = hand.ShoulderPlain;
            var along = Vector3.Transform(Vector3.Normalize(way), Turn) * hand.ReachWorld;
            var ask = Ask(world, hand, shoulder + along * low * 0.99f, outward);
            Keep(world, 150, ask);
            var edge = Off(hand, ask.World!.Point, outward);
            for (var k = 0; k < 60; k++)
            {
                ask.World = new WorldPlace(shoulder + along * (low * 0.99f + 0.02f * (k + 1) / 60f), outward, Vector3.Zero);
                Keep(world, 1, ask);
            }

            Keep(world, 60, ask);
            var past = Off(hand, ask.World.Point, outward);
            var on = hand.Act is { Phase: ActPhase.Held };
            worst = MathF.Max(worst, on ? MathF.Max(edge, past) : 1f);
            said.Add($"{name} {low:F2} arms, {edge * 100f:F1} then {past * 100f:F1} cm off{(on ? string.Empty : $", let go: {hand.Ended} {hand.Refused}")}");
        }

        t.Check($"reach, the edge: as far as the mouse says a hand gets it lies there, and as the body draws back by 2 % of an arm it still does ({string.Join("; ", said)})", worst < 0.03f);
    }

    /// <summary> Both hands on a far wall bow the back no deeper than one does; one high and one low are both held, or one is refused, and never take turns. </summary>
    private static void BothHands(T t)
    {
        var (bow, kept) = (new float[2], true);
        for (var n = 0; n < 2; n++)
        {
            using var body = FakeCharacter.Soft(Root, Yaw);
            var (world, me) = Scene(body);
            var facing = Vector3.Transform(-Vector3.UnitZ, Turn);
            var asks = new List<ActAsk>();
            foreach (var right in n == 0 ? new[] { true } : [true, false])
            {
                var hand = StrokeTests.HandOf(me, right);
                asks.Add(Ask(world, hand, From(hand, new Vector3(0f, -0.1f, 1f), 1.30f), facing));
            }

            Keep(world, 150, [.. asks]);
            bow[n] = me.Lean.Length() / DeformMath.RadiansPerDegree;
            foreach (var hand in me.Hands.Where(h => h.Asked != null))
                kept &= hand.Act is { Phase: ActPhase.Held } && Off(hand, hand.Asked!.World!.Point, facing) < 0.03f;
        }

        t.Check($"reach, both hands: on a far wall both have it ({kept}), the back bowed {bow[1]:F1} degrees for two against {bow[0]:F1} for one", kept && bow[1] < bow[0] * 1.2f + 1f);

        using var tall = FakeCharacter.Soft(Root, Yaw);
        var (scene, aria) = Scene(tall);
        var (first, second) = (StrokeTests.HandOf(aria, right: true), StrokeTests.HandOf(aria, right: false));
        var wall = Vector3.Transform(-Vector3.UnitZ, Turn);
        var (up, down) = (Ask(scene, first, From(first, new Vector3(-0.05f, 1f, 0.3f), 1.0f), wall), Ask(scene, second, From(second, new Vector3(0.05f, -1f, 0.45f), 1.45f), Vector3.UnitY));
        Keep(scene, 60, up, down);
        var notes = scene.Notes.Count;
        var (highest, last, kick) = (0f, tall.WorldNow("j_kosi"), 0f);
        for (var k = 0; k < 240; k++)
        {
            Keep(scene, 1, up, down);
            var hips = tall.WorldNow("j_kosi");
            kick = MathF.Max(kick, Vector3.Distance(hips, last));
            (last, highest) = (hips, MathF.Max(highest, MathF.Max(first.Act is not { Phase: ActPhase.Held } ? 0f : Off(first, up.World!.Point, wall), second.Act is not { Phase: ActPhase.Held } ? 0f : Off(second, down.World!.Point, Vector3.UnitY))));
        }

        var both = (first.Act == null ? 0 : 1) + (second.Act == null ? 0 : 1);
        var turns = scene.Notes.Skip(notes).Count(note => note.Contains("takes hold") || note.Contains("let go") || note.Contains("lets go"));
        t.Check($"reach, one hand high and one low: {both} of the two held, at most {highest * 100f:F1} cm off, {turns} begun or ended in four seconds, the hips still ({kick * 1000f:F2} mm a frame)",
            both >= 1 && highest < 0.03f && turns == 0 && kick < 0.002f);
    }

    /// <summary> A body that sways, bobs and bends its knees as an idle pose does, its hand on something only its whole body gets to: one hold all along and nothing jumps. </summary>
    private static void WhileIdling(T t)
    {
        var said = new List<string>();
        var good = true;
        foreach (var fps in new[] { 30f, 60f, 144f, 0f })
        {
            using var body = FakeCharacter.Soft(Root, Yaw);
            var (world, me) = Scene(body);
            var hand = StrokeTests.HandOf(me, right: true);
            var facing = Vector3.Transform(-Vector3.UnitZ, Turn);
            var ask = Ask(world, hand, From(hand, new Vector3(-0.05f, 0.35f, 1f), 1.28f), facing);
            var (time, step, wrist, begun) = (0f, 0f, Vector3.Zero, 0);
            for (var k = 0; time < 14f; k++)
            {
                var dt = fps > 0f ? 1f / fps : (k % 3) switch { 0 => 1f / 144f, 1 => 1f / 40f, _ => 1f / 75f };
                time += dt;

                // Swaying slowly by a centimetre and a half to either side, breathing up and down by half a one.
                var (sway, bob) = (MathF.Sin(time * 1.3f) * 0.015f, MathF.Sin(time * 1.9f) * 0.005f);
                body.Place(Root + Vector3.Transform(new Vector3(sway, bob, 0f), Turn), Yaw, 1f);
                ask.Quiet = 0f;
                world.Frame(dt);
                var now = body.WorldNow("j_te_r");
                if (time > 2f)
                    step = MathF.Max(step, Vector3.Distance(now, wrist) / dt);
                wrist = now;
            }

            begun = world.Notes.Count(note => note.Contains("takes hold of the world"));
            var held = hand.Act is { Phase: ActPhase.Held };
            good &= held && begun == 1 && step < 0.05f;
            said.Add($"{(fps > 0f ? $"{fps:F0} fps" : "a changing rate")}: {(held ? "held" : $"gone, {hand.Ended}")}, begun {begun} times, the wrist {step * 100f:F1} cm/s at the most");
        }

        t.Check($"reach, idling: a hand on a far wall stays on it as the body sways and breathes ({string.Join("; ", said)})", good);
    }

    /// <summary> A foot put on a step while a hand needs the body: the body's help goes softly, the hand comes off at most once, and it comes back with the foot down. </summary>
    private static void WithAFootOn(T t)
    {
        using var body = FakeCharacter.Soft(Root, Yaw);
        var (world, me) = Scene(body);
        var (hand, foot) = (StrokeTests.HandOf(me, right: true), me.Feet.First(f => !f.IsRight));
        var facing = Vector3.Transform(-Vector3.UnitZ, Turn);
        var hold = Ask(world, hand, From(hand, new Vector3(0f, 0.35f, 1f), 1.36f), facing);
        Keep(world, 150, hold);
        var had = hand.Act is { Phase: ActPhase.Held };
        var step = Ask(world, foot, foot.GripWorld + Vector3.Transform(new Vector3(0.05f, 0.12f, 0.15f), Turn), Vector3.UnitY);
        var (last, kick) = (body.WorldNow("j_kosi"), 0f);
        var from = world.Notes.Count;
        for (var k = 0; k < 240; k++)
        {
            Keep(world, 1, hold, step);
            kick = MathF.Max(kick, Vector3.Distance(body.WorldNow("j_kosi"), last));
            last = body.WorldNow("j_kosi");
        }

        var ends = world.Notes.Skip(from).Count(note => note.Contains("Aria's right hand") && note.Contains("let"));
        var footOn = foot.Act is { Phase: ActPhase.Held };
        (hand.Asked, foot.Asked) = (null, null);
        world.Run(200);
        t.Check($"reach, a foot on a step meanwhile: the hand was on the wall ({had}), the foot goes on ({footOn}, {foot.Refused}), the hips move softly ({kick * 1000f:F1} mm a frame), the hand comes off {ends} times at the most, and after it all is as it was",
            had && footOn && kick < 0.02f && ends <= 1 && body.PoseIsUntouched(out _));
    }

    /// <summary> Somebody steps in for a hug or a kiss while a hand is on a wall only the whole body gets to: it lets go once at the most, the hips come back softly, nothing
    /// begins again and again, and after both are gone the body is as it was. </summary>
    private static void SomebodyTakesHold(T t)
    {
        foreach (var kiss in new[] { false, true })
        {
            using var body = FakeCharacter.Soft(Root, Yaw);
            using var other = FakeCharacter.Soft(Root + new Vector3(0f, 0f, 30f), Yaw + 180f);
            var (world, me) = Scene(body);
            var them = world.Add(other, "Mira");
            (them.Setup.Sockets, them.Setup.Plugs) = ([], []);
            (me.Setup.Hugs, them.Setup.Hugs, me.Setup.Kiss, them.Setup.Kiss) = (!kiss, !kiss, kiss, kiss);
            world.Run(3);
            var hand = StrokeTests.HandOf(me, right: true);

            // To the side, past where the other steps in.
            var facing = Vector3.Transform(Vector3.UnitX, Turn);
            var side = new Vector3(-1f, 0.25f, 0.1f);
            var far = Furthest(hand, side, facing);
            var hold = Ask(world, hand, From(hand, side, far * 0.98f), facing);
            Keep(world, 150, hold);
            var had = hand.Act is { Phase: ActPhase.Held };
            var from = world.Notes.Count;
            other.Place(Root + Vector3.Transform(new Vector3(0f, 0f, 0.30f), Turn), Yaw + 180f, 1f);
            var (last, kick) = (body.WorldNow("j_kosi"), 0f);
            for (var k = 0; k < 300; k++)
            {
                Keep(world, 1, hold);
                kick = MathF.Max(kick, Vector3.Distance(body.WorldNow("j_kosi"), last));
                last = body.WorldNow("j_kosi");
            }

            var begun = world.Notes.Skip(from).Count(note => note.Contains("takes hold of the world"));
            var weight = kiss ? me.KissWeight : me.HugWeight;
            var where = hand.Act == null ? "off the wall" : $"on the wall, {Off(hand, hold.World!.Point, facing) * 100f:F1} cm off";
            var hangs = hand.Act is { Phase: ActPhase.Held } && Off(hand, hold.World!.Point, facing) > 0.05f;
            other.Place(Root + new Vector3(0f, 0f, 30f), Yaw + 180f, 1f);
            hand.Asked = null;
            world.Run(300);
            t.Check($"reach, a {(kiss ? "kiss" : "hug")} meanwhile: the hand was on a wall to the side ({had}, {far:F2} arms at the most); the {(kiss ? "kiss" : "hug")} comes ({weight:F2}), the hand is {where}, begun anew {begun} times, the hips move softly ({kick * 1000f:F1} mm a frame), and after it all is as it was",
                had && weight > 0.9f && begun <= 1 && !hangs && kick < 0.02f && body.PoseIsUntouched(out _));
        }
    }

    private static void Keep(World world, int frames, params ActAsk[] asks)
    {
        for (var k = 0; k < frames; k++)
        {
            foreach (var ask in asks)
                ask.Quiet = 0f;
            world.Frame();
        }
    }
}
