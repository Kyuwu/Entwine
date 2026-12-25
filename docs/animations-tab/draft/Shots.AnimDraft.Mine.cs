using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> THE WALL: one line that says who, and under it nothing but previews. The tile clicked is the player: a click plays it, a click stops it. </summary>
internal sealed class WallDraft : AnimDraft
{
    private enum Start { AtOnce, AskedFirst, SummonedFirst, Alone }

    private sealed record Person(string Name, Start Start)
    {
        public string First => Name.Split(' ')[0];

        /// <summary> What the menu says behind the name; nothing for somebody who starts at once. </summary>
        public string Note => Start switch { Start.AskedFirst => "Has to say yes", Start.SummonedFirst => "Will be summoned", _ => string.Empty };
    }

    private static readonly Person[] People = [new("Lina Faye", Start.AtOnce), new("Mira Sol", Start.AskedFirst), new("Tali Moon", Start.SummonedFirst), new("Just me", Start.Alone)];

    /// <summary> The previews in the order of the wall, the ones with a heart first. Sorted as the tab opens, so a heart never moves a tile under the mouse. </summary>
    private readonly Figures.Preview[] wall;
    private readonly HashSet<string> hearts;

    private Person with;
    private string playing;
    private bool waiting;
    private bool searching;
    private bool focus;
    private string search;
    private float? scrollTo;
    private readonly HashSet<string> swapped = new(StringComparer.Ordinal);

    protected override string? HeaderWords => playing.Length == 0 ? null : waiting ? $"Waiting for {with.First}" : with.Start == Start.Alone ? playing : $"{playing} with {with.Name}";

    public WallDraft(FakeGame game, string who = "Lina Faye", string playing = "", bool waiting = false, string? search = null, float scroll = 0f, bool none = false) : base(game)
    {
        hearts = new HashSet<string>(StringComparer.Ordinal) { "Slow dance", "Hand in hand" };
        wall = none ? [] : Figures.All.OrderBy(preview => hearts.Contains(preview.Name) ? 0 : 1).ToArray();
        with = Array.Find(People, person => person.Name == who)!;
        (this.playing, this.waiting) = (playing, waiting);
        (searching, this.search) = (search != null, search ?? string.Empty);
        scrollTo = scroll > 0f ? scroll : null;
    }

    /// <summary> The one thing a click on a tile does: play it. The one that plays already goes on, so a double click never stops it again. </summary>
    private void Click(string name)
    {
        if (playing == name)
            return;
        waiting = with.Start is Start.AskedFirst or Start.SummonedFirst && (playing.Length == 0 || waiting);
        playing = name;
    }

    protected override void DrawBody()
    {
        DrawLine();
        DrawWall();
    }

    // ---- the line ----

    /// <summary> "Me and Lina Faye" in the colours the two have in every preview, and the search at the other end. </summary>
    private void DrawLine()
    {
        var scale = Theme.Scale;
        var list = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var frame = ImGui.GetFrameHeight();
        var right = searching ? MathF.Min(150f * scale, width * 0.32f) : frame;
        var end = waiting ? "Cancel" : "Stop";
        var stopWide = playing.Length > 0 ? Ui.ButtonWidth(end, FontAwesomeIcon.Stop) + 6f * scale : 0f;

        var pad = 9f * scale;
        var alone = with.Start == Start.Alone;
        var (me, and) = alone ? (with.Name, string.Empty) : ("Me", " and ");
        var (meWide, andWide) = (ImGui.CalcTextSize(me).X, ImGui.CalcTextSize(and).X);
        var arrow = 20f * scale;
        var name = alone ? string.Empty : Ui.Fit(with.Name, width - right - stopWide - meWide - andWide - pad * 2f - arrow - 12f * scale);
        var size = new Vector2(pad * 2f + meWide + andWide + ImGui.CalcTextSize(name).X + arrow, frame);
        if (ImGui.InvisibleButton("with", size))
            ImGui.OpenPopup("who");
        var lit = ImGui.IsItemHovered() || ImGui.IsPopupOpen("who");
        list.AddRectFilled(min, min + size, Theme.U32(lit ? Theme.RaisedHover : Theme.Raised), ImGui.GetStyle().FrameRounding);

        var at = new Vector2(min.X + pad, min.Y + (frame - ImGui.GetTextLineHeight()) * 0.5f);
        list.AddText(at, Theme.U32(Theme.Blue), me);
        list.AddText(at + new Vector2(meWide, 0f), Theme.U32(Theme.Muted), and);
        list.AddText(at + new Vector2(meWide + andWide, 0f), Theme.U32(Theme.Pink), name);
        Ui.IconAt(list, FontAwesomeIcon.ChevronDown, new Vector2(min.X + size.X - pad - 5f * scale, min.Y + frame * 0.5f), Theme.U32(Theme.Muted), 0.62f);
        DrawWho(min + new Vector2(0f, frame + 4f * scale));

        if (playing.Length > 0)
        {
            ImGui.SetCursorScreenPos(new Vector2(min.X + width - right - stopWide, min.Y));
            if (Ui.Button(end, waiting ? FontAwesomeIcon.Times : FontAwesomeIcon.Stop, primary: !waiting))
                (playing, waiting) = (string.Empty, false);
        }

        ImGui.SetCursorScreenPos(new Vector2(min.X + width - right, min.Y));
        if (!searching)
        {
            if (Ui.IconButton("search", FontAwesomeIcon.Search, "Search"))
                (searching, focus) = (true, true);
        }
        else
        {
            var field = ImGui.GetCursorScreenPos();
            list.AddRectFilled(field, field + new Vector2(right, frame), Theme.U32(Theme.Raised), ImGui.GetStyle().FrameRounding);
            Ui.IconAt(list, FontAwesomeIcon.Search, field + new Vector2(14f * scale, frame * 0.5f), Theme.U32(Theme.Muted), 0.8f);
            ImGui.SetCursorScreenPos(field + new Vector2(18f * scale, 0f));
            ImGui.SetNextItemWidth(right - 18f * scale - frame);
            ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
            if (focus)
                ImGui.SetKeyboardFocusHere();
            focus = false;
            ImGui.InputTextWithHint("##search", "Search", ref search, 48);
            ImGui.PopStyleColor();
            ImGui.SetCursorScreenPos(field + new Vector2(right - frame, 0f));
            if (Ui.IconButton("close", FontAwesomeIcon.Times))
                (searching, search) = (false, string.Empty);
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, frame));
    }

    /// <summary> Everybody it can be played with, the nearest first. </summary>
    private void DrawWho(Vector2 at)
    {
        var scale = Theme.Scale;
        ImGui.SetNextWindowPos(at);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(5f, 5f) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0f, 2f * scale));
        if (ImGui.BeginPopup("who"))
        {
            var list = ImGui.GetWindowDrawList();
            var size = new Vector2(252f * scale, ImGui.GetFrameHeight());
            foreach (var person in People)
            {
                var min = ImGui.GetCursorScreenPos();
                if (ImGui.InvisibleButton(person.Name, size))
                {
                    if (person != with)
                        (with, playing, waiting) = (person, string.Empty, false);
                    ImGui.CloseCurrentPopup();
                }

                if (ImGui.IsItemHovered() || person == with)
                    list.AddRectFilled(min, min + size, Theme.U32(ImGui.IsItemHovered() ? Theme.RaisedHover : Theme.Raised), 6f * scale);
                var y = min.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f;
                Ui.IconAt(list, person.Start == Start.AskedFirst ? FontAwesomeIcon.Handshake : person.Start == Start.Alone ? FontAwesomeIcon.User : FontAwesomeIcon.Walking,
                    new Vector2(min.X + 17f * scale, min.Y + size.Y * 0.5f), Theme.U32(Theme.Muted), 0.72f);
                list.AddText(new Vector2(min.X + 32f * scale, y), Theme.U32(person != with ? Theme.Text : person.Start == Start.Alone ? Theme.Blue : Theme.Pink), person.Name);
                list.AddText(new Vector2(min.X + size.X - 9f * scale - ImGui.CalcTextSize(person.Note).X, y), Theme.U32(Theme.Muted), person.Note);
            }

            ImGui.EndPopup();
        }

        ImGui.PopStyleVar(2);
    }

    // ---- the wall ----

    private void DrawWall()
    {
        var scale = Theme.Scale;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("wall", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
            DrawTiles(scale);
        ImGui.EndChild();
    }

    private void DrawTiles(float scale)
    {
        if (scrollTo is { } to)
            ImGui.SetScrollY(to * scale);

        var list = ImGui.GetWindowDrawList();
        var from = ImGui.GetCursorScreenPos();
        var gap = 4f * scale;
        var (across, tile) = Measure(ImGui.GetWindowWidth(), gap, scale);
        var room = across * (tile.X + gap) - gap;

        // Searching never takes away the one that plays, or there would be nothing to stop it with.
        var found = search.Length == 0 ? wall : Array.FindAll(wall, preview => preview.Name == playing || preview.Name.Contains(search, StringComparison.OrdinalIgnoreCase));
        var top = ImGui.GetWindowPos().Y;
        var bottom = top + ImGui.GetWindowHeight();
        Vector2 Place(int i) => from + new Vector2(i % across * (tile.X + gap), i / across * (tile.Y + gap));

        // The one that plays keeps its place like any other: Stop is on the line above, which never scrolls.
        var on = Array.FindIndex(found, preview => preview.Name == playing);
        var onAt = Vector2.Zero;
        var (onHovered, onHeart) = (false, false);
        if (on >= 0)
        {
            onAt = Place(on);
            (onHovered, onHeart) = Mouse(found[on], onAt, tile, scale);
        }

        if (found.Length == 0)
        {
            var words = wall.Length == 0 ? "No animations for two in your mods yet" : "Nothing found";
            list.AddText(from + new Vector2(MathF.Round((ImGui.GetWindowWidth() - ImGui.CalcTextSize(words).X) * 0.5f), 40f * scale), Theme.U32(Theme.Muted), words);
        }

        for (var i = 0; i < found.Length; i++)
        {
            var min = Place(i);
            if (i == on || min.Y > bottom || min.Y + tile.Y < top)
                continue;

            var (hovered, heart) = Mouse(found[i], min, tile, scale);
            DrawTile(list, min, min + tile, found[i], i, hovered, heart, scale);
        }

        if (on >= 0 && onAt.Y < bottom && onAt.Y + tile.Y > top)
            DrawOn(list, onAt, onAt + tile, found[on], on, onHovered, onHeart, scale);

        if (ImGui.GetScrollY() > 1f)
        {
            var (clear, dark) = (Theme.U32(Theme.Window with { W = 0f }), Theme.U32(Theme.Window with { W = 0.9f }));
            list.AddRectFilledMultiColor(new Vector2(from.X, top), new Vector2(from.X + room, top + 22f * scale), dark, dark, clear, clear);
        }

        // More below fades out.
        if (ImGui.GetScrollY() < ImGui.GetScrollMaxY() - 1f)
        {
            var (clear, dark) = (Theme.U32(Theme.Window with { W = 0f }), Theme.U32(Theme.Window with { W = 0.9f }));
            list.AddRectFilledMultiColor(new Vector2(from.X, bottom - 30f * scale), new Vector2(from.X + room, bottom), clear, clear, dark, dark);
        }

        ImGui.SetCursorScreenPos(from);
        var rows = (found.Length + across - 1) / across;
        ImGui.Dummy(new Vector2(room, MathF.Max(0f, rows * (tile.Y + gap) - gap)));
    }

    /// <summary> How many tiles go side by side and how large each is. By the whole wall, so they keep their size while a search leaves only a few. </summary>
    private (int Across, Vector2 Tile) Measure(float width, float gap, float scale)
    {
        var across = Math.Max(2, (int)((width - ImGui.GetStyle().ScrollbarSize - 5f * scale + gap) / (126f * scale + gap)));
        var rows = (wall.Length + across - 1) / across;
        Vector2 Size(float room) => new(MathF.Floor((room - gap * (across - 1)) / across), MathF.Floor((room - gap * (across - 1)) / across * Tall));
        var tile = Size(width);
        return (across, rows * (tile.Y + gap) - gap <= ImGui.GetWindowHeight() ? tile : Size(width - ImGui.GetStyle().ScrollbarSize - 5f * scale));
    }

    private const float Tall = 1.2f;

    private static Vector2 HeartAt(Vector2 min, Vector2 max, float scale) => new(max.X - 13f * scale, min.Y + 13f * scale);

    /// <summary> The mouse over one tile: whether it rests on it, and on its heart. The heart is asked first, so it is not a click on the tile. </summary>
    private (bool Hovered, bool Heart) Mouse(Figures.Preview preview, Vector2 min, Vector2 tile, float scale)
    {
        ImGui.PushID(preview.Name);
        var half = new Vector2(12f * scale);
        var heart = false;
        if (!waiting || preview.Name != playing)
        {
            ImGui.SetCursorScreenPos(HeartAt(min, min + tile, scale) - half);
            if (ImGui.InvisibleButton("heart", half * 2f) && !hearts.Remove(preview.Name))
                hearts.Add(preview.Name);
            heart = ImGui.IsItemHovered();
        }

        ImGui.SetCursorScreenPos(min);
        if (ImGui.InvisibleButton("tile", tile))
            Click(preview.Name);
        var hovered = ImGui.IsItemHovered() || heart;
        ImGui.PopID();
        return (hovered, heart);
    }

    private static float StripHeight(float scale) => ImGui.GetTextLineHeight() + 9f * scale;

    /// <summary> A tile at rest: the pair with its name under it, in a strip of its own, so the pair is as large in every state. </summary>
    private void DrawTile(ImDrawListPtr list, Vector2 min, Vector2 max, Figures.Preview preview, int place, bool hovered, bool heart, float scale)
    {
        list.AddRectFilled(min, max, Theme.U32(hovered ? Theme.Raised : Theme.Card), 6f * scale);
        var quiet = playing.Length > 0 && !hovered;
        Pair(list, min, max - new Vector2(0f, StripHeight(scale) - 4f * scale), preview, place, 1f, quiet ? 0.78f : 1f, scale);
        Strip(list, min, max, null, preview.Name, hovered ? Theme.Text : Theme.Muted, scale);
        if (hovered || hearts.Contains(preview.Name))
            Heart(list, min, max, preview, heart, false, scale);
    }

    /// <summary> The tile that plays: framed in the two colours, with Stop on it. While the other one has not said yes only the user's half is lit. </summary>
    private void DrawOn(ImDrawListPtr list, Vector2 min, Vector2 max, Figures.Preview preview, int place, bool hovered, bool heart, float scale)
    {
        var other = waiting ? Theme.Line : with.Start == Start.Alone ? Theme.Blue : Theme.Pink;
        var edge = new Vector2(2f * scale);
        var (left, right) = (Theme.U32(Vector4.Lerp(Theme.Card, Theme.Blue, 0.15f)), Theme.U32(Vector4.Lerp(Theme.Card, other, waiting ? 0.35f : 0.15f)));
        list.AddRectFilled(min, max, Theme.U32(Theme.Card), 6f * scale);
        list.AddRectFilledMultiColor(min + edge, max - edge, left, right, right, left);
        var strip = StripHeight(scale);
        Pair(list, min, max - new Vector2(0f, strip - 4f * scale), preview, place, waiting ? 0.25f : 1f, 1f, scale);
        Strip(list, min, max, null, waiting ? $"Waiting for {with.First}" : preview.Name, Theme.Text, scale);
        if (!waiting && with.Start != Start.Alone)
        {
            // The parts the wrong way round: one small sign on the one that plays, and nowhere else.
            var at = min + new Vector2(13f * scale);
            var half = new Vector2(12f * scale);
            var over = ImGui.IsMouseHoveringRect(at - half, at + half);
            Ui.IconAt(list, FontAwesomeIcon.ExchangeAlt, at, Theme.U32(over ? Theme.Text : Theme.Muted), 0.72f);
            if (over)
                Ui.Tooltip("Swap");
            if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !swapped.Remove(preview.Name))
                swapped.Add(preview.Name);
        }

        if (!waiting && (hovered || hearts.Contains(preview.Name)))
            Heart(list, min, max, preview, heart, false, scale);

        Ui.Glow(list, min, max, 6f * scale, Theme.Blend(waiting ? 1f : 0.5f), waiting ? 0.35f : 0.8f, 3);
        Frame(list, min, max, Theme.Blue, other, scale);
    }

    /// <summary> A line round a tile that goes from one colour on the left to another on the right. </summary>
    private static void Frame(ImDrawListPtr list, Vector2 min, Vector2 max, Vector4 left, Vector4 right, float scale)
    {
        const int steps = 24;
        float Slice(int i) => MathF.Round(min.X + (max.X - min.X) * i / steps);
        var edge = 2f * scale;
        for (var i = 0; i < steps; i++)
        {
            var t = Math.Clamp((i + 0.5f) / steps * 1.6f - 0.3f, 0f, 1f);
            list.PushClipRect(new Vector2(Slice(i), min.Y), new Vector2(Slice(i + 1), max.Y), true);
            list.AddRect(min + new Vector2(edge * 0.5f), max - new Vector2(edge * 0.5f), Theme.U32(Vector4.Lerp(left, right, t)), 5f * scale, ImDrawFlags.None, edge);
            list.PopClipRect();
        }
    }

    /// <summary> The words at the foot of a tile: what a click on it does. </summary>
    private static void Strip(ImDrawListPtr list, Vector2 min, Vector2 max, FontAwesomeIcon? icon, string words, Vector4 ink, float scale)
    {
        var strip = StripHeight(scale);
        var mark = icon != null ? 15f * scale : 0f;
        var shown = Ui.Fit(words, max.X - min.X - 12f * scale - mark);
        var size = ImGui.CalcTextSize(shown);
        var x = MathF.Round((min.X + max.X - size.X - mark) * 0.5f);
        if (icon is { } glyph)
            Ui.IconAt(list, glyph, new Vector2(x + 5f * scale, max.Y - strip * 0.5f), Theme.U32(ink), 0.62f);
        list.AddText(new Vector2(x + mark, MathF.Round(max.Y - strip + (strip - size.Y) * 0.5f)), Theme.U32(ink), shown);
    }

    private void Heart(ImDrawListPtr list, Vector2 min, Vector2 max, Figures.Preview preview, bool hovered, bool quiet, float scale)
    {
        var kept = hearts.Contains(preview.Name);
        Ui.IconAt(list, FontAwesomeIcon.Heart, HeartAt(min, max, scale), Theme.U32(kept ? Theme.Pink : hovered ? Theme.Text : Theme.Faint, quiet ? 0.4f : 1f), 0.72f);
    }

    // ---- the pair in a tile ----

    /// <summary> Draws a pair as large as a box lets it be, in the middle of it. <paramref name="theirs"/> is how much of the other one is there: a faint one has not come yet. <paramref name="lit"/> dims both; the bones stay solid. </summary>
    private void Pair(ImDrawListPtr list, Vector2 min, Vector2 max, Figures.Preview preview, int place, float theirs, float lit, float scale)
    {
        var fit = FitOf(preview);
        var room = max - min - new Vector2(14f, 10f) * scale;
        var each = MathF.Min(MathF.Min(room.X / fit.Size.X, room.Y / fit.Size.Y), room.Y / 1.35f);
        var middle = (min + max) * 0.5f - new Vector2(fit.Middle.X, -fit.Middle.Y) * each;
        var half = new Vector2(Wide * 0.5f * each);
        list.PushClipRect(min, max, true);
        Figures.Draw(list, middle - half, middle + half, fit.Preview, Clock + place * 0.37f, Side(!swapped.Contains(preview.Name)), Side(swapped.Contains(preview.Name)));

        // Alone the other one is an empty grey place: nobody, not somebody still to come.
        Vector4 Side(bool mine) => mine ? Vector4.Lerp(Theme.Card, Theme.Blue, lit) : with.Start == Start.Alone ? Vector4.Lerp(Theme.Card, Theme.Muted, 0.28f) : Vector4.Lerp(Theme.Card, Theme.Pink, lit * theirs);
        list.PopClipRect();
    }

    /// <summary> The view every pair is drawn in, in metres: far wider than the tile, so nothing is cut before the tile's own edge. </summary>
    private const float Wide = 6f;

    private readonly record struct Fitted(Figures.Preview Preview, Vector2 Middle, Vector2 Size);

    private static readonly Dictionary<string, Fitted> Fits = new(StringComparer.Ordinal);

    /// <summary> How much room a pair takes over the seconds it moves, seen from its own side: in metres round the middle of its view. </summary>
    private static Fitted FitOf(Figures.Preview preview)
    {
        if (Fits.TryGetValue(preview.Name, out var known))
            return known;

        var (sinY, cosY) = MathF.SinCos(preview.Round);
        var (sinP, cosP) = MathF.SinCos(preview.High);
        var back = new Vector3(sinY * cosP, sinP, cosY * cosP);
        var right = Vector3.Normalize(Vector3.Cross(-back, Vector3.UnitY));
        var up = Vector3.Cross(right, -back);
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        void Take(Vector3 point)
        {
            var from = point - new Vector3(0f, preview.Middle, 0f);
            var seen = new Vector2(Vector3.Dot(from, right), Vector3.Dot(from, up)) * (5.2f / (5.2f - Vector3.Dot(from, back)));
            (low, high) = (Vector2.Min(low, seen), Vector2.Max(high, seen));
        }

        for (var k = 0; k < 24; k++)
        {
            var (a, b) = preview.At(k * 0.17f);
            foreach (var pose in new[] { a, b })
            {
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, pose.Yaw * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pose.Lean * MathF.PI / 180f)
                    * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -pose.Tilt * MathF.PI / 180f);
                Take(pose.Hips);
                Take(pose.Hips + Vector3.Transform(new Vector3(0f, 0.79f, 0f), turn));
                Take(pose.HandL);
                Take(pose.HandR);
                Take(pose.FootL);
                Take(pose.FootR);
                if (MathF.Abs(pose.Lean) > 60f)
                    continue;
                var toes = Vector3.Transform(new Vector3(0f, -0.03f, 0.15f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, pose.Yaw * MathF.PI / 180f));
                Take(pose.FootL + toes);
                Take(pose.FootR + toes);
            }
        }

        return Fits[preview.Name] = new Fitted(preview with { Wide = Wide }, (low + high) * 0.5f, high - low + new Vector2(0.08f));
    }
}
