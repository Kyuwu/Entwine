using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> A socket's switches for opening, bulging and jiggling, and the body's own "Reacts to being entered". </summary>
    private static void Entering()
    {
        var game = Populated();
        var adjusting = typeof(PartsEditor).GetField("adjusting", BindingFlags.NonPublic | BindingFlags.Instance)!;

        // Another character's front socket, unfolded.
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Others, "Brio Two");
        var others = typeof(SettingsWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(settings)!;
        var brio = game.Config.SetupFor("Brio Two");
        var front = brio.Sockets!.First();
        adjusting.SetValue(others, front);
        Shoot("entering-socket-adjust", settings, new Vector2(800, 1000));

        // What the sign by "Jiggle at the base" says.
        hoverNext = new Vector2(456, 593);
        Shoot("entering-socket-help", settings, new Vector2(800, 1000));

        // With its bulge switched off, the size goes.
        front.Bulge = false;
        Shoot("entering-socket-no-bulge", settings, new Vector2(800, 1000));
        front.Bulge = true;

        // The mouth: the jaw opens by itself, and the throat bulges.
        PartTemplates.Set(brio, PartTemplates.Mouth, true);
        game.Play(10);
        adjusting.SetValue(others, brio.Sockets!.First(s => s.Template == PartTemplates.Mouth));
        Shoot("entering-mouth-adjust", settings, new Vector2(800, 1000));
        adjusting.SetValue(others, null);

        // The user's own: whether the body reacts, and how much, at the foot of the parts.
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Mine);
        Shoot("entering-mine-reacts", main, new Vector2(470, 1100));
        hoverNext = new Vector2(190, 587);
        Shoot("entering-mine-reacts-help", main, new Vector2(470, 1100));
        game.Config.SetupFor("Aria Vale").Reacts = false;
        Shoot("entering-mine-reacts-off", main, new Vector2(470, 1100));
        game.Config.SetupFor("Aria Vale").Reacts = true;
    }
}
