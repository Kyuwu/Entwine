using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary> The Companions tab: a list with the user's companions and their floating friends, who each say what they do just now, and a page for whoever is clicked.
/// In a wide window the page stands beside the list. </summary>
internal sealed partial class MainWindow
{
    /// <summary> What a companion's page has, and a floating friend's: one part shows at a time. </summary>
    private static readonly string[] CompanionPages = ["Look", "With me", "Emotes", "Body"], FriendPages = ["Look", "How it floats"];

    private static readonly FontAwesomeIcon[] CompanionIcons = [FontAwesomeIcon.Tshirt, FontAwesomeIcon.Walking, FontAwesomeIcon.Smile, FontAwesomeIcon.User], FriendIcons = [FontAwesomeIcon.Palette, FontAwesomeIcon.Meteor];

    private static readonly string[] CompanionPageTips =
    [
        "Its name, its look, its mods and the shape of its body.", "Following you, holding your hand, looking at you, and what it does when petted.",
        "An emote or a pose to play, the emote wheel, and doing what you do.", "Its touch, its parts and how it jiggles, on a page of its own.",
    ];

    private static readonly string[] FriendPageTips = ["Where it is, what it looks like and how big it is.", "How far out, how high and how fast it goes round you."];

    /// <summary> The rows of each part, by which the search opens the part that has one. </summary>
    private static readonly string[][] CompanionRows =
    [
        ["Name", "Look", "File", ModsRow, ShapeRow, "Delete"], ["Follows me", "Holds my hand when walking", FollowDistanceRow, "Looks at me", "When petted"],
        ["Emote or pose", WheelRow, "Does what I do", "Stands in me for emotes"], [RoleRowLabel, EditBodyLabel],
    ];

    private static readonly string[][] FriendRows = [["Where", "Model", "File", "Its size", "Delete"], ["How far out", "How high", "How fast"]];

    private const string AtHome = "at home", NewCompanionTip = "A character of your own. It walks with you, and your pairs see it.", NewFriendTip = "A little thing that floats round you. Only you see it.";
    private const string SummonLabel = "Summon", DismissLabel = "Dismiss";

    /// <summary> Which page is open: the list, a companion's, a floating friend's or the options. </summary>
    private readonly TopicPages who = new() { BackTip = "Back to the list." };

    /// <summary> The part of a companion's page and of a floating friend's that shows, and which friend that page is about. </summary>
    private int companionPage, friendPage, friendOpen;

    // The search the parts followed already: after that the user goes where they want.
    private int partsFollowed = -1;

    /// <summary> Opens a companion's page, or the list with none. </summary>
    internal void ShowCompanion(CompanionConfig? companion)
    {
        companionOpen = companion ?? companionOpen;
        who.Open = companion != null ? Topic.Companion : Topic.Home;
    }

    /// <summary> Opens the page of a floating friend, from 0. </summary>
    internal void ShowFriend(int which) => (friendOpen, who.Open) = (which, Topic.Friend);

    /// <summary> Whoever a page is about may be gone by now, and the search or the guide may ask for another. </summary>
    private void FollowWho(List<CompanionConfig> list)
    {
        if (companionOpen == null || !list.Contains(companionOpen))
        {
            companionOpen = list.Count > 0 ? list[0] : null;
            if (who.Open == Topic.Companion)
                who.Open = Topic.Home;
            if (who.Shown == Topic.Companion)
                who.Jump();
        }

        var friends = plugin.Orbiters;
        if (friends == null || friends.ConfigOf(friendOpen).Unused)
        {
            friendOpen = 0;
            for (var i = OrbiterGroup.Most - 1; friends != null && i >= 0; i--)
                friendOpen = friends.ConfigOf(i).Unused ? friendOpen : i;
            if (who.Open == Topic.Friend)
                who.Open = Topic.Home;
            if (who.Shown == Topic.Friend)
                who.Jump();
        }

        // Only pages there are: without a companion the search for one of its rows ends at the list, where the first is made.
        Span<Topic> pages = [Topic.CompanionOptions, Topic.Companion, Topic.Friend];
        var any = friends != null && !friends.ConfigOf(friendOpen).Unused;
        if (companionOpen == null)
            pages[1] = Topic.CompanionOptions;
        who.Follow(any ? pages : pages[..2], []);
        if (partsFollowed != Search.Asked && (Search.Opens("companion") || Search.Opens("orbiter")))
            (partsFollowed, companionPage, friendPage) = (Search.Asked, Part(CompanionRows, CompanionPages, companionPage), Part(FriendRows, FriendPages, friendPage));

        // The guide points at the list. Without a floating friend nothing there takes its request, and it would hold the list open.
        if (GuideMarks.Scrolls("companions-edit") || any && GuideMarks.Scrolls("friend-summon"))
            who.Open = Topic.Home;
        if (!any)
            GuideMarks.TakeScroll("friend-summon");
        if (GuideMarks.TakeScroll("companions-edit"))
            ImGui.SetScrollY(0f);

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

        var list = Config.Companions ?? [];
        FollowWho(list);
        var (width, scale) = (ImGui.GetContentRegionAvail().X, Theme.Scale);
        if (width < 700f * scale)
        {
            DrawWho(service, list, who.Shown);
            if (who.BeginNext(out var next))
            {
                DrawWho(service, list, next);
                who.EndNext();
            }

            return;
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("companion-list", new Vector2(MathF.Min(MathF.Max(width * 0.38f, 290f * scale), 380f * scale), 0f), false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            DrawWhoList(service, list, wide: true);
            DrawPairsCompanions(service);
            Ui.SeePage("companions-list");
        }

        ImGui.EndChild();

        ImGui.SameLine(0f, 8f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        Ui.BeforePages("companion-details");
        shown = ImGui.BeginChild("companion-details", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            var at = ImGui.GetCursorPos();
            DrawWhoPage(service, WhoBeside(who.Shown), wide: true);

            // Beside the list a click may only show somebody else on the same page: that is there already.
            if (WhoBeside(who.Shown) != WhoBeside(who.Open) && who.BeginNext(out var next, at))
            {
                DrawWhoPage(service, WhoBeside(next), wide: true);
                who.EndNext();
            }

            Ui.SeePage("companions-details");
            Ui.AfterPages("companion-details");
        }

        ImGui.EndChild();
    }

    /// <summary> In a narrow window: the list, or one page; for the checks with everything open all of it, under each other. </summary>
    private void DrawWho(CompanionService service, List<CompanionConfig> list, Topic shown)
    {
        if (shown == Topic.Home || Ui.AllMoreOpen)
        {
            DrawWhoList(service, list, wide: false);
            DrawPairsCompanions(service);
        }

        if (shown != Topic.Home || Ui.AllMoreOpen)
            DrawWhoPage(service, shown, wide: false);
    }

    /// <summary> Beside the list something always shows: the companion clicked last while no page was asked for. </summary>
    private Topic WhoBeside(Topic page) => page == Topic.Home && companionOpen != null ? Topic.Companion : page;

    /// <summary> One page; for the checks with everything open every one, under each other. </summary>
    private void DrawWhoPage(CompanionService service, Topic shown, bool wide)
    {
        if (wide && shown == Topic.Home)
            DrawNoCompanions(service);
        if ((shown == Topic.Companion || Ui.AllMoreOpen) && companionOpen is { } picked)
            DrawCompanionDetails(service, picked, service.View(picked), back: !wide);
        if (shown == Topic.Friend || Ui.AllMoreOpen)
            DrawFriendDetails(friendOpen, back: !wide);
        if (shown == Topic.CompanionOptions || Ui.AllMoreOpen)
            DrawCompanionOptions(service, back: !wide);
    }

    // ---- the list ----

    private void DrawWhoList(CompanionService service, List<CompanionConfig> list, bool wide)
    {
        var (scale, friends, spacing) = (Theme.Scale, plugin.Orbiters, ImGui.GetStyle().ItemSpacing);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(spacing.X, 6f * scale));
        if (list.Count == 0 && !wide)
            DrawNoCompanions(service);

        // The search finds both buttons: the one no row has now is the other one.
        var (anyOut, anyHome) = (false, false);
        foreach (var companion in list)
            (anyOut, anyHome) = service.View(companion) is { Out: false, ComingBack: false } ? (anyOut, true) : (true, anyHome);
        for (var i = 0; friends != null && i < OrbiterGroup.Most; i++)
        {
            if (!friends.ConfigOf(i).Unused)
                (anyOut, anyHome) = friends[i].View().Out ? (true, anyHome) : (anyOut, true);
        }

        noRowHas = !anyOut ? DismissLabel : !anyHome ? SummonLabel : string.Empty;
        for (var i = 0; i < list.Count; i++)
        {
            ImGui.PushID(i);
            DrawCompanionRow(service, list[i], service.View(list[i]), wide);
            ImGui.PopID();
        }

        if (friends != null)
        {
            WhoHeading(OrbiterTitle, OrbiterHelp);
            var none = true;
            for (var i = 0; i < OrbiterGroup.Most; i++)
            {
                if (friends.ConfigOf(i).Unused)
                    continue;

                ImGui.PushID(100 + i);
                DrawFriendRow(friends, i, first: none, wide);
                ImGui.PopID();
                none = false;
            }

            if (none)
                ImGui.TextColored(Theme.Muted, "None. New brings one.");
        }

        if (Ui.Button("New", FontAwesomeIcon.Plus, tooltip: "A new companion or floating friend."))
            ImGui.OpenPopup("new-who");
        GuideMarks.Item("companions-new");
        ImGui.SameLine(0f, 6f * scale);
        var optionsOpen = wide && who.Open == Topic.CompanionOptions;
        if (Ui.Button("Options", FontAwesomeIcon.SlidersH))
            who.Open = optionsOpen ? Topic.Home : Topic.CompanionOptions;
        if (optionsOpen)
            ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), Theme.U32(Theme.Pink), ImGui.GetStyle().FrameRounding, ImDrawFlags.None, scale);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(TopicPages.Tip(Topic.CompanionOptions));
        ImGui.PopStyleVar();
        if (!ImGui.BeginPopup("new-who"))
            return;

        NewChoice("Companion", NewCompanionTip, FontAwesomeIcon.Walking, list.Count >= CompanionConfig.MaxSaved ? $"{CompanionConfig.MaxSaved} companions can be saved." : string.Empty, () => ShowNew(service));
        if (friends != null)
            NewChoice("Floating friend", NewFriendTip, FontAwesomeIcon.Meteor, friends.Free < 0 ? $"{OrbiterGroup.Most} at the most." : string.Empty, () => ShowFriend(friends.Add()));
        ImGui.EndPopup();
    }

    private static void WhoHeading(string title, string help)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, title);
        if (ImGui.IsItemHovered() && HelpLine.On)
            Ui.Tooltip(help);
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

    /// <summary> A new companion, with its page open where its name and look are picked. </summary>
    private void ShowNew(CompanionService service)
    {
        if (service.New() is not { } made)
            return;

        ShowCompanion(made);
        companionPage = 0;
    }

    /// <summary> How somebody is shown: a round face with the first letter of their name, or with an icon. Dim while they are at home. </summary>
    private readonly record struct WhoFace(string Name, FontAwesomeIcon? Icon, Vector4 Tint, bool Lively);

    // The first letter of each name, made once.
    private static readonly Dictionary<string, string> Initials = new();

    private static void DrawFace(ImDrawListPtr list, Vector2 middle, in WhoFace face, Vector4 dot, Vector4 behind)
    {
        var (scale, seen) = (Theme.Scale, face.Lively ? 1f : 0.55f);
        list.AddCircleFilled(middle, 15f * scale, Theme.U32(Vector4.Lerp(Theme.Window, face.Tint, 0.26f), seen), 28);
        var ink = Theme.U32(Vector4.Lerp(face.Tint, Theme.Text, 0.35f), seen);
        if (face.Icon is { } icon)
        {
            Ui.IconAt(list, icon, middle, ink);
        }
        else
        {
            if (!Initials.TryGetValue(face.Name, out var letter))
                Initials[face.Name] = letter = System.Globalization.StringInfo.GetNextTextElement(face.Name);
            var size = ImGui.CalcTextSize(letter);
            list.AddText(new Vector2(MathF.Round(middle.X - size.X * 0.5f), MathF.Round(middle.Y - size.Y * 0.5f)), ink, letter);
        }

        if (dot == Theme.Faint)
            return;

        var at = middle + new Vector2(11f, 11f) * scale;
        list.AddCircleFilled(at, 5.5f * scale, Theme.U32(behind), 16);
        list.AddCircleFilled(at, 3.8f * scale, Theme.U32(dot), 16);
    }

    /// <summary> One of the list: a face, the name with what they do just now under it, and one button. A click on the rest of it opens their page, when they have one.
    /// With <paramref name="editTip"/> a small button to its body stands before that. Says which was pressed. </summary>
    private static (bool Opens, bool Pressed, bool Edits) WhoRow(in WhoFace face, in WhoState state, bool picked, string button, string buttonTip, string editTip = "", bool opens = true)
    {
        var (scale, frame, line) = (Theme.Scale, ImGui.GetFrameHeight(), ImGui.GetTextLineHeight());
        var (width, height) = (ImGui.GetContentRegionAvail().X, MathF.Round(line * 2f + 14f * scale));
        var (start, min) = (ImGui.GetCursorPos(), ImGui.GetCursorScreenPos());
        var max = min + new Vector2(width, height);
        var list = ImGui.GetWindowDrawList();
        var over = opens && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max);
        var fill = picked || over ? Vector4.Lerp(Theme.Card, Theme.Raised, 0.5f) : Theme.Card;
        list.AddRectFilled(min, max, Theme.U32(fill), 8f * scale);
        list.AddRect(min, max, Theme.U32(picked ? Theme.Pink : over ? Theme.Muted : Theme.Line), 8f * scale, ImDrawFlags.None, scale);

        // The buttons are asked first, so a click on one is not a click on the row it lies on.
        var (right, top) = (width - 9f * scale, MathF.Round((height - frame) * 0.5f));
        if (opens)
        {
            Ui.IconAt(list, FontAwesomeIcon.ChevronRight, min + new Vector2(right - 3f * scale, height * 0.5f), Theme.U32(over ? Theme.Text : Theme.Faint), 0.75f);
            right -= 15f * scale;
        }

        var (pressed, edits, onButton) = (false, false, false);
        if (button.Length > 0)
        {
            var wide = WhoButtonWidth;
            right -= wide;
            ImGui.SetCursorPos(start + new Vector2(right, top));
            if (noRowHas.Length > 0 && button is SummonLabel or DismissLabel)
                Search.NextIs(noRowHas);
            pressed = Ui.Button(button, primary: button == SummonLabel, width: wide, tooltip: buttonTip);
            onButton = ImGui.IsItemHovered();
            whoButton = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        if (editTip.Length > 0)
        {
            right -= frame + 4f * scale;
            ImGui.SetCursorPos(start + new Vector2(right, top));
            edits = Ui.IconButton("edit", FontAwesomeIcon.UserEdit, editTip);
            onButton |= ImGui.IsItemHovered();
            whoEdit = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        var left = 49f * scale;
        var name = Ui.Fit(face.Name, right - left - 6f * scale);
        ImGui.SetCursorPos(start);
        var clicked = ImGui.InvisibleButton("pick", new Vector2(width, height)) && opens;
        if (ImGui.IsItemHovered() && !onButton)
        {
            Ui.Tooltip(ReferenceEquals(name, face.Name) ? state.Tip : wholeNames.Get(0, face.Name, state.Tip, static (a, b) => $"{a}: {b}"));
            if (opens)
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        // The words are cut to their room, so nothing runs under the buttons.
        DrawFace(list, min + new Vector2(25f * scale, height * 0.5f), face, state.Dot, fill);
        var words = MathF.Round(min.Y + height * 0.5f - line - 0.5f * scale);
        list.AddText(new Vector2(min.X + left, words), Theme.U32(face.Lively || picked ? Theme.Text : Theme.Muted), name);
        list.AddText(new Vector2(min.X + left, words + line + scale), Theme.U32(state.Ink), Ui.Fit(state.Words, right - left - 6f * scale));
        WhosSeen?.Add((face.Name, state.Words, opens, min + new Vector2(60f * scale, height * 0.5f), button.Length > 0 ? (whoButton.Min + whoButton.Max) * 0.5f : default));
        return (clicked, pressed, edits);
    }

    // Summon or Dismiss, whichever no row of the list has now; and the whole names of rows that cut them, with what they do.
    private static string noRowHas = string.Empty;
    private static readonly Phrases wholeNames = new();

    /// <summary> Every button at the end of a row is as wide, so they stand under each other. </summary>
    private static float WhoButtonWidth => MathF.Max(Ui.ButtonWidth(DismissLabel), Ui.ButtonWidth(SummonLabel));

    /// <summary> For the checks only: while not null, every row of the list adds whose it is, what it says and where its button is, zero without one. </summary>
    internal static List<(string Name, string Words, bool Opens, Vector2 At, Vector2 ButtonAt)>? WhosSeen { get; set; }

    /// <summary> Where the buttons of the last row are, for the guide and the checks. </summary>
    private static (Vector2 Min, Vector2 Max) whoButton, whoEdit;

    /// <summary> What somebody of the list does just now: in a few words, in full for the tooltip, and in which colours. </summary>
    private readonly record struct WhoState(string Words, string Tip, Vector4 Ink, Vector4 Dot);

    private const string AtHomeTip = "It is at home. Summon brings it.", AtHomeRowTip = "Click for its page. Summon brings it.";

    /// <summary> In the list somebody at home also says that a click opens its page. </summary>
    private static WhoState InList(in WhoState state) => ReferenceEquals(state.Tip, AtHomeTip) ? state with { Tip = AtHomeRowTip } : state;

    /// <summary> Why what only somebody who is out can do is grey. </summary>
    private static string WhyNotOut(CompanionView view) => view.Out ? string.Empty : view.ComingBack ? "It comes back by itself soon." : "Summon it first.";

    private static WhoState StateOf(CompanionView view)
    {
        if (!view.Out && !view.ComingBack)
            return new WhoState(AtHome, AtHomeTip, Theme.Faint, Theme.Faint);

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
        => (view.Note is { Length: > 0 } ? view.Note : view.Out ? view.LookProblem : string.Empty) is { Length: > 0 } why ? new WhoState(why, why, Theme.Warn, Theme.Warn) : InList(StateOf(view));

    /// <summary> One companion of the list. </summary>
    private void DrawCompanionRow(CompanionService service, CompanionConfig companion, CompanionView view, bool wide)
    {
        var lively = view.Out || view.ComingBack;
        CompanionPillsSeen?.Add((companion.Name, lively ? StateOf(view).Words : string.Empty, SharedOf(companion, view).Words));
        var picked = wide && WhoBeside(who.Open) == Topic.Companion && ReferenceEquals(companionOpen, companion);
        var (opens, pressed, edits) = WhoRow(FaceOf(companion, lively), RowOf(view), picked, lively ? DismissLabel : SummonLabel, lively ? DismissTip : SummonTip, CompanionEditWords);
        if (ReferenceEquals(companion, Config.Companions[0]))
            GuideMarks.Rect("companions-edit", whoEdit.Min, whoEdit.Max);
        EditsSeen?.Add((companion.Name, (whoEdit.Min + whoEdit.Max) * 0.5f));
        if (edits)
            GoToCharacter(companion.Name);
        if (opens)
            ShowCompanion(companion);
        if (pressed)
            SummonOrDismiss(service, companion, lively);
    }

    private const string DismissTip = "Sends it away. It keeps its name, look and parts.", SummonTip = "Appears beside you. Only you and your pairs see it. Up to four can be out at once.";

    private static WhoFace FaceOf(CompanionConfig companion, bool lively) => new(companion.Name, null, Theme.Lilac, lively);

    private static void SummonOrDismiss(CompanionService service, CompanionConfig companion, bool lively)
    {
        if (lively)
            service.AskDismiss(companion.Name);
        else
            service.AskSummon(companion);
    }

    /// <summary> What the pairs of the user see of its look; empty while nothing of it goes to anybody. A copy of the user is the one look a sync plugin carries: they have the user's mods already. </summary>
    private (string Words, string Tip) SharedOf(CompanionConfig companion, CompanionView view)
        => !view.Out || !view.Drawn || !Config.PairingEnabled ? (string.Empty, string.Empty)
            : companion.Look != CompanionLook.Me ? (VanillaPill, VanillaTip) : LookSynced() ? (SyncedPill, SyncedTip) : (VanillaPill, NoSyncTip);

    // ---- the page ----

    /// <summary> The top of a page: the way back to the list, who it is and what they do, Edit for somebody with a body, and Summon or Dismiss. Says which was pressed. </summary>
    private (bool Pressed, bool Edits) PageTop(in WhoFace face, in WhoState state, string more, string moreTip, string button, string buttonTip, string editTip, bool back)
    {
        var (scale, frame, line) = (Theme.Scale, ImGui.GetFrameHeight(), ImGui.GetTextLineHeight());
        var (start, min) = (ImGui.GetCursorPos(), ImGui.GetCursorScreenPos());
        var (width, height) = (ImGui.GetContentRegionAvail().X, MathF.Round(line * 2f + 4f * scale));
        var top = MathF.Round((height - frame) * 0.5f);
        var left = 0f;
        if (back)
        {
            ImGui.SetCursorPos(start + new Vector2(-4f * scale, top));
            if (Ui.IconButton("back", FontAwesomeIcon.ChevronLeft, who.BackTip))
                who.Back();
            left = frame;
        }

        // No names for the search here: the same buttons are in the list.
        var right = width - WhoButtonWidth;
        ImGui.SetCursorPos(start + new Vector2(right, top));
        var pressed = Ui.Button(button, primary: button == SummonLabel, width: WhoButtonWidth);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(buttonTip);
        var edits = false;
        if (editTip.Length > 0)
        {
            right -= frame + 4f * scale;
            ImGui.SetCursorPos(start + new Vector2(right, top));
            edits = Ui.IconButton("edit", FontAwesomeIcon.UserEdit, editTip);
        }

        var list = ImGui.GetWindowDrawList();
        DrawFace(list, min + new Vector2(left + 16f * scale, height * 0.5f), face, state.Dot, Theme.Card);
        left += 40f * scale;
        var room = right - left - 6f * scale;
        var (name, under) = (min + new Vector2(left, 0f), min + new Vector2(left, line + 3f * scale));
        list.AddText(name, Theme.U32(Theme.Text), Ui.Fit(face.Name, room));
        list.AddText(under, Theme.U32(state.Ink), Ui.Fit(state.Words, room));
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(name, under + new Vector2(MathF.Min(ImGui.CalcTextSize(state.Words).X, room), line)))
            Ui.Tooltip(state.Tip);
        var at = ImGui.CalcTextSize(state.Words).X + 12f * scale;
        if (more.Length > 0 && room - at > 60f * scale)
        {
            list.AddText(under + new Vector2(at, 0f), Theme.U32(Theme.Faint), Ui.Fit(more, room - at));
            if (ImGui.IsMouseHoveringRect(under + new Vector2(at, 0f), under + new Vector2(room, line)) && ImGui.IsWindowHovered())
                Ui.Tooltip(moreTip);
        }

        ImGui.SetCursorPos(start);
        ImGui.Dummy(new Vector2(width, height + 3f * scale));
        return (pressed, edits);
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
