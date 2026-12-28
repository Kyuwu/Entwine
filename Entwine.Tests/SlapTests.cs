using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A slap: where a click is one, who may, and the hand and the body as it lands. </summary>
internal static class SlapTests
{
    private const int Right = 0, Left = 1;
    private static int serial = 700_000;

    public static void Run(T t)
    {
        ByThePlace(t);
        OnlyBetweenAdults(t);
        Lands(t);
        HarderIsMore(t);
        Jiggles(t);
        OneAfterTheOther(t);
        BothHands(t);
        NotOneThatIsAway(t);
    }

    private static (World World, Member A, Member B, FakeCharacter One, FakeCharacter Two) Stand(Vector3 at, float yaw, float scale = 1f)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        world.Engine.AllowActs = true;
        var (one, two) = (FakeCharacter.WithPlug(Vector3.Zero, 0f), FakeCharacter.Soft(at, yaw, scale));
        var (a, b) = (world.Add(one, "One"), world.Add(two, "Two"));
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        foreach (var place in PartTemplates.Spots)
            PartTemplates.SetAllow(b.Setup, place.Id, Allow.Pet, true);
        world.Run(2);
        return (world, a, b, one, two);
    }

    private static ActAsk Ask(Member target, string place, float strength = 0.7f, ActKind kind = ActKind.Slap)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = strength, Strokes = 1 };

    private static string Place(Member of, string template, bool left)
    {
        var names = of.Spots.Where(s => s.Setup.Template == template).Select(s => s.Setup.Name).ToArray();
        return names.FirstOrDefault(name => name.Contains(left ? "eft" : "ight", StringComparison.Ordinal)) ?? names[0];
    }

    private static void ByThePlace(T t)
    {
        string[] slapped = [PartTemplates.Butt, PartTemplates.Hips, PartTemplates.Chest, PartTemplates.Thighs];
        var wrong = PartTemplates.Spots.Where(place => Clicks.Slaps(ClickDoes.Auto, place.Id) != slapped.Contains(place.Id)).Select(place => place.Id).ToArray();
        t.Check($"slap: by the place a click slaps butt, hips, chest and thighs, and pets head, ears, arms and the rest{(wrong.Length == 0 ? string.Empty : $" (not so: {string.Join(", ", wrong)})")}",
            wrong.Length == 0 && !Clicks.Slaps(ClickDoes.Auto, string.Empty) && !Clicks.Slaps(ClickDoes.Auto, null));
        t.Check("slap: Pet never slaps, Slap does everywhere but on a penis",
            PartTemplates.Spots.All(place => !Clicks.Slaps(ClickDoes.Pet, place.Id) && Clicks.Slaps(ClickDoes.Slap, place.Id) == (place.Id != PartTemplates.Shaft)));
        t.Check("slap: a new setup has it by the place, and firmer hands slap harder", default(ClickDoes) == ClickDoes.Auto
            && Gesture.SlapOf(TouchFeel.Gentle) < Gesture.SlapOf(TouchFeel.Natural) && Gesture.SlapOf(TouchFeel.Natural) < Gesture.SlapOf(TouchFeel.Firm) && Gesture.SlapOf(TouchFeel.Gentle) > LinkEngine.PetMost);
    }

    private static void OnlyBetweenAdults(T t)
    {
        void Case(string what, Action<World, Member, Member> set, bool slaps, bool foot = false)
        {
            var (world, a, b, _, _) = Stand(new Vector3(0f, 0f, 0.42f), 180f);
            set(world, a, b);
            var hand = a.Hands[Right];
            hand.Asked = Ask(b, "Left shoulder", 1f);
            var may = world.Engine.MaySlap(a, b, hand.Asked.Spot, foot);
            world.Frame();
            var act = hand.Act;
            var strength = 0f;
            for (var frame = 0; frame < 240 && hand.Act != null; frame++)
            {
                world.Frame();
                strength = world.Engine.Landed.Aggregate(strength, (most, landed) => MathF.Max(most, landed.Strength));
            }

            t.Check($"slap: {what}: {(slaps ? "a slap" : "a pat, no firmer than a pet")} ({act?.Kind.ToString() ?? "nothing"}, {strength:F2})",
                foot ? !may : may == slaps && act != null && act.Kind == (slaps ? ActKind.Slap : ActKind.Tap) && strength > 0f && (slaps || strength <= LinkEngine.PetMost + 1e-5f));
        }

        Case("two with adult content on", (_, _, _) => { }, true);
        Case("adult content off here", (world, _, _) => world.Engine.AllowAdult = false, false);
        Case("off for the other", (_, _, b) => b.Setup.Adult = false, false);
        Case("off for the one", (_, a, _) => a.Setup.Adult = false, false);
        Case("a body that takes no part", (_, _, b) => b.NoAdult = true, false);
        Case("the one's own takes no part", (_, a, _) => a.NoAdult = true, false);
        Case("a stranger", (_, _, b) => b.Stranger = true, false);
        Case("a stranger's hand", (_, a, _) => a.Stranger = true, false);
        Case("a foot", (_, _, _) => { }, false, foot: true);
    }

    /// <summary> How one slap went, frame by frame. </summary>
    private sealed class Seen
    {
        public int LandedAt = -1, Landings, Frames;
        public float Strength, Gap, Off, Fastest, Slowest, Deepest, Jump, Turn, Early, Give, Trunk;
        public bool Done;
    }

    private static Seen Watch(World world, Member a, Member b, FakeCharacter two, HandState hand, string bone, string place, float strength, float fps)
    {
        var seen = new Seen { Deepest = float.MaxValue, Slowest = float.MaxValue };
        var spot = b.Spots.First(s => s.Setup.Name == place);
        var before = two.WorldNow(bone);
        var trunk = two.WorldNow("j_kao");
        hand.Asked = Ask(b, place, strength);
        world.Frame(1f / fps);
        var (last, palm) = (hand.ShownGripWorld, hand.ShownPalmModel);
        var speed = 0f;
        for (var frame = 0; frame < 5 * fps && hand.Act != null; frame++)
        {
            var phase = hand.Act.Phase;
            world.Frame(1f / fps);
            seen.Frames++;
            var out_ = Vector3.Dot(hand.ShownGripWorld - (hand.Act?.Point ?? last), spot.WorldOut);
            if (phase == ActPhase.Out && hand.Act is { Phase: ActPhase.Down })
                seen.Off = out_;
            if (phase is ActPhase.Out or ActPhase.Down && world.Engine.Landed.Count == 0)
            {
                seen.Early = MathF.Max(seen.Early, Vector3.Distance(two.WorldNow(bone), before));
            }

            if (hand.Act is { Phase: ActPhase.Down or ActPhase.Lift })
                seen.Deepest = MathF.Min(seen.Deepest, out_ - HandShape.HalfThickness * hand.PalmLength);
            var now = Vector3.Distance(hand.ShownGripWorld, last) * fps;
            if (phase == ActPhase.Down)
                seen.Fastest = MathF.Max(seen.Fastest, now);
            seen.Jump = MathF.Max(seen.Jump, now);
            if (hand.ShownPalmModel != Vector3.Zero && palm != Vector3.Zero)
                seen.Turn = MathF.Max(seen.Turn, MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(palm), Vector3.Normalize(hand.ShownPalmModel)), -1f, 1f)) / DeformMath.RadiansPerDegree * fps);
            (last, palm, speed) = (hand.ShownGripWorld, hand.ShownPalmModel, now);
            foreach (var landed in world.Engine.Landed)
            {
                (seen.Landings, seen.LandedAt, seen.Strength) = (seen.Landings + 1, frame, landed.Strength);
                seen.Gap = Vector3.Distance(hand.ShownGripWorld, landed.World + spot.WorldOut * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift));
            }

            seen.Give = MathF.Max(seen.Give, Vector3.Distance(two.WorldNow(bone), before));
            seen.Trunk = MathF.Max(seen.Trunk, Vector3.Distance(two.WorldNow("j_kao"), trunk));
        }

        seen.Done = hand.Act == null;
        return seen;
    }

    private static readonly (string What, Vector3 At, float Yaw, string Template, bool Left, int Hand, string Bone)[] Ways =
    [
        ("the chest, face to face", new Vector3(0f, 0f, 0.42f), 180f, PartTemplates.Chest, true, Right, "j_mune_l"),
        ("the chest, the left hand", new Vector3(0f, 0f, 0.42f), 180f, PartTemplates.Chest, false, Left, "j_mune_r"),
        ("the butt, from behind", new Vector3(0f, 0f, 0.38f), 0f, PartTemplates.Butt, false, Right, "iv_shiri_r"),
        ("the butt, from behind, the left hand", new Vector3(0f, 0f, 0.38f), 0f, PartTemplates.Butt, true, Left, "iv_shiri_l"),
        ("a thigh, a step higher", new Vector3(0f, 0.2f, 0.36f), 180f, PartTemplates.Thighs, true, Right, "iv_daitai_phys_l"),
    ];

    private static void Lands(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        foreach (var scale in new[] { 0.9f, 1f, 1.1f })
        foreach (var (what, at, yaw, template, left, which, bone) in Ways)
        {
            var (world, a, b, one, two) = Stand(at, yaw, scale);
            var hand = a.Hands[which];
            var place = Place(b, template, left);
            var seen = Watch(world, a, b, two, hand, bone, place, 0.7f, fps);
            var name = FormattableString.Invariant($"slap: {what}, size {scale:F1}, {fps:F0} a second{(seen.Landings == 0 ? $" ({hand.Refused}{hand.Ended})" : string.Empty)}");
            t.Check(FormattableString.Invariant($"{name}: it lands once, soon ({seen.LandedAt / fps:F2} s), as hard as it was ({seen.Strength:F2}), the palm at the skin ({seen.Gap * 100f:F1} cm off)"),
                seen.Landings == 1 && seen.LandedAt / fps is > 0.2f and < 0.8f && MathF.Abs(seen.Strength - 0.7f) < 1e-4f && seen.Gap < 0.035f);
            t.Check(FormattableString.Invariant($"{name}: it winds up off the skin ({seen.Off * 100f:F0} cm) and comes down fast ({seen.Fastest:F1} m/s), never through it ({seen.Deepest * 100f:F1} cm), without a jump ({seen.Jump:F1} m/s at the most, the palm turning {seen.Turn:F0} degrees a second)"),
                seen.Off > 0.08f && seen.Fastest is > 1.2f and < 7f && seen.Deepest > -0.02f && seen.Jump < 7f && seen.Turn < 1500f);
            t.Check(FormattableString.Invariant($"{name}: nothing gives before it lands ({seen.Early * 1000f:F1} mm), then it does ({seen.Give * 100f:F1} cm)"), seen.Early < 0.002f && seen.Give > 0.004f);
            world.Run(420);
            world.Frame();
            t.Check($"{name}: after it all is as the animation has it", seen.Done && hand.Act == null && hand.Weight == 0f && b.Give.Count == 0 && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
            one.Dispose();
            two.Dispose();
        }
    }

    private static void HarderIsMore(T t)
    {
        var (gives, offs) = (new List<float>(), new List<float>());
        foreach (var strength in new[] { Gesture.SlapOf(TouchFeel.Gentle), Gesture.SlapOf(TouchFeel.Natural), Gesture.SlapOf(TouchFeel.Firm) })
        {
            var (world, a, b, _, two) = Stand(new Vector3(0f, 0f, 0.38f), 0f);
            var seen = Watch(world, a, b, two, a.Hands[Right], "iv_shiri_r", Place(b, PartTemplates.Butt, false), strength, 60f);
            gives.Add(seen.Give);
            offs.Add(seen.Off);
        }

        t.Check($"slap: harder winds up further ({string.Join(", ", offs.Select(off => $"{off * 100f:F0}"))} cm) and gives more ({string.Join(", ", gives.Select(give => $"{give * 100f:F1}"))} cm)",
            offs[0] < offs[1] && offs[1] < offs[2] && gives[0] < gives[1] && gives[1] < gives[2] && gives[2] < 0.16f);
    }

    /// <summary> How a soft bone swings after a touch: how far at the most, how often there and back by more than 5 mm, and for how long. </summary>
    private static (float Most, int Swings, float For, float Other, float Settled, float Into) Swing(string template, string bone, string other, Vector3 at, float yaw, ActKind kind, float strength, float fps, int times = 1)
    {
        var (world, a, b, _, two) = Stand(at, yaw);
        var hand = a.Hands[Right];
        var place = Place(b, template, bone.EndsWith('l'));
        var (rest, otherRest) = (two.WorldNow(bone), two.WorldNow(other));
        var (most, swings, until, across, sign, landed) = (0f, 0, 0f, 0f, 0, -1f);
        var way = Vector3.Zero;
        var (inward, faces) = (0f, b.Spots.First(s => s.Setup.Name == place).WorldOut);
        for (var frame = 0; frame < 8 * fps; frame++)
        {
            if (times > 0 && hand.Asked == null && (hand.Act == null || hand.Act.Phase == ActPhase.Lift))
            {
                hand.Asked = Ask(b, place, strength, kind);
                times--;
            }

            world.Frame(1f / fps);
            if (world.Engine.Landed.Count > 0 && landed < 0f)
                landed = frame / fps;
            var off = two.WorldNow(bone) - rest;
            (most, across) = (MathF.Max(most, off.Length()), MathF.Max(across, Vector3.Distance(two.WorldNow(other), otherRest)));
            if (way == Vector3.Zero && off.Length() > 0.008f)
                way = Vector3.Normalize(off);
            inward = MathF.Max(inward, -Vector3.Dot(off, faces));
            var along = Vector3.Dot(off, way);
            if (MathF.Abs(along) > 0.005f)
            {
                until = frame / fps - landed;
                if (Math.Sign(along) != sign)
                    (sign, swings) = (Math.Sign(along), swings + 1);
            }
        }

        return (most, swings, until, across, Vector3.Distance(two.WorldNow(bone), rest), inward);
    }

    private static void Jiggles(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        foreach (var (what, template, bone, other, at, yaw) in new[]
                 {
                     ("butt", PartTemplates.Butt, "iv_shiri_r", "iv_shiri_l", new Vector3(0f, 0f, 0.38f), 0f),
                     ("chest", PartTemplates.Chest, "j_mune_l", "j_mune_r", new Vector3(0f, 0f, 0.42f), 180f),
                 })
        {
            var slap = Swing(template, bone, other, at, yaw, ActKind.Slap, 0.7f, fps);
            var pet = Swing(template, bone, other, at, yaw, ActKind.Tap, 0.25f, fps);
            var many = Swing(template, bone, other, at, yaw, ActKind.Slap, 1f, fps, times: 12);
            var name = FormattableString.Invariant($"jiggle: {what}, {fps:F0} a second");
            t.Check(FormattableString.Invariant($"{name}: a slap swings it {slap.Most * 100f:F1} cm, {slap.Swings} times to and fro for {slap.For:F1} s; a pet {pet.Most * 100f:F1} cm, {pet.Swings} times"),
                slap.Most is > 0.05f and < 0.11f && slap.Swings >= 6 && slap.For is > 1.2f and < 3.5f && pet.Most < 0.025f && pet.Swings <= 3);
            t.Check(FormattableString.Invariant($"{name}: most of that goes along the skin: into the body {slap.Into * 100f:F1} cm, {many.Into * 100f:F1} by the hardest"), slap.Into < 0.045f && many.Into < 0.075f);
            t.Check(FormattableString.Invariant($"{name}: the other side goes along, less ({slap.Other * 100f:F1} cm)"), slap.Other > 0.008f && slap.Other < 0.6f * slap.Most);
            t.Check(FormattableString.Invariant($"{name}: twelve hard ones in a row do not add up ({many.Most * 100f:F1} cm), and all comes to rest ({slap.Settled * 1000f:F2}, {many.Settled * 1000f:F2} mm)"), many.Most < 0.15f && slap.Settled < 1e-4f && many.Settled < 1e-3f);
        }
    }

    /// <summary> Clicked faster than a hand can slap: they come one after the other, and none keeps the one before from landing. </summary>
    private static void OneAfterTheOther(T t)
    {
        foreach (var every in new[] { 8, 12, 20, 35 })
        {
            var (world, a, b, _, _) = Stand(new Vector3(0f, 0f, 0.38f), 0f);
            var hand = a.Hands[Right];
            var place = Place(b, PartTemplates.Butt, false);
            var landed = 0;
            var began = 0;
            for (var frame = 0; frame < 240; frame++)
            {
                if (frame % every == 0)
                    hand.Asked = Ask(b, place);
                world.Frame();
                landed += world.Engine.Landed.Count(x => x.Kind == ActKind.Slap);
                began += world.Engine.Began.Count;
            }

            for (var frame = 0; frame < 120; frame++)
            {
                world.Frame();
                landed += world.Engine.Landed.Count(x => x.Kind == ActKind.Slap);
                began += world.Engine.Began.Count;
            }

            var asked = (240 + every - 1) / every;
            t.Check($"slap: one asked for every {every} frames for four seconds: {landed} land of {asked}, each that began", landed == began && landed >= Math.Min(asked, 11) && landed <= 20);
        }
    }

    private static void BothHands(T t)
    {
        var (world, a, b, _, _) = Stand(new Vector3(0f, 0f, 0.38f), 0f);
        a.Hands[Right].Asked = Ask(b, Place(b, PartTemplates.Butt, false));
        a.Hands[Left].Asked = Ask(b, Place(b, PartTemplates.Butt, true));
        var hands = new HashSet<string>();
        for (var frame = 0; frame < 120; frame++)
        {
            world.Frame();
            foreach (var landed in world.Engine.Landed)
                hands.Add(landed.Spot.Setup.Name);
        }

        t.Check($"slap: with both hands both land, each on its own side ({string.Join(", ", hands)})", hands.Count == 2);
    }

    private static void NotOneThatIsAway(T t)
    {
        var (world, a, b, _, two) = Stand(new Vector3(0f, 0f, 0.38f), 0f);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, Place(b, PartTemplates.Butt, false));
        world.Run(6);
        var on = hand.Act is { Kind: ActKind.Slap };
        world.Away.Add(two);
        var landed = 0;
        for (var frame = 0; frame < 120; frame++)
        {
            world.Frame();
            landed += world.Engine.Landed.Count;
        }

        t.Check("slap: whoever is gone before it lands is not slapped, and the hand comes back", on && landed == 0 && hand.Act == null);
    }
}
