using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// A body giving under a hand: what is soft swings after a slap and goes along with a hold, the head and the upper
/// body take the rest of a knock, and all of it comes back to exactly where the animation has it. "One" stands at
/// the origin facing +Z and does the slapping; "Two" is the body that gives.
/// </summary>
internal static class GiveTests
{
    private const int Right = 0;
    private const int Left = 1;
    private static int serial = 5000;

    public static void Run(T t)
    {
        SofterGivesMore(t);
        ABodyWithoutSoftBones(t);
        APat(t);
        ASlapInTheFace(t);
        APinch(t);
        ATail(t);
        AnEar(t);
    }

    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, params string[] places)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        world.Engine.AllowActs = true;
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        b.Setup.SlapMost = 1f;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        foreach (var place in places)
        {
            PartTemplates.SetAllow(b.Setup, place, Allow.Grab, true);
            PartTemplates.SetAllow(b.Setup, place, Allow.Slap, true);
        }

        world.Run(2);
        return (world, a, b);
    }

    private static ActAsk Ask(Member target, string place, ActKind kind, float strength = 0.6f, Vector2 way = default, Vector3 pull = default)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = strength, Way = way, Pull = pull };

    /// <summary> Slaps, and says how far a bone got from where the animation has it at the most, and whether the slap landed. </summary>
    private static (float Most, bool Landed) Slap(World world, HandState hand, ActAsk ask, FakeCharacter body, string bone, int partial = 0, int frames = 150)
    {
        hand.Asked = ask;
        var most = 0f;
        var landed = false;
        for (var frame = 0; frame < frames; frame++)
        {
            world.Frame();
            landed |= world.Engine.Landed.Count > 0;
            most = MathF.Max(most, SceneKit.Off(body, bone, partial).Length());
        }

        return (most, landed);
    }

    private static float Turned(FakeCharacter body, string bone, int partial = 0)
    {
        var now = body.Now(bone, partial).Rot;
        var rest = body.Partials[partial < 0 ? 0 : partial].Bones[body.Partials[partial < 0 ? 0 : partial].IndexOf(bone)].Rot;
        return 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(now, rest)), 0f, 1f)) * 180f / MathF.PI;
    }

    private static void SofterGivesMore(T t)
    {
        var most = new float[3];
        var softness = new[] { 0f, 0.5f, 1.5f };
        for (var k = 0; k < 3; k++)
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
            var (world, a, b) = Scene(one, two, PartTemplates.Chest);
            b.Setup.Give = softness[k];
            (most[k], var landed) = Slap(world, a.Hands[Right], Ask(b, "Left side of the chest", ActKind.Slap, 0.9f), two, "j_mune_l");
            if (k == 0)
                t.Check("give: a body set not to give at all takes the slap and does not move", landed && most[0] == 0f && b.Give.Count == 0);
        }

        t.Check($"give: the softer the body is set, the further it swings ({most[1] * 100f:F1} cm, then {most[2] * 100f:F1} cm)", most[1] > 0.003f && most[2] > most[1] * 1.8f && most[2] < 0.1f);
    }

    private static void ABodyWithoutSoftBones(T t)
    {
        // The game's own bodies have no bones for the buttocks: the hand lands all the same, and the upper body takes the knock.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.36f), 0f, plain: true);
        var (world, a, b) = Scene(one, two, PartTemplates.Butt);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Right buttock", ActKind.Slap, 1f);
        var landed = false;
        var leaned = 0f;
        var hips = 0f;
        for (var frame = 0; frame < 200; frame++)
        {
            world.Frame();
            landed |= world.Engine.Landed.Count > 0;
            leaned = MathF.Max(leaned, Turned(two, "j_sebo_a"));
            hips = MathF.Max(hips, SceneKit.Off(two, "j_kosi").Length() + SceneKit.Off(two, "j_asi_b_r").Length());
        }

        t.Check($"plain body: a slap lands where nothing is soft, the upper body leans a little with it ({leaned:F1} degrees) and the hips and legs stay put",
            landed && leaned is > 0.3f and < 6f && hips == 0f);
        world.Run(200);
        t.Check("plain body: and it all comes back to rest", b.Give.Count == 0 && two.PoseIsUntouched(out _) && one.PoseIsUntouched(out _));

        // A light tap there moves nothing at all.
        hand.Asked = Ask(b, "Right buttock", ActKind.Tap);
        leaned = 0f;
        for (var frame = 0; frame < 120; frame++)
        {
            world.Frame();
            leaned = MathF.Max(leaned, Turned(two, "j_sebo_a"));
        }

        t.Check($"plain body: a tap does not lean anybody ({leaned:F2} degrees)", leaned < 0.05f);
    }

    private static void APat(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.40f), 180f, 0.92f);
        var (world, a, b) = Scene(one, two, PartTemplates.Head);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Head", ActKind.Tap);
        var nod = 0f;
        var landed = false;
        var forward = 0f;
        for (var frame = 0; frame < 150; frame++)
        {
            world.Frame();
            landed |= world.Engine.Landed.Count > 0;
            nod = MathF.Max(nod, Turned(two, "j_kao"));

            // The face goes down and forward when a head nods: toward One, who stands at lower z.
            forward = MathF.Min(forward, SceneKit.Off(two, "j_f_face", 1).Z);
        }

        t.Check($"pat: a pat on the head lands and the head nods a little ({nod:F1} degrees), face forward", landed && nod is > 0.5f and < 8f && forward < -0.0005f);
        world.Run(150);
        t.Check("pat: and comes back up", b.Give.Count == 0 && two.PoseIsUntouched(out _));
    }

    private static void ASlapInTheFace(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.40f), 180f, 0.92f);
        var (world, a, b) = Scene(one, two, PartTemplates.Cheeks);
        var hand = a.Hands[Right];

        // Two's left cheek is on One's right. Along the skin toward Two's own right: across the face.
        hand.Asked = Ask(b, "Left cheek", ActKind.Slap, 1f, new Vector2(-1f, 0f));
        var turned = 0f;
        var cheek = 0f;
        var landed = false;
        for (var frame = 0; frame < 200; frame++)
        {
            world.Frame();
            landed |= world.Engine.Landed.Count > 0;
            turned = MathF.Max(turned, Turned(two, "j_kao"));
            cheek = MathF.Max(cheek, Turned(two, "j_f_hoho_l", 1));
        }

        t.Check($"face: a slap on the cheek turns the head with it ({turned:F1} degrees), the face going along", landed && turned is > 2f and < 14f && cheek > 1f);
        world.Run(200);
        t.Check("face: and the head comes back", b.Give.Count == 0 && two.PoseIsUntouched(out _));
    }

    private static void APinch(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.40f), 180f, 0.92f);
        var (world, a, b) = Scene(one, two, PartTemplates.Cheeks);
        var hand = a.Hands[Right];
        var ask = Ask(b, "Left cheek", ActKind.Hold, pull: new Vector3(0.05f, 0f, 0f));
        hand.Asked = ask;
        for (var frame = 0; frame < 120; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        // Two's own left is toward -X in the world, as it faces back at One.
        var off = SceneKit.Off(two, "j_f_hoho_l", 1);
        var scale = two.Now("j_f_hoho_l", 1).Scale;
        t.Check($"pinch: a cheek held and pulled goes along a little ({off.X * 100f:F1} cm), and is not made bigger or smaller",
            hand.Act is { Phase: ActPhase.Held } && off.X is < -0.004f and > -0.02f && scale == Vector3.One);
        hand.Asked = null;
        world.Run(240);
        t.Check("pinch: let go, it goes back", b.Give.Count == 0 && two.PoseIsUntouched(out _));
    }

    private static void ATail(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.40f), 0f);
        var (world, a, b) = Scene(one, two, PartTemplates.Tail);
        var hand = a.Hands[Right];
        var ask = Ask(b, "Tail", ActKind.Hold, pull: new Vector3(0.12f, 0f, 0f));
        hand.Asked = ask;
        for (var frame = 0; frame < 150; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var nearBase = SceneKit.Off(two, "n_sippo_b").X;
        var tip = SceneKit.Off(two, "n_sippo_e").X;
        t.Check($"tail: held and pulled aside, it bends that way, more the further along ({nearBase * 100f:F1} cm near its base, {tip * 100f:F1} cm at the tip)",
            hand.Act is { Phase: ActPhase.Held } && b.Give.Count >= 4 && tip > 0.03f && tip > nearBase * 2f && SceneKit.Off(two, "n_sippo_a").Length() < 1e-5f);

        // Let go: the tip is the last to come back.
        hand.Asked = null;
        world.Run(12);
        var tipLater = MathF.Abs(SceneKit.Off(two, "n_sippo_e").X);
        world.Run(400);
        t.Check("tail: let go, it swings back and comes to rest", tipLater > 0.001f && b.Give.Count == 0 && two.PoseIsUntouched(out _));

        // A body without a tail simply has no such place.
        using var three = FakeCharacter.Soft(new Vector3(0f, 0f, 0.40f), 0f, plain: true);
        var (_, _, c) = Scene(one, three, PartTemplates.Tail);
        t.Check("tail: a body without one has no such place", c.Spots.Where(s => s.Setup.Template == PartTemplates.Tail).All(s => !s.Found && s.NotOnBody));
    }

    private static void AnEar(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.40f), 180f, 0.92f);
        var (world, a, b) = Scene(one, two, PartTemplates.Ears);
        var hand = a.Hands[Right];
        var ask = Ask(b, "Left ear", ActKind.Hold, pull: new Vector3(0f, 0.06f, 0f));
        hand.Asked = ask;
        for (var frame = 0; frame < 150; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var bent = Turned(two, "j_mimi_l", 1);
        t.Check($"ear: held and tugged, it turns ({bent:F0} degrees) and stays where it sits", hand.Act is { Phase: ActPhase.Held } && bent is > 3f and < 40f && SceneKit.Off(two, "j_mimi_l", 1).Length() < 0.004f);
        hand.Asked = null;
        world.Run(300);
        t.Check("ear: let go, it goes back", b.Give.Count == 0 && two.PoseIsUntouched(out _));
    }
}
