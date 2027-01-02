using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Entwine.Clothes;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Body and Intimate as tiles with a page behind each: that every page fits the window, every option is there once, and what the tiles, the tooltips and Back to usual do. </summary>
internal static partial class Shots
{
    private static readonly (MainWindow.Tab Tab, Topic Topic)[] TopicPlaces =
    [
        (MainWindow.Tab.Body, Topic.Home), (MainWindow.Tab.Body, Topic.Parts), (MainWindow.Tab.Body, Topic.Mouth), (MainWindow.Tab.Body, Topic.Openings),
        (MainWindow.Tab.Body, Topic.Reactions), (MainWindow.Tab.Body, Topic.Jiggle), (MainWindow.Tab.Body, Topic.Face), (MainWindow.Tab.Body, Topic.Clothes),
        (MainWindow.Tab.Intimate, Topic.Home), (MainWindow.Tab.Intimate, Topic.Cum), (MainWindow.Tab.Intimate, Topic.Sounds), (MainWindow.Tab.Intimate, Topic.Pace), (MainWindow.Tab.Intimate, Topic.Menu),
        (MainWindow.Tab.Intimate, Topic.Moments),
    ];

    /// <summary> The pages with a switch of their own at the top, which Back to usual stands beside. </summary>
    private static bool HasSwitch(Topic topic) => topic is Topic.Jiggle or Topic.Face or Topic.Clothes or Topic.Cum or Topic.Moments;

    /// <summary> Which page of Body and of Intimate a window has open. </summary>
    private static (TopicPages Body, TopicPages Intimate, TopicPages Touch) PagesOf(MainWindow main)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var parts = (PartsEditor)typeof(MainWindow).GetField("parts", hidden)!.GetValue(main)!;
        return (parts.Pages, ((IntimatePanel)typeof(MainWindow).GetField("intimate", hidden)!.GetValue(main)!).Pages, parts.TouchPages);
    }

    private static MainWindow.Tab MainTab(MainWindow main) => (MainWindow.Tab)typeof(MainWindow).GetField("tab", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;

    /// <summary> Opens a page of Body or Intimate as from elsewhere. </summary>
    private static void ShowTopic(MainWindow main, MainWindow.Tab tab, Topic topic)
    {
        main.Show(tab);
        var (body, intimate, _) = PagesOf(main);
        (tab == MainWindow.Tab.Body ? body : intimate).Open = topic;
    }

    private static int TopicShots()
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
            Console.WriteLine($"FAIL  topics: {name}");
        }

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var game = Populated(FakeCharacter.WithEverything(Vector3.Zero, 0f));
        var config = game.Config;
        var mine = config.SetupFor("Aria Vale");
        PlayRoles.Choose(mine, PlayRole.Both);
        var main = new MainWindow(game.Plugin);
        var walk = new Walker(510, 700);
        var size = new Vector2(470, 660);
        void Save(string name)
        {
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(main, size, 3);
            walk.Screen.Save(Path.Combine(output, name + ".png"));
        }

        // As it comes, every page.
        foreach (var (tab, topic) in TopicPlaces)
        {
            ShowTopic(main, tab, topic);
            walk.Frames(main, size, 8);
            Save($"topic-{tab}-{topic}".ToLowerInvariant());
        }

        // Every page fits the window as it comes and the smallest one, whatever the role is: nothing to scroll.
        var tall = new List<string>();
        foreach (var small in new[] { false, true })
        {
            var window = new Vector2(small ? 430 : 470, 660);
            foreach (var role in new[] { PlayRole.Touch, PlayRole.Give, PlayRole.Receive, PlayRole.Both })
            {
                PlayRoles.Choose(mine, role);
                foreach (var (tab, topic) in TopicPlaces)
                {
                    ShowTopic(main, tab, topic);
                    walk.Frames(main, window, 7);
                    var most = walk.Seen("main").Most;
                    if (most > 0.5f)
                        tall.Add(FormattableString.Invariant($"{topic} as {role} at {window.X:0}: {most:0} px"));
                }
            }
        }

        Check($"every page fits a window of 660 high, 470 and 430 wide, with every role ({string.Join("; ", tall.Take(8))})", tall.Count == 0);
        PlayRoles.Choose(mine, PlayRole.Both);

        // What was on the two tabs before, each there exactly once now.
        string[] everything =
        [
            "Mouth opens round it", "Mouth: how wide", "Head leans in", "Keep penis size", "Opens up", "How wide", "Bulge", "Body reacts", "Trembles", "Bends against bodies", "Move hips without an animation", "Animation speed",
            "Jiggle", "When moving", "Butt", "Thighs", "Belly", "Chest", "How it moves", "On thrusts", "Softness", "Face", "Resting face", "While it goes on", "At the climax",
            "Intimate mode", "Cum", "Colour", "Amount", "Thickness", "See-through", "Stays", "Drips out", "Sounds", "Volume", "Plap sounds", "Slides", "Mouth sounds", "Gags", "Climax sounds", "Moans",
            "Voice of", "Name", "Its voice", "How much", "How intense", "Goes by", "Distance", "Left and right", "Mute while tabbed out", "Wetness", "Weight", "Lead-up to climax", "Climax by itself", "My climax",
        ];
        Ui.AllMoreOpen = true;
        var rows = new List<string>();
        foreach (var tab in new[] { MainWindow.Tab.Body, MainWindow.Tab.Intimate })
        {
            main.Show(tab);
            rows.AddRange(RowsOf(main, new Vector2(900, 3200)).Select(row => row.Label));
        }

        Ui.AllMoreOpen = false;
        var none = everything.Where(row => !rows.Contains(row)).ToList();
        var twice = rows.GroupBy(row => row).Where(group => group.Count() > 1 && group.Key != "How strong").Select(group => group.Key).ToList();
        Check($"everything that was on Body and Intimate is still there (missing: {string.Join(", ", none)})", none.Count == 0);
        Check($"...and each of it once (twice: {string.Join(", ", twice)}); the strength of a face is there for both faces ({rows.Count(row => row == "How strong")})", twice.Count == 0 && rows.Count(row => row == "How strong") == 2);

        // What a click does.
        (string Name, string Words, bool? On, bool Changed, Vector2 At, Vector2 SwitchAt) TileOf(string name)
        {
            Ui.TopicTilesSeen = [];
            walk.Frames(main, size, 2);
            var seen = Ui.TopicTilesSeen.LastOrDefault(tile => tile.Name == name);
            Ui.TopicTilesSeen = null;
            return seen;
        }

        void Click(Vector2 at)
        {
            walk.Screen.Press(at);
            walk.Frames(main, size, 2);
            walk.Screen.Release();
            walk.Frames(main, size, 4);
        }

        walk = new Walker(510, 700);
        main.Show(MainWindow.Tab.Body);
        walk.Frames(main, size, 8);
        var jiggle = TileOf("Jiggle");
        Click(jiggle.SwitchAt);
        Check($"the switch on a tile switches, and does not open its page (jiggle {mine.Jiggles}, {PagesOf(main).Body.Open})", !mine.Jiggles && PagesOf(main).Body.Open == Topic.Home);
        jiggle = TileOf("Jiggle");
        Check($"...the tile says it is off, with a dot, as it does not come that way (\"{jiggle.Words}\")", jiggle is { Words: "off", On: false, Changed: true });
        Click(jiggle.SwitchAt);
        jiggle = TileOf("Jiggle");
        Check($"...and on again, with no dot (\"{jiggle.Words}\")", mine.Jiggles && jiggle is { Words: "on thrusts", On: true, Changed: false });
        Click(jiggle.At);
        Check($"a click on the rest of it opens its page ({PagesOf(main).Body.Open})", PagesOf(main).Body.Open == Topic.Jiggle && mine.Jiggles);
        var tabs = walk.At + new Vector2(195f, 128f);
        Click(tabs);
        Check($"a click on the tab, open already, is the way back to the tiles ({PagesOf(main).Body.Open})", PagesOf(main).Body.Open == Topic.Home);
        PagesOf(main).Body.Open = Topic.Jiggle;
        main.Show(MainWindow.Tab.Body);
        Check("whoever comes to Body from elsewhere finds the tiles", PagesOf(main).Body.Open == Topic.Home);

        // Back to usual, for one page only, and its Undo.
        (mine.Sway, mine.SwayButt, mine.SwayFeel, mine.Give, mine.Bend) = (true, 1.6f, SwayFeel.Heavy, 0.7f, mine.Bend);
        mine.HeldFace = "smile";
        config.ClimaxBuildUp = 20f;
        ShowTopic(main, MainWindow.Tab.Body, Topic.Jiggle);
        walk.Frames(main, size, 8);
        Save("topic-jiggle-changed");
        var usual = walk.At + new Vector2(470f - 12f - 12f - 36f - 8f - 50f, 160f + 10f + 13f);
        Click(usual);
        Check(FormattableString.Invariant($"Back to usual puts back what is on the page, and nothing else (when moving {mine.Sway}, butt {mine.SwayButt}, softness {mine.Give}, face {mine.HeldFace}, lead-up {config.ClimaxBuildUp})"),
            !mine.Sway && mine.SwayButt == 1f && mine.SwayFeel == SwayFeel.Soft && mine.Give == 1f && mine.HeldFace == "smile" && config.ClimaxBuildUp == 20f);
        Save("topic-jiggle-undo");
        Click(usual + new Vector2(20f, 0f));
        Check(FormattableString.Invariant($"...and Undo in its place puts back what there was (when moving {mine.Sway}, butt {mine.SwayButt}, softness {mine.Give})"),
            mine.Sway && mine.SwayButt == 1.6f && mine.SwayFeel == SwayFeel.Heavy && MathF.Abs(mine.Give - 0.7f) < 1e-4f && mine.HeldFace == "smile");

        // Every topic: nothing changed as it comes, something changed once it was, and Back to usual is really that.
        config.Setups!.RemoveAll(s => s.Name == "Aria Vale");
        mine = config.SetupFor("Aria Vale");
        PlayRoles.Choose(mine, PlayRole.Both);
        config.ClimaxBuildUp = Configuration.Defaults.ClimaxBuildUp;
        (config.IntimateNewMenu, config.IntimateMenuStays, config.IntimateCompact, config.CumEnabled) = (true, true, false, false);
        List<string> Dots()
        {
            var dots = new List<string>();
            foreach (var tab in new[] { MainWindow.Tab.Body, MainWindow.Tab.Intimate })
            {
                main.Show(tab);
                walk.Frames(main, size, 4);
                Ui.TopicTilesSeen = [];
                walk.Frames(main, size, 1);
                dots.AddRange(Ui.TopicTilesSeen.Where(tile => tile.Changed).Select(tile => tile.Name));
                Ui.TopicTilesSeen = null;
            }

            return dots;
        }

        var dots = Dots();
        Check($"as it comes no tile has a dot ({string.Join(", ", dots)})", dots.Count == 0);
        var changes = new (string Tile, Topic Topic, Action Change)[]
        {
            ("My parts", Topic.Parts, () => mine.Hands![0].FingerCurl = 0.2f), ("Mouth", Topic.Mouth, () => mine.MouthLean = true), ("Openings", Topic.Openings, () => mine.Sockets!.ForEach(s => s.OpenToFit = true)),
            ("Reactions, speed", Topic.Reactions, () => mine.Excited = true), ("Jiggle", Topic.Jiggle, () => mine.SwayChest = 0.5f), ("Face", Topic.Face, () => mine.Expression = "gasp"), ("Clothes", Topic.Clothes, () => mine.Clothes.Dress = DressWhen.Both),
            ("Cum", Topic.Cum, () => config.SquirtFar = 0.9f), ("Sounds", Topic.Sounds, () => config.MouthVolume = 0.4f), ("Pace and climax", Topic.Pace, () => mine.ClimaxStrength = 1.5f), ("The menu", Topic.Menu, () => config.IntimateNewMenu = false),
            ("Moodles and effects", Topic.Moments, () => config.MomentPops = new() { ["Climax"] = Entwine.Pops.KeyPop.Of(Guid.NewGuid(), "In love") }),
        };
        foreach (var (tile, topic, change) in changes)
        {
            change();
            dots = Dots();
            Check($"{tile}: a dot on that tile and on no other ({string.Join(", ", dots)})", dots.SequenceEqual([tile]));
            var tab = topic < Topic.Cum ? MainWindow.Tab.Body : MainWindow.Tab.Intimate;
            ShowTopic(main, tab, topic);
            walk.Frames(main, size, 6);
            Click(topic == Topic.Sounds ? TopicPages.UsualAt : walk.At + new Vector2(470f - 24f - (HasSwitch(topic) ? 44f : 0f) - 50f, 183f));
            dots = Dots();
            Check($"...Back to usual takes it away ({string.Join(", ", dots)})", dots.Count == 0);
        }

        // Everything on a page changed at once: Back to usual takes all of it back, Undo brings all of it back, and what other pages hold stays out of it.
        var grip = PartTemplates.SocketOn("j_te_l", "Grip");
        mine.Sockets = [.. mine.Sockets!, grip];
        var alls = new (Topic Topic, Action Change)[]
        {
            (Topic.Parts, () =>
            {
                PartTemplates.Set(mine, PartTemplates.Vagina, false);
                mine.Plugs!.ForEach(p => (p.Reach, p.Softness) = PartTemplates.IsOral(p) ? (p.Reach, p.Softness) : (3f, 0.9f));
                foreach (var s in mine.Sockets!.Where(s => s.Template is PartTemplates.Vagina or PartTemplates.Anus))
                {
                    (s.FullDepth, s.Offset) = (0.4f, new Vector3(0.02f, 0.01f, 0f));
                    PartTemplates.SetOpening(s, 0.8f);
                }

                (mine.Hands![0].Enabled, mine.Hands[1].FingerCurl, mine.Hands[1].End, config.KeepOwnSize) = (false, 0.1f, "j_kosi", false);
            }),
            (Topic.Mouth, () =>
            {
                PartTemplates.Set(mine, PartTemplates.Tongue, false);
                (mine.MouthFace, mine.MouthLean) = (false, true);
                mine.Sockets!.First(s => s.Template == PartTemplates.Mouth).FitWidth = 1.4f;
            }),
            (Topic.Openings, () => mine.Sockets!.ForEach(s => (s.AutoOpen, s.OpenToFit, s.FitWidth, s.Bulge, s.BulgeSize, s.BulgeStays)
                = s.Template is PartTemplates.Vagina or PartTemplates.Anus ? (false, true, 0.7f, false, 1.8f, 0.2f) : (s.AutoOpen, s.OpenToFit, s.FitWidth, false, 1.8f, 0.2f))),
            (Topic.Reactions, () =>
            {
                (mine.Reacts, mine.ReactStrength, mine.Excited, mine.ExcitedStrength, mine.AnimSpeed, config.RockWhenStill) = (false, 1.7f, true, 0.4f, 1.3f, true);
                mine.Plugs!.ForEach(p => p.FreeBend = !PartTemplates.BendsFree(p));
            }),
            (Topic.Jiggle, () =>
            {
                (mine.Give, mine.Sway, mine.SwayFeel, mine.SwayButt, mine.SwayThighs, mine.SwayBelly, mine.SwayChest) = (0.3f, true, SwayFeel.Firm, 1.9f, 0f, 0.2f, 1f);
                mine.Sockets!.ForEach(s => s.Impacts = false);
            }),
            (Topic.Face, () => (mine.HeldFace, mine.HeldFaceStrength, mine.Expression, mine.ExpressionStrength, mine.ClimaxFace) = ("smile", 0.4f, "gasp", 1.4f, false)),
            (Topic.Clothes, () =>
            {
                (mine.Clothes.Top.First, mine.Clothes.Top.Then, mine.Clothes.Dress) = (new Garment { Item = FakeWardrobe.Lace, Stain = 3, Name = "Lace Top" }, new Garment(), DressWhen.ByHand);
                mine.Clothes.Bottom.Stays = true;
            }),
            (Topic.Cum, () => (config.CumShoots, config.CumSquirts, config.CumFrom, config.CumAmount, config.CumThickness, config.CumSeeThrough, config.CumStays, config.HeldDrips, config.SquirtFar, config.SquirtStays, config.CumColour, config.SquirtColour)
                = (false, false, 1, 0.1f, 0.9f, 0.9f, 5, 0, 1f, 4, new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f))),
            (Topic.Sounds, () =>
            {
                (config.IntimateVolume, config.SlideSounds, config.GagSounds, config.ThrustVolume, config.MoanVolume, config.SoundDistance, config.SoundSides, config.SoundWetness, config.SoundWeight) = (0.1f, false, true, 0.2f, 1.4f, 50f, false, 3, 2);
                config.SoundsOf(Entwine.Sound.SoundKind.Plap).Source = SoundSource.Off;

                // One of the user's own, picked and with other numbers; and by itself is not as it comes either.
                Entwine.Sound.VoiceProfiles.Pick(config, mine, "warm");
                Entwine.Sound.VoiceProfiles.Change(config, "warm", profile => (profile.Much, profile.ByVibe) = (0.9f, true));
                Entwine.Sound.VoiceProfiles.Change(config, string.Empty, profile => profile.Intense = 0.2f);
            }),
            (Topic.Pace, () => (config.ClimaxBuildUp, config.ClimaxTimer, mine.Climax, mine.ClimaxStrength) = (33f, 12f, false, 0.5f)),
            (Topic.Menu, () => (config.IntimateNewMenu, config.IntimateMenuStays, config.IntimateCompact) = (false, false, true)),
            (Topic.Moments, () => config.MomentPops = new() { ["Climax"] = Entwine.Pops.KeyPop.Of(Guid.NewGuid(), "In love"), ["Vagina"] = Entwine.Pops.KeyPop.Of(Guid.NewGuid(), "Cozy") }),
        };
        // To four decimals: how wide an opening gets is kept as a scale, and back and forth costs the last digit.
        string Whole() => System.Text.RegularExpressions.Regex.Replace(Newtonsoft.Json.JsonConvert.SerializeObject(config), @"-?\d+\.\d+(E-?\d+)?",
            m => double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture));

        // Where two of these differ first, for the words of a check that fails.
        static string Differ(string a, string b)
        {
            var i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i])
                i++;
            return a == b ? "the same" : $"...{a[Math.Max(0, i - 60)..Math.Min(a.Length, i + 30)]} / {b[Math.Max(0, i - 10)..Math.Min(b.Length, i + 30)]}";
        }

        // One of the user's own voice profiles: it is never deleted, only its sliders go back.
        config.VoiceProfiles!.Add(new Entwine.Sound.VoiceProfile { Id = "mine:0000000a", Name = "Evening", Voice = "warm" });
        foreach (var (topic, change) in alls)
        {
            var clean = Whole();
            change();
            var changed = Whole();
            var tab = topic < Topic.Cum ? MainWindow.Tab.Body : MainWindow.Tab.Intimate;
            ShowTopic(main, tab, topic);
            walk.Frames(main, size, 6);
            var at = topic == Topic.Sounds ? TopicPages.UsualAt : walk.At + new Vector2(470f - 24f - (HasSwitch(topic) ? 44f : 0f) - 40f, 183f);
            Click(at);
            Check($"{topic}: with everything on it changed, Back to usual brings all of it back to how it comes ({Differ(Whole(), clean)})", changed != clean && Whole() == clean);
            Click(at + new Vector2(20f, 0f));
            Check($"{topic}: ...and Undo all of it as it was ({Differ(Whole(), changed)})", Whole() == changed);
            Click(at);
            Check($"{topic}: ...and once more", Whole() == clean);
        }

        config.VoiceProfiles.Clear();

        // What a page does not show gives its tile no dot, and Back to usual leaves it alone.
        List<string> DotsOf(MainWindow window, string who = "")
        {
            window.Show(MainWindow.Tab.Body);
            game.Plugin.EditingWho = who;
            Ui.TopicTilesSeen = [];
            walk.Frames(window, size, 4);
            var seen = Ui.TopicTilesSeen.Where(tile => tile.Changed).Select(tile => tile.Name).Distinct().ToList();
            Ui.TopicTilesSeen = null;
            game.Plugin.EditingWho = string.Empty;
            return seen;
        }

        var brioSetup = config.SetupFor("Brio Two");
        var (brioSpeed, brioButt) = (brioSetup.AnimSpeed, brioSetup.SwayButt);
        var brioPlain = DotsOf(main, "Brio Two");
        (brioSetup.AnimSpeed, brioSetup.SwayButt) = (1.3f, 1.5f);
        var brioSet = DotsOf(main, "Brio Two");
        (brioSetup.AnimSpeed, brioSetup.SwayButt) = (brioSpeed, brioButt);
        Check($"a speed and a butt somebody set up by hand has no row for give no dot ({string.Join(", ", brioPlain)} / {string.Join(", ", brioSet)})", brioPlain.SequenceEqual(brioSet) && !brioPlain.Exists(name => name is "Jiggle" or "Reactions"));

        var hidden = PartTemplates.NewPlug(PartTemplates.SoftPenis(mine) ? PartTemplates.Plug : PartTemplates.SoftPlug);
        hidden.Reach = 3f;
        var onePenis = DotsOf(main);
        mine.Plugs = [.. mine.Plugs!, hidden];
        var twoPenises = DotsOf(main);
        mine.Plugs = [.. mine.Plugs.Where(plug => !ReferenceEquals(plug, hidden))];
        Check($"nor does the penis that is not the one used ({string.Join(", ", onePenis)} / {string.Join(", ", twoPenises)})", onePenis.SequenceEqual(twoPenises) && !onePenis.Contains("My parts"));

        // Moved to another bone in Developer tools, its reaction is not: Undo puts both on the very bones they were on.
        var vagina = mine.Sockets!.First(s => s.Template == PartTemplates.Vagina);
        var (bone, reacts) = (vagina.Bone, vagina.Reactions!.Select(r => r.Bone).ToList());
        vagina.Bone = "j_kosi";
        ShowTopic(main, MainWindow.Tab.Body, Topic.Parts);
        walk.Frames(main, size, 6);
        var boneAt = walk.At + new Vector2(470f - 24f - 40f, 183f);
        Click(boneAt);
        var put = vagina.Bone;
        Click(boneAt + new Vector2(20f, 0f));
        Check($"Undo puts an opening and what reacts on their own bones again ({put}, then {vagina.Bone} with {string.Join(", ", vagina.Reactions!.Select(r => r.Bone))})",
            put == bone && vagina.Bone == "j_kosi" && vagina.Reactions!.Select(r => r.Bone).SequenceEqual(reacts));
        vagina.Bone = bone;

        // My climax of a body that has no such row.
        var asSmall = game.Deformer.Find("Aria Vale")!;
        (mine.ClimaxStrength, asSmall.Runtime.NoAdult) = (0.5f, true);
        main.Show(MainWindow.Tab.Intimate);
        Ui.TopicTilesSeen = [];
        walk.Frames(main, size, 4);
        var paceDot = Ui.TopicTilesSeen.Any(tile => tile.Changed && tile.Name == TopicPages.Name(Topic.Pace));
        Ui.TopicTilesSeen = null;
        (mine.ClimaxStrength, asSmall.Runtime.NoAdult) = (1f, false);
        Check("nor does My climax for a Lalafell, whose page has no such row", !paceDot);

        // Undo is about its own page: what was changed elsewhere in the meantime stays.
        mine.HeldFace = "smile";
        ShowTopic(main, MainWindow.Tab.Body, Topic.Face);
        walk.Frames(main, size, 6);
        var faceAt = walk.At + new Vector2(470f - 24f - 44f - 40f, 183f);
        Click(faceAt);
        PartTemplates.SetRole(mine, PlayRole.Receive);
        mine.Hands![0].FingerCurl = 0.33f;
        Click(faceAt + new Vector2(20f, 0f));
        Check($"Undo of a page leaves what a key changed elsewhere since ({mine.Role}, {mine.HeldFace})", mine.Role == PlayRole.Receive && mine.Hands[0].FingerCurl == 0.33f && mine.HeldFace == "smile");
        (mine.HeldFace, mine.Hands[0].FingerCurl) = (string.Empty, 0.6f);
        PartTemplates.SetRole(mine, PlayRole.Both);
        mine.Sockets = [.. mine.Sockets!.Where(s => !ReferenceEquals(s, grip))];

        // A page of which only its own switch is not as it comes has a dot on its tile, and no button that would do nothing.
        config.CumEnabled = true;
        dots = Dots();
        ShowTopic(main, MainWindow.Tab.Intimate, Topic.Cum);
        walk.Frames(main, size, 6);
        var whole = Whole();
        Click(walk.At + new Vector2(470f - 24f - 44f - 40f, 183f));
        Check($"cum switched on: a dot on its tile ({string.Join(", ", dots)}), and nothing to put back on its page", dots.SequenceEqual(["Cum"]) && Whole() == whole);
        config.CumEnabled = false;

        // The tooltip at the mouse: what a row does, why it does nothing now, and the way to what it needs.
        string TipAt(Vector2 at)
        {
            walk.Screen.MoveMouse(at);
            walk.Frames(main, size, 4);
            return HelpLine.Seen;
        }

        ShowTopic(main, MainWindow.Tab.Body, Topic.Reactions);
        walk.Frames(main, size, 8);
        var said = TipAt(walk.At + new Vector2(60f, 222f));
        Check($"with the mouse on a row the tooltip says what it does (\"{said}\")", said.StartsWith("Hips tilt to meet", StringComparison.Ordinal));
        said = TipAt(walk.At + new Vector2(360f, 222f));
        Check($"...and on its slider how it goes back too (\"{said}\")", said.StartsWith("Hips tilt to meet", StringComparison.Ordinal) && said.EndsWith("Right click: back to 100 %.", StringComparison.Ordinal));
        said = TipAt(new Vector2(-10_000f, -10_000f));
        Check($"...on nothing there is none (\"{said}\", {HelpLine.There})", said.Length == 0 && !HelpLine.There);

        // It comes at the mouse, after a moment, goes while something is dragged, and takes no room of the page.
        walk.Frames(main, size, 40);
        TipAt(walk.At + new Vector2(60f, 222f));
        var early = HelpLine.There;
        walk.Frames(main, size, 20);
        var later = HelpLine.There;
        walk.Screen.Save(Path.Combine(output, "topic-tooltip.png"));
        TipAt(walk.At + new Vector2(60f, 257f));
        var next = HelpLine.There;
        walk.Screen.Press(walk.At + new Vector2(360f, 257f));
        walk.Frames(main, size, 30);
        var whileDown = HelpLine.There;
        walk.Screen.Release();
        walk.Frames(main, size, 30);
        Check($"the tooltip comes after a moment ({early}, {later}), on the next row at once ({next}), not while the button is down ({whileDown}), and again after it ({HelpLine.There})", !early && later && next && !whileDown && HelpLine.There);
        Search.Forget();

        config.IntimateMode = false;
        ShowTopic(main, MainWindow.Tab.Body, Topic.Mouth);
        walk.Frames(main, size, 8);
        Save("topic-mouth-mode-off");
        var greyAt = walk.At + new Vector2(80f, 297f);
        said = TipAt(greyAt);
        Check($"a grey row says why (\"{said}\")", said.Contains("Intimate mode", StringComparison.Ordinal) && said.Contains("Click to go there", StringComparison.Ordinal));
        Click(greyAt);
        walk.Frames(main, size, 20);
        Check($"...and a click on it goes there and marks it ({MainTab(main)}, {PagesOf(main).Intimate.Open})", MainTab(main) == MainWindow.Tab.Intimate && PagesOf(main).Intimate.Open == Topic.Home && Search.Marked.Frame == walk.Frame);
        Search.Forget();
        ShowTopic(main, MainWindow.Tab.Intimate, Topic.Sounds);
        SoundsPart(main, 1);
        walk.Frames(main, size, 6);
        said = TipAt(walk.At + new Vector2(60f, 264f));
        Check($"with intimate mode off the sounds can still be turned down: pairs are heard then too (\"{said}\")", said.StartsWith("On top of the game's own", StringComparison.Ordinal));
        config.IntimateMode = true;

        // Grey things that are no row say why as well.
        config.IntimateMode = false;
        ShowTopic(main, MainWindow.Tab.Intimate, Topic.Menu);
        walk.Frames(main, size, 6);
        said = TipAt(IntimatePanel.MenusAt[2]);
        Click(IntimatePanel.MenusAt[2]);
        Check($"with intimate mode off the three menus say why, and a click leads to the switch (\"{said}\", {PagesOf(main).Intimate.Open})", said == IntimatePanel.ModeOff && PagesOf(main).Intimate.Open == Topic.Home && !config.IntimateCompact);
        config.IntimateMode = true;
        main.Show(MainWindow.Tab.Intimate);
        walk.Frames(main, size, 6);
        said = TipAt(walk.At + new Vector2(60f, 438f));
        Check($"with cum off Clean up says why (\"{said}\")", said == "Cum is off.");

        // Which menu: three to pick from, out of two settings.
        foreach (var (which, isNew, compact) in new[] { (2, false, true), (1, false, false), (0, true, false) })
        {
            ShowTopic(main, MainWindow.Tab.Intimate, Topic.Menu);
            walk.Frames(main, size, 6);
            Click(IntimatePanel.MenusAt[which]);
            Check($"the menu {IntimatePanel.Menus[which].Name} is picked with one click (new {config.IntimateNewMenu}, compact {config.IntimateCompact})", config.IntimateNewMenu == isNew && (isNew || config.IntimateCompact == compact));
        }

        // The role leaves something out: it can still be set, and the tooltip says it is kept.
        PlayRoles.Choose(mine, PlayRole.Give);
        ShowTopic(main, MainWindow.Tab.Body, Topic.Openings);
        walk.Frames(main, size, 8);
        Save("topic-openings-giver");
        said = TipAt(walk.At + new Vector2(60f, 312f));
        Check($"as a Giver the openings can still be set (\"{said}\")", said.StartsWith("Off while you are only a Giver, but kept.", StringComparison.Ordinal));

        // The magnifier: words people say, and the click that goes there.
        Click(MainWindow.FindAt);
        foreach (var c in "drip slower")
            ImGui.GetIO().AddInputCharacter(c);
        walk.Frames(main, size, 5);
        walk.Screen.Save(Path.Combine(output, "topic-find.png"));
        var listed = Finder.FoundSeen.ToList();
        Check($"the magnifier finds \"drip slower\" ({string.Join("; ", listed.Select(row => $"{row.Label} · {row.Where}"))})", listed.Count > 0 && listed[0].Label == "Drips out");
        Click(walk.At + new Vector2(100f, 205f));
        walk.Frames(main, size, 20);
        Check($"...and a click goes to its page and marks it ({MainTab(main)}, {PagesOf(main).Intimate.Open})", MainTab(main) == MainWindow.Tab.Intimate && PagesOf(main).Intimate.Open == Topic.Cum && Search.Marked.Frame == walk.Frame);
        walk.Screen.Save(Path.Combine(output, "topic-found.png"));
        Search.Forget();

        // The search makes room for whoever comes from elsewhere, and does not hide that a tab may not be shown any more.
        Click(MainWindow.FindAt);
        foreach (var c in "bulge")
            ImGui.GetIO().AddInputCharacter(c);
        walk.Frames(main, size, 5);
        main.Show(MainWindow.Tab.Body);
        Ui.TopicTilesSeen = [];
        walk.Frames(main, size, 3);
        Check($"a tab opened from elsewhere while the search lists something is really shown ({Ui.TopicTilesSeen.Count} tiles)", Ui.TopicTilesSeen.Count > 0);
        Ui.TopicTilesSeen = null;
        main.Show(MainWindow.Tab.Intimate);
        walk.Frames(main, size, 4);
        Click(MainWindow.FindAt);
        config.AdultContent = false;
        walk.Frames(main, size, 3);
        Check($"adult content switched off with the search open: Intimate is left at once ({MainTab(main)})", MainTab(main) != MainWindow.Tab.Intimate);
        config.AdultContent = true;

        // Escape shuts the search, and while that press lasts not the window as well.
        main.Show(MainWindow.Tab.Body);
        walk.Frames(main, size, 3);
        Click(MainWindow.FindAt);
        var guarded = !main.RespectCloseHotkey;
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Escape, true);
        walk.Frames(main, size, 4);
        var held = !main.RespectCloseHotkey;
        Ui.TopicTilesSeen = [];
        walk.Frames(main, size, 1);
        var backAgain = Ui.TopicTilesSeen.Count > 0;
        Ui.TopicTilesSeen = null;
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Escape, false);
        walk.Frames(main, size, 2);
        System.Threading.Thread.Sleep(300);
        walk.Frames(main, size, 2);
        Check($"Escape shuts the search and not the window with it (search open {guarded}, key held {held}, tiles back {backAgain}, then {main.RespectCloseHotkey})", guarded && held && backAgain && main.RespectCloseHotkey);

        // A tab taken out of the row while the search is open stays, as it does without the search.
        main.Show(MainWindow.Tab.Animations);
        walk.Frames(main, size, 3);
        Click(MainWindow.FindAt);
        var (chosen, wasShown) = (MainWindow.Tab.Animations, config.MainShown);
        config.MainShown = new Dictionary<string, bool> { ["Animations"] = false };
        walk.Frames(main, size, 4);
        Check($"a tab switched off with the search open stays until another is picked ({MainTab(main)})", MainTab(main) == chosen);
        config.MainShown = wasShown;
        main.Show(MainWindow.Tab.Body);
        walk.Frames(main, size, 3);

        // Somebody being edited stays so when a setting of theirs is looked for.
        var edits0 = Editing(game.Plugin, "Brio Two");
        walk.Frames(edits0, size, 4);
        typeof(MainWindow).GetMethod("GoToFound", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(edits0, [Search.All.First(entry => entry is { Place: "Body", Label: "Bulge" })]);
        walk.Frames(edits0, size, 10);
        Check($"looking for a setting while editing somebody finds theirs (\"{MainWindow.WhoSeen}\", {PagesOf(edits0).Body.Open})", MainWindow.WhoSeen.Contains("Brio Two", StringComparison.Ordinal) && PagesOf(edits0).Body.Open == Topic.Openings);
        game.Plugin.EditingWho = string.Empty;

        // A body that takes no part has no such page: the tiles stay, and the way back works right after a search.
        var self = game.Deformer.Find("Aria Vale")!;
        self.Runtime.NoAdult = true;
        main.Show(MainWindow.Tab.Body);
        walk.Frames(main, size, 4);
        Search.PointAt(Search.All.First(entry => entry is { Place: "Body", Label: "Bulge" }));
        Ui.TopicTilesSeen = [];
        walk.Frames(main, size, 1);
        Check($"a Lalafell who looks for the bulge keeps the tiles ({string.Join(", ", Ui.TopicTilesSeen.Select(tile => tile.Name))})", Ui.TopicTilesSeen.Select(tile => tile.Name).SequenceEqual(["My parts", "Speed", "Jiggle", "Face"]));
        Ui.TopicTilesSeen = null;
        ShowTopic(main, MainWindow.Tab.Body, Topic.Parts);
        Check("...and still has Keep penis size, which is about every body on the screen", RowsOf(main, size).Exists(row => row.Label == IntimatePanel.SizeRow));
        self.Runtime.NoAdult = false;
        walk.Done();
        walk = new Walker(510, 700);
        main.Show(MainWindow.Tab.Body);
        walk.Frames(main, size, 4);
        Search.PointAt(Search.All.First(entry => entry is { Place: "Body", Label: "Softness" }));
        walk.Frames(main, size, 3);
        var opened = PagesOf(main).Body.Open;
        Click(walk.At + new Vector2(34f, 183f));
        Check($"right after a search the way back works at once ({opened}, then {PagesOf(main).Body.Open})", opened == Topic.Jiggle && PagesOf(main).Body.Open == Topic.Home);
        Search.Forget();

        // In other moments.
        var fresh = Populated();
        var asks = new MainWindow(fresh.Plugin);
        void Moment(string name, MainWindow window, float wide = 470f)
        {
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(window, new Vector2(wide, 660f), 9);
            walk.Screen.Save(Path.Combine(output, name + ".png"));
        }

        asks.Show(MainWindow.Tab.Body);
        Moment("topic-first-time", asks);
        PlayRoles.Choose(fresh.Config.SetupFor("Aria Vale"), PlayRole.Receive);
        PartTemplates.Set(fresh.Config.SetupFor("Aria Vale"), PartTemplates.Mouth, false);
        Moment("topic-warning", asks);
        Moment("topic-narrow", asks, 430f);
        Moment("topic-companion", Editing(fresh.Plugin, "Brio Two"));
        fresh.Config.AdultContent = false;
        asks.Show(MainWindow.Tab.Body);
        Moment("topic-no-adult", asks);

        // Somebody's own settings (ENTWINE_SETTINGS: a copy of the file): looking at every page changes nothing in them.
        if (Environment.GetEnvironmentVariable("ENTWINE_SETTINGS") is { Length: > 0 } file)
        {
            var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(File.ReadAllText(file))!;
            var many = 0;
            foreach (var setup in saved.Setups ?? [])
            {
                var real = Populated(FakeCharacter.WithEverything(Vector3.Zero, 0f));
                foreach (var property in typeof(Configuration).GetProperties().Where(p => p is { CanRead: true, CanWrite: true } && (p.Name.StartsWith("Cum", StringComparison.Ordinal) || p.Name.StartsWith("Squirt", StringComparison.Ordinal)
                             || p.Name.Contains("Sound", StringComparison.Ordinal) || p.Name.Contains("Volume", StringComparison.Ordinal) || p.Name.StartsWith("Intimate", StringComparison.Ordinal) || p.Name is "ClimaxBuildUp" or "ClimaxTimer" or "KeepOwnSize" or "RockWhenStill" or "HeldDrips")))
                    property.SetValue(real.Config, property.GetValue(saved));
                setup.Name = "Aria Vale";
                setup.Sanitize();
                real.Config.Setups!.RemoveAll(s => s.Name == "Aria Vale");
                real.Config.Setups.Add(setup);
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(real.Config);
                var looked = new MainWindow(real.Plugin);
                foreach (var (tab, topic) in TopicPlaces)
                {
                    ShowTopic(looked, tab, topic);
                    walk.Frames(looked, size, 5);
                    if (many == 0 && topic == Topic.Home)
                        walk.Screen.Save(Path.Combine(output, $"topic-own-{tab}.png".ToLowerInvariant()));
                }

                var after = Newtonsoft.Json.JsonConvert.SerializeObject(real.Config);
                Check($"a saved setup ({++many}) is the same after a look at every page", before == after);
            }

            Console.WriteLine($"topics: {many} saved setups looked at, passed so far {passed}");
        }

        // Body and Intimate as pages of the settings: no line there, so tooltips say why, and a search keeps whoever is edited.
        var shownBefore = config.MainShown;
        config.MainShown = new Dictionary<string, bool> { ["Body"] = false, ["Mine"] = false, ["Intimate"] = false };
        config.IntimateMode = true;
        var settings = new SettingsWindow(game.Plugin);
        var wide = new Vector2(820, 640);
        walk.Done();
        var second = new Walker(860, 700);
        settings.ShowTab(MainItem.Intimate);
        second.Frames(settings, wide, 8);
        List<string> TipsAt(string place)
        {
            // Over the whole page in small steps, for the places whose words start like this.
            var found = new List<string>();
            for (var y = 60f; y < 640f; y += 9f)
            {
                for (var x = 260f; x < 800f; x += 45f)
                {
                    second.Screen.MoveMouse(second.At + new Vector2(x, y));
                    Ui.TooltipSeen = [];
                    second.Frames(settings, wide, 1);
                    if (Ui.TooltipSeen.Exists(text => text.StartsWith(place, StringComparison.Ordinal)))
                        found.Add(string.Join(" + ", Ui.TooltipSeen));
                    Ui.TooltipSeen = null;
                    if (found.Count > 2)
                        return found;
                }
            }

            return found;
        }

        config.CumEnabled = false;
        var greyTips = TipsAt("Cum is off.");
        Check($"in the settings Clean up says why it is grey, and only that ({string.Join(" | ", greyTips.Distinct())})", greyTips.Count > 0 && greyTips.TrueForAll(tip => tip == "Cum is off."));
        config.CumEnabled = true;
        Search.PointAt(Search.All.First(entry => entry is { Place: "Intimate", Label: "Colour" }));
        second.Frames(settings, wide, 8);
        Search.Forget();
        var barTips = TipsAt(IntimatePanel.CumFromHelp);
        Check($"...and the bar of what cum comes from says what it is ({string.Join(" | ", barTips.Distinct())})", barTips.Count > 0 && barTips.TrueForAll(tip => tip == IntimatePanel.CumFromHelp));
        second.Screen.Save(Path.Combine(output, "topic-settings-cum.png"));
        config.CumEnabled = false;

        game.Plugin.EditingWho = "Brio Two";
        settings.GoTo(Search.All.First(entry => entry is { Place: "Body", Label: "Bulge" }));
        second.Frames(settings, wide, 16);
        Check($"a search in the settings keeps whoever is edited, and marks the row ({game.Plugin.EditingWho}, \"{MainWindow.WhoSeen}\")",
            game.Plugin.EditingWho == "Brio Two" && MainWindow.WhoSeen.Contains("Brio Two", StringComparison.Ordinal) && Search.Marked is { Row: true } mark && mark.Frame == second.Frame);
        settings.GoTo(Search.All.First(entry => entry is { Place: "Body", Label: "Keep penis size" }));
        second.Frames(settings, wide, 16);
        Check($"...and goes to the user's own for what only they have (\"{game.Plugin.EditingWho}\")", game.Plugin.EditingWho.Length == 0 && Search.Marked is { Row: true } own2 && own2.Frame == second.Frame);
        Search.Forget();
        second.Done();
        walk = new Walker(510, 700);
        config.MainShown = shownBefore;

        // A long reason on the card of intimate mode, in the smallest window: two lines, and the tiles stay where they are.
        var receiving = TouchScene(mine: setup => PlayRoles.Choose(setup, PlayRole.Receive), juno: setup => PlayRoles.Choose(setup, PlayRole.Receive));
        (receiving.Config.AdultContent, receiving.Config.IntimateMode) = (true, true);
        receiving.Play(10);
        var narrow = new MainWindow(receiving.Plugin);
        float TilesAt()
        {
            narrow.Show(MainWindow.Tab.Intimate);
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(narrow, new Vector2(430, 660), 6);
            Ui.TopicTilesSeen = [];
            walk.Frames(narrow, new Vector2(430, 660), 1);
            var y = Ui.TopicTilesSeen[0].At.Y;
            Ui.TopicTilesSeen = null;
            return y;
        }

        var withWhy = TilesAt();
        var said2 = IntimatePanel.StatusSeen;
        walk.Screen.Save(Path.Combine(output, "topic-why-narrow.png"));
        receiving.Config.IntimateMode = false;
        var without = TilesAt();
        Check(FormattableString.Invariant($"the longest reason in the smallest window moves nothing under it ({withWhy:0.#} and {without:0.#}, \"{said2}\")"), said2.StartsWith("You are both Receiver", StringComparison.Ordinal) && MathF.Abs(withWhy - without) < 0.6f);

        // Editing a companion: a button in sight, on its tile, on the large card and in the list on Companions.
        var with = CompanionGame(("Lina Faye", Following), ("Tali Moon", Staying), ("Companion Three", Away));
        var edit = new MainWindow(with.Plugin);
        foreach (var (tab, all) in new[] { (MainWindow.Tab.Overview, 2), (MainWindow.Tab.Companions, 3) })
        {
            edit.Show(tab);
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(edit, size, 8);
            MainWindow.EditsSeen = [];
            walk.Frames(edit, size, 1);
            var edits = MainWindow.EditsSeen.ToList();
            MainWindow.EditsSeen = null;
            walk.Screen.Save(Path.Combine(output, $"topic-edit-on-{tab}.png".ToLowerInvariant()));
            Check($"{tab}: every companion there has a button to edit it ({string.Join(", ", edits.Select(one => one.Name))})", edits.Select(one => one.Name).Distinct().Count() == all);
            foreach (var (name, at) in edits)
            {
                edit.Show(tab);
                walk.Frames(edit, size, 4);
                walk.Screen.Press(at);
                walk.Frames(edit, size, 2);
                walk.Screen.Release();
                walk.Frames(edit, size, 4);
                Check($"...a click on that of {name} opens Body on it (\"{MainWindow.WhoSeen}\", {MainTab(edit)})", MainTab(edit) == MainWindow.Tab.Body && MainWindow.WhoSeen.Contains(name, StringComparison.Ordinal) && with.Plugin.EditingWho == name);
            }
        }

        walk.Done();
        Console.WriteLine($"topics of Body and Intimate: {passed} passed, {failed} failed");
        return failed;
    }
}
