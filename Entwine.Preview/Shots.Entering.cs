using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary>
    /// The Touch tab: the Touch card, and under it the intimate one: the reactions, the face, trembling, whether the
    /// plug bends against bodies, and what the sockets do by themselves, all at once. My character with only the
    /// parts. Another character's card in the settings. And with adult content off, the Touch tab without the
    /// intimate card.
    /// </summary>
    private static void Entering()
    {
        var game = Populated();
        var mine = game.Config.SetupFor("Aria Vale");

        // The user's own, as it comes: reactions on, no face, not excited.
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("intimate-mine", main, new Vector2(470, 1500));
        Shoot("intimate-mine-430", main, new Vector2(430, 1500));
        Shoot("intimate-mine-wide", main, new Vector2(900, 1300));
        Shoot("intimate-mine-small", main, new Vector2(470, 660));

        // Scrolled down to it, and what the sign by its title says.
        wheelNext = (new Vector2(250, 500), -6f);
        Shoot("intimate-mine-scrolled", main, new Vector2(470, 660));
        wheelNext = (new Vector2(250, 500), -6f);
        hoverNext = new Vector2(132, 192);
        Shoot("intimate-mine-help", main, new Vector2(470, 660));

        // A face chosen, excited, and bulging switched off: its size goes.
        (mine.Expression, mine.Excited) = ("bliss", true);
        foreach (var socket in mine.Sockets!)
            socket.Bulge = false;
        Shoot("intimate-mine-set", main, new Vector2(470, 1500));
        foreach (var socket in mine.Sockets!)
            socket.Bulge = true;
        (mine.Expression, mine.Excited) = (string.Empty, false);

        // The plug's switch off: the row says so. Without a ready-made plug the plug's rows are not there at all.
        foreach (var plug in mine.Plugs!)
            plug.FreeBend = false;
        Shoot("intimate-mine-plug-off", main, new Vector2(470, 1500));
        foreach (var plug in mine.Plugs!)
            plug.FreeBend = true;
        var plugs = mine.Plugs;
        mine.Plugs = [];
        Shoot("intimate-mine-no-plug", main, new Vector2(470, 1500));
        mine.Plugs = plugs;

        // No socket switched on: the socket rows make way for a line on where to switch one on.
        var sockets = mine.Sockets;
        mine.Sockets = [];
        Shoot("intimate-mine-no-sockets", main, new Vector2(470, 1300));
        mine.Sockets = sockets;

        // My character is the parts only: no reactions at their foot, no Touch card under them.
        main.Show(MainWindow.Tab.Mine);
        Shoot("intimate-mine-parts", main, new Vector2(470, 1100));
        Shoot("intimate-mine-parts-wide", main, new Vector2(900, 900));

        // Another character's, in the settings: the same card under Touch.
        var adjusting = typeof(PartsEditor).GetField("adjusting", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Others, "Brio Two");
        var others = typeof(SettingsWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(settings)!;
        adjusting.SetValue(others, null);
        Shoot("intimate-others", settings, new Vector2(800, 1500));

        // A socket's own panel: how far it widens stays there, the switches do not.
        adjusting.SetValue(others, game.Config.SetupFor("Brio Two").Sockets!.First());
        Shoot("intimate-socket-adjust", settings, new Vector2(800, 1000));
        adjusting.SetValue(others, null);

        // Adult content off: the Touch tab has the Touch card only, and My character only hands.
        game.Config.AdultContent = false;
        main.Show(MainWindow.Tab.Touch);
        Shoot("intimate-adult-off", main, new Vector2(470, 1300));
        Shoot("intimate-adult-off-430", main, new Vector2(430, 1300));
        main.Show(MainWindow.Tab.Mine);
        Shoot("intimate-adult-off-parts", main, new Vector2(470, 700));
        game.Config.AdultContent = true;
    }
}
