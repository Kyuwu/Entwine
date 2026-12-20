using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The tiles of "How I touch": what hands do by themselves when someone is close, and what the mouse does with them. </summary>
internal sealed partial class PartsEditor
{
    /// <summary> The names on the tiles. </summary>
    internal const string HoldTile = "Hold hands", HugTile = "Hug", RestTile = "Rest a hand", SelfTile = "Touch myself", LeanTile = "Lean over", KeepsTile = "Keeps going", StayTile = "Holds stay", KissTile = "Kiss";

    /// <summary> The rows under More. </summary>
    internal const string MarksRowLabel = "Marks while petting", LegacyRowLabel = "Legacy touch";

    /// <summary> The one slider under Hold hands. </summary>
    internal const string TakesHoldLabel = "Takes hold within";

    /// <summary> What the line at the top of the card says while no hand does anything. </summary>
    internal const string HandsFree = "Your hands are free.";

    /// <summary> How a pet goes about it: its name, what that is like and its icon. </summary>
    internal static readonly (string Name, string Words, FontAwesomeIcon Icon)[] Feels =
    [
        ("Gentle", "slow and light", FontAwesomeIcon.Feather),
        ("Natural", "easy rhythm", FontAwesomeIcon.WaveSquare),
        ("Firm", "quicker, closer", FontAwesomeIcon.Bolt),
    ];

    private static readonly string[] LimbNames = ["Hands", "Feet", "Auto"];
    private static readonly FontAwesomeIcon[] LimbIcons = [FontAwesomeIcon.HandPaper, FontAwesomeIcon.ShoePrints, FontAwesomeIcon.Magic];
    private static readonly FontAwesomeIcon[] MarkIcons = [FontAwesomeIcon.EyeSlash, FontAwesomeIcon.MousePointer, FontAwesomeIcon.DotCircle];

    private const string MarksHelp = "Outline: a line round the place under the mouse.\nRings: a ring on every place others allow.";

    private const string LegacyHelp = "The old touching, by guessed shapes instead of real skin. Only if the new one gives you trouble.";

    /// <summary> Under the mouse's tiles while the mailbox is too old for live boxes. </summary>
    private const string OldMailboxNote = "Your pairs can't see your pets yet: the pairing server needs an update. It still works on your screen.";

    private bool touchMore;

    /// <summary> For the preview's checks only: while not null, every tile of the Touch card adds what it showed. </summary>
    internal static List<TouchTileSeen>? TouchTilesSeen { get; set; }

    /// <summary> For the checks: what the card last said above its tiles about hands that are switched off, or null; what its hands did; and what the mouse does. </summary>
    internal static string? TouchNoticeSeen { get; private set; }
    internal static string TouchNowSeen { get; private set; } = string.Empty;
    internal static string MouseLineSeen { get; private set; } = string.Empty;

    /// <summary> For the checks: where the middle of Place hands was drawn last. </summary>
    internal static Vector2 PlaceButtonAt { get; set; }

    /// <summary> One tile as drawn: its name and words, whether it is lit, where it is, and its small sliders button. </summary>
    internal sealed record TouchTileSeen(string Name, string Words, bool On, Vector2 Min, Vector2 Max, bool Adjusts, bool Adjusting);

    /// <summary> What the hands are doing right now, in one line that is always there, so nothing below it moves. </summary>
    private void DrawNow(CharacterSetup setup, SceneMember? member, Member? hugPartner, bool mine, bool live, string name)
    {
        nowParts.Clear();
        foreach (var (hand, what) in nowAct)
            nowParts.Add($"{hand} on {what}");
        foreach (var (hand, owner, place) in nowPlaced)
            nowParts.Add($"{hand} on {owner}'s {place}");
        if (hugPartner != null)
            nowParts.Add(hugArms ? $"Hugging {hugPartner.Label}" : $"Leaning in with {hugPartner.Label}");
        foreach (var (hand, what) in nowHolding)
            nowParts.Add($"{hand} holds {what}");
        foreach (var (hand, owner, place) in nowReach)
            nowParts.Add($"{hand} on {owner}'s {place}");

        var busy = nowParts.Count > 0;
        foreach (var hand in setup.Hands ?? [])
        {
            if (live && Pinned(hand) && WaitingWhy(member, hand).Full is { Length: > 0 } why)
                nowParts.Add($"{hand.Name} waits: {why}");
        }

        var whole = nowParts.Count > 0 ? string.Join(", ", nowParts) : mine ? HandsFree : touchWords.Get(1, name, string.Empty, static (a, _) => $"{a}'s hands are free.");
        var shown = Ui.Fit(whole, ImGui.GetContentRegionAvail().X);
        ImGui.TextColored(busy ? Theme.Blend(0.5f) : nowParts.Count > 0 ? Theme.Muted : Theme.Faint, shown);
        if (ImGui.IsItemHovered() && !ReferenceEquals(shown, whole))
            Ui.Tooltip(string.Join("\n", nowParts));
        TouchNowSeen = whole;
    }

    private readonly List<string> nowParts = new();

    /// <summary> True for a hand that was put somewhere, where that may be shown. </summary>
    private bool Pinned(HandSetup hand) => hand.PinTo.Length > 0 && (!hand.PinAdult || Config.AdultContent);

    /// <summary> What hands do by themselves: hold hands, hug, and rest on someone; and under them the setting of the one being adjusted. </summary>
    private void DrawCloseTiles(CharacterSetup setup, List<HandSetup> hands, bool touching, Member? hugPartner, bool mine, string name)
    {
        TileTitle("When someone is close");
        var row = Ui.BeginTiles(2, side: true);

        if (SwitchTile(row, 0, FontAwesomeIcon.HandsHelping, HoldTile, nowHolding.Count > 0 ? "right now" : HoldWords(setup, hands), setup.Holding, nowHolding.Count > 0,
                mine ? "Hands that come close take hold, and let go when they drift apart."
                    : $"{name}'s hands take hold of hands that come close.", HandUse.Holding, mine ? "touch-holding" : null))
        {
            setup.Holding = !setup.Holding;
            Config.Save();
        }

        if (SwitchTile(row, 1, FontAwesomeIcon.UserFriends, HugTile, hugPartner == null ? "face to face" : hugArms ? "right now" : hugPlaced ? "hands placed" : "leaning in", setup.Hugs, hugPartner != null,
                "Stand close, face to face, to hug. Both need this on.", HandUse.Hug, mine ? "touch-hug" : null))
        {
            setup.Hugs = !setup.Hugs;
            Config.Save();
        }

        Ui.EndTiles(row);
        row = Ui.BeginTiles(2, side: true);
        if (SwitchTile(row, 0, FontAwesomeIcon.KissWinkHeart, KissTile, kissNow ? "right now" : "lips meet", setup.Kiss, kissNow,
                "Stand closer than for a hug, face to face, to kiss. Both need this on."))
        {
            setup.Kiss = !setup.Kiss;
            Config.Save();
        }

        var reach = hands.Count > 0 ? $"within {hands[0].TouchDistance * 100f:F0} cm" : "no hands";
        if (SwitchTile(row, 1, FontAwesomeIcon.HandHolding, RestTile, nowReach.Count > 0 ? "right now" : touching ? reach : "where allowed", touching, nowReach.Count > 0,
                mine ? "A free hand rests on a place the other allows, when you stand close."
                    : $"{name}'s free hands rest on places others allow, when close.", HandUse.Reach, mine ? "touch-reach" : null))
        {
            foreach (var hand in hands)
                hand.Touch = !touching;
            Config.Save();
        }

        Ui.EndTiles(row);
        DrawTileSetting(setup, hands, mine, name);
    }

    /// <summary> How near another hand has to come before a hand takes hold, in a few words. </summary>
    private static string HoldWords(CharacterSetup setup, List<HandSetup> hands)
    {
        if (!setup.Holding)
            return "hands that come close";

        var (least, most) = (float.MaxValue, 0f);
        foreach (var hand in hands)
        {
            if (hand.Enabled)
                (least, most) = (MathF.Min(least, hand.GrabDistance), MathF.Max(most, hand.GrabDistance));
        }

        return most <= 0f ? "no hand is on" : most - least < 0.005f ? $"within {most * 100f:F0} cm" : $"within {least * 100f:F0} to {most * 100f:F0} cm";
    }

    /// <summary> Under the first tiles: the one setting of the tile whose sliders button was pressed. </summary>
    private void DrawTileSetting(CharacterSetup setup, List<HandSetup> hands, bool mine, string name)
    {
        if (touchAdjust is not { } which || (which != HandUse.Hug && hands.Count == 0))
            return;

        ImGui.Spacing();
        var done = false;
        switch (which)
        {
            case HandUse.Hug:
                var arms = (int)setup.HugArms;
                if (Ui.ChoiceRow(mine ? "My arms go" : $"{name}'s arms go", "By height: the taller one goes over the shoulders.", ref arms, HugArmsChoices))
                {
                    setup.HugArms = (HugArms)arms;
                    Config.Save();
                }

                break;
            case HandUse.Holding:
                var first = hands.Find(h => h.Enabled) ?? hands[0];
                var grab = first.GrabDistance * 100f;
                if (Ui.SliderRow(TakesHoldLabel, "How close another hand must come to be held.", ref grab, 2f, 60f, "%.0f cm", Fresh(first).GrabDistance * 100f, out done))
                {
                    foreach (var hand in hands)
                        hand.GrabDistance = grab / 100f;
                }

                break;
            case HandUse.Reach:
                var far = hands[0].TouchDistance * 100f;
                if (Ui.SliderRow("How far they reach out", "How far a hand reaches from where the animation has it.", ref far, 10f, 60f, "%.0f cm", Fresh(hands[0]).TouchDistance * 100f, out done))
                {
                    foreach (var hand in hands)
                        hand.TouchDistance = far / 100f;
                }

                break;
        }

        if (done)
            Config.Save();
    }

    /// <summary> What the user does with the mouse: keep it on others, place hands, touch themselves, and with what. </summary>
    private void DrawMouseTiles(CharacterSetup setup, SceneMember? member, bool live)
    {
        var acts = plugin.Acts;
        var top = ImGui.GetCursorScreenPos();
        var one = KeyWords[Math.Clamp(Config.ActKey, 0, KeyWords.Length - 1)];
        var both = KeyWords[Math.Clamp(Config.ActBothKey, 0, KeyWords.Length - 1)];
        var feet = Config.TouchWith == Configuration.TouchFeet;
        var click = feet ? "click with a foot" : "click someone";
        MouseLineSeen = acts.KeepOn ? (acts.Status.Length > 0 ? acts.Status : feet ? "click with a foot" : "click on someone")
            : Config.ActKey > 0 ? $"hold {one}, {click}" : Config.ActBothKey > 0 ? $"hold {both}, {click}" : $"press {KeepOnLabel}";
        TileTitle("With the mouse", MouseLineSeen, acts.KeepOn ? Theme.Blue : Theme.Muted,
            $"Hold {one} and click someone to pet. Keep the button down to hold, drag to move.\n"
            + $"Left button: left {(feet ? "foot" : "hand")}. Right button: right {(feet ? "foot" : "hand")}. {both}: both.");

        var row = Ui.BeginTiles(2, side: true);
        ImGui.BeginDisabled(!live);
        if (SwitchTile(row, 0, FontAwesomeIcon.HandRock, KeepOnLabel, "no key needed", acts.KeepOn && live, false,
                acts.KeepOn
                    ? "Clicks pet and hold, no key needed. Press again to stop."
                    : "Click others to pet and hold without holding a key. Also /entwine touch.", mark: "touch-keepon", colour: Theme.Pink))
            acts.KeepOn = !acts.KeepOn;
        var placed = (setup.Hands ?? []).FindAll(Pinned).Count + plugin.Acts.Kept.Count;
        var stayKey = ActInput.StayKeyName(Config);
        if (SwitchTile(row, 1, FontAwesomeIcon.Thumbtack, StayTile,
                placed > 0 ? plugin.Acts.Kept.Count == placed ? Words.Count(placed, "hold") + " staying" : Words.Count(placed, "hand") + " placed" : Config.HandsStay || stayKey == null ? "where you let go" : $"or {stayKey} as you let go",
                Config.HandsStay && live, placed > 0,
                "A hold stays where you let go, hand or foot. Hold again to move it."
                + (stayKey != null ? $"\n{stayKey} as you let go: the other way, for that hold." : string.Empty), mark: "touch-place", colour: Theme.Pink))
        {
            Config.HandsStay = !Config.HandsStay;
            Config.Save();
        }

        ImGui.EndDisabled();

        Ui.EndTiles(row);
        var more = Ui.BeginTiles(Config.AdultContent ? 3 : 2, side: true);
        if (SwitchTile(more, 0, FontAwesomeIcon.Pray, LeanTile, setup.LeanOver ? "to reach further" : "arm's length only", setup.LeanOver, false,
                "You lean over to reach a place further than your arm goes."))
        {
            setup.LeanOver = !setup.LeanOver;
            Config.Save();
        }

        var places = (setup.Spots ?? []).Exists(spot => spot.Template is not (PartTemplates.Shoulders or PartTemplates.UpperArms));
        var bare = Config.ActsOnSelf && !places;
        if (SwitchTile(more, 1, FontAwesomeIcon.User, SelfTile, bare ? "no places yet" : "where I reach", Config.ActsOnSelf, false,
                bare ? "Your places are the ones under \"How close others may get\"."
                    : "Pet and hold your own body with the mouse, where your hands reach.", wordsColour: bare ? Theme.Warn : null))
        {
            Config.ActsOnSelf = !Config.ActsOnSelf;
            Config.Save();
        }

        if (Config.AdultContent && SwitchTile(more, 2, FontAwesomeIcon.Redo, KeepsTile, Config.KeepsGoing ? "hand strokes on" : "mouse only", Config.KeepsGoing, false,
                "Stroke, then keep the mouse still: the hand strokes on in your rhythm. Move again to take over."))
        {
            Config.KeepsGoing = !Config.KeepsGoing;
            Config.Save();
        }

        Ui.EndTiles(more);
        GuideMarks.Row("touch-acts", top);
        DrawKept();
        DrawPlaced(setup, member);
        DrawLimbTiles();
        DrawFeelTiles();

        if (Config.PairingEnabled && plugin.Pairing.State == Pairing.MailboxState.Reachable && !plugin.Pairing.LiveCarried)
            Ui.Wrapped(OldMailboxNote, Theme.Faint);
    }

    /// <summary> What a click pets and holds with: hands, feet, or whichever gets there. </summary>
    private void DrawLimbTiles()
    {
        var with = Math.Clamp(Config.TouchWith, 0, LimbNames.Length - 1);
        var picked = with;
        var row = Ui.BeginChoice(LimbNames.Length);
        for (var i = 0; i < LimbNames.Length; i++)
        {
            if (Ui.Choice(row, i, LimbIcons[i], LimbNames[i], with, Theme.Blend(0.5f)))
                picked = i;
            TouchTilesSeen?.Add(new TouchTileSeen(LimbNames[i], string.Empty, i == with, Ui.ChoiceAt(row, i), Ui.ChoiceAt(row, i) + row.Size, false, false));
            if (!ImGui.IsItemHovered())
                continue;

            Ui.Tooltip(i switch
            {
                0 => "Clicks use your hands.",
                1 => "Clicks use your feet. A foot only goes as far as its leg: sit or lie close.",
                _ => "A hand where a hand gets there, a foot where only a foot does.",
            } + "\nMiddle click while petting, or /entwine feet, picks the next.");
        }

        Ui.EndTiles(row);
        if (picked == with)
            return;

        plugin.Acts.Stop();
        Config.TouchWith = picked;
        Config.Save();
        FileLog.Write($"clicks use {Plugin.LimbWord(picked)} by the Touch tab");
    }

    /// <summary> How the user's hands go about a pet: gentle, natural or firm. </summary>
    private void DrawFeelTiles()
    {
        TileTitle("How it feels", help: "How long a stroke takes and how close the hand holds. Also /entwine feel.");
        var now = (int)Config.TouchFeel;
        var row = Ui.BeginChoice(Feels.Length);
        for (var i = 0; i < Feels.Length; i++)
        {
            var colour = i == 0 ? Theme.Blue : i == 1 ? Theme.Blend(0.5f) : Theme.Pink;
            if (Ui.Choice(row, i, Feels[i].Icon, Feels[i].Name, now, colour) && i != now)
            {
                Config.TouchFeel = (TouchFeel)i;
                Config.Save();
            }

            if (ImGui.IsItemHovered())
                Ui.Tooltip(Feels[i].Words);

            TouchTilesSeen?.Add(new TouchTileSeen(Feels[i].Name, Feels[i].Words, i == now, Ui.ChoiceAt(row, i), Ui.ChoiceAt(row, i) + row.Size, false, false));
        }

        Ui.EndTiles(row);
    }

    /// <summary> Place hands on a companion's card: on a row of its own, with the list of its placed hands while placing. </summary>
    private void DrawCompanionPlacing(CharacterSetup setup, SceneMember? member, bool live)
    {
        TileTitle("With the mouse");
        var row = Ui.BeginTiles(1);
        ImGui.BeginDisabled(!live || member is not { Present: true });
        DrawPlaceTile(setup, row, 0, live);
        ImGui.EndDisabled();
        Ui.EndTiles(row);
        DrawPins(setup, member, live);
    }

    /// <summary> Place hands on a companion's card, or Done placing while it is on, with how many of its hands are placed. </summary>
    private void DrawPlaceTile(CharacterSetup setup, in Ui.TileRow row, int place, bool live)
    {
        var placer = plugin.Placer;
        if (placer.Active && !live)
            placer.Toggle();

        var placing = placer.Active;
        var pins = (setup.Hands ?? []).FindAll(Pinned).Count;
        if (SwitchTile(row, place, FontAwesomeIcon.HandPointer, placing ? PlacingLabel : PlaceLabel, pins > 0 ? Words.Count(pins, "hand") + " placed" : "onto someone", placing, false,
                placing ? "Stops placing. Placed hands stay."
                    : "Drag a purple handle onto someone, you too. The hand stays where you let go.", colour: Theme.Pink))
            placer.Toggle();
        PlaceButtonAt = row.At(place) + row.Size * 0.5f;
    }

    /// <summary> While a companion's hands are placed: what to do, who allows no places, and every placed hand with a cross that lifts it. </summary>
    private void DrawPins(CharacterSetup setup, SceneMember? member, bool live)
    {
        var placer = plugin.Placer;
        if (!live || !placer.Active)
            return;

        ImGui.Spacing();
        Ui.Wrapped(placer.Message.Length > 0 ? placer.Message : "Drag a purple handle onto someone in the game, near a blue ring.", Theme.Blue);

        GatherWithoutPlaces(member);
        if (withoutPlaces.Count > 0)
        {
            var room = ImGui.GetContentRegionAvail().X - ImGui.GetTextLineHeight() - 8f * S;
            var shown = WithoutPlacesLine(room, out var shortened);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, shown);
            if (shortened && ImGui.IsItemHovered())
                Ui.Tooltip($"No places yet: {string.Join(", ", withoutPlaces)}.\n\n{WithoutPlacesHelp}");
            Ui.Help(WithoutPlacesHelp);
        }

        DrawPlaced(setup, member);
    }

    /// <summary> Every hold that stays, with "waiting" while its hand cannot be there and a cross that takes it off. </summary>
    private void DrawKept()
    {
        var acts = plugin.Acts;
        for (var i = 0; i < acts.Kept.Count; i++)
        {
            var hold = acts.Kept[i];
            ImGui.PushID(1000 + i);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Text, ActInput.KeptWords(hold));
            var cross = ImGui.GetFrameHeight();
            if (!hold.Running)
            {
                const string waits = "waiting";
                ImGui.SameLine(ImGui.GetContentRegionAvail().X + ImGui.GetCursorPosX() - cross - ImGui.GetStyle().ItemSpacing.X - ImGui.CalcTextSize(waits).X);
                ImGui.TextColored(Theme.Muted, waits);
            }

            ImGui.SameLine(ImGui.GetContentRegionAvail().X + ImGui.GetCursorPosX() - cross);
            var lift = Ui.IconButton("lift", FontAwesomeIcon.Times, hold.Feet ? "Take this foot off." : "Take this hand off.");
            ImGui.PopID();
            if (lift)
            {
                acts.Lift(hold);
                break;
            }
        }
    }

    /// <summary> Every placed hand of a character, with why it is not there just now and a cross that lifts it; nothing while none is placed. </summary>
    private void DrawPlaced(CharacterSetup setup, SceneMember? member)
    {
        var hands = setup.Hands ?? [];
        for (var i = 0; i < hands.Count; i++)
        {
            var hand = hands[i];
            if (!Pinned(hand))
                continue;

            ImGui.PushID($"pin{i}");
            var lift = ImGui.GetContentRegionMax().X - ImGui.GetFrameHeight();
            var (whyFull, whyShort) = WaitingWhy(member, hand);
            var whole = $"{hand.Name} on {hand.PinTo}'s {hand.PinSpot.ToLowerInvariant()}";
            var why = whyFull;
            var room = lift - 8f * S - ImGui.GetCursorPosX();
            if (why.Length > 0 && ImGui.CalcTextSize($"{hand.Name} on {hand.PinSpot.ToLowerInvariant()}").X + ImGui.CalcTextSize(why).X + 10f * S > room)
                why = whyShort;
            var whyWidth = why.Length > 0 ? ImGui.CalcTextSize(why).X + 10f * S : 0f;
            ImGui.AlignTextToFramePadding();
            var pinText = PinLine(hand, room - whyWidth, out var shortened);
            ImGui.TextColored(Theme.Muted, pinText);
            if (shortened && ImGui.IsItemHovered())
                Ui.Tooltip(whyFull.Length > 0 ? $"{whole}\n\nNot there now: {whyFull}." : whole);
            if (why.Length > 0)
            {
                ImGui.SameLine(lift - whyWidth);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Faint, why);
                if (ImGui.IsItemHovered())
                    Ui.Tooltip($"Not there now: {whyFull}. It goes back when it can.");
            }

            ImGui.SameLine(lift);
            if (Ui.IconButton("lift", FontAwesomeIcon.Times, "Lift this hand."))
            {
                hand.PinTo = hand.PinSpot = string.Empty;
                hand.PinAdult = false;
                (hand.PinAcross, hand.PinAlong) = (0f, 0f);
                Config.Save();
            }

            ImGui.PopID();
        }
    }

    /// <summary> Under More: the marks over others while petting, and hands going by the real skin. </summary>
    private void DrawTouchMore()
    {
        if (!Ui.More("touch-more", ref touchMore))
            return;

        Ui.BeginRow(MarksRowLabel, MarksHelp, Ui.ChoicePillWidth(ActInput.RingNames, MarkIcons));
        var now = Math.Clamp(Config.ActRings, 0, ActInput.RingNames.Length - 1);
        var picked = Ui.ChoicePill("marks", now, ActInput.RingNames, MarkIcons, Theme.Blend(0.5f), MarksHelp);
        Ui.EndRow();
        if (picked != now)
        {
            Config.ActRings = picked;
            Config.Save();
        }

        var legacy = Config.LegacyTouch;
        if (Ui.SwitchRow(LegacyRowLabel, LegacyHelp, ref legacy, Theme.Blend(0.5f)))
        {
            Config.LegacyTouch = legacy;
            Config.Save();
        }
    }

    /// <summary> The quiet line above a group of tiles, with what goes on beside it. </summary>
    private static void TileTitle(string title, string words = "", Vector4? colour = null, string help = "")
    {
        ImGui.Dummy(new Vector2(0f, 1f * S));
        Ui.Section(title);
        if (words.Length > 0)
        {
            ImGui.SameLine(0f, 10f * S);
            ImGui.TextColored(colour ?? Theme.Muted, Ui.Fit(words, ImGui.GetContentRegionAvail().X - ImGui.GetTextLineHeight() - 10f * S));
            if (ImGui.IsItemHovered())
                Ui.Tooltip(help);
        }

        if (help.Length > 0)
            Ui.Help(help);
    }

    /// <summary> One tile that switches something; with <paramref name="adjust"/>, a small button in its corner opens the setting it has. True when clicked. </summary>
    private bool SwitchTile(in Ui.TileRow row, int place, FontAwesomeIcon icon, string name, string words, bool on, bool active, string tip,
        HandUse? adjust = null, string? mark = null, Vector4? colour = null, Vector4? wordsColour = null)
    {
        var from = row.At(place);
        var open = adjust != null && touchAdjust == adjust;
        var adjusts = adjust != null && (on || open);
        var side = new Vector2(22f * S, 22f * S);
        var corner = row.Side ? from + new Vector2(row.Size.X - side.X - 3f * S, (row.Size.Y - side.Y) * 0.5f) : from + new Vector2(3f * S, 3f * S);
        var overSmall = false;

        // Asked first, so a click on it is not a click on the tile it lies on.
        if (adjusts)
        {
            ImGui.SetCursorScreenPos(corner);
            if (ImGui.InvisibleButton(name + " setting", side))
                touchAdjust = open ? null : adjust;
            overSmall = ImGui.IsItemHovered();
            if (overSmall)
                Ui.Tooltip(open ? "Close" : "Adjust");
        }

        var ink = colour ?? Theme.Blend(0.5f);
        var clicked = Ui.Tile(row, place, icon, name, words, on, ink, wordsColour ?? (active ? ink : null), keep: adjusts && row.Side ? side.X : 0f);
        Search.Named(name, tip);
        if (!overSmall && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip(tip);
        if (mark != null)
            GuideMarks.Item(mark);
        if (adjusts)
            Ui.IconAt(ImGui.GetWindowDrawList(), open ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.SlidersH, corner + side * 0.5f, Theme.U32(open ? Theme.Pink : overSmall ? Theme.Text : Theme.Muted), 0.8f);

        TouchTilesSeen?.Add(new TouchTileSeen(name, words, on, from, from + row.Size, adjusts, open));
        return clicked;
    }
}
