using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// The Set up tab as most people need it: a list of ready-made parts to tick, one or two plain sliders each, and
/// a way to add a part of your own by clicking on the body. Every other setting lives under "advanced".
/// </summary>
internal sealed partial class MainWindow
{
    // Which bones the chosen character's body has.
    private readonly SkeletonView setupView = new();
    private readonly HashSet<string> bonesLogged = new(StringComparer.Ordinal);

    // The part whose "Adjust" panel is open; only one at a time keeps the list short.
    private object? adjusting;

    private void DrawSetupTab()
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            // Which character: the ones in the scene first, then any other with a saved setup.
            var names = new List<string>();
            foreach (var sceneMember in deformer.Scene)
                names.Add(sceneMember.Name);
            foreach (var saved in Config.Setups ?? [])
            {
                if (!names.Contains(saved.Name))
                    names.Add(saved.Name);
            }

            if (names.Count == 0)
            {
                ImGui.Spacing();
                ImGui.TextDisabled("Add a character on the Scene tab first.");
                return;
            }

            if (!names.Contains(setupName))
                setupName = names[0];

            ImGui.Spacing();
            ImGui.SetNextItemWidth(220f);
            if (ImGui.BeginCombo("Character", setupName))
            {
                foreach (var name in names)
                {
                    var inScene = deformer.Find(name) != null;
                    if (ImGui.Selectable(inScene ? name : $"{name}  (not in the scene)", name == setupName))
                    {
                        setupName = name;
                        setupMessage = string.Empty;
                        adjusting = null;
                    }
                }

                ImGui.EndCombo();
            }

            var setup = Config.SetupFor(setupName);
            var member = deformer.Find(setupName);

            // Which bones this body has, so each part can say whether it will work here.
            HashSet<string>? has = null;
            if (member != null && deformer.ReadSkeleton(member, setupView))
            {
                has = setupView.Names;
                if (setupView.LayoutChanged && bonesLogged.Add($"{member.Name}/{setupView.Tree.Count}"))
                    FileLog.Write($"bones of {member.Name} ({setupView.Tree.Count}): {setupView.DescribeBones()}");
            }

            if (member == null)
                ImGui.TextDisabled("This character is not in the scene. Add it on the Scene tab to see what its body can do.");
            else if (has == null)
                ImGui.TextDisabled("This character is not here right now, so its body cannot be checked.");

            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Quick choice:");
            ImGui.SameLine();
            if (ImGui.Button("Everything"))
                ApplyPreset(setup, SetupPreset.Everything);
            if (ImGui.IsItemHovered())
                Tooltip("Switches on every ready-made part. Parts this body has no bones for simply stay idle.");
            ImGui.SameLine();
            if (ImGui.Button("Hands only"))
                ApplyPreset(setup, SetupPreset.HandsOnly);
            ImGui.SameLine();
            if (ImGui.Button("Nothing"))
                ApplyPreset(setup, SetupPreset.Nothing);
            if (ImGui.IsItemHovered())
                Tooltip("Switches every part off. This character then takes no part in any link.");

            ImGui.Separator();

            foreach (var template in PartTemplates.All)
                DrawTemplateRow(setup, member, has, template);

            DrawOwnParts(setup, member, has);

            ImGui.Separator();
            DrawAddOwn(setup, member, has != null);
            ImGui.Separator();

            if (ImGui.TreeNode("Share with a friend, or start over"))
            {
                DrawSetupActions(setup);
                ImGui.TreePop();
            }

            if (ImGui.CollapsingHeader("Every setting (advanced)"))
            {
                Func<List<string>> bones = () => member != null ? deformer.BoneNamesOf(member) : [];
                DrawAdvancedSetup(setup, member, bones);
            }
        }
    }

    private void ApplyPreset(CharacterSetup setup, SetupPreset preset)
    {
        PartTemplates.Apply(setup, preset);
        Config.Save();
    }

    // ---- ready-made parts ----

    private void DrawTemplateRow(CharacterSetup setup, SceneMember? member, HashSet<string>? has, PartTemplate template)
    {
        ImGui.PushID(template.Id);

        var on = PartTemplates.IsOn(setup, template.Id);
        if (ImGui.Checkbox("##on", ref on))
        {
            PartTemplates.Set(setup, template.Id, on);
            Config.Save();
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(template.Label);
        if (ImGui.IsItemHovered())
            Tooltip(template.Description);

        bool? onBody = has == null ? null : template.Needs.All(has.Contains);
        object? part = template.Kind switch
        {
            PartKind.Plug => (setup.Plugs ?? []).FirstOrDefault(p => p.Template == template.Id),
            PartKind.Socket => (setup.Sockets ?? []).FirstOrDefault(s => s.Template == template.Id),
            _ => (setup.Hands ?? []).FirstOrDefault(h => h.Template == template.Id),
        };

        ImGui.SameLine(130f);
        DrawPartStatus(member, part, on, onBody, template.Kind);
        DrawAdjustButton(part, on && part != null);

        if (part != null && ReferenceEquals(adjusting, part))
            DrawAdjustPanel(setup, member, has != null, part, own: false);

        ImGui.PopID();
    }

    // ---- parts the user made ----

    private void DrawOwnParts(CharacterSetup setup, SceneMember? member, HashSet<string>? has)
    {
        var own = new List<(object Part, string Name, PartKind Kind, bool? OnBody)>();
        foreach (var plug in setup.Plugs ?? [])
        {
            if (plug.Template.Length == 0)
                own.Add((plug, plug.Name, PartKind.Plug, has == null ? null : FirstBone(plug.Bones) is { Length: > 0 } first && has.Contains(first)));
        }

        foreach (var socket in setup.Sockets ?? [])
        {
            if (socket.Template.Length == 0)
                own.Add((socket, socket.Name, PartKind.Socket, has?.Contains(socket.Bone)));
        }

        foreach (var hand in setup.Hands ?? [])
        {
            if (hand.Template.Length == 0)
                own.Add((hand, hand.Name, PartKind.Hand, has == null ? null : has.Contains(hand.Upper) && has.Contains(hand.Lower) && has.Contains(hand.End)));
        }

        if (own.Count == 0)
            return;

        ImGui.Spacing();
        ImGui.TextDisabled("Your own parts");
        for (var i = 0; i < own.Count; i++)
        {
            var (part, name, kind, onBody) = own[i];
            ImGui.PushID($"own{i}");

            var on = IsEnabled(part);
            if (ImGui.Checkbox("##on", ref on))
            {
                SetEnabled(part, on);
                Config.Save();
            }

            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted($"{(name.Length > 0 ? name : "Unnamed")}  ({kind.ToString().ToLowerInvariant()})");
            ImGui.SameLine(230f);
            DrawPartStatus(member, part, on, onBody, kind);
            DrawAdjustButton(part, true);

            if (ReferenceEquals(adjusting, part))
                DrawAdjustPanel(setup, member, has != null, part, own: true);

            ImGui.PopID();
        }
    }

    private static string FirstBone(string bones)
        => (bones ?? string.Empty).Split([',', ';', ' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;

    private static bool IsEnabled(object part) => part switch
    {
        PlugSetup plug => plug.Enabled,
        SocketSetup socket => socket.Enabled,
        HandSetup hand => hand.Enabled,
        _ => false,
    };

    private static void SetEnabled(object part, bool on)
    {
        switch (part)
        {
            case PlugSetup plug: plug.Enabled = on; break;
            case SocketSetup socket: socket.Enabled = on; break;
            case HandSetup hand: hand.Enabled = on; break;
        }
    }

    // ---- one row's pieces ----

    /// <summary> In a few words: does this part work on this body, and what is it doing. </summary>
    private void DrawPartStatus(SceneMember? member, object? part, bool on, bool? onBody, PartKind kind)
    {
        if (onBody == false)
        {
            ImGui.TextDisabled(kind == PartKind.Hand ? "not on this body" : "this body has no bones for it");
            return;
        }

        if (!on)
        {
            ImGui.TextDisabled("off");
            return;
        }

        if (onBody == null || member == null || part == null)
        {
            ImGui.TextDisabled(string.Empty);
            return;
        }

        if (kind == PartKind.Hand && !Config.HandsEnabled)
        {
            ImGui.TextColored(Warn, "hand-holding is switched off");
            return;
        }

        if (!Config.Enabled)
        {
            ImGui.TextColored(Good, "ready");
            return;
        }

        // What the engine is doing with it this frame.
        switch (part)
        {
            case PlugSetup plug:
                var plugState = member.Runtime.Plugs.FirstOrDefault(s => ReferenceEquals(s.Setup, plug));
                if (plugState == null || !plugState.Found)
                    ImGui.TextColored(Warn, plugState?.Problem is { Length: > 0 } problem ? problem : "ready");
                else if (plugState.Target != null && plugState.Weight > 0.01f)
                    ImGui.TextColored(Good, plugState.Depth > 0.0005f ? $"in {SocketLabel(plugState.Target)}" : $"reaching for {SocketLabel(plugState.Target)}");
                else
                    ImGui.TextColored(Good, "ready, nothing in reach");
                break;

            case SocketSetup socket:
                var socketState = member.Runtime.Sockets.FirstOrDefault(s => ReferenceEquals(s.Setup, socket));
                if (socketState == null || !socketState.Found)
                    ImGui.TextColored(Warn, socketState?.Problem is { Length: > 0 } problem2 ? problem2 : "ready");
                else if (socketState.Occupant != null && socketState.Amount > 0.001f)
                    ImGui.TextColored(Good, $"reacting to {socketState.Occupant.Owner.Label}");
                else
                    ImGui.TextColored(Good, "ready");
                break;

            case HandSetup hand:
                var handState = member.Runtime.Hands.FirstOrDefault(s => ReferenceEquals(s.Setup, hand));
                if (handState == null || !handState.Found)
                    ImGui.TextColored(Warn, handState?.Problem is { Length: > 0 } problem3 ? problem3 : "ready");
                else if (handState.Partner != null && handState.Weight > 0.01f)
                    ImGui.TextColored(Good, $"holding {handState.Partner.Owner.Label}'s {handState.Partner.Setup.Name.ToLowerInvariant()}");
                else
                    ImGui.TextColored(Good, "ready, free");
                break;
        }
    }

    private void DrawAdjustButton(object? part, bool available)
    {
        ImGui.SameLine(ImGui.GetContentRegionAvail().X - 52f + ImGui.GetCursorPosX());
        ImGui.BeginDisabled(!available || part == null);
        var open = part != null && ReferenceEquals(adjusting, part);
        if (ImGui.SmallButton(open ? "Close" : "Adjust"))
            adjusting = open ? null : part;
        ImGui.EndDisabled();
    }

    /// <summary> The few settings most people touch, plus picking other bones by clicking on the body. </summary>
    private void DrawAdjustPanel(CharacterSetup setup, SceneMember? member, bool bodyHere, object part, bool own)
    {
        ImGui.Indent(28f);

        if (own)
        {
            var name = part switch { PlugSetup p => p.Name, SocketSetup s => s.Name, HandSetup h => h.Name, _ => string.Empty };
            ImGui.SetNextItemWidth(180f);
            if (ImGui.InputText("Name", ref name, 32))
            {
                switch (part)
                {
                    case PlugSetup p: p.Name = name; break;
                    case SocketSetup s: s.Name = name; break;
                    case HandSetup h: h.Name = name; break;
                }
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
        }

        switch (part)
        {
            case PlugSetup plug:
                Slider("Reacts from", plug.Reach, 0.5f, 4f, "%.1f x its length", v => plug.Reach = v,
                    "How close a socket has to be before the plug reacts. Lower: only when almost touching. Higher: from further away.");
                Slider("Softness", plug.Softness, 0f, 1f, "%.2f", v => plug.Softness = v,
                    "0 follows the socket exactly. Higher trails behind and settles, which reads as weight.");
                PickButton("Choose its bones on the body", member, bodyHere, () => PickPlug(setup, member!, plug));
                break;

            case SocketSetup socket:
                if (PartTemplates.Find(socket.Template) is { Opens: false })
                {
                    ImGui.PushTextWrapPos(0f);
                    ImGui.TextDisabled("Entwine guides the plug in. Open the mouth yourself with an expression or a pose.");
                    ImGui.PopTextWrapPos();
                }
                else
                {
                    var opening = PartTemplates.GetOpening(socket) * 100f;
                    ImGui.SetNextItemWidth(200f);
                    if (ImGui.SliderFloat("Opens", ref opening, 0f, 100f, "%.0f %% wider"))
                        PartTemplates.SetOpening(socket, opening / 100f);
                    if (ImGui.IsItemDeactivatedAfterEdit())
                        Config.Save();
                    Help("How much wider the socket gets when the plug is fully in. 0 leaves it as it is.");
                }

                if (socket.Kind == SocketKind.Hole)
                {
                    Slider("Fully in at", socket.FullDepth, 0.1f, 1f, "%.2f of the plug", v => socket.FullDepth = v,
                        "How much of the plug has to be inside for the socket to be fully open.");
                }

                PickButton("Choose its bone on the body", member, bodyHere, () => PickSocket(setup, member!, socket));
                break;

            case HandSetup hand:
                Slider("Takes hold within", hand.GrabDistance, 0.02f, 0.6f, "%.2f m", v => hand.GrabDistance = v,
                    "How close two hands have to come before they take hold.");
                Slider("Fingers close", hand.FingerCurl, 0f, 1f, "%.2f", v => hand.FingerCurl = v,
                    "How far the fingers close around the other hand. 0 leaves them as the animation has them.");
                var facePalms = hand.FacePalms;
                if (ImGui.Checkbox("Turn the palm toward the other hand", ref facePalms))
                {
                    hand.FacePalms = facePalms;
                    Config.Save();
                }

                Help("While holding, the wrist turns so the two palms touch and the hands lie across each other. Both hands need this ticked. Off: the hand keeps the angle the animation gave it.");
                if (!Config.HandsEnabled)
                {
                    ImGui.TextColored(Warn, "Hands only hold while hand-holding is switched on.");
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Switch it on"))
                    {
                        Config.HandsEnabled = true;
                        Config.Save();
                    }
                }

                PickButton("Choose the hand on the body", member, bodyHere, () => PickHand(setup, member!, hand));
                break;
        }

        if (own)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove this part"))
            {
                switch (part)
                {
                    case PlugSetup p: setup.Plugs = (setup.Plugs ?? []).Where(x => !ReferenceEquals(x, p)).ToList(); break;
                    case SocketSetup s: setup.Sockets = (setup.Sockets ?? []).Where(x => !ReferenceEquals(x, s)).ToList(); break;
                    case HandSetup h: setup.Hands = (setup.Hands ?? []).Where(x => !ReferenceEquals(x, h)).ToList(); break;
                }

                adjusting = null;
                Config.Save();
            }
        }

        ImGui.Unindent(28f);
        ImGui.Spacing();
    }

    private void PickButton(string label, SceneMember? member, bool bodyHere, Action start)
    {
        ImGui.BeginDisabled(member == null || !bodyHere);
        if (ImGui.SmallButton(label))
            start();
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip(member == null || !bodyHere
                ? "The character has to be in the scene and on screen for this."
                : "Shows the skeleton on the body. Click a bone there instead of typing its name.");
    }

    // ---- adding a part by clicking on the body ----

    private void DrawAddOwn(CharacterSetup setup, SceneMember? member, bool bodyHere)
    {
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted("Something else? Add it by clicking on the body:");
        ImGui.PopTextWrapPos();

        var can = member != null && bodyHere;
        ImGui.BeginDisabled(!can || (setup.Sockets?.Count ?? 0) >= 8);
        if (ImGui.Button("A socket"))
            PickSocket(setup, member!, null);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip("Click the one bone where things should go in, for example a mouth or a hand.");

        ImGui.SameLine();
        ImGui.BeginDisabled(!can || (setup.Plugs?.Count ?? 0) >= 4);
        if (ImGui.Button("A plug"))
            PickPlug(setup, member!, null);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip("Click the first bone of a chain, for example a tail. The bones below join by themselves; shift-click another bone to end the chain there.");

        ImGui.SameLine();
        ImGui.BeginDisabled(!can || (setup.Hands?.Count ?? 0) >= 4);
        if (ImGui.Button("A hand"))
            PickHand(setup, member!, null);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip("Click a hand, or anything at the end of a limb. The two bones above it become its arm.");

        if (!can)
            ImGui.TextDisabled("The character has to be in the scene and on screen for this.");
    }

    private void PickSocket(CharacterSetup setup, SceneMember member, SocketSetup? existing)
    {
        plugin.Picker.Start(member, PickKind.Socket, "click the bone where things should go in.", names =>
        {
            if (names.Count == 0 || names[0].Length == 0)
                return;

            var bone = names[0];
            if (existing != null)
            {
                // Whatever reacted on the old bone moves along to the new one.
                foreach (var reaction in existing.Reactions ?? [])
                {
                    if (reaction.Bone == existing.Bone)
                        reaction.Bone = bone;
                }

                existing.Bone = bone;
            }
            else
            {
                var made = PartTemplates.SocketOn(bone, BoneNames.PlainName(bone) ?? bone);
                setup.Sockets = new List<SocketSetup>(setup.Sockets ?? []) { made };
                adjusting = made;
            }

            Config.Save();
        });
    }

    private void PickPlug(CharacterSetup setup, SceneMember member, PlugSetup? existing)
    {
        var current = existing?.Bones.Split([',', ';', ' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        plugin.Picker.Start(member, PickKind.Chain,
            "click the first bone of the chain. The bones below it join by themselves; shift-click another bone to end the chain there.",
            names =>
            {
                names.RemoveAll(n => n.Length == 0);
                if (names.Count < 2)
                    return;

                var bones = string.Join(", ", names);
                if (existing != null)
                {
                    existing.Bones = bones;
                }
                else
                {
                    var made = new PlugSetup { Name = BoneNames.PlainName(names[0]) ?? names[0], Bones = bones };
                    setup.Plugs = new List<PlugSetup>(setup.Plugs ?? []) { made };
                    adjusting = made;
                }

                Config.Save();
            },
            current);
    }

    private void PickHand(CharacterSetup setup, SceneMember member, HandSetup? existing)
    {
        plugin.Picker.Start(member, PickKind.Hand, "click a hand. Its arm comes along by itself.", names =>
        {
            if (names.Count < 3 || names[0].Length == 0 || names[1].Length == 0 || names[2].Length == 0)
                return;

            var hand = existing;
            if (hand == null)
            {
                hand = new HandSetup { Name = BoneNames.PlainName(names[2]) ?? names[2] };
                setup.Hands = new List<HandSetup>(setup.Hands ?? []) { hand };
                adjusting = hand;
            }

            hand.Upper = names[0];
            hand.Lower = names[1];
            hand.End = names[2];
            hand.Grip = names.Count > 3 ? names[3] : string.Empty;
            Config.Save();
        });
    }
}
