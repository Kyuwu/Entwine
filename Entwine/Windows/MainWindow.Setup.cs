using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The advanced part of a character's setup: every setting of its plugs, sockets and hands. </summary>
internal sealed partial class MainWindow
{
    private static readonly WayIn[] WayInChoices = Enum.GetValues<WayIn>();
    private static readonly SocketKind[] KindChoices = Enum.GetValues<SocketKind>();
    private static readonly ReactionShape[] ShapeChoices = Enum.GetValues<ReactionShape>();

    // The character being set up by hand on the Debug tab.
    private string setupName = string.Empty;
    private string setupMessage = string.Empty;
    private bool setupMessageBad;

    /// <summary> Every setting of every part. Reached through "Every setting (advanced)" under a character's parts. </summary>
    private void DrawAdvancedSetup(CharacterSetup setup, SceneMember? sceneMember, Func<List<string>> bones)
    {
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextDisabled("Parts whose bones this body does not have simply stay idle, so there is no need to remove them.");
            ImGui.PopTextWrapPos();

            var plugs = setup.Plugs ??= [];
            for (var i = 0; i < plugs.Count; i++)
            {
                ImGui.PushID($"plug{i}");
                if (DrawPlug(setup, plugs[i], sceneMember, bones, i))
                {
                    // The render hook may be walking the list, so it is replaced, never changed in place.
                    var next = new List<PlugSetup>(plugs);
                    next.RemoveAt(i);
                    setup.Plugs = next;
                    Config.Save();
                    ImGui.PopID();
                    break;
                }

                ImGui.PopID();
            }

            var sockets = setup.Sockets ??= [];
            for (var i = 0; i < sockets.Count; i++)
            {
                ImGui.PushID($"socket{i}");
                if (DrawSocket(sockets[i], sceneMember, bones, i))
                {
                    var next = new List<SocketSetup>(sockets);
                    next.RemoveAt(i);
                    setup.Sockets = next;
                    Config.Save();
                    ImGui.PopID();
                    break;
                }

                ImGui.PopID();
            }

            var hands = setup.Hands ??= [];
            for (var i = 0; i < hands.Count; i++)
            {
                ImGui.PushID($"hand{i}");
                if (DrawHand(hands[i], sceneMember, bones, i))
                {
                    var next = new List<HandSetup>(hands);
                    next.RemoveAt(i);
                    setup.Hands = next;
                    Config.Save();
                    ImGui.PopID();
                    break;
                }

                ImGui.PopID();
            }

            ImGui.Spacing();
            ImGui.BeginDisabled((setup.Plugs?.Count ?? 0) >= 4);
            if (ImGui.Button("Add a plug"))
            {
                setup.Plugs = new List<PlugSetup>(setup.Plugs ?? []) { new() { Name = "New plug", Bones = string.Empty } };
                Config.Save();
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled((setup.Sockets?.Count ?? 0) >= 8);
            if (ImGui.Button("Add a socket"))
            {
                setup.Sockets = new List<SocketSetup>(setup.Sockets ?? []) { new() { Name = "New socket", Reactions = [] } };
                Config.Save();
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled((setup.Hands?.Count ?? 0) >= 4);
            if (ImGui.Button("Add a hand"))
            {
                setup.Hands = new List<HandSetup>(setup.Hands ?? []) { new() { Name = "New hand" } };
                Config.Save();
            }

            ImGui.EndDisabled();

            ImGui.Separator();
            Slider("Fade time", Config.BlendTime, 0f, 1.5f, "%.2f s", v => Config.BlendTime = v,
                "How long an effect takes to come in or go out, for every character. Longer is gentler.");
        }
    }

    private void DrawSetupActions(CharacterSetup setup)
    {
        if (ImGui.Button("Copy code"))
        {
            ImGui.SetClipboardText(ShareCode.Encode(setup));
            Say("Copied. Keep it as a backup, or send it to a friend any way you like; they paste it into this character's setup on the Debug tab.", bad: false);
        }

        if (ImGui.IsItemHovered())
            Tooltip("Puts this character's whole setup on the clipboard as one line of text. A friend who pastes it sees this character behave the same on their screen. This is the way to pass a setup on without a sync plugin.");

        ImGui.SameLine();
        if (ImGui.Button("Paste code"))
        {
            if (ShareCode.TryDecode(ImGui.GetClipboardText(), out var pasted, out var problem))
            {
                // Same object, new contents: the scene keeps pointing at it.
                setup.Plugs = pasted.Plugs;
                setup.Sockets = pasted.Sockets;
                setup.Hands = pasted.Hands;
                Config.Save();
                Say($"Pasted: {ShareCode.Describe(pasted)}.", bad: false);
            }
            else
            {
                Say(problem, bad: true);
            }
        }

        if (ImGui.IsItemHovered())
            Tooltip("Replaces this character's setup with the code on the clipboard. Every value in it is checked and kept within safe limits.");

        ImGui.SameLine();
        if (ImGui.Button("Back to defaults"))
        {
            var fresh = CharacterSetup.CreateDefault(setup.Name);
            setup.Plugs = fresh.Plugs;
            setup.Sockets = fresh.Sockets;
            setup.Hands = fresh.Hands;
            Config.Save();
            Say("Back to the defaults for IVCS bodies.", bad: false);
        }

        if (setupMessage.Length > 0)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(setupMessageBad ? Bad : Good, setupMessage);
            ImGui.PopTextWrapPos();
        }
    }

    private void Say(string message, bool bad)
    {
        setupMessage = message;
        setupMessageBad = bad;
    }

    /// <summary> One plug. Returns true when it should be removed. </summary>
    private bool DrawPlug(CharacterSetup setup, PlugSetup plug, SceneMember? sceneMember, Func<List<string>> bones, int index)
    {
        if (!ImGui.CollapsingHeader($"Plug: {plug.Name}###header", ImGuiTreeNodeFlags.DefaultOpen))
            return false;

        var remove = false;
        ImGui.Indent();

        var on = plug.Enabled;
        if (ImGui.Checkbox("On", ref on))
        {
            plug.Enabled = on;
            Config.Save();
        }

        ImGui.SameLine();
        var name = plug.Name;
        ImGui.SetNextItemWidth(160f);
        if (ImGui.InputText("Name", ref name, 32))
            plug.Name = name;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();

        var chain = plug.Bones;
        ImGui.SetNextItemWidth(-100f);
        if (ImGui.InputText("##bones", ref chain, 512))
            plug.Bones = chain;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        ImGui.SameLine();
        if (BonePicker("##add", bones, string.Empty, "Add bone") is { } added)
        {
            plug.Bones = plug.Bones.Trim().Length == 0 ? added : $"{plug.Bones.Trim().TrimEnd(',')}, {added}";
            Config.Save();
        }

        ImGui.TextDisabled("Chain bones from base to tip, separated by commas.");

        // What the engine made of it, when the character is in the scene and Entwine is on.
        if (sceneMember != null && Config.Enabled && index < sceneMember.Runtime.Plugs.Count && ReferenceEquals(sceneMember.Runtime.Plugs[index].Setup, plug))
        {
            var state = sceneMember.Runtime.Plugs[index];
            if (state.Found)
                ImGui.TextColored(Good, $"Found on this body: {state.Count} bones.");
            else if (plug.Enabled)
                ImGui.TextColored(Warn, state.Problem == "not on this body" ? "This body does not have the first bone, so the plug stays idle." : state.Problem);
        }

        Slider("Reach", plug.Reach, 0.5f, 4f, "%.2f x its length", v => plug.Reach = v,
            "How close a socket has to be before the plug reacts, measured from the chain's base in chain lengths. 1.6 means it starts to react a little before its tip could touch.");
        Slider("Widest angle", plug.MaxAngle, 10f, 150f, "%.0f deg", v => plug.MaxAngle = v,
            "How far off to the side a socket may be, measured from where the chain points. Smaller: it only reacts to sockets in front of it.");

        if (ImGui.TreeNode("More"))
        {
            Slider("Softness", plug.Softness, 0f, 1f, "%.2f", v => plug.Softness = v,
                "0: follows the socket exactly. Higher: it trails behind and settles, which reads as weight. Once it is going in it always follows exactly.");
            Slider("Bend per joint", plug.MaxBend, 5f, 180f, "%.0f deg", v => plug.MaxBend = v,
                "The most each joint of the chain may bend. Lower keeps the chain from folding sharply; it then stops short of sockets it cannot reach without folding.");
            Slider("Cling on the way out", plug.MaxStretch, 1f, 2f, "%.2f x", v => plug.MaxStretch = v,
                "After it was inside, the chain stretches up to this much before it lets go. 1 means it never stretches.");
            Slider("Tip length", plug.TipLength, 0f, 3f, "%.2f x last segment", v => plug.TipLength = v,
                "How far the model reaches past the last bone, as a multiple of the distance between the last two bones. Raise it if the tip pokes through; lower it if it stops short.");
            ImGui.TreePop();
        }

        if (ImGui.SmallButton("Remove this plug"))
            remove = true;

        ImGui.Unindent();
        ImGui.Spacing();
        return remove;
    }

    /// <summary> One socket. Returns true when it should be removed. </summary>
    private bool DrawSocket(SocketSetup socket, SceneMember? sceneMember, Func<List<string>> bones, int index)
    {
        if (!ImGui.CollapsingHeader($"Socket: {socket.Name}###header", ImGuiTreeNodeFlags.DefaultOpen))
            return false;

        var remove = false;
        ImGui.Indent();

        var on = socket.Enabled;
        if (ImGui.Checkbox("On", ref on))
        {
            socket.Enabled = on;
            Config.Save();
        }

        ImGui.SameLine();
        var name = socket.Name;
        ImGui.SetNextItemWidth(160f);
        if (ImGui.InputText("Name", ref name, 32))
            socket.Name = name;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();

        var bone = socket.Bone;
        ImGui.SetNextItemWidth(160f);
        if (ImGui.InputText("Bone", ref bone, 64))
            socket.Bone = bone.Trim();
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        ImGui.SameLine();
        if (BonePicker("##pick", bones, socket.Bone) is { } picked)
        {
            socket.Bone = picked;
            Config.Save();
        }

        if (sceneMember != null && Config.Enabled && socket.Enabled && index < sceneMember.Runtime.Sockets.Count && ReferenceEquals(sceneMember.Runtime.Sockets[index].Setup, socket))
        {
            var state = sceneMember.Runtime.Sockets[index];
            if (state.Found)
                ImGui.TextColored(Good, "Found on this body.");
            else
                ImGui.TextColored(Warn, state.Problem == "not on this body" ? "This body does not have that bone, so the socket stays idle." : state.Problem);
        }

        ImGui.SetNextItemWidth(160f);
        if (ImGui.BeginCombo("Kind", socket.Kind == SocketKind.Hole ? "has a depth" : "passes through"))
        {
            foreach (var choice in KindChoices)
            {
                if (ImGui.Selectable(choice == SocketKind.Hole ? "has a depth" : "passes through", choice == socket.Kind))
                {
                    socket.Kind = choice;
                    Config.Save();
                }
            }

            ImGui.EndCombo();
        }

        Help("Has a depth: the bones below react more the deeper the plug is. Passes through: they react fully while anything is in it, like a ring or a hand.");

        ImGui.SetNextItemWidth(160f);
        if (ImGui.BeginCombo("Way in", socket.WayIn.Label()))
        {
            foreach (var choice in WayInChoices)
            {
                if (ImGui.Selectable(choice.Label(), choice == socket.WayIn))
                {
                    socket.WayIn = choice;
                    Config.Save();
                }
            }

            ImGui.EndCombo();
        }

        Help("Which direction counts as into the socket. Automatic works for most bones: halfway between how the plug arrives and the direction of the bone this one hangs on, which lies inside the body. Straight in ignores the body. The bone axes are for sockets that need an exact direction.");

        if (socket.Kind == SocketKind.Hole)
        {
            Slider("Fully in at", socket.FullDepth, 0.1f, 1f, "%.2f of the plug", v => socket.FullDepth = v,
                "How much of the plug's length has to be inside for the bones below to react fully.");
        }

        DrawReactions(socket, bones);

        if (ImGui.SmallButton("Remove this socket"))
            remove = true;

        ImGui.Unindent();
        ImGui.Spacing();
        return remove;
    }

    /// <summary> One hand. Returns true when it should be removed. </summary>
    private bool DrawHand(HandSetup hand, SceneMember? sceneMember, Func<List<string>> bones, int index)
    {
        if (!ImGui.CollapsingHeader($"Hand: {hand.Name}###header"))
            return false;

        var remove = false;
        ImGui.Indent();

        if (!Config.HandsEnabled)
            ImGui.TextColored(Warn, "Hand-holding is off. Tick \"Hands hold each other when close\" on the Scene tab.");

        var on = hand.Enabled;
        if (ImGui.Checkbox("On", ref on))
        {
            hand.Enabled = on;
            Config.Save();
        }

        ImGui.SameLine();
        var name = hand.Name;
        ImGui.SetNextItemWidth(160f);
        if (ImGui.InputText("Name", ref name, 32))
            hand.Name = name;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();

        BoneField("Upper arm", hand.Upper, v => hand.Upper = v, bones, null);
        BoneField("Forearm", hand.Lower, v => hand.Lower = v, bones, null);
        BoneField("Hand", hand.End, v => hand.End = v, bones, "The hand bone sits at the wrist.");
        BoneField("Palm", hand.Grip, v => hand.Grip = v, bones,
            "A bone further into the hand, such as the first bone of the middle finger. The point halfway between it and the wrist is where the two hands meet. Leave empty to meet at the wrist.");

        if (sceneMember != null && Config.Enabled && hand.Enabled && index < sceneMember.Runtime.Hands.Count && ReferenceEquals(sceneMember.Runtime.Hands[index].Setup, hand))
        {
            var state = sceneMember.Runtime.Hands[index];
            if (state.Found)
                ImGui.TextColored(Good, "Found on this body.");
            else
                ImGui.TextColored(Warn, state.Problem == "not on this body" ? "This body does not have that upper arm bone, so the hand stays idle." : state.Problem);
        }

        Slider("Takes hold within", hand.GrabDistance, 0.02f, 0.6f, "%.2f m", v => hand.GrabDistance = v,
            "How close two hands have to come before they take hold. The hold tightens over the last part of this distance and loosens the same way when they drift apart.");
        Slider("Fingers close", hand.FingerCurl, 0f, 1f, "%.2f", v => hand.FingerCurl = v,
            "How far the fingers close around the other hand. 0 leaves them as the animation has them.");
        var facePalms = hand.FacePalms;
        if (ImGui.Checkbox("Turn the palm toward the other hand", ref facePalms))
        {
            hand.FacePalms = facePalms;
            Config.Save();
        }

        Help("While holding, the wrist turns so the two palms touch and the hands lie across each other. Both hands need this ticked.");

        if (ImGui.SmallButton("Remove this hand"))
            remove = true;

        ImGui.Unindent();
        ImGui.Spacing();
        return remove;
    }

    /// <summary> A bone name with its picker on one line. </summary>
    private void BoneField(string label, string value, Action<string> set, Func<List<string>> bones, string? help)
    {
        ImGui.PushID(label);
        var text = value;
        ImGui.SetNextItemWidth(160f);
        if (ImGui.InputText(label, ref text, 64))
            set(text.Trim());
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        ImGui.SameLine();
        if (BonePicker("##pick", bones, value) is { } picked)
        {
            set(picked);
            Config.Save();
        }

        if (help != null)
            Help(help);
        ImGui.PopID();
    }

    private void DrawReactions(SocketSetup socket, Func<List<string>> bones)
    {
        var reactions = socket.Reactions ??= [];
        if (!ImGui.TreeNode($"Bones that react ({reactions.Count})###reactions"))
            return;

        var remove = -1;
        for (var i = 0; i < reactions.Count; i++)
        {
            var reaction = reactions[i];
            ImGui.PushID(i);

            var bone = reaction.Bone;
            ImGui.SetNextItemWidth(150f);
            if (ImGui.InputText("##bone", ref bone, 64))
                reaction.Bone = bone.Trim();
            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            ImGui.SameLine();
            if (BonePicker("##pick", bones, reaction.Bone) is { } picked)
            {
                reaction.Bone = picked;
                Config.Save();
            }

            ImGui.SameLine();
            if (ImGui.SmallButton("Remove"))
                remove = i;

            var scale = reaction.Scale;
            ImGui.SetNextItemWidth(190f);
            if (ImGui.DragFloat3("Size", ref scale, 0.01f, 0.1f, 4f, "%.2f"))
                reaction.Scale = System.Numerics.Vector3.Clamp(scale, new System.Numerics.Vector3(0.1f), new System.Numerics.Vector3(4f));
            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            Help("The bone's size at full effect, along its own X, Y and Z. 1 leaves it as it is.");

            var offset = reaction.Offset;
            ImGui.SetNextItemWidth(190f);
            if (ImGui.DragFloat3("Shift (m)", ref offset, 0.0005f, -0.2f, 0.2f, "%.4f"))
                reaction.Offset = System.Numerics.Vector3.Clamp(offset, new System.Numerics.Vector3(-0.2f), new System.Numerics.Vector3(0.2f));
            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            Help("How far the bone moves at full effect, in metres along its own X, Y and Z.");

            if (socket.Kind == SocketKind.Hole)
            {
                var from = reaction.From;
                var to = reaction.To;
                ImGui.SetNextItemWidth(190f);
                if (ImGui.DragFloatRange2("Depth range", ref from, ref to, 0.005f, 0f, 1f, "from %.2f", "to %.2f"))
                {
                    reaction.From = Math.Clamp(from, 0f, 1f);
                    reaction.To = Math.Clamp(to, 0f, 1f);
                }

                if (ImGui.IsItemDeactivatedAfterEdit())
                    Config.Save();
                Help("Where along the depth this bone reacts: 0 is the entrance, 1 is fully in. Give several bones ranges that follow one another to make an effect that travels inward.");

                ImGui.SetNextItemWidth(190f);
                if (ImGui.BeginCombo("Shape", reaction.Shape == ReactionShape.Ramp ? "grows and stays" : "comes and goes"))
                {
                    foreach (var choice in ShapeChoices)
                    {
                        if (ImGui.Selectable(choice == ReactionShape.Ramp ? "grows and stays" : "comes and goes", choice == reaction.Shape))
                        {
                            reaction.Shape = choice;
                            Config.Save();
                        }
                    }

                    ImGui.EndCombo();
                }

                Help("Grows and stays: the effect builds up over the depth range and remains. Comes and goes: it peaks in the middle of the range and is gone at the end, for a bulge that moves along.");
            }

            var girth = reaction.FollowGirth;
            if (ImGui.Checkbox("More for a thicker plug", ref girth))
            {
                reaction.FollowGirth = girth;
                Config.Save();
            }

            Help("Scales the size change by how thick the plug is where it enters, read from the scale of its chain bones. A plug made thicker with Customize+ then opens the socket further.");

            ImGui.PopID();
            ImGui.Separator();
        }

        if (remove >= 0)
        {
            var next = new List<Reaction>(reactions);
            next.RemoveAt(remove);
            socket.Reactions = next;
            Config.Save();
        }

        ImGui.BeginDisabled(reactions.Count >= 12);
        if (ImGui.SmallButton("Add a bone"))
        {
            socket.Reactions = new List<Reaction>(socket.Reactions ?? []) { new() { Bone = socket.Bone } };
            Config.Save();
        }

        ImGui.EndDisabled();
        ImGui.TreePop();
    }
}
