using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> Everything that is set once and left alone, on pages chosen from a list on the left. </summary>
internal sealed partial class SettingsWindow : Window
{
    public enum Page
    {
        General,
        Menu,
        Keys,
        Pairs,
        Toys,
        Tools,
        About,
    }

    /// <summary> The settings' own page for an item, when it has one; the main window's own tabs have none.
    /// Page.Menu is not a page of its own any more: it opens General with the tabs section open. </summary>
    internal static Page? PageOf(MainItem item) => item switch
    {
        MainItem.General => Page.General,
        MainItem.Pairs => Page.Pairs,
        MainItem.Keys => Page.Keys,
        MainItem.Toys => Page.Toys,
        MainItem.Tools => Page.Tools,
        _ => null,
    };

    /// <summary> The item a page of the settings is; About is nobody's tab. </summary>
    internal static MainItem? ItemOf(Page page) => page switch
    {
        Page.General or Page.Menu => MainItem.General,
        Page.Pairs => MainItem.Pairs,
        Page.Keys => MainItem.Keys,
        Page.Toys => MainItem.Toys,
        Page.Tools => MainItem.Tools,
        _ => null,
    };

    private const string AboutLabel = "About";

    /// <summary> One entry of the list on the left: a page of the settings' own, or a tab the user took out of the main window's row. </summary>
    private readonly record struct Entry(Page? Page, MainItem? Tab, string Label, FontAwesomeIcon Icon);

    /// <summary> The list on the left as it is this frame. </summary>
    private readonly List<Entry> listed = new();

    /// <summary> For the offline checks: the list on the left as last drawn, by name. </summary>
    internal static string[] ListSeen = [];

    private static readonly string[] LinkWithChoices = ["Everyone in my scene", "My pairs and party", "Only my pairs"];

    private static readonly string VersionText = $"Entwine {Changelog.Running}";

    private readonly Plugin plugin;
    private readonly ToolsPanel tools;

    private Page page;

    /// <summary> A tab of the main window shown here as a page, because it is not in the row of tabs; null on one of the settings' own pages. </summary>
    private MainItem? tabOpen;

    /// <summary> Draws the main window's tabs that are pages here. </summary>
    private MainWindow? tabs;

    private bool showTestMotion;
    private bool showPairTest;
    private bool showMeasure;
    private bool showDiagnostics;

    private bool showWhatIsShared;

    /// <summary> Draws the backup and every setting of a setup on Help and fixes. </summary>
    private PartsEditor? setupParts;

    /// <summary> Whose setup Help and fixes shows; empty for the user's own. </summary>
    private string setupFor = string.Empty;

    private bool showAdvanced;

    /// <summary> For the offline checks: the rows of the setup card on Help and fixes last drawn. </summary>
    internal static string SetupCardSeen = string.Empty;

    private bool showTabs;
    private int scrollToTabs;

    public SettingsWindow(Plugin plugin)
        : base("Entwine Settings##EntwineSettings")
    {
        this.plugin = plugin;
        tools = new ToolsPanel(plugin);
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(660, 420),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        Size = new Vector2(800, 580);
        SizeCondition = ImGuiCond.FirstUseEver;

        Flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
    }

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

    private Configuration Config => plugin.Configuration;

    private static float S => Theme.Scale;

    /// <summary> Opens the window on a page; with none given, as it was left, or on the first one listed when that page is a tab of the main window now. </summary>
    public void Show(Page? which = null)
    {
        if (which is { } asked)
            (page, tabOpen, searchShown) = (asked, null, false);
        else if ((tabOpen ?? ItemOf(page)) is { } left && IsTab(left))
            ShowFirst();

        IsOpen = true;
        BringToFront();
    }

    /// <summary> Opens the window on a tab of the main window that is a page here. </summary>
    public void ShowTab(MainItem item)
    {
        if (PageOf(item) is { } own)
        {
            Show(own);
            return;
        }

        // Like a tab brought to the front in the main window: on the user's own setup.
        tabs?.StopEditing();
        (tabOpen, searchShown) = (item, false);
        IsOpen = true;
        BringToFront();
    }

    /// <summary> Opens Body here on another character, with the Editing bar. </summary>
    public void ShowCharacter(string? name)
    {
        ShowTab(MainItem.Body);
        (tabs ??= new MainWindow(plugin, this)).ShowCharacter(name);
    }

    /// <summary> Opens Companions here on one of them. </summary>
    public void ShowCompanion(Entwine.Companions.CompanionConfig? companion)
    {
        if (companion != null)
            (tabs ??= new MainWindow(plugin, this)).ShowCompanion(companion);
        ShowTab(MainItem.Companions);
    }

    /// <summary> Opens Help and fixes on one character's backup. </summary>
    public void ShowSetupTools(string name)
    {
        SetupFor(name);
        Show(Page.Tools);
    }

    /// <summary> Whose backup Help and fixes is on; the main window says so too when that page is one of its tabs. </summary>
    internal void SetupFor(string name) => setupFor = name == plugin.Deformer.LocalName ? string.Empty : name;

    private bool IsTab(MainItem item) => MainMenu.IsTab(Config.MainOrder, Config.MainShown, Config.AdultContent, item);

    /// <summary> The first page that is listed: one that is no tab of the main window, or About when every one is. </summary>
    private void ShowFirst()
    {
        tabOpen = null;
        page = Page.About;
        foreach (var item in MainMenu.InSettings(Config.MainOrder, Config.MainShown, Config.AdultContent))
        {
            if (PageOf(item) is { } own)
                page = own;
            else
                tabOpen = item;
            break;
        }
    }

    /// <summary> The list on the left: what is no tab of the main window, the one open now even when it just became a tab, and About. </summary>
    private void GatherListed()
    {
        listed.Clear();
        var adult = Config.AdultContent;
        if (tabOpen is { } open && !adult && MainMenu.NeedsAdult(open))
            tabOpen = null;

        var here = MainMenu.InSettings(Config.MainOrder, Config.MainShown, adult);
        var now = tabOpen ?? ItemOf(page);
        foreach (var item in MainMenu.SettingsOrder)
        {
            if (!adult && MainMenu.NeedsAdult(item) || (!here.Contains(item) && now != item))
                continue;

            listed.Add(new Entry(PageOf(item), PageOf(item) == null ? item : null, MainMenu.Label(item), MainWindow.IconOf(item)));
        }

        listed.Add(new Entry(Page.About, null, AboutLabel, FontAwesomeIcon.InfoCircle));
    }

    /// <summary> The page that is drawn for one asked for: the main window's tabs are a fold on General now. </summary>
    private Page Shown(Page which)
    {
        if (which != Page.Menu)
            return which;

        showTabs = true;
        scrollToTabs = 4;
        return Page.General;
    }

    public override void Draw()
    {
        page = Shown(page);
        GatherListed();
        DrawSidebar();
        ImGui.SameLine(0f, 14f * S);

        // The page's head stays put above what scrolls: its title, and the search at its right.
        ImGui.BeginGroup();
        DrawPageHead();

        var moved = tabOpen;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("page", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        var finding = searchShown;
        if (shown && finding)
        {
            if (listToTop)
                ImGui.SetScrollY(0f);
            listToTop = false;
            DrawFound();
            Ui.SeePage("settings");
        }
        else if (shown)
        {
            plugin.Picker.DrawBanner();
            if (moved is { } tab)
                (tabs ??= new MainWindow(plugin, this)).DrawTabBody((MainWindow.Tab)tab);
            else
                DrawPageBody(page);
            Ui.SeePage("settings");
        }

        ImGui.EndChild();
        ImGui.EndGroup();

        // Whatever page is shown: a file picker opened from a tab's page stays until it is answered.
        tabs?.DrawDialogs();
    }

    /// <summary> What a page holds, without its title; the main window draws pages the user added as tabs with this too. </summary>
    internal void DrawPageBody(Page which)
    {
        // Toys without adult content is General.
        if (which == Page.Menu || (which == Page.Toys && !Config.AdultContent))
            which = Page.General;

        var before = Search.Place;
        Search.Place = ItemOf(which)?.ToString() ?? Search.About;
        switch (which)
        {
            case Page.General: DrawGeneral(); break;
            case Page.Keys: DrawKeys(); break;
            case Page.Pairs: DrawPairs(); break;
            case Page.Toys: DrawToys(); break;
            case Page.Tools: DrawTools(); break;
            default: DrawAbout(); break;
        }

        Search.Place = before;
    }

    private void DrawSidebar()
    {
        var width = 196f * S;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Theme.Sidebar);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8f, 10f) * S);
        var shown = ImGui.BeginChild("pages", new Vector2(width, 0f), true, ImGuiWindowFlags.NoScrollbar);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
        if (shown)
        {
            var min = ImGui.GetCursorScreenPos();
            var list = ImGui.GetWindowDrawList();
            var radius = 9f * S;
            Ui.Rings(list, min + new Vector2(radius * 1.62f + 6f * S, 16f * S), radius, 2.8f * S);
            list.AddText(min + new Vector2(radius * 3.24f + 18f * S, 6f * S), Theme.U32(Theme.Text), "Entwine");
            ImGui.Dummy(new Vector2(0f, 38f * S));

            var count = listed.Count;
            var spacing = ImGui.GetStyle().ItemSpacing.Y;
            var tight = count * (Ui.NavItemHeight() + spacing) + ImGui.GetFrameHeight() + spacing > ImGui.GetContentRegionAvail().Y;

            var between = spacing;
            var over = count * (Ui.NavItemHeight(true) + spacing) + ImGui.GetFrameHeight() + spacing - ImGui.GetContentRegionAvail().Y;
            if (tight && over > 0f && count > 0)
                between = MathF.Max(0f, spacing - MathF.Ceiling(over / count));

            var inner = ImGui.GetContentRegionAvail().X;
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, between));
            if (ListSeen.Length != count)
                ListSeen = new string[count];
            for (var i = 0; i < count; i++)
            {
                var entry = listed[i];
                ListSeen[i] = entry.Label;
                var open = !searchShown && (entry.Tab != null ? tabOpen == entry.Tab : tabOpen == null && page == entry.Page);
                if (Ui.NavItem(entry.Label, entry.Icon, open, inner, tight))
                {
                    // Leaving Body, Touch or Intimate for another page goes back to the user's own setup, as in the main window.
                    if (tabOpen is { } left && MainWindow.ShowsWho((MainWindow.Tab)left) && !(entry.Tab is { } next && MainWindow.ShowsWho((MainWindow.Tab)next)))
                        tabs?.StopEditing();
                    (page, tabOpen, searchShown) = (entry.Page ?? page, entry.Tab, false);
                }
            }

            ImGui.PopStyleVar();

            var foot = ImGui.GetFrameHeight();
            var room = ImGui.GetContentRegionAvail().Y - foot;
            if (room > 0f)
                ImGui.Dummy(new Vector2(0f, room - ImGui.GetStyle().ItemSpacing.Y));

            // The main switch is in the main window's header; this spot is the way to the Discord.
            FootSeen = DiscordLabel;
            if (Ui.DiscordButton("##discord", DiscordTip, Theme.Sidebar))
                Open(DiscordUrl);
        }

        ImGui.EndChild();
    }

    private void DrawPageHead()
    {
        if (searchShown)
            Refound();
        var (label, icon) = searchShown ? (foundTitle, FontAwesomeIcon.Search)
            : tabOpen is { } tab ? (MainMenu.Label(tab), MainWindow.IconOf(tab))
            : ItemOf(page) is { } item ? (MainMenu.Label(item), MainWindow.IconOf(item))
            : (AboutLabel, FontAwesomeIcon.InfoCircle);

        // A low box, so the head is hardly higher than its title alone.
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8f, 3f) * S);
        var top = ImGui.GetCursorPosY();
        var lower = (ImGui.GetFrameHeight() - ImGui.GetTextLineHeight()) * 0.5f;
        ImGui.SetCursorPosY(top + lower);
        Ui.Icon(icon, Theme.Pink, framed: false);
        ImGui.SameLine(0f, 8f * S);
        ImGui.TextUnformatted(label);
        ImGui.SameLine(0f, 0f);
        var right = ImGui.GetContentRegionMax().X;
        var width = Math.Clamp(right - ImGui.GetCursorPosX() - 16f * S, 90f * S, 210f * S);
        ImGui.SetCursorPos(new Vector2(right - width, top));
        DrawSearchBox(width);
        ImGui.PopStyleVar();
        Ui.GradientLine(0.8f);
        ImGui.Dummy(new Vector2(0f, 4f * S));
    }

    /// <summary> A card with a title that folds open and shut when clicked; the main window's Companions tab has one too. </summary>
    internal static bool BeginFold(string id, FontAwesomeIcon icon, string title, ref bool open, string? mark = null)
    {
        // A search result under this fold opens it, also while it is out of view.
        if (Search.Opens(id))
            open = true;
        if (!Ui.BeginCard(id, null, mark))
            return false;

        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var height = ImGui.GetFrameHeight();
        if (ImGui.InvisibleButton("##fold", new Vector2(width, height)))
            open = !open;
        var hovered = ImGui.IsItemHovered();
        Search.Named(title, title: true);

        var list = ImGui.GetWindowDrawList();
        var middle = min.Y + height * 0.5f;
        Ui.IconAt(list, icon, new Vector2(min.X + 9f * S, middle), Theme.U32(Theme.Pink));
        var size = ImGui.CalcTextSize(title);
        list.AddText(new Vector2(min.X + 26f * S, middle - size.Y * 0.5f), Theme.U32(Theme.Text), title);
        Ui.IconAt(list, open ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, new Vector2(min.X + width - 9f * S, middle), Theme.U32(hovered ? Theme.Text : Theme.Faint));
        return open;
    }

    private void DrawGeneral()
    {
        var deformer = plugin.Deformer;

        if (Ui.BeginCard("guide", Theme.Blend(0.5f)))
        {
            Ui.Icon(FontAwesomeIcon.Compass, Theme.Blend(0.5f));
            ImGui.SameLine(0f, 7f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Guide");
            Search.Named("Guide", "Pairing, touch, companions and more, step by step.", title: true);
            ImGui.SameLine(0f, 8f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, "Pairing, touch, companions and more");
            const string start = "Start the guide";
            ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(start, FontAwesomeIcon.Play));
            if (Ui.Button(start, FontAwesomeIcon.Play, primary: true))
                plugin.OpenGuide();
        }

        Ui.EndCard();

        if (Ui.BeginCard("adult", Config.AdultContent ? Theme.Pink : null, "adult-switch"))
        {
            var adult = Config.AdultContent;
            if (Ui.SwitchRow("Adult content (18+)",
                    "Penis, vagina, intimate mode and adult places to touch. Off: hidden and never sent to pairs.",
                    ref adult))
            {
                Config.AdultContent = adult;
                Config.Save();
                if (!adult)
                {
                    lock (deformer.Gate)
                        deformer.TestRunning = false;
                }

                deformer.Refresh();

                // Switched on: Body asks once what the player does, or shows it.
                if (adult)
                    plugin.OpenMain(MainWindow.Tab.Body);
            }
        }

        Ui.EndCard();

        if (Ui.BeginCard("waits"))
        {
            var off = Config.OffInDuty;
            if (Ui.SwitchRow("Off in duties and combat", "All of Entwine waits while you're in a duty or a fight, and goes on after it. Pairing stays connected.", ref off))
            {
                Config.OffInDuty = off;
                Config.Save();
                plugin.WatchBusy();
                deformer.Refresh();
            }
        }

        Ui.EndCard();

        if (Ui.BeginCard("joins"))
        {
            Ui.Section("Who joins in");
            var party = Config.PartyMode;
            if (Ui.SwitchRow("Add my party automatically", "Party members nearby join the scene, and leave when they leave the party.", ref party, Theme.Blue))
            {
                Config.PartyMode = party;
                Config.Save();
                deformer.Refresh();
            }

            var whom = (int)Config.LinkWith;
            if (Ui.ChoiceRow("Who my hands and parts work with", "Everyone else just passes by.", ref whom, LinkWithChoices))
            {
                Config.LinkWith = (LinkWith)whom;
                Config.Save();
            }

            Ui.RowLine();
            Ui.Section("Quick access");
            var bar = Config.ServerBar;
            if (Ui.SwitchRow("Show in the server info bar", "With how many of your pairs are near you. Click: on or off. Right-click: Entwine's window. Shift-click: pet and hold without a key.", ref bar))
            {
                Config.ServerBar = bar;
                Config.Save();
            }
        }

        Ui.EndCard();

        if (scrollToTabs > 0)
        {
            scrollToTabs--;
            ImGui.SetScrollHereY(0.05f);
        }

        DrawNotesFold();
        DrawTabsFold();
    }

    /// <summary> On the Pairs page, folded: what a sync plugin picked up, what pairs send, and what is passed on at all. </summary>
    private void DrawSharing()
    {
        if (BeginFold("sharing", FontAwesomeIcon.ShareAlt, "What is shared", ref showWhatIsShared))
        {
            Bullet("Your parts, your companions, and what your hands and intimate mode do, to your pairs nearby, locked for each of them.");
            Bullet("Entwine connects to nothing unless pairing is on. A sync plugin that supports Entwine passes your parts on by itself.");
            Bullet("A pair's setup is only used for their character, and never saved.");

            var deformer = plugin.Deformer;
            lock (deformer.Gate)
            {
                Ui.RowLine();
                ImGui.TextColored(Theme.Faint, "Through a sync plugin");
                if (deformer.LastAskedForLocal == 0)
                {
                    Status("waiting", Theme.Faint, "No sync plugin has asked for your parts yet.");
                }
                else
                {
                    var mine = deformer.LocalName.Length > 0 ? Config.SavedSetup(deformer.LocalName) : null;
                    Status("shared", Theme.Good, $"Picked up {Words.Ago(deformer.LastAskedForLocal)}: {(mine == null ? "the default parts" : Words.Summary(mine, Config.AdultContent))}");
                }

                Ui.RowLine();
                ImGui.TextColored(Theme.Faint, "What my pairs send");
                var count = 0;
                foreach (var received in deformer.AllReceived())
                {
                    if (!received.Settled)
                        continue;

                    count++;
                    var fresh = SyncFeedback.Strength(received.ChangedAt, Environment.TickCount64);
                    Ui.Dot(Theme.Blue, framed: false);
                    ImGui.SameLine(0f, 7f * S);
                    ImGui.TextUnformatted(received.Name);
                    ImGui.SameLine(0f, 8f * S);
                    ImGui.TextColored(Theme.Muted, Words.Summary(received.Setup, Config.AdultContent));
                    ImGui.SameLine(0f, 8f * S);
                    if (fresh > 0f)
                        Ui.Pill("updated", Theme.Blue with { W = fresh }, framed: false);
                    else
                        ImGui.TextColored(Theme.Faint, Words.Ago(received.ChangedAt));
                }

                if (count == 0)
                    Status("nobody", Theme.Faint, "No pair nearby sends a setup.");
            }
        }

        Ui.EndCard();
    }

    private static void Status(string pill, Vector4 colour, string text)
    {
        Ui.Pill(pill, colour, framed: false);
        ImGui.SameLine(0f, 8f * S);
        Ui.Wrapped(text);
    }

    private static void Bullet(string text)
    {
        Ui.Dot(Theme.Faint, framed: false);
        ImGui.SameLine(0f, 7f * S);
        Ui.Wrapped(text);
    }

    private string addByHandMessage = string.Empty;

    /// <summary> The button that opens one set up by hand on Body. </summary>
    internal const string EditByHandLabel = "Edit one";

    /// <summary> The list behind Edit one: those set up by hand in the scene, then those saved and not here. </summary>
    private void DrawEditByHand(Deform.Deformer deformer)
    {
        var local = deformer.LocalName;
        var any = false;
        lock (deformer.Gate)
        {
            foreach (var member in deformer.Scene)
            {
                if (member.Name == local || member.FromCompanion || member.Source != SetupSource.Debug)
                    continue;

                any = true;
                if (ImGui.Selectable(member.Name))
                    plugin.OpenCharacter(member.Name);
            }

            foreach (var saved in Config.Setups ?? [])
            {
                if (saved.Name == local || Config.IsCompanion(saved.Name) || deformer.Find(saved.Name) != null)
                    continue;

                any = true;
                if (ImGui.Selectable($"{saved.Name}  (not here)"))
                    plugin.OpenCharacter(saved.Name);
            }
        }

        if (!any)
            ImGui.TextColored(Theme.Muted, "Nobody set up by hand yet.");
    }

    /// <summary> Help and fixes: what helps a player when something goes wrong, and behind one switch the tools for testing and finding faults. </summary>
    private void DrawTools()
    {
        DrawSomethingWrong();
        DrawSetupCard();

        if (Config.AdultContent)
            DrawFitLines();

        DrawDeveloperSwitch();
        if (Config.DeveloperTools)
            DrawDeveloperTools();
    }

    /// <summary> Saving the scene and the event log: what a report needs. </summary>
    private void DrawSomethingWrong()
    {
        if (Ui.BeginCard("help-report", null, "help-report"))
        {
            Ui.Heading(FontAwesomeIcon.LifeRing, "Something looks wrong?");
            Ui.Wrapped("Save the scene while it happens, then send the scene folder and the event log with your report. Nothing is sent by itself.");
            ImGui.Spacing();

            var sceneFile = plugin.Deformer.SceneFile;
            ImGui.BeginDisabled(sceneFile.Busy || !Config.Works || FileLog.Path.Length == 0);
            if (Ui.Button("Save this scene", FontAwesomeIcon.Save,
                    tooltip: "Five seconds after the click, saves four seconds of the scene on this computer. Nothing is sent."))
                sceneFile.Start(System.IO.Path.Combine(FileLog.Home, "scenes", DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            ImGui.EndDisabled();
            if (!Config.Works && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                Ui.Tooltip("Switch Entwine on first.");

            ImGui.SameLine();
            ImGui.BeginDisabled(FileLog.Path.Length == 0);
            if (Ui.Button("Open the event log", FontAwesomeIcon.FileAlt, tooltip: FileLog.Path.Length > 0 ? $"Opens its folder. Today's file: {System.IO.Path.GetFileName(FileLog.Path)}. One file a day, kept for a week." : "Not started."))
                Open(System.IO.Path.GetDirectoryName(FileLog.Path) ?? string.Empty);
            ImGui.EndDisabled();

            if (sceneFile.Status.Length > 0)
                Ui.Wrapped(sceneFile.Status, Theme.Muted);
        }

        Ui.EndCard();
    }

    /// <summary> The one switch that shows the tools for testing and finding faults. </summary>
    private void DrawDeveloperSwitch()
    {
        if (Ui.BeginCard("help-developer", Config.DeveloperTools ? Theme.Lilac : null, "help-developer"))
        {
            var on = Config.DeveloperTools;
            if (Ui.CardTitle(FontAwesomeIcon.Code, "Developer tools", "Setting up others by hand, every setting of every part, measuring. Most players never need them.", ref on))
            {
                Config.DeveloperTools = on;
                Config.Save();
            }

            if (!on)
            {
                Ui.Wrapped("For testing and finding faults.", Theme.Faint);
                if (Config.DebugSetups)
                {
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(Theme.Lilac, "Setting up others by hand is on.");
                    ImGui.SameLine();
                    if (Ui.Button("Turn it off", FontAwesomeIcon.Times))
                        SetByHand(false);
                }
            }
        }

        Ui.EndCard();
    }

    private void SetByHand(bool on)
    {
        var deformer = plugin.Deformer;
        Config.DebugSetups = on;
        Config.Save();
        lock (deformer.Gate)
            deformer.Refresh();
    }

    /// <summary> Everything for testing and finding faults; only while Developer tools is on. </summary>
    private void DrawDeveloperTools()
    {
        var deformer = plugin.Deformer;

        DrawPairsGet();

        if (Ui.BeginCard("tools-byhand", Config.DebugSetups ? Theme.Lilac : null))
        {
            var byHand = Config.DebugSetups;
            if (Ui.SwitchRow("Set up other characters by hand",
                    "For characters whose players don't run Entwine. Only you see it.\nAdd them here. Edit is behind the dots on their card on Overview.",
                    ref byHand, Theme.Lilac))
                SetByHand(byHand);

            if (Config.DebugSetups)
            {
                if (Ui.Button(MainWindow.AddSomeoneLabel, FontAwesomeIcon.Plus, tooltip: "Puts a character nearby in, to set up by hand. Only on your screen."))
                    ImGui.OpenPopup("add-by-hand");
                ImGui.SameLine(0f, 6f * S);
                if (Ui.Button(EditByHandLabel, FontAwesomeIcon.UserEdit, tooltip: "Opens one set up by hand on Body, with Done to come back."))
                    ImGui.OpenPopup("edit-by-hand");
                if (ImGui.BeginPopup("edit-by-hand"))
                {
                    DrawEditByHand(deformer);
                    ImGui.EndPopup();
                }

                if (ImGui.BeginPopup("add-by-hand"))
                {
                    if (Pick.Menu(self: null) is { } picked)
                        addByHandMessage = MainWindow.AddByHand(Config, deformer, picked);

                    ImGui.EndPopup();
                }

                if (addByHandMessage.Length > 0)
                    Ui.Wrapped(addByHandMessage, Theme.Warn);
            }
        }

        Ui.EndCard();

        DrawAdvancedFold();

        if (BeginFold("motion", FontAwesomeIcon.Running, "Test motion", ref showTestMotion))
        {
            lock (deformer.Gate)
                tools.DrawTestMotion();
        }

        Ui.EndCard();

        if (BeginFold("pairs", FontAwesomeIcon.ShareAlt, "Pair sharing, tried out here", ref showPairTest))
            tools.DrawPairTest();
        Ui.EndCard();

        if (BeginFold("measure", FontAwesomeIcon.RulerCombined, "Measure between two bones", ref showMeasure))
            tools.DrawMeasure();
        Ui.EndCard();

        if (BeginFold("diagnostics", FontAwesomeIcon.Stethoscope, "Diagnostics", ref showDiagnostics))
            tools.DrawDiagnostics();
        Ui.EndCard();
    }

    /// <summary> Back up and restore a setup as a line of text, and every setting of its parts: the user's own, a companion's or one set up by hand. </summary>
    private void DrawSetupCard()
    {
        var deformer = plugin.Deformer;
        var local = deformer.LocalName;
        SetupCardSeen = string.Empty;
        if (setupFor.Length > 0 && !Config.IsCompanion(setupFor) && Config.SavedSetup(setupFor) == null && deformer.Find(setupFor) == null)
            setupFor = string.Empty;

        // Whose setup it is, known before the card: scrolled out of view it draws nothing, and the Advanced part editor under it still needs the name.
        setupName = setupFor.Length > 0 ? setupFor : local;
        if (setupName.Length > 0)
            setupParts ??= new PartsEditor(plugin);
        if (!Ui.BeginCard("tools-setup"))
        {
            Ui.EndCard();
            return;
        }

        Ui.CardTitle(FontAwesomeIcon.Save, "Back up and restore", "A setup as one line of text: a backup, or to send to a friend. Paste puts one back.");

        if (meFor != local)
            (meFor, meLabel) = (local, local.Length > 0 ? $"{local}  (me)" : "Me");
        var whose = setupFor.Length > 0 ? setupFor : meLabel;
        ImGui.SameLine(ImGui.GetContentRegionMax().X - 220f * S);
        ImGui.SetNextItemWidth(220f * S);
        if (ImGui.BeginCombo("##setup-for", whose))
        {
            if (ImGui.Selectable(meLabel, setupFor.Length == 0))
                setupFor = string.Empty;
            foreach (var companion in Config.Companions ?? [])
            {
                if (companion.Name != local && ImGui.Selectable($"{companion.Name}  (companion)", setupFor == companion.Name))
                    setupFor = companion.Name;
            }

            if (Config.DebugSetups)
            {
                foreach (var saved in Config.Setups ?? [])
                {
                    if (saved.Name != local && !Config.IsCompanion(saved.Name) && ImGui.Selectable(saved.Name, setupFor == saved.Name))
                        setupFor = saved.Name;
                }
            }

            ImGui.EndCombo();
        }

        // The list above may just have picked someone else.
        var name = setupName = setupFor.Length > 0 ? setupFor : local;
        Ui.RowLine();
        if (name.Length == 0)
        {
            Ui.Wrapped("Log in to a character first.");
            Ui.EndCard();
            return;
        }

        setupParts ??= new PartsEditor(plugin);
        lock (deformer.Gate)
            setupParts.DrawBackup(name);
        Ui.EndCard();
        if (SetupCardSeenOn)
            SetupCardSeen = $"{name}: Copy code, Paste code";
    }

    /// <summary> Whose setup the backup card showed this frame, for the Advanced part editor under Developer tools; empty when nobody's. </summary>
    private string setupName = string.Empty;

    /// <summary> Every setting of every part of the setup the backup card shows; under Developer tools, as it shows bone names. </summary>
    private void DrawAdvancedFold()
    {
        // The list of every setting is a card of its own under this fold: a search result in it opens the fold.
        if (Search.Opens("every"))
            showAdvanced = true;
        if (BeginFold("advanced", FontAwesomeIcon.SlidersH, "Advanced part editor", ref showAdvanced))
            Ui.Wrapped(setupName.Length > 0 ? $"Every setting of every part of {setupName}'s setup, bone names too. Rarely needed." : "Log in to a character first.");
        Ui.EndCard();

        // Scrolled out of view the fold is still open: saying it is not would drop the parts under it, and the page would jump back.
        var open = showAdvanced;
        if (open && setupName.Length > 0 && setupParts != null)
        {
            var deformer = plugin.Deformer;
            lock (deformer.Gate)
                setupParts.DrawAdvanced(setupName);
        }

        if (SetupCardSeenOn && open && setupName.Length > 0)
            SetupCardSeen += ", Advanced part editor";
    }

    /// <summary> For the offline checks only: <see cref="SetupCardSeen"/> is written. </summary>
    internal static bool SetupCardSeenOn { get; set; }

    private string meFor = "\u0001", meLabel = "Me";

    /// <summary> The fit lines over the game while a plug is linked: whether they show, and which of their three parts. </summary>
    private void DrawFitLines()
    {
        if (Ui.BeginCard("tools-fit-lines"))
        {
            var guides = Config.ShowGuides;
            if (Ui.CardTitle(FontAwesomeIcon.DraftingCompass, "Show fit lines", "Lines over the game while a plug is linked, to see how it fits. Only you see them.", ref guides))
            {
                Config.ShowGuides = guides;
                Config.Save();
            }

            // Its three parts only while it is on: greyed switches still looked on.
            if (!guides)
            {
                Ui.EndCard();
                return;
            }

            Ui.RowLine();
            var path = Config.GuidePath;
            if (Ui.SwitchRow("Path and dots", "Blue: the path it bends along. Orange dots: where it bends.", ref path))
            {
                Config.GuidePath = path;
                Config.Save();
            }

            var opening = Config.GuideOpening;
            if (Ui.SwitchRow("Opening", "Pink: the way in, and the edge of a vagina or anus as it is spread, taken from the body's own skin.", ref opening))
            {
                Config.GuideOpening = opening;
                Config.Save();
            }

            var room = Config.GuideRoom;
            if (Ui.SwitchRow("Room inside", "Green: the room inside the body that what is in keeps to.", ref room))
            {
                Config.GuideRoom = room;
                Config.Save();
            }
        }

        Ui.EndCard();
    }

    private void DrawAbout()
    {
        if (Ui.BeginCard("about"))
        {
            var min = ImGui.GetCursorScreenPos();
            var radius = 15f * S;
            Ui.Rings(ImGui.GetWindowDrawList(), min + new Vector2(radius * 1.62f + 4f * S, radius + 6f * S), radius, 4.2f * S);
            var textX = radius * 3.24f + 22f * S;
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + textX);
            ImGui.BeginGroup();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(VersionText);

            const string whatsNew = "What's new";
            ImGui.SameLine();
            ImGui.SetCursorPosX(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(whatsNew, FontAwesomeIcon.Star));
            if (Ui.Button(whatsNew, FontAwesomeIcon.Star, tooltip: "What each version brought."))
                plugin.OpenChangelog();
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Theme.Muted, "Characters that touch: hands that hold, hugs, parts that fit. It all runs on your computer.");
            ImGui.PopTextWrapPos();
            ImGui.EndGroup();
        }

        Ui.EndCard();

        if (Ui.BeginCard("plugins"))
        {
            Ui.Heading(FontAwesomeIcon.PuzzlePiece, "Other plugins");
            ImGui.TextColored(Theme.Muted, "Entwine needs none of these. Each adds something.");
            foreach (var (name, names, adds) in OtherPlugins)
                PluginRow(name, adds, PluginState(names));
            if (Config.AdultContent)
                PluginRow("Intiface Central", "Toys. An app on your computer, not a plugin.", -1);
        }

        Ui.EndCard();

        if (Ui.BeginCard("weblinks"))
        {
            LinkRow("Website", "entwine.kyuwu.com", FontAwesomeIcon.Globe, "Open", () => Open("https://entwine.kyuwu.com"));
            Ui.RowLine();
            LinkRow("Source and help", "github.com/Kyuwu/Entwine", FontAwesomeIcon.CodeBranch, "Open", () => Open("https://github.com/Kyuwu/Entwine"));
            Ui.RowLine();
            LinkRow(DiscordLabel, DiscordShown, FontAwesomeIcon.Comments, "Open", () => Open(DiscordUrl));
        }

        Ui.EndCard();

        if (Ui.BeginCard("commands"))
        {
            CommandsSeen.Clear();
            Ui.Heading(FontAwesomeIcon.Terminal, "In chat");
            Command("/entwine", "opens or closes the main window");
            Command("/entwine settings", "opens this window");
            Command("/entwine guide", "starts the guide");
            Command("/entwine changelog", "shows what's new");
            Command("/entwine on", "switches Entwine on");
            Command("/entwine off", "switches it off at once");
            Command("/entwine toggle", "on or off, for a macro");
            Command("/entwine hide", "nothing of Entwine on screen, or back");
            Command("/entwine touch", "pet and hold without a key, or stop");
            Command("/entwine feet", "clicks use your hands, your feet, or whatever reaches, in turn");
            if (Config.AdultContent)
                Command("/entwine slap", "a click slaps or pets by the place, always pets, or always slaps, in turn");
            Command("/entwine feel gentle", "how your hands pet and stroke: gentle, natural or firm");
            Command("/entwine stay", "a hold stays when you let go, or not; /entwine lift takes every hand and foot that stays off");
            Command("/entwine part left hand", "switches one of your parts on or off");
            Command("/entwine face smile 80", "keeps a face on, that strong; face off drops it");
            Command("/entwine speed 70", "your looping animations at that speed, kept and seen by pairs; speed off ends it");

            Command("/entwine shot", "a good shot of the animation you're in, or the usual camera again");

            Ui.RowLine();
            Ui.Section("Companions");
            Command("/entwine companion Name", "summons it, or sends it away when it is out");
            Command("/entwine dismiss", "sends all your companions away");
            Command("/entwine wheel", "opens the companion emote wheel");

            Ui.RowLine();
            Ui.Section("With someone");
            Command("/entwine sync", "puts their animation in step with yours");
            Command("/entwine adjust", "moves and turns one of you from where you are, or lets go");
            Command("/entwine adjust reset", "back to where you both really are");
            Command("/entwine lineup", "puts one of you exactly on the other's spot, or lets go");
            ImGui.SetCursorPosX(CommandColumn * S);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Theme.Faint, $"{Entwine.Intimate.ToolsWho.Whom} Add a name for someone else.");
            ImGui.PopTextWrapPos();

            if (Config.AdultContent)
            {
                Ui.RowLine();
                Ui.Section("Adult");
                Command("/entwine role give", "what you do: give, receive, both or touch");
                Command("/entwine keeps", "a hand you moved to and fro on a penis strokes on by itself, or not");
                if (Config.IntimateMode)
                {
                    Command("/entwine intimate", "opens the intimate menu, or starts on your own");
                    Command("/entwine intimate off", "ends the round");
                    Command("/entwine climax", "as the button; also faster, slower, again");
                }

                Command("/entwine cum", "cums now, with or without intimate mode");
                Command("/entwine cum push", "pushes out what fills you");
                Command("/entwine clean", "cleans the cum off you");
                Command("/entwine clean all", "cleans everything on your screen");
                Command("/entwine toys stop", "stops every toy and the toy link");
            }
        }

        Ui.EndCard();
    }

    /// <summary> The plugins Entwine works with: the name shown, their internal names, and what each adds. </summary>
    private static readonly (string Name, string[] Names, string Adds)[] OtherPlugins =
    [
        ("Penumbra", ["Penumbra"], "Mods on companions. Real body shapes for touch."),
        ("Glamourer", ["Glamourer"], "Companion looks."),
        ("Customize+", ["CustomizePlus"], "Companion body shapes."),
        ("MappingTheRealm", ["MappingTheRealm", "vnavmesh"], "Companions walk round walls. Until you switch, vnavmesh works too."),
        ("Lightless", ["LightlessSync", "Snowcloak", "PlayerSync"], "Pair with people you already sync with. Snowcloak and PlayerSync work too."),
    ];

    private static readonly Dictionary<string, int> PluginStates = new(StringComparer.OrdinalIgnoreCase);
    private static long pluginStatesAt;

    /// <summary> 2 when one of these plugins is installed and on, 1 when installed but off, 0 when none is installed. </summary>
    private static int PluginState(string[] names)
    {
        var now = Environment.TickCount64;
        if (now - pluginStatesAt > 2000)
        {
            pluginStatesAt = now;
            PluginStates.Clear();
            try
            {
                foreach (var installed in Plugin.PluginInterface.InstalledPlugins)
                {
                    var state = installed.IsLoaded ? 2 : 1;
                    if (!PluginStates.TryGetValue(installed.InternalName, out var had) || had < state)
                        PluginStates[installed.InternalName] = state;
                }
            }
            catch (Exception)
            {
            }
        }

        var best = 0;
        foreach (var name in names)
        {
            if (PluginStates.TryGetValue(name, out var state))
                best = Math.Max(best, state);
        }

        return best;
    }

    /// <summary> One plugin on one line: its name, whether it is here, and what it adds. -1 for something that is not a plugin. </summary>
    private static void PluginRow(string name, string adds, int state)
    {
        ImGui.PushID(name);
        Ui.RowLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(name);
        Search.Named(name, adds, row: true);
        ImGui.SameLine(130f * S);
        var (text, colour, tip) = state switch
        {
            2 => ("On", Theme.Good, "Installed and on."),
            1 => ("Off", Theme.Warn, "Installed but switched off in /xlplugins."),
            0 => ("Not installed", Theme.Faint, "Install it from /xlplugins to use this."),
            _ => ("App", Theme.Faint, "Download it from intiface.com."),
        };
        Ui.Pill(text, colour, tip);
        ImGui.SameLine(230f * S);
        ImGui.PushTextWrapPos(ImGui.GetContentRegionMax().X);
        ImGui.TextColored(Theme.Muted, adds);
        ImGui.PopTextWrapPos();
        ImGui.PopID();
    }

    private static void LinkRow(string label, string value, FontAwesomeIcon icon, string action, Action open)
    {
        ImGui.PushID(label);
        var buttonWidth = Ui.ButtonWidth(action, FontAwesomeIcon.ExternalLinkAlt);
        Ui.Icon(icon, Theme.Blue);
        ImGui.SameLine(0f, 8f * S);
        ImGui.BeginGroup();
        ImGui.TextUnformatted(label);
        Search.Named(label, value, row: true);
        ImGui.PushTextWrapPos(ImGui.GetContentRegionMax().X - buttonWidth - 12f * S);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() - 4f * S);
        ImGui.TextColored(Theme.Muted, value);
        ImGui.PopTextWrapPos();
        ImGui.EndGroup();
        ImGui.SameLine(ImGui.GetContentRegionMax().X - buttonWidth);
        if (Ui.Button(action, FontAwesomeIcon.ExternalLinkAlt))
            open();
        ImGui.PopID();
    }

    /// <summary> Where the words of a command start, before scaling. </summary>
    internal const float CommandColumn = 190f;

    /// <summary> For the checks: each command as the About page drew it last, with where it ends and where its words start. </summary>
    internal static readonly List<(string Command, Vector2 CommandMax, Vector2 WordsMin)> CommandsSeen = new();

    /// <summary> A command in blue and what it does beside it, wrapped; a command too long for its column puts its words on the next line. </summary>
    internal static void Command(string command, string does)
    {
        ImGui.TextColored(Theme.Blue, command);
        Search.Named(command, does, row: true);
        var end = ImGui.GetItemRectMax();
        var column = CommandColumn * S;
        if (ImGui.GetItemRectSize().X + 10f * S <= column)
            ImGui.SameLine(column);
        else
            ImGui.SetCursorPosX(column);
        var at = ImGui.GetCursorScreenPos();
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(Theme.Muted, does);
        ImGui.PopTextWrapPos();
        if (CommandsSeen.Count < 64)
            CommandsSeen.Add((command, end, at));
    }

    internal const string DiscordLabel = "Discord", DiscordShown = "discord.gg/aSdR25rjAg", DiscordUrl = "https://" + DiscordShown;

    private const string DiscordTip = "Entwine's Discord. Help, news and a place to say hi: " + DiscordShown + "\nOpens in your browser.";

    /// <summary> For the offline checks: what the foot of the side menu showed last. </summary>
    internal static string FootSeen { get; private set; } = string.Empty;

    internal static void Open(string target)
    {
        if (target.Length == 0)
            return;

        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e)
        {
            Plugin.Log.Warning($"Entwine could not open {target}: {e.Message}");
        }
    }
}
