using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> What can be picked for an animation in its mod: which settings matter for it, what is played with what is picked, and that it is what Penumbra has. </summary>
internal static class AnimChoiceTests
{
    private const string Dance = "chara/human/c0101/animation/a0001/bt_common/emote/dance01_loop.pap", Other = "chara/human/c0101/animation/a0001/bt_common/emote/dance02_loop.pap";
    private const string Song = "sound/vfx/song.scd", Lights = "vfx/lights.avfx", Picture = "vfx/lights.atex";

    private static ModOption O(string name, params (string Path, string File)[] files) => new(name, "", [.. files.Select(f => new KeyValuePair<string, string>(f.Path, f.File))]);
    private static ModGroup One(string name, int start, params ModOption[] options) => new(name, "", ModGroupKind.Single, (ulong)start, options, []);
    private static ModGroup Many(string name, ulong start, params ModOption[] options) => new(name, "", ModGroupKind.Multi, start, options, []);
    private static ModFiles Mod(ModOption start, params ModGroup[] groups) => new("mod", "Mod", "Somebody", "", start, groups);
    private static AnimPart Part(string file, int race = 101, int madeFor = 0) => new("mod", "", new EmoteId(AnimPlace.Free, 1, "emote/dance01_loop"), new Dictionary<int, string> { [race] = file }, PartSide.Unknown, 0f, "") { Shown = file, MadeFor = madeFor };
    private static FoundAnim Anim(params AnimPart[] makes) => new() { Id = "a", Name = "A", Mod = "mod", ModName = "Mod", Author = "", Sure = 1f, Why = "", Adult = false, AdultWhy = "", Variants = [.. makes.Select(p => new AnimVariant("", [p]))] };

    private static Dictionary<string, IReadOnlyList<string>> Picked(params (string Group, string[] Options)[] picked) => picked.ToDictionary(p => p.Group, p => (IReadOnlyList<string>)p.Options);

    /// <summary> Every animation asks for the song and the lights, and the lights for their picture. </summary>
    private static TileChoice Choice(ModFiles mod, FoundAnim anim, Dictionary<string, IReadOnlyList<string>>? picked = null, int race = 101)
        => new(anim, new ModOptions(mod), picked, (race, 0), new TileChoice.Reads(_ => new ClipAsks([Song], [Lights]), _ => [Picture]));

    private static string Tell(TileChoice choice) => string.Join("; ", choice.Settings.Select(s => $"{s.Name}{(s.Many ? "*" : "")}: {string.Join(", ", s.Options.Select(o => o.On ? $"[{o.Name}]" : o.Name))}"));

    public static void Run(T t)
    {
        // As in the mod it was asked for: one dance, and four options with the same movement but other songs, with lights or without.
        var cat = Mod(O(""), One("Lights", 1, O("Disco", (Dance, "a.pap"), (Song, "sad.scd"), (Lights, "disco.avfx")), O("Sad", (Dance, "a.pap"), (Song, "sad.scd")),
            O("Mental", (Dance, "a.pap"), (Song, "mental.scd"), (Lights, "disco.avfx")), O("Banjo", (Dance, "a.pap"), (Song, "banjo.scd"))));
        var as_ = Choice(cat, Anim(Part("a.pap")));
        t.Check($"choices: four songs for one dance are one setting, as its author set it ({Tell(as_)})", Tell(as_) == "Lights: Disco, [Sad], Mental, Banjo");
        t.Check("choices: without lights there are none, and the song is that one's", as_.Of(Lights).From == CueFrom.Off && as_.Of(Song) == (CueFrom.File, "sad.scd") && as_.Of("sound/other.scd").From == CueFrom.Any);
        var mental = Choice(cat, Anim(Part("a.pap")), Picked(("Lights", ["Mental"])));
        t.Check($"choices: another one picked brings its song and its lights ({Tell(mental)})", Tell(mental) == "Lights: Disco, Sad, [Mental], Banjo" && mental.Of(Song).File == "mental.scd" && mental.Of(Lights).File == "disco.avfx" && mental.Print != as_.Print);
        t.Check("choices: a pair is told which file only where the path does not say it", as_.Exactly(Song) == null && mental.Exactly(Song) == $"{Song}|mental.scd" && mental.Exactly(Lights) == null);
        t.Check("choices: what the mod does not have is as the author set it", Tell(Choice(cat, Anim(Part("a.pap")), Picked(("Lights", ["Gone"]), ("Nothing", ["On"])))) == Tell(as_));

        // A pack: other dances are no setting of this one, and each has its own song under the same name.
        var pack = Mod(O(""), One("Dance", 0, O("First", (Dance, "a.pap"), (Song, "a.scd")), O("Second", (Dance, "b.pap"), (Song, "b.scd")), O("Off")), One("Lights", 0, O("None"), O("Blue", (Lights, "blue.avfx"))), One("Credits", 0, O("Thank you"), O("Bye")));
        var second = Choice(pack, Anim(Part("b.pap")));
        t.Check($"choices: in a pack only what is for all of it is a setting, never the other dances, nor credits ({Tell(second)})", Tell(second) == "Lights: [None], Blue");
        t.Check($"choices: one of a pack has its own song whatever is picked ({second.Of(Song).File})", second.Of(Song).File == "b.scd" && Choice(pack, Anim(Part("a.pap"))).Of(Song).File == "a.scd");
        var switches = Mod(O(""), Many("Dances", 3, O("First", (Dance, "a.pap"), (Song, "a.scd")), O("Second", (Other, "b.pap"), (Song, "b.scd"))));
        t.Check("choices: also where all of them are switched on at once", Choice(switches, Anim(Part("b.pap"))) is { Settings.Count: 0 } b && b.Of(Song).File == "b.scd" && Choice(switches, Anim(Part("a.pap"))).Of(Song).File == "a.scd");

        // Switches, of which the one with the animation itself is none.
        var extras = Mod(O(""), Many("Parts", 1, O("Dance", (Dance, "a.pap")), O("Music", (Song, "a.scd")), O("Lights", (Lights, "blue.avfx")), O("Icon", ("ui/icon.tex", "i.tex"))));
        var none = Choice(extras, Anim(Part("a.pap")));
        t.Check($"choices: switches that matter, without the one of the dance itself ({Tell(none)})", Tell(none) == "Parts*: Music, Lights" && none.Of(Song).From == CueFrom.Off);
        var picked = Picked(("Parts", ["Dance", "Lights", "Icon"]));
        var some = Choice(extras, Anim(Part("a.pap")), picked);
        t.Check("choices: a click on one leaves all the others as they are, also those that are not shown", some.After(some.Settings[0], some.Settings[0].Options[0], picked) is ("Parts", ["Dance", "Music", "Lights", "Icon"])
            && some.After(some.Settings[0], some.Settings[0].Options[1], picked) is ("Parts", ["Dance", "Icon"]));
        t.Check("choices: a click on one of several picks that one", as_.After(as_.Settings[0], as_.Settings[0].Options[3], null) is ("Lights", ["Banjo"]));

        // Who goes first, as in Penumbra: the higher priority, then the later group; what is always there comes last.
        ModGroup Song1(string name, int priority, string file) => One(name, 1, O("Off"), O("On", (Song, file))) with { Priority = priority };
        string First(params ModGroup[] groups) => Choice(Mod(O("", (Dance, "a.pap"), (Song, "always.scd")), groups), Anim(Part("a.pap"))).Of(Song).File;
        t.Check("choices: the later group goes first, and a higher priority before that", First(Song1("A", 0, "a.scd"), Song1("B", 0, "b.scd")) == "b.scd" && First(Song1("A", 2, "a.scd"), Song1("B", 1, "b.scd")) == "a.scd" && First() == "always.scd");
        var two = Many("Songs", 3, O("Low", (Song, "low.scd")), O("High", (Song, "high.scd")) with { Priority = 5 });
        t.Check("choices: of two switches the one with the higher priority", First(two) == "high.scd");
        t.Check($"choices: a switch that another one covers up stays in the list ({Tell(Choice(Mod(O("", (Dance, "a.pap")), two), Anim(Part("a.pap"))))})", Tell(Choice(Mod(O("", (Dance, "a.pap")), two), Anim(Part("a.pap")))) == "Songs*: [Low], [High]");
        var hushed = Mod(O("", (Dance, "a.pap")), One("Song", 0, O("A", (Song, "a.scd")), O("B", (Song, "b.scd"))), One("Hush", 0, O("No"), O("Yes", (Song, "hush.scd"))) with { Priority = 9 });
        t.Check("choices: and so does a setting that another one covers up", Tell(Choice(hushed, Anim(Part("a.pap")), Picked(("Hush", ["Yes"])))) == "Song: [A], B; Hush: No, [Yes]");

        // Makes of one animation: the pace is picked, the body is not.
        var paces = Mod(O(""), One("Pace", 0, O("Quick", (Dance, "a.pap")), O("Slow", (Dance, "slow.pap"))));
        var made = Anim(Part("a.pap"), Part("slow.pap"));
        t.Check("choices: a slower make is a setting, and plays when it is picked", Tell(Choice(paces, made)) == "Pace: [Quick], Slow" && Choice(paces, made).Make([101]) == made.Variants[0] && Choice(paces, made, Picked(("Pace", ["Slow"]))).Make([101]) == made.Variants[1]);
        var both = Many("Which", 0, O("Hers", ("chara/human/c0801/animation/a0001/bt_common/emote/dance01_loop.pap", "hers.pap"), (Song, "hers.scd")), O("His", (Dance, "his.pap"), (Song, "his.scd")));
        var pair = Anim(new AnimPart("mod", "", new EmoteId(AnimPlace.Free, 1, "emote/dance01_loop"), new Dictionary<int, string> { [101] = "his.pap", [801] = "hers.pap" }, PartSide.Unknown, 0f, ""));
        t.Check("choices: with nothing picked in a pack it is the option for one's own body", Choice(Mod(O(""), both), pair).Of(Song).File == "his.scd" && Choice(Mod(O(""), both), pair, race: 801).Of(Song).File == "hers.scd");
        var bodies = Anim(Part("a.pap", 101, Bodies.Bit(101)), Part("slow.pap", 101, Bodies.Bit(901)));
        t.Check("choices: one made for another body does not play because it is picked", Choice(paces, bodies, Picked(("Pace", ["Slow"]))).Make([101]) == bodies.Variants[0]);

        // A mix of switches with files for each mix.
        var mix = Mod(O("", (Dance, "a.pap")), new ModGroup("Mix", "", ModGroupKind.Combining, 1, [O("Song"), O("Loud")], [O(""), O("", (Song, "soft.scd")), O(""), O("", (Song, "loud.scd"))]));
        t.Check($"choices: switches with files for each mix of them ({Tell(Choice(mix, Anim(Part("a.pap"))))})", Tell(Choice(mix, Anim(Part("a.pap")))) == "Mix*: [Song], Loud" && Choice(mix, Anim(Part("a.pap"))).Of(Song).File == "soft.scd" && Choice(mix, Anim(Part("a.pap")), Picked(("Mix", ["Song", "Loud"]))).Of(Song).File == "loud.scd");
        t.Check("choices: a mod that cannot be read says nothing", new TileChoice(Anim(Part("a.pap")), null, null, (101, 0), default) is { Settings.Count: 0 } nothing && nothing.Of(Song).From == CueFrom.Any && nothing.Make([101]) != null);

        Names(t);
    }

    /// <summary> Penumbra knows a name by every space in it. </summary>
    private static void Names(T t)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"entwine-choices-{Environment.ProcessId}")).FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "meta.json"), $$"""{ "FileVersion": 4, "Name": "Mod", "DefaultData": { "Files": { "{{Dance}}": "a.pap" } }, "Groups": [ { "Name": " Song ", "Type": "Single", "Priority": 3, "DefaultSettings": 1, "Options": [ { "Name": "None" }, { "Name": "  Loud ", "Files": { "{{Song}}": "loud.scd" } } ] } ] }""");
            var mod = ModFiles.Read(folder)!;
            var (group, choice) = (mod.Groups[0], Choice(mod, Anim(Part("a.pap")), Picked((" Song ", ["  Loud "]))));
            t.Check($"choices: a name with spaces round it is shown without them, and picked with them ({Tell(choice)})", group is { Name: "Song", Key: " Song ", Priority: 3 } && Tell(choice) == "Song: None, [Loud]" && choice.After(choice.Settings[0], choice.Settings[0].Options[1], null) is (" Song ", ["  Loud "]));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary> "anims-choices FOLDER [collection.json]": what can be picked in the mods on this computer, with what is picked in that collection. Reads both, writes only into the folder. </summary>
    public static int Probe(string folder, string? collection)
    {
        AnimsClipWord.Dressed(101);
        using var library = new AnimLibrary(AnimsFind.Mods, folder, AnimsClipWord.Dressed);
        library.Refresh().Wait();
        var saved = new Dictionary<string, Dictionary<string, IReadOnlyList<string>>>(StringComparer.OrdinalIgnoreCase);
        if (collection != null)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(collection));
            foreach (var mod in json.RootElement.GetProperty("Settings").EnumerateObject())
                if (mod.Value.TryGetProperty("Settings", out var settings) && ModFiles.Read(Path.Combine(AnimsFind.Mods, mod.Name)) is { } files)
                    saved[mod.Name] = settings.EnumerateObject().Select(s => (s.Name, Group: files.Groups.FirstOrDefault(g => g.Key == s.Name), Value: s.Value.TryGetUInt64(out var bits) ? bits : 0)).Where(s => s.Group != null)
                        .ToDictionary(s => s.Name, s => (IReadOnlyList<string>)[.. s.Group!.Options.Where((_, o) => s.Group.Many ? o < 64 && (s.Value >> o & 1) != 0 : s.Value == (ulong)o).Select(o => o.Key)]);
        }

        foreach (var (mod, picked) in saved)
            library.Picked(mod, picked);
        var (clock, most, with, lines) = (Stopwatch.StartNew(), 0.0, 0, new List<string>());
        foreach (var tile in library.Tiles)
        {
            var began = clock.Elapsed.TotalMilliseconds;
            var choice = library.ChoiceOf(tile, tile.Solo ? (801, 0) : (101, 801));
            var took = clock.Elapsed.TotalMilliseconds - began;
            most = Math.Max(most, took);
            with += choice.Settings.Count > 0 ? 1 : 0;
            var off = choice.Print.Split('\n').Count(l => l.EndsWith(" off", StringComparison.Ordinal));
            lines.Add($"{(tile.Solo ? "one" : "two")}\t{(tile.Adult ? "adult" : "everyday")}\t{tile.Anim.Mod}\t{tile.Name}\t{(saved.ContainsKey(tile.Anim.Mod) ? "picked" : "as it comes")}\toff {off}\t{Tell(choice)}\t{took:F0}");
        }

        File.WriteAllLines(Path.Combine(folder, "choices.txt"), lines);
        Console.WriteLine($"{library.Tiles.Count} animations, {with} with something to pick; {clock.Elapsed.TotalMilliseconds:F0} ms for all, {most:F0} ms at most for one; {saved.Count} mods picked in");
        return 0;
    }
}
