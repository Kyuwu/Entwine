using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Entwine.Recording;

namespace Entwine.Windows;

/// <summary> Record mode for an animation without a round: the rows that the intimate menu has on its other side, in a small window of their own. </summary>
internal sealed class RecordWindow : Window
{
    private const float Wide = 286f;

    private readonly RecordView view;
    private readonly Func<bool> shows;

    /// <summary> The good shot: whether it is on, and switched. </summary>
    private readonly Func<bool> shot;
    private readonly Action<bool> setShot;

    /// <summary> For the offline preview's checks: where things were drawn last. </summary>
    internal readonly IntimateWindow.RecordSeen Seen = new();
    internal Vector2 ShotAt, EndAt;

    public RecordWindow(RecordView view, Func<bool> shows, Func<bool> shot, Action<bool> setShot)
        : base("Entwine record###entwine-record")
    {
        (this.view, this.shows, this.shot, this.setShot) = (view, shows, shot, setShot);
        Flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        (DisableWindowSounds, RespectCloseHotkey, DisableFadeInFadeOut, IsOpen) = (true, false, true, true);
    }

    private static float S => Theme.Scale;

    public override bool DrawConditions() => (view.On || view.Busy) && shows();

    /// <summary> Nothing closes it for good, as a gamepad's button would. </summary>
    public override void PreOpenCheck() => IsOpen = true;

    public override void PreDraw()
    {
        // At first above and beside the first frame; and nobody moves it into the picture.
        // In the menu's place it is another window to ImGui, so the user's own place for it is kept.
        WindowName = view.SmallTo != null ? "Entwine record###entwine-record-there" : "Entwine record###entwine-record";
        if (view.SmallTo is { } to)
            ImGui.SetNextWindowPos(to);
        else
            ImGui.SetNextWindowPos(ImGui.GetMainViewport().WorkPos + new Vector2(10f), ImGuiCond.FirstUseEver);
        Flags = view.Busy ? Flags | ImGuiWindowFlags.NoMove : Flags & ~ImGuiWindowFlags.NoMove;
        Theme.Push();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14f, 12f) * S);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar();
        Theme.Pop();
    }

    public override void Draw()
    {
        Seen.Clear();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 2f * S));
        var (min, width, frame) = (ImGui.GetCursorScreenPos(), Wide * S, ImGui.GetFrameHeight());
        ImGui.GetWindowDrawList().AddText(new Vector2(min.X, MathF.Round(min.Y + (frame - ImGui.GetTextLineHeight()) * 0.5f)), Theme.U32(Theme.Text), RecordService.Name);
        ImGui.SetCursorScreenPos(new Vector2(min.X + width - frame * 2f - 3f * S, min.Y));
        if (Ui.IconButton("shot", FontAwesomeIcon.Video, shot() ? IntimateWindow.ShotOnTip : "A good shot of it, from where it shows best.", shot() ? Theme.Pink : null))
            setShot(!shot());
        ShotAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        ImGui.SetCursorScreenPos(new Vector2(min.X + width - frame, min.Y));
        ImGui.BeginDisabled(view.Busy);
        if (Ui.IconButton("end", FontAwesomeIcon.Times, "Record mode off. What you set stays."))
            view.Turn?.Invoke(false);
        ImGui.EndDisabled();
        EndAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        ImGui.PopStyleVar();
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, frame + 8f * S));
        IntimateWindow.RecordRows(view, width, IntimateWindow.TilesHigh, Seen);
        ImGui.PopStyleVar();
        if (view.SmallTo == null)
            view.SmallLies?.Invoke(ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
    }
}
