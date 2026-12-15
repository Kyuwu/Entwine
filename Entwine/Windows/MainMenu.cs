using System;
using System.Collections.Generic;

namespace Entwine.Windows;

/// <summary> An item the main window can show in its row of tabs. </summary>
public enum MainItem
{
    Scene,
    Companions,
    Mine,
    Touch,
    Intimate,
    Pairs,
    Sharing,
    Toys,
    Keys,
    Tools,
    General,
}

/// <summary> Which items the main window shows, in which order: the user's own choice, over the defaults. </summary>
internal static class MainMenu
{
    /// <summary> Every item in its default order, with its name, what it holds, and whether it is shown when the user has not chosen. </summary>
    public static readonly (MainItem Item, string Label, string Lead, bool OnByDefault)[] All =
    [
        (MainItem.Scene, "Scene", "Who is in the scene and what is linked.", true),
        (MainItem.Companions, "Companions", "Your companions.", true),
        (MainItem.Mine, "My character", "Your parts, or a companion's.", true),
        (MainItem.Touch, "Touch", "How hands touch and where they may.", true),
        (MainItem.Intimate, "Intimate", "Intimate mode and what a body does.", true),
        (MainItem.Pairs, "Pairs", "The Pairs page of the settings.", false),
        (MainItem.Sharing, "Sharing", "The Sharing page of the settings.", false),
        (MainItem.Toys, "Toys", "The Toys page of the settings.", false),
        (MainItem.Keys, "Keys", "The Keys page of the settings.", false),
        (MainItem.Tools, "Tools", "The Tools page of the settings.", false),
        (MainItem.General, "General", "The General page of the settings.", false),
    ];

    public static string Label(MainItem item) => All[(int)item].Label;

    /// <summary> Items that need adult content, and are left out without it. </summary>
    public static bool NeedsAdult(MainItem item) => item is MainItem.Intimate or MainItem.Toys;

    /// <summary> Every item in the user's order: the saved order first, then any item it does not name, in the default order. </summary>
    public static List<MainItem> Order(IReadOnlyList<string>? saved)
    {
        var order = new List<MainItem>(All.Length);
        foreach (var name in saved ?? [])
        {
            if (Enum.TryParse<MainItem>(name, out var item) && Enum.IsDefined(item) && !order.Contains(item))
                order.Add(item);
        }

        foreach (var entry in All)
        {
            if (!order.Contains(entry.Item))
                order.Add(entry.Item);
        }

        return order;
    }

    /// <summary> Whether the user has an item on: their choice, or the default when they made none. </summary>
    public static bool IsOn(IReadOnlyDictionary<string, bool>? chosen, MainItem item)
        => chosen != null && chosen.TryGetValue(item.ToString(), out var on) ? on : All[(int)item].OnByDefault;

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
            shown.Add(MainItem.Scene);
        return shown;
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
