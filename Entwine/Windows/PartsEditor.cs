using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// A character's parts as most people need them: a list of ready-made parts to switch on, one or two plain
/// sliders each, and a way to add a part of your own by clicking on the body. Every other setting sits behind
/// "Every setting". Shown for the user's own character in the main window, and for anyone else in the settings.
/// </summary>
internal sealed partial class PartsEditor
{
    private readonly Plugin plugin;

    // Which bones the chosen character's body has.
    private readonly SkeletonView view = new();
    private readonly HashSet<string> bonesLogged = new(StringComparer.Ordinal);
    private readonly BoneCombo boneCombo = new();

    // The part whose settings are open; only one at a time keeps the list short.
    private object? adjusting;

    private bool showEverySetting;
    private string message = string.Empty;
    private bool messageBad;

    public PartsEditor(Plugin plugin) => this.plugin = plugin;

    private Configuration Config => plugin.Configuration;

    private static float S => Theme.Scale;

    /// <summary> Forgets what was open, for when another character is chosen. </summary>
    public void Reset()
    {
        adjusting = null;
        message = string.Empty;
    }

    /// <summary> The parts of one character. Called with the deformer's gate held. </summary>
    /// <param name="mine"> The user's own character, which changes a few words. </param>
    public void Draw(string name, bool mine)
    {
        var deformer = plugin.Deformer;
        var setup = Config.SetupFor(name);
        var member = deformer.Find(name);

        // Which bones this body has, so each part can say whether it will work here.
        HashSet<string>? has = null;
        if (member != null && deformer.ReadSkeleton(member, view))
        {
            has = view.Names;
            if (view.LayoutChanged && bonesLogged.Add($"{member.Name}/{view.Tree.Count}"))
                FileLog.Write($"bones of {member.Name} ({view.Tree.Count}): {view.DescribeBones()}");
        }

        ImGui.PushID(name);
        DrawPartsCard(setup, member, has, mine ? "My parts" : $"{name}'s parts");
        DrawAddCard(setup, member, has != null);
        DrawFooter(setup, member, mine);
        ImGui.PopID();
    }

    // ---- the list ----

    private void DrawPartsCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, string title)
    {
        if (!Ui.BeginCard("parts"))
        {
            Ui.EndCard();
            return;
        }

        // The title, and three quick choices at the right.
        Ui.Icon(FontAwesomeIcon.PuzzlePiece, Theme.Pink);
        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(title);

        var everything = Ui.ButtonWidth("Everything");
        var handsOnly = Ui.ButtonWidth("Hands only");
        var nothing = Ui.ButtonWidth("Nothing");
        ImGui.SameLine(ImGui.GetContentRegionMax().X - everything - handsOnly - nothing - 8f * S);
        if (Ui.Button("Everything", tooltip: "Switches on every ready-made part. Parts this body has no bones for simply stay idle."))
            ApplyPreset(setup, SetupPreset.Everything);
        ImGui.SameLine(0f, 4f * S);
        if (Ui.Button("Hands only", tooltip: "Only the two hands, for holding hands."))
            ApplyPreset(setup, SetupPreset.HandsOnly);
        ImGui.SameLine(0f, 4f * S);
        if (Ui.Button("Nothing", tooltip: "Switches every part off. This character then takes no part in any link."))
            ApplyPreset(setup, SetupPreset.Nothing);

        if (member != null && has == null)
            Ui.Wrapped("This character is not here right now, so its body cannot be checked.");

        Ui.RowLine();
        foreach (var template in PartTemplates.All)
            DrawTemplateRow(setup, member, has, template);

        DrawOwnParts(setup, member, has);
        Ui.EndCard();
    }

    private void ApplyPreset(CharacterSetup setup, SetupPreset preset)
    {
        PartTemplates.Apply(setup, preset);
        Config.Save();
    }

    private void DrawTemplateRow(CharacterSetup setup, SceneMember? member, HashSet<string>? has, PartTemplate template)
    {
        ImGui.PushID(template.Id);

        var on = PartTemplates.IsOn(setup, template.Id);
        bool? onBody = has == null ? null : template.Needs.All(has.Contains);
        object? part = template.Kind switch
        {
            PartKind.Plug => (setup.Plugs ?? []).FirstOrDefault(p => p.Template == template.Id),
            PartKind.Socket => (setup.Sockets ?? []).FirstOrDefault(s => s.Template == template.Id),
            _ => (setup.Hands ?? []).FirstOrDefault(h => h.Template == template.Id),
        };

        if (DrawRow(template.Label, null, template.Description, ref on, member, part, onBody, template.Kind, on && part != null))
        {
            PartTemplates.Set(setup, template.Id, on);
            Config.Save();
        }

        if (part != null && ReferenceEquals(adjusting, part))
            DrawAdjustPanel(setup, member, has != null, part, own: false);

        ImGui.PopID();
    }

    /// <summary> Parts the user made by clicking on the body. </summary>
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

        Ui.RowLine();
        ImGui.TextColored(Theme.Faint, "Your own parts");
        for (var i = 0; i < own.Count; i++)
        {
            var (part, name, kind, onBody) = own[i];
            ImGui.PushID($"own{i}");

            var on = IsEnabled(part);
            if (DrawRow(name.Length > 0 ? name : "Unnamed", kind.ToString().ToLowerInvariant(), null, ref on, member, part, onBody, kind, true))
            {
                SetEnabled(part, on);
                Config.Save();
            }

            if (ReferenceEquals(adjusting, part))
                DrawAdjustPanel(setup, member, has != null, part, own: true);

            ImGui.PopID();
        }
    }

    /// <summary>
    /// One part on one line: its switch, its name, what it is doing, and the button that opens its settings.
    /// Returns true when the switch was flipped.
    /// </summary>
    private bool DrawRow(string label, string? kindNote, string? description, ref bool on, SceneMember? member, object? part, bool? onBody, PartKind kind, bool adjustable)
    {
        var start = ImGui.GetCursorPosX();
        var flipped = Ui.Switch("##on", ref on, kind == PartKind.Hand ? Theme.Blend(0.5f) : Theme.Pink);
        ImGui.SameLine(0f, 10f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(on ? Theme.Text : Theme.Muted, label);
        if (description != null && ImGui.IsItemHovered())
            Ui.Tooltip(description);
        if (kindNote != null)
        {
            ImGui.SameLine(0f, 6f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, kindNote);
        }

        // What it is doing, in the room that is left before the button.
        var frame = ImGui.GetFrameHeight();
        var buttonX = ImGui.GetContentRegionMax().X - frame;
        var (status, colour) = Status(member, part, on, onBody, kind);
        if (status.Length > 0)
        {
            ImGui.SameLine(start + 168f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.PushTextWrapPos(buttonX - 8f * S);
            ImGui.TextColored(colour, status);
            ImGui.PopTextWrapPos();
        }

        ImGui.SameLine(buttonX);
        ImGui.BeginDisabled(!adjustable || part == null);
        var open = part != null && ReferenceEquals(adjusting, part);
        if (Ui.IconButton("adjust", open ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.SlidersH, open ? "Close" : "Adjust", open ? Theme.Pink : null))
            adjusting = open ? null : part;
        ImGui.EndDisabled();
        return flipped;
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

    /// <summary> In a few words: does this part work on this body, and what is it doing. </summary>
    private (string Text, Vector4 Colour) Status(SceneMember? member, object? part, bool on, bool? onBody, PartKind kind)
    {
        if (onBody == false)
            return (kind == PartKind.Hand ? "not on this body" : "no bones for it on this body", Theme.Faint);

        if (!on)
            return ("off", Theme.Faint);

        if (onBody == null || member == null || part == null)
            return (string.Empty, Theme.Muted);

        if (kind == PartKind.Hand && !Config.HandsEnabled)
            return ("hand-holding is switched off", Theme.Warn);

        if (!Config.Enabled)
            return ("ready", Theme.Good);

        // What the engine is doing with it this frame.
        switch (part)
        {
            case PlugSetup plug:
                var plugState = member.Runtime.Plugs.FirstOrDefault(s => ReferenceEquals(s.Setup, plug));
                if (plugState == null || !plugState.Found)
                    return (plugState?.Problem is { Length: > 0 } problem ? problem : "ready", Theme.Warn);
                if (plugState.Target != null && plugState.Weight > 0.01f)
                    return (plugState.Depth > 0.0005f ? $"in {Words.SocketLabel(plugState.Target)}" : $"reaching for {Words.SocketLabel(plugState.Target)}", Theme.Blend(0.5f));
                return ("ready, nothing in reach", Theme.Good);

            case SocketSetup socket:
                var socketState = member.Runtime.Sockets.FirstOrDefault(s => ReferenceEquals(s.Setup, socket));
                if (socketState == null || !socketState.Found)
                    return (socketState?.Problem is { Length: > 0 } problem2 ? problem2 : "ready", Theme.Warn);
                if (socketState.Occupant != null && socketState.Amount > 0.001f)
                    return ($"reacting to {socketState.Occupant.Owner.Label}", Theme.Blend(0.5f));
                return ("ready", Theme.Good);

            case HandSetup hand:
                var handState = member.Runtime.Hands.FirstOrDefault(s => ReferenceEquals(s.Setup, hand));
                if (handState == null || !handState.Found)
                    return (handState?.Problem is { Length: > 0 } problem3 ? problem3 : "ready", Theme.Warn);
                if (handState.Partner != null && handState.Weight > 0.01f)
                    return ($"holding {Words.HandLabel(handState.Partner)}", Theme.Blend(0.5f));
                return ("ready, free", Theme.Good);
        }

        return (string.Empty, Theme.Muted);
    }

    // ---- one part's own settings ----

    /// <summary> The few settings most people touch, plus picking other bones by clicking on the body. </summary>
    private void DrawAdjustPanel(CharacterSetup setup, SceneMember? member, bool bodyHere, object part, bool own)
    {
        // An inset block with a line down its left side, so it reads as belonging to the row above.
        var indent = 46f * S;
        var top = ImGui.GetCursorScreenPos();
        ImGui.Indent(indent);
        ImGui.BeginGroup();

        if (own)
        {
            var name = part switch { PlugSetup p => p.Name, SocketSetup s => s.Name, HandSetup h => h.Name, _ => string.Empty };
            ImGui.SetNextItemWidth(200f * S);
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
                    Ui.Wrapped("Entwine guides the plug in. Open the mouth yourself with an expression or a pose.");
                }
                else
                {
                    var opening = PartTemplates.GetOpening(socket) * 100f;
                    ImGui.SetNextItemWidth(200f * S);
                    if (ImGui.SliderFloat("Opens", ref opening, 0f, 100f, "%.0f %% wider"))
                        PartTemplates.SetOpening(socket, opening / 100f);
                    if (ImGui.IsItemDeactivatedAfterEdit())
                        Config.Save();
                    Ui.Help("How much wider the socket gets when the plug is fully in. 0 leaves it as it is.");
                }

                if (socket.Kind == SocketKind.Hole)
                {
                    Slider("Fully in at", socket.FullDepth, 0.1f, 1f, "%.2f of the plug", v => socket.FullDepth = v,
                        "How much of the plug has to be inside for the socket to be fully open.");
                }

                DrawSpotSliders(socket, socket.Offset, v => socket.Offset = v, member, bodyHere,
                    "Moves the spot plugs aim for, away from where the bone sits. For a body where things go in a little beside, above or below the opening.");
                PickButton("Choose its bone on the body", member, bodyHere, () => PickSocket(setup, member!, socket));
                break;

            case HandSetup hand:
                Slider("Takes hold within", hand.GrabDistance, 0.02f, 0.6f, "%.2f m", v => hand.GrabDistance = v,
                    "How close two hands have to come before they take hold.");
                Slider("Fingers close", hand.FingerCurl, 0f, 1f, "%.2f", v => hand.FingerCurl = v,
                    "How far the fingers close around the other hand. 0 leaves them as the animation has them.");
                var facePalms = hand.FacePalms;
                if (Ui.Switch("Turn the palm toward the other hand", ref facePalms,
                        "While holding, the wrist turns so the two palms touch and the hands lie across each other. Both hands need this on. Off: the hand keeps the angle the animation gave it."))
                {
                    hand.FacePalms = facePalms;
                    Config.Save();
                }

                if (!Config.HandsEnabled)
                {
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(Theme.Warn, "Hands only hold while hand-holding is on.");
                    ImGui.SameLine();
                    if (Ui.Button("Switch it on"))
                    {
                        Config.HandsEnabled = true;
                        Config.Save();
                    }
                }

                DrawSpotSliders(hand, hand.Offset, v => hand.Offset = v, member, bodyHere,
                    "Moves the spot in this hand that meets the other hand. For hands that meet too far up the wrist, too far into the fingers, or beside each other.");
                PickButton("Choose the hand on the body", member, bodyHere, () => PickHand(setup, member!, hand));
                break;
        }

        if (own)
        {
            ImGui.SameLine();
            if (Ui.Button("Remove this part", FontAwesomeIcon.Trash))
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

        ImGui.EndGroup();
        ImGui.Unindent(indent);

        var bottom = ImGui.GetItemRectMax().Y;
        var x = top.X + 17f * S;
        ImGui.GetWindowDrawList().AddLine(new Vector2(x, top.Y), new Vector2(x, bottom), Theme.U32(Theme.Pink, 0.55f), 2f * S);
        ImGui.Dummy(new Vector2(0f, 2f * S));
    }

    private void Slider(string label, float value, float min, float max, string format, Action<float> set, string? help = null)
    {
        ImGui.SetNextItemWidth(200f * S);
        var v = value;
        if (ImGui.SliderFloat(label, ref v, min, max, format))
            set(Math.Clamp(v, min, max));
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        if (help != null)
            Ui.Help(help);
    }

    // X, Y and Z in the colours of the three lines drawn on the body.
    private static readonly (string Name, Vector4 Colour)[] SpotAxes =
    [
        ("X", new Vector4(1f, 0.36f, 0.36f, 1f)),
        ("Y", new Vector4(0.36f, 0.90f, 0.42f, 1f)),
        ("Z", new Vector4(0.42f, 0.60f, 1f, 1f)),
    ];

    /// <summary>
    /// Three sliders that move the spot where a part takes hold (its "hitbox") off the bone, and a mark for that
    /// spot on the body for as long as they are on screen.
    /// </summary>
    private void DrawSpotSliders(object part, Vector3 offset, Action<Vector3> set, SceneMember? member, bool bodyHere, string what)
    {
        plugin.Overlay.ShowSpotOf(part);

        ImGui.Spacing();
        ImGui.TextColored(Theme.Muted, "Hitbox position");
        Ui.Help(what + " X, Y and Z are the bone's own three directions; the body shows which is which. Ctrl-click a slider to type a number.");

        var limit = CharacterSetup.SpotLimit * 100f;
        var letter = ImGui.CalcTextSize("X").X + 8f * S;
        for (var axis = 0; axis < 3; axis++)
        {
            ImGui.PushID(axis);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(SpotAxes[axis].Colour, SpotAxes[axis].Name);
            ImGui.SameLine(0f, 0f);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + letter - ImGui.CalcTextSize(SpotAxes[axis].Name).X);
            ImGui.SetNextItemWidth(200f * S - letter);

            var cm = offset[axis] * 100f;
            if (ImGui.SliderFloat("##cm", ref cm, -limit, limit, "%.1f cm"))
            {
                offset[axis] = Math.Clamp(cm, -limit, limit) / 100f;
                set(offset);
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            ImGui.PopID();
        }

        ImGui.SameLine(0f, 8f * S);
        ImGui.BeginDisabled(offset == Vector3.Zero);
        if (Ui.Button("Reset", FontAwesomeIcon.Undo, tooltip: "Puts the spot back where it is by itself: all three at 0."))
        {
            set(Vector3.Zero);
            Config.Save();
        }

        ImGui.EndDisabled();

        // Where to look, or why there is nothing to see.
        if (!Config.Enabled)
            Ui.Wrapped("Switch Entwine on to see the spot on the body.", Theme.Warn);
        else if (member == null || !bodyHere)
            Ui.Wrapped("With the character in the scene, the spot shows on the body.");
        else
            Ui.Wrapped("The pink ring on the body is the spot. The red, green and blue lines there are X, Y and Z.");
    }

    private void PickButton(string label, SceneMember? member, bool bodyHere, Action start)
    {
        ImGui.BeginDisabled(member == null || !bodyHere);
        if (Ui.Button(label, FontAwesomeIcon.Crosshairs,
                tooltip: member == null || !bodyHere
                    ? "The character has to be in the scene and on screen for this."
                    : "Shows the skeleton on the body. Click a bone there instead of typing its name."))
            start();
        ImGui.EndDisabled();
    }

    // ---- adding a part by clicking on the body ----

    private void DrawAddCard(CharacterSetup setup, SceneMember? member, bool bodyHere)
    {
        if (!Ui.BeginCard("add"))
        {
            Ui.EndCard();
            return;
        }

        Ui.Heading(FontAwesomeIcon.Crosshairs, "Something else? Add it by clicking on the body");
        var can = member != null && bodyHere;

        ImGui.BeginDisabled(!can || (setup.Sockets?.Count ?? 0) >= 8);
        if (Ui.Button("A socket", FontAwesomeIcon.DotCircle, tooltip: "Click the one bone where things should go in, for example a mouth or a hand."))
            PickSocket(setup, member!, null);
        ImGui.EndDisabled();

        ImGui.SameLine();
        ImGui.BeginDisabled(!can || (setup.Plugs?.Count ?? 0) >= 4);
        if (Ui.Button("A plug", FontAwesomeIcon.LongArrowAltRight,
                tooltip: "Click the first bone of a chain, for example a tail. The bones below join by themselves; shift-click another bone to end the chain there."))
            PickPlug(setup, member!, null);
        ImGui.EndDisabled();

        ImGui.SameLine();
        ImGui.BeginDisabled(!can || (setup.Hands?.Count ?? 0) >= 4);
        if (Ui.Button("A hand", FontAwesomeIcon.HandPaper, tooltip: "Click a hand, or anything at the end of a limb. The two bones above it become its arm."))
            PickHand(setup, member!, null);
        ImGui.EndDisabled();

        if (!can)
            Ui.Wrapped("The character has to be in the scene and on screen for this.");

        Ui.EndCard();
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

    // ---- the whole setup at once ----

    private void DrawFooter(CharacterSetup setup, SceneMember? member, bool mine)
    {
        if (Ui.Button("Copy code", FontAwesomeIcon.Copy,
                tooltip: "Puts this character's whole setup on the clipboard as one line of text. A friend who pastes it sees this character behave the same on their screen. This is the way to pass a setup on without a sync plugin."))
        {
            ImGui.SetClipboardText(ShareCode.Encode(setup));
            Say("Copied. Keep it as a backup, or send it to a friend any way you like; they paste it under Other characters in their settings.", bad: false);
        }

        ImGui.SameLine();
        if (Ui.Button("Paste code", FontAwesomeIcon.Paste,
                tooltip: "Replaces this character's setup with the code on the clipboard. Every value in it is checked and kept within safe limits."))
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

        ImGui.SameLine();
        if (Ui.Button("Defaults", FontAwesomeIcon.Undo, tooltip: "Puts this character back to the parts every new character starts with."))
        {
            var fresh = CharacterSetup.CreateDefault(setup.Name);
            setup.Plugs = fresh.Plugs;
            setup.Sockets = fresh.Sockets;
            setup.Hands = fresh.Hands;
            adjusting = null;
            Config.Save();
            Say("Back to the defaults for IVCS bodies.", bad: false);
        }

        var every = showEverySetting ? "Hide every setting" : "Every setting";
        ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(every, FontAwesomeIcon.SlidersH));
        if (Ui.Button(every, FontAwesomeIcon.SlidersH, tooltip: "Every setting of every part, bone names included. Most people never need this."))
            showEverySetting = !showEverySetting;

        if (message.Length > 0)
            Ui.Wrapped(message, messageBad ? Theme.Bad : Theme.Good);

        if (showEverySetting)
        {
            Func<List<string>> bones = () => member != null ? plugin.Deformer.BoneNamesOf(member) : [];
            DrawEverySetting(setup, member, bones);
        }
    }

    private void Say(string text, bool bad)
    {
        message = text;
        messageBad = bad;
    }
}
