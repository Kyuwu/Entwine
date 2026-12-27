using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The stage Everyone on the Pairs page: the question before it, the list of who is near, and its switch for adult content. </summary>
internal static partial class Shots
{
    private static void EveryoneShots(FakeGame game, SettingsWindow settings)
    {
        var (look, mark) = (Strangers.LookEvery, game.Config.Findable);
        Strangers.LookEvery = TimeSpan.FromMilliseconds(30);
        var config = game.Config;
        var size = new Vector2(800, 900);
        Vector2 StageAt(int stage) => new Vector2(20, 20) + (Ui.StagesSeen[stage] - new Vector2(20, 20)) / Zoom;

        // An older mailbox: it cannot be picked.
        game.Pairing.SetStage(PairStage.ByHand);
        Shoot("settings-everyone-old-mailbox", settings, size);
        Shoot("settings-everyone-old-mailbox", settings, size, 1f, StageAt(3));
        SettingsCheck($"Everyone: with a mailbox that can't do it, a click on it does nothing ({config.Stage})", config.Stage == PairStage.ByHand && !SettingsWindow.EveryoneSeen.Asks);

        game.Mailbox.KeepsBrief = true;
        Shoot("settings-everyone-ask", settings, size, 1f, StageAt(3));
        SettingsCheck($"Everyone: the first click asks and turns nothing on ({config.Stage})", SettingsWindow.EveryoneSeen.Asks && config is { Stage: PairStage.ByHand, EveryoneKnown: false });
        Shoot("settings-everyone-not-now", settings, size, 1f, StageAt(2));
        SettingsCheck($"Everyone: another stage picked instead ends the question ({config.Stage})", !SettingsWindow.EveryoneSeen.Asks && config.Stage == PairStage.AutoAsk);
        typeof(SettingsWindow).GetMethod("TurnOnEveryone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(settings, [game.Pairing]);
        Shoot("settings-everyone-nobody", settings, size);
        SettingsCheck($"Everyone: turned on, with nobody there it says so (\"{SettingsWindow.EveryoneSeen.Line}\")", config is { Stage: PairStage.Everyone, EveryoneKnown: true, EveryoneAdult: false } && SettingsWindow.EveryoneSeen.Line.StartsWith("Nobody near you", StringComparison.Ordinal));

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
        Shoot("settings-everyone-first", settings, size);
        System.Threading.Thread.Sleep(450);
        Shoot("settings-everyone-list", settings, size);
        SettingsCheck($"Everyone: five near, two of them 18+, one whose setup is on its way ({string.Join(", ", SettingsWindow.EveryoneSeen.Rows.Select(row => $"{row.Name} {row.Pill}"))})",
            SettingsWindow.EveryoneSeen.Rows.Count == 5 && SettingsWindow.EveryoneSeen.Rows.Count(row => row.Pill == "18+") == 2 && SettingsWindow.EveryoneSeen.Rows.Contains(("Ivy Marsh", "Nearby")) && SettingsWindow.EveryoneSeen.Switch);
        SettingsCheck("Everyone: none of them is among the pairs", !(config.Links ?? []).Exists(link => people.Any(one => one.Item1 == link.Name)));

        config.MainShown = new System.Collections.Generic.Dictionary<string, bool> { ["Pairs"] = true };
        var narrow = new MainWindow(game.Plugin);
        narrow.Show(MainWindow.Tab.Pairs);
        Shoot("main-everyone-narrow", narrow, new Vector2(430, 760));
        System.Threading.Thread.Sleep(450);
        Shoot("main-everyone-narrow", narrow, new Vector2(430, 760));
        config.MainShown = null;

        config.AdultContent = false;
        game.PairingTick(300);
        Shoot("settings-everyone-everyday", settings, size);
        SettingsCheck($"Everyone: with adult content off there is no switch for it and nobody is 18+ ({string.Join(", ", SettingsWindow.EveryoneSeen.Rows.Select(row => row.Pill))})",
            !SettingsWindow.EveryoneSeen.Switch && SettingsWindow.EveryoneSeen.Rows.Count == 5 && SettingsWindow.EveryoneSeen.Rows.All(row => row.Pill != "18+"));
        config.AdultContent = true;
        config.Paused = "in a duty";
        game.PairingTick(300);
        Shoot("settings-everyone-duty", settings, size);
        SettingsCheck($"Everyone: in a duty it says it waits (\"{SettingsWindow.EveryoneSeen.Line}\")", SettingsWindow.EveryoneSeen.Line == "Waits while you're in a duty.");
        config.Paused = string.Empty;

        foreach (var (name, _, _, _, _) in people)
            game.Players.RemoveAll(player => player.Name == name);
        (config.EveryoneSkip, config.EveryoneAdult, game.Mailbox.KeepsBrief, Strangers.LookEvery) = ([], false, false, look);
        game.Pairing.SetStage(PairStage.AutoAsk);
        game.PairingTick(300);
    }
}
