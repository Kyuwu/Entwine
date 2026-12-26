using System;

namespace Entwine.Sound;

/// <summary> One plap a stroke: watches how deep the plug is, frame by frame. </summary>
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

    /// <summary> How long ago the last plap was, in seconds: of the steps it was given, and of the time it was told has gone by without one. </summary>
    public float Since => since;

    /// <summary> Forgets the strokes so far: the plug came out, or the mode ended. <paramref name="dt"/>: the time that goes by meanwhile, in seconds, for whoever reads
    /// <see cref="Since"/> as time on the clock. </summary>
    public void Reset(float dt = 0f)
    {
        started = false;
        if (dt > 0f && float.IsFinite(dt))
            since += dt;
    }

    /// <summary> Once a frame with how deep the plug is, in metres. </summary>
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

        if (was <= 0f && speed > 0f)
            fastest = 0f;
        if (speed > 0f)
            fastest = MathF.Max(fastest, speed);

        var hard = 0f;
        if (was > 0f && speed <= 0f && depth - lowest >= LeastWay && fastest >= LeastSpeed && since >= LeastApart)
        {
            hard = Smooth((fastest - LeastSpeed) / (FullSpeed - LeastSpeed));
            (lowest, since) = (depth, 0f);
        }

        lowest = MathF.Min(lowest, depth);
        return hard;
    }

    /// <summary> The stroke turns here, whatever the depth does after: its way in was ended by something other than the plug going back, as where an animation's last thrust is
    /// held at its deepest and the hips press on into the climax. How hard it landed as <see cref="Step"/> tells it, 0 for none; to be asked after that, in the same frame.
    /// What comes in after it is a stroke of its own. </summary>
    public float Turn()
    {
        if (!started)
            return 0f;

        var hard = depth - lowest >= LeastWay && fastest >= LeastSpeed && since >= LeastApart ? Smooth((fastest - LeastSpeed) / (FullSpeed - LeastSpeed)) : 0f;
        if (hard > 0f)
            since = 0f;
        (lowest, fastest, speed) = (depth, 0f, 0f);
        return hard;
    }

    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return 0.15f + 0.85f * x * x * (3f - 2f * x);
    }
}
