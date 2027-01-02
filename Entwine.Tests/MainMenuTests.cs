using System.Collections.Generic;
using System.Linq;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary> The main window's tabs: which show, in which order, after the user's own choices, and what becomes of the names they had before. </summary>
internal static class MainMenuTests
{
    public static void Run(T t)
    {
        var usual = new[] { MainItem.Overview, MainItem.Touch, MainItem.Body, MainItem.Intimate, MainItem.Animations, MainItem.Companions, MainItem.Pairs };
        t.Check("main menu: nothing chosen shows the seven usual tabs, in the usual order: Overview, Touch, Body, Intimate, Animations, Companions, Pairs", MainMenu.Shown(null, null, adult: true).SequenceEqual(usual));
        t.Check("main menu: without adult content there is no Intimate tab", MainMenu.Shown(null, null, adult: false).SequenceEqual(usual.Where(item => item != MainItem.Intimate)));
        t.Check("main menu: the other pages of the settings are off until switched on", MainMenu.All.Count(entry => entry.OnByDefault) == 7);
        t.Check("main menu: the first tab is called Overview, and Body is Body", MainMenu.Label(MainItem.Overview) == "Overview" && MainMenu.Label(MainItem.Body) == "Body");

        var chosen = new Dictionary<string, bool> { ["Companions"] = false, ["Pairs"] = true, ["Toys"] = true };
        var shown = MainMenu.Shown(null, chosen, adult: false);
        t.Check("main menu: a tab switched off goes, a page switched on comes, Toys still needs adult content",
            !shown.Contains(MainItem.Companions) && shown.Contains(MainItem.Pairs) && !shown.Contains(MainItem.Toys));

        var moved = MainMenu.Moved(null, MainItem.Body, -1);
        t.Check("main menu: moving Body up puts it before Touch", MainMenu.Order(moved).IndexOf(MainItem.Body) == 1 && MainMenu.Order(moved).IndexOf(MainItem.Touch) == 2);
        t.Check("main menu: moving the first one up leaves the order as it was", MainMenu.Moved(null, MainItem.Overview, -1).SequenceEqual(MainMenu.Order(null).Select(i => i.ToString())));

        var odd = new List<string> { "Touch", "Nonsense", "Touch", "Overview", "3" };
        var order = MainMenu.Order(odd);
        t.Check("main menu: a saved order with unknown, doubled or numbered names still has every tab once", order.Count == MainMenu.All.Length && order.Distinct().Count() == order.Count && order[0] == MainItem.Touch && order[1] == MainItem.Overview
            && order.IndexOf(MainItem.Animations) == order.IndexOf(MainItem.Intimate) + 1);

        // Saved before the tabs were renamed: Scene is Overview now, Mine is Body, and every tab is still there.
        var before = new List<string> { "Scene", "Companions", "Mine", "Touch", "Intimate", "Pairs", "Toys", "Keys", "Tools", "General" };
        var kept = MainMenu.Order(before);
        t.Check($"main menu: an order saved before keeps its order under the new names ({string.Join(", ", kept)})",
            kept.SequenceEqual([MainItem.Overview, MainItem.Companions, MainItem.Dialogs, MainItem.Body, MainItem.Touch, MainItem.Intimate, MainItem.Animations, MainItem.Pairs, MainItem.Toys, MainItem.Recording, MainItem.Keys, MainItem.Tools, MainItem.General]));
        var oldOff = new Dictionary<string, bool> { ["Scene"] = false, ["Mine"] = true, ["Pairs"] = true };
        t.Check("main menu: tabs switched on or off before, under their old names, stay so",
            !MainMenu.IsOn(oldOff, MainItem.Overview) && MainMenu.IsOn(oldOff, MainItem.Body) && MainMenu.IsOn(oldOff, MainItem.Pairs)
            && MainMenu.Shown(before, oldOff, adult: true).SequenceEqual([MainItem.Companions, MainItem.Body, MainItem.Touch, MainItem.Intimate, MainItem.Animations, MainItem.Pairs]));
        var nobodyLost = MainMenu.Shown(before, null, adult: true);
        t.Check("main menu: nobody loses a tab: an old order with nothing switched shows the same ones, and Animations and Pairs", nobodyLost.Count == 7 && usual.All(nobodyLost.Contains));
        var switched = MainMenu.Switched(oldOff, MainItem.Overview, true);
        t.Check("main menu: switching a tab saves it under its new name and lets the old one go",
            switched.TryGetValue("Overview", out var on) && on && !switched.ContainsKey("Scene") && switched["Mine"] && MainMenu.IsOn(switched, MainItem.Overview));
        t.Check("main menu: moving a tab saves the order under the new names",
            MainMenu.Moved(before, MainItem.Touch, -1) is var saved && !saved.Contains("Scene") && !saved.Contains("Mine") && saved.Contains("Overview") && saved.Contains("Body"));

        // Animations came later: behind Intimate wherever that is, and from then on where the user puts it.
        var last = new List<string> { "Intimate", "General", "Overview", "Companions", "Touch", "Body", "Pairs", "Toys", "Keys", "Tools" };
        t.Check($"main menu: a tab that came later goes behind its neighbour in a saved order, and nothing else moves ({string.Join(", ", MainMenu.Order(last))})",
            MainMenu.Order(last)[1] == MainItem.Animations && MainMenu.Order(last)[5] == MainItem.Dialogs && MainMenu.Order(last).Where(item => item is not (MainItem.Animations or MainItem.Dialogs or MainItem.Recording)).Select(item => item.ToString()).SequenceEqual(last));
        var put = MainMenu.Moved(MainMenu.Moved(last, MainItem.Animations, 1), MainItem.Animations, 1);
        t.Check("main menu: moved by the user it stays where they put it", MainMenu.Order(put).IndexOf(MainItem.Animations) == 3 && put[3] == "Animations");
        t.Check("main menu: Animations needs no adult content, and every tab has its place in the settings' list",
            !MainMenu.NeedsAdult(MainItem.Animations) && MainMenu.SettingsOrder.Order().SequenceEqual(MainMenu.All.Select(entry => entry.Item).Order())
            && MainMenu.All.Select(entry => (int)entry.Item).SequenceEqual(Enumerable.Range(0, MainMenu.All.Length)));

        var allOff = MainMenu.All.ToDictionary(entry => entry.Item.ToString(), _ => false);
        t.Check("main menu: with everything off the Overview tab still shows", MainMenu.Shown(null, allOff, adult: true).SequenceEqual([MainItem.Overview]));

        var onlyOverview = new Dictionary<string, bool> { ["Companions"] = false, ["Body"] = false, ["Touch"] = false, ["Intimate"] = false, ["Animations"] = false, ["Pairs"] = false };
        t.Check("main menu: the last tab shown cannot be switched off",
            !MainMenu.CanSwitchOff(null, onlyOverview, adult: true, MainItem.Overview) && MainMenu.CanSwitchOff(null, null, adult: true, MainItem.Overview));
        t.Check("main menu: Intimate left alone without adult content does not count as shown",
            !MainMenu.CanSwitchOff(null, new Dictionary<string, bool> { ["Companions"] = false, ["Body"] = false, ["Touch"] = false, ["Animations"] = false, ["Pairs"] = false }, adult: false, MainItem.Overview));
    }
}
