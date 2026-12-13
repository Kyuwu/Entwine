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
        Keys,
        Pairs,
        Sharing,
        Others,
        Toys,
        Tools,
        About,
    }

    private static readonly (Page Page, string Label, FontAwesomeIcon Icon, string Lead)[] Pages =
    [
        (Page.General, "General", FontAwesomeIcon.SlidersH, "Settings for every character."),
        (Page.Keys, "Keys", FontAwesomeIcon.Keyboard, "Every key Entwine uses."),
        (Page.Pairs, "Pairs", FontAwesomeIcon.UserFriends, "Pair with friends. No other plugin needed."),
        (Page.Sharing, "Sharing", FontAwesomeIcon.ShareAlt, "What your pairs get from you, and what you use of theirs."),
        (Page.Others, "Other characters", FontAwesomeIcon.UserEdit, "Parts of your companions, and of characters you set up by hand."),
        (Page.Toys, "Toys", FontAwesomeIcon.Bolt, "Toys through Intiface Central, following what your character feels."),
        (Page.Tools, "Tools", FontAwesomeIcon.Wrench, "For testing and finding faults."),
        (Page.About, "About", FontAwesomeIcon.InfoCircle, "What this is, and where to find more."),
    ];

    private static readonly string[] LinkWithChoices = ["Everyone in my scene", "My pairs and party", "Only my pairs"];

    private static readonly string VersionText = $"Entwine {Changelog.Running}";

    private readonly Plugin plugin;
    private readonly PartsEditor parts;
    private readonly ToolsPanel tools;

    private Page page;
    private string othersName = string.Empty;

    private bool showTestMotion;
    private bool showPairTest;
    private bool showMeasure;
    private bool showDiagnostics;

    private bool showWhatIsShared;

    public SettingsWindow(Plugin plugin)
        : base("Entwine Settings##EntwineSettings")
    {
        this.plugin = plugin;
        parts = new PartsEditor(plugin);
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

    /// <summary> The Other characters page has something to show: characters are set up by hand, or the user has companions, whose parts are set there. </summary>
    private bool OthersShown => Config.DebugSetups || Config.Companions is { Count: > 0 };

    /// <summary> Opens the window on a page; for the Other characters page, on one character. </summary>
    public void Show(Page which, string? character = null)
    {
        page = which;
        if (character != null && character != othersName)
        {
            othersName = character;
            parts.Reset();
        }

        IsOpen = true;
        BringToFront();
    }

    public override void Draw()
    {
        DrawSidebar();
        ImGui.SameLine(0f, 14f * S);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("page", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            DrawPageTitle();
            plugin.Picker.DrawBanner();
            switch (page)
            {
                case Page.General: DrawGeneral(); break;
                case Page.Keys: DrawKeys(); break;
                case Page.Pairs: DrawPairs(); break;
                case Page.Sharing: DrawSharing(); break;
                case Page.Others when OthersShown: DrawOthers(); break;
                case Page.Others: DrawTools(); break;
                case Page.Toys when Config.AdultContent: DrawToys(); break;
                case Page.Toys: DrawGeneral(); break;
                case Page.Tools: DrawTools(); break;
                default: DrawAbout(); break;
            }
        }

        ImGui.EndChild();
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

            bool Listed(Page which) => !(which == Page.Toys && !Config.AdultContent) && !(which == Page.Others && !OthersShown);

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
            foreach (var (which, label, icon, _) in Pages)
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
        foreach (var (which, label, icon, lead) in Pages)
        {
            if (which != page)
                continue;

            ImGui.Dummy(new Vector2(0f, 2f * S));
            Ui.Icon(icon, Theme.Pink, framed: false);
            ImGui.SameLine(0f, 8f * S);
            ImGui.TextUnformatted(label);
            Ui.Help(lead);
            Ui.GradientLine(0.8f);
            ImGui.Dummy(new Vector2(0f, 4f * S));
        }
    }

    /// <summary> A card with a title that folds open and shut when clicked. </summary>
    private static bool BeginFold(string id, FontAwesomeIcon icon, string title, ref bool open)
    {
        if (!Ui.BeginCard(id))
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
            ImGui.TextColored(Theme.Muted, "Pairing, touch and hugs, in eight steps");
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
                    "Plugs, sockets and adult places to touch. Off: hidden, inactive and never sent to pairs.",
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
            if (Ui.ChoiceRow("Who can link with me", "Who your hands and parts link with. Everyone else just passes by.", ref whom, LinkWithChoices))
            {
                Config.LinkWith = (LinkWith)whom;
                Config.Save();
            }

            Ui.RowLine();
            Ui.Section("Quick access");
            var bar = Config.ServerBar;
            if (Ui.SwitchRow("Show in the server info bar", "At the top right of the screen. Click: on or off. Right-click: this plugin's window. Shift-click: touch without a key.", ref bar))
            {
                Config.ServerBar = bar;
                Config.Save();
            }
        }

        Ui.EndCard();

        if (Ui.BeginCard("companions"))
        {
            Ui.Section("Companions");
            var paths = Config.CompanionPaths;
            if (Ui.SwitchRow("Walk round walls", "With the vnavmesh plugin they take the stairs too. Without it they come straight.", ref paths))
            {
                Config.CompanionPaths = paths;
                Config.Save();
                FileLog.Write(paths ? "companions: paths round walls on" : "companions: paths round walls off: companions come straight");
            }

            if (paths && !plugin.Companions.PathsPresent)
                Ui.Wrapped("vnavmesh is not installed.", Theme.Muted);

            var toPairs = Config.ShowCompanionsToPairs;
            if (Ui.SwitchRow("Pairs see my companions", "Your pairs nearby see your companions, without your mods. Off: they see none.", ref toPairs))
            {
                Config.ShowCompanionsToPairs = toPairs;
                Config.Save();
                FileLog.Write(toPairs ? "companions: your pairs see your companions again" : "companions: your pairs see none of your companions from now");
            }

            DrawPairsCompanionsRow();
        }

        Ui.EndCard();

        if (Ui.BeginCard("look"))
        {
            Ui.Section("Look");
            var fade = Config.BlendTime;
            if (Ui.SliderRow("Fade time", "How long links take to fade in and out.", ref fade, 0f, 1.5f, "%.2f s", Configuration.Defaults.BlendTime, out var letGo))
                Config.BlendTime = fade;
            if (letGo)
                Config.Save();

            var rings = Config.ActRings;
            if (Ui.ChoiceRow("Marks while petting", "While your pet key is held. Outline: a thin line round the place under the mouse, pink where your hand gets there. Rings: a ring on every place others allow.", ref rings, ActInput.RingNames))
            {
                Config.ActRings = rings;
                Config.Save();
            }
        }

        Ui.EndCard();
    }

    private static readonly string[] AtOnce = ["1 at once", "2 at once", "3 at once", "4 at once"];

    /// <summary> One line, with the other companion settings: whether the pairs' companions show here, and how many at once. </summary>
    private void DrawPairsCompanionsRow()
    {
        var show = Config.ShowPairsCompanions;
        var most = Math.Clamp(Config.PairsCompanionsMost, 1, AtOnce.Length);
        var choice = 110f * S;
        var gap = 10f * S;
        Ui.BeginRow("Show my pairs' companions",
            "Companions your Entwine pairs nearby have out. Only a few show at once; hide one on the Companions tab.",
            choice + gap + Ui.SwitchSize.X);
        ImGui.SetNextItemWidth(choice);
        ImGui.BeginDisabled(!show);
        if (ImGui.BeginCombo("##most", AtOnce[most - 1]))
        {
            for (var i = 0; i < AtOnce.Length; i++)
            {
                if (ImGui.Selectable(AtOnce[i], i == most - 1) && i != most - 1)
                {
                    Config.PairsCompanionsMost = i + 1;
                    Config.Save();
                    plugin.Companions.AskReplan();
                }
            }

            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip("How many of your pairs' companions show at once.");

        ImGui.SameLine(0f, gap);
        if (Ui.Switch("##show", ref show))
        {
            Config.ShowPairsCompanions = show;
            Config.Save();
            plugin.Companions.AskReplan();
            FileLog.Write(show ? "companions: your pairs' companions show again" : "companions: your pairs' companions do not show from now");
        }

        Ui.EndRow();
    }

    private void DrawSharing()
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (Ui.BeginCard("sending", Config.ShareWithPairs ? Theme.Pink : null))
            {
                var share = Config.ShareWithPairs;
                if (Ui.SwitchRow("Share my setup through a sync plugin",
                        "A sync plugin that supports Entwine passes your parts to your pairs there. Pairs made in Entwine don't need this.",
                        ref share))
                {
                    Config.ShareWithPairs = share;
                    Config.Save();
                    deformer.Refresh();
                }

                if (Config.ShareWithPairs && deformer.LastAskedForLocal == 0)
                {
                    Status("waiting", Theme.Warn, "No sync plugin has asked for it yet.");
                }
                else if (Config.ShareWithPairs)
                {
                    var mine = deformer.LocalName.Length > 0 ? Config.SavedSetup(deformer.LocalName) : null;
                    Status("shared", Theme.Good, $"Picked up {Words.Ago(deformer.LastAskedForLocal)}: {(mine == null ? "the default parts" : Words.Summary(mine, Config.AdultContent))}");
                }
            }

            Ui.EndCard();

            if (Ui.BeginCard("receiving", Config.AcceptFromPairs ? Theme.Blue : null))
            {
                var accept = Config.AcceptFromPairs;
                if (Ui.SwitchRow("Use the setups my pairs send",
                        "Pairs who share a setup join the scene with the parts they chose. Off: what they send is ignored.",
                        ref accept, Theme.Blue))
                {
                    Config.AcceptFromPairs = accept;
                    Config.Save();
                    deformer.Refresh();
                }

                var count = 0;
                foreach (var received in deformer.AllReceived())
                {
                    if (!received.Settled)
                        continue;

                    if (count++ == 0)
                    {
                        Ui.RowLine();
                        if (!Config.AcceptFromPairs)
                            ImGui.TextColored(Theme.Muted, "Sent, but not used");
                    }

                    var fresh = SyncFeedback.Strength(received.ChangedAt, Environment.TickCount64);
                    Ui.Dot(Config.AcceptFromPairs ? Theme.Blue : Theme.Faint, framed: false);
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

            Ui.EndCard();
        }

        if (BeginFold("what", FontAwesomeIcon.ShieldAlt, "What is passed on, and what is not", ref showWhatIsShared))
        {
            Bullet("Only the parts you switched on.");
            Bullet("Nothing about what your character does.");
            Bullet("Entwine connects to nothing unless pairing is on. Through a sync plugin, that plugin passes it on.");
            Bullet("A pair's setup is only used for their character, and never saved.");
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

    private void DrawOthers()
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (Config.DebugSetups)
            {
                if (Ui.BeginCard("byhand", Theme.Lilac))
                {
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted("Setting up by hand is on");
                    Ui.Help("Characters that send no setup use one you make here, saved on this computer. Only you see it.");
                    const string where = "Switch in Tools";
                    ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(where, FontAwesomeIcon.Wrench));
                    if (Ui.Button(where, FontAwesomeIcon.Wrench))
                        page = Page.Tools;

                    ImGui.Dummy(Vector2.Zero);
                }

                Ui.EndCard();
            }

            if (!OthersShown)
                return;

            var local = deformer.LocalName;
            var names = new List<string>();
            if (Config.DebugSetups)
            {
                foreach (var sceneMember in deformer.Scene)
                {
                    if (sceneMember.Name != local)
                        names.Add(sceneMember.Name);
                }

                foreach (var saved in Config.Setups ?? [])
                {
                    if (saved.Name != local && !names.Contains(saved.Name))
                        names.Add(saved.Name);
                }
            }

            foreach (var companion in Config.Companions ?? [])
            {
                if (companion.Name != local && !names.Contains(companion.Name))
                    names.Add(companion.Name);
            }

            if (names.Count == 0)
            {
                Ui.Wrapped("Add a character on the Scene tab first.");
                return;
            }

            if (!names.Contains(othersName))
            {
                othersName = names[0];
                parts.Reset();
            }

            var member = deformer.Find(othersName);

            var theirOwn = member?.Source == SetupSource.Pair;
            if (Ui.BeginCard("who"))
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Muted, "Character");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(MathF.Min(280f * S, ImGui.GetContentRegionAvail().X));
                if (ImGui.BeginCombo("##character", othersName))
                {
                    foreach (var name in names)
                    {
                        var inScene = deformer.Find(name) != null;
                        if (ImGui.Selectable(inScene ? name : $"{name}  (not in the scene)", name == othersName))
                        {
                            othersName = name;
                            parts.Reset();
                        }
                    }

                    ImGui.EndCombo();
                }

                if (member == null)
                {
                    Ui.Wrapped("Not in the scene. Add it on the Scene tab.");
                }
                else if (member.Received != null && !Config.AcceptFromPairs)
                {
                    Ui.Wrapped($"{member.Name} sends their own setup, but using pairs' setups is off (Sharing page). You see this instead.", Theme.Blue);
                }
                else if (member.Received != null)
                {
                    var prefer = Config.PrefersOwn(othersName);
                    Ui.Wrapped(prefer
                        ? $"{member.Name} sends their own setup, but you set it aside. You see this instead."
                        : $"{member.Name} sends their own setup ({Words.Summary(member.Received.Setup, Config.AdultContent)}). Nothing to set here.",
                        Theme.Blue);
                    if (Ui.LabeledSwitch($"Set {member.Name} up myself instead", ref prefer,
                            "Only on your screen. For testing: what they sent is what they chose."))
                    {
                        Config.SetPrefersOwn(othersName, prefer);
                        Config.Save();
                        deformer.Refresh();
                        theirOwn = !prefer;
                    }
                }
            }

            Ui.EndCard();
            if (!theirOwn)
                parts.Draw(othersName, mine: false);
        }
    }

    private void DrawTools()
    {
        var deformer = plugin.Deformer;

        if (Ui.BeginCard("tools-byhand", Config.DebugSetups ? Theme.Lilac : null))
        {
            var byHand = Config.DebugSetups;
            if (Ui.SwitchRow("Set up other characters by hand",
                    "For characters whose players don't run Entwine. Saved on this computer, and only you see it. Adds the Other characters page.",
                    ref byHand, Theme.Lilac))
            {
                Config.DebugSetups = byHand;
                Config.Save();
                lock (deformer.Gate)
                    deformer.Refresh();
            }

            if (Config.DebugSetups)
            {
                if (Ui.Button("Open Other characters", FontAwesomeIcon.UserEdit))
                    page = Page.Others;
            }
        }

        Ui.EndCard();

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
            LinkRow("Event log", FileLog.Path.Length > 0 ? FileLog.Path : "not started", FontAwesomeIcon.FileAlt, "Show",
                () => Open(System.IO.Path.GetDirectoryName(FileLog.Path) ?? string.Empty));
        }

        Ui.EndCard();

        if (Ui.BeginCard("commands"))
        {
            Ui.Heading(FontAwesomeIcon.Terminal, "In chat");
            Command("/entwine", "opens or closes the main window");
            Command("/entwine settings", "opens this window");
            Command("/entwine guide", "starts the guide");
            Command("/entwine changelog", "shows what's new");
            Command("/entwine wheel", "opens the companion emote wheel");
            Command("/entwine touch", "pet and hold without a key, or stop");
            Command("/entwine feet", "clicks use your hands, your feet, or whatever reaches, in turn");
            Command("/entwine hide", "nothing of Entwine on screen, or back");
            Command("/entwine part penis", "switches one of your parts on or off");
            Command("/entwine sync", "puts their animation in step with yours");
            Command("/entwine lineup", "draws them on your spot, or lets go");
            Command("/entwine lineup reset", "clears the nudges");
            ImGui.SetCursorPosX(170f * S);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Theme.Faint, $"{Entwine.Intimate.ToolsWho.Whom} Add a name for someone else.");
            ImGui.PopTextWrapPos();

            if (Config.AdultContent && Config.IntimateMode)
            {
                Command("/entwine intimate", "brings the intimate menu back");
                Command("/entwine intimate off", "leaves intimate mode");
                Command("/entwine climax", "as the button; also faster, slower, again");
            }

            Command("/entwine on", "switches Entwine on");
            Command("/entwine off", "switches it off at once");
            Command("/entwine toggle", "on or off, for a macro");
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

    private static void Command(string command, string does)
    {
        ImGui.TextColored(Theme.Blue, command);
        ImGui.SameLine(170f * S);
        ImGui.TextColored(Theme.Muted, does);
    }

    private static void Open(string target)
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
