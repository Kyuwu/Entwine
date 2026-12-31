using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> What a body holds, in the whole plugin: counted from a real round, kept or gone as it should, and the button and list on Overview. </summary>
internal static partial class Shots
{
    private static int HeldInside()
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
            Console.WriteLine($"FAIL  held: {name}");
        }

        HeldRound(Check);
        HeldWindow(Check);
        failed += PairingChecks.RunHeldIn();
        Console.WriteLine($"held: {passed} passed, {failed} failed");
        return failed;
    }

    private static void HeldTell(CumService cum, string what, params object[] with) => typeof(CumService).GetMethod(what, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(cum, with);

    /// <summary> The user in a companion of theirs: a whole climax is a load, and it is kept or gone by what happens after. </summary>
    private static void HeldRound(Action<string, bool> check)
    {
        using var scene = new PlayedScene();
        var (game, config, cum) = (scene.Game, scene.Game.Config, scene.Game.Plugin.Cum);
        (config.AdultContent, config.IntimateMode, config.CumEnabled, game.StepsCum) = (true, true, true, true);
        scene.Brio.Member.FromCompanion = true;
        scene.Each = scene.Service.Tick;
        scene.Until(() => scene.State.Active, 5f);
        scene.Run(0.5f);
        var key = CumService.KeyOf("Brio Two");
        HeldNow[] All() => [cum.Held.Of(key, 0), cum.Held.Of(key, 1)];
        float Loads() => All().Sum(static now => now.Loads);
        scene.Service.View.Climax?.Invoke();
        scene.Until(() => scene.State.Now.Phase == IntimatePhase.After, 40f);
        scene.Run(1f);
        check($"a climax inside a companion is one load, held while the user is in ({string.Join(" | ", All())})", MathF.Abs(Loads() - 1f) < 0.02f && All().Any(static now => now.Is == HeldIs.Held));

        // The made-up game knows no fight and ends one with its next frame: the cum alone is stepped through it.
        void Rest(string why, float seconds)
        {
            config.Paused = why;
            for (var f = 0; f < seconds * 60f; f++)
                cum.Step(1f / 60f, game.Deformer.Scene);
        }

        Rest("in combat", 5f);
        check($"in a fight it does not run ({cum.On}, {config.Paused})", !cum.On && config.Paused.Length > 0);
        scene.Run(0.5f);
        check($"a fight takes nothing of it ({Loads():F2})", MathF.Abs(Loads() - 1f) < 0.02f);
        HeldTell(cum, "OnZone", 1u);
        scene.Run(0.5f);
        check($"nor does another zone ({Loads():F2})", MathF.Abs(Loads() - 1f) < 0.02f);

        scene.Away();
        scene.Run(3f);
        check($"with the user away it drips ({string.Join(" | ", All())})", All().Any(static now => now.Is == HeldIs.Drips) && Loads() is > 0.5f and < 0.62f);

        // Somebody who takes no part comes near: nothing goes on.
        scene.Cleo.Member.Runtime.NoAdult = true;
        scene.Cleo.Character.Place(new Vector3(0.6f, 0f, 1.5f), 270f, 1f);
        scene.Run(0.5f);
        var stood = Loads();
        scene.Run(5f);
        check($"with a body near that takes no part it waits ({string.Join(" | ", All())})", All().Any(static now => now.Is == HeldIs.Waits) && Loads() == stood);
        scene.Cleo.Character.Place(new Vector3(-6f, 0f, 0.4f), 90f, 1f);
        scene.Run(3f);
        check("and goes on once that one is gone", All().Any(static now => now.Is == HeldIs.Drips) && Loads() < stood);

        HeldTell(cum, "OnLogout", 0, 0);
        scene.Run(0.1f);
        check("logged out, all of it is gone", Loads() == 0f);
        cum.Held.Add(key, 0, 1f, 1f, 1, 5);
        scene.Run(0.1f);
        var before = Loads();
        Rest("in a duty", 0.1f);
        var during = Loads();
        config.CumEnabled = false;
        Rest("in a duty", 0.1f);
        check("cum switched off in the middle of a duty, it is gone as well", before > 0f && during == before && Loads() == 0f);
    }

    /// <summary> The user's own line at both widths, the list it opens, the switches in it and Push out. </summary>
    private static void HeldWindow(Action<string, bool> check)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        (game.Config.Enabled, game.Config.HandsEnabled, game.Config.AdultContent, game.Config.CumEnabled) = (true, true, true, false);
        PlayRoles.Choose(game.Config.SetupFor("Aria Vale"), PlayRole.Receive);
        game.Seat(game.Add("Aria Vale", FakeCharacter.WithSockets(Vector3.Zero, 0f), SetupSource.Mine), 0, 1);
        game.StepsCum = true;
        void Pass(int frames)
        {
            for (var f = 0; f < frames; f++)
                game.Frame();
        }

        Pass(30);
        var (cum, key) = (game.Plugin.Cum, CumService.KeyOf("Aria Vale"));
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Overview);
        string[] Labels(MainWindow.OverviewSeen seen) => [.. seen.Chips.Select(static chip => chip.Label)];
        MainWindow.OverviewSeen Look(ToolsRig rig)
        {
            rig.Frames(2);
            var seen = MainWindow.OverviewSeenNow = new MainWindow.OverviewSeen();
            rig.Frames(1);
            MainWindow.OverviewSeenNow = null;
            return seen;
        }

        using (var rig = MomentRig(main, new Vector2(470, 660)))
            check($"with cum off there is no such button ({string.Join(", ", Labels(Look(rig)))})", Labels(Look(rig)).Length == 3);
        game.Config.CumEnabled = true;
        Pass(5);
        check($"both openings are known ({cum.OwnOpen(0)}, {cum.OwnOpen(1)})", cum.OwnOpen(0) && cum.OwnOpen(1));

        void Fill(int opening, int climaxes)
        {
            for (var c = 0; c < climaxes; c++)
            {
                for (var p = 0; p < Climax.Pulses; p++)
                    cum.Held.Add(key, opening, Climax.PulseStrengths[p], 1f, p + 1, 5);
            }
        }

        foreach (var width in new[] { 430f, 470f, 620f })
        {
            cum.Held.ForgetAll();
            Pass(5);
            using var rig = MomentRig(main, new Vector2(width, 660));
            var empty = Look(rig);
            cum.Plug(on: true);
            Pass(5);
            Fill(0, 2);
            Fill(1, 1);
            Pass(90);
            var full = Look(rig);
            var (was, now) = (empty.Chips.Select(static chip => chip.At).ToArray(), full.Chips.Select(static chip => chip.At).ToArray());
            check($"{width} wide: nothing moves as it fills ({string.Join(" ", was.Select(static at => at.X))} and {string.Join(" ", now.Select(static at => at.X))}), and the button has the number ({string.Join(", ", Labels(full))})",
                was.SequenceEqual(now) && empty.RoleAt == full.RoleAt && Labels(empty).SequenceEqual(["Hands", "Hug", "Kiss", width > 600f ? "Plug" : ""]) && Labels(full).SequenceEqual(["Hands", "Hug", "Kiss", width > 600f ? "Plug 3" : "3"]));
            check($"{width} wide: it does not run into what the user does ({full.OwnGap:F1} px between), and the card says it (\"{full.Now.Line}\")",
                full.OwnGap >= 0f && full.Now.Line == "You hold 3 loads." && empty.Now.Line == "Nobody else is near.");
        }

        // The least there is: the narrowest window, so low that it scrolls, and no role picked yet; also with larger text.
        var setup = game.Config.SetupFor("Aria Vale");
        foreach (var scale in new[] { 1f, 1.5f })
        {
            var role = setup.Role;
            setup.Role = PlayRole.Unset;
            using (var rig = MomentRig(main, new Vector2(430, 340), scale))
            {
                var least = Look(rig);
                check($"at the least size and {scale}x text, with \"{least.Role}\", it still fits ({least.OwnGap:F1} px between)", least.OwnGap >= 0f && least.Chips.Count == 4);
            }

            setup.Role = role;
        }

        // Drawn anew: the line stays as it was, and a plug that was asked for meanwhile is in.
        using (var rig = MomentRig(main, new Vector2(430, 660)))
        {
            var before = Look(rig);
            cum.Plug(on: false);
            Pass(2);
            game.Bodies[0].Member.Present = false;
            Pass(5);
            var gone = Look(rig);
            var said = cum.Plug(on: true);
            Pass(5);
            game.Bodies[0].Member.Present = true;
            Pass(5);
            check($"drawn anew: nothing on the line moves ({gone.Chips.Count} buttons), and a plug asked for meanwhile (\"{said}\") is in", gone.Chips.Select(static c => c.At).SequenceEqual(before.Chips.Select(static c => c.At)) && cum.OwnNow(0).Plug && cum.OwnNow(1).Plug);
        }

        // A fight: it stands still here, and pairs are told so once.
        cum.Plug(0, false);
        Pass(120);
        cum.HeldFor(ref lastHeld, out _);
        var seenVersion = lastHeld;
        var ran = cum.HeldFor(ref seenVersion, out _).Vagina.Is;
        game.Config.Paused = "in combat";
        void Rest(int frames)
        {
            for (var f = 0; f < frames; f++)
                cum.Step(1f / 60f, game.Deformer.Scene);
        }

        Rest(5);
        var stands = cum.HeldFor(ref seenVersion, out var news);
        Rest(600);
        var still = cum.HeldFor(ref seenVersion, out var again);
        check($"in a fight pairs hear once that it waits ({ran}, {stands.Vagina.Is}, {news}, {again}), and it stays as much", ran == HeldIs.Drips && stands.Vagina.Is == HeldIs.Waits && stands.Anus.Is == HeldIs.Held && news && !again && still == stands);
        game.Config.Paused = string.Empty;
        cum.Plug(0, true);
        Pass(5);

        // Switched off while it holds something: nothing of it anywhere, and nothing gets stuck.
        var socket = setup.Sockets!.First(static s => s.Template == PartTemplates.Vagina);
        socket.Enabled = false;
        Pass(5);
        using (var rig = MomentRig(main, new Vector2(620, 660)))
            check($"an opening switched off counts for nothing ({string.Join(", ", Labels(Look(rig)))})", !cum.OwnOpen(0) && cum.OwnOpen(1) && Labels(Look(rig))[^1] == "Plug 1" && cum.HeldFor(ref seenVersion, out _).Vagina == default);
        cum.Held.Push(key);
        Pass(60 * 6);
        check($"and Push out leaves it alone and is not stuck by it ({cum.MayPushHeld(out var stuck)}, \"{stuck}\")", stuck == "Nothing to push out.");
        socket.Enabled = true;
        Pass(5);
        cum.Held.ForgetAll();
        Pass(2);
        cum.Plug(on: true);
        Pass(5);
        Fill(0, 2);
        Fill(1, 1);
        Pass(90);

        using (var rig = MomentRig(main, new Vector2(470, 660)))
        {
            var chip = Look(rig).Chips[^1];
            rig.Click(chip.At);
            var open = Look(rig);
            check($"a click opens the list ({string.Join("; ", open.HeldRows)})", open.HeldRows is [{ Name: "Vagina", Words: "2 loads, held", Plug: true }, { Name: "Anus", Words: "1 load, held", Plug: true }] && open.PushMay);

            rig.Click(open.HeldRows[1].At);
            Pass(10);
            open = Look(rig);
            check($"its switch takes one plug out and leaves the other ({string.Join("; ", open.HeldRows)})", open.HeldRows is [{ Plug: true, Words: "2 loads, held" }, { Plug: false, Words: "1 load, about 1 min left" }]);

            // A pair near who holds something is in it too, under the button.
            var lina = CharacterSetup.CreateDefault("Lina Faye");
            (lina.Adult, lina.Cum) = (true, new CumShare());
            lina.Sanitize();
            var body = game.Add("Lina Faye", FakeCharacter.WithSockets(new Vector3(2.5f, 0f, 1f), 180f), SetupSource.Pair, lina);
            game.Received(body, 100, lina);
            game.Seat(body, 7, 1007);
            Pass(5);
            cum.HearHeld(7, 1007, new HeldSaid(new HeldPart(HeldIs.Held, 2f, true, 0f, 0f), default, 1), 100);
            Pass(5);
            var pushAt = open.PushAt;
            open = Look(rig);
            check($"what a pair says they hold is there as well ({string.Join("; ", open.HeldOthers)}), and moves nothing", open.HeldOthers is [{ Name: "Lina", Words: "2 loads, held" }] && open.PushAt == pushAt);
            HeldPicture(rig, "held-list");

            rig.Click(open.PushAt);
            Pass(30);
            open = Look(rig);
            check($"Push out lets out both, with the plug ({string.Join("; ", open.HeldRows)}; \"{open.PushWhy}\")", open.HeldRows.All(static row => row is { Plug: false } && row.Words.EndsWith("pushing out", StringComparison.Ordinal)) && open is { PushMay: false, PushWhy: "Already pushing out." });
            Pass(60 * 11);
            open = Look(rig);
            check($"then it is empty ({string.Join("; ", open.HeldRows)}; \"{open.PushWhy}\")", open.HeldRows.All(static row => row.Words == "empty") && open.PushWhy == "Nothing to push out." && cum.PushOut() == "Nothing to push out.");
        }

        // The key and the command, and words for when it cannot.
        check($"the command puts both in and out ({cum.Plug()}, {cum.Plug()}, {cum.Plug(0)}, {cum.Plug()})", !cum.OwnNow(0).Plug);
        Pass(5);
        check("and goes by the last one", !cum.OwnNow(0).Plug && !cum.OwnNow(1).Plug);
        game.Command("plug anus");
        Pass(5);
        check("/entwine plug anus puts in that one alone", !cum.OwnNow(0).Plug && cum.OwnNow(1).Plug);
        var cleo = game.Add("Cleo Wren", FakeCharacter.WithSockets(new Vector3(0.6f, 0f, 0f), 270f), SetupSource.Debug);
        cleo.Member.Runtime.NoAdult = true;
        game.Seat(cleo, 9, 1009);
        Pass(10);
        check($"with a body near that takes no part it does nothing and says so (\"{cum.Plug()}\")", cum.Plug() == CumService.KeptOutWords && cum.OwnNow(1) == default);
    }

    private static int lastHeld;

    /// <summary> The window as it stands, with its list open. </summary>
    private static void HeldPicture(ToolsRig rig, string name) => rig.Screen.Save(System.IO.Path.Combine(output, name + ".png"));
}
