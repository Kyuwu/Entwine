using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> What came of a thing in one hand of a saved real body: how far the four fingertips' last parts are from the handle's skin (less than nothing: in it), the least a joint
    /// was closed, how far the handle moved against the wrist from frame to frame, and in how many of the frames the hand held it. </summary>
    private sealed record Carried(string What, float Loosest, float Deepest, float Rocks, float Holds);

    /// <summary> "carry-saved FOLDER... [each=N]": the dildo, the model with a handle, in either hand of every saved real body, in the animation it was saved in, at sizes and frame rates drawn by lot. </summary>
    internal static int CarrySaved(string[] args)
    {
        var each = args.FirstOrDefault(a => a.StartsWith("each=", StringComparison.Ordinal)) is { } n ? int.Parse(n[5..]) : 3;
        var all = new List<Carried>();
        var free = 0;
        foreach (var folder in args.Where(Directory.Exists))
        {
            var scene = ReadScene(folder);
            var random = new Random(7);
            for (var who = 0; who < scene.Bodies.Count; who++)
            {
                for (var k = 0; k < each * 4; k++)
                {
                    var model = OrbiterModels.Of("dildo");
                    if (CarryOnce(scene, folder, who, k % 2 == 0, model, random) is { } one)
                        all.Add(one);
                    else
                        free++;
                }
            }
        }

        if (all.Count == 0)
        {
            Console.WriteLine("nothing was held: no scenes, or no hand was free");
            return 1;
        }

        static float At(IEnumerable<float> values, float share)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            return sorted[(int)MathF.Round((sorted.Length - 1) * share)];
        }

        Console.WriteLine(FormattableString.Invariant($"{all.Count} hands with a handle in them, {free} not free or without fingers"));
        Console.WriteLine(FormattableString.Invariant($"  the loosest finger off the handle: {At(all.Select(c => c.Loosest), 0.5f) * 1000f:F1} mm usually, {At(all.Select(c => c.Loosest), 0.95f) * 1000f:F1} in the hardest of twenty, {At(all.Select(c => c.Loosest), 1f) * 1000f:F1} at the most"));
        Console.WriteLine(FormattableString.Invariant($"  the deepest finger in it: {At(all.Select(c => -c.Deepest), 0.5f) * 1000f:F1} mm usually, {At(all.Select(c => -c.Deepest), 0.95f) * 1000f:F1}, {At(all.Select(c => -c.Deepest), 1f) * 1000f:F1}"));
        Console.WriteLine(FormattableString.Invariant($"  the handle against the wrist from frame to frame: {At(all.Select(c => c.Rocks), 0.95f) * 1000f:F2} mm in the hardest of twenty, {At(all.Select(c => c.Rocks), 1f) * 1000f:F2} at the most; held in {all.Average(c => c.Holds):P0} of the frames"));
        foreach (var worst in all.OrderByDescending(c => c.Loosest).Take(4).Concat(all.OrderBy(c => c.Deepest).Take(4)))
            Console.WriteLine(FormattableString.Invariant($"    {worst.What}: loosest {worst.Loosest * 1000f:F1} mm, deepest {-worst.Deepest * 1000f:F1} mm, rocks {worst.Rocks * 1000f:F2} mm"));
        return 0;
    }

    private static Carried? CarryOnce(SavedScene scene, string folder, int who, bool right, OrbiterModel model, Random random)
    {
        var (plugs, sockets) = (scene.Bodies[who].Setup.Plugs, scene.Bodies[who].Setup.Sockets);
        using var stage = new SavedStage(scene, who, random);
        (scene.Bodies[who].Setup.Plugs, scene.Bodies[who].Setup.Sockets) = (plugs, sockets);
        var engine = stage.World.Engine;
        for (var k = 0; k < 20; k++)
            stage.Step([]);
        var hand = stage.Me.Hands.Find(h => h.Standard && h.IsRight == right);
        if (hand == null || hand.FingerJoints[HandState.Index] < 2 || !LinkEngine.FreeForThing(hand))
            return null;

        var (loosest, deepest, rocks, holds, frames) = (float.MinValue, float.MaxValue, 0f, 0, 0);
        Vector3? last = null;
        var clock = 0f;
        stage.World.AfterStep = () =>
        {
            frames++;
            if (!engine.Carries(hand))
            {
                last = null;
                return;
            }

            holds++;
            var editor = hand.Owner.Editor!;
            if (!editor.TryGet(hand.End, out var wrist))
                return;
            var from = Vector3.Transform(hand.CarryAt - editor.ToWorld(wrist.Pos), Quaternion.Conjugate(Quaternion.Normalize(hand.ShownWristRot)));
            if (last is { } before)
                rocks = MathF.Max(rocks, Vector3.Distance(from, before));
            last = from;
            if (clock < 1.2f)
                return;

            // Each finger's last bone and as far again past it, against the handle's middle line.
            var pad = HandGrip.PadShare * hand.PalmLength;
            for (var finger = HandState.Index; finger <= HandState.Little; finger++)
            {
                var joints = hand.FingerJoints[finger];
                if (joints < 2 || !editor.TryGet(hand.Fingers[finger * 3 + joints - 2], out var middle) || !editor.TryGet(hand.Fingers[finger * 3 + joints - 1], out var end))
                    continue;

                var (a, b) = (editor.ToWorld(middle.Pos), editor.ToWorld(end.Pos));
                var tip = b + (b - a) * 0.8f;
                var nearest = float.MaxValue;
                for (var s = 0f; s <= 1f; s += 0.1f)
                {
                    foreach (var p in (ReadOnlySpan<Vector3>)[Vector3.Lerp(a, b, s), Vector3.Lerp(b, tip, s)])
                    {
                        var off = p - hand.CarryAt;
                        nearest = MathF.Min(nearest, (off - hand.CarryAlong * Vector3.Dot(off, hand.CarryAlong)).Length());
                    }
                }

                var gap = nearest - hand.CarryRadius - pad;
                (loosest, deepest) = (MathF.Max(loosest, gap), MathF.Min(deepest, gap));
            }
        };
        while (clock < 3f)
        {
            (hand.CarryAsked, hand.CarryRadius, hand.CarryClosed) = (true, model.Grip.Radius * Math.Clamp(hand.PalmLength / LinkEngine.UsualPalm, 0.6f, 1.6f), Math.Clamp((clock - 0.4f) / Flight.Close, 0f, 1f));
            clock += stage.Step([]);
        }

        return loosest == float.MinValue ? null
            : new Carried($"{Path.GetFileName(folder)[9..]} body {who + 1} x{stage.Size:F2}, {(right ? "right" : "left")} hand, {model.Id}", loosest, deepest, rocks, holds / (float)Math.Max(1, frames));
    }
}
