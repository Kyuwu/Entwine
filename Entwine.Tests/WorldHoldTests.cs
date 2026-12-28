using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A hand or foot put on a thing in the world: the place by arithmetic alone, then held on made-up floors and tables. </summary>
internal static class WorldHoldTests
{
    private static int serial = 95000;

    public static void Run(T t)
    {
        Places(t);
        FootOnTheFloor(t);
        HandOnATable(t);
        LettingGo(t);
        WaitsAndComesBack(t);
        BothGoTogether(t);
        Told(t);
        ForAPair(t);
        ToldWhileWalkingUp(t);
        Eases(t);
        SaidOnce(t);
        LiesStillTests.Check(t);
    }

    /// <summary> What the log hears of a hold on a thing: once as it begins, once as it lies there, once as it ends, each with where it is as seen from the body. </summary>
    private static void SaidOnce(T t)
    {
        using var body = FeetTests.Body(Vector3.Zero, 0f);
        var (world, me) = Scene(body);
        var hand = StrokeTests.HandOf(me, right: true);
        var ask = Thing(world, new WorldPlace(new Vector3(hand.ShoulderWorld.X - 0.04f, 0.95f, 0.28f), Vector3.UnitY, Vector3.Zero));
        hand.Asked = ask;
        Hold(world, ask, 600);
        body.Place(new Vector3(0.07f, 0f, 0f), 0f, 1f);
        Hold(world, ask, 60);
        int Said(string words) => world.Notes.Count(n => n.Contains(words));
        var lies = world.Notes.Find(n => n.Contains(" lies on a ")) ?? string.Empty;
        t.Check($"world holds: the log hears of a hold once as it begins ({Said("takes hold of the world")}), once as it lies there ({Said(" lies on a ")}) and once as it ends ({Said("lets go of the world")}): \"{lies}\"",
            Said("takes hold of the world") == 1 && Said(" lies on a ") == 1 && Said("lets go of the world") == 1 && lies.Contains("95 cm up") && lies.Contains("the body "));

        // Out of reach it says how far that is and how long the arm.
        var far = Thing(world, new WorldPlace(new Vector3(0f, 0.9f, 3f), Vector3.UnitY, Vector3.Zero));
        hand.Asked = far;
        Hold(world, far, 5);
        var no = world.Notes.Find(n => n.Contains("does not take hold of the world")) ?? string.Empty;
        t.Check($"world holds: one that does not get there is told with how far it is: \"{no}\"", no.Contains("out of reach") && no.Contains("cm from its shoulder, the arm is"));
    }

    /// <summary> A pair's limb follows each word of theirs softly: most of the way in its easing time; a facing turned right round goes at once. </summary>
    private static void Eases(T t)
    {
        var from = new WorldPlace(Vector3.Zero, Vector3.UnitY, Vector3.UnitZ) { Told = true };
        var to = new WorldPlace(new Vector3(0.1f, 0f, 0f), Vector3.UnitY, Vector3.UnitZ) { Told = true };
        var shown = from;
        for (var i = 0; i < 27; i++)
            shown = shown.EasedTo(to, 1f - MathF.Exp(-(1f / 60f) / 0.45f));
        var most = shown.Point.X / 0.1f;
        var flipped = shown.EasedTo(to with { Normal = -Vector3.UnitY }, 0.1f).Normal.Y < -0.999f;
        var none = shown.EasedTo(to with { Along = Vector3.Zero }, 0.1f).Along == Vector3.Zero;
        t.Check($"world holds for a pair: a limb eases to a new word, {most * 100f:F0} % of the way in 0.45 s; a facing turned round goes at once ({flipped}), a way along of none is none ({none})",
            most is > 0.6f and < 0.67f && flipped && none && MathF.Abs(shown.Normal.Length() - 1f) < 1e-4f);
    }

    /// <summary> What a pair is told: the place in its body's own terms from where the body stands now, and put back from where it stands on their screen. </summary>
    private static void Told(T t)
    {
        var (root, turn) = (new Vector3(1234.5f, 67.8f, -890.1f), Yaw(137f));
        var put = new WorldPlace(root + Vector3.Transform(new Vector3(0.3f, -0.9f, 0.2f), turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn))
            .PlacedAt(root - new Vector3(0.02f, 0f, 0f), Yaw(130f), 3);
        var (point, normal, along) = put.From(root, turn);
        var back = WorldPlace.FromOwn(root, turn, point, normal, along);
        var turned = WorldPlace.FromOwn(root, Yaw(157f), point, normal, along);
        static float Heading(Vector3 v) => MathF.Atan2(v.X, v.Z) / DeformMath.RadiansPerDegree;
        var round = (Heading(turned.Point - root) - Heading(back.Point - root) + 540f) % 360f - 180f;
        t.Check($"world holds told: the place in body terms is {point.Length():F2} m from the body, none of where it stands in the world in it; put back there it comes within {Vector3.Distance(back.Point, put.Point) * 1000f:F3} mm, "
                + $"marked as told ({back.Told}); a body turned 20 degrees more carries it {round:F1} degrees round",
            point.Length() < 1.5f && Vector3.Distance(back.Point, put.Point) < 1e-4f && Vector3.Dot(back.Normal, put.Normal) > 0.99999f && back.Told && !put.Told
            && MathF.Abs(round - 20f) < 0.05f && put.Own() == put.From(put.Stood, put.Turn));
    }

    /// <summary> A pair's foot told to stand on the floor on this screen, their body off the middle of the world and turned: it gets there and their hips
    /// follow; it stays on the floor as their body turns here before their next word (their own screen judges walking off), and goes where that word puts
    /// it; and no limb but a pair's takes a told place. </summary>
    private static void ForAPair(T t)
    {
        var (root, yaw) = (new Vector3(1.2f, 0f, -0.8f), 70f);
        using var body = FakeCharacter.Soft(root, yaw);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var them = world.Add(body, "Mira");
        (them.IsLocal, them.Kin, them.Setup.Sockets, them.Setup.Plugs) = (false, Kin.Pair, [], []);
        world.Run(3);

        // What their plugin tells: the spot 30 cm to the foot's outer side in their body's own terms, asked the way a pair's word is.
        var right = them.Feet.First(f => f.IsRight);
        var target = right.GripWorld + Vector3.Transform(new Vector3(-0.30f, 0f, 0f), Yaw(yaw));
        var said = new WorldPlace(target, Vector3.UnitY, Vector3.Zero).From(root, Yaw(yaw));
        ActAsk Word((Vector3, Vector3, Vector3) told) => new() { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, Told = told,
            World = WorldPlace.FromOwn(Vector3.Zero, Quaternion.Identity, told.Item1, told.Item2, told.Item3), Strength = 1f };
        var ask = Word(said);
        right.Asked = ask;
        var hipsWere = body.WorldNow("j_kosi");
        Hold(world, ask, 120);
        var sole = Vector3.Distance(right.ShownGripWorld, target);
        var shift = Vector3.Transform(body.WorldNow("j_kosi") - hipsWere, Quaternion.Conjugate(Yaw(yaw)));
        t.Check($"world holds for a pair: their foot told to stand 30 cm aside, their body 1.4 m off the middle and turned 70 degrees, gets there ({right.Act?.Phase}, {sole * 100f:F1} cm off) "
                + $"and their hips follow {-shift.X * 100f:F1} cm, said in the log",
            right.Act is { Phase: ActPhase.Held } && sole < 0.02f && shift.X < -0.08f && world.Notes.Any(n => n.Contains("takes hold of the world")) && !LinkEngine.ForPairs(right, right.Act!) && LinkEngine.ThingForPairs(right) == null);

        // Their body stands 10 cm off and turned 20 degrees more on this screen before their next word: the foot stays on the floor where it was.
        var (moved, turned) = (root + new Vector3(0.10f, 0f, 0f), yaw + 20f);
        body.Place(moved, turned, 1f);
        Hold(world, ask, 30);
        var kept = Vector3.Distance(right.ShownGripWorld, target);
        t.Check($"world holds for a pair: their body moved 10 cm and turned 20 degrees here, the foot stays on the floor ({right.Act?.Phase}, {kept * 100f:F1} cm from where it was, {right.Ended ?? "nothing ended"})",
            right.Act is { Phase: ActPhase.Held } held && held.Serial == ask.Serial && LinkEngine.GoneForGood(right, ask.Serial) == null && kept < 0.02f);

        // Their next word: the same spot as their body stands now. It stays there, and a new spot told is eased to.
        ask.Told = new WorldPlace(target, Vector3.UnitY, Vector3.Zero).From(moved, Yaw(turned));
        Hold(world, ask, 30);
        var same = Vector3.Distance(right.ShownGripWorld, target);
        var further = target + Vector3.Transform(new Vector3(-0.05f, 0f, 0f), Yaw(turned));
        ask.Told = new WorldPlace(further, Vector3.UnitY, Vector3.Zero).From(moved, Yaw(turned));
        Hold(world, ask, 4);
        var under = Vector3.Distance(right.ShownGripWorld, target);
        Hold(world, ask, 90);
        var there = Vector3.Distance(right.ShownGripWorld, further);
        t.Check($"world holds for a pair: told the same spot from where their body stands now it stays ({same * 100f:F1} cm), told one 5 cm on it slides there "
                + $"({under * 100f:F1} cm on after 4 frames, then {there * 100f:F1} cm from it)",
            same < 0.02f && under is > 0.002f and < 0.03f && there < 0.02f);

        right.Asked = null;
        world.Run(150);
        var gone = right.Act == null && them.StanceAside == Vector3.Zero;

        // A body of no pair's, or the user's own, takes no told place.
        them.Kin = Kin.Other;
        var other = Word(said);
        right.Asked = other;
        Hold(world, other, 10);
        var refusedOther = right.Act == null && right.Refused == "not allowed there";
        (them.Kin, them.IsLocal) = (Kin.Pair, true);
        var mine = Word(said);
        right.Asked = mine;
        Hold(world, mine, 10);
        t.Check($"world holds for a pair: let go, it comes back ({gone}); a body of nobody's pairs ({refusedOther}) and the user's own ({right.Refused}) take no told place",
            gone && refusedOther && right.Act == null && right.Refused == "not allowed there");
        right.Asked = null;
    }

    /// <summary> Their word comes while their body still walks up and turns on this screen: once it stands, the limb goes where the word meant, not where it fell;
    /// a place nowhere near them, as with their body drawn elsewhere by Line up, is not reached for at all. </summary>
    private static void ToldWhileWalkingUp(T t)
    {
        var (root, yaw) = (new Vector3(1.2f, 0f, -0.8f), 70f);
        using var body = FakeCharacter.Soft(root, yaw);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var them = world.Add(body, "Mira");
        (them.IsLocal, them.Kin, them.Setup.Sockets, them.Setup.Plugs) = (false, Kin.Pair, [], []);
        world.Run(3);
        var right = them.Feet.First(f => f.IsRight);
        var target = right.GripWorld + Vector3.Transform(new Vector3(-0.20f, 0f, 0f), Yaw(yaw));
        var said = new WorldPlace(target, Vector3.UnitY, Vector3.Zero).From(root, Yaw(yaw));

        // 60 cm short of there and turned 40 degrees away when it is heard; there within half a second.
        var start = root + Vector3.Transform(new Vector3(0f, 0f, -0.60f), Yaw(yaw));
        body.Place(start, yaw - 40f, 1f);
        world.Run(3);
        var ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, Told = said,
            World = WorldPlace.FromOwn(Vector3.Zero, Quaternion.Identity, said.Point, said.Normal, said.Along), Strength = 1f };
        right.Asked = ask;
        for (var k = 1; k <= 30; k++)
        {
            body.Place(Vector3.Lerp(start, root, k / 30f), yaw - 40f * (1f - k / 30f), 1f);
            Hold(world, ask, 1);
        }

        Hold(world, ask, 240);
        var off = Vector3.Distance(right.ShownGripWorld, target);
        t.Check($"world holds for a pair: heard while their body still walked up and turned here, the foot is where the word meant once they stand ({right.Act?.Phase}, {off * 100f:F1} cm off)",
            right.Act is { Phase: ActPhase.Held } && off < 0.02f);

        // The word comes a moment before a quick turn of 20 degrees shows here: once turned, the foot is where the word meant.
        right.Asked = null;
        world.Run(150);
        var early = new WorldPlace(target, Vector3.UnitY, Vector3.Zero).From(root, Yaw(yaw + 20f));
        ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, Told = early,
            World = WorldPlace.FromOwn(Vector3.Zero, Quaternion.Identity, early.Point, early.Normal, early.Along), Strength = 1f };
        right.Asked = ask;
        Hold(world, ask, 8);
        body.Place(root, yaw + 20f, 1f);
        Hold(world, ask, 240);
        var turned = Vector3.Distance(right.ShownGripWorld, target);

        // Long after, they walk off and the word that they let go is late: the foot is not planted beside where they stop.
        body.Place(root + new Vector3(0.12f, 0f, 0f), yaw + 20f, 1f);
        Hold(world, ask, 120);
        var walked = Vector3.Distance(right.ShownGripWorld, target);
        t.Check($"world holds for a pair: heard just before a quick turn shows here, the foot is where the word meant ({turned * 100f:F1} cm off); gone off a step long after, the old word does not go along ({walked * 100f:F1} cm)",
            turned < 0.02f && walked < 0.03f);
        body.Place(root, yaw, 1f);

        right.Asked = null;
        world.Run(150);
        var hand = them.Hands.First(h => h.Standard && h.IsRight);
        var far = new WorldPlace(hand.ShoulderWorld + new Vector3(2f, -0.3f, 0f), Vector3.UnitY, Vector3.Zero).From(root, Yaw(yaw));
        var away = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, Told = far,
            World = WorldPlace.FromOwn(Vector3.Zero, Quaternion.Identity, far.Point, far.Normal, far.Along), Strength = 1f };
        hand.Asked = away;
        Hold(world, away, 60);
        t.Check($"world holds for a pair: told a place two metres from their body, it is not reached for ({hand.Refused}, leaning {them.Lean.Length() / DeformMath.RadiansPerDegree:F1} degrees)",
            hand.Act == null && hand.Refused == "out of reach" && them.Lean.Length() < 1e-4f);
        hand.Asked = null;
    }

    private static Quaternion Yaw(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * DeformMath.RadiansPerDegree);

    private static (World World, Member Me) Scene(FakeCharacter body)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var me = world.Add(body, "Aria");
        me.IsLocal = true;
        me.Setup.Sockets = [];
        me.Setup.Plugs = [];
        world.Run(2);
        return (world, me);
    }

    private static ActAsk Thing(World world, WorldPlace place)
        => new() { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = place, Strength = 1f };

    /// <summary> Frames as the mouse keeps a hold: the same ask said anew each frame. </summary>
    private static void Hold(World world, ActAsk ask, int frames)
    {
        for (var k = 0; k < frames; k++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }
    }

    private static void Places(T t)
    {
        var put = new WorldPlace(new Vector3(0f, 0f, 0.3f), Vector3.UnitY, Vector3.UnitZ).PlacedAt(Vector3.Zero, Quaternion.Identity, 7);
        t.Check("world holds: a limb on a thing stays within 6 cm and 25 degrees in the same zone, and lets go past that, also for a body that is no number",
            put.Left(7, new Vector3(0.059f, 0f, 0f), Quaternion.Identity) == null && put.Left(7, new Vector3(0.061f, 0f, 0f), Quaternion.Identity) == WorldPlace.WalkedOff
            && put.Left(7, Vector3.Zero, Yaw(24f)) == null && put.Left(7, Vector3.Zero, Yaw(26f)) == WorldPlace.TurnedAway
            && put.Left(8, Vector3.Zero, Quaternion.Identity) == WorldPlace.ZoneChanged && put.Left(7, new Vector3(float.NaN), Quaternion.Identity) == WorldPlace.WalkedOff
            && put.Left(7, Vector3.Zero, new Quaternion(float.NaN, 0f, 0f, 1f)) == WorldPlace.TurnedAway
            && new WorldPlace(Vector3.Zero, Vector3.UnitY, Vector3.Zero).Left(9, new Vector3(5f), Yaw(90f)) == null);
        t.Check("world holds: only walking off, turning away and another zone end a limb on a thing for good",
            WorldPlace.Final(WorldPlace.WalkedOff) && WorldPlace.Final(WorldPlace.TurnedAway) && WorldPlace.Final(WorldPlace.ZoneChanged)
            && !WorldPlace.Final("out of reach") && !WorldPlace.Final("too far for your foot") && !WorldPlace.Final("busy with an emote") && !WorldPlace.Final(null));

        var worst = 0f;
        foreach (var facing in new[] { Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitX, new Vector3(0.3f, 0.8f, -0.5f), new Vector3(-0.7f, -0.1f, 0.7f) })
        {
            var normal = Vector3.Normalize(facing);
            foreach (var wanted in new[] { Vector3.UnitY, Vector3.UnitZ, normal, -normal, new Vector3(0.6f, 0.2f, 0.4f), Vector3.Zero, new Vector3(float.NaN) })
            {
                var along = WorldPlace.Laid(normal, wanted, Vector3.UnitZ);
                worst = float.IsFinite(along.X + along.Y + along.Z) ? MathF.Max(worst, MathF.Max(MathF.Abs(Vector3.Dot(along, normal)), MathF.Abs(along.Length() - 1f))) : 1f;
            }
        }

        var steep = WorldPlace.Laid(Vector3.UnitY, new Vector3(0.1f, -1f, 0f), Vector3.UnitZ);
        t.Check($"world holds: the way along lies in the surface, of length one, for every wish (off by {worst:E1} at the most); a wish nearly into the floor goes by the front ({steep.Z:F2})",
            worst < 1e-5f && steep.Z > 0.999f);

        var tilted = WorldPlace.Laid(Vector3.Normalize(new Vector3(0.087f, 0f, -0.996f)), Vector3.UnitZ, Vector3.UnitZ);
        var shared = new WorldPlace(Vector3.One, Vector3.UnitY, Vector3.UnitX).StoodAs(put);
        t.Check($"world holds: on a wall 5 degrees off square, with nothing to go by, the way along goes up it ({tilted.Y:F2}); a second limb takes the first one's stand ({shared.Placed}, zone {shared.Zone})",
            tilted.Y > 0.99f && shared is { Placed: true, Zone: 7 } && shared.Stood == put.Stood && shared.Turn == put.Turn && shared.Point == Vector3.One);

        var moved = put.MovedTo(new WorldPlace(new Vector3(0f, 1f, 0.5f), -Vector3.UnitZ, Vector3.Zero));
        t.Check($"world holds: moved onto a wall a place keeps where its body stood and lays its way up the wall ({moved.Along.Y:F2}); asked the same again it is the very same place",
            moved is { Placed: true, Zone: 7 } && moved.Stood == put.Stood && moved.Turn == put.Turn && moved.Along.Y > 0.999f && ReferenceEquals(put.MovedTo(put), put));

        var stood = new Vector3(5f, 0f, 2f);
        var own = new WorldPlace(stood + Vector3.Transform(Vector3.UnitZ, Yaw(90f)), Vector3.UnitY, Vector3.UnitZ).PlacedAt(stood, Yaw(90f), 1).Own();
        t.Check($"world holds: a place in its body's own terms is a metre in front ({own.Point.X:F2}, {own.Point.Y:F2}, {own.Point.Z:F2}), facing up",
            Vector3.Distance(own.Point, Vector3.UnitZ) < 1e-5f && Vector3.Distance(own.Normal, Vector3.UnitY) < 1e-5f);
        t.Check("world holds: a place that is no number, or has no facing of length one, is not taken",
            put.IsFinite && !new WorldPlace(new Vector3(float.NaN), Vector3.UnitY, Vector3.Zero).IsFinite && !new WorldPlace(Vector3.Zero, Vector3.Zero, Vector3.Zero).IsFinite
            && !new WorldPlace(Vector3.Zero, Vector3.UnitY * 2f, Vector3.Zero).IsFinite);
    }

    private static void FootOnTheFloor(T t)
    {
        using var body = FeetTests.Body(Vector3.Zero, 0f, seated: true);
        var (world, me) = Scene(body);
        var foot = FootActTests.FootOf(me, right: true);
        var target = foot.GripWorld + new Vector3(-0.15f, 0f, 0.05f);
        var (toesWere, ankleWere) = (body.WorldNow("j_asi_e_l"), body.WorldNow("j_asi_d_l"));
        var ask = Thing(world, new WorldPlace(target, Vector3.UnitY, Vector3.Zero));
        foot.Asked = ask;
        world.Frame();
        var began = world.Engine.Began.Any(b => ReferenceEquals(b.Hand, foot)) && world.Engine.Began.TrueForAll(b => !LinkEngine.ForPairs(b.Hand, b.Act));
        Hold(world, ask, 90);

        var (down, toes) = FootActTests.Lies(body, foot);
        var place = LinkEngine.OnThing(foot);
        var off = Vector3.Distance(foot.ShownGripWorld, target);
        var flat = Vector3.Normalize(toes with { Y = 0f });
        var still = MathF.Max(Vector3.Distance(body.WorldNow("j_asi_e_l"), toesWere), Vector3.Distance(body.WorldNow("j_asi_d_l"), ankleWere));
        t.Check($"world holds: a seated foot put 15 cm out and 5 cm forward on the floor stands there ({off * 100f:F1} cm off), sole down ({-down.Y:F2}), toes forward as they were ({flat.Z:F2}), the other foot unmoved ({still * 1000f:F2} mm)",
            foot.Act is { Phase: ActPhase.Held } && place is { Placed: true } && off < 0.015f && -down.Y > 0.95f && place.Along.Z > 0.9f
            && Vector3.Dot(flat, place.Along) > 0.9f && foot.ToeSign == 1 && still < 0.0005f && LinkEngine.AtThing(foot));
        t.Check("world holds: it began as the user's own hold on the world, which pairs hear of as a limb on a thing, never as a hold on a body; the log says so",
            began && LinkEngine.ThingForPairs(foot) != null && world.Notes.Any(n => n.Contains("takes hold of the world")));

        foot.Asked = null;
        world.Run(200);
        t.Check("world holds: let go, the foot comes back and all is as it was", foot.Act == null && foot.Ended == "let go" && body.PoseIsUntouched(out _));
    }

    private static void HandOnATable(T t)
    {
        using var body = FeetTests.Body(Vector3.Zero, 0f);
        var (world, me) = Scene(body);
        var hand = StrokeTests.HandOf(me, right: true);
        var table = new Vector3(hand.ShoulderWorld.X - 0.04f, 0.95f, 0.28f);
        var ask = Thing(world, new WorldPlace(table, Vector3.UnitY, Vector3.Zero));
        hand.Asked = ask;
        Hold(world, ask, 90);

        var palm = new HandBody(body, "r");
        var gap = Vector3.Distance(hand.ShownGripWorld, table + Vector3.UnitY * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift));
        // The thumb's root lies in the palm, as the checks on skin have it (BustKit): every other piece counts.
        var lowest = palm.Fingers.Where(f => f.Name != "oya0").MinBy(f => MathF.Min(f.From.Y, f.To.Y) - f.Radius);
        var below = MathF.Min(lowest.From.Y, lowest.To.Y) - lowest.Radius - table.Y;
        var along = LinkEngine.OnThing(hand)?.Along ?? Vector3.Zero;
        var fingers = Vector3.Normalize((body.WorldNow("j_naka_a_r") - body.WorldNow("j_te_r")) with { Y = 0f });
        t.Check($"world holds: a hand on a table in front holds it ({gap * 100f:F1} cm off), palm flat ({MathF.Abs(palm.PalmNormal.Y):F2}), no finger in it ({below * 100f:F1} cm, the lowest {lowest.Name}), fingers straight and along ({Vector3.Dot(fingers, along):F2}), the elbow on its own side",
            hand.Act is { Phase: ActPhase.Held } && gap < 0.02f && MathF.Abs(palm.PalmNormal.Y) > 0.9f && below > -0.005f && hand.FingerAsked <= 0.01f
            && Vector3.Dot(fingers, along) > 0.7f && body.WorldNow("j_ude_b_r").X < -0.05f);

        hand.Asked = null;
        world.Run(200);
        var far = hand.ShoulderWorld + Vector3.Normalize(new Vector3(-0.05f, -0.45f, 0.75f)) * hand.ReachWorld * 1.12f;
        var further = Thing(world, new WorldPlace(far, Vector3.UnitY, Vector3.Zero));
        hand.Asked = further;
        Hold(world, further, 120);
        var reached = Vector3.Distance(hand.ShownGripWorld, far + Vector3.UnitY * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift));
        t.Check($"world holds: a table 12% past the arm is had by leaning over, as for a body ({me.Lean.Length() / DeformMath.RadiansPerDegree:F0} degrees, {reached * 100f:F1} cm off)",
            hand.Act is { Phase: ActPhase.Held } && me.Lean.Length() > 3f * DeformMath.RadiansPerDegree && reached < 0.03f);
    }

    private static void LettingGo(T t)
    {
        foreach (var (what, move, want) in new (string, Action<FakeCharacter, World>, string?)[]
                 {
                     ("walks 5 cm", (b, _) => b.Place(new Vector3(0.05f, 0f, 0f), 0f, 1f), null),
                     ("walks 7 cm", (b, _) => b.Place(new Vector3(0.07f, 0f, 0f), 0f, 1f), WorldPlace.WalkedOff),
                     ("turns 20 degrees", (b, _) => b.Place(Vector3.Zero, 20f, 1f), null),
                     ("turns 30 degrees", (b, _) => b.Place(Vector3.Zero, 30f, 1f), WorldPlace.TurnedAway),
                     ("goes to another zone", (_, w) => w.Engine.Zone = 5, WorldPlace.ZoneChanged),
                 })
        {
            using var body = FeetTests.Body(Vector3.Zero, 0f, seated: true);
            var (world, me) = Scene(body);
            var foot = FootActTests.FootOf(me, right: true);
            var ask = Thing(world, new WorldPlace(foot.GripWorld + new Vector3(0f, 0f, 0.05f), Vector3.UnitY, Vector3.Zero));
            foot.Asked = ask;
            Hold(world, ask, 60);
            var kept = LinkEngine.OnThing(foot)!;
            move(body, world);
            Hold(world, ask, 10);
            if (want == null)
            {
                t.Check($"world holds: a foot on the floor stays while its body {what}", foot.Act is { Phase: ActPhase.Held } act && act.Serial == ask.Serial && LinkEngine.GoneForGood(foot, ask.Serial) == null);
                continue;
            }

            var gone = LinkEngine.GoneForGood(foot, ask.Serial);
            var again = Thing(world, kept);
            foot.Asked = again;
            Hold(world, again, 90);
            t.Check($"world holds: a foot on the floor lets go when its body {what} ({gone}) and is not taken again ({foot.Refused})",
                gone == want && foot.Ended == want && LinkEngine.GoneForGood(foot, again.Serial) == want && foot.ActSerial != again.Serial && foot.Act == null);
        }

        using var drawn = FeetTests.Body(Vector3.Zero, 0f, seated: true);
        var (w2, m2) = Scene(drawn);
        var f2 = FootActTests.FootOf(m2, right: true);
        var first = Thing(w2, new WorldPlace(f2.GripWorld + new Vector3(0f, 0f, 0.05f), Vector3.UnitY, Vector3.Zero));
        f2.Asked = first;
        Hold(w2, first, 60);
        var place = LinkEngine.OnThing(f2)!;
        w2.Away.Add(drawn);
        Hold(w2, first, 10);
        w2.Away.Remove(drawn);
        var back = Thing(w2, place);
        f2.Asked = back;
        Hold(w2, back, 60);
        t.Check($"world holds: not drawn for a moment, as in a redraw, the foot goes ({f2.Ended}), nothing says it is over, and the same place is taken again",
            LinkEngine.GoneForGood(f2, first.Serial) == null && f2.Act is { Phase: ActPhase.Held } act2 && act2.Serial == back.Serial);
    }

    private static void WaitsAndComesBack(T t)
    {
        using var body = FeetTests.Body(Vector3.Zero, 0f, seated: true);
        var (world, me) = Scene(body);
        var foot = FootActTests.FootOf(me, right: true);
        var target = foot.GripWorld + new Vector3(0f, 0f, 0.05f);
        var ask = Thing(world, new WorldPlace(target, Vector3.UnitY, Vector3.Zero));
        foot.Asked = ask;
        Hold(world, ask, 60);
        var kept = LinkEngine.OnThing(foot)!;

        void Raise(float by)
        {
            foreach (var partial in body.Partials)
                foreach (var bone in partial.Bones)
                    if (bone.Name != "n_root")
                        bone.Pos.Y += by;
            body.ResetPose();
        }

        // As the mouse keeps it: asked every frame, and once the engine has let it go and it is back, asked again with a new serial.
        void Keep(int frames)
        {
            for (var k = 0; k < frames; k++)
            {
                if (foot.Act == null && foot.ActSerial == ask.Serial)
                    foot.Asked = ask = Thing(world, kept);
                ask.Quiet = 0f;
                world.Frame();
            }
        }

        Raise(0.6f);
        Keep(150);
        var waits = foot.Act == null && foot.Ended == "too far for your foot" && foot.Refused == "too far for your foot" && LinkEngine.GoneForGood(foot, ask.Serial) == null;
        Raise(-0.6f);
        Keep(150);
        var off = Vector3.Distance(foot.ShownGripWorld, target);
        t.Check($"world holds: raised out of reach where it stands, the foot lets go and waits ({foot.Ended}); brought back, it is on its place again ({off * 100f:F1} cm off)",
            waits && foot.Act is { Phase: ActPhase.Held } && off < 0.015f);
    }

    /// <summary> Two feet put down at different moments go by where the body stood for the first: walking off lets both go in the same frame. </summary>
    private static void BothGoTogether(T t)
    {
        using var body = FeetTests.Body(Vector3.Zero, 0f, seated: true);
        var (world, me) = Scene(body);
        var (right, left) = (FootActTests.FootOf(me, right: true), FootActTests.FootOf(me, right: false));
        var one = Thing(world, new WorldPlace(right.GripWorld + new Vector3(0f, 0f, 0.05f), Vector3.UnitY, Vector3.Zero));
        right.Asked = one;
        Hold(world, one, 60);
        body.Place(new Vector3(0.04f, 0f, 0f), 0f, 1f);
        var two = Thing(world, new WorldPlace(left.GripWorld + new Vector3(0f, 0f, 0.05f), Vector3.UnitY, Vector3.Zero));
        left.Asked = two;
        var (endedRight, endedLeft, frame) = (-1, -1, 0);
        for (frame = 0; frame < 120; frame++)
        {
            (one.Quiet, two.Quiet) = (0f, 0f);
            if (frame == 60)
                body.Place(new Vector3(0.07f, 0f, 0f), 0f, 1f);
            world.Frame();
            if (endedRight < 0 && right.Ended == WorldPlace.WalkedOff)
                endedRight = frame;
            if (endedLeft < 0 && left.Ended == WorldPlace.WalkedOff)
                endedLeft = frame;
        }

        t.Check($"world holds: the second foot put down 4 cm on takes the first one's stand, and 3 cm more lets both go together (frames {endedRight} and {endedLeft})",
            endedRight >= 60 && endedRight == endedLeft);
    }
}
