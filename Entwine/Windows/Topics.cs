using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> What one page of a tab is about; Home is the first page, with the tiles, the list or the animations that open the others. </summary>
internal enum Topic
{
    Home,
    Parts,
    Mouth,
    Openings,
    Reactions,
    Jiggle,
    Face,
    Clothes,
    Cum,
    Sounds,
    Pace,
    Menu,
    Moments,
    Companion,
    Friend,
    CompanionOptions,
    TouchHold,
    TouchHugs,
    TouchKiss,
    TouchRest,
    TouchClicks,
    TouchPlaces,
    Dialogue,
    AnimOptions,
}

/// <summary> The pages behind the first one of a tab: which one is open, its top with the way back, and Back to usual with its Undo. </summary>
internal sealed class TopicPages
{
    /// <summary> Every page: the card it is, by which the search opens it, its icon, its name and what it is about. One for each <see cref="Topic"/>, in its order. </summary>
    private static readonly (string Card, FontAwesomeIcon Icon, string Name, string Tip)[] All =
    [
        (string.Empty, FontAwesomeIcon.Home, string.Empty, string.Empty),
        ("parts", FontAwesomeIcon.PuzzlePiece, "My parts", "Your penis, vagina, anus and hands: on or off, and Adjust for each. Parts from mods too."),
        ("mouth", FontAwesomeIcon.GrinTongue, "Mouth", "Whether something can go in your mouth, and how it opens."),
        ("openings", FontAwesomeIcon.ArrowsAltH, "Openings", "How a vagina or anus opens, how wide, and the bulge."),
        ("reactions", FontAwesomeIcon.Running, "Reactions, speed", "How much your body answers, trembles and bends, and how fast your emotes play."),
        ("jiggle", FontAwesomeIcon.WaveSquare, "Jiggle", "What jiggles, how much, and how soft you are. Your pairs see it too."),
        ("face", FontAwesomeIcon.Smile, "Face", "Your face when nothing goes on, while it goes on, and at the climax. Your pairs see it too."),
        ("clothes", FontAwesomeIcon.Tshirt, "Clothes", $"{PartsEditor.HowToPull} Pairs ask you first, and your pairs see it."),
        ("intimate-cum", FontAwesomeIcon.Tint, "Cum", IntimatePanel.CumHelp),
        ("intimate-sounds", FontAwesomeIcon.VolumeUp, "Sounds", "Voices for you and your companions, how loud each sound is, and your own files. Pairs only get how you sound."),
        ("pace", FontAwesomeIcon.Heartbeat, "Pace and climax", "How long it takes to the climax, whether it comes by itself, and how much you show."),
        ("intimate-menu", FontAwesomeIcon.WindowMaximize, "The menu", "Which of the three small menus you get during a round."),
        ("moments", FontAwesomeIcon.Magic, "Moodles and effects", "A moodle of yours or an effect from a mod at each moment: at the climax, as thrusting starts, as it goes in."),
        ("companion", FontAwesomeIcon.Walking, "Companion", "One of your companions: its look, what it does with you, its emotes and its body."),
        ("orbiter", FontAwesomeIcon.Meteor, "Floating friend", "One of your floating friends: its look and how it floats."),
        ("companion-options", FontAwesomeIcon.Cog, "Options", "What goes for every companion, yours and your pairs'."),
        ("touch-hold", FontAwesomeIcon.HandsHelping, "Hold hands", "Hands that come close take hold, and let go when they drift apart."),
        ("touch-hugs", FontAwesomeIcon.UserFriends, "Hugs", "Close to somebody you hug: face to face, from behind or side by side. Both need it on."),
        ("touch-kiss", FontAwesomeIcon.KissWinkHeart, "Kiss", "Stand closer than for a hug, face to face, to kiss. Both need this on."),
        ("touch-rest", FontAwesomeIcon.HandHolding, "Rest a hand", "A free hand rests on a place the other allows, when you stand close."),
        ("touch-clicks", FontAwesomeIcon.HandSparkles, "Click and feel", "What a quick click does, how a stroke feels, and the marks you see."),
        ("touch-body", FontAwesomeIcon.UserShield, "Nobody may touch my", "No other hand rests on these, pets or holds them, whoever it is. How close each person may come is picked on Pairs."),
        ("dialogue", FontAwesomeIcon.CommentDots, "Dialogue", "One of your dialogues: who speaks, what they say, how it looks and how long each box stays."),
        ("anim-options", FontAwesomeIcon.Cog, "Options", "What goes for every animation: walking, sounds, effects, the pictures and the good shot."),
    ];

    /// <summary> What the button at the top of a page that takes back what was changed on it says, and after it was pressed. </summary>
    internal const string UsualLabel = "Back to usual", UndoLabel = "Undo";

    /// <summary> For the checks: where that button was drawn last. </summary>
    internal static Vector2 UsualAt { get; private set; }

    private const long UndoFor = 10_000;

    private static float S => Theme.Scale;

    private Topic open;
    private Action? undo;
    private long undoUntil;

    /// <summary> What the arrow back says. </summary>
    public string BackTip { get; init; } = "Back to the tiles.";

    /// <summary> The page that is open. </summary>
    public Topic Open
    {
        get => open;
        set
        {
            if (open == value)
                return;

            (open, undo, backAgain) = (value, null, false);
        }
    }

    // How far the first page was scrolled when it was left, and whether the arrow led back to it.
    private float homeAt;
    private bool backAgain;

    /// <summary> The arrow: the first page again, where it was left. </summary>
    public void Back()
    {
        if (open == Topic.Home)
            return;

        Open = Topic.Home;
        backAgain = true;
    }

    /// <summary> For the checks: whether a page of this name is there. </summary>
    internal static bool Has(string name) => Array.Exists(All, page => page.Name == name);

    public static string Name(Topic topic) => All[(int)topic].Name;
    public static string Tip(Topic topic) => All[(int)topic].Tip;
    public static string Card(Topic topic) => All[(int)topic].Card;
    public static FontAwesomeIcon Icon(Topic topic) => All[(int)topic].Icon;

    // What is drawn now, and for which page the next one was laid out unseen: a page takes the place of another only once it is as high as it will be.
    private Topic shown, ready;
    private int laidOut;
    private readonly System.Collections.Generic.HashSet<uint> known = new();
    private int followedAt = -2;
    private Vector2 top;

    /// <summary> Before anything is drawn: the search opens the page that has what is looked for, or the first one, and a page just opened starts at its top;
    /// the first one, reached by the arrow, where it was left. </summary>
    public void Follow(ReadOnlySpan<Topic> mine, ReadOnlySpan<string> homeCards)
    {
        if (followed != Search.Asked)
            Obey(mine, homeCards);

        top = ImGui.GetCursorPos();
        var frame = ImGui.GetFrameCount();
        var away = frame - followedAt > 1;
        followedAt = frame;
        if (Leaving)
        {
            laidOut = 0;
            return;
        }

        if (open == shown)
        {
            laidOut = 0;
            known.Add(ImGui.GetID(Card(open)));
            if (away)
                ImGui.SetScrollY(0f);
            else if (open == Topic.Home)
                homeAt = ImGui.GetScrollY();
            return;
        }

        // Come to from elsewhere, or itself not in sight yet, there is nothing here to stay until it is ready.
        if (ready != open)
            laidOut = 0;
        if (away || Ui.Unseen || laidOut >= Ui.UnseenFor(known.Contains(ImGui.GetID(Card(open)))))
        {
            if (away)
                ImGui.SetScrollY(0f);
            (shown, laidOut, backAgain) = (open, 0, false);
            return;
        }

        // Scrolled to in the last of those frames, it is there in the next one, with the page.
        (ready, laidOut) = (open, laidOut + 1);
        if (laidOut >= Ui.UnseenFor(known.Contains(ImGui.GetID(Card(open)))))
            ImGui.SetScrollY(backAgain ? homeAt : 0f);
    }

    /// <summary> The page that is drawn now: for a frame or two still the one before <see cref="Open"/>. </summary>
    public Topic Shown => shown;

    /// <summary> At once to the top of the open page, without the one before: that one is about somebody who is gone, or is no page any more. </summary>
    public void Jump() => (shown, laidOut, followedAt) = (open, 0, -2);

    /// <summary> True while a tab is drawn that is only still in sight until the next one is there: its page stays as it is. </summary>
    internal static bool Leaving { get; set; }

    private float shift;

    /// <summary> The page about to take this one's place, to lay out unseen in this frame, from "at" or from where the page began; always end it with <see cref="EndNext"/>.
    /// False when nothing changes. </summary>
    public bool BeginNext(out Topic next, Vector2? at = null)
    {
        next = ready;
        if (laidOut == 0 || ready == shown || Ui.AllMoreOpen)
            return false;

        shift = Ui.BeginUnseenPage(at ?? top);
        return true;
    }

    public void EndNext() => Ui.EndUnseenPage(laidOut >= Ui.UnseenFor(known.Contains(ImGui.GetID(Card(open)))), shift);

    // The search that was followed already: after that the user goes where they want.
    private int followed = -1;

    private void Obey(ReadOnlySpan<Topic> mine, ReadOnlySpan<string> homeCards)
    {
        foreach (var topic in mine)
        {
            if (Search.Opens(Card(topic)))
                (Open, followed) = (topic, Search.Asked);
        }

        // Buttons such as Reset everything stand on the first page itself, in no card.
        var home = Search.OpensPage;
        foreach (var card in homeCards)
            home |= Search.Opens(card);
        if (home)
            (Open, followed) = (Topic.Home, Search.Asked);
    }

    /// <summary> Whether this page is to be drawn: the one that shows, and for the checks and the search's list every one, under each other. </summary>
    public bool Shows(Topic topic) => topic == shown || Ui.AllMoreOpen;

    /// <summary> A page begins, as a card: the way back, its name, Back to usual while something on it was changed (then Undo for a few seconds) and its own switch when it has one. Always end it
    /// with <see cref="End"/>; false when it is out of view and draws nothing. "part": which of its parts shows, from 1. "tool" draws a button of its own, this wide, before the switch. </summary>
    public bool Begin(Topic topic, string? name, string? tip, bool changed, Func<Action>? usual, ref bool on, bool hasSwitch, out bool flipped, float rows = 4f, bool back = true,
        int part = 0, float toolWidth = 0f, Action? tool = null, string? usualTip = null)
    {
        flipped = false;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, rows * S));
        if (!Ui.BeginCard(Card(topic), null, Card(topic), part))
            return false;

        var (title, help) = (name ?? Name(topic), tip ?? Tip(topic));
        var right = ImGui.GetContentRegionMax().X;
        if (back)
        {
            if (Ui.IconButton("back", FontAwesomeIcon.ChevronLeft, BackTip))
                Back();
            ImGui.SameLine(0f, 2f * S);
        }

        if (hasSwitch)
            Ui.RowsSeen?.Add((title, null));
        Ui.CardTitle(Icon(topic), title, help);

        var end = right - (hasSwitch ? Ui.SwitchSize.X + 8f * S : 0f);
        if (tool != null)
        {
            ImGui.SameLine(end -= toolWidth);
            tool();
            end -= 6f * S;
        }

        var undoes = undo != null && Environment.TickCount64 < undoUntil;
        if (undoes || changed && usual != null)
        {
            var label = undoes ? UndoLabel : UsualLabel;
            ImGui.SameLine(end - Ui.ButtonWidth(label, FontAwesomeIcon.Undo));
            if (Ui.Button($"{label}###usual", FontAwesomeIcon.Undo, tooltip: undoes ? "Puts back what you had." : usualTip ?? "Everything on this page back to how it comes. You can undo it."))
            {
                if (undoes)
                {
                    undo!();
                    undo = null;
                }
                else
                {
                    (undo, undoUntil) = (usual!(), Environment.TickCount64 + UndoFor);
                }
            }

            UsualAt = ImGui.GetItemRectMax() - new Vector2(40f * S, ImGui.GetFrameHeight() * 0.5f);
        }

        if (hasSwitch)
        {
            ImGui.SameLine(right - Ui.SwitchSize.X);
            flipped = Ui.Switch($"##{title}", ref on);
        }

        Ui.RowLine();
        return true;
    }

    /// <summary> A page without a switch of its own. </summary>
    public bool Begin(Topic topic, string? name, string? tip, bool changed, Func<Action>? usual, float rows = 4f, bool back = true)
    {
        var none = false;
        return Begin(topic, name, tip, changed, usual, ref none, false, out _, rows, back);
    }

    public static void End()
    {
        Ui.EndCard();
        ImGui.PopStyleVar();
    }

    /// <summary> Points at a setting on another page of the same tab, or on another tab: that page opens and the setting is marked. </summary>
    internal static void Point(string label, Topic topic, MainItem tab)
        => Search.PointAt(new SearchEntry(label, string.Empty, tab.ToString(), Card(topic), string.Empty, SearchNeeds.None));
}
