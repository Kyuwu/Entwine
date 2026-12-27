using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> The Overview tab: who is here right now and what each does with the user, in plain words, with a button where something can be fixed. Nothing to set up. </summary>
internal sealed partial class MainWindow
{

    /// <summary> The line on who was taken out, made again only when the list changes. </summary>
    private string leftOutWords = string.Empty;
    private int leftOutSeen = -1;

    private static readonly string[] Numbers = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"];

    /// <summary> Words made once and kept, so drawing a frame makes no new text. </summary>
    private readonly Phrases phrases = new();

    /// <summary> The line-up's nudges under each card that has them open, by name. </summary>
    private readonly Dictionary<string, LineUpNudges> cardNudges = new(StringComparer.Ordinal);

    /// <summary> Pairing was switched on by "Pair with" and asks the one targeted as soon as it runs: their name, and when. </summary>
    private string pairWhenReady = string.Empty;
    private long pairWhenReadyAt;

    /// <summary> For the offline checks only: while not null, the tab writes here what it showed. </summary>
    internal static OverviewSeen? OverviewSeenNow { get; set; }

    /// <summary> What the Overview tab drew in one frame. </summary>
    internal sealed class OverviewSeen
    {
        public bool PairCard, Empty;

        /// <summary> Where the middle of Add someone was drawn. </summary>
        public Vector2 AddAt;
        public string PairButton = string.Empty, PairLine = string.Empty, EmptyLine = string.Empty, LeftOut = string.Empty;
        public readonly List<CardSeen> Cards = new();

        /// <summary> One card: its name, pills, rows (label, words, button), why nothing goes in, what is free, and its buttons. </summary>
        internal sealed class CardSeen
        {
            public string Name = string.Empty, Line = string.Empty, Why = string.Empty, WhyButton = string.Empty, Free = string.Empty, Warning = string.Empty;
            public bool Own, Edit, Close, Tools, PillOpensBody;
            public readonly List<string> Pills = new();
            public readonly List<(string Label, string Status, string Button)> Rows = new();
        }
    }

    /// <summary> For the guide: the first pair's card this frame was noted already, and the card being drawn is that one, so its rows are noted too. </summary>
    private bool pairCardMarked, markingRows;

    private void DrawOverviewTab()
    {
        var deformer = plugin.Deformer;
        var seen = OverviewSeenNow;
        pairCardMarked = false;
        lock (deformer.Gate)
        {
            var scene = deformer.Scene;
            var own = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            DrawBarPair();

            if (!HasPairs())
                DrawPairCard(seen);

            if (Plugin.ObjectTable.LocalPlayer?.Name.TextValue is { Length: > 0 } local)
                DrawOwnCard(local, own, seen);

            SceneMember? remove = null;
            var others = 0;
            for (var i = 0; i < scene.Count; i++)
            {
                if (ReferenceEquals(scene[i], own))
                    continue;

                others++;
                ImGui.PushID(i);
                if (DrawPersonCard(scene[i], own, seen))
                    remove = scene[i];
                ImGui.PopID();
            }

            if (remove is { FromCompanion: true } && plugin.Companions != null)
                plugin.Companions.AskDismiss(remove.Name);
            else if (remove != null)
                deformer.Remove(remove, byUser: true);

            if (others == 0)
                DrawNobodyClose(seen);
            DrawAddSomeone(deformer, centred: others == 0, seen);

            if (deformer.LeftOutOfParty.Count > 0)
            {
                ImGui.Spacing();
                ImGui.AlignTextToFramePadding();
                ImGui.PushTextWrapPos(ImGui.GetContentRegionAvail().X - 110f * Theme.Scale);
                if (leftOutSeen != deformer.LeftOutChanges)
                    (leftOutSeen, leftOutWords) = (deformer.LeftOutChanges, $"Left out because you took them out: {string.Join(", ", deformer.LeftOutOfParty)}");
                ImGui.TextColored(Theme.Muted, leftOutWords);
                if (seen != null)
                    seen.LeftOut = leftOutWords;
                ImGui.PopTextWrapPos();
                ImGui.SameLine();
                if (Ui.Button("Bring back", FontAwesomeIcon.Undo))
                    deformer.BringBackParty();
            }
        }
    }

    /// <summary> The same colour a role has in What I do on Body. </summary>
    private static Vector4 RoleColour(PlayRole role) => Ui.RoleColour((int)PlayRoles.Effective(role) - (int)PlayRole.Touch);

    /// <summary> With pairs already: "Pair with Kio Aster" while a player with Entwine who is not paired yet is targeted, or what became of the request. Nothing otherwise. </summary>
    private void DrawBarPair()
    {
        var pairing = plugin.Pairing;
        if (!Config.PairingEnabled || !pairing.Running || Plugin.Targets.Target == null || !HasPairs())
            return;

        if (pairing.Session is { } session)
        {
            if (session.Auto)
                return;

            ImGui.AlignTextToFramePadding();
            var line = session.Stage == PairingStage.Failed ? session.Problem : phrases.Get(21, session.TheirName, string.Empty, static (a, _) => $"Asked {a}. Waiting for them to accept.");
            ImGui.TextColored(session.Stage == PairingStage.Failed ? Theme.Warn : Theme.Blue, Ui.Fit(line, ImGui.GetContentRegionAvail().X * 0.6f));
            ImGui.SameLine();
            if (Ui.Button(session.Stage == PairingStage.Failed ? "OK###bar-pair" : "Cancel###bar-pair"))
                pairing.CancelPairing();
            return;
        }

        if (pairing.Candidate(out _) is not { } candidate)
            return;

        var label = phrases.Get(60, candidate.Name, string.Empty, static (a, _) => $"Pair with {a}###bar-pair");
        if (Ui.Button(label, FontAwesomeIcon.Link, tooltip: "Sends them a pair request. They need Entwine with pairing on too."))
            PairWith(candidate, candidate.Name);
    }

    /// <summary> True when the user has a pair in Entwine, or a pair's setup came through a sync plugin. </summary>
    private bool HasPairs()
    {
        var pairing = plugin.Pairing;
        foreach (var link in Config.Links ?? [])
        {
            if (!Config.Rests(link) && (pairing.Identity.Length == 0 || link.IsFor(pairing.Identity)))
                return true;
        }

        foreach (var member in plugin.Deformer.Scene)
        {
            if (member.Source == SetupSource.Pair)
                return true;
        }

        return false;
    }

    /// <summary> While the user has no pairs: the way to the first one, right here, and a companion as the other way. </summary>
    private void DrawPairCard(OverviewSeen? seen)
    {
        var scale = Theme.Scale;
        var pairing = plugin.Pairing;
        if (!Ui.BeginCard("pair-first", Theme.Blue, "overview-pair"))
        {
            Ui.EndCard();
            return;
        }

        Ui.Heading(FontAwesomeIcon.UserPlus, "Pair with a friend");
        var on = Config.PairingEnabled;
        if (Ui.SwitchRow("Pairing", "Pairs share their setup with each other, so you see the same. Off: Entwine connects to nothing.", ref on))
            SetPairing(on);

        var session = pairing.Session;
        var target = Pick.Target();
        var targetName = target is { } t && Pick.HasCharacterModel(t) && t.Name.TextValue is { } who && who != plugin.Deformer.LocalName ? who : string.Empty;
        var why = string.Empty;
        var candidate = Config.PairingEnabled ? pairing.Candidate(out why) : null;
        TryPairWhenReady(candidate);

        string line;
        if (session != null)
        {
            line = session.Stage == PairingStage.Failed ? session.Problem : phrases.Get(21, session.TheirName, string.Empty, static (a, _) => $"Asked {a}. Waiting for them to accept.");
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(session.Stage == PairingStage.Failed ? Theme.Warn : Theme.Blue, line);
            ImGui.SameLine();
            if (Ui.Button(session.Stage == PairingStage.Failed ? "OK" : "Cancel"))
                pairing.CancelPairing();
        }
        else
        {
            var name = candidate?.Name ?? (Config.PairingEnabled ? string.Empty : targetName);
            var waiting = pairWhenReady.Length > 0;
            var label = waiting ? SwitchingOnLabel : name.Length > 0 ? phrases.Get(22, name, string.Empty, static (a, _) => $"Pair with {a}###pair-target") : PairTargetLabel;
            ImGui.BeginDisabled(name.Length == 0 || waiting);
            if (Ui.Button(label, FontAwesomeIcon.Link, primary: name.Length > 0 && !waiting,
                    tooltip: "Sends them a pair request. Turns pairing and Entwine on first when they are off."))
                PairWith(candidate, name);
            ImGui.EndDisabled();
            if (seen != null)
                seen.PairButton = label[..label.IndexOf("###", StringComparison.Ordinal)];

            line = name.Length > 0 ? string.Empty
                : !Config.PairingEnabled || targetName.Length == 0 ? "Target a friend first."
                : !pairing.Running || waiting ? "Connecting..."
                : why;
            if (line.Length > 0)
            {
                ImGui.SameLine(0f, 8f * scale);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Muted, line);
            }
        }

        Ui.Wrapped("They need Entwine with pairing on too.", Theme.Muted);
        if (seen != null)
            (seen.PairCard, seen.PairLine) = (true, line);

        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Blue);
        var more = ImGui.Selectable("More ways to pair", false, ImGuiSelectableFlags.None, new Vector2(ImGui.CalcTextSize("More ways to pair").X, 0f));
        ImGui.PopStyleColor();
        if (more)
            plugin.OpenSettings(SettingsWindow.Page.Pairs);
        if (ImGui.IsItemHovered())
            Ui.Tooltip("Ways to pair are on Pairs. A sync plugin that supports Entwine shares your setup too.");

        if (plugin.Companions != null)
        {
            Ui.RowLine();
            if (Ui.Button("Make a companion", FontAwesomeIcon.Walking, tooltip: "A character of your own, summoned beside you."))
                MakeCompanion();
        }

        Ui.EndCard();
    }

    private const string PairTargetLabel = "Pair with my target###pair-target";
    private const string SwitchingOnLabel = "Switching on...###pair-target";

    /// <summary> Pairing on or off from the card; on also switches Entwine on. </summary>
    private void SetPairing(bool on)
    {
        Config.PairingEnabled = on;
        Config.Save();
        if (on && !Config.Enabled)
            plugin.SetEnabled(true, announce: false);
        plugin.Deformer.Refresh();
        if (!on)
            pairWhenReady = string.Empty;
    }

    /// <summary> Asks the one targeted to pair: at once while pairing runs, or as soon as it does after switching it on. </summary>
    private void PairWith(Pairing.Seen? candidate, string name)
    {
        if (!Config.Enabled)
            plugin.SetEnabled(true, announce: false);
        if (candidate != null)
        {
            plugin.Pairing.StartPairing();
            return;
        }

        if (!Config.PairingEnabled)
            SetPairing(true);
        (pairWhenReady, pairWhenReadyAt) = (name, Environment.TickCount64);
    }

    /// <summary> After "Pair with" switched pairing on: asks as soon as the one targeted can be asked, for up to 30 seconds. </summary>
    private void TryPairWhenReady(Pairing.Seen? candidate)
    {
        if (pairWhenReady.Length == 0)
            return;

        if (Environment.TickCount64 - pairWhenReadyAt > 30_000 || !Config.PairingEnabled)
        {
            pairWhenReady = string.Empty;
            return;
        }

        if (candidate is { } them && them.Name == pairWhenReady && plugin.Pairing.Session == null)
        {
            pairWhenReady = string.Empty;
            plugin.Pairing.StartPairing();
        }
    }

    private void MakeCompanion()
    {
        GoToCompanion(plugin.Companions?.New());
    }

    /// <summary> Nobody but the user: a word on how others come in. </summary>
    private void DrawNobodyClose(OverviewSeen? seen)
    {
        var scale = Theme.Scale;
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.Dummy(new Vector2(0f, 14f * scale));
        var min = ImGui.GetCursorScreenPos();
        Ui.Rings(ImGui.GetWindowDrawList(), min + new Vector2(width * 0.5f, 22f * scale), 18f * scale, 4f * scale, 0.5f);
        ImGui.Dummy(new Vector2(width, 50f * scale));
        Centred("Nobody close", Theme.Text);
        const string how = "Pairs and companions show up here when they are close.";
        Centred(how, Theme.Muted);
        if (seen != null)
            (seen.Empty, seen.EmptyLine) = (true, how);
    }

    /// <summary> The button that puts in someone who does not use Entwine, and what the menu behind it says of them. </summary>
    internal const string AddSomeoneLabel = "Add someone", AddSomeoneTip = "For someone without Entwine, or a Brio actor. Only you see it.";

    private string addMessage = string.Empty;

    /// <summary> Under the cards: the way to put in someone without Entwine. Pairs and companions come by themselves. </summary>
    private void DrawAddSomeone(Deformer deformer, bool centred, OverviewSeen? seen)
    {
        ImGui.Spacing();
        if (centred)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, (ImGui.GetContentRegionAvail().X - Ui.ButtonWidth(AddSomeoneLabel, FontAwesomeIcon.Plus)) * 0.5f));
        if (Ui.Button(AddSomeoneLabel, FontAwesomeIcon.Plus, tooltip: AddSomeoneTip))
            ImGui.OpenPopup("add-someone");
        if (seen != null)
            seen.AddAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;

        if (ImGui.BeginPopup("add-someone"))
        {
            if (Pick.Menu(self: null) is { } picked)
                addMessage = AddByHand(Config, deformer, picked);
            ImGui.EndPopup();
        }

        if (addMessage.Length > 0)
            Ui.Wrapped(addMessage, Theme.Warn);
    }

    /// <summary> Puts someone in by hand. Without a setup of their own, setting up by hand goes on, so Edit is on their card.
    /// Returns why it did not work, or nothing. </summary>
    internal static string AddByHand(Configuration config, Deformer deformer, Dalamud.Game.ClientState.Objects.Types.IGameObject picked)
    {
        // Entwine tells characters apart by name: a copy of the user with their name would take their own place.
        if (picked.Name.TextValue is { Length: > 0 } name && name == deformer.LocalName)
            return "It has your own name, so Entwine takes it for you. Give it another name first.";

        if (deformer.Add(picked) is not { } added)
            return deformer.Scene.Count >= Deformer.MaxMembers ? $"Only {Deformer.MaxMembers} can be in at once." : "That character has no name.";

        if (!config.DebugSetups && added is { Received: null, FromCompanion: false })
        {
            config.DebugSetups = true;
            config.Save();
            deformer.Refresh();
        }

        return string.Empty;
    }

    private static void Centred(string text, Vector4 colour)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var size = ImGui.CalcTextSize(text);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, (width - size.X) * 0.5f));
        ImGui.TextColored(colour, text);
    }

    /// <summary> The user's own card, first and short: the role and one line of what is going on. No way to take yourself out here: the main switch does that. </summary>
    private void DrawOwnCard(string name, SceneMember? own, OverviewSeen? seen)
    {
        var scale = Theme.Scale;
        if (!Ui.BeginCard("own", own is { Present: true } ? Theme.Pink : Theme.Faint))
        {
            Ui.EndCard();
            return;
        }

        var card = seen != null ? new OverviewSeen.CardSeen { Name = name, Own = true } : null;
        Ui.Dot(own is { Present: true } ? Theme.Good : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(name);
        ImGui.SameLine(0f, 8f * scale);
        Ui.Pill("you", Theme.Pink, "Your character.");
        card?.Pills.Add("you");
        var me = own?.Runtime;
        var adult = Config.AdultContent && !(me?.NoAdult ?? false);
        if (adult)
        {
            // Not picked yet: Body asks. Picked: what the role does on this body, so a Both with nothing to take in says giver.
            var role = Config.SetupFor(name).Role;
            var unset = role == PlayRole.Unset;
            var does = own is { Present: true } ? Together.Narrowed(role, me!) : role;
            var pill = unset ? NotPicked : Together.Pill(does);
            ImGui.SameLine(0f, 5f * scale);
            Ui.Pill(pill, unset ? Theme.Faint : RoleColour(does), unset ? "Pick what you do on Body." : "What you do. Change it on Body.");
            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsItemClicked())
                GoTo(Tab.Body);
            if (card != null)
                card.PillOpensBody = true;
            card?.Pills.Add(pill);
        }

        var line = OwnLine(own);
        Ui.Wrapped(line, line == NothingGoingOn || !Config.Works ? Theme.Muted : Theme.Text);
        if (card != null)
            card.Line = line;

        if (adult && me != null && Together.PenisHidden(me) && PlayRoles.Gives(me.Setup.Role))
        {
            const string warning = "Your penis isn't showing on your body.";
            Ui.Wrapped(warning, Theme.Muted);
            if (card != null)
                card.Warning = warning;
        }

        seen?.Cards.Add(card!);
        Ui.EndCard();
    }

    /// <summary> The pill on the user's own card while the role was never picked. </summary>
    internal const string NotPicked = "not picked";

    private const string NothingGoingOn = "Nothing going on.";

    /// <summary> One line of what the user is doing: in someone, held, hugging, touching; or nothing. </summary>
    private string OwnLine(SceneMember? own)
    {
        if (!Config.Works)
            return Config.OffWords;
        if (own == null)
            return "Not here right now.";
        if (!own.Present)
            return "Not here right now.";

        var me = own.Runtime;
        var adult = Config.AdultContent && !me.NoAdult;
        foreach (var other in plugin.Deformer.Scene)
        {
            if (ReferenceEquals(other, own))
                continue;

            var them = other.Runtime;
            if (adult && Together.Inside(me, them, out var mine) is { } plug)
            {
                var hole = Words.NameOf(plug.Target!.Setup);
                return mine
                    ? phrases.Get(1, First(other.Name), hole, static (a, b) => $"In {a}'s {b.ToLowerInvariant()}.")
                    : phrases.Get(2, First(other.Name), hole, static (a, b) => $"{a} is in your {b.ToLowerInvariant()}.");
            }
        }

        foreach (var other in plugin.Deformer.Scene)
        {
            if (!ReferenceEquals(other, own) && (Together.Holding(me, other.Runtime) || Together.Holding(other.Runtime, me)))
                return phrases.Get(3, First(other.Name), string.Empty, static (a, _) => $"Holding hands with {a}.");
        }

        if (me.HugPartner is { } hugged && me.HugWeight > 0.01f)
            return HugWords(me.HugWay, First(hugged.Label), ".");

        foreach (var hand in me.Hands)
        {
            if (Words.IsTouching(hand) && hand.Spot!.Owner is { } touched && !ReferenceEquals(touched, me))
                return phrases.Get(5, First(touched.Label), string.Empty, static (a, _) => $"Touching {a}.");
        }

        if (adult && plugin.Intimate is { Status: { Running: true, With.Length: 0 } })
            return "Solo.";
        if (plugin.Animations?.Words is { Length: > 0 } animation)
            return phrases.Get(82, animation, string.Empty, static (a, _) => a.EndsWith('.') ? a : $"{a}.");
        return NothingGoingOn;
    }

    /// <summary> One other character: what kind, what they do, and a row each for holding hands, a hug and sex, with why not and a button where it can be fixed. Returns true when its X was pressed. </summary>
    private bool DrawPersonCard(SceneMember member, SceneMember? own, OverviewSeen? seen)
    {
        var remove = false;
        var scale = Theme.Scale;
        var them = member.Runtime;
        var mirrorOwner = member.Source == SetupSource.Pair ? plugin.Companions?.OwnerOfMirror(member.Name) ?? string.Empty : string.Empty;
        var pair = member.Source == SetupSource.Pair && mirrorOwner.Length == 0;
        var accent = !member.Present ? Theme.Faint : member.Source switch
        {
            SetupSource.Pair => Theme.Blue,
            SetupSource.Debug => Theme.Lilac,
            _ => Theme.Faint,
        };

        // The guide points at the first pair here: its card, and its Hold hands, Hug and Emotes rows.
        var marked = GuideMarks.Active && pair && member.Present && !pairCardMarked;
        pairCardMarked |= marked;
        if (!Ui.BeginCard("member", accent, marked ? "overview-paired" : null))
        {
            Ui.EndCard();
            return false;
        }

        var card = seen != null ? new OverviewSeen.CardSeen { Name = member.Name } : null;
        var canEdit = member.FromCompanion || (member.Source == SetupSource.Debug && Config.DebugSetups);
        var frame = ImGui.GetFrameHeight();
        var editWidth = canEdit ? Ui.ButtonWidth("Edit") + 4f * scale : 0f;
        var right = ImGui.GetContentRegionMax().X - frame - editWidth;

        Ui.Dot(member.Present ? Theme.Good : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();
        var shownName = Ui.Fit(member.Name, MathF.Max(60f * scale, right - ImGui.GetCursorPosX() - 150f * scale));
        ImGui.TextColored(member.Present ? Theme.Text : Theme.Muted, shownName);
        if (!ReferenceEquals(shownName, member.Name) && ImGui.IsItemHovered())
            Ui.Tooltip(member.Name);

        var (badge, badgeColour, badgeTip) = member.Source switch
        {
            SetupSource.Pair when mirrorOwner.Length > 0 => ("pair's companion", Theme.Blue, phrases.Get(6, mirrorOwner, string.Empty, static (a, _) => $"{a}'s companion. It uses {a}'s places. What you do to it stays on your screen.")),
            SetupSource.Pair => ("Paired", Theme.Blue, "Uses the setup its player chose."),
            SetupSource.Debug when member.FromCompanion => ("Companion", Theme.Lilac, "Your companion. Your pairs nearby see it too."),
            SetupSource.Debug => ("Only on your screen", Theme.Lilac, "A setup you made on this computer. They see none of it."),
            _ => ("Not using Entwine", Theme.Faint, "Sends no setup, so nothing happens with them."),
        };
        ImGui.SameLine(0f, 8f * scale);
        Ui.Pill(badge, badgeColour, badgeTip);
        card?.Pills.Add(badge);

        if (pair && member.Received is { } got && SyncFeedback.Strength(got.ChangedAt, Environment.TickCount64) is > 0f and var fresh)
        {
            ImGui.SameLine(0f, 5f * scale);
            Ui.Pill("updated", Theme.Blue with { W = fresh }, "Their setup just arrived.");
        }

        var me = own?.Runtime;
        var iAdult = Config.AdultContent && !(me?.NoAdult ?? false);
        var theyAdult = (pair ? them.Setup.Adult : Config.AdultContent) && mirrorOwner.Length == 0 && member.Source != SetupSource.None;
        if (iAdult && theyAdult && !them.NoAdult)
        {
            var role = Together.RoleOf(them.Setup, pair);
            var does = member.Present ? Together.Narrowed(role, them) : role;
            var pill = Together.Pill(does);
            ImGui.SameLine(0f, 5f * scale);
            Ui.Pill(pill, RoleColour(does), pair ? "What they do." : "What it does. Change it with Edit.");
            card?.Pills.Add(pill);
        }

        ImGui.SameLine(right);
        if (canEdit)
        {
            if (Ui.Button("Edit", tooltip: member.FromCompanion ? CompanionEditTip : "Its setup. Only on your screen."))
                GoToCharacter(member.Name);
            ImGui.SameLine(0f, 4f * scale);
            if (card != null)
                card.Edit = true;
        }

        if (Ui.IconButton("remove", FontAwesomeIcon.Times, member.FromCompanion ? "Dismiss this companion." : "Take them out. They come back when you bring them back."))
            remove = true;
        if (card != null)
            card.Close = true;

        markingRows = marked;
        DrawPersonRows(member, own, pair, mirrorOwner.Length > 0, iAdult, theyAdult, card);
        markingRows = false;
        if (card != null)
            seen!.Cards.Add(card);
        Ui.EndCard();
        return remove;
    }

    /// <summary> What Edit and Edit body say on a companion: what its pairs see, and what stays on the user's screen. </summary>
    internal const string CompanionEditTip = "Its body, touch and parts. Its parts work only on your screen.";

    /// <summary> The rows of a card: Hold hands, Hug, Sex, what is free, and Sync and Adjust while one of the two loops. </summary>
    private void DrawPersonRows(SceneMember member, SceneMember? own, bool pair, bool mirror, bool iAdult, bool theyAdult, OverviewSeen.CardSeen? card)
    {
        if (!member.Present)
        {
            PersonRow(card, string.Empty, "Not here right now. They come back when they appear.", Theme.Muted);
            return;
        }

        if (member.Source == SetupSource.None)
        {
            if (PersonRow(card, string.Empty, "Not using Entwine with you.", Theme.Muted, "Pair", "Pair with them on Pairs."))
                plugin.OpenSettings(SettingsWindow.Page.Pairs);
            return;
        }

        // Off: nothing moves, so no live rows; the Emotes row stays, dim, as it says who Sync and Adjust are for.
        if (!Config.Works)
        {
            PersonRow(card, string.Empty, Config.OffWords, Theme.Muted);
            if (own is { Present: true })
                DrawToolsRow(member, own, card);
            return;
        }

        if (own is not { Present: true })
        {
            PersonRow(card, string.Empty, "You are not here right now.", Theme.Muted);
            return;
        }

        var me = own.Runtime;
        var them = member.Runtime;
        var first = First(member.Name);

        var hold = Together.HoldHands(me, them);
        var holdWords = hold switch
        {
            TogetherNow.Now => "now",
            TogetherNow.OffForMe => "off for you",
            TogetherNow.OffForThem => phrases.Get(7, first, string.Empty, static (a, _) => $"{a} has it off"),
            _ => "walk side by side, hands close",
        };
        var rowTop = ImGui.GetCursorScreenPos();
        if (PersonRow(card, "Hold hands", holdWords, hold == TogetherNow.Now ? Theme.Blend(0.5f) : Theme.Muted, hold == TogetherNow.OffForMe ? "Turn on" : null, "Your hands take hold of hands that come close."))
            SetOwn(setup => setup.Holding = true);
        if (markingRows)
            GuideMarks.Row("overview-hold", rowTop);

        var hug = Together.Hug(me, them);
        var hugWords = hug switch
        {
            TogetherNow.Now => "now",
            TogetherNow.OffForMe => "off for you",
            TogetherNow.OffForThem => phrases.Get(8, first, string.Empty, static (a, _) => $"{a} has hugs off"),
            _ => "stand close, face to face",
        };
        rowTop = ImGui.GetCursorScreenPos();
        if (PersonRow(card, "Hug", hugWords, hug == TogetherNow.Now ? Theme.Blend(0.5f) : Theme.Muted, hug == TogetherNow.OffForMe ? "Turn on" : null, "Hug when you stand close, face to face."))
            SetOwn(setup => setup.Hugs = true);
        if (markingRows)
            GuideMarks.Row("overview-hug", rowTop);

        if (iAdult && !mirror)
            DrawSexRow(member, own, pair, theyAdult, first, card);

        DrawFreeLine(them, iAdult && theyAdult && !them.NoAdult, card);
        DrawToolsRow(member, own, card);
    }

    /// <summary> The Sex row: what is in whom, or what could go in, or why nothing does. </summary>
    private void DrawSexRow(SceneMember member, SceneMember own, bool pair, bool theyAdult, string first, OverviewSeen.CardSeen? card)
    {
        var me = own.Runtime;
        var them = member.Runtime;
        var apart = Together.Apart(me, them);
        if (Together.Inside(me, them, out var mine) is { } plug)
        {
            var hole = Words.NameOf(plug.Target!.Setup);
            var words = mine
                ? phrases.Get(9, first, hole, static (a, b) => $"in {a}'s {b.ToLowerInvariant()}")
                : phrases.Get(10, first, hole, static (a, b) => $"{a} is in your {b.ToLowerInvariant()}");
            PersonRow(card, "Sex", words, Theme.Blend(0.5f), bar: Words.IsInside(plug) ? plug.DepthFraction : 0f);
            return;
        }

        var close = apart <= Together.WhyNotWithin;
        var why = Together.WhyNot(me, them, theyAdult, pair, plugin.Deformer.MayLink(own, member), close ? apart : 0f);
        if (!theyAdult || them.NoAdult)
        {
            if (close)
                WhyRow(why, member, first, card);
            return;
        }

        var into = Possible(me, them, mine: true, first);
        var from = Possible(them, me, mine: false, first);

        var geometry = why is WhyNotIn.TurnedAway or WhyNotIn.TooFar;
        if (geometry && !AreTrying(own, member))
            why = WhyNotIn.None;
        if (why != WhyNotIn.None && (close || into.Length + from.Length == 0) && !(geometry && !close))
        {
            WhyRow(why, member, first, card);
            return;
        }

        var can = into.Length > 0 ? into : from;
        PersonRow(card, "Sex", can.Length > 0 ? can : "nothing on that fits", Theme.Muted);
        if (into.Length > 0 && from.Length > 0)
        {
            // Either can go into the other: the other way on a quiet line under it.
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + RowIndent + 84f * Theme.Scale);
            ImGui.PushTextWrapPos(ImGui.GetContentRegionMax().X);
            ImGui.TextColored(Theme.Faint, from);
            ImGui.PopTextWrapPos();
            card?.Rows.Add((string.Empty, from, string.Empty));
        }
    }

    /// <summary> Standing apart or turned away is only worth a word while one of the two plays a looping emote: two who just stand and talk are not trying. In GPose the bodies stand where they were put,
    /// often by a posing tool that plays no emote: there it is always worth a word. Never in an everyday animation of Entwine's own: nothing goes in then, however they stand. </summary>
    private static bool AreTrying(SceneMember own, SceneMember other) => !own.Runtime.Everyday && !other.Runtime.Everyday && (own.Loops || other.Loops || InGPose);

    /// <summary> True in the game's group pose; offline, where there is no game, never. </summary>
    private static bool InGPose => Plugin.ClientState?.IsGPosing == true;

    /// <summary> What the giver could go into, in words: "you can go into Mira's vagina or anus", "Mira can go into your anus"; empty when nothing fits. </summary>
    private string Possible(Member giver, Member taker, bool mine, string first)
    {
        if (!Together.Gives(giver) || !PlayRoles.Gives(giver.Setup.Role))
            return string.Empty;

        string? a = null, b = null, c = null;
        var count = 0;
        foreach (var socket in taker.Sockets)
        {
            if (!socket.Setup.Enabled || !socket.Found)
                continue;

            var name = Words.NameOf(socket.Setup);
            if (count == 0)
                a = name;
            else if (count == 1)
                b = name;
            else if (count == 2)
                c = name;
            count++;
        }

        if (count == 0)
            return string.Empty;

        var holes = count == 1 ? a! : count == 2 ? phrases.Get(11, a!, b!, static (x, y) => $"{x.ToLowerInvariant()} or {y.ToLowerInvariant()}")
            : phrases.Get(12, phrases.Get(13, a!, b!, static (x, y) => $"{x.ToLowerInvariant()}, {y.ToLowerInvariant()}"), c!, static (x, y) => $"{x} or {y.ToLowerInvariant()}");
        return mine
            ? phrases.Get(14, first, holes, static (x, y) => $"you can go into {x}'s {y.ToLowerInvariant()}")
            : phrases.Get(15, first, holes, static (x, y) => $"{x} can go into your {y.ToLowerInvariant()}");
    }

    /// <summary> Why nothing goes in, on the Sex row, with the button that fixes it when the user can. </summary>
    private void WhyRow(WhyNotIn why, SceneMember member, string first, OverviewSeen.CardSeen? card)
    {
        if (why == WhyNotIn.None)
            return;

        var words = WhyWords(why, member, first);
        var button = Together.FixedByMyRole(why) ? "Change mine" : why == WhyNotIn.NotWithThem ? "Change" : null;
        if (card != null)
            (card.Why, card.WhyButton) = (words, button ?? string.Empty);
        var colour = why is WhyNotIn.TurnedAway or WhyNotIn.TooFar ? Theme.Muted : Theme.Warn;
        if (!PersonRow(card, "Sex", words, colour, button, why == WhyNotIn.NotWithThem ? "Who your hands and parts work with: on General." : "What you do: on Body."))
            return;

        if (why == WhyNotIn.NotWithThem)
            plugin.OpenSettings(SettingsWindow.Page.General);
        else
            GoTo(Tab.Body);
    }

    /// <summary> The words for a reason, in one sentence with no numbers. </summary>
    private string WhyWords(WhyNotIn why, SceneMember member, string first) => why switch
    {
        WhyNotIn.TheirAdultOff => phrases.Get(30, first, string.Empty, static (a, _) => $"{a} has adult content off."),
        WhyNotIn.TheirBody => phrases.Get(31, first, string.Empty, static (a, _) => $"{a}'s body takes no part in adult play."),
        WhyNotIn.BothGive => "You are both Giver. One of you picks Receiver or Both.",
        WhyNotIn.BothReceive => "You are both Receiver. One of you picks Giver or Both.",
        WhyNotIn.TheyJustTouch => phrases.Get(32, first, string.Empty, static (a, _) => $"{a} only wants hands. Nothing goes in."),
        WhyNotIn.MeJustTouch => "You picked Just touch. Nothing goes in.",
        WhyNotIn.MyPenisHidden => "Your penis isn't showing on your body.",
        WhyNotIn.TheirPenisHidden => phrases.Get(33, first, string.Empty, static (a, _) => $"{a}'s penis isn't showing on their body."),
        WhyNotIn.NothingForMe => phrases.Get(34, first, string.Empty, static (a, _) => $"{a} has nothing on for your penis."),
        WhyNotIn.NothingGoesIn => "Neither of you has anything that goes in.",
        WhyNotIn.NotWithThem => Config.LinkWith == LinkWith.PairsOnly && member.InParty ? "You don't play with party members (Settings)."
            : phrases.Get(35, first, string.Empty, static (a, _) => $"You don't play with {a} (Settings)."),
        WhyNotIn.TurnedAway => "Turned away: face each other.",
        _ => "A bit too far: step closer.",
    };

    /// <summary> One muted line of what is free on them: "Free: anus, one hand". </summary>
    private void DrawFreeLine(Member them, bool adult, OverviewSeen.CardSeen? card)
    {
        string? a = null, b = null;
        var holes = 0;
        foreach (var socket in them.Sockets)
        {
            if (!adult || !socket.Setup.Enabled || !socket.Found || socket.Occupant != null)
                continue;
            if (holes == 0)
                a = Words.NameOf(socket.Setup);
            else if (holes == 1)
                b = Words.NameOf(socket.Setup);
            holes++;
        }

        var hands = 0;
        foreach (var hand in them.Hands)
        {
            if (hand.Setup.Enabled && hand.Found && !Words.IsHolding(hand) && !Words.IsTouching(hand) && !(Words.IsHugging(hand) && them.HugWeight > 0.01f))
                hands++;
        }

        if (holes == 0 && hands == 0)
            return;

        var handWords = hands == 0 ? string.Empty : hands == 1 ? "one hand" : hands == 2 ? "both hands" : "hands";
        var holeWords = holes == 0 ? string.Empty : holes == 1 ? a! : holes == 2 ? phrases.Get(16, a!, b!, static (x, y) => $"{x}, {y.ToLowerInvariant()}") : phrases.Get(17, a!, b!, static (x, y) => $"{x}, {y.ToLowerInvariant()} and more");
        var free = holeWords.Length == 0 ? phrases.Get(18, handWords, string.Empty, static (x, _) => $"Free: {x}")
            : handWords.Length == 0 ? phrases.Get(18, holeWords, string.Empty, static (x, _) => $"Free: {x.ToLowerInvariant()}")
            : phrases.Get(19, holeWords, handWords, static (x, y) => $"Free: {x.ToLowerInvariant()}, {y}");
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + RowIndent);
        ImGui.TextColored(Theme.Faint, free);
        if (card != null)
            card.Free = free;
    }

    private static float RowIndent => 14f * Theme.Scale;

    /// <summary> One row of a card: its name, its words (with a bar when something is in), and a button at the right. Returns true when the button was pressed. </summary>
    private static bool PersonRow(OverviewSeen.CardSeen? card, string label, string status, Vector4 colour, string? button = null, string? tip = null, float bar = -1f)
    {
        var scale = Theme.Scale;
        var start = ImGui.GetCursorPosX() + RowIndent;
        var right = ImGui.GetContentRegionMax().X;
        var buttonWidth = button != null ? Ui.ButtonWidth(button) : 0f;
        var statusX = label.Length > 0 ? start + 84f * scale : start;
        var room = right - statusX - (button != null ? buttonWidth + 8f * scale : 0f);

        ImGui.SetCursorPosX(start);
        if (label.Length > 0)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Text, label);
            ImGui.SameLine(statusX);
        }

        var barWidth = bar >= 0f ? MathF.Min(70f * scale, room * 0.35f) : 0f;
        ImGui.PushTextWrapPos(statusX + room - (barWidth > 0f ? barWidth + 8f * scale : 0f));
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(colour, status);
        ImGui.PopTextWrapPos();
        if (bar >= 0f)
        {
            ImGui.SameLine(0f, 8f * scale);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (ImGui.GetFrameHeight() - 6f * scale) * 0.5f);
            Ui.LinkBar(bar, barWidth);
        }

        var pressed = false;
        if (button != null)
        {
            ImGui.SameLine(right - buttonWidth);
            pressed = Ui.Button(button, tooltip: tip);
        }

        card?.Rows.Add((label, status, button ?? string.Empty));
        return pressed;
    }

    /// <summary> A change to the user's own setup from a card's button: saved, and sent to pairs as any change is. </summary>
    private void SetOwn(Action<CharacterSetup> change)
    {
        var local = plugin.Deformer.LocalName;
        if (local.Length == 0)
            return;

        change(Config.SetupFor(local));
        Config.Save();
        plugin.Deformer.Refresh();
    }

    /// <summary> The Sync and Adjust row for this character, shown while either plays a looping animation or Adjust is on.
    /// The same row as on the intimate menu. </summary>
    private void DrawToolsRow(SceneMember member, SceneMember own, OverviewSeen.CardSeen? card)
    {
        var tools = PartsEditor.ToolsFor?.Invoke(member.Name) ?? plugin.Tools.ViewOf(plugin.Tools.Who(member.Name));
        var line = tools.LineUp;
        var live = Config.Works;
        var shows = line.On || tools.SyncLit || tools.MaySync || tools.ToolNote.Length > 0 || own.Loops || member.Loops;
        var seen = PartsEditor.InStepSeenFor is null || PartsEditor.InStepSeenFor == member.Name ? PartsEditor.InStepSeen : null;
        if (!shows)
            return;

        var scale = Theme.Scale;
        var start = ImGui.GetCursorPosX() + RowIndent;
        var right = ImGui.GetContentRegionMax().X;
        // Lit, they say what is on, as the intimate menu does: Synced, Adjusting. As wide either way, so nothing moves.
        var lineWidth = MathF.Max(Ui.ButtonWidth("Adjust", FontAwesomeIcon.ArrowsAlt), Ui.ButtonWidth("Adjusting", FontAwesomeIcon.Check));
        var syncWidth = MathF.Max(Ui.ButtonWidth("Sync", FontAwesomeIcon.SyncAlt), Ui.ButtonWidth("Synced", FontAwesomeIcon.Check));
        var buttonsX = right - lineWidth - 4f * scale - syncWidth;

        var rowTop = ImGui.GetCursorScreenPos();
        ImGui.SetCursorPosX(start);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Text, "Emotes");
        ImGui.SameLine(start + 84f * scale);
        var with = First(tools.Partner.Length > 0 && live ? tools.Partner : member.Name);
        var status = !live ? phrases.Get(23, with, string.Empty, static (a, _) => $"with {a}")
            : tools.ToolNote.Length > 0 ? tools.ToolNote
            : line is { On: true, Exact: true } ? phrases.Get(25, with, string.Empty, static (a, _) => $"lined up with {a}")
            : line.On ? phrases.Get(27, with, string.Empty, static (a, _) => $"adjusting with {a}")
            : tools.SyncLit ? phrases.Get(26, with, string.Empty, static (a, _) => $"synced with {a}")
            : phrases.Get(23, with, string.Empty, static (a, _) => $"with {a}");
        ImGui.PushTextWrapPos(buttonsX - 8f * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(live && (line.On || tools.SyncLit) ? Theme.Blend(0.5f) : Theme.Muted, status);
        ImGui.PopTextWrapPos();
        if (seen != null)
            (seen.Drawn, seen.Status) = (true, status);
        if (card != null)
            card.Tools = true;
        card?.Rows.Add(("Emotes", status, "Sync, Adjust"));

        var maySync = live && tools.MaySync;
        ImGui.SameLine(buttonsX);
        ImGui.BeginDisabled(!maySync);
        var synced = Ui.Button(tools.SyncLit ? "Synced###card-sync" : "Sync###card-sync", tools.SyncLit ? FontAwesomeIcon.Check : FontAwesomeIcon.SyncAlt, primary: tools.SyncLit && maySync, width: syncWidth,
            tooltip: !live ? Config.OffWords : tools.SyncTip.Length > 0 ? tools.SyncTip : ToolsView.SyncWords);
        ImGui.EndDisabled();
        if (seen != null)
            (seen.SyncX, seen.SyncAt, seen.SyncLit, seen.SyncPressable) = (ImGui.GetItemRectMin().X, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, tools.SyncLit, maySync);
        if (synced && maySync)
            tools.Sync?.Invoke();

        var mayLineUp = live && line.May;
        ImGui.SameLine(0f, 4f * scale);
        ImGui.BeginDisabled(!mayLineUp);
        var lined = Ui.Button(line.On ? "Adjusting###card-lineup" : "Adjust###card-lineup", line.On ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowsAlt, primary: line.On && mayLineUp, width: lineWidth, tooltip: live ? line.ButtonTip() : "Entwine is off.");
        ImGui.EndDisabled();
        if (seen != null)
            (seen.LineUpX, seen.LineUpAt, seen.LineUpLit, seen.LineUpPressable) = (ImGui.GetItemRectMin().X, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, line.On, mayLineUp);
        if (lined && mayLineUp)
            line.Toggle?.Invoke();
        if (markingRows)
            GuideMarks.Row("overview-emotes", rowTop);

        if (seen != null)
            seen.NudgesShown = line.On && tools.NudgesOpen;
        if (!line.On)
            return;

        if (!cardNudges.TryGetValue(member.Name, out var nudges))
            cardNudges[member.Name] = nudges = new LineUpNudges();

        var frame = ImGui.GetFrameHeight();
        ImGui.Indent(RowIndent);
        var foldRoom = frame + 4f * scale;
        var width = ImGui.GetContentRegionMax().X - ImGui.GetCursorPosX() - foldRoom;
        Vector2 foldAt;
        if (tools.NudgesOpen)
        {
            nudges.Draw(line, width);
            foldAt = nudges.LastRowAt + new Vector2(width + 4f * scale, (nudges.RowHeight - frame) * 0.5f);
            if (seen != null)
            {
                (seen.NudgeAt, seen.HalfTurnAt, seen.ExactAt, seen.ResetAt) = ((Vector2[])nudges.NudgeAt.Clone(), nudges.HalfTurnAt, nudges.ExactAt, nudges.ResetAt);
                (seen.MoverEnds, seen.ExactBegins) = (nudges.MoverEnds, nudges.ExactBegins);
            }
        }
        else
        {
            var at = ImGui.GetCursorScreenPos();
            ImGui.AlignTextToFramePadding();
            var summary = LineUpNudges.Summary(line.Offset, line.MoveMe, line.InAnimation, line.BothMoved);
            ImGui.TextColored(Theme.Muted, Ui.Fit(line.MoveMe ? phrases.Get(24, summary, string.Empty, static (a, _) => $"you move; {a}") : summary, width));
            foldAt = new Vector2(at.X + width + 4f * scale, at.Y);
        }

        var after = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(foldAt);
        if (Ui.IconButton("card-fold", tools.NudgesOpen ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, tools.NudgesOpen ? "Hides the nudges." : "Shows the nudges."))
            tools.NudgesOpen = !tools.NudgesOpen;
        if (seen != null)
            seen.FoldAt = foldAt + new Vector2(frame * 0.5f);
        ImGui.SetCursorScreenPos(after);
        ImGui.Dummy(Vector2.Zero);
        ImGui.Unindent(RowIndent);
    }

    /// <summary> The first word of a name, kept once made: "Mira" of "Mira Sol". </summary>
    private string First(string name) => phrases.Get(50, name, string.Empty, static (a, _) => ToolsView.FirstName(a));

    /// <summary> For the Intimate tab: why nothing goes in with the one closest within 3 m, in the words its card uses, and the reason; empty when nothing is wrong or nobody is close. </summary>
    private (string Words, WhyNotIn Why) NearestWhy()
    {
        if (!Config.AdultContent || !Config.IntimateMode || !Config.Works)
            return (string.Empty, WhyNotIn.None);

        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            var own = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            if (own is not { Present: true } || own.Runtime.NoAdult)
                return (string.Empty, WhyNotIn.None);

            SceneMember? nearest = null;
            var least = float.PositiveInfinity;
            foreach (var member in deformer.Scene)
            {
                if (ReferenceEquals(member, own) || !member.Present || member.Source == SetupSource.None)
                    continue;
                if (member.Source == SetupSource.Pair && plugin.Companions?.OwnerOfMirror(member.Name) is { Length: > 0 })
                    continue;

                var apart = Together.Apart(own.Runtime, member.Runtime);
                if (apart < least)
                    (nearest, least) = (member, apart);
            }

            if (nearest == null || !(least <= Together.WhyNotWithin))
                return (string.Empty, WhyNotIn.None);

            var pair = nearest.Source == SetupSource.Pair;
            var theyAdult = pair ? nearest.Runtime.Setup.Adult : Config.AdultContent;
            var why = Together.WhyNot(own.Runtime, nearest.Runtime, theyAdult, pair, deformer.MayLink(own, nearest), least);
            if (why is WhyNotIn.TurnedAway or WhyNotIn.TooFar && !AreTrying(own, nearest))
                why = WhyNotIn.None;
            return why == WhyNotIn.None ? (string.Empty, why) : (WhyWords(why, nearest, First(nearest.Name)), why);
        }
    }

    /// <summary> Which way the user and somebody hold each other, in words, with what comes after them. </summary>
    private string HugWords(HugWay way, string name, string after = "") => way switch
    {
        HugWay.Behind => phrases.Get(70, name, after, static (a, b) => $"Holding {a} from behind{b}"),
        HugWay.Held => phrases.Get(71, name, after, static (a, b) => $"Held by {a}{b}"),
        HugWay.Side => phrases.Get(72, name, after, static (a, b) => $"An arm round {a}{b}"),
        _ => phrases.Get(41, name, after, static (a, b) => $"Hugging {a}{b}"),
    };

    /// <summary> The header's line, in words: the animation that plays or is waited for, or else in the same order as the user's own card: "With Mira Sol" while one is in the other, then "Holding hands with Juno", "Hugging Juno", "With Mira Sol", "Nobody close". Players not using Entwine are not counted. </summary>
    private string HeaderStatus()
    {
        if (!Config.Enabled)
            return "Switched off. Nothing moves.";
        if (Config.Paused.Length > 0)
            return Config.Paused == "in combat" ? "You're in combat. It goes on after." : "You're in a duty. It goes on after.";
        if (plugin.Animations?.Words is { Length: > 0 } playing)
            return playing;

        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            var own = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            if (own is { Present: true } && Config.AdultContent && !own.Runtime.NoAdult)
            {
                foreach (var member in deformer.Scene)
                {
                    if (!ReferenceEquals(member, own) && member.Present && Together.Inside(own.Runtime, member.Runtime, out _) != null)
                        return phrases.Get(42, member.Name, string.Empty, static (a, _) => $"With {a}");
                }
            }

            string? firstName = null, secondName = null;
            var others = 0;
            foreach (var member in deformer.Scene)
            {
                if (ReferenceEquals(member, own) || !member.Present || member.Source == SetupSource.None)
                    continue;

                if (own is { Present: true })
                {
                    var me = own.Runtime;
                    if (Together.Holding(me, member.Runtime) || Together.Holding(member.Runtime, me))
                        return phrases.Get(40, member.Name, string.Empty, static (a, _) => $"Holding hands with {a}");
                    if (Together.Hug(me, member.Runtime) == TogetherNow.Now)
                        return HugWords(me.HugWay, member.Name);
                }

                others++;
                if (firstName == null)
                    firstName = member.Name;
                else
                    secondName ??= member.Name;
            }

            return others switch
            {
                0 => "Nobody close",
                1 => phrases.Get(42, firstName!, string.Empty, static (a, _) => $"With {a}"),
                2 => phrases.Get(43, firstName!, secondName!, static (a, b) => $"With {a} and {b}"),
                _ => phrases.Get(44, firstName!, Numbers[Math.Min(others - 1, 9)], static (a, b) => $"With {a} and {b} more"),
            };
        }
    }
}

/// <summary> Words made from a name or two, made once and then kept, so a window drawn every frame makes no new text. </summary>
internal sealed class Phrases
{
    private readonly Dictionary<(int Kind, string A, string B), string> made = new();

    /// <summary> The words of this kind for these names: made with <paramref name="make"/> the first time. Pass a static lambda. </summary>
    public string Get(int kind, string a, string b, Func<string, string, string> make)
    {
        if (made.TryGetValue((kind, a, b), out var words))
            return words;

        if (made.Count > 512)
            made.Clear();
        words = make(a, b);
        made[(kind, a, b)] = words;
        return words;
    }
}
