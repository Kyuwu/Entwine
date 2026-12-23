using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> One hold of two real bodies, from behind or beside each other or face to face: how it was set up, and what came of it. </summary>
    internal sealed class HoldPlayed
    {
        public string What = string.Empty, Way = string.Empty, Why = string.Empty;
        public int Seed;

        /// <summary> It came, and was still there at the end; and whether the two stand as people do for it: no further than 36 cm apart and 25 in height. </summary>
        public bool Held, Ordinary;

        /// <summary> How far the palms are off the other's skin, how deep the forearms are in it, the face of the one behind in the back before it, the head of the one held in the chest behind it,
        /// and how deep a hand got on its way there, in metres. </summary>
        public float Palm, Arm, Face = -9f, Head = -9f, Round;

        /// <summary> How far the places the hands go to are from the shoulders before anything leans, in arms; and how much of the way an arm lacks, in metres. </summary>
        public float Arms, Short;

        /// <summary> How fast the hold turns a back once it is there, past the animation's own, in degrees a second; how far the one held leans back, in degrees; how often it let go. </summary>
        public float Shake, Back;
        public int Flips;
    }

    /// <summary> "holds-everywhere FOLDER.. [each=N] [seed=N] [case=N]": two real bodies holding each other from behind, beside each other and face to face, at many sizes and distances, in the
    /// animations they were saved in. </summary>
    public static void HoldsEverywhere(string[] folders, int seed, int each, int only)
    {
        var played = HoldsPlayed(folders, seed, each, only);
        foreach (var way in played.GroupBy(p => p.Way).OrderBy(g => g.Key))
        {
            var held = way.Where(p => p.Held).ToList();
            string Most(Func<HoldPlayed, float> of, float times)
            {
                var sorted = held.Select(of).Order().ToList();
                return sorted.Count == 0 ? "none" : FormattableString.Invariant($"{sorted[sorted.Count / 2] * times:F1}/{sorted[(int)(0.95f * (sorted.Count - 1))] * times:F1}/{sorted[^1] * times:F1}");
            }

            Console.WriteLine($"{way.Key,-16} {way.Count(),3} played, {held.Count,3} held, let go and came back {way.Sum(p => p.Flips)}; palm off {Most(p => p.Palm, 100f)} cm, arm in {Most(p => p.Arm, 100f)}, face in the back "
                              + $"{Most(p => p.Face, 100f)}, head in the chest {Most(p => p.Head, 100f)}, hand on its way in {Most(p => p.Round, 100f)}, shake {Most(p => p.Shake, 1f)} deg/s, the held one back {Most(p => p.Back, 1f)} deg");
        }

        foreach (var way in played.Where(p => p.Held).GroupBy(p => (p.Way, Band: (int)(p.Arms / 0.05f))).OrderBy(g => g.Key.Way).ThenBy(g => g.Key.Band))
            Console.WriteLine(FormattableString.Invariant($"  {way.Key.Way} at {way.Key.Band * 0.05f:F2} arms: {way.Count()} held, palm off {way.Average(p => p.Palm) * 100f:F1}, at the most {way.Max(p => p.Palm) * 100f:F1} cm, the arm lacks {way.Average(p => p.Short) * 100f:F1}, at the most {way.Max(p => p.Short) * 100f:F1} cm"));
        foreach (var no in played.Where(p => !p.Held).Take(24))
            Console.WriteLine($"  not held: {no.What}: {no.Why}");
        foreach (var (word, worst, from) in new (string, Func<HoldPlayed, float>, float)[] { ("palm", p => p.Palm, 0.02f), ("arm", p => p.Arm, 0.02f), ("face", p => p.Face, 0.01f), ("head", p => p.Head, 0.01f), ("round", p => p.Round, 0.04f), ("shake", p => p.Shake / 1000f, 0.04f) })
        {
            foreach (var bad in played.Where(p => p.Held && worst(p) > from).OrderByDescending(worst).Take(4))
                Console.WriteLine(FormattableString.Invariant($"  worst {word} {worst(bad) * (word == "shake" ? 1000f : 100f):F1}: {bad.What}"));
        }
    }

    internal static List<HoldPlayed> HoldsPlayed(string[] folders, int seed, int each, int only = -1)
    {
        var played = new List<HoldPlayed>();
        foreach (var folder in folders)
        {
            var scene = ReadScene(folder);
            for (var a = 0; a < scene.Bodies.Count; a++)
            for (var b = 0; b < scene.Bodies.Count; b++)
            for (var n = 0; n < each && a != b; n++)
            {
                var mine = seed * 100000 + a * 10000 + b * 1000 + n;
                if (only < 0 || only == mine)
                    played.Add(PlayHold(scene, a, b, mine, only >= 0));
            }
        }

        return played;
    }

    private static HoldPlayed PlayHold(SavedScene scene, int a, int b, int seed, bool trace)
    {
        var random = new Random(seed);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        SavedBody[] bodies = [scene.Bodies[a], scene.Bodies[b]];
        int[] whose = [a, b];
        using var one = FakeOf(bodies[0]);
        using var two = FakeOf(bodies[1]);
        FakeCharacter[] fakes = [one, two];
        var world = new World { HandsEnabled = true };
        Member[] members = [world.Add(one, "One", bodies[0].Setup), world.Add(two, "Two", bodies[1].Setup)];
        var way = random.Next(5) switch { 0 => HugWay.Front, 1 or 2 => HugWay.Side, _ => HugWay.Behind };
        var arms = random.Next(3) switch { 0 => HugArms.Automatic, 1 => HugArms.Low, _ => HugArms.High };
        foreach (var member in members)
        {
            var setup = member.Setup;
            (setup.Kiss, setup.Hugs, setup.HugBehind, setup.HugSide, setup.HugArms) = (false, way == HugWay.Front, way == HugWay.Behind, way == HugWay.Side, arms);
            (setup.Holding, setup.Plugs, setup.Sockets) = (false, [], []);
            foreach (var hand in setup.Hands ?? [])
                (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);
        }

        (members[0].IsLocal, members[1].Kin) = (true, Kin.Pair);
        var (sizeA, sizeB) = (Between(0.8f, 1.2f), Between(0.8f, 1.25f));
        var (apart, aside, turn) = (Between(0.24f, 0.42f), Between(-0.05f, 0.05f), Between(-15f, 15f));
        var left = random.Next(2) == 0;
        var pace = random.Next(3) switch { 0 => 30f, 1 => 60f, _ => 0f };
        var (startA, startB) = (random.Next(scene.Frames.Count), random.Next(scene.Frames.Count));
        var played = new HoldPlayed
        {
            Seed = seed, Way = $"{(way == HugWay.Behind ? "from behind" : way == HugWay.Side ? "side by side" : "face to face")}",
            What = FormattableString.Invariant($"[{seed}] {Path.GetFileName(scene.Folder)[9..]} {bodies[0].Label[..4]}x{sizeA:F2} {bodies[1].Label[..4]}x{sizeB:F2} {way} {arms}, {apart * 100f:F0} cm, {turn:F0} deg"),
        };

        // Where the other's chest is over its root in this animation: the two are set by their chests, not by their roots.
        Xform[] PoseAt(int who, int start, float time)
        {
            var frame = (start + (int)(time * 30f)) % (2 * scene.Frames.Count - 1);
            frame = frame >= scene.Frames.Count ? 2 * scene.Frames.Count - 2 - frame : frame;
            return scene.Frames[frame].Present[whose[who]] ? scene.Frames[frame].Before[whose[who]] : bodies[who].RestModel;
        }

        Vector3 ChestOf(int who, Xform[] pose) => pose[bodies[who].At["j_sebo_b"]].Pos * (who == 0 ? sizeA : sizeB);
        var (first, second) = (ChestOf(0, PoseAt(0, startA, 0f)), ChestOf(1, PoseAt(1, startB, 0f)));
        played.Ordinary = apart < 0.36f && MathF.Abs(first.Y - second.Y) < 0.25f;
        var yaw = (way == HugWay.Front ? 180f : 0f) + turn;
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * DeformMath.RadiansPerDegree);
        var to = way == HugWay.Side ? new Vector3(left ? apart + 0.06f : -apart - 0.06f, 0f, aside) : new Vector3(aside, 0f, apart);
        var place = first with { Y = 0f } + to - Vector3.Transform(second, turned) with { Y = 0f };
        TouchSkin?[] skins = [null, null];
        var stamp = 0;
        var (clock, frame, was, wasPlain, partner) = (0f, 0, new Quaternion?[2], new Quaternion?[2], (Member?)null);
        var before = new Xform[2][];
        var lean = 0f;
        world.AfterStep = () =>
        {
            if (skins[1] is not { } theirs || !world.Editors[1].Ready || !theirs.Begin(world.Editors[1], ++stamp))
                return;

            var weight = members[0].HugWeight;
            const int Skip = TouchSkin.SkipArms | TouchSkin.SkipHead;
            foreach (var hand in members[0].Hands.Where(h => h.Standard && h.Hugging))
            {
                var letter = hand.IsRight ? "r" : "l";
                var (elbow, wrist) = (one.WorldNow($"j_ude_b_{letter}"), one.WorldNow($"j_te_{letter}"));
                if (weight is > 0.03f and < 0.97f)
                    played.Round = MathF.Max(played.Round, -MathF.Min(theirs.Distance(hand.ShownGripWorld, out _, Skip), theirs.Distance(wrist, out _, Skip)));
                if (clock < 3f || weight < 0.97f)
                    continue;

                played.Arms = MathF.Max(played.Arms, Vector3.Distance(hand.ShoulderPlain, hand.HugTarget) / hand.ReachWorld);
                played.Short = MathF.Max(played.Short, hand.Shortfall);

                // Round a far shoulder the palm lies on that arm's skin; the left hand over the shoulders from behind lies on the right one.
                var skip = way == HugWay.Side && members[0].HugHigh ? members[0].HugNearRight ? TouchSkin.SkipLeft : TouchSkin.SkipRight : Skip;
                if (!(way == HugWay.Behind && members[0].HugHigh && !hand.IsRight))
                    played.Palm = MathF.Max(played.Palm, MathF.Abs(theirs.Distance(hand.ShownGripWorld, out _, skip) - HandShape.HalfThickness * hand.PalmLength));
                for (var s = 0; s <= 5; s++)
                    played.Arm = MathF.Max(played.Arm, 0.025f * sizeA - theirs.Distance(Vector3.Lerp(elbow, wrist, 0.8f * s / 5f), out _, Skip));
            }

            if (clock < 3f || weight < 0.97f || way == HugWay.Side)
                return;

            var nose = one.WorldNow("j_f_uhana");
            played.Face = MathF.Max(played.Face, -theirs.Distance(nose, out _, Skip));
            if (skins[0] is { } mine && way == HugWay.Behind && mine.Begin(world.Editors[0], stamp))
                played.Head = MathF.Max(played.Head, 0.085f * sizeB - mine.Distance(two.WorldNow("j_kao") + Vector3.UnitY * (0.06f * sizeB), out _, Skip));
        };

        while (clock < 6f)
        {
            var dt = pace > 0f ? 1f / pace : Between(0.006f, 0.03f);
            clock += dt;
            before[0] = PoseAt(0, startA, clock);
            before[1] = PoseAt(1, startB, clock);
            Pose(one, bodies[0], new Xform(Vector3.Zero, Quaternion.Identity, new Vector3(sizeA)), before[0]);
            Pose(two, bodies[1], new Xform(place, turned, new Vector3(sizeB)), before[1]);
            world.Frame(dt);
            if (frame++ == 0)
            {
                for (var i = 0; i < 2; i++)
                {
                    members[i].Surface = SkinOf(scene, bodies[i], members[i]);
                    skins[i] = members[i].Surface?.WholeSkin is { } whole ? new TouchSkin(whole) : null;
                }
            }

            if (members[0].HugPartner == null && partner != null)
                played.Flips++;
            partner = members[0].HugPartner;
            if (trace && frame % 12 == 0)
                Console.WriteLine(FormattableString.Invariant($"  {clock:F2} s: weight {members[0].HugWeight:F2}, {members[0].HugWay}{(members[0].HugHigh ? " high" : string.Empty)}, in {members[0].HugIn * 57.3f:F1}/{members[1].HugIn * 57.3f:F1} deg, apart {members[0].HugApart * 100f:F1}, depths {members[0].HugDepth * 100f:F1}/{members[1].HugDepth * 100f:F1}, palm {played.Palm * 100f:F1} face {played.Face * 100f:F1} head {played.Head * 100f:F1}; over {members[0].HugOver * 57.3f:F0}, nose {one.WorldNow("j_f_uhana") * 100f:F0}, head {one.WorldNow("j_kao") * 100f:F0}, their neck {two.WorldNow("j_kubi") * 100f:F0} head {two.WorldNow("j_kao") * 100f:F0} chest {two.WorldNow("j_sebo_c") * 100f:F0}, left {members[0].HugLeft}"));
            for (var i = 0; i < 2; i++)
            {
                var bone = bodies[i].At["j_sebo_c"];
                var added = Quaternion.Normalize(fakes[i].Now("j_sebo_c").Rot * Quaternion.Conjugate(before[i][bone].Rot));
                if (was[i] is { } last && wasPlain[i] is { } plain && clock > 3f && members[0].HugWeight > 0.97f)
                    played.Shake = MathF.Max(played.Shake, 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(last, added)), 0f, 1f)) * 57.29578f / MathF.Max(dt, 1f / 144f));
                (was[i], wasPlain[i]) = (added, before[i][bone].Rot);
            }

            if (clock > 3f && way == HugWay.Behind)
                lean = MathF.Max(lean, members[1].HugIn * members[1].HugWeight * 57.29578f);
        }

        played.Back = lean;
        played.Held = members[0].HugPartner != null && members[0].HugWeight > 0.9f;
        if (!played.Held)
        {
            var apartNow = Vector3.Distance(one.WorldNow("j_sebo_b") with { Y = 0f }, two.WorldNow("j_sebo_b") with { Y = 0f });
            var up = members.Select((m, i) => Vector3.Normalize(fakes[i].WorldNow("j_sebo_c") - fakes[i].WorldNow("j_kosi")).Y).ToArray();
            played.Why = FormattableString.Invariant($"chests {apartNow * 100f:F0} cm apart and {(two.WorldNow("j_sebo_b").Y - one.WorldNow("j_sebo_b").Y) * 100f:F0} in height, trunks upright {up[0]:F2} and {up[1]:F2}, weight {members[0].HugWeight:F2}; {world.Notes.LastOrDefault(n => n.Contains("hug", StringComparison.Ordinal))}");
        }

        return played;
    }
}
