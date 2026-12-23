using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary> What is new: every version of Entwine, the newest first, each one a line that folds open to what it brought. A second tab thanks the people whose work is in Entwine. </summary>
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

    /// <summary> How many versions, from the newest down, were new to the user when the window opened. </summary>
    private int unseen;

    /// <summary> The new versions whose notes have not been read to their end since the window opened. While there are any it does not close: not by its cross, by Escape or by a click on its
    /// button, which has to be held then (see <see cref="DrawHold"/>). Empty for somebody who looks them up again. </summary>
    private readonly HashSet<string> toRead = new(StringComparer.Ordinal);

    /// <summary> How far the button that is held to skip the notes has filled, 0 to 1. </summary>
    private float held;

    /// <summary> How long it is held for that, and how long it takes to empty again once it is let go, in seconds. </summary>
    internal const float HoldFor = 2.5f, HoldEmpties = 0.4f;

    /// <summary> True while the new notes are neither read to the end nor skipped. </summary>
    internal bool Locked => toRead.Count > 0;

    /// <summary> For the offline checks: how far the button has filled, and its middle as last drawn. </summary>
    internal float Held => held;
    internal Vector2 ButtonAt { get; private set; }

    private static readonly string[] TabNames = ["What's new", "Contributors"];
    private static readonly FontAwesomeIcon[] TabIcons = [FontAwesomeIcon.Star, FontAwesomeIcon.Heart];

    /// <summary> The tab shown: 0 for the versions, 1 for the contributors. </summary>
    private int tab;

    /// <summary> For the offline checks: the names the Contributors tab last drew. </summary>
    internal static readonly List<string> ContributorsSeen = [];

    /// <summary> For the offline checks: every tagline, title and point the versions tab last drew, and the lines saying what was hidden. </summary>
    internal static readonly List<string> TextSeen = [];

    /// <summary> Where the pictures come from: out of the plugin, by Dalamud, which loads one when it is first asked for and lets it go once it is not. Null while it is on its way. </summary>
    internal static Func<string, ImTextureID?> PictureSource = static name
        => Plugin.Textures?.GetFromManifestResource(typeof(Changelog).Assembly, Changelog.PictureResource(name)).GetWrapOrDefault()?.Handle;

    /// <summary> For the offline checks: every picture the versions tab last drew, where, and whether it was there yet. </summary>
    internal static readonly List<(string Name, Vector2 Min, Vector2 Max, bool Loaded)> PicturesSeen = [];

    /// <summary> "2 adult changes hidden.", made once per number. </summary>
    private static readonly Dictionary<int, string> HiddenTexts = new();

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
        waiting = Changelog.Due(Changelog.Versions, Config.LastSeenVersion, Changelog.Running, Config.AdultContent);
    }

    private Configuration Config => plugin.Configuration;

    /// <summary> True while an update is still to be shown. </summary>
    public bool Waiting => waiting;

    /// <summary> How many versions are marked as new to the user right now. </summary>
    public int Unseen => unseen;

    /// <summary> Once a frame: after an update, opens the window by itself the first moment that suits. </summary>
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

        unseen = Changelog.Due(all, Config.LastSeenVersion, running, adult: true) ? Changelog.Unseen(all, Config.LastSeenVersion) : 0;
        lead = unseen > 1 ? $"{unseen} updates since you last looked" : string.Empty;

        open.Clear();
        for (var i = 0; i < all.Count; i++)
        {
            if (i == 0 || (i < unseen && unseen <= OpenAtMost))
                open.Add(all[i].Number);
        }

        // What is new and open is there to be read; the versions that stay folded are only marked.
        (held, var fresh) = (0f, Math.Min(unseen, all.Count));
        toRead.Clear();
        for (var i = 0; i < fresh; i++)
        {
            if (open.Contains(all[i].Number))
                toRead.Add(all[i].Number);
        }

        LetClose();
        tab = 0;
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

    /// <summary> The cross and Escape, only once the notes are read or skipped. </summary>
    private void LetClose() => ShowCloseButton = RespectCloseHotkey = !Locked;

    /// <summary> Closed some other way with the notes unread, it comes back the next time Entwine starts. </summary>
    public override void OnClose()
    {
        if (!Locked)
            MarkSeen();
    }

    public override void PreDraw()
    {
        colourBefore = Theme.Wake();
        Theme.Push();
        LetClose();
        if (!placeNext)
            return;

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
        var adult = Config.AdultContent;
        TextSeen.Clear();
        PicturesSeen.Clear();
        DrawHeader(lead.Length > 0 ? lead : all.Count > 0 ? all[0].TaglineFor(adult) : string.Empty);
        if (Contributors.Groups.Count > 0)
        {
            tab = Ui.Segmented("tabs", tab, TabNames, TabIcons);
            ImGui.Dummy(new Vector2(0f, 2f * S));
        }
        else
        {
            tab = 0;
        }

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

            if (tab == 1)
            {
                DrawContributors(ImGui.GetContentRegionAvail().X - (ImGui.GetScrollMaxY() > 0f ? 6f * S : 0f));
            }
            else if (all.Count == 0)
            {
                Ui.Wrapped("The list of changes couldn't be read. See github.com/Kyuwu/Entwine, under Releases.");
            }
            else
            {
                var numberWidth = 0f;
                var dateWidth = 0f;
                foreach (var version in all)
                {
                    numberWidth = MathF.Max(numberWidth, ImGui.CalcTextSize(version.Number).X);
                    dateWidth = MathF.Max(dateWidth, ImGui.CalcTextSize(version.Date).X);
                }

                var width = ImGui.GetContentRegionAvail().X - (ImGui.GetScrollMaxY() > 0f ? 6f * S : 0f);
                for (var i = 0; i < all.Count; i++)
                    DrawVersion(all[i], i, width, numberWidth, dateWidth, adult);
            }
        }

        ImGui.EndChild();
        DrawFooter(button);
    }

    /// <summary> Entwine's mark and name with the version that is running, and under it what this window is and the newest version in a few words. </summary>
    private void DrawHeader(string lead)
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
    private void DrawVersion(ChangelogVersion version, int index, float width, float numberWidth, float dateWidth, bool adult)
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

        var tagline = version.TaglineFor(adult);
        Seen(tagline);
        list.AddText(new Vector2(x, top), Theme.U32(Theme.Text), Ui.Fit(tagline, right - x));

        if (isOpen)
        {
            var pad = 16f * S;
            ImGui.Indent(pad);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 5f) * S);
            DrawContent(version, width - pad * 2f, adult);
            ImGui.PopStyleVar();
            ImGui.Unindent(pad);

            var under = 11f * S - 5f * S;
            heights[version.Number] = ImGui.GetCursorScreenPos().Y + under - min.Y;
            ImGui.Dummy(new Vector2(width, under));

            // Its last line has come into view: read. Folded shut it is not, or a click on its title would do for reading.
            if (ImGui.GetCursorScreenPos().Y - under <= ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y + 2f * S)
                toRead.Remove(version.Number);
        }

        ImGui.PopID();
    }

    /// <summary> Draws a version's sections, each with a title and its points, or its single message.
    /// Without adult content, adult sections are hidden and one line says how many points that left out. </summary>
    private static void DrawContent(ChangelogVersion version, float width, bool adult)
    {
        var wrap = ImGui.GetCursorPosX() + width;
        if (!string.IsNullOrEmpty(version.Message))
        {
            Seen(version.Message);
            ImGui.PushTextWrapPos(wrap);
            ImGui.TextUnformatted(version.Message);
            ImGui.PopTextWrapPos();
        }

        var sections = version.Sections;
        if (sections == null)
            return;

        var groups = 0;
        string? title = null;
        foreach (var section in sections)
        {
            if (!adult && section.Adult)
                continue;
            if (section.Title != title)
                groups++;
            title = section.Title;
        }

        var list = ImGui.GetWindowDrawList();
        var line = ImGui.GetTextLineHeight();
        var group = -1;
        title = null;
        var accent = Theme.Blend(0f);
        for (var s = 0; s < sections.Count; s++)
        {
            if (!adult && sections[s].Adult)
                continue;

            if (sections[s].Title != title)
            {
                group++;
                title = sections[s].Title;
                accent = Theme.Blend(groups > 1 ? group / (groups - 1f) : 0f);
                if (group > 0)
                    ImGui.Dummy(new Vector2(0f, 2f * S));

                Seen(title);
                TitleStrip(list, title, accent, width, line);
            }

            DrawPicture(list, sections[s].Picture, width);
            foreach (var item in sections[s].Items)
            {
                Seen(item);
                var at = ImGui.GetCursorScreenPos();
                ImGui.Dummy(new Vector2(22f * S, line));
                list.AddCircleFilled(new Vector2(at.X + 14f * S, at.Y + line * 0.5f + 1f * S), 2.5f * S, Theme.U32(accent, 0.85f), 12);
                ImGui.SameLine(0f, 0f);
                ImGui.PushTextWrapPos(wrap);
                ImGui.TextUnformatted(item);
                ImGui.PopTextWrapPos();
            }
        }

        var hidden = adult ? 0 : version.AdultCount();
        if (hidden == 0)
            return;

        if (!HiddenTexts.TryGetValue(hidden, out var text))
            HiddenTexts[hidden] = text = $"{Words.Count(hidden, "adult change")} hidden.";
        Seen(text);
        if (group >= 0)
            ImGui.Dummy(new Vector2(0f, 1f * S));
        ImGui.PushTextWrapPos(wrap);
        ImGui.TextColored(Theme.Faint, text);
        ImGui.PopTextWrapPos();
        if (ImGui.IsItemHovered())
            Ui.Tooltip("Switch on adult content (Settings, General) to see them.");
    }

    /// <summary> A section's small picture, as wide as it is made for or as fits. Its room is there from the first frame, so nothing under it moves once it has loaded; out of view it is not asked for. </summary>
    private static void DrawPicture(ImDrawListPtr list, string? name, float width)
    {
        if (Changelog.PictureSize(name) is not { } made)
            return;

        var size = new Vector2(made.Width, made.Height) * (S / Changelog.PictureDensity);
        if (size.X > width)
            size *= width / size.X;
        size = new Vector2(MathF.Round(size.X), MathF.Round(size.Y));

        var min = ImGui.GetCursorScreenPos() + new Vector2(0f, 2f * S);
        min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
        var max = min + size;
        ImGui.Dummy(size + new Vector2(0f, 5f * S));
        if (!ImGui.IsItemVisible())
            return;

        ImTextureID? picture = null;
        try
        {
            picture = PictureSource(name!);
        }
        catch (Exception)
        {
            // The notes are for reading: without its picture a section still says it all.
        }

        var rounding = 6f * S;
        if (picture is { } loaded)
            list.AddImageRounded(loaded, min, max, Vector2.Zero, Vector2.One, 0xFFFFFFFF, rounding);
        else
            list.AddRectFilled(min, max, Theme.U32(Theme.Raised, 0.4f), rounding);
        list.AddRect(min, max, Theme.U32(Theme.Line), rounding);
        if (PicturesSeen.Count < 256)
            PicturesSeen.Add((name!, min, max, picture != null));
    }

    private static void Seen(string text)
    {
        if (TextSeen.Count < 4096)
            TextSeen.Add(text);
    }

    /// <summary> The people whose work is in Entwine: each kind under its title, each person a line with what is theirs and a way to them. </summary>
    private static void DrawContributors(float width)
    {
        ContributorsSeen.Clear();
        var list = ImGui.GetWindowDrawList();
        var line = ImGui.GetTextLineHeight();
        var groups = Contributors.Groups;

        ImGui.Dummy(new Vector2(0f, 2f * S));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.TextColored(Theme.Muted, "Entwine uses work these people made and shared. Thank you!");
        ImGui.PopTextWrapPos();
        ImGui.Dummy(new Vector2(0f, 4f * S));

        var nameWidth = 0f;
        foreach (var group in groups)
        {
            foreach (var person in group.People)
                nameWidth = MathF.Max(nameWidth, ImGui.CalcTextSize(person.Name).X);
        }

        for (var g = 0; g < groups.Count; g++)
        {
            var accent = Theme.Blend(groups.Count > 1 ? g / (groups.Count - 1f) : 0f);
            if (g > 0)
                ImGui.Dummy(new Vector2(0f, 6f * S));

            TitleStrip(list, groups[g].Title, accent, width, line);

            ImGui.PushID(groups[g].Title);
            foreach (var person in groups[g].People)
            {
                ContributorsSeen.Add(person.Name);
                ImGui.PushID(person.Name);
                var at = ImGui.GetCursorScreenPos();
                var row = ImGui.GetFrameHeight();
                var frame = ImGui.GetFrameHeight();
                var linked = person.Link.Length > 0;
                var right = at.X + width - (linked ? frame + 4f * S : 0f);
                var top = MathF.Round(at.Y + (row - line) * 0.5f);

                Ui.IconAt(list, FontAwesomeIcon.Heart, new Vector2(at.X + 14f * S, at.Y + row * 0.5f), Theme.U32(accent, 0.85f));
                var x = at.X + 28f * S;
                list.AddText(new Vector2(x, top), Theme.U32(Theme.Text), person.Name);
                x += nameWidth + 16f * S;
                if (person.For.Length > 0)
                    list.AddText(new Vector2(x, top), Theme.U32(Theme.Muted), Ui.Fit(person.For, right - x - 6f * S));

                if (linked)
                {
                    ImGui.SetCursorScreenPos(new Vector2(right, at.Y));
                    if (Ui.IconButton("link", FontAwesomeIcon.ExternalLinkAlt, $"Opens {person.Link} in your browser."))
                        SettingsWindow.Open(person.Link);
                }

                ImGui.SetCursorScreenPos(at);
                ImGui.Dummy(new Vector2(width, row));
                ImGui.PopID();
            }

            ImGui.PopID();
        }
    }

    /// <summary> The bar over a group of lines, with the group's title in its colour. </summary>
    private static void TitleStrip(ImDrawListPtr list, string title, Vector4 accent, float width, float line)
    {
        var min = ImGui.GetCursorScreenPos();
        var strip = line + 8f * S;
        list.AddRectFilled(min, min + new Vector2(width, strip), Theme.U32(Theme.Raised, 0.6f), 6f * S);
        list.AddRectFilled(min + new Vector2(0f, 4f * S), min + new Vector2(3f * S, strip - 4f * S), Theme.U32(accent), 2f * S);
        list.AddText(new Vector2(min.X + 12f * S, MathF.Round(min.Y + (strip - line) * 0.5f)), Theme.U32(accent), title);
        ImGui.Dummy(new Vector2(width, strip));
    }

    /// <summary> The button while the notes are unread: held, it fills from left to right, and full it closes the window; let go, it empties. True once it is full. </summary>
    private bool DrawHold(Vector2 size)
    {
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;
        ImGui.InvisibleButton("##hold", size);
        var hovered = ImGui.IsItemHovered();
        var holding = hovered && ImGui.IsItemActive();

        // A frame that took long counts for no more than a tenth of a second: a hitch does not skip anything.
        var step = Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f);
        held = Math.Clamp(held + (holding ? step / HoldFor : -step / HoldEmpties), 0f, 1f);

        var list = ImGui.GetWindowDrawList();
        var rounding = ImGui.GetStyle().FrameRounding;
        list.AddRectFilled(min, max, Theme.U32(hovered ? Theme.RaisedHover : Theme.Raised), rounding);
        if (held > 0f)
        {
            // The whole button in pink, cut off where it has got to, so its corners stay round.
            list.PushClipRect(min, new Vector2(min.X + size.X * held, max.Y), true);
            list.AddRectFilled(min, max, Theme.U32(Theme.Pink), rounding);
            list.PopClipRect();
        }

        list.AddRect(min, max, Theme.U32(Theme.Pink, hovered ? 0.7f : 0.35f), rounding);
        var words = holding ? "Keep holding..." : "Scroll to the end, or hold";
        var icon = holding ? FontAwesomeIcon.HourglassHalf : FontAwesomeIcon.ArrowDown;
        var text = ImGui.CalcTextSize(words);
        var x = min.X + (size.X - text.X - 21f * S) * 0.5f;
        Ui.IconAt(list, icon, new Vector2(x + 7f * S, min.Y + size.Y * 0.5f), Theme.U32(Theme.Text));
        list.AddText(new Vector2(MathF.Round(x + 21f * S), MathF.Round(min.Y + (size.Y - text.Y) * 0.5f)), Theme.U32(Theme.Text), words);
        if (hovered && !holding)
            Ui.Tooltip("See what's new first: scroll down to the end of it. In a hurry? Keep this pressed until it is full.");
        return held >= 1f;
    }

    /// <summary> The one button: seen, and away. While the notes are unread it has to be held instead. </summary>
    private void DrawFooter(float height)
    {
        var edge = ImGui.GetCursorScreenPos() - new Vector2(0f, ImGui.GetStyle().ItemSpacing.Y);
        ImGui.GetWindowDrawList().AddLine(edge, edge + new Vector2(ImGui.GetContentRegionAvail().X, 0f), Theme.U32(Theme.Line, 0.8f));

        var width = (Locked ? 260f : 200f) * S;
        ImGui.SetCursorPos(new Vector2((ImGui.GetWindowSize().X - width) * 0.5f, ImGui.GetCursorPosY() + 4f * S));
        ButtonAt = ImGui.GetCursorScreenPos() + new Vector2(width, height) * 0.5f;
        if (Locked)
        {
            if (!DrawHold(new Vector2(width, height)))
                return;

            FileLog.Write("what's new was skipped by holding its button");
            toRead.Clear();
            MarkSeen();
            IsOpen = false;
            return;
        }

        held = 0f;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(9f * S, (height - ImGui.GetTextLineHeight()) * 0.5f));
        var done = Ui.Button("Got it", FontAwesomeIcon.Check, primary: true, width: width, tooltip: "Find this again in Settings, About, or with /entwine changelog.");
        ImGui.PopStyleVar();
        if (!done)
            return;

        MarkSeen();
        IsOpen = false;
    }
}
