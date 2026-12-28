using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> A pull-out in an animation, where the animation has it still in: nobody is moved as a whole. One of the two draws the hips back, as far as the legs let them, and feet,
    /// shoulders and hands stay where the animation has them (<see cref="LinkEngine"/>'s DrawBack). </summary>
    private static void DrawsBack(T t)
    {
        const float Dt = 1f / 60f;

        // Two bodies as their animations have them; nothing of the one is in the other, which this needs nothing of.
        static (World World, Member A, Member B, FakeCharacter One, FakeCharacter Two) Two(Stance first, Stance second, Action<FakeCharacter>? pose = null)
        {
            var one = Posed(first, new Vector3(0f, 0f, -0.7f), 0f, pose);
            var two = Posed(second, Vector3.Zero, 0f);
            var world = new World { Reactions = true, HandsEnabled = false };
            var (a, b) = (world.Add(one, "Aria"), world.Add(two, "Brio"));
            (a.Setup.Holding, b.Setup.Holding, a.Setup.Hugs, b.Setup.Hugs, a.Setup.Kiss, b.Setup.Kiss, a.Setup.Jiggles, b.Setup.Jiggles) = (false, false, false, false, false, false, false, false);
            foreach (var hand in (a.Setup.Hands ?? []).Concat(b.Setup.Hands ?? []))
                hand.Touch = false;
            for (var i = 0; i < 3; i++)
                world.Frame(Dt);
            return (world, a, b, one, two);
        }

        // As what plays the animation says it, every frame: softly in over a quarter of a second, held, and softly out again.
        static void Pull(World world, Member giver, Member taker, Vector3 way, float seconds, Action? each = null, bool leaves = false)
        {
            for (var time = 0f; time < seconds; time += Dt)
            {
                var share = DeformMath.SmoothStep(0f, 0.25f, leaves ? seconds - time - 0.1f : time);
                (giver.DrawnWay, giver.DrawnGives, giver.DrawnWith) = (way * share, true, taker);
                (taker.DrawnWay, taker.DrawnGives, taker.DrawnWith) = (-way * share, false, giver);
                world.Frame(Dt);
                each?.Invoke();
            }
        }

        static float Far(FakeCharacter body, params string[] bones) => bones.Max(bone => SceneKit.Off(body, bone).Length());
        string[] ankles = ["j_asi_d_l", "j_asi_d_r"], wrists = ["j_te_l", "j_te_r"], all = ["j_kosi", "j_sebo_c", "j_kao", "j_te_l", "j_te_r", "j_asi_d_l", "j_asi_d_r"];

        // The one who gives stands: their hips draw back, level, and all the rest stays.
        {
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.BentOver);
            var (step, sudden, was, before) = (0f, 0f, Vector3.Zero, Vector3.Zero);
            var seen = 0;
            Pull(world, a, b, new Vector3(0f, 0f, -0.06f), 0.9f, () =>
            {
                var now = one.WorldNow("j_kosi");
                if (seen > 0)
                    step = MathF.Max(step, Vector3.Distance(now, was));
                if (seen > 1)
                    sudden = MathF.Max(sudden, (now - 2f * was + before).Length());
                (before, was, seen) = (was, now, seen + 1);
            });
            var (hips, feet, hands, chest, head, other) = (SceneKit.Off(one, "j_kosi"), Far(one, ankles), Far(one, wrists), Far(one, "j_sebo_c"), Far(one, "j_kao"), Far(two, all));
            t.Check($"draw back, standing: the hips of the one who gives go {Mm(hips.Length())} mm back of the 60 asked, level ({Mm(MathF.Abs(hips.Y))} mm up or down), and the one who takes is not moved ({Mm(other)} mm)",
                a.DrawnBy == 1 && hips.Length() > 0.045f && hips.Z < -0.04f && MathF.Abs(hips.Y) < 0.012f && other < 0.0005f);
            t.Check($"draw back, standing: the feet stay ({Mm(feet)} mm), the hands stay where they were ({Mm(hands)} mm), and the back leans so the chest stays within {Mm(chest)} mm and the head within {Mm(head)} mm",
                feet < 0.002f && hands < 0.004f && chest < 0.02f && head < 0.025f);
            t.Check($"draw back, standing: it comes softly, {Mm(step)} mm a frame at the most and never {Mm(sudden)} mm more than the frame before",
                step < 0.008f && sudden < 0.0015f);

            // And softly back again as the two go on.
            (step, sudden, seen) = (0f, 0f, 0);
            Pull(world, a, b, new Vector3(0f, 0f, -0.06f), 0.6f, () =>
            {
                var now = one.WorldNow("j_kosi");
                if (seen > 0)
                    step = MathF.Max(step, Vector3.Distance(now, was));
                if (seen > 1)
                    sudden = MathF.Max(sudden, (now - 2f * was + before).Length());
                (before, was, seen) = (was, now, seen + 1);
            }, leaves: true);
            a.NotDrawn();
            b.NotDrawn();
            for (var i = 0; i < 30; i++)
                world.Frame(Dt);
            t.Check($"draw back, standing: as the two go on the hips come back as softly ({Mm(step)} mm a frame, {Mm(sudden)} mm more than the frame before) to where the animation has them ({Mm(Far(one, all))} mm), and who draws is chosen anew next time",
                step < 0.008f && sudden < 0.0015f && Far(one, all) < 0.0005f && a.DrawnBy == 0 && a.DrawNow == Vector3.Zero && !a.DrawEases);
            one.Dispose();
            two.Dispose();
        }

        // A pull-out that ends at once, as with the animation it is in: the hips come back softly all the same, and feet, hands and shoulders are let go as softly.
        {
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.BentOver);
            Pull(world, a, b, new Vector3(0f, 0f, -0.06f), 0.9f);
            var (drawn, step, sudden, feet, hands, head, headStep) = (SceneKit.Off(one, "j_kosi").Length(), 0f, 0f, 0f, 0f, 0f, 0f);
            var (was, before, headWas) = (one.WorldNow("j_kosi"), one.WorldNow("j_kosi"), one.WorldNow("j_kao"));
            for (var i = 0; i < 60; i++)
            {
                a.NotDrawn();
                b.NotDrawn();
                world.Frame(Dt);
                var (now, headNow) = (one.WorldNow("j_kosi"), one.WorldNow("j_kao"));
                (step, sudden) = (MathF.Max(step, Vector3.Distance(now, was)), MathF.Max(sudden, (now - 2f * was + before).Length()));
                (feet, hands, head, headStep) = (MathF.Max(feet, Far(one, ankles)), MathF.Max(hands, Far(one, wrists)), MathF.Max(head, Far(one, "j_kao")), MathF.Max(headStep, Vector3.Distance(headNow, headWas)));
                (before, was, headWas) = (was, now, headNow);
            }

            t.Check($"draw back, ended at once: from {Mm(drawn)} mm the hips come back at {Mm(step)} mm a frame at the most, never {Mm(sudden)} mm more than the frame before; on the way the feet stay within {Mm(feet)} mm, the hands within {Mm(hands)} mm and the head within {Mm(head)} mm ({Mm(headStep)} mm a frame), and it ends where the animation has it ({Mm(Far(one, all))} mm)",
                drawn > 0.045f && step < 0.008f && sudden < 0.005f && feet < 0.002f && hands < 0.006f && head < 0.025f && headStep < 0.004f && Far(one, all) < 0.0005f && !a.DrawEases);
            one.Dispose();
            two.Dispose();
        }

        // And one that begins as what plays the animation eases it, at thirty frames a second: the first step is a large part of it there, and the hips still set off softly.
        {
            const float Slow = 1f / 30f;
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.BentOver);
            var (share, velocity, step, sudden, seen) = (0f, 0f, 0f, 0f, 0);
            var (was, before) = (Vector3.Zero, Vector3.Zero);
            for (var time = 0f; time < 0.9f; time += Slow)
            {
                share = DeformMath.Ease(share, 1f, ref velocity, Slow, 0.25f);
                (a.DrawnWay, a.DrawnGives, a.DrawnWith) = (new Vector3(0f, 0f, -0.1f) * share, true, b);
                (b.DrawnWay, b.DrawnGives, b.DrawnWith) = (new Vector3(0f, 0f, 0.1f) * share, false, a);
                world.Frame(Slow);
                var now = one.WorldNow("j_kosi");
                if (seen > 0)
                    step = MathF.Max(step, Vector3.Distance(now, was));
                if (seen > 1)
                    sudden = MathF.Max(sudden, (now - 2f * was + before).Length());
                (before, was, seen) = (was, now, seen + 1);
            }

            t.Check($"draw back, eased as the animation eases it, at 30 frames a second: the hips go {Mm(SceneKit.Off(one, "j_kosi").Length())} mm of the 100 asked, {Mm(step)} mm a frame at the most and never {Mm(sudden)} mm more than the frame before",
                SceneKit.Off(one, "j_kosi").Length() > 0.06f && step < 0.02f && sudden < 0.006f);
            one.Dispose();
            two.Dispose();
        }

        // The one who gives is made anew by the game for half a second: nobody says the pull-out then, and the other one's hips stay drawn. Gone for longer, they come back.
        {
            var (world, a, b, one, two) = Two(Stance.OnBack, Stance.AllFours);
            var way = new Vector3(0f, -0.02f, -0.045f);
            Pull(world, a, b, way, 0.9f);
            var (drawn, least, step, was) = (SceneKit.Off(two, "j_kosi").Length(), float.MaxValue, 0f, two.WorldNow("j_kosi"));
            void Goes(int frames, bool away)
            {
                for (var i = 0; i < frames; i++)
                {
                    a.NotDrawn();
                    if (!away)
                        (a.DrawnWay, a.DrawnGives, a.DrawnWith) = (way, true, b);
                    (b.DrawnWay, b.DrawnGives, b.DrawnWith) = (-way, false, a);
                    world.Frame(Dt);
                    var now = two.WorldNow("j_kosi");
                    (least, step, was) = (MathF.Min(least, SceneKit.Off(two, "j_kosi").Length()), MathF.Max(step, Vector3.Distance(now, was)), now);
                }
            }

            world.Away.Add(one);
            Goes(30, away: true);
            world.Away.Remove(one);
            Goes(30, away: false);
            t.Check($"draw back, the one who gives made anew for half a second: the other one's hips stay drawn, {Mm(least)} mm at the least of the {Mm(drawn)} they were, {Mm(step)} mm a frame at the most, and who draws stays as it was",
                a.DrawnBy == 2 && drawn > 0.02f && least > drawn - 0.002f && step < 0.001f);

            world.Away.Add(one);
            Goes(90, away: true);
            t.Check($"draw back, the one who gives gone for longer: the other one's hips are back where the animation has them ({Mm(SceneKit.Off(two, "j_kosi").Length())} mm), softly ({Mm(step)} mm a frame at the most)",
                a.DrawnBy == 0 && SceneKit.Off(two, "j_kosi").Length() < 0.001f && step < 0.008f);
            world.Away.Remove(one);
            one.Dispose();
            two.Dispose();
        }

        // On all fours it is the knees and the hands that stay.
        {
            var (world, a, b, one, two) = Two(Stance.AllFours, Stance.BentOver);
            Pull(world, a, b, new Vector3(0f, 0f, -0.05f), 0.9f);
            var (hips, knees, hands, feet) = (SceneKit.Off(one, "j_kosi").Length(), MathF.Max(LegOff(one, "j_asi_b", "l"), LegOff(one, "j_asi_b", "r")), Far(one, wrists), Far(one, ankles));
            var (chest, head) = (Far(one, "j_sebo_c"), Far(one, "j_kao"));
            // Back along a level back is along it: the hips go no further than a back gives, so chest and head do not go with them.
            t.Check($"draw back, on all fours: the hips go {Mm(hips)} mm back round the knees, as far as a back gives along itself, the chest {Mm(chest)} and the head {Mm(head)} with them; the knees stay ({Mm(knees)} mm) as the feet ({Mm(feet)} mm) and the hands on the ground do ({Mm(hands)} mm)",
                a.DrawnBy == 1 && hips > 0.022f && hips < 0.034f && chest < 0.022f && head < 0.022f && knees < 0.004f && feet < 0.004f && hands < 0.004f);
            one.Dispose();
            two.Dispose();
        }

        // Who gives lies: then the other one draws the hips away, the other way.
        {
            var (world, a, b, one, two) = Two(Stance.OnBack, Stance.AllFours);
            Pull(world, a, b, new Vector3(0f, -0.02f, -0.045f), 0.9f);
            var (lying, hips, knees, hands) = (Far(one, all), SceneKit.Off(two, "j_kosi"), MathF.Max(LegOff(two, "j_asi_b", "l"), LegOff(two, "j_asi_b", "r")), Far(two, wrists));
            t.Check($"draw back, the one who gives lying: the one who takes draws the hips away instead, {Mm(hips.Length())} mm the other way, knees ({Mm(knees)} mm) and hands ({Mm(hands)} mm) where they were, and the one who lies is not moved ({Mm(lying)} mm)",
                a.DrawnBy == 2 && hips.Length() > 0.02f && hips.Z > 0.017f && knees < 0.004f && hands < 0.006f && lying < 0.0005f);
            one.Dispose();
            two.Dispose();
        }

        // Neither stands nor kneels: nobody is moved at all.
        {
            var (world, a, b, one, two) = Two(Stance.OnBack, Stance.HeldUp);
            Pull(world, a, b, new Vector3(0f, 0f, -0.08f), 0.9f);
            t.Check($"draw back, one lying and one held up: nobody draws, and nobody is moved ({Mm(MathF.Max(Far(one, all), Far(two, all)))} mm)",
                a.DrawnBy == 3 && Far(one, all) < 0.0005f && Far(two, all) < 0.0005f);
            one.Dispose();
            two.Dispose();
        }

        // Down, for one who stands upright with the knees a little bent, as legs are that stand: the knees bend more and the feet stay.
        {
            var (world, a, b, one, two) = Two(Stance.Stride, Stance.HeldUp);
            Pull(world, a, b, new Vector3(0f, -0.045f, -0.02f), 0.9f);
            var (hips, feet) = (SceneKit.Off(one, "j_kosi"), Far(one, ankles));
            t.Check($"draw back, down: one who stands upright goes {Mm(-hips.Y)} mm down on bending knees and {Mm(-hips.Z)} mm back, the feet where they were ({Mm(feet)} mm)",
                a is { DrawnBy: 1, DrawnDown: true } && hips.Y < -0.02f && hips.Z < -0.008f && feet < 0.003f);
            one.Dispose();
            two.Dispose();
        }

        // With both knees locked nothing gives downward, as with a stroke: no knee snaps out for it, and the feet stay all the same.
        {
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.HeldUp);
            // Frame by frame, not only at the end: a knee that snaps out and settles again would not show there.
            var (bendStep, bendMost, bendWas) = (0f, 0f, (L: KneeBend(one, "l"), R: KneeBend(one, "r")));
            Pull(world, a, b, new Vector3(0f, -0.045f, -0.02f), 0.9f, () =>
            {
                var now = (L: KneeBend(one, "l"), R: KneeBend(one, "r"));
                bendStep = MathF.Max(bendStep, MathF.Max(MathF.Abs(now.L - bendWas.L), MathF.Abs(now.R - bendWas.R)));
                bendMost = MathF.Max(bendMost, MathF.Max(MathF.Abs(now.L - KneeBend(one, "l", animated: true)), MathF.Abs(now.R - KneeBend(one, "r", animated: true))));
                bendWas = now;
            });
            var (hips, feet) = (SceneKit.Off(one, "j_kosi"), Far(one, ankles));
            var knees = MathF.Max(MathF.Abs(KneeBend(one, "l") - KneeBend(one, "l", animated: true)), MathF.Abs(KneeBend(one, "r") - KneeBend(one, "r", animated: true)));
            t.Check($"draw back, down, with locked knees: no knee snaps out for it ({knees:F1} degrees more or less bent at the end, {bendMost:F1} at the most on the way, {bendStep:F2} a frame), the hips go {Mm(-hips.Y)} mm down and {Mm(-hips.Z)} mm back, the feet where they were ({Mm(feet)} mm)",
                a.DrawnBy == 1 && knees < 2f && bendMost < 2f && bendStep < 0.5f && hips.Y > -0.003f && feet < 0.003f);

            // The animation goes on to legs that stand in a stride, knees a little bent, in one frame: what the legs let is another thing at once, and the hips go there
            // softly. And on to legs with nothing under them: who draws stays who it was, for as long as the pull-out lasts.
            var way = new Vector3(0f, -0.045f, -0.02f);
            var (step, was) = (0f, SceneKit.Off(one, "j_kosi"));
            void Held(int frames)
            {
                for (var i = 0; i < frames; i++)
                {
                    (a.DrawnWay, a.DrawnGives, a.DrawnWith) = (way, true, b);
                    (b.DrawnWay, b.DrawnGives, b.DrawnWith) = (-way, false, a);
                    world.Frame(Dt);
                    var now = SceneKit.Off(one, "j_kosi");
                    (step, was) = (MathF.Max(step, Vector3.Distance(now, was)), now);
                }
            }

            foreach (var (side, swung) in new[] { ("l", -20f), ("r", 20f) })
            {
                bool Leg(string bone) => OfLeg(bone) && bone.EndsWith($"_{side}", StringComparison.Ordinal);
                Pitch(one, one.Rest($"j_asi_a_{side}").Pos, swung, Leg);
                Pitch(one, one.Rest($"j_asi_b_{side}").Pos, 12f, bone => Leg(bone) && BelowKnee(bone));
            }

            Held(45);
            var down = SceneKit.Off(one, "j_kosi");
            t.Check($"draw back, the animation goes on to other legs in one frame: the hips, {Mm(-hips.Y)} mm down before, go on to {Mm(-down.Y)} mm down at {Mm(step)} mm a frame at the most, the feet where the animation now has them ({Mm(Far(one, ankles))} mm)",
                down.Y < hips.Y - 0.015f && step < 0.008f && Far(one, ankles) < 0.003f && a.DrawnBy == 1);

            // Both legs up before it, so that neither carries anything by now: chosen anew, nobody would draw.
            Pitch(one, new Vector3(0f, 0.86f, 0f), -90f, OfLeg);
            var (fresh, freshWhy) = (1f, string.Empty);
            world.AfterStep = () => fresh = LinkEngine.Draws(a, way, out _, out freshWhy);
            Held(20);
            world.AfterStep = null;
            t.Check($"draw back, the animation goes on to legs that carry nothing (chosen now it would draw {fresh:F2} of it: {freshWhy}): who draws stays who it was (the one who gives: {a.DrawnBy == 1})", a.DrawnBy == 1 && fresh == 0f);
            one.Dispose();
            two.Dispose();
        }

        // Asked for all at once, as nothing that plays an animation does: the hips set off softly all the same, and take their time.
        {
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.BentOver);
            var (step, first, half, was) = (0f, 0f, -1, one.WorldNow("j_kosi"));
            for (var i = 0; i < 54; i++)
            {
                (a.DrawnWay, a.DrawnGives, a.DrawnWith) = (new Vector3(0f, 0f, -0.06f), true, b);
                (b.DrawnWay, b.DrawnGives, b.DrawnWith) = (new Vector3(0f, 0f, 0.06f), false, a);
                world.Frame(Dt);
                var now = one.WorldNow("j_kosi");
                (step, first, was) = (MathF.Max(step, Vector3.Distance(now, was)), i == 0 ? Vector3.Distance(now, was) : first, now);
                if (half < 0 && SceneKit.Off(one, "j_kosi").Length() > 0.03f)
                    half = i;
            }

            t.Check($"draw back, asked for all at once: the hips go {Mm(first)} mm in the first frame, {Mm(step)} mm a frame at the most, and are half way after {half} frames; in the end {Mm(SceneKit.Off(one, "j_kosi").Length())} mm of the 60",
                first < 0.005f && step < 0.008f && half >= 6 && SceneKit.Off(one, "j_kosi").Length() > 0.045f);
            one.Dispose();
            two.Dispose();
        }

        // With something really in and strokes going on: the hips of the one who takes it still go with every stroke, the back coming after as ever, while the draw's share of
        // it stays out of the shoulders.
        {
            (float Low, float High, float ChestLow, float ChestHigh) Strokes(bool drawn)
            {
                using var s = Taken(Stance.Standing);
                // The one whose it is has nothing under the feet here, so it is the other one's hips that draw.
                Pitch(s.Giver, new Vector3(0f, 0.86f, 0f), -60f, OfLeg);
                s.Giver.ResetPose();
                if (drawn)
                {
                    s.Before = () =>
                    {
                        (s.A.DrawnWay, s.A.DrawnGives, s.A.DrawnWith) = (-s.Way * 0.05f, true, s.B);
                        (s.B.DrawnWay, s.B.DrawnGives, s.B.DrawnWith) = (s.Way * 0.05f, false, s.A);
                    };
                }

                var (low, high, chestLow, chestHigh) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
                s.Stroke(0.02f, 0.10f, 0.5f, 6, each: k =>
                {
                    if (k < 4 * 30)
                        return;

                    var (hips, chest) = (s.Went("j_kosi"), s.Went("j_sebo_c"));
                    (low, high, chestLow, chestHigh) = (MathF.Min(low, hips), MathF.Max(high, hips), MathF.Min(chestLow, chest), MathF.Max(chestHigh, chest));
                });
                if (drawn)
                    t.Check($"draw back, with it really in: it is the hips of the one who takes it that draw ({s.A.DrawnBy})", s.A.DrawnBy == 2);
                return (low, high, chestLow, chestHigh);
            }

            var (plain, with) = (Strokes(false), Strokes(true));
            var (swing, swingDrawn) = (plain.High - plain.Low, with.High - with.Low);
            var (chestSwing, chestSwingDrawn) = (plain.ChestHigh - plain.ChestLow, with.ChestHigh - with.ChestLow);
            var (hipsOut, chestOut) = (0.5f * (with.Low + with.High) - 0.5f * (plain.Low + plain.High), 0.5f * (with.ChestLow + with.ChestHigh) - 0.5f * (plain.ChestLow + plain.ChestHigh));
            t.Check($"draw back, with it really in and strokes going on: the hips are {Mm(hipsOut)} mm further out and still go {Mm(swingDrawn)} mm with each stroke ({Mm(swing)} without the draw); the chest is only {Mm(chestOut)} mm further and still goes {Mm(chestSwingDrawn)} mm with each ({Mm(chestSwing)} without)",
                swing > 0.004f && hipsOut > 0.03f && swingDrawn > 0.5f * swing && chestOut < 0.4f * hipsOut && chestSwingDrawn > 0.5f * chestSwing && chestSwingDrawn < 2f * chestSwing + 0.002f);
        }

        // Out of a mouth, where the one who gives cannot draw the hips: the head of the other one goes back, the back leaning for it, and hips, feet and hands stay.
        {
            // The one whose it is lies on its back before the other one, who stands; and it was in that one's mouth last.
            var one = PlugBody(new Vector3(0f, 0f, 0.7f), 180f);
            Pitch(one, new Vector3(0f, 0.86f, 0f), -90f, bone => bone != "n_root");
            Pitch(one, new Vector3(0f, 0.86f, 0f), -70f, OfLeg);
            one.ResetPose();
            var two = Posed(Stance.Standing, Vector3.Zero, 0f);
            var world = new World { Reactions = true, HandsEnabled = false };
            var (a, b) = (world.Add(one, "Aria"), world.Add(two, "Brio"));
            b.Setup.Sockets = [PartTemplates.NewSocket(PartTemplates.Mouth)];
            (a.Setup.Holding, b.Setup.Holding, a.Setup.Hugs, b.Setup.Hugs, a.Setup.Kiss, b.Setup.Kiss, a.Setup.Jiggles, b.Setup.Jiggles) = (false, false, false, false, false, false, false, false);
            foreach (var hand in (a.Setup.Hands ?? []).Concat(b.Setup.Hands ?? []))
                hand.Touch = false;
            for (var i = 0; i < 3; i++)
                world.Frame(Dt);

            var (faced, step, sudden, was, before, seen) = (two.WorldNow("j_kao"), 0f, 0f, Vector3.Zero, Vector3.Zero, 0);
            var looked = Vector3.Transform(Vector3.UnitZ, two.Now("j_kao").Rot);
            var mouth = a.Plugs.Count > 0 && b.Sockets.Count > 0;
            for (var time = 0f; time < 0.9f; time += Dt)
            {
                var share = DeformMath.SmoothStep(0f, 0.25f, time);
                (a.DrawnWay, a.DrawnGives, a.DrawnWith) = (new Vector3(0f, 0f, 0.06f) * share, true, b);
                (b.DrawnWay, b.DrawnGives, b.DrawnWith) = (new Vector3(0f, 0f, -0.06f) * share, false, a);
                if (mouth)
                    a.Plugs[0].LastTarget = b.Sockets[0];
                world.Frame(Dt);
                var now = two.WorldNow("j_kao");
                if (seen > 0)
                    step = MathF.Max(step, Vector3.Distance(now, was));
                if (seen > 1)
                    sudden = MathF.Max(sudden, (now - 2f * was + before).Length());
                (before, was, seen) = (was, now, seen + 1);
            }

            var (head, hips, feet, hands, lying) = (SceneKit.Off(two, "j_kao"), Far(two, "j_kosi"), Far(two, ankles), Far(two, wrists), Far(one, "j_kosi", "j_kao", "j_asi_d_l", "j_asi_d_r"));
            var turned = Vector3.Dot(looked, Vector3.Transform(Vector3.UnitZ, two.Now("j_kao").Rot));
            t.Check($"draw back, out of a mouth: the engine has the head of the one whose mouth it is lean back (chosen: {a.DrawnBy}); it goes {Mm(-head.Z)} mm back of the 60 asked ({Mm(MathF.Abs(head.X))} mm aside), the face looking where it looked ({MathF.Acos(Math.Clamp(turned, -1f, 1f)) / DeformMath.RadiansPerDegree:F1} degrees off); hips ({Mm(hips)} mm), feet ({Mm(feet)} mm) and hands ({Mm(hands)} mm) stay, and so does the one who gives ({Mm(lying)} mm)",
                mouth && a.DrawnBy == 4 && head.Z < -0.04f && MathF.Abs(head.X) < 0.002f && turned > 0.9998f && hips < 0.0005f && feet < 0.0005f && hands < 0.004f && lying < 0.0005f);

            // And it lets go as softly where the pull-out ends at once, as with the animation it is in.
            var (back, headWas) = (0f, two.WorldNow("j_kao"));
            for (var i = 0; i < 60; i++)
            {
                a.NotDrawn();
                b.NotDrawn();
                world.Frame(Dt);
                (back, headWas) = (MathF.Max(back, Vector3.Distance(two.WorldNow("j_kao"), headWas)), two.WorldNow("j_kao"));
            }

            t.Check($"draw back, out of a mouth, ended at once: the head comes back at {Mm(back)} mm a frame at the most, to where the animation has it ({Mm(Far(two, "j_kao"))} mm)", back < 0.008f && Far(two, "j_kao") < 0.0005f && !b.LeanEases);
            t.Check($"draw back, out of a mouth: it comes softly, {Mm(step)} mm a frame at the most and never {Mm(sudden)} mm more than the frame before", step < 0.008f && sudden < 0.0015f);

            // Whose head can go so: a back that is upright leans any way across it that is not steeply down; one that is bent over only lifts; along the back none.
            using var bent = Posed(Stance.BentOver, new Vector3(2f, 0f, 0f), 0f);
            var c = world.Add(bent, "Cora");
            for (var i = 0; i < 3; i++)
                world.Frame(Dt);
            var down = Vector3.Normalize(new Vector3(0f, -0.7f, 0.7f));
            var along = Vector3.Normalize(bent.WorldNow("j_kubi") - bent.WorldNow("j_sebo_a"));
            // Asked within a step, as the engine asks: the bodies are read there.
            a.NotDrawn();
            b.NotDrawn();
            var says = (Upright: false, UprightDown: false, UprightAlong: false, BentLifts: false, BentAlong: false, BentDown: false);
            world.AfterStep = () => says = (LinkEngine.Leans(b, Vector3.UnitZ, out _), LinkEngine.Leans(b, down, out _), LinkEngine.Leans(b, Vector3.UnitY, out _),
                LinkEngine.Leans(c, Vector3.UnitY, out _), LinkEngine.Leans(c, -along, out _), LinkEngine.Leans(c, -Vector3.UnitY, out _));
            for (var i = 0; i < 40; i++)
                world.Frame(Dt);
            world.AfterStep = null;
            t.Check($"draw back, out of a mouth: an upright back leans for a way across it ({says.Upright}), not for one steeply down ({says.UprightDown}) or along itself ({says.UprightAlong}); a back bent over lifts the head ({says.BentLifts}), and does not go along itself ({says.BentAlong}) or down ({says.BentDown})",
                says is { Upright: true, UprightDown: false, UprightAlong: false, BentLifts: true, BentAlong: false, BentDown: false });

            // Where that head cannot lean the way out, as straight up along its own back: nobody draws. Its hips would take nothing out of the mouth, and were moved for nothing.
            for (var i = 0; i < 5; i++)
                world.Frame(Dt);
            var rises = new Vector3(0f, -0.06f, 0f);
            for (var time = 0f; time < 0.9f; time += Dt)
            {
                var share = DeformMath.SmoothStep(0f, 0.25f, time);
                (a.DrawnWay, a.DrawnGives, a.DrawnWith) = (rises * share, true, b);
                (b.DrawnWay, b.DrawnGives, b.DrawnWith) = (-rises * share, false, a);
                if (mouth)
                    a.Plugs[0].LastTarget = b.Sockets[0];
                world.Frame(Dt);
            }

            var said = world.Notes.LastOrDefault(n => n.Contains("for the pull-out", StringComparison.Ordinal)) ?? string.Empty;
            t.Check($"draw back, out of a mouth whose head cannot lean the way out (straight up along its back): nobody draws (chosen: {a.DrawnBy}), the hips of the one whose mouth it is are not moved ({Mm(Far(two, "j_kosi"))} mm), and the log says why",
                mouth && a.DrawnBy == 3 && Far(two, "j_kosi") < 0.0005f && Far(two, "j_kao") < 0.0005f && said.Contains("out of a mouth its hips take nothing out", StringComparison.Ordinal));
            a.NotDrawn();
            b.NotDrawn();
            one.Dispose();
            two.Dispose();
        }

        // Somebody who sits has the thighs lying: down is into what they sit on, so they do not go there.
        {
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.HeldUp, Seated);
            Pull(world, a, b, new Vector3(0f, -0.05f, -0.01f), 0.9f);
            t.Check($"draw back, down, seated: the thighs lie, so nobody goes down into the seat; nobody is moved ({Mm(MathF.Max(Far(one, all), Far(two, all)))} mm) (who draws: {a.DrawnBy})",
                a.DrawnBy == 3 && Far(one, all) < 0.0005f && Far(two, all) < 0.0005f);
            one.Dispose();
            two.Dispose();
        }

        // Seated, a way that goes a little down, as by twenty degrees: the thighs lie, so the hips draw back level and do not sink into the seat.
        {
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.HeldUp, Seated);
            var way = new Vector3(0f, -MathF.Sin(15f * DeformMath.RadiansPerDegree), -MathF.Cos(15f * DeformMath.RadiansPerDegree)) * 0.06f;
            Pull(world, a, b, way, 0.9f);
            var (hips, feet) = (SceneKit.Off(one, "j_kosi"), Far(one, ankles));
            t.Check($"draw back, seated, the way 15 degrees down: the hips go {Mm(-hips.Z)} mm back and {Mm(hips.Y)} mm up or down, never into the seat; the feet where they were ({Mm(feet)} mm) (who draws: {a.DrawnBy}, down: {a.DrawnDown})",
                a is { DrawnBy: 1, DrawnDown: false } && hips.Z < -0.03f && hips.Y > -0.001f && feet < 0.003f);
            one.Dispose();
            two.Dispose();
        }

        // Bent over, the way out runs along the back: the hips draw no further than a back gives along itself, and chest and head stay with hands and feet. Before, all of
        // the back went as far as the hips, shoulders and head with it.
        {
            var (world, a, b, one, two) = Two(Stance.BentOver, Stance.BentOver);
            Pull(world, a, b, new Vector3(0f, 0f, -0.08f), 0.9f);
            var (hips, chest, head, feet) = (SceneKit.Off(one, "j_kosi").Length(), Far(one, "j_sebo_c"), Far(one, "j_kao"), Far(one, ankles));
            var said = world.Notes.LastOrDefault(n => n.Contains("for the pull-out", StringComparison.Ordinal)) ?? string.Empty;
            t.Check($"draw back, bent over and the way along the back: the hips go {Mm(hips)} mm of the 80 asked, all of what goes across the back and a little of what goes along it; the chest {Mm(chest)} mm and the head {Mm(head)} mm, the feet {Mm(feet)} mm; the log says why (\"{said[(said.IndexOf("; the way", StringComparison.Ordinal) is var at and >= 0 ? at + 2 : 0)..]}\")",
                a.DrawnBy == 1 && hips > 0.03f && hips < 0.05f && chest < 0.45f * hips && head < 0.45f * hips && feet < 0.002f && said.Contains("along its back", StringComparison.Ordinal));
            one.Dispose();
            two.Dispose();
        }

        // Upright, the way out straight down: going down for it would take the whole body down, head and all, as a squat does. The hips go down no further than a back gives.
        {
            var (world, a, b, one, two) = Two(Stance.Stride, Stance.HeldUp);
            Pull(world, a, b, new Vector3(0f, -0.12f, 0f), 0.9f);
            var (hips, chest, head) = (SceneKit.Off(one, "j_kosi"), SceneKit.Off(one, "j_sebo_c"), SceneKit.Off(one, "j_kao"));
            t.Check($"draw back, upright and the way straight down: the hips go {Mm(-hips.Y)} mm down of the 120 asked, the chest {Mm(-chest.Y)} mm and the head {Mm(-head.Y)} mm, the feet where they were ({Mm(Far(one, ankles))} mm)",
                a.DrawnBy == 1 && hips.Y < -0.015f && hips.Y > -0.036f && chest.Y > -0.022f && head.Y > -0.022f && Far(one, ankles) < 0.003f);
            one.Dispose();
            two.Dispose();
        }

        // Kneeling and sitting back further and further toward the heels: the legs carry the body less and less, and the hips draw by as much less. Never all of it from one
        // pose and nothing from the next: that edge was at 25 in 100 of carrying, where somebody lying on its side was slid along the ground by all of it.
        {
            var (drawn, carries, said) = (new List<float>(), new List<float>(), new List<string>());
            for (var back = 40f; back <= 78f; back += 2f)
            {
                var (world, a, b, one, two) = Two(Stance.Standing, Stance.HeldUp, body => SitsBack(body, back));
                var (share, why) = (0f, string.Empty);
                world.AfterStep = () => share = LinkEngine.Draws(a, new Vector3(0f, 0f, -0.05f), out _, out why);
                world.Frame(Dt);
                world.AfterStep = null;
                Pull(world, a, b, new Vector3(0f, 0f, -0.05f), 0.9f);
                (drawn, carries) = ([.. drawn, SceneKit.Off(one, "j_kosi").Length()], [.. carries, share]);
                said.Add(why);
                one.Dispose();
                two.Dispose();
            }

            var steps = drawn.Zip(drawn.Skip(1), (x, y) => MathF.Abs(x - y)).ToList();
            var most = steps.IndexOf(steps.Max());
            t.Check($"draw back, kneeling and sitting back from 40 to 78 degrees: the hips draw {Mm(drawn[0])} mm upright and {Mm(drawn[^1])} mm sat back, never {Mm(steps.Max())} mm more from one pose to the next (from {40 + 2 * most} to {42 + 2 * most} degrees, its legs {said[most]} and then {said[most + 1]})",
                drawn[0] > 0.03f && drawn[^1] < 0.002f && steps.Max() < 0.016f && carries[0] > 0.99f && carries[^1] == 0f);
        }

        // Held up off the ground by more and more, its legs before it: they carry the body less and less, down to nothing. How much its hips may draw goes down with that, and
        // never from all of the way to none between two heights a centimetre apart: that edge was at 25 in 100 of carrying.
        {
            var (shares, words, drawnBy) = (new List<float>(), new List<string>(), new List<float>());
            for (var up = 0.10f; up <= 0.351f; up += 0.01f)
            {
                var raised = up;
                var (world, a, b, one, two) = Two(Stance.Standing, Stance.HeldUp, body =>
                {
                    Pitch(body, new Vector3(0f, 0.86f, 0f), -50f, OfLeg);
                    Lower(body, 0.35f - raised);
                });
                var (share, why) = (0f, string.Empty);
                world.AfterStep = () => share = LinkEngine.Draws(a, new Vector3(0f, 0f, 0.05f), out _, out why);
                world.Frame(Dt);
                world.AfterStep = null;
                Pull(world, a, b, new Vector3(0f, 0f, 0.05f), 0.9f);
                (shares, words, drawnBy) = ([.. shares, share], [.. words, why], [.. drawnBy, a.DrawnBy == 1 ? SceneKit.Off(one, "j_kosi").Length() : 0f]);
                one.Dispose();
                two.Dispose();
            }

            var steps = shares.Zip(shares.Skip(1), (x, y) => MathF.Abs(x - y)).ToList();
            var most = steps.IndexOf(steps.Max());
            var drawSteps = drawnBy.Zip(drawnBy.Skip(1), (x, y) => MathF.Abs(x - y)).Max();
            t.Check($"draw back, held up higher and higher off the ground: its hips may draw {shares[0]:F2} of the way standing and {shares[^1]:F2} held up, never {steps.Max():F2} more from one centimetre to the next ({words[most]}, then {words[most + 1]}); drawn {Mm(drawnBy[0])} mm to {Mm(drawnBy[^1])} mm, never {Mm(drawSteps)} mm more",
                shares[0] > 0.99f && shares[^1] == 0f && steps.Max() < 0.3f && drawSteps < 0.02f);
        }

        // A leg the animation takes off the ground in one frame while the hips are drawn: what it carries goes from all to nothing at once, and its foot goes over softly all the
        // same, kept where the animation has it as far as the leg reaches.
        {
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.BentOver);
            var way = new Vector3(0f, 0f, -0.06f);
            Pull(world, a, b, way, 0.9f);
            var (step, was) = (0f, SceneKit.Off(one, "j_asi_d_l"));
            static bool Left(string bone) => OfLeg(bone) && bone.EndsWith("_l", StringComparison.Ordinal);
            for (var i = 0; i < 40; i++)
            {
                if (i == 1)
                    Pitch(one, one.Rest("j_asi_a_l").Pos, -60f, Left);
                (a.DrawnWay, a.DrawnGives, a.DrawnWith) = (way, true, b);
                (b.DrawnWay, b.DrawnGives, b.DrawnWith) = (-way, false, a);
                world.Frame(Dt);
                var now = SceneKit.Off(one, "j_asi_d_l");
                (step, was) = (MathF.Max(step, Vector3.Distance(now, was)), now);
            }

            t.Check($"draw back, a leg taken off the ground in one frame while the hips are drawn: its foot goes at most {Mm(step)} mm a frame against where the animation has it, and ends {Mm(was.Length())} mm from there; the hips stay drawn ({Mm(SceneKit.Off(one, "j_kosi").Length())} mm)",
                step < 0.008f && SceneKit.Off(one, "j_kosi").Length() > 0.04f);
            one.Dispose();
            two.Dispose();
        }

        // Standing on one leg, the other up before it with its knee bent: that one carries nothing, and its foot stays where the animation has it all the same, the knee bending for
        // it. Before, it went along with the hips, all of the way.
        {
            var (world, a, b, one, two) = Two(Stance.Standing, Stance.BentOver, body =>
            {
                static bool Right(string bone) => OfLeg(bone) && bone.EndsWith("_r", StringComparison.Ordinal);
                Pitch(body, body.Rest("j_asi_a_r").Pos, -55f, Right);
                var knee = body.Rest("j_asi_a_r").Pos + Vector3.Transform(body.Rest("j_asi_b_r").Pos - body.Rest("j_asi_a_r").Pos, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -55f * DeformMath.RadiansPerDegree));
                Pitch(body, knee, 70f, bone => Right(bone) && BelowKnee(bone));
            });
            Pull(world, a, b, new Vector3(0f, 0f, -0.06f), 0.9f);
            var (hips, up, stands) = (SceneKit.Off(one, "j_kosi").Length(), SceneKit.Off(one, "j_asi_d_r").Length(), SceneKit.Off(one, "j_asi_d_l").Length());
            t.Check($"draw back, on one leg with the other up before it: the hips go {Mm(hips)} mm, the foot that stands stays ({Mm(stands)} mm), and the one in the air too ({Mm(up)} mm)",
                a.DrawnBy == 1 && hips > 0.04f && stands < 0.002f && up < 0.006f);
            one.Dispose();
            two.Dispose();
        }

        // The one who takes it stands before the one who gives, their back to them, a hand put back on the giver's hip: that hand goes along as those hips draw back, and the
        // other hand, at its own side, stays.
        {
            var one = Posed(Stance.Standing, new Vector3(0f, 0f, -0.2f), 0f);
            var two = Posed(Stance.Standing, Vector3.Zero, 0f, body =>
            {
                // The elbow bent, as an arm is that rests a hand somewhere: it has room to stretch.
                BendElbow(body, "r", 60f);
                var (shoulder, wrist) = (body.Rest("j_ude_a_r").Pos, body.Rest("j_te_r").Pos);
                var hip = new Vector3(MathF.Sign(shoulder.X) * 0.13f, 0.9f, -0.2f);
                Turn(body, shoulder, DeformMath.FromTo(Vector3.Normalize(wrist - shoulder), Vector3.Normalize(hip - shoulder)), WithAllOn(body, "j_ude_a_r").Contains);
            });
            var world = new World { Reactions = true, HandsEnabled = false };
            var (a, b) = (world.Add(one, "Aria"), world.Add(two, "Brio"));
            (a.Setup.Holding, b.Setup.Holding, a.Setup.Hugs, b.Setup.Hugs, a.Setup.Kiss, b.Setup.Kiss, a.Setup.Jiggles, b.Setup.Jiggles) = (false, false, false, false, false, false, false, false);
            foreach (var hand in (a.Setup.Hands ?? []).Concat(b.Setup.Hands ?? []))
                hand.Touch = false;
            world.Run(3);
            var onHip = Vector3.Distance(two.WorldNow("j_te_r"), one.WorldNow("j_kosi"));
            Pull(world, a, b, new Vector3(0f, 0f, -0.06f), 0.9f);
            var (hips, onIt, side) = (SceneKit.Off(one, "j_kosi"), SceneKit.Off(two, "j_te_r"), SceneKit.Off(two, "j_te_l").Length());
            var goes = Vector3.Dot(onIt, Vector3.Normalize(hips));
            t.Check($"draw back, a hand of the other one on the hip that draws ({onHip * 100f:F0} cm from those hips): it goes {Mm(goes)} mm of the {Mm(hips.Length())} the hips go, and the other hand at its side stays ({Mm(side)} mm)",
                a.DrawnBy == 1 && hips.Length() > 0.04f && goes > 0.8f * hips.Length() && side < 0.001f);
            one.Dispose();
            two.Dispose();
        }

        // Pulled out while the two are pressed deep together: the hips of the one who takes it are along with the press, and its hands went with them. As the draw begins the
        // hands go back to where the animation has them no faster than the hips set off: never in a frame or two, with the hips still where they were.
        {
            using var s = Taken(Stance.Standing);
            Pitch(s.Giver, new Vector3(0f, 0.86f, 0f), -60f, OfLeg);
            s.Giver.ResetPose();
            s.Glide(0.10f, -0.02f, 40);
            s.Hold(-0.02f, 60);
            var along = s.B.Along.Length();
            Vector3[] Hands() => [SceneKit.Off(s.Taker, "j_te_l"), SceneKit.Off(s.Taker, "j_te_r")];
            var (step, was, first, hipsStep, hipsWas, back) = (0f, Hands(), Hands(), 0f, s.Taker.WorldNow("j_kosi"), -1);
            for (var k = 0; k < 60; k++)
            {
                var share = DeformMath.SmoothStep(0f, 0.25f, k / 60f);
                s.Before = () =>
                {
                    (s.A.DrawnWay, s.A.DrawnGives, s.A.DrawnWith) = (-s.Way * 0.05f * share, true, s.B);
                    (s.B.DrawnWay, s.B.DrawnGives, s.B.DrawnWith) = (s.Way * 0.05f * share, false, s.A);
                };
                s.Hold(-0.02f, 1);
                var now = Hands();
                (step, was) = (MathF.Max(step, MathF.Max(Vector3.Distance(now[0], was[0]), Vector3.Distance(now[1], was[1]))), now);
                (hipsStep, hipsWas) = (MathF.Max(hipsStep, Vector3.Distance(s.Taker.WorldNow("j_kosi"), hipsWas)), s.Taker.WorldNow("j_kosi"));
                if (back < 0 && MathF.Max(now[0].Length(), now[1].Length()) < 0.1f * MathF.Max(first[0].Length(), first[1].Length()))
                    back = k;
            }

            t.Check($"draw back, begun with the hips along with the press ({Mm(along)} mm): the hands of the one who draws, {Mm(MathF.Max(first[0].Length(), first[1].Length()))} mm off where the animation has them, go back over {back} frames, {Mm(step)} mm a frame at the most, as the hips set off ({Mm(hipsStep)} mm a frame at the most), to {Mm(MathF.Max(was[0].Length(), was[1].Length()))} mm (drawn by: {s.A.DrawnBy})",
                s.A.DrawnBy == 2 && along > 0.004f && back >= 10 && step < 0.005f && MathF.Max(was[0].Length(), was[1].Length()) < 0.004f);
        }

        // A real pull-out with something in, the one who gives on its legs: strokes, then kept out as the menu's pull-out has it and the hips drawn by how much is still in, as what
        // plays the animation says it. It comes out, nothing jumps on the way, nothing of it is in the body, and once the two go on all is back as the animation has it.
        {
            using var s = Taken(Stance.BentOver);
            var plug = s.A.Plugs[0];
            s.Stroke(0.02f, 0.10f, 0.5f, 3);
            s.Glide(0.10f, 0.03f, 30);
            s.Hold(0.03f, 30);
            var (deep, wasIn) = (plug.Depth, plug.Target != null && plug.Depth > 0.03f);
            var (jump, sudden, was, before, outAt, inside) = (0f, 0f, s.Giver.WorldNow("j_kosi"), s.Giver.WorldNow("j_kosi"), -1, float.MinValue);
            s.A.KeepOut = s.B;
            for (var k = 0; k < 90; k++)
            {
                var way = -s.Way * (deep + 0.02f) * DeformMath.SmoothStep(0f, 0.25f, k / 60f);
                s.Before = () =>
                {
                    (s.A.DrawnWay, s.A.DrawnGives, s.A.DrawnWith) = (way, true, s.B);
                    (s.B.DrawnWay, s.B.DrawnGives, s.B.DrawnWith) = (-way, false, s.A);
                };
                s.Hold(0.03f, 1);
                var now = s.Giver.WorldNow("j_kosi");
                (jump, sudden, before, was) = (MathF.Max(jump, Vector3.Distance(now, was)), MathF.Max(sudden, (now - 2f * was + before).Length()), was, now);
                if (outAt < 0 && plug.Target == null)
                    outAt = k;
                if (k >= 45)
                {
                    foreach (var point in ChainOf(s.Giver))
                        inside = MathF.Max(inside, InsideTrunk(s.Taker, point));
                }
            }

            var drew = SceneKit.Off(s.Giver, "j_kosi").Length();
            t.Check($"draw back, a real pull-out with {Mm(deep)} mm in, the one who gives standing: it draws its hips {Mm(drew)} mm (chosen: {s.A.DrawnBy}), the plug is out after {outAt} frames, at most {Mm(inside)} mm of it in the body, the hips {Mm(jump)} mm a frame at the most and never {Mm(sudden)} mm more than the frame before",
                wasIn && s.A.DrawnBy == 1 && drew > 0.8f * deep && outAt is >= 0 and < 45 && plug.Target == null && inside < 0.004f && jump < 0.015f && sudden < 0.002f);

            s.Before = () =>
            {
                s.A.NotDrawn();
                s.B.NotDrawn();
            };
            s.A.KeepOut = null;
            s.Hold(0.03f, 120);
            t.Check($"draw back, a real pull-out, and the two go on: the hips are back where the animation has them ({Mm(SceneKit.Off(s.Giver, "j_kosi").Length())} mm) and it is in again ({plug.Target != null})",
                SceneKit.Off(s.Giver, "j_kosi").Length() < 0.001f && plug.Target != null && !s.A.DrawEases);
        }
    }

    /// <summary> Seated on something as high as the knees: the thighs forward and level, the shins down, and all of it lower by the thighs' length. </summary>
    private static void Seated(FakeCharacter body)
    {
        var (hipAt, kneeAt) = (new Vector3(0f, 0.86f, 0f), body.Rest("j_asi_b_l").Pos);
        Pitch(body, hipAt, -90f, OfLeg);
        var knee = hipAt + Vector3.Transform(kneeAt - hipAt, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -90f * DeformMath.RadiansPerDegree));
        Pitch(body, new Vector3(0f, knee.Y, knee.Z), 90f, BelowKnee);
        Lower(body, hipAt.Y - kneeAt.Y);
    }

    /// <summary> On its knees, the shins back along the ground, sitting back toward the heels: the thighs this many degrees back from upright, the trunk upright, the knees on the ground. </summary>
    private static void SitsBack(FakeCharacter body, float degrees)
    {
        var (hip, knee) = (new Vector3(0f, 0.86f, 0f), body.Rest("j_asi_b_l").Pos);
        Pitch(body, knee, 90f, BelowKnee);
        // All above the knees leans back about them, and the trunk comes upright again about the hips where they are then.
        static bool Above(string bone) => bone != "n_root" && !BelowKnee(bone) && !bone.StartsWith("j_asi_b_", StringComparison.Ordinal);
        Pitch(body, new Vector3(0f, knee.Y, knee.Z), -degrees, Above);
        var hipNow = new Vector3(0f, knee.Y, knee.Z) + Vector3.Transform(hip - new Vector3(0f, knee.Y, knee.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitX, -degrees * DeformMath.RadiansPerDegree));
        Pitch(body, hipNow, degrees, bone => bone != "n_root" && !OfLeg(bone));
        Lower(body, knee.Y - 0.05f);
    }

    /// <summary> Every bone but the root this much lower. </summary>
    private static void Lower(FakeCharacter body, float by)
    {
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (bone.Name != "n_root")
                    bone.Pos -= new Vector3(0f, by, 0f);
            }
        }
    }
}
