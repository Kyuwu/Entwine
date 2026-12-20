using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.BustKit;

namespace Entwine.Tests;

/// <summary> The shape of a hand's fingers, read off the bones: how far each joint is bent from the skeleton's own pose at rest. </summary>
internal static class FingerShapeTests
{
    private const float Deg = 180f / MathF.PI;
    private const int Right = 0;

    /// <summary> Finger order as the engine has it: thumb, index, middle, ring, little. </summary>
    private static readonly string[] Stems = ["oya", "hito", "naka", "kusu", "ko"];

    /// <summary> What the checks allow: a joint off its share of the shape, in degrees or as a share of the grip. </summary>
    public const float UnevenMost = 4f, UnevenShare = 0.1f, SidewaysMost = 5f, TwistMost = 5f, TurnMost = 10f;

    /// <summary> Round a shaft each finger closes until it is on it: how far their grips may be apart, as a share of the shape. </summary>
    public const float ShaftApart = 0.4f;

    /// <summary> One hand's fingers as they are shown. </summary>
    internal sealed class Shape
    {
        public readonly int[] Joints = new int[5];
        public readonly float[,] Bend = new float[5, 3], Sideways = new float[5, 3], Twist = new float[5, 3];

        /// <summary> How far each finger points sideways from the hand's own line in the pose at rest, in degrees. </summary>
        public readonly float[] Spread = new float[5];

        /// <summary> Each finger's second joint and tip along the line across the palm, toward the index finger, in metres. </summary>
        public readonly float[] MiddleAcross = new float[5], TipAcross = new float[5];

        /// <summary> How much of the hand's grip each finger takes: its length at rest against the longest of the four, and no less than 0.6. </summary>
        public readonly float[] Takes = [1f, 1f, 1f, 1f, 1f];

        /// <summary> Each finger bone's turn against the bone before it. </summary>
        public readonly Quaternion[] Local = Enumerable.Repeat(Quaternion.Identity, 15).ToArray();

        /// <summary> A shape as one finger bends it: round a shaft each finger has its own (HandShape.ShaftBend). </summary>
        private static float[] Own(int finger, ReadOnlySpan<float> profile)
        {
            var own = profile.ToArray();
            for (var k = 0; k < own.Length; k++)
                own[k] *= HandShape.BendOf(profile, finger, k);
            return own;
        }

        /// <summary> How much of a shape a finger shows: the share of it that fits its joints best. </summary>
        public float Grip(int finger, ReadOnlySpan<float> shape)
        {
            ReadOnlySpan<float> profile = Own(finger, shape);
            var (top, bottom) = (0f, 0f);
            for (var k = 0; k < Joints[finger]; k++)
                (top, bottom) = (top + Bend[finger, k] * profile[k], bottom + profile[k] * profile[k]);
            return bottom > 0f ? top / bottom : 0f;
        }

        /// <summary> How far a finger's joints are off one share of the shape: in degrees, and as a share of the grip, at the most. </summary>
        public (float Degrees, float Share) Uneven(int finger, ReadOnlySpan<float> shape)
        {
            var grip = Grip(finger, shape);
            ReadOnlySpan<float> profile = Own(finger, shape);
            var (degrees, share) = (0f, 0f);
            for (var k = 0; k < Joints[finger]; k++)
            {
                degrees = MathF.Max(degrees, MathF.Abs(Bend[finger, k] - grip * profile[k]));
                share = MathF.Max(share, MathF.Abs(Bend[finger, k] / profile[k] - grip));
            }

            return (degrees, share);
        }
    }

    private static bool Has(FakeCharacter body, string name) => body.Partials[0].IndexOf(name) >= 0;

    /// <summary> The angle from one direction to another about a line, in degrees, both taken at a right angle to the line. </summary>
    private static float About(Vector3 from, Vector3 to, Vector3 axis)
    {
        from -= axis * Vector3.Dot(from, axis);
        to -= axis * Vector3.Dot(to, axis);
        if (from.LengthSquared() < 1e-12f || to.LengthSquared() < 1e-12f)
            return 0f;
        return MathF.Atan2(Vector3.Dot(Vector3.Cross(from, to), axis), Vector3.Dot(from, to)) * Deg;
    }

    private static Vector3 Unit(Vector3 v) => v.LengthSquared() > 1e-14f ? Vector3.Normalize(v) : Vector3.Zero;

    /// <summary> Reads one hand's fingers off the bones as they are posed now. </summary>
    internal static Shape Measure(FakeCharacter body, string side)
    {
        var shape = new Shape();
        var wrist = body.Now($"j_te_{side}");
        var carry = Quaternion.Normalize(wrist.Rot * Quaternion.Conjugate(body.Reference($"j_te_{side}").Rot));
        var fingers = Unit(body.Now($"j_naka_a_{side}").Pos - wrist.Pos);
        var over = body.Now($"j_hito_a_{side}").Pos - body.Now($"j_ko_a_{side}").Pos;
        var palm = side == "r" ? Vector3.Cross(over, fingers) : Vector3.Cross(fingers, over);
        palm = Unit(palm - fingers * Vector3.Dot(palm, fingers));
        var across = Unit(over - fingers * Vector3.Dot(over, fingers) - palm * Vector3.Dot(over, palm));

        Span<Vector3> rest = stackalloc Vector3[3];
        Span<Vector3> now = stackalloc Vector3[3];
        Span<float> lengths = stackalloc float[5];
        lengths.Clear();
        for (var finger = 0; finger < 5; finger++)
        {
            var names = new[] { $"j_{Stems[finger]}_a_{side}", $"j_{Stems[finger]}_b_{side}", $"iv_{Stems[finger]}_c_{side}" }.Where(n => Has(body, n)).ToArray();
            var count = shape.Joints[finger] = names.Length;
            if (count < 2)
                continue;

            for (var k = 0; k < count; k++)
            {
                var straight = Quaternion.Normalize(carry * body.Reference(names[k]).Rot);
                var bone = body.Now(names[k]);
                if (k + 1 < count)
                {
                    rest[k] = Unit(Vector3.Transform(body.Reference(names[k + 1]).Pos - body.Reference(names[k]).Pos, carry));
                    now[k] = Unit(body.Now(names[k + 1]).Pos - bone.Pos);
                }
                else
                {
                    rest[k] = rest[k - 1];
                    now[k] = Unit(Vector3.Transform(rest[k], Quaternion.Normalize(bone.Rot * Quaternion.Conjugate(straight))));
                }

                var parent = k == 0 ? wrist : body.Now(names[k - 1]);
                shape.Local[finger * 3 + k] = Quaternion.Normalize(Quaternion.Conjugate(parent.Rot) * bone.Rot);
            }

            var hingeRest = Unit(Vector3.Cross(rest[0], palm));
            var hinge = Unit(Vector3.Cross(now[0], palm));
            if (hinge == Vector3.Zero)
                hinge = hingeRest;
            shape.Spread[finger] = About(fingers, rest[0], palm);
            for (var k = 0; k < count; k++)
            {
                var (before, beforeRest) = k == 0 ? (fingers, fingers) : (now[k - 1], rest[k - 1]);
                shape.Bend[finger, k] = About(before, now[k], hinge) - About(beforeRest, rest[k], hingeRest);
                shape.Sideways[finger, k] = MathF.Asin(Math.Clamp(Vector3.Dot(now[k], across), -1f, 1f)) * Deg;

                var straight = Quaternion.Normalize(carry * body.Reference(names[k]).Rot);
                var carried = Vector3.Transform(hingeRest, Quaternion.Normalize(body.Now(names[k]).Rot * Quaternion.Conjugate(straight)));
                shape.Twist[finger, k] = About(hinge, carried, now[k]);
            }

            var last = body.Now(names[count - 1]).Pos;
            var length = Vector3.Distance(body.Now(names[count - 2]).Pos, last) * (count == 2 ? 1f : 0.8f);
            for (var k = 0; k + 1 < count; k++)
                lengths[finger] += Vector3.Distance(body.Reference(names[k]).Pos, body.Reference(names[k + 1]).Pos);
            lengths[finger] += Vector3.Distance(body.Reference(names[count - 2]).Pos, body.Reference(names[count - 1]).Pos) * (count == 2 ? 1f : 0.8f);
            shape.MiddleAcross[finger] = Vector3.Dot(body.Now(names[1]).Pos - wrist.Pos, across);
            shape.TipAcross[finger] = Vector3.Dot(last + now[count - 1] * length - wrist.Pos, across);
        }

        var longest = MathF.Max(MathF.Max(lengths[1], lengths[2]), MathF.Max(lengths[3], lengths[4]));
        for (var finger = 1; finger < 5 && longest > 0f; finger++)
            shape.Takes[finger] = Math.Clamp(lengths[finger] / longest, 0.6f, 1f);
        return shape;
    }

    /// <summary> One hand through one scene: its shape once it has settled, and the worst of what the checks ask about. </summary>
    internal sealed class Watch
    {
        public readonly float Fps;
        public readonly float[] Profile;
        public Shape? Settled;
        public int Frames;

        /// <summary> A finger's joints off one share of the shape (degrees, and share of the grip, whichever is in bounds counts), and the four fingers' grips apart. </summary>
        public float Uneven, UnevenShare, GripsApart;

        /// <summary> Sideways past what is kept of the spread at rest, and about its own length, in degrees; how far a finger is across its neighbour, in metres (above zero: crossed). </summary>
        public float SidewaysOver = float.MinValue, Twist, Crossed = float.MinValue;

        /// <summary> The biggest turn of one finger joint from one frame to the next, in degrees a sixtieth of a second. </summary>
        public float Turn;

        private Quaternion[]? last;

        public Watch(float fps, float[] profile) => (Fps, Profile) = (fps, profile);

        public void Frame(FakeCharacter body, string side, bool settled)
        {
            var shape = Measure(body, side);
            if (last != null)
            {
                for (var i = 0; i < last.Length; i++)
                    Turn = MathF.Max(Turn, 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(last[i], shape.Local[i])))) * Deg * Fps / 60f);
            }

            last = shape.Local;
            if (!settled)
                return;

            (Settled, Frames) = (shape, Frames + 1);

            var opened = 0f;
            for (var finger = 1; finger < 5; finger++)
                opened = MathF.Max(opened, -shape.Bend[finger, 0]);
            for (var finger = 1; finger < 5; finger++)
                shape.Bend[finger, 0] += opened;

            var (low, high) = (float.MaxValue, float.MinValue);
            for (var finger = 1; finger < 5; finger++)
            {
                var (degrees, share) = shape.Uneven(finger, Profile);
                if (MathF.Min(degrees / UnevenMost, share / FingerShapeTests.UnevenShare) > MathF.Min(Uneven / UnevenMost, UnevenShare / FingerShapeTests.UnevenShare))
                    (Uneven, UnevenShare) = (degrees, share);
                var grip = shape.Grip(finger, Profile) / shape.Takes[finger];
                (low, high) = (MathF.Min(low, grip), MathF.Max(high, grip));
                for (var k = 0; k < shape.Joints[finger]; k++)
                {
                    SidewaysOver = MathF.Max(SidewaysOver, MathF.Abs(shape.Sideways[finger, k]) - HandShape.SpreadKept * MathF.Abs(shape.Spread[finger]));
                    Twist = MathF.Max(Twist, MathF.Abs(shape.Twist[finger, k]));
                }

                if (finger < 4)
                    Crossed = MathF.Max(Crossed, MathF.Max(shape.TipAcross[finger + 1] - shape.TipAcross[finger], shape.MiddleAcross[finger + 1] - shape.MiddleAcross[finger]));
            }

            GripsApart = MathF.Max(GripsApart, high - low);
        }

        public string Summary() => string.Create(CultureInfo.InvariantCulture,
            $"settled {Frames} frames: joints off one shape {Uneven:F1} deg ({UnevenShare:F2} of the grip), grips {GripsApart:F2} apart, sideways {SidewaysOver:F1} deg past the kept spread, about its own length {Twist:F1} deg, nearest neighbours {-Crossed * 1000f:F1} mm apart, a joint turns {Turn:F1} deg in a 60th at the most");
    }

    /// <summary> What the animation does with the fingers of a scene's hands. </summary>
    internal static readonly (string Name, Func<FakeCharacter, FakeCharacter> Dress)[] Hands =
    [
        ("straight", body => body),
        ("messy", FakeCharacter.MessyFingers),
    ];

    /// <summary> A scene: its name, the shape its fingers take a share of, and how it is played (the animation's fingers, frames a second, the watch). </summary>
    internal static readonly (string Name, float[] Profile, Action<Func<FakeCharacter, FakeCharacter>, float, Watch> Play)[] Scenes =
    [
        ("held hands", HandShape.HoldGripDegrees, Held),
        ("a pet", HandShape.FullGrip, Pet),
        ("a hand put on a measured chest", HandShape.FullGrip, Placed),
        ("a hold on a measured chest", HandShape.FullGrip, HoldChest),
        ("a hold round a shaft", HandShape.ShaftGrip, HoldShaft),
        ("a hug", HandShape.FullGrip, Hug),
    ];

    private static void Held(Func<FakeCharacter, FakeCharacter> dress, float fps, Watch watch)
    {
        var scene = FingerSteadyTests.Cases().First(c => c.Kind == "idle side by side").Scene with { Dress = body => dress(body) };
        var since = -1;
        TwistTests.Play(scene, fps, (stage, k, _) =>
        {
            var state = stage.A.Hands.FirstOrDefault(h => h.Holding && h.Partner is { Holding: true });
            if (state == null)
                return;

            var firm = state.Weight >= 0.99f && state.Partner!.Weight >= 0.99f;
            since = firm ? since < 0 ? k : since : -1;
            watch.Frame(stage.One, state.IsRight ? "r" : "l", firm && k - since >= fps);
        });
    }

    private static void Pet(Func<FakeCharacter, FakeCharacter> dress, float fps, Watch watch)
    {
        using var one = dress(FakeCharacter.WithPlug(Vector3.Zero, 0f));
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = TouchDepthTests.Facing(one, two, null, null, fps, 1f, true);
        PartTemplates.SetAllow(b.Setup, PartTemplates.Chest, Allow.Pet, true);
        world.Run(2, 1f / fps);
        var hand = a.Hands[Right];
        hand.Asked = TouchDepthTests.Ask(b, "Left side of the chest", ActKind.Tap);
        for (var k = 0; k < 8f * fps && (hand.Act != null || hand.Asked != null || k < fps); k++)
        {
            world.Frame(1f / fps);
            watch.Frame(one, "r", hand.Act is { Phase: ActPhase.Stroke, Time: > 0.4f });
        }
    }

    private static void Placed(Func<FakeCharacter, FakeCharacter> dress, float fps, Watch watch)
    {
        using var one = dress(FakeCharacter.Busty(Vector3.Zero, 0f, plain: true));
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.50f), 180f);
        var (world, a, _) = TouchDepthTests.Facing(one, two, null, Truth.Rue, fps, 1f, true);
        var setup = a.Setup.Hands![Right];
        a.Setup.PlacedHands = true;
        (setup.PinTo, setup.PinSpot, setup.PinAdult) = ("Two", "Left side of the chest", true);
        var hand = a.Hands[Right];
        for (var k = 0; k < 4f * fps; k++)
        {
            world.Frame(1f / fps);
            watch.Frame(one, "r", hand.Spot != null && hand.Weight >= 0.99f && k >= 2f * fps);
        }

        setup.PinTo = setup.PinSpot = string.Empty;
        for (var k = 0; k < fps; k++)
        {
            world.Frame(1f / fps);
            watch.Frame(one, "r", false);
        }
    }

    private static void HoldChest(Func<FakeCharacter, FakeCharacter> dress, float fps, Watch watch)
    {
        using var one = dress(FakeCharacter.Busty(Vector3.Zero, 0f, plain: true));
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.55f), 180f);
        var (world, a, b) = TouchDepthTests.Facing(one, two, null, Truth.Rue, fps, 1f, true);
        Hold(world, one, a.Hands[Right], TouchDepthTests.Ask(b, "Left side of the chest", ActKind.Hold), fps, watch);
    }

    private static void HoldShaft(Func<FakeCharacter, FakeCharacter> dress, float fps, Watch watch)
    {
        using var owner = StrokeTests.Owner(new Vector3(0f, 0f, 0.40f), 180f);
        using var actor = dress(StrokeTests.Actor(Vector3.Zero, 0f));
        var (world, a, b) = StrokeTests.Scene(actor, owner);
        Hold(world, actor, StrokeTests.HandOf(a, true), StrokeTests.Ask(b, StrokeTests.Shaft(b).Setup.Name, ActKind.Hold), fps, watch);
    }

    /// <summary> A hold for three seconds, settled after one, and let go. </summary>
    private static void Hold(World world, FakeCharacter body, HandState hand, ActAsk ask, float fps, Watch watch)
    {
        hand.Asked = ask;
        var held = 0;
        for (var k = 0; k < 4.5f * fps; k++)
        {
            if (k < 3f * fps)
                ask.Quiet = 0f;
            world.Frame(1f / fps);
            held = hand.Act is { Phase: ActPhase.Held } ? held + 1 : 0;
            watch.Frame(body, "r", held >= fps);
        }
    }

    private static void Hug(Func<FakeCharacter, FakeCharacter> dress, float fps, Watch watch)
    {
        using var one = dress(FakeCharacter.WithPlug(Vector3.Zero, 0f));
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var world = new World { HandsEnabled = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hugs = b.Setup.Hugs = true;
        var full = 0;
        for (var k = 0; k < 5f * fps; k++)
        {
            world.Frame(1f / fps);
            full = a.HugWeight > 0.99f ? full + 1 : 0;
            watch.Frame(one, "r", full >= fps);
        }
    }

    /// <summary> "fingershape [word] [fps=..]" on the command line: every scene's settled fingers joint by joint, and the worst of what the checks ask about. </summary>
    public static void Probe(string? word, float fps)
    {
        foreach (var (name, profile, play) in Scenes)
        {
            if (word != null && !name.Contains(word, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var (hands, dress) in Hands)
            {
                var watch = new Watch(fps, profile);
                play(dress, fps, watch);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"== {name}, the animation's fingers {hands}, {fps:F0} frames a second"));
                Console.WriteLine($"   {watch.Summary()}");
                if (watch.Settled is not { } shape)
                    continue;

                for (var finger = 0; finger < 5; finger++)
                {
                    string Row(float[,] of) => string.Join(" ", Enumerable.Range(0, shape.Joints[finger]).Select(k => of[finger, k].ToString("F1", CultureInfo.InvariantCulture).PadLeft(6)));
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"   {Stems[finger],-5} bent from rest {Row(shape.Bend),-21} sideways {Row(shape.Sideways),-21} about its length {Row(shape.Twist),-21} grip {(finger == 0 ? float.NaN : shape.Grip(finger, profile)),5:F2}"));
                }
            }
        }
    }

    public static void Run(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            foreach (var (name, profile, play) in Scenes)
            {
                foreach (var (hands, dress) in Hands)
                {
                    var watch = new Watch(fps, profile);
                    play(dress, fps, watch);
                    var what = string.Create(CultureInfo.InvariantCulture, $"finger shape, {name}, the animation's fingers {hands}, at {fps:F0}");
                    string N(float value, string format = "F1") => value.ToString(format, CultureInfo.InvariantCulture);
                    t.Check($"{what}: the hand settles ({watch.Frames} frames)", watch.Frames > 0);
                    t.Check($"{what}: every joint of a finger is the same share of one shape ({N(watch.Uneven)} degrees off at the most, {N(UnevenMost, "F0")} allowed, or {N(watch.UnevenShare, "F2")} of the grip, {N(UnevenShare)} allowed)",
                        watch.Uneven <= UnevenMost || watch.UnevenShare <= UnevenShare);
                    if (ReferenceEquals(profile, HandShape.ShaftGrip))
                        t.Check($"{what}: each finger closes on the shaft in its own shape, as far as it has room ({N(watch.GripsApart, "F2")} of a grip apart at the most, {N(ShaftApart)} allowed)", watch.GripsApart <= ShaftApart);
                    else
                        t.Check($"{what}: all four fingers are at the same grip, a shorter one less by its length ({N(watch.GripsApart, "F2")} apart at the most, {N(UnevenShare)} allowed)", watch.GripsApart <= UnevenShare);
                    t.Check($"{what}: no part of a finger points sideways past what is kept of its spread at rest ({N(watch.SidewaysOver)} degrees at the most, {N(SidewaysMost, "F0")} allowed)", watch.SidewaysOver <= SidewaysMost);
                    t.Check($"{what}: no finger crosses its neighbour (the nearest two {N(-watch.Crossed * 1000f)} mm apart)", watch.Crossed < 0f);
                    t.Check($"{what}: no finger bone is turned about its own length ({N(watch.Twist)} degrees at the most, {N(TwistMost, "F0")} allowed)", watch.Twist <= TwistMost);
                    t.Check($"{what}: no finger joint jumps, coming, staying or going ({N(watch.Turn)} degrees in a sixtieth of a second at the most, {N(TurnMost, "F0")} allowed)", watch.Turn <= TurnMost);
                }
            }
        }
    }
}
