using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Hands that hug and hands that rest go by the real skin of the body they are on, as hands in an act do: the palm on it, the arm out of it. </summary>
internal static unsafe class HugSkinTests
{
    public static void Run(T t)
    {
        foreach (var trunk in new[] { 1f, 1.3f })
        {
            var (guessed, real) = (Hug(keep: false, trunk), Hug(keep: true, trunk));
            t.Check($"hug on real skin, trunk {trunk:F1}: both hug ({real.Hands} hands round), the palms lie on the back's skin ({real.Palm * 1000f:F0} mm off it at the most; by the guess {guessed.Palm * 1000f:F0} mm) "
                    + $"and the arms stay out of it ({real.Arm * 1000f:F0} mm in at the most; by the guess {guessed.Arm * 1000f:F0})",
                real.Hands == 2 && guessed.Hands == 2 && real.Palm < 0.015f && real.Palm < guessed.Palm && real.Arm < 0.012f);
            t.Check($"hug on real skin, trunk {trunk:F1}: the hands hold still once there ({real.Step * 1000f:F2} mm a frame at the most) and the chest is measured by its skin ({real.Depth * 100f:F1} cm before its bone; guessed without: {guessed.Depth * 100f:F1})",
                real.Step < 0.002f && real.Depth > 0.05f && MathF.Abs(real.Depth - guessed.Depth) > 0.005f && guessed.Depth is > 0.1f and < 0.16f);
        }

        var (restGuessed, restReal) = (Rest(keep: false), Rest(keep: true));
        t.Check($"rest on real skin: the hand rests ({restReal.Hands}), its palm on the skin ({restReal.Palm * 1000f:F0} mm off it at the most; by the guess {restGuessed.Palm * 1000f:F0} mm), the arm out of it ({restReal.Arm * 1000f:F0} mm in at the most)",
            restReal.Hands > 0 && restGuessed.Hands > 0 && restReal.Palm < 0.02f && restReal.Palm < restGuessed.Palm * 0.5f && restReal.Arm < 0.012f);
    }

    private readonly record struct Shot(int Hands, float Palm, float Arm, float Step, float Depth);

    /// <summary> Measures One's hands against Two's real skin over the last frames of a run: how far the palms are off it, how deep the arms are in it, how much the wrists move. </summary>
    private static Shot Watch(RealSkinTests.Scene scene, Func<HandState, bool> counts, int frames, int from)
    {
        var (palm, arm, step, hands, frame) = (0f, float.NegativeInfinity, 0f, 0, 0);
        var was = new Vector3[2];
        scene.World.AfterStep = () =>
        {
            frame++;
            if (frame < from || scene.Skinned() is not { } skin)
                return;

            var now = 0;
            foreach (var hand in scene.A.Hands.Where(h => h.Standard))
            {
                if (!counts(hand))
                    continue;

                now++;
                var letter = hand.IsRight ? "r" : "l";
                var (shoulder, elbow, wrist) = (scene.One.WorldNow($"j_ude_a_{letter}"), scene.One.WorldNow($"j_ude_b_{letter}"), scene.One.WorldNow($"j_te_{letter}"));
                palm = MathF.Max(palm, MathF.Abs(skin.Distance(hand.ShownGripWorld, out _, TouchSkin.SkipArms) - HandShape.HalfThickness * hand.PalmLength));
                for (var s = 0; s <= 6; s++)
                {
                    var k = s / 6f;
                    arm = MathF.Max(arm, 0.03f - skin.Distance(Vector3.Lerp(elbow, wrist, 0.8f * k), out _, TouchSkin.SkipArms));
                    arm = MathF.Max(arm, 0.035f - skin.Distance(Vector3.Lerp(shoulder, elbow, 0.3f + 0.7f * k), out _, TouchSkin.SkipArms));
                }

                var side = hand.IsRight ? 0 : 1;
                if (frame > from)
                    step = MathF.Max(step, Vector3.Distance(wrist, was[side]));
                was[side] = wrist;
            }

            hands = Math.Max(hands, now);
        };
        scene.World.Run(frames);
        scene.World.AfterStep = null;
        return new Shot(hands, palm, arm, step, scene.B.HugDepth);
    }

    private static Shot Hug(bool keep, float trunk)
    {
        using var scene = RealSkinTests.Make(new Vector3(0f, 0f, 0.40f), 180f, 1f, skin: true, keep: keep, trunk: trunk);
        (scene.A.Setup.Hugs, scene.B.Setup.Hugs) = (true, true);
        foreach (var hand in scene.B.Setup.Hands!)
            hand.Enabled = true;
        return Watch(scene, static hand => hand.Hugging && hand.Weight > 0.95f, 360, 300);
    }

    private static Shot Rest(bool keep)
    {
        using var scene = RealSkinTests.Make(new Vector3(0.05f, 0f, 0.34f), 180f, 1f, skin: true, keep: keep, trunk: 1.2f);
        foreach (var hand in scene.A.Setup.Hands!)
            (hand.Touch, hand.TouchDistance) = (true, 0.6f);
        return Watch(scene, static hand => hand.Spot != null && hand.Holding && hand.Act == null && hand.Weight > 0.95f, 360, 300);
    }
}
