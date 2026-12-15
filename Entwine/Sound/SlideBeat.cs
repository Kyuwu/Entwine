using System;

namespace Entwine.Sound;

/// <summary> One slide for each way of a stroke: watches how deep the plug is, and says once it is clearly on its way in or out, and how fast. </summary>
internal sealed class SlideBeat
{
    /// <summary> Over how many seconds the depth is smoothed, as for the plaps. </summary>
    public const float Settle = StrokeBeat.Settle;

    /// <summary> How far back from its furthest point, in metres, the plug has to come for the stroke to have turned. </summary>
    public const float Turn = 0.004f;

    /// <summary> How far, in metres, it has to go one way before that way is heard. </summary>
    public const float LeastWay = 0.010f;

    /// <summary> How fast it has to go, in metres a second, to be heard; and how fast for a fast slide. </summary>
    public const float LeastSpeed = 0.03f, FastSpeed = 0.30f;

    /// <summary> How close together two slides may be, in seconds: at a quick pace only some ways are heard. </summary>
    public const float LeastApart = 0.26f;

    private bool started, said;
    private float depth, pivot, far, sincePivot, since;
    private int way;

    /// <summary> Forgets the strokes so far: the plug came out, or the mode ended. </summary>
    public void Reset() => started = false;

    /// <summary> Once a frame with how deep the plug is, in metres. Says +1 for a way in and -1 for a way out, once each, with how fast from 0 to 1; 0 for nothing. </summary>
    public int Step(float raw, float dt, out float fast)
    {
        fast = 0f;
        if (dt <= 0f || !float.IsFinite(raw))
            return 0;

        since += dt;
        if (!started)
        {
            (started, depth, pivot, far, way, said, sincePivot) = (true, raw, raw, raw, 0, false, 0f);
            since = LeastApart;
            return 0;
        }

        depth += (raw - depth) * (1f - MathF.Exp(-dt / Settle));
        sincePivot += dt;

        if (way == 0)
        {
            if (MathF.Abs(depth - pivot) >= Turn)
                (way, far) = (depth > pivot ? 1 : -1, depth);
        }
        else if ((depth - far) * way > 0f)
        {
            far = depth;
        }
        else if ((far - depth) * way >= Turn)
        {
            (pivot, way, far, said, sincePivot) = (far, -way, depth, false, 0f);
        }

        if (way == 0 || said)
            return 0;

        var gone = (depth - pivot) * way;
        if (gone < LeastWay || sincePivot <= 0f)
            return 0;

        var speed = gone / sincePivot;
        said = true;
        if (speed < LeastSpeed || since < LeastApart)
            return 0;

        since = 0f;
        fast = Math.Clamp((speed - LeastSpeed) / (FastSpeed - LeastSpeed), 0f, 1f);
        return way;
    }
}

/// <summary> Going in and coming out all the way, told apart from a flicker at the opening. </summary>
internal sealed class EntryBeat
{
    /// <summary> How long, in seconds, the plug has to have been out before going in is heard, and in before coming out is. </summary>
    public const float OutFirst = 0.35f, InFirst = 0.30f;

    private bool inside;
    private float held = OutFirst;

    public void Reset() => (inside, held) = (false, OutFirst);

    /// <summary> Once a frame with whether the plug is in. Says +1 when it goes in, -1 when it has come out, 0 otherwise. </summary>
    public int Step(bool isIn, float dt)
    {
        if (isIn == inside)
        {
            held += MathF.Max(dt, 0f);
            return 0;
        }

        var heard = held >= (isIn ? OutFirst : InFirst);
        (inside, held) = (isIn, 0f);
        return heard ? (isIn ? 1 : -1) : 0;
    }
}

/// <summary> How wet a scene has become, from 0 (dry) to 1 (soaked): it builds with every stroke and dries slowly once nothing is in. </summary>
internal sealed class Wetness
{
    /// <summary> Where a scene starts, how much a full stroke adds, how much each second in adds, and how much each second out takes. </summary>
    public const float Start = 0.18f, PerStroke = 0.012f, PerSecondIn = 0.0015f, DriesPerSecond = 0.004f;

    /// <summary> How much a climax inside adds at once. </summary>
    public const float PerClimax = 0.35f;

    public float Level { get; private set; } = Start;

    public void Reset() => Level = Start;

    /// <summary> Once a frame: whether something is in, how hard a stroke hit this frame (0 for none), and whether a climax pulsed. </summary>
    public void Step(bool isIn, float hard, bool pulse, float dt)
    {
        dt = MathF.Max(dt, 0f);
        var level = Level + (isIn ? PerSecondIn * dt : -DriesPerSecond * dt);
        if (hard > 0f)
            level += PerStroke * (0.5f + 0.5f * hard);
        if (pulse)
            level += PerClimax;
        Level = Math.Clamp(level, 0f, 1f);
    }
}
