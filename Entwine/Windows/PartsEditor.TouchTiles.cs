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
    internal const string HoldTile = "Hold hands", HugTile = "Hug", RestTile = "Rest a hand", SelfTile = "Touch myself", ItselfTile = "Touch itself", LeanTile = "Lean over", ThingsTile = "Touch things", KeepsTile = "Keeps going", StayTile = "Holds stay", KissTile = "Kiss", BehindTile = "From behind", SideTile = "Side by side";

    /// <summary> The chip at the end of Hands, Feet and Auto: lit, the body teases for its hands and feet on things; unlit, it bends as anybody would (see <see cref="BendPose"/>). </summary>
    internal const string TeaseTile = "Teasing",
        TeaseTip = "Ass up, back arched: while you stand with a hand or foot on the floor, a wall or furniture.\nOff: you bend as anyone would.\nMiddle click while you hold it there switches this too.";

    private const FontAwesomeIcon TeaseIcon = FontAwesomeIcon.PepperHot;

    /// <summary> The rows under More. </summary>
    internal const string MarksRowLabel = "Marks while petting", LegacyRowLabel = "Legacy touch";

    /// <summary> The one slider under Hold hands. </summary>
    internal const string TakesHoldLabel = "Takes hold within", TakesHoldHelp = "How close another hand must come to be held.";
    internal const string EyesCloseLabel = "My eyes close", EyesCloseHelp = "The eyes shut as the lips meet, with the game's own face.";
    internal const string ArmsGoLabel = "My arms go", ArmsGoHelp = "By height: the taller one goes over the shoulders.";
    internal const string ReachOutLabel = "How far they reach out", ReachOutHelp = "How far a hand reaches from where the animation has it.";

    /// <summary> What the line at the top of the card says while no hand does anything. </summary>
    internal const string HandsFree = "Your hands are free.";

    /// <summary> How a pet goes about it: its name, what that is like and its icon. </summary>
    internal static readonly (string Name, string Words, FontAwesomeIcon Icon)[] Feels =
    [
        ("Gentle", "slow and light", FontAwesomeIcon.Feather),
        ("Natural", "easy rhythm", FontAwesomeIcon.WaveSquare),
        ("Firm", "quicker, closer", FontAwesomeIcon.Bolt),
    ];

    /// <summary> What a click does, as the settings number it (<see cref="ClickDoes"/>): its name, its icon and what that comes to. </summary>
    internal static readonly (string Name, FontAwesomeIcon Icon, string Words)[] ClickChoices =
    [
        ("By place", FontAwesomeIcon.Magic, "Slaps butt, hips, chest and thighs. Pets everywhere else."),
        ("Pet", FontAwesomeIcon.HandHoldingHeart, "A click always pets."),
        ("Slap", FontAwesomeIcon.HandPaper, "A click slaps, wherever on the body."),
    ];

    /// <summary> The line above those. </summary>
    internal const string ClickTitle = "A click",
        ClickHelp = "What a quick click with your hand does. How hard a slap is goes by How it feels.\nSlaps are for two with adult content on. Anyone else gets a pet.\nAlso /entwine slap.";

    private static readonly string[] LimbNames = ["Hands", "Feet", "Auto"];
    private static readonly FontAwesomeIcon[] LimbIcons = [FontAwesomeIcon.HandPaper, FontAwesomeIcon.ShoePrints, FontAwesomeIcon.Magic];
    private static readonly FontAwesomeIcon[] MarkIcons = [FontAwesomeIcon.EyeSlash, FontAwesomeIcon.MousePointer, FontAwesomeIcon.DotCircle];

    private const string MarksHelp = "Marks: where your hand goes and how it gets there.\nAll places: a dot on every place in reach too.";

    private const string LegacyHelp = "The old touching, by guessed shapes instead of real skin. Only if the new one gives you trouble.";

    /// <summary> After a help on a companion's card, for a setting it shares with the user's own. </summary>
    private const string OneWithYours = "\nOne setting with your own Touch tab.";

    /// <summary> Under the mouse's tiles while the mailbox is too old for live boxes. </summary>
    private const string OldMailboxNote = "Your pairs can't see your pets yet: the pairing server needs an update. It still works on your screen.";

    private bool touchMore;

    /// <summary> For the preview's checks only: while not null, every tile of the Touch card adds what it showed. </summary>
    internal static List<TouchTileSeen>? TouchTilesSeen { get; set; }

    /// <summary> For the checks: what the card last said above its tiles about hands that are switched off, or null; what its hands did; and what the mouse does. </summary>
    internal static string? TouchNoticeSeen { get; private set; }
    internal static string TouchNowSeen { get; private set; } = string.Empty;
    internal static string MouseLineSeen { get; private set; } = string.Empty;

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
        {
            nowParts.Add(hugWay switch
            {
                HugWay.Behind => $"Holding {hugPartner.Label} from behind",
                HugWay.Held => $"Held by {hugPartner.Label}",
                HugWay.Side => $"An arm round {hugPartner.Label}",
                _ => hugArms ? $"Hugging {hugPartner.Label}" : $"Leaning in with {hugPartner.Label}",
            });
        }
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
                    : $"{name}'s hands take hold of hands that come close.", TileSetting.Holding, mine ? "touch-holding" : null, setting: (TakesHoldLabel, TakesHoldHelp)))
        {
            setup.Holding = !setup.Holding;
            Config.Save();
        }

        var front = hugPartner != null && hugWay == HugWay.Front;
        if (SwitchTile(row, 1, FontAwesomeIcon.UserFriends, HugTile, !front ? "face to face" : hugArms ? "right now" : hugPlaced ? "hands placed" : "leaning in", setup.Hugs, front,
                "Stand close, face to face, to hug. Both need this on.", TileSetting.Hug, mine ? "touch-hug" : null, setting: mine ? (ArmsGoLabel, ArmsGoHelp) : null))
        {
            setup.Hugs = !setup.Hugs;
            Config.Save();
        }

        Ui.EndTiles(row);
        row = Ui.BeginTiles(2, side: true);
        ImGui.BeginDisabled(kissNever);
        if (SwitchTile(row, 0, FontAwesomeIcon.KissWinkHeart, KissTile, kissNever ? "not for this body" : kissNow ? "right now" : KissWords(setup), setup.Kiss && !kissNever, kissNow,
                kissNever ? "This body holds hands and hugs. It takes no part in kisses." : "Stand closer than for a hug, face to face, to kiss. Both need this on.",
                kissNever ? null : TileSetting.Kiss, setting: mine ? (EyesCloseLabel, EyesCloseHelp) : null))
        {
            setup.Kiss = !setup.Kiss;
            Config.Save();
        }

        ImGui.EndDisabled();

        var reach = hands.Count > 0 ? $"within {hands[0].TouchDistance * 100f:F0} cm" : "no hands";
        if (SwitchTile(row, 1, FontAwesomeIcon.HandHolding, RestTile, nowReach.Count > 0 ? "right now" : touching ? reach : "where allowed", touching, nowReach.Count > 0,
                mine ? "A free hand rests on a place the other allows, when you stand close."
                    : $"{name}'s free hands rest on places others allow, when close.", TileSetting.Reach, mine ? "touch-reach" : null, setting: (ReachOutLabel, ReachOutHelp)))
        {
            foreach (var hand in hands)
                hand.Touch = !touching;
            Config.Save();
        }

        Ui.EndTiles(row);

        // The other ways to hold: each its own switch, and how the arms go is the hug's own setting.
        row = Ui.BeginTiles(2, side: true);
        var behind = hugPartner != null && hugWay is HugWay.Behind or HugWay.Held;
        if (SwitchTile(row, 0, FontAwesomeIcon.UserShield, BehindTile, !behind ? "arms round them" : hugWay == HugWay.Held ? "held right now" : "right now", setup.HugBehind, behind,
                "Stand close behind someone, facing the same way, to hold them. Both need this on.", TileSetting.Hug))
        {
            setup.HugBehind = !setup.HugBehind;
            Config.Save();
        }

        var beside = hugPartner != null && hugWay == HugWay.Side;
        if (SwitchTile(row, 1, FontAwesomeIcon.PeopleArrows, SideTile, beside ? "right now" : "an arm round", setup.HugSide, beside,
                "Stand close beside someone, facing the same way, for an arm round each other. Both need this on.", TileSetting.Hug))
        {
            setup.HugSide = !setup.HugSide;
            Config.Save();
        }

        Ui.EndTiles(row);
        DrawTileSetting(setup, hands, mine, name);
    }

    /// <summary> What the kiss does, or what to do for one with somebody near who may. </summary>
    private string KissWords(CharacterSetup setup) => (setup.Kiss ? kissMiss : KissMiss.None) switch
    {
        KissMiss.Apart => "step closer",
        KissMiss.Turned => "face each other",
        KissMiss.Lying => "stand or sit up",
        KissMiss.Busy => "a mouth is busy",
        KissMiss.High => "lips don't reach",
        _ => setup.KissEyes ? "lips meet" : "eyes stay open",
    };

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
        if (touchAdjust is not { } which || (which is not (TileSetting.Hug or TileSetting.Kiss) && hands.Count == 0))
            return;

        ImGui.Spacing();
        var done = false;
        switch (which)
        {
            case TileSetting.Kiss:
                var eyes = setup.KissEyes;
                if (Ui.SwitchRow(mine ? EyesCloseLabel : $"{name}'s eyes close", EyesCloseHelp, ref eyes))
                {
                    setup.KissEyes = eyes;
                    Config.Save();
                }

                break;
            case TileSetting.Hug:
                var arms = (int)setup.HugArms;
                if (Ui.ChoiceRow(mine ? ArmsGoLabel : $"{name}'s arms go", ArmsGoHelp, ref arms, HugArmsChoices))
                {
                    setup.HugArms = (HugArms)arms;
                    Config.Save();
                }

                break;
            case TileSetting.Holding:
                var first = hands.Find(h => h.Enabled) ?? hands[0];
                var grab = first.GrabDistance * 100f;
                if (Ui.SliderRow(TakesHoldLabel, TakesHoldHelp, ref grab, 2f, 60f, "%.0f cm", Fresh(first).GrabDistance * 100f, out done))
                {
                    foreach (var hand in hands)
                        hand.GrabDistance = grab / 100f;
                }

                break;
            case TileSetting.Reach:
                var far = hands[0].TouchDistance * 100f;
                if (Ui.SliderRow(ReachOutLabel, ReachOutHelp, ref far, 10f, 60f, "%.0f cm", Fresh(hands[0]).TouchDistance * 100f, out done))
                {
                    foreach (var hand in hands)
                        hand.TouchDistance = far / 100f;
                }

                break;
        }

        if (done)
            Config.Save();
    }

    /// <summary> How the stay key takes back a hand or foot put on a thing, in a few words; nothing without one. </summary>
    private string StayBack()
        => ActInput.StayKeyName(Config) != null ? $" ({KeyWords[Math.Clamp(Config.StayKey, 0, KeyWords.Length - 1)]} as you let go takes it back)" : string.Empty;

    /// <summary> What the user does with the mouse: keep it on others, let holds stay, touch themselves, and with what. On a companion's card the same with the companion's
    /// hands, which the mouse has for as long as the first tile is on. </summary>
    private void DrawMouseTiles(CharacterSetup setup, SceneMember? member, bool live, bool mine, string name)
    {
        var acts = plugin.Acts;
        var first = mine ? string.Empty : ToolsView.FirstName(name);
        live &= mine || member is { Present: true };
        var on = mine ? acts.KeepOn : acts.PlayAs == name;
        var top = ImGui.GetCursorScreenPos();
        var one = KeyWords[Math.Clamp(Config.ActKey, 0, KeyWords.Length - 1)];
        var both = KeyWords[Math.Clamp(Config.ActBothKey, 0, KeyWords.Length - 1)];
        var feet = Config.TouchWith == Configuration.TouchFeet;
        var click = feet ? "click with a foot" : "click someone";
        MouseLineSeen = on && (mine || live) ? (acts.Status.Length > 0 ? acts.Status : feet ? "click with a foot" : "click on someone")
            : !mine ? member is { Present: true } ? $"press {KeepOnLabel}" : $"{first} is not here"
            : Config.ActKey > 0 ? $"hold {one}, {click}" : Config.ActBothKey > 0 ? $"hold {both}, {click}" : $"press {KeepOnLabel}";
        TileTitle("With the mouse", MouseLineSeen, on ? Theme.Blue : Theme.Muted,
            (mine ? $"Hold {one} and click someone to pet." : $"With {KeepOnLabel} on, the mouse has {first}'s hands: click someone to pet, you too.") + " Keep the button down to hold, drag to move.\n"
            + $"Left button: left {(feet ? "foot" : "hand")}. Right button: right {(feet ? "foot" : "hand")}. {both}: both."
            + (Config.ActKey > 0 && Config.TouchThings ? $"\nWith {one} held, the ground, a wall or furniture works the same: what you put there stays{StayBack()}. Press {(mine ? "your own" : $"{first}'s")} hand or foot to pick it up." : string.Empty)
            + (mine ? string.Empty : $"\nYour pairs see {first}'s hands that stay on somebody. The rest shows on your screen only."));

        var row = Ui.BeginTiles(2, side: true);
        ImGui.BeginDisabled(!live);
        if (SwitchTile(row, 0, FontAwesomeIcon.HandRock, KeepOnLabel, mine ? "no key needed" : touchWords.Get(2, first, string.Empty, static (a, _) => $"with {a}'s hands"), on && live, false,
                !mine
                    ? on ? "Press again, or close this card, to have your own hands back." : $"Clicks pet and hold with {first}'s hands while this card is open. You can be touched too."
                    : on
                        ? "Clicks pet and hold, no key needed. Press again to stop."
                        : "Click others to pet and hold without holding a key. Also /entwine touch.", mark: mine ? "touch-keepon" : null, colour: Theme.Pink))
        {
            if (mine)
                acts.KeepOn = !acts.KeepOn;
            else
                acts.PlayWith(on ? string.Empty : name);
        }

        var staying = acts.KeptBy(mine ? string.Empty : name).Count;
        var placed = staying + (mine ? (setup.Hands ?? []).FindAll(Pinned).Count : 0);
        var stayKey = ActInput.StayKeyName(Config);
        if (SwitchTile(row, 1, FontAwesomeIcon.Thumbtack, StayTile,
                placed > 0 ? staying == placed ? Words.Count(placed, "hold") + " staying" : Words.Count(placed, "hand") + " placed" : Config.HandsStay || stayKey == null ? "where you let go" : $"or {stayKey} as you let go",
                Config.HandsStay && live, placed > 0,
                "A hold stays where you let go, hand or foot. Hold again to move it."
                + (stayKey != null ? $"\n{stayKey} as you let go: the other way, for that hold." : string.Empty), mark: mine ? "touch-place" : null, colour: Theme.Pink))
        {
            Config.HandsStay = !Config.HandsStay;
            Config.Save();
        }

        ImGui.EndDisabled();

        Ui.EndTiles(row);
        // Nothing for adults on the card of a body kept out of it. Three tiles go on one row; with the one for adults they are four, two and two.
        var adult = IntimateShown(member, lookedSmall);
        var more = Ui.BeginTiles(adult ? 2 : 3, side: true);
        if (SwitchTile(more, 0, FontAwesomeIcon.Pray, LeanTile, setup.LeanOver ? "to reach further" : "arm's length only", setup.LeanOver, false,
                mine ? "You lean over to reach a place further than your arm goes. For the floor, walls and furniture you always do."
                    : $"{first} leans over to reach a place further than an arm goes. For the floor, walls and furniture always."))
        {
            setup.LeanOver = !setup.LeanOver;
            Config.Save();
        }

        if (SwitchTile(more, 1, FontAwesomeIcon.Couch, ThingsTile, Config.TouchThings ? "floor and walls" : "people only", Config.TouchThings, false,
                (Config.ActKey > 0 ? $"With {one} held, hands and feet go on the ground, walls and furniture too, and stay there." : "Hands and feet go on the ground, walls and furniture too. It needs a touch key: Settings, Keys.")
                + "\nOff: only people, and what is on a thing lets go." + (mine ? string.Empty : " One switch with yours.")))
            acts.SetThings(!Config.TouchThings);

        if (adult)
        {
            Ui.EndTiles(more);
            more = Ui.BeginTiles(2, side: true);
        }

        var places = (setup.Spots ?? []).Exists(spot => spot.Template is not (PartTemplates.Shoulders or PartTemplates.UpperArms));
        var bare = Config.ActsOnSelf && !places;
        if (SwitchTile(more, adult ? 0 : 2, FontAwesomeIcon.User, mine ? SelfTile : ItselfTile, bare ? "no places yet" : mine ? "where I reach" : "where it reaches", Config.ActsOnSelf, false,
                bare ? $"{(mine ? "Your" : $"{first}'s")} places are the ones under \"How close others may get\"."
                    : mine ? "Pet and hold your own body with the mouse, where your hands reach. Your pairs see it." : $"{first}'s hands may be on {first}'s own body. One switch with yours.", wordsColour: bare ? Theme.Warn : null))
        {
            Config.ActsOnSelf = !Config.ActsOnSelf;
            Config.Save();
        }

        if (adult && SwitchTile(more, 1, FontAwesomeIcon.Redo, KeepsTile, Config.KeepsGoing ? "hand strokes on" : "mouse only", Config.KeepsGoing, false,
                "Stroke, then keep the mouse still: the hand strokes on in your rhythm. Move again to take over."))
        {
            Config.KeepsGoing = !Config.KeepsGoing;
            Config.Save();
        }

        Ui.EndTiles(more);
        if (mine)
            GuideMarks.Row("touch-acts", top);
        DrawKept(mine ? string.Empty : name);
        if (mine)
            DrawPlaced(setup, member);
        DrawLimbTiles(setup, adult, mine, first);
        if (adult)
            DrawClickTiles();
        DrawFeelTiles();

        if (mine && Config.PairingEnabled && plugin.Pairing.State == Pairing.MailboxState.Reachable && !plugin.Pairing.LiveCarried)
            Ui.Wrapped(OldMailboxNote, Theme.Faint);
    }

    /// <summary> What a click pets and holds with: hands, feet, or whichever gets there; for adults, how the body bends for things at the end of the line. </summary>
    private void DrawLimbTiles(CharacterSetup setup, bool adult, bool mine, string first)
    {
        var with = Math.Clamp(Config.TouchWith, 0, LimbNames.Length - 1);
        var picked = with;
        var room = ImGui.GetContentRegionAvail().X;
        var chip = adult ? Ui.ChipWidth(TeaseTile, TeaseIcon) : 0f;
        var row = Ui.BeginChoice(LimbNames.Length, adult ? room - chip - 8f * S : room);
        for (var i = 0; i < LimbNames.Length; i++)
        {
            if (Ui.Choice(row, i, LimbIcons[i], LimbNames[i], with, Theme.Blend(0.5f)))
                picked = i;
            TouchTilesSeen?.Add(new TouchTileSeen(LimbNames[i], string.Empty, i == with, Ui.ChoiceAt(row, i), Ui.ChoiceAt(row, i) + row.Size, false, false));
            if (!ImGui.IsItemHovered())
                continue;

            Ui.Tooltip(i switch
            {
                0 => mine ? "Clicks use your hands." : $"Clicks use {first}'s hands.",
                1 => (mine ? "Clicks use your feet." : $"Clicks use {first}'s feet.") + " A foot only goes as far as its leg: sit or lie close.",
                _ => mine ? "Your hands. Your feet for the ground and low steps, or where no hand gets there." : $"{first}'s hands. Feet for the ground and low steps, or where no hand gets there.",
            } + "\nMiddle click while petting, or /entwine feet, picks the next.");
        }

        if (adult)
            DrawTease(setup, mine, first, new Vector2(MathF.Round(row.Min.X + room - chip), MathF.Round(row.Min.Y + (row.Size.Y - ImGui.GetFrameHeight()) * 0.5f)), chip);

        Ui.EndTiles(row);
        if (picked == with)
            return;

        plugin.Acts.Stop();
        Config.TouchWith = picked;
        Config.Save();
        FileLog.Write($"clicks use {Plugin.LimbWord(picked)} by the Touch tab");
    }

    /// <summary> The chip at the end of the limbs' line: whether the body teases for its hands and feet on things. </summary>
    private void DrawTease(CharacterSetup setup, bool mine, string first, Vector2 at, float width)
    {
        var on = setup.Bend == BendPose.Teasing;
        ImGui.SetCursorScreenPos(at);
        if (Ui.Chip(TeaseTile, TeaseIcon, on, Theme.Pink, mine ? TeaseTip : $"Ass up, back arched: while {first} stands with a hand or foot on the floor, a wall or furniture.\nOff: bends as anyone would."))
        {
            setup.Bend = on ? BendPose.Neutral : BendPose.Teasing;
            Config.Save();
            FileLog.Write($"bends for things: {(on ? "neutral" : "teasing")}, by the Touch tab");
        }

        TouchTilesSeen?.Add(new TouchTileSeen(TeaseTile, string.Empty, on, at, at + new Vector2(width, ImGui.GetFrameHeight()), false, false));
    }

    /// <summary> What a quick click does: a slap or a pet by the place, always a pet, or always a slap. </summary>
    private void DrawClickTiles()
    {
        TileTitle(ClickTitle, help: ClickHelp);
        var now = (int)Config.ClickDoes;
        var row = Ui.BeginChoice(ClickChoices.Length);
        for (var i = 0; i < ClickChoices.Length; i++)
        {
            var (name, icon, words) = ClickChoices[i];
            if (Ui.Choice(row, i, icon, name, now, i == (int)ClickDoes.Slap ? Theme.Pink : Theme.Blend(0.5f)) && i != now)
            {
                Config.ClickDoes = (ClickDoes)i;
                Config.Save();
                FileLog.Write($"a click does: {name.ToLowerInvariant()}, by the Touch tab");
            }

            if (ImGui.IsItemHovered())
                Ui.Tooltip(words);

            TouchTilesSeen?.Add(new TouchTileSeen(name, words, i == now, Ui.ChoiceAt(row, i), Ui.ChoiceAt(row, i) + row.Size, false, false));
        }

        Ui.EndTiles(row);
    }

    /// <summary> How the user's hands go about a pet: gentle, natural or firm. </summary>
    private void DrawFeelTiles()
    {
        TileTitle("How it feels", help: "How long a stroke takes, how close the hand holds and how hard it slaps. Also /entwine feel.");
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

    /// <summary> Every hold that stays, with "waiting" while its hand cannot be there and a cross that takes it off. </summary>
    private void DrawKept(string of)
    {
        var acts = plugin.Acts;
        var holds = acts.KeptBy(of);
        var right = ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X;
        for (var i = 0; i < holds.Count; i++)
        {
            // Each hold that stays is a chip on the line, as many to a line as fit; one that waits shows faint.
            var hold = holds[i];
            var label = ActInput.KeptChip(hold);
            if (i > 0)
                NextOnLine(right, Ui.ChipWidth(label, FontAwesomeIcon.Times));
            ImGui.PushID(1000 + i);
            var lift = Ui.Chip(label, FontAwesomeIcon.Times, hold.Running, Theme.Lilac);
            if (ImGui.IsItemHovered())
                Ui.Tooltip($"{ActInput.KeptWords(hold)}{(hold.Running ? string.Empty : ", waiting until it can go there again")}.\nClick to take {(hold.Feet ? "this foot" : "this hand")} off.");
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

    /// <summary> Under More: the marks over others while petting, and hands going by the real skin. A companion's card has the same two, one setting with the user's own. </summary>
    private void DrawTouchMore(bool mine)
    {
        if (!Ui.More("touch-more", ref touchMore))
            return;

        var (marksHelp, legacyHelp) = mine ? (MarksHelp, LegacyHelp) : (MarksHelp + OneWithYours, LegacyHelp + OneWithYours);
        Ui.BeginRow(MarksRowLabel, marksHelp, Ui.ChoicePillWidth(ActInput.RingNames));
        var now = Math.Clamp(Config.ActRings, 0, ActInput.RingNames.Length - 1);
        var picked = Ui.ChoicePill("marks", now, ActInput.RingNames, MarkIcons, Theme.Blend(0.5f), marksHelp);
        Ui.EndRow();
        if (picked != now)
        {
            Config.ActRings = picked;
            Config.Save();
        }

        var legacy = Config.LegacyTouch;
        if (Ui.SwitchRow(LegacyRowLabel, legacyHelp, ref legacy, Theme.Blend(0.5f)))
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
        TileSetting? adjust = null, string? mark = null, Vector4? colour = null, Vector4? wordsColour = null, (string Label, string Hint)? setting = null)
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

        // The tile's own setting is behind its sliders button: the search finds it on the tile, and opens it when it is looked for.
        if (adjust != null && setting is { } behind && !open)
        {
            Search.Named(behind.Label, behind.Hint);
            if (on && Search.Wants(behind.Label))
                touchAdjust = adjust;
        }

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
