using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> The Scene tab: who takes part, and what each character's parts are doing, in plain words. </summary>
internal sealed partial class MainWindow
{
    private string sceneMessage = string.Empty;

    private void DrawSceneTab()
    {
        var deformer = plugin.Deformer;
        var scale = Theme.Scale;

        // A sync plugin's calls come in on its own thread and change the setups pairs sent, which this shows; they
        // wait the moment this takes.
        lock (deformer.Gate)
        {
            var scene = deformer.Scene;
            DrawSceneBar(deformer);

            if (sceneMessage.Length > 0)
                Ui.Wrapped(sceneMessage, Theme.Warn);

            if (scene.Count == 0)
            {
                DrawEmptyScene();
                return;
            }

            SceneMember? remove = null;
            for (var i = 0; i < scene.Count; i++)
            {
                ImGui.PushID(i);
                if (DrawMemberCard(scene[i]))
                    remove = scene[i];
                ImGui.PopID();
            }

            // A companion leaves the scene by being dismissed; anybody else is simply taken out.
            if (remove is { FromCompanion: true } && plugin.Companions != null)
                plugin.Companions.AskDismiss(remove.Name);
            else if (remove != null)
                deformer.Remove(remove, byUser: true);

            if (scene.Count == 1)
                Ui.Wrapped("Add one more character: links form between two.");

            if (deformer.LeftOutOfParty.Count > 0)
            {
                ImGui.Spacing();
                ImGui.AlignTextToFramePadding();
                ImGui.PushTextWrapPos(ImGui.GetContentRegionAvail().X - 110f * scale);
                ImGui.TextColored(Theme.Muted, $"Left out because you removed them: {string.Join(", ", deformer.LeftOutOfParty)}");
                ImGui.PopTextWrapPos();
                ImGui.SameLine();
                if (Ui.Button("Bring back", FontAwesomeIcon.Undo))
                    deformer.BringBackParty();
            }
        }
    }

    /// <summary> The row above the characters: adding one, and the two things people switch most. </summary>
    private void DrawSceneBar(Deformer deformer)
    {
        var scale = Theme.Scale;
        if (Ui.Button("Add character", FontAwesomeIcon.Plus, primary: deformer.Scene.Count < 2,
                tooltip: "Your target, yourself, or anybody nearby. A scene holds up to eight characters."))
            ImGui.OpenPopup("add");

        var addEnd = ImGui.GetItemRectMax().X;
        if (ImGui.BeginPopup("add"))
        {
            if (Pick.Menu() is { } picked)
            {
                if (deformer.Add(picked) == null)
                    sceneMessage = deformer.Scene.Count >= Deformer.MaxMembers ? $"The scene holds at most {Deformer.MaxMembers} characters." : "That character has no name to remember it by.";
                else
                    sceneMessage = string.Empty;
            }

            ImGui.EndPopup();
        }

        // The two switches sit at the right edge. What hands do has its switches on the Touch card.
        var party = Config.PartyMode;
        var acts = Config.ActsEnabled;

        // Three switches now: in a narrow window, or with large text, they show as their icons alone.
        var room = ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X - addEnd - 10f * scale;
        var words = Ui.ChipWidth("Grab", FontAwesomeIcon.HandRock) + Ui.ChipWidth("Party", FontAwesomeIcon.UserFriends) + 6f * scale <= room;
        var (actsLabel, partyLabel) = words ? ("Grab", "Party") : ("##grab", "##party");
        var actsWidth = Ui.ChipWidth(actsLabel, FontAwesomeIcon.HandRock);
        var partyWidth = Ui.ChipWidth(partyLabel, FontAwesomeIcon.UserFriends);
        ImGui.SameLine(ImGui.GetContentRegionMax().X - actsWidth - partyWidth - 6f * scale);

        var key = ActInput.KeyNames[Math.Clamp(Config.ActKey, 0, ActInput.KeyNames.Length - 1)];
        if (Ui.Chip(actsLabel, FontAwesomeIcon.HandRock, acts, Theme.Blend(0.5f),
                $"Grab, slap and pat: hold {(Config.ActKey > 0 ? key : "the key you chose in the settings")} and use the mouse on somebody, where they have switched it on. A click is a pet, a flick a slap; hold the button and your hand goes with the mouse over their body. Others can do the same to you where your Touch card allows it."))
        {
            Config.ActsEnabled = !acts;
            Config.Save();
        }

        ImGui.SameLine(0f, 6f * scale);
        if (Ui.Chip(partyLabel, FontAwesomeIcon.UserFriends, party, Theme.Blue,
                "Add my party automatically: party members who are nearby join the scene by themselves and leave it when they leave the party."))
        {
            Config.PartyMode = !party;
            Config.Save();
            deformer.Refresh();
        }

        ImGui.Spacing();
    }

    private void DrawEmptyScene()
    {
        var scale = Theme.Scale;
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.Dummy(new Vector2(0f, 26f * scale));

        var min = ImGui.GetCursorScreenPos();
        Ui.Rings(ImGui.GetWindowDrawList(), min + new Vector2(width * 0.5f, 26f * scale), 22f * scale, 5f * scale, 0.55f);
        ImGui.Dummy(new Vector2(width, 60f * scale));

        Centred("Nobody here yet", Theme.Text);
        ImGui.Dummy(new Vector2(0f, 2f * scale));
        Centred("Add yourself and somebody else with the button above.", Theme.Muted);
        if (!Config.Enabled)
            Centred("Then switch Entwine on at the top.", Theme.Muted);
    }

    private static void Centred(string text, Vector4 colour)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var size = ImGui.CalcTextSize(text);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (width - size.X) * 0.5f);
        ImGui.TextColored(colour, text);
    }

    /// <summary> One character. Returns true when its Remove button was pressed. </summary>
    private bool DrawMemberCard(SceneMember member)
    {
        var remove = false;
        var runtime = member.Runtime;
        var scale = Theme.Scale;
        var accent = !member.Present ? Theme.Faint : member.Source switch
        {
            SetupSource.Mine => Theme.Pink,
            SetupSource.Pair => Theme.Blue,
            SetupSource.Debug => Theme.Lilac,
            _ => Theme.Faint,
        };

        if (!Ui.BeginCard("member", accent))
        {
            Ui.EndCard();
            return false;
        }

        // The first line: here or not, the name, whose setup it uses, and the two buttons.
        Ui.Dot(member.Present ? Theme.Good : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(member.Present ? Theme.Text : Theme.Muted, member.Name);
        ImGui.SameLine(0f, 8f * scale);
        switch (member.Source)
        {
            case SetupSource.Mine:
                Ui.Pill("you", Theme.Pink, "Your own character, with the parts you chose on the My character tab.");
                break;
            case SetupSource.Pair when plugin.Companions?.OwnerOfMirror(member.Name) is { Length: > 0 } owner:
                Ui.Pill("pair's companion", Theme.Blue, $"{owner}'s companion, shown here because {owner} has it out. It takes part with {owner}'s own places and what may be done there, and has no plug or socket. What you do to it stays on your screen.");
                break;
            case SetupSource.Pair:
                Ui.Pill("pair", Theme.Blue, "Uses the parts this character's own player chose and sent.");

                // For a moment after their setup came in changed, so a change on their side shows on this one.
                if (member.Received is { } got && SyncFeedback.Strength(got.ChangedAt, Environment.TickCount64) is > 0f and var fresh)
                {
                    ImGui.SameLine(0f, 5f * scale);
                    Ui.Pill("updated", Theme.Blue with { W = fresh }, $"Their setup just arrived: {Words.Summary(got.Setup, Config.AdultContent)}.");
                }

                break;
            case SetupSource.Debug when member.FromCompanion:
                Ui.Pill("companion", Theme.Lilac, Config.ShowCompanionsToPairs
                    ? "One of your own companions. Your pairs in Entwine see it too while you are near each other; its parts stay on your computer. Its parts are the ones you set up for it."
                    : "One of your own companions. Only you see it, and nothing about it is sent to anybody. Its parts are the ones you set up for it.");
                break;
            case SetupSource.Debug:
                Ui.Pill("by hand", Theme.Lilac, member.Received != null
                    ? "This character sends a setup, but you chose to use the one you made by hand in the settings."
                    : "Uses a setup you made by hand on this computer. Its player sent none.");
                break;
            default:
                Ui.Pill("no setup", Theme.Faint, "This character sends no setup, so it takes no part.");
                break;
        }

        if (member.FromParty)
        {
            ImGui.SameLine(0f, 5f * scale);
            Ui.Pill("party", Theme.Muted, "Added by the Party switch.");
        }

        var canSetUp = member.Source == SetupSource.Mine || Config.DebugSetups || member.FromCompanion;
        var frame = ImGui.GetFrameHeight();
        ImGui.SameLine(ImGui.GetContentRegionMax().X - frame * (canSetUp ? 2f : 1f) - (canSetUp ? 2f * scale : 0f));
        if (canSetUp)
        {
            if (Ui.IconButton("setup", FontAwesomeIcon.SlidersH,
                    member.Source == SetupSource.Mine ? "Choose your character's parts." : "Set this character up by hand, in the settings."))
            {
                if (member.Source == SetupSource.Mine)
                    tab = Tab.Mine;
                else
                    plugin.OpenSettings(SettingsWindow.Page.Others, member.Name);
            }

            ImGui.SameLine(0f, 2f * scale);
        }

        if (Ui.IconButton("remove", FontAwesomeIcon.Times, member.FromCompanion ? "Dismiss this companion." : "Take this character out of the scene."))
            remove = true;

        DrawMemberBody(member, runtime);
        Ui.EndCard();
        return remove;
    }

    private void DrawMemberBody(SceneMember member, Member runtime)
    {
        if (!member.Present)
        {
            ImGui.TextColored(Theme.Muted, "Not here right now");
            Ui.Help("It joins again by itself when it appears.");
            return;
        }

        if (member.Source == SetupSource.None)
        {
            ImGui.TextColored(Theme.Muted, "Takes no part: its player sends no setup");
            Ui.Help("Its player needs Entwine, and has to be paired with you: on the Pairs page of the settings, or in a sync plugin that passes setups on. To decide its parts yourself, switch on \"Set up other characters by hand\" in the settings, under Tools.");
            return;
        }

        if (!Config.Enabled)
        {
            Ui.Wrapped($"Ready with {Words.Summary(runtime.Setup, Config.AdultContent)}.");
            return;
        }

        // Plugs and sockets only with adult content on.
        var shown = 0;
        foreach (var plug in Config.AdultContent ? runtime.Plugs : [])
        {
            if (!plug.Setup.Enabled || (!plug.Found && plug.NotOnBody))
                continue;

            shown++;
            DrawPlugLine(plug);
        }

        foreach (var socket in Config.AdultContent ? runtime.Sockets : [])
        {
            if (!socket.Setup.Enabled || (!socket.Found && socket.NotOnBody))
                continue;

            shown++;
            DrawSocketLine(socket);
        }

        // In a hug, the arms say so once, instead of each hand; a hand put on a place says where it is. With no arm
        // round the other (both hands placed, say) the two only lean in together, which is said in muted words, so
        // nothing reads as two things having the same hands.
        var hugging = Config.HandsEnabled && runtime.HugPartner != null && runtime.HugWeight > 0.01f;
        if (hugging && runtime.Hands.Exists(Words.IsHugging))
            PartLine(FontAwesomeIcon.HandHoldingHeart, "Arms", $"hugging {runtime.HugPartner!.Label}", Theme.Text, active: true);
        else if (hugging)
            PartLine(FontAwesomeIcon.HandHoldingHeart, "Hug", $"leaning in with {runtime.HugPartner!.Label}{(runtime.Hands.Exists(h => h.Use == HandUse.Placed) ? " (hands placed)" : string.Empty)}", Theme.Muted, active: false);

        // Hands only get a line while hand-holding is on.
        var hands = 0;
        var freeHands = 0;
        foreach (var hand in runtime.Hands)
        {
            if (!hand.Setup.Enabled || (!hand.Found && hand.NotOnBody))
                continue;

            hands++;
            if (!Config.HandsEnabled || (hugging && hand.Standard && (Words.IsHugging(hand) || hand.Use == HandUse.None)))
                continue;

            if (!hand.Found)
                PartLine(FontAwesomeIcon.HandPaper, hand.Setup.Name, hand.Problem, Theme.Warn, active: false);
            else if (Words.IsHolding(hand))
                PartLine(FontAwesomeIcon.HandPaper, hand.Setup.Name, Words.Holding(hand), Theme.Text, active: true);
            else if (Words.IsTouching(hand))
                PartLine(FontAwesomeIcon.HandPaper, hand.Setup.Name, $"on {Words.SpotLabel(hand.Spot!)}", Theme.Text, active: true);
            else
                freeHands++;
        }

        if (freeHands > 0)
            PartLine(FontAwesomeIcon.HandPaper, freeHands == 1 ? "One hand" : $"{freeHands} hands", "free", Theme.Muted, active: false);

        if (shown == 0 && hands == 0)
        {
            if (member.Source == SetupSource.Pair)
            {
                ImGui.TextColored(Theme.Muted, "No parts in use");
                Ui.Help("Its player switched every part off, or this body has none of the bones they chose.");
            }
            else
            {
                ImGui.TextColored(Theme.Warn, "Nothing to link on this body");
                Ui.Help("None of the parts that are switched on has its bones on this body. Use the sliders button to choose parts this body has.");
            }
        }
        else if (shown == 0 && !Config.HandsEnabled)
        {
            ImGui.TextColored(Theme.Muted, "Only hands, and Hands is off");
            Ui.Help(Config.AdultContent ? "This body has no plug or socket bones. Its hands can hold once Hands is switched on above." : "Its hands can hold once Hands is switched on above.");
        }
    }

    /// <summary> One part of a character on one line: what kind, its name, and what it is doing. </summary>
    private static void PartLine(FontAwesomeIcon icon, string name, string status, Vector4 statusColour, bool active)
    {
        var scale = Theme.Scale;
        var start = ImGui.GetCursorPosX();
        Ui.Icon(icon, active ? Theme.Blend(0.5f) : Theme.Faint, framed: false);
        ImGui.SameLine(0f, 6f * scale);

        // A name too long for its column is cut short, and shown whole under the mouse.
        var shown = Ui.Fit(name, start + 116f * scale - ImGui.GetCursorPosX());
        ImGui.TextColored(active ? Theme.Text : Theme.Muted, shown);
        if (!ReferenceEquals(shown, name) && ImGui.IsItemHovered())
            Ui.Tooltip(name);
        ImGui.SameLine(start + 122f * scale);
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(statusColour, status);
        ImGui.PopTextWrapPos();
    }

    private void DrawPlugLine(PlugState plug)
    {
        var name = Words.NameOf(plug.Setup);
        const FontAwesomeIcon icon = FontAwesomeIcon.LongArrowAltRight;

        if (!plug.Found)
        {
            PartLine(icon, name, plug.Problem, Theme.Warn, active: false);
            return;
        }

        if (Words.IsLinked(plug))
        {
            var inside = Words.IsInside(plug);
            PartLine(icon, name, Words.Linked(plug), Theme.Text, active: true);

            var indent = 146f * Theme.Scale;
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + indent);
            Ui.LinkBar(inside ? plug.DepthFraction : 0f, ImGui.GetContentRegionAvail().X,
                inside ? $"{plug.Depth * 100f:F1} cm deep" : $"{(plug.Distance - plug.Length) * 100f:F1} cm to go");
            if (plug.BendLimited)
            {
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + indent);
                ImGui.TextColored(Theme.Muted, "bending as far as its joints allow");
            }

            return;
        }

        // Not linked: say why, so it is clear what to change.
        string why;
        if (plug.Nearest == null)
            why = "no socket on another character";
        else if (plug.NearestDistance > plug.ReachWorld)
            why = $"too far from {Words.SocketLabel(plug.Nearest)} ({plug.NearestDistance * 100f:F0} cm away, reaches {plug.ReachWorld * 100f:F0} cm)";
        else if (plug.NearestAngle > plug.Setup.MaxAngle * 0.8f)
            why = $"not pointing at {Words.SocketLabel(plug.Nearest)} ({plug.NearestAngle:F0} degrees off, at most {plug.Setup.MaxAngle:F0})";
        else
            why = $"{Words.SocketLabel(plug.Nearest)} is turned away from it";

        PartLine(icon, name, why, Theme.Muted, active: false);
    }

    private static void DrawSocketLine(SocketState socket)
    {
        var name = Words.NameOf(socket.Setup);
        const FontAwesomeIcon icon = FontAwesomeIcon.DotCircle;
        if (!socket.Found)
            PartLine(icon, name, socket.Problem, Theme.Warn, active: false);
        else if (Words.IsReacting(socket))
            PartLine(icon, name, $"{Words.ReactingTo(socket)} ({socket.Amount * 100f:F0} %)", Theme.Text, active: true);
        else
            PartLine(icon, name, "ready", Theme.Muted, active: false);
    }
}
