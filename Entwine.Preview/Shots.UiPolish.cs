using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// The title bars of the windows that have one, with Dalamud's own buttons in them, and the toasts: alone, two pair
/// requests at once, and among the other kinds, in both looks and at two sizes, with the guide beside them.
/// </summary>
internal static partial class Shots
{
    /// <summary> Where Dalamud draws the icon of its window menu inside the button, before scaling. </summary>
    private static readonly Vector2 MenuIconOffset = new(2.5f, 1f);

    /// <summary> Returns how many of its checks failed. </summary>
    private static int TitleBarsAndToasts()
    {
        var passed = 0;
        var failed = 0;
        void Check(string name, bool ok)
        {
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  title bars and toasts: {name}");
        }

        foreach (var look in new[] { Palette.Entwine, Palette.Intimate })
        {
            foreach (var scale in new[] { 1f, 1.5f })
                TitleBars(look, scale, Check);
        }

        GuideLooks();
        ToastLooks();
        ToastChecks(Check);
        Theme.Snap(Palette.Entwine);

        Console.WriteLine($"title bars and toasts: {passed} passed, {failed} failed");
        return failed;
    }

    // ---- title bars ----

    private static void TitleBars(Palette look, float scale, Action<string, bool> check)
    {
        var game = Populated();
        var main = new MainWindow(game.Plugin);
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Pairs, "Brio Two");
        var news = Opened(Changelog.Versions.Count > 1 ? Changelog.Versions[1].Number : string.Empty);
        var guide = new GuideWindow(game.Plugin, _ => { }, _ => { });
        guide.Start();
        GuideMarks.Active = false;

        var lookName = look == Palette.Intimate ? "intimate" : "everyday";
        var size = scale > 1f ? "150" : "100";
        var windows = new (string Name, Window Window, Vector2? Size)[]
        {
            ("main", main, new Vector2(470, 90)),
            ("settings", settings, new Vector2(800, 90)),
            ("changelog", news, new Vector2(680, 90)),
            ("guide", guide, null),
        };

        // Dalamud's own style puts the collapse button on the right; some people move it to the left in theirs.
        var shots = new List<(string Name, Window Window, Vector2? Size, bool Right)>();
        foreach (var (name, window, fixedSize) in windows)
        {
            shots.Add((name, window, fixedSize, true));
            if ((window.Flags & ImGuiWindowFlags.NoCollapse) == 0 && look == Palette.Entwine && scale == 1f)
                shots.Add((name, window, fixedSize, false));
        }

        foreach (var (name, window, fixedSize, collapseRight) in shots)
        {
            var side = collapseRight ? string.Empty : "-collapse-left";
            var bar = TitleBarShot($"titlebar-{name}-{lookName}-{size}{side}", window, fixedSize * scale, scale, look, collapseRight);
            var where = $"{name}, {lookName} look, {size} %{(collapseRight ? string.Empty : ", collapse button on the left")}";

            // Nothing of Dalamud's lies on the buttons ImGui draws itself, nor on one another.
            var edge = bar.Native.Count > 0 ? bar.Native[^1].Min.X : float.MaxValue;
            var apart = true;
            foreach (var (min, max) in bar.Dalamud)
            {
                apart &= max.X <= edge + 0.01f;
                edge = min.X;
            }

            check($"{where}: Dalamud's title-bar buttons keep clear of the close button and of each other", apart);
            check($"{where}: every title-bar button lies inside the window", bar.Dalamud.TrueForAll(box => box.Min.X >= bar.Window.Min.X) && bar.Native.TrueForAll(box => box.Max.X <= bar.Window.Max.X));
            if (window == guide)
                check($"{where}: nothing of Dalamud's in the title bar", bar.Dalamud.Count == 0);
        }

        // Dalamud shows its window menu while background blur alone is allowed, as it is unless a window turns it off.
        if (look == Palette.Entwine && scale == 1f)
        {
            var blurOnly = new Bare { AllowPinning = false, AllowClickthrough = false };
            var bar = TitleBarShot("titlebar-blur-only-everyday-100", blurOnly, new Vector2(300, 90), 1f, look);
            check("a window with only background blur allowed still gets the window menu", blurOnly.AllowBackgroundBlur && bar.Dalamud.Count == 1);
        }

        check($"the guide, {lookName} look, {size} %: no window menu, only the close button", !guide.AllowPinning && !guide.AllowClickthrough && !guide.AllowBackgroundBlur && guide.TitleBarButtons.Count == 0);
        check($"the main window, {lookName} look, {size} %: the window menu, the guide and the settings buttons stay", main.AllowPinning && main.TitleBarButtons.Count == 2);
    }

    /// <summary> An empty window with Dalamud's defaults, to show which title-bar buttons those bring. </summary>
    private sealed class Bare() : Window("Bare##EntwinePreviewBare")
    {
        public override void Draw() => ImGui.TextUnformatted("Defaults");
    }

    private readonly record struct TitleBar((Vector2 Min, Vector2 Max) Window, List<(Vector2 Min, Vector2 Max)> Native, List<(Vector2 Min, Vector2 Max)> Dalamud);

    /// <summary>
    /// A window drawn with its close button, as Dalamud draws it, and the buttons Dalamud adds to the title bar drawn
    /// where Dalamud puts them. Saves the window and, three times as big, the right end of its title bar.
    /// </summary>
    private static TitleBar TitleBarShot(string name, Window window, Vector2? size, float scale, Palette look, bool collapseRight = true)
    {
        var margin = 16f * scale;
        var guess = size ?? new Vector2(450f, 500f) * scale;
        var screen = new Screen((int)(guess.X + margin * 2f), (int)(guess.Y + margin * 2f), fonts, scale);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        // Dalamud's own style puts the collapse button on the right, next to the close button.
        ImGui.GetStyle().WindowMenuButtonPosition = collapseRight ? ImGuiDir.Right : ImGuiDir.Left;
        Theme.Snap(look);

        var bar = new TitleBar(default, new List<(Vector2, Vector2)>(), new List<(Vector2, Vector2)>());
        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    window.PreDraw();
                    ImGui.SetNextWindowPos(new Vector2(margin, margin));
                    if (size is { } fixedSize)
                        ImGui.SetNextWindowSize(fixedSize);
                    var open = true;
                    ImGui.Begin(window.WindowName, ref open, window.Flags);
                    window.Draw();
                    bar = DalamudTitleBar(window, screen.IconFont);
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }

        // A step of the guide fades in over a fifth of a second.
        Frames(8);
        System.Threading.Thread.Sleep(260);
        Frames(2);

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);

        var height = (Screen.FontSize + 2f * 5f) * scale;
        var zoomed = (new Vector2(bar.Window.Max.X - 150f * scale, bar.Window.Min.Y), new Vector2(bar.Window.Max.X + 2f, bar.Window.Min.Y + height + 2f));
        screen.SaveCrops(Path.Combine(output, name + "-zoom.png"), scale > 1f ? 2 : 3, zoomed);
        return bar;
    }

    /// <summary>
    /// Draws Dalamud's own title-bar buttons where Dalamud's window host puts them: the window menu first while pinning,
    /// click-through or background blur is allowed (blur is on by default), then the window's own buttons, from the right edge leftward, each the text size
    /// across and ItemInnerSpacing.X apart. Dalamud starts them a button and an inner spacing per button ImGui draws
    /// itself (the close button, and the collapse button when it is on the right) from the edge, with no FramePadding.X
    /// in front as ImGui keeps for its own. The icons are at four fifths of the text size, as Dalamud draws them.
    /// Call inside the window, after its contents. Returns where each of them is, and ImGui's own: a square of the text
    /// size round the middle of each of its signs, which sit one text size apart, FramePadding.X in from the edge.
    /// Squares that do not overlap are signs that keep as far apart as they do in Dalamud's own windows.
    /// </summary>
    private static TitleBar DalamudTitleBar(Window window, ImFontPtr iconFont)
    {
        var style = ImGui.GetStyle();
        var size = ImGui.GetFontSize();
        var pos = ImGui.GetWindowPos();
        var whole = ImGui.GetWindowSize();
        var right = pos.X + whole.X;
        var top = pos.Y + style.FramePadding.Y;
        var collapse = (window.Flags & ImGuiWindowFlags.NoCollapse) == 0 && style.WindowMenuButtonPosition == ImGuiDir.Right;

        // ImGui's own, from the right: close, then the collapse button.
        var native = new List<(Vector2 Min, Vector2 Max)>();
        var padNative = style.FramePadding.X;
        for (var i = 0; i < (collapse ? 2 : 1); i++)
        {
            var min = new Vector2(right - padNative - size, top);
            native.Add((min, min + new Vector2(size, size)));
            padNative += size;
        }

        var buttons = new List<(FontAwesomeIcon Icon, Vector2 Offset)>();
        if (window.AllowPinning || window.AllowClickthrough || window.AllowBackgroundBlur)
            buttons.Add((FontAwesomeIcon.Bars, MenuIconOffset));
        foreach (var button in window.TitleBarButtons)
            buttons.Add((button.Icon, button.IconOffset));

        var dalamud = new List<(Vector2 Min, Vector2 Max)>();
        var padR = native.Count * (size + style.ItemInnerSpacing.X);
        var list = ImGui.GetWindowDrawList();
        list.PushClipRect(pos, pos + whole, false);
        foreach (var (icon, offset) in buttons)
        {
            var min = new Vector2(right - padR - size, top);
            padR += size + style.ItemInnerSpacing.X;
            list.AddText(iconFont, size * 0.8f, min + offset * Theme.Scale, ImGui.GetColorU32(ImGuiCol.Text), icon.ToIconString());
            dalamud.Add((min, min + new Vector2(size, size)));
        }

        list.PopClipRect();
        return new TitleBar((pos, pos + whole), native, dalamud);
    }

    // ---- the guide ----

    /// <summary> The guide alone, with its title bar as Dalamud draws it, at a few of its steps, in both looks and at two sizes. </summary>
    private static void GuideLooks()
    {
        var game = Populated();
        game.Config.PairingEnabled = true;
        var guide = new GuideWindow(game.Plugin, _ => { }, _ => { });
        guide.Start();
        GuideMarks.Active = false;
        foreach (var look in new[] { Palette.Entwine, Palette.Intimate })
        {
            var lookName = look == Palette.Intimate ? "intimate" : "everyday";
            foreach (var step in new[] { 0, 3, 7 })
            {
                guide.Show(step);
                ForgetGuideMarks();
                TitleBarShot($"guide-step{step + 1}-{lookName}-100", guide, null, 1f, look);
            }

            guide.Show(3);
            ForgetGuideMarks();
            TitleBarShot($"guide-step4-{lookName}-150", guide, null, 1.5f, look);
        }
    }

    /// <summary>
    /// The guide alone, without the window its step points at: nothing noted, and nothing left from the pictures before.
    /// Each picture's screen counts its frames from the start, so a place noted for another picture would otherwise
    /// come back as an outline round nothing.
    /// </summary>
    private static void ForgetGuideMarks()
    {
        GuideMarks.Active = false;
        var marks = (System.Collections.IDictionary)typeof(GuideMarks).GetField("Marks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        marks.Clear();
    }

    // ---- toasts ----

    private static void ToastLooks()
    {
        foreach (var look in new[] { Palette.Entwine, Palette.Intimate })
        {
            var lookName = look == Palette.Intimate ? "intimate" : "everyday";
            foreach (var scale in new[] { 1f, 1.5f })
            {
                var size = scale > 1f ? "150" : "100";
                ToastSheet($"toasts-one-request-{lookName}-{size}", look, scale, toasts => Request(toasts, "Lina Faye", "Raiden"));
                ToastSheet($"toasts-two-requests-{lookName}-{size}", look, scale, toasts =>
                {
                    Request(toasts, "Lina Faye", "Raiden");
                    AutoRequest(toasts, "Juno Westlake");
                });
                ToastSheet($"toasts-mixed-{lookName}-{size}", look, scale, toasts =>
                {
                    Request(toasts, "Lina Faye", "Raiden");
                    Plain(toasts, "Paired", "You and Juno Westlake are paired.", ToastKind.Success, 8);
                    Plain(toasts, "Pair request sent", "Asked Mira Sol. You're paired once they accept.", ToastKind.Info, 6);
                    Plain(toasts, "Could not ask", "Mira Sol is too far away.", ToastKind.Warning, 8);
                });
            }

            // Beside a window, to see that they belong together.
            ToastFamily($"toasts-beside-guide-{lookName}", look);

            // The mouse on Accept: the button lights up as a window's main button does.
            ToastSheet($"toasts-one-request-{lookName}-100-hover", look, 1f, toasts => Request(toasts, "Lina Faye", "Raiden"), _ => new Vector2(100f, 104f));
        }

        // While Entwine is switched off the windows are gray; a toast is a message and keeps its colour.
        Theme.Snap(false);
        ToastSheet("toasts-mixed-everyday-100-while-off", Palette.Entwine, 1f, toasts =>
        {
            Request(toasts, "Lina Faye", "Raiden");
            Plain(toasts, "Paired", "You and Juno Westlake are paired.", ToastKind.Success, 8);
        });
        Theme.Snap(true);
    }

    private static Toast Request(ToastWindow toasts, string name, string world)
    {
        var toast = toasts.Show(new Toast
        {
            Id = $"pair_request_{name}",
            Title = "Pair request",
            Message = $"{name} from {world} wants to pair with you in Entwine.",
            Kind = ToastKind.Request,
            Duration = TimeSpan.FromMinutes(3),
            Actions = [Act("Accept", FontAwesomeIcon.Check, true, () => { }), Act("Decline", FontAwesomeIcon.Times, false, () => { })],
        });
        return Settled(toast, 0.3f);
    }

    private static Toast AutoRequest(ToastWindow toasts, string name)
    {
        var toast = toasts.Show(new Toast
        {
            Id = $"auto_pair_request_{name}",
            Title = "Auto-pair",
            Message = PairPrompts.AutoText(name, "Lightless"),
            Kind = ToastKind.Request,
            Duration = TimeSpan.FromMinutes(3),
            Actions = [Act("Accept", FontAwesomeIcon.Check, true, () => { }), Act("Decline", FontAwesomeIcon.Times, false, () => { })],
        });
        return Settled(toast, 0.1f);
    }

    private static Toast Plain(ToastWindow toasts, string title, string message, ToastKind kind, int seconds)
        => Settled(toasts.Show(new Toast { Title = title, Message = message, Kind = kind, Duration = TimeSpan.FromSeconds(seconds) }), 0.4f);

    /// <summary> As if it had been up a while: fully in, part of its time gone. </summary>
    private static Toast Settled(Toast toast, float gone)
    {
        toast.Shown = 1f;
        toast.CreatedAt = DateTime.UtcNow - TimeSpan.FromTicks((long)(toast.Duration.Ticks * gone));
        return toast;
    }

    private static ToastAction Act(string label, FontAwesomeIcon icon, bool primary, Action click)
        => new() { Label = label, Icon = icon, Primary = primary, OnClick = click };

    private static void ToastSheet(string name, Palette look, float scale, Action<ToastWindow> fill, Func<ToastWindow, Vector2>? mouse = null)
    {
        var toasts = new ToastWindow();
        fill(toasts);
        var height = 40f + 130f * toasts.All.Count;
        DrawToasts(name, look, scale, new Vector2(400f, height) * scale, (toasts, new Vector2(24f, 20f) * scale), null, mouse);
    }

    private static void ToastFamily(string name, Palette look)
    {
        var game = Populated();
        game.Config.PairingEnabled = true;
        var guide = new GuideWindow(game.Plugin, _ => { }, _ => { });
        guide.Start();
        guide.Show(3);
        ForgetGuideMarks();

        var toasts = new ToastWindow();
        Request(toasts, "Lina Faye", "Raiden");
        Plain(toasts, "Paired", "You and Juno Westlake are paired.", ToastKind.Success, 8);
        Plain(toasts, "Pair request sent", "Asked Mira Sol. You're paired once they accept.", ToastKind.Info, 6);
        DrawToasts(name, look, 1f, new Vector2(880f, 500f), (toasts, new Vector2(500f, 20f)), (guide, new Vector2(20f, 20f)));
    }

    /// <summary> Draws toasts, and a window beside them when given, the way the plugin draws them, and saves the picture. </summary>
    /// <param name="mouse"> Where the mouse rests, found from the toasts once they are made; null for off the screen. </param>
    private static void DrawToasts(string name, Palette look, float scale, Vector2 screenSize, (ToastWindow Toasts, Vector2 At) toasts, (Window Window, Vector2 At)? beside, Func<ToastWindow, Vector2>? mouse = null)
    {
        var screen = new Screen((int)screenSize.X, (int)screenSize.Y, fonts, scale);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };
        ImGui.GetStyle().WindowMenuButtonPosition = ImGuiDir.Right;
        Theme.Snap(look);

        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    if (beside is { } other)
                {
                        other.Window.PreDraw();
                        ImGui.SetNextWindowPos(other.At);
                        var open = true;
                        ImGui.Begin(other.Window.WindowName, ref open, other.Window.Flags);
                        other.Window.Draw();
                        DalamudTitleBar(other.Window, screen.IconFont);
                        ImGui.End();
                        other.Window.PostDraw();
                    }

                    var window = toasts.Toasts;
                    window.PreDraw();
                    ImGui.SetNextWindowPos(toasts.At);
                    ImGui.Begin(window.WindowName, window.Flags);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }

        if (mouse is { } at)
            screen.MoveMouse(at(toasts.Toasts));
        Frames(8);
        System.Threading.Thread.Sleep(260);
        Frames(2);

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
    }
}
