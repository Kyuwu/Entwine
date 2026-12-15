using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> A character's parts as most people need them: a list of ready-made parts to switch on. </summary>
internal sealed partial class PartsEditor
{
    private const int MaxPlugs = 4, MaxSockets = 8, MaxHands = 4, MaxReactions = 12;
    private const int NameLength = 32, BoneLength = 64, ChainLength = 512;

    private readonly Plugin plugin;

    private readonly SkeletonView view = new();
    private readonly HashSet<string> bonesLogged = new(StringComparer.Ordinal);
    private readonly BoneCombo boneCombo = new();

    private readonly HashSet<string> templatesShown = new(StringComparer.Ordinal);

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

    /// <summary> The parts of one character. </summary>
    public void Draw(string name, bool mine)
    {
        var (setup, member, has) = Look(name);
        ImGui.PushID(name);
        DrawPartsCard(setup, member, has, mine ? null : name, mine ? "mine-parts" : null);
        DrawAddCard(setup, member, has != null);
        DrawFooter(setup, member, mine);
        ImGui.PopID();
    }

    /// <summary> How a character touches and may be touched: the Touch card, for the user's own or another's. </summary>
    public void DrawTouch(string name, bool mine = true)
    {
        var (setup, member, has) = Look(name);
        ImGui.PushID(name);
        DrawTouchCard(setup, member, has, mine, name);
        DrawJiggleCard(setup, member, has, mine, name);
        DrawFaceCard(setup, member, mine, name);
        ImGui.PopID();
    }

    /// <summary> How much the user's own body shows of the climax, as rows for the card of the pace and the climax; none for a body that takes no part in anything for adults. </summary>
    public void DrawClimax(string name)
    {
        if (!IntimateShown(plugin.Deformer.Find(name)))
            return;

        ImGui.PushID(name);
        DrawClimaxRows(Config.SetupFor(name));
        ImGui.PopID();
    }

    /// <summary> What a body does while something is in it, for the Intimate tab; one line instead for a body that takes no part in anything for adults. </summary>
    public void DrawIntimate(string name, bool mine = true)
    {
        var (setup, member, _) = Look(name);
        ImGui.PushID(name);
        if (IntimateShown(member))
        {
            DrawIntimateCard(setup, mine);
        }
        else if (Ui.BeginCard("intimate-none"))
        {
            Ui.Wrapped("This body takes no part in anything for adults.", Theme.Muted);
            Ui.EndCard();
        }
        else
        {
            Ui.EndCard();
        }

        ImGui.PopID();
    }

    /// <summary> A character's setup, its place in the scene, and which bones its body has, so each part can say whether it will work here. </summary>
    private (CharacterSetup Setup, SceneMember? Member, HashSet<string>? Has) Look(string name)
    {
        var deformer = plugin.Deformer;
        var setup = Config.SetupFor(name);
        var member = deformer.Find(name);
        HashSet<string>? has = null;
        if (member != null && deformer.ReadSkeleton(member, view))
        {
            has = view.Names;
            if (view.LayoutChanged && bonesLogged.Add($"{member.Name}/{view.Tree.Count}"))
                FileLog.Write($"bones of {member.Name} ({view.Tree.Count}): {view.DescribeBones()}");
        }

        return (setup, member, has);
    }

    private void DrawPartsCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, string? name, string? mark)
    {
        if (!Ui.BeginCard("parts", mark: mark))
        {
            Ui.EndCard();
            return;
        }

        var adult = Config.AdultContent;
        var everything = adult ? Ui.ButtonWidth("Everything") + 4f * S : 0f;
        var handsOnly = Ui.ButtonWidth("Hands only");
        var nothing = Ui.ButtonWidth("Nothing");
        var buttons = everything + handsOnly + nothing + 4f * S;

        Ui.Icon(FontAwesomeIcon.PuzzlePiece, Theme.Pink);
        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();

        var title = name == null ? "My parts" : $"{name}'s parts";
        var room = ImGui.GetContentRegionMax().X - buttons - 10f * S - ImGui.GetCursorPosX();
        var shown = title;
        var ownLine = false;
        if (name != null && ImGui.CalcTextSize(title).X > room)
        {
            const string suffix = "'s parts";
            var nameRoom = room - ImGui.CalcTextSize(suffix).X;
            ownLine = nameRoom < ImGui.CalcTextSize("Abcdef...").X;
            shown = ownLine
                ? Ui.Fit(title, ImGui.GetContentRegionMax().X - ImGui.GetCursorPosX())
                : Ui.Fit(name, nameRoom) + suffix;
        }

        ImGui.TextUnformatted(shown);
        if (!ReferenceEquals(shown, title) && ImGui.IsItemHovered())
            Ui.Tooltip(title);

        if (!ownLine)
            ImGui.SameLine(ImGui.GetContentRegionMax().X - buttons);
        else
            ImGui.SetCursorPosX(ImGui.GetContentRegionMax().X - buttons);
        if (adult)
        {
            if (Ui.Button("Everything", tooltip: "Every ready-made part. Parts this body can't use stay idle."))
                ApplyPreset(setup, SetupPreset.Everything);
            ImGui.SameLine(0f, 4f * S);
        }

        if (Ui.Button("Hands only", tooltip: "Just the two hands, for holding hands."))
            ApplyPreset(setup, SetupPreset.HandsOnly);
        ImGui.SameLine(0f, 4f * S);
        if (Ui.Button("Nothing", tooltip: "Every part off. This character then links with nothing."))
            ApplyPreset(setup, SetupPreset.Nothing);

        if (member != null && has == null)
            Ui.Wrapped("Not here right now, so its body can't be checked.");

        Ui.RowLine();
        foreach (var template in PartTemplates.All)
        {
            if (adult || !template.Adult)
                DrawTemplateRow(setup, member, has, template);
        }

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
        bool? onBody = has == null ? null : HasAll(has, template.Needs);
        var part = TemplatePart(setup, template);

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
        templatesShown.Clear();
        var own = new List<(object Part, string Name, PartKind Kind, bool? OnBody)>();
        var adult = Config.AdultContent;
        foreach (var plug in adult ? setup.Plugs ?? [] : [])
        {
            if (plug.Template.Length == 0 || !templatesShown.Add(plug.Template))
                own.Add((plug, plug.Name, PartKind.Plug, has == null ? null : FirstBone(plug.Bones) is { Length: > 0 } first && has.Contains(first)));
        }

        foreach (var socket in adult ? setup.Sockets ?? [] : [])
        {
            if (socket.Template.Length == 0 || !templatesShown.Add(socket.Template))
                own.Add((socket, socket.Name, PartKind.Socket, has?.Contains(socket.Bone)));
        }

        foreach (var hand in setup.Hands ?? [])
        {
            if (hand.Template.Length == 0 || !templatesShown.Add(hand.Template))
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
            if (DrawRow(name.Length > 0 ? name : "Unnamed", KindWord(kind), null, ref on, member, part, onBody, kind, true))
            {
                SetEnabled(part, on);
                Config.Save();
            }

            if (ReferenceEquals(adjusting, part))
                DrawAdjustPanel(setup, member, has != null, part, own: true);

            ImGui.PopID();
        }
    }

    /// <summary> One part on one line: its switch, its name, what it is doing, and the button that opens its settings. </summary>
    private bool DrawRow(string label, string? kindNote, string? description, ref bool on, SceneMember? member, object? part, bool? onBody, PartKind kind, bool adjustable)
    {
        var start = ImGui.GetCursorPosX();
        var flipped = Ui.Switch("##on", ref on, kind == PartKind.Hand ? Theme.Blend(0.5f) : Theme.Pink);
        ImGui.SameLine(0f, 10f * S);

        var frame = ImGui.GetFrameHeight();
        var buttonX = ImGui.GetContentRegionMax().X - frame;
        var statusX = start + 168f * S;
        var (status, colour) = Status(member, part, on, onBody, kind);
        var room = (status.Length > 0 ? statusX : buttonX) - 8f * S - ImGui.GetCursorPosX();
        var shown = Ui.Fit(label, room);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(on ? Theme.Text : Theme.Muted, shown);
        if (ImGui.IsItemHovered() && (description != null || !ReferenceEquals(shown, label)))
            Ui.Tooltip(description ?? label);
        if (kindNote != null && ImGui.CalcTextSize(label).X + 6f * S + ImGui.CalcTextSize(kindNote).X <= room)
        {
            ImGui.SameLine(0f, 6f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, kindNote);
        }

        if (status.Length > 0)
        {
            ImGui.SameLine(statusX);
            ImGui.AlignTextToFramePadding();
            ImGui.PushTextWrapPos(buttonX - 8f * S);
            ImGui.TextColored(colour, status);
            ImGui.PopTextWrapPos();
        }

        ImGui.SameLine(buttonX);
        var open = part != null && ReferenceEquals(adjusting, part);
        ImGui.BeginDisabled(part == null || (!adjustable && !open));
        if (Ui.IconButton("adjust", open ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.SlidersH, open ? "Close" : "Adjust", open ? Theme.Pink : null))
            adjusting = open ? null : part;
        ImGui.EndDisabled();
        return flipped;
    }

    /// <summary> A plug's chain bones one by one, split the way the link engine splits them. </summary>
    private static string[] ChainBones(string? bones)
        => (bones ?? string.Empty).Split([',', ';', ' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string FirstBone(string bones)
    {
        var names = ChainBones(bones);
        return names.Length > 0 ? names[0] : string.Empty;
    }

    private static string KindWord(PartKind kind) => kind switch
    {
        PartKind.Plug => "plug",
        PartKind.Socket => "socket",
        _ => "hand",
    };

    private static bool HasAll(HashSet<string> has, string[] needs)
    {
        foreach (var need in needs)
        {
            if (!has.Contains(need))
                return false;
        }

        return true;
    }

    /// <summary> The part a ready-made part's row stands for: the first one made from it, as PartTemplates takes it too. </summary>
    private static object? TemplatePart(CharacterSetup setup, PartTemplate template)
    {
        switch (template.Kind)
        {
            case PartKind.Plug:
                foreach (var plug in setup.Plugs ?? [])
                {
                    if (plug.Template == template.Id)
                        return plug;
                }

                return null;

            case PartKind.Socket:
                foreach (var socket in setup.Sockets ?? [])
                {
                    if (socket.Template == template.Id)
                        return socket;
                }

                return null;

            default:
                foreach (var hand in setup.Hands ?? [])
                {
                    if (hand.Template == template.Id)
                        return hand;
                }

                return null;
        }
    }

    private static PlugState? StateOf(Member runtime, PlugSetup plug)
    {
        foreach (var state in runtime.Plugs)
        {
            if (ReferenceEquals(state.Setup, plug))
                return state;
        }

        return null;
    }

    private static SocketState? StateOf(Member runtime, SocketSetup socket)
    {
        foreach (var state in runtime.Sockets)
        {
            if (ReferenceEquals(state.Setup, socket))
                return state;
        }

        return null;
    }

    private static HandState? StateOf(Member runtime, HandSetup hand)
    {
        foreach (var state in runtime.Hands)
        {
            if (ReferenceEquals(state.Setup, hand))
                return state;
        }

        return null;
    }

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
            return ("not on this body", Theme.Faint);

        if (!on)
            return (string.Empty, Theme.Faint);

        if (onBody == null || member == null || part == null)
            return (string.Empty, Theme.Muted);

        if (kind == PartKind.Hand && !Config.HandsEnabled)
            return ("holding hands is off", Theme.Warn);

        if (!Config.Enabled)
            return ("ready", Theme.Good);

        switch (part)
        {
            case PlugSetup plug:
                var plugState = StateOf(member.Runtime, plug);
                if (plugState == null || !plugState.Found)
                    return (plugState?.Problem is { Length: > 0 } problem ? problem : "ready", Theme.Warn);
                if (Words.IsLinked(plugState))
                    return (Words.Linked(plugState), Theme.Blend(0.5f));
                return ("ready, nothing in reach", Theme.Good);

            case SocketSetup socket:
                var socketState = StateOf(member.Runtime, socket);
                if (socketState == null || !socketState.Found)
                    return (socketState?.Problem is { Length: > 0 } problem2 ? problem2 : "ready", Theme.Warn);
                if (Words.IsReacting(socketState))
                    return (Words.ReactingTo(socketState), Theme.Blend(0.5f));
                return ("ready", Theme.Good);

            case HandSetup hand:
                var handState = StateOf(member.Runtime, hand);
                if (handState == null || !handState.Found)
                    return (handState?.Problem is { Length: > 0 } problem3 ? problem3 : "ready", Theme.Warn);
                if (Words.IsHugging(handState) && member.Runtime.HugPartner is { } hugged)
                    return ($"hugging {hugged.Label}", Theme.Blend(0.5f));
                if (Words.IsHolding(handState))
                    return (Words.Holding(handState), Theme.Blend(0.5f));
                if (Words.IsTouching(handState))
                    return ($"on {Words.SpotLabel(handState.Spot!)}", Theme.Blend(0.5f));
                return ("ready, free", Theme.Good);
        }

        return (string.Empty, Theme.Muted);
    }

    /// <summary> The few settings most people touch, plus picking other bones by clicking on the body. </summary>
    private void DrawAdjustPanel(CharacterSetup setup, SceneMember? member, bool bodyHere, object part, bool own)
    {
        var indent = 46f * S;
        var top = ImGui.GetCursorScreenPos();
        ImGui.Indent(indent);
        ImGui.BeginGroup();

        if (own)
        {
            var name = part switch { PlugSetup p => p.Name, SocketSetup s => s.Name, HandSetup h => h.Name, _ => string.Empty };
            ImGui.SetNextItemWidth(200f * S);
            if (ImGui.InputText("Name", ref name, NameLength))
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
                Slider("Reacts from", plug.Reach, 0.5f, 4f, "%.1f x its length", Fresh(plug).Reach, v => plug.Reach = v,
                    "How close a socket must be before the plug reacts.");
                Slider("Softness", plug.Softness, 0f, 1f, "%.2f", Fresh(plug).Softness, v => plug.Softness = v,
                    "0 follows exactly. Higher trails behind, which reads as weight.");
                PickButton("Choose its bones on the body", member, bodyHere, () => PickPlug(setup, member!, plug));
                break;

            case SocketSetup socket:
                if (PartTemplates.Find(socket.Template) is not { Opens: false })
                {
                    var opening = PartTemplates.GetOpening(socket) * 100f;
                    ImGui.SetNextItemWidth(200f * S);
                    if (ImGui.SliderFloat("Widens", ref opening, 0f, 100f, "%.0f %% wider"))
                        PartTemplates.SetOpening(socket, opening / 100f);
                    if (ImGui.IsItemDeactivatedAfterEdit())
                        Config.Save();
                    if (Ui.RightClickResets(ref opening, PartTemplates.GetOpening(Fresh(socket)) * 100f, "%.0f %% wider"))
                    {
                        PartTemplates.SetOpening(socket, opening / 100f);
                        Config.Save();
                    }

                    Ui.Help("How much wider the socket gets with the plug fully in.");
                }

                if (socket.Kind == SocketKind.Hole)
                {
                    Slider("Fully in at", socket.FullDepth, 0.1f, 1f, "%.2f of the plug", Fresh(socket).FullDepth, v => socket.FullDepth = v,
                        "How much of the plug must be in for the socket to open fully.");
                }

                DrawSpotSliders(socket, socket.Offset, v => socket.Offset = v, member, bodyHere,
                    "Moves the point plugs aim for, if the opening sits beside the bone.");
                PickButton("Choose its bone on the body", member, bodyHere, () => PickSocket(setup, member!, socket));
                break;

            case HandSetup hand:
                Slider("Fingers close", hand.FingerCurl, 0f, 1f, "%.2f", Fresh(hand).FingerCurl, v => hand.FingerCurl = v,
                    "How far the fingers close. 0 leaves them as animated.");
                var facePalms = hand.FacePalms;
                if (Ui.LabeledSwitch("Turn the palm toward the other hand", ref facePalms,
                        "Palms touch while holding. Both hands need this on."))
                {
                    hand.FacePalms = facePalms;
                    Config.Save();
                }

                if (!Config.HandsEnabled)
                {
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(Theme.Warn, "Holding hands is off.");
                    ImGui.SameLine();
                    if (Ui.Button("Switch it on"))
                    {
                        Config.HandsEnabled = true;
                        Config.Save();
                    }
                }

                DrawSpotSliders(hand, hand.Offset, v => hand.Offset = v, member, bodyHere,
                    "Moves where this hand meets the other, if they meet too high, too low or beside each other.");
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

    private void Slider(string label, float value, float min, float max, string format, float reset, Action<float> set, string? help = null)
    {
        if (Ui.Slider(label, value, min, max, format, reset, set, help))
            Config.Save();
    }

    /// <summary> A part as it comes, ready-made or by hand: what a right click on one of its sliders goes back to. </summary>
    private static PlugSetup Fresh(PlugSetup plug) => PartTemplates.Find(plug.Template) != null ? PartTemplates.NewPlug(plug.Template) : new();

    private static SocketSetup Fresh(SocketSetup socket) => PartTemplates.Find(socket.Template) != null ? PartTemplates.NewSocket(socket.Template) : new();

    private static HandSetup Fresh(HandSetup hand) => PartTemplates.Find(hand.Template) != null ? PartTemplates.NewHand(hand.Template) : new();

    private static readonly (string Name, Vector4 Colour)[] SpotAxes =
    [
        ("X", new Vector4(1f, 0.36f, 0.36f, 1f)),
        ("Y", new Vector4(0.36f, 0.90f, 0.42f, 1f)),
        ("Z", new Vector4(0.42f, 0.60f, 1f, 1f)),
    ];

    /// <summary> Three sliders that move the spot where a part takes hold (its "hitbox") off the bone, and a mark for that spot on the body for as long as they are on screen. </summary>
    private void DrawSpotSliders(object part, Vector3 offset, Action<Vector3> set, SceneMember? member, bool bodyHere, string what,
        string axes = "the bone's own three directions", string title = "Hitbox position")
    {
        plugin.Overlay.ShowSpotOf(part);

        ImGui.Spacing();
        ImGui.TextColored(Theme.Muted, title);
        Ui.Help($"{what} The pink ring shows where; red, green and blue are X, Y and Z, {axes}. Ctrl-click a slider to type a number.");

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
            if (Ui.RightClickResets(ref cm, 0f, "%.1f cm"))
            {
                offset[axis] = 0f;
                set(offset);
                Config.Save();
            }

            ImGui.PopID();
        }

        ImGui.SameLine(0f, 8f * S);
        ImGui.BeginDisabled(offset == Vector3.Zero);
        if (Ui.Button("Reset", FontAwesomeIcon.Undo, tooltip: "All three back to 0."))
        {
            set(Vector3.Zero);
            Config.Save();
        }

        ImGui.EndDisabled();

        if (!Config.Enabled)
            Ui.Wrapped("Switch Entwine on to see it on the body.", Theme.Warn);
        else if (member == null || !bodyHere)
            Ui.Wrapped("Add the character to the scene to see it on the body.");
    }

    private void PickButton(string label, SceneMember? member, bool bodyHere, Action start)
    {
        ImGui.BeginDisabled(member == null || !bodyHere);
        if (Ui.Button(label, FontAwesomeIcon.Crosshairs,
                tooltip: member == null || !bodyHere
                    ? "The character must be in the scene and on screen."
                    : "Shows the skeleton. Click a bone instead of typing its name."))
            start();
        ImGui.EndDisabled();
    }

    private void DrawAddCard(CharacterSetup setup, SceneMember? member, bool bodyHere)
    {
        if (!Ui.BeginCard("add"))
        {
            Ui.EndCard();
            return;
        }

        Ui.Heading(FontAwesomeIcon.Crosshairs, "Something else? Add it by clicking on the body");
        var can = member != null && bodyHere;

        if (Config.AdultContent)
        {
            ImGui.BeginDisabled(!can || (setup.Sockets?.Count ?? 0) >= MaxSockets);
            if (Ui.Button("A socket", FontAwesomeIcon.DotCircle, tooltip: "Click the bone where things go in, like a mouth or a hand."))
                PickSocket(setup, member!, null);
            ImGui.EndDisabled();

            ImGui.SameLine();
            ImGui.BeginDisabled(!can || (setup.Plugs?.Count ?? 0) >= MaxPlugs);
            if (Ui.Button("A plug", FontAwesomeIcon.LongArrowAltRight,
                    tooltip: "Click the first bone of a chain, like a tail. Shift-click to end it early."))
                PickPlug(setup, member!, null);
            ImGui.EndDisabled();
            ImGui.SameLine();
        }

        ImGui.BeginDisabled(!can || (setup.Hands?.Count ?? 0) >= MaxHands);
        if (Ui.Button("A hand", FontAwesomeIcon.HandPaper, tooltip: "Click a hand. The two bones above it become its arm."))
            PickHand(setup, member!, null);
        ImGui.EndDisabled();

        if (!can)
            Ui.Wrapped("The character must be in the scene and on screen.");

        Ui.EndCard();
    }

    private const string PartGone = "That part changed while you were picking. Nothing was done.";

    private static string Full(int most, string kind) => $"It already has {most} {kind}, the most it can have.";

    private void PickSocket(CharacterSetup setup, SceneMember member, SocketSetup? existing)
    {
        plugin.Picker.Start(member, PickKind.Socket, "click the bone where things should go in.", names =>
        {
            if (names.Count == 0 || names[0].Length == 0)
                return;

            if (existing != null ? setup.Sockets?.Contains(existing) != true : (setup.Sockets?.Count ?? 0) >= MaxSockets)
            {
                Say(existing != null ? PartGone : Full(MaxSockets, "sockets"), bad: true);
                return;
            }

            var bone = names[0];
            if (existing != null)
            {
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
        var current = existing != null ? ChainBones(existing.Bones) : null;
        plugin.Picker.Start(member, PickKind.Chain,
            "click the first bone of the chain. Shift-click to end it early.",
            names =>
            {
                names.RemoveAll(n => n.Length == 0);
                if (names.Count < 2)
                    return;

                if (existing != null ? setup.Plugs?.Contains(existing) != true : (setup.Plugs?.Count ?? 0) >= MaxPlugs)
                {
                    Say(existing != null ? PartGone : Full(MaxPlugs, "plugs"), bad: true);
                    return;
                }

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

            if (existing != null ? setup.Hands?.Contains(existing) != true : (setup.Hands?.Count ?? 0) >= MaxHands)
            {
                Say(existing != null ? PartGone : Full(MaxHands, "hands"), bad: true);
                return;
            }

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

    private void DrawFooter(CharacterSetup setup, SceneMember? member, bool mine)
    {
        if (Ui.Button("Copy code", FontAwesomeIcon.Copy,
                tooltip: "Copies this setup as one line of text. A friend can paste it to see the same."))
        {
            ImGui.SetClipboardText(ShareCode.Encode(setup));
            Say("Copied. Keep it as a backup, or send it to a friend.", bad: false);
        }

        ImGui.SameLine();
        if (Ui.Button("Paste code", FontAwesomeIcon.Paste,
                tooltip: "Replaces this setup with the code on the clipboard. Values are kept in safe limits."))
        {
            if (ShareCode.TryDecode(ImGui.GetClipboardText(), out var pasted, out var problem))
            {
                setup.Plugs = pasted.Plugs;
                setup.Sockets = pasted.Sockets;
                setup.Hands = pasted.Hands;
                setup.Spots = pasted.Spots;
                setup.Hugs = pasted.Hugs;
                setup.Holding = pasted.Holding;
                setup.PlacedHands = pasted.PlacedHands;
                setup.HugArms = pasted.HugArms;
                setup.Reacts = pasted.Reacts;
                setup.ReactStrength = pasted.ReactStrength;
                (setup.Sway, setup.SwayChest, setup.SwayButt, setup.SwayThighs, setup.SwayBelly, setup.SwayFeel) = (pasted.Sway, pasted.SwayChest, pasted.SwayButt, pasted.SwayThighs, pasted.SwayBelly, pasted.SwayFeel);
                setup.Expression = pasted.Expression;
                setup.ExpressionStrength = pasted.ExpressionStrength;
                setup.HeldFace = pasted.HeldFace;
                setup.HeldFaceStrength = pasted.HeldFaceStrength;
                setup.AnimSpeed = pasted.AnimSpeed;
                setup.Excited = pasted.Excited;
                setup.ExcitedStrength = pasted.ExcitedStrength;
                setup.MouthFace = pasted.MouthFace;
                setup.MouthLean = pasted.MouthLean;
                setup.Climax = pasted.Climax;
                setup.ClimaxFace = pasted.ClimaxFace;
                setup.ClimaxStrength = pasted.ClimaxStrength;
                adjusting = null;
                adjustingPlace = null;
                Config.Save();
                Say($"Pasted: {Words.Summary(pasted, Config.AdultContent)}.", bad: false);
            }
            else
            {
                Say(problem, bad: true);
            }
        }

        ImGui.SameLine();
        if (Ui.Button("Defaults", FontAwesomeIcon.Undo, tooltip: "Back to the parts every new character starts with."))
        {
            var fresh = CharacterSetup.CreateOpen(setup.Name);
            setup.Plugs = fresh.Plugs;
            setup.Sockets = fresh.Sockets;
            setup.Hands = fresh.Hands;
            setup.Spots = fresh.Spots;
            setup.Hugs = fresh.Hugs;
            setup.Holding = fresh.Holding;
            setup.PlacedHands = fresh.PlacedHands;
            setup.HugArms = fresh.HugArms;
            setup.Reacts = fresh.Reacts;
            setup.ReactStrength = fresh.ReactStrength;
            (setup.Sway, setup.SwayChest, setup.SwayButt, setup.SwayThighs, setup.SwayBelly, setup.SwayFeel) = (fresh.Sway, fresh.SwayChest, fresh.SwayButt, fresh.SwayThighs, fresh.SwayBelly, fresh.SwayFeel);
            setup.Expression = fresh.Expression;
            setup.ExpressionStrength = fresh.ExpressionStrength;
            setup.HeldFace = fresh.HeldFace;
            setup.HeldFaceStrength = fresh.HeldFaceStrength;
            setup.AnimSpeed = fresh.AnimSpeed;
            setup.Excited = fresh.Excited;
            setup.ExcitedStrength = fresh.ExcitedStrength;
            setup.MouthFace = fresh.MouthFace;
            setup.MouthLean = fresh.MouthLean;
            setup.Climax = fresh.Climax;
            setup.ClimaxFace = fresh.ClimaxFace;
            setup.ClimaxStrength = fresh.ClimaxStrength;
            adjusting = null;
            adjustingPlace = null;
            Config.Save();
            Say("Back to the defaults for IVCS bodies.", bad: false);
        }

        var every = showEverySetting ? "Hide every setting" : "Every setting";
        ImGui.SameLine();
        var everyX = ImGui.GetContentRegionMax().X - Ui.ButtonWidth(every, FontAwesomeIcon.SlidersH);
        if (everyX < ImGui.GetCursorPosX())
            ImGui.NewLine();
        else
            ImGui.SameLine(everyX);
        if (Ui.Button(every, FontAwesomeIcon.SlidersH, tooltip: "Every setting of every part, bone names too. Rarely needed."))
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
