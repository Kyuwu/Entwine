using System;
using System.Collections.Generic;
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
    private bool showMoreWays;
    private bool showAddress;
    private int onlineShown = -1;
    private string onlineText = string.Empty;

    /// <summary> For the offline checks: the word on each pair's pill, as the list was last drawn. </summary>
    internal static readonly List<string> PairPillsSeen = [];

    /// <summary> For the offline checks: whether the line on pair requests being off was drawn last time. </summary>
    internal static bool RequestsOffShown;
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
                    "You and a friend share your setups through a locked mailbox online. Off: Entwine connects to nothing.",
                    ref on))
            {
                Config.PairingEnabled = on;
                Config.Save();
                plugin.Deformer.Refresh();
            }

            switch (state)
            {
                case MailboxState.Off:
                    Ui.Wrapped("Turn this on, then right-click a friend and pick Send Entwine Pair Request. They need pairing on too.");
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
                    DrawOnline(pairing.Online);
                    break;
                default:
                    Status("no answer", Theme.Bad, "Can't reach the mailbox. Entwine keeps trying.");
                    break;
            }

            RequestsOffShown = on && !Config.AcceptPairRequests;
            if (RequestsOffShown)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Faint, "Pair requests are off, so friends can't ask you.");
                ImGui.SameLine();
                if (Ui.Button("Turn on", FontAwesomeIcon.UserPlus, tooltip: "Lets players near you send you a pair request."))
                {
                    Config.AcceptPairRequests = true;
                    Config.Save();
                }
            }
        }

        Ui.EndCard();

        if (Config.PairingEnabled)
            DrawPairWithSomeone(pairing);

        DrawPairList(pairing);
        DrawAutoPairs(pairing);
        DrawMoreWays(pairing);
        DrawSharing();
        DrawMailbox(pairing, state);
    }

    /// <summary> Beside "Connected": how many Entwine users have pairing on right now. </summary>
    private void DrawOnline(int? online)
    {
        if (online is not { } count)
            return;

        if (count != onlineShown)
        {
            onlineShown = count;
            onlineText = count == 1 ? "1 person has pairing on right now." : $"{count} people have pairing on right now.";
        }

        ImGui.SameLine(0f, 8f * S);
        ImGui.TextColored(Theme.Faint, onlineText);
        if (ImGui.IsItemHovered())
            Ui.Tooltip("Entwine users with pairing on right now, you included. Counted without names.");
    }

    /// <summary> Folded shut: pair requests from others, being found nearby, and auto-pair through a sync plugin. </summary>
    private void DrawMoreWays(PairService pairing)
    {
        if (!BeginFold("requests", FontAwesomeIcon.UserPlus, "More ways to pair", ref showMoreWays, "pairs-more"))
        {
            Ui.EndCard();
            return;
        }

        var take = Config.AcceptPairRequests;
        if (Ui.SwitchRow("Accept pair requests",
                "Players near you can send you a pair request. For that, Entwine asks the mailbox who is near you.",
                ref take))
        {
            Config.AcceptPairRequests = take;
            Config.Save();
        }

        var find = Config.Findable;
        if (Ui.SwitchRow("Let nearby Entwine users find me",
                "Others nearby with this on see you in their list, and you them.\nAnyone who knows your name could look up, from anywhere, that you use Entwine and roughly when you're online.",
                ref find))
        {
            Config.Findable = find;
            Config.Save();
        }

        DrawAutoPairSwitch(pairing);

        if (Config.Findable && Config.PairingEnabled)
        {
            Ui.RowLine();
            DrawFound(pairing);
        }

        Ui.EndCard();
    }

    /// <summary> The auto-pair switch, and while it is on, one quiet line on which sync plugin it goes by. </summary>
    private void DrawAutoPairSwitch(PairService pairing)
    {
        pairing.LookForSyncPlugins();
        var found = pairing.SyncPluginsFound;
        var foundText = found.Count == 0 ? "No sync plugin was found right now." : $"Found: {string.Join(", ", found)}.";

        var auto = Config.AutoPair;
        if (Ui.SwitchRow("Auto-pair with people my sync plugin syncs me with",
                "People Lightless, Snowcloak or PlayerSync syncs you with can pair here too. Each of you accepts once: only people you expect.\n"
                + "Off removes all auto-pairs. " + foundText,
                ref auto))
            pairing.SetAutoPair(auto);

        if (!Config.AutoPair)
            return;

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

    private void DrawPairList(PairService pairing)
    {
        var links = (Config.Links ?? []).FindAll(link => !link.Auto);
        if (!Ui.BeginCard("pairlist", mark: "pairs-list"))
        {
            Ui.EndCard();
            return;
        }

        PairPillsSeen.Clear();
        Ui.Heading(FontAwesomeIcon.UserFriends, links.Count == 0 ? "Your pairs" : $"Your pairs ({links.Count})");
        if (links.Count == 0)
        {
            Ui.Wrapped(Config.PairingEnabled ? "Nobody yet." : "Nobody yet. Turn on pairing above first.");
        }
        else if (!Config.PairingEnabled)
        {
            Ui.Help("Pairing is off: nothing goes to or comes from them. They stay on the list.");
        }

        DrawPairRows(pairing, links, 0, ref pairsPage, ref pairsFind, lineFirst: false);
        Ui.EndCard();
    }

    /// <summary> How many pairs a list shows at once; more than that and it gets pages and a box to find one. </summary>
    internal const int PairsPerPage = 8;

    private int pairsPage;
    private int autoPage;
    private string pairsFind = string.Empty;
    private string autoFind = string.Empty;
    private readonly List<PairLink> pairsShown = new();

    /// <summary> For the offline checks: the names of the pairs the list drew last, and the words of its page turner. </summary>
    internal static readonly List<string> PairRowsSeen = new();

    /// <summary> A list of pairs a page at a time: those nearby first, and once there is more than a page a box to find one by name, with the page turner under the rows. </summary>
    private void DrawPairRows(PairService pairing, List<PairLink> links, int idBase, ref int pageAt, ref string find, bool lineFirst)
    {
        var many = links.Count > PairsPerPage;
        if (!many)
            find = string.Empty;

        ImGui.PushID(idBase);
        if (many)
        {
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
            if (ImGui.InputTextWithHint("##find", "Find one by name or world", ref find, 32))
                pageAt = 0;
        }

        var nearby = Config.PairingEnabled && pairing.Identity.Length > 0;
        pairsShown.Clear();
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var link in links)
            {
                if (find.Length > 0 && !link.Name.Contains(find, StringComparison.OrdinalIgnoreCase) && !link.World.Contains(find, StringComparison.OrdinalIgnoreCase))
                    continue;

                var here = nearby && link.IsFor(pairing.Identity) && pairing.IsHere(link);
                if (here == (pass == 0))
                    pairsShown.Add(link);
            }
        }

        ImGui.PopID();
        if (pairsShown.Count == 0 && links.Count > 0)
        {
            ImGui.TextColored(Theme.Muted, "Nobody found.");
            return;
        }

        var (from, to) = Ui.PageOf(ref pageAt, pairsShown.Count, PairsPerPage);
        PairRowsSeen.Clear();
        for (var i = from; i < to; i++)
        {
            if (i > from || lineFirst || many)
                Ui.RowLine();
            DrawPairRow(pairing, pairsShown[i], idBase + i);
            PairRowsSeen.Add(pairsShown[i].Name);
        }

        if (pairsShown.Count > PairsPerPage)
        {
            Ui.RowLine();
            ImGui.PushID(idBase);
            Ui.Pager(ref pageAt, pairsShown.Count, PairsPerPage);
            ImGui.PopID();
        }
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
            Ui.Help("Paired through your sync plugin. A removed one stays away until auto-pair goes off and on.");
            DrawPairRows(pairing, links, 1000, ref autoPage, ref autoFind, lineFirst: true);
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

        string pill, tip;
        Vector4 colour;
        if (!active)
        {
            (pill, colour, tip) = ("Paused", Theme.Faint, "Pairing is switched off.");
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
            (pill, colour, tip) = ("Ready", Theme.Blue, "Nearby, and their setup is here.");
        }
        else if (here)
        {
            (pill, colour, tip) = ("Nearby", Theme.Muted, status.Received == null ? "Nearby. Their setup is on its way." : "Nearby. They share nothing with you.");
        }
        else
        {
            (pill, colour, tip) = ("Not nearby", Theme.Faint, status.Published
                ? "Your setup waits for when you meet."
                : "Not near you right now.");
        }

        if (mineNow && status.Problem.Length == 0)
        {
            var tick = Environment.TickCount64;
            var sent = SyncFeedback.Strength(status.PublishedAt, tick);
            var got = SyncFeedback.Strength(status.ReceivedAt, tick);
            if (got > 0f && (sent <= 0f || status.ReceivedAt >= status.PublishedAt))
                (pill, colour, tip) = ("received", Theme.Blue with { W = 0.45f + 0.55f * got }, "Their setup just arrived.");
            else if (sent > 0f)
                (pill, colour, tip) = ("sent", Theme.Pink with { W = 0.45f + 0.55f * sent },  "Your setup just went to them.");
        }

        var now = Environment.TickCount64;
        var armed = ReferenceEquals(removeArmed, link) && now - removeArmedAt < 4000;
        const string really = "Remove?";
        var right = ImGui.GetContentRegionMax().X;
        var side = armed ? Ui.ButtonWidth(really) : ImGui.GetFrameHeight();
        var gap = 10f * S;
        var pillWidth = Ui.PillWidth(pill);

        ImGui.SameLine(right - side - gap - pillWidth);
        Ui.Pill(pill, colour, tip);
        if (PairPillsSeen.Count < 64)
            PairPillsSeen.Add(pill);

        ImGui.SameLine(right - side);
        var removing = armed
            ? Ui.Button(really, tooltip: link.Auto ? "Click again to remove. It stays away until you turn auto-pair off and on." : "Click again to remove this pair.")
            : Ui.IconButton("##remove", FontAwesomeIcon.TrashAlt, link.Auto ? "Remove this auto-pair." : "Remove this pair.");
        if (removing)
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

    private void DrawMailbox(PairService pairing, MailboxState state)
    {
        if (BeginFold("mailbox", FontAwesomeIcon.Envelope, "Privacy and the mailbox", ref showMailbox))
        {
            Ui.Wrapped("A small server holds locked setups until your pair picks them up.");
            ImGui.TextColored(Theme.Muted, "What the mailbox gets to see");
            Bullet("Locked boxes it can't open. It is never told a name.");
            Bullet("Your IP address, as any website does, and when you read or write.");
            Bullet("With pair requests, being found or auto-pair on: lookups for players near you. These come from names, so whoever runs the mailbox and has a list of names could tell who is near you.");
            Bullet("While pairing is on: a random number about once a minute, to count who is online. Kept a few minutes, in memory.");
            Bullet("Nothing at all while pairing is off.");

            Ui.RowLine();
            var custom = !string.Equals(Config.MailboxUrl, HttpMailbox.DefaultAddress, StringComparison.Ordinal);
            if (showAddress || custom || state == MailboxState.BadAddress)
                DrawAddress(pairing, state);
            else if (Ui.Button("Use another mailbox...", FontAwesomeIcon.Server, tooltip: "Only if you run your own. Most players keep Entwine's own."))
                showAddress = true;
        }

        Ui.EndCard();
    }

    /// <summary> The mailbox's address, with a way back to Entwine's own and a button to try it. </summary>
    private void DrawAddress(PairService pairing, MailboxState state)
    {
        ImGui.TextColored(Theme.Muted, "Mailbox address");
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
        {
            SetMailbox(HttpMailbox.DefaultAddress);
            showAddress = false;
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(!pairing.Running);
        if (Ui.Button(check, FontAwesomeIcon.Sync, tooltip: "Ask the mailbox whether it is there."))
            pairing.Knock();
        ImGui.EndDisabled();

        if (state == MailboxState.BadAddress)
            Ui.Wrapped("That address won't work. It must start with https://.", Theme.Bad);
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
