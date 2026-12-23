using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> A character's body as most people need it: what it does, its parts under Fine-tune, its jiggle, faces and speed, and how it touches. </summary>
internal sealed partial class PartsEditor
{
    private const int MaxSockets = 8, MaxHands = 4, MaxReactions = 12;
    private const int NameLength = 32, BoneLength = 64, ChainLength = 512;

    private readonly Plugin plugin;

    private readonly SkeletonView view = new();
    private readonly HashSet<string> bonesLogged = new(StringComparer.Ordinal);
    private readonly BoneCombo boneCombo = new();

    private object? adjusting;

    /// <summary> The jiggle and body cards' More, open. </summary>
    private bool jiggleMore, bodyMore;
    private string message = string.Empty;
    private bool messageBad;

    /// <summary> Whether the setup drawn now is the user's own: that body is in whenever Entwine is on. </summary>
    private bool drawingOwn = true;

    private const string ShowsWhenClose = "It shows on the body once it is close.", ShowsWhenOn = "It shows on your body while Entwine is on.";

    public PartsEditor(Plugin plugin) => this.plugin = plugin;

    private Configuration Config => plugin.Configuration;

    private static float S => Theme.Scale;

    /// <summary> Forgets what was open, for when another character is chosen. </summary>
    public void Reset()
    {
        adjusting = null;
        message = string.Empty;
        offerBoth = false;
    }

    /// <summary> The Body tab of one character: with adult content on what it does and its parts under Fine-tune, then its jiggle, face and speed. </summary>
    public void Draw(string name, bool mine)
    {
        var (setup, member, has) = Look(name, mine);
        drawingOwn = mine;
        Seen?.Clear();
        ImGui.PushID(name);
        var adult = Config.AdultContent;
        if (adult)
            DrawRoleCard(setup, member, has, BodyOf(member, has), mine, name);
        if (mine && GuideMarks.TakeScroll("mine-body"))
            ImGui.SetScrollY(MathF.Max(0f, ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y));
        DrawJiggleCard(setup, member, has, mine, name, mine ? "mine-body" : null);
        DrawFaceCard(setup, member, mine, name);
        DrawSpeedCard(setup, mine, name);
        if (!adult)
            DrawFineTuneCard(setup, member, has, mine, name);
        ImGui.PopID();
    }

    /// <summary> How a character touches and may be touched: the Touch card, for the user's own or another's. </summary>
    public void DrawTouch(string name, bool mine = true)
    {
        var (setup, member, has) = Look(name);
        drawingOwn = mine;

        // Entwine off: the own body is not in the scene. Asked for by itself, so a small one has nothing for adults on its card then either.
        if (mine && member == null)
            plugin.Deformer.ReadOwnSkeleton(view, out lookedSmall);
        ImGui.PushID(name);
        DrawTouchCard(setup, member, has, mine, name);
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
        drawingOwn = mine;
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

    /// <summary> The user's own body, read while it is not in the scene, takes no part in anything for adults (see <see cref="Look"/>). </summary>
    private bool lookedSmall;

    /// <summary> A character's setup, its place in the scene and the bones its body has, so each part can say if it works.
    /// "ownOutOfScene" also reads the user's own body while it is not in the scene. </summary>
    private (CharacterSetup Setup, SceneMember? Member, HashSet<string>? Has) Look(string name, bool ownOutOfScene = false)
    {
        var deformer = plugin.Deformer;
        var setup = Config.SetupFor(name);
        var member = deformer.Find(name);
        HashSet<string>? has = null;
        lookedSmall = false;
        if (member != null ? deformer.ReadSkeleton(member, view) : ownOutOfScene && deformer.ReadOwnSkeleton(view, out lookedSmall))
        {
            has = view.Names;
            if (view.LayoutChanged && bonesLogged.Add($"{name}/{view.Tree.Count}"))
                FileLog.Write($"bones of {name} ({view.Tree.Count}): {view.DescribeBones()}");
        }

        return (setup, member, has);
    }

    /// <summary> One part on one line: its switch (what the player wants), its name, what it is doing while the role uses it, and the button that opens its settings. </summary>
    private bool DrawRow(string label, string? kindNote, string? description, ref bool on, bool used, SceneMember? member, object? part, bool? onBody, PartKind kind, bool adjustable)
    {
        var start = ImGui.GetCursorPosX();
        var flipped = Ui.Switch("##on", ref on, kind == PartKind.Hand ? Theme.Blend(0.5f) : Theme.Pink);
        ImGui.SameLine(0f, 10f * S);

        var open = part != null && ReferenceEquals(adjusting, part);
        var buttonWidth = MathF.Max(Ui.ButtonWidth(AdjustLabel), Ui.ButtonWidth(CloseLabel));
        var buttonX = ImGui.GetContentRegionMax().X - buttonWidth;
        var statusX = start + 168f * S;
        var (status, colour) = Status(member, part, on && used, onBody);
        var room = (status.Length > 0 ? statusX : buttonX) - 8f * S - ImGui.GetCursorPosX();
        var shown = Ui.Fit(label, room);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(on ? Theme.Text : Theme.Muted, shown);
        Search.Named(label, description, row: true);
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
        ImGui.BeginDisabled(part == null || (!adjustable && !open));
        if (Ui.Button(open ? CloseLabel : AdjustLabel, primary: open, width: buttonWidth))
            adjusting = open ? null : part;
        ImGui.EndDisabled();
        return flipped;
    }

    private const string AdjustLabel = "Adjust###adjust", CloseLabel = "Close###adjust";

    /// <summary> A plug's chain bones one by one, split the way the link engine splits them. </summary>
    private static string[] ChainBones(string? bones)
        => (bones ?? string.Empty).Split([',', ';', ' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string FirstBone(string bones)
    {
        var names = ChainBones(bones);
        return names.Length > 0 ? names[0] : string.Empty;
    }

    private static bool HasAll(HashSet<string> has, string[] needs) => BodyHas.HasAll(has, needs);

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

    /// <summary> In a few words: does this part work on this body, and what is it doing. </summary>
    private (string Text, Vector4 Colour) Status(SceneMember? member, object? part, bool on, bool? onBody)
    {
        if (!on)
            return (string.Empty, Theme.Faint);

        if (onBody == null || member == null || part == null)
            return (string.Empty, Theme.Muted);

        if (!Config.Enabled)
            return ("Entwine is off", Theme.Faint);

        switch (part)
        {
            case PlugSetup plug:
                var plugState = StateOf(member.Runtime, plug);
                if (plugState == null || !plugState.Found)
                    return NotFound(plugState?.Problem);
                if (Words.IsLinked(plugState))
                    return (Words.Linked(plugState), Theme.Blend(0.5f));
                return ("ready, nothing in reach", Theme.Good);

            case SocketSetup socket:
                var socketState = StateOf(member.Runtime, socket);
                if (socketState == null || !socketState.Found)
                    return NotFound(socketState?.Problem);
                if (Words.IsReacting(socketState))
                    return (Words.ReactingTo(socketState), Theme.Blend(0.5f));
                return ("ready", Theme.Good);

            case HandSetup hand:
                var handState = StateOf(member.Runtime, hand);
                if (handState == null || !handState.Found)
                    return NotFound(handState?.Problem);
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

    /// <summary> A part not found on the body yet: what is wrong, or, with nothing wrong, that it waits for the body. </summary>
    private static (string Text, Vector4 Colour) NotFound(string? problem)
        => problem is { Length: > 0 } ? (problem, Theme.Warn) : ("waiting for the body", Theme.Faint);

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
                    "How close the other body must be before it bends toward it.");
                Slider("Softness", plug.Softness, 0f, 1f, "%.2f", Fresh(plug).Softness, v => plug.Softness = v,
                    "0 follows exactly. Higher trails behind, which reads as weight.");
                PickButton(member, bodyHere, () => PickPlug(setup, member!, plug));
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

                    Ui.Help("How much wider it gets with something fully in.");
                }

                if (socket.Kind == SocketKind.Hole)
                {
                    Slider("Fully in at", socket.FullDepth, 0.1f, 1f, "%.2f of its length", Fresh(socket).FullDepth, v => socket.FullDepth = v,
                        "How much of what goes in must be in for it to open fully.");
                }

                DrawSpotSliders(socket, socket.Offset, v => socket.Offset = v, member, bodyHere,
                    "Moves where things go in, if it sits too high, too low or to the side.", TurnOf(member, socket));
                PickButton(member, bodyHere, () => PickSocket(setup, member!, socket));
                break;

            case HandSetup hand:
                Slider("Fingers close", hand.FingerCurl, 0f, 1f, "%.2f", Fresh(hand).FingerCurl, v => hand.FingerCurl = v,
                    "How far the fingers close. 0 leaves them as animated.");

                DrawSpotSliders(hand, hand.Offset, v => hand.Offset = v, member, bodyHere,
                    "Moves where this hand meets the other, if they meet too high, too low or beside each other.", TurnOf(member, hand));
                PickButton(member, bodyHere, () => PickHand(setup, member!, hand));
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

    /// <summary> Puts a setup back to what the character starts with (see <see cref="Configuration.FreshSetup"/>), keeping its name. </summary>
    internal static void ResetToDefaults(Configuration config, CharacterSetup setup) => CopyInto(config.FreshSetup(setup.Name), setup);

    /// <summary> A part as it comes, ready-made or by hand: what a right click on one of its sliders goes back to. </summary>
    private static PlugSetup Fresh(PlugSetup plug) => PartTemplates.Find(plug.Template) != null ? PartTemplates.NewPlug(plug.Template) : new();

    private static SocketSetup Fresh(SocketSetup socket) => PartTemplates.Find(socket.Template) != null ? PartTemplates.NewSocket(socket.Template) : new();

    private static HandSetup Fresh(HandSetup hand) => PartTemplates.Find(hand.Template) != null ? PartTemplates.NewHand(hand.Template) : new();

    internal static readonly string[] MeetAxes = ["Up / down", "Left / right", "Forward / back"];

    /// <summary> For the offline checks: the title of the "Where it meets" sliders last drawn. </summary>
    internal static string MeetSeen { get; set; } = string.Empty;

    /// <summary> The part whose "Where it meets" sliders are open, and how its bone was turned in the character when they opened; kept still while they stay open, so the sliders do not move with the animation. </summary>
    private object? meetPart;
    private Quaternion meetTurn = Quaternion.Identity;
    private bool meetKnown;

    /// <summary> How a socket's bone is turned in the character right now; null while it is not found. </summary>
    private static Quaternion? TurnOf(SceneMember? member, SocketSetup socket)
        => member != null && StateOf(member.Runtime, socket) is { Found: true } state ? state.Rest.Rot : null;

    /// <summary> How a hand is turned in the character right now; null while it is not found. </summary>
    private static Quaternion? TurnOf(SceneMember? member, HandSetup hand)
        => member != null && StateOf(member.Runtime, hand) is { Found: true } state ? state.RestEnd.Rot : null;

    /// <summary> Three sliders that move the spot where a part meets the other, with a mark on the body while they show.
    /// "turn" is how the part's directions lie in the character; null greys the sliders. </summary>
    private void DrawSpotSliders(object part, Vector3 offset, Action<Vector3> set, SceneMember? member, bool bodyHere, string what,
        Quaternion? turn, string title = "Where it meets")
    {
        plugin.Overlay.ShowSpotOf(part);
        if (!ReferenceEquals(meetPart, part))
            (meetPart, meetKnown) = (part, false);
        if (!meetKnown && turn is { } now)
            (meetTurn, meetKnown) = (Quaternion.Normalize(now), true);

        ImGui.Spacing();
        ImGui.TextColored(Theme.Muted, title);
        Ui.Help($"{what} The pink ring shows where. Ctrl-click a slider to type a number.");
        MeetSeen = title;

        var limit = CharacterSetup.SpotLimit * 100f;
        var inCharacter = Vector3.Transform(offset, meetTurn) * 100f;
        Span<float> values = [Clean(inCharacter.Y), Clean(-inCharacter.X), Clean(inCharacter.Z)];
        ImGui.BeginDisabled(!meetKnown);
        for (var axis = 0; axis < 3; axis++)
        {
            ImGui.PushID(axis);
            ImGui.SetNextItemWidth(200f * S);
            var cm = values[axis];
            var changed = ImGui.SliderFloat("##cm", ref cm, -limit, limit, "%.1f cm");
            if (ImGui.IsItemDeactivatedAfterEdit())
                Config.Save();
            if (Ui.RightClickResets(ref cm, 0f, "%.1f cm"))
            {
                changed = true;
                Config.Save();
            }

            ImGui.SameLine(0f, 8f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(MeetAxes[axis]);
            if (changed && float.IsFinite(cm))
            {
                values[axis] = Math.Clamp(cm, -limit, limit);
                var moved = new Vector3(-values[1], values[0], values[2]) / 100f;
                var own = Vector3.Transform(moved, Quaternion.Inverse(meetTurn));
                var most = CharacterSetup.SpotLimit;
                set(new Vector3(Math.Clamp(own.X, -most, most), Math.Clamp(own.Y, -most, most), Math.Clamp(own.Z, -most, most)));
            }

            ImGui.PopID();
        }

        ImGui.EndDisabled();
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
            Ui.Wrapped(drawingOwn ? ShowsWhenOn : ShowsWhenClose);
        else if (!meetKnown)
            Ui.Wrapped("Waiting for the body.", Theme.Faint);
    }

    /// <summary> A value for a slider: no "-0.0" from turning a zero offset back and forth. </summary>
    private static float Clean(float cm) => MathF.Abs(cm) < 0.005f ? 0f : cm;

    private void PickButton(SceneMember? member, bool bodyHere, Action start)
    {
        ImGui.BeginDisabled(member == null || !bodyHere);
        if (Ui.Button("Pick it again on the body", FontAwesomeIcon.Crosshairs,
                tooltip: member == null || !bodyHere
                    ? "The character must be in the scene and on screen."
                    : "Click where this part is on your character."))
            start();
        ImGui.EndDisabled();
    }

    private const string PartGone = "That part changed while you were picking. Nothing was done.";

    private static string Full(int most, string kind) => $"It already has {most} {kind}, the most it can have. Remove one first.";

    /// <summary> Whether no more plugs can be added. The ready-made ones do not count. </summary>
    private static bool PlugsFull(CharacterSetup setup) => PartTemplates.OwnPlugs(setup.Plugs) >= PartTemplates.MostOwnPlugs;

    private void PickSocket(CharacterSetup setup, SceneMember member, SocketSetup? existing)
    {
        plugin.Picker.Start(member, PickKind.Socket, "click where things go in.", names =>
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
                var made = PartTemplates.SocketOn(bone, BoneNames.PlainName(bone) ?? "From a mod");
                setup.Sockets = new List<SocketSetup>(setup.Sockets ?? []) { made };
                Added(setup, made);
                adjusting = made;
            }

            Config.Save();
        });
    }

    private void PickPlug(CharacterSetup setup, SceneMember member, PlugSetup? existing)
    {
        var current = existing != null ? ChainBones(existing.Bones) : null;
        plugin.Picker.Start(member, PickKind.Chain,
            "click where it starts, shift-click where it ends, then Done.",
            names =>
            {
                names.RemoveAll(n => n.Length == 0);
                if (names.Count < 2)
                    return;

                if (existing != null ? setup.Plugs?.Contains(existing) != true : PlugsFull(setup))
                {
                    Say(existing != null ? PartGone : Full(PartTemplates.MostOwnPlugs, "added plugs"), bad: true);
                    return;
                }

                var bones = string.Join(", ", names);
                if (existing != null)
                {
                    existing.Bones = bones;
                }
                else
                {
                    var made = new PlugSetup { Name = BoneNames.PlainName(names[0]) ?? "From a mod", Bones = bones };
                    setup.Plugs = new List<PlugSetup>(setup.Plugs ?? []) { made };
                    Added(setup, made);
                    adjusting = made;
                }

                Config.Save();
            },
            current);
    }

    private void PickHand(CharacterSetup setup, SceneMember member, HandSetup? existing)
    {
        plugin.Picker.Start(member, PickKind.Hand, "click its hand. The arm comes along by itself.", names =>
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
                hand = new HandSetup { Name = BoneNames.PlainName(names[2]) ?? "Extra arm" };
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

    /// <summary> A part from a mod just added: on, and the role left as the player picked it. When the role leaves the part out, that is said, with Switch to Both. </summary>
    private void Added(CharacterSetup setup, object part)
    {
        var works = true;
        var giving = false;
        switch (part)
        {
            case PlugSetup plug:
                PartTemplates.Wish(setup, plug, true);
                (works, giving) = (PartTemplates.Allows(setup.Role, plug), true);
                break;
            case SocketSetup socket:
                PartTemplates.Wish(setup, socket, true);
                works = PartTemplates.Allows(setup.Role, socket);
                break;
        }

        Say(works ? "Added." : giving ? "Added. It works when you pick Giver or Both." : "Added. It works when you pick Receiver or Both.", bad: false);
        offerBoth = !works;
    }

    /// <summary> The last message offers Switch to Both: a part from a mod was added that the role leaves out. </summary>
    private bool offerBoth;

    private void Say(string text, bool bad)
    {
        message = text;
        messageBad = bad;
        offerBoth = false;
    }
}
