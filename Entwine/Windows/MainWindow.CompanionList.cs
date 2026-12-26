using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary> The Companions tab: one list with the user's companions and their floating friends, who each say what they do just now, and one page beside or under it for whoever is picked. </summary>
internal sealed partial class MainWindow
{
    /// <summary> What a companion's page has, and a floating friend's: one part shows at a time. </summary>
    private static readonly string[] CompanionPages = ["Look", "With me", "Emotes", "Body"], FriendPages = ["Look", "How it floats"];

    /// <summary> The rows of each part, by which the search opens the part that has one. </summary>
    private static readonly string[][] CompanionRows =
    [
        ["Name", "Look", "File", ModsRow, ShapeRow, "Delete"], ["Follows me", "Holds my hand when walking", FollowDistanceRow, "Looks at me", "When petted"],
        ["Emote or pose", WheelRow, "Does what I do", "Stands in me for emotes"], [RoleRowLabel, EditBodyLabel],
    ];

    private static readonly string[][] FriendRows = [["Model", "File", "Its size", "Delete"], ["How far out", "How high", "How fast"]];

    private const string AtHome = "at home", NewCompanionTip = "A character of your own. It walks with you, and your pairs see it.", NewFriendTip = "A little thing that floats round you. Only you see it.";

    private int companionPage, friendPage;

    /// <summary> The floating friend the page is about, from 0; -1 while it is about a companion. </summary>
    private int friendOpen = -1;

    /// <summary> The search, or the guide, asks for something on one of the pages: that one shows, on the part that has it. </summary>
    private void OpenWanted()
    {
        if (Search.Opens("companion"))
            (friendOpen, companionPage) = (-1, Part(CompanionRows, CompanionPages, companionPage));
        else if (Search.Opens("orbiter"))
            (friendOpen, friendPage) = (Math.Max(friendOpen, 0), Part(FriendRows, FriendPages, friendPage));
        if (GuideMarks.Scrolls("companions-edit"))
            (friendOpen, companionPage) = (-1, CompanionPages.Length - 1);

        static int Part(string[][] rows, string[] names, int now)
        {
            for (var i = 0; i < rows.Length; i++)
            {
                if (Search.Wants(names[i]) || Array.Exists(rows[i], Search.Wants))
                    return i;
            }

            return now;
        }
    }

    private void DrawCompanionsTab()
    {
        if (plugin.Companions is not { } service)
            return;

        OpenWanted();
        var list = Config.Companions ?? [];
        if (companionOpen == null || !list.Contains(companionOpen))
            companionOpen = list.Count > 0 ? list[0] : null;
        if (friendOpen >= 0 && (plugin.Orbiters is not { } friends || friends.ConfigOf(friendOpen).Unused))
            friendOpen = -1;

        var (width, scale) = (ImGui.GetContentRegionAvail().X, Theme.Scale);
        if (width < 700f * scale)
        {
            DrawWhoList(service, list);
            DrawWhoPage(service);
            DrawPairsCompanions(service);
            DrawCompanionOptions(service);
            return;
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("companion-list", new Vector2(MathF.Min(MathF.Max(width * 0.38f, 290f * scale), 380f * scale), 0f), false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            DrawWhoList(service, list);
            DrawPairsCompanions(service);
            DrawCompanionOptions(service);
            Ui.SeePage("companions-list");
        }

        ImGui.EndChild();

        ImGui.SameLine(0f, 8f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        shown = ImGui.BeginChild("companion-details", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            DrawWhoPage(service);
            Ui.SeePage("companions-details");
        }

        ImGui.EndChild();
    }

    /// <summary> Whoever is picked; for the checks with everything open both kinds. </summary>
    private void DrawWhoPage(CompanionService service)
    {
        if (friendOpen < 0 || Ui.AllMoreOpen)
        {
            if (companionOpen is { } picked)
                DrawCompanionDetails(service, picked, service.View(picked));
            else
                DrawNoCompanions(service);
        }

        if (friendOpen >= 0 || Ui.AllMoreOpen)
            DrawFriendDetails(Math.Max(friendOpen, 0));
    }

    // ---- the list ----

    private void DrawWhoList(CompanionService service, List<CompanionConfig> list)
    {
        var (scale, friends) = (Theme.Scale, plugin.Orbiters);
        var anyOut = friends?.AnyOut == true;
        foreach (var companion in list)
            anyOut |= service.View(companion).Out;

        if (!Ui.BeginCard("companions", anyOut ? Theme.Lilac : null))
        {
            Ui.EndCard();
            return;
        }

        WhoHeading("Companions", CompanionsHelp);
        if (list.Count == 0)
            ImGui.TextColored(Theme.Muted, "None yet.");
        for (var i = 0; i < list.Count; i++)
        {
            ImGui.PushID(i);
            DrawCompanionRow(service, list[i], service.View(list[i]));
            ImGui.PopID();
        }

        if (friends != null)
        {
            ImGui.Dummy(new Vector2(0f, 2f * scale));
            Ui.RowLine();
            WhoHeading(OrbiterTitle, OrbiterHelp);
            var none = true;
            for (var i = 0; i < OrbiterGroup.Most; i++)
            {
                if (friends.ConfigOf(i).Unused)
                    continue;

                ImGui.PushID(100 + i);
                DrawFriendRow(friends, i, first: none);
                ImGui.PopID();
                none = false;
            }

            if (none)
                ImGui.TextColored(Theme.Muted, "None.");
        }

        ImGui.Dummy(new Vector2(0f, 2f * scale));
        if (Ui.Button("New", FontAwesomeIcon.Plus, tooltip: "A new companion or floating friend."))
            ImGui.OpenPopup("new-who");
        GuideMarks.Item("companions-new");
        if (ImGui.BeginPopup("new-who"))
        {
            NewChoice("Companion", NewCompanionTip, FontAwesomeIcon.Walking, list.Count >= CompanionConfig.MaxSaved ? $"{CompanionConfig.MaxSaved} companions can be saved." : string.Empty, () => NewCompanion(service));
            if (friends != null)
                NewChoice("Floating friend", NewFriendTip, FontAwesomeIcon.Meteor, friends.Free < 0 ? $"{OrbiterGroup.Most} at the most." : string.Empty, () => friendOpen = friends.Add());
            ImGui.EndPopup();
        }

        Ui.EndCard();
    }

    private static void WhoHeading(string title, string help)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, title);
        Search.Named(title, help, title: true);
        Ui.Help(help);
    }

    /// <summary> One of the kinds under New: its name and under it what it is, or why there can be no more. </summary>
    private static void NewChoice(string name, string what, FontAwesomeIcon icon, string whyNot, Action make)
    {
        var (scale, line) = (Theme.Scale, ImGui.GetTextLineHeight());
        var min = ImGui.GetCursorScreenPos();
        var wide = 30f * scale + MathF.Max(ImGui.CalcTextSize(name).X, ImGui.CalcTextSize(whyNot.Length > 0 ? whyNot : what).X) + 10f * scale;
        ImGui.BeginDisabled(whyNot.Length > 0);
        if (ImGui.Selectable($"##new-{name}", false, ImGuiSelectableFlags.None, new Vector2(wide, line * 2f + 8f * scale)))
            make();
        ImGui.EndDisabled();
        var list = ImGui.GetWindowDrawList();
        Ui.IconAt(list, icon, min + new Vector2(13f * scale, line + 4f * scale), Theme.U32(whyNot.Length > 0 ? Theme.Faint : Theme.Pink));
        list.AddText(min + new Vector2(30f, 3f) * scale, Theme.U32(whyNot.Length > 0 ? Theme.Faint : Theme.Text), name);
        list.AddText(min + new Vector2(30f * scale, 4f * scale + line), Theme.U32(Theme.Muted), whyNot.Length > 0 ? whyNot : what);
    }

    private void NewCompanion(CompanionService service)
    {
        if (service.New() is { } made)
            (companionOpen, friendOpen, companionPage) = (made, -1, 0);
    }

    /// <summary> One of the list: the name with what they do just now under it, and one button. A click on the rest of it opens their page. Says which of the two was pressed. </summary>
    private static (bool Opens, bool Pressed) WhoRow(string name, bool picked, bool lively, in WhoState state, string button, string buttonTip)
    {
        var (scale, frame, line) = (Theme.Scale, ImGui.GetFrameHeight(), ImGui.GetTextLineHeight());
        var (width, height) = (ImGui.GetContentRegionAvail().X, MathF.Round(line * 2f + 9f * scale));
        var buttonWidth = MathF.Max(Ui.ButtonWidth("Dismiss"), Ui.ButtonWidth("Summon"));
        var (start, min) = (ImGui.GetCursorPos(), ImGui.GetCursorScreenPos());
        var room = MathF.Max(width - buttonWidth - 8f * scale, 20f * scale);

        var opens = ImGui.InvisibleButton("pick", new Vector2(room, height));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            Ui.Tooltip(state.Tip);
        var list = ImGui.GetWindowDrawList();
        var (from, to) = (min - new Vector2(5f * scale, 0f), min + new Vector2(width + 5f * scale, height));
        if (picked || hovered)
            list.AddRectFilled(from, to, Theme.U32(Theme.Raised, picked ? 0.5f : 0.28f), 5f * scale);
        if (picked)
            list.AddRectFilled(from, new Vector2(from.X + 3f * scale, to.Y), Theme.U32(Theme.Pink), 1.5f * scale);

        // The words are cut to their room, so nothing runs under the button.
        list.AddCircleFilled(min + new Vector2(7f * scale, height * 0.5f), 4f * scale, Theme.U32(state.Dot), 16);
        var left = 19f * scale;
        list.AddText(new Vector2(min.X + left, min.Y + 3f * scale), Theme.U32(lively || picked ? Theme.Text : Theme.Muted), Ui.Fit(name, room - left));
        list.AddText(new Vector2(min.X + left, min.Y + 4f * scale + line), Theme.U32(state.Ink), Ui.Fit(state.Words, room - left));

        ImGui.SetCursorPos(start + new Vector2(width - buttonWidth, MathF.Round((height - frame) * 0.5f)));
        var pressed = Ui.Button(button, width: buttonWidth, tooltip: buttonTip);
        var mark = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SetCursorPos(start);
        ImGui.Dummy(new Vector2(width, height));
        whoButton = mark;
        return (opens, pressed);
    }

    /// <summary> Where the button of the last row is, for the guide. </summary>
    private static (Vector2 Min, Vector2 Max) whoButton;

    /// <summary> What somebody of the list does just now: in a few words, in full for the tooltip, and in which colours. </summary>
    private readonly record struct WhoState(string Words, string Tip, Vector4 Ink, Vector4 Dot);

    private static WhoState StateOf(CompanionView view)
    {
        if (!view.Out && !view.ComingBack)
            return new WhoState(AtHome, "Click for its page. Summon brings it.", Theme.Faint, Theme.Faint);

        var (words, tip, ink) = view.ComingBack ? ("comes back soon", "It comes back once you're in the world again, or a duty or a fight is over.", Theme.Warn)
            : !view.Drawn ? ("appearing", "The game is making it.", Theme.Muted)
            : view.StandingIn ? ("stands in your place", "It stands where you stand for your emote, then steps out.", Theme.Lilac)
            : view.Seated ? ("rests here", "It sits or lies here. Stop its pose or call it to make it follow.", Theme.Muted)
            : view.Mode switch
            {
                CompanionMode.Following => ("follows you", "It keeps its spot beside you.", Theme.Blue),
                CompanionMode.Coming => ("on its way to you", "It is on its way to you.", Theme.Blue),
                _ => ("stays here", "It stays where it is until you call it.", Theme.Muted),
            };
        return new WhoState(words, tip, ink, view.Out && view.Drawn ? Theme.Good : Theme.Warn);
    }

    /// <summary> The same for its row, where it first of all says why it could not come, or why it does not look as it should. </summary>
    private static WhoState RowOf(CompanionView view)
        => (view.Note is { Length: > 0 } ? view.Note : view.Out ? view.LookProblem : string.Empty) is { Length: > 0 } why ? new WhoState(why, why, Theme.Warn, Theme.Warn) : StateOf(view);

    /// <summary> One companion of the list. </summary>
    private void DrawCompanionRow(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        var lively = view.Out || view.ComingBack;
        var state = StateOf(view);
        CompanionPillsSeen?.Add((companion.Name, lively ? state.Words : string.Empty, SharedOf(companion, view).Words));
        var (opens, pressed) = WhoRow(companion.Name, friendOpen < 0 && ReferenceEquals(companionOpen, companion), lively, RowOf(view),
            lively ? "Dismiss" : "Summon", lively ? "Sends it away. It keeps its name, look and parts." : "Appears beside you. Only you and your pairs see it.");
        if (opens)
            (companionOpen, friendOpen) = (companion, -1);
        if (pressed && lively)
            service.AskDismiss(companion.Name);
        else if (pressed)
            service.AskSummon(companion);
    }

    /// <summary> What the pairs of the user see of its look; empty while nothing of it goes to anybody. A copy of the user is the one look a sync plugin carries: they have the user's mods already. </summary>
    private (string Words, string Tip) SharedOf(CompanionConfig companion, CompanionView view)
        => !view.Out || !view.Drawn || !Config.PairingEnabled ? (string.Empty, string.Empty)
            : companion.Look != CompanionLook.Me ? (VanillaPill, VanillaTip) : LookSynced() ? (SyncedPill, SyncedTip) : (VanillaPill, NoSyncTip);

    // ---- the page ----

    /// <summary> The top of a page: who it is and what they do, with room on the right for the page's own buttons, so wide. </summary>
    private static void PageTop(FontAwesomeIcon icon, string name, string words, Vector4 ink, string more, string moreTip, float buttons)
    {
        var (scale, line) = (Theme.Scale, ImGui.GetTextLineHeight());
        var (start, min) = (ImGui.GetCursorPos(), ImGui.GetCursorScreenPos());
        var (width, height) = (ImGui.GetContentRegionAvail().X, line * 2f + 6f * scale);
        var room = width - buttons - 30f * scale;
        var list = ImGui.GetWindowDrawList();
        Ui.IconAt(list, icon, min + new Vector2(9f * scale, height * 0.5f), Theme.U32(Theme.Pink));
        var left = min.X + 26f * scale;
        list.AddText(new Vector2(left, min.Y), Theme.U32(Theme.Text), Ui.Fit(name, room));
        var under = new Vector2(left, min.Y + line + 3f * scale);
        list.AddText(under, Theme.U32(ink), Ui.Fit(words, room));
        var at = ImGui.CalcTextSize(words).X + 12f * scale;
        if (more.Length > 0 && room - at > 60f * scale)
        {
            list.AddText(under + new Vector2(at, 0f), Theme.U32(Theme.Faint), Ui.Fit(more, room - at));
            if (ImGui.IsMouseHoveringRect(under + new Vector2(at, 0f), under + new Vector2(room, line)) && ImGui.IsWindowHovered())
                Ui.Tooltip(moreTip);
        }

        ImGui.Dummy(new Vector2(width, height));
        ImGui.SetCursorPos(start + new Vector2(width - buttons, MathF.Round((height - ImGui.GetFrameHeight()) * 0.5f)));
        pageBelow = start + new Vector2(0f, height + 6f * scale);
    }

    /// <summary> Where the page goes on under its top. </summary>
    private static Vector2 pageBelow;

    /// <summary> The names of a page's parts, the one that shows underlined. </summary>
    private static void PageParts(string id, string[] names, ref int open)
    {
        var (scale, line) = (Theme.Scale, ImGui.GetTextLineHeight());
        ImGui.SetCursorPos(pageBelow);
        var (min, list) = (ImGui.GetCursorScreenPos(), ImGui.GetWindowDrawList());
        var height = line + 11f * scale;
        ImGui.PushID(id);
        var x = 0f;
        for (var i = 0; i < names.Length; i++)
        {
            var wide = ImGui.CalcTextSize(names[i]).X;
            ImGui.SetCursorPos(pageBelow + new Vector2(x, 0f));
            if (ImGui.InvisibleButton(names[i], new Vector2(wide + 18f * scale, height)))
                open = i;
            var (hovered, at) = (ImGui.IsItemHovered(), min.X + x + 2f * scale);
            Search.Named(names[i]);
            list.AddText(new Vector2(at, min.Y + 3f * scale), Theme.U32(i == open || hovered ? Theme.Text : Theme.Muted), names[i]);
            if (i == open)
                list.AddRectFilled(new Vector2(at, min.Y + height - 2f * scale), new Vector2(at + wide, min.Y + height), Theme.U32(Theme.Pink), scale);
            x += wide + 18f * scale;
        }

        ImGui.PopID();
        list.AddLine(new Vector2(min.X, min.Y + height), new Vector2(min.X + ImGui.GetContentRegionMax().X - pageBelow.X, min.Y + height), Theme.U32(Theme.Line), scale);
        ImGui.SetCursorPos(pageBelow);
        ImGui.Dummy(new Vector2(1f, height + 4f * scale));
    }

    /// <summary> This part of a page is drawn: the one that is open, and for the checks and the search's list every one, under its own name. </summary>
    private static bool Part(string[] names, int which, int open)
    {
        if (Ui.AllMoreOpen)
            Search.Named(names[which], title: true);
        return which == open || Ui.AllMoreOpen;
    }

    /// <summary> A button that deletes for good, on the right: the first click asks. True on the second. </summary>
    private bool DeleteButton(object what, string tip)
    {
        var asking = ReferenceEquals(deleting, what) && Environment.TickCount64 - deletingAt < 4000;
        var label = asking ? "Really delete?" : "Delete";
        ImGui.Dummy(new Vector2(0f, 2f * Theme.Scale));
        Ui.RowLine();
        ImGui.SetCursorPosX(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(label, FontAwesomeIcon.TrashAlt));
        if (!Ui.Button($"{label}###delete", FontAwesomeIcon.TrashAlt, tooltip: asking ? "Click again to delete it for good." : tip))
            return false;

        (deleting, deletingAt) = asking ? (null, 0) : (what, Environment.TickCount64);
        return asking;
    }

    private object? deleting;
    private long deletingAt;
}
