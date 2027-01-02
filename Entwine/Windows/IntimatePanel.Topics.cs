using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Sound;

namespace Entwine.Windows;

/// <summary> The first page of Intimate with a tile for each topic, the pages behind them, and what Back to usual does on each. </summary>
internal sealed partial class IntimatePanel
{
    private static readonly Topic[] Topics = [Topic.Cum, Topic.Sounds, Topic.Pace, Topic.Menu, Topic.Moments];

    /// <summary> The cards of the first page, by which the search opens it. </summary>
    private static readonly string[] HomeCards = ["intimate-mode"];

    /// <summary> Which page of Intimate is open. </summary>
    internal TopicPages Pages { get; } = new();

    /// <summary> Before the tab is drawn: the search and the guide open the page that has what they look for. </summary>
    public void Follow()
    {
        if (GuideMarks.Scrolls("intimate-mode"))
            Pages.Open = Topic.Home;
        Pages.Follow(Topics, HomeCards);
        FollowSounds();
    }

    /// <summary> Under the first card: a tile for each topic, and cleaning up. </summary>
    public void DrawTiles(PartsEditor parts, string? name)
    {
        var spacing = ImGui.GetStyle().ItemSpacing;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(spacing.X, 6f * S));
        for (var i = 0; i < Topics.Length; i += 2)
        {
            // The last one alone has the whole row: its name is a long one.
            var both = i + 1 < Topics.Length;
            var row = Ui.BeginTiles(both ? 2 : 1, side: true);
            DrawTile(Topics[i], row, 0, parts, name);
            if (both)
                DrawTile(Topics[i + 1], row, 1, parts, name);
            Ui.EndTiles(row);
        }

        ImGui.PopStyleVar();

        // Buttons to press, not settings: they stay in sight.
        HelpLine.Because(Config.CumEnabled ? string.Empty : "Cum is off.");
        if (Ui.Button("Clean up", FontAwesomeIcon.Broom, tooltip: "Takes the cum off you, on your pairs' screens too. Also /entwine clean."))
            plugin.Cum?.Clean(all: false);
        ImGui.SameLine(0f, 6f * S);
        if (Ui.Button("Clean everyone", FontAwesomeIcon.Broom, tooltip: "Takes away all cum on your screen, whoever's it is. What a pair still holds in them stays. Also /entwine clean all."))
            plugin.Cum?.Clean(all: true);
        HelpLine.Works();
        var status = Config.CumEnabled ? plugin.Cum?.Status ?? string.Empty : string.Empty;
        if (status.Length == 0)
            return;

        ImGui.SameLine(0f, 8f * S);
        ImGui.AlignTextToFramePadding();
        var shown = Ui.Fit(status, ImGui.GetContentRegionMax().X - ImGui.GetCursorPosX());
        ImGui.TextColored(Theme.Faint, shown);
        if (!ReferenceEquals(shown, status) && ImGui.IsItemHovered())
            Ui.Tooltip(status);
    }

    private void DrawTile(Topic topic, in Ui.TileRow row, int place, PartsEditor parts, string? name)
    {
        bool? on = topic switch { Topic.Cum => Config.CumEnabled, Topic.Sounds => Config.IntimateSounds, Topic.Moments => Config.MomentPopsOn, _ => null };
        var (words, lit) = StateOf(topic);
        var (opens, flips) = Ui.TopicTile(row, place, TopicPages.Icon(topic), TopicPages.Name(topic), words, lit, Changed(topic, parts, name, ownSwitch: true), on, TopicPages.Tip(topic));
        if (opens)
            Pages.Open = topic;
        if (!flips)
            return;

        if (topic == Topic.Cum)
            Config.CumEnabled = !Config.CumEnabled;
        else if (topic == Topic.Moments)
            Config.MomentPopsOn = !Config.MomentPopsOn;
        else
            Config.IntimateSounds = !Config.IntimateSounds;
        Config.Save();
    }

    private readonly Phrases tileWords = new();
    private (int Loud, int Count, string Words) soundWords = (-1, -1, string.Empty);
    private (int Seconds, string Words) paceWords = (-1, string.Empty);
    private (int Count, string Words) pickedWords = (-1, string.Empty);

    /// <summary> The kinds of sound that have a choice of their own. </summary>
    private static readonly SoundKind[] Kinds = [SoundKind.Plap, SoundKind.Mouth, SoundKind.Cum, SoundKind.Moan];

    /// <summary> In a few words how a topic stands, for its tile, and whether that is anything at all. </summary>
    private (string Words, bool Lit) StateOf(Topic topic)
    {
        switch (topic)
        {
            case Topic.Cum:
                if (!Config.CumEnabled)
                    return ("off", false);
                if (plugin.Cum is { Troubled: true } cum)
                    return (cum.Status, false);
                var (hasPenis, hasPussy) = plugin.Cum?.OwnParts ?? (false, false);
                if (!(hasPenis && Config.CumShoots || hasPussy && Config.CumSquirts) && (hasPenis || hasPussy || !Config.CumShoots && !Config.CumSquirts))
                    return ("nothing comes out", false);
                var stays = Math.Clamp((hasPenis == hasPussy ? Config.ComesFrom : CumFromNow().From) == 1 ? Config.SquirtStays : Config.CumStays, 0, Cum.CumLook.StaysMost);
                return (stays == Cum.CumLook.StaysMost ? "on, until cleaned" : tileWords.Get(0, Cum.CumLook.StaysLabels[stays], string.Empty, static (a, _) => $"on, stays {a}"), true);

            case Topic.Sounds:
                if (!Config.IntimateSounds)
                    return ("off", false);
                var count = (Config.SlideSounds ? 1 : 0) + (Config.GagSounds ? 1 : 0);
                foreach (var kind in Kinds)
                    count += Config.SoundsOf(kind).Source != SoundSource.Off ? 1 : 0;
                var loud = (int)MathF.Round(Config.IntimateVolume * 100f);
                if (soundWords.Loud != loud || soundWords.Count != count)
                    soundWords = (loud, count, count == 1 ? $"{loud} %, 1 sound" : $"{loud} %, {count} sounds");
                return (soundWords.Words, count > 0);

            case Topic.Pace:
                var seconds = (int)MathF.Round(Config.ClimaxBuildUp);
                if (paceWords.Seconds != seconds)
                    paceWords = (seconds, $"climax after {seconds} s");
                return (paceWords.Words, Config.IntimateMode);

            case Topic.Moments:
                if (!Config.MomentPopsOn)
                    return ("off", false);
                var picked = plugin.Pops?.Picked ?? 0;
                if (pickedWords.Count != picked)
                    pickedWords = (picked, picked == 0 ? "nothing picked" : $"{picked} picked");
                return (pickedWords.Words, picked > 0);

            default:
                return (MenuNow() switch { 0 => "the new one", 1 => "the full one", _ => "the compact one" }, Config.IntimateMode);
        }
    }

    // ---- as it comes, and back to it ----

    private static bool Differs(float a, float b) => MathF.Abs(a - b) > 0.004f;

    /// <summary> Whether anything on a topic's page is not as it comes. The page's own switch counts for its tile alone: Back to usual leaves it as it is. </summary>
    private bool Changed(Topic topic, PartsEditor parts, string? name, bool ownSwitch = false)
    {
        var (now, was) = (Config, Configuration.Defaults);
        return topic switch
        {
            Topic.Cum => ownSwitch && now.CumEnabled != was.CumEnabled || now.CumFrom != was.CumFrom || now.CumShoots != was.CumShoots || now.CumSquirts != was.CumSquirts || now.HeldDrips != was.HeldDrips
                || now.CumColour != was.CumColour || Differs(now.CumAmount, was.CumAmount) || Differs(now.CumThickness, was.CumThickness) || Differs(now.CumSeeThrough, was.CumSeeThrough) || now.CumStays != was.CumStays
                || now.SquirtColour != was.SquirtColour || Differs(now.SquirtAmount, was.SquirtAmount) || Differs(now.SquirtFar, was.SquirtFar) || Differs(now.SquirtSeeThrough, was.SquirtSeeThrough) || now.SquirtStays != was.SquirtStays,
            Topic.Sounds => ownSwitch && now.IntimateSounds != was.IntimateSounds || Differs(now.IntimateVolume, was.IntimateVolume) || now.SlideSounds != was.SlideSounds || now.GagSounds != was.GagSounds
                || Array.Exists(Kinds, kind => now.SoundsOf(kind).Source != was.SoundsOf(kind).Source)
                || Differs(now.ThrustVolume, was.ThrustVolume) || Differs(now.SlideVolume, was.SlideVolume) || Differs(now.MouthVolume, was.MouthVolume) || Differs(now.CumVolume, was.CumVolume) || Differs(now.MoanVolume, was.MoanVolume)
                || Differs(now.SoundDistance, was.SoundDistance) || now.SoundSides != was.SoundSides || now.SoundMuteInBackground != was.SoundMuteInBackground || now.SoundWetness != was.SoundWetness || now.SoundWeight != was.SoundWeight
                || VoiceProfiles.Changed(Config, Voiced(parts, name)),
            Topic.Pace => Differs(now.ClimaxBuildUp, was.ClimaxBuildUp) || Differs(now.ClimaxTimer, was.ClimaxTimer) || name != null && parts.ClimaxChanged(name),
            Topic.Moments => ownSwitch && now.MomentPopsOn != was.MomentPopsOn || now.MomentPops is { Count: > 0 },
            _ => now.IntimateMenuStays != was.IntimateMenuStays || now.IntimateNewMenu != was.IntimateNewMenu || !now.IntimateNewMenu && now.IntimateCompact != was.IntimateCompact,
        };
    }

    /// <summary> Everything on a topic's page back to how it comes, but not its own switch, and not which files were picked for a sound. What it gives back puts it as it was. </summary>
    private Action BackToUsual(Topic topic, PartsEditor parts, string? name)
    {
        var (now, was) = (Config, Configuration.Defaults);
        Action undo;
        switch (topic)
        {
            case Topic.Cum:
                var cum = (now.CumFrom, now.HeldDrips, now.CumColour, now.CumAmount, now.CumThickness, now.CumSeeThrough, now.CumStays);
                var squirt = (now.SquirtColour, now.SquirtAmount, now.SquirtFar, now.SquirtSeeThrough, now.SquirtStays);
                var comes = (now.CumShoots, now.CumSquirts);
                (now.CumShoots, now.CumSquirts) = (was.CumShoots, was.CumSquirts);
                (now.CumFrom, now.HeldDrips, now.CumColour, now.CumAmount, now.CumThickness, now.CumSeeThrough, now.CumStays)
                    = (was.CumFrom, was.HeldDrips, was.CumColour, was.CumAmount, was.CumThickness, was.CumSeeThrough, was.CumStays);
                (now.SquirtColour, now.SquirtAmount, now.SquirtFar, now.SquirtSeeThrough, now.SquirtStays) = (was.SquirtColour, was.SquirtAmount, was.SquirtFar, was.SquirtSeeThrough, was.SquirtStays);
                undo = () =>
                {
                    (now.CumFrom, now.HeldDrips, now.CumColour, now.CumAmount, now.CumThickness, now.CumSeeThrough, now.CumStays) = cum;
                    (now.SquirtColour, now.SquirtAmount, now.SquirtFar, now.SquirtSeeThrough, now.SquirtStays) = squirt;
                    (now.CumShoots, now.CumSquirts) = comes;
                };
                break;

            case Topic.Sounds:
                var kinds = Array.ConvertAll(Kinds, kind => now.SoundsOf(kind).Source);
                var loud = (now.IntimateVolume, now.ThrustVolume, now.SlideVolume, now.MouthVolume, now.CumVolume, now.MoanVolume);
                var rest = (now.SlideSounds, now.GagSounds, now.SoundDistance, now.SoundSides, now.SoundMuteInBackground, now.SoundWetness, now.SoundWeight);
                foreach (var kind in Kinds)
                    now.SoundsOf(kind).Source = was.SoundsOf(kind).Source;
                (now.IntimateVolume, now.ThrustVolume, now.SlideVolume, now.MouthVolume, now.CumVolume, now.MoanVolume)
                    = (was.IntimateVolume, was.ThrustVolume, was.SlideVolume, was.MouthVolume, was.CumVolume, was.MoanVolume);
                (now.SlideSounds, now.GagSounds, now.SoundDistance, now.SoundSides, now.SoundMuteInBackground, now.SoundWetness, now.SoundWeight)
                    = (was.SlideSounds, was.GagSounds, was.SoundDistance, was.SoundSides, was.SoundMuteInBackground, was.SoundWetness, was.SoundWeight);
                Action voices;
                lock (plugin.Deformer.Gate)
                    voices = VoiceProfiles.ToUsual(Config, Voiced(parts, name), PickedNow(name).Id);
                undo = () =>
                {
                    lock (plugin.Deformer.Gate)
                        voices();
                    for (var i = 0; i < Kinds.Length; i++)
                        now.SoundsOf(Kinds[i]).Source = kinds[i];
                    (now.IntimateVolume, now.ThrustVolume, now.SlideVolume, now.MouthVolume, now.CumVolume, now.MoanVolume) = loud;
                    (now.SlideSounds, now.GagSounds, now.SoundDistance, now.SoundSides, now.SoundMuteInBackground, now.SoundWetness, now.SoundWeight) = rest;
                };
                break;

            case Topic.Pace:
                var pace = (now.ClimaxBuildUp, now.ClimaxTimer);
                (now.ClimaxBuildUp, now.ClimaxTimer) = (was.ClimaxBuildUp, was.ClimaxTimer);
                var body = name != null ? parts.ClimaxToUsual(name) : null;
                undo = () =>
                {
                    (now.ClimaxBuildUp, now.ClimaxTimer) = pace;
                    body?.Invoke();
                };
                break;

            case Topic.Moments:
                var picks = now.MomentPops;
                now.MomentPops = [];
                undo = () => now.MomentPops = picks;
                break;

            default:
                var menu = (now.IntimateNewMenu, now.IntimateCompact, now.IntimateMenuStays);
                (now.IntimateNewMenu, now.IntimateCompact, now.IntimateMenuStays) = (was.IntimateNewMenu, was.IntimateCompact, was.IntimateMenuStays);
                undo = () => (now.IntimateNewMenu, now.IntimateCompact, now.IntimateMenuStays) = menu;
                break;
        }

        Saved();
        return () =>
        {
            undo();
            Saved();
        };

        void Saved()
        {
            now.Save();
            plugin.Sounds?.Refresh();
        }
    }

    // ---- the pages ----

    /// <summary> The page that is open; for the checks and the search's list every one. Call without the scene's lock: only My climax, about the user's own body, takes it. </summary>
    public void DrawPages(PartsEditor parts, string? name)
    {
        foreach (var topic in Topics)
        {
            if (Pages.Shows(topic))
                DrawPage(topic, parts, name);
        }
    }

    public void DrawPage(Topic topic, PartsEditor parts, string? name)
    {
        switch (topic)
        {
            case Topic.Cum:
                DrawCumPage(parts, name);
                break;
            case Topic.Sounds:
                DrawSoundsPage(parts, name);
                break;
            case Topic.Pace:
                DrawPacePage(parts, name);
                break;
            case Topic.Moments:
                DrawMomentsPage(parts, name);
                break;
            default:
                DrawMenuPage(parts, name);
                break;
        }
    }

    /// <summary> What the user comes from: with one of the two on their body that one, else the one picked; and which of the two cannot be picked, -1 for none. </summary>
    private (int From, int Locked) CumFromNow()
    {
        var (hasPenis, hasPussy) = plugin.Cum?.OwnParts ?? (false, false);
        var from = hasPussy && !hasPenis ? 1 : hasPenis && !hasPussy ? 0 : Math.Clamp(Config.CumFrom, 0, 1);
        return (from, hasPenis == hasPussy ? -1 : 1 - from);
    }

    private void DrawCumPage(PartsEditor parts, string? name)
    {
        var cum = Config.CumEnabled;
        var begun = Pages.Begin(Topic.Cum, null, null, Changed(Topic.Cum, parts, name), () => BackToUsual(Topic.Cum, parts, name), ref cum, true, out var flipped);
        if (flipped)
        {
            Config.CumEnabled = cum;
            Config.Save();
        }

        if (!begun)
        {
            TopicPages.End();
            return;
        }

        HelpLine.Because(cum ? string.Empty : "Cum is off: switch it on above.");
        var (from, locked) = CumFromNow();
        var bar = ImGui.GetCursorScreenPos();
        var end = bar + new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight() + 15f * S);
        HelpLine.Row(bar, end, CumFromHelp);
        var picked = Ui.RoleBar("cum-from", from, CumFrom, CumFromIcons, first: 1, locked: locked, lockedTip: locked == 1 ? NoPussyTip : NoPenisTip, behind: CumOnlyRows);
        if (picked != from && picked != locked && picked is 0 or 1)
        {
            Config.CumFrom = from = picked;
            Config.Save();
        }

        // Where the row does not say it by itself it is said here; the half that can't be picked says why itself.
        if (!HelpLine.On && cum && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(bar, end) && locked != (ImGui.GetMousePos().X < (bar.X + end.X) * 0.5f ? 0 : 1))
            Ui.Tooltip(CumFromHelp);

        CumFromSeen = from;
        ImGui.Spacing();
        DrawComesOut(from);
        if (from == 1)
            DrawSquirtRows();
        else
            DrawCumRows();

        // About the user's own body, so it is there whichever they come from.
        var drips = Config.HeldDrips;
        Ui.NotUsual = drips != Configuration.Defaults.HeldDrips;
        if (Ui.ChoiceRow("Drips out", "How fast cum runs out of you afterwards, once nothing keeps it in. The plug is on Overview.", ref drips, Cum.CumHeld.DripLabels))
        {
            Config.HeldDrips = Math.Clamp(drips, 0, Cum.CumHeld.DripFor.Length - 1);
            Config.Save();
        }

        HelpLine.Works();

        // Always there while cum is on, so nothing moves with what it says: what it is doing, or what keeps it from showing.
        if (cum && plugin.Cum is { } service)
            Ui.Wrapped(service.Status, service.Troubled ? Theme.Warn : Theme.Faint);
        TopicPages.End();
    }

    internal const string CumFromHelp = "What you come from on your own. With somebody, a body with both comes from both. Each has a look of its own.";

    private void DrawPacePage(PartsEditor parts, string? name)
    {
        if (!Pages.Begin(Topic.Pace, null, null, Changed(Topic.Pace, parts, name), () => BackToUsual(Topic.Pace, parts, name)))
        {
            TopicPages.End();
            return;
        }

        HelpLine.Because(Config.IntimateMode ? string.Empty : ModeOff, () => Pages.Open = Topic.Home);
        var build = Config.ClimaxBuildUp;
        Ui.NotUsual = Differs(build, Configuration.Defaults.ClimaxBuildUp);
        if (Ui.SliderRow(LeadUpRow, "The time from pressing Climax until it comes. Past 6 s the pace steps up by itself first. Press Slower to hold back.",
                ref build, Intimate.ClimaxPlan.BuildLeast, Intimate.ClimaxPlan.BuildMost, "%.0f s", Deform.Climax.BuildFor, out var buildDone))
            Config.ClimaxBuildUp = build;
        if (buildDone)
            Config.Save();

        var timer = Config.ClimaxTimer;
        Ui.NotUsual = Differs(timer, 0f);
        if (Ui.SliderRow("Climax by itself", "After this many minutes at a pace, with the lead-up above. 0: never. The menu counts down; alone, the ring fills.",
                ref timer, 0f, Intimate.ClimaxPlan.TimerMost, timer < 0.5f ? "never" : "%.0f min", 0f, out var timerDone, "never"))
            Config.ClimaxTimer = MathF.Round(timer);
        if (timerDone)
            Config.Save();

        if (name != null)
        {
            lock (plugin.Deformer.Gate)
                parts.DrawClimax(name);
        }
        HelpLine.Works();
        TopicPages.End();
    }

    internal const string ModeOff = "Intimate mode is off. Click to go to its switch.";

    // ---- which menu ----

    /// <summary> The three menus: the name, and what is special about each. </summary>
    internal static readonly (string Name, string Words, string Tip)[] Menus =
    [
        ("New", "what you need now", "Shows only what you need at that moment. Sync goes on by itself with it."),
        ("Full", "everything, always", "The menu as it was, with everything on it."),
        ("Compact", "one slim strip", "The menu as it was, as one slim strip: the pace, Climax and Cum. Its button switches between this one and Full."),
    ];

    /// <summary> Which of the three is picked, from two settings: the new menu goes before the compact one. </summary>
    private int MenuNow() => Config.IntimateNewMenu ? 0 : Config.IntimateCompact ? 2 : 1;

    /// <summary> For the checks: where the three were drawn last. </summary>
    internal static readonly Vector2[] MenusAt = new Vector2[3];

    private void DrawMenuPage(PartsEditor parts, string? name)
    {
        if (!Pages.Begin(Topic.Menu, null, null, Changed(Topic.Menu, parts, name), () => BackToUsual(Topic.Menu, parts, name), rows: 6f))
        {
            TopicPages.End();
            return;
        }

        HelpLine.Because(Config.IntimateMode ? string.Empty : ModeOff, () => Pages.Open = Topic.Home);
        var (gap, now) = (8f * S, MenuNow());
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2((ImGui.GetContentRegionAvail().X - gap * 2f) / 3f, 118f * S + ImGui.GetTextLineHeight() * 2f);
        HelpLine.Row(min, min + new Vector2(ImGui.GetContentRegionAvail().X, size.Y), string.Empty);
        for (var i = 0; i < Menus.Length; i++)
        {
            var at = new Vector2(MathF.Round(min.X + i * (size.X + gap)), min.Y);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton(Menus[i].Name, size) && i != now)
            {
                Config.IntimateNewMenu = i == 0;
                if (i > 0)
                    Config.IntimateCompact = i == 2;
                Config.Save();
            }

            var hovered = ImGui.IsItemHovered();
            Search.Named(Menus[i].Name, Menus[i].Tip);
            if (hovered)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                Ui.Tooltip(Menus[i].Tip);
            }

            MenusAt[i] = at + size * 0.5f;
            DrawMenuPicture(at, size, i, i == now, hovered);
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X, size.Y));

        var stays = Config.IntimateMenuStays;
        Ui.NotUsual = Config.IntimateMenuStays != Configuration.Defaults.IntimateMenuStays;
        if (Ui.SwitchRow("Stays open", "After a round the menu stays until you close it. Off: it goes when the round ends by itself.", ref stays))
        {
            Config.IntimateMenuStays = stays;
            Config.Save();
        }

        HelpLine.Works();
        TopicPages.End();
    }

    /// <summary> One menu in a few bars: enough to know it by its shape. </summary>
    private static void DrawMenuPicture(Vector2 min, Vector2 size, int which, bool picked, bool hovered)
    {
        var (list, line) = (ImGui.GetWindowDrawList(), ImGui.GetTextLineHeight());
        var accent = Theme.Blend(0.5f);
        list.AddRectFilled(min, min + size, Theme.U32(picked ? Vector4.Lerp(Theme.Card, accent, 0.18f) : hovered ? Theme.Raised : Theme.Window), 8f * S);
        list.AddRect(min, min + size, Theme.U32(picked ? accent : hovered ? Theme.Muted : Theme.Line), 8f * S, ImDrawFlags.None, (picked ? 1.6f : 1f) * S);

        // The bars of each: how far down, how high, and its parts by their share of the width; below zero is a lit one.
        ReadOnlySpan<(float Y, float High, float A, float B, float C)> bars = which switch
        {
            0 => [(0f, 5f, 0.6f, 0f, 0f), (12f, 5f, -0.4f, 0.6f, 0f), (24f, 13f, -0.62f, 0.38f, 0f), (44f, 5f, 0.33f, 0.33f, 0.34f)],
            1 => [(0f, 5f, 0.6f, 0f, 0f), (11f, 5f, -0.4f, 0.6f, 0f), (22f, 12f, -1f, 0f, 0f), (40f, 5f, 0.5f, 0.5f, 0f), (50f, 5f, 0.5f, 0.5f, 0f), (60f, 5f, 0.5f, 0.5f, 0f), (70f, 5f, 0.8f, 0f, 0f)],
            _ => [(0f, 9f, -0.35f, 0.3f, -0.35f)],
        };
        var high = (bars[^1].Y + bars[^1].High) * S;
        var pad = 8f * S;
        var (left, wide) = (min.X + 10f * S + pad, size.X - 20f * S - pad * 2f);
        var top = min.Y + 8f * S + (96f * S - high) * 0.5f;
        list.AddRectFilled(new Vector2(left - pad, top - pad), new Vector2(left + wide + pad, top + high + pad), Theme.U32(Theme.Raised), 6f * S);
        foreach (var bar in bars)
        {
            var x = left;
            foreach (var share in (ReadOnlySpan<float>)[bar.A, bar.B, bar.C])
            {
                if (share == 0f)
                    continue;
                var part = wide * MathF.Abs(share);
                var from = new Vector2(x, top + bar.Y * S);
                list.AddRectFilled(from, from + new Vector2(part - 3f * S, bar.High * S), share < 0f ? Theme.U32(Theme.PinkDeep, 0.85f) : Theme.U32(Theme.Faint, 0.6f), bar.High * 0.5f * S);
                x += part;
            }
        }

        var middle = min.X + size.X * 0.5f;
        var words = min.Y + size.Y - line * 2f - 7f * S;
        var name = Menus[which].Name;
        list.AddText(new Vector2(MathF.Round(middle - ImGui.CalcTextSize(name).X * 0.5f), words), Theme.U32(picked || hovered ? Theme.Text : Theme.Muted), name);
        var under = Ui.Fit(Menus[which].Words, size.X - 8f * S);
        list.AddText(new Vector2(MathF.Round(middle - ImGui.CalcTextSize(under).X * 0.5f), words + line), Theme.U32(Theme.Faint), under);
    }
}
