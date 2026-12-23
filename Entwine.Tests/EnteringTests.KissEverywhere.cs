using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> One kiss of two real bodies played from walking up to walking off: how it is set up, and what came of it. </summary>
    internal sealed class KissPlayed
    {
        public string What = string.Empty;
        public string Folder = string.Empty;
        public int Seed;
        public bool Kissed, Hug;
        /// <summary> How far the lips part again once they have met, in metres, before the two let go. </summary>
        public float Parted = -1f;

        public float LipsWorst, LipsMean, Shake, ShakeCome, ShakeGo, Faces, FacesWide, FacesHigh, Chests, Back, Neck, Nape, Mismatch, Left;

        /// <summary> How fast the saved animation itself turns the same bones while they kiss, in degrees a second: what the kiss has to go along with. </summary>
        public float AnimShake;
        public int Flips;

        /// <summary> What each step took while they kissed, in milliseconds, the bodies' real skins and all. </summary>
        public readonly List<float> Costs = new();
        public string ShakeOf = string.Empty, ChestOf = string.Empty, Why = string.Empty;
        public float Apart, Along;
        public bool Bowed;
    }

    /// <summary> "kiss-everywhere FOLDER.. [each=N] [seed=N] [draw=FOLDER]": the whole engine with two real bodies in the animation they were saved in, walking up to each other, kissing
    /// and walking off again, at many sizes, distances, turns and frame rates: do the lips meet and stay met, does anything shake, do faces or chests go into each other. </summary>
    public static void KissEverywhere(string[] folders, int seed, int each, string? into, int only, bool hugsOnly)
    {
        var played = KissesPlayed(folders, seed, each, only, hugsOnly);

        void Say(string word, Func<KissPlayed, float> of, float times, string unit, IEnumerable<KissPlayed> among)
        {
            var sorted = among.OrderBy(of).ToList();
            if (sorted.Count == 0)
                return;
            float At(float share) => of(sorted[(int)(share * (sorted.Count - 1))]) * times;
            Console.WriteLine(FormattableString.Invariant($"  {word,-46} usually {At(0.5f),6:F1}, hardest of twenty {At(0.95f),6:F1}, most {At(1f),6:F1} {unit}   {sorted[^1].What}"));
        }

        var kissed = played.Where(p => p.Kissed).ToList();
        foreach (var one in played.Where(p => !p.Kissed).OrderBy(p => p.Apart).Take(only >= 0 ? 0 : 40))
            Console.WriteLine($"  no kiss: {one.Why}  {one.What[..Math.Min(one.What.Length, 90)]}");
        foreach (var band in played.GroupBy(p => (int)(p.Apart / 0.05f)).OrderBy(g => g.Key))
            Console.WriteLine($"  mouths {band.Key * 5}-{band.Key * 5 + 5} cm apart in height: {band.Count(p => p.Kissed)} of {band.Count()} kiss");
        Console.WriteLine($"{played.Count} played, {kissed.Count} kissed ({kissed.Count(p => p.Hug)} in a hug); {played.Count(p => !p.Kissed && p.Bowed)} bowed without kissing");
        Say("lips apart, the worst moment", p => p.LipsWorst, 100f, "cm", kissed);
        Say("lips apart, on average", p => p.LipsMean, 100f, "cm", kissed);
        Say("lips part again once they met", p => p.Parted, 100f, "cm", kissed);
        Say("fastest turn while kissing", p => p.Shake, 1f, "deg/s", kissed);
        Say("fastest turn as it comes", p => p.ShakeCome, 1f, "deg/s", kissed);
        Say("fastest turn as it goes", p => p.ShakeGo, 1f, "deg/s", kissed);
        Say("faces into each other, deepest", p => p.Faces, 1000f, "mm", kissed);
        Say("faces into each other, area past 5 mm", p => p.FacesWide, 10000f, "cm2", kissed);
        Say("chests into each other more than before", p => p.Chests, 1000f, "mm", kissed);
        Say("backs", p => p.Back, 1f, "deg", kissed);
        Say("necks", p => p.Neck, 1f, "deg", kissed);
        Say("neck and head together", p => p.Nape, 1f, "deg", kissed);
        Say("times it let go and came back", p => p.Flips, 1f, "", played);
        foreach (var (word, some) in new[] { ("a kiss", kissed.Where(k => !k.Hug)), ("a kiss in a hug", kissed.Where(k => k.Hug)) })
        {
            var costs = some.SelectMany(k => k.Costs).OrderBy(c => c).ToList();
            if (costs.Count > 0)
                Console.WriteLine(FormattableString.Invariant($"  a step of two bodies in {word}: usually {costs[costs.Count / 2]:F2} ms, one in a hundred {costs[(int)(0.99f * (costs.Count - 1))]:F2}, most {costs[^1]:F2}"));
        }

        if (into == null)
            return;

        // The worst of each kind and some usual ones, one row each.
        var shown = kissed.OrderByDescending(p => p.Faces).Take(2).Concat(kissed.OrderByDescending(p => p.Nape).Take(1)).Concat(kissed.OrderByDescending(p => p.Neck).Take(1)).Concat(kissed.OrderByDescending(p => p.Back).Take(1))
            .Concat(kissed.OrderByDescending(p => p.LipsMean).Take(1)).Concat(kissed.OrderBy(p => p.Seed * 7919 % 104729).Take(2)).Distinct().Take(8).ToList();
        const int cell = 420;
        var (width, height) = (cell * 4, cell * Math.Max(shown.Count, 1));
        var (rgb, depth) = (new byte[width * height * 3], new float[width * height]);
        Array.Fill(rgb, (byte)24);
        Array.Fill(depth, float.MinValue);
        for (var row = 0; row < shown.Count; row++)
        {
            var (scene, code) = (ReadScene(shown[row].Folder), shown[row].Seed % 100000);
            PlayKiss(scene, code / 10000, code % 10000 / 1000, shown[row].Seed, hugsOnly, false, rgb, width, row, depth, cell);
            Console.WriteLine($"  row {row + 1}: {shown[row].What}");
        }

        Directory.CreateDirectory(into);
        var file = Path.Combine(into, "kiss-everywhere.png");
        File.WriteAllBytes(file, (byte[])typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [width, height, rgb])!);
        Console.WriteLine("  " + file);
    }

    /// <summary> Every pair of bodies of the scenes kissing so many times, each from its own seed. </summary>
    internal static List<KissPlayed> KissesPlayed(string[] folders, int seed, int each, int only = -1, bool hugsOnly = false)
    {
        var played = new List<KissPlayed>();
        foreach (var folder in folders)
        {
            var scene = ReadScene(folder);
            for (var a = 0; a < scene.Bodies.Count; a++)
            for (var b = a + 1; b < scene.Bodies.Count; b++)
            {
                for (var n = 0; n < each; n++)
                {
                    var mine = seed * 100000 + a * 10000 + b * 1000 + n;
                    if (only < 0 || mine == only)
                        played.Add(PlayKiss(scene, a, b, mine, hugsOnly, only >= 0, null, 0, 0, null));
                }
            }
        }

        return played;
    }

    private static unsafe KissPlayed PlayKiss(SavedScene scene, int a, int b, int seed, bool hugsOnly, bool trace, byte[]? rgb, int width, int row, float[]? depth, int cell = 0)
    {
        var random = new Random(seed);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        using var one = FakeOf(scene.Bodies[a]);
        using var two = FakeOf(scene.Bodies[b]);
        FakeCharacter[] fakes = [one, two];
        SavedBody[] bodies = [scene.Bodies[a], scene.Bodies[b]];
        int[] whose = [a, b];
        var world = new World { HandsEnabled = true, Reactions = true };
        world.Engine.AllowAdult = true;
        world.Engine.AllowActs = true;

        // Either as they were set up when they were saved, kisses on, or bare of everything but the kiss and sometimes a hug.
        var asSaved = random.Next(3) == 0;
        var hug = hugsOnly || random.Next(3) == 0;
        Member[] members = [world.Add(one, "One", bodies[0].Setup), world.Add(two, "Two", bodies[1].Setup)];
        for (var i = 0; i < 2; i++)
        {
            var setup = members[i].Setup;
            (setup.Kiss, setup.Hugs, setup.HugBehind, setup.HugSide) = (true, hug, false, false);
            if (!asSaved)
            {
                (setup.Holding, setup.Plugs, setup.Sockets) = (false, [], []);
                foreach (var hand in setup.Hands ?? [])
                    (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);
            }
        }

        (members[0].IsLocal, members[1].Kin) = (true, Kin.Pair);
        var (sizeA, sizeB) = (Between(0.85f, 1.15f), Between(0.85f, 1.3f));
        var (apart, aside, turnA, turnB) = (Between(0.20f, 0.36f), Between(-0.05f, 0.05f), Between(-15f, 15f), Between(-15f, 15f));
        var up = random.Next(3) == 0 ? Between(-0.15f, 0.15f) : 0f;
        var pace = random.Next(4) switch { 0 => 30f, 1 => 60f, 2 => 144f, _ => 0f };
        var start = random.Next(scene.Frames.Count);
        var played = new KissPlayed
        {
            Folder = scene.Folder, Seed = seed, Hug = hug,
            What = FormattableString.Invariant($"[{seed}] {Path.GetFileName(scene.Folder)[9..]} {bodies[0].Label[..4]}x{sizeA:F2} {bodies[1].Label[..4]}x{sizeB:F2} {apart * 100f:F0} cm {aside * 100f:F0} aside {turnA:F0}/{turnB:F0} {up * 100f:F0} up{(hug ? " hug" : "")}{(asSaved ? " as saved" : "")} {(pace > 0f ? $"{pace:F0}" : "uneven")}"),
        };

        // The saved animation, there and back again, each body in its own time.
        var length = scene.Frames.Sum(f => Math.Clamp(f.Dt, 1f / 240f, 0.1f));
        Xform[] PoseAt(int who, float time)
        {
            var t = (time + start * length / scene.Frames.Count) % (2f * length);
            t = t > length ? 2f * length - t : t;
            for (var k = 0; k + 1 < scene.Frames.Count; k++)
            {
                var dt = Math.Clamp(scene.Frames[k + 1].Dt, 1f / 240f, 0.1f);
                if (t > dt)
                {
                    t -= dt;
                    continue;
                }

                var (from, to) = (scene.Frames[k], scene.Frames[k + 1]);
                if (!from.Present[whose[who]] || !to.Present[whose[who]])
                    break;
                var mixed = new Xform[from.Before[whose[who]].Length];
                for (var i = 0; i < mixed.Length; i++)
                    mixed[i] = Mix(from.Before[whose[who]][i], to.Before[whose[who]][i], t / dt);
                return mixed;
            }

            return scene.Frames[^1].Present[whose[who]] ? scene.Frames[^1].Before[whose[who]] : bodies[who].RestModel;
        }

        Xform[][] before = [[], []];
        Vector3 BeforeAt(int who, string name) => Vector3.Transform(before[who][bodies[who].At[name]].Pos, MatrixOf(RootNow(fakes[who])));

        // Up over a second and a half, together for four, off again over one.
        const float Come = 1.5f, Stay = 5f, Go = 1f, Gone = 1.5f;
        var (clock, frame, was) = (0f, 0, new (Quaternion Back, Quaternion Neck, Quaternion Head)?[2]);
        var plainWas = new Quaternion?[2, 3];
        var (gaps, partnerWas, heldFor) = (new List<float>(), (Member?)null, 0f);
        (KissBend, KissBend)? askedWas = null;
        (KissBody One, KissBody Two) seenWas = default;
        static float Beside(KissBend p, KissBend q) => MathF.Max(MathF.Abs(p.Lean - q.Lean), MathF.Max(MathF.Abs(p.Neck - q.Neck), MathF.Abs(p.Head - q.Head))) * 57.3f;
        Span<int> bone = [0, 0, 0];
        while (clock < Come + Stay + Go + Gone)
        {
            var dt = pace > 0f ? 1f / pace : random.Next(12) == 0 ? Between(0.03f, 0.06f) : Between(0.005f, 0.02f);
            clock += dt;
            var near = clock < Come ? DeformMath.SmoothStep(0f, 1f, clock / Come) : clock < Come + Stay ? 1f : 1f - DeformMath.SmoothStep(0f, 1f, (clock - Come - Stay) / Go);
            before = [PoseAt(0, clock), PoseAt(1, clock)];
            Pose(one, bodies[0], new Xform(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turnA * DeformMath.RadiansPerDegree), new Vector3(sizeA)), before[0]);
            Pose(two, bodies[1], new Xform(new Vector3(aside, up, apart + (1f - near) * 1.2f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI + turnB * DeformMath.RadiansPerDegree), new Vector3(sizeB)), before[1]);
            if (clock > 4f && played.Why.Length == 0)
                (played.Apart, played.Along) = (MathF.Abs(BeforeAt(1, "j_f_ulip_01_l").Y - BeforeAt(0, "j_f_ulip_01_l").Y), MathF.Abs(BeforeAt(1, "j_kubi").Z - BeforeAt(0, "j_kubi").Z));
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            world.Frame(dt);
            if (clock > Come + 1.5f && clock < Come + Stay)
                played.Costs.Add((float)System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            if (clock > 4f && played.Why.Length == 0)
                played.Why = FormattableString.Invariant($"mouths {played.Apart * 100f:F0} cm apart in height, necks {played.Along * 100f:F0} along; left {members[0].KissLeft * 100f:F1} strain {members[0].KissStrain:F1} hug {members[0].HugWeight:F1}");
            if (frame++ == 0)
            {
                for (var i = 0; i < 2; i++)
                    members[i].Surface = SkinOf(scene, bodies[i], members[i]);
            }

            // What is asked for jumps: what went into it, and every answer there is.
            var askedNow = (members[0].KissBends, members[1].KissBends);
            if (trace && frame > 2 && members[0].KissPartner != null && askedWas is { } old && MathF.Max(Beside(old.Item1, askedNow.Item1), Beside(old.Item2, askedNow.Item2)) > 6f)
            {
                static string Points(KissBody k) => FormattableString.Invariant($"mouth {k.Mouth.X * 100f:F1},{k.Mouth.Y * 100f:F1} neck {k.Neck.X * 100f:F1},{k.Neck.Y * 100f:F1} back {k.A.X * 100f:F1},{k.A.Y * 100f:F1} look {k.Look * 57.3f:F0} | ") + string.Join(" ", Enumerable.Range(0, k.Rounds).Select(i => FormattableString.Invariant($"{k.Chest[i].X * 100f:F1},{k.Chest[i].Y * 100f:F1}")));
                Console.WriteLine($"  jump at {clock:F3} s, before: {Points(seenWas.One)} || {Points(seenWas.Two)}");
                Console.WriteLine($"      now: {Points(world.Engine.KissSeen.One)} || {Points(world.Engine.KissSeen.Two)}");
                Console.WriteLine($"      before {Answers(seenWas.One, seenWas.Two)}");
                Console.WriteLine($"      now {Answers(world.Engine.KissSeen.One, world.Engine.KissSeen.Two)}");
            }

            (askedWas, seenWas) = (askedNow, world.Engine.KissSeen);
            var together = members[0].KissPartner != null && members[0].KissWeight > 0.97f;
            heldFor = together ? heldFor + dt : 0f;
            if (members[0].KissPartner == null && partnerWas != null && clock < Come + Stay)
                played.Flips++;
            partnerWas = members[0].KissPartner;
            played.Bowed |= members[0].KissPartner == null && !hug && clock > Come && clock < Come + Stay && MathF.Max(members[0].Lean.Length(), members[1].Lean.Length()) > 0.1f;

            for (var i = 0; i < 2; i++)
            {
                // What the plugin adds to the animation, and how fast that turns.
                (Quaternion, Quaternion, Quaternion) now = default;
                for (var k = 0; k < 3; k++)
                {
                    bone[k] = bodies[i].At[k switch { 0 => "j_sebo_c", 1 => "j_kubi", _ => "j_kao" }];
                    var name = k switch { 0 => "j_sebo_c", 1 => "j_kubi", _ => "j_kao" };
                    var added = Quaternion.Normalize(fakes[i].Now(name).Rot * Quaternion.Conjugate(before[i][bone[k]].Rot));
                    now = k switch { 0 => (added, default, default), 1 => (now.Item1, added, default), _ => (now.Item1, now.Item2, added) };
                }

                for (var k = 0; k < 3; k++)
                {
                    var plain = Quaternion.Normalize(before[i][bone[k]].Rot);
                    if (plainWas[i, k] is { } plainOld && heldFor > 1f && clock < Come + Stay)
                        played.AnimShake = MathF.Max(played.AnimShake, 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(plainOld, plain)), 0f, 1f)) * 57.29578f / MathF.Max(dt, 1f / 144f));
                    plainWas[i, k] = plain;
                }

                if (was[i] is { } last)
                {
                    for (var k = 0; k < 3; k++)
                    {
                        var (p, q) = k switch { 0 => (last.Back, now.Item1), 1 => (last.Neck, now.Item2), _ => (last.Head, now.Item3) };
                        var speed = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(p, q)), 0f, 1f)) * 57.29578f / MathF.Max(dt, 1f / 144f);
                        var part = (i == 0 ? "one's " : "two's ") + (k switch { 0 => "back", 1 => "neck", _ => "head" });
                        if (heldFor > 1f && clock < Come + Stay)
                        {
                            if (speed > played.Shake)
                                (played.Shake, played.ShakeOf) = (speed, FormattableString.Invariant($"{part} at {clock:F2} s"));
                        }
                        else if (clock < Come + Stay)
                            played.ShakeCome = MathF.Max(played.ShakeCome, speed);
                        else
                            played.ShakeGo = MathF.Max(played.ShakeGo, speed);
                        if (trace && speed > 60f)
                            Console.WriteLine(FormattableString.Invariant($"    {clock:F3} s: {part} turns {speed:F0} deg/s, weight {members[0].KissWeight:F2}, hug {members[0].HugWeight:F2}, left {members[0].KissLeft * 100f:F1}, strain {members[0].KissStrain:F1}, facing {members[0].KissFacing:F2}, bends {members[i].KissBends.Lean * 57.3f:F0}/{members[i].KissBends.Neck * 57.3f:F0}/{members[i].KissBends.Head * 57.3f:F0}, head {members[i].KissHeadBent.Neck * 57.3f:F0}/{members[i].KissHeadBent.Head * 57.3f:F0}"));
                    }
                }

                was[i] = now;
            }

            var lips = Vector3.Distance(RealKiss.MouthNow(one).At, RealKiss.MouthNow(two).At);
            if (heldFor > 1f && clock < Come + Stay)
                gaps.Add(lips);
            if (clock < Come + Stay && members[0].KissPartner != null && (played.Parted >= 0f || lips < LinkEngine.KissLips + 0.006f))
                played.Parted = MathF.Max(played.Parted, lips);

            if (trace && frame % 10 == 0)
                Console.WriteLine(FormattableString.Invariant($"  {clock:F2} s: kiss {members[0].KissWeight:F2} hug {members[0].HugWeight:F2} left {members[0].KissLeft * 100f:F1} strain {members[0].KissStrain:F1} lips {Vector3.Distance(RealKiss.MouthNow(one).At, RealKiss.MouthNow(two).At) * 100f:F1}; one {members[0].KissBends.Lean * 57.3f:F0}/{members[0].KissBends.Neck * 57.3f:F0}/{members[0].KissBends.Head * 57.3f:F0} head {members[0].KissHeadBent.Neck * 57.3f:F0}/{members[0].KissHeadBent.Head * 57.3f:F0}, two {members[1].KissBends.Lean * 57.3f:F0}/{members[1].KissBends.Neck * 57.3f:F0}/{members[1].KissBends.Head * 57.3f:F0} head {members[1].KissHeadBent.Neck * 57.3f:F0}/{members[1].KissHeadBent.Head * 57.3f:F0}; toes {members[0].KissUp * 100f:F1} {members[1].KissUp * 100f:F1}; leans {members[0].Lean.Length() * 57.3f:F0} {members[1].Lean.Length() * 57.3f:F0} hugin {members[0].HugIn * 57.3f:F0} {members[1].HugIn * 57.3f:F0}; lips off {(RealKiss.MouthNow(two).At - RealKiss.MouthNow(one).At) * 100f:F1}"));

            // One moment before they part: how the two lie against each other.
            if (heldFor <= 1f || played.Kissed || clock < Come + Stay - 0.6f)
                continue;

            played.Kissed = true;
            played.Left = members[0].KissLeft;
            Xform[][] after = [NowOf(one, bodies[0]), NowOf(two, bodies[1])];
            Xform[] roots = [RootNow(one), RootNow(two)];
            for (var i = 0; i < 2; i++)
            {
                var bent = BentMore(bodies[i], before[i], after[i]);
                (played.Back, played.Neck, played.Nape) = (MathF.Max(played.Back, MathF.Abs(bent.Back)), MathF.Max(played.Neck, MathF.Abs(bent.Neck)), MathF.Max(played.Nape, MathF.Abs(bent.Neck + bent.Head)));
            }

            var centre = 0.5f * (RealKiss.MouthNow(one).At + RealKiss.MouthNow(two).At);
            var models = new[] { KissModels(scene, bodies[0]), KissModels(scene, bodies[1]) };
            var meets = Overlap(models, bodies, roots, after, centre);
            var still = Overlap(models, bodies, roots, before, centre);
            (played.Faces, played.FacesWide, played.FacesHigh, played.Chests) = (meets.Face, meets.Area, meets.High, MathF.Max(meets.Chest - MathF.Max(still.Chest, 0f), 0f));
            played.ChestOf = meets.Where;
            if (trace)
                Console.WriteLine(FormattableString.Invariant($"  faces {meets.Face * 1000f:F1} mm into each other, {meets.Area * 10000f:F1} cm2 past 5 mm, deepest {meets.High * 100f:F1} cm above the lips; chests {meets.Chest * 1000f:F0} mm ({meets.Where}), {still.Chest * 1000f:F0} before ({still.Where})"));
            if (rgb == null)
                continue;
            DrawKiss(models, [(roots[0], after[0], bodies[0]), (roots[1], after[1], bodies[1])], centre, rgb, depth!, width, cell, row);
            break;
        }

        if (gaps.Count > 0)
            (played.LipsWorst, played.LipsMean) = (gaps.Max(), gaps.Average());
        played.What += FormattableString.Invariant($" (shakes: {played.ShakeOf}; faces at {played.FacesHigh * 100f:F0} cm; chests {played.ChestOf})");
        if (trace)
            Console.WriteLine($"  {played.What}: kissed {played.Kissed}, flips {played.Flips}");
        return played;
    }

    private static unsafe Xform RootNow(FakeCharacter body)
    {
        var t = body.Skel->Transform;
        return new Xform(new Vector3(t.Position.X, t.Position.Y, t.Position.Z), new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W), new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));
    }

    /// <summary> Every bone of a body's arms, by what hangs on what. </summary>
    private static HashSet<int> ArmBones(SavedBody body)
    {
        var found = new HashSet<int>();
        for (var p = 0; p < body.Skeletons.Count; p++)
        {
            var (_, _, names, parents, _) = body.Skeletons[p];
            for (var i = 0; i < names.Length; i++)
            {
                if (names[i].StartsWith("j_ude_a", StringComparison.Ordinal) || names[i].StartsWith("n_hkata", StringComparison.Ordinal) || names[i].StartsWith("j_sako", StringComparison.Ordinal) || (parents[i] >= 0 && found.Contains(body.First[p] + parents[i])))
                    found.Add(body.First[p] + i);
            }
        }

        return found;
    }

    private static readonly Dictionary<string, List<Drawn>> kissModels = new();

    /// <summary> What is drawn of a body for a kiss: no hair, hats or tails. </summary>
    private static List<Drawn> KissModels(SavedScene scene, SavedBody body)
    {
        if (kissModels.TryGetValue(scene.Folder + body.Label, out var known))
            return known;
        var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(scene.Folder, "human.pbd");
        return kissModels[scene.Folder + body.Label] = ModelsOf(scene, body, BindOf(body), File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null,
            name => !new[] { "_hir", "_met", "b0003_top", "_til" }.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)), [], []);
    }

    /// <summary> How deep two real bodies are in each other as seen along the way between them, which is the world's Z here: their faces, how much of them past half a centimetre and
    /// how high above the lips the deepest is, and their chests. The arms are left out. </summary>
    private static (float Face, float Area, float High, float Chest, string Where) Overlap(List<Drawn>[] models, SavedBody[] bodies, Xform[] roots, Xform[][] bones, Vector3 centre)
    {
        const float Cell = 0.0025f, Wide = 0.11f, Above = 0.16f, Below = 0.55f;
        var (across, tall) = ((int)(2f * Wide / Cell), (int)((Above + Below) / Cell));
        float[][] fronts = [new float[across * tall], new float[across * tall]];
        int[][] by = [new int[across * tall], new int[across * tall]];
        Array.Fill(fronts[0], float.MinValue);
        Array.Fill(fronts[1], float.MaxValue);
        for (var b = 0; b < 2; b++)
        {
            var scratch = new Matrix4x4[bones[b].Length];
            var arms = ArmBones(bodies[b]);
            foreach (var drawn in models[b])
            {
                var at = Skinned(drawn, bodies[b], roots[b], bones[b], scratch);
                bool Arm(int v)
                {
                    var share = 0f;
                    for (var k = 0; k < drawn.Influences; k++)
                        share += arms.Contains(drawn.Bone[v * drawn.Influences + k]) ? drawn.Share[v * drawn.Influences + k] : 0f;
                    return share > 0.4f;
                }

                for (var i = 0; i + 2 < drawn.Corners.Length; i += 3)
                {
                    var (i0, i1, i2) = (drawn.Corners[i], drawn.Corners[i + 1], drawn.Corners[i + 2]);
                    var (p, q, r) = (at[i0] - centre, at[i1] - centre, at[i2] - centre);
                    if (MathF.Max(p.Y, MathF.Max(q.Y, r.Y)) < -Below || MathF.Min(p.Y, MathF.Min(q.Y, r.Y)) > Above || MathF.Max(p.X, MathF.Max(q.X, r.X)) < -Wide || MathF.Min(p.X, MathF.Min(q.X, r.X)) > Wide || Arm(i0))
                        continue;
                    var area = (q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y);
                    if (MathF.Abs(area) < 1e-10f || !float.IsFinite(area))
                        continue;
                    var (x0, x1) = (Math.Max(0, (int)((MathF.Min(p.X, MathF.Min(q.X, r.X)) + Wide) / Cell)), Math.Min(across - 1, (int)((MathF.Max(p.X, MathF.Max(q.X, r.X)) + Wide) / Cell)));
                    var (y0, y1) = (Math.Max(0, (int)((MathF.Min(p.Y, MathF.Min(q.Y, r.Y)) + Below) / Cell)), Math.Min(tall - 1, (int)((MathF.Max(p.Y, MathF.Max(q.Y, r.Y)) + Below) / Cell)));
                    for (var y = y0; y <= y1; y++)
                    {
                        for (var x = x0; x <= x1; x++)
                        {
                            var (fx, fy) = ((x + 0.5f) * Cell - Wide, (y + 0.5f) * Cell - Below);
                            var wp = ((q.X - fx) * (r.Y - fy) - (r.X - fx) * (q.Y - fy)) / area;
                            var wq = ((r.X - fx) * (p.Y - fy) - (p.X - fx) * (r.Y - fy)) / area;
                            var wr = 1f - wp - wq;
                            if (wp < 0f || wq < 0f || wr < 0f)
                                continue;
                            var z = wp * p.Z + wq * q.Z + wr * r.Z;
                            ref var front = ref fronts[b][y * across + x];
                            if (b == 0 ? z <= front : z >= front)
                                continue;
                            front = z;
                            var (heavy, share) = (-1, 0f);
                            for (var k = 0; k < drawn.Influences; k++)
                            {
                                if (drawn.Share[i0 * drawn.Influences + k] > share)
                                    (heavy, share) = (drawn.Bone[i0 * drawn.Influences + k], drawn.Share[i0 * drawn.Influences + k]);
                            }

                            by[b][y * across + x] = heavy;
                        }
                    }
                }
            }
        }

        var (face, wide, high, chest, where) = (0f, 0f, 0f, 0f, string.Empty);
        string NameOf(int body, int bone) => bodies[body].At.FirstOrDefault(p => p.Value == bone).Key ?? "?";
        for (var y = 0; y < tall; y++)
        {
            for (var x = 0; x < across; x++)
            {
                var (mine, theirs) = (fronts[0][y * across + x], fronts[1][y * across + x]);
                if (mine == float.MinValue || theirs == float.MaxValue)
                    continue;
                var (into, height) = (mine - theirs, (y + 0.5f) * Cell - Below);
                if (height > -0.13f)
                {
                    if (into > face)
                        (face, high) = (into, height);
                    wide += into > 0.005f ? Cell * Cell : 0f;
                }
                else if (into > chest)
                    (chest, where) = (into, FormattableString.Invariant($"{height * 100f:F0} cm from the lips, {((x + 0.5f) * Cell - Wide) * 100f:F0} aside, {NameOf(0, by[0][y * across + x])} in {NameOf(1, by[1][y * across + x])}"));
            }
        }

        return (face, wide, high, chest, where);
    }
}
