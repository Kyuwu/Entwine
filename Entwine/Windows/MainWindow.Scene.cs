using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Bones;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> The Scene tab: who takes part, and what each character's plugs and sockets are doing, in plain words. </summary>
internal sealed partial class MainWindow
{
    private void DrawSceneTab()
    {
        var deformer = plugin.Deformer;

        // The render hook works on the same data; it waits the moment this takes.
        lock (deformer.Gate)
        {
            var scene = deformer.Scene;

            Section("Who takes part");
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Add:");
            ImGui.SameLine();
            if (CharacterButtons("add") is { } picked)
            {
                if (deformer.Add(picked) == null)
                    sceneMessage = scene.Count >= Deformer.MaxMembers ? $"The scene holds at most {Deformer.MaxMembers} characters." : "That character has no name to remember it by.";
                else
                    sceneMessage = string.Empty;
            }

            if (sceneMessage.Length > 0)
                ImGui.TextColored(Warn, sceneMessage);

            if (Tick("Add my party automatically", Config.PartyMode, out var party,
                    "Party members who are nearby join the scene by themselves and leave it when they leave the party."))
            {
                Config.PartyMode = party;
                Config.Save();
                deformer.Refresh();
            }

            if (Tick("Add pairs who send their setup automatically", Config.AcceptFromPairs, out var accept,
                    "A pair who shares an Entwine setup joins the scene with the parts they chose for their own character, and your character joins next to them. This needs a sync plugin that passes Entwine setups on. Switching it off also stops their setups from being used."))
            {
                Config.AcceptFromPairs = accept;
                Config.Save();
                deformer.Refresh();
            }

            if (deformer.LeftOutOfParty.Count > 0)
            {
                ImGui.Indent(24f);
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - 90f);
                ImGui.TextDisabled($"Left out because you removed them: {string.Join(", ", deformer.LeftOutOfParty)}");
                ImGui.PopTextWrapPos();
                ImGui.SameLine();
                if (ImGui.SmallButton("Bring back"))
                    deformer.BringBackParty();
                ImGui.Unindent(24f);
            }

            ImGui.Spacing();
            if (scene.Count == 0)
            {
                ImGui.PushTextWrapPos(0f);
                ImGui.TextDisabled("Nobody here yet. Add two characters: target one and press \"My target\", press \"Myself\", or choose from \"Nearby\". Then switch Entwine on at the top. Plugs find the nearest socket on another character by themselves.");
                ImGui.PopTextWrapPos();
            }
            else if (scene.Count == 1)
            {
                ImGui.TextDisabled("Add one more character: links form between two different characters.");
            }

            SceneMember? remove = null;
            for (var i = 0; i < scene.Count; i++)
            {
                ImGui.PushID(i);
                if (DrawMemberCard(scene[i]))
                    remove = scene[i];
                ImGui.PopID();
            }

            if (remove != null)
                deformer.Remove(remove, byUser: true);

            Section("Options");
            if (Tick("Hands hold each other when close", Config.HandsEnabled, out var hands,
                    "When a hand comes within about 20 cm of another character's hand, the two arms bend so the palms meet, and let go again when they drift apart. Off by default, because it also changes poses where two hands just happen to be near each other."))
            {
                Config.HandsEnabled = hands;
                Config.Save();
            }

            if (Tick("Show guide lines", Config.ShowGuides, out var guides,
                    "Drawn over the game while a plug is linked. Cyan: the path the chain aims for. Orange dots: the chain bones. Magenta: the socket and the way into the body."))
            {
                Config.ShowGuides = guides;
                Config.Save();
            }
        }
    }

    private string sceneMessage = string.Empty;

    /// <summary> One character. Returns true when its Remove button was pressed. </summary>
    private bool DrawMemberCard(SceneMember member)
    {
        var remove = false;
        var runtime = member.Runtime;
        var scale = Theme.Scale;
        var accent = !member.Present ? Dim : member.Source switch
        {
            SetupSource.Mine => Theme.Purple,
            SetupSource.Pair => Theme.PairBlue,
            SetupSource.Debug => Theme.Orange,
            _ => Dim,
        };

        BeginCard();

        // A dot: green while the character is here, grey while it is away.
        var origin = ImGui.GetCursorScreenPos();
        var line = ImGui.GetTextLineHeight();
        ImGui.GetWindowDrawList().AddCircleFilled(origin + new Vector2(5f * scale, line * 0.5f), 4.5f * scale, ImGui.GetColorU32(member.Present ? Good : Dim));
        ImGui.Dummy(new Vector2(12f * scale, line));
        ImGui.SameLine();
        ImGui.TextUnformatted(member.Name);

        switch (member.Source)
        {
            case SetupSource.Mine:
                Badge("you", Theme.Purple, "Your own character, with the parts you chose on the My character tab.");
                break;
            case SetupSource.Pair:
                Badge("pair", Theme.PairBlue, "Uses the parts this character's own player chose and sent.");
                break;
            case SetupSource.Debug:
                Badge("by hand", Theme.Orange, member.Received != null
                    ? "This character sends a setup, but you chose to use the one you made by hand on the Debug tab."
                    : "Uses a setup you made by hand on this computer (Debug tab). Its player sent none.");
                break;
            default:
                Badge("no setup", Dim, "This character sends no setup, so it takes no part.");
                break;
        }

        if (member.FromParty)
            Badge("party", Dim, "Added by \"Add my party automatically\".");

        // The buttons sit at the right edge of the card.
        var canSetUp = member.Source == SetupSource.Mine || Config.DebugSetups;
        var style = ImGui.GetStyle();
        var removeWidth = ImGui.CalcTextSize("Remove").X + style.FramePadding.X * 2f;
        var setUpWidth = canSetUp ? ImGui.CalcTextSize("Set up").X + style.FramePadding.X * 2f + style.ItemSpacing.X : 0f;
        ImGui.SameLine();
        var room = CardInnerWidth - removeWidth - setUpWidth;
        if (room > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + room);

        if (canSetUp)
        {
            if (ImGui.SmallButton("Set up"))
            {
                if (member.Source == SetupSource.Mine)
                {
                    openTab = Tab.Mine;
                }
                else
                {
                    setupName = member.Name;
                    openTab = Tab.Debug;
                }
            }

            if (ImGui.IsItemHovered())
                Tooltip(member.Source == SetupSource.Mine ? "Open your character's parts on the My character tab." : "Set this character up by hand on the Debug tab.");
            ImGui.SameLine();
        }

        if (ImGui.SmallButton("Remove"))
            remove = true;

        ImGui.Indent(18f * scale);
        if (!member.Present)
        {
            ImGui.TextDisabled("Not here right now. It will join again by itself when it appears.");
        }
        else if (member.Source == SetupSource.None)
        {
            WrapInCard();
            ImGui.TextDisabled("Sends no setup, so it takes no part. Its player needs Entwine and a sync plugin that passes setups on. To decide its parts yourself, tick \"Set up other characters by hand\" on the Debug tab.");
            ImGui.PopTextWrapPos();
        }
        else if (!Config.Enabled)
        {
            ImGui.TextDisabled($"Ready: {Summary(runtime.Setup)}. Switch Entwine on to link.");
        }
        else
        {
            var shown = 0;
            foreach (var plug in runtime.Plugs)
            {
                if (!plug.Setup.Enabled || (!plug.Found && plug.Problem == "not on this body"))
                    continue;

                shown++;
                DrawPlugLine(plug);
            }

            foreach (var socket in runtime.Sockets)
            {
                if (!socket.Setup.Enabled || (!socket.Found && socket.Problem == "not on this body"))
                    continue;

                shown++;
                DrawSocketLine(socket);
            }

            // Hands only get a line while hand-holding is on.
            var hands = 0;
            var freeHands = 0;
            foreach (var hand in runtime.Hands)
            {
                if (!hand.Setup.Enabled || (!hand.Found && hand.Problem == "not on this body"))
                    continue;

                hands++;
                if (!Config.HandsEnabled)
                    continue;

                if (!hand.Found)
                    ImGui.TextColored(Warn, $"{hand.Setup.Name}: {hand.Problem}");
                else if (hand.Partner != null && hand.Weight > 0.01f)
                    ImGui.TextColored(Good, $"{hand.Setup.Name}: holding {hand.Partner.Owner.Label}'s {hand.Partner.Setup.Name.ToLowerInvariant()}");
                else
                    freeHands++;
            }

            if (freeHands > 0)
                ImGui.TextDisabled(freeHands == 1 ? "One hand free." : $"{freeHands} hands free.");

            if (shown == 0 && hands == 0)
            {
                WrapInCard();
                if (member.Source == SetupSource.Pair)
                    ImGui.TextDisabled("Its player switched every part off, or this body has none of the bones they chose.");
                else
                    ImGui.TextColored(Warn, "Nothing to link was found on this body. Press \"Set up\" to choose bones this body has.");
                ImGui.PopTextWrapPos();
            }
            else if (shown == 0 && !Config.HandsEnabled)
            {
                WrapInCard();
                ImGui.TextDisabled("This body has no plug or socket bones. Its hands can hold once hand-holding is ticked below.");
                ImGui.PopTextWrapPos();
            }
        }

        ImGui.Unindent(18f * scale);
        EndCard(accent);
        return remove;
    }

    /// <summary> What a setup holds, in a few words. </summary>
    private static string Summary(CharacterSetup setup)
    {
        var plugs = 0;
        var sockets = 0;
        var hands = 0;
        foreach (var plug in setup.Plugs ?? [])
            plugs += plug.Enabled ? 1 : 0;
        foreach (var socket in setup.Sockets ?? [])
            sockets += socket.Enabled ? 1 : 0;
        foreach (var hand in setup.Hands ?? [])
            hands += hand.Enabled ? 1 : 0;

        if (plugs + sockets + hands == 0)
            return "every part is off";

        return $"{Count(plugs, "plug")}, {Count(sockets, "socket")}, {Count(hands, "hand")}";
    }

    private static string Count(int number, string what) => number == 1 ? $"1 {what}" : $"{number} {what}s";

    private static string SocketLabel(SocketState socket) => $"{socket.Owner.Label}, {NameOf(socket.Setup)}";

    private static string NameOf(SocketSetup socket)
        => socket.Name.Length > 0 ? socket.Name : BoneNames.PlainName(socket.Bone) ?? socket.Bone;

    private void DrawPlugLine(PlugState plug)
    {
        var name = plug.Setup.Name.Length > 0 ? plug.Setup.Name : "Plug";

        if (!plug.Found)
        {
            ImGui.TextColored(Warn, $"{name}: {plug.Problem}");
            return;
        }

        if (plug.Target != null && plug.Solved && plug.Weight > 0.01f)
        {
            var target = SocketLabel(plug.Target);
            if (plug.Depth > 0.0005f)
            {
                ImGui.TextColored(Good, $"{name}: in {target}");
                ImGui.ProgressBar(plug.DepthFraction, new Vector2(CardInnerWidth, 0f), $"{plug.Depth * 100f:F1} cm deep");
            }
            else
            {
                ImGui.TextColored(Good, $"{name}: reaching for {target}");
                ImGui.ProgressBar(0f, new Vector2(CardInnerWidth, 0f), $"{(plug.Distance - plug.Length) * 100f:F1} cm to go");
            }

            if (plug.BendLimited)
                ImGui.TextDisabled("Bending as far as its joints allow.");
            return;
        }

        // Not linked: say why, so it is clear what to change.
        WrapInCard();
        if (plug.Nearest == null)
        {
            ImGui.TextDisabled($"{name}: no socket on another character");
        }
        else if (plug.NearestDistance > plug.ReachWorld)
        {
            ImGui.TextDisabled($"{name}: too far from {SocketLabel(plug.Nearest)} ({plug.NearestDistance * 100f:F0} cm away, reaches {plug.ReachWorld * 100f:F0} cm)");
        }
        else if (plug.NearestAngle > plug.Setup.MaxAngle * 0.8f)
        {
            ImGui.TextDisabled($"{name}: not pointing at {SocketLabel(plug.Nearest)} ({plug.NearestAngle:F0} degrees off, at most {plug.Setup.MaxAngle:F0})");
        }
        else
        {
            ImGui.TextDisabled($"{name}: {SocketLabel(plug.Nearest)} is turned away from it");
        }

        ImGui.PopTextWrapPos();
    }

    private static void DrawSocketLine(SocketState socket)
    {
        var name = NameOf(socket.Setup);
        if (!socket.Found)
        {
            ImGui.TextColored(Warn, $"{name}: {socket.Problem}");
            return;
        }

        if (socket.Occupant != null && socket.Amount > 0.001f)
            ImGui.TextColored(Good, $"{name}: reacting to {socket.Occupant.Owner.Label} ({socket.Amount * 100f:F0} %)");
        else
            ImGui.TextDisabled($"{name}: ready");
    }
}
