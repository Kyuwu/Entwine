using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> "anims-facts FOLDER": writes down what the clips behind every find show (where the joints are, twelve times a second, and what the bones only some bodies have do), to work out
/// outside of here what tells a pair from two strangers and who gives from who takes. Numbers only. Reads the mods, writes only into the folder given. </summary>
internal static class AnimsFacts
{
    private const int Moments = 72;
    private static readonly string[] Extra = ["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f", "iv_koumon", "iv_koumon_l", "iv_koumon_r", "iv_omanko", "iv_inshin_l", "iv_inshin_r", "iv_kuritto", "j_f_ago", "j_ago"];

    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var found = Finder.Find(ModFiles.ReadAll(AnimsFind.Mods));
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var finds = found.Select(f => new
        {
            id = f.Id, name = f.Name, mod = f.Mod, sure = f.Sure, adult = f.Adult, people = f.People,
            parts = f.Parts.Select((p, i) => new { file = Path(p, i), emote = p.Emote.Key, side = p.Side.ToString(), sideSure = p.SideSure, label = p.Label }).ToArray(),
        }).ToArray();
        foreach (var part in finds.SelectMany(f => f.parts))
            wanted.Add(part.file);

        // And what mods for one person have on several emotes: these are no pairs.
        foreach (var file in Directory.GetFiles(AnimsScore.Notes, "label-?.json"))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var mod in json.RootElement.EnumerateArray().Where(m => m.GetProperty("kind").GetString() == "solo"))
                if (ModFiles.Read($"{AnimsFind.Mods}/{mod.GetProperty("mod").GetString()}", ".pap") is { } read)
                    foreach (var one in read.Groups.SelectMany(g => g.Options).Append(read.Default).SelectMany(o => o.Files).Where(f => EmoteNames.TryRead(f.Key, out _, out var e) && e.Loops).Select(f => $"{read.Folder}|{f.Value}").Distinct().Take(12))
                        wanted.Add(one);
        }

        var all = wanted.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var facts = new object[all.Length];
        var places = new float[all.Length][];
        Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, () => new ClipReader(), (i, _, reader) =>
        {
            (facts[i], places[i]) = One(reader, all[i]);
            return reader;
        }, _ => { });
        File.WriteAllText($"{folder}/facts.json", JsonSerializer.Serialize(new { finds, clips = facts }));
        using var to = new BinaryWriter(File.Create($"{folder}/places.bin"));
        foreach (var place in places)
            foreach (var number in place)
                to.Write(number);
        Console.WriteLine($"{finds.Length} finds, {all.Length} clips written");
        return 0;
    }

    private static string Path(AnimPart part, int nth) => $"{part.Mod}|{part.Files.OrderBy(f => f.Key == (part.Side == PartSide.Takes || part.Side == PartSide.Unknown && nth > 0 ? 801 : 101) ? 0 : 1).First().Value}";

    private static (object, float[]) One(ClipReader reader, string file)
    {
        var places = new float[Moments * PreviewClip.Joints * 3];
        try
        {
            var read = ClipFile.Read(reader.Load($"{AnimsFind.Mods}/{file.Replace('|', '/')}"));
            var clip = read.Of(read.Pap.Entries[0]);
            var body = AnimsClipWord.Dressed(read.Pap.ModelId);
            if (body == null || ClipTracks.Open(clip, body) is not { } tracks || PreviewClip.Make(clip, tracks, body) is not { } preview)
                return (new { file, why = "no preview" }, places);

            var joints = new Vector3[PreviewClip.Joints];
            for (var k = 0; k < Moments; k++)
            {
                preview.At(k / 12f, joints);
                for (var j = 0; j < joints.Length; j++)
                    (places[(k * joints.Length + j) * 3], places[(k * joints.Length + j) * 3 + 1], places[(k * joints.Length + j) * 3 + 2]) = (joints[j].X, joints[j].Y, joints[j].Z);
            }

            // How far each of the bones is from rest on average, and how much it goes on moving.
            var extra = new Dictionary<string, float[]>();
            var bones = Extra.Select(body.IndexOf).ToArray();
            var had = new HashSet<int>(clip.Bones);
            var sampled = new QsTransform[clip.Tracks];
            var seen = bones.Select(_ => new List<QsTransform>()).ToArray();
            for (var k = 0; k < 16; k++)
            {
                tracks.Sample(clip.Duration * k / 16f, default, sampled);
                for (var b = 0; b < bones.Length; b++)
                    if (bones[b] >= 0 && Array.IndexOf(clip.Bones, bones[b]) is var at and >= 0)
                        seen[b].Add(sampled[at]);
            }

            for (var b = 0; b < bones.Length; b++)
            {
                if (seen[b].Count == 0)
                    continue;
                var rest = body.Rest[bones[b]];
                extra[Extra[b]] =
                [
                    seen[b].Average(s => AnimsClipWord.Angle(s.Rotation, rest.Rotation)) * 57.3f, seen[b].Average(s => Vector4.Distance(s.Translation with { W = 0 }, rest.Translation with { W = 0 })) * 100f, seen[b].Average(s => s.Scale.X),
                    seen[b].Max(s => AnimsClipWord.Angle(s.Rotation, seen[b][0].Rotation)) * 57.3f, seen[b].Max(s => Vector4.Distance(s.Translation with { W = 0 }, seen[b][0].Translation with { W = 0 })) * 100f, seen[b].Max(s => s.Scale.X) - seen[b].Min(s => s.Scale.X),
                ];
            }

            return (new { file, why = "", duration = clip.Duration, tracks = clip.Tracks, model = read.Pap.ModelId, format = clip.Format.ToString(), needed = clip.BonesNeeded, extra }, places);
        }
        catch (InvalidDataException e)
        {
            return (new { file, why = e.Message }, places);
        }
    }
}
