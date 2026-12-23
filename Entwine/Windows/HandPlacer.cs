using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Putting a companion's hand somewhere by dragging it: while it is on, the companions' hands show as purple handles over the game,
/// and the places each may go to show as blue rings. The user's own hands are placed by holding with the mouse (ActInput.Keep). </summary>
internal sealed class HandPlacer
{
    private const float GrabRadius = 14f;
    private const float SnapRadius = 42f;

    /// <summary> A press let go this near where it began is a click, not a drag: nothing is placed or lifted. </summary>
    private const float ClickWithin = 12f;

    /// <summary> How soon a dragged hand is where the mouse is on a place, in seconds: it glides, it does not jump. </summary>
    private const float GlideTime = 0.06f;

    private const long StaleAfterMs = 250;

    private const uint CompanionColour = 0xFFF59CB8;  // purple, as 0xAABBGGRR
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

    /// <summary> Where the dragged hand was placed as the drag began: what it goes back to when the drag comes to nothing. </summary>
    private (string To, string Spot, bool Adult, float Across, float Along) dragWas;

    /// <summary> While a hand is dragged: the skin of everybody it may be put on, and the point of it under the mouse this frame, if any. </summary>
    private readonly List<(string Owner, SkinMap Map)> skins = new();
    private readonly List<SkinMap> spare = new();
    private (bool Found, string Owner, string Spot, bool Adult, Vector2 On, Vector2 At) under;
    private int hoveredHandle = -1;
    private long cardFrame = -100;

    public HandPlacer(Plugin plugin) => this.plugin = plugin;

    public bool Active { get; private set; }

    /// <summary> What happened last, in words, for the card to show. </summary>
    public string Message { get; private set; } = string.Empty;

    public void Toggle()
    {
        Active = !Active;
        Drop();
        Message = string.Empty;
    }

    /// <summary> A drag that ends without the button being let go on anything: the hand is placed as it was before. </summary>
    private void Drop()
    {
        if (dragging is { } hand)
        {
            lock (plugin.Deformer.Gate)
                (hand.PinTo, hand.PinSpot, hand.PinAdult, hand.PinAcross, hand.PinAlong) = dragWas;
        }

        dragging = null;
    }

    /// <summary> While a hand is dragged it goes along at once, as a held hand follows the mouse: to the point of the skin under the mouse, else onto the ring the mouse is at, and off what it was on while the mouse is at neither. Kept only once the button is let go. </summary>
    private void GoAlong(int snapped)
    {
        if (dragging is not { } hand)
            return;

        var (owner, spot, adult, on) = under.Found ? (under.Owner, under.Spot, under.Adult, under.On)
            : snapped >= 0 ? (rings[snapped].Owner, rings[snapped].Spot, rings[snapped].Adult, Vector2.Zero) : (string.Empty, string.Empty, false, Vector2.Zero);
        lock (plugin.Deformer.Gate)
        {
            // A place another hand of this body is on stays that hand's until this one is let go there.
            if (owner.Length > 0 && (plugin.Configuration.SetupFor(dragOwner).Hands ?? []).Exists(other => !ReferenceEquals(other, hand) && other.PinTo == owner && other.PinSpot == spot))
                return;

            // On the same place the hand glides after the mouse; to another place it goes at once.
            if (hand.PinTo == owner && hand.PinSpot == spot && owner.Length > 0)
                on = Vector2.Lerp(new Vector2(hand.PinAcross, hand.PinAlong), on, 1f - MathF.Exp(-ImGui.GetIO().DeltaTime / GlideTime));
            (hand.PinTo, hand.PinSpot, hand.PinAdult, hand.PinAcross, hand.PinAlong) = (owner, spot, owner.Length > 0 && adult, on.X, on.Y);
        }
    }

    /// <summary> The point of anybody's skin under the mouse that the dragged hand may be put on and gets to. </summary>
    private void LookUnder(Vector2 mouse)
    {
        under = default;
        var arm = handles.FindIndex(h => ReferenceEquals(h.Hand, dragging));
        var best = float.MaxValue;
        foreach (var (owner, map) in skins)
        {
            if (!ActInput.Under(map, mouse, out var spot, out var on, out var world, out var at, out var score) || score >= best
                || (arm >= 0 && Vector3.Distance(handles[arm].Shoulder, world) > handles[arm].Reach * 1.02f))
                continue;

            (best, under) = (score, (true, owner, spot.Setup.Name, spot.Adult, on, at));
        }
    }

    /// <summary> Called by the card that holds the way out, every frame it is drawn. </summary>
    public void MarkShown() => cardFrame = ImGui.GetFrameCount();

    /// <summary> Every frame, from the overlay, before the windows. </summary>
    public void DrawOverlay()
    {
        if (!Active)
        {
            cardFrame = -100;
            return;
        }

        if (ImGui.GetFrameCount() - cardFrame > 1)
        {
            // Just switched on it waits for its card. A card that is gone, as with the window closed, ends it: while it is on the mouse pets nobody.
            if (cardFrame > 0)
                Toggle();
            return;
        }

        var list = ImGui.GetBackgroundDrawList();
        var mouse = ImGui.GetMousePos();
        Collect(mouse);

        var snapped = -1;
        if (dragging != null)
        {
            snapped = Nearest(rings, mouse, SnapRadius);
            LookUnder(mouse);
            if (under.Found)
                snapped = rings.FindIndex(ring => ring.Owner == under.Owner && ring.Spot == under.Spot);
            if (Vector2.Distance(dragFrom, mouse) > ClickWithin)
                GoAlong(snapped);
        }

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
            list.AddCircleFilled(at, hot ? 8.5f : 6.5f, CompanionColour, 20);
            if (pinned)
                list.AddCircleFilled(at, 2.5f, PinnedColour, 12);
        }

        var draggedAt = dragging == null ? -1 : handles.FindIndex(h => ReferenceEquals(h.Hand, dragging));
        if (draggedAt >= 0)
        {
            var from = handles[draggedAt].At;
            var to = under.Found ? under.At : snapped >= 0 ? rings[snapped].At : mouse;
            list.AddLine(from, to, Outline, 4f);
            list.AddLine(from, to, CompanionColour, 2f);
            list.AddCircleFilled(to, 6f, CompanionColour, 16);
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
                    dragWas = (dragging.PinTo, dragging.PinSpot, dragging.PinAdult, dragging.PinAcross, dragging.PinAlong);
                }
                else if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(handles[hoveredHandle].Pinned
                        ? $"{HandName(handles[hoveredHandle].Owner, handles[hoveredHandle].Hand)}: drag onto another blue ring to move it, or into empty space to lift it."
                        : $"{HandName(handles[hoveredHandle].Owner, handles[hoveredHandle].Hand)}: drag onto a blue ring on someone, you too.");
                }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(3);

        if (dragging != null && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var hand = dragging;
            if (Vector2.Distance(dragFrom, mouse) <= ClickWithin)
            {
                Drop();
                return;
            }

            dragging = null;

            if (under.Found)
                Pin(hand, under.Owner, under.Spot, under.Adult, new Vector2(hand.PinAcross, hand.PinAlong));
            else if (snapped >= 0)
                Pin(hand, rings[snapped].Owner, rings[snapped].Spot, rings[snapped].Adult, Vector2.Zero);
            else
                Pin(hand, string.Empty, string.Empty, false, Vector2.Zero);
        }
    }

    private bool IsMe(string owner) => owner == plugin.Deformer.LocalName;

    /// <summary> A companion's hand in words: "Lina's right hand". </summary>
    private static string HandName(string owner, HandSetup hand) => $"{ToolsView.FirstName(owner)}'s {hand.Name.ToLowerInvariant()}";

    /// <summary> Where the hands that can be placed are on screen this frame, and the places the one dragged or under the mouse may go to. </summary>
    private void Collect(Vector2 mouse)
    {
        handles.Clear();
        rings.Clear();
        bare.Clear();
        foreach (var (_, map) in skins)
            spare.Add(map);
        skins.Clear();
        hoveredHandle = -1;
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
                if (!member.Present || !member.FromCompanion)
                    continue;

                foreach (var hand in member.Runtime.Hands)
                {
                    if (!hand.Found || !hand.Setup.Enabled || !Plugin.GameGui.WorldToScreen(hand.ShownGripWorld, out var at, out var inView) || !inView)
                        continue;

                    handles.Add((hand.Setup, member.Name, at, hand.Setup.PinTo.Length > 0 && (!hand.Setup.PinAdult || plugin.Configuration.AdultContent), hand.ShoulderWorld, hand.ReachWorld));
                }
            }

            // The rings are those for one companion's hands: the one dragged or under the mouse, else the first one's.
            hoveredHandle = dragging == null ? Nearest(handles, mouse, GrabRadius) : -1;
            var who = dragging != null ? deformer.Find(dragOwner) : hoveredHandle >= 0 ? deformer.Find(handles[hoveredHandle].Owner) : handles.Count > 0 ? deformer.Find(handles[0].Owner) : null;
            if (who == null)
                return;

            foreach (var other in deformer.Scene)
            {
                if (ReferenceEquals(other, who) || !other.Present || !deformer.MayLink(who, other))
                    continue;

                if (dragging != null)
                {
                    SkinMap map;
                    if (spare.Count > 0)
                    {
                        map = spare[^1];
                        spare.RemoveAt(spare.Count - 1);
                    }
                    else
                    {
                        map = new SkinMap();
                    }

                    deformer.BuildRestSkin(who, other, map);
                    skins.Add((other.Name, map));
                }

                var offers = false;
                foreach (var spot in other.Runtime.Spots)
                {
                    var adultOut = spot.Adult && (!plugin.Configuration.AdultContent || who.Runtime.NoAdult || other.Runtime.NoAdult);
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

    /// <summary> Puts a companion's dragged hand on a place, or lifts it with empty names. </summary>
    private void Pin(HandSetup target, string owner, string spot, bool adult, Vector2 on)
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (dragOwner.Length == 0 || !plugin.Configuration.IsCompanion(dragOwner))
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
            (target.PinAcross, target.PinAlong) = owner.Length > 0 ? (on.X, on.Y) : (0f, 0f);
            plugin.Configuration.Save();
            var hand = HandName(dragOwner, target);
            Message = owner.Length > 0 ? $"{hand} on {(IsMe(owner) ? "your" : $"{owner}'s")} {spot.ToLowerInvariant()}." : $"{hand} lifted.";
            FileLog.Write(owner.Length > 0 ? $"placed {dragOwner} \"{target.Name}\" on {owner} \"{spot}\"" : $"lifted {dragOwner} \"{target.Name}\"");
        }
    }

    /// <summary> The handle nearest the mouse within this many pixels; -1 for none. </summary>
    private static int Nearest(List<(HandSetup Hand, string Owner, Vector2 At, bool Pinned, Vector3 Shoulder, float Reach)> items, Vector2 mouse, float radius)
        => Nearest(items, static item => item.At, mouse, radius);

    /// <summary> The ring nearest the mouse, the same way. </summary>
    private static int Nearest(List<(string Owner, string Spot, bool Adult, Vector2 At, Vector3 World)> items, Vector2 mouse, float radius)
        => Nearest(items, static item => item.At, mouse, radius);

    private static int Nearest<TItem>(List<TItem> items, Func<TItem, Vector2> at, Vector2 mouse, float radius)
    {
        var (best, least) = (-1, radius * radius);
        for (var i = 0; i < items.Count; i++)
        {
            var distance = Vector2.DistanceSquared(at(items[i]), mouse);
            if (distance <= least)
                (best, least) = (i, distance);
        }

        return best;
    }

    private static void Label(ImDrawListPtr list, Vector2 at, string text)
    {
        list.AddText(at + new Vector2(1f, 1f), Outline, text);
        list.AddText(at, 0xFFFFFFFF, text);
    }
}
