using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine;

/// <summary> Draws over the game picture: the probe line and bone axes, and the path the chain is bent along. </summary>
internal sealed class Overlay
{
    // ImGui packs colours as 0xAABBGGRR.
    private const uint Red = 0xFF3030FF;
    private const uint Green = 0xFF30E030;
    private const uint Blue = 0xFFFF6030;
    private const uint Yellow = 0xFF20E0FF;
    private const uint White = 0xFFFFFFFF;
    private const uint Shadow = 0xC0000000;
    private const uint Cyan = 0xFFFFE040;
    private const uint Orange = 0xFF2090FF;
    private const uint Magenta = 0xFFFF40FF;
    private const uint SpotPink = 0xFFB67EFF;

    private readonly Plugin plugin;

    /// <summary> Set by the window each frame its diagnostics are on screen, so the lag probe only runs when someone looks. </summary>
    public long DiagnosticsSeenFrame { get; set; } = -100;

    // The frame the lag probe last ran in. After a pause it starts afresh instead of measuring across the gap.
    private long lagProbeFrame = -100;

    // The parts whose spot is being moved in a window, and the frame the windows last said so.
    private readonly List<object> spotParts = new();
    private long spotFrame = -100;

    public Overlay(Plugin plugin) => this.plugin = plugin;

    /// <summary>
    /// Called by a window each frame it shows the sliders that move a part's spot. While it does, the spot is
    /// marked on the body, linked or not, so the user can watch it move.
    /// </summary>
    public void ShowSpotOf(object part)
    {
        var frame = plugin.Tracker.Frame;
        if (frame != spotFrame)
        {
            spotParts.Clear();
            spotFrame = frame;
        }

        if (!spotParts.Contains(part))
            spotParts.Add(part);
    }

    public void Draw()
    {
        var tracker = plugin.Tracker;
        var config = plugin.Configuration;
        var snap = tracker.Snapshot;

        if (config.LogStats || tracker.Frame - DiagnosticsSeenFrame <= 1)
            RunLagProbe(snap);

        // The clickable skeleton, while the user is picking bones on a body.
        plugin.Picker.DrawOverlay();
        plugin.Placer.DrawOverlay();
        plugin.Acts.DrawOverlay();

        // Anything from an earlier frame would trail behind the picture; draw nothing instead.
        if (snap.Frame != tracker.Frame)
            return;

        var list = ImGui.GetBackgroundDrawList();

        // The lines of the hands are for finding faults, so only while the diagnostics are on screen: in a hug they
        // would cross both bodies, and they are drawn for every hand that is moved.
        if (config.ShowGuides)
            DrawGuides(list, hands: tracker.Frame - DiagnosticsSeenFrame <= 1);

        if (config.Enabled && spotParts.Count > 0 && tracker.Frame - spotFrame <= 1)
            DrawSpots(list);

        if (!config.ShowOverlay)
            return;

        if (snap.Ok)
            Line(list, snap.A.Position, snap.B.Position, Yellow, 2f);

        if (snap.A.Ok)
            Axes(list, snap.A, "A", config.AxisLength);

        if (snap.B.Ok)
            Axes(list, snap.B, "B", config.AxisLength);
    }

    /// <summary> Cyan: the path a chain aims for. Orange: the chain bones as written. Magenta: the socket and the way in. </summary>
    /// <param name="hands"> Also a line for each hand that is moved, from where the animation has it to where it goes. </param>
    private void DrawGuides(ImDrawListPtr list, bool hands)
    {
        lock (plugin.Deformer.Gate)
        {
            foreach (var member in plugin.Deformer.Scene)
            {
                foreach (var plug in member.Runtime.Plugs)
                {
                    if (!plug.Solved || plug.Weight <= 0f)
                        continue;

                    for (var k = 0; k + 1 < plug.PathWorld.Length; k++)
                        Line(list, plug.PathWorld[k], plug.PathWorld[k + 1], Cyan, 1.5f);

                    for (var i = 0; i <= plug.Count && i < plug.ChainWorld.Length; i++)
                    {
                        if (Plugin.GameGui.WorldToScreen(plug.ChainWorld[i], out var point, out _))
                            list.AddCircleFilled(point, i == plug.Count ? 2.5f : 3.5f, Orange);
                    }

                    Line(list, plug.SocketWorld, plug.SocketWorld + plug.InwardWorld * 0.06f, Magenta, 2f);
                    if (Plugin.GameGui.WorldToScreen(plug.SocketWorld, out var socket, out _))
                        list.AddCircle(socket, 6f, Magenta, 16, 2f);
                }

                // Hands: a line from where the hand would hang to where the two meet.
                foreach (var hand in hands ? member.Runtime.Hands : [])
                {
                    if (!hand.Holding)
                        continue;

                    Line(list, hand.GripWorld, hand.MeetWorld, Cyan, 1.5f);
                    if (Plugin.GameGui.WorldToScreen(hand.MeetWorld, out var meet, out _))
                        list.AddCircle(meet, 5f, Orange, 16, 2f);
                }
            }
        }
    }

    /// <summary>
    /// Where a part takes hold, for the parts whose spot is being moved: the bone's three directions in red, green
    /// and blue (X, Y, Z, as the sliders are marked), and a pink ring on the spot itself.
    /// </summary>
    private void DrawSpots(ImDrawListPtr list)
    {
        lock (plugin.Deformer.Gate)
        {
            foreach (var member in plugin.Deformer.Scene)
            {
                if (!member.Present)
                    continue;

                foreach (var socket in member.Runtime.Sockets)
                {
                    if (socket.Found && spotParts.Contains(socket.Setup))
                        Spot(list, SpotMarker.Of(socket));
                }

                foreach (var hand in member.Runtime.Hands)
                {
                    if (hand.Found && spotParts.Contains(hand.Setup))
                        Spot(list, SpotMarker.Of(hand));
                }

                foreach (var spot in member.Runtime.Spots)
                {
                    if (spot.Found && spotParts.Contains(spot.Setup))
                        Spot(list, SpotMarker.Of(spot));
                }
            }
        }
    }

    private static void Spot(ImDrawListPtr list, in SpotMarker marker)
    {
        Line(list, marker.From, marker.X, Red, 2f);
        Line(list, marker.From, marker.Y, Green, 2f);
        Line(list, marker.From, marker.Z, Blue, 2f);
        Letter(list, marker.X, "X", Red);
        Letter(list, marker.Y, "Y", Green);
        Letter(list, marker.Z, "Z", Blue);

        if (Plugin.GameGui.WorldToScreen(marker.From, out var from, out _))
            list.AddCircleFilled(from, 3f, White);

        Line(list, marker.From, marker.Spot, SpotPink, 2f);
        if (!Plugin.GameGui.WorldToScreen(marker.Spot, out var spot, out _))
            return;

        list.AddCircle(spot, 8f, Shadow, 24, 4f);
        list.AddCircle(spot, 8f, SpotPink, 24, 2f);
        list.AddCircleFilled(spot, 2.5f, SpotPink);
    }

    private static void Letter(ImDrawListPtr list, Vector3 at, string letter, uint colour)
    {
        if (!Plugin.GameGui.WorldToScreen(at, out var screen, out _))
            return;

        list.AddText(screen + new Vector2(4f, -7f), Shadow, letter);
        list.AddText(screen + new Vector2(3f, -8f), colour, letter);
    }

    private void RunLagProbe(in LinkSnapshot snap)
    {
        var tracker = plugin.Tracker;
        if (tracker.Frame - lagProbeFrame > 1)
            tracker.Lag.Reset();
        lagProbeFrame = tracker.Frame;

        var live = tracker.ReadNow();
        if (!tracker.Lag.Update(snap, live, tracker.Frame) || !plugin.Configuration.LogStats)
            return;

        var w = tracker.Lag.Last;
        var distance = snap.Ok ? Vector3.Distance(snap.A.Position, snap.B.Position) : float.NaN;
        Plugin.Log.Information(
            $"stats point={snap.Point} frames={w.Frames} stale={w.StaleFrames} " +
            $"errA={w.ErrorA * 1000f:F3}mm errB={w.ErrorB * 1000f:F3}mm " +
            $"moveA={w.MoveA * 1000f:F3}mm moveB={w.MoveB * 1000f:F3}mm " +
            $"dist={distance:F4}m A={snap.A.Status}(obj {tracker.A.ResolvedIndex}) B={snap.B.Status}(obj {tracker.B.ResolvedIndex}) " +
            $"hookCalls={plugin.RenderHook.Calls} gpose={Plugin.ClientState.IsGPosing} enabled={plugin.Configuration.Enabled}");
    }

    private static void Axes(ImDrawListPtr list, in BoneSample bone, string label, float length)
    {
        Line(list, bone.Position, bone.Position + bone.Axis(BoneAxis.PlusX) * length, Red, 2f);
        Line(list, bone.Position, bone.Position + bone.Axis(BoneAxis.PlusY) * length, Green, 2f);
        Line(list, bone.Position, bone.Position + bone.Axis(BoneAxis.PlusZ) * length, Blue, 2f);

        if (!Plugin.GameGui.WorldToScreen(bone.Position, out var screen, out _))
            return;

        list.AddCircleFilled(screen, 3.5f, White);
        list.AddText(screen + new Vector2(7f, -17f), Shadow, label);
        list.AddText(screen + new Vector2(6f, -18f), White, label);
    }

    private static void Line(ImDrawListPtr list, Vector3 from, Vector3 to, uint colour, float thickness)
    {
        // WorldToScreen returns whether the point is in front of the camera; a point behind it has no usable position.
        if (!Plugin.GameGui.WorldToScreen(from, out var a, out _) || !Plugin.GameGui.WorldToScreen(to, out var b, out _))
            return;

        list.AddLine(a, b, colour, thickness);
    }
}
