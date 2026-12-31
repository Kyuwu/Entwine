using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> "anims-walk FOLDER [part of parts]": which of the animations in the mods on this computer have one who stands carry the other, and how well those walk with the game's own steps.
/// Reads the mods, writes only into the folder given. </summary>
internal static class AnimsWalk
{
    public static int Run(string folder, string[] args)
    {
        if (!Directory.Exists(AnimsFind.Mods))
            return 1;

        using var library = AnimsPlay.Library(folder);
        if (args is ["steps", ..])
            return Walks(library, folder);

        var previews = new PreviewCache(Path.Combine(folder, "previews"));
        var tiles = library.Tiles.Where(t => t.People == 2).OrderBy(t => t.Id, StringComparer.Ordinal).ToArray();
        var lines = new string[tiles.Length];
        Parallel.For(0, tiles.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => lines[i] = Look(library, previews, tiles[i]));
        File.WriteAllLines(Path.Combine(folder, "carries.txt"), lines);
        Console.WriteLine($"{tiles.Length} for two");
        return 0;
    }

    /// <summary> Of those that were found to carry: the carrier as a man and as a woman, walking and running, and what comes of it. </summary>
    private static int Walks(AnimLibrary library, string folder)
    {
        var names = File.ReadAllLines(Path.Combine(folder, "carries.txt")).Where(l => l.StartsWith("carries |")).Select(l => l.Split(" | ")[1]).ToHashSet();
        var tiles = library.Tiles.Where(t => t.People == 2 && names.Contains(t.Name)).OrderBy(t => t.Name, StringComparer.Ordinal).ToArray();
        // Opened by one of them alone: the others would find no game meanwhile.
        GameInstall.Read("chara/human/c0101/animation/a0001/bt_common/resident/move_a.pap");
        var said = new string[tiles.Length];
        Parallel.For(0, tiles.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
        {
            var line = tiles[i].Name;
            foreach (var (first, second) in new[] { (101, 801), (801, 1401) })
            {
                foreach (var gait in new[] { ("cbnm_01f_lp0", 1.95f), ("cbnm_02f_lp0", 5f) })
                {
                    AnimsPlayTests.Carry? Make(bool moves)
                    {
                        AnimBody Body(int model) => new(AnimsBodies.Dressed(model)!, 1f, true);
                        AnimBody[] bodies = [Body(first), Body(second)];
                        if (AnimCast.Open(library, tiles[i], bodies, [0, 1], AnimsClipWord.Dressed, out _) is not { } cast || !cast.Any(c => c.Carries))
                            return null;
                        var carrier = cast[0].Carries ? 0 : 1;
                        return new AnimsPlayTests.Carry([bodies[0].Bones, bodies[1].Bones], [1f, 1f], carrier, [.. cast]) { Goes = AnimsPlayTests.Going.Of(first, bodies[0].Bones, gait.Item1, gait.Item2), Moves = moves };
                    }

                    using var with = Make(true);
                    using var without = Make(false);
                    if (with == null || without == null)
                        continue;
                    with.Run(1.5f);
                    without.Run(1.5f);
                    line += $"{Environment.NewLine}    c{first:D4} {(gait.Item2 > 3f ? "runs " : "walks")} {AnimsPlayTests.Compare(with, without, 2f)}";
                }
            }

            said[i] = line;
        });
        foreach (var line in said)
            Console.WriteLine(line);
        return 0;
    }

    private static string Look(AnimLibrary library, PreviewCache previews, AnimTile tile)
    {
        AnimBody Body(int model) => new(AnimsBodies.Dressed(model)!, 1f, true);
        var (man, woman) = (Body(101), Body(801));
        var gives = tile.Anim.Parts[0].Side != PartSide.Takes ? 0 : 1;
        if (AnimCast.Open(library, tile, gives == 0 ? [man, woman] : [woman, man], [0, 1], AnimsClipWord.Dressed, out var why) is not { } cast)
            return $"cannot | {tile.Name} | {why}";

        var clips = tile.Clips.Select(c => previews.Find(c.Key)).ToArray();
        var who = Array.FindIndex(cast.ToArray(), c => c.Carries);
        var said = new List<string>
        {
            who >= 0 ? "carries" : cast.Any(c => c.OnFeet) ? "stands" : "none", tile.Name, tile.Anim.Title, tile.Kind.Folder.ToString(), tile.Anim.Place.ToString(), tile.Adult ? "adult" : "everyday", tile.OwnSpots ? "own spots" : "one spot",
            string.Join("+", cast.Select(c => (c.OnFeet ? "F" : "-") + (c.Aloft ? "A" : "-"))), FormattableString.Invariant($"{Lowest(cast[0], man, woman, gives == 0):F3} {Lowest(cast[1], man, woman, gives != 0):F3}"),
        };
        if (clips is [{ } a, { } b])
            said.Add(CarryLook.Of(a, b).ToString());
        return string.Join(" | ", said);
    }

    /// <summary> How high the lowest of somebody is on average, by the movement. </summary>
    private static float Lowest(FittedMotion of, AnimBody man, AnimBody woman, bool isMan)
    {
        var (body, sum) = (new Figure(of.Motion, (isMan ? man : woman).Bones, of), 0f);
        for (var k = 0; k < 32; k++)
        {
            body.At(of.Motion.Duration * k / 32f);
            sum += Enumerable.Range(0, Figure.Points).Min(body.Under) / 32f;
        }

        return sum;
    }
}

/// <summary> What the figures of two show of one holding the other. </summary>
internal readonly record struct CarryLook(int Carrier, float HipsOne, float HipsOther, float LowOther, float FootOther, float Trunk, float Knees, float Hands, float Holds, float Near, float Yaw)
{
    public static CarryLook Of(PreviewClip one, PreviewClip two)
    {
        var (first, second) = (Low(one), Low(two));
        var carrier = first <= second ? 0 : 1;
        var (a, b) = carrier == 0 ? (one, two) : (two, one);
        Span<Vector3> p = stackalloc Vector3[PreviewClip.Joints], q = stackalloc Vector3[PreviewClip.Joints];
        const int moments = 16;
        var (hipsOne, hipsOther, low, foot, trunk, knees, hands, holds, near, yaw) = (0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, Vector3.Zero);
        for (var k = 0; k < moments; k++)
        {
            a.At(a.Shown * k / moments, p);
            b.At(b.Shown * k / moments, q);
            hipsOne += p[(int)FigureJoint.Hips].Y / moments;
            hipsOther += q[(int)FigureJoint.Hips].Y / moments;
            var least = float.MaxValue;
            foreach (var j in q)
                least = MathF.Min(least, j.Y);
            low += least / moments;
            foot += MathF.Min(q[(int)FigureJoint.FootL].Y, q[(int)FigureJoint.FootR].Y) / moments;
            trunk += Vector3.Normalize(q[(int)FigureJoint.Neck] - q[(int)FigureJoint.Hips]).Y / moments;
            knees += (0.5f * (q[(int)FigureJoint.KneeL].Y + q[(int)FigureJoint.KneeR].Y) - q[(int)FigureJoint.Hips].Y) / moments;
            var (left, right) = (ToBody(p[(int)FigureJoint.HandL], q), ToBody(p[(int)FigureJoint.HandR], q));
            hands += MathF.Max(left, right) / moments;
            holds += MathF.Min(ToBody(q[(int)FigureJoint.HandL], p), ToBody(q[(int)FigureJoint.HandR], p)) / moments;
            near += ((q[(int)FigureJoint.Hips] - p[(int)FigureJoint.Hips]) with { Y = 0f }).Length() / moments;
            var across = p[(int)FigureJoint.HipL] - p[(int)FigureJoint.HipR];
            yaw += new Vector3(-across.Z, 0f, across.X);
        }

        return new CarryLook(carrier, hipsOne, hipsOther, low, foot, trunk, knees, hands, holds, near, MathF.Atan2(yaw.X, yaw.Z) * 180f / MathF.PI);
    }

    private static float ToBody(Vector3 hand, ReadOnlySpan<Vector3> joints)
    {
        var least = float.MaxValue;
        foreach (var (from, to) in PreviewClip.Lines)
        {
            var (a, b) = (joints[(int)from], joints[(int)to]);
            var share = Math.Clamp(Vector3.Dot(hand - a, b - a) / MathF.Max((b - a).LengthSquared(), 1e-6f), 0f, 1f);
            least = MathF.Min(least, Vector3.Distance(hand, a + (b - a) * share));
        }

        return least;
    }

    private static float Low(PreviewClip clip)
    {
        Span<Vector3> p = stackalloc Vector3[PreviewClip.Joints];
        var low = 0f;
        for (var k = 0; k < 8; k++)
        {
            clip.At(clip.Shown * k / 8, p);
            var least = float.MaxValue;
            foreach (var j in p)
                least = MathF.Min(least, j.Y);
            low += least / 8f;
        }

        return low;
    }

    public override string ToString() => FormattableString.Invariant($"carrier {Carrier} hips {HipsOne:F2} other {HipsOther:F2} low {LowOther:F2} foot {FootOther:F2} trunk {Trunk:F2} knees {Knees:F2} hands {Hands:F2} holds {Holds:F2} near {Near:F2} yaw {Yaw:F0}");
}
