namespace Entwine.Windows;

/// <summary> The settings' search: a box above the list of pages; what it finds is listed where the page is, and a click goes there and marks it. </summary>
internal sealed partial class SettingsWindow
{
    /// <summary> The search; the main window has one of its own. </summary>
    private readonly Finder finder;

    /// <summary> Goes to something that was found: opens its tab or page in the window it lives in, and points at it there. </summary>
    internal void GoTo(SearchEntry entry)
    {
        Search.PointAt(entry);
        if (Search.ItemOf(entry.Place) is not { } item)
        {
            (page, tabOpen, finder.Shown) = (Page.About, null, false);
            return;
        }

        // In the main window the list stays here, for the next one to look at.
        var who = MainWindow.KeptFor(plugin, entry);
        if (!IsTab(item) || !plugin.ShowInMain(item))
        {
            ShowTab(item);
            finder.Shown = false;
        }

        plugin.EditingWho = who;
    }
}
