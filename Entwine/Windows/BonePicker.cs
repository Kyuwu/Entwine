using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine.Windows;

internal enum PickKind
{
    /// <summary> One bone; the first click finishes. </summary>
    Socket,

    /// <summary> A chain: a click starts it and follows the bones below, a shift-click ends it elsewhere. </summary>
    Chain,

    /// <summary> A hand; the arm above it comes along. The first click finishes. </summary>
    Hand,
}

/// <summary>
/// Picking bones by clicking on the body: draws a character's skeleton over the game as dots and lines, and takes
/// clicks on the dots. Clicks anywhere else still go to the game, so the camera keeps working.
/// </summary>
internal sealed unsafe class BonePicker
{
    private const float HoverRadius = 11f;

    // Each group of bones in the order of BoneGroup: what it is called, its colour, and whether its dots show at
    // first. ImGui packs colours as 0xAABBGGRR.
    private static readonly (string Label, uint Colour, bool Shown)[] Groups =
    [
        ("Body", 0xFFFFFFFF, true),
        ("IVCS", 0xFFE070FF, true),
        ("Face", 0xFFFFE060, false),
        ("Hair", 0xFF70B0FF, false),
        ("Clothes and gear", 0xFFB0B0B0, false),
    ];

    private const uint LineColour = 0x60FFFFFF;
    private const uint SelectedColour = 0xFF20E0FF;
    private const uint Outline = 0xFF000000;

    private readonly Plugin plugin;
    private readonly SkeletonView view = new();
    private readonly List<int> selected = new();
    private readonly bool[] show = Array.ConvertAll(Groups, group => group.Shown);

    private Vector2[] screen = [];
    private bool[] visible = [];
    private List<string>? pending;
    private Action<List<string>>? apply;
    private int hovered = -1;
    private bool present;

    // The frame a window last showed the banner in. The skeleton is only drawn, and only takes clicks, while the
    // banner with its way out is on screen.
    private long bannerFrame = -100;

    public bool Active { get; private set; }
    public SceneMember? Member { get; private set; }
    public PickKind Kind { get; private set; }
    public string Prompt { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public bool MessageBad { get; private set; }

    public BonePicker(Plugin plugin) => this.plugin = plugin;

    /// <summary> Shows the skeleton and waits for clicks. <paramref name="apply"/> gets the picked bone names. </summary>
    /// <remarks> Socket: one name. Chain: base to tip. Hand: upper arm, forearm, hand, palm bone (may be empty). </remarks>
    public void Start(SceneMember member, PickKind kind, string prompt, Action<List<string>> apply, IEnumerable<string>? preselect = null)
    {
        Active = true;
        Member = member;
        Kind = kind;
        Prompt = prompt;
        Message = string.Empty;
        MessageBad = false;
        this.apply = apply;
        selected.Clear();
        hovered = -1;
        pending = preselect != null ? new List<string>(preselect) : null;

        // Whatever is being picked has to be visible to start with.
        show[(int)BoneGroup.Body] = true;
        show[(int)BoneGroup.Ivcs] = true;
    }

    public void Cancel()
    {
        Active = false;
        Member = null;
        apply = null;
        selected.Clear();
        hovered = -1;
    }

    /// <summary> Only a chain waits for Done; the other kinds finish with their click. </summary>
    public bool CanFinish => Kind == PickKind.Chain && selected.Count >= 2 && selected.Count <= PlugSolver.MaxBones;

    public void Finish()
    {
        if (!Active || apply == null)
            return;

        var names = new List<string>();
        foreach (var node in selected)
            names.Add(node >= 0 && node < view.Tree.Count ? view.Tree[node].Name : string.Empty);

        var done = apply;
        Cancel();

        // The callbacks change a setup, and a sync plugin may be reading the user's setup from its own thread.
        lock (plugin.Deformer.Gate)
            done(names);
    }

    private void Say(string message, bool bad = false)
    {
        Message = message;
        MessageBad = bad;
    }

    private void Click(int node, bool shift)
    {
        var tree = view.Tree;
        if (node < 0 || node >= tree.Count)
            return;

        switch (Kind)
        {
            case PickKind.Socket:
                selected.Clear();
                selected.Add(node);
                Finish();
                break;

            case PickKind.Hand:
                if (!tree.ArmFor(node, out var upper, out var lower, out var grip))
                {
                    Say("That bone has no arm above it. Click a hand.", bad: true);
                    break;
                }

                selected.Clear();
                selected.Add(upper);
                selected.Add(lower);
                selected.Add(node);
                selected.Add(grip);
                Finish();
                break;

            case PickKind.Chain:
                if (shift && selected.Count > 0)
                {
                    // The other end: everything between the two comes along, if they hang on one another at all.
                    var path = tree.PathDown(selected[0], node);
                    if (path == null)
                    {
                        Say($"{Describe(node)} does not hang below {Describe(selected[0])}, so the two cannot form one chain.", bad: true);
                        break;
                    }

                    if (path.Count > PlugSolver.MaxBones)
                    {
                        Say($"That would be {path.Count} bones; a chain can have at most {PlugSolver.MaxBones}.", bad: true);
                        break;
                    }

                    selected.Clear();
                    selected.AddRange(path);
                }
                else
                {
                    selected.Clear();
                    selected.AddRange(tree.AutoChain(node));
                }

                Say(selected.Count >= 2
                    ? $"{selected.Count} bones, base first. Shift-click a bone to end the chain there, or press Done."
                    : "One bone so far. Shift-click the bone where the chain should end.");
                break;
        }
    }

    private string Describe(int node)
    {
        var name = view.Tree[node].Name;
        var plain = BoneNames.PlainName(name);
        return plain != null ? $"{plain} ({name})" : name;
    }

    /// <summary> Where a bone's group sits in <see cref="Groups"/>. A group added later without its own entry there counts as the last one. </summary>
    private static int GroupOf(BoneGroup group) => Math.Clamp((int)group, 0, Groups.Length - 1);

    // ---- the banner in the window ----

    public void DrawBanner()
    {
        if (!Active || Member == null)
            return;

        // Noted before the card, which may be scrolled out of sight: what counts is that a window with the banner is open.
        bannerFrame = ImGui.GetFrameCount();
        if (!Ui.BeginCard("picking", Theme.Blue))
        {
            Ui.EndCard();
            return;
        }

        Ui.Heading(FontAwesomeIcon.Crosshairs, $"Picking on {Member.Name}");
        Ui.Wrapped(Prompt.Length > 0 ? char.ToUpperInvariant(Prompt[0]) + Prompt[1..] : Prompt, Theme.Text);
        if (!present)
            Ui.Wrapped("This character is not on screen right now, so there is no skeleton to click.", Theme.Warn);
        else
            Ui.Wrapped("The dots on the body are its bones. Rest the mouse on one to see its name. The camera works as usual.");

        if (selected.Count > 0)
        {
            var names = new List<string>();
            foreach (var node in selected)
            {
                if (node >= 0 && node < view.Tree.Count)
                    names.Add(Describe(node));
            }

            Ui.Wrapped(Kind == PickKind.Chain ? $"Chain: {string.Join("  >  ", names)}" : $"Picked: {string.Join(", ", names)}", Theme.Blue);
        }

        if (Message.Length > 0)
            Ui.Wrapped(Message, MessageBad ? Theme.Bad : Theme.Good);

        if (Kind == PickKind.Chain)
        {
            ImGui.BeginDisabled(!CanFinish);
            if (Ui.Button("Done", FontAwesomeIcon.Check, primary: true))
                Finish();
            ImGui.EndDisabled();
            ImGui.SameLine();
        }

        if (Ui.Button("Cancel", FontAwesomeIcon.Times))
            Cancel();

        // Which bones are shown as dots: the fewer, the easier to hit the right one.
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, "Show");
        for (var group = 0; group < show.Length; group++)
        {
            var label = Groups[group].Label;
            ImGui.SameLine(0f, 5f * Theme.Scale);
            if (ImGui.GetContentRegionAvail().X < Ui.ChipWidth(label, FontAwesomeIcon.Eye))
                ImGui.NewLine();
            if (Ui.Chip(label, show[group] ? FontAwesomeIcon.Eye : FontAwesomeIcon.EyeSlash, show[group], Theme.Blue))
                show[group] = !show[group];
        }

        Ui.EndCard();
    }

    // ---- the skeleton over the game ----

    public void DrawOverlay()
    {
        if (!Active || Member == null)
            return;

        // The windows are drawn after this, so a banner from the frame before counts. Without one, every window that
        // shows it is closed or folded away, and the dots would go on taking clicks meant for the game with nothing
        // on screen to say why. The pick waits until a window shows the banner again.
        if (ImGui.GetFrameCount() - bannerFrame > 1)
        {
            hovered = -1;
            return;
        }

        lock (plugin.Deformer.Gate)
        {
            var actor = Member.Slot.Resolve(Plugin.ClientState.IsGPosing, out _);
            present = view.Refresh(actor);
        }

        if (!present)
        {
            hovered = -1;
            return;
        }

        var tree = view.Tree;
        if (view.LayoutChanged)
        {
            // A different skeleton: positions in the old one mean nothing here.
            selected.Clear();
            hovered = -1;
        }

        if (pending != null)
        {
            foreach (var name in pending)
            {
                var node = tree.Find(name);
                if (node >= 0)
                    selected.Add(node);
            }

            pending = null;
        }

        if (screen.Length != tree.Count)
        {
            screen = new Vector2[tree.Count];
            visible = new bool[tree.Count];
        }

        var mouse = ImGui.GetMousePos();
        var nearest = -1;
        var nearestDistance = HoverRadius * HoverRadius;
        for (var node = 0; node < tree.Count; node++)
        {
            visible[node] = false;
            if (!view.Valid[node] || tree.IsRepeat(node) || tree[node].Name.Length == 0)
                continue;
            if (!show[GroupOf(tree[node].Group)] && !selected.Contains(node))
                continue;
            if (!Plugin.GameGui.WorldToScreen(view.World[node], out screen[node], out var inView) || !inView)
                continue;

            visible[node] = true;
            var distance = Vector2.DistanceSquared(screen[node], mouse);
            if (distance < nearestDistance)
            {
                nearest = node;
                nearestDistance = distance;
            }
        }

        hovered = nearest;

        var list = ImGui.GetBackgroundDrawList();
        for (var node = 0; node < tree.Count; node++)
        {
            if (!visible[node])
                continue;

            // A line to the nearest bone above that is shown, so the shape stays readable with groups hidden.
            var parent = tree[node].Parent;
            var guard = 0;
            while (parent >= 0 && !visible[parent] && guard++ < 64)
                parent = tree[parent].Parent;
            if (parent >= 0)
                list.AddLine(screen[node], screen[parent], LineColour, 1f);
        }

        // While shift is held for a chain's end, bones that cannot be that end fade back.
        var choosingEnd = Kind == PickKind.Chain && selected.Count > 0 && ImGui.GetIO().KeyShift;
        for (var node = 0; node < tree.Count; node++)
        {
            if (!visible[node])
                continue;

            var order = selected.IndexOf(node);
            var colour = Groups[GroupOf(tree[node].Group)].Colour;
            if (choosingEnd && order < 0 && !tree.IsDescendant(node, selected[0]) && !tree.IsDescendant(selected[0], node))
                colour = (colour & 0x00FFFFFF) | 0x50000000;

            if (order >= 0)
            {
                list.AddCircleFilled(screen[node], 6.5f, Outline);
                list.AddCircleFilled(screen[node], 5.5f, SelectedColour);
                if (Kind is PickKind.Chain or PickKind.Hand)
                {
                    var label = (order + 1).ToString();
                    list.AddText(screen[node] + new Vector2(8f, -8f), Outline, label);
                    list.AddText(screen[node] + new Vector2(7f, -9f), SelectedColour, label);
                }
            }
            else
            {
                list.AddCircleFilled(screen[node], 4.5f, Outline);
                list.AddCircleFilled(screen[node], 3.5f, colour);
            }

            if (node == hovered)
                list.AddCircle(screen[node], 9f, 0xFFFFFFFF, 20, 2f);
        }

        DrawClickWindow();
    }

    /// <summary>
    /// A tiny invisible window that sits on the dot under the mouse. It is what takes the click, so the game only
    /// loses the mouse while it is on a dot, and a dot behind another plugin window cannot be clicked through it.
    /// </summary>
    private void DrawClickWindow()
    {
        const float size = HoverRadius * 2f;
        var at = hovered >= 0 ? screen[hovered] - new Vector2(HoverRadius) : new Vector2(-1000f, -1000f);

        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(new Vector2(size));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(4f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);

        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
                                       | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoFocusOnAppearing
                                       | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        if (ImGui.Begin("##EntwineBonePick", flags))
        {
            var clicked = ImGui.InvisibleButton("##bone", new Vector2(size));
            if (hovered >= 0 && ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.TextUnformatted(Describe(hovered));
                ImGui.TextDisabled(Kind switch
                {
                    PickKind.Socket => "Click to use this bone.",
                    PickKind.Hand => "Click a hand to use its arm.",
                    _ => selected.Count == 0 ? "Click to start the chain here." : "Click: start here instead. Shift-click: end the chain here.",
                });
                ImGui.EndTooltip();
            }

            if (clicked && hovered >= 0)
                Click(hovered, ImGui.GetIO().KeyShift);
        }

        ImGui.End();
        ImGui.PopStyleVar(3);
    }

}
