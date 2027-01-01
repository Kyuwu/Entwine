using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> "anims-faces [part of a mod's name ...]": what the mods on this computer do to faces, read as the plugin reads it, with the game's own skeletons of them. Stops by itself after a minute. </summary>
internal static class AnimsFaces
{
    private static readonly Dictionary<(int, int), ClipBody?> Faces = new();

    /// <summary> The bones of one of the game's faces; null without the game. </summary>
    public static ClipBody? Face(int model, int folder)
    {
        if (Faces.TryGetValue((model, folder), out var known))
            return known;
        ClipBody? face = null;
        if (GameInstall.Read($"chara/human/c{model:D4}/skeleton/face/f{folder:D4}/skl_c{model:D4}f{folder:D4}.sklb") is { } sklb && sklb.AsSpan().IndexOf(HkTagfile.Magic) is >= 0 and var at)
            face = ClipBody.From(HavokSkeleton.Read(HkTagfile.Read(sklb.AsSpan(at))), 0);
        return Faces[(model, folder)] = face;
    }

    public static int Run(string[] names)
    {
        var clock = Stopwatch.StartNew();
        var (read, none, asked, whys) = (0, 0, 0, new SortedDictionary<string, int>());
        foreach (var mod in Directory.EnumerateDirectories(AnimsFind.Mods).Where(m => names.Length == 0 || names.Any(n => Path.GetFileName(m).Contains(n, StringComparison.OrdinalIgnoreCase))))
        {
            if (clock.Elapsed.TotalSeconds > 40)
            {
                Console.WriteLine($"stopped after 40 s, before {Path.GetFileName(mod)}");
                break;
            }

            if (ModFiles.Read(mod) is not { } files)
                continue;
            var options = new ModOptions(files);
            var said = 0;
            var all = files.Groups.SelectMany(g => g.Options.Concat(g.Containers)).Prepend(files.Default).SelectMany(o => o.Files).Where(f => f.Key.Contains("/animation/a0001/") && f.Key.EndsWith(".pap")).Select(f => f.Value).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var file in all.Take(names.Length > 0 ? 400 : 12))
            {
                FaceAsk? ask;
                PapFile pap;
                try
                {
                    var bytes = File.ReadAllBytes(Path.Combine(mod, file));
                    pap = PapFile.Read(bytes);
                    ask = ClipFaces.Ask(bytes, pap.Timelines, Math.Max(Array.FindIndex(pap.Entries, e => e.Face == 0), 0));
                }
                catch (Exception e) when (e is IOException or InvalidDataException)
                {
                    continue;
                }

                if (ask == null)
                    continue;
                asked++;
                foreach (var path in options.FacesOf(pap.ModelId, ask.Library).Take(1))
                {
                    var (model, folder) = (int.Parse(path.AsSpan(13, 4)), int.Parse(path.AsSpan(29, 4)));
                    if (Face(model, folder) is not { } face || options.Of(path) is not [var first, ..] || !File.Exists(Path.Combine(mod, first.File)))
                        continue;
                    var made = FaceMotion.Read(ask, face, [(File.ReadAllBytes(Path.Combine(mod, first.File)), true)]);
                    (read, none) = made == null ? (read, none + 1) : (read + 1, none);
                    if (said++ >= 2 && made != null)
                        continue;
                    Console.WriteLine($"{Path.GetFileName(mod)[..Math.Min(34, Path.GetFileName(mod).Length)]} | {ask.Library} c{model:D4} f{folder:D4}, {face.Names.Length} bones: {made?.Pieces.Count ?? 0} of {ask.Plays.Count}{(made == null ? $" NONE of {string.Join(", ", ask.Plays.Take(3).Select(p => p.Name))} in {string.Join(", ", ClipFile.Read(File.ReadAllBytes(Path.Combine(mod, first.File))).Pap.Entries.Take(4).Select(e => e.Name))}" : "")}");
                    foreach (var piece in made?.Pieces.Take(2) ?? [])
                        Console.WriteLine("      " + Tell(piece, face));
                }
            }
        }

        // And the game's own lips.
        foreach (var (model, folder) in new[] { (801, 2), (101, 2), (1401, 4) })
        {
            if (Face(model, folder) is not { } face || GameInstall.Read(AnimLibrary.PathOf("resident/face", model, folder)) is not { } bytes)
                continue;
            var pap = ClipFile.Read(bytes).Pap;
            var lips = pap.Entries.Where(e => e.Name.StartsWith("cfxl_")).ToArray();
            var made = FaceMotion.Read(new FaceAsk("", [.. lips.Select(e => new FacePlay(0f, 9f, 0f, e.Name))]), face, [(bytes, false)]);
            Console.WriteLine($"the game, c{model:D4} f{folder:D4}: {made?.Pieces.Count ?? 0} of {lips.Length} lips ({string.Join(", ", lips.Select(l => l.Name))})");
            foreach (var piece in made?.Pieces.Take(3) ?? [])
                Console.WriteLine("      " + Tell(piece, face));
        }

        Console.WriteLine($"{asked} animations ask for faces; of those with a file of their own in the mod {read} are read and {none} have nothing for that face; {clock.Elapsed.TotalSeconds:F0} s");
        return 0;
    }

    /// <summary> How many bones it moves, and how far those of the mouth, the lids and the eyes get from rest and go over the time. </summary>
    private static string Tell(FacePiece piece, ClipBody face)
    {
        var (into, least, most, far) = (new FaceChange[piece.Bones.Length], new Vector3[piece.Bones.Length], new Vector3[piece.Bones.Length], new float[piece.Bones.Length]);
        Array.Fill(least, new Vector3(9f));
        Array.Fill(most, new Vector3(-9f));
        var turn = new float[piece.Bones.Length];
        for (var t = 0; t < 60; t++)
        {
            piece.Sample(piece.Play.At + t * 0.11f, into);
            for (var i = 0; i < into.Length; i++)
            {
                if (piece.Bones[i].Length == 0)
                    continue;
                var rest = face.Rest[face.IndexOf(piece.Bones[i])];
                var home = new Vector3(rest.Translation.X, rest.Translation.Y, rest.Translation.Z);
                var at = Vector3.Transform(home, into[i].Turn) + into[i].Shift;
                (least[i], most[i], far[i]) = (Vector3.Min(least[i], at), Vector3.Max(most[i], at), MathF.Max(far[i], (at - home).Length()));
                turn[i] = MathF.Max(turn[i], 2f * MathF.Acos(Math.Clamp(MathF.Abs(into[i].Turn.W), 0f, 1f)) * 57.3f);
            }
        }

        string Of(string what) => Enumerable.Range(0, into.Length).Where(i => piece.Bones[i].Contains(what)).ToArray() is { Length: > 0 } of
            ? FormattableString.Invariant($"{what} {of.Max(i => far[i]) * 1000f:F1} mm {of.Max(i => turn[i]):F0} deg, goes {of.Max(i => (most[i] - least[i]).Length()) * 1000f:F1} mm") : $"no {what}";
        return $"{piece.Play.Name} at {piece.Play.At:F1} to {Math.Min(piece.Play.Until, 9999f):F1} from {piece.Play.Start:F1}, {piece.Bones.Count(b => b.Length > 0)} bones: {Of("lip")}; {Of("ago")}; {Of("mab")}; {Of("eye")}";
    }
}
