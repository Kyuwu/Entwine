using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Numerics;
using System.Text;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Preview;

/// <summary> What was played last, in the whole plugin: only what came to play is among it, and what is gone or hidden for a while is there again when it is back. And the folders, with as many mods as
/// they need. </summary>
internal static partial class Shots
{
    private static void AnimLastPlayed(string root)
    {
        var ids = new Dictionary<string, string>();
        using (var scene = new AnimScene(root))
        {
            foreach (var tile in scene.Service.Tiles)
                ids[tile.Name] = tile.Id;
            string Lately() => string.Join(", ", scene.Service.Lately.Select(t => t.Name));
            AnimTile Tile(string name) => scene.Service.Tiles.First(t => t.Name == name);
            List<string> kept() => scene.Game.Config.AnimLately ?? [];
            AnimCheck($"nothing was played yet ({Lately()})", scene.Service.Lately.Count == 0 && kept().Count == 0);

            scene.Click(AnimHug);
            scene.Click(AnimBench);
            AnimCheck($"what plays is the last played, and the one before it is behind ({Lately()})", Lately() == $"{AnimBench}, {AnimHug}" && kept().SequenceEqual([ids[AnimBench], ids[AnimHug]]));
            var list = scene.Service.Lately;
            scene.Service.Swap();
            scene.Run(1f);
            scene.Service.Love(Tile(AnimApart), true);
            _ = scene.Service.Tiles;
            AnimCheck("swapping the two and giving a heart are no news to it: the very same list", ReferenceEquals(list, scene.Service.Lately) && kept().Count == 2);

            // Another one is chosen whose file is gone, while this one plays: that goes on, and nothing changes.
            var file = Path.Combine(root, "mods", AnimApart, "j_pose02.pap");
            File.Move(file, file + ".gone");
            scene.Service.Play(Tile(AnimApart));
            var while1 = Lately();
            scene.Until(() => scene.Playing == AnimBench, 600);
            var stays = scene.Playing == AnimBench;
            scene.Service.Stop();
            scene.Run(1f);

            // And once more, with nothing going on.
            ((HashSet<AnimTile>)typeof(AnimService).GetField("unreadable", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Service)!).Clear();
            scene.Service.Play(Tile(AnimApart));
            scene.Until(() => scene.Service.State == AnimState.Nothing, 600);
            File.Move(file + ".gone", file);
            AnimCheck($"one whose file is gone is not among them, whatever played meanwhile ({while1}; {Lately()}; \"{scene.Service.Words}\")", stays && scene.Service.Words.Length > 0 && while1 == $"{AnimBench}, {AnimHug}" && ReferenceEquals(list, scene.Service.Lately) && kept().Count == 2);

            // Nobody comes, and one that is called off before anybody came.
            scene.Service.Pick(new AnimPerson("Tali Moon", AnimJoins.Summoned));
            scene.Service.Play(Tile(AnimApart));
            scene.Run(1f);
            var said = scene.Service.Words;
            scene.Service.Play(Tile(AnimHug));
            scene.Frame();
            scene.Service.Stop();
            AnimCheck($"nor one for which nobody came, or that was called off (\"{said}\"; {Lately()})", said == "Tali could not come." && ReferenceEquals(list, scene.Service.Lately) && kept().SequenceEqual([ids[AnimBench], ids[AnimHug]]));
        }

        using (var scene = new AnimScene(root))
        {
            // Many that are gone stand before the ones that are there, and one stands there under two ids.
            string Lately() => string.Join(", ", scene.Service.Lately.Select(t => t.Name));
            void Knows(params string[] all)
            {
                scene.Game.Config.AnimLately = [.. all];
                scene.Service.Love(scene.Service.Tiles.First(t => t.Name == AnimApart), true);
                _ = scene.Service.Tiles;
            }

            Knows([.. Enumerable.Range(0, 20).Select(i => $"gone-{i}"), ids[AnimJoined], ids[AnimBench], ids[AnimHug], ids[AnimBench]]);
            AnimCheck($"twenty that are gone leave no gap, and none is there twice ({Lately()})", Lately() == $"{AnimJoined}, {AnimBench}, {AnimHug}");
            scene.Game.Config.AdultContent = false;
            _ = scene.Service.Tiles;
            var off = Lately();
            scene.Click(AnimApart);
            var plays = Lately();
            scene.Game.Config.AdultContent = true;
            _ = scene.Service.Tiles;
            AnimCheck($"adult content off hides one, and on again it has its place ({off}; {plays}; {Lately()})", off == $"{AnimBench}, {AnimHug}" && plays == $"{AnimApart}, {AnimBench}, {AnimHug}" && Lately() == $"{AnimApart}, {AnimJoined}, {AnimBench}, {AnimHug}");
            AnimCheck($"those that are gone are still known ({scene.Game.Config.AnimLately!.Count})", scene.Game.Config.AnimLately.Count(id => id.StartsWith("gone-", StringComparison.Ordinal)) == 20);

            // The mod goes and comes back while the tab is open.
            scene.Service.Stop();
            var (mod, aside) = (Path.Combine(root, "mods", AnimBench), Path.Combine(root, "aside"));
            Directory.Move(mod, aside);
            var gone = scene.Until(() => scene.Service.Tiles.Count == 3, 900) >= 0;
            var without = Lately();
            Directory.Move(aside, mod);
            var back = scene.Until(() => scene.Service.Tiles.Count == 4, 900) >= 0;
            AnimCheck($"a mod that is gone takes its own with it, and brings it back to its place ({without}; {Lately()})", gone && back && without == $"{AnimApart}, {AnimJoined}, {AnimHug}" && Lately() == $"{AnimApart}, {AnimJoined}, {AnimBench}, {AnimHug}");

            Knows([.. Enumerable.Range(0, 70).Select(i => $"gone-{i}")]);
            scene.Click(AnimHug);
            AnimCheck($"not without end ({scene.Game.Config.AnimLately!.Count})", scene.Game.Config.AnimLately.Count == 60 && scene.Game.Config.AnimLately[0] == ids[AnimHug]);
        }

        using (var scene = new AnimScene(root, adult: false))
        {
            // The next time the plugin starts.
            scene.Game.Config.AnimLately = [ids[AnimJoined], ids[AnimHug]];
            scene.Service.Love(scene.Service.Tiles[0], true);
            _ = scene.Service.Tiles;
            AnimCheck($"known the next time as well, of what may be shown ({string.Join(", ", scene.Service.Lately.Select(t => t.Name))}), and each is in a folder ({string.Join(", ", scene.Service.Tiles.Select(t => $"{t.Name}: {t.Kind.Folder}"))})",
                scene.Service.Lately.Select(t => t.Name).SequenceEqual([AnimHug]) && scene.Service.Tiles.All(t => t.Kind.Folder >= AnimFolder.Standing));
        }
    }

    /// <summary> Thirty mods, read for the first time by the real service while the tab is open, and then a click in one of their folders. </summary>
    private static void AnimInFolders(string root)
    {
        string[] words = ["Morning", "Evening", "Winter", "Summer", "Spring", "Autumn", "Garden", "River", "Forest", "Harbour"];
        foreach (var (what, emotes, pose, kind) in new[] { ("Hug", "Gsit 1 2", "j", 0), ("Cuddle", "Sit 1 2", "s", 1), ("Sleepy Hug", "Doze 1 2", "l", 2) })
            for (var i = 0; i < words.Length; i++)
            {
                var place = Directory.CreateDirectory(Path.Combine(root, "mods", $"{words[i]} {what}")).FullName;
                var files = new List<string>();
                for (var who = 1; who <= 2; who++)
                {
                    // Each faces another way, or they would be the same one out of many mods.
                    var turn = 12f * (kind * words.Length + i);
                    var at = Vector3.Transform(new Vector3(0f, 0f, who == 1 ? -0.16f : 0.16f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 180f));
                    File.WriteAllBytes(Path.Combine(place, $"{who}.pap"), AnimPap(at, turn + (who == 1 ? 0f : 180f), 1.5f + 0.4f * i, 0.02f));
                    files.Add($"\"chara/human/c0101/animation/a0001/bt_common/emote/{pose}_pose0{who}_loop.pap\": \"{who}.pap\"");
                }

                File.WriteAllText(Path.Combine(place, "meta.json"), $$"""{ "FileVersion": 4, "Name": "{{words[i]}} {{what}} [{{emotes}}]", "Author": "Somebody", "DefaultData": { "Files": { {{string.Join(", ", files)}} } }, "Groups": [] }""", new UTF8Encoding(false));
            }

        // The scene goes on until the first tile is seen: that is the very first moment the folders are there.
        using var scene = new AnimScene(root);
        string Shown() => string.Join(", ", scene.Hand.Seen.Tiles.Select(t => t.Name));
        AnimCheck($"thirty mods read for the first time: the folders come all at once, each with its picture ({string.Join(", ", scene.Hand.Seen.Pictures)}; {string.Join(", ", scene.Service.Tiles.GroupBy(t => t.Kind.Folder).Select(g => $"{g.Key} {g.Count()}"))})",
            scene.Service.Tiles.Count == 30 && scene.Hand.Seen.Pictures.Count == scene.Hand.Seen.Tiles.Count && scene.Hand.Seen.Pictures.All(p => p.There) && Shown() == "Standing, Chair or bench, In bed");

        scene.Hand.Click(scene.Hand.On("Chair or bench"));
        scene.Hand.Frames(2);
        var name = scene.Hand.Seen.Tiles[1].Name;
        var plays = scene.Click(name);
        scene.Hand.Click(scene.Hand.Seen.Back);
        scene.Hand.Frames(3);
        AnimCheck($"two clicks play one out of a folder, and it is the last played then ({scene.Playing}; {scene.Hand.Seen.Pictures.FirstOrDefault(p => p.Folder == "Last played")})",
            plays && scene.Playing == name && name.EndsWith("Cuddle", StringComparison.Ordinal) && scene.Service.Lately is [{ } last] && last.Name == name && scene.Hand.Seen.Pictures.Count == 4 && scene.Hand.Seen.Pictures.First(p => p.Folder == "Last played").Name == name);
        scene.Hand.Click(scene.Hand.Seen.End);
        scene.Run(1f);

        // Between two zones nobody is there, and nothing is shown; the folder is open again afterwards.
        scene.Hand.Click(scene.Hand.On("In bed"));
        scene.Hand.Frames(2);
        var open = Shown();
        ((List<SceneMember>)scene.Game.Deformer.Scene).Remove(scene.Aria.Member);
        scene.Run(0.1f);
        scene.Hand.Frames(3);
        var (none, said) = (scene.Hand.Seen.Tiles.Count, scene.Hand.Seen.Quiet);
        ((List<SceneMember>)scene.Game.Deformer.Scene).Add(scene.Aria.Member);
        scene.Run(0.1f);
        scene.Hand.Frames(3);
        AnimCheck($"a change of zone with a folder open: nothing for a moment (\"{said}\"), and then the same folder", none == 0 && said.Length > 0 && open.Length > 0 && Shown() == open && scene.Hand.Seen.Back != default);
    }
}
