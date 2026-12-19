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
        Ui.Wrapped("Parts this body can't use stay idle. No need to remove them.");

        var adult = Config.AdultContent;
        var plugs = setup.Plugs ??= [];
        for (var i = 0; adult && i < plugs.Count; i++)
        {
            ImGui.PushID($"plug{i}");
            if (DrawPlug(setup, plugs[i], sceneMember, bones, i))
            {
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
            if (DrawSocket(setup, sockets[i], sceneMember, bones, i))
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
            var plugsFull = PlugsFull(setup);
            ImGui.BeginDisabled(plugsFull);
            if (Ui.Button("Add a plug", FontAwesomeIcon.Plus, tooltip: plugsFull ? Full(PartTemplates.MostOwnPlugs, "added plugs") : null))
            {
                var made = new PlugSetup { Name = "New plug", Bones = string.Empty };
                setup.Plugs = new List<PlugSetup>(setup.Plugs ?? []) { made };
                PartTemplates.Switch(setup, made, true);
                Config.Save();
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            var socketsFull = (setup.Sockets?.Count ?? 0) >= MaxSockets;
            ImGui.BeginDisabled(socketsFull);
            if (Ui.Button("Add a socket", FontAwesomeIcon.Plus, tooltip: socketsFull ? Full(MaxSockets, "sockets") : null))
            {
                var made = new SocketSetup { Name = "New socket", Reactions = [] };
                setup.Sockets = new List<SocketSetup>(setup.Sockets ?? []) { made };
                PartTemplates.Switch(setup, made, true);
                Config.Save();
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
        }

        var handsFull = (setup.Hands?.Count ?? 0) >= MaxHands;
        ImGui.BeginDisabled(handsFull);
        if (Ui.Button("Add a hand", FontAwesomeIcon.Plus, tooltip: handsFull ? Full(MaxHands, "hands") : null))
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

    /// <summary> One plug. </summary>
    private bool DrawPlug(CharacterSetup setup, PlugSetup plug, SceneMember? sceneMember, Func<List<string>> bones, int index)
    {
        if (!ImGui.CollapsingHeader($"Plug: {plug.Name}###header"))
            return false;

        var remove = false;
        ImGui.Indent();
        OnAndName(plug.Enabled, v => PartTemplates.Switch(setup, plug, v), plug.Name, v => plug.Name = v);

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

        if (sceneMember != null && Config.Enabled && index < sceneMember.Runtime.Plugs.Count && ReferenceEquals(sceneMember.Runtime.Plugs[index].Setup, plug))
        {
            var state = sceneMember.Runtime.Plugs[index];
            if (state.Found)
                ImGui.TextColored(Theme.Good, $"Found on this body: {state.Count} bones.");
            else if (plug.Enabled)
                Ui.Wrapped(state.NotOnBody ? "This body lacks the first bone, so the plug stays idle." : state.Problem, Theme.Warn);
        }

        Slider("Reacts from", plug.Reach, 0.5f, 4f, "%.2f x its length", Fresh(plug).Reach, v => plug.Reach = v,
            "How close a socket must be before the plug reacts, in chain lengths from its base.");
        Slider("Widest angle", plug.MaxAngle, 10f, 150f, "%.0f deg", Fresh(plug).MaxAngle, v => plug.MaxAngle = v,
            "How far to the side of where the chain points a socket may be.");
        Slider("Softness", plug.Softness, 0f, 1f, "%.2f", Fresh(plug).Softness, v => plug.Softness = v,
            "0 follows exactly. Higher trails behind, which reads as weight.");
        Slider("Bend per joint", plug.MaxBend, 5f, 180f, "%.0f deg", Fresh(plug).MaxBend, v => plug.MaxBend = v,
            "The most each joint may bend. Lower keeps the chain from folding sharply.");
        Slider("Cling on the way out", plug.MaxStretch, 1f, 2f, "%.2f x", Fresh(plug).MaxStretch, v => plug.MaxStretch = v,
            "How far the chain stretches before it lets go. 1: never.");
        Slider("Tip length", plug.TipLength, 0f, 3f, "%.2f x last segment", Fresh(plug).TipLength, v => plug.TipLength = v,
            "How far the tip reaches past the last bone. Raise it if the tip pokes through, lower it if it stops short.");

        if (Ui.Button("Remove this plug", FontAwesomeIcon.Trash))
            remove = true;

        ImGui.Unindent();
        ImGui.Spacing();
        return remove;
    }

    /// <summary> One socket. </summary>
    private bool DrawSocket(CharacterSetup setup, SocketSetup socket, SceneMember? sceneMember, Func<List<string>> bones, int index)
    {
        if (!ImGui.CollapsingHeader($"Socket: {socket.Name}###header"))
            return false;

        var remove = false;
        ImGui.Indent();
        OnAndName(socket.Enabled, v => PartTemplates.Switch(setup, socket, v), socket.Name, v => socket.Name = v);
        BoneField("Bone", socket.Bone, v => socket.Bone = v, bones, null);

        if (sceneMember != null && Config.Enabled && socket.Enabled && index < sceneMember.Runtime.Sockets.Count && ReferenceEquals(sceneMember.Runtime.Sockets[index].Setup, socket))
        {
            var state = sceneMember.Runtime.Sockets[index];
            if (state.Found)
                ImGui.TextColored(Theme.Good, "Found on this body.");
            else
                Ui.Wrapped(state.NotOnBody ? "This body lacks that bone, so the socket stays idle." : state.Problem, Theme.Warn);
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

        Ui.Help("Has a depth: bones react more the deeper it goes. Passes through: they react fully while anything is in it.");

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

        Ui.Help("Which way is into the socket. Automatic works for most. The bone axes are for sockets that need an exact direction.");

        if (socket.Kind == SocketKind.Hole)
        {
            Slider("Fully in at", socket.FullDepth, 0.1f, 1f, "%.2f of the plug", Fresh(socket).FullDepth, v => socket.FullDepth = v,
                "How much of the plug must be in for the bones to react fully.");
        }

        SpotField(socket, socket.Offset, v => socket.Offset = v,
            "Moves the point plugs aim for, in metres along the bone's X, Y and Z. It shows on the body while the mouse is here.");

        DrawReactions(socket, bones);

        if (Ui.Button("Remove this socket", FontAwesomeIcon.Trash))
            remove = true;

        ImGui.Unindent();
        ImGui.Spacing();
        return remove;
    }

    /// <summary> One hand. </summary>
    private bool DrawHand(HandSetup hand, SceneMember? sceneMember, Func<List<string>> bones, int index)
    {
        if (!ImGui.CollapsingHeader($"Hand: {hand.Name}###header"))
            return false;

        var remove = false;
        ImGui.Indent();

        OnAndName(hand.Enabled, v => PartTemplates.SetOn(hand, v), hand.Name, v => hand.Name = v);
        BoneField("Upper arm", hand.Upper, v => hand.Upper = v, bones, null);
        BoneField("Forearm", hand.Lower, v => hand.Lower = v, bones, null);
        BoneField("Hand", hand.End, v => hand.End = v, bones, "The hand bone sits at the wrist.");
        BoneField("Palm", hand.Grip, v => hand.Grip = v, bones,
            "A bone further in, like the middle finger's first. Hands meet halfway between it and the wrist. Empty: at the wrist.");

        if (sceneMember != null && Config.Enabled && hand.Enabled && index < sceneMember.Runtime.Hands.Count && ReferenceEquals(sceneMember.Runtime.Hands[index].Setup, hand))
        {
            var state = sceneMember.Runtime.Hands[index];
            if (state.Found)
                ImGui.TextColored(Theme.Good, "Found on this body.");
            else
                Ui.Wrapped(state.NotOnBody ? "This body lacks that upper arm bone, so the hand stays idle." : state.Problem, Theme.Warn);
        }

        Slider("Takes hold within", hand.GrabDistance, 0.02f, 0.6f, "%.2f m", Fresh(hand).GrabDistance, v => hand.GrabDistance = v,
            "How close two hands must come to take hold.");
        Slider("Fingers close", hand.FingerCurl, 0f, 1f, "%.2f", Fresh(hand).FingerCurl, v => hand.FingerCurl = v,
            "How far the fingers close. 0 leaves them as animated.");
        var facePalms = hand.FacePalms;
        if (Ui.LabeledSwitch("Turn the palm toward the other hand", ref facePalms,
                "Palms touch while holding. Both hands need this on."))
        {
            hand.FacePalms = facePalms;
            Config.Save();
        }

        SpotField(hand, hand.Offset, v => hand.Offset = v,
            "Moves where this hand meets the other, in metres along the hand bone's X, Y and Z. It shows on the body while the mouse is here.");

        if (Ui.Button("Remove this hand", FontAwesomeIcon.Trash))
            remove = true;

        ImGui.Unindent();
        ImGui.Spacing();
        return remove;
    }

    /// <summary> The spot where a part takes hold, as three numbers. </summary>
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
            Ui.Help("The bone's size at full effect, along its X, Y and Z. 1: unchanged.");

            var offset = reaction.Offset;
            ImGui.SetNextItemWidth(200f * S);
            if (ImGui.DragFloat3("Shift (m)", ref offset, 0.0005f, -0.2f, 0.2f, "%.4f"))
                reaction.Offset = Vector3.Clamp(offset, new Vector3(-0.2f), new Vector3(0.2f));
            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            Ui.Help("How far the bone moves at full effect, in metres along its X, Y and Z.");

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
                Ui.Help("Where along the depth this bone reacts: 0 is the entrance, 1 fully in. Ranges that follow each other make an effect that travels inward.");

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

                Ui.Help("Grows and stays: builds up and remains. Comes and goes: peaks mid-range, for a bulge that moves along.");
            }

            var girth = reaction.FollowGirth;
            if (Ui.LabeledSwitch("More for a thicker plug", ref girth,
                    "A thicker plug (scaled with Customize+, say) opens the socket further."))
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
