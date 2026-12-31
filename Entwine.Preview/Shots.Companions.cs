using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The pictures of the Companions tab: nobody yet, one, three, the things a line can say. </summary>
internal static partial class Shots
{
    private static readonly Vector2[] Widths = [new(470, 0), new(430, 0)];

    /// <summary> A user with these companions, the ones named as out standing in the scene beside them. </summary>
    private static FakeGame CompanionGame(params (string Name, CompanionView View)[] companions)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;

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

    /// <summary> The main window on its Companions tab, with this companion's page open, or the list. </summary>
    private static MainWindow CompanionsTab(FakeGame game, CompanionConfig? picked = null)
    {
        var window = new MainWindow(game.Plugin);
        window.Show(MainWindow.Tab.Companions);
        window.ShowCompanion(picked);
        return window;
    }

    private static TopicPages WhoPages(MainWindow window) => (TopicPages)typeof(MainWindow).GetField("who", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;

    /// <summary> The same with the first floating friend's page open. </summary>
    private static MainWindow FriendsPage(FakeGame game)
    {
        var window = CompanionsTab(game);
        window.ShowFriend(0);
        return window;
    }

    private static void Companions()
    {
        var none = CompanionGame();
        foreach (var width in Widths)
            Shoot($"companions-none-{width.X:F0}", CompanionsTab(none), new Vector2(width.X, 440));

        // The floating friend's card: out, with everything unfolded, and when it cannot be shown.
        none.Orbiter.Pretend = new OrbiterView(true, true, string.Empty);
        Ui.AllMoreOpen = true;
        Shoot("companions-orbiter", FriendsPage(none), new Vector2(470, 900));
        Ui.AllMoreOpen = false;
        none.Orbiter.Pretend = new OrbiterView(true, false, OrbiterBody.NeedsPenumbra);
        Shoot("companions-orbiter-problem", FriendsPage(none), new Vector2(470, 700));

        // A model of the user's own, with adult content and intimate mode on: it may go into an opening in a round alone, and says so while no round is on.
        var (adult, intimate, orbiter) = (none.Config.AdultContent, none.Config.IntimateMode, none.Config.Orbiter);
        (none.Config.AdultContent, none.Config.IntimateMode) = (true, true);
        none.Config.Orbiter = new OrbiterConfig { Model = OwnModels.Id, OwnModel = @"C:\Models\toy.obj", Into = OrbiterPlace.Vagina };
        (none.Orbiter.Pretend, none.Orbiter.PretendGoesIn) = (new OrbiterView(true, true, string.Empty), true);
        Shoot("companions-orbiter-own", FriendsPage(none), new Vector2(470, 700));

        // All three out, the second shown: the first has one opening, somebody else another.
        none.Config.Orbiter = new OrbiterConfig { Model = "dildo", Into = OrbiterPlace.Vagina };
        none.Config.MoreOrbiters = [new OrbiterConfig { Model = "dildo", Into = OrbiterPlace.Anus }, new OrbiterConfig()];
        for (var i = 0; i < OrbiterGroup.Most; i++)
            none.Orbiters[i].Pretend = new OrbiterView(true, true, string.Empty);
        none.Orbiters.PretendTaken = [false, false, true];
        var second = CompanionsTab(none);
        second.ShowFriend(1);
        Shoot("companions-orbiter-three", second, new Vector2(470, 700));
        none.Orbiters.PretendTaken = null;

        // The same with everyday ones, two of them the user's own models: the picture in What's new is drawn on this one.
        none.Config.AdultContent = false;
        none.Config.Orbiter = new OrbiterConfig();
        none.Config.MoreOrbiters = [new OrbiterConfig { Model = OwnModels.Id, OwnModel = @"C:\Models\star.obj", Goes = OrbiterPlace.Hand }, new OrbiterConfig { Model = OwnModels.Id, OwnModel = @"C:\Models\moon.obj" }];
        second = CompanionsTab(none);
        second.ShowFriend(1);
        Shoot("companions-orbiter-three-everyday", second, new Vector2(470, 700));
        none.Config.AdultContent = true;
        (none.Orbiters[1].Pretend, none.Orbiters[2].Pretend, none.Config.MoreOrbiters) = (null, null, null);
        none.Config.Orbiter = new OrbiterConfig { Model = OwnModels.Id, OwnModel = @"C:\Models\toy.obj", Into = OrbiterPlace.Vagina };
        none.Config.AdultContent = false;
        Shoot("companions-orbiter-own-everyday", FriendsPage(none), new Vector2(470, 700));
        (none.Config.AdultContent, none.Config.IntimateMode, none.Config.Orbiter, none.Orbiter.PretendGoesIn) = (adult, intimate, orbiter, false);

        var one = CompanionGame(("Lina Faye", Following));
        foreach (var width in Widths)
            Shoot($"companions-one-{width.X:F0}", CompanionsTab(one), new Vector2(width.X, 900));

        var three = CompanionGame(("Lina Faye", Following with { Targeted = true }), ("Tali Moon", Staying), ("Companion Three", Away));
        foreach (var width in Widths)
            Shoot($"companions-three-{width.X:F0}", CompanionsTab(three), new Vector2(width.X, 960));

        Shoot("companions-three-second", CompanionsTab(three, three.Config.Companions![1]), new Vector2(470, 960));

        var states = CompanionGame(
            ("Lina Faye", new CompanionView(false, true, false, CompanionMode.Following, false, string.Empty)),
            ("Tali Moon", new CompanionView(true, false, false, CompanionMode.Following, false, string.Empty)),
            ("Wilhelmina Featherstone", new CompanionView(false, false, false, CompanionMode.Staying, false, "4 companions can be out at once.")),
            ("Mira Sol", Following with { LookProblem = "Glamourer holds its look locked." }),
            ("Nym Tavi", Following with { Looping = true, Seated = true }),
            ("Brio Two", Staying with { Looping = true, StandingIn = true, LookProblem = "That design is gone from Glamourer. Pick another." }));
        foreach (var width in Widths)
            Shoot($"companions-states-{width.X:F0}", CompanionsTab(states, states.Config.Companions![3]), new Vector2(width.X, 1150));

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

        foreach (var width in Widths)
            Shoot($"companions-details-new-{width.X:F0}", CompanionsTab(details, details.Config.Companions[1]), new Vector2(width.X, 930));

        Shoot("companions-look-list", CompanionsTab(details, details.Config.Companions[1]), new Vector2(470, 900), 1f, LookCombo);

        Shoot("companions-emote-list", CompanionsTab(details, details.Config.Companions[1]), new Vector2(470, 1150), 1f, EmoteCombo);

        var naming = CompanionsTab(details, details.Config.Companions[1]);
        typeof(MainWindow).GetField("companionNamed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(naming, details.Config.Companions[1]);
        typeof(MainWindow).GetField("companionName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(naming, "Tali");
        Shoot("companions-name-problem", naming, new Vector2(430, 960));

        Shoot("companions-details-big", CompanionsTab(details, lina), new Vector2(430, 930) * 1.5f, 1.5f);

        Shoot("companions-wide", CompanionsTab(three), new Vector2(900, 640));

        var scene = new MainWindow(three.Plugin);
        scene.Show(MainWindow.Tab.Overview);
        Shoot("companions-scene", scene, new Vector2(470, 660));

        Shoot("companions-parts", Editing(details.Plugin, "Lina Faye"), new Vector2(470, 760));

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

        var game = CompanionGame(("Lina Faye", Following), ("Companion One", Away));
        game.Companions.PretendPairs = rows;
        foreach (var width in Widths)
            Shoot($"companions-pairs-{width.X:F0}", CompanionsTab(game), new Vector2(width.X, 1240));

        Shoot("companions-pairs-wide", CompanionsTab(game), new Vector2(900, 760));

        var none = CompanionGame();
        none.Companions.PretendPairs = rows.GetRange(0, 2);
        Shoot("companions-pairs-none-own", CompanionsTab(none), new Vector2(470, 620));

        game.Companions.PretendPairs = [PairsRow("Cleo Wren", "Juno Westlake", MirrorStatus.Shown, drawn: false), PairsRow("Companion One", "Mira Sol", MirrorStatus.Shown, seated: true),
            PairsRow("Zara Vale", "Juno Westlake", MirrorStatus.Shown, modded: true) with { NoMods = "Your Penumbra has Juno Westlake set to \"None\". Take them out of its Individual Assignments." }];
        Shoot("companions-pairs-states", CompanionsTab(game), new Vector2(470, 1240));

        // The options for every companion: a page of their own, behind Options under the list.
        game.Companions.PretendPairs = rows;
        var options = CompanionsTab(game);
        WhoPages(options).Open = Topic.CompanionOptions;
        Shoot("companions-options", options, new Vector2(470, 660));
        Shoot("companions-options-big", options, new Vector2(470, 660) * 1.5f, 1.5f);
    }

    private static readonly Vector2 LookCombo = new(370, 420);
    private static readonly Vector2 EmoteCombo = new(330, 838);
}
