using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The pictures of the Companions card on the Scene tab: nobody yet, one, three, and one's settings folded open. </summary>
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

    private static CompanionView Following => new(true, false, true, CompanionMode.Following, false, string.Empty);

    private static CompanionView Staying => new(true, false, true, CompanionMode.Staying, false, string.Empty);

    private static CompanionView Away => default;

    private static void Companions()
    {
        // Nobody yet: the card is one line, under the empty scene.
        var none = CompanionGame();
        foreach (var width in Widths)
            Shoot($"companions-none-{width.X:F0}", new MainWindow(none.Plugin), new Vector2(width.X, 440));

        // One, summoned and following: it is in the scene above, and on one line in the card.
        var one = CompanionGame(("Lina Faye", Following));
        foreach (var width in Widths)
            Shoot($"companions-one-{width.X:F0}", new MainWindow(one.Plugin), new Vector2(width.X, 520));

        // Three: one following, one told to stay, one not summoned.
        var three = CompanionGame(("Lina Faye", Following), ("Tali Moon", Staying), ("Companion Three", Away));
        foreach (var width in Widths)
            Shoot($"companions-three-{width.X:F0}", new MainWindow(three.Plugin), new Vector2(width.X, 660));

        // On its way back after a zone change, one that the game is still making, and one with something to say.
        var states = CompanionGame(
            ("Lina Faye", new CompanionView(false, true, false, CompanionMode.Following, false, string.Empty)),
            ("Tali Moon", new CompanionView(true, false, false, CompanionMode.Following, false, string.Empty)),
            ("Wilhelmina Featherstone", new CompanionView(false, false, false, CompanionMode.Staying, false, "4 companions can be out at once.")));
        foreach (var width in Widths)
            Shoot($"companions-states-{width.X:F0}", new MainWindow(states.Plugin), new Vector2(width.X, 440));

        // One's settings folded open, with a design, a collection and a profile of the user's own chosen.
        var details = CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));
        var lina = details.Config.Companions![0];
        (lina.Look, lina.Design, lina.DesignName) = (CompanionLook.Design, details.Companions.Looks.Designs[2].Id, details.Companions.Looks.Designs[2].Name);
        (lina.Collection, lina.CollectionId, lina.CollectionName) = (CompanionCollection.Chosen, details.Companions.Looks.Collections[1].Id, details.Companions.Looks.Collections[1].Name);
        lina.Mirrors = true;
        lina.Emote = 16;
        foreach (var width in Widths)
        {
            var window = new MainWindow(details.Plugin);
            window.ShowCompanion(lina);
            Shoot($"companions-details-{width.X:F0}", window, new Vector2(width.X, 1000));
        }

        // The same for one that is not out and still has everything as it starts: a copy of the user.
        foreach (var width in Widths)
        {
            var window = new MainWindow(details.Plugin);
            window.ShowCompanion(details.Config.Companions[1]);
            Shoot($"companions-details-new-{width.X:F0}", window, new Vector2(width.X, 1000));
        }

        // The list behind Look: the two ready-made choices, then the user's own designs.
        var listed = new MainWindow(details.Plugin);
        listed.ShowCompanion(details.Config.Companions[1]);
        Shoot("companions-look-list", listed, new Vector2(470, 1000), 1f, new Vector2(370, 603));

        // A name that is none yet, as it is being typed.
        var naming = new MainWindow(details.Plugin);
        naming.ShowCompanion(details.Config.Companions[1]);
        typeof(MainWindow).GetField("companionNamed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(naming, details.Config.Companions[1]);
        typeof(MainWindow).GetField("companionName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(naming, "Tali");
        Shoot("companions-name-problem", naming, new Vector2(430, 1000));

        // With large text, at the narrowest window.
        var big = new MainWindow(details.Plugin);
        big.ShowCompanion(lina);
        Shoot("companions-details-big", big, new Vector2(430, 1000) * 1.5f, 1.5f);

        // Its parts, on the Other characters page, which is there for companions also with setting up by hand off.
        var settings = new SettingsWindow(details.Plugin);
        SetPage(settings, SettingsWindow.Page.Others, "Lina Faye");
        Shoot("companions-parts", settings, new Vector2(800, 760));
    }
}
