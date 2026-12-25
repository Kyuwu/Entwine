using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using Entwine.Companions;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> The files of a model of the user's own: when it is read again, what its .json may ask for, and what is left of older saves. </summary>
internal static partial class OrbiterTests
{
    private static void Own(T t, string folder)
    {
        Directory.CreateDirectory(folder);
        ReadAgain(t, folder);
        OnlyBeside(t, Path.Combine(folder, "models"));
        InMetres(t, folder);
        OlderSaves(t, Path.Combine(folder, "saves"));
    }

    private static string Toy(float height = 0.18f) => FriendTests.Cylinder(0.02f, height, rings: 24);

    /// <summary> The .json is put beside a model that was read already, changed and taken away again, with the .obj as it was. </summary>
    private static void ReadAgain(T t, string folder)
    {
        var (obj, json) = (Path.Combine(folder, "toy.obj"), Path.Combine(folder, "toy.json"));
        var saved = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        File.WriteAllText(obj, Toy());
        var bare = OwnModels.Stamp(obj);
        void Says(string stop, int minute)
        {
            File.WriteAllText(json, $$"""{ "tip": [0, 0.18, 0], "stop": [0, {{stop}}, 0], "shaft radius": 0.02 }""");
            File.SetLastWriteTimeUtc(json, saved.AddMinutes(minute));
        }

        Says("0.03", 1);
        var (put, one) = (OwnModels.Stamp(obj), OwnModels.Load(obj, out _));
        var same = OwnModels.Stamp(obj);
        Says("0.09", 2);
        var (changed, two) = (OwnModels.Stamp(obj), OwnModels.Load(obj, out _));
        File.Delete(json);
        var gone = OwnModels.Stamp(obj);
        t.Check("own model: it is read again when a .json is put beside it, changed or taken away, and not while nothing changes",
            put != bare && same == put && changed != put && gone == bare && OwnModels.Stamp(Path.Combine(folder, "nothing.obj")) != bare);
        t.Check($"own model: two .json files of one length are two models to the game ({one?.Id}, {one?.Fit?.Length * 100f:F0} cm; {two?.Id}, {two?.Fit?.Length * 100f:F0} cm)",
            one is { Fit.Length: > 0.14f } && two is { Fit.Length: < 0.1f } && one.Id != two.Id);
    }

    /// <summary> A .json somebody else made: it names files beside it or in a folder below, and no others, however it writes them. </summary>
    private static void OnlyBeside(T t, string folder)
    {
        string[] never = [@"\\server\share\x.tex", "//server/share/x.tex", @"\/server\share\x.tex", @"\\?\C:\x.tex", @"\\.\C:\x.tex", @"\??\C:\x.tex", @"\\?\UNC\server\share\x.tex", @"C:\x.tex", "C:/x.tex", "C:x.tex",
            "file://server/x.tex", @"\x.tex", "/x.tex", "..", @"..\x.tex", "../x.tex", @"below\..\..\x.tex", "below/../x.tex", @".. \x.tex", @"...\x.tex", @"below\.. \..\x.tex", " /x.tex", @" \\server\share\x.tex",
            "NUL", "nul.tex", "CON", @"below\AUX", "aux.", "COM1", "com9.tex", "LPT\u00B9", "PRN .tex", "CONIN$", "x.tex:other", ""];
        var taken = never.Where(name => OwnModels.Beside(folder, name) != null).ToArray();
        t.Check($"own look: a file its .json names on another computer or drive, a way up, or a device is refused by its name alone ({never.Length} ways to write it; taken: [{string.Join(", ", taken)}])", taken.Length == 0);
        string[] fine = ["x.tex", "./x.tex", @"below\deeper\x.tex", "game/v01_c0201a0084_wrs_b_d.tex", "with spaces (2).tex", "..x.tex", "comet.tex", "Console.tex", "\u732B.tex"];
        var odd = fine.Where(name => OwnModels.Beside(folder, name) != Path.GetFullPath(Path.Combine(folder, name))).ToArray();
        t.Check($"own look: one beside it or in a folder below is found ({fine.Length} ways to write it; not: [{string.Join(", ", odd)}]), also for a model right on a drive",
            odd.Length == 0 && OwnModels.Beside(@"C:\", "x.tex") == @"C:\x.tex");

        // The same with files that are really there: in the folder next door, and that folder by way of the network.
        var (below, next) = (Path.Combine(folder, "game"), folder + "-next");
        var material = CumMaterial.Build(Template, new Vector3(0.9f, 0.6f, 0.6f), "chara/accessory/a0001/texture/test_n.tex", "chara/accessory/a0001/texture/test_m.tex", "chara/accessory/a0001/texture/test_id.tex", out _)!;
        foreach (var at in new[] { below, next })
        {
            Directory.CreateDirectory(at);
            File.WriteAllBytes(Path.Combine(at, "look.mtrl"), material);
            File.WriteAllBytes(Path.Combine(at, "look.tex"), CumTex.Mask());
        }

        string? Read(string materialAt, string texturesAt, out OrbiterModel? model)
        {
            var textures = CumMaterial.Read(material, out _)!.Textures.ToDictionary(name => name, _ => Path.Combine(texturesAt, "look.tex"));
            model = OwnModels.Read(Toy(), JsonSerializer.Serialize(new { look = new { material = Path.Combine(materialAt, "look.mtrl"), textures } }), folder, "look", 1u, out var why);
            return why;
        }

        var ways = new[] { next, Path.Combine("..", Path.GetFileName(next)), $@"\\127.0.0.1\{next[0]}$\{next[3..]}" };
        var refused = ways.All(way => Read(way, "game", out var a)!.Contains("not beside it", StringComparison.Ordinal) && a == null && Read("game", way, out var b)!.Contains("not beside it", StringComparison.Ordinal) && b == null);
        t.Check("own look: a material or texture that is there, but next door or over the network, is refused in words; the same from a folder below is taken",
            refused && Read("game", "game", out var mine)!.Length == 0 && mine?.Look is { } look && look.Material == Path.Combine(below, "look.mtrl"));
    }

    /// <summary> An .obj in metres with a .json in other units, or with numbers of another model. </summary>
    private static void InMetres(T t, string folder)
    {
        string? Refused(string json) => OwnModels.Read(Toy(), json, folder, "units", 1u, out var why) == null ? why : null;
        var odd = new[]
        {
            """{ "tip": [0, 18, 0], "stop": [0, 3, 0], "shaft radius": 0.02 }""",
            """{ "tip": [0, 18, 0], "stop": [0, 3, 0], "insertable length": 15, "shaft radius": 2 }""",
            """{ "tip": [0, 180, 0], "stop": [0, 30, 0], "shaft radius": 20 }""",
            """{ "tip": [0, 0.18, 0], "stop": [0, 0.03, 0], "insertable length": 1.5, "shaft radius": 0.02 }""",
            """{ "tip": [0, 0.18, 0], "stop": [0, 0.03, 0], "shaft radius": 2 }""",
            """{ "tip": [0, 1e30, 0], "stop": [0, 0.03, 0], "shaft radius": 0.02 }""",
        }.Where(json => Refused(json)?.Contains("metres", StringComparison.Ordinal) != true).ToArray();
        t.Check($"own model: numbers in its .json that cannot be this model's are refused, and it says to give them in metres (not: [{string.Join(" ", odd)}])", odd.Length == 0);
        t.Check("own model: a tip a little past it and a shaft a little thicker are taken",
            Refused("""{ "tip": [0, 0.2, 0], "stop": [0, -0.01, 0], "shaft radius": 0.03 }""") == null);
    }

    /// <summary> Saved again and again in a modelling program, with the friend out. </summary>
    private static void OlderSaves(T t, string folder)
    {
        // Which models are shown is known to the whole computer: other checks that run at the same time are not to have these.
        var run = (uint)Environment.ProcessId << 12;
        OrbiterModel Save(uint key) => OwnModels.Read(Toy(0.18f + key % 100 * 0.0001f), null, folder, "toy", run + key, out _)!;
        string[] Left() => [.. Directory.GetFiles(folder).Select(file => Path.GetFileName(file)!).Order(StringComparer.Ordinal)];

        // Another game on this computer shows a model of its own, and so do others' files whose names are only like ours.
        using var other = new OrbiterFiles(folder, Game);
        var theirs = other.Prepare(Save(0xfff));
        string[] notOurs = ["mt_own-notes.mtrl", "own-00000001.mdl", "mt_own-00000001.mtrl.txt", "mt_own-0000000G.mtrl", "mt_heart.mtrl"];
        foreach (var name in notOurs)
            File.WriteAllText(Path.Combine(folder, name), "keep");
        var below = Directory.CreateDirectory(Path.Combine(folder, "below")).FullName;
        File.WriteAllText(Path.Combine(below, "mt_own-00000001.mtrl"), "keep");

        var files = new OrbiterFiles(folder, Game);
        CumFiles.Prepared made = null!;
        for (var i = 1u; i <= 10; i++)
            made = files.Prepare(Save(i));
        var saves = Left().Where(name => name.Contains("own-", StringComparison.Ordinal) && !notOurs.Contains(name)).ToArray();
        t.Check($"own model files: ten saves leave the last one and what another game on this computer shows ([{string.Join(", ", saves)}])",
            made.Ready && theirs.Ready && saves.Length == 4 && made.Files.Values.All(File.Exists) && theirs.Files.Values.All(File.Exists));
        t.Check("own model files: nothing else goes, there or in a folder below",
            notOurs.All(name => File.Exists(Path.Combine(folder, name))) && File.Exists(Path.Combine(below, "mt_own-00000001.mtrl")));

        // One that something has open stays, and goes the next time; the other game gone, its model goes too.
        var held = made.Files[CumAsset.Model];
        using (File.Exists(held) ? new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read) : null)
            made = files.Prepare(Save(11));
        var kept = made.Ready && File.Exists(held);
        other.Dispose();
        files.Prepare(OrbiterModels.All[0]);
        saves = [.. Left().Where(name => name.Contains("own-", StringComparison.Ordinal) && !notOurs.Contains(name))];
        t.Check($"own model files: one that is open somewhere stays until it is not, and with another model picked none is left ({saves.Length})", kept && saves.Length == 0);
        files.Dispose();
        var (before, late) = (Left().Length, files.Prepare(Save(12)));
        t.Check("own model files: a write asked for right before unloading is not begun after it", !late.Ready && Left().Length == before);

        // Others picked frame after frame, with the first still being written beside the game: the clearing up of one that is not wanted any more must not come last.
        var (rig, lost) = (new Rig(folder, filesInline: false), 0);
        for (var i = 20u; i < 180; i += 4)
        {
            // The one of before goes in the first frame, the next one's write begins in the second.
            foreach (var pick in new[] { Save(i), Save(i), Save(i + 1), Save(i + 2), Save(i + 3) })
            {
                rig.Wanted = pick;
                rig.Frame();
            }

            for (var wait = 0; wait < 2000 && !(rig.Body.Ready && rig.Penumbra.Collections.Count == 1 && rig.Thing!.ModelFile!.EndsWith(OrbiterFiles.ModelName(rig.Wanted!), StringComparison.Ordinal)); wait++)
            {
                rig.Frame();
                Thread.Sleep(wait < 100 ? 0 : 1);
            }

            lost += rig.Body.Ready && rig.Penumbra.Collections.Values.All(added => added.Values.All(File.Exists)) ? 0 : 1;
        }

        rig.Body.Dispose();
        t.Check($"own model files: four picked in a row, faster than they are written: the one that shows has its files ({lost} of 40 lost them)", lost == 0);
    }
}
