using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> One stance of two real bodies for a kiss: how far their mouths are apart in height and their chests along the ground, and what came of it. </summary>
    internal readonly record struct KissStood(string Who, float High, float Apart, float Touch, bool Kissed, float Lips, float Left, float Strain, float Back, float Neck, float Head, float Up, float Down, float Legs, float LegsBefore, string Why);

    /// <summary> "kiss-grid FOLDER.. [deep]": two real bodies stand still before each other at every height and distance people stand at: does a kiss come, and how do they stand for it. </summary>
    public static void KissGrid(string[] folders, bool deep)
    {
        float[] highs = [0f, 0.10f, 0.20f, 0.28f, 0.34f, 0.40f, 0.46f, 0.52f], aparts = [0.22f, 0.26f, 0.30f, 0.34f, 0.38f, 0.42f, 0.46f, 0.50f];
        foreach (var group in KissesStood(folders, highs, aparts).GroupBy(s => s.Who))
        {
            var touch = group.Where(s => s.Kissed && float.IsFinite(s.Touch)).Select(s => s.Touch).DefaultIfEmpty(float.NaN).Average();
            Console.WriteLine(FormattableString.Invariant($"{group.Key}: chests touch at {touch * 100f:F0} cm, {group.Count(s => s.Kissed)} of {group.Count()} kiss"));
            Console.WriteLine("   mouths apart in height, down; chests apart along the ground, across: " + string.Join("  ", aparts.Select(a => $"{a * 100f,9:F0} cm")));
            foreach (var row in group.GroupBy(s => s.High).OrderBy(r => r.Key))
            {
                var line = new StringBuilder(FormattableString.Invariant($"   {row.Key * 100f,4:F0} cm "));
                foreach (var one in row.OrderBy(s => s.Apart))
                    line.Append(one.Kissed ? FormattableString.Invariant($"| {one.Back,3:F0}/{one.Neck,3:F0}/{one.Head,3:F0} ") : FormattableString.Invariant($"| - {one.Left * 100f,4:F1}cm{one.Strain,3:F0}  "));
                Console.WriteLine(line);
                if (deep)
                    Console.WriteLine("           up/down/legs " + string.Join(" ", row.OrderBy(s => s.Apart).Select(s => FormattableString.Invariant($"{s.Up * 100f,3:F0}/{s.Down * 100f,3:F0}/{s.Legs * 100f,3:F0}({s.LegsBefore * 100f,2:F0}) {s.Why}"))));
            }
        }
    }

    /// <summary> Every pair of bodies of the scenes standing still for a kiss: as high apart and as near as asked, by making the one smaller and the other bigger. </summary>
    internal static List<KissStood> KissesStood(string[] folders, float[] highs, float[] aparts, bool hugs = false)
    {
        var stood = new List<KissStood>();
        var seen = new HashSet<string>();
        foreach (var folder in folders)
        {
            var scene = ReadScene(folder);
            for (var a = 0; a < scene.Bodies.Count; a++)
            for (var b = 0; b < scene.Bodies.Count; b++)
            {
                if (a == b || !seen.Add(scene.Bodies[a].Label + " over " + scene.Bodies[b].Label))
                    continue;
                foreach (var high in highs)
                {
                    if (high == 0f && a > b)
                        continue;
                    foreach (var apart in aparts)
                        stood.Add(StandForKiss(scene, a, b, high, apart, hugs));
                }
            }
        }

        return stood;
    }

    private static unsafe KissStood StandForKiss(SavedScene scene, int a, int b, float high, float apart, bool hugs)
    {
        SavedBody[] bodies = [scene.Bodies[a], scene.Bodies[b]];
        var frame = scene.Frames.FirstOrDefault(f => f.Present[a] && f.Present[b]);
        Xform[][] pose = [frame?.Before[a] ?? bodies[0].RestModel, frame?.Before[b] ?? bodies[1].RestModel];
        float At(int who, string bone) => pose[who][bodies[who].At[bone]].Pos.Y;

        // The first is the higher one: both change alike until their mouths are as far apart as asked, about a body of 1.6 metres in the middle.
        var (mouthA, mouthB) = (At(0, "j_f_ulip_01_l"), At(1, "j_f_ulip_01_l"));
        var middle = 1.40f;
        var (sizeA, sizeB) = ((middle + 0.5f * high) / mouthA, (middle - 0.5f * high) / mouthB);
        using var one = FakeOf(bodies[0]);
        using var two = FakeOf(bodies[1]);
        var world = new World { HandsEnabled = true, Reactions = true };
        world.Engine.AllowAdult = true;
        Member[] members = [world.Add(one, "One", bodies[0].Setup), world.Add(two, "Two", bodies[1].Setup)];
        foreach (var member in members)
        {
            var setup = member.Setup;
            (setup.Kiss, setup.Hugs, setup.HugBehind, setup.HugSide, setup.Holding, setup.Plugs, setup.Sockets) = (true, hugs, false, false, false, [], []);
            foreach (var hand in setup.Hands ?? [])
                (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);
        }

        (members[0].IsLocal, members[1].Kin) = (true, Kin.Pair);

        // The chest bones that far apart along the ground, however each chest sways over its feet.
        FakeCharacter[] fakes = [one, two];
        float[] sizes = [sizeA, sizeB];
        var place = new Vector3(0f, 0f, apart);
        void Stand()
        {
            for (var i = 0; i < 2; i++)
                Pose(fakes[i], bodies[i], new Xform(i == 0 ? Vector3.Zero : place, i == 0 ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), new Vector3(sizes[i])), pose[i]);
        }

        for (var k = 0; k < 2; k++)
        {
            Stand();
            one.ResetPose();
            two.ResetPose();
            var off = two.WorldNow("j_sebo_b") - one.WorldNow("j_sebo_b");
            place += new Vector3(-off.X, 0f, apart - off.Z);
        }

        Stand();
        one.ResetPose();
        two.ResetPose();
        var legsBefore = LegsApart(one, two);
        world.Frame();
        for (var i = 0; i < 2; i++)
            members[i].Surface = SkinOf(scene, bodies[i], members[i]);
        for (var k = 0; k < 170; k++)
        {
            Stand();
            world.Frame();
        }

        if (Environment.GetEnvironmentVariable("KISS_LEGS") is { } wanted && wanted == FormattableString.Invariant($"{high * 100f:F0},{apart * 100f:F0}"))
        {
            string Legs(FakeCharacter body) => string.Join("  ", new[] { "j_kosi", "j_asi_a_l", "j_asi_b_l", "j_asi_c_l", "j_asi_d_l", "j_asi_a_r", "j_asi_b_r", "j_asi_c_r", "j_asi_d_r" }.Select(n =>
                body.WorldNow(n) is var at ? FormattableString.Invariant($"{n[2..]} {at.X * 100f:F0},{at.Y * 100f:F0},{at.Z * 100f:F0}") : string.Empty));
            var stood = (Legs(one), Legs(two));
            one.ResetPose();
            two.ResetPose();
            Console.WriteLine($"{bodies[0].Label} over {bodies[1].Label}, {wanted}; knees {members[0].KissKnees * 57.3f:F0}\n  tall  was {Legs(one)}\n        now {stood.Item1}\n  small was {Legs(two)}\n        now {stood.Item2}");
            world.Frame();
        }

        var kissed = members[0].KissPartner != null && members[0].KissWeight > 0.97f;
        Xform[][] after = [NowOf(one, bodies[0]), NowOf(two, bodies[1])];
        var (tall, small) = (BentMore(bodies[0], pose[0], after[0]), BentMore(bodies[1], pose[1], after[1]));
        var lips = Vector3.Distance(RealKiss.MouthNow(one).At, RealKiss.MouthNow(two).At);
        var worst = MathF.Abs(tall.Back) >= MathF.Abs(small.Back) ? tall : small;
        var neck = MathF.Abs(tall.Neck) >= MathF.Abs(small.Neck) ? tall.Neck : small.Neck;
        var head = MathF.Abs(tall.Head) >= MathF.Abs(small.Head) ? tall.Head : small.Head;
        // How far apart the two chest bones are along the ground when the chests just touch: both seen from the first one's neck, each along its own way to the other.
        static float Front(KissBody body) => Enumerable.Range(0, body.Rounds).Select(i => body.Chest[i].X + body.Chest[i].Z).DefaultIfEmpty(0f).Max();
        var (first, second) = world.Engine.KissSeen;
        var touch = first.Rounds > 0 && second.Rounds > 0 ? apart + Front(first) + Front(second) : float.NaN;
        return new KissStood($"{bodies[0].Label} over {bodies[1].Label}", high, apart, touch, kissed, lips, members[0].KissLeft, members[0].KissStrain, worst.Back, neck, head,
            MathF.Max(members[0].KissUp, members[1].KissUp), MathF.Min(members[0].KissUp, members[1].KissUp), LegsApart(one, two), legsBefore, kissed ? string.Empty : members[0].KissMissed.ToString());
    }

    /// <summary> How near the bones of one body's legs come to those of the other's, in metres. </summary>
    private static float LegsApart(FakeCharacter one, FakeCharacter two)
    {
        static List<(Vector3 From, Vector3 To)> Legs(FakeCharacter body)
        {
            var legs = new List<(Vector3, Vector3)>();
            foreach (var side in new[] { "l", "r" })
            {
                legs.Add((body.WorldNow("j_asi_a_" + side), body.WorldNow("j_asi_b_" + side)));
                legs.Add((body.WorldNow("j_asi_b_" + side), body.WorldNow("j_asi_c_" + side)));
                legs.Add((body.WorldNow("j_asi_c_" + side), body.WorldNow("j_asi_d_" + side)));
            }

            return legs;
        }

        var least = float.MaxValue;
        foreach (var (from, to) in Legs(one))
        foreach (var (start, end) in Legs(two))
        {
            for (var i = 0; i <= 8; i++)
            {
                var at = Vector3.Lerp(from, to, i / 8f);
                var line = end - start;
                var t = Math.Clamp(Vector3.Dot(at - start, line) / MathF.Max(line.LengthSquared(), 1e-9f), 0f, 1f);
                least = MathF.Min(least, Vector3.Distance(at, start + line * t));
            }
        }

        return least;
    }
}
