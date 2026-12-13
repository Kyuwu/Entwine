using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary> The window people live in: who is in the scene and what is linked, the user's companions, the parts of the user's own character, and how it touches and may be touched. </summary>
internal sealed partial class MainWindow : Window
{
    public enum Tab
    {
        Scene,
        Companions,
        Mine,
        Touch,

        /// <summary> Intimate mode and what a body does while something is in it. </summary>
        Intimate,
    }

    private static readonly string[] TabNames = ["Scene", "Companions", "My character", "Touch", "Intimate"];
    private static readonly FontAwesomeIcon[] TabIcons = [FontAwesomeIcon.Users, FontAwesomeIcon.Walking, FontAwesomeIcon.User, FontAwesomeIcon.HandHoldingHeart, FontAwesomeIcon.Fire];

    private readonly Plugin plugin;
    private readonly PartsEditor parts;
    private readonly IntimatePanel intimate;
    private Tab tab;

    public MainWindow(Plugin plugin)
        : base("Entwine##EntwineMain")
    {
        this.plugin = plugin;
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

        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            IconOffset = new Vector2(2, 1),
            Click = _ => plugin.OpenSettings(),
            ShowTooltip = () => ImGui.SetTooltip("Settings"),
        });
    }

    public override void OnOpen() => RememberOpen(true);

    public override void OnClose() => RememberOpen(false);

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

    /// <summary> Brings one of the tabs to the front. </summary>
    public void Show(Tab which)
    {
        tab = which;
        IsOpen = true;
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
        var tabs = Config.AdultContent ? TabNames.Length : TabNames.Length - 1;
        if (tab == Tab.Intimate && !Config.AdultContent)
            tab = Tab.Touch;
        tab = (Tab)Ui.Segmented("tabs", (int)tab, TabNames.AsSpan(0, tabs), TabIcons.AsSpan(0, tabs));
        ImGui.Spacing();

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var body = ImGui.BeginChild("body", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (body)
        {
            switch (tab)
            {
                case Tab.Scene:
                    DrawSceneTab();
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
                default:
                    DrawMineTab();
                    break;
            }
        }

        ImGui.EndChild();
        intimate.DrawDialogs();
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

        return true;
    }

    /// <summary> The top of the window: the mark, one line on what is going on, the way to the settings, and the main switch. </summary>
    private void DrawHeader()
    {
        var scale = Theme.Scale;
        var on = Config.Enabled;
        var line = ImGui.GetTextLineHeight();
        var height = line * 2f + 6f * scale;
        var width = ImGui.GetContentRegionAvail().X;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();

        var ringRadius = 10f * scale;
        var ringsWidth = ringRadius * 2f * 1.62f;
        Ui.Rings(list, min + new Vector2(ringsWidth * 0.5f + 2f * scale, height * 0.5f), ringRadius, 3f * scale, 0.6f + 0.4f * Theme.Life);

        var textX = min.X + ringsWidth + 14f * scale;
        var title = on ? "Entwine is on" : "Entwine is off";
        list.AddText(new Vector2(textX, min.Y), Theme.U32(on ? Theme.Text : Theme.Muted), title);
        list.AddText(new Vector2(textX, min.Y + line + 4f * scale), Theme.U32(Theme.Muted), HeaderStatus());

        var frame = ImGui.GetFrameHeight();
        var controls = Ui.SwitchSize.X + 6f * scale + frame;

        GuideMarks.Rect("header-status", new Vector2(textX - 1f * scale, min.Y - 2f * scale), new Vector2(min.X + width - controls - 8f * scale, min.Y + height + 2f * scale));

        var right = min.X + width - controls - 8f * scale;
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
        var flipped = on;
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

    private string HeaderStatus()
    {
        if (!Config.Enabled)
            return "No bone is changed.";

        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            var here = 0;
            var links = 0;
            var holds = 0;
            foreach (var member in deformer.Scene)
            {
                if (member.Present)
                    here++;

                foreach (var plug in member.Runtime.Plugs)
                {
                    if (Config.AdultContent && Words.IsLinked(plug))
                        links++;
                }

                if (member.Runtime.HugPartner != null && member.Runtime.HugWeight > 0.01f)
                    holds++;

                foreach (var hand in member.Runtime.Hands)
                {
                    if (Words.IsHolding(hand))
                        holds++;
                    else if (Words.IsTouching(hand))
                        links++;
                }
            }

            links += holds / 2;
            if (deformer.Scene.Count == 0)
                return "Nobody is in the scene yet.";

            var who = here == 1 ? "1 character here" : $"{here} characters here";
            return links == 0 ? $"{who}, nothing linked" : $"{who}, {Words.Count(links, "link")} active";
        }
    }
}
