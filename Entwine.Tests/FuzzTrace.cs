using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary> FarSideTests' fuzz run with notes and the first body's left hand printed between two frames ("fuzztrace SEED FROM TO"). </summary>
internal static class FuzzTrace
{
    public static void Trace(int seed, int from, int to)
    {
        var random = new Random(seed);
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.6f), 180f, 0.94f);
        using var three = FakeCharacter.WithSockets(new Vector3(0.6f, 0f, 0.3f), 260f, 1.05f);
        var (world, a, b) = FieldScene(one, two);
        var c = world.Add(three, "Third");
        c.Setup.Hugs = true;
        foreach (var id in new[] { PartTemplates.Shoulders, PartTemplates.Waist, PartTemplates.Head })
            PartTemplates.Set(c.Setup, id, true);
        foreach (var hand in c.Setup.Hands!)
            (hand.Touch, hand.TouchDistance, hand.GrabDistance) = (true, 0.15f, 0.3f);

        var bodies = new[] { one, two, three };
        var members = new[] { a, b, c };
        var pos = new[] { Vector3.Zero, new Vector3(0f, 0f, 0.6f), new Vector3(0.6f, 0f, 0.3f) };
        var yaw = new[] { 0f, 180f, 260f };
        var scale = new[] { 1f, 0.94f, 1.05f };
        var goal = (Vector3[])pos.Clone();
        var goalYaw = (float[])yaw.Clone();
        var idles = bodies.Select(x => new IdleSway(x)).ToArray();
        var wrists = bodies.Select(x => new Jumps(x, ("j_te_r", 0), ("j_te_l", 0))).ToArray();
        var elbows = bodies.Select(x => new Jumps(x, ("j_ude_b_r", 0), ("j_ude_b_l", 0))).ToArray();
        var all = wrists.Concat(elbows).ToArray();
        foreach (var j in all)
            j.Sample();

        var places = new[] { ("Brio Two", "Left thigh"), ("Brio Two", "Right shoulder"), ("Brio Two", "Head"), ("Brio Two", "Left side of the waist"), ("Third", "Left shoulder"), ("Third", "Head"), ("", "") };
        for (var k = 0; k < 40 * 60; k++)
        {
            var s = k / 60f;
            for (var i = 1; i < 3; i++)
            {
                if (random.NextDouble() < 1.0 / 150)
                {
                    var angle = (float)(random.NextDouble() * Math.PI * 2);
                    var r = 0.3f + (float)random.NextDouble() * 0.5f;
                    goal[i] = new Vector3(MathF.Sin(angle) * r, 0f, MathF.Cos(angle) * r);
                    var facing = MathF.Atan2(-goal[i].X, -goal[i].Z) * 180f / MathF.PI;
                    goalYaw[i] = facing + (float)(random.NextDouble() * 60 - 30);
                }

                var step = goal[i] - pos[i];
                var most = 0.8f / 60f;
                pos[i] += step.Length() > most ? Vector3.Normalize(step) * most : step;
                var turn = ((goalYaw[i] - yaw[i]) % 360f + 540f) % 360f - 180f;
                yaw[i] += Math.Clamp(turn, -2f, 2f);
                bodies[i].Place(pos[i], yaw[i], scale[i]);
            }

            for (var i = 0; i < 3; i++)
                idles[i].Set(new Vector3(0f, 0f, 0.03f * MathF.Sin(2f * MathF.PI * (s + i * 0.7f) / 1.83f)));

            if (random.NextDouble() < 1.0 / 240)
            {
                var hand = a.Setup.Hands![random.Next(2)];
                var (who, place) = places[random.Next(places.Length)];
                var other = a.Setup.Hands[1 - a.Setup.Hands.IndexOf(hand)];
                if (who.Length > 0 && other.PinTo == who && other.PinSpot == place)
                    (other.PinTo, other.PinSpot) = ("", "");
                (hand.PinTo, hand.PinSpot) = (who, place);
            }

            if (random.NextDouble() < 1.0 / 900)
            {
                var m = members[random.Next(3)];
                m.Setup.Hugs = !m.Setup.Hugs;
            }

            var seen = world.Notes.Count;
            world.Frame();
            foreach (var j in all)
                j.Sample();
            if (k >= from && k <= to)
            {
                for (var n = seen; n < world.Notes.Count; n++)
                    Console.WriteLine($"  {k}: {world.Notes[n]}");
                var hl = a.Hands[1];
                Console.WriteLine($"  {k}: Aria Vale L partner={(hl.Partner == null ? "-" : hl.Partner.Owner.Label + " " + hl.Partner.Setup.Name)} w={hl.Weight:F2} spot={(hl.Spot == null ? "-" : hl.Spot.Setup.Name)} wrist={one.WorldNow("j_te_l")}");
            }
        }

    }
}
