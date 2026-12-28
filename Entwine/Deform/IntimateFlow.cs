using System;
using System.Buffers.Binary;

namespace Entwine.Deform;

/// <summary> Where the two are. </summary>
internal enum IntimatePhase : byte
{
    /// <summary> Not in intimate mode. </summary>
    Off = 0,

    /// <summary> Going on, at the pace picked. </summary>
    Flow = 1,

    /// <summary> Faster and faster, toward the climax. </summary>
    Build = 2,

    /// <summary> The climax itself: held deep, pulse after pulse. </summary>
    Climax = 3,

    /// <summary> Afterwards: slow, until one of the two picks "Again". </summary>
    After = 4,
}

/// <summary> The buttons of the intimate window. </summary>
internal enum IntimateButton
{
    Slower,
    Faster,
    Climax,
    Again,
}

/// <summary> Who changed the flow last. </summary>
internal enum IntimateWho
{
    Nobody,
    Me,
    Partner,
}

/// <summary> What the last change of the flow was. </summary>
internal enum IntimateDid
{
    Nothing,
    Slower,
    Faster,
    Climax,
    HeldBack,
    Again,

    /// <summary> Sync: the other's looping animation was put in step with the user's. </summary>
    Synced,

    /// <summary> Line up: one of the two put exactly on the other's spot. </summary>
    LinedUp,

    /// <summary> Adjust: turned off by a press, or it let go by itself. </summary>
    LetGo,

    /// <summary> Adjust: turned on, from where both are. </summary>
    Adjusts,
}

/// <summary> The seven paces, slowest first, as a speed of the animation the two play: 1 is the animation as it was made. </summary>
internal static class IntimatePace
{
    public static readonly float[] Speeds = [0.40f, 0.55f, 0.75f, 1.00f, 1.30f, 1.65f, 2.00f];

    /// <summary> What the window calls them: the one list of names, for every window and every text. </summary>
    public static readonly string[] Labels = ["Slowest", "Slow", "Easy", "Normal", "Fast", "Faster", "Fastest"];

    /// <summary> The fastest pace there is, and the fastest Entwine had before 1.1. </summary>
    public const int Top = 6, OldTop = 4;

    /// <summary> What the window says in place of a pace during the build-up, during the climax with somebody or alone, and afterwards until "Again". </summary>
    public const string Rising = "Building up", Together = "Together", Coming = "Coming", Resting = "Resting";

    /// <summary> The pace intimate mode begins at: the animation as it is, so nothing changes until a button is pressed. </summary>
    public const int Start = 3;

    /// <summary> How long the speed takes to get from one pace to the next, in seconds. </summary>
    public const float EaseFor = 0.8f;

    /// <summary> The pace a new round begins at after a climax ("Again"): slow, whatever the pace was before it, unless that was slower still. </summary>
    public const int Again = 1;

    /// <summary> How long it takes up to that pace after "Again", in seconds. </summary>
    public const float AgainFor = 2f;

    public static int Clamp(int step) => Math.Clamp(step, 0, Speeds.Length - 1);

    public static float Of(int step) => Speeds[Clamp(step)];
}

/// <summary> What a climax is at one moment: everything the bodies, the toys and the sound go by. </summary>
internal readonly record struct ClimaxNow(
    IntimatePhase Phase,
    float Speed,
    float Level,
    int Pulse,
    float PulseTau,
    float PulseStrength,
    float Body,
    float Face,
    float After,
    float Toy,
    bool AgainReady,
    float Press = 0f);

/// <summary> The climax as a timeline: a pure function of the seconds since its build-up began. </summary>
internal static class Climax
{
    /// <summary> From the press of the button to the start of the build-up, in seconds: time for the partner's screen to hear of it, so both start together. </summary>
    public const float Lead = 0.6f;

    /// <summary> The build-up: how long, and how much of it the speed takes to get to its fastest, in seconds. </summary>
    public const float BuildFor = 6f, BuildRamp = 4.5f;

    /// <summary> The fastest of the build-up: this much above the pace it began at. </summary>
    public const float PeakMore = 0.6f, PeakLeast = 1.0f, PeakMost = 1.6f, PeakAbove = 0.3f;

    /// <summary> During the pulses the two hold deep and barely move: the speed, and how long it takes to get there, in seconds. </summary>
    public const float HoldSpeed = 0.25f, HoldEase = 0.5f;

    /// <summary> Afterwards: the speed, slower than the slowest pace, and how long it takes to get there, in seconds. </summary>
    public const float AfterSpeed = 0.30f, AfterEase = 2f;

    /// <summary> How many pulses; when the first comes, in seconds into the climax; the time to the second; and how much longer each wait is than the one before. </summary>
    public const int Pulses = 6;
    public const float FirstPulse = 0.5f, FirstGap = 0.75f, GapGrows = 1.15f;

    /// <summary> Each pulse is weaker than the one before by this much of the first. </summary>
    public const float StrengthDrop = 0.13f;

    /// <summary> How long one pulse takes from the base to past the tip, and how long the bodies take to settle after the last, in seconds. </summary>
    public const float PulseFor = 0.6f, Settle = 0.85f;

    /// <summary> How long after the climax "Again" shows, in seconds. </summary>
    public const float AgainAfter = 4f;

    /// <summary> How long after "Again" the next climax may begin, in seconds. </summary>
    public const float RestAfterAgain = 10f;

    /// <summary> No climax: what there is before one, and with intimate mode off. </summary>
    public static readonly ClimaxNow None = new(IntimatePhase.Off, 1f, 0f, -1, -1f, 0f, 0f, 0f, -1f, -1f, false);

    /// <summary> When each pulse begins, in seconds into the climax, and how strong it is, 0 to 1. </summary>
    public static readonly float[] PulseAt = BuildPulses(out PulseStrengths);
    public static readonly float[] PulseStrengths;

    /// <summary> How long the climax itself lasts, from the end of the build-up to the start of afterwards, in seconds. </summary>
    public static readonly float ClimaxFor = PulseAt[^1] + PulseFor + Settle;

    private static float[] BuildPulses(out float[] strengths)
    {
        var at = new float[Pulses];
        strengths = new float[Pulses];
        var t = FirstPulse;
        var gap = FirstGap;
        for (var k = 0; k < Pulses; k++)
        {
            at[k] = t;
            strengths[k] = 1f - StrengthDrop * k;
            t += gap;
            gap *= GapGrows;
        }

        return at;
    }

    /// <summary> The fastest the build-up gets, from the pace it began at. </summary>
    public static float Peak(float from) => Math.Clamp(from + PeakMore, PeakLeast, MathF.Max(PeakMost, from + PeakAbove));

    /// <summary> When the swelling of a pulse is at the tip, in seconds into the pulse: the moment the climax sound plays (see PulseCues). </summary>
    public const float TipAt = 0.46875f;

    /// <summary> How far before the base the swelling sets off, as a share of the plug's length: far enough that it has come in whole by the time it is at the first bone. </summary>
    public const float WaveLead = 0.4f;

    /// <summary> How far along the plug the swelling is, 0 at the base and 1 at the tip, this long into a pulse. </summary>
    public static float WaveAt(float tau) => -WaveLead + (1f + WaveLead) * tau / TipAt;

    /// <summary> How wide the swelling is, as a share of the plug's length (the width of a bell curve). </summary>
    public const float WaveWidth = 0.2f;

    /// <summary> The swelling at its thickest: this much wider than the plug is, for the first pulse. </summary>
    public const float WaveGirth = 0.22f;

    /// <summary> With each pulse the whole plug swells a little as well; and it stays this much thicker through the climax. </summary>
    public const float PulseSwell = 0.04f, HeldSwell = 0.06f;

    /// <summary> What the body does with a pulse: how long it takes to come, and when it is over, in seconds into the pulse. </summary>
    public const float BeatRise = 0.2f, BeatFor = 0.7f;

    /// <summary> What the body does with a pulse, 0 to 1: up within a fifth of a second, down again within half a second. </summary>
    public static float Beat(float tau)
        => tau < 0f ? 0f : DeformMath.SmoothStep(0f, BeatRise, tau) * (1f - DeformMath.SmoothStep(BeatRise, BeatFor, tau));

    /// <summary> How long the hips of the body whose plug is in take to press in as the climax begins, and to ease out again afterwards, in seconds. </summary>
    public const float PressIn = 0.5f, PressOut = 3f;

    /// <summary> How much wider the plug is at a place along it (0 at the base, 1 at the tip) than as the animation has it: 1 for no wider. </summary>
    public static float Girth(float along, float level, float tau, float strength)
    {
        var girth = 1f + HeldSwell * Math.Clamp(level, 0f, 1f);
        if (tau < 0f || tau > PulseFor || strength <= 0f)
            return girth;

        var come = DeformMath.SmoothStep(0f, 0.10f, tau) * (1f - DeformMath.SmoothStep(PulseFor - 0.08f, PulseFor, tau));
        var off = (along - WaveAt(tau)) / WaveWidth;
        return girth + strength * (PulseSwell * Beat(tau) + WaveGirth * come * MathF.Exp(-off * off));
    }

    /// <summary> The climax this long after its build-up began, in seconds (below 0: not yet), for two who were at <paramref name="pace"/> (a speed) when it began. </summary>
    public static ClimaxNow At(float t, float pace)
    {
        if (!(t >= 0f))
            return new ClimaxNow(IntimatePhase.Flow, pace, 0f, -1, -1f, 0f, 0f, 0f, -1f, -1f, false);

        var peak = Peak(pace);
        if (t < BuildFor)
        {
            var rise = DeformMath.SmoothStep(0f, BuildFor, t);
            var speed = pace + (peak - pace) * DeformMath.SmoothStep(0f, BuildRamp, t);
            var beat = MathF.Sin(2f * MathF.PI * (1.5f * t + 0.125f * t * t));
            return new ClimaxNow(IntimatePhase.Build, speed, 0.5f * rise, -1, -1f, 0f, 0f, 0.5f * rise, -1f, Math.Clamp(0.35f + 0.5f * rise + 0.08f * beat, 0f, 1f), false);
        }

        var c = t - BuildFor;
        if (c < ClimaxFor)
        {
            var pulse = -1;
            for (var k = Pulses - 1; k >= 0; k--)
            {
                if (c >= PulseAt[k])
                {
                    pulse = k;
                    break;
                }
            }

            var tau = pulse >= 0 ? c - PulseAt[pulse] : -1f;
            var strength = pulse >= 0 ? PulseStrengths[pulse] : 0f;
            var body = strength * Beat(tau);
            var speed = peak + (HoldSpeed - peak) * DeformMath.SmoothStep(0f, HoldEase, c);
            var level = 0.5f + 0.5f * DeformMath.SmoothStep(0f, 0.4f, c);

            var toy = pulse >= 0 && tau < 0.25f ? strength : 0.35f;
            return new ClimaxNow(IntimatePhase.Climax, speed, level, tau <= PulseFor ? pulse : -1, tau <= PulseFor ? tau : -1f, tau <= PulseFor ? strength : 0f,
                body, 0.5f + 0.3f * DeformMath.SmoothStep(0f, 0.4f, c) + 0.2f * body, -1f, toy, false, DeformMath.SmoothStep(0f, PressIn, c));
        }

        var a = c - ClimaxFor;
        var slow = HoldSpeed + (AfterSpeed - HoldSpeed) * DeformMath.SmoothStep(0f, AfterEase, a);
        var glow = a < ToyAfter ? 0.15f * (1f - DeformMath.SmoothStep(0f, ToyAfter, a)) * (0.75f + 0.25f * MathF.Sin(2f * MathF.PI * 0.4f * a)) : -1f;
        return new ClimaxNow(IntimatePhase.After, slow, 1f - DeformMath.SmoothStep(0f, 6f, a), -1, -1f, 0f, 0f,
            0.8f * (1f - DeformMath.SmoothStep(0f, 3.5f, a)), a, glow, a >= AgainAfter, 1f - DeformMath.SmoothStep(0f, PressOut, a));
    }

    /// <summary> How long after the climax a toy still has its own pattern, fading to nothing, in seconds: after that it goes by what is felt. </summary>
    public const float ToyAfter = 10f;

    /// <summary> The breath after a climax: how far the chest rises at first, in degrees, and how long until that has fallen to about a third, in seconds. </summary>
    public const float BreathTurn = 2.6f, BreathFades = 9f;

    /// <summary> How fast the breath goes at first and in the end, in breaths a second, and how long it takes to slow down, in seconds. </summary>
    public const float BreathFast = 0.8f, BreathSlow = 0.35f, BreathSlows = 8f;

    /// <summary> How long the breath after a climax goes on, in seconds: nothing of it is left after. </summary>
    public const float BreathFor = 20f;

    /// <summary> How far the chest is risen this long after a climax, in degrees: deep and quick at first, slower and shallower, gone after twenty seconds. </summary>
    public static float Breath(float after)
    {
        if (!(after >= 0f) || after >= BreathFor)
            return 0f;

        var depth = BreathTurn * DeformMath.SmoothStep(0f, 0.6f, after) * MathF.Exp(-after / BreathFades) * (1f - DeformMath.SmoothStep(0.5f * BreathFor, BreathFor, after));
        var breaths = BreathSlow * after + (BreathFast - BreathSlow) * BreathSlows * (1f - MathF.Exp(-after / BreathSlows));
        return depth * (0.5f - 0.5f * MathF.Cos(2f * MathF.PI * breaths));
    }
}

/// <summary> What the two share of the flow: which change it is, the pace, and the climax if one is on, as milliseconds until its build-up begins (below 0: since it began). RisingIn: the sender's longer build-up is stepping the pace up, and presses Climax in this many milliseconds; 0 for none.
/// SaysRock: the sender says whether their own hips rock by themselves where it is they who give (since 1.9.2); Rocks: that they do. Rests: after the climax an animation of the tab rests on the
/// sender's screen until the two go again (since 1.10.0); one that says nothing of it lets it go on. Paused: their animation stands still outside until a place is picked (since 1.10.0). </summary>
internal readonly record struct IntimateShared(ushort Rev, byte Step, bool HasClimax, int ClimaxIn, bool Mine = false, SocketPick Socket = SocketPick.None, ushort SocketRev = 0,
    byte SyncNumber = 0, int SyncAgo = 0, bool KnowsSync = false, bool KnowsLineUp = false, bool KnowsMorePaces = false, int RisingIn = 0,
    bool KnowsFinish = false, bool PullOut = false, FinishAim Aim = FinishAim.Auto, bool SaysRock = false, bool Rocks = false, bool Rests = false,
    bool Paused = false);

/// <summary> The flow at one moment, for whoever shows it. </summary>
internal readonly record struct FlowNow(IntimatePhase Phase, int Step, float Speed, ClimaxNow Climax, bool MaySlower, bool MayFaster, bool MayClimax, bool MayAgain);

/// <summary> Where the flow is on the clock at one moment, in seconds, for whoever shows it. </summary>
internal readonly record struct IntimateTimes(IntimatePhase Phase, bool Leading, float StageTime, float StageLength, float AgainIn, float ClimaxIn);

/// <summary> The pace and the climax of one couple on one screen, and what a press of a button does to them. </summary>
internal sealed class IntimateFlow
{
    internal const long Never = long.MinValue;

    /// <summary> The pace picked, 0 to <see cref="IntimatePace.Top"/>. </summary>
    public int Step { get; private set; } = IntimatePace.Start;

    /// <summary> The fastest pace "Faster" goes to: <see cref="IntimatePace.Top"/>, lower with a partner whose Entwine knows only five. </summary>
    public int TopStep
    {
        get => topStep;
        set
        {
            topStep = IntimatePace.Clamp(value);
            if (Step <= topStep)
                return;
            Step = topStep;
            Rev++;
        }
    }

    private int topStep = IntimatePace.Top;

    /// <summary> The number of the last change taken, the user's own or the partner's. </summary>
    public ushort Rev { get; private set; }

    /// <summary> When the climax's build-up begins or began; none while there is no climax. </summary>
    public long ClimaxAt { get; private set; } = Never;

    public bool HasClimax => ClimaxAt != Never;

    /// <summary> The climax that is on began with a press on this screen: its moment is this screen's to say. </summary>
    public bool ClimaxIsMine { get; private set; }

    /// <summary> Counts the climaxes: one more for each that is set anew, by a press or by the partner. </summary>
    public int ClimaxNumber { get; private set; }

    /// <summary> When the climax as the bodies show it began: <see cref="ClimaxAt"/>. </summary>
    public long ShownAt => HasClimax ? ClimaxAt + lag : Never;

    /// <summary> How much faster or slower than the clock the shown climax plays while it catches up: at most this much a second, twice that while it is over a second out. </summary>
    public const float CatchUp = 0.5f;

    private float speed = IntimatePace.Of(IntimatePace.Start);
    private float speedVelocity;
    private long againAt = Never;

    private long lag;

    /// <summary> Back to the beginning, as when intimate mode begins; going over from alone to a partner or back, the speed eases there from what it is. </summary>
    public void Reset(bool keepSpeed = false, long restsFrom = Never)
    {
        topStep = IntimatePace.Top;
        Step = IntimatePace.Start;
        Rev = 0;
        (ClimaxAt, againAt) = (Never, restsFrom);
        ClimaxIsMine = false;
        lag = 0;
        (Over, overVelocity) = keepSpeed ? (Over + speed - IntimatePace.Of(Step), overVelocity + speedVelocity) : (0f, 0f);
        speed = IntimatePace.Of(Step);
        speedVelocity = 0f;
    }

    /// <summary> What is left of the speed from before the round went over to somebody, or to alone: eased out by whoever was in it already, on top of the flow's own speed. </summary>
    public float Over { get; private set; }
    private float overVelocity;

    /// <summary> Nothing played at the pace any more as the round went over: there is no speed left to ease out. </summary>
    public void DropOver() => (Over, overVelocity) = (0f, 0f);

    /// <summary> Seconds from one moment to another, both in microseconds. </summary>
    private static float Seconds(long from, long to) => (float)((to - from) / 1_000_000.0);

    private IntimatePhase PhaseAt(long now) => HasClimax ? Climax.At(Seconds(ClimaxAt, now), 1f).Phase : IntimatePhase.Flow;

    /// <summary> True once the climax that is on is over, the time "Again" is pressed in: one the partner's screen lets go of then was had. </summary>
    public bool WasHad(long now) => HasClimax && PhaseAt(now) is IntimatePhase.After;

    /// <summary> True when this button does something right now. </summary>
    public bool May(IntimateButton button, long now)
    {
        var phase = PhaseAt(now);
        return button switch
        {
            IntimateButton.Slower => HasClimax ? phase is IntimatePhase.Flow or IntimatePhase.Build : Step > 0,
            IntimateButton.Faster => !HasClimax && Step < topStep,
            IntimateButton.Climax => !HasClimax && (againAt == Never || Seconds(againAt, now) >= Climax.RestAfterAgain),
            IntimateButton.Again => HasClimax && Climax.At(Seconds(ClimaxAt, now), 1f).AgainReady,
            _ => false,
        };
    }

    /// <summary> Where the flow is on the clock right now: see <see cref="IntimateTimes"/>. </summary>
    public IntimateTimes Times(long now)
    {
        if (!HasClimax)
        {
            var rest = againAt == Never ? 0f : MathF.Max(0f, Climax.RestAfterAgain - Seconds(againAt, now));
            return new IntimateTimes(IntimatePhase.Flow, false, 0f, 0f, 0f, rest);
        }

        var t = Seconds(ClimaxAt, now);
        var at = Climax.At(t, 1f);
        return at.Phase switch
        {
            IntimatePhase.Climax => new IntimateTimes(at.Phase, false, t - Climax.BuildFor, Climax.ClimaxFor, 0f, 0f),
            IntimatePhase.After => new IntimateTimes(at.Phase, false, at.After, Climax.AgainAfter, MathF.Max(0f, Climax.AgainAfter - at.After), 0f),
            _ => new IntimateTimes(at.Phase, at.Phase == IntimatePhase.Flow, MathF.Max(0f, t + Climax.Lead), Climax.Lead + Climax.BuildFor, 0f, 0f),
        };
    }

    /// <summary> The user pressed a button. </summary>
    public bool Press(IntimateButton button, long now)
    {
        if (!May(button, now))
            return false;

        switch (button)
        {
            case IntimateButton.Slower when HasClimax:
                ClimaxAt = Never;
                ClimaxIsMine = false;
                lag = 0;
                Step = Math.Max(Step - 1, 0);
                break;
            case IntimateButton.Slower: Step--; break;
            case IntimateButton.Faster: Step++; break;
            case IntimateButton.Climax:
                ClimaxAt = now + (long)(Climax.Lead * 1_000_000.0);
                ClimaxIsMine = true;
                ClimaxNumber++;
                lag = 0;
                break;
            case IntimateButton.Again:
                ClimaxAt = Never;
                ClimaxIsMine = false;
                lag = 0;
                againAt = now;

                Step = Math.Min(Step, IntimatePace.Again);
                break;
        }

        Rev++;
        return true;
    }

    /// <summary> What to tell the partner right now. </summary>
    public IntimateShared Share(long now)
        => new(Rev, (byte)Step, HasClimax, HasClimax ? (int)Math.Clamp((ClimaxAt - now) / 1000, -3_600_000, 60_000) : 0, HasClimax && ClimaxIsMine);

    /// <summary> True when one number of a change comes after another, counting round past 65535. </summary>
    public static bool Newer(ushort a, ushort b) => a != b && (ushort)(a - b) < 0x8000;

    /// <summary> Takes in what the partner's screen says, heard just now. </summary>
    public bool Merge(in IntimateShared theirs, long heardAt, bool theirsWinsTies)
    {
        bool take;
        var sameClimax = false;
        if (theirs.Rev != Rev)
        {
            take = Newer(theirs.Rev, Rev);
        }
        else if (theirs.HasClimax != HasClimax)
        {
            take = theirs.HasClimax;
        }
        else if (theirs.HasClimax)
        {
            var theirAt = heardAt + theirs.ClimaxIn * 1000L;
            take = ClimaxIsMine ? theirs.Mine && theirsWinsTies : theirs.Mine && theirAt < ClimaxAt - 30_000;
            sameClimax = !ClimaxIsMine;
        }
        else
        {
            take = theirsWinsTies && theirs.Step != Step;
        }

        if (!take)
            return false;

        var hadClimax = WasHad(heardAt);
        var retimed = theirs.Rev == Rev && theirs.HasClimax && HasClimax;
        var was = ClimaxAt;
        Rev = theirs.Rev;
        Step = IntimatePace.Clamp(theirs.Step);
        ClimaxIsMine = false;
        if (theirs.HasClimax)
        {
            ClimaxAt = heardAt + theirs.ClimaxIn * 1000L;

            if (retimed)
            {
                lag += was - ClimaxAt;
            }
            else
            {
                lag = 0;
                ClimaxNumber++;
            }
        }
        else
        {
            ClimaxAt = Never;
            lag = 0;
            if (hadClimax)
                againAt = heardAt;
        }

        return !sameClimax;
    }

    /// <summary> For whoever only watches a round: it is as its player's screen says, whatever was said before. The same climax said again a little off is the same. </summary>
    public void Follow(in IntimateShared theirs, long heardAt)
    {
        if (theirs.Rev == Rev && theirs.HasClimax == HasClimax && IntimatePace.Clamp(theirs.Step) == Step)
        {
            // The same climax at another moment, as when both pressed: gone over to softly.
            if (HasClimax && heardAt + theirs.ClimaxIn * 1000L is var theirAt && Math.Abs(theirAt - ClimaxAt) > 100_000)
                (lag, ClimaxAt) = (lag + ClimaxAt - theirAt, theirAt);
            return;
        }

        var hadClimax = WasHad(heardAt);
        (Rev, Step, ClimaxIsMine, lag) = (theirs.Rev, IntimatePace.Clamp(theirs.Step), false, 0);
        if (theirs.HasClimax)
        {
            ClimaxAt = heardAt + theirs.ClimaxIn * 1000L;
            ClimaxNumber++;
        }
        else
        {
            ClimaxAt = Never;
            if (hadClimax)
                againAt = heardAt;
        }
    }

    /// <summary> One frame on: where the flow is, and the speed the animations of the two are to play at, eased so it never steps. </summary>
    public FlowNow Advance(long now, float dt)
    {
        if (lag != 0 && HasClimax)
        {
            var step = (long)(Math.Clamp(float.IsFinite(dt) ? dt : 0f, 0f, 0.25f) * CatchUp * (Math.Abs(lag) > 1_000_000 ? 2.0 : 1.0) * 1_000_000.0);
            lag = lag > 0 ? Math.Max(0, lag - step) : Math.Min(0, lag + step);
        }

        Over = DeformMath.Ease(Over, 0f, ref overVelocity, dt, IntimatePace.EaseFor);
        var pace = IntimatePace.Of(Step);
        var climax = HasClimax ? Climax.At(Seconds(ClimaxAt + lag, now), pace) : Climax.At(-1f, pace);
        if (HasClimax)
        {
            speed = DeformMath.Ease(speed, climax.Speed, ref speedVelocity, dt, 0.25f);
        }
        else
        {
            var again = againAt != Never && Seconds(againAt, now) < IntimatePace.AgainFor * 1.5f;
            speed = DeformMath.Ease(speed, pace, ref speedVelocity, dt, again ? IntimatePace.AgainFor : IntimatePace.EaseFor);
        }

        return new FlowNow(climax.Phase, Step, speed, climax, May(IntimateButton.Slower, now), May(IntimateButton.Faster, now), May(IntimateButton.Climax, now), May(IntimateButton.Again, now));
    }
}

/// <summary> What the engine's state says of the user's own body this frame, as far as intimate mode goes. OwnHere: it is drawn. HandAt: the user's own hand strokes or plays at a place
/// of theirs. MayAlone: nothing keeps them from being in it alone, as a fight or a body kept out of it that they touch. </summary>
/// <param name="AtOnce"> The two are in an animation that stands still until one of them picks a place: the round is on from its first moment, though nothing is in yet. </param>
internal readonly record struct IntimateSeen(bool In, object? Partner, bool PartnerHere, bool Loop, bool Allowed, bool OwnHere = true, bool HandAt = false, bool MayAlone = true, bool AtOnce = false);

/// <summary> Tells when intimate mode begins and ends, from what the engine sees frame by frame. </summary>
internal sealed class IntimateWatch
{
    /// <summary> How deep counts as in: this many metres, or this share of the plug's length, whichever is less. </summary>
    public const float InFrom = 0.015f, InShare = 0.10f;

    /// <summary> How long a plug has to be in before intimate mode begins, in seconds; and how long it may be out meanwhile without that starting over. </summary>
    public const float StartAfter = 1.2f, GapMost = 0.6f;

    /// <summary> How long nothing may be in before it ends, in seconds: usually, once the emote the two played is over, and after a climax. </summary>
    public const float EndAfter = 6f, EndAfterLoop = 2.5f, EndAfterClimax = 15f;

    /// <summary> How long the partner may be not drawn before it ends, in seconds: a redraw takes under half a second. </summary>
    public const float GoneAfter = 3f;

    /// <summary> After the user left: how long nothing has to be in before it may begin again, in seconds. </summary>
    public const float LeftFor = 3f;

    /// <summary> How long the user's own hand is at it before a round alone begins by itself, in seconds. </summary>
    public const float HandStarts = 3f;

    public bool Active { get; private set; }

    /// <summary> Who with, while it is on; null for a round alone. </summary>
    public object? Partner { get; private set; }

    /// <summary> On with nobody in it. </summary>
    public bool Solo => Active && Partner == null;

    /// <summary> The user started it themself: with the partner gone it goes on alone, and alone it goes on until they end it. </summary>
    public bool ByStart { get; private set; }

    /// <summary> As far as was seen last, nothing keeps the user from starting a round alone. </summary>
    public bool MayStart { get; private set; }

    /// <summary> Why it ended last, in words for the log. </summary>
    public string Why { get; private set; } = string.Empty;

    /// <summary> How long it has been on, in seconds. </summary>
    public float For { get; private set; }

    private object? candidate;
    private float inFor, gap, outFor, goneFor, handFor, handGap, handOff, againOut, againGap;
    private bool left, handLeft, hadLoop, again, leftOwn;
    private IntimatePhase phaseWas;

    /// <summary> The user left, and nothing has been out for long enough since: it does not begin by itself yet. </summary>
    public bool Left => left;

    /// <summary> The round the user left last had somebody in it. </summary>
    public bool LeftSomebody { get; private set; }

    /// <summary> Off at once, whatever goes on: as when the plugin lets go of every bone. </summary>
    public void Stop(string why)
    {
        if (Active)
            End(why);
        MayStart = false;
        candidate = null;
        inFor = gap = handFor = 0f;
    }

    /// <summary> The user wants it back after leaving: it may begin again as soon as a plug has been in for a moment. </summary>
    public void Return()
    {
        left = handLeft = false;
        outFor = 0f;
    }

    /// <summary> The user presses Start: on from now, alone until something goes in. False where something keeps them from it, or it is on already. Pressed for a round
    /// they left with somebody still in ("Start again"), it is that round again once it has them in it: a round with them as any other, and none of the user's own,
    /// unless the one they left was. See <see cref="StepAlone"/>. </summary>
    public bool Begin()
    {
        var back = left && LeftSomebody && !leftOwn;
        Return();
        if (Active || !MayStart)
            return false;

        Start(null);
        (ByStart, again, againOut, againGap) = (true, back, 0f, 0f);
        return true;
    }

    /// <summary> The round ends for a reason that is not its own to see: a change of zone, a logout. A hand still there does not begin it again. </summary>
    public bool EndFor(string why)
    {
        if (!Active)
            return false;

        End(why);
        (handLeft, handOff) = (true, 0f);
        return true;
    }

    private void Start(object? partner)
    {
        (Active, Partner, Why, ByStart, again) = (true, partner, string.Empty, false, false);
        outFor = goneFor = For = handFor = handGap = 0f;
    }

    /// <summary> True when this depth counts as in, for a plug of this length (both in metres) at this strength (0 to 1). </summary>
    public static bool CountsAsIn(float depth, float length, float strength)
        => strength >= 0.5f && depth > 0f && depth >= MathF.Min(InFrom, InShare * MathF.Max(length, 0f));

    /// <summary> The user pressed "Leave": off now, and not on again until nothing has been in for a moment. </summary>
    public void Leave()
    {
        if (Active)
        {
            // What is left: a round with somebody in it or not, and the user's own or not. One begun again that still waits for whoever was in it is the round before it,
            // and it has them in it also while nobody has been in for no longer than between two strokes, counted from the press at the earliest.
            (LeftSomebody, leftOwn) = (Partner != null || candidate != null || (again && againGap <= GapMost), ByStart && !again);
            End("left by the user");
        }
        else if (!left)
        {
            // No round to leave: nothing is left over from one that was, however long ago. Somebody who is in right now is.
            (LeftSomebody, leftOwn) = (candidate != null, false);
        }

        left = handLeft = true;
        handOff = 0f;
    }

    private void End(string why)
    {
        Active = ByStart = again = false;
        Partner = candidate = null;
        Why = why;
        inFor = gap = outFor = goneFor = For = handFor = handGap = 0f;
        hadLoop = false;
    }

    /// <summary> The round with the partner is over by itself: the user goes on alone where they had started it themself or their hand is at it; else it ends. </summary>
    private void Over(string why, in IntimateSeen seen)
    {
        if (!(ByStart || seen.HandAt) || !seen.MayAlone || !seen.OwnHere)
        {
            End(why);
            return;
        }

        Partner = candidate = null;
        Why = why;
        inFor = gap = outFor = goneFor = For = 0f;
        hadLoop = false;
    }

    /// <summary> True once the same partner has been in for long enough, a short while out not counted. </summary>
    private bool Joins(in IntimateSeen seen, float dt)
    {
        if (seen.In && seen.Partner != null && seen.PartnerHere)
        {
            if (!ReferenceEquals(seen.Partner, candidate))
            {
                // With two in, now one and now the other is the deeper one: that is a short while out, not a new start.
                if (candidate != null && (gap += dt) <= GapMost)
                    return false;
                (candidate, inFor) = (seen.Partner, 0f);
            }

            inFor += dt;
            gap = 0f;
            return inFor >= StartAfter || seen.AtOnce;
        }

        if (candidate != null)
        {
            gap += dt;
            if (gap > GapMost)
                (candidate, inFor, gap) = (null, 0f, 0f);
        }

        return false;
    }

    /// <summary> True once the user's own hand has been at it for long enough, a short while off not counted; after they left, only once it has been off for a while. </summary>
    private bool HandBegins(in IntimateSeen seen, float dt)
    {
        handOff = seen.HandAt ? 0f : handOff + dt;
        if (handLeft && handOff < LeftFor)
            return false;

        handLeft = false;
        if (seen.HandAt && seen.MayAlone && seen.OwnHere)
            (handFor, handGap) = (handFor + dt, 0f);
        else if ((handGap += dt) > GapMost)
            handFor = 0f;
        return handFor >= HandStarts;
    }

    /// <summary> One frame. </summary>
    public bool Step(in IntimateSeen seen, IntimatePhase phase, float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        MayStart = seen.Allowed && seen.MayAlone && seen.OwnHere;
        if (phaseWas == IntimatePhase.After && phase == IntimatePhase.Flow)
            outFor = 0f;
        phaseWas = phase;
        if (!seen.Allowed)
        {
            EndFor("no longer allowed");
            candidate = null;
            inFor = gap = handFor = 0f;
            return false;
        }

        if (left)
        {
            outFor = seen.In ? 0f : outFor + dt;
            handOff = seen.HandAt ? 0f : handOff + dt;
            LeftSomebody |= seen.In;
            if (outFor < LeftFor)
                return false;
            left = false;
            outFor = 0f;
        }

        var hand = HandBegins(seen, dt);
        if (!Active)
        {
            if (Joins(seen, dt))
            {
                Start(candidate);
                hadLoop = seen.Loop;
            }
            else if (hand)
            {
                Start(null);
            }

            return Active;
        }

        if (Partner == null)
            return StepAlone(seen, phase, dt);

        For += dt;
        hadLoop |= seen.Loop;

        goneFor = seen.PartnerHere ? 0f : goneFor + dt;
        if (goneFor > GoneAfter)
        {
            Over("the partner is gone", seen);
            return Active;
        }

        var inNow = seen.In && ReferenceEquals(seen.Partner, Partner);
        outFor = inNow || phase is IntimatePhase.Build or IntimatePhase.Climax ? 0f : outFor + dt;
        if (phase is IntimatePhase.Build or IntimatePhase.Climax)
            return true;

        var limit = phase == IntimatePhase.After ? EndAfterClimax : hadLoop && !seen.Loop ? EndAfterLoop : EndAfter;
        if (outFor > limit)
            Over(phase == IntimatePhase.After ? "out for a while after the climax" : hadLoop && !seen.Loop ? "the emote is over" : "out for a while", seen);
        return Active;
    }

    /// <summary> One frame of a round alone. Something in for a moment makes it a round with whoever that is, but not in the middle of a climax: then it waits for the end of that. </summary>
    private bool StepAlone(in IntimateSeen seen, IntimatePhase phase, float dt)
    {
        For += dt;
        goneFor = seen.OwnHere ? 0f : goneFor + dt;
        if (!seen.MayAlone || goneFor > GoneAfter)
        {
            EndFor(seen.MayAlone ? "the user is gone" : "not while that goes on");
            return false;
        }

        var coming = phase is IntimatePhase.Build or IntimatePhase.Climax;
        var joins = Joins(seen, dt);

        // Begun again for a round left with somebody in: it is that round again until nobody has been in for EndAfter, the time a round with them usually bears them
        // out. That goes by anybody being in, whoever of two is the deeper one, and is not counted while a climax goes on; however long it then takes to have them in
        // it. With nobody in for longer than that, whoever comes in comes later, and joins a round that stays the user's.
        if (again)
        {
            var anybody = seen.In && seen.Partner != null && seen.PartnerHere;
            againGap = anybody ? 0f : againGap + dt;
            againOut = anybody || coming ? 0f : againOut + dt;
            again = againOut <= EndAfter;
        }

        if (joins && !coming)
        {
            // That round again is a round with them as any other, and none of the user's own: it ends by itself once they are out, as it would have.
            if (again)
                ByStart = false;
            again = false;
            Partner = candidate;
            outFor = goneFor = For = 0f;
            hadLoop = seen.Loop;
            return true;
        }

        // Begun by the hand it is over some time after that is off; begun with Start it goes on until the user ends it.
        outFor = ByStart || seen.HandAt || coming ? 0f : outFor + dt;
        if (outFor > (phase == IntimatePhase.After ? EndAfterClimax : EndAfter))
            End("the hand has been off for a while");
        return Active;
    }
}

/// <summary> The flow as it goes to the partner: one record of a live box (30 bytes, as a pet or a hold is), of a kind that plugins from before intimate mode skip. </summary>
internal static class IntimateWire
{
    /// <summary> The kind of record, where a pet has 0 and a hold 2: anything above 2 is skipped by a plugin that does not know it. </summary>
    public const byte Kind = 16;

    public const int Bytes = 30;

    /// <summary> What is said besides the flow: intimate mode is on here with the one who reads this, and the sender has left it. </summary>
    [Flags]
    public enum Says : byte
    {
        None = 0,
        On = 1,
        Left = 2,
    }

    private const byte KnowsSyncBit = 4, KnowsLineUpBit = 8, KnowsMorePacesBit = 16, KnowsFinishBit = 64;

    /// <summary> Byte 29 (1.9.2): the sender's own hips, where it is they who give, stay still or rock by themselves. 0 and anything else say nothing of it. </summary>
    private const byte RockStill = 1, RockGoes = 2;

    /// <summary> Byte 8 (1.10.0): after the climax an animation of the tab rests on the sender's screen. Every Entwine before wrote 0 there and read nothing from it. </summary>
    private const byte RestsBit = 1;

    /// <summary> The same byte: the animation stands still outside on the sender's screen, until one of the two picks a place. </summary>
    private const byte PausedBit = 2;

    /// <summary> The longest a rising build-up may be said to last, in tenths of a second. </summary>
    private const int RisingMost = 700;

    /// <summary> Where in its loop the sender's own animation is (0 to 255 for once round) and how long the loop is in hundredths of a second; 0 for no loop. </summary>
    public readonly record struct Loop(byte Phase, ushort Hundredths);

    // Reserved, written as zero and not read: bytes 9 and 15, and bits 32 and 128 of byte 5. Earlier dev builds read a cum look from those bytes and
    // from byte 29 when bit 32 was set, so bit 32 stays clear for good. Byte 28 is the finish (1.8): bit 1 for a pull-out, the aim above it; read only with bit 64 of byte 5.
    // Byte 29 is the hips (1.9.2): 1 still, 2 rocking, by the sender's own switch. Every Entwine before wrote 0 there and read nothing from it.
    public static void Write(Span<byte> record, Says says, in IntimateShared flow, Loop loop)
    {
        record[..Bytes].Clear();
        record[4] = Kind;
        record[5] = (byte)(((byte)says & 3) | (flow.KnowsSync ? KnowsSyncBit : 0) | (flow.KnowsLineUp ? KnowsLineUpBit : 0) | (flow.KnowsMorePaces ? KnowsMorePacesBit : 0)
                           | (flow.KnowsFinish ? KnowsFinishBit : 0));
        BinaryPrimitives.WriteUInt16LittleEndian(record[6..], (ushort)Math.Clamp(flow.SyncAgo, 0, ushort.MaxValue));
        record[10] = flow.Step;
        record[11] = (byte)(!flow.HasClimax ? 0 : flow.Mine ? 2 : 1);
        BinaryPrimitives.WriteUInt16LittleEndian(record[12..], flow.Rev);
        record[14] = flow.SyncNumber;
        BinaryPrimitives.WriteInt32LittleEndian(record[16..], flow.ClimaxIn);
        record[20] = loop.Phase;
        BinaryPrimitives.WriteUInt16LittleEndian(record[21..], loop.Hundredths);
        record[23] = (byte)flow.Socket;
        BinaryPrimitives.WriteUInt16LittleEndian(record[24..], flow.SocketRev);
        BinaryPrimitives.WriteUInt16LittleEndian(record[26..], (ushort)Math.Clamp((flow.RisingIn + 99) / 100, 0, RisingMost));
        if (flow.KnowsFinish)
            record[28] = (byte)((flow.PullOut ? 1 : 0) | ((byte)flow.Aim << 1));
        if (flow.SaysRock)
            record[29] = flow.Rocks ? RockGoes : RockStill;
        record[8] = (byte)((flow.Rests ? RestsBit : 0) | (flow.Paused ? PausedBit : 0));
    }

    /// <summary> Reads one record. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out Says says, out IntimateShared flow, out Loop loop)
    {
        says = Says.None;
        flow = default;
        loop = default;
        if (record.Length < Bytes || record[4] != Kind || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0)
            return false;

        var step = record[10];
        var climaxIn = BinaryPrimitives.ReadInt32LittleEndian(record[16..]);
        if (step >= IntimatePace.Speeds.Length || record[11] > 2 || climaxIn > 60_000 || climaxIn < -3_600_000)
            return false;

        var socket = (SocketPick)record[23];
        var socketRev = BinaryPrimitives.ReadUInt16LittleEndian(record[24..]);
        var knowsFinish = (record[5] & KnowsFinishBit) != 0;
        if (socket > (knowsFinish ? SocketPick.Outside : SocketPick.Anus))
            (socket, socketRev) = (SocketPick.None, (ushort)0);

        var aim = knowsFinish ? (FinishAim)(record[28] >> 1) : FinishAim.Auto;
        if (aim > FinishAim.Back)
            aim = FinishAim.Auto;

        says = (Says)(record[5] & 3);
        flow = new IntimateShared(BinaryPrimitives.ReadUInt16LittleEndian(record[12..]), step, record[11] != 0, record[11] != 0 ? climaxIn : 0, record[11] == 2, socket, socketRev,
            record[14], BinaryPrimitives.ReadUInt16LittleEndian(record[6..]), (record[5] & KnowsSyncBit) != 0, (record[5] & KnowsLineUpBit) != 0,
            (record[5] & KnowsMorePacesBit) != 0, Math.Min((int)BinaryPrimitives.ReadUInt16LittleEndian(record[26..]), RisingMost) * 100,
            knowsFinish, knowsFinish && (record[28] & 1) != 0, aim, record[29] is RockStill or RockGoes, record[29] == RockGoes, (record[8] & RestsBit) != 0, (record[8] & PausedBit) != 0);
        loop = new Loop(record[20], BinaryPrimitives.ReadUInt16LittleEndian(record[21..]));
        return true;
    }
}
