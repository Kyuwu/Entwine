using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> The card at the right of the Pairs page: whoever is picked, or what goes on right now. And the page as it is the very first time. </summary>
internal sealed partial class SettingsWindow
{
    /// <summary> The parts of the page by the names the search has for them. </summary>
    private const string ListCard = "pairlist", PersonCard = "pairperson", RestCard = "pairrest", HowCard = "pairing", KeptCard = "pairkept", SeeCard = "pairsee";

    /// <summary> What the card shows: one of the moments, or else a view, and whom it is of. </summary>
    private readonly record struct CardShown(PairsView View, MomentKind Moment, string Identity);

    /// <summary> What it showed in the frame before, when it last changed by itself, and in which frame the user picked something. </summary>
    private CardShown? cardWas;
    private long cardSince;
    private int cardByHand = -10;
    private bool cardHovered, cardBeside;

    /// <summary> How long what came by itself takes no click, in milliseconds. </summary>
    private const long CardWaits = 500;

    private const string AskLabel = "Ask to pair", KeepAwayLabel = "Keep away",
        AddHelp = "Click them in the game, then ask them here. Or right-click them in the game: Send Entwine Pair Request. They need Entwine with pairing on too.";

    /// <summary> What the card is to show now. </summary>
    private CardShown CardShows(PairService pairing)
    {
        if (moment.Kind != MomentKind.None)
            return new CardShown(PairsView.Somebody, moment.Kind, moment.Identity);
        if (pairsView is not (PairsView.Somebody or PairsView.Add))
            return new CardShown(pairsView, MomentKind.None, string.Empty);

        // Whoever was picked may be gone since: removed elsewhere, or somebody just met who left before the list was put in order.
        if (pairsView == PairsView.Somebody && pairPicked is { } who)
        {
            if (names.ContainsKey(who.Identity) || LinkOf(who.Mine, who.Identity) != null)
                return new CardShown(PairsView.Somebody, MomentKind.None, who.Identity);
            pairPicked = null;
        }

        // Whoever is there by itself stays while the mouse is on their card.
        var stays = cardHovered && cardWas is { View: PairsView.Somebody, Moment: MomentKind.None } was && was.Identity == byItself;
        if (pairsView == PairsView.Somebody && (clicked == null || stays) && ByItself() is { } first)
            return new CardShown(PairsView.Somebody, MomentKind.None, first.Identity);
        return new CardShown(PairsView.Add, MomentKind.None, targeted?.Identity ?? string.Empty);
    }

    /// <summary> What stands for the page without a list, beside all that a card can show. </summary>
    private static readonly CardShown FirstPage = new(PairsView.Add, MomentKind.None, "first");

    /// <summary> True when this is something else than in the frame before. Unless the user picked it by hand it takes no click for a moment, as it may lie where the mouse is about to press. </summary>
    private bool CardTurns(in CardShown shows, long now)
    {
        var (byHand, beside) = (ImGui.GetFrameCount() - cardByHand <= 1, names.Count > 0);
        cardByHand = -10;

        // The list beside it came or went: all on the card lies somewhere else now.
        if (cardBeside != beside && cardWas != null)
            cardSince = now;
        cardBeside = beside;
        if (cardWas == shows)
            return false;
        cardSince = cardWas != null && !byHand ? now : 0;
        (cardWas, removeArmed) = (shows, null);
        return true;
    }

    /// <summary> Begins what is drawn of the card, or of the page without a list; true while it takes no click. </summary>
    private bool BeginInCard(long now)
    {
        inCard = true;
        var waits = now - cardSince < CardWaits;
        if (waits)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.DisabledAlpha, 1f);
            ImGui.BeginDisabled();
        }

        return waits;
    }

    private void EndInCard(bool waits)
    {
        inCard = false;
        if (!waits)
            return;
        ImGui.EndDisabled();
        ImGui.PopStyleVar();
    }

    private void DrawCard(PairService pairing, in CardShown shows, Vector2 size, bool narrow, long now)
    {
        var changed = CardTurns(shows, now);
        var id = shows.Moment != MomentKind.None ? PersonCard : shows.View switch
        {
            PairsView.How => HowCard,
            PairsView.Rest => RestCard,
            PairsView.Kept => KeptCard,
            PairsView.See => SeeCard,
            _ => PersonCard,
        };
        if (Ui.BeginPane(id, size, 13f * S, framed: true))
        {
            if (changed)
                ImGui.SetScrollY(0f);

            var waits = BeginInCard(now);
            var spacing = ImGui.GetStyle().ItemSpacing;
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(spacing.X, 0f));
            if (PairsNow is { } seen)
                seen.View = shows.Moment != MomentKind.None ? shows.Moment.ToString() : shows.View.ToString();
            if (shows.Moment != MomentKind.None)
                DrawMoment(pairing, shows, narrow, now);
            else if (shows.View == PairsView.Somebody)
                DrawSomebody(pairing, shows.Identity, narrow);
            else if (shows.View == PairsView.Add)
                DrawAdd(pairing, narrow);
            else if (shows.View == PairsView.How)
                DrawHow(pairing);
            else if (shows.View == PairsView.Rest)
                DrawPerson(pairing, null, false, narrow);
            else if (shows.View == PairsView.Kept)
                DrawKept(pairing);
            else
                DrawSee(pairing, narrow);
            Gap(10f);
            ImGui.PopStyleVar();
            EndInCard(waits);
            cardHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        }

        Ui.EndPane();
    }

    private void DrawSomebody(PairService pairing, string identity, bool narrow)
    {
        var row = names.GetValueOrDefault(identity);
        if (row != null && row.Kind != NameKind.Pair)
        {
            DrawMet(pairing, row, narrow);
            SayBusy();
            return;
        }

        // As picked: of one paired with on two of the user's characters it may be the other one's.
        var link = pairPicked is { } who && who.Identity == identity ? LinkOf(who.Mine, identity) ?? row?.Link : row?.Link;
        if (link == null)
            return;
        DrawPerson(pairing, link, row is { Away: false }, narrow);
        DrawAskToo(pairing, link);
        SayBusy();
    }

    /// <summary> Under the card of a pair of another character: the way to ask them for the one played now, while they are near. </summary>
    private void DrawAskToo(PairService pairing, PairLink link)
    {
        if (!Config.PairingEnabled || pairing.Identity.Length == 0 || link.IsFor(pairing.Identity))
            return;
        var near = targeted?.Identity == link.Identity ? targeted : pairing.NearbyOf(link.Identity);
        if (near is not { } them || !pairing.CanAsk(them, out _))
            return;
        Gap(2f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 3.5f * S));
        if (CardButton(AskLabel, FontAwesomeIcon.Link, primary: true, tip: turnSays.Get(2, pairing.Identity, string.Empty, static (a, _) => $"They say yes, and you are paired as {PlayedName(a)} too.")))
            AskThem(them);
        ImGui.PopStyleVar();
    }

    /// <summary> The first name of one of the user's characters. </summary>
    private static string PlayedName(string identity) => ToolsView.FirstName(identity.Split('@')[0]);

    /// <summary> Last on a card, so it moves nothing: why its Ask to pair can't be pressed now. Where there is no room for it without scrolling it only stands under the mouse. </summary>
    private void SayBusy()
    {
        if (!busySaid)
            return;
        var room = ImGui.GetContentRegionAvail();
        if (room.Y >= ImGui.CalcTextSize(busy, false, room.X).Y + 14f * S)
            CardWords(busy, Theme.Faint, 0f);
    }

    private static void Gap(float high) => ImGui.Dummy(new Vector2(0f, MathF.Round(high * S)));

    /// <summary> The user and somebody by their whole name, as they look now or were last seen; null for bones, as while it is switched off. </summary>
    private PairSitters? Sitters(string who)
    {
        if (!Config.RealBodiesPairs || plugin.Portraits is not { Works: true } pictures || plugin.Animations is not { } stage || plugin.Deformer.LocalName is not { Length: > 0 } me || stage.BodyFor(me) is not { } mine)
            return null;
        return new PairSitters(pictures, me, mine, who, stage.BodyFor(who));
    }

    /// <summary> The picture of the two over the whole width of the card, round at its top as the card is. </summary>
    private void CardPicture(in PairScene scene, string key, string name, float high, float under = 9f, string who = "")
    {
        var (corner, scroll) = (ImGui.GetWindowPos(), ImGui.GetScrollY());
        var (min, size) = (corner + new Vector2(1f, 1f - scroll), new Vector2(ImGui.GetWindowSize().X - 2f, MathF.Round(high * S)));
        ImGui.Dummy(new Vector2(0f, size.Y + 1f));
        if (scroll < size.Y)
        {
            var list = ImGui.GetWindowDrawList();
            list.PushClipRect(corner + Vector2.One, corner + ImGui.GetWindowSize() - Vector2.One, false);
            picture.Draw(list, min, size, scene, key, name, top: true, real: Sitters(who));
            list.PopClipRect();
        }

        Gap(under);
    }

    /// <summary> The larger words at the top of what a card says: a name with its world and a sign, or a few words. What is cut is whole under the mouse. </summary>
    private static void CardTitle(string title, string world = "", Vector4? ink = null, bool grown = false, float keep = 0f)
    {
        var (min, high, line) = (ImGui.GetCursorScreenPos(), 26f * S, ImGui.GetTextLineHeight());
        var list = ImGui.GetWindowDrawList();
        var wide = ImGui.GetContentRegionAvail().X - keep;
        var pill = grown ? Ui.PillWidth(GrownPill) + 8f * S : 0f;
        var shown = Ui.Fit(title, (wide - pill) / NameSize);
        var size = ImGui.CalcTextSize(shown) * NameSize;
        list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * NameSize, new Vector2(MathF.Round(min.X), MathF.Round(min.Y + (high - size.Y) * 0.5f)), Theme.U32(ink ?? Theme.Text), shown);
        var x = min.X + size.X + 7f * S;
        var room = min.X + wide - pill - x;
        var whole = ReferenceEquals(shown, title) && ImGui.CalcTextSize(world).X <= room;
        if (world.Length > 0 && whole)
        {
            list.AddText(new Vector2(MathF.Round(x), MathF.Round(min.Y + (high - line) * 0.5f + 1.5f * S)), Theme.U32(Theme.Faint), world);
            x += ImGui.CalcTextSize(world).X + 8f * S;
        }

        if (grown)
            Ui.PillAt(list, new Vector2(x, min.Y + high * 0.5f), GrownPill, Theme.Pink);
        ImGui.Dummy(new Vector2(wide, high));
        if (!whole && ImGui.IsItemHovered())
            Ui.Tooltip(title, world, string.Empty);
        if (PairsNow is { } seen)
            seen.Title = title;
    }

    private const string GrownPill = "18+ on";

    private static void CardWords(string words, Vector4? ink = null, float under = 12f)
    {
        Gap(4f);
        Ui.Wrapped(words, ink);
        Gap(under);
        if (PairsNow is { } seen)
            seen.Text = seen.Text.Length > 0 ? $"{seen.Text} {words}" : words;
    }

    /// <summary> A button of the card; true when it was pressed. With a reason it can't be, and says why under the mouse.
    /// One that "asks" somebody, as Ask to pair does, has that reason while the user asks somebody else. </summary>
    private bool CardButton(string label, FontAwesomeIcon? icon, bool primary = false, string? tip = null, string why = "", bool? asks = null)
    {
        if (why.Length == 0 && busy.Length > 0 && (asks ?? label == AskLabel))
            (why, busySaid) = (busy, true);
        ImGui.BeginDisabled(why.Length > 0);
        var pressed = Ui.Button(label, icon, primary && why.Length == 0, tooltip: why.Length > 0 ? why : tip);
        ImGui.EndDisabled();
        Note(label);
        return pressed && why.Length == 0;
    }

    /// <summary> Asks a player to pair. The card shows how that goes, although the mouse is on it. </summary>
    private void AskThem(Seen them)
    {
        LeaveMoment();
        passed.Remove(new Moment(MomentKind.Running, them.Identity));
        plugin.Prompts.Ask(them);
        ShowRunning(them.Identity);
    }

    /// <summary> The request that began by this press is on the card at once. A question that waits for the mouse to leave the card goes on waiting. </summary>
    private void ShowRunning(string identity)
    {
        if (plugin.Pairing.Session is { Stage: not PairingStage.Failed } session && session.Theirs == identity)
            (moment, showNextUntil) = (new Moment(MomentKind.Running, identity), 0);
    }

    private void SendOff(string identity, string name, PairLink? link)
    {
        LeaveMoment();
        var row = names.GetValueOrDefault(identity);
        sentOff = new SentOff(identity, name, row?.World ?? link?.World ?? string.Empty, link, row is { Placed: true } ? row : null, row is { Placed: true } ? (row.Away ? namesAway : namesHere).IndexOf(row) : 0);
        (moment, pairPicked, pairsView, byItself) = (new Moment(MomentKind.Gone, identity), null, PairsView.Somebody, string.Empty);
        if (link != null)
            plugin.Pairing.Remove(link);
        else
            plugin.Pairing.KeepAway(identity, KeptWhy.SentAway);
    }

    // ---- what goes on ----

    private void DrawMoment(PairService pairing, in CardShown shows, bool narrow, long now)
    {
        // The buttons come up as they begin to take clicks.
        var share = Math.Clamp((now - cardSince) / (float)CardWaits, 0f, 1f);
        var fades = ImGui.GetStyle().Alpha * (0.55f + 0.45f * share);
        var identity = shows.Identity;
        switch (shows.Moment)
        {
            case MomentKind.Failed when pairing.Session is { } session:
                CardPicture(PairScene.Of(PairStand.Apart), "failed", FirstOf(pairsSays, session.TheirName), OtherHigh(narrow), who: session.TheirName);
                CardTitle(pairsSays.Get(20, session.TheirName, string.Empty, static (a, _) => $"Pairing with {ToolsView.FirstName(a)} did not work"), ink: Theme.Warn);
                CardWords(Plain(session.Problem, session.TheirName));
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, fades);
                if (CardButton("OK", null))
                    pairing.CancelPairing();
                ImGui.PopStyleVar();
                break;

            case MomentKind.Asks when requestsNow.Find(one => one.Identity == identity) is { } request:
                DrawQuestion(pairing, request, narrow, now, fades);
                break;

            case MomentKind.Running when pairing.Session is { } session:
                DrawRunning(pairing, session, narrow, now, fades);
                break;

            case MomentKind.Gone when sentOff is { } gone:
                CardPicture(PairScene.Of(PairStand.Apart), "gone", FirstOf(pairsSays, gone.Name), OtherHigh(narrow), who: gone.Name);
                CardTitle(gone.Link != null ? pairsSays.Get(21, gone.Name, string.Empty, static (a, _) => $"{ToolsView.FirstName(a)} is removed") : pairsSays.Get(22, gone.Name, string.Empty, static (a, _) => $"{ToolsView.FirstName(a)} is kept away"));
                CardWords(gone.Link != null ? "And kept away, so they don't come back by themselves." : "You find them under Kept away, behind the cog.");
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, fades);
                if (CardButton("Undo", FontAwesomeIcon.Undo))
                    TakeBack(pairing, gone);
                ImGui.PopStyleVar();
                break;

            case MomentKind.Paired when names.GetValueOrDefault(identity) is { } row:
                CardPicture(PairScene.Of(PairStand.Paired), "paired", FirstOf(pairsSays, row.Name), OtherHigh(narrow), who: row.Name);
                CardTitle(pairsSays.Get(23, row.Name, string.Empty, static (a, _) => $"You and {ToolsView.FirstName(a)} are paired"));
                CardWords("Pick what they may do, or leave it as it is.");
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, fades);
                if (CardButton(pairsSays.Get(24, row.Name, string.Empty, static (a, _) => $"What {ToolsView.FirstName(a)} may do"), FontAwesomeIcon.SlidersH, primary: true))
                    PickName(row.Link?.Mine ?? string.Empty, row.Identity);
                ImGui.PopStyleVar();
                break;

            case MomentKind.Back when letBack is { } back:
                CardPicture(PairScene.Of(PairStand.Met), back.Identity, FirstOf(pairsSays, back.Name), OtherHigh(narrow), who: back.Name);
                CardTitle(back.Name, back.World);
                CardWords(BackWords);
                break;
        }
    }

    private const string BackWords = "They are back in a moment.";

    /// <summary> Undo: they are back where they were, on the card and in the list. Somebody who was only sent away has to be met, or to ask, once more. </summary>
    private void TakeBack(PairService pairing, SentOff gone)
    {
        (sentOff, moment, pairsView, pairPicked) = (null, default, PairsView.Somebody, (gone.Link?.Mine ?? string.Empty, gone.Identity));
        if (gone.Link == null)
        {
            pairing.LetBack(gone.Identity);
            if (Config.PairingEnabled)
                (letBack, letBackUntil, moment) = (gone, Environment.TickCount64 + BackShownFor, new Moment(MomentKind.Back, gone.Identity));
        }
        else if (pairing.PutBack(gone.Link))
        {
            Pass(new Moment(MomentKind.Paired, gone.Identity));
        }
        else
        {
            plugin.Toasts.Say("Could not undo", "You are paired again already, or have the most pairs that fit.", ToastKind.Warning, TimeSpan.FromSeconds(8));
            return;
        }

        if (gone.Row is not { } row || !row.Away && !Config.PairingEnabled || !names.TryAdd(row.Identity, row))
            return;
        var part = row.Away ? namesAway : namesHere;
        part.Insert(Math.Clamp(gone.At, 0, part.Count), row);
    }

    private void DrawQuestion(PairService pairing, PairRequest request, bool narrow, long now, float fades)
    {
        // With half of the synced people the user goes first: then it is they who are asked whether to ask.
        var first = request.Auto && AutoPairs.Asks(pairing.Identity, request.Identity);
        CardPicture(PairScene.Of(first ? PairStand.Met : PairStand.Asks), request.Identity, FirstOf(pairsSays, request.Name), OtherHigh(narrow), who: request.Name);
        CardTitle(request.Name, request.WorldName);
        CardWords(first ? "Your sync plugin syncs you two, and they have Entwine too. Ask them to pair?"
            : request.Auto ? "Wants to pair with you. Your sync plugin syncs you two. Once paired, each of you picks what the other may do."
            : "Wants to pair with you. Once paired, each of you picks what the other may do.");
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, fades);
        bool? answer = CardButton(first ? AskLabel : "Accept", first ? FontAwesomeIcon.Link : FontAwesomeIcon.Check, primary: true, asks: false) ? true : null;
        ImGui.SameLine(0f, 8f * S);
        if (CardButton(request.Auto ? KeepAwayLabel : "Decline", FontAwesomeIcon.Times, tip: request.Auto ? "They are kept away then, and without an answer too. You can let them back." : null))
            answer = false;
        ImGui.PopStyleVar();

        // Under the buttons, so they stay where they are when it comes and goes.
        if (pairing.Session is { } runs && busyWith.Length > 0 && busyWith != request.Identity)
            CardWords(Asking(runs) ? turnSays.Get(3, runs.TheirName, first ? AskLabel : "Accept", static (a, b) => $"{b} stops your request to {ToolsView.FirstName(a)}.")
                : turnSays.Get(4, runs.TheirName, first ? AskLabel : "Accept", static (a, b) => $"{b} stops pairing with {ToolsView.FirstName(a)}."), Theme.Faint, 0f);
        CardTime(request.Since, now);
        if (answer is not { } yes)
            return;

        // The same as on the pop-up, which goes with it.
        Pass(new Moment(MomentKind.Asks, request.Identity));
        (moment, showNextUntil) = (default, now + 3000);
        plugin.Prompts.Answer(request.Identity, yes);
        if (yes)
        {
            // Who was removed before that is not said again after it.
            sentOff = null;
            ShowRunning(request.Identity);
        }
        else if (request.Auto && pairing.IsKeptAway(request.Identity))
        {
            sentOff = new SentOff(request.Identity, request.Name, request.WorldName, null);
        }
    }

    private void DrawRunning(PairService pairing, PairingSession session, bool narrow, long now, float fades)
    {
        var name = session.TheirName;
        var asks = Asking(session);
        CardPicture(PairScene.Of(asks ? PairStand.YouAsk : PairStand.Paired), "runs", FirstOf(pairsSays, name), OtherHigh(narrow), who: name);
        CardTitle(asks ? pairsSays.Get(7, name, string.Empty, static (a, _) => $"Asked {ToolsView.FirstName(a)}") : askedMe.Contains(session.Theirs) ? pairsSays.Get(6, name, string.Empty, static (a, _) => $"Pairing with {ToolsView.FirstName(a)}") : "They said yes");
        CardWords(asks ? "They have three minutes to say yes." : "Found each other. One moment.");
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, fades);
        if (CardButton("Cancel", FontAwesomeIcon.Times))
            pairing.CancelPairing();
        ImGui.PopStyleVar();
        if (asks)
            CardTime(session.StartedAt, now);
    }

    /// <summary> How much of the three minutes is left, as a thin bar at the very bottom of the card that runs out. </summary>
    private static void CardTime(long since, long now)
    {
        const float whole = 180_000f;
        var left = Math.Clamp(1f - (now - since) / whole, 0f, 1f);
        var (corner, size, list) = (ImGui.GetWindowPos(), ImGui.GetWindowSize(), ImGui.GetWindowDrawList());
        var (from, high, wide) = (corner + new Vector2(5f * S, size.Y - 4f * S - 1f), 3f * S, size.X - 10f * S);
        list.PushClipRect(corner, corner + size, false);
        list.AddRectFilled(from, from + new Vector2(wide, high), Theme.U32(Theme.Window, 0.5f), high * 0.5f);
        if (left > 0f)
            list.AddRectFilledMultiColor(from, from + new Vector2(wide * left, high), Theme.U32(Theme.Blue), Theme.U32(Theme.Pink), Theme.U32(Theme.Pink), Theme.U32(Theme.Blue));
        list.PopClipRect();
    }

    // ---- adding a friend ----

    /// <summary> How high the picture is over a card with a few words, before scaling. </summary>
    private static float OtherHigh(bool narrow) => narrow ? 124f : 136f;

    /// <summary> Whoever is clicked in the game, with the way to ask them or why not; with nobody clicked, how it is done. </summary>
    private void DrawAdd(PairService pairing, bool narrow)
    {
        // The one clicked may be somebody of the list, or the user: then it says so. That is no reason to go by the list alone.
        var on = Config.PairingEnabled;
        var row = targeted is { } who ? names.GetValueOrDefault(who.Identity) : null;
        if (on && row is { Here: true } && row.Kind != NameKind.Pair)
        {
            // Just met, or found: all that is said about them on their own card.
            DrawMet(pairing, row, narrow);
        }
        else if (targeted is { } them && on)
        {
            var mine = them.Identity == pairing.Identity;
            CardPicture(PairScene.Of(mine ? PairStand.Nobody : PairStand.Met), them.Identity, mine ? string.Empty : FirstOf(pairsSays, them.Name), OtherHigh(narrow), who: mine ? string.Empty : them.Name);
            CardTitle(them.Name, them.WorldName);
            var can = pairing.CanAsk(them, out var why);
            var paused = pairing.IsPaused(them.Identity);
            var link = row?.Link;
            CardWords(mine ? "That is you. Click your friend in the game."
                : paused ? pairsSays.Get(26, them.Name, string.Empty, static (a, _) => $"You paused {ToolsView.FirstName(a)}. Resume first.")
                : !can ? why
                : link == null ? "Not paired with you yet. They need Entwine with pairing on too."
                : !link.IsFor(pairing.Identity) ? turnSays.Get(5, link.Mine, pairing.Identity, static (a, b) => $"Paired as {PlayedName(a)}. Ask them, and you are paired as {PlayedName(b)} too.")
                : Waits(link) ? "You are paired already. It waits until you pick Synced people too. Ask, and you are paired by asking."
                : pairing.StatusOf(link).Problem is { Length: > 0 } problem && problem != PairSync.NotTaken ? "This pair does not work any more. Ask them to pair again."
                : "They share nothing with you now. You can ask them to pair again.");
            if (paused)
            {
                if (CardButton("Resume", FontAwesomeIcon.Play, primary: true))
                {
                    pairing.Resume(pairing.Identity, them.Identity);
                    cardSince = Environment.TickCount64;
                }
            }
            else if (CardButton(AskLabel, FontAwesomeIcon.Link, primary: true, why: can ? string.Empty : why))
            {
                AskThem(them);
            }
        }
        else
        {
            CardPicture(PairScene.Of(PairStand.Nobody, off: !on), "nobody", string.Empty, OtherHigh(narrow));
            CardTitle("Add a friend");
            CardWords(on ? AddHelp : "Turn pairing on first. Until then Entwine connects to nothing.");
        }

        // Friends can't ask back: said where somebody looks for the way to pair.
        if (on && !Config.AcceptPairRequests)
        {
            Gap(12f);
            DrawLetThemAsk();
        }

        SayBusy();
    }

    private void DrawLetThemAsk()
    {
        const string words = "Friends can't ask you now.", label = "Let them ask";
        RequestsOffShown = true;
        var x = ImGui.GetCursorPosX();
        var beside = ImGui.CalcTextSize(words).X + 9f * S + Ui.ButtonWidth(label) <= ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, words);
        if (beside)
        {
            ImGui.SameLine(0f, 9f * S);
        }
        else
        {
            Gap(5f);
            ImGui.SetCursorPosX(x);
        }

        if (!CardButton(label, null, tip: MayAskHelp))
            return;
        Config.AcceptPairRequests = true;
        Config.Save();
    }

    // ---- the very first time ----

    private static readonly (string Title, string Words)[] Steps =
    [
        ("Turn pairing on", "Until then Entwine connects to nothing."), ("Click your friend in the game", "Or right-click them: Send Entwine Pair Request."), ("Ask to pair", "They need Entwine too, with pairing on. You both say yes."),
    ];

    private const string FirstWords = "Paired, you see each other's hands, hugs and animations.";

    /// <summary> No pairs and nobody met: no list, but what pairing is, and the three steps to it. Above them stands who asks, and the way back from who was removed last. </summary>
    private void DrawFirstTime(PairService pairing, in CardShown shows, Vector2 size, long now)
    {
        CardTurns(FirstPage, now);
        if (!Ui.BeginPane(ListCard, size, mark: "pairs-list"))
        {
            Ui.EndPane();
            return;
        }

        var waits = BeginInCard(now);
        var on = Config.PairingEnabled;
        var (min, list, line) = (ImGui.GetCursorScreenPos(), ImGui.GetWindowDrawList(), ImGui.GetTextLineHeight());
        var wide = ImGui.GetContentRegionAvail().X;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 0f));

        // Low windows get a lower picture, so the steps stay in view. What stands above them takes its room from the picture, so they stay where they are.
        const float goneHigh = 32f;
        var gone = shows.Moment == MomentKind.Gone ? sentOff : null;
        var shut = on && !Config.AcceptPairRequests;
        var above = PutTopRows(pairing.Session, shows) * TopRowHigh * S + (gone != null ? goneHigh * S : 0f);
        var high = MathF.Round(MathF.Max(Math.Clamp(size.Y - (shut ? 243f : 205f) * S, (shut ? 84f : 120f) * S, 176f * S) - above, 84f * S));
        picture.Draw(list, min, new Vector2(wide, high), PairScene.Of(on ? PairStand.Paired : PairStand.Nobody, off: !on), "first", string.Empty, low: 24f, real: Sitters(string.Empty));
        var words = Ui.Fit(FirstWords, wide - 16f * S);
        list.AddText(new Vector2(MathF.Round(min.X + (wide - ImGui.CalcTextSize(words).X) * 0.5f), MathF.Round(min.Y + high - line - 9f * S)), Theme.U32(Theme.Muted), words);
        ImGui.Dummy(new Vector2(wide, high));
        NameWhatPairsHave();
        Gap(10f);
        DrawTopRows(pairing, wide, shows);
        if (gone != null)
            DrawGoneLine(pairing, gone, goneHigh);

        // Somebody paused can't be asked, so they are no friend clicked.
        var friend = on && clicked is { } them && pairing.CanAsk(them, out _) ? clicked : null;
        var at = !on ? 0 : friend == null ? 1 : 2;
        for (var i = 0; i < Steps.Length; i++)
            DrawStep(i, i < at, i == at, wide, i == 0 && !on && KeptStage == PairStage.Everyone ? AgainPublic : string.Empty);
        var under = ImGui.GetCursorScreenPos();
        if (friend is { } ask)
        {
            Gap(4f);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 39f * S);
            if (CardButton(pairsSays.Get(27, ask.Name, string.Empty, static (a, _) => $"Ask {a}"), FontAwesomeIcon.Link, primary: true, asks: true))
                AskThem(ask);
        }

        // Below the room of that button, so it does not move when a friend is clicked.
        if (shut)
        {
            ImGui.SetCursorScreenPos(new Vector2(under.X + 39f * S, under.Y + 14f * S + ImGui.GetFrameHeight()));
            DrawLetThemAsk();
        }

        ImGui.Indent(39f * S);
        SayBusy();
        ImGui.Unindent(39f * S);
        ImGui.PopStyleVar();
        EndInCard(waits);
        Ui.EndPane();
    }

    /// <summary> Said at the first step where turning pairing on brings Anyone near back. </summary>
    internal const string AgainPublic = "It goes on with anyone near, as before. That is public.";

    /// <summary> Who was removed or sent away just now, in one line, with the way back. </summary>
    private void DrawGoneLine(PairService pairing, SentOff gone, float high)
    {
        var top = ImGui.GetCursorScreenPos();
        var words = gone.Link != null ? turnSays.Get(6, gone.Name, string.Empty, static (a, _) => $"{ToolsView.FirstName(a)} is removed, and kept away.") : turnSays.Get(7, gone.Name, string.Empty, static (a, _) => $"{ToolsView.FirstName(a)} is kept away.");
        ImGui.SetCursorScreenPos(new Vector2(top.X + 7f * S, top.Y + 2f * S));
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Text, words);
        ImGui.SameLine(0f, 11f * S);
        if (PairsNow is { } seen)
            seen.Title = words;
        if (CardButton("Undo", FontAwesomeIcon.Undo))
            TakeBack(pairing, gone);
        ImGui.SetCursorScreenPos(new Vector2(top.X, top.Y + high * S));
    }

    /// <summary> One of the steps. "open": said in place of its usual words, in pink, as it is public. </summary>
    private static void DrawStep(int step, bool done, bool now, float wide, string open = "")
    {
        var (min, high, line) = (ImGui.GetCursorScreenPos(), MathF.Round(50f * S), ImGui.GetTextLineHeight());
        var list = ImGui.GetWindowDrawList();
        var (sign, radius) = (min + new Vector2(16f * S, high * 0.5f), 12f * S);
        if (done)
        {
            list.AddCircleFilled(sign, radius, Theme.U32(Theme.Pink), 32);
            Ui.IconAt(list, FontAwesomeIcon.Check, sign, Theme.U32(Theme.OnAccent), 0.75f);
        }
        else
        {
            if (now)
            {
                for (var k = 1; k <= 4; k++)
                    list.AddCircle(sign, radius + k * 1.4f * S, Theme.U32(Theme.Pink, 0.09f * (5 - k)), 32, 1.5f * S);
            }

            var colour = now ? Theme.Pink : Theme.Faint;
            list.AddCircle(sign, radius - 0.8f * S, Theme.U32(colour), 32, 1.6f * S);
            var number = Number(step + 1);
            var size = ImGui.CalcTextSize(number);
            list.AddText(new Vector2(MathF.Round(sign.X - size.X * 0.5f), MathF.Round(sign.Y - size.Y * 0.5f)), Theme.U32(now ? Theme.Pink : Theme.Muted), number);
        }

        var x = MathF.Round(min.X + 39f * S);
        var top = MathF.Round(sign.Y - line);
        list.AddText(new Vector2(x, top), Theme.U32(now ? Theme.Text : Theme.Muted), Steps[step].Title);
        list.AddText(new Vector2(x, top + line), Theme.U32(open.Length > 0 ? Vector4.Lerp(Theme.Pink, Theme.Text, 0.4f) : now ? Theme.Muted : Theme.Faint), Ui.Fit(open.Length > 0 ? open : Steps[step].Words, wide - 43f * S));
        ImGui.Dummy(new Vector2(wide, high));
        if (step == 1)
        {
            GuideMarks.Item("pairs-pairwith");
            Search.Named("Add a friend", AddHelp);
        }

        PairsNow?.Rows.Add((Steps[step].Title, "Step", done, now ? "now" : string.Empty, ItemMiddle()));
    }
}
