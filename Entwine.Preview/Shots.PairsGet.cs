using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> "What pairs get" under Developer tools, as the main window shows it at its usual width: from nobody near to a round for two. </summary>
internal static partial class Shots
{
    /// <summary> The page in the window it is narrowest in, Help and fixes as a tab of the main window, at the usual text size and at one and a half times that. </summary>
    private static void ShootPairsGet(string name, FakeGame game)
    {
        game.Front();
        game.Config.DeveloperTools = true;
        game.Config.MainShown = new Dictionary<string, bool>(game.Config.MainShown ?? []) { [MainItem.Tools.ToString()] = true };
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Tools);
        var size = new Vector2(470, 1500);
        RowsOf(main, size);
        var pages = typeof(MainWindow).GetField("pages", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        typeof(SettingsWindow).GetField("showPairsGet", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(pages, true);
        Shoot($"pairs-get-{name}", main, size);
        Shoot($"pairs-get-{name}-large", main, size * 1.5f, 1.5f);
    }
}
