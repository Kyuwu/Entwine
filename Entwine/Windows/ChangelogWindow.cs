using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary>
/// What is new: every version of Entwine, the newest first, each one a line that folds open to what it brought.
/// It opens by itself once after an update, in the middle of the screen, with the versions the user has not seen
/// marked; "Got it", or closing it, remembers that they have. The settings and /entwine changelog open it again.
/// </summary>
internal sealed class ChangelogWindow : Window
{
    private const float Width = 680f;
    private const float Height = 640f;

    /// <summary> Up to this many versions the user has not seen are all folded open; with more, only the newest is, and the rest are marked. </summary>
    private const int OpenAtMost = 3;

    private readonly Plugin plugin;

    /// <summary> The versions folded open, by number. </summary>
    private readonly HashSet<string> open = new(StringComparer.Ordinal);

    /// <summary> How high each open version turned out to be the frame before: its panel is drawn before what is in it. </summary>
    private readonly Dictionary<string, float> heights = new(StringComparer.Ordinal);

    /// <summary> The update has not been shown yet: the window waits for a quiet moment to open by itself. </summary>
    private bool waiting;

    /// <summary> How many versions, from the newest down, were new to the user when the window opened. They stay marked until it closes. </summary>
    private int unseen;

    private string lead = string.Empty;
    private string running = string.Empty;
    private bool placeNext;
    private bool toTop;
    private float colourBefore = 1f;

    private static float S => Theme.Scale;

    public ChangelogWindow(Plugin plugin)
        : base("What's new in Entwine##EntwineChangelog",
            ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoSavedSettings)
    {
        this.plugin = plugin;
        Size = new Vector2(Width, Height);
        SizeCondition = ImGuiCond.Always;
        waiting = Changelog.Due(Changelog.Versions, Config.LastSeenVersion, Changelog.Running);
    }

    private Configuration Config => plugin.Configuration;

    /// <summary> True while an update is still to be shown. </summary>
    public bool Waiting => waiting;

    /// <summary> How many versions are marked as new to the user right now. </summary>
    public int Unseen => unseen;

    /// <summary>
    /// Once a frame: after an update, opens the window by itself the first moment that suits. Not before a character
    /// is logged in, not while the guide is open, and not in a cutscene, in GPose, in a fight or between areas.
    /// </summary>
    public void OpenWhenDue(bool guideOpen)
    {
        if (!waiting || IsOpen || guideOpen || !Quiet())
            return;

        FileLog.Write($"what's new opens by itself: {Changelog.Running} is running, last seen {(Config.LastSeenVersion.Length > 0 ? Config.LastSeenVersion : "not known")}");
        Begin();
    }

    private static bool Quiet()
    {
        if (!Plugin.ClientState.IsLoggedIn || Plugin.ObjectTable.LocalPlayer == null || Plugin.ClientState.IsGPosing)
            return false;

        var condition = Plugin.Condition;
        return !condition[ConditionFlag.InCombat]
               && !condition[ConditionFlag.OccupiedInCutSceneEvent] && !condition[ConditionFlag.WatchingCutscene] && !condition[ConditionFlag.WatchingCutscene78]
               && !condition[ConditionFlag.BetweenAreas] && !condition[ConditionFlag.BetweenAreas51];
    }

    /// <summary> Opens the window because the user asked for it. </summary>
    public void Show() => Begin();

    private void Begin()
    {
        var all = Changelog.Versions;
        waiting = false;
        running = Changelog.Running;

        // What is new to the user is settled here, and stays so for as long as the window is open.
        unseen = Changelog.Due(all, Config.LastSeenVersion, running) ? Changelog.Unseen(all, Config.LastSeenVersion) : 0;
        lead = unseen > 1 ? $"{unseen} updates since you last looked" : all.Count > 0 ? all[0].Tagline : string.Empty;

        open.Clear();
        for (var i = 0; i < all.Count; i++)
        {
            if (i == 0 || (i < unseen && unseen <= OpenAtMost))
                open.Add(all[i].Number);
        }

        placeNext = true;
        toTop = true;
        IsOpen = true;
        BringToFront();
    }

    /// <summary> Remembers that the user has seen what this version brought. </summary>
    private void MarkSeen()
    {
        if (Changelog.Running.Length == 0 || Config.LastSeenVersion == Changelog.Running)
            return;

        Config.LastSeenVersion = Changelog.Running;
        Config.Save();
    }

    public override void OnClose() => MarkSeen();

    public override void PreDraw()
    {
        // A message, like a toast: in colour also while the main switch is off and the other windows are gray.
        colourBefore = Theme.Wake();
        Theme.Push();
        if (!placeNext)
            return;

        // Each time it opens, in the middle of the screen.
        placeNext = false;
        ImGui.SetNextWindowPos(ImGui.GetIO().DisplaySize * 0.5f, ImGuiCond.Always, new Vector2(0.5f, 0.5f));
    }

    public override void PostDraw()
    {
        Theme.Pop();
        Theme.Rest(colourBefore);
    }

    public override void Draw()
    {
        var all = Changelog.Versions;
        DrawHeader();

        // The button below stays where it is; only the versions scroll.
        var button = ImGui.GetTextLineHeight() + 18f * S;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("versions", new Vector2(0f, -(button + ImGui.GetStyle().ItemSpacing.Y + 4f * S)), false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            if (toTop)
            {
                toTop = false;
                ImGui.SetScrollY(0f);
            }

            if (all.Count == 0)
            {
                Ui.Wrapped("The list of changes could not be read. Every version is also described on github.com/Kyuwu/Entwine, under Releases.");
            }
            else
            {
                // The numbers and the dates each in a column of their own, so the eye runs down one of them.
                var numberWidth = 0f;
                var dateWidth = 0f;
                foreach (var version in all)
                {
                    numberWidth = MathF.Max(numberWidth, ImGui.CalcTextSize(version.Number).X);
                    dateWidth = MathF.Max(dateWidth, ImGui.CalcTextSize(version.Date).X);
                }

                // Clear of the scrollbar.
                var width = ImGui.GetContentRegionAvail().X - (ImGui.GetScrollMaxY() > 0f ? 6f * S : 0f);
                for (var i = 0; i < all.Count; i++)
                    DrawVersion(all[i], i, width, numberWidth, dateWidth);
            }
        }

        ImGui.EndChild();
        DrawFooter(button);
    }

    // ---- the parts of the window ----

    /// <summary> Entwine's mark and name with the version that is running, and under it what this window is and the newest version in a few words. </summary>
    private void DrawHeader()
    {
        var list = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var line = ImGui.GetTextLineHeight();
        var radius = 13f * S;
        var between = 5f * S;
        var height = MathF.Max(radius * 2f, line * 2f + between) + 6f * S;

        Ui.Rings(list, min + new Vector2(radius * 1.62f + 2f * S, height * 0.5f), radius, 3.8f * S);

        var x = min.X + radius * 3.24f + 16f * S;
        var first = MathF.Round(min.Y + (height - line * 2f - between) * 0.5f);
        var second = first + line + between;
        list.AddText(new Vector2(x, first), Theme.U32(Theme.Text), "Entwine");

        if (running.Length > 0)
        {
            var label = $"Version {running}";
            Ui.PillAt(list, new Vector2(min.X + width - Ui.PillWidth(label), first + line * 0.5f), label, Theme.Blue);
        }

        Ui.IconAt(list, FontAwesomeIcon.Star, new Vector2(x + 7f * S, second + line * 0.5f), Theme.U32(Theme.Pink));
        x += 21f * S;
        const string title = "What's new";
        list.AddText(new Vector2(x, second), Theme.U32(Theme.Pink), title);
        x += ImGui.CalcTextSize(title).X + 12f * S;
        if (lead.Length > 0)
            list.AddText(new Vector2(x, second), Theme.U32(Theme.Muted), Ui.Fit(lead, min.X + width - x));

        ImGui.Dummy(new Vector2(width, height));
        Ui.GradientLine(0.8f);
        ImGui.Dummy(new Vector2(0f, 3f * S));
    }

    /// <summary> One version: a line with its number, its date and what it was about, that folds open to the rest when clicked. </summary>
    private void DrawVersion(ChangelogVersion version, int index, float width, float numberWidth, float dateWidth)
    {
        ImGui.PushID(version.Number);
        var isOpen = open.Contains(version.Number);
        var current = version.Number == running;
        var fresh = index < unseen;

        var list = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var line = ImGui.GetTextLineHeight();
        var row = ImGui.GetFrameHeight() + 4f * S;
        var height = isOpen && heights.TryGetValue(version.Number, out var known) ? MathF.Max(known, row) : row;
        var max = min + new Vector2(width, height);
        var rounding = 8f * S;

        // The panel, with a bar at its edge for the version that is running and for the ones not seen yet.
        list.AddRectFilled(min, max, Theme.U32(Theme.Card), rounding);
        list.AddRect(min, max, Theme.U32(Theme.Line), rounding);
        var clicked = ImGui.InvisibleButton("##fold", new Vector2(width, row));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            list.AddRectFilled(min, min + new Vector2(width, row), Theme.U32(Theme.Raised, 0.55f), rounding);
        if (current || fresh)
            list.AddRectFilled(new Vector2(min.X + 1f, min.Y + 8f * S), new Vector2(min.X + 1f + 3f * S, max.Y - 8f * S), Theme.U32(current ? Theme.Pink : Theme.Blue), 2f * S);

        if (clicked)
        {
            if (isOpen)
                open.Remove(version.Number);
            else
                open.Add(version.Number);
        }

        var middle = min.Y + row * 0.5f;
        var top = MathF.Round(middle - line * 0.5f);
        var x = min.X + 18f * S;
        Ui.IconAt(list, isOpen ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight, new Vector2(x, middle), Theme.U32(hovered ? Theme.Text : Theme.Faint));
        x += 14f * S;
        list.AddText(new Vector2(x, top), Theme.U32(current ? Theme.PinkBright : Theme.Text), version.Number);
        x += numberWidth + 16f * S;
        list.AddText(new Vector2(x, top), Theme.U32(Theme.Muted), version.Date);
        x += dateWidth + 16f * S;

        var right = max.X - 10f * S;
        if (current || fresh)
        {
            var label = current ? "Current" : "New";
            right -= Ui.PillWidth(label);
            Ui.PillAt(list, new Vector2(right, middle), label, current ? Theme.Pink : Theme.Blue);
            right -= 10f * S;
        }

        list.AddText(new Vector2(x, top), Theme.U32(Theme.Text), Ui.Fit(version.Tagline, right - x));

        if (isOpen)
        {
            var pad = 16f * S;
            ImGui.Indent(pad);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 5f) * S);
            DrawContent(version, width - pad * 2f);
            ImGui.PopStyleVar();
            ImGui.Unindent(pad);

            // The panel ends a little under the last line; the next frame draws it that high.
            var under = 11f * S - 5f * S;
            heights[version.Number] = ImGui.GetCursorScreenPos().Y + under - min.Y;
            ImGui.Dummy(new Vector2(width, under));
        }

        ImGui.PopID();
    }

    /// <summary> What a version brought: its sections, each a title with a bar of colour and its points under it, or its one message. </summary>
    private static void DrawContent(ChangelogVersion version, float width)
    {
        var wrap = ImGui.GetCursorPosX() + width;
        if (!string.IsNullOrEmpty(version.Message))
        {
            ImGui.PushTextWrapPos(wrap);
            ImGui.TextUnformatted(version.Message);
            ImGui.PopTextWrapPos();
        }

        var sections = version.Sections;
        if (sections == null)
            return;

        var list = ImGui.GetWindowDrawList();
        var line = ImGui.GetTextLineHeight();
        for (var s = 0; s < sections.Count; s++)
        {
            // From pink at the first section to blue at the last.
            var accent = Theme.Blend(sections.Count > 1 ? s / (sections.Count - 1f) : 0f);
            if (s > 0)
                ImGui.Dummy(new Vector2(0f, 2f * S));

            var min = ImGui.GetCursorScreenPos();
            var strip = line + 8f * S;
            list.AddRectFilled(min, min + new Vector2(width, strip), Theme.U32(Theme.Raised, 0.6f), 6f * S);
            list.AddRectFilled(min + new Vector2(0f, 4f * S), min + new Vector2(3f * S, strip - 4f * S), Theme.U32(accent), 2f * S);
            list.AddText(new Vector2(min.X + 12f * S, MathF.Round(min.Y + (strip - line) * 0.5f)), Theme.U32(accent), sections[s].Title);
            ImGui.Dummy(new Vector2(width, strip));

            foreach (var item in sections[s].Items)
            {
                var at = ImGui.GetCursorScreenPos();
                ImGui.Dummy(new Vector2(22f * S, line));
                list.AddCircleFilled(new Vector2(at.X + 14f * S, at.Y + line * 0.5f + 1f * S), 2.5f * S, Theme.U32(accent, 0.85f), 12);
                ImGui.SameLine(0f, 0f);
                ImGui.PushTextWrapPos(wrap);
                ImGui.TextUnformatted(item);
                ImGui.PopTextWrapPos();
            }
        }
    }

    /// <summary> The one button: seen, and away. </summary>
    private void DrawFooter(float height)
    {
        // A thin line where the list ends, so a version cut off by it reads as scrolled, not as broken.
        var edge = ImGui.GetCursorScreenPos() - new Vector2(0f, ImGui.GetStyle().ItemSpacing.Y);
        ImGui.GetWindowDrawList().AddLine(edge, edge + new Vector2(ImGui.GetContentRegionAvail().X, 0f), Theme.U32(Theme.Line, 0.8f));

        var width = 200f * S;
        ImGui.SetCursorPos(new Vector2((ImGui.GetWindowSize().X - width) * 0.5f, ImGui.GetCursorPosY() + 4f * S));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(9f * S, (height - ImGui.GetTextLineHeight()) * 0.5f));
        var done = Ui.Button("Got it", FontAwesomeIcon.Check, primary: true, width: width, tooltip: "Find this again in the settings, on the About page, or type /entwine changelog.");
        ImGui.PopStyleVar();
        if (!done)
            return;

        MarkSeen();
        IsOpen = false;
    }
}
