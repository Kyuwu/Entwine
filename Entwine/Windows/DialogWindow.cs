using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary> The dialogue that plays, over the game: where the game has its own talk box, until the user drags it elsewhere. It shows too while everything of Entwine is
/// hidden, as it is made for pictures and videos. </summary>
internal sealed class DialogWindow : Window
{
    /// <summary> Moved further than this while held, it is dragged and not clicked, before scaling. </summary>
    private const float DragFrom = 6f;

    private readonly Plugin plugin;
    private Vector2 pressedAt, windowAt;
    private bool dragged;

    /// <summary> For the checks: where the box was drawn last, and what it showed. </summary>
    internal (Vector2 Min, Vector2 Max, string Name, int Letters) Shown;

    public DialogWindow(Plugin plugin)
        : base("Entwine dialogue###entwine-dialogue")
    {
        this.plugin = plugin;
        Flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollWithMouse
                | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        IsOpen = true;
    }

    private float Scale => Theme.Scale * plugin.Configuration.DialogSize;

    public override bool DrawConditions() => plugin.Dialogs.Player.Playing != null;

    public override void PreDraw()
    {
        var (view, size) = (ImGui.GetMainViewport(), new Vector2(DialogDraw.Wide, DialogDraw.High + 10f) * Scale);
        ImGui.SetNextWindowPos(view.WorkPos + new Vector2((view.WorkSize.X - size.X) * 0.5f, view.WorkSize.Y * 0.8f - size.Y * 0.5f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(size);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
    }

    public override void PostDraw() => ImGui.PopStyleVar(2);

    public override void Draw()
    {
        var player = plugin.Dialogs.Player;
        if (player.Box is not { } box)
            return;

        var scale = Scale;
        var min = ImGui.GetWindowPos() + new Vector2(0f, 10f * scale);
        DialogDraw.Box(ImGui.GetWindowDrawList(), min, scale, box, player.Letters, player.Seen, player.Waits, ImGui.GetTime());
        Shown = (min, min + new Vector2(DialogDraw.Wide, DialogDraw.High) * scale, box.Name, player.Letters);

        // A click goes on, a drag moves it, and a right click ends it.
        ImGui.SetCursorScreenPos(min + new Vector2(30f, 0f) * scale);
        ImGui.InvisibleButton("box", new Vector2(DialogDraw.Wide - 60f, DialogDraw.High - 14f) * scale);
        if (ImGui.IsItemActivated())
            (pressedAt, windowAt, dragged) = (ImGui.GetMousePos(), ImGui.GetWindowPos(), false);
        if (ImGui.IsItemActive())
        {
            var by = ImGui.GetMousePos() - pressedAt;
            dragged |= by.Length() > DragFrom * Theme.Scale;
            if (dragged)
                ImGui.SetWindowPos(windowAt + by);
        }

        if (ImGui.IsItemDeactivated() && !dragged)
            player.Next();
        if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            player.Stop();
    }
}
