using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The Touch tab, made as Body is. Its first page begins with touching by hand, all of it in one card; under it a tile for what happens by itself, each with its page. </summary>
internal sealed partial class PartsEditor
{
    private static readonly Topic[] TouchTopics = [Topic.TouchHold, Topic.TouchHugs, Topic.TouchKiss, Topic.TouchRest, Topic.TouchPlaces, Topic.TouchClicks];

    /// <summary> The card of the first page, by which the search opens it. </summary>
    private static readonly string[] TouchHome = ["touch"];

    /// <summary> Which page of Touch is open. </summary>
    internal TopicPages TouchPages { get; } = new();

    /// <summary> The rows of the Hugs page: the three ways to hold somebody. </summary>
    internal const string FrontRow = "Face to face", BehindRow = "From behind", SideRow = "Side by side";

    /// <summary> How a character touches and may be touched: the first page of Touch or the page that is open, for the user's own or another's. </summary>
    public void DrawTouch(string name, bool mine = true)
    {
        var (setup, member, has) = Look(name);
        drawingOwn = mine;

        // Entwine off: the own body is not in the scene. Asked for by itself, so a small one has nothing for adults here then either.
        if (mine && member == null)
            plugin.Deformer.ReadOwnSkeleton(view, out lookedSmall);

        // The mouse keeps a companion's hands while its page is up: only one that is gone gives the user's own back.
        if (!mine && plugin.Acts.PlayAs == name)
            plugin.Acts.MarkShown();
        ImGui.PushID(name);
        var it = new Drawn(setup, member, has, BodyOf(member, has), mine, name, IntimateShown(member, lookedSmall));
        if (mine && GuideMarks.Scrolls("mine-touch"))
            TouchPages.Open = Topic.Home;

        var pages = 0;
        Span<Topic> own = stackalloc Topic[TouchTopics.Length];
        foreach (var topic in TouchTopics)
        {
            if (HasTouch(it, topic))
                own[pages++] = topic;
        }

        // Looked for on a body that takes no part in kisses, it is the tiles that show.
        if (!HasTouch(it, Topic.TouchKiss) && Search.Opens(TopicPages.Card(Topic.TouchKiss)))
            TouchPages.Open = Topic.Home;
        TouchPages.Follow(own[..pages], TouchHome);
        if (TouchPages.Open != Topic.Home && !HasTouch(it, TouchPages.Open))
        {
            TouchPages.Open = Topic.Home;
            TouchPages.Jump();
        }

        hugNow = Gather(member);
        if (TouchPages.Shows(Topic.Home))
            DrawTouchHome(it);
        foreach (var topic in TouchTopics)
        {
            if (TouchPages.Shows(topic) && HasTouch(it, topic))
                DrawTouchPage(it, topic);
        }

        if (TouchPages.BeginNext(out var next))
        {
            if (next == Topic.Home)
                DrawTouchHome(it);
            else if (HasTouch(it, next))
                DrawTouchPage(it, next);
            TouchPages.EndNext();
        }

        ImGui.PopID();
    }

    private Member? hugNow;

    /// <summary> Whose hands the mouse can have: the user's own and their companions'. </summary>
    private bool HasMouse(in Drawn it) => it.Mine || Config.IsCompanion(it.Name);

    private bool HasTouch(in Drawn it, Topic topic) => topic switch
    {
        // A body that takes no part in kisses has no page for them, as Body leaves out what a body lacks.
        Topic.TouchKiss => !(it.Member?.Runtime.NoAdult ?? lookedSmall),
        Topic.TouchClicks => HasMouse(it),
        _ => true,
    };

    private void DrawTouchPage(in Drawn it, Topic topic)
    {
        switch (topic)
        {
            case Topic.TouchHold:
                DrawHoldPage(it);
                break;
            case Topic.TouchHugs:
                DrawHugsPage(it);
                break;
            case Topic.TouchKiss:
                DrawKissPage(it);
                break;
            case Topic.TouchRest:
                DrawRestPage(it);
                break;
            case Topic.TouchClicks:
                DrawClicksPage(it);
                break;
            case Topic.TouchPlaces:
                DrawPlacesPage(it);
                break;
        }
    }

    // ---- the first page ----

    private void DrawTouchHome(in Drawn it)
    {
        if (it.Mine && GuideMarks.TakeScroll("mine-touch"))
            ImGui.SetScrollY(0f);
        var off = DrawTouchTop(it);
        var (row, at) = (default(Ui.TileRow), 0);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() - 3f * S);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 2f * S));
        Ui.Section(CloseTitle);
        ImGui.PopStyleVar();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 6f * S));
        if (off)
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.45f);
        foreach (var topic in TouchTopics)
        {
            if (!HasTouch(it, topic) || topic == Topic.TouchClicks)
                continue;

            if (at % 2 == 0)
                row = Ui.BeginTiles(2, side: true);

            // Who may touch this character has nothing to do with its own hands being off.
            if (off && topic == Topic.TouchPlaces)
            {
                ImGui.PopStyleVar();
                off = false;
            }

            DrawTouchTile(it, topic, row, at % 2);
            if (at++ % 2 == 1)
                Ui.EndTiles(row);
        }

        if (at % 2 == 1)
            Ui.EndTiles(row);
        if (off)
            ImGui.PopStyleVar();
        ImGui.PopStyleVar();

        // Last on the page, as these come and go: nothing is below them that could move.
        DrawKept(it.Mine ? string.Empty : it.Name);
        if (it.Mine)
            DrawPlaced(it.Setup, it.Member);
        if (it.Mine && Config.PairingEnabled && plugin.Pairing.State == Pairing.MailboxState.Reachable && !plugin.Pairing.LiveCarried)
            Ui.Wrapped(OldMailboxNote, Theme.Faint);
    }

    /// <summary> The line above what happens by itself. </summary>
    internal const string CloseTitle = "By itself, when someone is close";

    /// <summary> The card at the top is touching by hand: how to, or what the hands do now, what a click uses, and a tile for each thing about it. True while every hand is switched off. </summary>
    private bool DrawTouchTop(in Drawn it)
    {
        var (setup, mine, name) = (it.Setup, it.Mine, it.Name);
        var hands = setup.Hands ?? [];
        var handsOff = hands.FindAll(h => !h.Enabled);
        var noHands = hands.Count > 0 && handsOff.Count == hands.Count;
        if (!Ui.BeginCard("touch", noHands ? null : Theme.Pink, mine ? "mine-touch" : null))
        {
            Ui.EndCard();
            return noHands;
        }

        var title = mine ? TouchTitle : touchWords.Get(0, name, string.Empty, static (a, _) => $"How {a} touches");
        if (hands.Count > 0)
        {
            // The card's own switch: every hand on or off at once.
            var on = !noHands;
            Search.NextIs(TouchTitle);
            var flipped = Ui.CardTitle(FontAwesomeIcon.HandHoldingHeart, title, OrderHelp, ref on);
            TouchSwitchAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
            if (ImGui.IsItemHovered())
                Ui.Tooltip(mine ? "Off: your hands do none of this." : $"Off: {name}'s hands do none of this.");
            if (flipped)
            {
                foreach (var hand in hands)
                    PartTemplates.SetOn(hand, on);
                if (!on && (mine ? plugin.Acts.PlayAs.Length == 0 : plugin.Acts.PlayAs == name))
                    plugin.Acts.Stop();
                Config.Save();
                FileLog.Write($"{name}: touch switched {(on ? "on" : "off")} by its card");
            }
        }
        else
        {
            Search.NextIs(TouchTitle);
            Ui.CardTitle(FontAwesomeIcon.HandHoldingHeart, title, OrderHelp);
        }

        var live = Config.Works;
        if (!live)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Warn, Config.OffWords);
            ImGui.SameLine();
            if (Ui.Button("Switch it on"))
                plugin.SetEnabled(true, announce: false);
        }

        var off = DrawHandsOff(hands, handsOff, noHands, mine, name);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 4f * S));
        DrawNow(setup, it.Member, hugNow, mine, live, name, off ?? (HasMouse(it) ? MouseWords(it, live) : null), off != null);
        ImGui.PopStyleVar();
        if (noHands)
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.45f);
        if (HasMouse(it))
        {
            DrawLimbsAndKeep(it, live);
            DrawHandTiles(it);
        }

        if (noHands)
            ImGui.PopStyleVar();
        Ui.EndCard();
        return noHands;
    }

    /// <summary> Says it when a hand is switched off, with the way to switch it on. With every hand off it gives the words back: they stand where the line below is, so nothing moves. </summary>
    private string? DrawHandsOff(List<HandSetup> hands, List<HandSetup> handsOff, bool noHands, bool mine, string name)
    {
        TouchNoticeSeen = null;
        if (handsOff.Count == 0)
            return null;

        var whose = mine ? "Your" : $"{name}'s";
        if (noHands)
            return TouchNoticeSeen = $"{whose} hands are off: none of this happens.";

        var words = handsOff.Count == 1 ? $"{whose} {handsOff[0].Name.ToLowerInvariant()} is off." : $"Some of {(mine ? "your" : $"{name}'s")} hands are off.";
        var button = handsOff.Count > 1 ? "Switch them on" : "Switch it on";
        var room = ImGui.GetContentRegionAvail().X - Ui.ButtonWidth(button) - ImGui.GetStyle().ItemSpacing.X;
        Ui.Icon(FontAwesomeIcon.HandPaper, Theme.Warn);
        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Warn, Ui.Fit(words, room - ImGui.GetFrameHeight()));
        if (ImGui.IsItemHovered())
            Ui.Tooltip(mine ? "Hands are switched on and off on Body, under My parts, or with their key." : "Hands are switched on and off on Body, under Parts.");
        TouchNoticeSeen = words;
        ImGui.SameLine();
        if (!Ui.Button(button))
            return null;

        foreach (var hand in handsOff)
            PartTemplates.SetOn(hand, true);
        Config.Save();
        return null;
    }

    /// <summary> How the user touches somebody, in one line: with the key, or without it while Keep mouse on is on. </summary>
    private string MouseWords(in Drawn it, bool live)
    {
        var (mine, acts) = (it.Mine, plugin.Acts);
        var first = mine ? string.Empty : ToolsView.FirstName(it.Name);
        var on = live && (mine ? acts.KeepOn : it.Member is { Present: true } && acts.PlayAs == it.Name);
        var key = Config.ActKey > 0 ? Config.ActKey : Config.ActBothKey;
        var feet = Config.TouchWith == Configuration.TouchFeet;
        return MouseLineSeen = on && acts.Status.Length > 0 ? acts.Status
            : !mine ? it.Member is not { Present: true } ? touchWords.Get(3, first, string.Empty, static (a, _) => $"{a} is not here.")
                : on ? touchWords.Get(14, first, string.Empty, static (a, _) => $"Click someone: {a} touches them.") : touchWords.Get(15, first, string.Empty, static (a, _) => $"With Keep mouse on you touch as {a}.")
            : on ? feet ? "Click someone to touch them with your foot." : "Click someone to touch them."
            : key > 0 ? touchWords.Get(feet ? 17 : 16, KeyWords[Math.Clamp(key, 0, KeyWords.Length - 1)], string.Empty, feet ? static (a, _) => $"Hold {a} and click someone to touch them with your foot." : static (a, _) => $"Hold {a} and click someone to touch them.")
            : "Switch on Keep mouse on, then click someone.";
    }

    /// <summary> Which button is which, and the difference between a click, a hold and a drag. </summary>
    private string MouseHow()
    {
        var both = Config.ActBothKey > 0 ? KeyWords[Math.Clamp(Config.ActBothKey, 0, KeyWords.Length - 1)] : string.Empty;
        return Config.TouchWith == Configuration.TouchFeet
            ? touchWords.Get(10, both, string.Empty, static (key, _) => $"Left button: left foot. Right button: right foot.{(key.Length > 0 ? $" {key}: both." : string.Empty)} Click to pet, keep it down to hold, and drag to move.")
            : touchWords.Get(9, both, string.Empty, static (key, _) => $"Left button: left hand. Right button: right hand.{(key.Length > 0 ? $" {key}: both." : string.Empty)} Click to pet, keep it down to hold, and drag to move.");
    }

    /// <summary> On one line: what a click uses, hands or feet, and the switch that gives the mouse to them without a key. </summary>
    private void DrawLimbsAndKeep(in Drawn it, bool live)
    {
        var (mine, name, acts) = (it.Mine, it.Name, plugin.Acts);
        var first = mine ? string.Empty : ToolsView.FirstName(name);
        var here = live && (mine || it.Member is { Present: true });
        var (start, from) = (ImGui.GetCursorPos(), ImGui.GetCursorScreenPos());
        var wide = ImGui.GetContentRegionAvail().X;
        var keeps = Ui.SwitchSize.X + ImGui.GetStyle().ItemSpacing.X + ImGui.CalcTextSize(KeepOnLabel).X + (HelpLine.On ? 0f : ImGui.GetTextLineHeight() + 6f * S);
        DrawLimbs(mine, first, wide - keeps - 14f * S);
        var end = ImGui.GetCursorPos();

        var on = mine ? acts.KeepOn : acts.PlayAs == name;
        var keep = on && here;
        var at = new Vector2(start.X + wide - keeps, start.Y + 2f * S);
        var tip = mine ? "Click others to pet and hold them without a key. Also /entwine touch."
            : touchWords.Get(4, first, string.Empty, static (a, _) => $"Your mouse has {a}'s hands while this page is open. You can be touched too. Your pairs see its hands that stay on somebody, the rest is on your screen only.");
        HelpLine.Because(here ? string.Empty : !live ? Config.OffWords : touchWords.Get(3, first, string.Empty, static (a, _) => $"{a} is not here."));
        HelpLine.Row(from + new Vector2(wide - keeps, 0f), from + new Vector2(wide, ImGui.GetFrameHeight() + 4f * S), tip);
        ImGui.SetCursorPos(at);
        ImGui.BeginGroup();
        if (Ui.LabeledSwitch(KeepOnLabel, ref keep, tip))
        {
            if (mine)
                acts.KeepOn = !acts.KeepOn;
            else
                acts.PlayWith(on ? string.Empty : name);
        }

        ImGui.EndGroup();
        HelpLine.Works();
        if (mine)
            GuideMarks.Item("touch-keepon");
        ImGui.SetCursorPos(end);
    }

    /// <summary> The things about touching by hand that are on or off, in the order of their tiles. </summary>
    private enum HandTile { Stays, Things, Self, Leans, Keeps }

    /// <summary> A tile for each of those, which a click switches, and Click and feel with its page. </summary>
    private void DrawHandTiles(in Drawn it)
    {
        var (row, at) = (default(Ui.TileRow), 0);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 6f * S));
        for (var tile = HandTile.Stays; tile <= HandTile.Keeps; tile++)
        {
            // Keeps going is about a penis.
            if (tile == HandTile.Keeps && !it.Adult)
                continue;

            if (at % 2 == 0)
                row = Ui.BeginTiles(2, side: true);
            DrawHandTile(it, tile, row, at % 2);
            if (at++ % 2 == 1)
                Ui.EndTiles(row);
        }

        if (at % 2 == 0)
            row = Ui.BeginTiles(2, side: true);
        DrawTouchTile(it, Topic.TouchClicks, row, at % 2);
        Ui.EndTiles(row);
        ImGui.PopStyleVar();
    }

    private void DrawHandTile(in Drawn it, HandTile tile, in Ui.TileRow row, int place)
    {
        var (setup, mine, usual) = (it.Setup, it.Mine, Configuration.Defaults);
        var first = mine ? string.Empty : ToolsView.FirstName(it.Name);

        // On a companion's page most of these are the user's own settings too.
        var shared = mine ? string.Empty : " One switch with yours.";
        var stayKey = ActInput.StayKeyName(Config);
        var staying = tile != HandTile.Stays ? 0 : plugin.Acts.KeptBy(mine ? string.Empty : it.Name).Count + (mine ? (setup.Hands ?? []).FindAll(Pinned).Count : 0);
        var bare = tile == HandTile.Self && !(setup.Spots ?? []).Exists(static spot => spot.Template is not (PartTemplates.Shoulders or PartTemplates.UpperArms));
        var (icon, name, on, comes, words, tip) = tile switch
        {
            HandTile.Stays => (FontAwesomeIcon.Thumbtack, StayTile, Config.HandsStay, usual.HandsStay,
                staying == 1 ? "1 hold stays" : staying > 1 ? tileWords.Get(7, Number(staying), string.Empty, static (a, _) => $"{a} holds stay")
                    : Config.HandsStay ? "where you let go" : stayKey != null ? tileWords.Get(10, stayKey, string.Empty, static (a, _) => $"only with {a}") : "lets go with you",
                stayKey != null ? touchWords.Get(6, stayKey, shared, static (a, b) => $"A hold stays where you let go, hand or foot. {a} as you let go: the other way, for that hold.{b}")
                    : touchWords.Get(11, shared, string.Empty, static (a, _) => $"A hold stays where you let go, hand or foot. Hold again to move it.{a}")),
            HandTile.Things => (FontAwesomeIcon.Couch, ThingsTile, Config.TouchThings, usual.TouchThings, Config.TouchThings ? "floor and walls" : "people only",
                Config.ActKey > 0 ? touchWords.Get(7, KeyWords[Math.Clamp(Config.ActKey, 0, KeyWords.Length - 1)], shared, static (a, b) => $"With {a} held, hands and feet go on the ground, walls and furniture too, and stay there. Off: only people, and what is on a thing lets go.{b}")
                    : touchWords.Get(12, shared, string.Empty, static (a, _) => $"Hands and feet go on the ground, walls and furniture too. It needs a touch key: Settings, Keys.{a}")),
            HandTile.Self => (FontAwesomeIcon.User, mine ? SelfTile : ItselfTile, Config.ActsOnSelf, usual.ActsOnSelf, !Config.ActsOnSelf ? "off" : bare ? "no places yet" : mine ? "where I reach" : "where it reaches",
                Config.ActsOnSelf && bare ? "No place is open: open some on the page about who may touch where." : mine ? "Pet and hold your own body with the mouse, where your hands reach. Your pairs see it."
                    : touchWords.Get(8, first, string.Empty, static (a, _) => $"{a}'s hands may be on {a}'s own body. One switch with yours.")),
            HandTile.Leans => (FontAwesomeIcon.Pray, LeanTile, setup.LeanOver, AsItComes(setup).LeanOver, setup.LeanOver ? "to reach further" : "arm's length",
                mine ? "You lean over to reach further than your arm goes. For the floor, walls and furniture you always do." : "It leans over to reach further than its arm goes. For the floor, walls and furniture always."),
            _ => (FontAwesomeIcon.Redo, KeepsTile, Config.KeepsGoing, usual.KeepsGoing, Config.KeepsGoing ? "hand strokes on" : "mouse only",
                touchWords.Get(13, shared, string.Empty, static (a, _) => $"Stroke, then keep the mouse still: the hand strokes on in your rhythm. Move again to take over.{a}")),
        };
        var flips = Ui.TopicTile(row, place, icon, name, words, on || staying > 0, on != comes, on, tip, page: false).Flips;
        Search.Named(name, tip);
        if (mine && tile is HandTile.Stays or HandTile.Things)
            GuideMarks.Rect(tile == HandTile.Stays ? "touch-place" : "touch-things", row.At(place), row.At(place) + row.Size);
        if (!flips)
            return;

        switch (tile)
        {
            case HandTile.Stays:
                Config.HandsStay = !on;
                break;
            case HandTile.Things:
                plugin.Acts.SetThings(!on);
                return;
            case HandTile.Self:
                Config.ActsOnSelf = !on;
                break;
            case HandTile.Leans:
                setup.LeanOver = !on;
                break;
            default:
                Config.KeepsGoing = !on;
                break;
        }

        Config.Save();
    }

    /// <summary> What a click pets and holds with: hands, feet, or whichever gets there. </summary>
    private void DrawLimbs(bool mine, string first, float width)
    {
        var with = Math.Clamp(Config.TouchWith, 0, LimbNames.Length - 1);
        var picked = with;
        var row = Ui.BeginChoice(LimbNames.Length, width);
        for (var i = 0; i < LimbNames.Length; i++)
        {
            if (Ui.Choice(row, i, LimbIcons[i], LimbNames[i], with, Theme.Blend(0.5f)))
                picked = i;
            BarsSeen?.Add((LimbNames[i], i == with, Ui.ChoiceAt(row, i) + row.Size * 0.5f));
            if (!ImGui.IsItemHovered())
                continue;

            Ui.Tooltip(i switch
            {
                0 => mine ? "Clicks use your hands." : $"Clicks use {first}'s hands.",
                1 => mine ? "Clicks use your feet. A foot only goes as far as its leg: sit or lie close." : $"Clicks use {first}'s feet. A foot only goes as far as its leg.",
                _ => mine ? "Your hands; your feet for the ground and low steps, or where no hand gets there." : $"{first}'s hands; feet for the ground and low steps, or where no hand gets there.",
            }, "Middle click while petting, or /entwine feet, picks the next.", string.Empty);
        }

        Ui.EndTiles(row);
        if (picked == with)
            return;

        plugin.Acts.Stop();
        Config.TouchWith = picked;
        Config.Save();
        FileLog.Write($"clicks use {Plugin.LimbWord(picked)} by the Touch tab");
    }

    private void DrawTouchTile(in Drawn it, Topic topic, in Ui.TileRow row, int place)
    {
        var (words, lit) = TouchState(it, topic);
        var (opens, flips) = Ui.TopicTile(row, place, TopicPages.Icon(topic), TouchName(it, topic), words, lit, TouchChanged(it, topic, ownSwitch: true), TouchOn(it, topic), TouchTip(it, topic));
        if (opens)
            TouchPages.Open = topic;
        if (flips)
            SetTouch(it, topic, TouchOn(it, topic) != true);
    }

    /// <summary> The switch a topic has of its own, on its tile and its page; null for none. </summary>
    private static bool? TouchOn(in Drawn it, Topic topic) => topic switch
    {
        Topic.TouchHold => it.Setup.Holding,
        Topic.TouchHugs => it.Setup.Hugs || it.Setup.HugBehind || it.Setup.HugSide,
        Topic.TouchKiss => it.Setup.Kiss,
        Topic.TouchRest => Rests(it.Setup),
        _ => null,
    };

    private static bool Rests(CharacterSetup setup) => setup.Hands is { Count: > 0 } hands && hands.TrueForAll(static hand => hand.Touch);

    private void SetTouch(in Drawn it, Topic topic, bool on)
    {
        var setup = it.Setup;
        switch (topic)
        {
            case Topic.TouchHold:
                setup.Holding = on;
                break;
            case Topic.TouchKiss:
                setup.Kiss = on;
                break;
            case Topic.TouchRest:
                foreach (var hand in setup.Hands ?? [])
                    hand.Touch = on;
                break;
            case Topic.TouchHugs:
                HugMemory.Switch(setup, on);
                break;
        }

        Config.Save();
    }

    private string TouchName(in Drawn it, Topic topic) => topic == Topic.TouchPlaces && !it.Mine ? TheirPlaces : TopicPages.Name(topic);

    /// <summary> A companion has no page on Pairs: how close others may come to it is picked right there, in four steps. </summary>
    internal const string TheirPlaces = "How close others get";

    private string TouchTip(in Drawn it, Topic topic)
    {
        if (it.Mine)
            return TopicPages.Tip(topic);

        return topic switch
        {
            Topic.TouchHold => "Its hands take hold of hands that come close.",
            Topic.TouchHugs => "Close to somebody it hugs, face to face, from behind or side by side. Both need it on.",
            Topic.TouchKiss => "Closer than for a hug, face to face, it kisses. Both need this on.",
            Topic.TouchRest => "Its free hands rest on places others allow, when close.",
            Topic.TouchPlaces => "Where other hands may rest, pet and hold it.",
            Topic.TouchClicks => $"{TopicPages.Tip(topic)} {(it.Adult ? "All but Teasing is the same for your own hands." : "The same for your own hands.")}",
            _ => TopicPages.Tip(topic),
        };
    }

    /// <summary> In a few words how a topic stands, for its tile, and whether that is anything at all. </summary>
    private (string Words, bool Lit) TouchState(in Drawn it, Topic topic)
    {
        var setup = it.Setup;
        switch (topic)
        {
            case Topic.TouchHold:
                return !setup.Holding ? ("off", false) : (nowHolding.Count > 0 ? RightNowWords : HoldWords(setup, setup.Hands ?? []), true);

            case Topic.TouchHugs:
                var ways = (setup.Hugs ? 1 : 0) + (setup.HugBehind ? 1 : 0) + (setup.HugSide ? 1 : 0);
                if (ways == 0)
                    return ("off", false);
                if (hugNow != null)
                    return (hugWay switch { HugWay.Held => "held right now", HugWay.Front when !hugArms => hugPlaced ? "hands placed" : "leaning in", _ => RightNowWords }, true);
                return (ways == 3 ? "all three ways" : ways == 2 ? "two ways" : setup.Hugs ? "face to face" : setup.HugBehind ? "from behind" : "side by side", true);

            case Topic.TouchKiss:
                return !setup.Kiss ? ("off", false) : (kissNow ? RightNowWords : KissWords(setup), true);

            case Topic.TouchRest:
                if (!Rests(setup))
                    return ("off", false);
                if (nowReach.Count > 0)
                    return (RightNowWords, true);
                if (it.Mine)
                    CheckReachNow(setup, it.Member);
                return (it.Mine && reachWith.Length > 0 && reachBad > 0 ? "not now: see why" : tileWords.Get(6, Number((int)MathF.Round(setup.Hands![0].TouchDistance * 100f)), string.Empty, static (a, _) => $"within {a} cm"), true);

            case Topic.TouchClicks:
                var feel = Feels[Math.Clamp((int)Config.TouchFeel, 0, Feels.Length - 1)].Name.ToLowerInvariant();
                return (it.Adult ? tileWords.Get(8, ClickChoices[(int)Config.ClickDoes].Name.ToLowerInvariant(), feel, static (a, b) => $"{a}, {b}") : feel, true);

            default:
                return it.Mine ? ClosedWords(it) : StepWords(it);
        }
    }

    private const string RightNowWords = "right now";

    /// <summary> How much of the user nobody may touch, in a few words. </summary>
    private (string Words, bool Lit) ClosedWords(in Drawn it)
    {
        var (all, closed) = (0, 0);
        foreach (var place in PartTemplates.Spots)
        {
            if (!CanExcept(place, it.Has, it.Adult, Closeness.Intimate))
                continue;
            all++;
            closed += PartTemplates.IsOffered(it.Setup, place.Id) ? 0 : 1;
        }

        return closed == 0 ? it.Setup.FeetToo ? ("nothing closed", false) : ("hands only", true)
            : closed == all ? ("whole body", true) : (closed == 1 ? "1 place" : tileWords.Get(9, Number(closed), string.Empty, static (a, _) => $"{a} places"), true);
    }

    private (string Words, bool Lit) StepWords(in Drawn it)
    {
        var step = ClosenessRules.Of(it.Setup, it.Adult);
        return (HasExceptions(it.Setup, it.Has, it.Adult, step) ? StepsWithout[(int)step] : StepsSmall[(int)step], step != Closeness.Nobody);
    }

    private static readonly string[] StepsSmall = Array.ConvertAll(Steps, static step => step.Name.ToLowerInvariant());
    private static readonly string[] StepsWithout = Array.ConvertAll(Steps, static step => $"{step.Name.ToLowerInvariant()}, not all");

    // ---- as it comes, and back to it ----

    /// <summary> Whether anything on a topic's page is not as it comes; its own switch counts for the tile alone. </summary>
    private bool TouchChanged(in Drawn it, Topic topic, bool ownSwitch)
    {
        var (setup, was, usual) = (it.Setup, AsItComes(it.Setup), Configuration.Defaults);
        switch (topic)
        {
            case Topic.TouchHold:
                return ownSwitch && setup.Holding != was.Holding || (setup.Hands ?? []).Exists(static hand => Differs(hand.GrabDistance, Fresh(hand).GrabDistance));
            case Topic.TouchHugs:
                // The three ways are rows of the page, while its switch is on.
                return (ownSwitch || TouchOn(it, topic) == true) && Together.HugsOf(setup) != Together.HugsOf(was) || setup.HugArms != was.HugArms;
            case Topic.TouchKiss:
                return ownSwitch && setup.Kiss != was.Kiss || setup.KissEyes != was.KissEyes;
            case Topic.TouchRest:
                return ownSwitch && Rests(setup) != Rests(was) || (setup.Hands ?? []).Exists(static hand => Differs(hand.TouchDistance, Fresh(hand).TouchDistance));
            case Topic.TouchClicks:
                return it.Adult && (Config.ClickDoes != usual.ClickDoes || setup.Bend != was.Bend) || (Config.TouchFeel, Config.ActRings, Config.LegacyTouch) != (usual.TouchFeel, usual.ActRings, usual.LegacyTouch);
            case Topic.TouchPlaces:
                if (setup.FeetToo != was.FeetToo)
                    return true;
                foreach (var place in PartTemplates.Spots)
                {
                    if (CanExcept(place, it.Has, it.Adult, Closeness.Intimate) && PartTemplates.IsOffered(setup, place.Id) != PartTemplates.IsOffered(was, place.Id))
                        return true;
                }

                foreach (var spot in setup.Spots ?? [])
                {
                    if (PartTemplates.IsOffered(setup, spot.Template) && PlaceOf(it, spot) && Vector3.Distance(spot.Offset, UsualOffset(spot)) > 0.0005f)
                        return true;
                }

                return false;
            default:
                return false;
        }
    }

    private static bool PlaceOf(in Drawn it, SpotSetup spot) => PartTemplates.Find(spot.Template) is { Movable: true } place && (it.Adult || !place.Adult) && (it.Has == null || Array.TrueForAll(place.Needs, it.Has.Contains));

    private static readonly Dictionary<(string Template, string Name), Vector3> OffsetsAsTheyCome = new();

    /// <summary> Where a hand rests on a ready-made place as it comes. </summary>
    private static Vector3 UsualOffset(SpotSetup spot)
    {
        if (!OffsetsAsTheyCome.TryGetValue((spot.Template, spot.Name), out var usual))
            OffsetsAsTheyCome[(spot.Template, spot.Name)] = usual = PartTemplates.NewSpots(spot.Template).Find(one => one.Name == spot.Name)?.Offset ?? spot.Offset;
        return usual;
    }

    /// <summary> Puts everything on a topic's page back to how it comes, but its own switch; what comes back undoes it. </summary>
    private Action TouchToUsual(Drawn it, Topic topic)
    {
        var (setup, was, usual, undo) = (it.Setup, AsItComes(it.Setup), Configuration.Defaults, new List<Action>());
        void Put<T>(T now, T to, Action<T> set)
        {
            undo.Add(() => set(now));
            set(to);
        }

        switch (topic)
        {
            case Topic.TouchHold:
                foreach (var hand in setup.Hands ?? [])
                    Put(hand.GrabDistance, Fresh(hand).GrabDistance, v => hand.GrabDistance = v);
                break;
            case Topic.TouchHugs:
                if (TouchOn(it, topic) == true)
                    Put((setup.Hugs, setup.HugBehind, setup.HugSide), (was.Hugs, was.HugBehind, was.HugSide), v => (setup.Hugs, setup.HugBehind, setup.HugSide) = v);
                Put(setup.HugArms, was.HugArms, v => setup.HugArms = v);
                break;
            case Topic.TouchKiss:
                Put(setup.KissEyes, was.KissEyes, v => setup.KissEyes = v);
                break;
            case Topic.TouchRest:
                foreach (var hand in setup.Hands ?? [])
                    Put(hand.TouchDistance, Fresh(hand).TouchDistance, v => hand.TouchDistance = v);
                break;
            case Topic.TouchClicks:
                if (it.Adult)
                {
                    Put(Config.ClickDoes, usual.ClickDoes, v => Config.ClickDoes = v);
                    Put(setup.Bend, was.Bend, v => setup.Bend = v);
                }

                Put(Config.TouchFeel, usual.TouchFeel, v => Config.TouchFeel = v);
                Put(Config.ActRings, usual.ActRings, v => Config.ActRings = v);
                Put(Config.LegacyTouch, usual.LegacyTouch, v => Config.LegacyTouch = v);
                break;
            case Topic.TouchPlaces:
                Put(setup.FeetToo, was.FeetToo, v => setup.FeetToo = v);
                foreach (var place in PartTemplates.Spots)
                {
                    if (CanExcept(place, it.Has, it.Adult, Closeness.Intimate))
                        Put(PartTemplates.IsOffered(setup, place.Id), PartTemplates.IsOffered(was, place.Id), on => PartTemplates.SetOffered(setup, place.Id, on));
                }

                foreach (var spot in setup.Spots ?? [])
                {
                    if (PlaceOf(it, spot))
                        Put(spot.Offset, UsualOffset(spot), v => spot.Offset = v);
                }

                break;
        }

        Config.Save();
        return () =>
        {
            for (var i = undo.Count - 1; i >= 0; i--)
                undo[i]();
            Config.Save();
        };
    }

    // ---- the pages ----

    private bool BeginTouch(Drawn it, Topic topic)
        => TouchPages.Begin(topic, TouchName(it, topic), TouchTip(it, topic), TouchChanged(it, topic, ownSwitch: false), () => TouchToUsual(it, topic));

    /// <summary> A page with a switch of its own begins; "why" is what its rows say while that is off. </summary>
    private bool BeginTouch(Drawn it, Topic topic, out string why)
    {
        var on = TouchOn(it, topic) == true;
        var begun = TouchPages.Begin(topic, TouchName(it, topic), TouchTip(it, topic), TouchChanged(it, topic, ownSwitch: false), () => TouchToUsual(it, topic), ref on, true, out var flipped);
        if (flipped)
            SetTouch(it, topic, on);
        why = on ? string.Empty : touchWords.Get(5, TouchName(it, topic), string.Empty, static (a, _) => $"{a} is off: switch it on above.");
        return begun;
    }

    private void DrawHoldPage(in Drawn it)
    {
        if (BeginTouch(it, Topic.TouchHold, out var why) && it.Setup.Hands is { Count: > 0 } hands)
        {
            HelpLine.Because(why);
            var first = hands.Find(h => h.Enabled) ?? hands[0];
            var grab = first.GrabDistance * 100f;
            Ui.NotUsual = hands.Exists(static hand => Differs(hand.GrabDistance, Fresh(hand).GrabDistance));
            if (Ui.SliderRow(TakesHoldLabel, TakesHoldHelp, ref grab, 2f, 60f, "%.0f cm", Fresh(first).GrabDistance * 100f, out var done))
            {
                foreach (var hand in hands)
                    hand.GrabDistance = grab / 100f;
            }

            if (done)
                Config.Save();
            HelpLine.Works();
        }

        TopicPages.End();
    }

    private void DrawHugsPage(in Drawn it)
    {
        var (setup, mine, name) = (it.Setup, it.Mine, it.Name);
        if (BeginTouch(it, Topic.TouchHugs, out var why))
        {
            var was = AsItComes(setup);
            var (front, behind, side) = (setup.Hugs, setup.HugBehind, setup.HugSide);
            Ui.NotUsual = why.Length == 0 && front != was.Hugs;
            var flipped = Ui.SwitchRow(FrontRow, "Stand close, face to face. Both need this on.", ref front);
            Ui.NotUsual = why.Length == 0 && behind != was.HugBehind;
            flipped |= Ui.SwitchRow(BehindRow, "Stand close behind someone, facing the same way, with your arms round them. Both need this on.", ref behind);
            Ui.NotUsual = why.Length == 0 && side != was.HugSide;
            flipped |= Ui.SwitchRow(SideRow, "Stand close beside someone, facing the same way, for an arm round each other. Both need this on.", ref side);
            if (flipped)
            {
                (setup.Hugs, setup.HugBehind, setup.HugSide) = (front, behind, side);
                HugMemory.Forget(setup);
                Config.Save();
            }

            HelpLine.Because(why);
            var arms = (int)setup.HugArms;
            Ui.NotUsual = setup.HugArms != was.HugArms;
            Search.NextIs(ArmsGoLabel);
            if (Ui.ChoiceRow(mine ? ArmsGoLabel : $"{name}'s arms go", ArmsGoHelp, ref arms, HugArmsChoices))
            {
                setup.HugArms = (HugArms)arms;
                Config.Save();
            }

            HelpLine.Works();
        }

        TopicPages.End();
    }

    private void DrawKissPage(in Drawn it)
    {
        if (BeginTouch(it, Topic.TouchKiss, out var why))
        {
            HelpLine.Because(why);
            var eyes = it.Setup.KissEyes;
            Ui.NotUsual = eyes != AsItComes(it.Setup).KissEyes;
            Search.NextIs(EyesCloseLabel);
            if (Ui.SwitchRow(it.Mine ? EyesCloseLabel : $"{it.Name}'s eyes close", EyesCloseHelp, ref eyes))
            {
                it.Setup.KissEyes = eyes;
                Config.Save();
            }

            HelpLine.Works();
        }

        TopicPages.End();
    }

    private void DrawRestPage(in Drawn it)
    {
        if (BeginTouch(it, Topic.TouchRest, out var why) && it.Setup.Hands is { Count: > 0 } hands)
        {
            HelpLine.Because(why);
            var far = hands[0].TouchDistance * 100f;
            Ui.NotUsual = hands.Exists(static hand => Differs(hand.TouchDistance, Fresh(hand).TouchDistance));
            if (Ui.SliderRow(ReachOutLabel, ReachOutHelp, ref far, 10f, 60f, "%.0f cm", Fresh(hands[0]).TouchDistance * 100f, out var done))
            {
                foreach (var hand in hands)
                    hand.TouchDistance = far / 100f;
            }

            if (done)
                Config.Save();
            HelpLine.Works();
            if (it.Mine && why.Length == 0)
                DrawReachCheck(it.Setup, it.Member);
        }

        TopicPages.End();
    }

    private void DrawClicksPage(in Drawn it)
    {
        if (!BeginTouch(it, Topic.TouchClicks))
        {
            TopicPages.End();
            return;
        }

        if (it.Adult)
        {
            var does = PickBar(ClickTitle, ClickHelp, (int)Config.ClickDoes, (int)Configuration.Defaults.ClickDoes, ClickChoices.Length,
                static i => (ClickChoices[i].Name, ClickChoices[i].Icon, ClickChoices[i].Words, i == (int)ClickDoes.Slap ? Theme.Pink : Theme.Blend(0.5f)));
            if (does != (int)Config.ClickDoes)
            {
                Config.ClickDoes = (ClickDoes)does;
                Config.Save();
                FileLog.Write($"a click does: {ClickChoices[does].Name.ToLowerInvariant()}, by the Touch tab");
            }
        }

        var feels = PickBar(FeelTitle, "How long a stroke takes, how close the hand holds and how hard it slaps. Also /entwine feel.", (int)Config.TouchFeel, (int)Configuration.Defaults.TouchFeel, Feels.Length,
            static i => (Feels[i].Name, Feels[i].Icon, Feels[i].Words, i == 0 ? Theme.Blue : i == 1 ? Theme.Blend(0.5f) : Theme.Pink));
        if (feels != (int)Config.TouchFeel)
        {
            Config.TouchFeel = (TouchFeel)feels;
            Config.Save();
        }

        Ui.RowLine();
        if (it.Adult)
        {
            var (setup, teases) = (it.Setup, it.Setup.Bend == BendPose.Teasing);
            Ui.NotUsual = setup.Bend != AsItComes(setup).Bend;
            if (Ui.SwitchRow(TeaseTile, it.Mine ? "Ass up, back arched, while you stand with a hand or foot on the floor, a wall or furniture. Middle click while you hold it there switches it too."
                    : "Ass up, back arched, while it stands with a hand or foot on the floor, a wall or furniture.", ref teases))
            {
                setup.Bend = teases ? BendPose.Teasing : BendPose.Neutral;
                Config.Save();
                FileLog.Write($"bends for things: {(teases ? "teasing" : "neutral")}, by the Touch tab");
            }
        }

        var now = Math.Clamp(Config.ActRings, 0, ActInput.RingNames.Length - 1);
        Ui.NotUsual = now != Configuration.Defaults.ActRings;
        Ui.BeginRow(MarksRowLabel, MarksHelp, Ui.ChoicePillWidth(ActInput.RingNames));
        var picked = Ui.ChoicePill("marks", now, ActInput.RingNames, MarkIcons, Theme.Blend(0.5f), MarksHelp);
        Ui.EndRow();
        if (picked != now)
        {
            Config.ActRings = picked;
            Config.Save();
        }

        var legacy = Config.LegacyTouch;
        Ui.NotUsual = legacy != Configuration.Defaults.LegacyTouch;
        if (Ui.SwitchRow(LegacyRowLabel, LegacyHelp, ref legacy))
        {
            Config.LegacyTouch = legacy;
            Config.Save();
        }

        TopicPages.End();
    }

    /// <summary> The line above how a pet goes about it. </summary>
    internal const string FeelTitle = "How it feels";

    /// <summary> For the checks: every part of a bar of which one is picked, whether it is that one, and its middle. </summary>
    internal static List<(string Name, bool On, Vector2 At)>? BarsSeen { get; set; }

    /// <summary> A setting of a few big choices: its name, and under it a bar as wide as the page. Returns the one picked now. </summary>
    private static int PickBar(string title, string help, int now, int usual, int count, Func<int, (string Name, FontAwesomeIcon Icon, string Words, Vector4 Colour)> part)
    {
        var from = ImGui.GetCursorScreenPos();
        HelpLine.Row(from, from + new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeight()), help);
        ImGui.TextUnformatted(title);
        Search.Named(title, help, title: true);
        if (now != usual)
            Ui.ChangedDot(ImGui.GetWindowDrawList(), new Vector2(ImGui.GetItemRectMax().X + 9f * S, from.Y + ImGui.GetTextLineHeight() * 0.5f + S));
        Ui.Help(help);
        var row = Ui.BeginChoice(count);
        var picked = now;
        for (var i = 0; i < count; i++)
        {
            var (name, icon, words, colour) = part(i);
            if (Ui.Choice(row, i, icon, name, now, colour))
                picked = i;
            if (ImGui.IsItemHovered())
                Ui.Tooltip(words);
            BarsSeen?.Add((name, i == now, Ui.ChoiceAt(row, i) + row.Size * 0.5f));
        }

        Ui.EndTiles(row);
        ImGui.Dummy(new Vector2(0f, 2f * S));
        return picked;
    }

    private void DrawPlacesPage(in Drawn it)
    {
        var (setup, member, has, mine, adult) = (it.Setup, it.Member, it.Has, it.Mine, it.Adult);
        if (!BeginTouch(it, Topic.TouchPlaces))
        {
            TopicPages.End();
            return;
        }

        if (mine)
            DrawNever(setup, member, has, adult);
        else
            DrawCloseness(setup, member, has, adult, it.Name);

        // Hands that sit wrong: which place, which side, and three sliders.
        Ui.RowLine();
        var adjustable = AdjustablePlaces(setup, has, adult);
        if (adjustable.Count == 0)
            adjustingPlace = null;
        var open = adjustingPlace != null;
        var width = MathF.Max(Ui.ButtonWidth(MoveOpens), Ui.ButtonWidth(MoveCloses));
        HelpLine.Because(adjustable.Count == 0 ? "No place is open to move." : string.Empty);
        Ui.BeginRow(MovePlaceLabel, "Hands sit wrong? Move a place up or down, left or right, forward or back.", width);
        if (Ui.Button(open ? $"{MoveCloses}###move-place" : $"{MoveOpens}###move-place", width: width))
            adjustingPlace = open ? null : adjustable[0].Id;
        Ui.EndRow();
        HelpLine.Works();
        if (adjustingPlace != null)
            DrawPlaceAdjust(setup, member, has != null, adjustable);

        // Under everything: it comes and goes with every hand, and no slider is to move under the mouse.
        DrawTouchedNow(member);
        TopicPages.End();
    }

    private const string MoveOpens = "Adjust", MoveCloses = "Close";
}
