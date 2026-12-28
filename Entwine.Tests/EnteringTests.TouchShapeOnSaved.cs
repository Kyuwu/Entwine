using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "touchshape-saved FOLDER...": on the real bodies of saved scenes, how far the place touch goes by on a penis is from its skin, against one that is round its bones; and how still two fingers
    /// and the mouth are, with one body's fingers held at the other's mouth. </summary>
    public static void TouchShapeOnSaved(IEnumerable<string> folders)
    {
        foreach (var folder in folders)
        {
            var scene = ReadScene(folder);
            var name = System.IO.Path.GetFileName(folder.TrimEnd('/', '\\'));
            foreach (var body in scene.Bodies)
                ShapeOnSkin(name, scene, body);
            for (var giver = 0; giver < scene.Bodies.Count; giver++)
            {
                for (var taker = 0; taker < scene.Bodies.Count; taker++)
                {
                    if (giver != taker && !scene.Bodies[giver].NoAdult && !scene.Bodies[taker].NoAdult)
                        FingersOnSaved(name, scene.Bodies[giver], scene.Bodies[taker]);
                }
            }
        }
    }

    private static void ShapeOnSkin(string name, SavedScene scene, SavedBody body)
    {
        using var fake = FakeOf(body);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var me = world.Add(fake, "Me", body.Setup);
        world.Run(2);
        me.Surface = SkinAsInGame(scene, body, me);
        PartTemplates.SetAllow(me.Setup, PartTemplates.Shaft, Allow.Grab, true);
        world.Run(3);
        var spot = me.Spots.FirstOrDefault(s => s.IsShaft && s.Found);
        if (spot == null || me.Surface?.ShaftSample is not { Count: > 0 } sample || LinkEngine.PenisOf(me, out _) is not { } plug)
        {
            Console.WriteLine($"{name} {body.Label}: no measured penis");
            return;
        }

        var points = new Vector3[sample.Count];
        sample.Place(sample.Bones.Select(b => fake.Now(b)).ToArray(), points);
        var chain = plug.Names.Select(b => fake.WorldNow(b)).ToList();
        var onward = Vector3.Normalize(chain[^1] - chain[^2]);
        var scale = Vector3.Distance(fake.World(Vector3.UnitX), fake.World(Vector3.Zero));
        var round = plug.Names.Select(b => me.Surface.TryShaft(b, out var r) ? r * scale : 0.018f * scale).ToList();
        chain.Add(chain[^1] + onward * me.Surface.ShaftTip * scale);
        round.Add((me.Surface.ShaftTipRound > 0f ? me.Surface.ShaftTipRound : round[^1] / scale) * scale);

        static float Off(IReadOnlyList<Vector3> line, IReadOnlyList<float> thick, Vector3 p)
        {
            var best = float.MaxValue;
            for (var i = 0; i + 1 < line.Count; i++)
            {
                var ab = line[i + 1] - line[i];
                var t = Math.Clamp(Vector3.Dot(p - line[i], ab) / MathF.Max(ab.LengthSquared(), 1e-10f), 0f, 1f);
                best = MathF.Min(best, Vector3.Distance(p, line[i] + ab * t) - (thick[i] + (thick[i + 1] - thick[i]) * t));
            }

            return best;
        }

        var (now, before) = (new List<float>(), new List<float>());
        var (shaft, thickness) = (spot.ShaftWorld.Take(spot.ShaftCount).ToList(), spot.ShaftRadius.Take(spot.ShaftCount).ToList());
        var end = float.MinValue;
        for (var v = 0; v < points.Length; v++)
        {
            if (sample.Along[v] < 0.02f)
                continue;
            var at = fake.World(points[v]);
            now.Add(MathF.Abs(Off(shaft, thickness, at)));
            before.Add(MathF.Abs(Off(chain, round, at)));
            end = MathF.Max(end, Vector3.Dot(at - chain[^2], onward));
        }

        now.Sort();
        before.Sort();
        float Past(IReadOnlyList<Vector3> line, IReadOnlyList<float> thick) => line.Select((p, i) => Vector3.Dot(p - chain[^2], onward) + thick[i]).Max() - end;
        Console.WriteLine(FormattableString.Invariant($"SHAPE {name} {body.Label}: {now.Count} skin points; off the skin on average {before.Average() * 1000f:F1} -> {now.Average() * 1000f:F1} mm, 95 of 100 within {before[(int)(before.Count * 0.95f)] * 1000f:F1} -> {now[(int)(now.Count * 0.95f)] * 1000f:F1} mm; past its end {Past(chain, round) * 1000f:F1} -> {Past(shaft, thickness) * 1000f:F1} mm"));
    }

    private static void FingersOnSaved(string name, SavedBody giverBody, SavedBody takerBody)
    {
        foreach (var (height, sway, quick, rise, across, isRight) in new[]
                 {
                     (0f, 0.008f, 1f, 0f, 0f, true), (-0.012f, 0.008f, 1f, 0f, 0f, false), (-0.008f, 0.03f, 2f, 0f, 0f, true), (-0.008f, 0.045f, 3f, 0f, 0f, true),
                     (-0.008f, 0.004f, 1f, 0.2f, 0f, true), (-0.008f, 0.004f, 1f, 0.2f, 0f, false), (-0.008f, 0.004f, 1f, 0.35f, 0f, true), (-0.008f, 0.004f, 1f, -0.2f, 0f, true),
                     (-0.008f, 0.004f, 1f, 0f, 0.2f, true), (-0.008f, 0.004f, 1f, 0f, -0.2f, true), (-0.008f, 0.004f, 1f, 0.2f, 0.2f, false), (-0.008f, 0.004f, 1f, 0.2f, -0.2f, false),
                 })
        {
            using var taker = FakeOf(takerBody);
            using var giver = FakeOf(giverBody);
            // The taller stands lower, so the two mouths are level, as two who do this have them.
            var level = taker.Now("j_kao").Pos.Y - giver.Now("j_kao").Pos.Y;
            var from = new Vector3(across, rise - level, 0.42f);
            taker.Place(from, 180f, 1f);
            giver.Place(Vector3.Zero, 0f, 1f);
            var world = new World { HandsEnabled = true, Reactions = true };
            (world.Engine.AllowActs, world.Engine.AllowAdult) = (true, true);
            var (a, b) = (world.Add(giver, "Giver", giverBody.Setup), world.Add(taker, "Taker", takerBody.Setup));
            (a.IsLocal, b.Kin) = (true, Kin.Pair);
            (a.Setup.Plugs, a.Setup.Sockets, b.Setup.Plugs, a.Setup.Hugs, b.Setup.Hugs, a.Setup.Kiss, b.Setup.Kiss, a.Setup.Holding, b.Setup.Holding) = ([], [], [], false, false, false, false, false, false);
            foreach (var hand in a.Setup.Hands ?? [])
                (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);
            foreach (var hand in b.Setup.Hands ?? [])
                hand.Enabled = false;
            PartTemplates.Set(b.Setup, PartTemplates.Mouth, true);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Lips, Allow.Grab, true);
            world.Run(3);
            var spot = b.Spots.FirstOrDefault(s => s.Setup.Template == PartTemplates.Lips && s.Found);
            var socket = b.Sockets.FirstOrDefault(s => s.Setup.Template == PartTemplates.Mouth && s.Found);
            var right = a.Hands.FirstOrDefault(h => h.IsRight == isRight);
            if (spot == null || socket == null || right == null)
            {
                Console.WriteLine($"FINGERS {name} {giverBody.Label} to {takerBody.Label}: no lips or no hand");
                return;
            }

            Vector3 Lip() => Vector3.Transform(taker.Now("j_f_ulip_01_l").Pos - taker.Now("j_kao").Pos, Quaternion.Conjugate(taker.Now("j_kao").Rot));
            var rest = Lip();
            var ask = new ActAsk { Serial = 91000, Kind = ActKind.Hold, Target = b, Spot = spot, On = new Vector2(0f, height), Strength = 0.25f };
            right.Asked = ask;
            var e = socket.Enter;
            var (jawLow, jawHigh, deepLow, deepHigh, lip, hollow, turns, inFor) = (float.MaxValue, 0f, float.MaxValue, 0f, 0f, 0f, 0, 0);
            var was = false;

            // Where the middle of the two fingers passes the lips, against the edges of the upper and the lower lip as they are shown there.
            var (under, over) = (float.MaxValue, float.MaxValue);
            float Edge(string lip) => 0.5f * (Vector3.Dot(taker.Now($"{lip}_l").Pos, e.MouthFrame.Up) + Vector3.Dot(taker.Now($"{lip}_r").Pos, e.MouthFrame.Up));
            for (var frame = 0; frame < 420; frame++)
            {
                var clock = frame / 60f;
                taker.Place(from + new Vector3(sway * MathF.Sin(clock * 2.1f * quick), 0.3f * (sway - 0.008f) * MathF.Sin(clock * 2.7f * quick), sway * MathF.Sin(clock * 3.3f * quick)), 180f, 1f);
                ask.Quiet = 0f;
                world.Frame();
                if (frame == 150)
                    was = e.Fingers;
                if (frame <= 150)
                    continue;
                (turns, was) = (turns + (e.Fingers != was ? 1 : 0), e.Fingers);
                inFor += e.Fingers ? 1 : 0;
                var jaw = MathF.Abs(e.MouthJawAt) * 180f / MathF.PI;
                (jawLow, jawHigh) = (MathF.Min(jawLow, jaw), MathF.Max(jawHigh, jaw));
                (deepLow, deepHigh) = (MathF.Min(deepLow, e.FingerDepth), MathF.Max(deepHigh, e.FingerDepth));
                if (e.MouthCrossed)
                {
                    var middle = Vector3.Dot(e.MouthCrossAt, e.MouthFrame.Up);
                    (under, over) = (MathF.Min(under, Edge("j_f_ulip_02") - middle), MathF.Min(over, middle - Edge("j_f_dlip_02")));
                }

                (lip, hollow) = (MathF.Max(lip, Vector3.Distance(Lip(), rest)), MathF.Max(hollow, e.Hollow));
            }

            Console.WriteLine(FormattableString.Invariant($"FINGERS {name} {giverBody.Label} to {takerBody.Label} held {height * 1000f:F0} mm, sways {sway * 1000f:F0} mm, the face {rise * 100f:F0} cm up and {across * 100f:F0} aside, {(isRight ? "right" : "left")} hand: {(right.Act is { Fingering: true } ? "plays" : "does not play")}, in {inFor / 2.69f:F0} % of the time, {turns} times in or out; {deepLow * 1000f:F0} to {deepHigh * 1000f:F0} mm deep, jaw {jawLow:F1} to {jawHigh:F1} degrees, upper lip moved {lip * 1000f:F1} mm, cheeks {hollow:F2}, tips {right.Act?.FingerMiss * 1000f:F1} mm off; their middle {under * 1000f:F1} mm under the upper lip and {over * 1000f:F1} mm over the lower one at the least, {e.FingerThick * 1000f:F1} mm half thick"));
        }
    }
}
