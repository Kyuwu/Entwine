using System;
using System.Buffers.Binary;
using System.Numerics;
using Entwine.Intimate;

namespace Entwine.Deform;

/// <summary> Where Adjust or Line up draws the body of the one who says this, for their pairs near who are not in it. With <paramref name="Moves"/> they are the one who moves, and
/// <paramref name="Offset"/> is where they are drawn against where the other one is drawn, in that one's frame (<see cref="LineUpState.Rows"/>). Without it they are the one who stays, and it is where
/// they are drawn against where the game has them, in their own frame (<see cref="LineUpState.Still"/>). It says nothing of where anybody else is drawn. </summary>
internal readonly record struct SpotSaid(bool On, bool Moves, LineUpOffset Offset);

/// <summary> Reads and writes that record (kind 25). Bytes 0 to 3 stay 0, so plugins from before skip it; it is never the line-up with whoever reads it (that is kind 17). </summary>
internal static class SpotWire
{
    public const byte Kind = 25, Version = 1;
    public const int Bytes = 30;

    private const byte OnFlag = 1, MovesFlag = 2;

    /// <param name="with"> Who the line-up is with, named as a hand on a third one is. </param>
    public static void Write(Span<byte> record, in SpotSaid said, uint with)
    {
        record[..Bytes].Clear();
        (record[4], record[5], record[6]) = (Kind, Version, (byte)((said.On ? OnFlag : 0) | (said.Moves ? MovesFlag : 0)));
        var offset = said.Offset.Clamped().Quantized();
        BinaryPrimitives.WriteInt16LittleEndian(record[8..], Short(offset.Forward, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[10..], Short(offset.Right, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[12..], Short(offset.Up, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[14..], Short(offset.Turn, LineUpOffset.PerDegree));
        BinaryPrimitives.WriteUInt32LittleEndian(record[16..], with);
    }

    /// <summary> False for any other record, one of a later version, and one with a number in it that no Entwine writes. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out SpotSaid said, out uint with)
    {
        (said, with) = (default, 0);
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0 || record[4] != Kind || record[5] != Version || record[6] > (OnFlag | MovesFlag))
            return false;

        int forward = BinaryPrimitives.ReadInt16LittleEndian(record[8..]);
        int right = BinaryPrimitives.ReadInt16LittleEndian(record[10..]);
        int up = BinaryPrimitives.ReadInt16LittleEndian(record[12..]);
        int turn = BinaryPrimitives.ReadInt16LittleEndian(record[14..]);
        var reach = (int)(LineUpOffset.MaxReach * LineUpOffset.PerMetre);
        if (Math.Abs(forward) > reach || Math.Abs(right) > reach || Math.Abs(up) > reach || turn is <= -18000 or > 18000)
            return false;

        said = new SpotSaid((record[6] & OnFlag) != 0, (record[6] & MovesFlag) != 0,
            new LineUpOffset(forward / LineUpOffset.PerMetre, right / LineUpOffset.PerMetre, up / LineUpOffset.PerMetre, turn / LineUpOffset.PerDegree));
        with = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        return true;
    }

    private static short Short(float value, float per)
        => float.IsFinite(value) ? (short)Math.Clamp((int)MathF.Round(value * per), short.MinValue, short.MaxValue) : (short)0;
}

/// <summary> Where a pair near says their own body is drawn with somebody else, for drawing it there on this screen: only ever the body of the one who said it. It has no buttons and is never the
/// user's own line-up. With the deformer's gate held. </summary>
internal sealed class WatchedSpot
{
    /// <summary> Nothing heard of it for this long, in microseconds: it is over here. As long as a round (<see cref="WatchedRound.Kept"/>). </summary>
    public const long Kept = WatchedRound.Kept;

    /// <summary> How quickly a new word is followed: the time it takes to get about two thirds of the way, in seconds. Their words come a second apart at the most. </summary>
    private const float Follows = 0.25f;

    private long heardAt = long.MinValue, walkedAt = long.MinValue;
    private float ramp;

    /// <summary> Their screen says it is on, and said so not too long ago. </summary>
    public bool On { get; private set; }

    /// <summary> They are the one who moves; else the one who stays. </summary>
    public bool Moves { get; private set; }

    /// <summary> The offset as they said it last (see <see cref="SpotSaid"/>). </summary>
    public LineUpOffset Said { get; private set; }

    /// <summary> Who it is with, as the game's table has them; below 0 where nobody here knows. </summary>
    public int WithIndex { get; private set; } = -1;
    public ulong WithId { get; private set; }

    /// <summary> Whether the one they are drawn against walks, where that one is not in the scene, which else knows it (SceneMember.Walks). </summary>
    public MoveWatch WithMoves { get; } = new();

    /// <summary> Where they are drawn against where the game has them right now, in their own frame, on its way to what was said. </summary>
    public LineUpOffset Shown { get; private set; }

    /// <summary> They were drawn there this frame. </summary>
    public bool Drew { get; set; }

    /// <summary> How far the drawing is on its way: 0 where the game has them, 1 there. </summary>
    public float Weight => LineUpMath.Ease(ramp);

    /// <summary> True while there is anything to draw: on, or easing out. </summary>
    public bool Showing => ramp > 0f;

    /// <summary> Their screen said this, at a moment of this computer's clock. </summary>
    public void Hear(in SpotSaid said, int withIndex, ulong withId, long saidAt, long now)
    {
        var on = said.On && said.Offset.IsFinite;
        // Silence counts from when it was said: a word that lay about for a while is worth no more for that.
        (On, heardAt) = (on, on ? Math.Min(saidAt, now) : now);
        if (on)
            (Moves, Said, WithIndex, WithId) = (said.Moves, said.Offset.Clamped(), withIndex, withId);
    }

    /// <summary> They, or the one they are drawn against, walk right now, or the user's own line-up has them. A line-up ends with a step on their own screens, so what was said until now says nothing of where they are drawn
    /// once they stand again: only a word said after this does. </summary>
    public void Walked(long now) => walkedAt = now;

    private float yaw = float.NaN;

    /// <summary> Which way the game has them facing right now, in radians, before each step. Whoever moves is drawn against the other one, so when they turn in place where they are drawn stays: what is
    /// shown is counted anew from the way they face now. Whoever stays turns with their own place, as on their own screen. </summary>
    public void Faces(float now)
    {
        var by = MathF.IEEERemainder(now - yaw, MathF.Tau);
        yaw = now;
        if (Moves && float.IsFinite(by) && by != 0f)
            Shown = LineUpOffset.FromLocal(Vector3.Transform(Shown.Local, LineUpMath.YawTurn(-by)), Shown.Turn - by * 180f / MathF.PI);
    }

    /// <summary> One frame. False once nothing of it is left. </summary>
    /// <param name="wanted"> This screen shows it right now, and nobody of it walks. </param>
    /// <param name="target"> Where they are to be drawn against where the game has them, in their own frame; null to stay as they are drawn. </param>
    public bool Step(long now, float dt, bool wanted, LineUpOffset? target)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        if (On && (heardAt == long.MinValue || now - heardAt > Kept))
            On = false;

        // Nothing showed until now: it begins at the offset itself, and with none to go to it does not begin.
        var fresh = ramp <= 0f;
        LineUpOffset? to = target is { IsFinite: true } ? target : null;
        var goes = On && wanted && heardAt > walkedAt && (!fresh || to != null);
        if (goes && to is { } there)
            Shown = fresh ? there : LineUpState.Toward(Shown, there, 1f - MathF.Exp(-dt / Follows));
        ramp = Math.Clamp(ramp + (goes ? dt : -dt) / LineUpState.EaseTime, 0f, 1f);
        return On || ramp > 0f;
    }

    /// <summary> They cannot be drawn there, or something else has them: where the game has them at once, with nothing left to ease. </summary>
    public void Lost() => (ramp, Drew) = (0f, false);
}
