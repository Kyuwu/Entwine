using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> What the Overview tab has besides its page (<see cref="DrawOverviewTab"/>): the ways to pair, putting somebody in, the words it shares with the Intimate tab, and the header's line. </summary>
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

    /// <summary> Pairing was switched on by the button that asks to pair, and asks the one targeted as soon as it runs: their name, and when. </summary>
    private string pairWhenReady = string.Empty;
    private long pairWhenReadyAt;

    /// <summary> The same colour a role has in What I do on Body. </summary>
    private static Vector4 RoleColour(PlayRole role) => Ui.RoleColour((int)PlayRoles.Effective(role) - (int)PlayRole.Touch);

    /// <summary> With pairs already, under everything: "Ask Kio Aster to pair" while a player with Entwine who is not paired yet is targeted, or what became of the request. Otherwise a word on that, but
    /// only where <paramref name="nobody"/> is near. </summary>
    private void DrawBarPair(OverviewSeen? seen, bool nobody)
    {
        var pairing = plugin.Pairing;
        if (!Config.PairingEnabled || !pairing.Running)
        {
            if (!HasPairs())
            {
                if (QuietLine(FontAwesomeIcon.UserPlus, PairAFriend, PairedYouSee))
                    plugin.OpenSettings(SettingsWindow.Page.Pairs);
                seen?.Aside.Add(PairAFriend);
            }

            return;
        }

        if (Plugin.Targets.Target == null)
        {
            if (nobody && pairing.Session == null && QuietLine(FontAwesomeIcon.UserPlus, TargetFriend, "They need Entwine with pairing on too. More ways are on Pairs, behind the cog."))
                plugin.OpenSettings(SettingsWindow.Page.Pairs);
            if (nobody)
                seen?.Aside.Add(TargetFriend);
            return;
        }

        if (pairing.Session is { } session)
        {
            if (session.Auto)
                return;

            ImGui.AlignTextToFramePadding();
            var line = SessionWords(session);
            ImGui.TextColored(session.Stage == PairingStage.Failed ? Theme.Warn : Theme.Blue, Ui.Fit(line, ImGui.GetContentRegionAvail().X * 0.6f));
            ImGui.SameLine();
            if (Ui.Button(session.Stage == PairingStage.Failed ? "OK###bar-pair" : "Cancel###bar-pair"))
                pairing.CancelPairing();
            return;
        }

        if (pairing.Candidate(out _) is not { } candidate)
            return;

        var label = phrases.Get(60, candidate.Name, string.Empty, static (a, _) => $"Ask {a} to pair###bar-pair");
        if (Ui.Button(label, FontAwesomeIcon.Link, tooltip: "They need Entwine with pairing on too."))
            PairWith(candidate, candidate.Name);
    }

    private const string TargetFriend = "Click a friend in the game to ask them to pair.", PairAFriend = "Pair with a friend",
        PairedYouSee = "Paired, you see each other's hands, hugs and animations.";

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
        if (Ui.SwitchRow("Pairing", $"{PairedYouSee} Off: Entwine connects to nothing.", ref on))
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
            line = SessionWords(session);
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
            var label = waiting ? SwitchingOnLabel : name.Length > 0 ? phrases.Get(22, name, string.Empty, static (a, _) => $"Ask {a} to pair###pair-target") : PairTargetLabel;
            ImGui.BeginDisabled(name.Length == 0 || waiting);
            if (Ui.Button(label, FontAwesomeIcon.Link, primary: name.Length > 0 && !waiting,
                    tooltip: "They get a question and say yes or no. Turns pairing and Entwine on first when they are off."))
                PairWith(candidate, name);
            ImGui.EndDisabled();
            if (seen != null)
                seen.PairButton = label[..label.IndexOf("###", StringComparison.Ordinal)];

            line = name.Length > 0 ? string.Empty
                : !Config.PairingEnabled || targetName.Length == 0 ? "Click a friend in the game first."
                : !pairing.Running || waiting ? "Connecting..."
                : why;
            if (line.Length > 0)
            {
                ImGui.SameLine(0f, 8f * scale);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Muted, line);
            }
        }

        // Switched on again it may go on with anyone near, without a question.
        var again = !Config.PairingEnabled && Config.AutoPair && Config.Everyone;
        Ui.Wrapped(again ? SettingsWindow.AgainPublic : "They need Entwine with pairing on too.", again ? Vector4.Lerp(Theme.Pink, Theme.Text, 0.4f) : Theme.Muted);
        if (seen != null)
            (seen.PairCard, seen.PairLine, seen.PairPublic) = (true, line, again);

        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Blue);
        var more = ImGui.Selectable("More ways to pair", false, ImGuiSelectableFlags.None, new Vector2(ImGui.CalcTextSize("More ways to pair").X, 0f));
        ImGui.PopStyleColor();
        if (more)
            plugin.GoToSetting(new SearchEntry("How you pair", string.Empty, nameof(MainItem.Pairs), "pairing", string.Empty, SearchNeeds.None));
        if (ImGui.IsItemHovered())
            Ui.Tooltip("By asking, synced people too, or anyone near: on Pairs, behind the cog.");

        if (plugin.Companions != null)
        {
            Ui.RowLine();
            if (Ui.Button("Make a companion", FontAwesomeIcon.Walking, tooltip: "A character of your own, summoned beside you."))
                MakeCompanion();
        }

        Ui.EndCard();
    }

    private const string PairTargetLabel = "Ask to pair###pair-target";
    private const string SwitchingOnLabel = "Switching on...###pair-target";

    /// <summary> How it goes with the one the user asked, or said yes to. </summary>
    private string SessionWords(PairingSession session) => session.Stage switch
    {
        PairingStage.Failed => session.Problem,
        PairingStage.Starting or PairingStage.WaitingForThem => phrases.Get(21, session.TheirName, string.Empty, static (a, _) => $"Asked {a}. Waiting for them to accept."),
        _ => phrases.Get(23, session.TheirName, string.Empty, static (a, _) => $"Pairing with {a}. One moment."),
    };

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

    /// <summary> After the button that asks to pair switched pairing on: asks as soon as the one targeted can be asked, for up to 30 seconds. </summary>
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

    /// <summary> The button that puts in someone who does not use Entwine, and what the menu behind it says of them. </summary>
    internal const string AddSomeoneLabel = "Add someone", AddSomeoneTip = "For someone without Entwine, or a Brio actor. Only you see it.";

    private string addMessage = string.Empty;

    /// <summary> At the end of the user's own line: the way to put in someone without Entwine. Pairs and companions come by themselves. </summary>
    private void DrawAddSomeone(Deformer deformer, OverviewSeen? seen)
    {
        if (Ui.IconButton("add", FontAwesomeIcon.Plus, $"{AddSomeoneLabel}. {AddSomeoneTip}"))
            ImGui.OpenPopup("add-someone");
        Search.Named(AddSomeoneLabel, AddSomeoneTip);
        if (seen != null)
            seen.AddAt = Middle();

        if (ImGui.BeginPopup("add-someone"))
        {
            if (Pick.Menu(self: null) is { } picked)
                addMessage = AddByHand(Config, deformer, picked);
            ImGui.EndPopup();
        }

        if (addMessage.Length > 0)
            Ui.Wrapped(addMessage, Theme.Warn);
    }

    /// <summary> Puts someone in by hand. Without a setup of their own, setting up by hand goes on, so Edit is in their menu.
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

    /// <summary> The pill on the user's own line while the role was never picked. </summary>
    internal const string NotPicked = "not picked";

    /// <summary> For the checks only: while not null, every button that edits a companion adds whose it is and where. </summary>
    internal static List<(string Name, Vector2 At)>? EditsSeen { get; set; }

    /// <summary> What Edit and Edit body say on a companion: what its pairs see, and what stays on the user's screen. </summary>
    internal const string CompanionEditTip = "Its body, touch and parts. Its parts work only on your screen.", CompanionEditWords = "Edit its body and touch. Its parts work only on your screen.";

    /// <summary> Standing apart or turned away is only worth a word while one of the two plays a looping emote: two who just stand and talk are not trying. In GPose the bodies stand where they were put,
    /// often by a posing tool that plays no emote: there it is always worth a word. Never in an everyday animation of Entwine's own: nothing goes in then, however they stand. </summary>
    private static bool AreTrying(SceneMember own, SceneMember other) => !own.Runtime.Everyday && !other.Runtime.Everyday && (own.Loops || other.Loops || InGPose);

    /// <summary> True in the game's group pose; offline, where there is no game, never. </summary>
    private static bool InGPose => Plugin.ClientState?.IsGPosing == true;

    /// <summary> The words for a reason, in one sentence with no numbers. </summary>
    private string WhyWords(WhyNotIn why, SceneMember member, string first) => why switch
    {
        WhyNotIn.TheirAdultOff when PickedFor(member) is { Length: > 0 } picked => picked,
        WhyNotIn.TheirAdultOff when member.Received is { Trust: Trust.Stranger } => phrases.Get(36, first, string.Empty, static (a, _) => $"Nothing 18+ with {a}: you just met, and it is not on for you both."),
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

    /// <summary> A change to the user's own setup from this page: saved, and sent to pairs as any change is. </summary>
    private void SetOwn(Action<CharacterSetup> change)
    {
        var local = plugin.Deformer.LocalName;
        if (local.Length == 0)
            return;

        change(Config.SetupFor(local));
        Config.Save();
        plugin.Deformer.Refresh();
    }

    /// <summary> The first word of a name, kept once made: "Mira" of "Mira Sol". </summary>
    private string First(string name) => phrases.Get(50, name, string.Empty, static (a, _) => ToolsView.FirstName(a));

    /// <summary> How long after one was in the other it still counts as so here, in milliseconds. A stroke may go all the way out for a moment, and words that come and go would move all below them. </summary>
    internal const long InLatelyFor = 4000;

    private readonly Dictionary<string, (long At, bool Mine)> lastIn = new(StringComparer.Ordinal);

    /// <summary> One is in the other, or was a moment ago: "mine" is that the user is in them. "plug" is null while it is out. </summary>
    private bool InLately(Member me, SceneMember other, out bool mine, out PlugState? plug)
    {
        var now = Environment.TickCount64;
        plug = Together.Inside(me, other.Runtime, out mine);
        if (plug != null)
        {
            lastIn[other.Name] = (now, mine);
            return true;
        }

        if (!lastIn.TryGetValue(other.Name, out var last))
            return false;
        if (now - last.At < InLatelyFor && Together.Apart(me, other.Runtime) <= Together.WhyNotWithin)
        {
            mine = last.Mine;
            return true;
        }

        lastIn.Remove(other.Name);
        return false;
    }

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
            var lately = InLately(own.Runtime, nearest, out _, out _);
            if (why is WhyNotIn.TurnedAway or WhyNotIn.TooFar && (lately || !AreTrying(own, nearest)))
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

    /// <summary> The header's line, in words: the animation that plays or is waited for, or else in the same order as the large card: "With Mira Sol" while one is in the other, then "Holding hands with Juno", "Hugging Juno", "With Mira Sol", "Nobody close". Players not using Entwine are not counted. </summary>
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
