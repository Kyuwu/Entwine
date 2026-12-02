using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The pictures the preview takes: every tab and page, in the states people will actually see. </summary>
internal static class Shots
{
    private sealed class FontPop : IDisposable
    {
        public static readonly FontPop Instance = new();

        public void Dispose() => ImGui.PopFont();
    }

    private static string output = string.Empty;
    private static string fonts = string.Empty;

    public static int Run(string outputFolder, string dalamud, string fontFolder)
    {
        output = outputFolder;
        fonts = fontFolder;

        // The main window.
        var game = Populated();
        var main = new MainWindow(game.Plugin);
        Shoot("main-scene", main, new Vector2(470, 660));

        // The menu behind "Add character".
        Shoot("main-add-menu", main, new Vector2(470, 660), 1f, new Vector2(92, 193));

        main.Show(MainWindow.Tab.Mine);
        Shoot("main-mine", main, new Vector2(470, 760));

        var mineParts = (PartsEditor)typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        var adjusting = typeof(PartsEditor).GetField("adjusting", BindingFlags.NonPublic | BindingFlags.Instance)!;
        adjusting.SetValue(mineParts, game.Config.SetupFor("Aria Vale").Hands!.First(hand => hand.Name == "Right hand"));
        Shoot("main-mine-adjust", main, new Vector2(470, 860));

        adjusting.SetValue(mineParts, null);

        // The same window at the size people with a large screen set.
        main.Show(MainWindow.Tab.Scene);
        Shoot("main-scene-large", main, new Vector2(470, 660) * 1.5f, 1.5f);

        // The settings window, on the same scene.
        var settings = new SettingsWindow(game.Plugin);
        foreach (var page in Enum.GetValues<SettingsWindow.Page>())
        {
            SetPage(settings, page, "Brio Two");
            Shoot($"settings-{page.ToString().ToLowerInvariant()}", settings, new Vector2(800, page == SettingsWindow.Page.Others ? 760 : 580));
        }

        // Every tool folded open, and every setting of a character.
        SetPage(settings, SettingsWindow.Page.Tools, "Brio Two");
        foreach (var fold in new[] { "showTestMotion", "showPairTest", "showMeasure", "showDiagnostics" })
            typeof(SettingsWindow).GetField(fold, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, fold != "showTestMotion");
        Shoot("settings-tools-open", settings, new Vector2(800, 1040));

        SetPage(settings, SettingsWindow.Page.Others, "Brio Two");
        var otherParts = typeof(SettingsWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(settings)!;
        typeof(PartsEditor).GetField("showEverySetting", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(otherParts, true);
        Shoot("settings-others-every", settings, new Vector2(800, 1040));
        Shoot("settings-large", settings, new Vector2(800, 760) * 1.5f, 1.5f);

        // Every part unfolded, from the last one up so the ones above stay where they are.
        Shoot("settings-others-every-open", settings, new Vector2(800, 2700), 1f,
            new Vector2(400, 953), new Vector2(400, 919), new Vector2(400, 885), new Vector2(400, 851), new Vector2(400, 817),
            // ...and then the bones that react inside the two sockets, again the lower one first.
            new Vector2(330, 1728), new Vector2(330, 1435));
        typeof(PartsEditor).GetField("showEverySetting", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(otherParts, false);

        // Picking a bone on the body: the banner that explains what to click.
        game.Plugin.Picker.Start(game.Bodies[0].Member, PickKind.Chain,
            "click the first bone of the chain. The bones below it join by themselves; shift-click another bone to end the chain there.", _ => { });
        main.Show(MainWindow.Tab.Mine);
        Shoot("main-picking", main, new Vector2(470, 660));
        game.Plugin.Picker.Cancel();

        // The main window as somebody sees it the first time, and switched off.
        var fresh = new FakeGame();
        fresh.LogIn("Aria Vale");
        var first = new MainWindow(fresh.Plugin);
        Shoot("main-empty", first, new Vector2(470, 520));

        var off = Populated();
        off.Config.Enabled = false;
        off.Play(60);
        Shoot("main-off", new MainWindow(off.Plugin), new Vector2(470, 620));

        return 0;
    }

    private static void SetPage(SettingsWindow settings, SettingsWindow.Page page, string character)
    {
        typeof(SettingsWindow).GetField("page", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, page);
        typeof(SettingsWindow).GetField("othersName", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, character);
    }

    /// <summary> Draws a window for a few frames, so everything in it has settled, and saves the last one. </summary>
    /// <param name="clicks"> Places to click with the mouse, one after another, before the picture is taken: to unfold things and open menus. </param>
    private static void Shoot(string name, Window window, Vector2 size, float scale = 1f, params Vector2[] clicks)
    {
        var margin = new Vector2(20, 20);
        var screen = new Screen((int)(size.X + margin.X * 2), (int)(size.Y + margin.Y * 2), fonts, scale);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    window.PreDraw();
                    ImGui.SetNextWindowPos(margin);
                    ImGui.SetNextWindowSize(size);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }

        Frames(6);
        foreach (var click in clicks)
        {
            screen.Press(click);
            Frames(2);
            screen.Release();
            Frames(4);
        }

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
    }

    /// <summary> A scene with something of everything: the user, a pair holding their hand, a character set up by hand, and one who is away. </summary>
    private static FakeGame Populated()
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.HandsEnabled = true;
        game.Config.ShareWithPairs = true;

        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);

        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        theirs.Sanitize();
        var pair = game.Add("Mira Sol", FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f), SetupSource.Pair, theirs);
        game.Received(pair, 12, theirs);

        game.Add("Brio Two", FakeCharacter.WithSockets(new Vector3(0, 0, 0.21f), 180f), SetupSource.Debug);
        game.Add("Nym Tavi", null, SetupSource.None);

        game.SyncPluginAsked(12);
        game.Play(240);
        return game;
    }
}
