using System;
using Entwine.Companions;

namespace Entwine.Deform;

/// <summary> What somebody who is in a round says of it to the pairs near them who are not in it (kind 24): the same as the two say to each other (<see cref="IntimateWire"/>), and with
/// it what only their own screen knows: that it is they who give, that it is pulled out, that the hips rock by themselves, and who it is with, named as a hand on a third one is.
/// Plugins from before skip it. It never begins a round anywhere: whoever reads it only shows the body of whoever wrote it. </summary>
internal static class RoundWire
{
    public const byte Kind = 24, Version = 1;

    [Flags]
    public enum Has : byte
    {
        None = 0,

        /// <summary> The one who says this is the one who gives. </summary>
        Gives = 1,

        /// <summary> A pull-out is picked, by either of the two. </summary>
        Out = 2,

        /// <summary> With no animation that goes round, their hips rock by themselves. </summary>
        Rocks = 4,

        /// <summary> Their animations of the tab make a last thrust at the climax (their switch, not the viewer's). </summary>
        Thrusts = 8,

        /// <summary> It is a round alone: the pace is their own hand's. </summary>
        Alone = 16,

        /// <summary> Sync keeps their looping animation in step with that of whoever they are with, on their own screen: by itself in a round, or since a press. </summary>
        InStep = 32,

        /// <summary> Their last thrust is on, and where it ends the two rest after the climax until they go on (since 1.10.0). An Entwine from before says nothing of it: there the animation
        /// goes on slowly. </summary>
        Rests = 64,

        /// <summary> Alone, no hand of theirs has the pace: their looping animation goes by it, as on their own screen. </summary>
        Loops = 128,

        All = Gives | Out | Rocks | Thrusts | Alone | InStep | Rests | Loops,
    }

    /// <summary> Byte 29 (1.10.0): their animation stands still outside until one of the two picks a place. An Entwine from before reads nothing from this number: there the animation goes on. </summary>
    private const byte PausedMark = 4;

    public static void Write(Span<byte> record, IntimateWire.Says says, in IntimateShared flow, Has has, uint with)
    {
        // Of the hips those who watch are told in Has.Rocks: byte 29 says nothing of them here.
        IntimateWire.Write(record, says, flow with { SyncNumber = 0, SyncAgo = 0, RisingIn = 0, KnowsFinish = true, SaysRock = false, Rocks = false, Rests = false, Paused = false }, default);
        (record[4], record[8], record[9]) = (Kind, (byte)has, Version);
        if (flow.Paused)
            record[29] = PausedMark;
        (record[15], record[20], record[21], record[22]) = ((byte)with, (byte)(with >> 8), (byte)(with >> 16), (byte)(with >> 24));
    }

    /// <summary> False for any other record, one of a later version, and one with a number in it that no Entwine writes. A flag this build does not know is left out, so that a later
    /// one may say more without this one going blind to the round. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out IntimateWire.Says says, out IntimateShared flow, out Has has, out uint with)
    {
        (says, flow, has, with) = (IntimateWire.Says.None, default, Has.None, 0);
        if (record.Length < IntimateWire.Bytes || record[4] != Kind || record[9] != Version)
            return false;

        Span<byte> plain = stackalloc byte[IntimateWire.Bytes];
        record[..IntimateWire.Bytes].CopyTo(plain);
        (plain[4], plain[8], plain[9], plain[15], plain[20], plain[21], plain[22]) = (IntimateWire.Kind, 0, 0, 0, 0, 0, 0);
        if (!IntimateWire.TryRead(plain, out says, out flow, out _))
            return false;

        flow = flow with { Paused = record[29] == PausedMark };
        (has, with) = ((Has)record[8] & Has.All, (uint)(record[15] | record[20] << 8 | record[21] << 16 | record[22] << 24));
        return true;
    }
}

/// <summary> A round of somebody else's, as their screen says it, for showing their body in it on this one: the pace, the climax and its pulses, what is picked. It is never the user's
/// own round and has no buttons. With the deformer's gate held. </summary>
internal sealed class WatchedRound
{
    /// <summary> Nothing heard of it for this long, in microseconds: it is over here. Their word comes every three seconds at the least, and one that got lost on the way is said again after
    /// five: as long as a hand on a thing is kept (PairLive.ThingGone). </summary>
    public const long Kept = 10_000_000;

    private readonly IntimateFlow flow = new();
    private float shown, shownVelocity, rock, rockVelocity, rockTurns, loops, loopsVelocity;
    private long heardAt = long.MinValue;
    private bool on;

    /// <summary> When the climax they had last was over, for the breath after it: it goes on also once they go on, as on their own screens (IntimateState.WithTail). </summary>
    private long breathAt = long.MinValue;

    /// <summary> Who it is with, as the game's table has them; below 0 where nobody here knows. </summary>
    public int WithIndex = -1;
    public ulong WithId;

    /// <summary> With nobody named: the body their own plug was last in or along on this screen, which it stays out of while they keep it out. Found and kept by the deformer alone
    /// (Deformer.LinkedOf): nothing their screen said names it, and nothing is ever set on it. </summary>
    public Member? Linked;

    /// <summary> Where their round is on the clock, as of the last step; and so much a second what had built up goes down at the most. </summary>
    public IntimateTimes Times { get; private set; }
    private const float DropMost = 1.5f;
    private float lastLevel, lastFace, lastPress;

    /// <summary> How fast their round goes, 1 for the game's own speed, and how much of it shows here, 0 to 1. </summary>
    public float Speed { get; private set; } = 1f;
    public float Shown => shown;

    /// <summary> In a round alone: how much of the pace their looping animation takes, 0 to 1, eased as on their own screen; 0 while a hand of theirs has the pace, and with somebody. </summary>
    public float Loops => loops;

    /// <summary> Heard of in time and shown on this screen, as of the last step. </summary>
    public bool Goes { get; private set; }

    public RoundWire.Has Has { get; private set; }
    public SocketPick Pick { get; private set; }
    public FinishAim Aim { get; private set; }

    /// <summary> Their animation stands still outside until one of the two picks a place, by their word. </summary>
    public bool Paused { get; private set; }

    /// <summary> What is heard of it on this screen (Deformer.RoundSounds): made with the round, gone with it. </summary>
    public Sound.RoundVoice Voice { get; } = new();

    /// <summary> Their screen said this, at a moment of this computer's clock. </summary>
    public void Hear(IntimateWire.Says says, in IntimateShared said, RoundWire.Has has, int withIndex, ulong withId, long saidAt, long now)
    {
        var says0n = (says & IntimateWire.Says.On) != 0;
        if (says0n && (!on || withIndex != WithIndex || withId != WithId))
            flow.Reset();
        // Silence counts from when it was said: a word that lay about for a while is worth no more for that.
        (on, heardAt) = (says0n, says0n ? Math.Min(saidAt, now) : now);
        if (!says0n)
            return;

        flow.Follow(said, saidAt);
        (Has, Pick, Aim, Paused, WithIndex, WithId) = (has, said.Socket, said.Aim, said.Paused, withIndex, withId);
    }

    /// <summary> One frame. What their body shows, and whether their plug is kept out now. False once nothing of it is left. </summary>
    /// <param name="mouth"> It is a mouth they are with: Outside holds nothing out there. </param>
    /// <param name="allowed"> This screen shows such things at all right now. </param>
    public bool Step(long now, float dt, bool mouth, bool allowed, out ClimaxBody body, out bool keepsOut)
    {
        var heard = on && heardAt != long.MinValue && now - heardAt <= Kept;
        if (on && !heard)
            on = false;
        var goes = heard && allowed;
        Goes = goes;
        shown = Math.Clamp(DeformMath.Ease(shown, goes ? 1f : 0f, ref shownVelocity, dt, goes ? 0.3f : IntimateState.FadeFor), 0f, 1f);
        if (!goes && shown <= 0.001f)
        {
            (body, keepsOut, shown, shownVelocity, rock, rockVelocity, Times) = (default, false, 0f, 0f, 0f, 0f, default);
            (lastLevel, lastFace, lastPress, Speed, loops, loopsVelocity) = (0f, 0f, 0f, 1f, 0f, 0f);
            breathAt = long.MinValue;
            return heard;
        }

        var at = flow.Advance(now, dt);
        var gives = (Has & RoundWire.Has.Gives) != 0;
        Speed = at.Speed + flow.Over;
        const RoundWire.Has ownLoop = RoundWire.Has.Alone | RoundWire.Has.Loops;
        loops = Math.Clamp(DeformMath.Ease(loops, goes && (Has & ownLoop) == ownLoop ? 1f : 0f, ref loopsVelocity, dt, IntimatePace.EaseFor), 0f, 1f);
        body = ClimaxBody.From(at.Climax, gives, shown);

        // The breath of a climax they had goes on after they went on from it, until it is over by itself.
        if (at.Climax.After >= 0f)
            breathAt = now - (long)(at.Climax.After * 1_000_000.0);
        else if (breathAt != long.MinValue)
            body.Breath = Climax.Breath((float)((now - breathAt) / 1_000_000.0)) * shown;

        // What had built up goes down softly when it is held back or gone on from, as on their own screens.
        var most = DropMost * dt;
        (body.Level, body.Face, body.Press) = (MathF.Max(body.Level, lastLevel - most), MathF.Max(body.Face, lastFace - most), MathF.Max(body.Press, lastPress - most));
        (lastLevel, lastFace, lastPress) = (body.Level, body.Face, body.Press);
        rock = DeformMath.Ease(rock, goes && gives && (Has & RoundWire.Has.Rocks) != 0 ? 1f : 0f, ref rockVelocity, dt, 0.8f);
        rockTurns = rock > 0f ? rockTurns + dt * IntimateState.RockHertz * at.Speed : 0f;
        if (gives)
            body.Rock = IntimateState.RockDepth * rock * shown * (0.5f - 0.5f * MathF.Cos(2f * MathF.PI * rockTurns));
        body.Rate = shown > 0f ? Math.Clamp(0.6f + 0.4f * (1f + (at.Speed - 1f) * shown), 0.7f, 1.25f) : 0f;

        var times = Times = flow.Times(now);
        var pulled = (Has & RoundWire.Has.Out) != 0 && (times.Phase is IntimatePhase.Climax or IntimatePhase.After
            || ((times.Phase == IntimatePhase.Build || (times.Phase == IntimatePhase.Flow && times.Leading)) && times.StageLength - times.StageTime <= IntimateState.PullOutLead));
        // Standing still with nothing picked yet it is where the animation has it; kept out only while Outside is picked, or pulled out.
        keepsOut = goes && gives && ((Pick == SocketPick.Outside && (Paused || !mouth)) || pulled);
        return true;
    }
}
