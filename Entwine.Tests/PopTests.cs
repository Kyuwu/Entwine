using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pops;
using Newtonsoft.Json;
using static Entwine.Tests.AnimEffectFiles;

namespace Entwine.Tests;

/// <summary> Keys for moodles and for effects out of mods: what is saved, which effects are found, and how they come and go on a body. The page itself is in the preview's "keys". </summary>
internal static class PopTests
{
    private const string Glow = "vfx/somebody/two_hearts2.avfx", Sign = "vfx/somebody/sign.avfx", Picture = "vfx/somebody/one.atex";

    public static unsafe void Run(T t)
    {
        Saved(t);
        Lasts(t);
        var root = Path.Combine(Path.GetTempPath(), $"entwine-pops-{Environment.ProcessId}");
        try
        {
            Found(t, root);
            Shown(t, root);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        Real(t);
    }

    private static void Saved(T t)
    {
        var moodle = Guid.NewGuid();
        KeyPop Effect(string mod, string path) => new() { Kind = KeyPopKind.Effect, Mod = mod, Path = path, Title = "x" };
        var kept = KeyPop.SanitizeAll([KeyPop.Of(moodle, "Shy"), null!, KeyPop.Of(moodle, "Shy again"), Effect("One", Glow), Effect("ONE", Glow), Effect("Two", Glow), KeyPop.Of(Guid.Empty, "None"), Effect("..", Glow),
            Effect("One\\..\\..", Glow), Effect("", Glow), Effect("One", "vfx/a.atex"), Effect("One", "../a.avfx"), new() { Kind = (KeyPopKind)9, Moodle = moodle }]);
        t.Check($"kept keys: each moodle and each effect once, and nothing that is no moodle and no file of a mod ({string.Join(", ", kept.Select(k => k.Title + k.Mod))})",
            kept is [{ Kind: KeyPopKind.Moodle, Title: "Shy" }, { Mod: "One" }, { Mod: "Two" }] && KeyPop.SanitizeAll(null).Count == 0);
        var many = KeyPop.SanitizeAll([.. Enumerable.Range(0, 50).Select(i => new KeyPop { Id = i < 2 ? "same" : $"{i}", Moodle = Guid.NewGuid(), Title = new string('w', 300) })]);
        t.Check($"kept keys: no more than {KeyPop.Most}, each with an id of its own, and a title that fits", many.Count == KeyPop.Most && many.Select(k => k.Id).Distinct().Count() == many.Count && many.All(k => k.Title.Length == KeyPop.TitleMost));
        t.Check("moodles: a title is shown without its colours, and is never empty", KeyPop.Clean("[color=Red][glow=500]Very[/glow] shy[/color] [i]now[/i] [x]\nand then") == "Very shy now [x] and then" && KeyPop.Clean("[i][/i]") == "No name" && KeyPop.Clean(null) == "No name");

        var again = JsonConvert.DeserializeObject<List<KeyPop>>(JsonConvert.SerializeObject(kept))!;
        t.Check("kept keys: saved and read again they are the same", again.Count == 3 && again.Zip(kept).All(p => p.First.Same(p.Second) && p.First.Id == p.Second.Id && p.First.Title == p.Second.Title));
    }

    private static void Lasts(T t)
    {
        t.Check("effect files: a part without an end is over with what holds it, and has none where that has none", MathF.Abs(EffectFile.Read(Effect([-1], -1, [], holds: 294)).Ends - 10f) < 1e-4f
            && float.IsInfinity(EffectFile.Read(Effect([-1], -1, [])).Ends) && EffectFile.Read(Effect([5, -1], 60, [], holds: 294)).Ends == 2f);
        t.Check("effect files: for an animation that is as it was: without an end", float.IsInfinity(EffectFile.Read(Effect([-1], -1, [], holds: 294)).SecondsAt(-1)));
        t.Check("effects: a file's name is made readable", PopFinder.NameOf(Glow) == "Two hearts 2" && PopFinder.NameOf("vfx/a/shy.avfx") == "Shy" && PopFinder.NameOf("vfx/a/a--b_.avfx") == "A b" && PopFinder.NameOf("vfx/a/_.avfx") == "Effect");
    }

    private static void Mod(string root, string folder, string name, params (string Game, string File, byte[] Bytes)[] files)
    {
        var place = Path.Combine(root, "mods", folder);
        Directory.CreateDirectory(place);
        foreach (var (_, file, bytes) in files)
            File.WriteAllBytes(Path.Combine(place, file), bytes);
        File.WriteAllText(Path.Combine(place, "meta.json"), $"{{ \"FileVersion\": 4, \"Name\": \"{name}\", \"DefaultData\": {{ \"Files\": {{ {string.Join(", ", files.Select(f => $"\"{f.Game}\": \"{f.File}\""))} }} }}, \"Groups\": [] }}");
    }

    private static byte[]? Game(string path) => path switch
    {
        "vfx/common/game.atex" => [3],
        "vfx/common/game.avfx" => Effect([5], 30, []),
        _ => null,
    };

    private static PopFinder Finder(string root) => new(Path.Combine(root, "mods"), Path.Combine(root, "copies"), Game, path => Game(path) != null);

    /// <summary> The first mod: two effects for a key, and some that are none. Gives the file of the sign, which has no end but that of what holds it. </summary>
    private static byte[] One(string root)
    {
        var sign = Effect([-1], -1, [Picture], holds: 294);
        Mod(root, "One", "First mod", (Glow, "glow.avfx", Effect([5], 30, [Picture, "vfx/common/game.atex"])), (Sign, "sign.avfx", sign), (Picture, "one.atex", [1]),
            ("vfx/somebody/always.avfx", "always.avfx", Effect([5], -1, [])), ("vfx/somebody/long.avfx", "long.avfx", Effect([5], 330, [])), ("vfx/common/game.avfx", "game.avfx", Effect([5], 30, [])),
            ("vfx/somebody/blind.avfx", "blind.avfx", Effect([5], 30, ["vfx/nowhere/none.atex"])), ("vfx/somebody/broken.avfx", "broken.avfx", [1, 2, 3]));
        return sign;
    }

    private static void Found(T t, string root)
    {
        var sign = One(root);
        Mod(root, "Two", "Second mod", (Sign, "sign.avfx", sign), (Picture, "one.atex", [1]), (Glow, "glow.avfx", Effect([5], 31, [Picture])));
        Mod(root, "Three", "No effects", ("chara/x.tex", "x.tex", [1]));
        var mods = Path.Combine(root, "mods");
        var before = Directory.GetFiles(mods, "*", SearchOption.AllDirectories).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));

        var finder = Finder(root);
        t.Check("effects: nothing is there before the mods were looked through", finder.Found == null);
        finder.Look().Wait();
        var found = finder.Found!;
        t.Check($"effects: those that are soon over, once for the same file, with their mod; none of the game's own, without an end, too long, without its picture or broken ({string.Join(", ", found.Select(f => $"{f.Name} of {f.ModName}"))})",
            found.Select(f => (f.Name, f.ModName, f.Mod)).SequenceEqual([("Sign", "First mod", "One"), ("Two hearts 2", "First mod", "One"), ("Two hearts 2", "Second mod", "Two")]));

        var (opened, file) = (finder.Open("One", Sign).Result, finder.Open("One", Glow).Result);
        t.Check("effects: one is opened whole, with when it is over", opened is { Gone: false, Effect: { Ends: > 9.9f and < 10.1f, Parts.Count: 1 } } && file is { Gone: false, Effect: { Ends: 1f, Parts.Count: 1 } });
        var part = file.Effect!.Parts[0];
        t.Check("effects: under paths that are no animation's", part.Files.Keys.All(k => k.StartsWith(ModEffects.OfKeys, StringComparison.Ordinal)) && part.Files.Count == 2
            && ModEffects.OfKeys != ModEffects.Own && ModEffects.OfKeys.Length == ModEffects.Own.Length);
        var (own, copy) = (EffectFile.Read(Effect([5, -1], 30, [Picture], "vfx/somebody/ring.scd", to: 1)), new Dictionary<string, string> { [Picture] = "vfx/ek/abcdefghi.atex" });
        var whole = EffectFile.Read(own.Copy(copy));
        t.Check("effects: the copy for somebody has all its parts and holds on to their target as the file says; it is silent, and asks for another picture",
            whole.Points.SequenceEqual([5, -1]) && whole.OnTarget && !whole.Sounds.Any() && whole.Names.Any(n => n.Path == copy[Picture]) && whole.Names.All(n => n.Path != Picture));
        t.Check("effects: one that is not in its mod any more is gone, as is the whole mod", finder.Open("One", "vfx/somebody/away.avfx").Result.Gone && finder.Open("Nobody", Sign).Result.Gone && finder.Open("Two", "vfx/common/game.avfx").Result.Gone);
        t.Check("effects: nothing in the mods is written to", Directory.GetFiles(mods, "*", SearchOption.AllDirectories).Length == before.Count && before.All(b => b.Value == (new FileInfo(b.Key).Length, File.GetLastWriteTimeUtc(b.Key))));

        finder.Look().Wait();
        t.Check("effects: with nothing changed the list is the same", finder.Found!.SequenceEqual(found));
        Mod(root, "Two", "Second mod", ("vfx/somebody/late.avfx", "late.avfx", Effect([5], 30, [])));
        finder.Look().Wait();
        t.Check($"effects: a mod that changed is read again ({string.Join(", ", finder.Found!.Select(f => f.Name))})", finder.Found!.Select(f => f.Name).SequenceEqual(["Late", "Sign", "Two hearts 2"]));
    }

    /// <summary> A game that only notes down what it is to show, and on whom. </summary>
    private sealed class Noted : IPopOut
    {
        public readonly List<(string Path, nint Who)> Out = new();
        public IReadOnlyDictionary<string, string> Files = new Dictionary<string, string>();
        public bool Takes = true;
        public int Carried;

        public bool Carry(IReadOnlyDictionary<string, string> files)
        {
            (Files, Carried) = (new Dictionary<string, string>(files), Carried + 1);
            return Takes;
        }

        public bool Show(string path, nint who)
        {
            if (!Files.ContainsKey(path))
                return false;
            Out.Add((path, who));
            return true;
        }
    }

    private static void Shown(T t, string root)
    {
        var finder = Finder(root);
        var (glow, sign) = (finder.Open("One", Glow).Result, finder.Open("One", Sign).Result);
        var (pops, game, sorry) = (new PopShow(), new Noted(), new List<string>());
        nint who = 7;
        void Frames(float seconds)
        {
            for (var i = 0; i < (int)MathF.Round(seconds * 60f); i++)
                pops.Tick(game, who, 1f / 60f, (_, why) => sorry.Add(why));
        }

        void Begin(string id, PopOpened one) => pops.Begin(id, () => Task.FromResult(one));

        Begin("a", glow);
        Frames(0.1f);
        t.Check($"shown: it is put on the user's character, once ({game.Out.Count})", game.Out.Count == 1 && game.Out[0] == (glow.Effect!.Parts[0].Path, 7));
        var asked = false;
        pops.Begin("a", () =>
        {
            asked = true;
            return Task.FromResult(glow);
        });
        Frames(0.1f);
        t.Check($"shown: the key once more does nothing while it is still there ({game.Out.Count})", game.Out.Count == 1 && !asked && pops.Has("a"));
        Frames(0.7f);
        var still = pops.Count;
        Frames(0.3f);
        Begin("a", glow);
        Frames(0.1f);
        t.Check($"shown: once it is over, as its file says, it can come again ({still}, {game.Out.Count})", still == 1 && game.Out.Count == 2);
        Frames(1.1f);
        var files = game.Files.Count;
        Frames(3.2f);
        t.Check($"shown: a moment after the last one the game forgets its files ({files}, {game.Files.Count})", files == 2 && game.Files.Count == 0 && pops.Count == 0);

        Begin("b", sign);
        Frames(9.8f);
        still = pops.Count;
        Frames(0.5f);
        t.Check($"shown: one without an end of its own is over as what holds it lets go ({still}, {pops.Count})", still == 1 && pops.Count == 0);

        game.Out.Clear();
        for (var i = 0; i < 12; i++)
            Begin($"{i}", sign);
        Frames(0.1f);
        t.Check($"shown: no more than {PopShow.Most} at once ({game.Out.Count})", game.Out.Count == PopShow.Most && pops.Count == PopShow.Most);
        pops.Clear();
        t.Check("shown: those the game shows stay until it ends them", pops.Count == PopShow.Most);
        Frames(10.5f);

        game.Out.Clear();
        who = 0;
        Begin("c", glow);
        Frames(1f);
        var without = game.Out.Count;
        who = 8;
        Frames(0.1f);
        t.Check($"shown: while the character is not there it waits ({without}, {game.Out.Count})", without == 0 && game.Out is [(_, 8)]);
        Frames(1.1f);
        who = 0;
        Begin("c", glow);
        Frames(0.1f);
        pops.Clear();
        who = 8;
        Frames(0.5f);
        t.Check("shown: one that waits does not come any more once Entwine was switched off", game.Out.Count == 1 && pops.Count == 0 && sorry.Count == 0);

        // Nothing can take an effect off again, so one whose mod changed since it was picked is asked anew.
        game.Out.Clear();
        foreach (var ends in new[] { float.PositiveInfinity, float.NaN, 0f, PopFinder.Longest + 1f })
            Begin($"ends {ends}", new PopOpened(glow.Effect! with { Ends = ends }, false));
        Frames(0.1f);
        t.Check($"shown: never one without an end or a long one, whatever it was when it was picked ({game.Out.Count} shown; {string.Join(" ", sorry)})",
            game.Out.Count == 0 && pops.Count == 0 && sorry.Count == 4 && sorry.TrueForAll(why => why == PopShow.NotShown));
        sorry.Clear();

        pops.Begin("d", () => finder.Open("Nobody", Glow));
        for (var i = 0; i < 100 && sorry.Count == 0; i++)
        {
            Frames(0.05f);
            System.Threading.Thread.Sleep(5);
        }

        Begin("e", new PopOpened(null, false));
        Frames(4f);
        game.Takes = false;
        Begin("f", glow);
        Frames(0.5f);
        pops.Begin("g", () => new TaskCompletionSource<PopOpened>().Task);
        Frames(19.5f);
        var soFar = sorry.Count;
        Frames(1f);
        t.Check($"shown: what cannot be done is said once each, also that one takes too long to read ({string.Join(" ", sorry)})",
            soFar == 3 && sorry.SequenceEqual([PopShow.ModGone, PopShow.NotShown, PopShow.NotNow, PopShow.NotRead]) && pops.Count == 0);
    }

    /// <summary> The mods on this computer, where there are any: only numbers are said of them. </summary>
    private static void Real(T t)
    {
        const string mods = "E:/DAWNTRAILMODS";
        if (!Directory.Exists(mods) || GameInstall.Data is not { } game)
        {
            Console.WriteLine("note  effects for keys: no mods or no game on this computer, the real ones are not looked at");
            return;
        }

        var copies = Path.Combine(Path.GetTempPath(), $"entwine-pops-real-{Environment.ProcessId}");
        try
        {
            var finder = new PopFinder(mods, copies, GameInstall.Read, game.FileExists);
            finder.Look().Wait();
            var listed = finder.Found!;
            var opened = listed.Select(f => finder.Open(f.Mod, f.Path).Result).ToArray();
            var shown = opened.Count(o => o is { Gone: false, Effect: { Parts.Count: 1, Ends: > 0f and <= PopFinder.Longest } });
            t.Check($"real mods: of {listed.Count} effects that are soon over {shown} can be shown", shown == listed.Count);
        }
        finally
        {
            if (Directory.Exists(copies))
                Directory.Delete(copies, true);
        }
    }
}
