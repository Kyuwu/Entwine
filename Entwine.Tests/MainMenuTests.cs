using System.Collections.Generic;
using System.Linq;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary> The main window's tabs: which show, in which order, after the user's own choices. </summary>
internal static class MainMenuTests
{
    public static void Run(T t)
    {
        var usual = new[] { MainItem.Scene, MainItem.Companions, MainItem.Mine, MainItem.Touch, MainItem.Intimate };
        t.Check("main menu: nothing chosen shows the five usual tabs, in the usual order", MainMenu.Shown(null, null, adult: true).SequenceEqual(usual));
        t.Check("main menu: without adult content there is no Intimate tab", MainMenu.Shown(null, null, adult: false).SequenceEqual(usual[..4]));
        t.Check("main menu: the pages of the settings are off until switched on", MainMenu.All.Count(entry => entry.OnByDefault) == 5);

        var chosen = new Dictionary<string, bool> { ["Companions"] = false, ["Pairs"] = true, ["Toys"] = true };
        var shown = MainMenu.Shown(null, chosen, adult: false);
        t.Check("main menu: a tab switched off goes, a page switched on comes, Toys still needs adult content",
            !shown.Contains(MainItem.Companions) && shown.Contains(MainItem.Pairs) && !shown.Contains(MainItem.Toys));

        var moved = MainMenu.Moved(null, MainItem.Touch, -1);
        t.Check("main menu: moving Touch up puts it before My character", MainMenu.Order(moved).IndexOf(MainItem.Touch) == 2 && MainMenu.Order(moved).IndexOf(MainItem.Mine) == 3);
        t.Check("main menu: moving the first one up leaves the order as it was", MainMenu.Moved(null, MainItem.Scene, -1).SequenceEqual(MainMenu.Order(null).Select(i => i.ToString())));

        var odd = new List<string> { "Touch", "Nonsense", "Touch", "Scene" };
        var order = MainMenu.Order(odd);
        t.Check("main menu: a saved order with unknown or doubled names still has every tab once", order.Count == MainMenu.All.Length && order.Distinct().Count() == order.Count && order[0] == MainItem.Touch && order[1] == MainItem.Scene);

        var allOff = MainMenu.All.ToDictionary(entry => entry.Item.ToString(), _ => false);
        t.Check("main menu: with everything off the Scene tab still shows", MainMenu.Shown(null, allOff, adult: true).SequenceEqual([MainItem.Scene]));

        var onlyScene = new Dictionary<string, bool> { ["Companions"] = false, ["Mine"] = false, ["Touch"] = false, ["Intimate"] = false };
        t.Check("main menu: the last tab shown cannot be switched off",
            !MainMenu.CanSwitchOff(null, onlyScene, adult: true, MainItem.Scene) && MainMenu.CanSwitchOff(null, null, adult: true, MainItem.Scene));
        t.Check("main menu: Intimate left alone without adult content does not count as shown",
            !MainMenu.CanSwitchOff(null, new Dictionary<string, bool> { ["Companions"] = false, ["Mine"] = false, ["Touch"] = false }, adult: false, MainItem.Scene));
    }
}
