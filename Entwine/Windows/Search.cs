using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Entwine.Windows;

/// <summary> What must be on before a thing the search finds is there at all. </summary>
[Flags]
internal enum SearchNeeds : byte
{
    None = 0,
    Adult = 1,
    Developer = 2,

    /// <summary> There only while adult content is off: the same thing is elsewhere with it on. </summary>
    NoAdult = 4,
}

/// <summary> One thing the search finds: its name, what it does, the tab or page it is on, the card it is in and that card's title. </summary>
internal readonly record struct SearchEntry(string Label, string Hint, string Place, string Card, string Under, SearchNeeds Needs);

/// <summary> A named thing as it was drawn, for the preview that writes the search's list. </summary>
internal readonly record struct SearchSeen(string Label, string Hint, string Place, string Card, bool Title);

/// <summary> The settings' search: what there is to find, and pointing at one of them where it is drawn, with the guide's marker. </summary>
internal static partial class Search
{
    /// <summary> The page About, which is no tab. </summary>
    internal const string About = "About";

    /// <summary> How long the marker stays on what was found. </summary>
    private const long Life = 8000;

    /// <summary> How many frames the page is moved to bring it into view; after that the user scrolls freely. </summary>
    private const int ScrollFrames = 14;

    /// <summary> How many frames folds in its card are opened for it; after that they shut again when clicked. </summary>
    private const int OpenFrames = 40;

    /// <summary> The tab or page being drawn right now; empty outside one. </summary>
    internal static string Place { get; set; } = string.Empty;

    /// <summary> For the preview only: while not null, every named thing that is drawn is written down here. </summary>
    internal static List<SearchSeen>? Seen { get; set; }

    private static string wantPlace = string.Empty;
    private static string wantCard = string.Empty;
    private static string wantLabel = string.Empty;
    private static long wantedAt;
    private static int wantedFrame;
    private static int scrollLeft;

    private static int rowFrame = -1;
    private static Vector2 rowMin;
    private static Vector2 rowMax;

    /// <summary> For the preview's checks: what the marker was last drawn around, and in which frame; Row is false when it was the whole card. </summary>
    internal static (Vector2 Min, Vector2 Max, int Frame, bool Row) Marked { get; private set; } = (default, default, -1, false);

    /// <summary> Points at one of the things found from now on: the window that draws it scrolls to it and the marker goes around it. </summary>
    internal static void PointAt(SearchEntry entry)
    {
        (wantPlace, wantCard, wantLabel) = (entry.Place, entry.Card, entry.Label);
        wantedAt = Environment.TickCount64;
        wantedFrame = ImGui.GetFrameCount();
        scrollLeft = ScrollFrames;
        rowFrame = -1;
    }

    /// <summary> Which search it is that is pointed at, by the frame it began in. </summary>
    internal static int Asked => wantedFrame;

    /// <summary> Stops pointing. </summary>
    internal static void Forget() => (wantPlace, wantCard, wantLabel, scrollLeft) = (string.Empty, string.Empty, string.Empty, 0);

    /// <summary> True while something is pointed at and the tab or page it is on is the one being drawn. </summary>
    private static bool Here
    {
        get
        {
            if (wantPlace.Length == 0 || Place != wantPlace)
                return false;

            if (Environment.TickCount64 - wantedAt <= Life)
                return true;

            Forget();
            return false;
        }
    }

    /// <summary> A named thing was just drawn, as the item drawn last; one in a row of settings counts as wide as its row. </summary>
    internal static void Named(string label, string? hint = null, bool row = false, bool title = false)
    {
        var listed = nextIs;
        nextIs = string.Empty;
        if (Ui.Unseen || Seen == null && wantPlace.Length == 0)
            return;

        if (Place.Length == 0 || label.Length == 0)
            return;

        Seen?.Add(new SearchSeen(label, hint ?? string.Empty, Place, Ui.CardId, title));
        // A tab or page that was looked for is no row: a switch of the same name in one of its cards is not it.
        if (wantLabel != label && wantLabel != listed && (!Theirs.TryGetValue(label, out var mine) || wantLabel != mine) || !Here || (wantCard.Length > 0 ? Ui.CardId != wantCard : Ui.CardId.Length > 0 && !title))
            return;

        var frame = ImGui.GetFrameCount();
        if (rowFrame == frame)
            return;

        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        if (row)
            max.X = MathF.Max(max.X, ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X);
        (rowMin, rowMax, rowFrame) = (min, max, frame);

        // Not in a card, or in a part of the page that scrolls by itself: what is being drawn can be moved from here.
        if ((Ui.CardId.Length == 0 || Ui.InPane) && scrollLeft > 0)
        {
            scrollLeft--;
            ImGui.SetScrollHereY(0.3f);
        }

        var list = ImGui.GetWindowDrawList();
        Mark(min, max, list.GetClipRectMin(), list.GetClipRectMax(), true);
    }

    /// <summary> What a row, a part or a page is called on somebody else, with the name the user's own has: that is the one the search lists. </summary>
    private static readonly Dictionary<string, string> Theirs = new()
    {
        [PartsEditor.TheirMouth] = PartsEditor.MyMouth,
        [PartsEditor.TheirTongue] = PartsEditor.MyTongue,
        [PartsEditor.TheirParts] = TopicPages.Name(Topic.Parts),
        [PartsEditor.ReactionsName] = TopicPages.Name(Topic.Reactions),
        [PartsEditor.ItselfTile] = PartsEditor.SelfTile,
        [PartsEditor.AddException] = PartsEditor.AddNever,
        [PartsEditor.TheirPlaces] = TopicPages.Name(Topic.TouchPlaces),
    };

    // The name the search lists the next named thing by, when it has somebody's name in it.
    private static string nextIs = string.Empty;

    /// <summary> The next row may have somebody else's name in it: the search lists it by this one, which the user's own has. </summary>
    internal static void NextIs(string label) => nextIs = label;

    /// <summary> True when the card about to be drawn is the one looked for and the page still has to be brought to it. </summary>
    internal static bool ScrollsTo(string card)
    {
        if (Ui.Unseen || scrollLeft <= 0 || wantCard != card || !Here || ImGui.GetFrameCount() - rowFrame <= 1)
            return false;

        scrollLeft--;
        return true;
    }

    /// <summary> True in the first frames after a thing of this name was looked for on the page being drawn: what hides it opens. </summary>
    internal static bool Wants(string label) => label.Length > 0 && wantLabel == label && Here && ImGui.GetFrameCount() - wantedFrame <= OpenFrames;

    /// <summary> True when folds have to open for what is looked for: in this card, or in the one being drawn. </summary>
    internal static bool Opens(string? card = null)
        => wantCard.Length > 0 && (card ?? Ui.CardId) == wantCard && Here && ImGui.GetFrameCount() - wantedFrame <= OpenFrames;

    /// <summary> True in the first frames after something that is in no card was looked for on the page being drawn: the page that has it opens. </summary>
    internal static bool OpensPage => wantPlace.Length > 0 && wantCard.Length == 0 && Here && ImGui.GetFrameCount() - wantedFrame <= OpenFrames;

    /// <summary> A card is done and the page is being drawn again: bring the row found in it into view, or mark the card when its row is not there. </summary>
    internal static void CardDone(string card, bool drawn, Vector2 min, Vector2 max)
    {
        if (Ui.Unseen || wantCard != card || !Here)
            return;

        var list = ImGui.GetWindowDrawList();
        var (seenMin, seenMax) = (list.GetClipRectMin(), list.GetClipRectMax());
        if (rowFrame != ImGui.GetFrameCount())
        {
            if (drawn)
                Mark(min, max, seenMin, seenMax, false);
            return;
        }

        if (scrollLeft <= 0)
            return;

        scrollLeft--;
        var edge = 24f * Theme.Scale;
        if (rowMin.Y < seenMin.Y + edge || rowMax.Y > seenMax.Y - edge)
            ImGui.SetScrollY(MathF.Max(0f, ImGui.GetScrollY() + (rowMin.Y + rowMax.Y - seenMin.Y - seenMax.Y) * 0.5f));
    }

    /// <summary> A part of the page that scrolls by itself is done: marked as a whole when what is looked for is in it, but not there now. </summary>
    internal static void PaneDone(string pane, Vector2 min, Vector2 max)
    {
        if (Ui.Unseen || wantCard != pane || !Here || rowFrame == ImGui.GetFrameCount())
            return;

        var list = ImGui.GetWindowDrawList();
        Mark(min, max, list.GetClipRectMin(), list.GetClipRectMax(), false);
    }

    /// <summary> The guide's marker around a place, as much of it as can be seen. </summary>
    private static void Mark(Vector2 min, Vector2 max, Vector2 seenMin, Vector2 seenMax, bool row)
    {
        var from = Vector2.Max(min, seenMin);
        var to = Vector2.Min(max, seenMax);
        if (to.X - from.X < 4f || to.Y - from.Y < 4f)
            return;

        Marked = (from, to, ImGui.GetFrameCount(), row);
        GuideWindow.Outline(from, to, Environment.TickCount64);
    }

    /// <summary> Words people say for a setting that are not in its name or in what it does. Where a tab has the name twice, the place is its card. </summary>
    internal static readonly Dictionary<(string Place, string Label), string> Said = new()
    {
        [("Animations", "Keep playing")] = "walking walk move goes on",
        [("Animations", "Real steps")] = "carry walking legs glide",
        [("Animations", "Sounds")] = "animation music mute steps",
        [("Animations", "Effects")] = "animation lights smoke vfx props",
        [("Animations", "Real bodies")] = "pictures previews bones skeleton",
        [("Animations", "Shot drifts")] = "camera slowly video",
        [("Animations", "Hide windows")] = "ui hud interface hotbars camera screenshot",
        [("Animations", "Keep chat")] = "chatbox log camera ui",
        [("Body", "Bulge")] = "too big small belly throat",
        [("Body", "Stays while full")] = "belly round filled loads inflation after open gape bead drop creampie",
        [("Body", "Opens up")] = "gape stretch tight loose",
        [("Body", "How wide")] = "gape stretch tight loose too",
        [("Body", "Butt")] = "ass bounce physics more less jiggle",
        [("Body", "Thighs")] = "legs bounce physics more less jiggle",
        [("Body", "Belly")] = "bounce physics more less jiggle",
        [("Body", "Chest")] = "boobs breasts bounce physics more less jiggle",
        [("Body", "When moving")] = "bounce physics jiggle",
        [("Body", "On thrusts")] = "bounce ass jiggle",
        [("Body", "Clothes")] = "undress strip naked nude take off outfit glamour glamourer",
        [("Body", "Top")] = "undress strip naked shirt chest glamour outfit",
        [("Body", "Bottom")] = "undress strip naked pants trousers skirt legs glamour outfit",
        [("Body", "Get dressed")] = "undress naked back on outfit",
        [("Body", "Who may pull")] = "undress strip consent permission",
        [("Body", "Animation speed")] = "emotes too fast slow faster slower",
        [("Body", "Trembles")] = "shake shiver",
        [("Body", "Keep penis size")] = "big small length animation shrink",
        [("Body", "At the climax")] = "face orgasm no",
        [("Body", "Back up")] = "copy paste code share export",
        [("Body", "It goes into others")] = "strap-on strapon tail toy dildo mod",
        [("Intimate", "Vagina")] = "pussy squirt",
        [("Touch", "Keep mouse on")] = "pet click without key alt",
        [("Touch", "Holds stay")] = "keep hand place pin",
        [("Touch", "Hugs")] = "hug cuddle arms embrace",
        [("Touch", "From behind")] = "hug cuddle spoon",
        [("Touch", "Side by side")] = "hug cuddle arm",
        [("Touch", "Rest a hand")] = "reach touch by itself automatic",
        [("Touch", "Keeps going")] = "stroke automatic handjob",
        [("Touch", "Slap")] = "spank hit",
        [("Touch", "Nobody may touch my")] = "block forbid consent private permission",
        [("Touch", "Move a place")] = "hand wrong offset adjust clips",
        [("Intimate", "Lead-up to climax")] = "longer shorter build-up faster slower sooner later time",
        [("Intimate", "Climax by itself")] = "automatic timer auto",
        [("Intimate", "My climax")] = "bigger smaller orgasm stronger",
        [("Intimate", "Drips out")] = "slower faster leak",
        [("Intimate", "Stays")] = "longer shorter time",
        [("Intimate", "Clean up")] = "remove wash gone",
        [("Intimate", "Plap sounds")] = "no noise quiet loud slap",
        [("Intimate", "Slides")] = "no noise quiet loud wet",
        [("Intimate", "Mouth sounds")] = "no noise quiet loud",
        [("Intimate", "Climax sounds")] = "no noise quiet loud",
        [("Intimate", "Moans")] = "own files my voice noise moaning",
        [("Intimate", "Voice")] = "moans girl woman man male female sound type pick high deep own pack import add folder profile",
        [("Intimate", "Voice of")] = "moans companion whose",
        [("Intimate", "How much")] = "moans more less often profile",
        [("Intimate", "How intense")] = "moans louder softer wilder quieter profile",
        [("Intimate", "Goes by")] = "moans mood vibe speed pace profile",
        [("Intimate", "Silent")] = "no moans mute voice",
        [("Intimate", "Hear it")] = "test try listen play preview",
        [("Intimate", "Volume")] = "quiet loud louder",
        [("Intimate", "The menu")] = "new menu old full compact strip",
        [("intimate-menu", "Full")] = "old menu back",
        [("Intimate", "Moodles and effects")] = "moodle buff debuff status icon vfx mod custom climax automatic by itself",
        [("moments", "In the vagina")] = "pussy",
        [("moments", "In the anus")] = "ass butt",
        [("moments", "In the mouth")] = "oral blowjob",
        [("moments", "Full")] = "creampie filled holds",
        [("Intimate", "Compact")] = "old menu small slim strip",
        [("Dialogs", "Look")] = "speech bubble talk box style shout npc cutscene",
        [("Dialogs", "How long")] = "time duration speed",
        [("Dialogs", "Size on screen")] = "scale bigger smaller",
        [("Keys", "A moodle")] = "moodles status effect buff icon hotkey keybind",
        [("Keys", "An effect from a mod")] = "vfx status animation custom hotkey keybind",
        [("Pairs", "Pairing on or off")] = "turn switch start stop",
        [("Pairs", "Your pairs")] = "remove unpair delete bin list friends",
        [("Pairs", "How you pair")] = "more ways stage with whom",
        [("Pairs", "By asking")] = "by hand request friend",
        [("Pairs", "Synced people too")] = "auto-ask auto-pair",
        [("Pairs", "Anyone near too")] = "everyone strangers venue",
        [("Pairs", "18+ with people I just met")] = "adult content everyone strangers",
        [("Pairs", "Others may ask me")] = "accept pair requests",
        [("Pairs", "Others can find me")] = "findable nearby",
        [("Pairs", "Everyone else")] = "what they may do default new pairs",
        [("Pairs", "Kept away")] = "block blocked ignore ban unblock removed let back",
        [("Pairs", "What others can see")] = "privacy shared mailbox online",
        [("Pairs", "Use another server")] = "mailbox address",
    };

    private static readonly char[] Spaces = [' ', '\t', ','];

    /// <summary> What a text finds, best first: every word of it must be in the name, in what it does, or in where it is. </summary>
    /// Returns how many fit in all; the list holds the best of them, <paramref name="most"/> at the most.
    internal static int Find(string text, bool adult, bool developer, List<SearchEntry> into, int most = 60)
    {
        into.Clear();
        var words = text.Split(Spaces, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return 0;

        var scored = new List<(int Score, int Order, SearchEntry Entry)>();
        var order = 0;
        void Try(SearchEntry entry)
        {
            order++;
            if (!Shown(entry, adult, developer))
                return;

            var place = PlaceLabel(entry.Place);
            var sum = 0;
            foreach (var word in words)
            {
                var score = Score(entry.Label, word, 0);
                if (score < 0)
                    score = Score(entry.Under, word, 6);
                if (score < 0)
                    score = Score(place, word, 6);
                if (score < 0 && (Said.TryGetValue((entry.Card, entry.Label), out var said) || Said.TryGetValue((entry.Place, entry.Label), out said)))
                    score = Score(said, word, 8);
                if (score < 0 && entry.Hint.Contains(word, StringComparison.OrdinalIgnoreCase))
                    score = 10;
                if (score < 0)
                    return;

                sum += score;
            }

            scored.Add((sum, order, entry));
        }

        foreach (var (item, label, lead, _) in MainMenu.All)
            Try(new SearchEntry(label, lead, item.ToString(), string.Empty, string.Empty, SearchNeeds.None));
        Try(new SearchEntry(About, "The version, what is new, the plugins Entwine works with, and every chat command.", About, string.Empty, string.Empty, SearchNeeds.None));
        foreach (var entry in All)
        {
            // A card named like its tab would be there twice, once as the tab itself.
            if (entry.Under.Length == 0 && entry.Label == PlaceLabel(entry.Place))
                continue;
            Try(entry);
        }

        scored.Sort(static (a, b) => a.Score != b.Score ? a.Score.CompareTo(b.Score) : a.Order.CompareTo(b.Order));
        for (var i = 0; i < scored.Count && i < most; i++)
            into.Add(scored[i].Entry);
        return scored.Count;
    }

    /// <summary> Whether a thing is there at all with what is switched on. </summary>
    internal static bool Shown(SearchEntry entry, bool adult, bool developer)
    {
        if (!adult && (entry.Needs.HasFlag(SearchNeeds.Adult) || (ItemOf(entry.Place) is { } item && MainMenu.NeedsAdult(item))))
            return false;

        if (adult && entry.Needs.HasFlag(SearchNeeds.NoAdult))
            return false;

        return developer || !entry.Needs.HasFlag(SearchNeeds.Developer);
    }

    /// <summary> How well a word fits a text: at its start, at the start of one of its words, or somewhere in it; below zero when not at all. </summary>
    private static int Score(string text, string word, int worse)
    {
        var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
            return -1;

        if (at == 0)
            return worse + (text.Length == word.Length ? 0 : 1);

        while (at > 0 && char.IsLetterOrDigit(text[at - 1]))
        {
            at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
                return worse + 3;
        }

        return worse + 2;
    }

    /// <summary> The tab or page a place is, or null for About. </summary>
    internal static MainItem? ItemOf(string place) => Enum.TryParse<MainItem>(place, out var item) ? item : null;

    /// <summary> A place by the name the user sees. </summary>
    internal static string PlaceLabel(string place) => ItemOf(place) is { } item ? MainMenu.Label(item) : About;
}
