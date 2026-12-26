using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

internal static partial class AnimsLibraryTests
{
    // ---- for one ----

    private static IEnumerable<AnimTile> Solos(AnimLibrary library) => library.Tiles.Where(a => a.Solo);

    private static string TellSolos(AnimLibrary library) => string.Join(", ", Solos(library).Select(a => $"{a.Name} {a.Kind.Folder} {a.Kind.Ways} x{a.Anim.Variants.Count}")) + library.Failed?.Message + string.Join("; ", library.Notes);

    /// <summary> Somebody who stands there and nods once: at rest at the beginning and at the end, as the game's own emotes are that are over by themselves. </summary>
    private static byte[] Once(float far, float seconds = 2f)
    {
        var hips = Body.IndexOf("n_hara");
        var recipe = AnimsClipFiles.Interleaved(Enumerable.Range(0, Body.Names.Length).ToArray(), seconds, (bone, time) =>
            bone != hips ? Body.Rest[bone] : AnimsClipFiles.At(new Vector3(0f, 1f, far * MathF.Pow(MathF.Sin(MathF.PI * time / seconds), 4f)), Quaternion.Identity));
        return AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, recipe).Write(), 101, 0, ("cbem_x_2lp", 0, 0));
    }

    /// <summary> Somebody who sways to and fro every two seconds for as long as this, so many metres a second. </summary>
    private static byte[] Song(float seconds, float fast)
    {
        var hips = Body.IndexOf("n_hara");
        var recipe = AnimsClipFiles.Interleaved(Enumerable.Range(0, Body.Names.Length).ToArray(), seconds, (bone, time) =>
            bone != hips ? Body.Rest[bone] : AnimsClipFiles.At(new Vector3(0f, 1f, 0.5f * fast * MathF.Sin(MathF.PI * time)), Quaternion.Identity));
        return AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, recipe).Write(), 101, 0, ("cbem_x_2lp", 0, 0));
    }

    /// <summary> A mod with one file for an emote whose name is its whole name ("comfort"), for a man of this body. </summary>
    private static void Whole(string root, string folder, string name, params (string Game, byte[] Pap)[] files)
    {
        var place = Directory.CreateDirectory(Path.Combine(root, folder)).FullName;
        for (var i = 0; i < files.Length; i++)
            File.WriteAllBytes(Path.Combine(place, $"{i}.pap"), files[i].Pap);
        File.WriteAllText(Path.Combine(place, "meta.json"), $$"""{ "FileVersion": 4, "Name": "{{name}}", "Author": "Somebody", "DefaultData": { "Files": { {{string.Join(", ", files.Select((f, i) => $"\"{f.Game}.pap\": \"{i}.pap\""))}} } }, "Groups": [] }""");
    }

    private static void ForOne(T t)
    {
        var (dance, sway, still) = (Pap(default, 0f, 2f, sway: 0.2f), Pap(default, 0f, 3f, sway: 0.02f), Pap(default, 0f, 5f, sway: 0.01f));
        InFolder((mods, kept) =>
        {
            Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
            string Two(AnimLibrary library) => string.Join('|', library.Tiles.Where(a => !a.Solo).Select(a => $"{a.Id} {a.Name} {a.Anim.Cover} {a.Kind} {a.Sure} {a.Adult}"));
            string alone;
            using (var before = Open(mods, kept))
                alone = Two(before);

            Mod(mods, "a", "Slow Dance", ("dance16", dance));
            Mod(mods, "b", "Electric", ("dance04", Pap(default, 0f, 2.5f, sway: 0.25f)));
            Mod(mods, "c", "Phone", ("dance04", sway));
            Mod(mods, "d", "Lamp Dance", ("loop_emot19", Pap(default, 20f, 3.5f, sway: 0.02f)));
            using var library = Open(mods, kept);
            AnimTile Of(string mod) => library.Tiles.Single(a => a.Anim.Mod == mod);
            t.Check($"solo: a dance is what is called one or stands in for one and moves like one, and what is still on such an emote is none ({TellSolos(library)})", Of("a").Kind.Folder == AnimFolder.Dances && Of("b").Kind.Folder == AnimFolder.Dances && Of("c").Kind.Folder == AnimFolder.Solo && Of("d").Kind.Folder == AnimFolder.Solo);
            t.Check("solo: a pose is calm by the measure of those for two, a dance by its own, and never at anybody", Of("a").Kind.Ways == AnimWays.None && Of("c").Kind.Ways == AnimWays.Calm && Of("a").Kind.Plain);
            t.Check("solo: one person, one clip, and a name that says nothing", Of("a") is { Solo: true, Clips.Count: 1, OwnSpots: false, Anim.Parts: [{ Side: PartSide.Unknown }] } one && one.Anim.Cover == "Dance 2" && Solos(library).Select(a => a.Anim.Cover).Distinct().Count() == 4);
            t.Check("solo: those for two come first in the list, and nothing about them is another", Two(library) == alone && !library.Tiles[0].Solo && library.Tiles.Count == 5);
            t.Check("solo: its file for a body is on the disk, and none for one that has no part in this", library.FilesFor(Of("a"), [801]).Files is [{ } file] && File.Exists(file) && library.FilesFor(Of("a"), [1101]).Files is [null]);
            t.Check("solo: its figure comes as any", Figures(library, Of("a")) is { Count: 1 });

            using (var again = Open(mods, kept))
                t.Check($"solo, kept: the next time nothing is opened, and it is the same list ({again.Opened})", again.Opened == 0 && TellSolos(again) == TellSolos(library));
            Directory.Delete(Path.Combine(mods, "a"), true);
            library.Refresh().Wait();
            t.Check("solo, kept: and one that went is gone", !library.Tiles.Any(a => a.Anim.Mod == "a") && Solos(library).Count() == 3);

            // Known from another Entwine that saw them another way: looked at anew, and nothing opened for it.
            var index = Path.Combine(kept, "animations.index");
            var bytes = File.ReadAllBytes(index);
            var at = Enumerable.Range(16, bytes.Length - 24).Last(i => BitConverter.ToInt32(bytes, i) == AnimIndex.Looking && BitConverter.ToInt32(bytes, i + 4) == 3);
            bytes[at] = 99;
            var sum = bytes.AsSpan(16).ToArray().Aggregate(14695981039346656037ul, (all, b) => (all ^ b) * 1099511628211ul);
            BitConverter.TryWriteBytes(bytes.AsSpan(8), sum);
            File.WriteAllBytes(index, bytes);
            using var other = Open(mods, kept);
            t.Check($"solo, kept: looked at another way, they are looked at anew ({other.Opened})", other.Opened == 0 && TellSolos(other) == TellSolos(library));
        });

        InFolder((mods, kept) =>
        {
            Mod(mods, "song", "Lamp", ("loop_emot19", Song(200f, 0.3f)));
            Mod(mods, "endless", "Endless Sway", ("loop_emot25", Song(620f, 0.2f)));
            Mod(mods, "short", "Fan", ("loop_emot23", Song(6f, 0.3f)));
            Mod(mods, "slow", "Slow Dance", ("dance16", Song(10f, 0.2f)));
            Mod(mods, "quick", "Quick Dance", ("dance16", Song(14f, 1f)));
            using var library = Open(mods, kept);
            AnimTile Of(string mod) => library.Tiles.Single(a => a.Anim.Mod == mod);
            t.Check($"solo: who stands there and moves for a whole song dances, whatever it is called ({TellSolos(library)})", Of("song").Kind.Folder == AnimFolder.Dances && Of("short").Kind.Folder == AnimFolder.Solo);
            t.Check("solo: among the dances the slow ones are calm and the wild ones lively", Of("slow").Kind.Ways == AnimWays.Calm && Of("song").Kind.Ways == AnimWays.None && Of("quick").Kind.Ways == AnimWays.Lively && Of("short").Kind.Ways == AnimWays.Lively);

            t.Check("solo, left out: what is too long to be played", Solos(library).Count() == 4);

            // Longer than what is sent to a pair, and played here all the same.
            var file = ClipFile.Read(File.ReadAllBytes(library.FilesFor(Of("song"), [101]).Files[0]!));
            var made = AnimCast.Open(library, Of("song"), [new AnimBody(AnimsClipFiles.Person(), 1f, true)], [0], m => m == 101 ? Body : null, out var why);
            t.Check($"solo: a whole song can be played, and is still too long to be sent ({why})", made is [{ Motion.Duration: > 199f }] && BoneMotion.Make(file.Clips[0], ClipTracks.Open(file.Clips[0], Body)!, Body) == null);
        });

        InFolder((mods, kept) =>
        {
            Mod(mods, "two", "Long Hug [Gsit 1 2]", ("j_pose01", Pap(new Vector3(0f, 0f, -0.15f), 0f, 190f)), ("j_pose02", Pap(new Vector3(0f, 0f, 0.15f), 180f, 190f)));
            using var library = Open(mods, kept);
            var (tile, person) = (library.Tiles.Single(), new AnimBody(Body, 1f, true));
            ClipBody? Bones(int model) => model == 101 ? Body : null;
            var both = AnimCast.Open(library, tile, [person, person], [0, 1], Bones, out _);
            var sent = AnimCast.Pack(library, tile, [101, 101], 0, Bones, out var why);
            t.Check($"one for two that goes on for a whole song is played with a companion, and for a pair it is said to be too long to send, not that it cannot be played (\"{why}\")",
                both is [{ Motion.Duration: > 189f }, _] && sent == null && why == AnimTogether.TooLong);
        });

        InFolder((mods, kept) =>
        {
            // The game's own files are asked for only for one person: until they are given nobody knows whether there is any.
            Mod(mods, "a", "Slow Sway", ("loop_emot19", sway));
            using var goesOn = new System.Threading.ManualResetEventSlim();
            using var library = new AnimLibrary(mods, kept, m => m == 101 ? Body : null) { GameFile = _ => goesOn.Wait(10_000) ? null : null };
            var work = library.Refresh();
            var first = System.Threading.SpinWait.SpinUntil(() => library.Ready, 10_000) && library is { Complete: false, Tiles.Count: 0 };
            goesOn.Set();
            work.Wait();
            t.Check("solo: that there are none for two is known before it is known that there are none at all", first && library is { Complete: true, Tiles.Count: 1 });

            // Whatever is the matter with the game's own files, it says nothing about the mods.
            using var wrong = new AnimLibrary(mods, kept, m => m == 101 ? Body : null) { GameFile = _ => throw new NotSupportedException("a file of a kind nobody knows") };
            wrong.Refresh().Wait();
            t.Check($"solo: the game's own files cannot be read, and what is in the mods is there all the same ({TellSolos(wrong)})", wrong is { Failed: null, Tiles.Count: 1, Notes.Count: 0 });
        });

        InFolder((mods, kept) =>
        {
            // One movement: on two emotes, in two mods, and with other hands or slower in its own.
            Whole(mods, "a", "Lamp Sway", ($"{Head}loop_emot19_loop", dance), ($"{Head}dance16_loop", dance), ($"{Head.Replace("0101", "0501")}loop_emot23_loop", Pap(default, 0f, 6f, sway: 0.21f)));
            Whole(mods, "b", "Something", ($"{Head}loop_emot23_loop", dance));
            Mod(mods, "c", "Two Ways", ("pose01", Pap(default, 0f, 4f, sway: 0.03f)), ("pose02", Pap(new Vector3(0f, -0.9f, 0f), 0f, 4f, lie: -90f, sway: 0.03f)));
            using var library = Open(mods, kept);
            t.Check($"solo, once: one movement is one tile, with every file there is of it ({TellSolos(library)})", Solos(library).Count() == 3 && library.Tiles.Single(a => a.Anim.Mod == "a") is { Name: "Lamp Sway", Anim: { AlsoIn: ["b"], Variants.Count: 4, SameIds.Count: 3 } } tile
                && library.FilesFor(tile, [501]).Files[0]!.EndsWith("2.pap", StringComparison.Ordinal) && !library.FilesFor(tile, [101]).Files[0]!.EndsWith("2.pap", StringComparison.Ordinal) && tile.Anim.SameIds.All(tile.Is));
            t.Check("solo, once: standing and lying of one mod are two, with a name each", Solos(library).Where(a => a.Anim.Mod == "c").Select(a => a.Name).Order().SequenceEqual(["Two Ways", "Two Ways 2"]));
        });

        InFolder((mods, kept) =>
        {
            // Half of a hug that is whole in another mod, whatever it is called there; and what else stands beside it in that option.
            Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
            Mod(mods, "half", "Lamp", ("loop_emot19", Left), ("loop_emot23", sway));
            Mod(mods, "face", "Yawn", ("loop_emot19", Pap(default, 0f, face: 1)));
            Mod(mods, "small", "Phone", ("loop_emot19", Pap(default, 0f, 7f, model: 1101)));
            Mod(mods, "gone", "Fan", ("loop_emot19", null));
            using var library = Open(mods, kept, _ => Body);
            t.Check($"solo, left out: half of one for two and what is with it, a face, a Lalafell's, and what is not there ({TellSolos(library)})", library.Tiles is [{ Solo: false }]);
        });

        InFolder((mods, kept) =>
        {
            // One for one that is called as one for two is.
            Mod(mods, "two", "Evening Nap [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
            Mod(mods, "one", "Evening Nap", ("loop_emot19", sway));
            Mod(mods, "more", "Evening Nap", ("loop_emot19", Pap(new Vector3(0f, -0.9f, 0f), 0f, 4f, lie: -90f)));
            using var library = Open(mods, kept);
            t.Check($"solo, names: those for two have theirs first, and all are there once ({string.Join(", ", library.Tiles.Select(a => a.Name))})", library.Tiles is [{ Solo: false, Name: "Evening Nap" }, _, _] && library.Tiles.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 3);
        });

        InFolder((mods, kept) =>
        {
            var (up, off, far) = (new Vector3(0f, 0.4f, 0f), new Vector3(0f, 0f, 0.5f), new Vector3(0f, 0f, 2f));
            Mod(mods, "up", "Swing", ("loop_emot19", Pap(up, 0f, 2.1f)));
            Mod(mods, "chair", "High Chair", ("s_pose01", Pap(up, 0f, 2.2f)));
            Mod(mods, "off", "Pillory", ("loop_emot19", Pap(off, 0f, 2.3f)));
            Mod(mods, "self", "Pillory Alone", ("loop_emot19", Pap(off, 0f, 2.4f)));
            Mod(mods, "far", "Portal Alone", ("loop_emot19", Pap(far, 0f, 2.5f)));
            Mod(mods, "wild", "Wild Dance", ("dance16", Pap(default, 0f, 2f, sway: 5f)));
            Mod(mods, "walks", "Wide Dance", ("dance16", Pap(off, 0f, 2.6f, sway: 0.4f)));
            using var library = Open(mods, kept);
            t.Check($"solo, left out: up in the air but on a chair, still beside the spot but for one who is alone, and what goes far away ({TellSolos(library)})", Solos(library).Select(a => a.Anim.Mod).Order().SequenceEqual(["chair", "self", "walks"]));
        });

        InFolder((mods, kept) =>
        {
            // On an emote that is over by itself: a nod, somebody who goes on and on, and one who lies there. And the same nod on one that goes on.
            Whole(mods, "nod", "Nod", ($"{Head}comfort", Once(0.1f)));
            Whole(mods, "goes", "Sway", ($"{Head}comfort", Pap(default, 0f, 2.1f, sway: 0.1f)));
            Whole(mods, "lies", "Lazy", ($"{Head}comfort", Pap(new Vector3(0f, -0.9f, 0f), 0f, 2.2f, lie: -90f)));
            Whole(mods, "on", "Nods", ($"{Head}loop_emot19_loop", Once(0.12f, 2.3f)));
            using (var library = Open(mods, kept))
                t.Check($"solo, over by itself: only what goes round ({TellSolos(library)})", Solos(library).Select(a => a.Anim.Mod).Order().SequenceEqual(["goes", "lies", "on"]));
            using (var again = Open(mods, kept))
                t.Check("solo, over by itself: and that is known the next time", again.Opened == 0 && Solos(again).Count() == 3);
        });

        InFolder((mods, kept) =>
        {
            // The game's own once more, on its emote or as a way of standing about, and one that is only like it.
            Mod(mods, "own", "Loud Sway", ("loop_emot19", sway));
            Mod(mods, "idle", "Quiet Lamp", ("loop_emot23", still));
            Mod(mods, "other", "Low Sway", ("loop_emot19", Pap(default, 0f, 3f, lie: 25f, sway: 0.02f)));
            var asked = new HashSet<string>();
            byte[]? Game(string path)
            {
                lock (asked)
                    asked.Add(path);
                return path == $"{Head}loop_emot19_loop.pap" ? sway : path == $"{Head}pose02_loop.pap" ? still : path.EndsWith("sit.pap", StringComparison.Ordinal) ? [1, 2, 3] : null;
            }

            using (var library = new AnimLibrary(mods, kept, m => m == 101 ? Body : null) { GameFile = Game })
            {
                library.Refresh().Wait();
                t.Check($"solo, left out: a clip that is the game's own ({TellSolos(library)})", Solos(library).Select(a => a.Anim.Mod).SequenceEqual(["other"]) && asked.All(a => a.StartsWith("chara/human/c0101/", StringComparison.Ordinal)));
            }

            using var without = Open(mods, kept);
            t.Check("solo: without the game's files they are there", Solos(without).Count() == 3 && without.Opened == 0);
        });

        // For adults by a bone that only their bodies have; and by the name, whatever the clip shows.
        InFolder((mods, kept) =>
        {
            Mod(mods, "plain", "Slow Dance", ("dance16", Pap(default, 0f, 2f, sway: 0.2f, bent: 0f)));
            Mod(mods, "bent", "Dancing", ("dance16", Pap(default, 0f, 2.2f, sway: 0.2f, bent: 40f)));
            Mod(mods, "name", "Electric", ("dance16", Pap(default, 0f, 2.4f, sway: 0.2f, bent: 0f)));
            using (var library = Open(mods, kept, _ => Modded))
                t.Check($"solo, for adults: by its clip or by its name ({string.Join(", ", library.Tiles.Select(a => $"{a.Name} {a.Adult}"))})", library.Tiles.Count == 3 && library.Tiles.Where(a => !a.Adult).Select(a => a.Anim.Mod).SequenceEqual(["plain"]));
            using var blind = Open(mods, Path.Combine(kept, "blind"));
            t.Check("solo, for adults: also when it moves bones nobody can name", blind.Tiles is { Count: 3 } all && all.All(a => a.Adult));
        });
    }
}
