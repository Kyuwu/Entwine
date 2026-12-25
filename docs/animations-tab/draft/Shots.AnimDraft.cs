using System;
using System.IO;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Entwine.Companions;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The main window with one more tab, Animations, for a draft: the real header and row of tabs, and the draft's own body under it. </summary>
internal abstract class AnimDraft : Window
{
    /// <summary> Seconds the previews have played: moved by whoever takes the pictures. </summary>
    public static float Clock = 0.55f;

    private readonly MainWindow main;
    private static readonly MethodInfo Header = typeof(MainWindow).GetMethod("DrawHeader", BindingFlags.NonPublic | BindingFlags.Instance)!;

    protected AnimDraft(FakeGame game) : base($"Entwine {Entwine.Changelog.Running}###EntwineAnimDraft")
    {
        main = new MainWindow(game.Plugin);
        Flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
    }

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

    public override void Draw()
    {
        var corner = ImGui.GetCursorScreenPos();
        Header.Invoke(main, null);
        if (HeaderWords is { } words)
        {
            // The header's own line, as it would be with the tab built in.
            var list = ImGui.GetWindowDrawList();
            var at = new Vector2(corner.X + 46.4f * Theme.Scale, corner.Y + ImGui.GetTextLineHeight() + 4f * Theme.Scale);
            list.AddRectFilled(at - new Vector2(2f), at + new Vector2(250f * Theme.Scale, ImGui.GetTextLineHeight() + 2f), Theme.U32(Theme.Window with { W = 1f }));
            list.AddText(at, Theme.U32(Theme.Muted), words);
        }

        ImGui.Spacing();
        Ui.Segmented("tabs", 4, ["Overview", "Touch", "Body", "Intimate", "Animations", "Companions"],
            [FontAwesomeIcon.Users, FontAwesomeIcon.HandHoldingHeart, FontAwesomeIcon.User, FontAwesomeIcon.Fire, FontAwesomeIcon.Film, FontAwesomeIcon.Walking]);
        ImGui.Spacing();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var body = ImGui.BeginChild("body", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (body)
            DrawBody();
        ImGui.EndChild();
    }

    /// <summary> What the header says under "Entwine is on"; null for its own. </summary>
    protected virtual string? HeaderWords => null;

    /// <summary> What is under the row of tabs. </summary>
    protected abstract void DrawBody();
}

/// <summary> Every figure side by side, to judge the figures themselves. </summary>
internal sealed class FiguresSheet(FakeGame game) : AnimDraft(game)
{
    protected override void DrawBody()
    {
        var list = ImGui.GetWindowDrawList();
        var from = ImGui.GetCursorScreenPos();
        var gap = 8f * Theme.Scale;
        var wide = (ImGui.GetContentRegionAvail().X - 2f * gap) / 3f;
        for (var i = 0; i < Figures.All.Length; i++)
        {
            var min = from + new Vector2(i % 3 * (wide + gap), i / 3 * (wide + gap));
            var max = min + new Vector2(wide);
            list.AddRectFilled(min, max, Theme.U32(Theme.Card), 8f * Theme.Scale);
            Figures.Draw(list, min, max, Figures.All[i], Clock, Theme.Blue, Theme.Pink);
            list.AddText(min + new Vector2(8f, 4f) * Theme.Scale, Theme.U32(Theme.Muted), Figures.All[i].Name);
        }
    }
}

internal static partial class Shots
{
    /// <summary> A user with a companion out and a pair beside them, for the drafts. </summary>
    internal static FakeGame DraftGame() => CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));

    /// <summary> "animdraft [folder]": the draft pictures. Hover and clicks are given in window pixels before zoom. </summary>
    public static int RunAnimDraft(string folder, string fontFolder)
    {
        (output, fonts) = (folder, fontFolder);
        Entwine.Changelog.Running = "2.0";
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var size = new Vector2(470, 660);
        var game = DraftGame();
        AnimDraft.Clock = 0.55f;
        Shoot("tab-1-pick", new WallDraft(game), size);
        hoverNext = new Vector2(235, 420);
        Shoot("tab-hover", new WallDraft(game), size);
        Shoot("tab-2-playing", new WallDraft(game, playing: "Couch cuddle"), size);
        Shoot("tab-3-waiting", new WallDraft(game, "Mira Sol", "Piggyback", true), size);
        Shoot("tab-who", new WallDraft(game), size, 1f, new Vector2(75, 192));
        Shoot("tab-search", new WallDraft(game, playing: "Slow dance", search: "ba"), size);
        Shoot("tab-just-me", new WallDraft(game, "Just me", "Waltz"), size);
        Shoot("tab-scrolled", new WallDraft(game, playing: "Couch cuddle", scroll: 230f), size);
        Shoot("tab-430", new WallDraft(game, "Mira Sol", "Long hug", true), new Vector2(430, 620));
        Shoot("tab-none", new WallDraft(game, none: true), size);
        Film(new WallDraft(game), size);
        return 0;
    }

    /// <summary> A short film of the tab: the mouse comes to a preview, clicks it, and later presses Stop. </summary>
    private static void Film(Window window, Vector2 size)
    {
        const float zoom = 1.25f;
        const int perSecond = 12, shots = 84;
        var margin = new Vector2(12, 12);
        var screen = new Screen((int)(size.X * zoom + margin.X * 2), (int)(size.Y * zoom + margin.Y * 2), fonts, zoom);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };
        Vector2 away = new(330, 640), tile = new(385, 420), stop = new(385, 172);
        Vector2 Mouse(float t)
        {
            static float Ease(float x) => x <= 0f ? 0f : x >= 1f ? 1f : x * x * (3f - 2f * x);
            var to = Vector2.Lerp(away, tile, Ease((t - 0.8f) / 0.8f));
            to = Vector2.Lerp(to, tile + new Vector2(20, 150), Ease((t - 2.4f) / 0.7f));
            to = Vector2.Lerp(to, stop, Ease((t - 4.8f) / 0.8f));
            return Vector2.Lerp(to, away, Ease((t - 6.1f) / 0.8f));
        }

        for (var k = -4; k < shots; k++)
        {
            for (var part = 0; part < 5; part++)
            {
                var t = (k + part / 5f) / perSecond;
                AnimDraft.Clock = MathF.Max(t, 0f);
                var mouse = margin + Mouse(t) * zoom;
                screen.MoveMouse(mouse);
                if (part == 1 && k is 24 or 69 && part == 1)
                    screen.Press(mouse);
                if (part == 3 && k is 24 or 69 && part == 3)
                    screen.Release();
                screen.Frame(() =>
                {
                    window.PreDraw();
                    ImGui.SetNextWindowPos(margin);
                    ImGui.SetNextWindowSize(size * zoom);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                    var over = ImGui.GetForegroundDrawList();
                    Vector2 P(float x, float y) => mouse + new Vector2(x, y) * zoom;
                    over.AddTriangleFilled(P(-1.5f, -2.5f), P(-1.5f, 17f), P(13f, 11.5f), 0xFF000000);
                    over.AddTriangleFilled(P(0f, 0f), P(0f, 14f), P(10f, 10f), 0xFFFFFFFF);
                });
            }

            if (k >= 0)
                screen.Save(Path.Combine(output, $"film-{k:00}.png"));
        }
    }


    /// <summary> The same window over some seconds as numbered pictures, for a moving one: every preview goes on by itself. </summary>
    private static void ShootMoving(string name, Window window, Vector2 size, int count, float step, Vector2? hover = null)
    {
        for (var k = 0; k < count; k++)
        {
            AnimDraft.Clock = k * step;
            hoverNext = hover;
            Shoot($"{name}-{k:00}", window, size);
        }
    }
}
