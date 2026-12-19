using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Putting a hand somewhere by dragging it: while it is on, the user's own hands show as pink handles over the game,
/// their companions' as purple ones, and the places each may go to show as blue rings. </summary>
internal sealed class HandPlacer
{
    private const float GrabRadius = 14f;
    private const float SnapRadius = 42f;

    private const long StaleAfterMs = 250;

    private const uint HandColour = 0xFFB67EFF;   // pink, as 0xAABBGGRR
    private const uint CompanionColour = 0xFFF59CB8;  // purple
    private const uint RingColour = 0xFFFFC66C;   // blue
    private const uint FaintRing = 0xA0FFC66C;    // the same blue, see-through
    private const uint PinnedColour = 0xFFFFFFFF;
    private const string NoPlaces = "no places";
    private const uint Outline = 0xC0000000;
    private const uint FaintOutline = 0x60000000;

    private readonly Plugin plugin;
    private readonly List<(HandSetup Hand, string Owner, Vector2 At, bool Pinned, Vector3 Shoulder, float Reach)> handles = new();
    private readonly List<(string Owner, string Spot, bool Adult, Vector2 At, Vector3 World)> rings = new();

    private readonly List<Vector2> bare = new();

    private HandSetup? dragging;

    /// <summary> Whose hand is being dragged. </summary>
    private string dragOwner = string.Empty;
    private Vector2 dragFrom;
    private int hoveredHandle = -1;
    private long cardFrame = -100;

    public HandPlacer(Plugin plugin) => this.plugin = plugin;

    public bool Active { get; private set; }

    /// <summary> What happened last, in words, for the card to show. </summary>
    public string Message { get; private set; } = string.Empty;

    /// <summary> Someone here offers the penis, which is for petting and holding with the mouse only. </summary>
    public bool ShaftOffered { get; private set; }

    public void Toggle()
    {
        Active = !Active;
        dragging = null;
        Message = string.Empty;
    }

    /// <summary> Called by the card that holds the way out, every frame it is drawn. </summary>
    public void MarkShown() => cardFrame = ImGui.GetFrameCount();

    /// <summary> Every frame, from the overlay, before the windows. </summary>
    public void DrawOverlay()
    {
        if (!Active)
            return;

        if (ImGui.GetFrameCount() - cardFrame > 1)
        {
            dragging = null;
            return;
        }

        var list = ImGui.GetBackgroundDrawList();
        var mouse = ImGui.GetMousePos();
        Collect(mouse);

        var snapped = -1;
        if (dragging != null)
            snapped = Nearest(rings, mouse, SnapRadius);

        var arm = dragging != null ? handles.FindIndex(h => ReferenceEquals(h.Hand, dragging)) : hoveredHandle;
        for (var i = 0; i < rings.Count; i++)
        {
            var (_, spot, _, at, world) = rings[i];
            if (i == snapped)
            {
                list.AddCircle(at, 12f, Outline, 24, 5f);
                list.AddCircle(at, 12f, RingColour, 24, 3f);
                list.AddCircleFilled(at, 2.5f, RingColour);
                Label(list, at + new Vector2(16f, -9f), spot);
            }
            else if (arm >= 0 && Vector3.Distance(handles[arm].Shoulder, world) <= handles[arm].Reach * 1.02f)
            {
                list.AddCircle(at, 8f, Outline, 24, 4f);
                list.AddCircle(at, 8f, RingColour, 24, 2f);
                list.AddCircleFilled(at, 2.5f, RingColour);
            }
            else
            {
                list.AddCircle(at, 5f, FaintOutline, 16, 2.5f);
                list.AddCircle(at, 5f, FaintRing, 16, 1.5f);
            }
        }

        foreach (var at in bare)
        {
            var size = ImGui.CalcTextSize(NoPlaces);
            var corner = at - new Vector2(size.X * 0.5f, size.Y * 0.5f);
            list.AddText(corner + new Vector2(1f, 1f), FaintOutline, NoPlaces);
            list.AddText(corner, FaintRing, NoPlaces);
        }

        for (var i = 0; i < handles.Count; i++)
        {
            var (_, owner, at, pinned, _, _) = handles[i];
            var hot = i == hoveredHandle || ReferenceEquals(handles[i].Hand, dragging);
            list.AddCircleFilled(at, hot ? 10f : 8f, Outline, 20);
            list.AddCircleFilled(at, hot ? 8.5f : 6.5f, ColourOf(owner), 20);
            if (pinned)
                list.AddCircleFilled(at, 2.5f, PinnedColour, 12);
        }

        var draggedAt = dragging == null ? -1 : handles.FindIndex(h => ReferenceEquals(h.Hand, dragging));
        if (draggedAt >= 0)
        {
            var from = handles[draggedAt].At;
            var to = snapped >= 0 ? rings[snapped].At : mouse;
            list.AddLine(from, to, Outline, 4f);
            list.AddLine(from, to, ColourOf(dragOwner), 2f);
            list.AddCircleFilled(to, 6f, ColourOf(dragOwner), 16);
        }

        DrawCatcher(mouse, snapped);
    }

    /// <summary> A small invisible window under the mouse where there is something to take: on a handle, or anywhere while a hand is being dragged. </summary>
    private void DrawCatcher(Vector2 mouse, int snapped)
    {
        var over = dragging != null || hoveredHandle >= 0;
        var size = GrabRadius * 2f;
        var at = !over ? new Vector2(-1000f, -1000f) : dragging != null ? mouse - new Vector2(GrabRadius) : handles[hoveredHandle].At - new Vector2(GrabRadius);

        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(new Vector2(size));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(4f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
                                       | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoFocusOnAppearing
                                       | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        if (ImGui.Begin("##EntwinePlaceHand", flags))
        {
            ImGui.InvisibleButton("##hand", new Vector2(size));
            if (dragging == null && hoveredHandle >= 0)
            {
                if (ImGui.IsItemActivated())
                {
                    (dragging, dragOwner) = (handles[hoveredHandle].Hand, handles[hoveredHandle].Owner);
                    dragFrom = mouse;
                }
                else if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(handles[hoveredHandle].Pinned
                        ? $"{HandName(handles[hoveredHandle].Owner, handles[hoveredHandle].Hand)}: drag onto another blue ring to move it, or into empty space to lift it."
                        : $"{HandName(handles[hoveredHandle].Owner, handles[hoveredHandle].Hand)}: drag onto a blue ring on someone{(IsMe(handles[hoveredHandle].Owner) ? string.Empty : ", you too")}.");
                }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(3);

        if (dragging != null && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var hand = dragging;
            dragging = null;

            if (Vector2.Distance(dragFrom, mouse) <= 12f)
                return;

            if (snapped >= 0)
                Pin(hand, rings[snapped].Owner, rings[snapped].Spot, rings[snapped].Adult);
            else
                Pin(hand, string.Empty, string.Empty, false);
        }
    }

    private bool IsMe(string owner) => owner == plugin.Deformer.LocalName;

    private uint ColourOf(string owner) => IsMe(owner) ? HandColour : CompanionColour;

    /// <summary> A hand in words: "Right hand" for the user's own, "Lina's right hand" for a companion's. </summary>
    private string HandName(string owner, HandSetup hand) => IsMe(owner) ? hand.Name : $"{ToolsView.FirstName(owner)}'s {hand.Name.ToLowerInvariant()}";

    /// <summary> Where the hands that can be placed are on screen this frame, and the places the one dragged or under the mouse may go to. </summary>
    private void Collect(Vector2 mouse)
    {
        handles.Clear();
        rings.Clear();
        bare.Clear();
        hoveredHandle = -1;
        ShaftOffered = false;
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (!plugin.Configuration.Enabled || deformer.LastStepAt == 0 || Environment.TickCount64 - deformer.LastStepAt > StaleAfterMs)
                return;

            var mine = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            if (mine == null || !mine.Present)
                return;

            foreach (var member in deformer.Scene)
            {
                if (!member.Present || !(ReferenceEquals(member, mine) || member.FromCompanion))
                    continue;

                foreach (var hand in member.Runtime.Hands)
                {
                    if (!hand.Found || !hand.Setup.Enabled || !Plugin.GameGui.WorldToScreen(hand.ShownGripWorld, out var at, out var inView) || !inView)
                        continue;

                    handles.Add((hand.Setup, member.Name, at, hand.Setup.PinTo.Length > 0 && (!hand.Setup.PinAdult || plugin.Configuration.AdultContent), hand.ShoulderWorld, hand.ReachWorld));
                }
            }

            // The rings are those for one character's hands: the one dragged or under the mouse, else the user's own.
            hoveredHandle = dragging == null ? Nearest(handles, mouse, GrabRadius) : -1;
            var who = (dragging != null ? deformer.Find(dragOwner) : hoveredHandle >= 0 ? deformer.Find(handles[hoveredHandle].Owner) : mine) ?? mine;
            foreach (var other in deformer.Scene)
            {
                if (ReferenceEquals(other, who) || !other.Present || !deformer.MayLink(who, other))
                    continue;

                var offers = false;
                foreach (var spot in other.Runtime.Spots)
                {
                    var adultOut = spot.Adult && (!plugin.Configuration.AdultContent || who.Runtime.NoAdult || other.Runtime.NoAdult);
                    ShaftOffered |= spot.IsShaft && spot.Found && !adultOut && (spot.Setup.Pet || spot.Setup.Grab);
                    if (!spot.Setup.Enabled || !spot.Found || adultOut)
                        continue;

                    offers = true;
                    if (!Plugin.GameGui.WorldToScreen(spot.WorldPos, out var at, out var inView) || !inView)
                        continue;

                    rings.Add((other.Name, spot.Setup.Name, spot.Adult, at, spot.WorldPos));
                }

                if (!offers && other.Runtime.Editor is { } editor
                    && Plugin.GameGui.WorldToScreen(editor.RootPosition + Vector3.UnitY * (1.15f * editor.RootScale.Y), out var middle, out var shown) && shown)
                    bare.Add(middle);
            }
        }
    }

    /// <summary> Puts the dragged hand, the user's or a companion's, on a place, or lifts it with empty names. </summary>
    private void Pin(HandSetup target, string owner, string spot, bool adult)
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (dragOwner.Length == 0 || !(IsMe(dragOwner) || plugin.Configuration.IsCompanion(dragOwner)))
                return;

            var setup = plugin.Configuration.SetupFor(dragOwner);
            var hands = setup.Hands ?? [];
            if (!hands.Exists(h => ReferenceEquals(h, target)))
                return;

            if (owner.Length > 0)
            {
                foreach (var other in hands)
                {
                    if (!ReferenceEquals(other, target) && other.PinTo == owner && other.PinSpot == spot)
                    {
                        other.PinTo = other.PinSpot = string.Empty;
                        other.PinAdult = false;
                    }
                }
            }

            target.PinTo = owner;
            target.PinSpot = spot;
            target.PinAdult = owner.Length > 0 && adult;
            plugin.Configuration.Save();
            var hand = HandName(dragOwner, target);
            Message = owner.Length > 0 ? $"{hand} on {(IsMe(owner) ? "your" : $"{owner}'s")} {spot.ToLowerInvariant()}." : $"{hand} lifted.";
            FileLog.Write(owner.Length > 0 ? $"placed {dragOwner} \"{target.Name}\" on {owner} \"{spot}\"" : $"lifted {dragOwner} \"{target.Name}\"");
        }
    }

    private static int Nearest<TItem>(List<TItem> items, Vector2 mouse, float radius) where TItem : struct, System.Runtime.CompilerServices.ITuple
    {
        var best = -1;
        var bestDistance = radius * radius;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            for (var k = 0; k < item.Length; k++)
            {
                if (item[k] is not Vector2 at)
                    continue;

                var distance = Vector2.DistanceSquared(at, mouse);
                if (distance <= bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }
        }

        return best;
    }

    private static void Label(ImDrawListPtr list, Vector2 at, string text)
    {
        list.AddText(at + new Vector2(1f, 1f), Outline, text);
        list.AddText(at, 0xFFFFFFFF, text);
    }
}
