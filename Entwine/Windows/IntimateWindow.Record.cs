using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Recording;

namespace Entwine.Windows;

/// <summary> The menu turned over: in place of the places and the switches, what is recorded and how. The same two rows are in <see cref="RecordWindow"/>. </summary>
internal sealed partial class IntimateWindow
{
    /// <summary> For the offline preview's checks: where the two rows had things last, zero for what did not show. </summary>
    internal sealed class RecordSeen
    {
        public Vector2 Heart, Dot, Press, Length, Fade, Camera;
        public readonly Vector2[] Shapes = new Vector2[FrameBox.Shapes.Length];
        public string Word = string.Empty, Under = string.Empty;

        public void Clear()
        {
            (Heart, Dot, Press, Length, Fade, Camera, Word, Under) = (Vector2.Zero, Vector2.Zero, Vector2.Zero, Vector2.Zero, Vector2.Zero, Vector2.Zero, string.Empty, string.Empty);
            Array.Clear(Shapes);
        }
    }

    internal readonly RecordSeen RecordAt = new();

    private const string HeartTip = "The round: the places, Sync, Adjust and Stay.", DotTip = "Record mode: films a part of the screen with OBS.", DotFilmsTip = "It films. Click for the button that stops it.";

    private static readonly string[] CameraNames = ["Still", "Drifts", "Glides"];
    private static readonly string[] CameraTips =
    [
        "The camera stays where you have it.", "The camera swings slowly to and fro.", "The camera glides from where you had it when you picked this to where you have it when you press Record.\nTurn and zoom it now.",
    ];

    /// <summary> The menu is turned to record mode. </summary>
    private bool Turned => view.Record is { Offered: true, On: true };

    /// <summary> How wide the two signs that turn it are; nothing where there is no record mode. </summary>
    private float TurnWide(float frame) => view.Record is { Offered: true } ? MathF.Round(frame * 2.7f) + 5f * S : 0f;

    /// <summary> The heart and the red dot: which side of the menu shows. </summary>
    private void DrawTurn(Vector2 at, float frame)
    {
        RecordAt.Clear();
        if (view.Record is not { Offered: true } record)
            return;

        var (size, list) = (new Vector2(MathF.Round(frame * 2.7f), frame), ImGui.GetWindowDrawList());
        list.AddRectFilled(at, at + size, Theme.U32(Theme.Raised), size.Y * 0.5f);
        var half = new Vector2(size.X * 0.5f, size.Y);
        for (var i = 0; i < 2; i++)
        {
            var (min, on) = (at + new Vector2(half.X * i, 0f), record.On == (i == 1));
            ImGui.SetCursorScreenPos(min);
            var press = Bar(i == 0 ? "turn-heart" : "turn-dot", half, true);
            if (on)
            {
                list.AddRectFilled(min, min + half, Theme.U32(Vector4.Lerp(Theme.Raised, Theme.Pink, 0.25f)), half.Y * 0.5f);
                list.AddRect(min, min + half, Theme.U32(Theme.Pink, 0.85f), half.Y * 0.5f, ImDrawFlags.None, S);
            }

            var middle = min + half * 0.5f;
            var beat = record.Busy ? 0.55f + 0.45f * MathF.Cos((float)(ImGui.GetTime() % 60.0) * 4f) : 1f;
            Ui.IconAt(list, i == 0 ? FontAwesomeIcon.Heart : FontAwesomeIcon.Circle, middle, i == 1 && (on || record.Busy) ? Theme.U32(Theme.Bad, beat) : Theme.U32(on ? Theme.Pink : press.Hovered ? Theme.Text : Theme.Muted), 0.66f);
            if (press.Hovered)
                Ui.Tooltip(i == 0 ? HeartTip : record.Busy && !on ? DotFilmsTip : DotTip);
            if (press.Clicked && !on)
                record.Turn?.Invoke(i == 1);
            if (i == 0)
                RecordAt.Heart = middle;
            else
                RecordAt.Dot = middle;
        }
    }

    /// <summary> How high the row of tiles is. </summary>
    internal static float TilesHigh => ImGui.GetTextLineHeight() * 2f + 8f * S;

    /// <summary> What is recorded and how: the button and the shapes, in so much room, and under them three switches. </summary>
    internal static void RecordRows(RecordView record, float width, float high, RecordSeen seen)
    {
        var (min, line, list, tall) = (ImGui.GetCursorScreenPos(), ImGui.GetTextLineHeight(), ImGui.GetWindowDrawList(), TilesHigh);

        // The button, as the places are: a word and under it how long.
        var (from, size) = (min + new Vector2(2f * S, 0f), new Vector2(MathF.Round(width * 0.3f), tall));
        ImGui.SetCursorScreenPos(from);
        var press = Bar("record", size, record.May);
        var ink = record.Stops ? Theme.Bad : Theme.Pink;
        var strength = record.May ? 1f : 0.5f;
        list.AddRectFilled(from, from + size, Theme.U32(Vector4.Lerp(press.Hovered && record.May ? Theme.RaisedHover : Theme.Raised, ink, press.Held ? 0.3f : 0.14f), strength), 8f * S);
        if (record.Part > 0f)
        {
            // Square at its front, round where the button is.
            ImGui.PushClipRect(from, new Vector2(from.X + size.X * Math.Clamp(record.Part, 0f, 1f), from.Y + size.Y), true);
            list.AddRectFilled(from, from + size, Theme.U32(Theme.Bad, 0.45f * strength), 8f * S);
            ImGui.PopClipRect();
        }

        list.AddRect(from, from + size, Theme.U32(ink, 0.9f * strength), 8f * S, ImDrawFlags.None, 1.5f * S);
        var (middle, word) = (from + size * 0.5f, ImGui.CalcTextSize(record.Word).X);
        var first = from.Y + 4f * S + line * 0.5f;
        var sign = record.Stops || record.Word == "Record" ? 15f * S : 0f;
        if (sign > 0f)
            Ui.IconAt(list, record.Stops ? FontAwesomeIcon.Stop : FontAwesomeIcon.Circle, new Vector2(MathF.Round(middle.X - word * 0.5f - 2f * S), first), Theme.U32(record.Stops ? Theme.Text : Theme.Bad, strength), 0.62f);
        Centred(record.Word, new Vector2(middle.X + sign * 0.5f, first), Theme.U32(Theme.Text, strength));
        Centred(Ui.Fit(record.Under, size.X - 6f * S), new Vector2(middle.X, first + line), Theme.U32(record.Stops ? Theme.Text : Theme.Pink, strength));
        if (press.Hovered && record.Tip.Length > 0)
            Ui.Tooltip(record.Tip);
        if (press.Clicked)
            record.Press?.Invoke();
        (seen.Press, seen.Word, seen.Under) = (middle, record.Word, record.Under);

        // The shapes, drawn as they are.
        var may = !record.Busy;
        var (left, gap) = (from.X + size.X + 5f * S, 5f * S);
        var each = (min.X + width - 2f * S - left - gap * (FrameBox.Shapes.Length - 1)) / FrameBox.Shapes.Length;
        for (var i = 0; i < FrameBox.Shapes.Length; i++)
        {
            var (at, tile, on) = (new Vector2(MathF.Round(left + i * (each + gap)), min.Y), new Vector2(MathF.Round(each), tall), record.Shape == i);
            ImGui.SetCursorScreenPos(at);
            ImGui.PushID(i);
            var pick = Bar("shape", tile, may);
            ImGui.PopID();
            var dim = may ? 1f : 0.45f;
            list.AddRectFilled(at, at + tile, Theme.U32(pick.Hovered && may ? Theme.RaisedHover : Theme.Raised, dim), 8f * S);
            if (on)
                list.AddRect(at, at + tile, Theme.U32(Theme.Pink, 0.55f * dim), 8f * S, ImDrawFlags.None, S);
            var (name, ratio) = FrameBox.Shapes[i];
            var half = (ratio <= 0f ? new Vector2(17f, 13f) : ratio > 1.2f ? new Vector2(20f, 11f) : ratio < 0.8f ? new Vector2(8f, 14f) : new Vector2(13f, 13f)) * S * 0.5f;
            var centre = new Vector2(MathF.Round(at.X + tile.X * 0.5f), MathF.Round(at.Y + 4f * S + line * 0.5f));
            list.AddRect(centre - half, centre + half, Theme.U32(on ? Theme.Pink : Theme.Muted, dim), (ratio <= 0f ? 4f : 1.5f) * S, ImDrawFlags.None, 1.3f * S);
            Centred(name, new Vector2(centre.X, centre.Y + line), Theme.U32(on ? Theme.Text : Theme.Muted, dim));
            if (pick.Hovered && may)
                Ui.Tooltip(on ? "Click again for as large as the screen has room for." : i == 0 ? "Any shape. Drag a corner of the frame to size it, an edge to move it." : "Drag a corner of the frame to size it, an edge to move it.");
            if (pick.Clicked)
                record.PickShape?.Invoke(i);
            seen.Shapes[i] = at + tile * 0.5f;
        }

        Took(min, width, high, 10f * S);

        // Three switches: a click for the next, the other button for the one before.
        min = ImGui.GetCursorScreenPos();
        gap = 6f * S;
        each = MathF.Floor((width - gap * 2f) / 3f);
        Step("length", min, FontAwesomeIcon.Film, record.Length, false, may, "How much is filmed. Right click goes back.", record.StepLength, out seen.Length);
        Step("fade", min + new Vector2(each + gap, 0f), FontAwesomeIcon.Adjust, record.Fade, false, may, "How long it takes from black to the picture, and back to black at the end.", record.StepFade, out seen.Fade);
        var moves = record.CameraNot.Length == 0;
        Step("camera", new Vector2(min.X + width - each, min.Y), FontAwesomeIcon.Video, CameraNames[record.Camera], moves && record.Camera != RecordView.Still, may && moves, moves ? CameraTips[record.Camera] : record.CameraNot, record.StepCamera, out seen.Camera);
        Took(min, width, ImGui.GetFrameHeight(), 0f);

        void Step(string id, Vector2 at, FontAwesomeIcon icon, string name, bool lit, bool can, string tip, Action<int>? by, out Vector2 where)
        {
            if (Switch(id, at, each, icon, name, lit, can, tip, out where))
                by?.Invoke(1);
            else if (can && ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                by?.Invoke(-1);
        }
    }
}
