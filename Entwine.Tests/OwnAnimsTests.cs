using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Entwine's own animations on bodies: on the made-up one of these tests, and on the game's own skeletons where the game is. </summary>
internal static class OwnAnimsTests
{
    public static void Run(T t)
    {
        var tiles = OwnAnims.Tiles;
        t.Check($"own animations: {tiles.Count}, each with a name of its own, all for one or two and none for adults but the one that strokes", tiles.Count > 50 && tiles.Select(tile => tile.Name).Distinct().Count() == tiles.Count
            && tiles.Select(tile => tile.Id).Distinct().Count() == tiles.Count && tiles.All(tile => tile is { People: 1 or 2 } && tile.Adult == (tile.Name == "Middle finger") && OwnAnims.Is(tile) && OwnAnims.Named(tile.Name)) && !OwnAnims.Named("Something else"));
        t.Check("own animations: no path of a mod's file is taken for one, and one for a body nobody knows is none",
            OwnAnims.Open(@"C:\mods\hug\a.pap", model => AnimsClipFiles.Person(0, model)) == null && OwnAnims.Open("own:Long hug/0/101/801", _ => null) == null && OwnAnims.Open("own:Nothing/0/101/801", model => AnimsClipFiles.Person(0, model)) == null);

        On(t, "a made-up body", [(101, 801)], model => AnimsClipFiles.Person(0, model), real: false);
        if (GameInstall.Data == null)
            return;
        On(t, "the game's skeletons", [(701, 1401), (1501, 801)], AnimsBodies.Dressed, real: true);
        Signs(t);
    }

    /// <summary> A hand that says something says it on every body: first the index points ahead, and then the middle finger is up and the others are down. </summary>
    private static void Signs(T t)
    {
        var (wrong, still, arms, locked) = (new List<string>(), new List<string>(), new List<string>(), new List<string>());
        foreach (var model in new[] { 101, 201, 701, 801, 1401, 1501 })
        {
            if (AnimsBodies.Dressed(model) is not { } body || OwnAnims.Make("Middle finger", 0, body, null) is not { } motion)
            {
                wrong.Add($"{model} has none");
                continue;
            }

            var pose = new ClipPose(motion.Clip, motion, body, [.. Enumerable.Range(0, body.Names.Length)]);
            Vector3 Way(string finger) => Vector3.Normalize(pose.Place(body.IndexOf($"j_{finger}_b_l")) - pose.Place(body.IndexOf($"j_{finger}_a_l")));
            pose.Move(1.2f);
            if (Way("hito").Z < 0.9f || Way("naka").Z > 0.5f)
                wrong.Add($"{model} does not point ({Way("hito").Z:F2}, {Way("naka").Z:F2})");
            // Between two waggles it is up.
            pose.Move(3.6f);
            if (Way("naka").Y < 0.9f || new[] { "hito", "kusu", "ko" }.Any(finger => Way(finger).Y > 0.5f))
                wrong.Add($"{model} shows another finger ({string.Join(", ", new[] { "hito", "naka", "kusu", "ko" }.Select(finger => $"{Way(finger).Y:F2}"))})");

            // How often something goes there and back in a stretch of it, by at least so much each way.
            int Swings(float from, float to, float least, Func<float> where)
            {
                var (times, low, high, up) = (0, float.MaxValue, float.MinValue, false);
                for (var time = from; time <= to; time += 1f / 120f)
                {
                    pose.Move(time);
                    var now = where();
                    (low, high) = (MathF.Min(low, now), MathF.Max(high, now));
                    if (up ? now > high - least : now < low + least)
                        continue;
                    (times, up, low, high) = (times + (up ? 1 : 0), !up, now, now);
                }

                return times;
            }

            var (tip, root, hand, shoulder) = (body.IndexOf("j_naka_b_l"), body.IndexOf("j_naka_a_l"), body.IndexOf("j_te_r"), body.IndexOf("j_ude_a_r"));
            var end = Vector3.Transform(Vector3.Normalize(pose.Place(tip) - pose.Place(root)), Quaternion.Conjugate(pose.Turn(tip)));
            var (waggles, strokes) = (Swings(2.4f, 4.6f, 0.4f, () => Vector3.Transform(end, pose.Turn(tip)).Y), Swings(0f, motion.Duration, 0.05f, () => pose.Place(hand).Z - pose.Place(shoulder).Z));
            if (waggles is < 9 or > 12 || strokes is < 19 or > 21)
                still.Add($"{model} waggles {waggles} times and strokes {strokes} times");

            // The stroking arm is bent all along, never locked straight, and its hand stays in front of the groin: ahead of where the legs begin, a little over that and near the middle.
            var (elbow, legL, legR) = (body.IndexOf("j_ude_b_r"), body.IndexOf("j_asi_a_l"), body.IndexOf("j_asi_a_r"));
            var (straightest, low, high, near, far, aside) = (0f, float.MaxValue, float.MinValue, float.MaxValue, float.MinValue, 0f);
            for (var time = 0f; time <= motion.Duration; time += 1f / 60f)
            {
                pose.Move(time);
                var (upper, lower, off) = (pose.Place(elbow) - pose.Place(shoulder), pose.Place(hand) - pose.Place(elbow), pose.Place(hand) - (pose.Place(legL) + pose.Place(legR)) * 0.5f);
                straightest = MathF.Max(straightest, Vector3.Dot(Vector3.Normalize(upper), Vector3.Normalize(lower)));
                (low, high, near, far, aside) = (MathF.Min(low, off.Y), MathF.Max(high, off.Y), MathF.Min(near, off.Z), MathF.Max(far, off.Z), MathF.Max(aside, MathF.Abs(off.X)));
            }

            var bend = 180f - MathF.Acos(Math.Clamp(straightest, -1f, 1f)) * 180f / MathF.PI;
            arms.Add($"{model}: elbow at most {bend:F0} degrees, hand {low * 100f:F0} to {high * 100f:F0} cm over where the legs begin, {near * 100f:F0} to {far * 100f:F0} cm ahead, {aside * 100f:F0} cm aside");
            if (bend > 150f || low < 0f || high > 0.12f || near < 0.08f || far > 0.28f || far - near < 0.07f || aside > 0.05f)
                locked.Add($"{model}");
        }

        t.Check($"own animations: the finger waggles for as long as it is up, and the other hand strokes to the front and back all along ({(still.Count == 0 ? "all" : string.Join("; ", still))})", still.Count == 0);
        t.Check($"own animations: the stroking arm stays bent and its hand in front of the groin ({string.Join("; ", arms)})", locked.Count == 0);
        t.Check($"own animations: a hand that points or shows a finger does on every body ({(wrong.Count == 0 ? "all" : string.Join("; ", wrong))})", wrong.Count == 0);
    }

    private static void On(T t, string what, (int A, int B)[] pairs, Func<int, ClipBody?> bodyOf, bool real)
    {
        var (wrong, opened, under, tails, adult, unsent, bent) = (new List<string>(), new List<string>(), new List<string>(), new List<string>(), new List<string>(), new List<string>(), new List<string>());
        using var library = new AnimLibrary("none", System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"entwine-own-{Environment.ProcessId}"), bodyOf);
        foreach (var tile in OwnAnims.Tiles)
        {
            foreach (var (a, b) in pairs)
            {
                for (var part = 0; part < tile.People; part++)
                {
                    int[] races = tile.People == 1 ? [part == 0 ? a : b] : [a, b];
                    var name = $"{tile.Name} ({races[part]})";
                    if (OwnAnims.Open(OwnAnims.PathFor(tile, part, races), bodyOf) is not { } motion)
                    {
                        wrong.Add(name);
                        continue;
                    }

                    var body = motion.Body;
                    var (first, last, now) = (new QsTransform[motion.Tracks], new QsTransform[motion.Tracks], new QsTransform[motion.Tracks]);
                    motion.Sample(0f, default, first);
                    motion.Sample(motion.Duration, default, last);
                    var off = Enumerable.Range(0, body.Names.Length).Max(i => 1f - MathF.Abs(Quaternion.Dot(first[i].Rotation, last[i].Rotation)));
                    if (off > 2e-4f || Vector4.Distance(first[body.IndexOf("n_hara")].Translation, last[body.IndexOf("n_hara")].Translation) > 2e-3f)
                        opened.Add($"{name} {off:F5}");

                    var pose = new ClipPose(motion.Clip, motion, body, [.. Enumerable.Range(0, body.Names.Length)]);
                    for (var k = 0; k < 12; k++)
                    {
                        var time = motion.Duration * k / 12f;
                        motion.Sample(time, default, now);
                        if (now.Any(one => !float.IsFinite(one.Rotation.LengthSquared() + one.Translation.LengthSquared())))
                            wrong.Add(name);
                        pose.Move(time);
                        foreach (var bone in new[] { "j_kosi", "j_kao", "j_asi_b_l", "j_asi_b_r", "j_asi_d_l", "j_asi_d_r", "j_te_l", "j_te_r" })
                        {
                            if (real && pose.Place(body.IndexOf(bone)).Y < 0.015f)
                                under.Add($"{name} {bone}");
                        }

                        // An elbow bends one way, and a wrist and an ankle no further than people's do.
                        foreach (var bone in new[] { "j_te_l", "j_te_r", "j_asi_d_l", "j_asi_d_r" })
                        {
                            var i = body.IndexOf(bone);
                            if (2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(body.Rest[i].Rotation, now[i].Rotation)), 0f, 1f)) > 78f * MathF.PI / 180f)
                                bent.Add($"{name} {bone}");
                        }
                    }

                    // Whoever lies on their back lies on it.
                    var onBack = pose.Turn(body.IndexOf("j_kosi")) is var hips && Vector3.Transform(Vector3.UnitZ, Quaternion.Normalize(hips * Quaternion.Conjugate(RestTurn(body, "j_kosi")))).Y > 0.6f;
                    if (real && !onBack && motion.TailIn > 0.04f)
                        tails.Add($"{name} {motion.TailIn * 100f:F1} cm");
                }

                if (tile.People == 1)
                {
                    // Push-ups are done on all fours, and that is one of the poses only those with adult content on are shown of somebody alone.
                    var parcel = AnimCast.PackLone(library, tile, b, bodyOf, out _);
                    if (parcel == null)
                        unsent.Add(tile.Name);
                    else if (real && tile.Name != "Push-ups" && LoneJudge.Look(parcel, bodyOf) != (tile.Adult, true))
                        adult.Add(tile.Name);
                    continue;
                }

                if (AnimCast.Pack(library, tile, [a, b], 0, bodyOf, out var why) is not { } two)
                    unsent.Add($"{tile.Name} ({why})");
                else if (real && (AnimTogether.Look(two, new AnimBody(bodyOf(a)!, 1f, true), new AnimBody(bodyOf(b)!, 1f, true), bodyOf) is not { Adult: false, Holds: true }))
                    adult.Add($"{tile.Name} ({a}/{b})");
            }
        }

        string Said(List<string> list) => list.Count == 0 ? "none" : $"{list.Count}: {string.Join(", ", list.Distinct().Take(6))}";
        t.Check($"own animations on {what}: every one can be made, with numbers that are numbers ({Said(wrong)})", wrong.Count == 0);
        t.Check($"own animations on {what}: each ends as it began ({Said(opened)})", opened.Count == 0);
        t.Check($"own animations on {what}: every one can be sent to a pair ({Said(unsent)})", unsent.Count == 0);
        if (!real)
            return;
        t.Check($"own animations on {what}: nobody is in the floor ({Said(under)})", under.Count == 0);
        t.Check($"own animations on {what}: wrists and ankles bend no further than people's ({Said(bent)})", bent.Count == 0);
        t.Check($"own animations on {what}: no tail goes through a body or the floor ({Said(tails)})", tails.Count == 0);
        t.Check($"own animations on {what}: a pair's Entwine takes none for one for adults but the one that says so ({Said(adult)})", adult.Count == 0);
    }

    private static Quaternion RestTurn(ClipBody body, string bone)
    {
        var turn = Quaternion.Identity;
        for (var i = body.IndexOf(bone); i >= 0; i = body.Parents[i])
            turn = Quaternion.Normalize(body.Rest[i].Rotation * turn);
        return turn;
    }
}
