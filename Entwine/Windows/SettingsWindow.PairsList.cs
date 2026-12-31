using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> The names at the left of the Pairs page. Everybody stands there once, however they were paired, and keeps their place for as long as the page is open. </summary>
internal sealed partial class SettingsWindow
{
    private enum NameKind
    {
        Pair,

        /// <summary> Paired through Anyone near, until the two part. </summary>
        Met,

        /// <summary> Not paired: they only let others near them find them. </summary>
        Found,
    }

    /// <summary> One of the names, with what is known of them right now. </summary>
    private sealed class PairsName
    {
        public string Identity = string.Empty, Name = string.Empty, World = string.Empty;
        public NameKind Kind;
        public PairLink? Link;

        /// <summary> "Here": near the user. "Grown": just met, and both have 18+ on. "Takes": they can be asked. "Placed": in one of the two parts of the list, in the lower one with "Away". </summary>
        public bool Here, Grown, Takes = true, Placed, Away;

        public int Frame = -1;
    }

    private readonly Dictionary<string, PairsName> names = new(StringComparer.Ordinal);
    private readonly List<PairsName> namesHere = [], namesAway = [], namesGone = [];
    private bool namesStale = true, listHovered;

    /// <summary> What the list was put in order for; and until when it still is by itself, as after a switch it takes a moment to see who is near. </summary>
    private (PairStage Stage, string As) namesFor = (PairStage.Off, "?");
    private long namesSettle;

    /// <summary> How many are here without a place under Here. </summary>
    private int namesLate;

    /// <summary> Who the card shows while nobody is picked by hand. </summary>
    private string byItself = string.Empty;

    /// <summary> The player targeted in the game, whoever that is; and the same one as long as their own card in the list does not say all there is, so Add a friend has them. </summary>
    private Seen? targeted, clicked;

    /// <summary> The character who was played when the list was drawn last. </summary>
    private string playedAs = string.Empty;

    /// <summary> Said while nobody new is near who could be met or found; empty while there is somebody, or where that is not looked for. </summary>
    private string nobodyNew = string.Empty;

    /// <summary> Whether others may find the user, as it was in the frame before, and from when on it is known who can be found. </summary>
    private bool findsWas;
    private long findsFrom;

    private string pairsFind = string.Empty;
    private bool findOpen, findFocus, findWasActive;

    /// <summary> With so many pairs a name can be looked for. </summary>
    private const int FindFrom = 9;

    /// <summary> For the offline checks: the names of the list as drawn last, and with each their own choices and where the row is. </summary>
    internal static readonly List<string> PairRowsSeen = [];

    internal static readonly List<(string Name, string Line, Vector2 At, Vector2 PauseAt)> PairLinesSeen = [];

    /// <summary> For the offline checks: how things stand with each pair of the list, in a word. </summary>
    internal static readonly List<string> PairPillsSeen = [];

    private static readonly Comparison<PairsName> ByPlace = static (a, b) =>
        a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Grown != b.Grown ? (a.Grown ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);

    private static readonly Comparison<PairsName> ByName = static (a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);

    /// <summary> A pair that Synced people too made, while a lower step is picked: they wait. </summary>
    private bool Waits(PairLink link) => link.Auto && !Config.AutoPair;

    /// <summary> Whether a pair is near the user, one that is paused too. </summary>
    private static bool IsNear(PairService pairing, PairLink link)
    {
        if (pairing.Identity.Length == 0 || !link.IsFor(pairing.Identity))
            return false;
        if (pairing.IsHere(link))
            return true;
        foreach (var rule in pairing.PausedHere)
        {
            if (rule.Identity == link.Identity)
                return true;
        }

        return false;
    }

    private PairsName NameFor(string identity)
    {
        if (!names.TryGetValue(identity, out var row))
            names[identity] = row = new PairsName { Identity = identity };
        return row;
    }

    /// <summary> Everybody as they are now; the order stays, unless it is due. </summary>
    private void RefreshNames(PairService pairing, long now)
    {
        var (frame, me, stage) = (ImGui.GetFrameCount(), pairing.Identity, Config.Stage);
        var on = stage != PairStage.Off;
        if (namesFor != (stage, me))
            (namesSettle, namesFor, namesStale) = (namesFor.As == "?" ? 0 : now + 5000, (stage, me), true);

        foreach (var link in Config.Links ?? [])
        {
            // One that the other side ended, and who is met through Anyone near now, stands there as just met.
            if (stage == PairStage.Everyone && pairing.IsLight(link.Identity) && pairing.SeenHere(link.Identity) != null)
                continue;

            // Paired with on two of the user's characters: they stand there as for the one played now.
            var row = NameFor(link.Identity);
            if (row.Frame == frame && (!link.IsFor(me) || row.Link?.IsFor(me) == true))
                continue;
            (row.Kind, row.Link, row.Name, row.World, row.Grown, row.Takes, row.Frame) = (NameKind.Pair, link, link.Name.Length > 0 ? link.Name : link.Identity, link.World, false, true, frame);
            row.Here = on && IsNear(pairing, link);
        }

        // Another character logged in: whoever is picked is picked as theirs, where that one is paired with them too.
        if (me.Length > 0 && me != playedAs)
        {
            if (playedAs.Length > 0 && pairPicked is { } picked && names.GetValueOrDefault(picked.Identity)?.Link is { } theirs && theirs.IsFor(me))
                pairPicked = (theirs.Mine, picked.Identity);
            playedAs = me;
        }

        var someNew = false;
        if (stage == PairStage.Everyone && pairing.Running)
        {
            foreach (var (link, grown) in pairing.LightsHere)
            {
                if (pairing.IsKeptAway(link.Identity))
                    continue;
                var row = NameFor(link.Identity);
                (row.Kind, row.Link, row.Name, row.World, row.Here, row.Grown, row.Takes, row.Frame) = (NameKind.Met, null, link.Name, link.World, true, grown && Config.AdultContent, true, frame);
                someNew = true;
            }
        }

        if (on && Config.Findable && pairing.Running)
        {
            foreach (var found in pairing.Found)
            {
                if (names.TryGetValue(found.Identity, out var known) && known.Frame == frame || pairing.IsKeptAway(found.Identity) || pairing.IsPaused(found.Identity))
                    continue;
                var row = NameFor(found.Identity);
                (row.Kind, row.Link, row.Name, row.World, row.Here, row.Grown, row.Takes, row.Frame) = (NameKind.Found, null, found.Name, found.WorldName, true, false, found.TakesRequests, frame);
                someNew = true;
            }
        }

        // Somebody just met who left stays there in grey. Whoever is no pair any more, or was sent away, does not.
        namesGone.Clear();
        foreach (var row in names.Values)
        {
            if (row.Frame == frame)
                continue;
            row.Here = false;
            if (!on || !row.Placed || row.Kind == NameKind.Pair || pairing.IsKeptAway(row.Identity))
                namesGone.Add(row);
        }

        if (namesStale || now < namesSettle && !listHovered)
            PutInOrder(on);
        foreach (var row in namesGone)
            Drop(row);
        PlaceNew(on);

        namesLate = 0;
        foreach (var row in names.Values)
            namesLate += on && row.Here && (!row.Placed || row.Away) && !(row.Link is { } link && Waits(link)) ? 1 : 0;

        var looks = on && pairing.Running && me.Length > 0;
        if (findsWas != Config.Findable)
            (findsWas, findsFrom) = (Config.Findable, now + 5000);
        if (!listHovered)
            nobodyNew = looks && !someNew ? NobodyNew(pairing, stage, now) : string.Empty;

        // Somebody met or found who is there says all on their own card, and so does a pair of the character played. Anybody else who is clicked in the game is on Add a friend.
        var asked = pairing.Session is { Stage: not PairingStage.Failed } session ? session.Theirs : string.Empty;
        targeted = looks ? pairing.Target() : null;
        var before = clicked?.Identity;
        clicked = targeted is { } target && target.Identity != me && target.Identity != asked
            && !(names.GetValueOrDefault(target.Identity) is { Placed: true } there && (there.Link is { } pair ? pair.IsFor(me) && !Waits(pair) : there.Here)) ? targeted : null;

        // The one on Add a friend was met and has a place now: the card stays with them.
        if (clicked == null && before != null && targeted?.Identity == before && names.GetValueOrDefault(before) is { Placed: true })
            byItself = before;
    }

    /// <summary> What is said of nobody new being near: only where that is looked for, and once it is known. </summary>
    private string NobodyNew(PairService pairing, PairStage stage, long now)
    {
        var (anyone, words) = (stage == PairStage.Everyone, string.Empty);
        if (anyone && pairing.EveryoneOn && !pairing.EveryoneTaken)
            words = "Nobody new near you is on Anyone near.";
        else if (!anyone && Config.Findable && now >= findsFrom)
            words = "Nobody new near you lets others find them.";
        return words.Length > 0 && now >= namesSettle && pairing.State == MailboxState.Reachable ? words : string.Empty;
    }

    private void Drop(PairsName row)
    {
        names.Remove(row.Identity);
        (row.Away ? namesAway : namesHere).Remove(row);
    }

    /// <summary> Puts the whole list in order: who is near, the pairs first, and then everybody else from A to Z. </summary>
    private void PutInOrder(bool on)
    {
        namesStale = false;
        namesHere.Clear();
        namesAway.Clear();
        foreach (var row in names.Values)
        {
            if (row.Kind != NameKind.Pair && !row.Here)
            {
                if (!namesGone.Contains(row))
                    namesGone.Add(row);
                continue;
            }

            (row.Placed, row.Away) = (true, !on || !row.Here || row.Link is { } link && Waits(link));
            (row.Away ? namesAway : namesHere).Add(row);
        }

        namesHere.Sort(ByPlace);
        namesAway.Sort(ByName);
    }

    /// <summary> A new pair gets a place at once: after the pairs who are here, or by its name. Anybody else waits for the list to be put in order, unless nobody under Here is near any more. </summary>
    private void PlaceNew(bool on)
    {
        var alone = on && !listHovered;
        foreach (var row in namesHere)
            alone &= !row.Here;
        foreach (var row in names.Values)
        {
            if (row.Placed || listHovered || row.Kind != NameKind.Pair && !(alone && row.Here))
                continue;
            (row.Placed, row.Away) = (true, !on || !row.Here);
            var at = 0;
            if (!row.Away)
            {
                while (at < namesHere.Count && (row.Kind == NameKind.Pair ? namesHere[at].Kind == NameKind.Pair : ByPlace(namesHere[at], row) < 0))
                    at++;
                namesHere.Insert(at, row);
                continue;
            }

            while (at < namesAway.Count && ByName(namesAway[at], row) < 0)
                at++;
            namesAway.Insert(at, row);
        }
    }

    /// <summary> Who the page shows by itself: the first one who is here, or else the first of all. </summary>
    private PairsName? ByItself()
    {
        if (names.TryGetValue(byItself, out var kept) && kept.Placed)
            return kept;
        PairsName? first = null;
        foreach (var row in namesHere)
        {
            if (row.Here)
            {
                first = row;
                break;
            }
        }

        first ??= namesHere.Count > 0 ? namesHere[0] : namesAway.Count > 0 ? namesAway[0] : null;
        byItself = first?.Identity ?? string.Empty;
        return first;
    }

    private bool Matches(PairsName row)
    {
        var find = pairsFind.AsSpan().Trim();
        return find.Length == 0 || row.Name.AsSpan().Contains(find, StringComparison.OrdinalIgnoreCase) || row.World.AsSpan().Contains(find, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly string?[] Numbers = new string?[128];

    private static string Number(int count) => count <= 0 ? string.Empty : count < Numbers.Length ? Numbers[count] ??= count.ToString() : count.ToString();

    private static string FirstOf(Phrases says, string name) => says.Get(0, name, string.Empty, static (a, _) => ToolsView.FirstName(a));

    private const float NameHigh = 27f;

    /// <summary> Where the sign before a name has its middle, before scaling: level with the small letters. </summary>
    private static readonly Vector2 SignAt = new(10.5f, NameHigh * 0.5f + 0.7f);

    private void DrawNames(PairService pairing, Vector2 size, bool narrow, in CardShown shows)
    {
        PairRowsSeen.Clear();
        PairLinesSeen.Clear();
        PairPillsSeen.Clear();
        const string yours = "Your pairs";
        if (!Ui.BeginPane(ListCard, size, mark: "pairs-list"))
        {
            Ui.EndPane();
            return;
        }

        // Always with room for the scroll bar, so no name moves when it comes.
        var wide = size.X - 10f * S;
        var on = Config.PairingEnabled;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        PutTopRows(pairing.Session, shows);
        DrawTopRows(pairing, wide, shows);

        var (here, away) = (0, 0);
        foreach (var row in namesHere)
            here += row.Here && Matches(row) ? 1 : 0;
        foreach (var row in namesAway)
            away += Matches(row) ? 1 : 0;

        if (on)
        {
            DrawNamesHead("Here", here, wide, narrow, late: true);
            var met = default(Vector2);
            foreach (var row in namesHere)
            {
                if (!Matches(row))
                    continue;
                if (row.Kind == NameKind.Met && met == default)
                    met = ImGui.GetCursorScreenPos();
                DrawName(pairing, row, "Here", wide, narrow, shows);
                if (row.Kind == NameKind.Met)
                    GuideMarks.Rect("pairs-everyone", met, new Vector2(met.X + wide, ImGui.GetCursorScreenPos().Y));
            }

            // With nobody at all it stands there. Else it is under the mouse on the title.
            if (namesHere.Count == 0 && nobodyNew.Length > 0)
            {
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 7f * S);
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wide - 12f * S);
                ImGui.TextColored(Theme.Faint, nobodyNew);
                ImGui.PopTextWrapPos();
                ImGui.Dummy(new Vector2(0f, 4f * S));
            }

            DrawAddRow(wide, shows);
        }

        DrawNamesHead(on ? "Away" : yours, away, wide, narrow, late: false);
        if (findOpen)
            DrawFind(wide, narrow);
        foreach (var row in namesAway)
        {
            if (Matches(row))
                DrawName(pairing, row, on ? "Away" : yours, wide, narrow, shows);
        }

        if (here + away == 0 && pairsFind.Length > 0)
        {
            ImGui.Dummy(new Vector2(0f, 4f * S));
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 7f * S);
            ImGui.TextColored(Theme.Faint, "Nobody found.");
        }

        ImGui.Dummy(new Vector2(0f, 4f * S));
        ImGui.PopStyleVar();
        listHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        Ui.EndPane();
    }

    /// <summary> The rows at the top of the list, by whom they are of; the user's own request goes by <see cref="Own"/>. </summary>
    private readonly List<string> topRows = [];

    private const string Own = "";

    /// <summary> How high one of them is, with the room over it, before scaling. </summary>
    private const float TopRowHigh = NameHigh + 2f;

    /// <summary> Which rows stand at the top; returns how many. While the mouse is on the list they stay as they are, so no name moves away under it. </summary>
    private int PutTopRows(PairingSession? session, in CardShown shows)
    {
        if (listHovered)
            return topRows.Count;
        topRows.Clear();
        foreach (var request in requestsNow)
            topRows.Add(request.Identity);
        if (session != null && HasRow(session, shows))
            topRows.Add(Own);
        return topRows.Count;
    }

    /// <summary> One that did not work has a row for as long as the card does not say it. </summary>
    private static bool HasRow(PairingSession session, in CardShown shows) => session.Stage != PairingStage.Failed || !session.Auto && shows.Moment != MomentKind.Failed;

    private void DrawTopRows(PairService pairing, float wide, in CardShown shows)
    {
        foreach (var who in topRows)
        {
            PairRequest? asks = null;
            foreach (var request in requestsNow)
                asks = request.Identity == who ? request : asks;
            if (asks != null)
                DrawAskRow(pairing, asks, wide, shows);
            else if (who == Own && pairing.Session is { } session && HasRow(session, shows))
                DrawSessionRow(session, wide, shows);
            else
                ImGui.Dummy(new Vector2(wide, TopRowHigh * S));
        }
    }

    /// <summary> What is behind each of the names, for the search. </summary>
    private static void NameWhatPairsHave()
    {
        Search.Named("Your pairs", "Who is near and who is away. Click a name for what they may do.", title: true);
        Search.Named("Pause", PairPicks.PauseHelp);
    }

    /// <summary> The title of a part of the list with how many stand there; at its right what puts the list in order again, or what looks for a name. </summary>
    private void DrawNamesHead(string title, int count, float wide, bool narrow, bool late)
    {
        const float larger = 1.12f;
        ImGui.Dummy(new Vector2(wide, 6f * S));
        var (min, high) = (ImGui.GetCursorScreenPos(), 22f * S);
        ImGui.Dummy(new Vector2(wide, high));
        if (!late)
            NameWhatPairsHave();
        if (late && nobodyNew.Length > 0 && namesHere.Count > 0 && ImGui.IsItemHovered())
            Ui.Tooltip(nobodyNew);
        var next = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var size = ImGui.CalcTextSize(title) * larger;
        list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * larger, new Vector2(MathF.Round(min.X + 6f * S), MathF.Round(min.Y + (high - size.Y) * 0.5f)), Theme.U32(Theme.Text), title);
        list.AddText(new Vector2(MathF.Round(min.X + 15f * S + size.X), MathF.Round(min.Y + (high - ImGui.GetTextLineHeight()) * 0.5f)), Theme.U32(Theme.Faint), Number(count));

        if (late && namesLate > 0)
        {
            var label = narrow ? pairsSays.Get(1, Number(namesLate), string.Empty, static (a, _) => $"+{a}") : pairsSays.Get(2, Number(namesLate), string.Empty, static (a, _) => $"Show {a} more");
            var pill = new Vector2(ImGui.CalcTextSize(label).X + 18f * S, 21f * S);
            var at = new Vector2(min.X + wide - pill.X - 2f * S, min.Y + (high - pill.Y) * 0.5f);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton("##more", pill))
                namesStale = true;
            var over = ImGui.IsItemHovered();
            Note("more");
            list.AddRectFilled(at, at + pill, Theme.U32(Theme.Blue, over ? 0.24f : 0.14f), pill.Y * 0.5f);
            list.AddRect(at, at + pill, Theme.U32(Theme.Blue, 0.4f), pill.Y * 0.5f, ImDrawFlags.None, S);
            list.AddText(new Vector2(MathF.Round(at.X + 9f * S), MathF.Round(at.Y + (pill.Y - ImGui.GetTextLineHeight()) * 0.5f)), Theme.U32(Theme.Blue), label);
            if (over)
                Ui.Tooltip("Somebody came near since you opened this page. Puts the list in order again.");
        }
        else if (!late && !findOpen && (Config.Links?.Count ?? 0) >= FindFrom)
        {
            var side = 22f * S;
            var at = new Vector2(min.X + wide - side - 4f * S, min.Y);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton("##find", new Vector2(side, side)))
                (findOpen, findFocus, findWasActive) = (true, true, false);
            var over = ImGui.IsItemHovered();
            Note("find");
            if (over)
                list.AddRectFilled(at, at + new Vector2(side, side), Theme.U32(Theme.Raised), 6f * S);
            Ui.IconAt(list, FontAwesomeIcon.Search, at + new Vector2(side, side) * 0.5f, Theme.U32(over ? Theme.Text : Theme.Muted), 0.8f);
            if (over)
                Ui.Tooltip("Find a name or world");
        }

        ImGui.SetCursorScreenPos(next);
        ImGui.Dummy(new Vector2(wide, 3f * S));
    }

    /// <summary> The box that looks for a name or a world. Left empty it folds away. </summary>
    private void DrawFind(float wide, bool narrow)
    {
        var (min, high) = (ImGui.GetCursorScreenPos(), 24f * S);
        wide -= 2f * S;
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + new Vector2(wide, high), Theme.U32(Theme.Raised), 6f * S);
        Ui.IconAt(list, FontAwesomeIcon.Search, min + new Vector2(13f * S, high * 0.5f), Theme.U32(Theme.Faint), 0.7f);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(4f, 3.5f) * S);
        ImGui.SetCursorScreenPos(min + new Vector2(20f * S, 0f));
        ImGui.SetNextItemWidth(wide - 22f * S);
        if (findFocus)
            ImGui.SetKeyboardFocusHere();
        findFocus = false;
        ImGui.InputTextWithHint("##name", narrow ? "Find a name" : "Find a name or world", ref pairsFind, 32);
        var active = ImGui.IsItemActive();
        findWasActive |= active;
        if (findWasActive && !active && !ImGui.IsMouseDown(ImGuiMouseButton.Left) && pairsFind.AsSpan().Trim().Length == 0)
            (findOpen, pairsFind) = (false, string.Empty);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(3);
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(wide, high + 4f * S));
    }

    /// <summary> One line of the list, lit while the card shows it. True when it was clicked. </summary>
    private static bool NameRow(string id, float wide, bool on, out Vector2 min, out bool over)
    {
        min = ImGui.GetCursorScreenPos();
        var size = new Vector2(wide, NameHigh * S);
        var pressed = ImGui.InvisibleButton(id, size);
        over = ImGui.IsItemHovered();
        var list = ImGui.GetWindowDrawList();
        if (over)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (on)
        {
            list.AddRectFilled(min, min + size, Theme.U32(Theme.RaisedHover), 7f * S);
            var (pink, blue) = (Theme.U32(Theme.Pink), Theme.U32(Theme.Blue));
            list.AddRectFilledMultiColor(min + new Vector2(0f, 6f * S), min + new Vector2(2.5f * S, size.Y - 6f * S), pink, pink, blue, blue);
        }
        else if (over)
        {
            list.AddRectFilled(min, min + size, Theme.U32(Theme.Raised, 0.75f), 7f * S);
        }

        return pressed;
    }

    /// <summary> The words of a line, cut where a sign at its right needs the room; true when not all of them fit. </summary>
    private static bool NameWords(Vector2 min, float wide, string words, Vector4 ink, float keep)
    {
        var shown = Ui.Fit(words, wide - (23f + 6f) * S - keep);
        ImGui.GetWindowDrawList().AddText(new Vector2(MathF.Round(min.X + 23f * S), MathF.Round(min.Y + (NameHigh * S - ImGui.GetTextLineHeight()) * 0.5f)), Theme.U32(ink), shown);
        return !ReferenceEquals(shown, words);
    }

    private void DrawAskRow(PairService pairing, PairRequest request, float wide, in CardShown shows)
    {
        // The user goes first with half of the synced people: then it is they who are asked whether to ask.
        var first = request.Auto && AutoPairs.Asks(pairing.Identity, request.Identity);
        var words = first ? pairsSays.Get(3, request.Name, string.Empty, static (a, _) => $"Ask {ToolsView.FirstName(a)}?") : pairsSays.Get(4, request.Name, string.Empty, static (a, _) => $"{ToolsView.FirstName(a)} asks");
        var which = new Moment(MomentKind.Asks, request.Identity);
        ImGui.Dummy(new Vector2(wide, 2f * S));
        ImGui.PushID(request.Identity);
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();

        // The one on the card is fuller and has a rim. The others glow slowly, as they wait for a look.
        var shown = shows.Moment == MomentKind.Asks && shows.Identity == request.Identity;
        var glow = 0.5f + 0.5f * MathF.Sin(Environment.TickCount64 % 1600 / 1600f * MathF.Tau);
        list.AddRectFilled(min, min + new Vector2(wide, NameHigh * S), Theme.U32(Theme.Pink, shown ? 0.45f : 0.12f + 0.14f * glow), 7f * S);
        if (shown)
            list.AddRect(min, min + new Vector2(wide, NameHigh * S), Theme.U32(Theme.Pink, 0.8f), 7f * S, ImDrawFlags.None, S);
        if (NameRow("##asks", wide, false, out min, out var over))
            ShowMoment(which);
        if (shown)
            list.AddRectFilledMultiColor(min + new Vector2(0f, 6f * S), min + new Vector2(2.5f, NameHigh - 6f) * S, Theme.U32(Theme.Text), Theme.U32(Theme.Text), Theme.U32(Theme.Pink), Theme.U32(Theme.Pink));
        list.AddCircleFilled(min + SignAt * S, 3.5f * S, Theme.U32(Theme.Text), 16);
        NameWords(min, wide, words, Theme.Text, 0f);
        if (over)
            Ui.Tooltip(request.Name, request.WorldName, string.Empty);
        PairsNow?.Rows.Add((request.Name, "Asks", true, words, ItemMiddle()));
        ImGui.PopID();
    }

    /// <summary> The user's own request while it waits, and one that did not work for as long as the card does not say it. </summary>
    private void DrawSessionRow(PairingSession session, float wide, in CardShown shows)
    {
        var failed = session.Stage == PairingStage.Failed;
        var kind = failed ? MomentKind.Failed : MomentKind.Running;
        var on = shows.Moment == kind;
        var words = failed ? pairsSays.Get(5, session.TheirName, string.Empty, static (a, _) => $"{ToolsView.FirstName(a)}: did not work")
            : !Asking(session) ? pairsSays.Get(6, session.TheirName, string.Empty, static (a, _) => $"Pairing with {ToolsView.FirstName(a)}")
            : pairsSays.Get(7, session.TheirName, string.Empty, static (a, _) => $"Asked {ToolsView.FirstName(a)}");
        ImGui.Dummy(new Vector2(wide, 2f * S));
        if (NameRow("##session", wide, on, out var min, out var over))
            ShowMoment(new Moment(kind, session.Theirs));
        Ui.IconAt(ImGui.GetWindowDrawList(), failed ? FontAwesomeIcon.ExclamationTriangle : FontAwesomeIcon.HourglassHalf, min + SignAt * S, Theme.U32(failed ? Theme.Warn : Theme.Muted), 0.65f);
        NameWords(min, wide, words, failed ? Theme.Warn : Theme.Text, 0f);
        if (over)
            Ui.Tooltip(session.TheirName, session.TheirWorld, string.Empty);
        PairsNow?.Rows.Add((session.TheirName, failed ? "Failed" : "Asked", true, words, ItemMiddle()));
    }

    /// <summary> Under who is here: how to add somebody, or whoever was clicked in the game and can be asked. </summary>
    private void DrawAddRow(float wide, in CardShown shows)
    {
        const string add = "Add a friend";
        var words = clicked is { } them ? them.Name : add;
        if (NameRow("##add", wide, shows is { Moment: MomentKind.None, View: PairsView.Add }, out var min, out var over))
            OpenView(PairsView.Add);
        GuideMarks.Item("pairs-pairwith");
        Search.Named(add, AddHelp);
        Note("add");
        Ui.IconAt(ImGui.GetWindowDrawList(), FontAwesomeIcon.Plus, min + SignAt * S, Theme.U32(clicked != null ? Vector4.Lerp(Theme.Pink, Theme.Text, 0.4f) : Theme.Muted), 0.68f);
        NameWords(min, wide, words, clicked != null ? Vector4.Lerp(Theme.Pink, Theme.Text, 0.4f) : Theme.Muted, 0f);
        if (over && clicked is { } seen)
            Ui.Tooltip(seen.Name, seen.WorldName, names.ContainsKey(seen.Identity) ? "You clicked them in the game." : "You clicked them in the game. Not paired with you yet.");
        PairsNow?.Rows.Add((words, "Add", clicked != null, string.Empty, ItemMiddle()));
    }

    private void DrawName(PairService pairing, PairsName row, string group, float wide, bool narrow, in CardShown shows)
    {
        ImGui.PushID(row.Identity);
        var on = shows is { Moment: MomentKind.None or MomentKind.Paired or MomentKind.Back, View: PairsView.Somebody } && shows.Identity == row.Identity;
        var pressed = NameRow("##name", wide, on, out var min, out var over);
        if (pressed)
            PickName(row.Link?.Mine ?? string.Empty, row.Identity);

        var at = ItemMiddle();
        var list = ImGui.GetWindowDrawList();
        var (dot, middle) = (min + SignAt * S, min.Y + NameHigh * 0.5f * S);
        var paused = row.Link != null && Config.IsPaused(row.Link);
        if (row.Kind == NameKind.Pair)
            list.AddCircleFilled(dot, 3.5f * S, row.Here ? Theme.U32(Theme.Blue) : Theme.U32(Theme.Faint, 0.6f), 16);
        else
            list.AddCircle(dot, 3.4f * S, !row.Here ? Theme.U32(Theme.Faint, 0.6f) : Theme.U32(row.Grown ? Theme.Pink : Theme.Blue), 16, 1.6f * S);

        // At the right a sign only where something is different.
        var (keep, sign) = (0f, string.Empty);
        var standing = row.Link != null ? StandingOf(pairing, row.Link, !row.Away) : default;
        if (paused || standing.Warns)
        {
            sign = paused ? "pause" : "warning";
            Ui.IconAt(list, paused ? FontAwesomeIcon.Pause : FontAwesomeIcon.ExclamationTriangle, new Vector2(min.X + wide - 13f * S, middle), Theme.U32(paused ? Theme.Pink : Theme.Warn), 0.62f);
            keep = 16f * S;
        }
        else if (row.Grown && row.Here && !narrow)
        {
            const float smaller = 0.86f;
            var (text, line) = (ImGui.CalcTextSize("18+") * smaller, 14f * S);
            var (width, x) = (text.X + 12f * S, min.X + wide - 7f * S);
            list.AddRectFilled(new Vector2(x - width, middle - line * 0.5f), new Vector2(x, middle + line * 0.5f), Theme.U32(Theme.Pink, 0.22f), line * 0.5f);
            list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * smaller, new Vector2(MathF.Round(x - width + 6f * S), MathF.Round(middle - text.Y * 0.5f)), Theme.U32(Theme.Pink), "18+");
            (sign, keep) = ("18+", width + 4f * S);
        }

        var ink = on || row.Here && !paused && row.Away ? Theme.Text : row.Here && !paused ? Vector4.Lerp(Theme.Muted, Theme.Text, 0.78f) : Theme.Muted;
        NameWords(min, wide, row.Name, ink, keep);
        if (over)
            NameHint(row, standing.Tip, row.Kind == NameKind.Met && row.Here && plugin.Pairing.IsSilent(row.Identity));

        var own = row.Link != null ? OwnWords(row.Link) : string.Empty;
        PairRowsSeen.Add(row.Name);
        PairLinesSeen.Add((row.Name, own, at, default));
        if (row.Link != null && PairPillsSeen.Count < 64)
            PairPillsSeen.Add(standing.Word);
        PairsNow?.Rows.Add((row.Name, group, row.Here, sign, at));
        ImGui.PopID();
    }

    /// <summary> What the user picked for a pair in a few words; empty where nothing was. </summary>
    private string OwnWords(PairLink link)
    {
        var picks = PairPicks.Picks.Of(Config, link);
        var words = PairPicks.Of(picks, PairPicks.Picks.Of(Config, null));
        if (link.Clothes != PairClothes.Ask && picks.Close == PairClose.All && ShowsClothes(link))
        {
            var clothes = link.Clothes == PairClothes.Always ? "Your clothes come off without asking" : "Your clothes stay on";
            return words.Length == 0 ? clothes : pairsSays.Get(61, words, clothes, static (a, b) => $"{a}. {b}");
        }

        return words.Length > 0 ? words : PairRules.IsOwn(Config, link.Mine, link.Identity) ? PairPicks.OwnLine : string.Empty;
    }

    /// <summary> Under the mouse: the whole name and world, how things stand, and what is different with them. </summary>
    private void NameHint(PairsName row, string standing, bool silent)
    {
        var name = row.World.Length > 0 ? pairsSays.Get(8, row.Name, row.World, static (a, b) => $"{a}, {b}") : row.Name;
        if (row.Kind != NameKind.Pair)
        {
            var words = letBack?.Identity == row.Identity ? BackWords : !row.Here ? "Not near you any more." : row.Kind == NameKind.Found ? "Has Entwine. Not paired with you." : silent ? "Just met. They share nothing with you now." : row.Grown ? "Just met. 18+ is on for you both." : "Just met. Paired until you part.";
            Ui.Tooltip(name, words, string.Empty);
            return;
        }

        var own = OwnWords(row.Link!);
        const string through = "Came through your sync plugin.";
        Ui.Tooltip(name, standing, !row.Link!.Auto ? own : own.Length == 0 ? through : pairsSays.Get(9, own, string.Empty, static (a, _) => $"{a}. {through}"));
    }

    /// <summary> How things stand with a pair: in a word for the checks, in a sentence, whether that is a warning, and whether it is worth a line on their card. </summary>
    private readonly record struct Standing(string Word, string Tip, bool Warns, bool Says);

    /// <summary> True when the pair has come apart: they left it, or its box no longer opens. A new request mends that; one the server did not take is no reason for one. </summary>
    private static bool CameApart(in PairStatus status) => status.Received is { Length: 0 } || status.Problem.Length > 0 && status.Problem != PairSync.NotTaken;

    private Standing StandingOf(PairService pairing, PairLink link, bool placedHere)
    {
        var paused = Config.IsPaused(link);
        var left = paused ? PairRules.PausedUntil(Config, link.Mine, link.Identity) : 0;
        var rests = paused ? left == PairRule.Forever ? "Paused until you resume." : pairsSays.Get(10, PairPicks.Left(left), string.Empty, static (a, _) => $"Paused, {a}.") : string.Empty;
        if (!Config.PairingEnabled)
            return new Standing("Off", rests, false, paused);
        if (paused)
            return new Standing("Paused", rests, false, true);
        if (Waits(link))
            return new Standing("Resting", "Waits for Synced people too.", false, true);
        if (pairing.Identity.Length == 0)
            return new Standing("logged out", "Log in to go on with them.", false, false);
        if (!link.IsFor(pairing.Identity))
            return new Standing("other character", pairsSays.Get(11, link.Mine, string.Empty, static (a, _) => $"Paired as {ToolsView.FirstName(a.Split('@')[0])}. It counts while you play them."), false, true);

        var status = pairing.StatusOf(link);
        if (status.Problem.Length > 0)
            return new Standing("problem", Plain(status.Problem, link.Name), true, true);
        if (status.Received is { Length: 0 })
            return new Standing("problem", "They share nothing with you now.", true, true);
        if (!pairing.IsHere(link))
            return placedHere ? new Standing("Not nearby", "Just left.", false, true) : new Standing("Not nearby", status.Published ? "What you have on waits for when you meet." : "Not near you right now.", false, false);

        var tick = Environment.TickCount64;
        var (sent, got) = (SyncFeedback.Strength(status.PublishedAt, tick), SyncFeedback.Strength(status.ReceivedAt, tick));
        if (got > 0f && (sent <= 0f || status.ReceivedAt >= status.PublishedAt))
            return new Standing("received", "Here. What they have on just arrived.", false, false);
        if (sent > 0f)
            return new Standing("sent", "Here. What you have on just went to them.", false, false);
        return status.Received == null ? new Standing("Nearby", "Here. What they have on is on its way.", false, true) : new Standing("Ready", "Here.", false, false);
    }

    /// <summary> What the service says went wrong, in the words of this page: whole, and with the way to go on that there is here. </summary>
    private string Plain(string problem, string name) => pairsSays.Get(12, problem, name, static (text, who) =>
        text.StartsWith("No answer from", StringComparison.Ordinal) ? $"{ToolsView.FirstName(who)} did not answer. Maybe pairing is off for them, or they let nobody ask."
        : text.StartsWith("Your box for this pair", StringComparison.Ordinal) ? "Another computer has this pair. Ask them to pair again."
        : text.StartsWith("What is in this pair's box", StringComparison.Ordinal) ? "What they sent can't be opened. Ask them to pair again."
        : text);
}
