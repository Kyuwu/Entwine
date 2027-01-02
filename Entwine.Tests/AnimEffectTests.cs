using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;
using static Entwine.Tests.AnimEffectFiles;

namespace Entwine.Tests;

/// <summary> The effects of the tab's animations: read out of a file's timeline, their files taken apart and copied, and where on a body they go. How they are shown is in the preview's "animplay". </summary>
internal static class AnimEffectTests
{
    public static void Run(T t)
    {
        Read(t);
        Files(t);
        Mods(t);
        Places(t);
    }

    private static void Read(T t)
    {
        var file = Timeline((60, 0, "vfx/Test/Glow.avfx", 30, new Vector3(0f, -0.5f, 0f), Vector3.Zero, 0.4f), (15, 90, "vfx/test/hearts.avfx", -1, default, new Vector3(0f, MathF.PI / 2f, 0f), 1f), (0, 1, "sound/test/a.scd", 1, default, default, 1f));
        var cues = ClipEffects.Read(file, .., 0);
        t.Check($"effects: out of a timeline, in order and in its own seconds, with where, how large and how turned, and nothing that is none ({cues.Count})",
            cues is [{ At: 0.5f, Path: "vfx/test/hearts.avfx", Seconds: 3f, Point: -1 } first, { At: 2f, Path: "vfx/test/glow.avfx", Seconds: 0f, Point: 30, Off.Y: -0.5f, Size.X: 0.4f }]
            && Vector3.Distance(Vector3.Transform(Vector3.UnitZ, first.Turn), Vector3.UnitX) < 1e-5f);
        var (threw, random) = (0, new Random(5));
        for (var i = 0; i < 20000; i++)
        {
            var broken = Broken(file, random);
            try
            {
                threw += ClipEffects.Read(broken, .., random.Next(2)).All(c => c.At >= 0f && float.IsFinite(c.Off.X + c.Size.X + c.Turn.W) && c.Path.EndsWith(".avfx", StringComparison.Ordinal)) ? 0 : 1;
            }
            catch (Exception)
            {
                threw++;
            }
        }

        t.Check($"effects: 20,000 broken timelines throw nothing ({threw})", threw == 0);
    }

    private static byte[] Broken(byte[] whole, Random random)
    {
        var broken = (byte[])whole.Clone();
        for (var k = random.Next(1, 6); k > 0; k--)
            broken[random.Next(broken.Length)] = (byte)random.Next(256);
        return broken[..random.Next(broken.Length + 1)];
    }

    private static void Files(T t)
    {
        var bytes = Effect([5, -1, 5, 77], 60, ["vfx/somebody/one.atex", "vfx/common/two.atex"], "vfx/somebody/ring.scd");
        var effect = EffectFile.Read(bytes);
        t.Check("effect files: the points its parts go to, each once, how long that lasts, its pictures and its sound", effect.Points.SequenceEqual([5, -1, 77]) && effect.SecondsAt(5) == 4f
            && effect.Names.Select(n => n.Path).SequenceEqual(["vfx/somebody/ring.scd", "vfx/somebody/one.atex", "vfx/common/two.atex"]) && effect.Sounds.ToArray() is [{ At: 0.2f, Path: "vfx/somebody/ring.scd", Index: 3 }]);
        t.Check("effect files: one without an end is known as that", float.IsInfinity(EffectFile.Read(Effect([5], -1, [])).SecondsAt(5)) && float.IsInfinity(EffectFile.Read(Effect([5], 100000, [])).SecondsAt(5)));

        var copy = effect.Copy(77, new Dictionary<string, string> { ["vfx/somebody/one.atex"] = "vfx/ew/abcdefghi.atex" });
        var again = EffectFile.Read(copy);
        t.Check("effect files: a copy has only what goes to one point, is silent, and asks for another picture; as long as before, and the first is as it was",
            copy.Length == bytes.Length && again.Points.SequenceEqual([77]) && !again.Sounds.Any() && again.Names.Any(n => n.Path == "vfx/ew/abcdefghi.atex") && again.Names.All(n => n.Path != "vfx/somebody/one.atex")
            && EffectFile.Read(bytes).Points.Length == 3);

        var (target, none) = (Effect([5, -1], 60, [], to: 1), new Dictionary<string, string>());
        t.Check("effect files: in a copy nothing holds on to a target, which an effect in the world does not have; all else is as it was",
            EffectFile.Read(target).OnTarget && !EffectFile.Read(EffectFile.Read(target).Copy(5, none)).OnTarget
            && EffectFile.Read(target).Copy(5, none).SequenceEqual(EffectFile.Read(Effect([5, -1], 60, [])).Copy(5, none)));

        var (odd, random) = (0, new Random(6));
        for (var i = 0; i < 5000; i++)
        {
            try
            {
                var broken = EffectFile.Read(Broken(bytes, random));
                foreach (var point in broken.Points)
                    broken.Copy(point, new Dictionary<string, string>());
                _ = broken.Sounds.Count();
            }
            catch (InvalidDataException)
            {
            }
            catch (Exception)
            {
                odd++;
            }
        }

        t.Check($"effect files: 5,000 broken ones do no harm ({odd})", odd == 0);
    }

    private static void Mods(T t)
    {
        var root = Path.Combine(Path.GetTempPath(), $"entwine-animeffects-{Environment.ProcessId}");
        var (mods, copies) = (Path.Combine(root, "mods"), Path.Combine(root, "copies"));
        try
        {
            void Mod(string folder, string groups, params (string Game, string File, byte[]? Bytes)[] files)
            {
                Directory.CreateDirectory(Path.Combine(mods, folder));
                static string List(IEnumerable<(string Game, string File, byte[]? Bytes)> of) => string.Join(", ", of.Select(f => $"\"{f.Game}\": \"{f.File.Replace("\\", "\\\\")}\""));
                File.WriteAllText(Path.Combine(mods, folder, "meta.json"), "{ \"FileVersion\": 4, \"Name\": \"" + folder + "\", \"DefaultData\": { \"Files\": { " + List(files.Where(f => !f.File.StartsWith("red_"))) + " } }, \"Groups\": ["
                    + (groups.Length == 0 ? "" : "{ \"Name\": \"" + groups + "\", \"Type\": \"Single\", \"Options\": [ { \"Name\": \"Red\", \"Files\": { " + List(files.Where(f => f.File.StartsWith("red_"))) + " } } ] }") + "] }");
                foreach (var (_, file, bytes) in files.Where(f => f.Bytes != null))
                    File.WriteAllBytes(Path.Combine(mods, folder, file), bytes!);
            }

            var glow = Effect([5, 77], 30, ["vfx/somebody/one.atex", "vfx/common/game.atex"], "vfx/somebody/ring.scd");
            Mod("Own", "Colour", ("vfx/x/glow.avfx", "glow.avfx", glow), ("vfx/somebody/one.atex", "one.atex", [1]), ("a_loop.pap", "a.pap", [1]),
                ("vfx/x/glow.avfx", "red_glow.avfx", Effect([1], 30, [])), ("b_loop.pap", "red_b.pap", [1]));
            Mod("Other", "", ("vfx/x/other.avfx", "other.avfx", Effect([5], 30, ["vfx/nowhere/none.atex"])), ("vfx/x/small.avfx", "small.avfx", Effect([5], 30, ["vfx/a.atex"])), ("vfx/a.atex", "a.atex", [2]));
            Mod("Sly", "", ("vfx/x/sly.avfx", "..\\..\\outside.avfx", null));
            File.WriteAllBytes(Path.Combine(root, "outside.avfx"), glow);
            var before = Directory.GetFiles(mods, "*", SearchOption.AllDirectories).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));

            var effects = new ModEffects(mods, copies, path => path switch { "vfx/common/game.atex" => [3], "vfx/common/game.avfx" => Effect([30], 30, ["vfx/common/game.atex"]), _ => null });
            var own = effects.Get("Own", "a.pap", "vfx/x/glow.avfx").Result;
            t.Check("effects in the mods: a part for each point, under paths of Entwine's own that lead to its copies and to the mod's picture; the game's own picture stays",
                own is { OfMod: true, Parts: [{ Point: 5 } one, { Point: 77 }], Sounds: [{ Path: "vfx/somebody/ring.scd" }] } && one.Files.Keys.All(k => k.StartsWith(ModEffects.Own, StringComparison.Ordinal)) && one.Files.Count == 2
                && one.Files[one.Path].StartsWith(copies, StringComparison.Ordinal) && one.Files.Values.Contains(Path.Combine(mods, "Own", "one.atex"))
                && EffectFile.Read(File.ReadAllBytes(one.Files[one.Path])).Names.Any(n => n.Path == "vfx/common/game.atex"));
            t.Check("effects in the mods: the option an animation is from goes first", effects.Get("Own", "red_b.pap", "vfx/x/glow.avfx").Result is { Parts: [{ Point: 1 }] });
            t.Check("effects in the mods: another mod's where its own has none, the game's own last, and none that is nowhere or lies outside",
                effects.Get("Other", "c.pap", "vfx/x/glow.avfx").Result != null && effects.Get("Other", "c.pap", "vfx/common/game.avfx").Result is { OfMod: false } && effects.Get("Own", "a.pap", "vfx/x/none.avfx").Result == null
                && effects.Get("Sly", "a.pap", "vfx/x/sly.avfx").Result == null);
            t.Check("effects in the mods: the game is never sent for a picture that is nowhere, and one with a very short name keeps it",
                effects.Get("Other", "c.pap", "vfx/x/other.avfx").Result == null && effects.Get("Other", "c.pap", "vfx/x/small.avfx").Result is { Parts: [{ } small] } && small.Files.ContainsKey("vfx/a.atex"));
            t.Check("effects in the mods: nothing of the mods is written to", Directory.GetFiles(mods, "*", SearchOption.AllDirectories).All(f => before.TryGetValue(f, out var was) && was == (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)))
                && Directory.GetFiles(mods, "*", SearchOption.AllDirectories).Length == before.Count);
            ModEffects.Clear(copies);
            t.Check("effects in the mods: the copies of an earlier time are cleared away", Directory.GetFiles(copies).Length == 0);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    private static void Places(T t)
    {
        var points = AttachPoints.Read(Points(("j_kao", 1, new Vector3(0.05f, 0f, 0f), new Vector3(-MathF.PI / 2f, -MathF.PI / 2f, -MathF.PI / 2f)), ("n_held", 77, default, default), ("n_hara_noanim_trans", 30, default, default)));
        t.Check("attach points: by number, on their bone; one that is not in the list is at the feet", points.Count == 3 && points.Of(1) is { Bone: "j_kao", At.X: 0.05f } && points.Of(30).Bone == "n_hara" && points.Of(9).Bone == "n_root"
            && AttachPoints.Read([1, 2, 3]).Count == 0 && AttachPoints.Read(new byte[200]).Count == 0);
        var turn = points.Of(1).Turn;
        var order = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
        t.Check("attach points: turned about X first, then Y, then Z, as it comes out even on the game's own bodies", MathF.Abs(Quaternion.Dot(turn, order)) > 0.99999f);

        // What a hand holds goes by a bone that nobody lays: it is followed through the movement.
        var body = AnimsClipFiles.Person();
        var hand = body.IndexOf("j_te_r");
        body = new ClipBody { Model = body.Model, Names = [.. body.Names, "n_held"], Parents = [.. body.Parents, hand], Rest = [.. body.Rest, AnimsClipFiles.At(new Vector3(0.1f, 0f, 0f), Quaternion.Identity)] };
        var bones = Enumerable.Range(0, body.Names.Length).ToArray();
        var file = ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(bones, 1f, (i, s) => i == bones.Length - 1 ? AnimsClipFiles.At(new Vector3(0.1f + 0.2f * s, 0f, 0f), Quaternion.Identity) : body.Rest[i])), ("cbem_test", 0, 0)));
        var held = points.For(file.Clips[0], ClipTracks.Open(file.Clips[0], body)!, body).Of(77);
        t.Check($"attach points: what is held in a hand goes along as the animation moves it ({held.Bone}, {held.Of(0f).At.X:F2} to {held.Of(1f).At.X:F2} m)",
            held.Bone == "j_te_r" && MathF.Abs(held.Of(0f).At.X - 0.1f) < 1e-3f && MathF.Abs(held.Of(0.5f).At.X - 0.2f) < 2e-3f && MathF.Abs(held.Of(9f).At.X - 0.3f) < 1e-3f && float.IsFinite(held.Of(float.NaN).At.X));
    }
}
