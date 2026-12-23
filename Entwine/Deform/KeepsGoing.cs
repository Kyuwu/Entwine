using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> A held hand that goes on by itself: it learns how fast and how far it was moved to and fro, and when the asking stands still it strokes on
/// round that spot in the same rhythm. Asked to move again, the hand is back where it is asked at once. Pure arithmetic: no game, no window. </summary>
internal struct HoldRhythm
{
    /// <summary> The asking stands still once it stays within this many metres for this many seconds. </summary>
    public const float StillWithin = 0.004f, StillFor = 0.4f;

    /// <summary> How long the hand takes to go over to its own strokes, and to come back to where it is asked, in seconds. </summary>
    public const float TakesOver = 0.45f, GivesBack = 0.12f;

    /// <summary> Going back by this many metres is a turn; and what was shown longer ago than this many seconds says nothing any more. </summary>
    public const float TurnAfter = 0.006f, ShownFor = 4f;

    /// <summary> The quickest and the slowest stroke up and down it takes over, in seconds, and the shortest, in metres. </summary>
    public const float PeriodLeast = 0.45f, PeriodMost = 2.4f, LengthLeast = 0.015f;

    /// <summary> The rhythm of one that was never shown any, in a round alone: a stroke's time in seconds and its length in metres. </summary>
    public const float UsualPeriod = 1.15f, UsualLength = 0.07f;

    /// <summary> How it tells a pair that it goes on: the first of a hold's three numbers; the other two are the stroke's time and length, scaled to fit. </summary>
    private const float SaidGoing = 0.1f, SaidPeriod = 1f / 20f, SaidLength = 0.5f;

    /// <summary> How much its tempo and its length drift while it goes on, as a share. </summary>
    private const float Drift = 0.08f;

    /// <summary> What it was shown: how long one stroke up and down took, in seconds, and how long it was, in metres. Zero: nothing. </summary>
    public float Period, Length;

    /// <summary> True while the asking stands still and it goes on by itself; and how far it has gone over to that, 0 to 1. </summary>
    public bool Going;
    public float Weight;

    /// <summary> Where its own stroke is, in metres from the spot it goes round, how fast that moves, and how much of its grip's slack the hand lets go, 0 to 1. </summary>
    public float Offset, Speed, Loose;

    private bool set;

    /// <summary> Its rhythm is the usual one of a round alone, shown by nobody. </summary>
    private bool byUsual;
    private float anchor, stillFor, clock, phase, way, half;
    private int direction;
    private float turnPlace, turnAt, extreme, extremeAt;
    private Vector3 times, lengths, stamps;
    private int shown;

    /// <summary> On the screen of the one who holds: where the hand is asked to be along the shaft now, in metres. <paramref name="usual"/>: one that was shown no rhythm goes on in the usual one. </summary>
    public void Show(float asked, float dt, bool on, bool usual = false)
    {
        if (!(dt > 0f) || !float.IsFinite(asked))
            return;

        clock += dt;
        if (!set)
        {
            (set, anchor, extreme, turnPlace, way) = (true, asked, asked, asked, 1f);
            (extremeAt, turnAt, stillFor) = (clock, clock, 0f);
            return;
        }

        if (MathF.Abs(asked - anchor) > StillWithin)
            (anchor, stillFor) = (asked, 0f);
        else
            stillFor += dt;

        if (direction == 0)
        {
            if (MathF.Abs(asked - extreme) > TurnAfter)
                (direction, turnPlace, turnAt, extreme, extremeAt) = (MathF.Sign(asked - extreme), extreme, extremeAt, asked, clock);
            else if (MathF.Abs(asked - extreme) <= StillWithin)
                extremeAt = clock; // Not moved yet: the first way is timed from when it leaves, not from the press.
        }
        else if ((asked - extreme) * direction > 0f)
        {
            (extreme, extremeAt) = (asked, clock);
        }
        else if ((extreme - asked) * direction > TurnAfter)
        {
            var (length, time) = (MathF.Abs(extreme - turnPlace), extremeAt - turnAt);
            if (length >= LengthLeast * 0.6f && time is > 0.1f and < PeriodMost)
            {
                var slot = shown++ % 3;
                (times[slot], lengths[slot], stamps[slot]) = (time, length, extremeAt);
            }

            (turnPlace, turnAt, direction, extreme, extremeAt) = (extreme, extremeAt, -direction, asked, clock);
        }

        // A hand that was only put somewhere, or slid there once, holds still: it goes on once it was moved to and fro.
        var still = on && stillFor >= StillFor;
        if (still && direction != 0)
            Rest(asked);
        if (still && !Going)
            Learn();
        if (still && usual && !(Period > 0f))
            (Period, Length, byUsual) = (UsualPeriod, UsualLength, true);
        Going = still && Period > 0f && (usual || !byUsual);
        if (direction != 0 && !Going)
            way = direction;
    }

    /// <summary> The hand came to rest: the way it was on ends here and is written down when it is a real way, and the next one is timed from when the hand leaves.
    /// A slip back of a few millimetres after a slide is no way: it has to be most of what the ways before it were. </summary>
    private void Rest(float asked)
    {
        var (count, length) = (0, 0f);
        for (var i = 0; i < Math.Min(shown, 3); i++)
        {
            if (stamps[i] >= clock - ShownFor)
                (count, length) = (count + 1, length + lengths[i]);
        }

        var (going, took) = (MathF.Abs(extreme - turnPlace), extremeAt - turnAt);
        if (going >= MathF.Max(LengthLeast * 0.6f, count > 0 ? 0.6f * length / count : 0f) && took is > 0.1f and < PeriodMost)
        {
            var slot = shown++ % 3;
            (times[slot], lengths[slot], stamps[slot]) = (took, going, extremeAt);
        }

        (direction, extreme, turnPlace, extremeAt, turnAt) = (0, asked, asked, clock, clock);
    }

    /// <summary> What the last few moves showed, taken as its rhythm; with fewer than two it keeps the rhythm it had, or none.
    /// Of three it takes the middle one, so one slide into place among them does not slow it. </summary>
    private void Learn()
    {
        var (count, time, length) = (0, Vector3.Zero, Vector3.Zero);
        for (var i = 0; i < Math.Min(shown, 3); i++)
        {
            if (stamps[i] < clock - ShownFor)
                continue;

            (time[count], length[count]) = (times[i], lengths[i]);
            count++;
        }

        static float Middle(Vector3 of, int count)
            => count == 3 ? of.X + of.Y + of.Z - MathF.Min(of.X, MathF.Min(of.Y, of.Z)) - MathF.Max(of.X, MathF.Max(of.Y, of.Z)) : (of.X + of.Y) * 0.5f;

        if (count >= 2)
            (Period, Length, byUsual) = (Math.Clamp(2f * Middle(time, count), PeriodLeast, PeriodMost), MathF.Max(Middle(length, count), LengthLeast), false);
    }

    /// <summary> What a pair's screen is told: whether it goes on, and in which rhythm. Older versions do nothing with a shaft hold's three numbers. </summary>
    public readonly Vector3 Said() => Going ? new Vector3(SaidGoing, Period * SaidPeriod, Length * SaidLength) : Vector3.Zero;

    /// <summary> On a pair's screen: what was said. Anything else (an older version sends the mouse's pull here) means it does not go on. </summary>
    public void Hear(Vector3 said)
    {
        var (period, length) = (said.Y / SaidPeriod, said.Z / SaidLength);
        Going = float.IsFinite(said.X + said.Y + said.Z) && MathF.Abs(said.X - SaidGoing) < 0.002f
            && period is >= PeriodLeast * 0.9f and <= PeriodMost * 1.1f && length is >= LengthLeast * 0.5f and <= 0.4f;
        if (Going)
            (Period, Length, way) = (Math.Clamp(period, PeriodLeast, PeriodMost), length, 1f);
    }

    /// <summary> Goes on for a moment, in the rhythm it has, or so many times as fast (<paramref name="tempo"/>): never quicker than a hand goes, and slowly there is no end to it. </summary>
    public void Step(float dt, float tempo = 1f)
    {
        if (!(dt > 0f) || !float.IsFinite(dt))
            return;

        dt = MathF.Min(dt, 0.25f);
        if (!set)
            clock += dt;
        Weight = Math.Clamp(Weight + (Going ? dt / TakesOver : -dt / GivesBack), 0f, 1f);
        var was = Offset;
        if (Weight <= 0f)
        {
            (phase, Offset, half) = (0f, 0f, 0f);
        }
        else
        {
            var period = Period * (1f + Drift * MathF.Sin(clock * 0.37f));
            var length = Length * (1f + Drift * MathF.Sin(clock * 0.23f + 1f));
            if (Going)
                phase += MathF.Tau * dt / (tempo > 1f ? MathF.Max(period / tempo, MathF.Min(PeriodLeast, period)) : MathF.Max(period, 0.2f) / MathF.Max(tempo, 0.02f));
            half = 0.5f * length * DeformMath.SmoothStep(0f, 1f, Weight);
            Offset = (way < 0f ? -1f : 1f) * half * MathF.Sin(phase);
        }

        Speed = (Offset - was) / dt;
        var loose = Weight > 0f && Speed < -0.01f ? 1f : 0f;
        Loose += (loose * Weight - Loose) * (1f - MathF.Exp(-dt / 0.08f));
    }

    /// <summary> Where the hand should be: where it is asked, or going to and fro round that, kept within the stretch it may be on. </summary>
    public readonly float Around(float asked, float low, float high)
    {
        if (Weight <= 0f || high <= low)
            return asked;

        var room = MathF.Min(half, 0.5f * (high - low));
        var scale = half > 1e-6f ? room / half : 0f;
        // The two ends can round past each other where the stroke is as long as the stretch: then it goes round the middle.
        var (least, most) = (low + room, high - room);
        if (least > most)
            least = most = 0.5f * (low + high);
        return MathF.Min(MathF.Max(asked, least), most) + Offset * scale;
    }
}
