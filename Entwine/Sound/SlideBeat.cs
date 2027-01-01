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

    /// <summary> The way in is not heard just now, and is not counted: else it would stand in the way of the way out right after it. </summary>
    public bool OnlyOut;

    /// <summary> The way that began in this step, as <see cref="Step"/> says it, and how fast it is, 0 to 1: also where it is not heard, as it came too soon after the last one. </summary>
    public (int Way, float Fast) Began { get; private set; }

    /// <summary> Forgets the strokes so far: the plug came out, or the mode ended. </summary>
    public void Reset() => started = false;

    /// <summary> Once a frame with how deep the plug is, in metres. Says +1 for a way in and -1 for a way out, once each, with how fast from 0 to 1; 0 for nothing. </summary>
    public int Step(float raw, float dt, out float fast)
    {
        (fast, Began) = (0f, default);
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
        if (speed >= LeastSpeed)
            Began = (way, Math.Clamp((speed - LeastSpeed) / (FastSpeed - LeastSpeed), 0f, 1f));
        if (speed < LeastSpeed || since < LeastApart || (OnlyOut && way > 0))
            return 0;

        since = 0f;
        fast = Math.Clamp((speed - LeastSpeed) / (FastSpeed - LeastSpeed), 0f, 1f);
        return way;
    }
}

/// <summary> How quickly the strokes follow each other: what makes slow sound slow, and fast sound fast. </summary>
internal sealed class StrokePace
{
    /// <summary> How many strokes a second are as slow as it gets, and as quick. </summary>
    public const float Slow = 0.7f, Quick = 2.6f;

    /// <summary> What it is taken for as long as nothing is known of it, in seconds; and a gap longer than this is a break, no slow stroke. </summary>
    private const float Unknown = 1f, Break = 3f;

    /// <summary> A gap this many times the usual one is a hold or a missed stroke: only two in a row are a slower pace. </summary>
    private const float Held = 1.7f;

    private float since, usual, odd, frame;
    private bool begun, told;
    private readonly (float Gap, float Mark)[] last = new (float, float)[64];
    private int count;

    /// <summary> Most strokes in turn that are looked for, and how far back. </summary>
    private const int MostTurn = 16, Window = 16;

    /// <summary> A long uneven round of an animation is known again by its last few strokes: so many alike, at the most so many strokes back. </summary>
    private const int Alike = 7, Farthest = 40;

    /// <summary> How long after the last one the next lands, in seconds, where that is known: an animation goes round, so the gaps come again, all alike or a few different ones
    /// in turn. 0 where it is not. </summary>
    public float Next { get; private set; }

    /// <summary> And how long after that next one the one after it does, as far as that is known. </summary>
    public float Then { get; private set; }

    /// <summary> Which one the next is like: so many strokes before the last one that landed. </summary>
    public int Like { get; private set; }

    /// <summary> The order they come in is known; else the next one is only taken to be as the last. </summary>
    public bool Sure { get; private set; }

    /// <summary> The fewest in turn that all the last ones are tell the next one; else the last few, where those are alike. </summary>
    private (float Gap, int Like, bool Sure, float Then) Foretold()
    {
        (float Gap, float Mark) Back(int back) => last[(count - 1 - back + last.Length * 2) % last.Length];

        // With few frames a second a gap is only known to about one of them.
        var slack = MathF.Max(0.012f, 1.1f * MathF.Min(frame, 0.07f));
        bool Same(int turn, int seen, bool marks)
        {
            for (var back = 0; back < seen; back++)
            {
                var (one, other) = (Back(back), Back(back + turn));
                if (MathF.Abs(one.Gap - other.Gap) >= 0.1f * other.Gap + slack || (marks && MathF.Abs(one.Mark - other.Mark) >= 0.2f))
                    return false;
            }

            return true;
        }

        for (var turn = 1; turn <= MostTurn && count >= turn + Math.Max(turn, 3); turn++)
        {
            if (Same(turn, Math.Min(count - turn, Window), true))
                return (Back(turn - 1).Gap, turn - 1, true, Back(turn > 1 ? turn - 2 : 0).Gap);
        }

        for (var back = 2; back <= Farthest && count >= back + Alike; back++)
        {
            if (Same(back, Alike, true) && !Same(1, Alike - 1, true))
                return (Back(back - 1).Gap, back - 1, true, Back(back - 2).Gap);
        }

        return count >= 4 && Same(1, 3, false) ? (Back(0).Gap, 0, false, Back(0).Gap) : (0f, 0, false, 0f);
    }

    /// <summary> How long there is from stroke to stroke, in seconds: of the last few, whatever pause there is just now. </summary>
    public float Usual => usual > 0f ? usual : Unknown;

    /// <summary> The same, but longer while the next one does not come. </summary>
    public float Apart => since > Held * Usual ? MathF.Min(since, 10f) : Usual;

    /// <summary> From 0 for slow to 1 for quick: as much from one to two a second as from two to four. </summary>
    public float Pace => Math.Clamp(MathF.Log2(1f / (Apart * Slow)) / MathF.Log2(Quick / Slow), 0f, 1f);

    public void Reset() => (since, usual, odd, begun, told, count, Next, Like, Sure, Then) = (0f, 0f, 0f, false, false, 0, 0f, 0, false, 0f);

    /// <summary> Once a frame: whether a stroke landed in it, and how it was ("mark", any number). Says true once for each stroke: as it lands, or so many seconds "ahead" where the next one is known.
    /// "comes": whether it is on its way in, null where nobody knows. On its way out none is foretold; one that is late stays the same one while it is on its way in. </summary>
    public bool Step(bool landed, float dt, float ahead = 0f, bool? comes = null, float mark = 0f)
    {
        since += MathF.Max(dt, 0f);
        frame += (MathF.Max(dt, 0f) - frame) * 0.1f;
        if (!landed)
        {
            if (Next > 0f && since > Next + 0.1f)
                Next = 0f;
            if (Next <= 0f && comes != true)
                told = false;
            if (told || comes == false || Next <= 0f || since < Next - ahead)
                return false;

            told = true;
            return true;
        }

        var (gap, before) = (MathF.Max(since, 0.1f), told);
        (since, told) = (0f, false);
        if (begun)
            last[count++ % last.Length] = (gap, mark);
        if (count >= 2 * last.Length)
            count -= last.Length;
        (Next, Like, Sure, Then) = Foretold();
        if (!begun || gap > Break)
            (begun, odd) = (true, 0f);
        else if (usual <= 0f)
            usual = gap;
        else if (gap > Held * usual && odd <= 0f)
            odd = gap;
        else
            (usual, odd) = (gap > Held * usual ? 0.5f * (odd + gap) : usual + (gap - usual) * 0.4f, 0f);
        return !before;
    }
}

/// <summary> How one stroke went: how far it had gone out before it, in metres, and how much of that was in again so long before it landed as one is foretold. </summary>
internal readonly record struct StrokeWay(float Out, float Early);

/// <summary> Whether the next stroke is about to land: the plug went out as far as it does for one like it, and is in again as far as that one was so long before it landed. </summary>
internal sealed class WayIn
{
    private readonly (float At, float Depth)[] lately = new (float, float)[64];
    private int count;
    private float at, top, low, lowAt;

    public bool Comes { get; private set; }

    /// <summary> The one that landed last. </summary>
    public StrokeWay Last { get; private set; }

    public void Reset() => (count, at, top, low, lowAt, Comes, Last) = (0, 0f, 0f, 0f, 0f, false, default);

    /// <summary> Once a frame with how deep it is, in metres, whether a stroke landed in it, how long before it lands one is foretold, and how the one went that the next is like. </summary>
    public void Step(float depth, bool landed, float dt, float ahead, StrokeWay like)
    {
        if (!float.IsFinite(depth))
            return;

        at += MathF.Max(dt, 0f);
        if (landed)
        {
            var way = MathF.Max(top, depth) - low;
            var early = depth;
            for (var k = 1; k <= Math.Min(count, lately.Length) && lately[(count - k) % lately.Length] is var was && was.At >= at - ahead; k++)
                early = was.Depth;
            Last = new StrokeWay(way, way > 0.001f && lowAt < at - ahead ? Math.Clamp((early - low) / way, 0f, 1f) : 0f);
            (top, low, lowAt) = (depth, depth, at);
        }

        lately[count++ % lately.Length] = (at, depth);
        top = MathF.Max(top, depth);
        if (depth < low)
            (low, lowAt) = (depth, at);
        Comes = top - low >= 0.3f * like.Out && depth >= low + MathF.Max(0.002f, MathF.Max(0.08f, like.Early - 0.08f) * like.Out);
    }
}

/// <summary> How fast a stroke came in, from where it turned to where it landed: a hard one now and then is hard, however slowly they follow each other. </summary>
internal sealed class PushBeat
{
    /// <summary> How fast a gentle one comes in on average and how fast a hard one, in metres a second. </summary>
    public const float Gentle = 0.10f, Hard = 0.55f;

    private float from = float.MaxValue, took, deepest, within;

    public void Reset() => (from, took, deepest, within) = (float.MaxValue, 0f, float.MinValue, 0f);

    /// <summary> Once a frame with how deep it is, in metres. </summary>
    public void Step(float depth, float dt)
    {
        if (!float.IsFinite(depth))
            return;

        // The time counts from where it leaves the bottom of the way out, not from where it lies still there.
        took += MathF.Max(dt, 0f);
        if (depth < from + 0.004f)
            (from, took, deepest, within) = (MathF.Min(from, depth), 0f, float.MinValue, 0f);

        // Only the way in counts, not how long it then stays there, nor how late it is told.
        if (depth > deepest + 0.001f)
            (deepest, within) = (depth, took);
    }

    /// <summary> A stroke landed: how fast it came in, 0 to 1. The next one begins here. </summary>
    public float Land()
    {
        var speed = within > 0f && from < float.MaxValue ? (deepest - from) / MathF.Max(within, 0.04f) : 0f;
        Reset();
        return Math.Clamp((speed - Gentle) / (Hard - Gentle), 0f, 1f);
    }
}

/// <summary> Going in and coming out all the way, told apart from a flicker at the opening. </summary>
internal sealed class EntryBeat
{
    /// <summary> How long, in seconds, the plug has to have been out before going in is heard, and in before coming out is. </summary>
    public const float OutFirst = 0.35f, InFirst = 0.30f;

    private bool inside;
    private float held = OutFirst;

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

    /// <summary> Once a frame: whether something is in, how hard a stroke hit this frame (0 for none), and whether a climax pulsed. </summary>
    public void Step(bool isIn, float hard, bool pulse, float dt)
    {
        dt = MathF.Max(dt, 0f);
        var level = Level + (isIn ? PerSecondIn * dt : -DriesPerSecond * dt);
        if (hard > 0f)
            level += PerStroke * (0.5f + 0.5f * hard);
        if (pulse && isIn)
            level += PerClimax;
        Level = Math.Clamp(level, 0f, 1f);
    }
}
