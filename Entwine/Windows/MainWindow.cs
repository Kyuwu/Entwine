using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary> The window people live in: who is here and what you do together, how you touch, your body, intimate mode, animations, and your companions. </summary>
internal sealed partial class MainWindow : Window
{
    /// <summary> The tabs, as <see cref="MainItem"/> numbers them; the last ones are pages of the settings, shown here when the user adds them. </summary>
    public enum Tab
    {
        /// <summary> Who is here, and what each does with the user. </summary>
        Overview = MainItem.Overview,
        Touch = MainItem.Touch,
        Body = MainItem.Body,

        /// <summary> Intimate mode, cum and sounds. </summary>
        Intimate = MainItem.Intimate,

        /// <summary> The animations in the user's mods, for two or for the user alone, played with one click. </summary>
        Animations = MainItem.Animations,
        Companions = MainItem.Companions,
        Dialogs = MainItem.Dialogs,
        Pairs = MainItem.Pairs,
        Toys = MainItem.Toys,
        Keys = MainItem.Keys,
        Tools = MainItem.Tools,
        General = MainItem.General,
        Recording = MainItem.Recording,
    }

    /// <summary> Each tab's icon, one per <see cref="MainItem"/> in its order; the settings window's list of pages uses the same ones. </summary>
    internal static readonly FontAwesomeIcon[] TabIcons =
    [
        FontAwesomeIcon.Users, FontAwesomeIcon.HandHoldingHeart, FontAwesomeIcon.User, FontAwesomeIcon.Fire, FontAwesomeIcon.Film, FontAwesomeIcon.Walking,
        FontAwesomeIcon.CommentDots,
        FontAwesomeIcon.Handshake, FontAwesomeIcon.Bolt, FontAwesomeIcon.Keyboard, FontAwesomeIcon.Wrench, FontAwesomeIcon.SlidersH,
        FontAwesomeIcon.Video,
    ];

    /// <summary> The icon of a tab, or of the settings page it shows. </summary>
    internal static FontAwesomeIcon IconOf(MainItem item) => TabIcons[(int)item];

    private readonly Plugin plugin;
    private readonly PartsEditor parts;
    private readonly IntimatePanel intimate;
    private Tab tab;

    /// <summary> A tab brought to the front from elsewhere: shown for now even when the user has it off. </summary>
    private Tab? visiting;

    /// <summary> For the offline checks: the tabs last shown, by name. </summary>
    internal static string[] TabsSeen = [];

    /// <summary> For the offline checks: the header's line under "Entwine is on", as last drawn. </summary>
    internal static string HeaderSeen = string.Empty;

    /// <summary> Draws the pages of the settings that the user added as tabs. </summary>
    private SettingsWindow? pages;

    /// <summary> The settings window this one draws tabs for, as its pages; null for the main window itself. </summary>
    private readonly SettingsWindow? host;

    // Only the part after ### names the window to ImGui, so its place and size are kept when the version changes.
    public MainWindow(Plugin plugin, SettingsWindow? host = null)
        : base($"Entwine {Changelog.Running}###EntwineMain")
    {
        this.plugin = plugin;
        this.host = host;
        parts = new PartsEditor(plugin);
        intimate = new IntimatePanel(plugin);
        parts.GoTo = GoToSetting;
        finder = new Finder(plugin, GoToFound);
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(430, 340),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        Size = new Vector2(470, 660);
        SizeCondition = ImGuiCond.FirstUseEver;

        Flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.QuestionCircle,
            IconOffset = new Vector2(2, 1),
            Click = _ => plugin.OpenGuide(),
            ShowTooltip = () => ImGui.SetTooltip("Guide: pairing, touch and hugs"),
        });
    }

    public override void OnOpen() => RememberOpen(true);

    public override void OnClose() => RememberOpen(false);

    public override void PreDraw()
    {
        RespectCloseHotkey = EscapeMayShut();
        Theme.Push();
    }

    /// <summary> Whether Escape may shut the window this is drawn in, which can be the settings too. Asked once a frame, before it is drawn. </summary>
    internal bool EscapeMayShut()
    {
        // Escape shuts the search first. The same press, still held in the next frames, must not shut the window as well.
        if (ImGui.IsKeyDown(ImGuiKey.Escape) && escapedAt != 0)
            escapedAt = Environment.TickCount64;
        if (Environment.TickCount64 - escapedAt > 250)
            escapedAt = 0;
        var may = !finding && !animTyping && escapedAt == 0;
        animTyping = false;
        return may;
    }

    public override void PostDraw()
    {
        // Also after an error in the middle of a page: no other window may think it is still in it.
        HelpLine.Forget();
        Ui.ForgetUnseen();
        TopicPages.Leaving = false;
        Theme.Pop();
    }

    /// <summary> Brings one of the tabs to the front, on the user's own setup. </summary>
    public void Show(Tab which)
    {
        // For a tab that shows nobody else it ends once that is in sight: the one before is still drawn for a moment.
        if (ShowsWho(which) || !IsOpen)
            StopEditing();
        FirstPages();
        ShutFinder();
        tab = which;
        visiting = which;
        IsOpen = true;
        if (which == Tab.Pairs)
            pages?.ShowPairList();
    }

    /// <summary> Opens the page about one pair on Pairs, while that is a tab here. </summary>
    public void ShowPerson(string mine, string identity)
    {
        Show(Tab.Pairs);
        (pages ??= new SettingsWindow(plugin)).ShowPerson(mine, identity);
    }

    /// <summary> Body, Intimate, Companions, Animations and Dialogs start at their first page again: whoever comes to them from elsewhere finds the tiles, the list, or the
    /// animations. An open folder stays. </summary>
    internal void FirstPages()
        => (parts.Pages.Open, parts.TouchPages.Open, intimate.Pages.Open, who.Open, animPages.Open, dialogPages.Open) = (Topic.Home, Topic.Home, Topic.Home, Topic.Home, Topic.Home, Topic.Home);

    /// <summary> Opens Help and fixes, as a tab here, on one character's backup. </summary>
    public void ShowSetupTools(string name)
    {
        Show(Tab.Tools);
        (pages ??= new SettingsWindow(plugin)).SetupFor(name);
    }

    private void RememberOpen(bool open)
    {
        if (plugin.Configuration.WindowOpen == open)
            return;

        plugin.Configuration.WindowOpen = open;
        plugin.Configuration.SaveWithNext();
    }

    private Configuration Config => plugin.Configuration;

    public override void Draw()
    {
        if (!DrawProblems())
            return;

        DrawHeader();
        plugin.Picker.DrawBanner();

        ImGui.Spacing();
        if (finding)
        {
            // The row of tabs is not drawn then, but a tab that may not be shown any more is left all the same.
            var shown = TabsNow(out var own);
            InRow(shown, own);
            DrawFinder();
        }
        else
        {
            DrawTabs();
        }

        ImGui.Spacing();

        // While something is typed into the search, what it finds is listed where the tab is.
        if (finding && finder.Shown)
        {
            shownTab = null;
            DrawListing();
        }
        else
        {
            DrawShown();
        }

        DrawDialogs();
    }

    // The tab that is in sight, for a frame longer than it is the open one; null when none was in the last frame.
    private Tab? shownTab, nextTab;
    private int shownAt, laidOut;
    private readonly HashSet<Tab> knownTabs = new();

    /// <summary> The open tab. A new one is laid out unseen first, under the one before, so that nothing of it moves into place in sight. </summary>
    private void DrawShown()
    {
        var frame = ImGui.GetFrameCount();
        if (frame - shownAt > 1)
            shownTab = null;
        shownAt = frame;
        var (goal, now, at) = (tab, shownTab ?? tab, ImGui.GetCursorPos());
        TopicPages.Leaving = now != goal;
        DrawBody(now);
        TopicPages.Leaving = false;
        if (now == goal)
        {
            (shownTab, laidOut) = (now, 0);
            knownTabs.Add(now);
            return;
        }

        // A click in the old one just now may have asked for yet another.
        goal = tab == now ? goal : tab;
        tab = goal;
        laidOut = nextTab == goal ? laidOut + 1 : 1;
        nextTab = goal;
        Ui.BeginUnseen(at);
        DrawBody(goal);
        Ui.EndUnseen();
        shownTab = laidOut >= Ui.UnseenFor(knownTabs.Contains(goal)) ? goal : now;
    }

    /// <summary> One tab in a part of the window that scrolls by itself. </summary>
    private void DrawBody(Tab which)
    {
        var says = RowsSay(which);
        Ui.BeforePages(BodyIds[(int)which]);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var body = ImGui.BeginChild(BodyIds[(int)which], Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (says)
            HelpLine.Begin();
        if (body)
        {
            DrawTabBody(which);
            Ui.SeePage("main");
            Ui.AfterPages(BodyIds[(int)which]);
        }

        says |= HelpLine.On;
        HelpLine.End();
        ImGui.EndChild();
        if (says && !Ui.Unseen)
            HelpLine.Draw();
    }

    private static readonly string[] BodyIds = Array.ConvertAll(Enum.GetValues<Tab>(), static which => $"body-{which}");

    private void DrawListing()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var body = ImGui.BeginChild("body-found", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (body)
        {
            if (finder.ToTop)
                ImGui.SetScrollY(0f);
            finder.ToTop = false;
            finder.Refound();
            ImGui.TextColored(Theme.Faint, finder.Title);
            finder.DrawFound();
        }

        ImGui.EndChild();
    }

    /// <summary> The search behind the magnifier in the head of the window. </summary>
    private readonly Finder finder;

    /// <summary> The search's box is there, in place of the row of tabs. </summary>
    private bool finding;

    // When Escape shut the search, or was seen held down since; 0 for not lately.
    private long escapedAt;

    /// <summary> For the checks: where the magnifier was drawn last. </summary>
    internal static Vector2 FindAt { get; private set; }

    private void ToggleFinder()
    {
        var opens = !finding;
        ShutFinder();
        if (!opens)
            return;

        finding = true;
        finder.Focus();
    }

    private void ShutFinder() => (finding, finder.Text, finder.Shown) = (false, string.Empty, false);

    /// <summary> The box where the tabs were, as high as they are, so nothing under it moves. </summary>
    private void DrawFinder()
    {
        var pad = ImGui.GetStyle().FramePadding;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, pad + new Vector2(4f, 4f) * Theme.Scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 17f * Theme.Scale);
        var shut = finder.DrawBox(ImGui.GetContentRegionAvail().X, alwaysCross: true);
        ImGui.PopStyleVar(2);
        var escaped = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && ImGui.IsKeyPressed(ImGuiKey.Escape);
        if (escaped)
            escapedAt = Environment.TickCount64;
        if (shut || escaped)
            ToggleFinder();
    }

    /// <summary> Goes to something that was found, wherever it lives; the tabs are back then. </summary>
    private void GoToFound(SearchEntry entry)
    {
        ShutFinder();
        if (Search.ItemOf(entry.Place) is { } item && Mine((Tab)item))
        {
            var who = KeptFor(plugin, entry);
            Show((Tab)item);
            editing = who;
            Search.PointAt(entry);
            return;
        }

        plugin.GoToSetting(entry);
    }

    /// <summary> The tabs on which a row says what it does wherever the mouse is on it, in place of question marks; of Animations only its options. </summary>
    private bool RowsSay(Tab which) => which is Tab.Touch or Tab.Body or Tab.Intimate or Tab.Companions or Tab.Dialogs || which == Tab.Animations && animPages.Shown != Topic.Home;

    /// <summary> Goes to a setting of Body or Intimate, on the page and in the window it lives in, and marks it there. </summary>
    private void GoToSetting(string label, Topic topic, MainItem item)
    {
        var card = topic == Topic.Home ? item == MainItem.Intimate ? "intimate-mode" : "role" : TopicPages.Card(topic);
        Search.PointAt(new SearchEntry(label, string.Empty, item.ToString(), card, string.Empty, SearchNeeds.None));
        if (tab != (Tab)item)
            GoTo((Tab)item);
    }

    /// <summary> What a tab holds, without the row of tabs; the settings draw a tab the user took out of the row with this too, as a page. </summary>
    internal void DrawTabBody(Tab which)
    {
        tab = which;
        FollowEditing();

        // Someone else's setup is open only on Body and Touch: this window leaving those for another tab goes back to the user's own.
        // Only for the tab that is open and in sight: the one before is still drawn for a moment, and the next one is laid out before it is.
        if (!Ui.Unseen && !TopicPages.Leaving)
        {
            if (ShowsWho(drawn) && !ShowsWho(which))
                StopEditing();
            drawn = which;
        }

        var before = Search.Place;
        Search.Place = which.ToString();
        switch (tab)
        {
            case Tab.Overview:
                DrawOverviewTab();
                break;
            case Tab.Companions:
                DrawCompanionsTab();
                break;
            case Tab.Dialogs:
                DrawDialoguesTab();
                break;
            case Tab.Touch:
                DrawTouchTab();
                break;
            case Tab.Intimate:
                DrawIntimateTab();
                break;
            case Tab.Animations:
                DrawAnimationsTab();
                break;
            case Tab.Pairs or Tab.Toys or Tab.Keys or Tab.Tools or Tab.General or Tab.Recording:
                DrawSettingsTab();
                break;
            default:
                DrawBodyTab();
                break;
        }

        Search.Place = before;
    }

    /// <summary> The windows a tab opens over everything, after the tab itself. </summary>
    internal void DrawDialogs() => intimate.DrawDialogs();

    /// <summary> True when this window is the one that shows a tab: the main window for one in its row, the settings for one taken out of it. </summary>
    private bool Mine(Tab which) => (host == null) == MainMenu.IsTab(Config.MainOrder, Config.MainShown, Config.AdultContent, (MainItem)which);

    /// <summary> From inside one tab to another, wherever that one lives: here, or in the other window. </summary>
    private void GoTo(Tab which)
    {
        if (!Mine(which) && plugin.OpenMain(which))
            return;

        if (host != null)
            host.ShowTab((MainItem)which);
        else
            Show(which);
    }

    /// <summary> To Body on another character, wherever Body lives. </summary>
    private void GoToCharacter(string? name)
    {
        if (!Mine(Tab.Body) && plugin.OpenCharacter(name))
            return;

        if (host != null)
            host.ShowCharacter(name);
        else
            ShowCharacter(name);
    }

    /// <summary> To Companions with this one picked, wherever Companions lives. </summary>
    private void GoToCompanion(Entwine.Companions.CompanionConfig? companion)
    {
        if (!Mine(Tab.Companions) && plugin.OpenCompanion(companion))
            return;

        if (host != null)
            host.ShowTab(MainItem.Companions);
        else
            Show(Tab.Companions);
        ShowCompanion(companion);
    }

    /// <summary> The row of tabs the user chose, in their order; a tab brought to the front from elsewhere joins it while it is the one shown. </summary>
    private void DrawTabs()
    {
        var shown = TabsNow(out var own);
        Span<string> labels = new string[shown.Count];
        Span<FontAwesomeIcon> icons = new FontAwesomeIcon[shown.Count];
        var at = 0;
        for (var i = 0; i < shown.Count; i++)
        {
            labels[i] = MainMenu.Label(shown[i]);
            icons[i] = IconOf(shown[i]);
            if (shown[i] == (MainItem)tab)
                at = i;
        }

        // The one in sight is the one lit, until the other is there.
        if (shownTab is { } still && ImGui.GetFrameCount() - shownAt <= 1 && shown.IndexOf((MainItem)still) is var place and >= 0)
            at = place;

        TabsSeen = labels.ToArray();
        var picked = Ui.Segmented("tabs", at, labels, icons);
        if (picked != at || Ui.SegmentPressed)
            FirstPages();
        if (picked != at)
            tab = (Tab)shown[picked];

        InRow(shown, own);
    }

    /// <summary> Remembers whether the open tab is one of the user's own in the row: switched off after that, it stays as a visitor. </summary>
    private void InRow(List<MainItem> shown, int own)
    {
        var place = shown.IndexOf((MainItem)tab);
        (inRow, inRowFrame) = (place >= 0 && place < own ? tab : null, ImGui.GetFrameCount());
    }

    /// <summary> The tabs the row has now, and how many of them are the user's own; leaves a tab that may not be shown any more for the nearest one that may. </summary>
    private List<MainItem> TabsNow(out int own)
    {
        var shown = MainMenu.Shown(Config.MainOrder, Config.MainShown, Config.AdultContent);
        var item = (MainItem)tab;
        own = shown.Count;
        if (!shown.Contains(item))
        {
            // Switched off while it was the one open: it stays, as a visitor, until another tab is picked.
            var frame = ImGui.GetFrameCount();
            if (inRow == tab && frame - inRowFrame <= 1)
                visiting = tab;

            if (visiting == tab && (Config.AdultContent || !MainMenu.NeedsAdult(item)))
                shown.Add(item);
            else
                tab = (Tab)Nearest(shown, item);
        }

        if (visiting != tab)
            visiting = null;
        return shown;
    }

    // The tab this window drew last.
    private Tab drawn;

    /// <summary> Whether a tab can show someone else's setup, with the Editing bar. </summary>
    internal static bool ShowsWho(Tab which) => which is Tab.Body or Tab.Touch;

    // The tab that was open and in the row of the user's own tabs when the row was drawn last, and the frame that was.
    private Tab? inRow;
    private int inRowFrame;

    /// <summary> In place of a tab that is not shown: the nearest one shown before it in the user's order, or the first. </summary>
    private MainItem Nearest(List<MainItem> shown, MainItem gone)
    {
        var order = MainMenu.Order(Config.MainOrder);
        for (var i = order.IndexOf(gone) - 1; i >= 0; i--)
        {
            if (shown.Contains(order[i]))
                return order[i];
        }

        return shown[0];
    }

    /// <summary> A page of the settings, added as a tab. </summary>
    private void DrawSettingsTab()
    {
        pages ??= new SettingsWindow(plugin);
        pages.DrawPageBody(tab switch
        {
            Tab.Pairs => SettingsWindow.Page.Pairs,
            Tab.Toys => SettingsWindow.Page.Toys,
            Tab.Keys => SettingsWindow.Page.Keys,
            Tab.Tools => SettingsWindow.Page.Tools,
            Tab.Recording => SettingsWindow.Page.Recording,
            _ => SettingsWindow.Page.General,
        });
    }

    /// <summary> Shows what is wrong, if anything. </summary>
    private bool DrawProblems()
    {
        var hook = plugin.RenderHook;
        if (hook.Failure != null)
        {
            if (Ui.BeginCard("broken", Theme.Bad))
            {
                Ui.Heading(FontAwesomeIcon.ExclamationTriangle, "Entwine is switched off");
                Ui.Wrapped(hook.Failure, Theme.Text);
                Ui.Wrapped("Most likely the game was updated and Entwine needs an update too. Until then it changes nothing.");
            }

            Ui.EndCard();
            return false;
        }

        if (plugin.Deformer.Fault != null)
        {
            if (Ui.BeginCard("fault", Theme.Bad))
            {
                Ui.Heading(FontAwesomeIcon.ExclamationTriangle, "Bone changes stopped after an error");
                Ui.Wrapped(plugin.Deformer.Fault, Theme.Text);
                Ui.Wrapped("Reload the plugin to try again.");
            }

            Ui.EndCard();
            ImGui.Spacing();
        }
        else if (plugin.Deformer.PartOff is { } off)
        {
            if (Ui.BeginCard("part-off", Theme.Warn))
            {
                Ui.Heading(FontAwesomeIcon.ExclamationTriangle, "Off after an error");
                Ui.Wrapped($"{off}. Everything else goes on. Reload the plugin to try again.", Theme.Text);
            }

            Ui.EndCard();
            ImGui.Spacing();
        }

        return true;
    }

    /// <summary> The top of the window: the mark, one line on what is going on, the way to the settings, and the main switch. </summary>
    private void DrawHeader()
    {
        var scale = Theme.Scale;
        var on = Config.Works;
        var line = ImGui.GetTextLineHeight();
        var height = line * 2f + 6f * scale;
        var width = ImGui.GetContentRegionAvail().X;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();

        var ringRadius = 10f * scale;
        var ringsWidth = ringRadius * 2f * 1.62f;
        Ui.Rings(list, min + new Vector2(ringsWidth * 0.5f + 2f * scale, height * 0.5f), ringRadius, 3f * scale, 0.6f + 0.4f * Theme.Life);

        var textX = min.X + ringsWidth + 14f * scale;
        var title = on ? "Entwine is on" : Config.Enabled ? "Entwine waits" : "Entwine is off";
        list.AddText(new Vector2(textX, min.Y), Theme.U32(on ? Theme.Text : Theme.Muted), title);
        HeaderSeen = HeaderStatus();

        var frame = ImGui.GetFrameHeight();
        var controls = Ui.SwitchSize.X + 12f * scale + frame * 2f;

        var right = min.X + width - controls - 8f * scale;
        var statusAt = new Vector2(textX, min.Y + line + 4f * scale);
        var status = Ui.Fit(HeaderSeen, right - textX);
        list.AddText(statusAt, Theme.U32(Theme.Muted), status);
        if (status.Length != HeaderSeen.Length && ImGui.IsMouseHoveringRect(statusAt, statusAt + new Vector2(right - textX, line)))
            Ui.Tooltip(HeaderSeen);
        var titleEnd = textX + ImGui.CalcTextSize(title).X + 10f * scale;
        if (OnlineText() is { } online)
        {
            var size = ImGui.CalcTextSize(online);
            var at = new Vector2(right - size.X, min.Y);
            if (at.X > titleEnd)
            {
                list.AddText(at, Theme.U32(Theme.Faint), online);
                if (ImGui.IsMouseHoveringRect(at, at + size))
                    Ui.Tooltip("Entwine users with pairing on right now, you included.");
                right = at.X - 10f * scale;
            }
        }

        if (SyncFeedback.Now(plugin) is { } word)
        {
            var left = titleEnd;
            var room = right - left;
            var text = Ui.PillWidth(word.Text, word.Icon) <= room ? word.Text : word.Short;
            if (Ui.PillWidth(text, word.Icon) <= room)
            {
                var (from, to) = Ui.PillAt(list, new Vector2(left, min.Y + line * 0.5f), text, word.Colour, word.Strength, word.Icon);
                if (ImGui.IsMouseHoveringRect(from, to) && word.Tip.Length > 0)
                    Ui.Tooltip(word.Tip);
            }
        }
        ImGui.SetCursorScreenPos(new Vector2(min.X + width - controls, min.Y + (height - frame) * 0.5f));
        if (Ui.IconButton("find", FontAwesomeIcon.Search, "Find a setting", finding ? Theme.Pink : null))
            ToggleFinder();
        FindAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        ImGui.SameLine(0f, 6f * scale);
        if (Ui.IconButton("settings", FontAwesomeIcon.Cog, "Settings"))
            plugin.OpenSettings();
        ImGui.SameLine(0f, 6f * scale);
        var flipped = Config.Enabled;
        if (Ui.Switch("##main", ref flipped, Theme.MainSwitch, Theme.MainSwitch))
            plugin.SetEnabled(flipped, announce: false);
        GuideMarks.Item("main-switch");
        if (ImGui.IsItemHovered())
            Ui.Tooltip("Off: Entwine changes nothing, and your companions and floating friends leave. In chat: /entwine off.");
        if (!on && !GuideMarks.Active)
            Ui.Beckon(list, ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), Theme.MainSwitch);

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        ImGui.Dummy(new Vector2(0f, 1f * scale));
        Ui.GradientLine(0.3f + 0.6f * Theme.Life);
    }

    private int onlineShown = -1;
    private string onlineWords = string.Empty;

    private string? OnlineText()
    {
        if (!Config.PairingEnabled || plugin.Pairing.Online is not { } count)
            return null;

        if (count != onlineShown)
        {
            onlineShown = count;
            onlineWords = $"{count} online";
        }

        return onlineWords;
    }
}
