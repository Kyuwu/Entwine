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
        Pairs = MainItem.Pairs,
        Toys = MainItem.Toys,
        Keys = MainItem.Keys,
        Tools = MainItem.Tools,
        General = MainItem.General,
    }

    /// <summary> Each tab's icon, one per <see cref="MainItem"/> in its order; the settings window's list of pages uses the same ones. </summary>
    internal static readonly FontAwesomeIcon[] TabIcons =
    [
        FontAwesomeIcon.Users, FontAwesomeIcon.HandHoldingHeart, FontAwesomeIcon.User, FontAwesomeIcon.Fire, FontAwesomeIcon.Film, FontAwesomeIcon.Walking,
        FontAwesomeIcon.Handshake, FontAwesomeIcon.Bolt, FontAwesomeIcon.Keyboard, FontAwesomeIcon.Wrench, FontAwesomeIcon.SlidersH,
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

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

    /// <summary> Brings one of the tabs to the front, on the user's own setup. </summary>
    public void Show(Tab which)
    {
        StopEditing();
        tab = which;
        visiting = which;
        IsOpen = true;
    }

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
        DrawTabs();
        ImGui.Spacing();

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var body = ImGui.BeginChild("body", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (body)
        {
            DrawTabBody(tab);
            Ui.SeePage("main");
        }

        ImGui.EndChild();
        DrawDialogs();
    }

    /// <summary> What a tab holds, without the row of tabs; the settings draw a tab the user took out of the row with this too, as a page. </summary>
    internal void DrawTabBody(Tab which)
    {
        tab = which;
        FollowEditing();

        // Someone else's setup is open only on Body, Touch and Intimate: this window leaving those for another tab goes back to the user's own.
        if (ShowsWho(drawn) && !ShowsWho(which))
            StopEditing();
        drawn = which;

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
            case Tab.Touch:
                DrawTouchTab();
                break;
            case Tab.Intimate:
                DrawIntimateTab();
                break;
            case Tab.Animations:
                DrawAnimationsTab();
                break;
            case Tab.Pairs or Tab.Toys or Tab.Keys or Tab.Tools or Tab.General:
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

        if (companion != null)
            ShowCompanion(companion);
        if (host != null)
            host.ShowTab(MainItem.Companions);
        else
            Show(Tab.Companions);
    }

    /// <summary> The row of tabs the user chose, in their order; a tab brought to the front from elsewhere joins it while it is the one shown. </summary>
    private void DrawTabs()
    {
        var shown = MainMenu.Shown(Config.MainOrder, Config.MainShown, Config.AdultContent);
        var item = (MainItem)tab;
        var own = shown.Count;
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

        TabsSeen = labels.ToArray();
        var picked = Ui.Segmented("tabs", at, labels, icons);
        if (picked != at)
            tab = (Tab)shown[picked];

        var place = shown.IndexOf((MainItem)tab);
        (inRow, inRowFrame) = (place >= 0 && place < own ? tab : null, ImGui.GetFrameCount());
    }

    // The tab this window drew last.
    private Tab drawn;

    /// <summary> Whether a tab can show someone else's setup, with the Editing bar. </summary>
    internal static bool ShowsWho(Tab which) => which is Tab.Body or Tab.Touch or Tab.Intimate;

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
        var controls = Ui.SwitchSize.X + 6f * scale + frame;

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
        if (Ui.IconButton("settings", FontAwesomeIcon.Cog, "Settings"))
            plugin.OpenSettings();
        ImGui.SameLine(0f, 6f * scale);
        var flipped = Config.Enabled;
        if (Ui.Switch("##main", ref flipped, Theme.MainSwitch, Theme.MainSwitch))
            plugin.SetEnabled(flipped, announce: false);
        GuideMarks.Item("main-switch");
        if (ImGui.IsItemHovered())
            Ui.Tooltip("Off: Entwine changes nothing. In chat: /entwine off.");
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
