using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Sound;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Sounds page: its three parts, the voice profiles for the user and their companions, the search into each part, and Hear it. </summary>
internal static partial class Shots
{
    /// <summary> Opens one of the three parts of Sounds, from 0. </summary>
    private static void SoundsPart(MainWindow main, int part) => SoundsOf(main).ShowSounds(part);

    private static IntimatePanel SoundsOf(MainWindow main) => (IntimatePanel)typeof(MainWindow).GetField("intimate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;

    /// <summary> What a made-up round is heard through here: it writes down what it was asked for. </summary>
    private sealed class NotedRound : IRoundOut
    {
        public readonly List<(float At, string What)> Heard = [];
        public readonly List<string> Needed = [];
        public float Now;
        public int Hushed;
        public bool Packs = true;

        public bool On { get; set; } = true;

        public bool UsesPack(SoundKind kind) => Packs;

        public void Need(VoiceKind? voice)
        {
            if (voice != null && !Needed.Contains(voice.Id))
                Needed.Add(voice.Id);
        }

        public float Play(SoundKind kind, float strength, Vector3? at = null, float fits = float.MaxValue, object? round = null, bool muffled = false) => Note($"file {kind}");

        public float PlayLayer(in SoundLayer layer, Vector3? at = null, float fits = float.MaxValue, object? round = null, Speaker? speaker = null) => Note(layer.Pool);

        public float Moan(SoundLayer? own, float loud, Vector3? at = null, float fits = float.MaxValue, object? round = null, Speaker? speaker = null, bool full = false) => Packs ? own is { } layer ? Note(layer.Pool, 0.4f) : 0f : Note("file Moan", 0.4f);

        public void Hush(object round, float within, bool voices = false) => Hushed += voices ? 0 : 1;

        private float Note(string what, float lasts = 0.2f)
        {
            Heard.Add((Now, what));
            return lasts;
        }
    }

    private static int SoundsPageShots()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  sounds page: {name}");
        }

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        const string me = "Aria Vale", lina = "Lina Faye", tali = "Tali Moon";
        var game = CompanionGame((lina, Following), (tali, Staying), ("Companion Three", Away));
        var config = game.Config;
        (config.AdultContent, config.IntimateMode, config.SoundsOf(SoundKind.Moan).Source) = (true, true, SoundSource.Own);

        // By itself goes by the body: hers is a woman's, and so is Lina's; the third is at home.
        (game.Deformer.Find(me)!.Runtime.Race, game.Deformer.Find(lina)!.Runtime.Race) = (801, 201);
        var (mine, hers, theirs) = (config.SetupFor(me), config.SetupFor(lina), config.SetupFor(tali));
        var (main, size, small) = (new MainWindow(game.Plugin), new Vector2(470, 660), new Vector2(430, 660));
        var walk = new Walker(510, 700);
        var noted = new NotedRound();
        game.Hearing = new ARound(noted);
        var panel = SoundsOf(main);
        var who = typeof(IntimatePanel).GetField("voiceFor", BindingFlags.NonPublic | BindingFlags.Instance)!;

        void Page(int part, Vector2? window = null)
        {
            ShowTopic(main, MainWindow.Tab.Intimate, Topic.Sounds);
            SoundsPart(main, part);
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(main, window ?? size, 8);
        }

        void Save(string name, Vector2? window = null)
        {
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(main, window ?? size, 3);
            walk.Screen.Save(Path.Combine(output, name + ".png"));
        }

        void Click(Vector2 at, Vector2? window = null)
        {
            walk.Screen.Press(at);
            walk.Frames(main, window ?? size, 2);
            walk.Screen.Release();
            walk.Frames(main, window ?? size, 4);
        }

        List<(string Id, string Name, string Words, bool Picked, Vector2 At, Vector2 PlayAt)> Rows(Vector2? window = null)
        {
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(main, window ?? size, 3);
            IntimatePanel.ProfilesSeen = [];
            walk.Frames(main, window ?? size, 1);
            var seen = IntimatePanel.ProfilesSeen;
            IntimatePanel.ProfilesSeen = null;
            return seen;
        }

        Vector2 RowOf(string name) => Rows().First(row => row.Name == name).At;
        string Has(CharacterSetup setup) => FormattableString.Invariant($"{VoiceProfiles.NameOf(VoiceProfiles.Picked(config, setup))} ({setup.Voice}, {setup.VoiceMuch:0.00}, {setup.VoiceIntense:0.00}{(setup.VoiceByVibe ? ", vibe" : string.Empty)})");

        // As it comes.
        Page(0);
        var rows = Rows();
        string[] comes = ["By itself", .. Voices.All.Select(voice => voice.Name), "Silent"];
        Check($"as it comes there is one profile for each voice, by itself first and Silent last ({string.Join(", ", rows.Select(row => row.Name))})", rows.Select(row => row.Name).SequenceEqual(comes) && rows.Single(row => row.Picked).Name == "By itself");
        var own = Voices.Of(string.Empty, true, me)!.Name;
        Check($"by itself says which voice that is now (\"{rows[0].Words}\", {own})", rows[0].Words.EndsWith($"{own} now", StringComparison.Ordinal));
        Check($"...and each voice what it is like ({string.Join(", ", rows.Skip(1).Select(row => row.Words))})",
            rows.Skip(1).Select(row => row.Words).SequenceEqual([.. Voices.All.Select(voice => voice.Words), "says nothing"]) && Voices.All.All(voice => voice.Words.Length > 0));
        for (var part = 0; part < 3; part++)
        {
            Page(part);
            Save($"sounds-{part + 1}");
            Page(part, small);
            Save($"sounds-{part + 1}-narrow", small);
        }

        // With the mouse on a row, and on its button.
        string Tip(Vector2 at)
        {
            walk.Screen.MoveMouse(at);
            walk.Frames(main, size, 3);
            return HelpLine.Seen;
        }

        Page(0);
        var (onRow, onPlay) = (Tip(RowOf("Husky")), Tip(Rows().First(row => row.Name == "Husky").PlayAt));
        Check($"a row says what it is under the mouse, and its button what that does (\"{onRow}\", \"{onPlay}\")", onRow == "A woman's voice." && onPlay == "Hear one.");

        // Somebody's row is clicked: only who it is for gets it.
        Page(0);
        Click(RowOf("Warm"));
        Check($"a click on a row picks it, for the user alone ({Has(mine)}; {Has(hers)}; {Has(theirs)})", mine.Voice == "warm" && hers.Voice.Length == 0 && theirs.Voice.Length == 0);
        Click(Rows().First(row => row.Name == "Husky").PlayAt);
        Check($"a click on the play button of a row picks nothing ({Has(mine)})", mine.Voice == "warm");
        who.SetValue(panel, lina);
        var linas = Rows();
        Check($"for a companion the list shows what that one has ({linas.Single(row => row.Picked).Name}), and by itself which one fits it (\"{linas[0].Words}\")", linas.Single(row => row.Picked).Name == "By itself" && linas[0].Words.EndsWith(" now", StringComparison.Ordinal));
        Click(linas.First(row => row.Name == "Bold").At);
        Check($"picked for a companion, only its own setup changes ({Has(mine)}; {Has(hers)}; {Has(theirs)})", mine.Voice == "warm" && hers.Voice == "bold" && theirs.Voice.Length == 0);
        who.SetValue(panel, "Companion Three");
        Check($"for one that is at home it says no voice it cannot know (\"{Rows()[0].Words}\")", Rows()[0].Words == "one that fits the character");
        config.Companions!.RemoveAll(one => one.Name == "Companion Three");
        Check($"and once that one is gone the page is about the user again ({Rows().Single(row => row.Picked).Name})", Rows().Single(row => row.Picked).Name == "Warm");

        // New, twice: two of one voice with other numbers, the user's and a companion's.
        who.SetValue(panel, string.Empty);
        Click(IntimatePanel.VoiceButtons.New);
        var first = VoiceProfiles.Picked(config, mine);
        Check($"New makes one out of the picked one and picks it ({first.Name}, {first.Voice}, {first.Id})", first is { IsMine: true, Name: "Warm 2", Voice: "warm" } && first.Id.Length == 13 && mine.VoiceProfile == first.Id && config.VoiceProfiles!.Count == 1);
        VoiceProfiles.Change(config, first.Id, one => (one.Much, one.Intense) = (0.9f, 0.8f));
        Click(IntimatePanel.VoiceButtons.New);
        var second = VoiceProfiles.Picked(config, mine);
        VoiceProfiles.Change(config, second.Id, one => (one.Much, one.Intense, one.ByVibe) = (0.1f, 0.2f, true));
        VoiceProfiles.Pick(config, hers, second.Id);
        VoiceProfiles.Pick(config, mine, first.Id);
        Check($"two profiles of one voice with other numbers, one for the user and one for a companion ({Has(mine)}; {Has(hers)})",
            second.Name == "Warm 3" && mine is { Voice: "warm", VoiceMuch: 0.9f, VoiceIntense: 0.8f, VoiceByVibe: false } && hers is { Voice: "warm", VoiceMuch: 0.1f, VoiceIntense: 0.2f, VoiceByVibe: true });
        Check($"...both stand in the list, after by itself ({string.Join(", ", Rows().Select(row => row.Name).Take(4))})", Rows().Select(row => row.Name).Take(3).SequenceEqual(["By itself", "Warm 2", "Warm 3"]));
        Save("sounds-own-profile");

        // The sliders of the page, by the mouse: whoever has the profile gets its numbers, nobody else.
        VoiceProfiles.Pick(config, theirs, first.Id);
        var slider = IntimatePanel.VoiceButtons.Delete + new Vector2(-40f, 61f);
        Click(slider);
        Check($"How much, set on the page, reaches everybody who has that profile ({Has(mine)}; {Has(theirs)}), and not the other one of the same voice ({Has(hers)})",
            first.Much is > 0.6f and < 0.89f && mine.VoiceMuch == first.Much && theirs.VoiceMuch == first.Much && hers.VoiceMuch == 0.1f);
        walk.Screen.MoveMouse(slider);
        walk.Frames(main, size, 2);
        ImGui.GetIO().AddMouseButtonEvent(1, true);
        walk.Frames(main, size, 2);
        ImGui.GetIO().AddMouseButtonEvent(1, false);
        walk.Frames(main, size, 2);
        Check($"a right click on it is the usual value, for all of them ({Has(mine)}; {Has(theirs)})", mine.VoiceMuch == 0.5f && theirs.VoiceMuch == 0.5f);
        Click(IntimatePanel.VoiceButtons.Delete + new Vector2(-30f, 124f));
        Check($"Vibe is one click ({Has(mine)}; {Has(theirs)})", mine.VoiceByVibe && theirs.VoiceByVibe);

        // Its voice and its name.
        VoiceProfiles.Change(config, first.Id, one => one.Voice = "husky");
        Check($"another voice for it reaches them too ({Has(mine)}; {Has(theirs)})", mine.Voice == "husky" && theirs.Voice == "husky" && hers.Voice == "warm" && VoiceProfiles.Picked(config, mine) == first);
        Click(IntimatePanel.VoiceButtons.Delete + new Vector2(-60f, 0f));
        for (var i = 0; i < 12; i++)
        {
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Backspace, true);
            walk.Frames(main, size, 1);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Backspace, false);
            walk.Frames(main, size, 1);
        }

        var emptied = VoiceProfiles.NameOf(first);
        foreach (var c in "Evening")
            ImGui.GetIO().AddInputCharacter(c);
        walk.Frames(main, size, 3);
        Click(RowOf("Bold"));
        Check($"typed into, it has that name, and a click elsewhere after it goes to what was clicked ({emptied}, then {first.Name}; {Has(mine)})", emptied == "Unnamed" && first.Name == "Evening" && mine.Voice == "bold" && VoiceProfiles.Picked(config, mine).Name.Length == 0);

        // The two drop-downs by the mouse: whose voice, and the voice of one of their own.
        Page(0);
        void Choose(Vector2 row, int which, int upwards = 0)
        {
            // One with no room under it opens upwards: then the last is the nearest.
            Click(row);
            var away = ImGui.GetFrameHeight() * 0.5f + 9f + (ImGui.GetTextLineHeight() + 2f) * (upwards > 0 ? upwards - which - 0.5f : which + 0.5f);
            walk.Screen.Save(Path.Combine(output, "sounds-choose.png"));
            Click(row + new Vector2(0f, upwards > 0 ? -away : away));
        }

        Choose(walk.At + new Vector2(340f, 264f), 1);
        Check($"who it is for is picked from a list of the user and their companions ({who.GetValue(panel)})", who.GetValue(panel) is lina && Rows().Single(row => row.Picked).Name == "Warm 3");
        Choose(walk.At + new Vector2(340f, 264f), 0);
        VoiceProfiles.Pick(config, mine, first.Id);
        walk.Frames(main, size, 3);
        Choose(IntimatePanel.VoiceButtons.Delete + new Vector2(-60f, 31f), 1, upwards: Voices.All.Length + 1);
        Check($"another voice picked for one of their own is everybody's who has it ({Has(mine)}; {Has(theirs)}; {who.GetValue(panel)}me)", mine.Voice == "bright" && theirs.Voice == "bright" && who.GetValue(panel) is "");

        // Written and read again.
        VoiceProfiles.Pick(config, mine, first.Id);
        VoiceProfiles.Change(config, "bright", one => one.Intense = 0.7f);
        var read = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(Newtonsoft.Json.JsonConvert.SerializeObject(config))!;
        read.Prepare();
        Check($"the settings keep them, the changed ready-made one too ({string.Join(", ", read.VoiceProfiles!.Select(one => $"{one.Id} {one.Name}"))}), and who has which",
            read.VoiceProfiles!.Count == 3 && VoiceProfiles.NameOf(VoiceProfiles.Picked(read, read.SetupFor(me))) == "Evening" && read.SetupFor(lina).VoiceMuch == 0.1f && VoiceProfiles.Of(read, "bright").Intense == 0.7f);
        var before = new Configuration { Setups = [new CharacterSetup { Name = me, Voice = "rough" }, new CharacterSetup { Name = lina }] };
        before.Prepare();
        Check($"settings from before the profiles: who had a voice has its profile ({before.Setups[0].VoiceProfile}, {before.Setups[1].VoiceProfile.Length}), and nothing is changed",
            VoiceProfiles.Picked(before, before.Setups[0]).Id == "rough" && before.Setups[0] is { Voice: "rough", VoiceProfile: "rough", VoiceMuch: 0.5f } && before.VoiceProfiles is { Count: 0 } && !VoiceProfiles.Changed(before, [before.Setups[1]]));
        var odd = new Configuration
        {
            VoiceProfiles = [new VoiceProfile { Id = "mine:1", Name = new string('x', 90), Voice = "no such", Much = float.NaN, Intense = 9f }, new VoiceProfile { Id = "mine:1" }, null!, new VoiceProfile { Id = "no such" }, new VoiceProfile { Id = "bold", Voice = "warm", Much = 0.8f }, new VoiceProfile { Id = "none", Much = 0.9f }],
            Setups = [new CharacterSetup { Name = me, Voice = "bold", VoiceProfile = "mine:9", VoiceMuch = 3f }],
        };
        odd.Prepare();
        Check($"what makes no sense in the file does no harm ({string.Join("; ", odd.VoiceProfiles!.Select(one => $"{one.Id} {one.Name.Length} {one.Voice} {one.Much} {one.Intense}"))}; {odd.Setups[0].VoiceProfile} {odd.Setups[0].VoiceMuch})",
            odd.VoiceProfiles is [{ Id: "mine:1", Name.Length: VoiceShelf.LongestName, Voice: "", Much: 0.5f, Intense: 1f }, { Id: "bold", Voice: "bold", Much: 0.8f }] && odd.Setups[0] is { VoiceProfile: "bold", VoiceMuch: 0.8f });
        // A setup pasted as a code has the numbers, and no name of a profile.
        var (here, came, plainOne) = (new Configuration(), new CharacterSetup { Voice = "warm", VoiceMuch = 0.8f, VoiceIntense = 0.3f }, new CharacterSetup { Voice = "warm" });
        VoiceProfiles.Take(here, came);
        var again = new CharacterSetup { Voice = "warm", VoiceMuch = 0.8f, VoiceIntense = 0.3f };
        VoiceProfiles.Take(here, again);
        VoiceProfiles.Take(here, plainOne);
        Check($"a pasted setup brings its voice as it was set: one profile for it, the same one the next time, none for one that is as it comes ({came.VoiceProfile}, {again.VoiceProfile}, {plainOne.VoiceProfile}, {here.VoiceProfiles?.Count})",
            came.VoiceProfile.StartsWith(VoiceProfiles.Mine, StringComparison.Ordinal) && again.VoiceProfile == came.VoiceProfile && here.VoiceProfiles is [{ Name: "Warm 2", Much: 0.8f, Intense: 0.3f }]
            && came is { VoiceMuch: 0.8f, VoiceIntense: 0.3f } && plainOne.VoiceProfile == "warm");
        VoiceProfiles.Change(config, "bright", one => one.Intense = 0.5f);
        Check($"a ready-made one that is as it comes again is not kept in the settings ({config.VoiceProfiles!.Count})", config.VoiceProfiles!.Count == 2);

        // A new character has the numbers of by itself, as the page says.
        VoiceProfiles.Change(config, string.Empty, one => one.Much = 0.75f);
        Check($"a character that comes new has by itself as it is set here ({Has(config.SetupFor("Somebody New"))})", config.SetupFor("Somebody New").VoiceMuch == 0.75f);
        VoiceProfiles.Change(config, string.Empty, one => one.Much = 0.5f);

        // Deleting: asked once more, and whoever had it has one by itself.
        Page(0);
        var gone = first.Id;
        Click(IntimatePanel.VoiceButtons.Delete);
        Check("the button that deletes asks first", config.VoiceProfiles!.Exists(one => one.Id == gone));
        Click(IntimatePanel.VoiceButtons.Delete);
        Check($"...and then it is gone, and whoever had it has one by itself ({Has(mine)}; {Has(theirs)}), the other one stays ({Has(hers)})",
            !config.VoiceProfiles!.Exists(one => one.Id == gone) && mine is { Voice: "", VoiceProfile: "", VoiceMuch: 0.5f, VoiceByVibe: false } && theirs.Voice.Length == 0 && hers.VoiceProfile == second.Id);

        // Packs of their own: one is taken away. Its ready-made profile goes, one made of it stays and says what is missing.
        var packsBefore = Voices.Own;
        const string pack = "own:0123abcd";
        Voices.Own = [new VoiceKind(pack, "Night", true)];
        VoiceProfiles.Pick(config, mine, pack);
        VoiceProfiles.Change(config, pack, one => one.Much = 0.8f);
        var made = VoiceProfiles.New(config, VoiceProfiles.Of(config, pack));
        VoiceProfiles.Pick(config, hers, made.Id);
        Page(0);
        Save("sounds-pack");
        Check($"a pack has a ready-made profile as well ({Has(mine)}), and one of the user's own made of it ({Has(hers)})", Rows().Exists(row => row is { Name: "Night", Picked: true }) && made.Name == "Night 2" && hers is { Voice: pack, VoiceMuch: 0.8f });
        Voices.Own = [];
        Check($"with the pack not there its row says so as long as somebody has it ({Rows().Single(row => row.Picked).Name})", Rows().Single(row => row.Picked).Name == VoiceProfiles.GoneName);
        Voices.Own = [new VoiceKind(pack, "Night", true)];
        walk.Frames(main, size, 3);
        Click(IntimatePanel.VoiceButtons.Delete);
        Click(IntimatePanel.VoiceButtons.Delete);
        Voices.Own = [];
        Check($"taken away, whoever had it has one by itself ({Has(mine)}); the one made of it stays with who has it ({Has(hers)})",
            mine is { Voice: "", VoiceProfile: "", VoiceMuch: 0.5f } && !config.VoiceProfiles!.Exists(one => one.Id == pack) && hers.VoiceProfile == made.Id);
        who.SetValue(panel, lina);
        var without = Rows().Single(row => row.Picked);
        Check($"...and its row says what is missing (\"{without.Name}\", \"{without.Words}\"), while she sounds as by itself", without is { Name: "Night 2", Words: VoiceProfiles.GoneName } && Voices.Of(hers.Voice, true, lina) == Voices.Of(string.Empty, true, lina));
        Save("sounds-pack-gone");
        who.SetValue(panel, string.Empty);

        // Back to usual: everybody is on by itself and the picked one's sliders go back; no profile is deleted, and Undo brings it back.
        VoiceProfiles.Pick(config, mine, second.Id);
        VoiceProfiles.Change(config, "gentle", one => one.Much = 0.9f);
        Page(0);
        string Whole() => Newtonsoft.Json.JsonConvert.SerializeObject(config);
        var (was, theirOwn) = (Whole(), second.Much);
        Click(TopicPages.UsualAt);
        Check($"Back to usual: by itself for the user and the companions ({Has(mine)}; {Has(hers)}; {Has(theirs)}), and the profiles the user made stay as they made them ({second.Much}, {config.VoiceProfiles!.Count})",
            new[] { mine, hers, theirs }.All(setup => setup is { Voice: "", VoiceMuch: 0.5f, VoiceIntense: 0.5f, VoiceByVibe: false }) && VoiceProfiles.Of(config, second.Id) is { AsItComes: false, Voice: "warm" } kept && kept.Much == theirOwn && config.VoiceProfiles!.Count == 3 && VoiceProfiles.Of(config, "gentle").Much == 0.9f);
        Save("sounds-undo");
        var meantime = VoiceProfiles.New(config, VoiceProfiles.Of(config, "bold"));
        Click(TopicPages.UsualAt);
        Check($"Undo brings all of it back ({Has(mine)}; {Has(hers)}), and one made in the meantime stays", config.VoiceProfiles!.Remove(config.VoiceProfiles.Find(one => one.Id == meantime.Id)!) && Whole() == was);
        config.VoiceProfiles!.Clear();
        foreach (var setup in config.Setups!)
            VoiceProfiles.Pick(config, setup, string.Empty);

        // What is under the list keeps its place, whatever is said, picked or switched, and however many there are. Only the list scrolls.
        (Vector2, Vector2, Vector2, Vector2) Places()
        {
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(main, size, 4);
            return (IntimatePanel.VoiceButtons.New, IntimatePanel.VoiceButtons.Pack, IntimatePanel.VoiceButtons.Delete, IntimatePanel.HearAt);
        }

        var moved = new List<string>();
        Page(0);
        var stands = Places();
        var notes = new List<string>();
        foreach (var (name, change) in new (string, Action)[]
        {
            ("moans off", () => config.SoundsOf(SoundKind.Moan).Source = SoundSource.Off), ("own files for moans", () => config.SoundsOf(SoundKind.Moan).Source = SoundSource.Files), ("moans on", () => config.SoundsOf(SoundKind.Moan).Source = SoundSource.Own),
            ("one of the user's own", () => VoiceProfiles.Pick(config, mine, VoiceProfiles.New(config, VoiceProfiles.Of(config, "warm")).Id)), ("silent", () => VoiceProfiles.Pick(config, mine, Voices.None)), ("a companion", () => who.SetValue(panel, lina)), ("me", () => who.SetValue(panel, string.Empty)),
            ("sounds off", () => config.IntimateSounds = false), ("sounds on", () => config.IntimateSounds = true), ("a round that is heard", () => game.Plugin.Hearing.Start()), ("and over", () => game.Plugin.Hearing.Stop()),
            ("24 packs", () => Voices.Own = [.. Enumerable.Range(0, 24).Select(i => new VoiceKind($"own:{i:x8}", $"Pack number {i + 1}", true))]), ("40 of the user's own", () =>
            {
                for (var i = 0; i < 40; i++)
                    VoiceProfiles.New(config, VoiceProfiles.Of(config, "bright"));
            }),
        })
        {
            change();
            if (Places() != stands)
                moved.Add(name);
            notes.Add(IntimatePanel.VoiceNote);
        }

        Check($"nothing under the list moves ({string.Join(", ", moved)})", moved.Count == 0);
        Check($"what keeps moans from being heard is said beside New ({string.Join(" | ", notes.Take(3))})", notes[0].StartsWith("Moans are off", StringComparison.Ordinal) && notes[1].Contains("own files", StringComparison.Ordinal) && notes[2].Length == 0);
        main.Show(MainWindow.Tab.Body);
        walk.Frames(main, size, 4);
        Page(0);
        var (list, page) = (walk.Seen("intimate-sounds"), walk.Seen("main"));
        Check(FormattableString.Invariant($"with many of them the list scrolls by itself ({list.Most:0} px) and the page does not ({page.Most:0} px)"), list.Most > 400f && page.Most < 0.5f);
        var far = Rows().Single(row => row.Picked);
        Check(FormattableString.Invariant($"...and it opens with the picked one in sight ({far.Name} at {far.At.Y:0}, the list ends at {IntimatePanel.VoiceButtons.New.Y:0})"), far.Name == "Silent" && far.At.Y < IntimatePanel.VoiceButtons.New.Y - 20f && far.At.Y > IntimatePanel.VoiceButtons.New.Y - 190f);
        walk.Screen.Wheel(far.At, 3f);
        walk.Frames(main, size, 4);
        Check(FormattableString.Invariant($"...the wheel over it moves it ({list.At:0} to {walk.Seen("intimate-sounds").At:0} px), and it stays there"), walk.Seen("intimate-sounds").At < list.Most - 20f && walk.Seen("main").At == 0f);
        Save("sounds-many");
        Page(0, small);
        Save("sounds-many-narrow", small);
        foreach (var window in new[] { size, small })
        {
            for (var part = 0; part < 3; part++)
            {
                Page(part, window);
                Check(FormattableString.Invariant($"{IntimatePanel.SoundParts[part]} fits a window of {window.X:0} by 660 ({walk.Seen("main").Most:0} px too much)"), walk.Seen("main").Most < 0.5f);
            }
        }

        // A higher window shows more of them, a low one never less than four; then the page scrolls as others do.
        Page(0, new Vector2(470, 340));
        var lowest = new Vector2(470, 340);
        var (most, inList) = (walk.Seen("main").Most, walk.At + new Vector2(200f, 300f));
        float Turned(float amount)
        {
            var (from, still) = (walk.Seen("main").At + walk.Seen("intimate-sounds").At, 0);
            for (var turn = 0; turn < 400 && still < 3; turn++)
            {
                var last = walk.Seen("main").At + walk.Seen("intimate-sounds").At;
                walk.Screen.Wheel(inList, amount);
                walk.Frames(main, lowest, 2);
                still = MathF.Abs(walk.Seen("main").At + walk.Seen("intimate-sounds").At - last) < 0.5f ? still + 1 : 0;
            }

            return walk.Seen("main").At + walk.Seen("intimate-sounds").At - from;
        }

        Turned(3f);
        var top = (walk.Seen("main").At, walk.Seen("intimate-sounds").At);
        walk.Screen.Wheel(inList, -1f);
        walk.Frames(main, lowest, 2);
        var onlyList = walk.Seen("main").At == 0f && walk.Seen("intimate-sounds").At > 0f;
        var down = Turned(-3f);
        Check(FormattableString.Invariant($"in the lowest window the page scrolls too ({most:0} px): with the wheel over the list first that, then the page as long as the mouse is on it ({onlyList}, {walk.Seen("main").At:0} px), and back ({top})"),
            most > 50f && top == (0f, 0f) && onlyList && down > 0f && walk.Seen("main").At > 100f);

        // What is cut at the narrowest: no words run under what stands at their right.
        Page(0, small);
        var cut = Rows(small).Where(row => row.Words.EndsWith("...", StringComparison.Ordinal)).Select(row => row.Name).ToList();
        Check($"at the narrowest every voice still says what it is like ({string.Join(", ", cut)})", cut.Count == 0);

        // The search opens the part that has a row and marks it, also deep in the list and in the narrow window.
        var (lost, wrongPart) = (new List<string>(), new List<string>());
        foreach (var entry in Search.All.Where(entry => entry is { Place: "Intimate", Card: "intimate-sounds" }))
        {
            main.Show(MainWindow.Tab.Intimate);
            SoundsPart(main, entry.Under is "Voice" ? 2 : 0);
            walk.Frames(main, small, 3);
            Search.PointAt(entry);
            walk.Frames(main, small, 24);
            if (Search.Marked.Frame != walk.Frame || !Search.Marked.Row || Search.Marked.Max.Y > walk.At.Y + small.Y || Search.Marked.Max.Y - Search.Marked.Min.Y < 10f)
                lost.Add(entry.Label);
            var at = (int)typeof(IntimatePanel).GetField("soundsPart", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(panel)!;
            if (Array.IndexOf(IntimatePanel.SoundParts, entry.Under) is var wants and >= 0 && at != wants)
                wrongPart.Add($"{entry.Label} in {IntimatePanel.SoundParts[at]}");
        }

        Search.Forget();
        Check($"the search goes to every row of the three parts and marks it, in the narrow window and with many profiles ({Search.All.Count(entry => entry.Card == "intimate-sounds")}; not: {string.Join(", ", lost)}; {string.Join(", ", wrongPart)})", lost.Count == 0 && wrongPart.Count == 0);
        Voices.Own = packsBefore;
        config.VoiceProfiles!.Clear();
        VoiceProfiles.Pick(config, mine, string.Empty);

        // The line that says moans are off leads to their switch.
        config.SoundsOf(SoundKind.Moan).Source = SoundSource.Off;
        Page(0);
        Save("sounds-moans-off");
        Click(IntimatePanel.VoiceButtons.Note);
        walk.Frames(main, size, 16);
        Check("a click on what says that moans are off goes to their row", Search.Marked is { Row: true } mark && mark.Frame == walk.Frame && (int)typeof(IntimatePanel).GetField("soundsPart", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(panel)! == 1);
        Search.Forget();
        config.SoundsOf(SoundKind.Moan).Source = SoundSource.Own;

        // A body that takes no part in it has no voices to pick, and still the sounds of others.
        game.Deformer.Find(me)!.Runtime.NoAdult = true;
        Page(0);
        IntimatePanel.ProfilesSeen = [];
        walk.Frames(main, size, 2);
        Check($"a body that takes no part has no voices to pick ({IntimatePanel.ProfilesSeen.Count})", IntimatePanel.ProfilesSeen.Count == 0);
        IntimatePanel.ProfilesSeen = null;
        Save("sounds-no-part");
        game.Deformer.Find(me)!.Runtime.NoAdult = false;

        // ---- Hear it ----
        var hear = game.Plugin.Hearing;
        float Listen(float seconds, bool drawn = true, bool round = false)
        {
            var heard = 0f;
            for (; heard < seconds && hear.Going; heard += 1f / 60f)
            {
                if (drawn)
                    walk.Frames(main, size, 1);
                noted.Now += 1f / 60f;
                hear.Tick(1f / 60f, round);
            }

            return heard;
        }

        void Press()
        {
            (noted.Now, noted.Hushed) = (0f, 0);
            noted.Heard.Clear();
            noted.Needed.Clear();
            Click(IntimatePanel.HearAt);
        }

        VoiceProfiles.Pick(config, mine, "husky");
        Page(1);
        Press();
        var began = hear.Going;
        Save("sounds-hearing");
        var lasted = Listen(20f);
        int Hits(float from, float to) => noted.Heard.Count(sound => sound.At >= from && sound.At < to && (sound.What is SoundRecipes.Soft or SoundRecipes.Wet or SoundRecipes.Hard or SoundRecipes.Dry or SoundRecipes.Sticky));
        var (early, late) = (Hits(0f, 4f), Hits(6f, 10f));
        Check(FormattableString.Invariant($"Hear it plays about ten seconds ({lasted:F1}) from slow to fast ({early} hits in the first four, {late} in the last), and ends by itself"), began && lasted is > 9.5f and < 10.5f && late >= 2 * early && early > 0 && !hear.Going && noted.Hushed == 1);
        var moans = noted.Heard.Where(sound => SoundRecipes.GroupOf(sound.What) == SoundGroup.Voice).ToList();
        Check($"...with slides, and moans of the voice that is picked ({moans.Count}: {string.Join(", ", moans.Select(sound => sound.What).Distinct())})", moans.Count > 1 && moans.All(sound => Voices.IdOf(sound.What) == "husky") && noted.Heard.Exists(sound => sound.What == SoundRecipes.Enter || sound.What == SoundRecipes.SlideSlow) && noted.Needed.SequenceEqual(["husky"]));

        Press();
        Listen(2f);
        Click(IntimatePanel.HearAt);
        Check($"a second click stops it at once ({hear.Going}, faded {noted.Hushed} time)", !hear.Going && noted.Hushed == 1);
        Press();
        Listen(1f);
        hear.Tick(1f / 60f, round: true);
        Check($"a round that begins stops it ({hear.Going}, {noted.Hushed})", !hear.Going && noted.Hushed == 1);
        Press();
        Listen(1f);
        noted.On = false;
        hear.Tick(1f / 60f, round: false);
        Check($"sounds switched off stop it ({hear.Going}, {noted.Hushed})", !hear.Going && noted.Hushed == 1);
        noted.On = true;
        Press();
        Listen(1f);
        var unseen = Listen(3f, drawn: false);
        Check(FormattableString.Invariant($"the window closed, it ends within half a second ({unseen:F2} s, {noted.Hushed})"), !hear.Going && unseen < 0.6f && noted.Hushed == 1);

        // What is changed meanwhile is heard at once: another profile, and one without a voice.
        Press();
        Listen(3f);
        Page(0);
        Click(RowOf("Bold"));
        var (goesOn, at2) = (hear.Going, noted.Now);
        Listen(6f);
        var after = noted.Heard.Where(sound => sound.At > at2 && SoundRecipes.GroupOf(sound.What) == SoundGroup.Voice).Select(sound => Voices.IdOf(sound.What)).Distinct().ToList();
        Check($"picking another one goes on with that one ({goesOn}, {string.Join(", ", after)}, {hear.Now.Profile.Id})", goesOn && after.SequenceEqual(["bold"]) && hear.Now.Profile.Id == "bold");
        hear.Stop();
        VoiceProfiles.Pick(config, mine, Voices.None);
        Page(0);
        Press();
        Listen(20f);
        Check($"Silent: strokes and no moan ({noted.Heard.Count})", noted.Heard.Count > 10 && !noted.Heard.Exists(sound => SoundRecipes.GroupOf(sound.What) == SoundGroup.Voice));
        noted.Packs = false;
        Press();
        Listen(20f);
        Check($"with the user's own files those play ({string.Join(", ", noted.Heard.Select(sound => sound.What).Distinct())})", noted.Heard.Exists(sound => sound.What == "file Plap") && noted.Heard.Exists(sound => sound.What == "file Moan") && !noted.Heard.Exists(sound => sound.What.StartsWith("thrust", StringComparison.Ordinal)));
        noted.Packs = true;

        // A play button of the list ends it: that one moan is what was asked for.
        VoiceProfiles.Pick(config, mine, "husky");
        Page(0);
        Press();
        Listen(1f);
        Click(Rows().First(row => row.Name == "Bright").PlayAt);
        Check("a play button in the list ends it", !hear.Going);

        // Off, the page says why wherever the mouse is, and the parts can still be looked at.
        config.IntimateSounds = false;
        Page(0);
        Save("sounds-off");
        HelpLine.GreySeen = [];
        walk.Frames(main, size, 2);
        var grey = HelpLine.GreySeen;
        HelpLine.GreySeen = null;
        walk.Screen.MoveMouse(IntimatePanel.HearAt);
        walk.Frames(main, size, 3);
        var hearWhy = HelpLine.Seen;
        Click(IntimatePanel.HearAt);
        Check($"with sounds off every row says so, and Hear it too (\"{hearWhy}\"; {string.Join(", ", grey.Where(row => !row.Value.StartsWith("Sounds are off", StringComparison.Ordinal)).Select(row => row.Key))})",
            grey.Count >= 6 && grey.Values.All(why => why.StartsWith("Sounds are off", StringComparison.Ordinal)) && hearWhy.StartsWith("Sounds are off", StringComparison.Ordinal) && !hear.Going);
        config.IntimateSounds = true;
        Page(0);
        HelpLine.GreySeen = [];
        walk.Frames(main, size, 2);
        grey = HelpLine.GreySeen;
        HelpLine.GreySeen = null;
        Check($"of a ready-made one the name and the voice are fixed, and say so ({string.Join(", ", grey.Keys)})", grey.Keys.Order().SequenceEqual([IntimatePanel.VoiceRow, IntimatePanel.NameRow]));

        // In the settings, for who took Intimate out of the main window's row.
        config.MainShown = new Dictionary<string, bool> { ["Intimate"] = false };
        var settings = new SettingsWindow(game.Plugin);
        walk.Done();
        var wide = new Walker(860, 700);
        settings.ShowTab(MainItem.Intimate);
        wide.Frames(settings, new Vector2(820, 640), 4);
        Search.PointAt(Search.All.First(entry => entry is { Place: "Intimate", Label: "Warm" }));
        wide.Frames(settings, new Vector2(820, 640), 24);
        Check($"in the settings the page is the same, and the search finds into it ({Search.Marked.Row})", Search.Marked is { Row: true } there && there.Frame == wide.Frame);
        wide.Screen.Save(Path.Combine(output, "sounds-settings.png"));
        Search.Forget();
        config.MainShown = null;
        wide.Done();

        // Large letters.
        var large = new Walker(765, 1050);
        Shoot("sounds-large", main, size * 1.5f, 1.5f);
        large.Done();
        Console.WriteLine($"the Sounds page: {passed} passed, {failed} failed");
        return failed;
    }
}
