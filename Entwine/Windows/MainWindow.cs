using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary>
/// The window people live in: who is in the scene and what is linked, the user's companions, the parts of the
/// user's own character, and how it touches and may be touched. Everything that is set once and left alone sits in the settings window.
/// </summary>
internal sealed partial class MainWindow : Window
{
    public enum Tab
    {
        Scene,
        Companions,
        Mine,
        Touch,
    }

    private static readonly string[] TabNames = ["Scene", "Companions", "My character", "Touch"];
    private static readonly FontAwesomeIcon[] TabIcons = [FontAwesomeIcon.Users, FontAwesomeIcon.Walking, FontAwesomeIcon.User, FontAwesomeIcon.HandHoldingHeart];

    private readonly Plugin plugin;
    private readonly PartsEditor parts;
    private Tab tab;

    public MainWindow(Plugin plugin)
        : base("Entwine##EntwineMain")
    {
        this.plugin = plugin;
        parts = new PartsEditor(plugin);
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(430, 340),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        Size = new Vector2(470, 660);
        SizeCondition = ImGuiCond.FirstUseEver;

        // Only the part below the tabs scrolls.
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
    /// <remarks> The preview uses this to take its pictures; the plugin itself opens the window with Toggle. </remarks>
    public void Show(Tab which)
    {
        tab = which;
        IsOpen = true;
    }

    private void RememberOpen(bool open)
    {
        if (plugin.Configuration.WindowOpen == open)
            return;

        // Not worth a write of the whole settings file each time the window opens or closes: it goes with the next
        // save, and at the latest when the plugin unloads.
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
        tab = (Tab)Ui.Segmented("tabs", (int)tab, TabNames, TabIcons);
        ImGui.Spacing();

        // The part below the tabs scrolls by itself, so the header and the tabs stay where they are.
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
                default:
                    DrawMineTab();
                    break;
            }
        }

        ImGui.EndChild();
    }

    /// <summary> Shows what is wrong, if anything. False when the plugin cannot work at all. </summary>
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

        // The switch and the way to the settings, at the right.
        var frame = ImGui.GetFrameHeight();
        var controls = Ui.SwitchSize.X + 6f * scale + frame;

        // Where the word below shows, for the guide to point at.
        GuideMarks.Rect("header-status", new Vector2(textX - 1f * scale, min.Y - 2f * scale), new Vector2(min.X + width - controls - 8f * scale, min.Y + height + 2f * scale));

        // At the right of the title line, small and faint: how many Entwine users have pairing on right now. Only
        // when the mailbox says, and only when it fits beside the title.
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

        // Beside the title, a word that comes and goes: a change went out to the pairs, or one came in.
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
        // The main switch keeps its colour while everything else is gray, and beckons a little: it is what to press.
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

    // The count of who is online as it was last shown, so the same number does not make a new string every frame.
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

                // Each hug shows up once on either character, as each hold does on either hand.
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

            // Each hold shows up once on either hand.
            links += holds / 2;
            if (deformer.Scene.Count == 0)
                return "Nobody is in the scene yet.";

            var who = here == 1 ? "1 character here" : $"{here} characters here";
            return links == 0 ? $"{who}, nothing linked" : $"{who}, {Words.Count(links, "link")} active";
        }
    }
}
