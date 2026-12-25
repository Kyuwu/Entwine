using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> "anims-clip same [mods] [seed]": looks in some of the mods for the same movement kept in two formats, and says how far the two readers are apart. </summary>
internal static class AnimsClipSame
{
    private static readonly string[] Joints = ["j_kosi", "j_kao", "j_te_l", "j_te_r", "j_asi_d_l", "j_asi_d_r", "j_hito_b_l", "j_hito_b_r"];

    private sealed record One(string Path, ClipFormat Format, int Model, float Duration, Vector3[] Places);

    public static int Run(string[] args)
    {
        var mods = args.Length > 0 ? int.Parse(args[0]) : 100;
        var seed = args.Length > 1 ? int.Parse(args[1]) : 1;
        var random = new Random(seed);
        var clock = Stopwatch.StartNew();
        var byMod = AnimsClipWord.Paps().GroupBy(p => p.Replace('\\', '/').Split('/')[2]).Where(g => g.Count() is > 1 and < 200).OrderBy(_ => random.Next()).Take(mods).ToArray();
        var errors = new Dictionary<string, List<double>>();
        var most = new Dictionary<string, List<double>>();
        var pairs = new Dictionary<string, int>();
        var clips = 0;
        Parallel.ForEach(byMod, new ParallelOptions { MaxDegreeOfParallelism = 6 }, mod =>
        {
            var read = new List<One>();
            // The game's own file of the same name counts too: some mods keep the game's movement and change something else.
            var files = mod.Select(path => (Path: path, Bytes: new FileInfo(path).Length > 6 << 20 ? null : File.ReadAllBytes(path))).ToList();
            foreach (var (path, bytes) in files.ToArray())
                if (bytes != null && bytes.Length > 26 && AnimsClipWord.Dressed(BitConverter.ToInt16(bytes, 10)) != null)
                    foreach (var folder in new[] { "emote", "resident", "emote_sp" })
                        lock (errors)
                            if (GameInstall.Read($"chara/human/c{BitConverter.ToInt16(bytes, 10):D4}/animation/a0001/bt_common/{folder}/{Path.GetFileName(path)}") is { } own)
                                files.Add(("game " + folder + "/" + Path.GetFileName(path), own));
            foreach (var (path, bytes) in files)
            {
                try
                {
                    if (bytes == null)
                        continue;
                    var file = ClipFile.Read(bytes);
                    if (!file.Pap.IsHuman || AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body)
                        continue;
                    var bones = Joints.Select(body.IndexOf).ToArray();
                    foreach (var entry in file.Pap.Entries)
                    {
                        var clip = file.Of(entry);
                        if (entry.Face != 0 || clip.Additive || clip.Duration < 0.3f || clip.Tracks < 40 || ClipTracks.Open(clip, body) is not { } tracks)
                            continue;
                        var pose = new ClipPose(clip, tracks, body, bones);
                        var places = new List<Vector3>();
                        for (var k = 0; k < 24; k++)
                        {
                            pose.Move(clip.Duration * (k + 0.5f) / 24f);
                            places.AddRange(bones.Select(pose.Place));
                        }

                        read.Add(new One(path, clip.Format, file.Pap.ModelId, clip.Duration, places.ToArray()));
                    }
                }
                catch (InvalidDataException)
                {
                    // Counted by the other word.
                }
            }

            lock (errors)
            {
                clips += read.Count;
                for (var i = 0; i < read.Count; i++)
                    for (var j = i + 1; j < read.Count; j++)
                    {
                        var (a, b) = (read[i], read[j]);
                        if (a.Format == b.Format || a.Model != b.Model || MathF.Abs(a.Duration - b.Duration) > 0.02f)
                            continue;
                        var off = a.Places.Zip(b.Places, Vector3.Distance).ToArray();
                        if (off.Order().ElementAt(off.Length / 2) > 0.01f)
                            continue;
                        if (args.Contains("list"))
                            Console.WriteLine($"  {a.Format} {Path.GetFileName(a.Path)} {b.Format} {Path.GetFileName(b.Path)} {a.Duration:F2} s: {string.Join(" ", Joints.Select((_, n) => (off.Where((_, k) => k % Joints.Length == n).Average() * 1000).ToString("F1")))} mm");
                        var key = string.Join(" and ", new[] { a.Format, b.Format }.Order());
                        pairs[key] = pairs.GetValueOrDefault(key) + 1;
                        if (!errors.TryGetValue(key, out var list))
                            (errors[key], most[key]) = (list = new(), new());
                        list.AddRange(off.Select(o => (double)o * 1000));
                        most[key].Add(off.Max() * 1000);
                    }
            }
        });

        Console.WriteLine($"{byMod.Length} mods, {clips} clips sampled");
        foreach (var (key, list) in errors)
            Console.WriteLine($"{key}: {pairs[key]} pairs of the same movement; joints apart {AnimsClipWord.Mid(list):F2} mm in the middle, {AnimsClipWord.High(list):F2} at 95 in 100, {AnimsClipWord.At(list, 0.99):F2} at 99; the worst joint of a pair {AnimsClipWord.Mid(most[key]):F2} mm in the middle");
        Console.WriteLine($"{clock.Elapsed.TotalSeconds:F1} s");
        return 0;
    }
}
