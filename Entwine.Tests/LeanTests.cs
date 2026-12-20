using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Leaning over for a place the arm does not reach: the whole back bends, softly, the head stays up, and nothing that was in reach is out of it. </summary>
internal static class LeanTests
{
    private static int serial = 90000;
    private const float Deg = 180f / MathF.PI;

    public static void Run(T t)
    {
        Reach(t);
        Bends(t);
        HoldsQuick(t);
        SwitchedOff(t);
    }

    /// <summary> By arithmetic alone: wherever a back that hinged low down got a shoulder near enough, the bending one does too. </summary>
    private static void Reach(T t)
    {
        var whole = default(LeanSpine);
        foreach (var height in new[] { 1f, 1.12f, 1.24f })
            whole.Add(new Vector3(0f, height, 0f));
        var low = default(LeanSpine);
        low.Add(whole.A);
        var lows = new int[5];

        var (was, still, short_, deepest, newly, same, points, stretched, stretch) = (0, 0, 0f, 0f, 0, true, 0, 0, 0f);
        foreach (var side in new[] { -0.16f, 0.16f })
        {
            var shoulder = new Vector3(side, 1.32f, 0f);
            const float reach = 0.5f;
            for (var x = -0.4f; x <= 0.4f; x += 0.1f)
            {
                for (var y = 0.1f; y <= 1.3f; y += 0.1f)
                {
                    for (var z = 0.1f; z <= 1f; z += 0.1f)
                    {
                        var point = new Vector3(x, y, z);
                        points++;
                        foreach (var most in new[] { LinkEngine.LeanMost, LinkEngine.LeanMost + LinkEngine.LeanLowMore })
                        {
                            var hinged = LinkEngine.LeanFor(whole.A, shoulder, reach, point, out var old, most);
                            var bent = whole.Solve(shoulder, reach, point, out var lean, out var lower, most);
                            var one = low.Solve(shoulder, reach, point, out var single, out _, most);
                            lows[(int)MathF.Round(lower * 4f)] += hinged && lean != Vector3.Zero ? 1 : 0;
                            same &= one == hinged && (!hinged || MathF.Abs(single.Length() - old.Length()) < 0.6f / Deg);
                            if (bent && lean != Vector3.Zero)
                            {
                                var left = Vector3.Distance((whole with { Low = lower }).Carried(shoulder, Vector3.Normalize(lean), lean.Length()), point) - reach;
                                deepest = MathF.Max(deepest, lean.Length() * Deg / most);
                                if (left > 0.0005f)
                                    (stretched, stretch) = (stretched + 1, MathF.Max(stretch, left));
                                else
                                    short_ = MathF.Max(short_, left);
                            }

                            (was, still, newly) = (was + (hinged ? 1 : 0), still + (hinged && bent ? 1 : 0), newly + (bent && !hinged ? 1 : 0));
                        }
                    }
                }
            }
        }

        t.Check($"lean: of {points} places tried, each of the {was} a back hinged low down reached, the bending back reaches too ({still}), and {newly} more, the shoulder within {MathF.Max(short_, stretch) * 1000f:F1} mm of where it has to be; the whole back bends for {lows[0]} of those that need a lean, the bend is lower for {lows[1] + lows[2] + lows[3]}, and all low down for {lows[4]}",
            was > 200 && still == was && short_ < 0.001f && stretched == 0 && lows[0] > lows[4]);
        t.Check($"lean: for that the bending back leans up to {deepest:F2} times as far, spread over its bones ({whole.Share(0):F2}, {whole.Share(1):F2}, {whole.Share(2):F2}); a spine of one bone leans as before",
            deepest is > 1.1f and < 1.85f && same && MathF.Abs(whole.Share(0) + whole.Share(1) + whole.Share(2) - 1f) < 1e-5f);
        t.Check($"lean: a deep one takes longer ({LeanSpine.TimeFor(40f / Deg):F2} s) than a shallow one ({LeanSpine.TimeFor(5f / Deg):F2} s)", LeanSpine.TimeFor(40f / Deg) > LeanSpine.TimeFor(5f / Deg) + 0.15f);
    }

    private static (World World, Member A, Member B, HandState Hand) Two(out FakeCharacter one, out FakeCharacter two)
    {
        one = FakeCharacter.Soft(Vector3.Zero, 0f);
        two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.36f), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        world.Engine.AllowActs = true;
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        PartTemplates.SetAllow(b.Setup, PartTemplates.Butt, Allow.Grab, true);
        PartTemplates.SetAllow(b.Setup, PartTemplates.Butt, Allow.Pet, true);
        world.Run(2);
        return (world, a, b, a.Hands.First(h => h.Standard && h.IsRight));
    }

    private static ActAsk Ask(Member target, ActKind kind)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == "Right buttock"), Strength = 0.5f };

    /// <summary> A hold on a low place: the back bends all along, softly; the head stays up; the hand gets there with the body, and afterwards the body is upright. </summary>
    private static void Bends(T t)
    {
        var (world, a, b, hand) = Two(out var one, out var two);
        using var first = one;
        using var second = two;
        string[] bones = ["j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao"];
        Vector3[] Parts() => bones.Zip(bones.Skip(1), (from, to) => Vector3.Normalize(one.WorldNow(to) - one.WorldNow(from))).ToArray();
        var rest = Parts();
        var ask = Ask(b, ActKind.Tap);
        ask.Strokes = LinkEngine.PetStrokesMost;
        hand.Asked = ask;
        var (angles, short_, arrived) = (new List<float>(), new List<float>(), -1);
        var (bent, atBent) = (new float[4], 0f);
        for (var frame = 0; frame < 150; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
            angles.Add(a.Lean.Length() * Deg);
            short_.Add(hand.Shortfall);
            if (arrived < 0 && hand.Act is { Phase: ActPhase.Down })
                arrived = frame;
            if (frame == 60)
                (bent, atBent) = (Parts().Zip(rest, (now, was) => DeformMath.AngleDegrees(now, was)).ToArray(), a.Lean.Length() * Deg);
            if (hand.Act is not { Phase: ActPhase.Out or ActPhase.Down or ActPhase.Stroke })
                break;
        }

        var full = angles.Max();
        var speeds = angles.Zip(angles.Skip(1), (from, to) => (to - from) * 60f).ToList();
        var (most, at90) = (speeds.Max(), angles.FindIndex(angle => angle >= full * 0.9f) / 60f);
        t.Check($"lean: for a low place the body leans {full:F0} degrees in all, softly: 90 % after {at90:F2} s, {most:F0} degrees a second at the most ({speeds[0]:F0} in the first frame)",
            full > 15f && at90 >= 0.3f && most < 150f && speeds[0] < most * 0.5f && world.Engine.Landed.Count >= 0 && arrived > 0);
        t.Check($"lean: the whole back bends, more the higher up: lower back {bent[0]:F0}, middle {bent[1]:F0}, upper back {bent[2]:F0} degrees; the head stays up at {bent[3]:F0} (of {atBent:F0} in all)",
            bent[0] > 3f && bent[1] > bent[0] + 3f && bent[2] > bent[1] + 3f && bent[3] < bent[2] - 0.25f * atBent && MathF.Abs(bent[2] - atBent) < 5f);
        var late = arrived >= 0 ? short_.Skip(arrived).Take(30).Max() : 1f;
        t.Check($"lean: a petting hand waits for the body: it comes down after {arrived / 60f:F2} s, no more than {late * 1000f:F0} mm short of the place then",
            arrived / 60f >= 0.28f && late < 0.02f);

        for (var frame = 0; frame < 400 && hand.Act is { Phase: not ActPhase.Return }; frame++)
            world.Frame();
        var up = new List<float>();
        for (var frame = 0; frame < 240; frame++)
        {
            world.Frame();
            up.Add(a.Lean.Length() * Deg);
        }

        var back = up.Zip(up.Skip(1), (from, to) => (from - to) * 60f).Max();
        t.Check($"lean: afterwards the body comes up, as quickly as it always did ({back:F0} degrees a second at the most), and is upright", back < 350f && a.Lean == Vector3.Zero && a.LeanNeck == Vector3.Zero && one.PoseIsUntouched(out _));
    }

    /// <summary> A hold follows the mouse, so for a hold the body leans as quickly as it always did. </summary>
    private static void HoldsQuick(T t)
    {
        var (world, a, b, hand) = Two(out var one, out var two);
        using var first = one;
        using var second = two;
        var ask = Ask(b, ActKind.Hold);
        hand.Asked = ask;
        var angles = new List<float>();
        for (var frame = 0; frame < 90; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
            angles.Add(a.Lean.Length() * Deg);
        }

        var at90 = angles.FindIndex(angle => angle >= angles[^1] * 0.9f) / 60f;
        t.Check($"lean: for a hold the body is over quickly, 90 % after {at90:F2} s, and the hand is on the place ({hand.Shortfall * 1000f:F0} mm short)",
            angles[^1] > 15f && at90 < 0.3f && hand.Act is { Phase: ActPhase.Held } && hand.Shortfall < 0.01f);
    }

    /// <summary> With Lean over switched off, a hand goes only as far as its arm; and the switch goes to pairs. </summary>
    private static void SwitchedOff(T t)
    {
        var (world, a, b, hand) = Two(out var one, out var two);
        using var first = one;
        using var second = two;
        a.Setup.LeanOver = false;
        hand.Asked = Ask(b, ActKind.Tap);
        var leaned = 0f;
        for (var frame = 0; frame < 90; frame++)
        {
            world.Frame();
            leaned = MathF.Max(leaned, MathF.Max(a.Lean.Length(), a.LeanWanted.Length()));
        }

        t.Check($"lean: switched off, the body does not lean ({leaned * Deg:F1} degrees) and the hand does not go to a place past its arm ({world.Notes.LastOrDefault()})",
            leaned == 0f && hand.Act == null && one.PoseIsUntouched(out _));

        var off = new CharacterSetup { Name = "x", LeanOver = false };
        t.Check("lean: the switch goes to pairs, and a setup from before leans as it did",
            ShareCode.TryDecode(ShareCode.EncodeForPairs(off), out var told, out _) && told is { LeanOver: false }
            && ShareCode.TryDecode(ShareCode.EncodeForPairs(new CharacterSetup { Name = "x" }), out var usual, out _) && usual is { LeanOver: true } && new CharacterSetup().LeanOver);
    }
}
