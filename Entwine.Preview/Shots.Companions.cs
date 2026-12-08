using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// The pictures of the Companions tab: nobody yet, one, three, the things a line can say, one's details with
/// everything chosen, the lists behind Look and behind Emote or pose, and the tab in a wide window.
/// </summary>
internal static partial class Shots
{
    private static readonly Vector2[] Widths = [new(470, 0), new(430, 0)];

    /// <summary> A user with these companions, the ones named as out standing in the scene beside them. </summary>
    private static FakeGame CompanionGame(params (string Name, CompanionView View)[] companions)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;

        // As most people have it: other characters are not set up by hand. Companions have their parts all the same.
        game.Config.DebugSetups = false;
        game.Config.AdultContent = false;

        var service = game.Companions;
        service.Pretend = new Dictionary<string, CompanionView>();
        service.Looks.Pretend(
            [new LookChoice(Guid.NewGuid(), "Beach day"), new LookChoice(Guid.NewGuid(), "Maid, long skirt"), new LookChoice(Guid.NewGuid(), "Summer dress"), new LookChoice(Guid.NewGuid(), "Winter coat")],
            [new LookChoice(Guid.NewGuid(), "Default"), new LookChoice(Guid.NewGuid(), "Rue body"), new LookChoice(Guid.NewGuid(), "Screenshots")],
            [new LookChoice(Guid.NewGuid(), "Taller"), new LookChoice(Guid.NewGuid(), "Soft")]);
        service.PretendEmotes(EmoteBook.Build(
        [
            Emote(5, "Bow", 694, "emote/bow"),
            Emote(6, "Cheer", 695, "emote/cheer"),
            Emote(11, "Dance", 700, "emote/dance"),
            Emote(112, "Hug", 3753, "emote/hug"),
            Emote(105, "Pet", 3177, "emote/stroke_top"),
            Emote(16, "Wave", 706, "emote/goodbye_st"),

            // The poses, as the game's sheet has them.
            Pose(50, 643, "emote/sit", 642), Pose(95, 3132, "emote/s_pose01_loop", 3131), Pose(96, 3134, "emote/s_pose02_loop", 3133),
            Pose(254, 8002, "emote/s_pose03_loop", 8001), Pose(255, 8004, "emote/s_pose04_loop", 8003),
            Pose(52, 654, "emote/jmn", 653), Pose(97, 3136, "emote/j_pose01_loop", 3135), Pose(98, 3138, "emote/j_pose02_loop", 3137), Pose(117, 3771, "emote/j_pose03_loop", 3770),
            Pose(88, 585, "emote/bed_liedown_loop", 584), Pose(100, 3142, "emote/l_pose01_loop", 3141), Pose(99, 3140, "emote/l_pose02_loop", 3139),
            Pose(91, 3124, "emote/pose01_loop", 3123), Pose(92, 3126, "emote/pose02_loop", 3125), Pose(107, 3182, "emote/pose03_loop", 3181),
            Pose(108, 3184, "emote/pose04_loop", 3183), Pose(218, 7405, "emote/pose05_loop", 7404), Pose(219, 7407, "emote/pose06_loop", 7406),
            Pose(51, 644, "event_base/event_base_chair_end", 0), Pose(53, 655, "event_base/event_base_ground_end", 0), Pose(89, 586, "emote/bed_liedown_end", 0),
        ]));

        if (companions.Length == 0)
            return game;

        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        var list = new List<CompanionConfig>();
        var beside = 0;
        foreach (var (name, view) in companions)
        {
            list.Add(new CompanionConfig { Name = name });
            game.Config.SetupFor(name);
            service.Pretend[name] = view;
            if (!view.Out || !view.Drawn)
                continue;

            // Out: in the scene with the parts made here, like anybody else.
            var body = game.Add(name, FakeCharacter.WithSockets(new Vector3(-0.60f - 0.5f * beside++, 0, 0), 0f), SetupSource.Debug);
            body.Member.FromCompanion = true;
        }

        game.Config.Companions = list;
        game.Assign();
        game.Play(240);
        return game;
    }

    private static EmoteEntry Emote(uint id, string name, ushort animation, string key)
        => new(id, name, true, 0, [new EmoteAnimation(animation, key, false)]);

    private static EmoteEntry Pose(uint id, ushort animation, string key, ushort start)
        => new(id, string.Empty, false, 0, [new EmoteAnimation(animation, key, true), new EmoteAnimation(start, start != 0 ? "start" : string.Empty, false)]);

    private static CompanionView Following => new(true, false, true, CompanionMode.Following, false, string.Empty);

    private static CompanionView Staying => new(true, false, true, CompanionMode.Staying, false, string.Empty);

    private static CompanionView Away => default;

    /// <summary> The main window on its Companions tab, with this companion picked, or the first. </summary>
    private static MainWindow CompanionsTab(FakeGame game, CompanionConfig? picked = null)
    {
        var window = new MainWindow(game.Plugin);
        window.Show(MainWindow.Tab.Companions);
        window.ShowCompanion(picked);
        return window;
    }

    private static void Companions()
    {
        // Nobody yet: what companions are, and the one button.
        var none = CompanionGame();
        foreach (var width in Widths)
            Shoot($"companions-none-{width.X:F0}", CompanionsTab(none), new Vector2(width.X, 440));

        // One, summoned and following: on one line in the list, and everything about it under that.
        var one = CompanionGame(("Lina Faye", Following));
        foreach (var width in Widths)
            Shoot($"companions-one-{width.X:F0}", CompanionsTab(one), new Vector2(width.X, 900));

        // Three: one following and the user's target, one told to stay, one not summoned.
        var three = CompanionGame(("Lina Faye", Following with { Targeted = true }), ("Tali Moon", Staying), ("Companion Three", Away));
        foreach (var width in Widths)
            Shoot($"companions-three-{width.X:F0}", CompanionsTab(three), new Vector2(width.X, 960));

        // The second of the three picked: the mark moves, and the details are its own.
        Shoot("companions-three-second", CompanionsTab(three, three.Config.Companions![1]), new Vector2(470, 960));

        // What a line can say: on its way back after a zone change, still being made, something to say, a look that
        // could not be put on with the way to try again, sitting, and standing in the user.
        var states = CompanionGame(
            ("Lina Faye", new CompanionView(false, true, false, CompanionMode.Following, false, string.Empty)),
            ("Tali Moon", new CompanionView(true, false, false, CompanionMode.Following, false, string.Empty)),
            ("Wilhelmina Featherstone", new CompanionView(false, false, false, CompanionMode.Staying, false, "4 companions can be out at once.")),
            ("Mira Sol", Following with { LookProblem = "Glamourer holds its look locked." }),
            ("Nym Tavi", Following with { Looping = true, Seated = true }),
            ("Brio Two", Staying with { Looping = true, StandingIn = true, LookProblem = "That design is gone from Glamourer. Pick another." }));
        foreach (var width in Widths)
            Shoot($"companions-states-{width.X:F0}", CompanionsTab(states, states.Config.Companions![3]), new Vector2(width.X, 1150));

        // One's details with a design, a collection and a profile of the user's own chosen, and everything it can do switched on.
        var details = CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));
        var lina = details.Config.Companions![0];
        (lina.Look, lina.Design, lina.DesignName) = (CompanionLook.Design, details.Companions.Looks.Designs[2].Id, details.Companions.Looks.Designs[2].Name);
        (lina.Collection, lina.CollectionId, lina.CollectionName) = (CompanionCollection.Chosen, details.Companions.Looks.Collections[1].Id, details.Companions.Looks.Collections[1].Name);
        lina.Mirrors = true;
        lina.StandsInMe = true;
        lina.LooksAtMe = CompanionGaze.Always;
        lina.Emote = 97;
        foreach (var width in Widths)
            Shoot($"companions-details-{width.X:F0}", CompanionsTab(details, lina), new Vector2(width.X, 930));

        // The same for one that is not out and still has everything as it starts: a copy of the user.
        foreach (var width in Widths)
            Shoot($"companions-details-new-{width.X:F0}", CompanionsTab(details, details.Config.Companions[1]), new Vector2(width.X, 930));

        // The list behind Look: the two ready-made choices, then the user's own designs.
        Shoot("companions-look-list", CompanionsTab(details, details.Config.Companions[1]), new Vector2(470, 900), 1f, LookCombo);

        // The list behind Emote or pose: the poses in their groups, then the emotes.
        Shoot("companions-emote-list", CompanionsTab(details, details.Config.Companions[1]), new Vector2(470, 1150), 1f, EmoteCombo);

        // A name that is none yet, as it is being typed.
        var naming = CompanionsTab(details, details.Config.Companions[1]);
        typeof(MainWindow).GetField("companionNamed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(naming, details.Config.Companions[1]);
        typeof(MainWindow).GetField("companionName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(naming, "Tali");
        Shoot("companions-name-problem", naming, new Vector2(430, 960));

        // With large text, at the narrowest window.
        Shoot("companions-details-big", CompanionsTab(details, lina), new Vector2(430, 930) * 1.5f, 1.5f);

        // In a wide window the details stand beside the list.
        Shoot("companions-wide", CompanionsTab(three), new Vector2(900, 640));

        // The Scene tab keeps its own card for a summoned companion, like anybody else in the scene.
        var scene = new MainWindow(three.Plugin);
        scene.Show(MainWindow.Tab.Scene);
        Shoot("companions-scene", scene, new Vector2(470, 660));

        // Its parts, on the Other characters page, which is there for companions also with setting up by hand off.
        var settings = new SettingsWindow(details.Plugin);
        SetPage(settings, SettingsWindow.Page.Others, "Lina Faye");
        Shoot("companions-parts", settings, new Vector2(800, 760));

        PairsCompanionShots();
        CompanionMoreShots();
    }

    /// <summary> A pair's companion as the Companions tab lists it. </summary>
    private static PairCompanionView PairsRow(string original, string owner, MirrorStatus status, string why = "", bool modded = false, bool drawn = true,
        CompanionMode mode = CompanionMode.Following, string? shown = null, bool seated = false)
        => new(new MirrorRow(MirrorPlan.KeyOf($"{owner}@73", original), $"{owner}@73", owner, original, status, why, modded), shown ?? original,
            status == MirrorStatus.Shown, drawn && status == MirrorStatus.Shown, mode, seated, false);

    /// <summary> The pairs' companions near the user, on the Companions tab, and the companion settings on the General page. </summary>
    private static void PairsCompanionShots()
    {
        var rows = new List<PairCompanionView>
        {
            PairsRow("Cleo Wren", "Juno Westlake", MirrorStatus.Shown, modded: true),
            PairsRow("Companion One", "Mira Sol", MirrorStatus.Shown, mode: CompanionMode.Staying, shown: "Companion Mira"),
            PairsRow("Zara Vale", "Mira Sol", MirrorStatus.Hidden, "you hid it"),
            PairsRow("Nym Tavi", "Mira Sol", MirrorStatus.NotShown, "you show at most 2 of your pairs' companions at once"),
        };

        // With companions of the user's own: the pairs' below the details.
        var game = CompanionGame(("Lina Faye", Following), ("Companion One", Away));
        game.Companions.PretendPairs = rows;
        foreach (var width in Widths)
            Shoot($"companions-pairs-{width.X:F0}", CompanionsTab(game), new Vector2(width.X, 1240));

        // Wide: the pairs' stand under the user's own list, beside the details.
        Shoot("companions-pairs-wide", CompanionsTab(game), new Vector2(900, 760));

        // Without any of the user's own: the pairs' under the button that makes the first.
        var none = CompanionGame();
        none.Companions.PretendPairs = rows.GetRange(0, 2);
        Shoot("companions-pairs-none-own", CompanionsTab(none), new Vector2(470, 620));

        // One appearing, one resting.
        game.Companions.PretendPairs = [PairsRow("Cleo Wren", "Juno Westlake", MirrorStatus.Shown, drawn: false), PairsRow("Companion One", "Mira Sol", MirrorStatus.Shown, seated: true)];
        Shoot("companions-pairs-states", CompanionsTab(game), new Vector2(470, 1240));

        // The companion settings on the General page: whether pairs see the user's, whether theirs show and how many
        // at once; then with both switched off, and with large text.
        var paired = Populated();
        paired.Config.PairingEnabled = true;
        paired.PairingTick(300);
        var settings = new SettingsWindow(paired.Plugin);
        SetPage(settings, SettingsWindow.Page.General, "Brio Two");
        Shoot("settings-general-companions", settings, new Vector2(800, 640));
        paired.Config.ShowPairsCompanions = false;
        paired.Config.ShowCompanionsToPairs = false;
        Shoot("settings-general-companions-off", settings, new Vector2(800, 640));
        paired.Config.ShowPairsCompanions = true;
        paired.Config.ShowCompanionsToPairs = true;
        Shoot("settings-general-companions-big", settings, new Vector2(800, 640) * 1.5f, 1.5f);
        paired.Pairing.Dispose();
    }

    // Where the drop-downs of the details are in a 470 px window with two companions listed, to open them for a picture.
    private static readonly Vector2 LookCombo = new(370, 420);
    private static readonly Vector2 EmoteCombo = new(330, 838);
}
