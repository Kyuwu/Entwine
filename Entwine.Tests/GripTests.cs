using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A holding hand in the engine: its fingers on a chest, guessed and measured, and round a limb. </summary>
internal static class GripTests
{
    private const float Degree = MathF.PI / 180f;
    private static int serial;

    public static void Run(T t)
    {
        AHoldOnAChest(t);
    }

    private static (World World, Member A, Member B) Facing(FakeCharacter one, FakeCharacter two)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        world.Engine.AllowActs = true;
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        return (world, a, b);
    }

    private static ActAsk Ask(Member target, string place, ActKind kind)
        => new() { Serial = ++serial + 5000, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = 0.6f };

    private static readonly string[] FingerBones = ["j_hito_a_r", "j_hito_b_r", "iv_hito_c_r", "j_naka_a_r", "j_naka_b_r", "iv_naka_c_r", "j_kusu_a_r", "j_kusu_b_r", "j_ko_a_r", "j_ko_b_r"];

    /// <summary> How far above a held place's skin a point in the world is: the ball the place is the cap of, and the body it stands out of. </summary>
    private static float Above(HandState hand, Vector3 point)
    {
        var act = hand.Act!;
        var spot = act.Spot;
        var above = Vector3.Dot(point - act.Point, act.Normal);
        if (spot.Round <= 0f)
            return above;

        var ball = Vector3.Distance(point, act.Point - act.Normal * spot.Round) - spot.Round;
        return spot.Rise > 0f ? MathF.Min(ball, above + spot.Rise) : ball;
    }

    /// <summary> Holds a place for two seconds and says how the right hand's fingers lie on it. </summary>
    private static (float Least, float Furthest, float Bent, HandState Hand) Hold(World world, Member a, Member b, FakeCharacter one, string place, int frames = 120)
    {
        var hand = a.Hands[0];
        var ask = Ask(b, place, ActKind.Hold);
        hand.Asked = ask;
        for (var frame = 0; frame < frames; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var (least, furthest) = (float.MaxValue, 0f);
        if (hand.Act == null)
            return (least, furthest, 0f, hand);

        foreach (var bone in FingerBones)
        {
            if (bone.Contains("_a_", StringComparison.Ordinal))
                continue;

            var above = Above(hand, one.WorldNow(bone));
            least = MathF.Min(least, above);
            furthest = MathF.Max(furthest, above);
        }

        Vector3 Part(string from, string to, bool rest) => rest
            ? Vector3.Normalize(one.Rest(to).Pos - one.Rest(from).Pos)
            : Vector3.Normalize(one.WorldNow(to) - one.WorldNow(from));
        var now = MathF.Acos(Math.Clamp(Vector3.Dot(Part("j_te_r", "j_hito_a_r", false), Part("j_hito_a_r", "j_hito_b_r", false)), -1f, 1f));
        var atRest = MathF.Acos(Math.Clamp(Vector3.Dot(Part("j_te_r", "j_hito_a_r", true), Part("j_hito_a_r", "j_hito_b_r", true)), -1f, 1f));
        return (least, furthest, (now - atRest) / Degree, hand);
    }

    private static void AHoldOnAChest(T t)
    {
        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f))
        {
            var (world, a, b) = Facing(one, two);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Chest, Allow.Grab, true);
            world.Run(1);
            var (least, furthest, bent, hand) = Hold(world, a, b, one, "Left side of the chest");
            t.Check($"hold: on a chest nobody measured the fingers close round it all the same (index knuckle {bent:F0} degrees more than at rest), none of them in it ({least * 1000f:F1} mm above at the least) and none left standing off it ({furthest * 100f:F1} cm at the most)",
                hand.Act is { Phase: ActPhase.Held } && bent > 5f && least > -0.002f && furthest < 0.03f);
        }

        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.50f), 180f))
        {
            var (world, a, b) = Facing(one, two);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Chest, Allow.Grab, true);
            world.Run(1);
            var place = b.Spots.First(s => s.Setup.Name == "Left side of the chest");
            var surface = new BodySurface();
            surface.Set(place.Setup, new PlaceMeasure(0.11f, Vector3.Zero, 0.085f, 0.055f, string.Empty, 0f, 500, 0));
            b.Surface = surface;
            world.Run(120);
            var (least, furthest, bent, hand) = Hold(world, a, b, one, "Left side of the chest");
            var gap = hand.Act == null ? 1f : Vector3.Distance(hand.ShownGripWorld, hand.Act.Point + hand.Act.Normal * (HandShape.HalfThickness * hand.PalmLength));
            t.Check($"hold: on a measured chest the palm is on the skin where it was measured to be ({gap * 100f:F1} cm off), 11 cm out from the bone",
                hand.Act is { Phase: ActPhase.Held } && gap < 0.03f && MathF.Abs(Vector3.Dot(place.WorldPos - place.AnchorWorld, place.WorldOut) - 0.11f) < 0.002f);
            t.Check($"hold: the fingers go round it (index knuckle {bent:F0} degrees more than at rest), none of them in it ({least * 1000f:F1} mm above at the least) and none left standing off it ({furthest * 100f:F1} cm at the most)",
                bent > 5f && least > -0.002f && furthest < 0.03f);

            var before = FingerBones.Select(bone => one.WorldNow(bone)).ToArray();
            var moved = 0f;
            var ask = hand.Asked!;
            for (var frame = 0; frame < 60; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
                for (var k = 0; k < FingerBones.Length; k++)
                {
                    var now = one.WorldNow(FingerBones[k]);
                    moved = MathF.Max(moved, Vector3.Distance(now, before[k]));
                    before[k] = now;
                }
            }

            t.Check($"hold: held still, the fingers keep still ({moved * 1000f:F2} mm in a frame at the most)", moved < 0.0005f);

            var palm = Vector3.Normalize(-hand.Act!.Normal);
            Vector3 Flat(Vector3 v) => v - palm * Vector3.Dot(v, palm);
            var wrist = one.WorldNow("j_te_r");
            var thumbWay = Flat(one.WorldNow("j_oya_b_r") - wrist);
            var fingerWay = Flat(one.WorldNow("j_naka_b_r") - wrist);
            var apart = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(thumbWay), Vector3.Normalize(fingerWay)), -1f, 1f)) / Degree;
            var thumbAbove = Above(hand, one.WorldNow("j_oya_b_r"));
            t.Check($"hold: the thumb lies on the skin too ({thumbAbove * 1000f:F1} mm above it), {apart:F0} degrees apart from the fingers seen on the palm",
                thumbAbove > -0.002f && thumbAbove < 0.03f && apart > 30f);
        }

        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f))
        {
            var (world, a, b) = Facing(one, two);
            PartTemplates.SetAllow(b.Setup, PartTemplates.UpperArms, Allow.Grab, true);
            world.Run(1);
            var hand = a.Hands[0];
            var ask = Ask(b, "Left upper arm", ActKind.Hold);
            hand.Asked = ask;
            for (var frame = 0; frame < 120; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
            }

            var act = hand.Act;
            var (least, closed) = (float.MaxValue, 0f);
            if (act is { Phase: ActPhase.Held })
            {
                var spot = act.Spot;
                var axis = Vector3.Normalize(spot.LineWorld - act.Normal * Vector3.Dot(spot.LineWorld, act.Normal));
                var radius = Math.Clamp(Vector3.Dot(spot.WorldPos - spot.AnchorWorld, spot.WorldOut), 0.02f, 0.2f);
                var middle = act.Point - act.Normal * radius;
                foreach (var bone in FingerBones)
                {
                    if (bone.Contains("_a_", StringComparison.Ordinal))
                        continue;

                    var from = one.WorldNow(bone) - middle;
                    least = MathF.Min(least, (from - axis * Vector3.Dot(from, axis)).Length() - radius);
                }

                Vector3 Part(string from, string to) => Vector3.Normalize(one.WorldNow(to) - one.WorldNow(from));
                var rest = Vector3.Normalize(one.Rest("j_hito_b_r").Pos - one.Rest("j_hito_a_r").Pos);
                var restBefore = Vector3.Normalize(one.Rest("j_hito_a_r").Pos - one.Rest("j_te_r").Pos);
                closed = (MathF.Acos(Math.Clamp(Vector3.Dot(Part("j_te_r", "j_hito_a_r"), Part("j_hito_a_r", "j_hito_b_r")), -1f, 1f))
                    - MathF.Acos(Math.Clamp(Vector3.Dot(restBefore, rest), -1f, 1f))) / Degree;
            }

            t.Check($"hold: round an upper arm the fingers close (index knuckle {closed:F0} degrees more than at rest) and none of them is in it ({least * 1000f:F1} mm above at the least)",
                act is { Phase: ActPhase.Held } && closed > 10f && least > -0.002f);
        }
    }
}
