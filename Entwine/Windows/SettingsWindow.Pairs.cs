using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> The Pairs page: at the top whether pairing is on and with whom, at the left everybody by name, and at the right whoever of them is picked. </summary>
internal sealed partial class SettingsWindow
{
    /// <summary> What is picked for the card at the right. A question, or a request of the user's own, goes before it (<see cref="Moment"/>). </summary>
    private enum PairsView
    {
        Somebody,
        Add,
        How,
        Rest,
        Kept,
        See,
    }

    private PairsView pairsView;

    /// <summary> Who is picked by hand, and for which of the user's characters; null while the page shows somebody by itself. </summary>
    private (string Mine, string Identity)? pairPicked;

    private readonly Phrases pairsSays = new(), turnSays = new();

    /// <summary> The frame this page was drawn in last. </summary>
    private int pairsFrame = -10;

    /// <summary> When Turn on was pressed: the cog comes to lie under the mouse then, and takes no click for a moment. </summary>
    private long turnedOnAt;

    private long askingSince;
    private int onlineShown = -1;
    private string onlineText = string.Empty;

    /// <summary> For the offline checks: how far pairing goes, as the page showed it last, and whether it said that friends can't ask. </summary>
    internal static PairStage? StageSeen;

    internal static bool RequestsOffShown { get; private set; }

    /// <summary> For the offline checks: while not null, what of this page was drawn last. </summary>
    internal static PairsSeen? PairsNow { get; set; }

    /// <summary> The words of the page, and the middle of everything on it that can be pressed. </summary>
    internal sealed class PairsSeen
    {
        public string Head = string.Empty, Line = string.Empty, View = string.Empty, Title = string.Empty, Text = string.Empty;
        public bool Warns;
        public readonly Dictionary<string, Vector2> At = new(StringComparer.Ordinal);
        public readonly List<(string Name, string Group, bool Here, string Sign, Vector2 At)> Rows = [];

        public void Clear()
        {
            (Head, Line, View, Title, Text, Warns) = (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, false);
            At.Clear();
            Rows.Clear();
        }
    }

    /// <summary> For the checks: the item drawn last can be pressed, and goes by this name. </summary>
    private static void Note(string what)
    {
        if (PairsNow is { } seen)
            seen.At[what] = ItemMiddle();
    }

    private static Vector2 ItemMiddle() => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;

    private void DrawPairs()
    {
        var pairing = plugin.Pairing;
        var (frame, now) = (ImGui.GetFrameCount(), Environment.TickCount64);
        PairsNow?.Clear();
        PersonPageSeen = null;
        (RequestsOffShown, StageSeen) = (false, Config.Stage);
        EveryoneSeen.Rows.Clear();
        (EveryoneSeen.Asks, EveryoneSeen.Switch) = (false, false);

        // Opened anew: everybody gets a place once, and then keeps it. Who was removed before is not said again.
        if (frame - pairsFrame > 1)
        {
            (namesStale, cardWas, cardHovered, listHovered, sentOff, letBack, byItself, playedAs) = (true, null, false, false, null, null, string.Empty, string.Empty);
            (findOpen, pairsFind) = (false, string.Empty);
        }

        (pairsFrame, inCard) = (frame, false);
        if (Config.Stage >= PairStage.AutoAsk)
            pairing.LookForSyncPlugins();

        OpenWhatIsLookedFor();
        RefreshNames(pairing, now);
        RefreshMoments(pairing, now);
        NoteBusy(pairing.Session);

        var width = ImGui.GetContentRegionAvail().X;
        var narrow = width < 500f * S;
        DrawPairsHead(pairing, width, now);

        // The rest of the page, whatever its height: the list and the card scroll by themselves, the page does not.
        var high = MathF.Floor(MathF.Max(ImGui.GetContentRegionAvail().Y, 80f * S));
        var shows = CardShows(pairing);
        var nobody = names.Count == 0;
        if (nobody && shows.Moment is MomentKind.None or MomentKind.Gone && shows.View is PairsView.Somebody or PairsView.Add)
        {
            (cardHovered, listHovered) = (false, false);
            DrawFirstTime(pairing, shows, new Vector2(width, high), now);
            return;
        }

        if (!nobody)
        {
            var list = (narrow ? 134f : 182f) * S;
            DrawNames(pairing, new Vector2(list, high), narrow, shows);
            ImGui.SameLine(0f, 10f * S);

            // A name was clicked just now: the card is theirs at once.
            shows = CardShows(pairing);
        }

        DrawCard(pairing, shows, new Vector2(ImGui.GetContentRegionAvail().X, high), narrow, now);
    }

    /// <summary> The search, or the guide, looks for something that is behind the cog: that opens. </summary>
    private void OpenWhatIsLookedFor()
    {
        PairsView? wanted = Search.Opens(HowCard) || GuideMarks.TakeScroll("pairs-switch") || GuideMarks.TakeScroll("pairs-more") ? PairsView.How
            : Search.Opens(RestCard) ? PairsView.Rest
            : Search.Opens(KeptCard) ? PairsView.Kept
            : Search.Opens(SeeCard) ? PairsView.See
            : GuideMarks.TakeScroll("pairs-pairwith") ? PairsView.Add : null;
        if (wanted is { } view && (pairsView != view || moment.Kind != MomentKind.None))
            OpenView(view);
    }

    /// <summary> Opens the card about a pair, or with an empty identity the one about everyone else. </summary>
    internal void ShowPerson(string mine, string identity)
    {
        (pairsView, pairPicked, removeArmed) = (identity.Length > 0 ? PairsView.Somebody : PairsView.Rest, identity.Length > 0 ? (mine, identity) : null, null);
        (moment, passNow, cardWas, sentOff, letBack) = (default, true, null, null, null);
        (findOpen, pairsFind) = (false, string.Empty);
    }

    /// <summary> The page as it opens by itself: with the first one who is here. </summary>
    internal void ShowPairList() => (pairsView, pairPicked, removeArmed, everyoneAsks, cardWas, sentOff, letBack, byItself) = (PairsView.Somebody, null, null, false, null, null, null, string.Empty);

    private void OpenView(PairsView view)
    {
        TurnAway();
        (pairsView, removeArmed, everyoneAsks) = (view, null, false);
        ByHand();
    }

    /// <summary> True while the card, or the page without a list, is drawn: what is pressed there puts something else under the mouse. </summary>
    private bool inCard;

    /// <summary> The user picked what the card shows next in the list or at the top: it takes clicks at once. After a click in the card itself it waits, as a second click would land on it. </summary>
    private void ByHand()
    {
        if (!inCard)
            cardByHand = ImGui.GetFrameCount();
    }

    private void PickName(string mine, string identity)
    {
        OpenView(PairsView.Somebody);
        pairPicked = (mine, identity);
    }

    private PairLink? LinkOf(string mine, string identity)
    {
        foreach (var link in Config.Links ?? [])
        {
            if (link.Identity == identity && link.Mine == mine)
                return link;
        }

        return null;
    }

    // ---- what goes on: questions, requests, and what just happened ----

    private enum MomentKind
    {
        None,

        /// <summary> A request of the user's own did not work. </summary>
        Failed,

        /// <summary> Somebody asks, or the user is asked whether to ask somebody their sync plugin syncs them with. </summary>
        Asks,

        /// <summary> A request that waits for an answer, or two who just found each other. </summary>
        Running,

        /// <summary> Somebody was removed or sent away just now. </summary>
        Gone,

        /// <summary> Paired just now. </summary>
        Paired,

        /// <summary> Let back just now: it takes a moment until they are there again. </summary>
        Back,
    }

    private readonly record struct Moment(MomentKind Kind, string Identity);

    /// <summary> Whom the user removed or sent away last, with the pair they were, and the place their row had. </summary>
    private sealed record SentOff(string Identity, string Name, string World, PairLink? Link, PairsName? Row = null, int At = 0);

    /// <summary> All that goes on, what comes first at the top; what of it the user turned away from; and what waits behind the one they picked among several. </summary>
    private readonly List<Moment> moments = [], passed = [], behind = [];

    /// <summary> The one the card shows, if any. </summary>
    private Moment moment;

    private List<PairRequest> requestsNow = [];
    private SentOff? sentOff;

    /// <summary> Whom the user let back just now, and until when that is said if they do not come. </summary>
    private SentOff? letBack;
    private long letBackUntil;

    private const long BackShownFor = 20_000;

    /// <summary> Since when the card has said that a request did not work, 0 while there is none: who asks after that goes first. </summary>
    private long failedSince;

    /// <summary> With whom a request of the user's own runs, and why nobody else can be asked meanwhile; empty while none does. "busySaid": a button of this card can't be pressed for it. </summary>
    private string busyWith = string.Empty, busy = string.Empty;
    private bool busySaid;

    /// <summary> Who asked before the attempt that runs began: then it is the user who said yes. </summary>
    private readonly HashSet<string> askedMe = new(StringComparer.Ordinal);

    /// <summary> Until then what comes next is shown although the mouse is on the card: the user pressed for it. </summary>
    private long showNextUntil;

    private bool passNow;

    /// <summary> How long the card says that two are paired. </summary>
    private const long PairedShownFor = 60_000;

    /// <summary> Whoever was paired with a moment ago. </summary>
    private PairLink? JustPairedWith(PairService pairing, long now)
    {
        if (pairing.JustPaired.Length == 0 || now - pairing.JustPairedAt >= PairedShownFor || Config.Links is not { } links)
            return null;

        for (var i = links.Count - 1; i >= 0; i--)
        {
            if (links[i].Name == pairing.JustPaired && links[i].IsFor(pairing.Identity))
                return links[i];
        }

        return null;
    }

    private void RefreshMoments(PairService pairing, long now)
    {
        requestsNow.Clear();
        if (Config.PairingEnabled)
            requestsNow = pairing.Requests;
        moments.Clear();
        var session = pairing.Session;
        var failed = session is { Stage: PairingStage.Failed, Auto: false };
        failedSince = !failed ? 0 : failedSince == 0 && moment.Kind == MomentKind.Failed ? now : failedSince;
        if (failed)
            moments.Add(new Moment(MomentKind.Failed, session!.Theirs));
        var first = 0;
        foreach (var request in requestsNow)
            moments.Insert(failedSince > 0 && request.Since >= failedSince ? first++ : moments.Count, new Moment(MomentKind.Asks, request.Identity));
        if (session is { Stage: not PairingStage.Failed })
            moments.Add(new Moment(MomentKind.Running, session.Theirs));
        var paired = JustPairedWith(pairing, now);
        if (paired != null)
            moments.Add(new Moment(MomentKind.Paired, paired.Identity));
        if (letBack != null && (now >= letBackUntil || !Config.PairingEnabled || names.GetValueOrDefault(letBack.Identity) is { Here: true } || moments.Contains(new Moment(MomentKind.Asks, letBack.Identity))))
            letBack = null;
        if (letBack != null)
            moments.Add(new Moment(MomentKind.Back, letBack.Identity));
        if (sentOff != null && !pairing.IsKeptAway(sentOff.Identity))
            sentOff = null;
        if (sentOff != null)
            moments.Add(new Moment(MomentKind.Gone, sentOff.Identity));
        if (session == null)
            askedMe.Clear();
        foreach (var request in requestsNow)
        {
            if (!request.Auto || !AutoPairs.Asks(pairing.Identity, request.Identity))
                askedMe.Add(request.Identity);
        }

        for (var i = passed.Count - 1; i >= 0; i--)
        {
            if (!moments.Contains(passed[i]))
                passed.RemoveAt(i);
        }

        if (passNow)
            PassAll();
        passNow = false;

        // One that is over makes room at once. Any other waits while the mouse is on the card, so nothing changes under it.
        var over = moment.Kind != MomentKind.None && !moments.Contains(moment);
        if (over)
            moment = default;
        if (moment.Kind == MomentKind.None)
            behind.Clear();
        Moment next = default;
        foreach (var one in moments)
        {
            if (passed.Contains(one) || behind.Contains(one))
                continue;
            next = one;
            break;
        }

        if (next.Kind == MomentKind.None || next == moment || !over && cardHovered && now >= showNextUntil)
            return;
        (moment, showNextUntil) = (next, 0);

        // Whoever was paired with stays on the card after that.
        if (next.Kind == MomentKind.Paired && paired != null)
            (pairsView, pairPicked) = (PairsView.Somebody, (paired.Mine, paired.Identity));
    }

    /// <summary> The user picked a name or the cog: of all that goes on now nothing is shown by itself again. It keeps its row, and only what is new comes up. </summary>
    private void TurnAway()
    {
        LeaveMoment();
        PassAll();
    }

    /// <summary> Something else takes the place of what is on the card: what was only to be read is done with. </summary>
    private void LeaveMoment()
    {
        if (moment.Kind == MomentKind.Failed)
            plugin.Pairing.CancelPairing();
        Pass(moment);
        (moment, sentOff, letBack, showNextUntil) = (default, null, null, 0);
    }

    private void Pass(Moment one)
    {
        if (one.Kind != MomentKind.None && !passed.Contains(one))
            passed.Add(one);
    }

    private void PassAll()
    {
        foreach (var one in moments)
            Pass(one);
    }

    /// <summary> Shows what the user picked among all that goes on. The rest waits behind it, and comes once that is answered or over. </summary>
    private void ShowMoment(Moment which)
    {
        if (moment != which)
        {
            if (which.Kind != MomentKind.Failed && moment.Kind == MomentKind.Failed)
                plugin.Pairing.CancelPairing();
            behind.Clear();
            behind.AddRange(moments);
            behind.Remove(which);
            passed.Remove(which);
            moment = which;
        }

        ByHand();
    }

    /// <summary> True while it is the user who asks: not yet once they said yes, nor where the user said yes to them. </summary>
    private bool Asking(PairingSession session)
        => session.Stage is PairingStage.Starting or PairingStage.WaitingForThem && (session.Auto ? AutoPairs.Asks(session.Mine, session.Theirs) : !askedMe.Contains(session.Theirs) || Environment.TickCount64 - session.StartedAt > 10_000);

    /// <summary> One request at a time: a second one would end the first without a word. </summary>
    private void NoteBusy(PairingSession? session)
    {
        (busySaid, busyWith, busy) = (false, string.Empty, string.Empty);
        if (session is not { Stage: not PairingStage.Failed })
            return;
        busyWith = session.Theirs;
        busy = Asking(session) ? turnSays.Get(0, session.TheirName, string.Empty, static (a, _) => $"You are asking {ToolsView.FirstName(a)} now. Cancel that first, or wait.")
            : turnSays.Get(1, session.TheirName, string.Empty, static (a, _) => $"You are pairing with {ToolsView.FirstName(a)} now. Cancel that first, or wait.");
    }

    // ---- the head ----

    private static readonly FontAwesomeIcon[] StageSigns = [FontAwesomeIcon.PowerOff, FontAwesomeIcon.UserPlus, FontAwesomeIcon.Sync, FontAwesomeIcon.Globe];
    private static readonly string[] WithWhom = ["Entwine connects to nothing", "By asking", "With synced people too", "With anyone near"];

    private const string OffTip = "Off: Entwine connects to nothing. Your pairs stay on the list.", HowTitle = "How you pair", SwitchLabel = "Pairing on or off",
        PublicLine = "Public: anyone who knows your name can look up that you use Entwine, and when you are on.";

    private static readonly string HowPublicTip = $"{HowTitle}. {PublicLine}";

    /// <summary> What each step is drawn in: blue, lilac, pink. </summary>
    private static Vector4 StageColour(PairStage stage) => stage switch
    {
        PairStage.Off => Theme.Faint,
        PairStage.ByHand => Theme.Blue,
        PairStage.AutoAsk => Ui.RoleColour(3),
        _ => Theme.Pink,
    };

    /// <summary> The step pairing goes on with once it is switched on. </summary>
    private PairStage KeptStage => !Config.AutoPair ? PairStage.ByHand : Config.Everyone ? PairStage.Everyone : PairStage.AutoAsk;

    private void SetStage(PairStage stage)
    {
        plugin.Pairing.SetStage(stage);
        plugin.Deformer.Refresh();
    }

    /// <summary> The second line of the head: with whom, or what does not work, and whether that is a warning. </summary>
    private (string Words, bool Warns) HeadLine(PairService pairing, long now)
    {
        var state = pairing.State;
        askingSince = state != MailboxState.Asking ? 0 : askingSince == 0 ? now : askingSince;
        if (state == MailboxState.Off)
            return (WithWhom[0], false);
        if (!Config.Enabled)
            return ("Entwine itself is switched off", true);
        if (state == MailboxState.BadAddress)
            return ("The server address is wrong", true);
        if (pairing.Running && pairing.Identity.Length == 0)
            return ("Log in with a character first", true);
        if (state == MailboxState.Unreachable)
            return ("No answer from the server, trying again", true);
        if (state == MailboxState.Asking && now - askingSince > 2000)
            return ("Looking for the server", true);
        return Config.Stage == PairStage.Everyone && EveryoneTrouble(pairing) is { Words.Length: > 0 } trouble ? trouble : (WithWhom[(int)Config.Stage], false);
    }

    private void DrawPairsHead(PairService pairing, float width, long now)
    {
        var (list, min, high, line) = (ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos(), MathF.Round(52f * S), ImGui.GetTextLineHeight());
        var (stage, size) = (Config.Stage, new Vector2(width, high));
        var on = stage != PairStage.Off;
        var plain = Vector4.Lerp(Theme.Card, Theme.Raised, 0.35f);
        Ui.GradientFill(list, min, min + size, 10f * S, on ? Vector4.Lerp(Theme.Card, Theme.Pink, 0.14f) : plain, on ? Vector4.Lerp(Theme.Card, Theme.Blue, 0.14f) : plain);

        var (sign, colour) = (min + new Vector2(26f * S, high * 0.5f), StageColour(stage));
        list.AddCircleFilled(sign, 17f * S, Theme.U32(colour, 0.2f), 40);
        list.AddCircle(sign, 16.3f * S, Theme.U32(colour, 0.6f), 40, 1.5f * S);
        Ui.IconAt(list, StageSigns[(int)stage], sign, Theme.U32(colour));

        // At the right one button, as wide on as off: pink to turn pairing on, grey to turn it off.
        var middle = min.Y + high * 0.5f;
        var right = min.X + width - 13f * S;
        ImGui.PushID("pairs-head");
        const string turnOn = "Turn on", turnOff = "Turn off";
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(10f, 3.5f) * S);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 12f * S);
        var wide = MathF.Max(Ui.ButtonWidth(turnOn, FontAwesomeIcon.PowerOff), Ui.ButtonWidth(turnOff, FontAwesomeIcon.PowerOff));
        var from = right - wide;
        ImGui.SetCursorScreenPos(new Vector2(from, middle - ImGui.GetFrameHeight() * 0.5f));
        var tip = on ? OffTip : KeptStage switch
        {
            PairStage.ByHand => Config.Links is { Count: > 0 } ? "On again: by asking, as before." : "You pair by asking then.",
            PairStage.AutoAsk => "On again: with synced people too, as before.",
            _ => "On again: with anyone near, as before.",
        };
        var pressed = Ui.Button(on ? turnOff : turnOn, FontAwesomeIcon.PowerOff, primary: !on, width: wide, tooltip: tip);
        ImGui.PopStyleVar(2);
        if (pressed && !on)
        {
            SetStage(KeptStage);
            turnedOnAt = now;
        }
        else if (pressed && now - turnedOnAt >= CardWaits)
        {
            // Not by the second click of a double one on Turn on, which is in the very same place.
            SetStage(PairStage.Off);
        }

        Note("switch");
        Search.Named(SwitchLabel, OffTip);
        var side = ImGui.GetFrameHeight();
        from -= side + 9f * S;
        ImGui.SetCursorScreenPos(new Vector2(from, middle - side * 0.5f));
        var behind = moment.Kind == MomentKind.None && pairsView is PairsView.How or PairsView.Rest or PairsView.Kept or PairsView.See;
        if (Ui.IconButton("##how", FontAwesomeIcon.Cog, stage == PairStage.Everyone ? HowPublicTip : HowTitle, behind ? Theme.Pink : Vector4.Lerp(Theme.Muted, Theme.Text, 0.45f)) && now - turnedOnAt >= CardWaits)
            OpenView(behind && pairsView == PairsView.How ? PairsView.Somebody : PairsView.How);
        Note("cog");
        ImGui.PopID();

        const float larger = 1.16f;
        var title = on ? "Pairing is on" : "Pairing is off";
        var (words, warns) = HeadLine(pairing, now);
        var x = MathF.Round(min.X + 54f * S);
        var top = MathF.Round(middle - (line * (larger + 1f)) * 0.5f);
        list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * larger, new Vector2(x, top), Theme.U32(Theme.Text), title);
        var at = new Vector2(x, MathF.Round(top + line * larger));
        var shown = Ui.Fit(words, from - x - 6f * S);
        list.AddText(at, Theme.U32(warns ? Theme.Warn : Theme.Muted), shown);
        if (!ReferenceEquals(shown, words) && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at, at + new Vector2(from - x, line)))
            Ui.Tooltip(words);
        if (PairsNow is { } seen)
            (seen.Head, seen.Line, seen.Warns) = (title, words, warns);

        // With the card behind the cog open, the guide points at the bar there instead.
        if (pairsView != PairsView.How || moment.Kind != MomentKind.None)
            GuideMarks.Rect("pairs-switch", min, min + size);
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(size);
        ImGui.SetCursorScreenPos(new Vector2(min.X, min.Y + high + 8f * S));
    }
}
