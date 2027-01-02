using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine;

/// <summary> Draws over the game picture: the probe line and bone axes, and the path the chain is bent along. </summary>
internal sealed class Overlay
{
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
    private const uint MagentaFill = 0x38FF40FF;

    private readonly Plugin plugin;

    /// <summary> Set by the window each frame its diagnostics are on screen, so the lag probe only runs when someone looks. </summary>
    public long DiagnosticsSeenFrame { get; set; } = -100;

    private long lagProbeFrame = -100;

    private readonly List<object> spotParts = new();
    private long spotFrame = -100;

    public Overlay(Plugin plugin) => this.plugin = plugin;

    /// <summary> Called by a window each frame it shows the sliders that move a part's spot. </summary>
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

    /// <param name="filmed"> The screen is filmed: the hearts show, hands and touches go on, and no marks of it are in the picture. </param>
    public void Draw(bool filmed = false)
    {
        if (filmed)
        {
            var under = ImGui.GetBackgroundDrawList();
            plugin.Bursts?.Draw(under);
            under.PushClipRect(Vector2.Zero, Vector2.Zero);
            try
            {
                plugin.Acts.DrawOverlay();
            }
            finally
            {
                under.PopClipRect();
            }

            return;
        }

        var tracker = plugin.Tracker;
        var config = plugin.Configuration;
        var snap = tracker.Snapshot;

        if (config.LogStats || tracker.Frame - DiagnosticsSeenFrame <= 1)
            RunLagProbe(snap);

        plugin.Bursts?.Draw(ImGui.GetBackgroundDrawList());
        plugin.Picker.DrawOverlay();
        plugin.Acts.DrawOverlay();

        if (snap.Frame != tracker.Frame)
            return;

        var list = ImGui.GetBackgroundDrawList();

        if (config.ShowGuides)
            DrawGuides(list, hands: tracker.Frame - DiagnosticsSeenFrame <= 1);

        if (config.Works && spotParts.Count > 0 && tracker.Frame - spotFrame <= 1)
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

    /// <summary> Cyan: the path a chain aims for. </summary>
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

                    var config = plugin.Configuration;
                    for (var k = 0; config.GuidePath && k + 1 < plug.PathWorld.Length; k++)
                        Line(list, plug.PathWorld[k], plug.PathWorld[k + 1], Cyan, 1.5f);

                    for (var i = 0; config.GuidePath && i <= plug.Count && i < plug.ChainWorld.Length; i++)
                    {
                        if (Plugin.GameGui.WorldToScreen(plug.ChainWorld[i], out var point, out _))
                            list.AddCircleFilled(point, i == plug.Count ? 2.5f : 3.5f, Orange);
                    }

                    if (config.GuideOpening)
                    {
                        Line(list, plug.SocketWorld, plug.SocketWorld + plug.InwardWorld * 0.06f, Magenta, 2f);
                        if (!DrawRim(list, plug) && !DrawSpread(list, plug) && Plugin.GameGui.WorldToScreen(plug.SocketWorld, out var socket, out _))
                            list.AddCircle(socket, 6f, Magenta, 16, 2f);
                    }

                    if (config.GuideRoom && plug.Target is { ChannelCount: >= 2 } inside)
                        DrawTube(list, inside);
                }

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

    /// <summary> The edge of the opening a plug is at, as the body's own skin has it this frame: a loop along its two sides, lightly filled. </summary>
    private static bool DrawRim(ImDrawListPtr list, PlugState plug)
    {
        if (plug.Target is not { RimCount: >= 6 } socket)
            return false;

        var count = socket.RimCount;
        Span<Vector2> loop = stackalloc Vector2[count];
        var middle = Vector2.Zero;
        for (var i = 0; i < count; i++)
        {
            if (!Plugin.GameGui.WorldToScreen(socket.RimWorld[i], out loop[i], out _))
                return false;

            middle += loop[i];
        }

        middle /= count;
        for (var i = 0; i < count; i++)
            list.AddTriangleFilled(middle, loop[i], loop[(i + 1) % count], MagentaFill);

        foreach (var point in loop)
            list.PathLineTo(point);
        list.PathStroke(Magenta, ImDrawFlags.Closed, 2f);
        return true;
    }

    /// <summary> How wide the ring of an opening is drawn before anything spreads it, in metres; how much of the spread shows up and down as well; and how many points the ring has. </summary>
    private const float OpeningRest = 0.006f, SpreadUpDown = 0.45f;
    private const int OpeningSteps = 28;

    /// <summary> The opening a plug is in, as far as its two sides are spread just now: a ring in the plane of the opening, wider across than up and down, lightly filled. </summary>
    private static bool DrawSpread(ImDrawListPtr list, PlugState plug)
    {
        if (plug.Target is not { } socket || socket.Enter.SpreadWorld <= 2e-4f)
            return false;

        var inward = plug.InwardWorld;
        var across = socket.Enter.SpreadAcrossWorld;
        across -= inward * Vector3.Dot(across, inward);
        if (inward.LengthSquared() < 1e-8f || across.LengthSquared() < 1e-8f)
            return false;

        across = Vector3.Normalize(across);
        var up = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(inward), across));
        var wide = OpeningRest + socket.Enter.SpreadWorld;
        var high = OpeningRest + SpreadUpDown * socket.Enter.SpreadWorld;
        Span<Vector2> ring = stackalloc Vector2[OpeningSteps];
        for (var i = 0; i < OpeningSteps; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / OpeningSteps);
            if (!Plugin.GameGui.WorldToScreen(plug.SocketWorld + across * (cos * wide) + up * (sin * high), out ring[i], out _))
                return false;
        }

        foreach (var point in ring)
            list.PathLineTo(point);
        list.PathFillConvex(MagentaFill);
        foreach (var point in ring)
            list.PathLineTo(point);
        list.PathStroke(Magenta, ImDrawFlags.Closed, 2f);
        return true;
    }

    /// <summary> Where a part takes hold, for the parts whose spot is being moved. </summary>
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
            $"hookCalls={plugin.RenderHook.Calls} gpose={Plugin.ClientState.IsGPosing} enabled={plugin.Configuration.Works}");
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

    /// <summary> The tube inside a socket's body: its middle line, how far the body reaches from it at each point, and its sides. </summary>
    private static void DrawTube(ImDrawListPtr list, SocketState socket)
    {
        var count = socket.ChannelCount;
        var (lastA, lastB) = (Vector3.Zero, Vector3.Zero);
        for (var i = 0; i < count; i++)
        {
            var at = socket.ChannelWorld[i];
            var along = socket.ChannelWorld[Math.Min(i + 1, count - 1)] - socket.ChannelWorld[Math.Max(i - 1, 0)];
            if (along.LengthSquared() < 1e-10f)
                continue;

            along = Vector3.Normalize(along);
            var a = Vector3.Cross(along, MathF.Abs(along.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
            a = Vector3.Normalize(a) * socket.ChannelWidth[i];
            var b = Vector3.Cross(along, a);
            Line(list, at - a, at + a, Green, 1f);
            Line(list, at - b, at + b, Green, 1f);
            if (i > 0)
            {
                Line(list, socket.ChannelWorld[i - 1], at, Green, 1.5f);
                Line(list, socket.ChannelWorld[i - 1] + lastA, at + a, Green, 1f);
                Line(list, socket.ChannelWorld[i - 1] - lastA, at - a, Green, 1f);
                Line(list, socket.ChannelWorld[i - 1] + lastB, at + b, Green, 1f);
                Line(list, socket.ChannelWorld[i - 1] - lastB, at - b, Green, 1f);
            }

            (lastA, lastB) = (a, b);
        }
    }

    private static void Line(ImDrawListPtr list, Vector3 from, Vector3 to, uint colour, float thickness)
    {
        if (!Plugin.GameGui.WorldToScreen(from, out var a, out _) || !Plugin.GameGui.WorldToScreen(to, out var b, out _))
            return;

        list.AddLine(a, b, colour, thickness);
    }
}
