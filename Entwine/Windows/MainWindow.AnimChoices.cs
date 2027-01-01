using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Anims;

namespace Entwine.Windows;

/// <summary> What a mod lets one pick for an animation, on a right click on its tile or a click on the sign in its corner: a panel at the side of the wall with the animation once more and larger, and under it only the settings that change
/// something of this one. They are Penumbra's own, so a click changes them there. It stays open while the user tries one after the other, until its cross, or the same click on the same tile. </summary>
internal sealed partial class MainWindow
{
    /// <summary> How wide the panel is and what is between it and the wall; and a narrow window keeps at least so much for the wall. </summary>
    private const float ChoicesWide = 186f, ChoicesGap = 8f, LeastWall = 214f;

    /// <summary> How tall the animation is in it, and what is left of a description of the mod's author under the mouse. </summary>
    private const float ChoicesFigure = 128f;
    private const int MostSaid = 400;

    internal const string ChoicesHint = "Right click: pick its song, lights or version.", ChoicesSign = "Pick its song, lights or version.", ChoicesNone = "This one has nothing to pick.", ChoicesNextTime = "Changes count from the next time you play it together.";

    /// <summary> The tile whose settings are open, by its id: the list can be made anew meanwhile. Empty for none. </summary>
    private string animPicks = string.Empty;

    /// <summary> Why the last click on an option came to nothing, and until when that is said (ImGui's time). </summary>
    private (string Words, double Until) animPicksNot = (string.Empty, 0.0);

    private int PicksAt => animPicks.Length == 0 ? -1 : animWall.FindIndex(tile => tile.Id == animPicks);

    /// <summary> The wall gets another width, so every tile another place: the one that was clicked is brought back into view. </summary>
    private string animPicksKeep = string.Empty;

    /// <summary> It was opened from the card: then it stands beside the folders as well. </summary>
    private bool animPicksCard;

    private void ShowPicks(AnimTile? tile)
    {
        animPicksKeep = tile?.Id ?? animPicks;
        (animPicks, animPicksNot, animPicksCard) = (tile?.Id ?? string.Empty, (string.Empty, 0.0), false);
    }

    /// <summary> How much of the wall's width goes to the panel; 0 while it is closed. </summary>
    private float PicksWidth(float room, float scale)
    {
        if (animPicks.Length > 0 && animWall.Count > 0 && PicksAt < 0)
            ShowPicks(null);
        return animPicks.Length == 0 ? 0f : MathF.Min(ChoicesWide * scale, MathF.Max(room - (LeastWall + ChoicesGap) * scale, 140f * scale)) + ChoicesGap * scale;
    }

    /// <summary> Of the tile under the mouse: a right click opens its settings, and closes them again. </summary>
    private void AskPicks(AnimTile tile, bool has)
    {
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && (has || tile.Id == animPicks))
            TogglePicks(tile);
    }

    private void TogglePicks(AnimTile tile)
    {
        ShowPicks(tile.Id == animPicks ? null : tile);
        Turned();
    }

    /// <summary> What is picked, for the tooltip of a tile: "Lights > Disco". Empty for one with nothing to pick. </summary>
    private static string PickedWords(TileChoice? choice)
    {
        if (choice is not { Settings: { Count: > 0 } settings })
            return string.Empty;
        return string.Join(" \u00b7 ", settings.Where(s => s.Options.Any(o => o.On)).Take(2).Select(s => $"{s.Name} > {string.Join(", ", s.Options.Where(o => o.On).Take(2).Select(o => o.Name))}"));
    }

    private void DrawAnimPicks(in AnimNow now, Vector2 at, Vector2 size, float scale)
    {
        if (PicksAt is not (>= 0 and var place))
            return;

        var tile = animWall[place];
        ImGui.SetCursorScreenPos(at);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Theme.Card);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(7f, 6f) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 7f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0f, scale));
        if (ImGui.BeginChild("picks", size, false, ImGuiWindowFlags.AlwaysUseWindowPadding))
        {
            var list = ImGui.GetWindowDrawList();
            if (PicksHead(list, tile, scale) && !SecondClick)
            {
                ShowPicks(null);
                Turned();
            }

            PicksFigure(now, list, tile, place, scale);

            var choice = now.Stage.Choices(tile);
            if (choice is { Settings.Count: 0 })
                Ui.Wrapped(ChoicesNone, Theme.Faint);
            foreach (var setting in choice?.Settings ?? [])
                DrawPicks(now, tile, setting, scale);

            if (animPicksNot.Words.Length > 0 && ImGui.GetTime() < animPicksNot.Until)
                Ui.Wrapped(animPicksNot.Words, Theme.Bad);
            else if (now.Is(tile) && !tile.Solo && now.With.Joins == AnimJoins.SaysYes)
                Ui.Wrapped(ChoicesNextTime, Theme.Faint);
        }

        ImGui.EndChild();
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor();
    }

    /// <summary> Its name and the cross. True when that was clicked. </summary>
    private static bool PicksHead(ImDrawListPtr list, AnimTile tile, float scale)
    {
        var min = ImGui.GetCursorScreenPos();
        var (wide, tall, cross) = (ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeight() + 6f * scale, 22f * scale);
        var name = Ui.Fit(tile.Name, wide - cross - 8f * scale);
        list.AddText(min + new Vector2(4f, 2f) * scale, Theme.U32(Theme.Text), name);
        if (name.Length != tile.Name.Length && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, min + new Vector2(wide - cross, tall)))
            Ui.Tooltip(tile.Name);
        ImGui.SetCursorScreenPos(new Vector2(min.X + wide - cross, min.Y));
        var clicked = ImGui.InvisibleButton("close", new Vector2(cross, tall));
        var middle = new Vector2(min.X + wide - cross * 0.5f, min.Y + tall * 0.5f);
        Ui.IconAt(list, FontAwesomeIcon.Times, middle, Theme.U32(ImGui.IsItemHovered() ? Theme.Text : Theme.Faint), 0.72f);
        if (AnimSeen is { } seen)
            (seen.PicksOf, seen.PicksClose) = (tile.Name, middle);
        ImGui.SetCursorScreenPos(min + new Vector2(0f, tall));
        return clicked;
    }

    /// <summary> The animation, larger. A click plays it, as one on its tile does. </summary>
    private void PicksFigure(in AnimNow now, ImDrawListPtr list, AnimTile tile, int place, float scale)
    {
        var min = ImGui.GetCursorScreenPos();
        var room = new Vector2(ImGui.GetContentRegionAvail().X, ChoicesFigure * scale);
        var why = now.Is(tile) ? string.Empty : now.Stage.WhyNot(tile);
        var clicked = ImGui.InvisibleButton("figure", room);
        if (ImGui.IsItemHovered())
        {
            list.AddRectFilled(min, min + room, Theme.U32(Theme.Raised), 6f * scale);
            if (!now.Is(tile))
                Ui.Tooltip(why.Length > 0 ? why : "Play");
        }

        if (clicked && !now.Is(tile) && why.Length == 0 && !SecondClick)
            now.Stage.Play(tile);

        // A figure of its own: the one on the tile is drawn at another size in the same frame.
        if (now.Stage.Preview(tile) is { Count: > 0 } clips)
            picksFigure.Take(clips, tile);
        if (DrawThemselves(list, plugin.Portraits, picksFigure.Themselves, Themselves(plugin.Portraits, now.Stage, picksFigure.PictureOf(tile), now.Alone ? string.Empty : now.With.Name), min, room, true, animClock + place * 0.37f,
                Lights(now.Stage.Gives(tile), now.Stage.Mine(tile), now.Alone, 1f, 1f), scale))
            return;
        if (picksFigure.View is { } view)
        {
            var other = now.Alone ? Vector4.Lerp(Theme.Card, Theme.Muted, 0.28f) : now.Theirs(tile);
            Figures.Make(picksFigure.Shape, view, animClock + place * 0.37f, room, scale, new FigureLook(now.Mine(tile), other, Vector4.Lerp(Theme.Card, Vector4.Lerp(Theme.Muted, Theme.Blue, 0.2f), 0.38f), now.Stage.Mine(tile)));
            picksFigure.Shape.Draw(list, min, room);
        }
    }

    private readonly AnimFigure picksFigure = new();

    /// <summary> One setting: its name, and every option on a line of its own. A ring for one of them at a time, a box for as many as one likes. </summary>
    private void DrawPicks(in AnimNow now, AnimTile tile, AnimSetting setting, float scale)
    {
        var list = ImGui.GetWindowDrawList();
        var (wide, line) = (ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeight());
        var min = ImGui.GetCursorScreenPos();
        list.AddLine(min + new Vector2(4f * scale, 3f * scale), min + new Vector2(wide - 4f * scale, 3f * scale), Theme.U32(Theme.Line, 0.7f));
        ImGui.PushID(setting.At);
        ImGui.Dummy(new Vector2(wide, line + 12f * scale));
        if (ImGui.IsItemHovered())
            Said(setting.Name, setting.Description, wide - 8f * scale);
        list.AddText(min + new Vector2(4f, 8f) * scale, Theme.U32(Theme.Muted), Ui.Fit(setting.Name, wide - 8f * scale));

        var size = new Vector2(wide, line + 7f * scale);
        foreach (var option in setting.Options)
        {
            var at = ImGui.GetCursorScreenPos();
            ImGui.PushID(option.At);
            if (ImGui.InvisibleButton("option", size) && (setting.Many || !option.On) && !SecondClick)
                animPicksNot = (now.Stage.Pick(tile, setting, option), ImGui.GetTime() + 8.0);
            var hovered = ImGui.IsItemHovered();
            ImGui.PopID();
            if (hovered)
                Said(option.Name, option.Description, wide - 31f * scale);
            AnimSeen?.Options.Add((setting.Name, option.Name, option.On, at + size * 0.5f));
            if (!ImGui.IsRectVisible(at, at + size))
                continue;

            if (hovered || option.On && !setting.Many)
                list.AddRectFilled(at, at + size, Theme.U32(hovered ? Theme.RaisedHover : Theme.Raised), 5f * scale);
            Mark(list, at + new Vector2(13f * scale, size.Y * 0.5f), setting.Many, option.On, scale);
            list.AddText(new Vector2(MathF.Round(at.X + 26f * scale), MathF.Round(at.Y + (size.Y - line) * 0.5f)), Theme.U32(option.On || hovered ? Theme.Text : Theme.Muted), Ui.Fit(option.Name, wide - 31f * scale));
        }

        ImGui.PopID();
        ImGui.Dummy(new Vector2(wide, 2f * scale));

        // The whole name where it was cut, and what the mod's author says of it.
        static void Said(string name, string description, float room)
        {
            var whole = ImGui.CalcTextSize(name).X > room ? name : string.Empty;
            var words = description.Length > MostSaid ? $"{description[..MostSaid]}\u2026" : description;
            if (whole.Length + words.Length > 0)
                Ui.Tooltip(whole, words, string.Empty);
        }
    }

    internal static void Mark(ImDrawListPtr list, Vector2 middle, bool box, bool on, float scale)
    {
        var half = 5f * scale;
        if (!box)
        {
            list.AddCircle(middle, half, Theme.U32(on ? Theme.Pink : Theme.Faint), 20, 1.3f * scale);
            if (on)
                list.AddCircleFilled(middle, half * 0.52f, Theme.U32(Theme.Pink), 16);
            return;
        }

        if (!on)
        {
            list.AddRect(middle - new Vector2(half), middle + new Vector2(half), Theme.U32(Theme.Faint), 2.5f * scale, ImDrawFlags.None, 1.3f * scale);
            return;
        }

        list.AddRectFilled(middle - new Vector2(half), middle + new Vector2(half), Theme.U32(Theme.Pink), 2.5f * scale);
        Ui.IconAt(list, FontAwesomeIcon.Check, middle, Theme.U32(Theme.OnAccent), 0.5f);
    }
}
