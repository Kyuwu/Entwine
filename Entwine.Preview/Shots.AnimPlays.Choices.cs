using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Entwine.Anims;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> What a mod lets one pick for an animation, in the whole plugin: a right click in the real tab, a made-up Penumbra that only remembers, and what is heard and seen of it. </summary>
internal static partial class Shots
{
    /// <summary> A Penumbra that keeps what is picked, and may say no. </summary>
    private sealed class PretendPicks : IModPicks
    {
        public readonly Dictionary<string, Dictionary<string, IReadOnlyList<string>>> Mods = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Asked = new();
        public string No = string.Empty;
        public int Reads;
        public bool Away;

        public bool Picked(string mod, out IReadOnlyDictionary<string, IReadOnlyList<string>>? picked)
        {
            Reads++;
            picked = !Away && Mods.TryGetValue(mod, out var all) ? new Dictionary<string, IReadOnlyList<string>>(all) : null;
            return !Away;
        }

        public string Pick(string mod, string group, bool many, List<string> options)
        {
            Asked.Add($"{mod}: {group} = {string.Join(" + ", options)}");
            if (No.Length > 0)
                return No;
            Set(mod, group, [.. options]);
            return string.Empty;
        }

        public void Set(string mod, string group, params string[] options)
        {
            if (!Mods.TryGetValue(mod, out var picked))
                Mods[mod] = picked = new Dictionary<string, IReadOnlyList<string>>();
            picked[group] = options;
        }
    }

    private const string DiscoDance = "Disco Dance";

    /// <summary> The timeline of a dance with one song from its beginning. </summary>
    private static byte[] SongTimeline(string path)
    {
        var name = Encoding.ASCII.GetBytes(path + "\0");
        var bytes = new byte[12 + 32 + name.Length];
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        "TMLB"u8.CopyTo(bytes);
        "C063"u8.CopyTo(bytes.AsSpan(12));
        (int At, int Value)[] numbers = [(4, bytes.Length), (8, 1), (16, 32), (24, 1), (32, 44 - 20)];
        foreach (var (at, value) in numbers)
            Int(at, value);
        name.CopyTo(bytes, 44);
        return bytes;
    }

    /// <summary> A dance with three songs and one option without any; and a hug with lights that can be switched off, or be others. Beside them a hug with nothing to pick. </summary>
    private static void ChoiceMods(string mods)
    {
        byte[] With(byte[] pap, byte[] timeline) => [.. pap.AsSpan(0, pap.Length - 16), .. timeline];
        void Mod(string name, string shown, string groups, params (string File, byte[] Bytes)[] files)
        {
            var place = Directory.CreateDirectory(Path.Combine(mods, name)).FullName;
            foreach (var (file, bytes) in files)
                File.WriteAllBytes(Path.Combine(place, file), bytes);
            File.WriteAllText(Path.Combine(place, "meta.json"), $$"""{ "FileVersion": 4, "Name": "{{shown}}", "Author": "Somebody", "DefaultData": { "Files": { } }, "Groups": [ {{groups}} ] }""", new UTF8Encoding(false));
        }

        const string emote = "chara/human/c0101/animation/a0001/bt_common/emote/";
        string Song(string name, string? file) => $$"""{ "Name": "{{name}}", "Files": { "{{emote}}dance01_loop.pap": "dance.pap"{{(file != null ? $", \"sound/x/song.scd\": \"{file}\"" : "")}} } }""";
        Mod(DiscoDance, DiscoDance, $$"""{ "Name": "Music", "Description": "What it is danced to.", "Type": "Single", "DefaultSettings": 1, "Options": [ {{Song("Disco", "one.scd")}}, {{Song("Sad", "two.scd")}}, {{Song("Banjo", "three.scd")}}, {{Song("Quiet", null)}} ] }""",
            ("dance.pap", With(AnimPap(new Vector3(0f, 0f, 0.05f), 0f, 4f, 0.03f), SongTimeline("sound/x/song.scd"))),
            ("one.scd", AnimSoundFiles.SoundFile(1, 1, 48000)), ("two.scd", AnimSoundFiles.SoundFile(1, 1, 96000)), ("three.scd", AnimSoundFiles.SoundFile(1, 1, 144000)));

        var lights = AnimEffectFiles.Timeline((0, 0, "vfx/x/lights.avfx", -1, default, default, 1f));
        Mod(AnimHug, $"{AnimHug} [Gsit 1 2]", $$"""
            { "Name": "Hug", "Type": "Single", "Options": [ { "Name": "On", "Files": { "{{emote}}j_pose01_loop.pap": "a.pap", "{{emote}}j_pose02_loop.pap": "b.pap" } } ] },
            { "Name": "Extras", "Type": "Multi", "DefaultSettings": 1, "Options": [ { "Name": "Lights", "Files": { "vfx/x/lights.avfx": "lights.avfx" } }, { "Name": "Icon", "Files": { "ui/icon/x.tex": "x.tex" } } ] },
            { "Name": "Thank you", "Type": "Single", "Options": [ { "Name": "Friends" }, { "Name": "Family" } ] }
            """, ("a.pap", With(AnimPap(new Vector3(0f, 0f, -0.15f), 0f, 2f, 0.03f), lights)), ("b.pap", AnimPap(new Vector3(0f, 0f, 0.15f), 180f, 2f, 0.03f)), ("lights.avfx", AnimEffectFiles.Effect([-1], -1, [])));
        MadeUpMod(mods, AnimBench, "Sit 1 2", ("s_pose01", AnimPap(new Vector3(-0.16f, -0.02f, 0f), 0f, 3f, 0.02f)), ("s_pose02", AnimPap(new Vector3(0.16f, -0.02f, 0f), 0f, 3f, 0.02f)));
    }

    private static void AnimChoices(string root)
    {
        ChoicesInView();
        ChoiceMods(Path.Combine(root, "mods"));
        using var scene = new AnimScene(root);
        var (picks, heard, shown) = (new PretendPicks(), new NotedSounds(), new NotedEffects());
        (scene.Service.Picks, scene.Service.SoundOut, scene.Service.EffectOut) = (picks, heard, shown);
        var hand = scene.Hand;
        scene.Until(() => hand.Seen.Tiles.Exists(t => t.Name == DiscoDance), 600, draws: true);
        var came = scene.Until(() => hand.Seen.Signs.Count == 2, 600, draws: true);
        AnimCheck($"choices: only what has something to pick has the sign for it ({string.Join(", ", hand.Seen.Signs)} of {string.Join(", ", hand.Seen.Tiles.Select(t => t.Name))})", came >= 0 && hand.Seen.Signs.Order().SequenceEqual([DiscoDance, AnimHug]));

        string Options() => string.Join("; ", hand.Seen.Options.GroupBy(o => o.Setting).Select(g => $"{g.Key}: {string.Join(", ", g.Select(o => o.On ? $"[{o.Name}]" : o.Name))}"));
        void Pick(string name)
        {
            hand.Frames(2);
            hand.Click(hand.Seen.Options.First(o => o.Name == name).Middle);
            scene.Run(0.1f);
            hand.Frames(2);
        }

        // The panel.
        var wide = hand.Tile(DiscoDance).Max.X;
        hand.RightClick(hand.On(AnimBench));
        AnimCheck("choices: a right click on one with nothing to pick does nothing", hand.Seen.PicksOf.Length == 0 && scene.Service.Now == null);
        hand.RightClick(hand.On(DiscoDance));
        AnimCheck($"choices: a right click opens them beside the wall and plays nothing ({hand.Seen.PicksOf}: {Options()})", hand.Seen.PicksOf == DiscoDance && Options() == "Music: Disco, [Sad], Banjo, Quiet" && scene.Service.Now == null
            && hand.Seen.Options.All(o => hand.Seen.Tiles.All(t => o.Middle.X > t.Max.X)));
        hand.RightClick(hand.On(AnimHug));
        AnimCheck($"choices: one on another tile has that one's, without credits and what is not of it ({hand.Seen.PicksOf}: {Options()})", hand.Seen.PicksOf == AnimHug && Options() == "Extras: [Lights]");
        hand.RightClick(hand.On(AnimHug));
        var closed = hand.Seen.PicksOf.Length == 0;
        hand.RightClick(hand.On(DiscoDance));
        hand.Click(hand.Seen.PicksClose);
        AnimCheck("choices: a second right click closes them, and so does the cross; the wall has its width back", closed && hand.Seen.PicksOf.Length == 0 && MathF.Abs(hand.Tile(DiscoDance).Max.X - wide) < 0.5f);

        // The sign itself is a button.
        void OnSign(string name)
        {
            hand.Frames(40);
            hand.Click(hand.Sign(name));
            hand.Frames(2);
        }

        OnSign(DiscoDance);
        var opens = hand.Seen.PicksOf;
        OnSign(AnimHug);
        var goes = hand.Seen.PicksOf;
        OnSign(AnimHug);
        var shuts = hand.Seen.PicksOf.Length == 0;
        hand.RightClick(hand.Sign(AnimHug));
        var right = hand.Seen.PicksOf;
        hand.RightClick(hand.Sign(AnimHug));
        AnimCheck($"choices: a click on the sign opens them as well ({opens}), then those of another ({goes}), and shuts them; so does a right click on it ({right}); nothing plays for it",
            (opens, goes, right) == (DiscoDance, AnimHug, AnimHug) && shuts && hand.Seen.PicksOf.Length == 0 && scene.Service.Now == null);

        // A dance, and another song while it goes on.
        hand.RightClick(hand.On(DiscoDance));
        scene.Click(DiscoDance);
        scene.Until(() => heard.Voices.Count > 0, 300);
        float Song() => heard.Voices.Count == 0 ? 0f : heard.Voices[^1].Seconds;
        AnimCheck($"choices: it is danced to the song that is picked, not to the first one in the mod ({Song():F2} s)", MathF.Abs(Song() - 2f) < 0.05f);
        scene.Run(1.5f);
        OnSign(DiscoDance);
        var gone = hand.Seen.PicksOf.Length == 0;
        OnSign(DiscoDance);
        AnimCheck($"choices: on the one that plays the sign shuts and opens them too ({hand.Seen.PicksOf}), and it goes on ({scene.Playing})", gone && hand.Seen.PicksOf == DiscoDance && scene.Playing == DiscoDance);
        var (clock, voice, turn) = (scene.Layer.Clock, heard.Voices[^1], scene.Layer.Turn);
        Pick("Banjo");
        AnimCheck($"choices: a click picks it in Penumbra ({string.Join("; ", picks.Asked)}) and says so ({Options()})", picks.Asked is ["Disco Dance: Music = Banjo"] && scene.Until(() => Options() == "Music: Disco, Sad, [Banjo], Quiet", 200, draws: true) >= 0);
        var again = scene.Until(() => heard.Voices[^1] != voice, 300);
        AnimCheck($"choices: the dance begins again with that song, and the other one goes ({again} frames, {Song():F2} s, from {clock:F1} s to {scene.Layer.Clock:F1} s in it)", again >= 0 && MathF.Abs(Song() - 3f) < 0.05f && scene.Layer.Clock < 0.6 && scene.Layer.Turn == turn + 1 && scene.Playing == DiscoDance);
        var before = scene.Layer.Turn;
        picks.Set(DiscoDance, "Music", "Disco");
        var follows = scene.Until(() => scene.Layer.Turn != before, 300);
        scene.Until(() => MathF.Abs(Song() - 1f) < 0.05f, 100);
        AnimCheck($"choices: picked in Penumbra itself it follows as well, in about a second ({follows} frames, {Song():F2} s)", follows is >= 0 and <= 100 && MathF.Abs(Song() - 1f) < 0.05f);
        var count = heard.Voices.Count;
        Pick("Quiet");
        scene.Run(5f);
        AnimCheck($"choices: without music there is none ({heard.Voices.Count - count} more), and it is danced all the same", heard.Voices.Count == count && scene.Playing == DiscoDance);
        (before, picks.Reads) = (scene.Layer.Turn, 0);
        scene.Run(6f);
        AnimCheck($"choices: with nothing else picked it goes on as it is, and Penumbra is asked about once a second for each mod ({picks.Reads} times in 6 s)", scene.Layer.Turn == before && picks.Reads <= 8);

        // What does not work is said, and nothing changes.
        (picks.No, before) = ("Penumbra did not answer.", scene.Layer.Turn);
        Pick("Sad");
        scene.Run(1.5f);
        AnimCheck($"choices: what Penumbra does not take is not picked ({Options()})", Options() == "Music: Disco, Sad, Banjo, [Quiet]" && scene.Layer.Turn == before);
        picks.No = string.Empty;
        (picks.Away, count) = (true, picks.Asked.Count);
        scene.Run(3f);
        Pick("Disco");
        scene.Run(1.5f);
        AnimCheck($"choices: while Penumbra is not there it stays as it was, and nothing is sent to it ({Options()})", Options() == "Music: Disco, Sad, Banjo, [Quiet]" && scene.Layer.Turn == before && scene.Playing == DiscoDance && picks.Asked.Count == count);
        picks.Away = false;

        // Two who hug: the lights go, and come, and the two go on where they are.
        hand.RightClick(hand.On(AnimHug));
        hand.Frames(30);
        scene.Click(AnimHug);
        var lit = scene.Until(() => shown.Out.Count == 1, 300);
        scene.Run(3f);
        var (at, hips, most) = (scene.Layer.Clock, scene.Hips(scene.Aria), 0f);
        scene.Each = () => (most, hips) = (MathF.Max(most, Vector3.Distance(hips, scene.Hips(scene.Aria))), scene.Hips(scene.Aria));
        Pick("Lights");
        var dark = scene.Until(() => shown.Out.Count == 0, 200);
        scene.Run(1f);
        scene.Each = null;
        AnimCheck(FormattableString.Invariant($"choices: with the lights switched off they are gone after {dark} frames ({string.Join("; ", picks.Asked.TakeLast(1))}), and the two go on where they are (from {at:F1} to {scene.Layer.Clock:F1} s, {most * 1000f:F1} mm in a frame at the most)"),
            lit >= 0 && dark >= 0 && scene.Layer.Clock > at && most < 0.004f && picks.Asked[^1] == $"{AnimHug}: Extras = ");
        Pick("Lights");
        AnimCheck("choices: and on again they are back with the next round", scene.Until(() => shown.Out.Count == 1, 300) >= 0 && scene.Playing == AnimHug);
        scene.Service.Stop();
        scene.Run(1f);

        // What pairs get says which song is meant, and is heard as that by somebody who has the mod with another one picked.
        picks.Set(DiscoDance, "Music", "Banjo");
        var (mine, tile) = (LibraryOf(scene.Service), scene.Service.Tiles.First(t => t.Name == DiscoDance));
        using var theirs = new AnimLibrary(Path.Combine(root, "mods"), Path.Combine(root, "theirs"), model => AnimsClipFiles.Person(0, model));
        string Hears(string picked)
        {
            mine.Picked(tile.Anim.Mod, new Dictionary<string, IReadOnlyList<string>> { ["Music"] = [picked] });
            if (AnimCast.PackLone(mine, tile, 101, model => AnimsClipFiles.Person(0, model), out var why) is not { } parcel)
                return why;
            var motion = LoneParcel(parcel);
            theirs.Equip(motion, null, true, false);
            return motion.Sounds is [{ } cue] ? FormattableString.Invariant($"{(cue.Sound?.Result?.Of(0, 0)?.Seconds ?? 0f):F0}") : $"{motion.Sounds.Count}";
        }

        var (one, two, three, none) = (Hears("Disco"), Hears("Sad"), Hears("Banjo"), Hears("Quiet"));
        AnimCheck($"choices: a pair who has the mod hears the song that is picked here ({one}, {two}, {three}, and {none} without)", (one, two, three, none) == ("1", "2", "3", "0"));

        static BoneMotion LoneParcel(Pairing.LoneParcel parcel) => Pairing.LoneParcel.Read(parcel.Bytes).Movement;
    }

    /// <summary> The tile that was clicked stays in view, wherever it goes as the wall gets narrower or wider. </summary>
    private static void ChoicesInView()
    {
        var many = new ManyAnims().Stage(alone: true);
        foreach (var size in new[] { AnimSize, AnimNarrow, new Vector2(900, 660) })
        {
            var hand = Opened(many, size);
            hand.Frames(4);
            hand.To(seen => TileIn(seen, "Dances"));
            hand.Click(hand.On("Dances"));
            hand.Frames(4);
            var (top, bottom) = (hand.Seen.Tiles.Min(t => t.Min.Y), 20f + size.Y);
            var lost = new List<string>();
            foreach (var name in hand.Seen.Tiles.Where(t => t.Max.Y < bottom).Select(t => t.Name).ToArray())
            {
                many.Picks[name] = OneSetting;
                hand.Frames(2);
                hand.RightClick(hand.On(name));
                hand.Frames(3);
                if (hand.Seen.PicksOf != name || !hand.Seen.Tiles.Exists(t => t.Name == name && t.Min.Y > top - 1f && t.Max.Y < bottom))
                    lost.Add(name);
                hand.Click(hand.Seen.PicksClose);
                hand.Frames(3);
                if (!hand.Seen.Tiles.Exists(t => t.Name == name && t.Min.Y > top - 1f && t.Max.Y < bottom))
                    lost.Add($"{name} closed");
            }

            AnimCheck($"choices: at {size.X} the tile that was clicked is always in view ({string.Join(", ", lost)})", lost.Count == 0);
        }
    }

    // ---- pictures ----

    /// <summary> "animtab": the panel in windows of all sizes, with one setting and with many. </summary>
    private static void ChoicePictures()
    {
        ModOption O(string name, string file = "") => new(name, "", file.Length == 0 ? [] : [new("sound/x.scd", $"{file}.scd"), new(Dance1, "a.pap")]) { };
        var figures = MadeUpAnims.Solos().Where(a => a.Tile.Kind.Folder == AnimFolder.Dances).ToArray();
        string[] names = ["Arcade Shuffle", "Bubble Step", "Cloud Waltz", "Neon Nights", "Cocoa Groove", "Snap and Turn", "Lantern Walk", "Fire Spinner", "Garden Spin", "Grasshopper Jig", "Harbour Swing", "Tin Robot", "Paper Moon Sway", "Quiet Shuffle", "Sugar Steps", "Windmill Arms"];
        (AnimTile, IReadOnlyList<PreviewClip>)[] anims = [.. names.Select((n, i) => MadeUpAnims.Solo(n, AnimFolder.Dances, AnimPlace.Free, figures[(i * 5 + 3) % figures.Length].Clips))];

        static TileChoice Choice(params ModGroup[] groups) => ChoiceFor(groups);
        ModOption Lit(string name, string file) => new(name, "", [new("vfx/x.avfx", $"{file}.avfx")]);
        PretendStage Stage()
        {
            var stage = new PretendStage(anims, "Bubble Step");
            stage.Pick(AnimPerson.Nobody);
            stage.Picks["Neon Nights"] = Choice(new ModGroup("Lights", "", ModGroupKind.Single, 1, [O("Disco", "a"), O("Slow", "b"), O("Drums", "c"), O("Banjo", "d")], []));
            stage.Picks["Fire Spinner"] = Choice(new ModGroup("Music", "", ModGroupKind.Single, 0, [O("On", "a"), O("Off")], []),
                new ModGroup("Fire colour, and a name that goes on", "", ModGroupKind.Single, 1, [.. "Orange, Blue, Pink, Green, Violet, White, Rainbow, Gold, Black, A colour with a very long name".Split(", ").Select((c, i) => Lit(c, $"{i}"))], []),
                new ModGroup("Extras", "", ModGroupKind.Multi, 1, [new ModOption("Crackling", "", [new("sound/y.scd", "y.scd")]), new ModOption("Loud", "", [new("sound/y.scd", "z.scd")])], []));
            return stage;
        }

        foreach (var (size, scale, name) in new[] { (AnimSize, 1f, "470"), (AnimNarrow, 1f, "430"), (new Vector2(900, 660), 1f, "900"), (AnimSize * 1.5f, 1.5f, "470-text-1.5") })
            foreach (var of in new[] { "Neon Nights", "Fire Spinner" })
            {
                var hand = new Hand(AnimTab(Stage()), size, scale);
                hand.Frames(6);
                System.Threading.Thread.Sleep(200);
                hand.Frames(4);
                hand.RightClick(hand.On(of));
                System.Threading.Thread.Sleep(150);
                hand.Rest(hand.Seen.Options.Count > 3 ? hand.Seen.Options[2].Middle : new Vector2(-1000f));
                hand.Save(Path.Combine(output, $"choices-{(of[0] == 'N' ? "one" : "many")}-{name}.png"));
            }
    }

    private static TileChoice OneSetting { get; } = ChoiceFor(new ModGroup("Music", "", ModGroupKind.Single, 0, [new ModOption("On", "", [new("sound/x.scd", "a.scd")]), new ModOption("Off", "", [])], []));

    /// <summary> What can be picked in a made-up mod with these settings, for a dance that asks for two sounds and an effect. </summary>
    private static TileChoice ChoiceFor(params ModGroup[] groups)
    {
        var part = new AnimPart("m", "", new EmoteId(AnimPlace.Free, 1, "emote/dance01_loop"), new Dictionary<int, string> { [101] = "a.pap" }, PartSide.Unknown, 0f, "");
        var anim = new FoundAnim { Id = "m", Name = "M", Mod = "m", ModName = "M", Author = "", Sure = 1f, Why = "", Adult = false, AdultWhy = "", Variants = [new AnimVariant("", [part])] };
        return new TileChoice(anim, new ModOptions(new ModFiles("m", "M", "", "", new ModOption("", "", [new(Dance1, "a.pap")]), groups)), null, (101, 0), new TileChoice.Reads(_ => new ClipAsks(["sound/x.scd", "sound/y.scd"], ["vfx/x.avfx"]), _ => []));
    }

    /// <summary> "choices FOLDER": only these pictures. </summary>
    public static int RunChoicePictures(string folder, string fontFolder)
    {
        (output, fonts) = (folder, fontFolder);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        ChoicePictures();
        return 0;
    }

    private const string Dance1 = "chara/human/c0101/animation/a0001/bt_common/emote/dance01_loop.pap";
}
