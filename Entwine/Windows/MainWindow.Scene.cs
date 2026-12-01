using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Bones;
using Entwine.Deform;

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

            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Add a character:");
            ImGui.SameLine();
            if (CharacterButtons("add") is { } picked)
            {
                if (deformer.Add(picked) == null)
                    sceneMessage = scene.Count >= Deformer.MaxMembers ? $"The scene holds at most {Deformer.MaxMembers} characters." : "That character has no name to remember it by.";
                else
                    sceneMessage = string.Empty;
            }

            var party = Config.PartyMode;
            if (ImGui.Checkbox("Add my party automatically", ref party))
            {
                Config.PartyMode = party;
                Config.Save();
            }

            Help("Party members who are nearby join the scene by themselves and leave it when they leave the party. Friends who run Entwine with this ticked see the same links without setting anything up. Nothing is sent to anyone: each computer works from the characters it sees.");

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

            var hands = Config.HandsEnabled;
            if (ImGui.Checkbox("Hands hold each other when close", ref hands))
            {
                Config.HandsEnabled = hands;
                Config.Save();
            }

            Help("When a hand comes within about 20 cm of another character's hand, the two arms bend so the palms meet, and let go again when they drift apart. Off by default, because it also changes poses where two hands just happen to be near each other.");

            if (sceneMessage.Length > 0)
                ImGui.TextColored(Warn, sceneMessage);

            ImGui.Separator();

            if (scene.Count == 0)
            {
                ImGui.PushTextWrapPos(0f);
                ImGui.TextDisabled("Nobody here yet. Add two characters: target one and press \"My target\", press \"Myself\", or choose from \"Nearby\". Then turn Entwine on. Plugs find the nearest socket on another character by themselves.");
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

            if (scene.Count > 0)
            {
                ImGui.Separator();
                DrawTestMotion();

                var guides = Config.ShowGuides;
                if (ImGui.Checkbox("Show guide lines", ref guides))
                {
                    Config.ShowGuides = guides;
                    Config.Save();
                }

                Help("Drawn over the game while a plug is linked. Cyan: the path the chain aims for. Orange dots: the chain bones. Magenta: the socket and the way into the body.");
            }
        }
    }

    private string sceneMessage = string.Empty;

    /// <summary> One character. Returns true when its Remove button was pressed. </summary>
    private bool DrawMemberCard(SceneMember member)
    {
        var remove = false;
        var runtime = member.Runtime;

        // A dot: green while the character is here, grey while it is away.
        var origin = ImGui.GetCursorScreenPos();
        var line = ImGui.GetTextLineHeight();
        ImGui.GetWindowDrawList().AddCircleFilled(origin + new Vector2(6f, line * 0.5f + 3f), 4.5f, ImGui.GetColorU32(member.Present ? Good : Dim));
        ImGui.Dummy(new Vector2(14f, line));
        ImGui.SameLine();

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(member.Name);
        if (member.FromParty)
        {
            ImGui.SameLine();
            ImGui.TextDisabled("(party)");
        }

        ImGui.SameLine(ImGui.GetContentRegionAvail().X - 118f + ImGui.GetCursorPosX());
        if (ImGui.SmallButton("Set up"))
        {
            setupName = member.Name;
            openSetupTab = true;
        }

        if (ImGui.IsItemHovered())
            Tooltip("Open this character's bones and settings in the Set up tab.");

        ImGui.SameLine();
        if (ImGui.SmallButton("Remove"))
            remove = true;

        ImGui.Indent(20f);
        if (!member.Present)
        {
            ImGui.TextDisabled("Not here right now. It will join again by itself when it appears.");
        }
        else if (!Config.Enabled)
        {
            ImGui.TextDisabled("Ready. Turn Entwine on to link.");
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
                ImGui.PushTextWrapPos(0f);
                ImGui.TextColored(Warn, "Nothing to link was found on this body. Press \"Set up\" to choose bones this body has.");
                ImGui.PopTextWrapPos();
            }
            else if (shown == 0 && !Config.HandsEnabled)
            {
                ImGui.PushTextWrapPos(0f);
                ImGui.TextDisabled("This body has no plug or socket bones. Its hands can hold once hand-holding is ticked above.");
                ImGui.PopTextWrapPos();
            }
        }

        ImGui.Unindent(20f);
        ImGui.Spacing();
        return remove;
    }

    private static string SocketLabel(SocketState socket) => $"{socket.Owner.Label}, {NameOf(socket.Setup)}";

    private static string NameOf(SocketSetup socket)
        => socket.Name.Length > 0 ? socket.Name : BoneNames.PlainName(socket.Bone) ?? socket.Bone;

    private static void DrawPlugLine(PlugState plug)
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
                ImGui.ProgressBar(plug.DepthFraction, new Vector2(-1f, 0f), $"{plug.Depth * 100f:F1} cm deep");
            }
            else
            {
                ImGui.TextColored(Good, $"{name}: reaching for {target}");
                ImGui.ProgressBar(0f, new Vector2(-1f, 0f), $"{(plug.Distance - plug.Length) * 100f:F1} cm to go");
            }

            if (plug.BendLimited)
                ImGui.TextDisabled("Bending as far as its joints allow.");
            return;
        }

        // Not linked: say why, so it is clear what to change.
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

    private void DrawTestMotion()
    {
        var deformer = plugin.Deformer;
        if (!ImGui.TreeNode("Try it: test motion"))
            return;

        ImGui.PushTextWrapPos(0f);
        ImGui.TextDisabled("Slides one character toward its partner and back, so you can watch a link without posing. It moves bones only; the character stays where it is.");
        ImGui.PopTextWrapPos();

        var mover = deformer.TestMover;
        ImGui.SetNextItemWidth(180f);
        if (ImGui.BeginCombo("moves", mover?.Name ?? "choose who"))
        {
            foreach (var member in deformer.Scene)
            {
                if (ImGui.Selectable(member.Name, ReferenceEquals(member, mover)))
                    deformer.TestMover = member;
            }

            ImGui.EndCombo();
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(!Config.Enabled || deformer.TestMover == null);
        if (ImGui.Button(deformer.TestRunning ? "Stop" : "Start"))
            deformer.TestRunning = !deformer.TestRunning;
        ImGui.EndDisabled();

        ImGui.SameLine();
        ImGui.TextDisabled(!Config.Enabled ? "turn Entwine on first" : deformer.TestMover == null ? "choose who moves" : deformer.TestStatus);

        Slider("Travel", Config.TestAmplitude, 0.01f, 0.5f, "%.2f m", v => Config.TestAmplitude = v);
        Slider("One cycle", Config.TestPeriod, 0.5f, 10f, "%.1f s", v => Config.TestPeriod = v);

        var bone = Config.TestBone;
        ImGui.SetNextItemWidth(150f);
        if (ImGui.InputText("Bone that is moved", ref bone, 64))
            Config.TestBone = bone.Trim();
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        Help("n_hara moves the whole body. Any other bone moves only what hangs below it.");

        ImGui.TreePop();
    }
}
