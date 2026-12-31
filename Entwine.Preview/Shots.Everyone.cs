using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Anyone near on the Pairs page: the question before it, who is met in the list, and its switch for adult content. </summary>
internal static partial class Shots
{
    private static void EveryoneShots(FakeGame game, SettingsWindow settings)
    {
        var (look, mark) = (Strangers.LookEvery, game.Config.Findable);
        Strangers.LookEvery = TimeSpan.FromMilliseconds(30);
        var config = game.Config;
        var size = new Vector2(800, 900);
        Vector2 StageAt(PairStage stage) => new Vector2(20, 20) + (Ui.StagesSeen[(int)stage - 1] - new Vector2(20, 20)) / Zoom;
        var now = SettingsWindow.PairsNow = new();
        string Met() => string.Join(", ", now.Rows.Where(row => row.Group == "Here" && !(config.Links ?? []).Exists(link => link.Name == row.Name)).Select(row => row.Sign.Length > 0 ? $"{row.Name} {row.Sign}" : row.Name));

        // An older server: it cannot be picked.
        game.Mailbox.KeepsBrief = false;
        game.Pairing.SetStage(PairStage.ByHand);
        game.PairingTick(100);
        View(settings, "How");
        Shoot("settings-everyone-old-mailbox", settings, size);
        Shoot("settings-everyone-old-mailbox", settings, size, 1f, StageAt(PairStage.Everyone));
        SettingsCheck($"Anyone near: with a server that can't do it, a click on it does nothing ({config.Stage})", config.Stage == PairStage.ByHand && !SettingsWindow.EveryoneSeen.Asks);

        game.Mailbox.KeepsBrief = true;
        Shoot("settings-everyone-ask", settings, size, 1f, StageAt(PairStage.Everyone));
        SettingsCheck($"Anyone near: the first click asks and turns nothing on ({config.Stage})", SettingsWindow.EveryoneSeen.Asks && config is { Stage: PairStage.ByHand, EveryoneKnown: false });
        Shoot("settings-everyone-not-now", settings, size, 1f, StageAt(PairStage.AutoAsk));
        SettingsCheck($"Anyone near: another step picked instead ends the question ({config.Stage})", !SettingsWindow.EveryoneSeen.Asks && config.Stage == PairStage.AutoAsk);
        typeof(SettingsWindow).GetMethod("TurnOnEveryone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(settings, [game.Pairing]);
        settings.ShowPairList();
        Shoot("settings-everyone-nobody", settings, size);
        SettingsCheck($"Anyone near: turned on, with nobody there the list has nobody new, and nothing is wrong (\"{now.Line}\", \"{Met()}\")", config is { Stage: PairStage.Everyone, EveryoneKnown: true, EveryoneAdult: false } && now is { Line: "With anyone near", Warns: false } && Met().Length == 0);

        // Five who are on it too, as their own plugins would leave their marks and setups there.
        config.EveryoneAdult = config.AdultContent;
        var people = new[] { ("Lena Fair", 40, 56u, "Lich", true), ("Oro Finch", 41, 42u, "Phoenix", false), ("Sana Wren", 42, FakeGame.HomeWorld, FakeGame.HomeWorldName, true), ("Bastian Overlongname", 43, 42u, "Phoenix", false), ("Ivy Marsh", 44, 56u, "Lich", false) };
        var setup = Entwine.Deform.CharacterSetup.CreateDefault("Lena Fair");
        setup.Sanitize();
        foreach (var (name, at, world, worldName, _) in people)
            game.Player(name, at, world, worldName);
        WaitFor(() =>
        {
            game.PairingTick();
            return game.Mailbox.Peek(MailKind.Meet, PairCrypto.Open(game.Identity)) is { Length: > 1 };
        });
        foreach (var (name, at, world, _, grown) in people)
        {
            var them = PairCrypto.Identity(name, world);
            var key = PairKey.Make()!;
            game.Mailbox.Plant(MailKind.Meet, PairCrypto.Open(them), [1, .. key.PublicKey]);
            var secret = PairCrypto.OpenSecret(key, game.Mailbox.Peek(MailKind.Meet, PairCrypto.Open(game.Identity))![1..], them, game.Identity, (ulong)(1000 + at), game.Pairing.Me()!.Value.GameObjectId);
            var address = PairCrypto.BoxAddress(secret, them);
            if (name != "Ivy Marsh")
                game.Mailbox.Plant(MailKind.Brief, address, PairCrypto.Seal(secret, them, address, new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), them, ShareCode.EncodeForPairs(setup), Grown: grown)));
        }

        WaitFor(() =>
        {
            game.PairingTick();
            return game.Pairing.LightsHere is { Count: 5 } all && all.Count(one => one.Grown) == 2;
        });
        config.EveryoneSkip = [PairCrypto.Identity("Rude Fellow", 42)];
        settings.ShowPairList();
        Shoot("settings-everyone-first", settings, size);
        SettingsCheck($"Anyone near: five are met, the two with 18+ on first ({Met()})", Met() == "Lena Fair 18+, Sana Wren 18+, Bastian Overlongname, Ivy Marsh, Oro Finch");
        settings.ShowPerson(string.Empty, PairCrypto.Identity("Ivy Marsh", 56));
        Shoot("settings-everyone-on-its-way", settings, size);
        SettingsCheck($"Anyone near: of one whose things are on their way still, it says what they get ({string.Join(", ", SettingsWindow.EveryoneSeen.Rows)})", SettingsWindow.EveryoneSeen.Rows is [("Ivy Marsh", "Here")] && now.Text.StartsWith("Paired until you part", StringComparison.Ordinal));
        View(settings, "How");
        Shoot("settings-everyone-how", settings, size);
        SettingsCheck("Anyone near: its switch for adult content is behind the cog", SettingsWindow.EveryoneSeen.Switch);
        SettingsCheck("Anyone near: none of them is among the pairs", !(config.Links ?? []).Exists(link => people.Any(one => one.Item1 == link.Name)));

        config.MainShown = new System.Collections.Generic.Dictionary<string, bool> { ["Pairs"] = true };
        var narrow = new MainWindow(game.Plugin);
        narrow.Show(MainWindow.Tab.Pairs);
        Shoot("main-everyone-narrow", narrow, new Vector2(430, 760));
        config.MainShown = null;

        config.AdultContent = false;
        game.PairingTick(300);
        Shoot("settings-everyone-everyday", settings, size);
        SettingsCheck($"Anyone near: with adult content off there is no switch for it, and nobody has a sign of it ({Met()})", !SettingsWindow.EveryoneSeen.Switch && !now.At.ContainsKey(SettingsWindow.EveryoneAdultTitle) && now.Rows.All(row => row.Sign != "18+") && Met().Split(", ").Length == 5);
        config.AdultContent = true;
        config.Paused = "in a duty";
        game.PairingTick(300);
        Shoot("settings-everyone-duty", settings, size);
        SettingsCheck($"Anyone near: in a duty the head says it waits (\"{now.Line}\")", now is { Line: "Meeting people waits while you're in a duty", Warns: false } && SettingsWindow.EveryoneSeen.Line == now.Line);
        config.Paused = string.Empty;

        foreach (var (name, _, _, _, _) in people)
            game.Players.RemoveAll(player => player.Name == name);
        (config.EveryoneSkip, config.EveryoneAdult, game.Mailbox.KeepsBrief, Strangers.LookEvery) = ([], false, false, look);
        game.Pairing.SetStage(PairStage.AutoAsk);
        settings.ShowPairList();
        SettingsWindow.PairsNow = null;
        game.PairingTick(300);
    }

    /// <summary> The same alone, on a page of its own. </summary>
    private static int EveryoneAlone()
    {
        var game = Populated();
        (game.Config.PairingEnabled, game.Mailbox.Online) = (true, 36);
        game.Player("Mira Sol", 12, 42, "Phoenix");
        game.Paired("Mira Sol", 42, "Phoenix");
        game.PairingTick(300);
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Pairs, "Aria Vale");
        Shoot("settings-everyone-before", settings, new Vector2(800, 580));
        EveryoneShots(game, settings);
        Console.WriteLine($"Anyone near on the Pairs page: {settingsPagesFailed} failed");
        return settingsPagesFailed;
    }
}
