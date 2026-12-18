using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> The Touch tab: the Touch card, and under it the intimate one. </summary>
    private static void Entering()
    {
        var game = Populated();
        var mine = game.Config.SetupFor("Aria Vale");

        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Intimate);
        Shoot("intimate-mine", main, new Vector2(470, 1500));
        Shoot("intimate-mine-430", main, new Vector2(430, 1500));
        Shoot("intimate-mine-wide", main, new Vector2(900, 1300));
        Shoot("intimate-mine-small", main, new Vector2(470, 660));

        wheelNext = (new Vector2(250, 500), -6f);
        Shoot("intimate-mine-scrolled", main, new Vector2(470, 660));
        wheelNext = (new Vector2(250, 500), -6f);
        hoverNext = new Vector2(132, 192);
        Shoot("intimate-mine-help", main, new Vector2(470, 660));

        (mine.Expression, mine.Excited) = ("bliss", true);
        foreach (var socket in mine.Sockets!)
            socket.Bulge = false;
        Shoot("intimate-mine-set", main, new Vector2(470, 1500));
        foreach (var socket in mine.Sockets!)
            socket.Bulge = true;
        (mine.Expression, mine.Excited) = (string.Empty, false);

        foreach (var plug in mine.Plugs!)
            plug.FreeBend = false;
        Shoot("intimate-mine-plug-off", main, new Vector2(470, 1500));
        foreach (var plug in mine.Plugs!)
            plug.FreeBend = true;
        var plugs = mine.Plugs;
        mine.Plugs = [];
        Shoot("intimate-mine-no-plug", main, new Vector2(470, 1500));
        mine.Plugs = plugs;

        var sockets = mine.Sockets;
        mine.Sockets = [];
        Shoot("intimate-mine-no-sockets", main, new Vector2(470, 1300));
        mine.Sockets = sockets;

        main.Show(MainWindow.Tab.Body);
        Shoot("intimate-mine-parts", main, new Vector2(470, 1100));
        Shoot("intimate-mine-parts-wide", main, new Vector2(900, 900));

        var adjusting = typeof(PartsEditor).GetField("adjusting", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var settings = Editing(game.Plugin, "Brio Two", MainWindow.Tab.Intimate);
        var others = typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(settings)!;
        adjusting.SetValue(others, null);
        Shoot("intimate-others", settings, new Vector2(470, 1500));

        settings.Show(MainWindow.Tab.Body);
        adjusting.SetValue(others, game.Config.SetupFor("Brio Two").Sockets!.First());
        Shoot("intimate-socket-adjust", settings, new Vector2(470, 1000));
        adjusting.SetValue(others, null);

        game.Config.AdultContent = false;
        main.Show(MainWindow.Tab.Touch);
        Shoot("intimate-adult-off", main, new Vector2(470, 1300));
        Shoot("intimate-adult-off-430", main, new Vector2(430, 1300));
        main.Show(MainWindow.Tab.Body);
        Shoot("intimate-adult-off-parts", main, new Vector2(470, 700));
        game.Config.AdultContent = true;

        (mine.Sway, mine.HeldFace, mine.HeldFaceStrength) = (true, "smile", 0.8f);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-jiggle-face", main, new Vector2(470, 1900));
        main.Show(MainWindow.Tab.Intimate);
        Shoot("intimate-face-strength", main, new Vector2(470, 1500));
        (mine.Sway, mine.HeldFace, mine.HeldFaceStrength) = (false, string.Empty, 1f);
    }
}
