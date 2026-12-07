using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The feet: a place on the top of each foot, left and right, for resting, petting and holding like the other places.
/// Feet are near the floor, so what reaches them, standing or seated, is checked as well as how a hand lies on them.
/// </summary>
internal static class FeetTests
{
    private static int serial = 80000;

    public static void Run(T t)
    {
        ThePlaces(t);
        StandingAndSeated(t);
        BothFeet(t);
        OldSetups(t);
    }

    /// <summary>
    /// Legs from the hips down to the toes, as the game's skeleton has them: thigh, knee, calf, the foot at the ankle and
    /// the toes at the ball of the foot. <paramref name="seated"/>: thighs forward, shins down to the floor, as on a chair.
    /// </summary>
    internal static void Legs(FakePartial main, bool seated)
    {
        var hips = main.IndexOf("j_kosi");
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            var x = sign * 0.10f;
            main.Add($"j_asi_a_{side}", hips, sign * 0.09f, 0.86f, 0f);
            var thigh = main.Bones.Count - 1;
            if (seated)
            {
                main.Add($"j_asi_b_{side}", thigh, x, 0.88f, 0.40f);
                main.Add($"j_asi_c_{side}", main.Bones.Count - 1, x, 0.86f, 0.40f);
                main.Add($"j_asi_d_{side}", main.Bones.Count - 1, x, 0.48f, 0.42f);
                main.Add($"j_asi_e_{side}", main.Bones.Count - 1, x, 0.41f, 0.52f);
            }
            else
            {
                main.Add($"j_asi_b_{side}", thigh, x, 0.48f, 0.01f);
                main.Add($"j_asi_c_{side}", main.Bones.Count - 1, x, 0.46f, 0.0f);
                main.Add($"j_asi_d_{side}", main.Bones.Count - 1, x, 0.08f, -0.01f);
                main.Add($"j_asi_e_{side}", main.Bones.Count - 1, x, 0.01f, 0.08f);
            }
        }
    }

    /// <summary>
    /// A body whose feet are touched. Seated: on a chair, everything lowered by <paramref name="drop"/>, thighs forward and
    /// the feet on the floor in front of it.
    /// </summary>
    internal static FakeCharacter Body(Vector3 position, float yaw, bool seated = false, float drop = 0.40f)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0)
            .Add("j_kubi", 3, 0, 1.30f, 0)
            .Add("j_kao", 4, 0, 1.40f, 0);
        FakeCharacter.AddArms(main);
        Legs(main, seated);
        var body = new FakeCharacter(position, yaw, 1f, main, FakeCharacter.Face(main), FakeCharacter.Hair(main));
        if (seated)
        {
            // Everything lowered as far as the seat is below the hips; the feet stay on the floor.
            foreach (var partial in body.Partials)
            {
                foreach (var bone in partial.Bones)
                {
                    if (bone.Name != "n_root" && bone.Name is not ("j_asi_d_l" or "j_asi_d_r" or "j_asi_e_l" or "j_asi_e_r"))
                        bone.Pos.Y -= drop;
                }
            }

            foreach (var side in new[] { "l", "r" })
            {
                body.Rest($"j_asi_d_{side}").Pos.Y = 0.08f;
                body.Rest($"j_asi_e_{side}").Pos.Y = 0.01f;
            }

            body.ResetPose();
        }

        return body;
    }

    private static (World World, Member Actor, Member Target) Scene(FakeCharacter actor, FakeCharacter target)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var a = world.Add(actor, "Actor");
        var b = world.Add(target, "Target", CharacterSetup.CreateOpen("Target"));
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        a.Setup.Sockets = [];
        a.Setup.Plugs = [];
        b.Setup.Sockets = [];
        b.Setup.Plugs = [];
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        world.Run(2);
        return (world, a, b);
    }

    private static ActAsk Ask(Member target, string place, ActKind kind, Vector2 on = default)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = 0.25f, On = on };

    private static void ThePlaces(T t)
    {
        var template = PartTemplates.Find(PartTemplates.Feet);
        var spots = PartTemplates.NewSpots(PartTemplates.Feet);
        t.Check("feet: a ready-made place for everyone, not for adults, a foot on either side that can be moved like the others",
            template is { Kind: PartKind.Spot, Adult: false, Rests: true, Movable: true } && spots.Count == 2
            && spots[0] is { Name: "Left foot", Bone: "j_asi_d_l", Toward: "j_asi_e_l" } && spots[1] is { Name: "Right foot", Bone: "j_asi_d_r", Toward: "j_asi_e_r" });

        var open = CharacterSetup.CreateOpen("New");
        t.Check("feet: a new character's setup has both feet on for resting, holding and petting, as every other place",
            open.Spots!.Count(s => s.Template == PartTemplates.Feet) == 2 && open.Spots!.Where(s => s.Template == PartTemplates.Feet).All(s => s.Enabled && s.Grab && s.Pet));

        using var target = Body(new Vector3(0f, 0f, 0.5f), 180f);
        using var actor = StrokeTests.Actor(Vector3.Zero, 0f);
        var (world, _, b) = Scene(actor, target);
        var left = b.Spots.First(s => s.Setup.Name == "Left foot");
        var ankle = target.WorldNow("j_asi_d_l");
        var toes = target.WorldNow("j_asi_e_l");
        var along = Vector3.Normalize(toes - ankle);
        var above = Vector3.Dot(left.WorldPos - Vector3.Lerp(ankle, toes, 0.45f), left.WorldOut);
        t.Check($"feet: the place is on the top of the foot, between the ankle and the toes, {above * 100f:F1} cm above its bones, facing up",
            left.Found && MathF.Abs(above - 0.035f) < 0.003f && left.WorldOut.Y > 0.7f && MathF.Abs(Vector3.Dot(left.WorldOut, along)) < 0.05f
            && Vector3.Dot(left.LineWorld, along) > 0.99f);
    }

    private static void StandingAndSeated(T t)
    {
        // Standing in front of somebody standing: the feet are far below the shoulders, and out of reach.
        {
            using var target = Body(new Vector3(0f, 0f, 0.45f), 180f);
            using var actor = StrokeTests.Actor(Vector3.Zero, 0f);
            var (world, a, b) = Scene(actor, target);
            var hand = StrokeTests.HandOf(a, true);
            hand.Asked = Ask(b, "Left foot", ActKind.Tap);
            world.Run(30);
            t.Check("feet: standing, the feet of somebody standing are out of reach: nothing begins, nothing moves, the log says why",
                hand.Act == null && actor.PoseIsUntouched(out _) && world.Notes.Any(n => n.Contains("\"Left foot\" (out of reach)")));
        }

        // Sitting on the ground at the feet of somebody standing, and of somebody seated: a pet lands on the top of the foot, and a hold holds it.
        foreach (var (what, seated, drop, at) in new[]
                 {
                     ("sitting on the ground at the feet of somebody standing", false, 0.62f, 0.42f),
                     ("sitting on the ground at the feet of somebody seated on a chair", true, 0.62f, 0.75f),
                 })
        {
            using var target = Body(new Vector3(0f, 0f, at), 180f, seated);
            using var actor = StrokeTests.Actor(Vector3.Zero, 0f, drop);
            var (world, a, b) = Scene(actor, target);
            var hand = StrokeTests.HandOf(a, false);
            var foot = b.Spots.First(s => s.Setup.Name == "Right foot");
            hand.Asked = Ask(b, "Right foot", ActKind.Tap);
            var (landed, worstGap, strokes) = (false, 0f, 0);
            for (var frame = 0; frame < 240 && (frame == 0 || hand.Act != null); frame++)
            {
                world.Frame();
                landed |= world.Engine.Landed.Count > 0;
                if (hand.Act is not { Phase: ActPhase.Stroke })
                    continue;

                // The palm's middle further out by as much as it tilts off the foot (HandShape.OnSkin), its lowest part on it.
                strokes++;
                worstGap = MathF.Max(worstGap, Vector3.Distance(hand.ShownGripWorld, hand.Act.Point + hand.Act.Normal * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift)));
            }

            var lowest = actor.WorldNow("j_te_l").Y;
            t.Check($"feet: {what}, a pet lands and strokes along the top of the foot, the palm on it ({worstGap * 100f:F1} cm off at the most, {strokes} frames)",
                landed && strokes > 30 && worstGap < 0.03f);

            var ask = Ask(b, "Right foot", ActKind.Hold);
            hand.Asked = ask;
            for (var frame = 0; frame < 60; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
            }

            // Where the palm does not lie flat on it (the wrist kept as a wrist goes: HandShape.OnSkin), the middle of the
            // palm is that much further out, its lowest part on the foot.
            var gap = Vector3.Distance(hand.ShownGripWorld, foot.WorldPos + foot.WorldOut * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift));
            var palm = new HandBody(actor, "l");
            var below = palm.Fingers.Min(f => MathF.Min(f.From.Y, f.To.Y)) - palm.Fingers.First().Radius;
            t.Check($"feet: {what}, a hold holds the foot ({gap * 100f:F1} cm from the place, the palm's middle {hand.LieLift * 100f:F1} cm further out where it tilts), and no finger goes through the floor ({below * 100f:F1} cm above it at the lowest)",
                hand.Act is { Phase: ActPhase.Held } && gap < 0.03f && hand.LieLift < 0.04f && below > -0.005f && b.GrabbedLevel > 0.3f);
            hand.Asked = null;
            world.Run(200);
            t.Check($"feet: {what}, afterwards all is as it was", hand.Act == null && actor.PoseIsUntouched(out _) && target.PoseIsUntouched(out _));
        }

        // The top of a foot faces up, so it is never "on the far side", from in front or behind.
        {
            using var target = Body(new Vector3(0f, 0f, -0.36f), 180f);
            using var actor = StrokeTests.Actor(Vector3.Zero, 180f, 0.62f);
            var (world, a, b) = Scene(actor, target);
            var hand = StrokeTests.HandOf(a, true);
            hand.Asked = Ask(b, "Right foot", ActKind.Tap);
            world.Run(30);
            t.Check("feet: from behind, at the heels, a foot is still to be had: never on the far side", (hand.Act != null || world.Engine.Landed.Count > 0) && !world.Notes.Any(n => n.Contains("far side")));
        }
    }

    private static void BothFeet(T t)
    {
        // The two feet are each other's twin: the both-hands key sends a hand to each, as for the other places of two sides.
        using var target = Body(new Vector3(0f, 0f, 0.42f), 180f);
        using var actor = StrokeTests.Actor(Vector3.Zero, 0f, 0.62f);
        var (world, a, b) = Scene(actor, target);
        var map = new SkinMap();
        world.Engine.BuildSkin(a, b, hold: false, map);
        var left = map.IndexOf(b.Spots.First(s => s.Setup.Name == "Left foot"));
        var twin = map.Twin(left);
        t.Check("feet: the left foot's twin is the right foot", left >= 0 && twin >= 0 && map.Nodes[twin].Spot.Setup.Name == "Right foot");

        var (right, leftHand) = (StrokeTests.HandOf(a, true), StrokeTests.HandOf(a, false));
        right.Asked = Ask(b, "Left foot", ActKind.Tap);
        leftHand.Asked = Ask(b, "Right foot", ActKind.Tap);
        var both = 0;
        for (var frame = 0; frame < 240; frame++)
        {
            world.Frame();
            if (right.Act is { Phase: ActPhase.Stroke } && leftHand.Act is { Phase: ActPhase.Stroke })
                both++;
        }

        t.Check($"feet: both hands pet both feet at once ({both} frames together)", both > 20);
    }

    private static void OldSetups(T t)
    {
        // A setup saved before feet were a place has none: as with every place added before, it is there to tick.
        var old = CharacterSetup.CreateDefault("Old");
        PartTemplates.SetAllow(old, PartTemplates.Shoulders, Allow.Pet, true);
        old.Sanitize();
        t.Check("feet: a setup from before has no feet until they are ticked, and ticking makes both", !PartTemplates.IsOffered(old, PartTemplates.Feet)
            && Tick(old) && old.Spots!.Count(s => s.Template == PartTemplates.Feet) == 2);

        // A plugin from before feet reads them as a place it does not know but finds by its bones, for everyday touches only.
        var setup = CharacterSetup.CreateOpen("Someone");
        setup.Sanitize();
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: false), out var sent, out _);
        t.Check("feet: they go to pairs also with adult content off", ok && (sent.Spots ?? []).Count(s => s.Template == PartTemplates.Feet) == 2);
    }

    /// <summary> "hands FOLDER WORD": a hand holding a foot, and one stroking it, from somebody sitting on the ground in front, as hands-feet-NAME-WORD.png. </summary>
    public static void Draw(string folder, string word)
    {
        foreach (var (name, kind) in new[] { ("hold", ActKind.Hold), ("pet", ActKind.Tap) })
        {
            using var target = Body(new Vector3(0f, 0f, 0.42f), 180f);
            using var actor = StrokeTests.Actor(Vector3.Zero, 0f, 0.62f);
            var (world, a, b) = Scene(actor, target);
            var hand = StrokeTests.HandOf(a, false);
            var ask = Ask(b, "Right foot", kind);
            hand.Asked = ask;
            for (var frame = 0; frame < 120; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
                if (kind == ActKind.Tap && hand.Act is { Phase: ActPhase.Stroke } stroking && stroking.Time > stroking.StrokeFor * 0.5f)
                    break;
            }

            // The foot as round pieces: from the ankle to the toes, about as thick as a foot is high, resting on the floor.
            var (ankle, toes) = (target.WorldNow("j_asi_d_r"), target.WorldNow("j_asi_e_r"));
            var solids = new System.Collections.Generic.List<HandPicture.Solid>
            {
                new(ankle + new Vector3(0f, 0.005f, 0f), toes + new Vector3(0f, 0.02f, 0f), 0.04f, 0.025f),
                new(new Vector3(ankle.X, ankle.Y + 0.1f, ankle.Z + 0.01f), ankle, 0.04f, 0.04f),
            };
            var hands = new System.Collections.Generic.List<HandBody> { new(actor, "l") };
            var up = Vector3.UnitY;
            var along = Vector3.Normalize(new Vector3(toes.X - ankle.X, 0f, toes.Z - ankle.Z));
            var across = Vector3.Normalize(Vector3.Cross(along, up));
            HandPicture.View[] views =
            [
                new(across, up, "SIDE"),
                new(-up, -along, "FROM ABOVE"),
                new(-along, up, "FROM THE TOES"),
                new(Vector3.Normalize(hands[0].Wrist - hands[0].Elbow), up, "FROM THE ARM"),
            ];
            var lowest = hands[0].Fingers.Min(f => MathF.Min(f.From.Y, f.To.Y) - f.Radius);
            var path = System.IO.Path.Combine(folder, $"hands-feet-{name}-{word}.png");
            HandPicture.Save(path, hands, FormattableString.Invariant($"{name} on a foot, sitting on the ground in front: lowest finger {lowest * 100f:F1} cm above the floor"), 320, views, solids);
            Console.WriteLine(path);
        }
    }

    private static bool Tick(CharacterSetup setup)
    {
        PartTemplates.SetAllow(setup, PartTemplates.Feet, Allow.Pet, true);
        return PartTemplates.Allows(setup, PartTemplates.Feet, Allow.Pet);
    }
}
