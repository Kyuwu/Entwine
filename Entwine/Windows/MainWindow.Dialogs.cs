using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Dialogs;

namespace Entwine.Windows;

/// <summary> The Dialogs tab: a list of the user's dialogues, and a page behind each with its boxes as cards. </summary>
internal sealed partial class MainWindow
{
    private const string PlayLabel = "Play", StopLabel = "Stop", AddBoxLabel = "Add a box", AsTextLabel = "As text", LooksRow = "Look", StaysRow = "How long", BoxesRow = "Boxes from", DialogSizeRow = "Size on screen";
    private const string DialogHint = "A click goes on, a drag moves the box, a right click ends it.";
    private static readonly string MostFits = $"At most {Dialogue.MostBoxes} boxes, and {DialogBox.TextMost} letters in each: what is over is left out.";
    private static readonly string PasteHelp = $"Makes one of the text you copied, such as a friend's.\nOne box on each line, like this: Mira: Hello there. [3s]\n{MostFits}";
    private static readonly string ScriptHelp = $"One box on each line: Name: what they say. Behind it [3s] for so many seconds or [click] to wait. (shout) behind the name takes another look. A line that begins with a space goes on in the same box. {MostFits}";
    private static readonly string[] StaysLabels = ["To read", "Seconds", "Until a click"], BoxesLabels = ["The game", "My UI mod"];

    private readonly TopicPages dialogPages = new() { BackTip = "Back to the list." };
    private Dialogue? dialogOpen;
    private int boxOpen, boxDragged = -1;

    // A box that was just opened: where it was on the screen, and for how many frames it is still kept there.
    private (int Box, float Y, int Frames) boxStays;
    private string? scriptText;
    private long pastedNothingAt;

    // Until when the top of the page says that a text was too long: while it is being written, and for a while after.
    private long leftOutUntil;
    private const long LeftOutFor = 10_000;

    /// <summary> For the checks only: while not null, everything on this tab adds what it is and where. </summary>
    internal static List<(string What, Vector2 At)>? DialogsSeen { get; set; }

    private static void DialogSeen(string what) => DialogsSeen?.Add((what, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f));

    /// <summary> Opens the page of a dialogue, or the list with none. A text not used yet stays while it is the same dialogue. </summary>
    internal void ShowDialogue(Dialogue? one)
    {
        if (one != null && one != dialogOpen)
            (scriptText, leftOutUntil) = (null, 0);
        (dialogOpen, boxOpen, boxDragged, boxStays) = (one ?? dialogOpen, 0, -1, default);
        dialogPages.Open = one != null ? Topic.Dialogue : Topic.Home;
    }

    private void DrawDialoguesTab()
    {
        if (plugin.Dialogs is not { } service)
            return;

        var all = service.All;
        if (dialogOpen == null || !all.Contains(dialogOpen))
        {
            (dialogOpen, scriptText, leftOutUntil) = (all.Count > 0 ? all[0] : null, null, 0);
            if (dialogPages.Open == Topic.Dialogue)
                dialogPages.Open = Topic.Home;
            if (dialogPages.Shown == Topic.Dialogue)
                dialogPages.Jump();
        }

        ReadOnlySpan<Topic> pages = [Topic.Dialogue];
        dialogPages.Follow(dialogOpen != null ? pages : [], []);
        DrawDialogPage(service, dialogPages.Shown);
        if (!dialogPages.BeginNext(out var next))
            return;

        DrawDialogPage(service, next);
        dialogPages.EndNext();
    }

    private void DrawDialogPage(DialogService service, Topic shown)
    {
        if (shown == Topic.Home || Ui.AllMoreOpen)
            DrawDialogList(service);
        if ((shown == Topic.Dialogue || Ui.AllMoreOpen) && dialogOpen is { } one)
            DrawDialogue(service, one);
    }

    // ---- the list ----

    private void DrawDialogList(DialogService service)
    {
        var (scale, spacing, all) = (Theme.Scale, ImGui.GetStyle().ItemSpacing, service.All);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(spacing.X, 6f * scale));
        if (all.Count == 0)
        {
            if (Ui.BeginCard("no-dialogues"))
            {
                Ui.Heading(FontAwesomeIcon.CommentDots, "Your own dialogues");
                Ui.Wrapped("Make somebody say something in the game's own talk boxes: who, what, and for how long. Nice for pictures, videos and small stories.", Theme.Muted);
            }

            Ui.EndCard();
        }

        for (var i = 0; i < all.Count; i++)
        {
            var one = all[i];
            var plays = service.IsPlaying(one);
            ImGui.PushID(one.Id);
            var (opens, pressed, _) = WhoRow(new WhoFace(one.Title, FontAwesomeIcon.CommentDots, plays ? Theme.Pink : Theme.Blue, true),
                new WhoState(plays ? "plays now" : LastsWords(one), "Click for its boxes.", plays ? Theme.Pink : Theme.Muted, Theme.Faint), false, one.Boxes.Count == 0 ? string.Empty : plays ? StopLabel : PlayLabel,
                plays ? "Ends it." : DialogHint);
            ImGui.PopID();
            if (pressed)
                service.Flip(one, "the list");
            else if (opens)
                ShowDialogue(one);
        }

        var full = all.Count >= Dialogue.MostSaved;
        ImGui.BeginDisabled(full);
        if (Ui.Button("New", FontAwesomeIcon.Plus, tooltip: full ? $"{Dialogue.MostSaved} can be saved." : "A new dialogue, with a first box to change.") && service.New() is { } made)
            ShowDialogue(made);
        DialogSeen("New");
        ImGui.SameLine(0f, 6f * scale);
        if (Ui.Button("Paste", FontAwesomeIcon.Paste, tooltip: PasteHelp))
        {
            if (service.FromText(ImGui.GetClipboardText(), out var leftOut) is { } pasted)
            {
                ShowDialogue(pasted);
                leftOutUntil = leftOut ? Environment.TickCount64 + LeftOutFor : 0;
            }
            else
            {
                pastedNothingAt = Environment.TickCount64;
            }
        }

        DialogSeen("Paste");
        ImGui.EndDisabled();
        if (pastedNothingAt != 0 && Environment.TickCount64 - pastedNothingAt < 4000)
        {
            ImGui.SameLine(0f, 10f * scale);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Warn, "There is no text to paste.");
        }

        ImGui.PopStyleVar();
        if (all.Count == 0)
            return;

        Ui.RowLine();
        var size = Config.DialogSize * 100f;
        Ui.NotUsual = MathF.Abs(Config.DialogSize - 1f) > 0.004f;
        if (Ui.SliderRow(DialogSizeRow, $"How large the box is over the game. {DialogHint}", ref size, 60f, 160f, "%.0f %%", 100f, out var done))
            Config.DialogSize = Math.Clamp(size / 100f, 0.6f, 1.6f);
        if (done)
            Config.Save();
    }

    /// <summary> "3 boxes, 11 seconds". </summary>
    private string LastsWords(Dialogue one)
    {
        if (one.Boxes.Count == 0)
            return "no boxes yet";

        var (seconds, waits) = one.Lasts();
        return LastsText(one.Boxes.Count, (int)MathF.Round(seconds), waits);
    }

    private static readonly Dictionary<(int, int, bool), string> lastsTexts = new();

    private static string LastsText(int boxes, int seconds, bool waits)
    {
        if (lastsTexts.TryGetValue((boxes, seconds, waits), out var known))
            return known;
        if (lastsTexts.Count > 300)
            lastsTexts.Clear();
        return lastsTexts[(boxes, seconds, waits)] = $"{(boxes == 1 ? "1 box" : $"{boxes} boxes")}, {(waits ? "waits for a click" : seconds == 1 ? "1 second" : $"{seconds} seconds")}";
    }

    // ---- one of them ----

    private void DrawDialogue(DialogService service, Dialogue one)
    {
        var scale = Theme.Scale;
        ImGui.PushID(one.Id);
        if (Ui.BeginCard("dialogue-top", Theme.Pink))
            DrawDialogTop(service, one);
        Ui.EndCard();

        if (scriptText != null)
        {
            DrawDialogScript(service, one);
            ImGui.PopID();
            return;
        }

        boxOpen = Math.Clamp(boxOpen, 0, Math.Max(one.Boxes.Count - 1, 0));
        boxPlaces.Clear();
        for (var i = 0; i < one.Boxes.Count; i++)
        {
            // How the open one will look, right above it.
            if (i == boxOpen)
                DrawDialogPreview(service, one);
            var top = ImGui.GetCursorScreenPos().Y;
            ImGui.PushID(i);
            var gone = DrawDialogBox(service, one, i);
            ImGui.PopID();
            boxPlaces.Add((top, ImGui.GetCursorScreenPos().Y));
            if (!gone)
                continue;

            one.Boxes.RemoveAt(i);
            boxOpen = Math.Min(boxOpen, Math.Max(one.Boxes.Count - 1, 0));
            service.Save();
            break;
        }

        MoveDragged(service, one);
        KeepOpened();

        var full = one.Boxes.Count >= Dialogue.MostBoxes;
        ImGui.BeginDisabled(full);
        if (Ui.Button(AddBoxLabel, FontAwesomeIcon.Plus, tooltip: full ? $"{Dialogue.MostBoxes} boxes at the most." : "One more at the end, with the same name and look."))
        {
            var last = one.Boxes.Count > 0 ? one.Boxes[^1] : new DialogBox();
            one.Boxes.Add(new DialogBox { Name = last.Name, Look = last.Look, FromMod = last.FromMod, Stays = last.Stays, Seconds = last.Seconds });
            OpenBox(one.Boxes.Count - 1, ImGui.GetItemRectMin().Y);
            service.Save();
        }

        DialogSeen(AddBoxLabel);
        ImGui.EndDisabled();
        ImGui.SameLine(0f, 6f * scale);
        if (Ui.Button(AsTextLabel, FontAwesomeIcon.AlignLeft, tooltip: "All of it as text: quick to write, and to copy to a friend."))
            (scriptText, leftOutUntil) = (DialogScript.Write(one), 0);
        DialogSeen(AsTextLabel);
        ImGui.SameLine(0f, 6f * scale);
        DrawDialogKey(one);
        if (DeleteButton(one, "Deletes this dialogue with all its boxes."))
            service.Remove(one);
        DialogSeen("Delete");
        ImGui.PopID();
    }

    private void DrawDialogTop(DialogService service, Dialogue one)
    {
        var (scale, frame) = (Theme.Scale, ImGui.GetFrameHeight());
        if (Ui.IconButton("back", FontAwesomeIcon.ChevronLeft, dialogPages.BackTip))
            dialogPages.Back();
        DialogSeen("back");
        ImGui.SameLine(0f, 4f * scale);
        var plays = service.IsPlaying(one);
        var button = MathF.Max(Ui.ButtonWidth(PlayLabel, FontAwesomeIcon.Play), Ui.ButtonWidth(StopLabel, FontAwesomeIcon.Stop));
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - button - 8f * scale);
        var title = one.Title;
        if (ImGui.InputTextWithHint("##title", "What it is called", ref title, Room(title, Dialogue.TitleMost)))
        {
            one.Title = title;
            Config.SaveWithNext();
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            one.Title = DialogBox.Clean(one.Title, Dialogue.TitleMost, lines: false).Trim() is { Length: > 0 } named ? named : service.Free("Dialogue");
            service.Save();
        }

        DialogSeen("title");
        ImGui.SameLine(0f, 8f * scale);
        ImGui.BeginDisabled(one.Boxes.Count == 0);
        if (Ui.Button(plays ? StopLabel : PlayLabel, plays ? FontAwesomeIcon.Stop : FontAwesomeIcon.Play, primary: !plays, width: button, tooltip: plays ? "Ends it." : $"Shows it over the game. {DialogHint}"))
            service.Flip(one, "its page");
        DialogSeen("play");
        ImGui.EndDisabled();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + frame + 6f * scale);
        var leftOut = Environment.TickCount64 < leftOutUntil;
        ImGui.TextColored(leftOut ? Theme.Warn : Theme.Muted, leftOut ? "Too long: some of it is left out." : LastsWords(one));
        if (leftOut && ImGui.IsItemHovered())
            Ui.Tooltip(MostFits);
        DialogSeen(leftOut ? "left out" : "lasts");
    }

    /// <summary> The open box as it will be over the game; while this one plays, the box that shows now. </summary>
    private void DrawDialogPreview(DialogService service, Dialogue one)
    {
        var (min, width) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X);
        var fits = MathF.Min(width / DialogDraw.Wide, Theme.Scale);
        var size = new Vector2(width, (DialogDraw.High + 18f) * fits);
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + size, Theme.U32(new Vector4(0.24f, 0.275f, 0.35f, 1f)), 9f * Theme.Scale);
        var player = service.Player;
        var at = min + new Vector2((width - DialogDraw.Wide * fits) * 0.5f, 12f * fits);
        if (service.IsPlaying(one) && player.Box is { } now)
            DialogDraw.Box(list, at, fits, now, player.Letters, 1f, player.Waits, ImGui.GetTime());
        else
            DialogDraw.Box(list, at, fits, one.Boxes[boxOpen], one.Boxes[boxOpen].Text.Length, 1f, one.Boxes[boxOpen].Stays == DialogStays.Click, 0.0);
        ImGui.Dummy(size);
    }

    /// <summary> One box as a card: closed with its first words, open with all there is to set. True when it is deleted. </summary>
    private bool DrawDialogBox(DialogService service, Dialogue one, int i)
    {
        var (scale, box, open, gone) = (Theme.Scale, one.Boxes[i], i == boxOpen, false);
        // The open one is part of the page the search opens, by the page's own name.
        if (!Ui.BeginCard(open ? TopicPages.Card(Topic.Dialogue) : "box", open ? Theme.Pink : null))
        {
            Ui.EndCard();
            return false;
        }

        // The head: the handle to drag it by, who speaks, how it looks and how long it stays.
        var (frame, start) = (ImGui.GetFrameHeight(), ImGui.GetCursorScreenPos());
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.InvisibleButton("move", new Vector2(frame));
        if (ImGui.IsItemActivated())
            boxDragged = i;
        DialogSeen($"move {i}");
        var list = ImGui.GetWindowDrawList();
        Ui.IconAt(list, FontAwesomeIcon.GripVertical, start + new Vector2(frame * 0.5f), Theme.U32(ImGui.IsItemHovered() || boxDragged == i ? Theme.Text : Theme.Faint), 0.85f);
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNs);
            Ui.Tooltip("Drag it to another place.");
        }

        ImGui.SameLine(0f, 4f * scale);
        if (ImGui.InvisibleButton("open", new Vector2(width - frame - 4f * scale, frame)))
            OpenBox(i, start.Y - ImGui.GetStyle().WindowPadding.Y);
        DialogSeen($"box {i}");
        if (ImGui.IsItemHovered() && !open)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            Ui.Tooltip("Click to change it.");
        }

        var stays = StaysWords(box);
        var (line, right) = (start.Y + (frame - ImGui.GetTextLineHeight()) * 0.5f, start.X + width);
        var words = ImGui.CalcTextSize(stays).X;
        list.AddText(new Vector2(right - words, line), Theme.U32(Theme.Muted), stays);
        right -= words + 12f * scale;
        var look = DialogDraw.LookNames[(int)box.Look];
        words = ImGui.CalcTextSize(look).X;
        list.AddText(new Vector2(right - words, line), Theme.U32(Theme.Faint), look);
        right -= words + 12f * scale;
        var left = start.X + frame + 8f * scale;
        list.AddText(new Vector2(left, line), Theme.U32(box.Name.Length > 0 ? Theme.Pink : Theme.Faint), Ui.Fit(box.Name.Length > 0 ? box.Name : "Nobody", right - left));
        if (!open)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(box.Text.Length > 0 ? Theme.Text : Theme.Faint, box.Text.Length > 0 ? Ui.FitLines(box.Text, ImGui.GetContentRegionAvail().X, 2) : "Says nothing yet.");
            ImGui.PopTextWrapPos();
        }
        else
        {
            gone = DrawDialogEdit(service, one, i, box);
        }

        Ui.EndCard();
        return gone;
    }

    private bool DrawDialogEdit(DialogService service, Dialogue one, int i, DialogBox box)
    {
        var scale = Theme.Scale;
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.SetNextItemWidth(width);
        var name = box.Name;
        if (ImGui.InputTextWithHint("##name", "Who speaks. Empty: no name.", ref name, Room(name, DialogBox.NameMost)))
        {
            box.Name = name;
            Config.SaveWithNext();
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
            Kept();
        DialogSeen("name");

        var text = box.Text;
        if (ImGui.InputTextMultiline("##text", ref text, Room(text, DialogBox.TextMost), new Vector2(width, ImGui.GetTextLineHeight() * 3f + ImGui.GetStyle().FramePadding.Y * 2f)) && !Escaped())
        {
            box.Text = text;
            Config.SaveWithNext();
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
            Kept();
        DialogSeen("text");

        // Only for who has a mod of the interface that changes the boxes.
        if (DialogDraw.Modded)
        {
            var from = box.FromMod ? 1 : 0;
            if (Ui.ChoiceRow(BoxesRow, "Your UI mod has other talk boxes than the game: take either, for each box.", ref from, BoxesLabels))
            {
                box.FromMod = from == 1;
                service.Save();
            }

            DialogSeen("from");
        }

        DrawDialogLooks(service, box, width);

        var stays = (int)box.Stays;
        if (Ui.ChoiceRow(StaysRow, "To read: as long as the words need. Seconds: exactly that long. Until a click: it waits, with the little stone.", ref stays, StaysLabels))
        {
            box.Stays = (DialogStays)Math.Clamp(stays, 0, StaysLabels.Length - 1);
            service.Save();
        }

        DialogSeen("stays");
        if (box.Stays == DialogStays.Seconds)
        {
            var seconds = box.Seconds;
            if (Ui.SliderRow("Seconds", "From when it shows until it goes. Ctrl-click types a number.", ref seconds, DialogBox.LeastSeconds, DialogBox.MostSeconds, "%.1f s", 4f, out var done))
                box.Seconds = seconds;
            if (done)
                service.Save();
            DialogSeen("seconds");
        }

        var gone = false;
        ImGui.BeginDisabled(one.Boxes.Count >= Dialogue.MostBoxes);
        if (Ui.Button("Duplicate", FontAwesomeIcon.Clone, tooltip: "One more like this, right behind it."))
        {
            one.Boxes.Insert(i + 1, box.Copy());
            OpenBox(i + 1, ImGui.GetWindowPos().Y);
            service.Save();
        }

        DialogSeen("duplicate");
        ImGui.EndDisabled();
        ImGui.SameLine(0f, 6f * scale);
        if (Ui.Button("Take out", FontAwesomeIcon.Times, tooltip: "Deletes this box."))
            gone = true;
        DialogSeen("take out");
        return gone;

        void Kept()
        {
            box.Sanitize();
            service.Save();
        }
    }

    /// <summary> How much a field may hold: it counts bytes, and letters such as Japanese ones take three. Also for what is pasted right now. </summary>
    internal static int Room(string text, int most)
        => most + Wider(text) + (ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.V) ? Math.Min(Wider(ImGui.GetClipboardText() ?? string.Empty), most * 2) : 0);

    /// <summary> How many more bytes than letters a text has. </summary>
    private static int Wider(string text) => System.Text.Encoding.UTF8.GetByteCount(text) - text.Length;

    /// <summary> Escape left the field just drawn: ImGui then gives back the text from before, and what was typed is kept instead. </summary>
    private static bool Escaped() => ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Escape);

    /// <summary> The nine looks, each as the game draws it: a click takes one. </summary>
    private static void DrawDialogLooks(DialogService service, DialogBox box, float width)
    {
        var (scale, gap) = (Theme.Scale, 5f * Theme.Scale);
        Search.Named(LooksRow, "One of the nine looks the game has for its talk boxes.");
        var size = new Vector2(MathF.Floor((width - gap * 2f) / 3f), 34f * scale);
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        for (var k = 0; k < DialogDraw.LookNames.Length; k++)
        {
            var at = min + new Vector2(k % 3 * (size.X + gap), k / 3 * (size.Y + gap));
            ImGui.SetCursorScreenPos(at);
            ImGui.PushID(k);
            if (ImGui.InvisibleButton("look", size) && box.Look != (DialogLook)k)
            {
                box.Look = (DialogLook)k;
                service.Save();
            }

            ImGui.PopID();
            var (hovered, picked) = (ImGui.IsItemHovered(), box.Look == (DialogLook)k);
            DialogSeen($"look {k}");
            list.AddRectFilled(at, at + size, Theme.U32(new Vector4(0.24f, 0.275f, 0.35f, 1f)), 7f * scale);
            var high = size.Y - 4f * scale;
            var wide = MathF.Min(size.X - 6f * scale, high * DialogDraw.Wide / DialogDraw.High);
            DialogDraw.Empty(list, at + new Vector2((size.X - wide) * 0.5f, 2f * scale), new Vector2(wide, high), (DialogLook)k, box.FromMod);
            list.AddRect(at, at + size, Theme.U32(picked ? Theme.Pink : hovered ? Theme.Muted : Theme.Line), 7f * scale, ImDrawFlags.None, (picked ? 1.8f : 1f) * scale);
            if (hovered)
                Ui.Tooltip(DialogDraw.LookNames[k]);
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, size.Y * 3f + gap * 2f));
    }

    private static readonly Dictionary<float, string> secondsWords = new();

    private static string StaysWords(DialogBox box)
    {
        if (box.Stays == DialogStays.Click)
            return "until a click";

        var seconds = MathF.Round(box.Stays == DialogStays.Seconds ? box.Seconds * 10f : DialogPlayer.LastsFor(box) * 10f) / 10f;
        if (secondsWords.TryGetValue(seconds, out var known))
            return known;
        if (secondsWords.Count > 700)
            secondsWords.Clear();
        return secondsWords[seconds] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{seconds:0.#} s");
    }

    private readonly List<(float Top, float Bottom)> boxPlaces = [];

    /// <summary> Opens a box that is at this height of the screen now, and keeps it there though the one above it closes. </summary>
    private void OpenBox(int which, float y) => (boxOpen, boxStays) = (which, (which, y, 4));

    /// <summary> Scrolls so that the box just opened stays where it was, and all of it can be seen. </summary>
    private void KeepOpened()
    {
        if (boxStays.Frames <= 0)
            return;

        boxStays.Frames--;
        if (boxStays.Box >= boxPlaces.Count || boxOpen != boxStays.Box)
            return;

        // Not in the frame of the click: there it is still closed.
        var ((top, bottom), start, high) = (boxPlaces[boxStays.Box], ImGui.GetWindowPos().Y, ImGui.GetWindowHeight());
        var goes = Math.Max(Math.Min(boxStays.Y, start + high - (bottom - top) - 8f * Theme.Scale), start);
        if (boxStays.Frames < 3 && MathF.Abs(top - goes) > 0.5f)
            ImGui.SetScrollY(Math.Clamp(ImGui.GetScrollY() + top - goes, 0f, ImGui.GetScrollMaxY() + bottom - top));
    }

    /// <summary> A box held by its handle goes where the mouse is: past the middle of the one above or below, the two change places. </summary>
    private void MoveDragged(DialogService service, Dialogue one)
    {
        if (boxDragged < 0)
            return;

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) || boxDragged >= one.Boxes.Count)
        {
            boxDragged = -1;
            service.Save();
            return;
        }

        // Near the upper or the lower edge the page scrolls along.
        var (at, y, edge) = (boxDragged, ImGui.GetMousePos().Y, 34f * Theme.Scale);
        var (start, by) = (ImGui.GetWindowPos().Y, 420f * Theme.Scale * Math.Min(ImGui.GetIO().DeltaTime, 0.1f));
        if (y < start + edge)
            ImGui.SetScrollY(MathF.Max(ImGui.GetScrollY() - by, 0f));
        else if (y > start + ImGui.GetWindowHeight() - edge)
            ImGui.SetScrollY(MathF.Min(ImGui.GetScrollY() + by, ImGui.GetScrollMaxY()));

        var to = at > 0 && at - 1 < boxPlaces.Count && y < Middle(at - 1) ? at - 1 : at + 1 < Math.Min(one.Boxes.Count, boxPlaces.Count) && y > Middle(at + 1) ? at + 1 : at;
        if (to == at)
            return;

        (one.Boxes[at], one.Boxes[to]) = (one.Boxes[to], one.Boxes[at]);
        boxOpen = boxOpen == at ? to : boxOpen == to ? at : boxOpen;
        boxDragged = to;

        float Middle(int which) => (boxPlaces[which].Top + boxPlaces[which].Bottom) * 0.5f;
    }

    /// <summary> Its key: a click starts choosing one, a right click takes it away. </summary>
    private void DrawDialogKey(Dialogue one)
    {
        var (keys, id) = (plugin.Hotkeys, Hotkeys.DialogPrefix + one.Id);
        var (chord, choosing) = (keys.Of(id), keys.Choosing == id);
        if (Ui.Button($"{(choosing ? "Press a key..." : chord == null ? "Key" : Hotkeys.Words(chord))}###key", FontAwesomeIcon.Keyboard, primary: choosing,
                tooltip: choosing ? "Press the key now. Esc or a click stops." : chord == null ? "Click, then press a key: it plays this one." : "This key plays it. Click for another one, right-click for none."))
            keys.Choose(id);
        if (chord != null && ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            keys.Clear(id);
        DialogSeen("key");
    }

    /// <summary> All of it as text, in place of the cards. </summary>
    private void DrawDialogScript(DialogService service, Dialogue one)
    {
        var scale = Theme.Scale;
        if (Ui.BeginCard("dialogue-text"))
        {
            var text = scriptText ?? string.Empty;
            var high = ImGui.GetTextLineHeight() * 14f;
            if (ImGui.InputTextMultiline("##script", ref text, Room(text, DialogScript.MostRead), new Vector2(ImGui.GetContentRegionAvail().X, high)) && !Escaped())
            {
                scriptText = text;
                DialogScript.Read(text, out var tooLong);
                leftOutUntil = tooLong ? long.MaxValue : 0;
            }

            DialogSeen("script");
            Ui.Wrapped(ScriptHelp, Theme.Muted);
            if (Ui.Button("Use this", FontAwesomeIcon.Check, primary: true, tooltip: "Makes the boxes anew from this text."))
            {
                one.Boxes = DialogScript.Read(scriptText, out var leftOut);
                (scriptText, boxOpen, leftOutUntil) = (null, 0, leftOut ? Environment.TickCount64 + LeftOutFor : 0);
                service.Save();
            }

            DialogSeen("use");
            ImGui.SameLine(0f, 6f * scale);
            if (Ui.Button("Copy all", FontAwesomeIcon.Copy, tooltip: "To the clipboard. A friend makes one of it with Paste."))
                ImGui.SetClipboardText(scriptText ?? string.Empty);
            DialogSeen("copy all");
            ImGui.SameLine(0f, 6f * scale);
            if (Ui.Button("Never mind", tooltip: "Back to the boxes as they were."))
                (scriptText, leftOutUntil) = (null, 0);
            DialogSeen("never mind");
        }

        Ui.EndCard();
    }
}
