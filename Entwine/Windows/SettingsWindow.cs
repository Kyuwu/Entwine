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

    /// <summary> The pages in the list on the left, with the same icons as the main window's tabs.
    /// Page.Menu is not a page of its own any more: it opens General with the tabs section open. </summary>
    private static readonly (Page Page, string Label, FontAwesomeIcon Icon)[] Pages =
    [
        (Page.General, "General", MainWindow.IconOf(MainItem.General)),
        (Page.Pairs, "Pairs", MainWindow.IconOf(MainItem.Pairs)),
        (Page.Keys, "Keys", MainWindow.IconOf(MainItem.Keys)),
        (Page.Toys, "Toys", MainWindow.IconOf(MainItem.Toys)),
        (Page.Tools, "Help and fixes", MainWindow.IconOf(MainItem.Tools)),
        (Page.About, "About", FontAwesomeIcon.InfoCircle),
    ];

    private static readonly string[] LinkWithChoices = ["Everyone in my scene", "My pairs and party", "Only my pairs"];

    private static readonly string VersionText = $"Entwine {Changelog.Running}";

    private readonly Plugin plugin;
    private readonly ToolsPanel tools;

    private Page page;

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

    /// <summary> Opens the window on a page. </summary>
    public void Show(Page which)
    {
        page = which;
        IsOpen = true;
        BringToFront();
    }

    /// <summary> Opens Help and fixes on one character's backup. </summary>
    public void ShowSetupTools(string name)
    {
        setupFor = name == plugin.Deformer.LocalName ? string.Empty : name;
        Show(Page.Tools);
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
        DrawSidebar();
        ImGui.SameLine(0f, 14f * S);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("page", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            DrawPageTitle();
            plugin.Picker.DrawBanner();
            DrawPageBody(page);
        }

        ImGui.EndChild();
    }

    /// <summary> What a page holds, without its title; the main window draws pages the user added as tabs with this too. </summary>
    internal void DrawPageBody(Page which)
    {
        switch (Shown(which))
        {
            case Page.General: DrawGeneral(); break;
            case Page.Keys: DrawKeys(); break;
            case Page.Pairs: DrawPairs(); break;
            case Page.Toys when Config.AdultContent: DrawToys(); break;
            case Page.Toys: DrawGeneral(); break;
            case Page.Tools: DrawTools(); break;
            default: DrawAbout(); break;
        }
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

            bool Listed(Page which) => !(which == Page.Toys && !Config.AdultContent);

            var listed = 0;
            foreach (var entry in Pages)
                listed += Listed(entry.Page) ? 1 : 0;
            var spacing = ImGui.GetStyle().ItemSpacing.Y;
            var tight = listed * (Ui.NavItemHeight() + spacing) + ImGui.GetFrameHeight() + spacing > ImGui.GetContentRegionAvail().Y;

            var between = spacing;
            var over = listed * (Ui.NavItemHeight(true) + spacing) + ImGui.GetFrameHeight() + spacing - ImGui.GetContentRegionAvail().Y;
            if (tight && over > 0f && listed > 0)
                between = MathF.Max(0f, spacing - MathF.Ceiling(over / listed));

            var inner = ImGui.GetContentRegionAvail().X;
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, between));
            foreach (var (which, label, icon) in Pages)
            {
                if (Listed(which) && Ui.NavItem(label, icon, page == which, inner, tight))
                    page = which;
            }

            ImGui.PopStyleVar();

            var foot = ImGui.GetFrameHeight();
            var room = ImGui.GetContentRegionAvail().Y - foot;
            if (room > 0f)
                ImGui.Dummy(new Vector2(0f, room - ImGui.GetStyle().ItemSpacing.Y));
            var on = Config.Enabled;
            var flipped = Ui.Switch("##main", ref on, Theme.MainSwitch, Theme.MainSwitch);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(on ? Theme.Text : Theme.Muted, on ? "Entwine is on" : "Entwine is off");
            if (ImGui.IsItemClicked())
            {
                on = !on;
                flipped = true;
            }

            if (ImGui.IsItemHovered())
                Ui.Tooltip("Off: Entwine changes nothing.");
            if (flipped)
                plugin.SetEnabled(on, announce: false);
        }

        ImGui.EndChild();
    }

    private void DrawPageTitle()
    {
        foreach (var (which, label, icon) in Pages)
        {
            if (which != page)
                continue;

            ImGui.Dummy(new Vector2(0f, 2f * S));
            Ui.Icon(icon, Theme.Pink, framed: false);
            ImGui.SameLine(0f, 8f * S);
            ImGui.TextUnformatted(label);
            Ui.GradientLine(0.8f);
            ImGui.Dummy(new Vector2(0f, 4f * S));
        }
    }

    /// <summary> A card with a title that folds open and shut when clicked; the main window's Companions tab has one too. </summary>
    internal static bool BeginFold(string id, FontAwesomeIcon icon, string title, ref bool open, string? mark = null)
    {
        if (!Ui.BeginCard(id, null, mark))
            return false;

        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var height = ImGui.GetFrameHeight();
        if (ImGui.InvisibleButton("##fold", new Vector2(width, height)))
            open = !open;
        var hovered = ImGui.IsItemHovered();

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
                    "Penis, vagina, intimate mode and adult places to touch. Off: hidden, inactive and never sent to pairs.",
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
            if (Ui.SwitchRow("Show in the server info bar", "At the top right of the screen. Click: on or off. Right-click: this plugin's window. Shift-click: pet and hold without a key.", ref bar))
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

    /// <summary> The button that puts someone in by hand, only with setting up by hand on. </summary>
    internal const string AddByHandLabel = "Add someone";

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
            ImGui.BeginDisabled(sceneFile.Busy || !Config.Enabled || FileLog.Path.Length == 0);
            if (Ui.Button("Save this scene", FontAwesomeIcon.Save,
                    tooltip: "Five seconds after the click, saves four seconds of the scene to a folder on this computer: where the bodies in it are and which models they show. Nothing is sent."))
                sceneFile.Start(System.IO.Path.Combine(FileLog.Home, "scenes", DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            ImGui.EndDisabled();
            if (!Config.Enabled && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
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
            if (Ui.CardTitle(FontAwesomeIcon.Code, "Developer tools", "Setting up others by hand, every setting of every part, measuring, test motion and the numbers behind the scene. Most players never need them.", ref on))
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

        if (Ui.BeginCard("tools-byhand", Config.DebugSetups ? Theme.Lilac : null))
        {
            var byHand = Config.DebugSetups;
            if (Ui.SwitchRow("Set up other characters by hand",
                    "For characters whose players don't run Entwine. Saved on this computer, and only you see it. Add them here, then Edit on their card on Overview.",
                    ref byHand, Theme.Lilac))
                SetByHand(byHand);

            if (Config.DebugSetups)
            {
                if (Ui.Button(AddByHandLabel, FontAwesomeIcon.Plus, tooltip: "Puts a character nearby in, to set up by hand. Only on your screen."))
                    ImGui.OpenPopup("add-by-hand");
                ImGui.SameLine(0f, 6f * S);
                if (Ui.Button(EditByHandLabel, FontAwesomeIcon.UserEdit, tooltip: "Opens one set up by hand on Body, with Done to come back. Edit on their card on Overview does the same."))
                    ImGui.OpenPopup("edit-by-hand");
                if (ImGui.BeginPopup("edit-by-hand"))
                {
                    DrawEditByHand(deformer);
                    ImGui.EndPopup();
                }

                if (ImGui.BeginPopup("add-by-hand"))
                {
                    if (Pick.Menu("Myself") is { } picked)
                    {
                        addByHandMessage = deformer.Add(picked) != null ? string.Empty
                            : deformer.Scene.Count >= Deform.Deformer.MaxMembers ? $"Only {Deform.Deformer.MaxMembers} can be in at once." : "That character has no name.";
                    }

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
        setupName = string.Empty;
        if (!Ui.BeginCard("tools-setup"))
        {
            Ui.EndCard();
            return;
        }

        Ui.CardTitle(FontAwesomeIcon.Save, "Back up and restore", "A setup as one line of text: keep it as a backup, or send it to a friend. Paste puts one back; Undo is there for a few seconds.");
        if (setupFor.Length > 0 && !Config.IsCompanion(setupFor) && Config.SavedSetup(setupFor) == null && deformer.Find(setupFor) == null)
            setupFor = string.Empty;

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

        var name = setupFor.Length > 0 ? setupFor : local;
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
        setupName = name;
        if (SetupCardSeenOn)
            SetupCardSeen = $"{name}: Copy code, Paste code";
    }

    /// <summary> Whose setup the backup card showed this frame, for the Advanced part editor under Developer tools; empty when nobody's. </summary>
    private string setupName = string.Empty;

    /// <summary> Every setting of every part of the setup the backup card shows; under Developer tools, as it shows bone names. </summary>
    private void DrawAdvancedFold()
    {
        var open = BeginFold("advanced", FontAwesomeIcon.SlidersH, "Advanced part editor", ref showAdvanced);
        if (open)
            Ui.Wrapped(setupName.Length > 0 ? $"Every setting of every part of {setupName}'s setup, bone names too. Rarely needed." : "Log in to a character first.");
        Ui.EndCard();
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
            if (Ui.CardTitle(FontAwesomeIcon.DraftingCompass, "Show fit lines", "Lines over the game while a penis or another plug is linked, to see how it fits. Only you see them.", ref guides))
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
            Command("/entwine part penis", "switches one of your parts on or off");
            Command("/entwine face smile 80", "keeps a face on, that strong; face off drops it");
            Command("/entwine speed 70", "your looping animations at that speed, kept and seen by pairs; speed off ends it");

            Ui.RowLine();
            Ui.Section("Companions");
            Command("/entwine companion Name", "summons it, or sends it away when it is out");
            Command("/entwine dismiss", "sends all your companions away");
            Command("/entwine wheel", "opens the companion emote wheel");

            Ui.RowLine();
            Ui.Section("With someone");
            Command("/entwine sync", "puts their animation in step with yours");
            Command("/entwine lineup", "draws them on your spot, or lets go");
            Command("/entwine lineup reset", "clears the nudges");
            ImGui.SetCursorPosX(CommandColumn * S);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Theme.Faint, $"{Entwine.Intimate.ToolsWho.Whom} Add a name for someone else.");
            ImGui.PopTextWrapPos();

            if (Config.AdultContent)
            {
                Ui.RowLine();
                Ui.Section("Adult");
                Command("/entwine role give", "what you do: give, receive, both or touch");
                if (Config.IntimateMode)
                {
                    Command("/entwine intimate", "brings the intimate menu back");
                    Command("/entwine intimate off", "ends the round for both of you");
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
        ("vnavmesh", ["vnavmesh"], "Companions walk round walls."),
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
