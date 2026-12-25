using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> "anims-find [folder]": looks through the mods on this computer, prints how many animations for two there are, and writes the whole list down as json. Reads only. </summary>
internal static class AnimsFind
{
    public const string Mods = "E:/DAWNTRAILMODS";
    private static readonly string Out = System.IO.Path.Combine(AnimsScore.Notes, "found.json");

    public static void Run(string? folder)
    {
        folder ??= Mods;
        if (!Directory.Exists(folder))
        {
            Console.WriteLine($"no mods at {folder}");
            return;
        }

        // Twice: the first time the disk is asked, and the code is made ready.
        List<ModFiles> mods = [];
        List<FoundAnim> found = [];
        for (var turn = 0; turn < 3; turn++)
        {
            var began = Stopwatch.GetTimestamp();
            mods = ModFiles.ReadAll(folder);
            var read = Stopwatch.GetElapsedTime(began);
            began = Stopwatch.GetTimestamp();
            found = Finder.Find(mods);
            Console.WriteLine($"read {mods.Count} mods with animations in {read.TotalMilliseconds:F0} ms, found {found.Count} in {Stopwatch.GetElapsedTime(began).TotalMilliseconds:F0} ms");
        }

        var sure = found.Where(f => f.Sure >= FoundAnim.SureEnough).ToList();
        Console.WriteLine($"sure enough: {sure.Count}, for two {sure.Count(f => f.People == 2)}, three {sure.Count(f => f.People == 3)}, more {sure.Count(f => f.People > 3)}; everyday {sure.Count(f => !f.Adult)}");
        Console.WriteLine($"out of {sure.Select(f => f.Mod).Distinct().Count()} mods; also in others: {sure.Count(f => f.AlsoIn.Count > 0)}; with several makes: {sure.Count(f => f.Variants.Count > 1)}");
        Console.WriteLine($"sides: {sure.Count(f => f.Parts.All(p => p.Side != PartSide.Unknown))} known, {sure.Count(f => f.Parts.All(p => p.Side == PartSide.Unknown))} not");
        foreach (var band in found.GroupBy(f => MathF.Floor(f.Sure * 10f) / 10f).OrderByDescending(g => g.Key))
            Console.WriteLine($"  sure {band.Key:F1}: {band.Count()}");
        Console.WriteLine($"names: longest {found.Max(f => f.Name.Length)}, over 24 letters {found.Count(f => f.Name.Length > 24)}, more than once {found.Count - found.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()}, ids more than once {found.Count - found.Select(f => f.Id).Distinct().Count()}");

        // A mod's list can name files that are not there: looked up, not opened.
        var files = sure.SelectMany(f => f.Variants).SelectMany(v => v.Parts).SelectMany(p => p.Files.Values.Select(file => Path.Combine(folder, p.Mod, file))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Console.WriteLine($"files: {files.Count} different ones behind them, {files.Count(f => !File.Exists(f))} not there; finds whose first pick misses one: {sure.Count(f => f.Parts.Any(p => p.Files.Values.Any(file => !File.Exists(Path.Combine(folder, p.Mod, file)))))}");
        var turned = Finder.Find([.. mods.AsEnumerable().Reverse()]);
        Console.WriteLine($"the same list whatever order the mods come in: {turned.Select(f => (f.Id, f.Name, f.Sure, f.Variants.Count)).SequenceEqual(found.Select(f => (f.Id, f.Name, f.Sure, f.Variants.Count)))}");

        object Role(AnimPart part) => new
        {
            label = part.Label, side = part.Side.ToString(), sideSure = MathF.Round(part.SideSure, 2), emote = EmoteNames.Name(part.Emote), key = part.Emote.Key, option = part.Option, mod = part.Mod,
            files = part.Files.ToDictionary(f => $"c{f.Key:D4}", f => f.Value),
        };
        var list = found.Select(f => new
        {
            id = f.Id, mod = f.Mod, modName = f.ModName, name = f.Name, cover = f.Cover, kind = f.People switch { 2 => "pair", 3 => "three", _ => "more" }, people = f.People, sure = f.Sure, why = f.Why, adult = f.Adult,
            adultWhy = f.AdultWhy, place = f.Place.ToString(), roles = f.Parts.Select(Role), makes = f.Variants.Count, variants = f.Variants.Select(v => new { note = v.Note, options = v.Parts.Select(p => p.Option).Distinct() }),
            alsoIn = f.AlsoIn,
        });
        var json = JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        if (Directory.Exists(Path.GetDirectoryName(Out)))
            File.WriteAllText(Out, json);
        Console.WriteLine($"written to {Out}");
    }
}
