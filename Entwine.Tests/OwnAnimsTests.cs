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
        t.Check($"own animations: {tiles.Count}, each with a name of its own, all for one or two and none for adults", tiles.Count > 50 && tiles.Select(tile => tile.Name).Distinct().Count() == tiles.Count
            && tiles.Select(tile => tile.Id).Distinct().Count() == tiles.Count && tiles.All(tile => tile is { Adult: false, People: 1 or 2 } && OwnAnims.Is(tile) && OwnAnims.Named(tile.Name)) && !OwnAnims.Named("Something else"));
        t.Check("own animations: no path of a mod's file is taken for one, and one for a body nobody knows is none",
            OwnAnims.Open(@"C:\mods\hug\a.pap", model => AnimsClipFiles.Person(0, model)) == null && OwnAnims.Open("own:Long hug/0/101/801", _ => null) == null && OwnAnims.Open("own:Nothing/0/101/801", model => AnimsClipFiles.Person(0, model)) == null);

        On(t, "a made-up body", [(101, 801)], model => AnimsClipFiles.Person(0, model), real: false);
        if (GameInstall.Data != null)
            On(t, "the game's skeletons", [(701, 1401), (1501, 801)], AnimsBodies.Dressed, real: true);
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
                    else if (real && tile.Name != "Push-ups" && LoneJudge.Look(parcel, bodyOf) != (false, true))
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
        t.Check($"own animations on {what}: a pair's Entwine takes none for one for adults ({Said(adult)})", adult.Count == 0);
    }

    private static Quaternion RestTurn(ClipBody body, string bone)
    {
        var turn = Quaternion.Identity;
        for (var i = body.IndexOf(bone); i >= 0; i = body.Parents[i])
            turn = Quaternion.Normalize(body.Rest[i].Rotation * turn);
        return turn;
    }
}
