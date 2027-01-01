using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Sound;

namespace Entwine.Windows;

/// <summary> The Sounds page: Hear it in its head, a bar with its three parts, and the first of them. That one has the voice profiles, and under the list the sliders of the
/// one that is picked. </summary>
internal sealed partial class IntimatePanel
{
    internal static readonly string[] SoundParts = ["Voice", "Loudness", "How it sounds"];

    private static readonly FontAwesomeIcon[] SoundPartIcons = [FontAwesomeIcon.Microphone, FontAwesomeIcon.SlidersH, FontAwesomeIcon.AssistiveListeningSystems];

    private static readonly string[] SoundPartTips =
    [
        "Who sounds like what, how much they moan and how wild.", "How loud each sound is, on or off, and your own files.", "How wet and how heavy it sounds, and how far it carries.",
    ];

    internal const string WhoRow = "Voice of", NameRow = "Name", VoiceRow = "Its voice", MuchRow = "How much", IntenseRow = "How intense", GoesByRow = "Goes by";

    /// <summary> The rows of each part, by which the search opens the part that has one. </summary>
    private static readonly string[][] SoundRows =
    [
        [WhoRow, VoiceProfiles.ByItselfName, .. Array.ConvertAll(Voices.All, voice => voice.Name), VoiceProfiles.SilentName, NameRow, VoiceRow, MuchRow, IntenseRow, GoesByRow],
        ["Volume", "Plap sounds", "Slides", "Mouth sounds", "Gags", "Climax sounds", MoansRow], ["Wetness", "Weight", "Distance", "Left and right", "Mute while tabbed out"],
    ];

    private const string SoundsOff = "Sounds are off: switch them on above.";
    private const string UsualTip = "All three parts of this page back to how they come, and your companions' voices too. You can undo it.";

    private MainWindow.PartShown soundsShown;

    // The part that was asked for, and the search it followed already: after that the user goes where they want.
    private int soundsPart, soundsFollowed = -1;

    /// <summary> Opens one of the three parts, from 0. </summary>
    internal void ShowSounds(int part) => soundsPart = part;

    private void FollowSounds()
    {
        if (soundsFollowed != Search.Asked && Search.Opens(TopicPages.Card(Topic.Sounds)))
            (soundsFollowed, soundsPart) = (Search.Asked, MainWindow.PartWanted(SoundRows, SoundParts, soundsPart));
    }

    private void DrawSoundsPage(PartsEditor parts, string? name) => soundsShown.Draw(soundsPart, part => DrawSoundsPart(parts, name, part));

    private void DrawSoundsPart(PartsEditor parts, string? name, int part)
    {
        // How high the page may be before the window has to scroll: the list of profiles takes what the rows leave of it.
        var room = ImGui.GetWindowHeight() - MathF.Max(ImGui.GetCursorPosY() - (Ui.Unseen ? ImGui.GetScrollY() : 0f), 0f);
        var sounds = Config.IntimateSounds;
        var begun = Pages.Begin(Topic.Sounds, null, null, Changed(Topic.Sounds, parts, name), () => BackToUsual(Topic.Sounds, parts, name), ref sounds, true, out var flipped, rows: 2f,
            part: part + 1, toolWidth: HearWidth, tool: DrawHearIt, usualTip: UsualTip);
        if (flipped)
        {
            Config.IntimateSounds = sounds;
            Config.Save();
        }

        if (!begun)
        {
            TopicPages.End();
            return;
        }

        if (sounds && !Ui.Unseen)
            KeepHearing(parts, name);

        // Not behind intimate mode: with that off, what pairs near do is still heard.
        var picked = MainWindow.PageParts("sound-parts", part, SoundParts, SoundPartIcons, SoundPartTips);
        if (picked != part)
            soundsPart = picked;
        if (MainWindow.Part(SoundParts, 0, part))
            DrawVoicePart(parts, name, room);
        HelpLine.Because(sounds ? string.Empty : SoundsOff);

        // Only the voices need the room: these two have their rows as far apart as any other page.
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 4f * S));
        if (MainWindow.Part(SoundParts, 1, part))
            DrawLoudness(parts, name);
        if (MainWindow.Part(SoundParts, 2, part))
            DrawHowItSounds();
        ImGui.PopStyleVar();
        HelpLine.Works();
        TopicPages.End();

        // In a window too low for the rows the page scrolls too: the wheel goes on with it where the list is at its end.
        if (wheelOver != 0f && !Ui.Unseen)
            ImGui.SetScrollY(MathF.Max(ImGui.GetScrollY() - wheelOver * 2f * ImGui.GetFontSize(), 0f));
        wheelOver = 0f;
    }

    // ---- Hear it ----

    internal const string HearLabel = "Hear it", HearStop = "Stop", HearTip = "Ten seconds of a round from slow to fast, with what is set here.";

    private static float HearWidth => MathF.Max(Ui.ButtonWidth(HearLabel, FontAwesomeIcon.Play), Ui.ButtonWidth(HearStop, FontAwesomeIcon.Stop));

    /// <summary> For the checks: where the button was drawn last. </summary>
    internal static Vector2 HearAt { get; private set; }

    private void DrawHearIt()
    {
        var (hear, goes) = (plugin.Hearing, plugin.Hearing is { Going: true });
        HelpLine.Because(!Config.IntimateSounds ? SoundsOff : plugin.Intimate is { State.Active: true } ? "You are in a round: that is what you hear." : string.Empty);
        if (Ui.Button(goes ? $"{HearStop}###hear" : $"{HearLabel}###hear", goes ? FontAwesomeIcon.Stop : FontAwesomeIcon.Play, width: HearWidth, tooltip: goes ? "Ends it." : HearTip) && hear != null)
        {
            if (goes)
                hear.Stop();
            else
                hear.Start();
        }

        if (!Ui.Unseen)
            HearAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        HelpLine.Works();
    }

    /// <summary> While the page shows its sounds are kept ready, also with intimate mode off, and Hear it goes by what is set just now. </summary>
    private void KeepHearing(PartsEditor parts, string? name)
    {
        var (profile, (who, mine)) = (PickedNow(name), Whom(name));
        var voice = who == null || parts.HasVoice(who) ? VoiceOf(profile, who, parts.IsWoman(who, mine)) : null;
        plugin.Sounds?.Watched();
        plugin.Sounds?.Need(voice);
        plugin.Hearing?.Keep(voice, profile, Config.SoundWetness, Config.SoundWeight);
    }

    // ---- whose voice ----

    /// <summary> The companion whose voice is shown; empty for the user's own character. </summary>
    private string voiceFor = string.Empty;

    private string[] whoNames = ["Me"];

    /// <summary> Who that is: the user's own character, which has no name while nobody is logged in, or one of their companions. </summary>
    private (string? Name, bool Mine) Whom(string? name) => voiceFor.Length > 0 && Config.IsCompanion(voiceFor) ? (voiceFor, false) : (name, true);

    private VoiceProfile PickedNow(string? name) => VoiceProfiles.Picked(Config, Whom(name).Name is { } who ? Config.SavedSetup(who) : null);

    private readonly List<Deform.CharacterSetup> voiced = [];

    /// <summary> The setups of everybody who can be given a voice here and has one saved. </summary>
    private List<Deform.CharacterSetup> Voiced(PartsEditor parts, string? name)
    {
        voiced.Clear();
        Add(name);
        foreach (var companion in Config.Companions ?? [])
            Add(companion.Name);
        return voiced;

        void Add(string? who)
        {
            if (who != null && parts.HasVoice(who) && Config.SavedSetup(who) is { } setup && !voiced.Contains(setup))
                voiced.Add(setup);
        }
    }

    /// <summary> What a character sounds like with a profile; null where it is silent. "woman" is null while its body is not here to tell. </summary>
    private static VoiceKind? VoiceOf(VoiceProfile profile, string? who, bool? woman) => Voices.Of(profile.Voice, woman ?? true, who ?? string.Empty);

    private void DrawWho(string? name)
    {
        var companions = Config.Companions ?? [];
        var same = whoNames.Length == companions.Count + 1;
        for (var i = 0; same && i < companions.Count; i++)
            same = whoNames[i + 1] == companions[i].Name;
        if (!same)
            whoNames = ["Me", .. companions.ConvertAll(companion => companion.Name)];

        var at = Whom(name) is { Mine: false, Name: { } who } ? Math.Max(Array.IndexOf(whoNames, who), 0) : 0;
        if (Ui.ChoiceRow(WhoRow, "Yours, which your pairs hear too, or that of one of your companions.", ref at, whoNames))
            voiceFor = at == 0 ? string.Empty : whoNames[at];
    }

    // ---- the profiles ----

    private readonly List<VoiceProfile> profiles = [];
    private readonly Phrases voiceSays = new();

    /// <summary> The id that was in sight as the picked one, and the frame the list was drawn in last: where another one is picked from elsewhere the list goes to it. </summary>
    private string? pickedShown;
    private int profilesAt = -2;

    // How far the list was scrolled in the last frame, and the turn of the wheel it has no use for.
    private float listAt, wheelOver;

    /// <summary> For the checks only: while not null, every row of the list adds its profile's id, what it says, whether it is the picked one, and where it and its button are. </summary>
    internal static List<(string Id, string Name, string Words, bool Picked, Vector2 At, Vector2 PlayAt)>? ProfilesSeen { get; set; }

    /// <summary> For the checks: what was said beside New, and where New, the button for a pack and the one that deletes are. </summary>
    internal static string VoiceNote { get; private set; } = string.Empty;
    internal static (Vector2 New, Vector2 Pack, Vector2 Delete, Vector2 Note) VoiceButtons { get; private set; }

    private static float ProfileHigh => ImGui.GetFrameHeight() + 2f * S;

    /// <summary> As few rows as the list ever shows. </summary>
    private const int LeastRows = 4;

    private void DrawVoicePart(PartsEditor parts, string? name, float room)
    {
        HelpLine.Because(Config.IntimateSounds ? string.Empty : SoundsOff);
        DrawWho(name);
        HelpLine.Works();
        var (who, mine) = Whom(name);
        if (who == null || !parts.HasVoice(who))
        {
            Ui.Wrapped(who == null ? "Log in to a character first." : PartsEditor.TakesNoPart);
            return;
        }

        var (picked, woman) = (PickedNow(name), parts.IsWoman(who, mine));
        VoiceProfiles.Fill(Config, profiles, picked);
        HelpLine.Because(Config.IntimateSounds ? string.Empty : SoundsOff);
        DrawProfiles(who, woman, picked, room);
        DrawUnderProfiles(who, mine, picked);
        HelpLine.Works();
        DrawPickedRows(who, woman, picked);
    }

    /// <summary> The list: as high as it is, or as what the rows under it leave, and then it scrolls by itself. </summary>
    private void DrawProfiles(string who, bool? woman, VoiceProfile picked, float room)
    {
        var (gap, edge, frame) = (ImGui.GetStyle().ItemSpacing.Y, 3f * S, ImGui.GetFrameHeight());
        var whole = profiles.Count * ProfileHigh + 2f * edge;

        // Under it come New with its line, five rows, and the edge of the card.
        var left = room - ImGui.GetCursorPosY() - 6f * (frame + 2f * gap) - 13f * S;
        var high = Ui.AllMoreOpen ? whole : Math.Clamp(left, MathF.Min(LeastRows * ProfileHigh + 2f * edge, whole), whole);
        var size = new Vector2(ImGui.GetContentRegionAvail().X, MathF.Floor(high));
        var (at, shows) = (ImGui.GetFrameCount(), picked.Id != pickedShown);
        shows |= at - profilesAt > 1;
        (pickedShown, profilesAt) = (picked.Id, at);

        // By the card's own name, so the search finds and marks the rows as any others of this page.
        GuideMarks.Rect("sounds-voice", ImGui.GetCursorScreenPos(), ImGui.GetCursorScreenPos() + size);
        if (Ui.BeginPane(TopicPages.Card(Topic.Sounds), size, 8f * S, framed: true))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
            ImGui.Dummy(new Vector2(0f, edge));
            foreach (var profile in profiles)
            {
                DrawProfile(who, woman, profile, profile == picked);
                if (shows && profile == picked)
                    ImGui.SetScrollHereY(0.5f);
            }

            ImGui.Dummy(new Vector2(0f, edge));
            ImGui.PopStyleVar();
            var wheel = ImGui.IsWindowHovered() ? ImGui.GetIO().MouseWheel : 0f;
            if (ImGui.GetScrollMaxY() > 0f && (wheel > 0f ? listAt <= 0f : listAt >= ImGui.GetScrollMaxY()))
                wheelOver = wheel;
            listAt = ImGui.GetScrollY();
        }

        Ui.EndPane();
        ImGui.Dummy(new Vector2(0f, S));
    }

    private void DrawProfile(string who, bool? body, VoiceProfile profile, bool picked)
    {
        ImGui.PushID(profile.Id);
        var (frame, high, wide) = (ImGui.GetFrameHeight(), ProfileHigh, ImGui.GetContentRegionAvail().X);
        var (start, min) = (ImGui.GetCursorPos(), ImGui.GetCursorScreenPos());
        var (max, middle) = (min + new Vector2(wide, high), min.Y + high * 0.5f);
        var (voice, silent) = (VoiceOf(profile, who, body), profile.Voice == Voices.None);

        // Of a companion at home it is not known whether it is a woman or a man, so neither which voice fits.
        var unknown = body == null && !silent && Voices.Find(profile.Voice) == null;
        var gone = profile.Voice.Length > 0 && !silent && Voices.Find(profile.Voice) == null;
        var list = ImGui.GetWindowDrawList();
        var over = Config.IntimateSounds && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max);
        if (picked || over)
            list.AddRectFilled(min + new Vector2(0f, S), max - new Vector2(0f, S), Theme.U32(picked ? Theme.Raised : Theme.Raised with { W = 0.5f }), 6f * S);
        if (picked)
            list.AddRect(min + new Vector2(0f, S), max - new Vector2(0f, S), Theme.U32(Theme.Pink), 6f * S, ImDrawFlags.None, S);

        var byItself = profile.Id == Voices.ByItself;
        var tip = byItself ? "A voice that fits the character, always the same one." : silent ? "Never moans." : gone ? "Bring that pack in again, or it is as by itself."
            : profile.IsMine ? "One of your own." : Voices.IsOwn(profile.Id) ? "One you brought along. Pairs hear it if they have the same pack." : voice is { Woman: true } ? "A woman's voice." : "A man's voice.";
        HelpLine.Row(min, max, tip);

        // The button is asked first, so a click on it is not a click on the row it lies on.
        var right = wide - 2f * S;
        if (!silent && !unknown)
        {
            right -= frame;
            ImGui.SetCursorPos(start + new Vector2(right, MathF.Round((high - frame) * 0.5f)));
            if (Ui.IconButton("try", FontAwesomeIcon.Play, "Hear one."))
                Try(voice, profile.Intense);
        }

        var playAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        ImGui.SetCursorPos(start);
        if (ImGui.InvisibleButton("pick", new Vector2(wide, high)) && !picked)
            PickProfile(profile, who, unknown ? null : voice);
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!HelpLine.On)
                Ui.Tooltip(tip);
        }

        var (icon, ink) = byItself ? (FontAwesomeIcon.Random, Theme.Lilac) : silent ? (FontAwesomeIcon.VolumeMute, Theme.Faint) : Voices.IsOwn(profile.Voice) ? (FontAwesomeIcon.Microphone, Theme.Lilac)
            : voice is { Woman: true } ? (FontAwesomeIcon.Venus, Theme.Lilac) : (FontAwesomeIcon.Mars, Theme.Blue);
        Ui.IconAt(list, icon, new Vector2(min.X + 13f * S, middle), Theme.U32(ink));

        // The words stand under each other, but for those after a long name.
        var (called, line) = (VoiceProfiles.NameOf(profile), MathF.Round(middle - ImGui.GetTextLineHeight() * 0.5f));
        var (left, dot) = (27f * S, profile.AsItComes ? 0f : 12f * S);
        var shown = Ui.Fit(called, right - left - dot - 6f * S);
        list.AddText(new Vector2(min.X + left, line), Theme.U32(Theme.Text), shown);
        var end = left + ImGui.CalcTextSize(shown).X + dot;
        if (dot > 0f)
            Ui.ChangedDot(list, new Vector2(min.X + end - 3f * S, middle + 0.5f * S));
        left = MathF.Max(98f * S, end + 12f * S);
        var room = right - left - 6f * S;
        var words = gone ? profile.IsMine ? VoiceProfiles.GoneName : Fitting
            : silent ? "says nothing"
            : profile.Voice.Length == 0 ? FitsWords(body == null ? null : voice, room)
            : profile.IsMine ? voiceSays.Get(0, voice!.Name, string.Empty, static (a, _) => $"{a}'s voice")
            : Voices.IsOwn(profile.Id) ? "yours" : voice!.Words;
        if (room > 24f * S)
            list.AddText(new Vector2(min.X + left, line), Theme.U32(gone ? Theme.Warn : Theme.Muted), Ui.Fit(words, room));
        if (!profile.IsMine && !Voices.IsOwn(profile.Id))
            Search.Named(called, tip, row: true);
        if (!Ui.Unseen)
            ProfilesSeen?.Add((profile.Id, called, words, picked, new Vector2(min.X + 60f * S, middle), playAt));
        ImGui.PopID();
    }

    private const string Fitting = "one that fits the character";

    /// <summary> What by itself says: also which voice that is now, where that is known, and shorter where there is less room. </summary>
    private string FitsWords(VoiceKind? voice, float room)
    {
        if (voice == null)
            return Fitting;

        var whole = voiceSays.Get(1, voice.Name, string.Empty, static (a, _) => $"{Fitting}: {a} now");
        return ImGui.CalcTextSize(whole).X <= room ? whole : voiceSays.Get(2, voice.Name, string.Empty, static (a, _) => $"one that fits: {a} now");
    }

    /// <summary> Lets one moan be heard; a made-up round that goes on ends for it. </summary>
    private void Try(VoiceKind? voice, float heat)
    {
        plugin.Hearing?.Stop();
        if (voice != null)
            plugin.Sounds?.TryVoice(voice, heat);
    }

    private void PickProfile(VoiceProfile profile, string who, VoiceKind? voice)
    {
        lock (plugin.Deformer.Gate)
            VoiceProfiles.Pick(Config, Config.SetupFor(who), profile.Id);
        pickedShown = profile.Id;
        Config.Save();

        // A made-up round goes on, with the new one.
        if (plugin.Hearing is not { Going: true })
            Try(voice, profile.Intense);
    }

    private void Change(VoiceProfile profile, Action<VoiceProfile> change)
    {
        lock (plugin.Deformer.Gate)
            VoiceProfiles.Change(Config, profile.Id, change);
    }

    // ---- under the list ----

    private const string NewTip = "One of your own out of the one that is picked: another name, and sliders of its own.";

    internal const string PackTip = "Bring a voice along: pick a folder with moans of one voice, as WAV, Ogg or MP3. A pack with several has a folder for each. Pairs hear it if they have the same pack.";

    /// <summary> New, bringing a voice along, and beside them what keeps the moans from being heard here. </summary>
    private void DrawUnderProfiles(string who, bool mine, VoiceProfile picked)
    {
        if (Ui.Button("New", FontAwesomeIcon.Plus, tooltip: NewTip))
        {
            lock (plugin.Deformer.Gate)
                VoiceProfiles.Pick(Config, Config.SetupFor(who), VoiceProfiles.New(Config, picked).Id);
            Config.Save();
        }

        var newAt = Middle();
        var shelf = plugin.Sounds?.Shelf;
        var busy = shelf is { Busy: true };
        ImGui.SameLine(0f, 4f * S);
        ImGui.BeginDisabled(busy);
        if (Ui.IconButton("bring", FontAwesomeIcon.FolderPlus, PackTip))
            PickVoice(who);
        ImGui.EndDisabled();
        var packAt = Middle();

        // Its place is always there, so nothing moves with what it says.
        var source = Config.MoanSounds.Source;
        var (said, tip) = busy ? (shelf!.Along is var (read, of) && of > 0 ? $"Reading {read} of {of}" : "Reading", string.Empty)
            : source == SoundSource.Off ? mine ? ("Moans are off: you don't hear it.", "Moans are off here. Pairs who have them on hear it. Click to go to their switch.") : ("Moans are off.", "Moans are off here. Click to go to their switch.")
            : source == SoundSource.Files ? ("You hear your own files.", "Your own files play for moans, whatever is picked here. Click to go to them.") : (string.Empty, string.Empty);
        VoiceNote = said;
        ImGui.SameLine(0f, 8f * S);
        var (from, wide) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X);
        if (said.Length > 0)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(busy ? Theme.Muted : Theme.Warn, Ui.Fit(said, wide));
            HelpLine.Row(from, from + new Vector2(wide, ImGui.GetFrameHeight()), tip);
            if (tip.Length > 0 && ImGui.IsItemHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                if (!HelpLine.On)
                    Ui.Tooltip(tip);
                if (ImGui.IsItemClicked())
                    TopicPages.Point(MoansRow, Topic.Sounds, MainItem.Intimate);
            }
        }
        else
        {
            ImGui.Dummy(new Vector2(0f, ImGui.GetFrameHeight()));
        }

        VoiceButtons = VoiceButtons with { New = newAt, Pack = packAt, Note = from + new Vector2(20f * S, ImGui.GetFrameHeight() * 0.5f) };
    }

    private static Vector2 Middle() => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;

    private static readonly string[] GoesBy = ["Each thrust", "Vibe"];

    private (string Id, long At) goes = (string.Empty, 0);

    // The voices one of the user's own can have, as of the packs they were made with.
    private (VoiceKind[]? Of, string[] Names, string[] Ids) voiceChoices = (null, [], []);

    /// <summary> The rows of the picked one, always the same five: what a ready-made one has fixed is grey and says so. </summary>
    private void DrawPickedRows(string who, bool? woman, VoiceProfile picked)
    {
        var (silent, pack) = (picked.Id == Voices.None, Voices.IsOwn(picked.Id));
        var fixedWhy = silent ? "Silent has nothing to set." : "This one is as it is. New makes one of your own out of it.";
        string Why(string why) => Config.IntimateSounds ? why : SoundsOff;

        // Its name, and taking it away: one of the user's own, or a pack they brought along.
        var (gap, frame) = (4f * S, ImGui.GetFrameHeight());
        HelpLine.Because(Why(picked.IsMine || pack ? string.Empty : fixedWhy));
        Ui.BeginRow(NameRow, pack ? "A pack is called as its folder was." : "What you call it.", Ui.RowControl);
        ImGui.SetNextItemWidth(Ui.RowControl - frame - gap);
        var called = picked.IsMine ? picked.Name : VoiceProfiles.NameOf(picked);
        ImGui.BeginDisabled(!picked.IsMine);
        if (ImGui.InputText("##name", ref called, MainWindow.Room(called, VoiceShelf.LongestName)) && picked.IsMine)
            Change(picked, profile => profile.Name = called);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            Change(picked, static profile => profile.Name = VoiceShelf.Clean(profile.Name));
            Config.Save();
        }

        ImGui.EndDisabled();
        ImGui.SameLine(0f, gap);
        var busy = plugin.Sounds?.Shelf is { Busy: true };
        var asks = goes.Id == picked.Id && goes.Id.Length > 0 && Environment.TickCount64 - goes.At < 4000;
        ImGui.BeginDisabled(!picked.IsMine && !pack || pack && busy);
        if (Ui.IconButton("away", FontAwesomeIcon.TrashAlt, asks ? "Click again to delete it." : pack ? "Takes this voice out of Entwine. Your own files stay." : "Deletes it. Whoever has it gets one by itself.", asks ? Theme.Pink : null))
        {
            goes = asks ? (string.Empty, 0) : (picked.Id, Environment.TickCount64);
            if (asks)
                TakeAway(picked);
        }

        ImGui.EndDisabled();
        VoiceButtons = VoiceButtons with { Delete = Middle() };
        Ui.EndRow();
        HelpLine.Works();

        HelpLine.Because(Why(picked.IsMine ? string.Empty : fixedWhy));
        var (_, names, ids) = VoiceChoices();
        var at = Array.IndexOf(ids, picked.Voice);

        // One that is none of these, as of a pack that is not here, stands under them.
        if (at < 0)
            (at, names) = (names.Length, [.. names, silent ? VoiceProfiles.SilentName : VoiceProfiles.GoneName]);
        if (Ui.ChoiceRow(VoiceRow, "Several of your own may have the same voice.", ref at, names))
        {
            var voice = ids[at];
            Change(picked, profile => profile.Voice = voice);
            Config.Save();
            if (plugin.Hearing is not { Going: true })
                Try(woman == null && Voices.Find(picked.Voice) == null ? null : VoiceOf(picked, who, woman), picked.Intense);
        }

        HelpLine.Works();

        HelpLine.Because(Why(silent ? fixedWhy : string.Empty));
        Share(MuchRow, picked.ByVibe ? "How much of the time it moans, for everybody who has this one."
            : "In the middle each thrust has one moan. Less leaves some out, more adds a second one where it fits. For everybody who has this one.", picked.Much, (profile, value) => profile.Much = value);
        Share(IntenseRow, "From soft and quiet to loud and wild, for everybody who has this one.", picked.Intense, (profile, value) => profile.Intense = value);
        Ui.NotUsual = picked.ByVibe;
        Ui.BeginRow(GoesByRow, "Each thrust: a moan as it lands, or every second one when they come too quick, and wilder the faster they are. Vibe: one mood of its own, whatever the pace. For everybody who has this one.", Ui.RowControl);
        var by = Ui.PickBar("goes-by", picked.ByVibe ? 1 : 0, GoesBy, Ui.RowControl);
        Ui.EndRow();
        if (by >= 0 && by == 1 != picked.ByVibe && !Ui.Unseen)
        {
            Change(picked, profile => profile.ByVibe = by == 1);
            Config.Save();
        }

        HelpLine.Works();

        void Share(string label, string help, float now, Action<VoiceProfile, float> set)
        {
            var value = now * 100f;
            Ui.NotUsual = Differs(now, VoiceProfile.Usual);
            if (Ui.SliderRow(label, help, ref value, 0f, 100f, "%.0f %%", VoiceProfile.Usual * 100f, out var done))
                Change(picked, profile => set(profile, Math.Clamp(value / 100f, 0f, 1f)));
            if (done)
                Config.Save();
        }
    }

    private (VoiceKind[]? Of, string[] Names, string[] Ids) VoiceChoices()
    {
        var own = Voices.Own;
        if (!ReferenceEquals(voiceChoices.Of, own))
            voiceChoices = (own, [VoiceProfiles.ByItselfName, .. Array.ConvertAll(Voices.All, voice => voice.Name), .. Array.ConvertAll(own, voice => voice.Name)], [Voices.ByItself, .. Array.ConvertAll(Voices.All, voice => voice.Id), .. Array.ConvertAll(own, voice => voice.Id)]);
        return voiceChoices;
    }

    /// <summary> Deletes one of the user's own, or takes one of their packs off the shelf; whoever had it has one by itself again. </summary>
    private void TakeAway(VoiceProfile profile)
    {
        if (profile.IsMine)
        {
            lock (plugin.Deformer.Gate)
                VoiceProfiles.Delete(Config, profile.Id);
            Config.Save();
            return;
        }

        if (plugin.Sounds is { } sounds && Voices.Find(profile.Id) is { } voice)
        {
            if (!sounds.Shelf.Remove(voice))
                plugin.Toasts.Say("Voice", "Some of its files are in use and could not be deleted.", ToastKind.Warning, TimeSpan.FromSeconds(6));
            if (Voices.Find(voice.Id) != null)
                return;
            sounds.Forget(voice.Id);
        }

        lock (plugin.Deformer.Gate)
            VoiceProfiles.PackGone(Config, profile.Id);
        Config.Save();
    }
}
