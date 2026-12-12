using System;

namespace Entwine.Sound;

/// <summary>
/// One plap a stroke: watches how deep the plug is, frame by frame, and tells when a stroke reaches its deepest point,
/// where the bodies meet, after coming in over enough of a way and fast enough. However short the stroke and wherever
/// in the socket it turns, so the plaps go with the bodies, at the pace whatever it is. Held still, or barely moving,
/// it tells nothing. No game types.
/// </summary>
internal sealed class StrokeBeat
{
    /// <summary> Over how many seconds the depth is smoothed, so the bones' own small shakes are no strokes. </summary>
    public const float Settle = 0.025f;

    /// <summary> How far, in metres, a stroke has to come in since the last plap for a new one. </summary>
    public const float LeastWay = 0.006f;

    /// <summary> How fast, in metres a second, a stroke has to come in at its fastest to be heard; and how fast for a full one. </summary>
    public const float LeastSpeed = 0.03f, FullSpeed = 0.35f;

    /// <summary> How close together two plaps may be, in seconds. </summary>
    public const float LeastApart = 0.12f;

    private bool started;
    private float depth, last, speed, lowest, fastest, since;

    /// <summary> Forgets the strokes so far: the plug came out, or the mode ended. </summary>
    public void Reset() => started = false;

    /// <summary> Once a frame with how deep the plug is, in metres. Returns how hard the stroke that just reached its deepest point was, 0 to 1; 0 when none did. </summary>
    public float Step(float raw, float dt)
    {
        if (dt <= 0f || !float.IsFinite(raw))
            return 0f;

        since += dt;
        if (!started)
        {
            (started, depth, last, lowest, speed, fastest) = (true, raw, raw, raw, 0f, 0f);
            return 0f;
        }

        depth += (raw - depth) * (1f - MathF.Exp(-dt / Settle));
        var was = speed;
        speed = (depth - last) / dt;
        last = depth;

        // A new way in begins: its speed is measured afresh.
        if (was <= 0f && speed > 0f)
            fastest = 0f;
        if (speed > 0f)
            fastest = MathF.Max(fastest, speed);

        var hard = 0f;
        if (was > 0f && speed <= 0f && depth - lowest >= LeastWay && fastest >= LeastSpeed && since >= LeastApart)
        {
            // As deep as this stroke goes: the bodies meet.
            hard = Smooth((fastest - LeastSpeed) / (FullSpeed - LeastSpeed));
            (lowest, since) = (depth, 0f);
        }

        lowest = MathF.Min(lowest, depth);
        return hard;
    }

    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return 0.15f + 0.85f * x * x * (3f - 2f * x);
    }
}
