using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> What the second look at the Pairs page found: part of its click checks, ENTWINE_STATE=clicks-older, clicks-shorter, clicks-again and clicks-truer. </summary>
internal static partial class Shots
{
    /// <summary> Settings of 1.10.0, and what is kept of somebody who is removed in an odd moment. </summary>
    private static void PairsOlderClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.AutoAsk);
        var (pairing, config) = (evening.Pairing, evening.Config);

        // Until 1.10.0 nobody came off the list by being paired after a no.
        config.AutoPairSkip = [evening.Link("Mira Sol").Identity, PairCrypto.Identity("Ivo Marr", 56)];
        config.EveryoneSkip = [];
        config.KeptFor = null;
        config.Prepare();
        check($"settings of 1.10.0: whoever is a pair now is not kept away ({string.Join(", ", pairing.KeptAway.Select(one => one.Identity))})",
            pairing.KeptAway.Select(one => one.Identity).SequenceEqual([PairCrypto.Identity("Ivo Marr", 56)]) && config.EveryoneSkip.Count == 1);
        pairing.KeepAway(evening.Link("Mira Sol").Identity, KeptWhy.SentAway);
        config.Prepare();
        check("...and whoever has a reason beside them stays on it", pairing.IsKeptAway(evening.Link("Mira Sol").Identity));
        pairing.LetBack();

        // A pair of another character, and one removed while pairing is off: neither is known to the service then.
        var hand = new PairsHand(evening);
        void Removes(string name)
        {
            hand.Page.ShowPairList();
            hand.Rig.Frames(3);
            hand.Pick(name);
            hand.Press("bin");
            hand.Press("bin");
            hand.Rig.Frames(3);
        }

        var worlds = new[] { evening.Link("Wren Hollis").World, evening.Link("Cael Dorn").World };
        Removes("Wren Hollis");
        hand.Page.ShowPairList();
        hand.Press("switch");
        evening.Tick(() => !pairing.Running);
        Removes("Cael Dorn");
        var kept = pairing.KeptAway;
        check($"whoever is removed is kept with their world ({string.Join(", ", kept.Select(one => $"{one.Identity} \"{one.World}\" {one.Why}"))})",
            kept.Count == 2 && kept.All(one => one is { Why: KeptWhy.Removed, World.Length: > 0 }) && kept.Select(one => one.World).Order().SequenceEqual(worlds.Order()));

        // The settings file is in use just as somebody is removed.
        var tali = evening.Link("Tali Moon");
        var service = typeof(Plugin).GetProperty(nameof(Plugin.PluginInterface), BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!;
        var was = service.GetValue(null);
        service.SetValue(null, Stand.Make<Dalamud.Plugin.IDalamudPluginInterface>((method, _) => method.Name == "SavePluginConfig" ? throw new IOException("in use") : null));
        try
        {
            pairing.Remove(tali);
        }
        catch (Exception)
        {
            // The same as in the game: the window says it, and the next save writes it.
        }
        finally
        {
            service.SetValue(null, was);
        }

        check($"removed while the settings can't be written, they are gone all the same (pair {config.Links!.Contains(tali)}, kept away {pairing.IsKeptAway(tali.Identity)})", !config.Links!.Contains(tali) && pairing.IsKeptAway(tali.Identity));
        evening.Done();
    }

    /// <summary> A card that got shorter while it is scrolled to its end stands right at once. </summary>
    private static void PairsShorterClicks(Action<string, bool> check)
    {
        foreach (var (wide, size) in PairsWide)
        {
            var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
            var (window, page) = PairsWindow(evening.Game, tab: wide != 566);
            SettingsWindow.PairsNow = new();
            var rig = new PairRig(window, size);
            View(page, "See");
            Put(page, "showAddress", true);
            rig.Frames(10);
            rig.Wheel(-60f);
            rig.Wheel(-60f);
            rig.Frames(10);
            var before = rig.Scroll("pairsee");
            Put(page, "showAddress", false);
            rig.Frames(4);
            var soon = rig.Scroll("pairsee");
            rig.Frames(120);
            var late = rig.Scroll("pairsee");
            check($"{wide}: a card that gets shorter does not slide after it ({before.At:0}, {soon.At:0} after four frames, {late.At:0} at the end)", before.At > late.At + 20f && MathF.Abs(soon.At - late.At) < 1f);
            evening.Done();
        }
    }

    /// <summary> The page opened anew or from elsewhere shows everybody, and the search points at something. </summary>
    private static void PairsAgainClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var hand = new PairsHand(evening);
        var all = hand.Names.Length;
        hand.PressList("find");
        hand.Rig.Type("ana");
        var few = hand.Names.Length;
        Reopen(hand);
        var anew = hand.Names.Length;
        hand.PressList("find");
        hand.Rig.Type("ana");
        hand.Page.ShowPerson(evening.Link("Mira Sol").Mine, evening.Link("Mira Sol").Identity);
        hand.Rig.Frames(3);
        check($"what was typed to find a name goes when the page is opened anew, and when somebody is shown from elsewhere ({all}, {few}, {anew}, {hand.Names.Length})", few < all && anew == all && hand.Names.Length == all && hand.Card == "Somebody Mira Sol");

        foreach (var tab in new[] { false, true })
        {
            var one = new PairsHand(evening, tab);
            foreach (var label in new[] { "Your pairs", "Pause" })
            {
                one.Page.ShowPairList();
                Search.PointAt(Search.All.First(entry => entry.Place == "Pairs" && entry.Label == label));
                one.Rig.Frames(20);
                var (min, max, frame, row) = Search.Marked;
                check($"the search for \"{label}\" marks the title of the list ({(tab ? "tab" : "settings")}: {max.X - min.X:0} by {max.Y - min.Y:0})",
                    Dalamud.Bindings.ImGui.ImGui.GetFrameCount() - frame <= 1 && row && max.X - min.X > 80f && max.Y - min.Y > 12f);
                Search.Forget();
                one.Rig.Frames(2);
            }
        }

        evening.Done();
    }

    /// <summary> Sentences that were not so in some state. </summary>
    private static void PairsTruerClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (pairing, config) = (evening.Pairing, evening.Config);
        var hand = new PairsHand(evening);
        hand.Pick("Mira Sol");
        var help = typeof(SettingsWindow).GetMethod("PersonHelp", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(hand.Page, null) as string ?? string.Empty;
        check("behind the sign on a pair's card stands that a yes to their animations adds something", !help.Contains("only takes away", StringComparison.Ordinal) && help.Contains("Only a yes to somebody's animations adds something", StringComparison.Ordinal));

        config.AcceptPairRequests = false;
        hand.Rig.Click(hand.Now.At["cog"]);
        hand.Rig.Frames(3);
        var anyone = hand.Said();
        pairing.SetStage(PairStage.ByHand);
        hand.Rig.Frames(3);
        var asking = hand.Said();
        check("nobody may ask: synced people still do on the two higher steps, and it says so there", anyone.Contains("Only synced people can", StringComparison.Ordinal) && asking.Contains("Friends can't ask you now", StringComparison.Ordinal));
        config.AcceptPairRequests = true;
        evening.Done();

        // A synced question: whichever side the user is on, the no is called what it is.
        foreach (var name in new[] { "Ivy Dunn", "Nia Rowe", "Bo Quick" })
        {
            var asked = new PairsEvening(PairStage.AutoAsk);
            var them = asked.Synced(name);
            var other = new PairsHand(asked);
            other.Rig.Frames(3);
            check($"{name}, synced: the no is Keep away ({other.Card}, the user goes first: {AutoPairs.Asks(asked.Game.Identity, them.Identity)})", other.Now.At.ContainsKey("Keep away") && !other.Now.At.ContainsKey("Decline"));
            asked.Done();
        }
    }
}
