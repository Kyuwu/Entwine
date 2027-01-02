using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Recording;

namespace Entwine.Windows;

/// <summary> The frame over the game: what is in it is recorded. Held by an edge it moves, by a corner it gets another size; everywhere else the mouse is the game's.
/// While it films nothing of it is drawn inside the picture. </summary>
internal sealed class FrameWindow : Window
{
    private const ImGuiWindowFlags Always = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus
                                            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoScrollWithMouse;

    private readonly RecordService records;
    private FrameHold over, holds;
    private FrameBox taken;
    private Vector2 from;

    public FrameWindow(RecordService records)
        : base("Entwine frame###entwine-frame", Always)
    {
        this.records = records;
        (DisableWindowSounds, RespectCloseHotkey, AllowPinning, AllowClickthrough, AllowBackgroundBlur, DisableFadeInFadeOut, IsOpen) = (true, false, false, false, false, true, true);
    }

    private static float S => Theme.Scale;

    public override bool DrawConditions() => records.On || records.Busy;

    /// <summary> Nothing closes it for good, as a gamepad's button would: whether it shows is said above. </summary>
    public override void PreOpenCheck() => IsOpen = true;

    public override void PreDraw()
    {
        var port = ImGui.GetMainViewport();
        records.Screen = (port.Pos, port.Size);
        ImGui.SetNextWindowPos(port.Pos);
        ImGui.SetNextWindowSize(port.Size);

        // The mouse is asked for only where the frame can be held, so the game has it everywhere else.
        over = records.Busy ? FrameHold.None : records.Frame.At(ImGui.GetMousePos() - port.Pos);
        if (records.Busy)
            holds = FrameHold.None;
        Flags = Always | (over == FrameHold.None && holds == FrameHold.None ? ImGuiWindowFlags.NoInputs : ImGuiWindowFlags.None);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
    }

    public override void PostDraw() => ImGui.PopStyleVar(2);

    public override void Draw()
    {
        Hold();
        var (at, size) = records.Screen;
        var box = records.Frame;
        var (min, max) = (at + new Vector2(MathF.Round(box.Min.X), MathF.Round(box.Min.Y)), at + new Vector2(MathF.Round(box.Max.X), MathF.Round(box.Max.Y)));
        var list = ImGui.GetWindowDrawList();

        // Round it, darker; while it films one pixel off, as its edge would show in the video.
        var off = records.Busy ? new Vector2(1f) : Vector2.Zero;
        var (end, low, high, dark) = (at + size, min - off, max + off, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, records.Busy ? 0.3f : 0.45f)));
        list.AddRectFilled(at, new Vector2(end.X, low.Y), dark);
        list.AddRectFilled(new Vector2(at.X, high.Y), end, dark);
        list.AddRectFilled(new Vector2(at.X, low.Y), new Vector2(low.X, high.Y), dark);
        list.AddRectFilled(new Vector2(high.X, low.Y), new Vector2(end.X, high.Y), dark);

        var (thin, thick) = (MathF.Max(1f, MathF.Round(S)), MathF.Max(2f, MathF.Round(3f * S)));
        var ink = records.Busy ? Theme.U32(Theme.Full.Bad) : ImGui.GetColorU32(new Vector4(1f, 1f, 1f, holds != FrameHold.None || over != FrameHold.None ? 1f : 0.75f));
        Outline(list, min, max, thin, records.Busy, ink);
        Corners(list, min, max, thick, records.Busy, ink);
        if (records.Busy)
        {
            Tag(list, min, max, at, ink);
            return;
        }

        // Thirds, to put the two by.
        var faint = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.16f));
        for (var i = 1; i < 3; i++)
        {
            var part = Vector2.Lerp(min, max, i / 3f);
            list.AddLine(new Vector2(MathF.Round(part.X), min.Y), new Vector2(MathF.Round(part.X), max.Y), faint);
            list.AddLine(new Vector2(min.X, MathF.Round(part.Y)), new Vector2(max.X, MathF.Round(part.Y)), faint);
        }
    }

    private void Hold()
    {
        var mouse = ImGui.GetMousePos() - records.Screen.At;
        if (holds == FrameHold.None && over != FrameHold.None && ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            (holds, taken, from) = (over, records.Frame, mouse);
        if (holds != FrameHold.None)
        {
            records.Frame = taken.Drawn(holds, mouse - from, records.View.Shape, records.Screen.Size);
            if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                holds = FrameHold.None;
                records.FrameSet();
            }
        }

        if (holds != FrameHold.None || over != FrameHold.None && ImGui.IsWindowHovered())
            ImGui.SetMouseCursor((holds != FrameHold.None ? holds : over) switch
            {
                FrameHold.LeftTop or FrameHold.RightBottom => ImGuiMouseCursor.ResizeNwse,
                FrameHold.RightTop or FrameHold.LeftBottom => ImGuiMouseCursor.ResizeNesw,
                _ => ImGuiMouseCursor.ResizeAll,
            });
    }

    /// <summary> Filled bars and no lines: a line is soft at its edges, and that would be in the picture. "outside": nothing of it covers a pixel of the frame. </summary>
    private static void Outline(ImDrawListPtr list, Vector2 min, Vector2 max, float thick, bool outside, uint ink)
    {
        var (low, high) = outside ? (min - new Vector2(1f), max + new Vector2(1f)) : (min, max);
        list.AddRectFilled(low - new Vector2(thick), new Vector2(high.X + thick, low.Y), ink);
        list.AddRectFilled(new Vector2(low.X - thick, high.Y), high + new Vector2(thick), ink);
        list.AddRectFilled(new Vector2(low.X - thick, low.Y), new Vector2(low.X, high.Y), ink);
        list.AddRectFilled(new Vector2(high.X, low.Y), new Vector2(high.X + thick, high.Y), ink);
    }

    private static void Corners(ImDrawListPtr list, Vector2 min, Vector2 max, float thick, bool outside, uint ink)
    {
        var reach = 20f * S;
        var (low, high) = outside ? (min - new Vector2(1f), max + new Vector2(1f)) : (min, max);
        for (var i = 0; i < 4; i++)
        {
            var (right, bottom) = (i % 2 == 1, i > 1);
            var corner = new Vector2(right ? high.X : low.X, bottom ? high.Y : low.Y);
            var (sideX, sideY) = (right ? 1f : -1f, bottom ? 1f : -1f);
            Bar(corner + new Vector2(sideX * thick, sideY * thick), corner + new Vector2(-sideX * reach, 0f));
            Bar(corner + new Vector2(sideX * thick, sideY * thick), corner + new Vector2(0f, -sideY * reach));
        }

        void Bar(Vector2 a, Vector2 b) => list.AddRectFilled(Vector2.Min(a, b), Vector2.Max(a, b), ink);
    }

    /// <summary> How long it films already, above the frame or under it; nowhere where there is no room outside. </summary>
    private void Tag(ImDrawListPtr list, Vector2 min, Vector2 max, Vector2 at, uint ink)
    {
        var line = ImGui.GetTextLineHeight();
        var y = min.Y - at.Y > line + 14f * S ? min.Y - line - 10f * S : at.Y + records.Screen.Size.Y - max.Y > line + 14f * S ? max.Y + 10f * S : -1f;
        if (y < 0f || !records.Filming)
            return;

        var middle = new Vector2(min.X + 6f * S, MathF.Round(y + line * 0.5f));
        list.AddCircleFilled(middle, 4.5f * S, ink, 16);
        list.AddText(new Vector2(MathF.Round(middle.X + 10f * S), MathF.Round(y)), ImGui.GetColorU32(Vector4.One), records.View.Under);
    }
}
