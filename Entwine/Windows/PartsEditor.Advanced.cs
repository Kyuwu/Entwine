using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Every setting of a character's plugs, sockets and hands, bone names included. </summary>
internal sealed partial class PartsEditor
{
    private static readonly WayIn[] WayInChoices = Enum.GetValues<WayIn>();
    private static readonly SocketKind[] KindChoices = Enum.GetValues<SocketKind>();
    private static readonly ReactionShape[] ShapeChoices = Enum.GetValues<ReactionShape>();

    private void DrawEverySetting(CharacterSetup setup, SceneMember? sceneMember, Func<List<string>> bones)
    {
        if (!Ui.BeginCard("every"))
        {
            Ui.EndCard();
            return;
        }

        Ui.Heading(FontAwesomeIcon.SlidersH, "Every setting");
        Ui.Wrapped("Parts whose bones this body does not have simply stay idle, so there is no need to remove them.");

        // Plugs and sockets only with adult content on.
        var adult = Config.AdultContent;
        var plugs = setup.Plugs ??= [];
        for (var i = 0; adult && i < plugs.Count; i++)
        {
            ImGui.PushID($"plug{i}");
            if (DrawPlug(plugs[i], sceneMember, bones, i))
            {
                // Replaced, never changed in place, as every list in a setup is. The gate, held while this is drawn,
                // is what keeps a sync plugin that reads the setup from its own thread from seeing it half changed.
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
        for (var i = 0; adult && i < sockets.Count; i++)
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
        if (adult)
        {
            ImGui.BeginDisabled((setup.Plugs?.Count ?? 0) >= MaxPlugs);
            if (Ui.Button("Add a plug", FontAwesomeIcon.Plus))
            {
                setup.Plugs = new List<PlugSetup>(setup.Plugs ?? []) { new() { Name = "New plug", Bones = string.Empty } };
                Config.Save();
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled((setup.Sockets?.Count ?? 0) >= MaxSockets);
            if (Ui.Button("Add a socket", FontAwesomeIcon.Plus))
            {
                setup.Sockets = new List<SocketSetup>(setup.Sockets ?? []) { new() { Name = "New socket", Reactions = [] } };
                Config.Save();
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
        }

        ImGui.BeginDisabled((setup.Hands?.Count ?? 0) >= MaxHands);
        if (Ui.Button("Add a hand", FontAwesomeIcon.Plus))
        {
            setup.Hands = new List<HandSetup>(setup.Hands ?? []) { new() { Name = "New hand" } };
            Config.Save();
        }

        ImGui.EndDisabled();
        Ui.EndCard();
    }

    /// <summary> The switch and the name every part starts with. </summary>
    private void OnAndName(bool on, Action<bool> setOn, string name, Action<string> setName)
    {
        var flipped = on;
        if (Ui.Switch("##on", ref flipped))
        {
            setOn(flipped);
            Config.Save();
        }

        ImGui.SameLine();
        var text = name;
        ImGui.SetNextItemWidth(170f * S);
        if (ImGui.InputText("Name", ref text, NameLength))
            setName(text);
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
    }

    /// <summary> One plug. Returns true when it should be removed. </summary>
    private bool DrawPlug(PlugSetup plug, SceneMember? sceneMember, Func<List<string>> bones, int index)
    {
        if (!ImGui.CollapsingHeader($"Plug: {plug.Name}###header"))
            return false;

        var remove = false;
        ImGui.Indent();
        OnAndName(plug.Enabled, v => plug.Enabled = v, plug.Name, v => plug.Name = v);

        var chain = plug.Bones;
        ImGui.SetNextItemWidth(-110f * S);
        if (ImGui.InputText("##bones", ref chain, ChainLength))
            plug.Bones = chain;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        ImGui.SameLine();
        if (boneCombo.Draw("##add", bones, string.Empty, "Add bone") is { } added)
        {
            plug.Bones = plug.Bones.Trim().Length == 0 ? added : $"{plug.Bones.Trim().TrimEnd(',')}, {added}";
            Config.Save();
        }

        ImGui.TextColored(Theme.Muted, "Chain bones from base to tip, separated by commas.");

        // What the engine made of it, when the character is in the scene and Entwine is on.
        if (sceneMember != null && Config.Enabled && index < sceneMember.Runtime.Plugs.Count && ReferenceEquals(sceneMember.Runtime.Plugs[index].Setup, plug))
        {
            var state = sceneMember.Runtime.Plugs[index];
            if (state.Found)
                ImGui.TextColored(Theme.Good, $"Found on this body: {state.Count} bones.");
            else if (plug.Enabled)
                Ui.Wrapped(state.NotOnBody ? "This body does not have the first bone, so the plug stays idle." : state.Problem, Theme.Warn);
        }

        Slider("Reach", plug.Reach, 0.5f, 4f, "%.2f x its length", v => plug.Reach = v,
            "How close a socket has to be before the plug reacts, measured from the chain's base in chain lengths. 1.6 means it starts to react a little before its tip could touch.");
        Slider("Widest angle", plug.MaxAngle, 10f, 150f, "%.0f deg", v => plug.MaxAngle = v,
            "How far off to the side a socket may be, measured from where the chain points. Smaller: it only reacts to sockets in front of it.");
        Slider("Softness", plug.Softness, 0f, 1f, "%.2f", v => plug.Softness = v,
            "0: follows the socket exactly. Higher: it trails behind and settles, which reads as weight. Once it is going in it always follows exactly.");
        Slider("Bend per joint", plug.MaxBend, 5f, 180f, "%.0f deg", v => plug.MaxBend = v,
            "The most each joint of the chain may bend. Lower keeps the chain from folding sharply; it then stops short of sockets it cannot reach without folding.");
        Slider("Cling on the way out", plug.MaxStretch, 1f, 2f, "%.2f x", v => plug.MaxStretch = v,
            "After it was inside, the chain stretches up to this much before it lets go. 1 means it never stretches.");
        Slider("Tip length", plug.TipLength, 0f, 3f, "%.2f x last segment", v => plug.TipLength = v,
            "How far the model reaches past the last bone, as a multiple of the distance between the last two bones. Raise it if the tip pokes through; lower it if it stops short.");

        if (Ui.Button("Remove this plug", FontAwesomeIcon.Trash))
            remove = true;

        ImGui.Unindent();
        ImGui.Spacing();
        return remove;
    }

    /// <summary> One socket. Returns true when it should be removed. </summary>
    private bool DrawSocket(SocketSetup socket, SceneMember? sceneMember, Func<List<string>> bones, int index)
    {
        if (!ImGui.CollapsingHeader($"Socket: {socket.Name}###header"))
            return false;

        var remove = false;
        ImGui.Indent();
        OnAndName(socket.Enabled, v => socket.Enabled = v, socket.Name, v => socket.Name = v);
        BoneField("Bone", socket.Bone, v => socket.Bone = v, bones, null);

        if (sceneMember != null && Config.Enabled && socket.Enabled && index < sceneMember.Runtime.Sockets.Count && ReferenceEquals(sceneMember.Runtime.Sockets[index].Setup, socket))
        {
            var state = sceneMember.Runtime.Sockets[index];
            if (state.Found)
                ImGui.TextColored(Theme.Good, "Found on this body.");
            else
                Ui.Wrapped(state.NotOnBody ? "This body does not have that bone, so the socket stays idle." : state.Problem, Theme.Warn);
        }

        ImGui.SetNextItemWidth(170f * S);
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

        Ui.Help("Has a depth: the bones below react more the deeper the plug is. Passes through: they react fully while anything is in it, like a ring or a hand.");

        ImGui.SetNextItemWidth(170f * S);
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

        Ui.Help("Which direction counts as into the socket. Automatic works for most bones: halfway between how the plug arrives and the direction of the bone this one hangs on, which lies inside the body. Straight in ignores the body. The bone axes are for sockets that need an exact direction.");

        if (socket.Kind == SocketKind.Hole)
        {
            Slider("Fully in at", socket.FullDepth, 0.1f, 1f, "%.2f of the plug", v => socket.FullDepth = v,
                "How much of the plug's length has to be inside for the bones below to react fully.");
        }

        SpotField(socket, socket.Offset, v => socket.Offset = v,
            "Moves the spot plugs aim for off the bone, in metres along the bone's own X, Y and Z. The way in is still told from the bone itself. While the mouse is on this, the spot shows on the body.");

        DrawReactions(socket, bones);

        if (Ui.Button("Remove this socket", FontAwesomeIcon.Trash))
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
            Ui.Wrapped("Hand-holding is off. Switch on Hands on the Scene tab.", Theme.Warn);

        OnAndName(hand.Enabled, v => hand.Enabled = v, hand.Name, v => hand.Name = v);
        BoneField("Upper arm", hand.Upper, v => hand.Upper = v, bones, null);
        BoneField("Forearm", hand.Lower, v => hand.Lower = v, bones, null);
        BoneField("Hand", hand.End, v => hand.End = v, bones, "The hand bone sits at the wrist.");
        BoneField("Palm", hand.Grip, v => hand.Grip = v, bones,
            "A bone further into the hand, such as the first bone of the middle finger. The point halfway between it and the wrist is where the two hands meet. Leave empty to meet at the wrist.");

        if (sceneMember != null && Config.Enabled && hand.Enabled && index < sceneMember.Runtime.Hands.Count && ReferenceEquals(sceneMember.Runtime.Hands[index].Setup, hand))
        {
            var state = sceneMember.Runtime.Hands[index];
            if (state.Found)
                ImGui.TextColored(Theme.Good, "Found on this body.");
            else
                Ui.Wrapped(state.NotOnBody ? "This body does not have that upper arm bone, so the hand stays idle." : state.Problem, Theme.Warn);
        }

        Slider("Takes hold within", hand.GrabDistance, 0.02f, 0.6f, "%.2f m", v => hand.GrabDistance = v,
            "How close two hands have to come before they take hold. The hold tightens over the last part of this distance and loosens the same way when they drift apart.");
        Slider("Fingers close", hand.FingerCurl, 0f, 1f, "%.2f", v => hand.FingerCurl = v,
            "How far the fingers close around the other hand. 0 leaves them as the animation has them.");
        var facePalms = hand.FacePalms;
        if (Ui.LabeledSwitch("Turn the palm toward the other hand", ref facePalms,
                "While holding, the wrist turns so the two palms touch and the hands lie across each other. Both hands need this on."))
        {
            hand.FacePalms = facePalms;
            Config.Save();
        }

        SpotField(hand, hand.Offset, v => hand.Offset = v,
            "Moves the spot that meets the other hand, in metres along the hand bone's own X, Y and Z. While the mouse is on this, the spot shows on the body.");

        if (Ui.Button("Remove this hand", FontAwesomeIcon.Trash))
            remove = true;

        ImGui.Unindent();
        ImGui.Spacing();
        return remove;
    }

    /// <summary> The spot where a part takes hold, as three numbers. It is marked on the body while the mouse is on them. </summary>
    private void SpotField(object part, Vector3 offset, Action<Vector3> set, string help)
    {
        var limit = new Vector3(CharacterSetup.SpotLimit);
        ImGui.SetNextItemWidth(200f * S);
        if (ImGui.DragFloat3("Hitbox shift (m)", ref offset, 0.0005f, -CharacterSetup.SpotLimit, CharacterSetup.SpotLimit, "%.4f"))
            set(Vector3.Clamp(offset, -limit, limit));
        if (ImGui.IsItemHovered() || ImGui.IsItemActive())
            plugin.Overlay.ShowSpotOf(part);
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        Ui.Help(help);
    }

    /// <summary> A bone name with its picker on one line. </summary>
    private void BoneField(string label, string value, Action<string> set, Func<List<string>> bones, string? help)
    {
        ImGui.PushID(label);
        var text = value;
        ImGui.SetNextItemWidth(170f * S);
        if (ImGui.InputText(label, ref text, BoneLength))
            set(text.Trim());
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        ImGui.SameLine();
        if (boneCombo.Draw("##pick", bones, value) is { } picked)
        {
            set(picked);
            Config.Save();
        }

        if (help != null)
            Ui.Help(help);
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
            ImGui.SetNextItemWidth(160f * S);
            if (ImGui.InputText("##bone", ref bone, BoneLength))
                reaction.Bone = bone.Trim();
            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            ImGui.SameLine();
            if (boneCombo.Draw("##pick", bones, reaction.Bone) is { } picked)
            {
                reaction.Bone = picked;
                Config.Save();
            }

            ImGui.SameLine();
            if (Ui.IconButton("remove", FontAwesomeIcon.Trash, "Remove this bone from the reaction."))
                remove = i;

            var scale = reaction.Scale;
            ImGui.SetNextItemWidth(200f * S);
            if (ImGui.DragFloat3("Size", ref scale, 0.01f, CharacterSetup.MinReactionScale, CharacterSetup.MaxReactionScale, "%.2f"))
                reaction.Scale = Vector3.Clamp(scale, new Vector3(CharacterSetup.MinReactionScale), new Vector3(CharacterSetup.MaxReactionScale));
            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            Ui.Help("The bone's size at full effect, along its own X, Y and Z. 1 leaves it as it is.");

            var offset = reaction.Offset;
            ImGui.SetNextItemWidth(200f * S);
            if (ImGui.DragFloat3("Shift (m)", ref offset, 0.0005f, -0.2f, 0.2f, "%.4f"))
                reaction.Offset = Vector3.Clamp(offset, new Vector3(-0.2f), new Vector3(0.2f));
            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            Ui.Help("How far the bone moves at full effect, in metres along its own X, Y and Z.");

            if (socket.Kind == SocketKind.Hole)
            {
                var from = reaction.From;
                var to = reaction.To;
                ImGui.SetNextItemWidth(200f * S);
                if (ImGui.DragFloatRange2("Depth range", ref from, ref to, 0.005f, 0f, 1f, "from %.2f", "to %.2f"))
                {
                    reaction.From = Math.Clamp(from, 0f, 1f);
                    reaction.To = Math.Clamp(to, 0f, 1f);
                }

                if (ImGui.IsItemDeactivatedAfterEdit())
                    Config.Save();
                Ui.Help("Where along the depth this bone reacts: 0 is the entrance, 1 is fully in. Give several bones ranges that follow one another to make an effect that travels inward.");

                ImGui.SetNextItemWidth(200f * S);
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

                Ui.Help("Grows and stays: the effect builds up over the depth range and remains. Comes and goes: it peaks in the middle of the range and is gone at the end, for a bulge that moves along.");
            }

            var girth = reaction.FollowGirth;
            if (Ui.LabeledSwitch("More for a thicker plug", ref girth,
                    "Scales the size change by how thick the plug is where it enters, read from the scale of its chain bones. A plug made thicker with Customize+ then opens the socket further."))
            {
                reaction.FollowGirth = girth;
                Config.Save();
            }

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

        ImGui.BeginDisabled(reactions.Count >= MaxReactions);
        if (Ui.Button("Add a bone", FontAwesomeIcon.Plus))
        {
            socket.Reactions = new List<Reaction>(socket.Reactions ?? []) { new() { Bone = socket.Bone } };
            Config.Save();
        }

        ImGui.EndDisabled();
        ImGui.TreePop();
    }
}
