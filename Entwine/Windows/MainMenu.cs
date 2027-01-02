using System;
using System.Collections.Generic;

namespace Entwine.Windows;

/// <summary> An item the main window can show in its row of tabs. Saved by name; <see cref="MainMenu.Parse"/> also reads the names they had before. </summary>
public enum MainItem
{
    Overview,
    Touch,
    Body,
    Intimate,
    Animations,
    Companions,
    Dialogs,
    Pairs,
    Toys,
    Keys,
    Tools,
    General,
    Recording,
}

/// <summary> Which items the main window shows, in which order: the user's own choice, over the defaults. </summary>
internal static class MainMenu
{
    /// <summary> Every item in its default order, with its name, what it holds, and whether it is shown when the user has not chosen. </summary>
    public static readonly (MainItem Item, string Label, string Lead, bool OnByDefault)[] All =
    [
        (MainItem.Overview, "Overview", "Who is here and what you do together.", true),
        (MainItem.Touch, "Touch", "Hands, hugs, and where others may touch you.", true),
        (MainItem.Body, "Body", "What you do, your parts, how they open and react, jiggle and face.", true),
        (MainItem.Intimate, "Intimate", "Intimate mode, cum, sounds, the pace, the menu, and moodles at moments.", true),
        (MainItem.Animations, "Animations", "Animations from your mods, with one click.", true),
        (MainItem.Companions, "Companions", "Characters of your own, summoned beside you.", true),
        (MainItem.Dialogs, "Dialogs", "Dialogues of your own in the game's talk boxes.", false),
        (MainItem.Pairs, "Pairs", "Pair with friends; who you are paired with.", true),
        (MainItem.Toys, "Toys", "Toys through Intiface Central.", false),
        (MainItem.Keys, "Keys", "Every key Entwine uses.", false),
        (MainItem.Tools, "Help and fixes", "Save a scene, the event log, developer tools.", false),
        (MainItem.General, "General", "Adult content, who joins in, and the guide.", false),
        (MainItem.Recording, "Recording", "Films animations through OBS Studio.", false),
    ];

    /// <summary> Names saved before the tabs were renamed, and the tab each became. </summary>
    private static readonly (string Old, MainItem Item)[] OldNames = [("Scene", MainItem.Overview), ("Mine", MainItem.Body)];

    /// <summary> Tabs that came later, and the one each belongs behind in an order saved without it. </summary>
    private static readonly (MainItem Item, MainItem After)[] Newer = [(MainItem.Animations, MainItem.Intimate), (MainItem.Dialogs, MainItem.Companions), (MainItem.Recording, MainItem.Toys)];

    public static string Label(MainItem item) => All[(int)item].Label;

    /// <summary> Items that need adult content, and are left out without it. </summary>
    public static bool NeedsAdult(MainItem item) => item is MainItem.Intimate or MainItem.Toys;

    /// <summary> The item a saved name stands for: its own name, or the name it had before. </summary>
    public static bool Parse(string? name, out MainItem item)
    {
        foreach (var (old, renamed) in OldNames)
        {
            if (string.Equals(name, old, StringComparison.Ordinal))
            {
                item = renamed;
                return true;
            }
        }

        return Enum.TryParse(name, out item) && Enum.IsDefined(item) && !int.TryParse(name, out _);
    }

    /// <summary> Every item in the user's order: the saved order first, then any item it does not name, in the default order. A tab that came later goes behind its neighbour instead, wherever the user has that one. </summary>
    public static List<MainItem> Order(IReadOnlyList<string>? saved)
    {
        var order = new List<MainItem>(All.Length);
        foreach (var name in saved ?? [])
        {
            if (Parse(name, out var item) && !order.Contains(item))
                order.Add(item);
        }

        foreach (var entry in All)
        {
            if (!order.Contains(entry.Item))
                order.Add(entry.Item);
        }

        foreach (var (item, after) in Newer)
        {
            if (Names(saved, item) || !Names(saved, after))
                continue;

            order.Remove(item);
            order.Insert(order.IndexOf(after) + 1, item);
        }

        return order;
    }

    private static bool Names(IReadOnlyList<string>? saved, MainItem item)
    {
        foreach (var name in saved ?? [])
        {
            if (Parse(name, out var named) && named == item)
                return true;
        }

        return false;
    }

    /// <summary> Whether the user has an item on: their choice (under its name now, or the one it had before), or the default when they made none. </summary>
    public static bool IsOn(IReadOnlyDictionary<string, bool>? chosen, MainItem item)
    {
        if (chosen == null)
            return All[(int)item].OnByDefault;
        if (chosen.TryGetValue(item.ToString(), out var on))
            return on;
        foreach (var (old, renamed) in OldNames)
        {
            if (renamed == item && chosen.TryGetValue(old, out on))
                return on;
        }

        return All[(int)item].OnByDefault;
    }

    /// <summary> The user's choices with one item switched: saved under its name now, the one it had before let go. </summary>
    public static Dictionary<string, bool> Switched(IReadOnlyDictionary<string, bool>? chosen, MainItem item, bool on)
    {
        var made = new Dictionary<string, bool>(chosen ?? new Dictionary<string, bool>()) { [item.ToString()] = on };
        foreach (var (old, renamed) in OldNames)
        {
            if (renamed == item)
                made.Remove(old);
        }

        return made;
    }

    /// <summary> The items the row of tabs shows, in order; never empty. </summary>
    public static List<MainItem> Shown(IReadOnlyList<string>? saved, IReadOnlyDictionary<string, bool>? chosen, bool adult)
    {
        var shown = new List<MainItem>();
        foreach (var item in Order(saved))
        {
            if (IsOn(chosen, item) && (adult || !NeedsAdult(item)))
                shown.Add(item);
        }

        if (shown.Count == 0)
            shown.Add(MainItem.Overview);
        return shown;
    }

    /// <summary> The order of the settings' list: its own pages first, then the main window's own tabs. </summary>
    public static readonly MainItem[] SettingsOrder =
    [
        MainItem.General, MainItem.Pairs, MainItem.Keys, MainItem.Dialogs, MainItem.Toys, MainItem.Recording, MainItem.Tools,
        MainItem.Overview, MainItem.Touch, MainItem.Body, MainItem.Intimate, MainItem.Animations, MainItem.Companions,
    ];

    /// <summary> Whether an item is a tab of the main window right now. </summary>
    public static bool IsTab(IReadOnlyList<string>? saved, IReadOnlyDictionary<string, bool>? chosen, bool adult, MainItem item)
        => Shown(saved, chosen, adult).Contains(item);

    /// <summary> The items the settings list as pages: every one that is not a tab of the main window, so each is in one place. </summary>
    public static List<MainItem> InSettings(IReadOnlyList<string>? saved, IReadOnlyDictionary<string, bool>? chosen, bool adult)
    {
        var tabs = Shown(saved, chosen, adult);
        var pages = new List<MainItem>(SettingsOrder.Length);
        foreach (var item in SettingsOrder)
        {
            if (!tabs.Contains(item) && (adult || !NeedsAdult(item)))
                pages.Add(item);
        }

        return pages;
    }

    /// <summary> The order with one item moved up (-1) or down (+1); as it was at either end. </summary>
    public static List<string> Moved(IReadOnlyList<string>? saved, MainItem item, int by)
    {
        var order = Order(saved);
        var at = order.IndexOf(item);
        var to = Math.Clamp(at + by, 0, order.Count - 1);
        if (at >= 0 && to != at)
        {
            order.RemoveAt(at);
            order.Insert(to, item);
        }

        return order.ConvertAll(entry => entry.ToString());
    }

    /// <summary> How many items would be shown with this one switched off; the last one shown cannot go. </summary>
    public static bool CanSwitchOff(IReadOnlyList<string>? saved, IReadOnlyDictionary<string, bool>? chosen, bool adult, MainItem item)
    {
        var count = 0;
        foreach (var other in Order(saved))
        {
            if (other != item && IsOn(chosen, other) && (adult || !NeedsAdult(other)))
                count++;
        }

        return count > 0;
    }
}
