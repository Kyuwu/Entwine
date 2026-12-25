using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Small hearts and stars that burst from a companion as it comes and are drawn in as it goes, with Entwine's two rings on the ground.
/// Drawn over the game, so nothing of them can be left behind in it. </summary>
internal sealed class Bursts
{
    /// <summary> How long the hearts fly and the rings grow, in milliseconds. </summary>
    public const float HeartsFor = 900f, RingsFor = 600f;

    private const int Most = 12, RingSteps = 32;
    private const uint RingViolet = 0xF65C7C, RingPink = 0x9F56F0;

    private readonly record struct Burst(long At, Vector3 Feet, float High, int Hearts, bool Rings, bool Going);

    private static readonly Tone[] Colours = [Tone.Pink, Tone.PinkBright, Tone.Lilac, Tone.Blue];

    private readonly List<Burst> bursts = new();
    private readonly object gate = new();

    /// <summary> A burst a moment from now. </summary>
    /// <param name="feet"> The ground under it, or the middle of something that floats. </param>
    /// <param name="high"> How far above that the hearts come from, in metres. </param>
    /// <param name="going"> Drawn in instead of thrown out. </param>
    public void Add(Vector3 feet, float high, int hearts, bool rings, bool going, long inMs)
    {
        if (!float.IsFinite(feet.X) || !float.IsFinite(feet.Y) || !float.IsFinite(feet.Z))
            return;

        lock (gate)
        {
            if (bursts.Count >= Most)
                bursts.RemoveAt(0);
            bursts.Add(new Burst(Environment.TickCount64 + inMs, feet, high, hearts, rings, going));
        }
    }

    public void Clear()
    {
        lock (gate)
            bursts.Clear();
    }

    /// <summary> Where heart "i" is after "t" of its way (0 to 1), from where the burst came. </summary>
    internal static Vector3 Path(int i, float t, bool going)
    {
        // A golden angle apart, so they never line up. Going, the way out is gone back, and then they rise.
        var (s, c) = MathF.SinCos(i * 2.39996f);
        var part = going ? 1f - t : t;
        var outward = 0.15f + 0.55f * (1f - MathF.Pow(1f - part, 3f));
        var up = (going ? 0.55f * t * t : 0.45f * t - 0.1f * t * t) + 0.12f * MathF.Sin(i * 1.7f) * part;
        return new Vector3(c * outward, up, s * outward);
    }

    public void Draw(ImDrawListPtr list)
    {
        var now = Environment.TickCount64;
        lock (gate)
        {
            if (bursts.Count == 0)
                return;

            if (Plugin.NoEffectsNow)
            {
                bursts.Clear();
                return;
            }

            bursts.RemoveAll(burst => now - burst.At > HeartsFor);
            foreach (var burst in bursts)
            {
                if (now < burst.At)
                    continue;
                if (burst.Rings)
                    Rings(list, burst, (now - burst.At) / RingsFor);
                Hearts(list, burst, (now - burst.At) / HeartsFor);
            }
        }
    }

    private static void Rings(ImDrawListPtr list, in Burst burst, float t)
    {
        if (t >= 1f)
            return;

        var part = burst.Going ? 1f - t : t;
        var wide = 0.1f + 0.45f * (1f - (1f - part) * (1f - part));
        var alpha = (uint)(200f * (1f - DeformMath.SmoothStep(0.4f, 1f, t))) << 24;
        for (var ring = 0; ring < 2; ring++)
        {
            var middle = burst.Feet + new Vector3(ring == 0 ? -0.12f : 0.12f, 0.02f, 0f);
            var whole = true;
            for (var k = 0; k < RingSteps && whole; k++)
            {
                var (s, c) = MathF.SinCos(MathF.Tau * k / RingSteps);
                whole = Plugin.GameGui.WorldToScreen(middle + new Vector3(s * wide, 0f, c * wide), out var point, out _);
                if (whole)
                    list.PathLineTo(point);
            }

            if (whole)
                list.PathStroke(alpha | (ring == 0 ? RingViolet : RingPink), ImDrawFlags.Closed, 2.5f * Theme.Scale);
            else
                list.PathClear();
        }
    }

    private static void Hearts(ImDrawListPtr list, in Burst burst, float t)
    {
        var from = burst.Feet + new Vector3(0f, burst.High, 0f);
        if (!Plugin.GameGui.WorldToScreen(from, out var middle, out _) || !Plugin.GameGui.WorldToScreen(from + new Vector3(0f, 0.25f, 0f), out var above, out _))
            return;

        // Four times a quarter metre: how many pixels a metre is there.
        var metre = Vector2.Distance(middle, above) * 4f;
        var size = Math.Clamp(0.07f * metre, 8f * Theme.Scale, 34f * Theme.Scale) * MathF.Min(1f, t / 0.15f);
        var alpha = 1f - DeformMath.SmoothStep(0.55f, 1f, t);
        if (size < 1f)
            return;

        using var font = Ui.IconFont();
        var usual = ImGui.GetFontSize();
        for (var i = 0; i < burst.Hearts; i++)
        {
            if (!Plugin.GameGui.WorldToScreen(from + Path(i, t, burst.Going), out var at, out _))
                continue;

            var glyph = (i % 3 == 2 ? FontAwesomeIcon.Star : FontAwesomeIcon.Heart).ToIconString();
            var half = ImGui.CalcTextSize(glyph) * (size / usual) * 0.5f;
            list.AddText(ImGui.GetFont(), size, at - half, Theme.U32(Palette.Entwine[Colours[i % Colours.Length]] with { W = alpha }), glyph);
        }
    }
}
