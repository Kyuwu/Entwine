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
        Shoot("intimate-mine-wide", main, new Vector2(900, 660));

        (mine.Expression, mine.Excited) = ("bliss", true);
        ShowTopic(main, MainWindow.Tab.Body, Topic.Reactions);
        Shoot("body-reactions-set", main, new Vector2(470, 660));
        ShowTopic(main, MainWindow.Tab.Body, Topic.Face);
        Shoot("body-face-set", main, new Vector2(470, 660));
        (mine.Expression, mine.Excited) = (string.Empty, false);

        var sockets = mine.Sockets;
        mine.Sockets = [];
        ShowTopic(main, MainWindow.Tab.Body, Topic.Openings);
        Shoot("body-openings-none", main, new Vector2(470, 660));
        mine.Sockets = sockets;
        main.Show(MainWindow.Tab.Body);
        Shoot("body-home-wide", main, new Vector2(900, 660));

        var adjusting = typeof(PartsEditor).GetField("adjusting", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var settings = Editing(game.Plugin, "Brio Two");
        PagesOf(settings).Body.Open = Topic.Parts;
        adjusting.SetValue(typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(settings)!, game.Config.SetupFor("Brio Two").Sockets!.First());
        Shoot("body-socket-adjust", settings, new Vector2(470, 660));
        game.Plugin.EditingWho = string.Empty;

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
        (mine.Sway, mine.HeldFace, mine.HeldFaceStrength) = (false, string.Empty, 1f);
    }
}
