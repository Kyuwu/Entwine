using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// Putting a hand somewhere by dragging it: while it is on, the user's own hands show as pink handles over the game
/// and the places other characters allow show as blue rings. A handle dragged onto a ring puts the hand there, where
/// it stays whenever the two are near enough; dragged off into nothing, the hand is lifted again. Clicks anywhere
/// else still go to the game, so the camera keeps working.
/// </summary>
internal sealed class HandPlacer
{
    private const float GrabRadius = 14f;
    private const float SnapRadius = 42f;

    // Positions older than this are from before Entwine stopped moving the bodies: not shown.
    private const long StaleAfterMs = 250;

    private const uint HandColour = 0xFFB67EFF;   // pink, as 0xAABBGGRR
    private const uint RingColour = 0xFFFFC66C;   // blue
    private const uint PinnedColour = 0xFFFFFFFF;
    private const uint Outline = 0xC0000000;

    private readonly Plugin plugin;
    private readonly List<(HandSetup Hand, Vector2 At, bool Pinned)> handles = new();
    private readonly List<(string Owner, string Spot, bool Adult, Vector2 At)> rings = new();

    private HandSetup? dragging;
    private Vector2 dragFrom;
    private int hoveredHandle = -1;
    private long cardFrame = -100;

    public HandPlacer(Plugin plugin) => this.plugin = plugin;

    public bool Active { get; private set; }

    /// <summary> What happened last, in words, for the card to show. </summary>
    public string Message { get; private set; } = string.Empty;

    public void Toggle()
    {
        Active = !Active;
        dragging = null;
        Message = string.Empty;
    }

    /// <summary> Called by the card that holds the way out, every frame it is drawn. Only then do the handles take clicks. </summary>
    public void MarkShown() => cardFrame = ImGui.GetFrameCount();

    /// <summary> Every frame, from the overlay, before the windows. </summary>
    public void DrawOverlay()
    {
        if (!Active)
            return;

        // Without the card on screen, the handles would take clicks with nothing to say why, or how to stop.
        if (ImGui.GetFrameCount() - cardFrame > 1)
        {
            dragging = null;
            return;
        }

        Collect();
        var list = ImGui.GetBackgroundDrawList();
        var mouse = ImGui.GetMousePos();

        var snapped = -1;
        if (dragging != null)
            snapped = Nearest(rings, mouse, SnapRadius);

        for (var i = 0; i < rings.Count; i++)
        {
            var (_, spot, _, at) = rings[i];
            var hot = i == snapped;
            list.AddCircle(at, hot ? 12f : 8f, Outline, 24, hot ? 5f : 4f);
            list.AddCircle(at, hot ? 12f : 8f, RingColour, 24, hot ? 3f : 2f);
            list.AddCircleFilled(at, 2.5f, RingColour);
            if (hot)
                Label(list, at + new Vector2(16f, -9f), spot);
        }

        hoveredHandle = dragging == null ? Nearest(handles, mouse, GrabRadius) : -1;
        for (var i = 0; i < handles.Count; i++)
        {
            var (_, at, pinned) = handles[i];
            var hot = i == hoveredHandle || ReferenceEquals(handles[i].Hand, dragging);
            list.AddCircleFilled(at, hot ? 10f : 8f, Outline, 20);
            list.AddCircleFilled(at, hot ? 8.5f : 6.5f, HandColour, 20);
            if (pinned)
                list.AddCircleFilled(at, 2.5f, PinnedColour, 12);
        }

        // The hand being dragged may have gone out of view, or been switched off, since: then no line.
        var draggedAt = dragging == null ? -1 : handles.FindIndex(h => ReferenceEquals(h.Hand, dragging));
        if (draggedAt >= 0)
        {
            var from = handles[draggedAt].At;
            var to = snapped >= 0 ? rings[snapped].At : mouse;
            list.AddLine(from, to, Outline, 4f);
            list.AddLine(from, to, HandColour, 2f);
            list.AddCircleFilled(to, 6f, HandColour, 16);
        }

        DrawCatcher(mouse, snapped);
    }

    /// <summary>
    /// A small invisible window under the mouse where there is something to take: on a handle, or anywhere while a
    /// hand is being dragged. It is what keeps the game from turning the camera while the user drags.
    /// </summary>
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
                    dragging = handles[hoveredHandle].Hand;
                    dragFrom = mouse;
                }
                else if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(handles[hoveredHandle].Pinned
                        ? $"{handles[hoveredHandle].Hand.Name}: drag it onto another blue ring to move it, or off into nothing to lift it."
                        : $"{handles[hoveredHandle].Hand.Name}: drag it onto a blue ring on someone.");
                }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(3);

        if (dragging != null && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var hand = dragging;
            dragging = null;

            // A click is not a drag: it changes nothing.
            if (Vector2.Distance(dragFrom, mouse) <= 12f)
                return;

            if (snapped >= 0)
                Pin(hand, rings[snapped].Owner, rings[snapped].Spot, rings[snapped].Adult);
            else
                Pin(hand, string.Empty, string.Empty, false);
        }
    }

    /// <summary> Where the user's hands and the places others allow are on screen this frame. </summary>
    private void Collect()
    {
        handles.Clear();
        rings.Clear();
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            // Only while the engine moves the bodies: otherwise handles and rings would sit where everyone stood
            // when it stopped.
            if (!plugin.Configuration.Enabled || deformer.LastStepAt == 0 || Environment.TickCount64 - deformer.LastStepAt > StaleAfterMs)
                return;

            var mine = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            if (mine == null || !mine.Present)
                return;

            foreach (var hand in mine.Runtime.Hands)
            {
                if (!hand.Found || !hand.Setup.Enabled || !Plugin.GameGui.WorldToScreen(hand.ShownGripWorld, out var at, out var inView) || !inView)
                    continue;

                // A hand put on an adult place shows as free while adult content is off; the place is kept.
                handles.Add((hand.Setup, at, hand.Setup.PinTo.Length > 0 && (!hand.Setup.PinAdult || plugin.Configuration.AdultContent)));
            }

            foreach (var other in deformer.Scene)
            {
                if (ReferenceEquals(other, mine) || !other.Present)
                    continue;

                foreach (var spot in other.Runtime.Spots)
                {
                    if (!spot.Setup.Enabled || !spot.Found || (spot.Adult && !plugin.Configuration.AdultContent))
                        continue;
                    if (!Plugin.GameGui.WorldToScreen(spot.WorldPos, out var at, out var inView) || !inView)
                        continue;

                    rings.Add((other.Name, spot.Setup.Name, spot.Adult, at));
                }
            }
        }
    }

    /// <summary>
    /// Puts one of the user's hands on a place, or lifts it with empty names. A place takes one of the user's hands
    /// at most: another hand that was on it is lifted.
    /// </summary>
    private void Pin(HandSetup target, string owner, string spot, bool adult)
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (deformer.LocalName.Length == 0)
                return;

            // The setup may have been replaced since the drag began, by Paste code or Defaults: then nothing.
            var setup = plugin.Configuration.SetupFor(deformer.LocalName);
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
            Message = owner.Length > 0 ? $"{target.Name} on {owner}'s {spot.ToLowerInvariant()}." : $"{target.Name} lifted.";
            FileLog.Write(owner.Length > 0 ? $"placed \"{target.Name}\" on {owner} \"{spot}\"" : $"lifted \"{target.Name}\"");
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
