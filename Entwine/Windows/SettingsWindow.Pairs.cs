using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> The Pairs page: Entwine's own pairing, from the switch that allows it to the list of people paired with. </summary>
internal sealed partial class SettingsWindow
{
    private bool showMailbox;
    private bool showAutoPairs;
    private string mailboxText = string.Empty;
    private bool mailboxEditing;
    private PairLink? removeArmed;
    private long removeArmedAt;

    private void DrawPairs()
    {
        var pairing = plugin.Pairing;
        var state = pairing.State;
        var on = Config.PairingEnabled;

        if (Ui.BeginCard("pairing", on ? Theme.Pink : null, "pairs-switch"))
        {
            if (Ui.SwitchRow("Pair with people in Entwine",
                    "Right-click a friend and send a pair request. Once they accept, your plugins share the parts you chose, locked so only you two can read them. It goes through a small mailbox online. Off: Entwine connects to nothing.",
                    ref on))
            {
                Config.PairingEnabled = on;
                Config.Save();
                plugin.Deformer.Refresh();
            }

            // One word on the connection, and more only when something is wrong. While it is off the switch says it all.
            switch (state)
            {
                case MailboxState.Off:
                    break;
                case MailboxState.BadAddress:
                    Status("address", Theme.Bad, "The mailbox address must start with https://.");
                    break;
                case MailboxState.Asking:
                    Ui.Pill("connecting", Theme.Warn, "Looking for the mailbox.", framed: false);
                    break;
                case MailboxState.Reachable when pairing.Identity.Length == 0:
                    Status("connected", Theme.Good, "Log in with a character to pair.");
                    break;
                case MailboxState.Reachable:
                    Ui.Pill("connected", Theme.Good, "Changes reach your pairs right away.", framed: false);
                    DrawOnline(pairing);
                    break;
                default:
                    Status("no answer", Theme.Bad, "Can't reach the mailbox. Entwine keeps trying.");
                    break;
            }

            if (on)
            {
                Ui.RowLine();
                DrawPairsCompanionsRow();
            }
        }

        Ui.EndCard();

        if (Config.PairingEnabled)
        {
            DrawPairWithSomeone(pairing);
            DrawRequests(pairing);
        }

        DrawPairList(pairing);
        DrawAutoPairs(pairing);
        DrawMailbox(pairing, state);
    }

    private static readonly string[] AtOnce = ["1 at once", "2 at once", "3 at once", "4 at once"];

    /// <summary> One line: whether the pairs' companions show here, and how many at once. </summary>
    private void DrawPairsCompanionsRow()
    {
        var show = Config.ShowPairsCompanions;
        var most = Math.Clamp(Config.PairsCompanionsMost, 1, AtOnce.Length);
        var choice = 110f * S;
        var gap = 10f * S;
        Ui.BeginRow("Show my pairs' companions",
            "Shows the companions your pairs nearby have out. You may touch them as their owner allows. Only a few show at once. Hide one on the Companions tab.",
            choice + gap + Ui.SwitchSize.X);
        ImGui.SetNextItemWidth(choice);
        ImGui.BeginDisabled(!show);
        if (ImGui.BeginCombo("##most", AtOnce[most - 1]))
        {
            for (var i = 0; i < AtOnce.Length; i++)
            {
                if (ImGui.Selectable(AtOnce[i], i == most - 1) && i != most - 1)
                {
                    Config.PairsCompanionsMost = i + 1;
                    Config.Save();
                    plugin.Companions.AskReplan();
                }
            }

            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip("How many of your pairs' companions show at once.");

        ImGui.SameLine(0f, gap);
        if (Ui.Switch("##show", ref show))
        {
            Config.ShowPairsCompanions = show;
            Config.Save();
            plugin.Companions.AskReplan();
            FileLog.Write(show ? "companions: your pairs' companions show again" : "companions: your pairs' companions do not show from now");
        }

        Ui.EndRow();
    }

    /// <summary> Beside "Connected", small: how many Entwine users have pairing on right now. Nothing when the mailbox does not say. </summary>
    private static void DrawOnline(PairService pairing)
    {
        if (pairing.Online is not { } count)
            return;

        ImGui.SameLine(0f, 8f * S);
        ImGui.TextColored(Theme.Faint, $"{count} online");
        if (ImGui.IsItemHovered())
            Ui.Tooltip("Entwine users with pairing on right now, you included. Counted without names.");
    }

    // ---- requests, and being found ----

    private void DrawRequests(PairService pairing)
    {
        if (!Ui.BeginCard("requests"))
        {
            Ui.EndCard();
            return;
        }

        var take = Config.AcceptPairRequests;
        if (Ui.SwitchRow("Accept pair requests",
                "Players near you can right-click you and send a pair request. You get Accept and Decline. To notice requests, Entwine asks the mailbox about players near you, so the mailbox could tell who is near you.",
                ref take))
        {
            Config.AcceptPairRequests = take;
            Config.Save();
        }

        var find = Config.Findable;
        if (Ui.SwitchRow("Let nearby Entwine users find me",
                "Others nearby with this on see you in their list, and you see them. Anyone who knows your name could look up that you use Entwine.",
                ref find))
        {
            Config.Findable = find;
            Config.Save();
        }

        DrawAutoPairSwitch(pairing);

        if (Config.Findable)
        {
            Ui.RowLine();
            DrawFound(pairing);
        }

        Ui.EndCard();
    }

    /// <summary> The auto-pair switch, and while it is on, one quiet line on which sync plugin it goes by. </summary>
    private void DrawAutoPairSwitch(PairService pairing)
    {
        // Which sync plugins are there is asked over IPC, from this thread, a few seconds apart.
        pairing.LookForSyncPlugins();
        var found = pairing.SyncPluginsFound;
        var foundText = found.Count == 0 ? "No sync plugin was found right now." : $"Found: {string.Join(", ", found)}.";

        var auto = Config.AutoPair;
        if (Ui.SwitchRow("Auto-pair with people my sync plugin syncs me with",
                "People Lightless, Snowcloak or PlayerSync syncs you with can pair here too, if they also have this on. Each of you accepts once. "
                + "Nobody is paired without your Accept, so only accept people you expect. Off removes all auto-pairs. " + foundText,
                ref auto))
            pairing.SetAutoPair(auto);

        if (!Config.AutoPair)
            return;

        // Close under the switch it belongs to.
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() - 6f * S);
        if (found.Count == 0)
        {
            ImGui.TextColored(Theme.Warn, "No sync plugin found: auto-pair needs Lightless, Snowcloak or PlayerSync.");
            return;
        }

        var nearby = pairing.AutoNearby;
        ImGui.TextColored(Theme.Faint, nearby == 0 ? $"Through {string.Join(", ", found)}." : $"Through {string.Join(", ", found)}: {Words.Count(nearby, "synced player")} near you.");
    }

    /// <summary> The players nearby who can be found, each with a button to ask them to pair. </summary>
    private void DrawFound(PairService pairing)
    {
        ImGui.TextColored(Theme.Muted, "Nearby with Entwine");
        var found = pairing.Found;
        if (found.Count == 0)
        {
            Ui.Help(pairing.Identity.Length == 0 ? "Log in with a character first." : "Nobody near you lets themselves be found right now.");
            return;
        }

        var label = "Ask to pair";
        var width = Ui.ButtonWidth(label, FontAwesomeIcon.UserPlus);
        for (var i = 0; i < found.Count; i++)
        {
            var player = found[i];
            ImGui.PushID(i);
            var paired = pairing.IsPaired(player.Identity);
            Ui.Dot(paired ? Theme.Blue : Theme.Pink);
            ImGui.SameLine(0f, 7f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(player.Name);
            if (player.WorldName.Length > 0)
            {
                ImGui.SameLine(0f, 6f * S);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Faint, player.WorldName);
            }

            if (paired)
            {
                ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.PillWidth("Paired"));
                Ui.Pill("Paired", Theme.Blue, $"You and {player.Name} are paired.");
                ImGui.PopID();
                continue;
            }

            var seen = pairing.NearbyOf(player.Identity);
            var why = string.Empty;
            var can = player.TakesRequests && seen is { } them && pairing.CanAsk(them, out why);
            if (!player.TakesRequests)
                why = $"{player.Name} has pair requests switched off.";

            ImGui.SameLine(ImGui.GetContentRegionMax().X - width);
            ImGui.BeginDisabled(!can);
            if (Ui.Button(label, FontAwesomeIcon.UserPlus, tooltip: can ? $"Send {player.Name} a pair request." : why) && seen is { } asked)
                plugin.Prompts.Ask(asked);
            ImGui.EndDisabled();
            ImGui.PopID();
        }
    }

    // ---- pairing with somebody ----

    private void DrawPairWithSomeone(PairService pairing)
    {
        var session = pairing.Session;
        var accent = session?.Stage switch
        {
            null => (Vector4?)null,
            PairingStage.Failed => Theme.Bad,
            PairingStage.Compare => Theme.Blend(0.5f),
            _ => Theme.Blue,
        };

        if (!Ui.BeginCard("pairwith", accent, "pairs-pairwith"))
        {
            Ui.EndCard();
            return;
        }

        if (session == null)
        {
            Ui.Heading(FontAwesomeIcon.UserPlus, "Pair with someone");
            Ui.Help("Right-click someone nearby and choose Send Entwine Pair Request, or target them and press Pair.");

            var candidate = pairing.Candidate(out var why);

            // Somebody the user is paired with already: their name and "Paired", as in the lists below, and no button.
            var friend = candidate == null ? pairing.PairedTarget() : null;
            var label = "Pair";
            var width = Ui.ButtonWidth(label, FontAwesomeIcon.Link);
            ImGui.AlignTextToFramePadding();
            if ((candidate ?? friend) is { } them)
            {
                Ui.Dot(Theme.Blue);
                ImGui.SameLine(0f, 7f * S);
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(them.Name);
                if (them.WorldName.Length > 0)
                {
                    ImGui.SameLine(0f, 6f * S);
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(Theme.Faint, them.WorldName);
                }
            }
            else
            {
                Ui.Dot(Theme.Faint);
                ImGui.SameLine(0f, 7f * S);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Muted, why);
            }

            if (friend is { } paired)
            {
                ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.PillWidth("Paired"));
                Ui.Pill("Paired", Theme.Blue, $"You and {paired.Name} are paired.");
            }
            else
            {
                ImGui.SameLine(ImGui.GetContentRegionMax().X - width);
                ImGui.BeginDisabled(candidate == null);
                if (Ui.Button(label, FontAwesomeIcon.Link, primary: candidate != null))
                    pairing.StartPairing();
                ImGui.EndDisabled();
            }

            // For a minute after a pair is made, a word that it worked, unless the row above says so already.
            if (pairing.JustPaired.Length > 0 && Environment.TickCount64 - pairing.JustPairedAt < 60_000 && friend?.Name != pairing.JustPaired)
                Status("paired", Theme.Good, $"You and {pairing.JustPaired} are paired.");
        }
        else
        {
            var name = session.TheirName;
            switch (session.Stage)
            {
                case PairingStage.Failed:
                    Ui.Heading(FontAwesomeIcon.ExclamationTriangle, $"Pairing with {name} did not work");
                    Ui.Wrapped(session.Problem, Theme.Text);
                    if (Ui.Button("OK"))
                        pairing.CancelPairing();
                    break;

                case var _ when session.Auto:
                    Ui.Heading(FontAwesomeIcon.HourglassHalf, $"Auto-pairing with {name}{Dots()}");
                    // Only the side whose name comes first is ever kept waiting: the other accepted after it.
                    Ui.Wrapped(AutoPairs.Asks(session.Mine, session.Theirs) && session.Stage is PairingStage.Starting or PairingStage.WaitingForThem
                        ? $"You accepted. Waiting for {name}, up to three minutes."
                        : "You both accepted. One moment.");
                    if (Ui.Button("Cancel", FontAwesomeIcon.Times))
                        pairing.CancelPairing();
                    break;

                default:
                    Ui.Heading(FontAwesomeIcon.HourglassHalf, $"Pairing with {name}{Dots()}");
                    Ui.Wrapped(session.Stage == PairingStage.WaitingForThem || session.Stage == PairingStage.Starting
                        ? $"Asked {name}. Waiting for them to accept, up to three minutes."
                        : "Found each other. One moment.");
                    if (Ui.Button("Cancel", FontAwesomeIcon.Times))
                        pairing.CancelPairing();
                    break;
            }
        }

        Ui.EndCard();
    }

    /// <summary> One to three dots that come and go, to show that something is still going on. </summary>
    private static string Dots() => new('.', 1 + (int)(Environment.TickCount64 / 500 % 3));

    // ---- the people paired with ----

    private void DrawPairList(PairService pairing)
    {
        // Auto-pairs have a group of their own, below.
        var links = (Config.Links ?? []).FindAll(link => !link.Auto);
        if (!Ui.BeginCard("pairlist", mark: "pairs-list"))
        {
            Ui.EndCard();
            return;
        }

        Ui.Heading(FontAwesomeIcon.UserFriends, links.Count == 0 ? "Your pairs" : $"Your pairs ({links.Count})");
        if (links.Count == 0)
        {
            Ui.Wrapped(Config.PairingEnabled ? "Nobody yet." : "Nobody yet. Turn on pairing above first.");
        }
        else if (!Config.PairingEnabled)
        {
            Ui.Help("Pairing is off: nothing goes to or comes from them. They stay on the list.");
        }

        for (var i = 0; i < links.Count; i++)
        {
            if (i > 0)
                Ui.RowLine();
            DrawPairRow(pairing, links[i], i);
        }

        Ui.EndCard();
    }

    /// <summary> The pairs auto-pairing made, folded away under their own title; only there while there are some. </summary>
    private void DrawAutoPairs(PairService pairing)
    {
        var links = (Config.Links ?? []).FindAll(link => link.Auto);
        if (links.Count == 0)
            return;

        if (BeginFold("autopairs", FontAwesomeIcon.Sync, $"Auto-paired ({links.Count})", ref showAutoPairs))
        {
            ImGui.TextColored(Theme.Muted, "Paired through your sync plugin.");
            Ui.Help("Paired because your sync plugin syncs you and you both accepted. The switch pauses one. A removed one stays away until you turn auto-pair off and on.");
            for (var i = 0; i < links.Count; i++)
            {
                Ui.RowLine();
                DrawPairRow(pairing, links[i], 1000 + i);
            }
        }

        Ui.EndCard();
    }

    private void DrawPairRow(PairService pairing, PairLink link, int index)
    {
        ImGui.PushID(index);
        var active = Config.PairingEnabled;
        var mineNow = active && pairing.Identity.Length > 0 && link.IsFor(pairing.Identity);
        var here = mineNow && pairing.IsHere(link);
        var status = pairing.StatusOf(link);

        Ui.Dot(here ? Theme.Blue : Theme.Faint);
        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(mineNow ? Theme.Text : Theme.Muted, link.Name.Length > 0 ? link.Name : link.Identity);
        if (link.World.Length > 0)
        {
            ImGui.SameLine(0f, 6f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, link.World);
        }

        // What is going on with this pair, in one word; the rest when the mouse rests on it.
        string pill, tip;
        Vector4 colour;
        if (!active)
        {
            (pill, colour, tip) = ("paused", Theme.Faint, "Pairing is switched off.");
        }
        else if (!mineNow)
        {
            var whose = link.Mine.Split('@')[0];
            (pill, colour, tip) = pairing.Identity.Length == 0
                ? ("logged out", Theme.Faint, "Log in to carry on with this pair.")
                : ("other character", Theme.Faint, $"Paired as {whose}. It counts while you play that character.");
        }
        else if (status.Problem.Length > 0)
        {
            (pill, colour, tip) = ("problem", Theme.Warn, status.Problem);
        }
        else if (here && !string.IsNullOrEmpty(status.Received))
        {
            (pill, colour, tip) = Config.AcceptFromPairs
                ? ("linked", Theme.Blue, "Nearby. Their parts are in use.")
                : ("not used", Theme.Muted, "Nearby, but using pairs' setups is off (Sharing page).");
        }
        else if (here)
        {
            (pill, colour, tip) = ("here", Theme.Muted, !Config.AcceptFromPairs
                ? "Nearby. Using pairs' setups is off (Sharing page)."
                : status.Received == null ? "Nearby. Their setup is on its way." : "Nearby. They share nothing with you.");
        }
        else
        {
            (pill, colour, tip) = ("away", Theme.Faint, status.Published
                ? "Not nearby. Your setup waits for when you meet."
                : "Not nearby.");
        }

        // For a moment after something went to this pair or came from them, the word says that instead.
        if (mineNow && status.Problem.Length == 0)
        {
            var tick = Environment.TickCount64;
            var sent = SyncFeedback.Strength(status.PublishedAt, tick);
            var got = SyncFeedback.Strength(status.ReceivedAt, tick);
            if (got > 0f && (sent <= 0f || status.ReceivedAt >= status.PublishedAt))
                (pill, colour, tip) = ("received", Theme.Blue with { W = 0.45f + 0.55f * got }, "Their setup just arrived.");
            else if (sent > 0f)
                (pill, colour, tip) = ("sent", Theme.Pink with { W = 0.45f + 0.55f * sent }, link.Share ? "Your setup just went to them." : "They were just told you share nothing.");
        }

        var right = ImGui.GetContentRegionMax().X;
        var side = ImGui.GetFrameHeight();
        var switchWidth = Ui.SwitchSize.X;
        var gap = 10f * S;
        var pillWidth = Ui.PillWidth(pill);

        ImGui.SameLine(right - side - gap - switchWidth - gap - pillWidth);
        Ui.Pill(pill, colour, tip);

        ImGui.SameLine(right - side - gap - switchWidth);
        var share = link.Share;
        if (Ui.Switch("##share", ref share))
            pairing.SetShare(link, share);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(link.Auto
                ? link.Share ? "They get your setup. Off pauses it; you still get theirs." : "Paused: they get nothing from you."
                : link.Share ? "They get your setup. Off stops it; you still get theirs." : "They get nothing from you.");

        ImGui.SameLine(right - side);
        var now = Environment.TickCount64;
        var armed = ReferenceEquals(removeArmed, link) && now - removeArmedAt < 4000;
        if (Ui.IconButton("##remove", armed ? FontAwesomeIcon.Check : FontAwesomeIcon.TrashAlt,
                armed
                    ? link.Auto ? "Click again to remove. It stays away until you turn auto-pair off and on." : "Click again to remove this pair."
                    : link.Auto ? "Remove this auto-pair." : "Remove this pair.",
                armed ? Theme.Bad : null))
        {
            if (armed)
            {
                pairing.Remove(link);
                removeArmed = null;
            }
            else
            {
                removeArmed = link;
                removeArmedAt = now;
            }
        }

        ImGui.PopID();
    }

    // ---- the mailbox ----

    private void DrawMailbox(PairService pairing, MailboxState state)
    {
        if (BeginFold("mailbox", FontAwesomeIcon.Envelope, "The mailbox", ref showMailbox))
        {
            Ui.Wrapped("A small server that holds locked setups until your pair picks them up. Leave the address as it is.");

            if (!mailboxEditing)
                mailboxText = Config.MailboxUrl;

            var reset = "Default";
            var check = "Check";
            var buttons = Ui.ButtonWidth(reset, FontAwesomeIcon.Undo) + Ui.ButtonWidth(check, FontAwesomeIcon.Sync) + ImGui.GetStyle().ItemSpacing.X * 2f;
            ImGui.SetNextItemWidth(MathF.Max(120f * S, ImGui.GetContentRegionAvail().X - buttons));
            ImGui.InputTextWithHint("##address", "https://", ref mailboxText, 200);
            mailboxEditing = ImGui.IsItemActive();
            if (ImGui.IsItemDeactivatedAfterEdit())
                SetMailbox(mailboxText);

            ImGui.SameLine();
            if (Ui.Button(reset, FontAwesomeIcon.Undo, tooltip: "Back to Entwine's own mailbox."))
                SetMailbox(HttpMailbox.DefaultAddress);

            ImGui.SameLine();
            ImGui.BeginDisabled(!pairing.Running);
            if (Ui.Button(check, FontAwesomeIcon.Sync, tooltip: "Ask the mailbox whether it is there."))
                pairing.Knock();
            ImGui.EndDisabled();

            if (state == MailboxState.BadAddress)
                Ui.Wrapped("That address won't work. It must start with https://.", Theme.Bad);

            Ui.RowLine();
            ImGui.TextColored(Theme.Muted, "What the mailbox gets to see");
            Bullet("Locked boxes it can't open. It is never told a name.");
            Bullet("Your IP address, as any website does, and when you read or write.");
            Bullet("With pair requests, being found or auto-pair on: lookups for players near you. These come from names, so whoever runs the mailbox and has a list of names could tell who is near you.");
            Bullet("While pairing is on: a random number about once a minute, to count who is online. Kept a few minutes, in memory.");
            Bullet("Nothing at all while pairing is off.");
        }

        Ui.EndCard();
    }

    private void SetMailbox(string text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0)
            text = HttpMailbox.DefaultAddress;

        mailboxText = text;
        if (string.Equals(Config.MailboxUrl, text, StringComparison.Ordinal))
            return;

        Config.MailboxUrl = text;
        Config.Save();
    }
}
