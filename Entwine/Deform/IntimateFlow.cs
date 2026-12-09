using System;
using System.Buffers.Binary;

namespace Entwine.Deform;

// Intimate mode, as far as it can be worked out without the game: when it begins and ends (IntimateWatch), the pace
// and what a press of a button does to it (IntimateFlow), the climax as one timeline that is the same on every screen
// and at every frame rate (Climax), and the few bytes that keep two screens in step (IntimateWire). Nothing here
// reads or writes a bone or a byte of the game: the engine is handed what a body is to show (ClimaxBody, Climax.cs),
// the host sets the animations' speed, and pairing carries the bytes.

/// <summary> Where the two are. The numbers go over the wire: never change them. </summary>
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

/// <summary> What the last change of the flow was. Held back: "Slower" during the build-up, which calls the climax off. </summary>
internal enum IntimateDid
{
    Nothing,
    Slower,
    Faster,
    Climax,
    HeldBack,
    Again,

    /// <summary> Sync: the other's looping animation was put in step with the user's. Not a change of the flow: the menu and the Touch card take it from PartnerTools. </summary>
    Synced,

    /// <summary> Line up: turned on. As <see cref="Synced"/>, not a change of the flow. </summary>
    LinedUp,

    /// <summary> Line up: turned off by a press, or it let go by itself. As <see cref="Synced"/>, not a change of the flow. </summary>
    LetGo,
}

/// <summary> The seven paces, slowest first, as a speed of the animation the two play: 1 is the animation as it was made. </summary>
internal static class IntimatePace
{
    public static readonly float[] Speeds = [0.40f, 0.55f, 0.75f, 1.00f, 1.30f, 1.65f, 2.00f];

    /// <summary> What the window calls them: the one list of names, for every window and every text. </summary>
    public static readonly string[] Labels = ["Slowest", "Slow", "Easy", "Normal", "Fast", "Faster", "Fastest"];

    /// <summary>
    /// The fastest pace there is, and the fastest Entwine had before 1.1: a partner whose Entwine does not say it knows
    /// more (<see cref="IntimateShared.KnowsMorePaces"/>) would skip every record with a faster one, so with such a
    /// partner the pace goes no higher than that.
    /// </summary>
    public const int Top = 6, OldTop = 4;

    /// <summary> What the window says in place of a pace during the build-up, during the climax, and afterwards until "Again". </summary>
    public const string Rising = "Building up", Together = "Together", Resting = "Resting";

    /// <summary> The pace intimate mode begins at: the animation as it is, so nothing changes until a button is pressed. </summary>
    public const int Start = 3;

    /// <summary> How long the speed takes to get from one pace to the next, in seconds. </summary>
    public const float EaseFor = 0.8f;

    /// <summary> How long it takes back to the pace picked after "Again", in seconds. </summary>
    public const float AgainFor = 2f;

    public static int Clamp(int step) => Math.Clamp(step, 0, Speeds.Length - 1);

    public static float Of(int step) => Speeds[Clamp(step)];
}

/// <summary> What a climax is at one moment: everything the bodies, the toys, the effect and the sound go by. </summary>
/// <param name="Press"> How far the body whose plug is in presses its hips in, 0 to 1: in as the climax begins, out again in the first seconds after. </param>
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

/// <summary>
/// The climax as a timeline: a pure function of the seconds since its build-up began, so two screens that agree on
/// that moment show the same, whatever their frame rates, and one that joins late lands in the right place.
/// </summary>
internal static class Climax
{
    /// <summary> From the press of the button to the start of the build-up, in seconds: time for the partner's screen to hear of it, so both start together. </summary>
    public const float Lead = 0.6f;

    /// <summary> The build-up: how long, and how much of it the speed takes to get to its fastest, in seconds. </summary>
    public const float BuildFor = 6f, BuildRamp = 4.5f;

    /// <summary>
    /// The fastest of the build-up: this much above the pace it began at, never below the first and never above the
    /// second, except from a pace faster than that, when it is at least <see cref="PeakAbove"/> above it.
    /// </summary>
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

    // ---- one pulse ----

    /// <summary>
    /// When the swelling of a pulse is at the tip, in seconds into the pulse: the moment a sound and an effect would
    /// go by (7.57, 8.32, 9.18, 10.17, 11.31 and 12.63 s after the press; see PulseCues).
    /// </summary>
    public const float TipAt = 0.46875f;

    /// <summary> How far before the base the swelling sets off, as a share of the plug's length: far enough that it has come in whole by the time it is at the first bone. </summary>
    public const float WaveLead = 0.4f;

    /// <summary> How far along the plug the swelling is, 0 at the base and 1 at the tip, this long into a pulse: it sets off before the base, is at the tip at <see cref="TipAt"/> and leaves past it. </summary>
    public static float WaveAt(float tau) => -WaveLead + (1f + WaveLead) * tau / TipAt;

    /// <summary> How wide the swelling is, as a share of the plug's length (the width of a bell curve). </summary>
    public const float WaveWidth = 0.2f;

    /// <summary> The swelling at its thickest: this much wider than the plug is, for the first pulse. With all of a bone's skin on that bone it shows in full. </summary>
    public const float WaveGirth = 0.22f;

    /// <summary> With each pulse the whole plug swells a little as well; and it stays this much thicker through the climax. </summary>
    public const float PulseSwell = 0.04f, HeldSwell = 0.06f;

    /// <summary>
    /// What the body does with a pulse: how long it takes to come, and when it is over, in seconds into the pulse. A
    /// fifth of a second to come reads as a body tensing; quicker than that it reads as a jolt. Over before the next
    /// pulse begins (<see cref="FirstGap"/>).
    /// </summary>
    public const float BeatRise = 0.2f, BeatFor = 0.7f;

    /// <summary> What the body does with a pulse, 0 to 1: up within a fifth of a second, down again within half a second. </summary>
    public static float Beat(float tau)
        => tau < 0f ? 0f : DeformMath.SmoothStep(0f, BeatRise, tau) * (1f - DeformMath.SmoothStep(BeatRise, BeatFor, tau));

    /// <summary> How long the hips of the body whose plug is in take to press in as the climax begins, and to ease out again afterwards, in seconds. </summary>
    public const float PressIn = 0.5f, PressOut = 3f;

    /// <summary>
    /// How much wider the plug is at a place along it (0 at the base, 1 at the tip) than as the animation has it: 1 for
    /// no wider. A swelling that travels from the base to the tip with each pulse, on a plug a little thicker throughout.
    /// </summary>
    public static float Girth(float along, float level, float tau, float strength)
    {
        var girth = 1f + HeldSwell * Math.Clamp(level, 0f, 1f);
        if (tau < 0f || tau > PulseFor || strength <= 0f)
            return girth;

        // In and out softly at both ends of the pulse, so nothing ever begins or ends all at once.
        var come = DeformMath.SmoothStep(0f, 0.10f, tau) * (1f - DeformMath.SmoothStep(PulseFor - 0.08f, PulseFor, tau));
        var off = (along - WaveAt(tau)) / WaveWidth;
        return girth + strength * (PulseSwell * Beat(tau) + WaveGirth * come * MathF.Exp(-off * off));
    }

    // ---- the whole of it ----

    /// <summary>
    /// The climax this long after its build-up began, in seconds (below 0: not yet), for two who were at
    /// <paramref name="pace"/> (a speed) when it began.
    /// </summary>
    public static ClimaxNow At(float t, float pace)
    {
        if (!(t >= 0f))
            return new ClimaxNow(IntimatePhase.Flow, pace, 0f, -1, -1f, 0f, 0f, 0f, -1f, -1f, false);

        var peak = Peak(pace);
        if (t < BuildFor)
        {
            // Faster and faster; the bodies and the faces half way to the climax by the end; the toys rising, with a
            // beat that quickens from one and a half to three a second.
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

            // A toy runs at full for a quarter of a second with each pulse, by how strong the pulse is, and low between.
            var toy = pulse >= 0 && tau < 0.25f ? strength : 0.35f;
            return new ClimaxNow(IntimatePhase.Climax, speed, level, tau <= PulseFor ? pulse : -1, tau <= PulseFor ? tau : -1f, tau <= PulseFor ? strength : 0f,
                body, 0.5f + 0.3f * DeformMath.SmoothStep(0f, 0.4f, c) + 0.2f * body, -1f, toy, false, DeformMath.SmoothStep(0f, PressIn, c));
        }

        // Afterwards: slow, the bodies settling within six seconds, the faces within three and a half, a toy
        // fading out over ten with the breath and then going by what is felt again, however long the two rest.
        var a = c - ClimaxFor;
        var slow = HoldSpeed + (AfterSpeed - HoldSpeed) * DeformMath.SmoothStep(0f, AfterEase, a);
        var glow = a < ToyAfter ? 0.15f * (1f - DeformMath.SmoothStep(0f, ToyAfter, a)) * (0.75f + 0.25f * MathF.Sin(2f * MathF.PI * 0.4f * a)) : -1f;
        return new ClimaxNow(IntimatePhase.After, slow, 1f - DeformMath.SmoothStep(0f, 6f, a), -1, -1f, 0f, 0f,
            0.8f * (1f - DeformMath.SmoothStep(0f, 3.5f, a)), a, glow, a >= AgainAfter, 1f - DeformMath.SmoothStep(0f, PressOut, a));
    }

    /// <summary> How long after the climax a toy still has its own pattern, fading to nothing, in seconds: after that it goes by what is felt. </summary>
    public const float ToyAfter = 10f;

    // ---- breathing afterwards ----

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

/// <summary>
/// What the two share of the flow: which change it is, the pace, and the climax if one is on, as milliseconds until its
/// build-up begins (below 0: since it began). <paramref name="Mine"/>: whoever says this pressed the button for that
/// climax, so the moment it names is exact; said by the other one, it is that moment as it was heard.
/// <paramref name="Socket"/> and <paramref name="SocketRev"/>: the socket picked in the menu and the number of that
/// pick (IntimatePick), 0 for never picked; apart from the flow's own number.
/// <paramref name="SyncNumber"/> and <paramref name="SyncAgo"/>: the last press of Sync with this partner (0 for none,
/// then 1 to 255, see ToolsWire.Next) and how many milliseconds ago it was (0 to 65535). <paramref name="KnowsSync"/>
/// and <paramref name="KnowsLineUp"/>: the sender's Entwine has Sync and Line up; false from one from before them.
/// <paramref name="KnowsMorePaces"/>: the sender's Entwine has the seven paces of 1.1; false from one with five.
/// </summary>
internal readonly record struct IntimateShared(ushort Rev, byte Step, bool HasClimax, int ClimaxIn, bool Mine = false, SocketPick Socket = SocketPick.None, ushort SocketRev = 0,
    byte SyncNumber = 0, int SyncAgo = 0, bool KnowsSync = false, bool KnowsLineUp = false, bool KnowsMorePaces = false);

/// <summary> The flow at one moment, for whoever shows it. </summary>
internal readonly record struct FlowNow(IntimatePhase Phase, int Step, float Speed, ClimaxNow Climax, bool MaySlower, bool MayFaster, bool MayClimax, bool MayAgain)
{
    /// <summary> Either of the two pace buttons does something. </summary>
    public bool MayPace => MaySlower || MayFaster;
}

/// <summary>
/// Where the flow is on the clock at one moment, in seconds, for whoever shows it. Both screens get the same from
/// the same moment, so a countdown runs alike on both.
/// </summary>
/// <param name="Phase"> As <see cref="FlowNow.Phase"/>; <see cref="IntimatePhase.Flow"/> through the lead. </param>
/// <param name="Leading"> "Climax" was pressed and the build-up has not begun: the short lead (<see cref="Climax.Lead"/>). </param>
/// <param name="StageTime"> How long this part has gone on: the lead and the build-up count as one, from the press. Going at a pace: 0. </param>
/// <param name="StageLength"> How long this part lasts: lead and build-up together, the climax, or afterwards until "Again" is ready. Going at a pace: 0. </param>
/// <param name="AgainIn"> Afterwards: how long until "Again" does something; 0 once it does. </param>
/// <param name="ClimaxIn"> Going at a pace: how long until "Climax" does something again after "Again"; 0 once it does. </param>
internal readonly record struct IntimateTimes(IntimatePhase Phase, bool Leading, float StageTime, float StageLength, float AgainIn, float ClimaxIn);

/// <summary>
/// The pace and the climax of one couple on one screen, and what a press of a button does to them. Times are
/// microseconds on this screen's own clock that only ever goes up, and a fine one (Stopwatch, as the frame's own time
/// is measured): a clock that steps in 15 ms would make the pulses stutter at high frame rates. A change by either of the two carries a number one
/// higher than any seen so far; of two changes the higher number counts, and of two with the same number a climax
/// before a change of pace, and failing that the one of whoever the two agree on beforehand (see <see cref="Merge"/>),
/// so both screens end up with the same whatever the order things arrived in.
/// </summary>
internal sealed class IntimateFlow
{
    private const long Never = long.MinValue;

    /// <summary> The pace picked, 0 to <see cref="IntimatePace.Top"/>. </summary>
    public int Step { get; private set; } = IntimatePace.Start;

    /// <summary>
    /// The fastest pace "Faster" goes to: <see cref="IntimatePace.Top"/>, lower with a partner whose Entwine knows only
    /// five. Set lower while the pace is above it, the pace comes down to it as a change of its own, for the partner too.
    /// </summary>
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

    /// <summary>
    /// Counts the climaxes: one more for each that is set anew, by a press or by the partner. The same climax timed
    /// anew by the partner's screen keeps its number. Whoever shows it tells by this that one climax took the place of
    /// another.
    /// </summary>
    public int ClimaxNumber { get; private set; }

    /// <summary>
    /// When the climax as the bodies show it began: <see cref="ClimaxAt"/>, but a climax heard to have begun a moment
    /// earlier than thought is caught up with by playing it a little faster (<see cref="CatchUp"/>), never by a jump.
    /// </summary>
    public long ShownAt => HasClimax ? ClimaxAt + lag : Never;

    /// <summary> How much faster or slower than the clock the shown climax plays while it catches up: at most this much a second, twice that while it is over a second out. </summary>
    public const float CatchUp = 0.5f;

    // The speed as it is shown, eased toward what it is to be; and when "Again" was last pressed.
    private float speed = IntimatePace.Of(IntimatePace.Start);
    private float speedVelocity;
    private long againAt = Never;

    // How far the climax as it is shown is behind ClimaxAt, in microseconds: below 0 ahead.
    private long lag;

    /// <summary> Back to the beginning, as when intimate mode begins. </summary>
    public void Reset()
    {
        topStep = IntimatePace.Top;
        Step = IntimatePace.Start;
        Rev = 0;
        ClimaxAt = againAt = Never;
        ClimaxIsMine = false;
        lag = 0;
        speed = IntimatePace.Of(Step);
        speedVelocity = 0f;
    }

    /// <summary> Seconds from one moment to another, both in microseconds. </summary>
    private static float Seconds(long from, long to) => (float)((to - from) / 1_000_000.0);

    private IntimatePhase PhaseAt(long now) => HasClimax ? Climax.At(Seconds(ClimaxAt, now), 1f).Phase : IntimatePhase.Flow;

    /// <summary> True from the press of "Climax" to the end of the build-up: the time "Slower" holds it back in. </summary>
    public bool Building(long now) => HasClimax && PhaseAt(now) is IntimatePhase.Flow or IntimatePhase.Build;

    /// <summary>
    /// True once the climax that is on is over, the time "Again" is pressed in: one the partner's screen lets go of
    /// then was had. Let go of any earlier, it was held back, also when this screen is a moment ahead and already in it.
    /// </summary>
    public bool WasHad(long now) => HasClimax && PhaseAt(now) is IntimatePhase.After;

    /// <summary> True when this button does something right now. </summary>
    public bool May(IntimateButton button, long now)
    {
        var phase = PhaseAt(now);
        return button switch
        {
            // Through the lead and the build-up "Slower" holds back, whatever the pace: the climax is called off.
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

    /// <summary> The user pressed a button. True when it changed anything: then <see cref="Share"/> has news for the partner. </summary>
    public bool Press(IntimateButton button, long now)
    {
        if (!May(button, now))
            return false;

        switch (button)
        {
            case IntimateButton.Slower when HasClimax:
                // Held back: the climax is called off and it carries on one step slower. "Climax" may be pressed
                // again at once; the rest after "Again" is only for a climax that was had.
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

    /// <summary>
    /// Takes in what the partner's screen says, heard just now. True when it changed anything here.
    /// </summary>
    /// <param name="heardAt"> When the partner wrote it, on this screen's clock, in microseconds: now less how long ago the mailbox says that was. </param>
    /// <param name="theirsWinsTies"> The partner's change counts when both made one with the same number: true on exactly one of the two screens. </param>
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
            // The same climax on both screens. Both pressed: one of the two gives way. Pressed there: the moment it
            // began is theirs to say, and what was heard of it is always a little late, so the earliest heard is the
            // best. Pressed here: this screen knows.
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

        // A climax that goes away was either had ("Again") or held back during its build-up ("Slower"): told apart by
        // where this screen was in it at the moment the partner pressed. "Again" does nothing until seconds after the
        // climax, so only one that goes away afterwards was had. One that goes away while the climax is on here was
        // held back on a screen a moment behind this one, in the last of its build-up: no rest follows that.
        var hadClimax = WasHad(heardAt);
        var retimed = theirs.Rev == Rev && theirs.HasClimax && HasClimax;
        var was = ClimaxAt;
        Rev = theirs.Rev;
        Step = IntimatePace.Clamp(theirs.Step);
        ClimaxIsMine = false;
        if (theirs.HasClimax)
        {
            ClimaxAt = heardAt + theirs.ClimaxIn * 1000L;

            // The same climax timed anew (heard earlier, or the one both pressed): the bodies catch up with it from
            // where they are. Any other is a new one.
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

        // The same climax heard a little earlier than before is no news for anybody else.
        return !sameClimax;
    }

    /// <summary> One frame on: where the flow is, and the speed the animations of the two are to play at, eased so it never steps. </summary>
    public FlowNow Advance(long now, float dt)
    {
        // A climax heard to have begun a moment earlier or later than thought: caught up with, a little faster or
        // slower than the clock, never all at once.
        if (lag != 0 && HasClimax)
        {
            var step = (long)(Math.Clamp(float.IsFinite(dt) ? dt : 0f, 0f, 0.25f) * CatchUp * (Math.Abs(lag) > 1_000_000 ? 2.0 : 1.0) * 1_000_000.0);
            lag = lag > 0 ? Math.Max(0, lag - step) : Math.Min(0, lag + step);
        }

        var pace = IntimatePace.Of(Step);
        var climax = HasClimax ? Climax.At(Seconds(ClimaxAt + lag, now), pace) : Climax.At(-1f, pace);
        if (HasClimax)
        {
            // The timeline says the speed by itself, smoothly, from whatever the pace was; the eased speed only
            // catches up with it where a screen came to it late.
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

/// <summary> What the engine's state says of the user's own body this frame, as far as intimate mode goes. </summary>
/// <param name="In"> A plug is in: the user's own in somebody, or somebody's in the user. </param>
/// <param name="Partner"> Who with; null for nobody. </param>
/// <param name="PartnerHere"> The partner is drawn this frame: while intimate mode is on, the one it is on with (<see cref="IntimateWatch.Partner"/>); before, the one a plug is in with. </param>
/// <param name="Loop"> One of the two plays a looping emote or pose. </param>
/// <param name="Allowed"> Entwine is on, adult content is on, the "Intimate mode" switch is on, and both bodies take part in adult content. </param>
internal readonly record struct IntimateSeen(bool In, object? Partner, bool PartnerHere, bool Loop, bool Allowed);

/// <summary>
/// Tells when intimate mode begins and ends, from what the engine sees frame by frame. It begins once a plug has been
/// in for a moment, and a thrust that takes it out between two strokes does not start that over. It ends once nothing
/// has been in for a while (sooner when the emote the two played is over, later after a climax, and never during
/// one), when the partner is gone, when the user leaves, and at once when it is no longer allowed.
/// </summary>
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

    public bool Active { get; private set; }

    /// <summary> Who with, while it is on. </summary>
    public object? Partner { get; private set; }

    /// <summary> Why it ended last, in words for the log. </summary>
    public string Why { get; private set; } = string.Empty;

    /// <summary> How long it has been on, in seconds. </summary>
    public float For { get; private set; }

    private object? candidate;
    private float inFor, gap, outFor, goneFor;
    private bool left, hadLoop;

    /// <summary> The user left, and nothing has been out for long enough since: it does not begin by itself yet. </summary>
    public bool Left => left;

    /// <summary> Off at once, whatever goes on: as when the plugin lets go of every bone. </summary>
    public void Stop(string why)
    {
        if (Active)
            End(why);
        candidate = null;
        inFor = gap = 0f;
    }

    /// <summary> The user wants it back after leaving: it may begin again as soon as a plug has been in for a moment. </summary>
    public void Return()
    {
        left = false;
        outFor = 0f;
    }

    /// <summary> True when this depth counts as in, for a plug of this length (both in metres) at this strength (0 to 1). </summary>
    public static bool CountsAsIn(float depth, float length, float strength)
        => strength >= 0.5f && depth > 0f && depth >= MathF.Min(InFrom, InShare * MathF.Max(length, 0f));

    /// <summary> The user pressed "Leave": off now, and not on again until nothing has been in for a moment. </summary>
    public void Leave()
    {
        if (Active)
            End("left by the user");
        left = true;
    }

    private void End(string why)
    {
        Active = false;
        Partner = candidate = null;
        Why = why;
        inFor = gap = outFor = goneFor = For = 0f;
        hadLoop = false;
    }

    /// <summary> One frame. Returns true while intimate mode is on. </summary>
    public bool Step(in IntimateSeen seen, IntimatePhase phase, float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        if (!seen.Allowed)
        {
            if (Active)
                End("no longer allowed");
            candidate = null;
            inFor = gap = 0f;
            return false;
        }

        if (left)
        {
            // Out for a moment first: leaving with the plug still in does not begin it again at once.
            outFor = seen.In ? 0f : outFor + dt;
            if (outFor < LeftFor)
                return false;
            left = false;
            outFor = 0f;
        }

        if (!Active)
        {
            if (seen.In && seen.Partner != null && seen.PartnerHere)
            {
                if (!ReferenceEquals(seen.Partner, candidate))
                    (candidate, inFor) = (seen.Partner, 0f);
                inFor += dt;
                gap = 0f;
                if (inFor >= StartAfter)
                {
                    Active = true;
                    Partner = candidate;
                    Why = string.Empty;
                    outFor = goneFor = For = 0f;
                    hadLoop = seen.Loop;
                }
            }
            else if (candidate != null)
            {
                gap += dt;
                if (gap > GapMost)
                    (candidate, inFor, gap) = (null, 0f, 0f);
            }

            return Active;
        }

        For += dt;
        hadLoop |= seen.Loop;

        // The partner has to be drawn; a redraw is over long before it counts as gone.
        goneFor = seen.PartnerHere ? 0f : goneFor + dt;
        if (goneFor > GoneAfter)
        {
            End("the partner is gone");
            return false;
        }

        // In with somebody else now is out with this one: it ends, and begins anew with the other.
        // A climax plays out whatever happens meanwhile, and being out only counts from its end.
        var inNow = seen.In && ReferenceEquals(seen.Partner, Partner);
        outFor = inNow || phase is IntimatePhase.Build or IntimatePhase.Climax ? 0f : outFor + dt;
        if (phase is IntimatePhase.Build or IntimatePhase.Climax)
            return true;

        var limit = phase == IntimatePhase.After ? EndAfterClimax : hadLoop && !seen.Loop ? EndAfterLoop : EndAfter;
        if (outFor > limit)
            End(phase == IntimatePhase.After ? "out for a while after the climax" : hadLoop && !seen.Loop ? "the emote is over" : "out for a while");
        return Active;
    }
}

/// <summary>
/// The flow as it goes to the partner: one record of a live box (30 bytes, as a pet or a hold is), of a kind plugins
/// from before intimate mode skip, with the number where a pet's goes left at 0 so such a plugin never counts it.
/// The socket picked and its number sit in bytes 23 to 25, which plugins from before picks never read.
/// <code>
/// byte  0-3    0 (where a pet's number goes; must stay 0)
/// byte  4      16
/// byte  5      bit 0 on, bit 1 left; bit 2 knows Sync, bit 3 knows Line up; bit 4 knows the seven paces (1.1); bits 5-7 stay 0
/// bytes 6-7    ms since the last Sync press, 0 to 65535 (aged at write, as the climax's time is)
/// bytes 8-9    0
/// byte  10     pace step
/// byte  11     climax: 0 none, 1 on, 2 on and pressed by the sender
/// bytes 12-13  flow change number
/// byte  14     Sync press number: 0 for none, then 1 to 255
/// byte  15     0
/// bytes 16-19  climax in, ms
/// bytes 20-22  loop phase and length (written 0)
/// byte  23     socket picked
/// bytes 24-25  socket pick number
/// bytes 26-29  0 (27-28 must stay 0: a pet's age)
/// </code>
/// 0.20.x and socket-choice builds mask byte 5 with 3 and never read bytes 6-9 or 14-15, so the Sync bytes change
/// nothing for them; their records have 0 there, which reads as "does not know Sync or Line up, no press".
/// Before 1.1 a pace step above 4 made the whole record unreadable: such a partner is never sent one (see
/// <see cref="IntimatePace.OldTop"/>), and says so by leaving bit 4 of byte 5 at 0.
/// </summary>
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

    // Byte 5 above what it says: the sender's Entwine has Sync, Line up, and the seven paces.
    private const byte KnowsSyncBit = 4, KnowsLineUpBit = 8, KnowsMorePacesBit = 16;

    /// <summary> Where in its loop the sender's own animation is (0 to 255 for once round) and how long the loop is in hundredths of a second; 0 for no loop. </summary>
    public readonly record struct Loop(byte Phase, ushort Hundredths);

    public static void Write(Span<byte> record, Says says, in IntimateShared flow, Loop loop)
    {
        record[..Bytes].Clear();
        record[4] = Kind;
        record[5] = (byte)(((byte)says & 3) | (flow.KnowsSync ? KnowsSyncBit : 0) | (flow.KnowsLineUp ? KnowsLineUpBit : 0) | (flow.KnowsMorePaces ? KnowsMorePacesBit : 0));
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
    }

    /// <summary> Reads one record. False for any other kind, and for one that says what no flow can be. </summary>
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

        // A pick this plugin does not know (a later one may know more) is taken as no pick at all; the flow still counts.
        var socket = (SocketPick)record[23];
        var socketRev = BinaryPrimitives.ReadUInt16LittleEndian(record[24..]);
        if (socket > SocketPick.Anus)
            (socket, socketRev) = (SocketPick.None, (ushort)0);

        // Bits of byte 5 above the five known here are left unread: a later plugin may say more.
        says = (Says)(record[5] & 3);
        flow = new IntimateShared(BinaryPrimitives.ReadUInt16LittleEndian(record[12..]), step, record[11] != 0, record[11] != 0 ? climaxIn : 0, record[11] == 2, socket, socketRev,
            record[14], BinaryPrimitives.ReadUInt16LittleEndian(record[6..]), (record[5] & KnowsSyncBit) != 0, (record[5] & KnowsLineUpBit) != 0,
            (record[5] & KnowsMorePacesBit) != 0);
        loop = new Loop(record[20], BinaryPrimitives.ReadUInt16LittleEndian(record[21..]));
        return true;
    }
}

/// <summary>
/// Keeps the looping animations of two bodies in step by small changes of speed, never a jump: the one that follows
/// plays a little faster or slower until it is where the other is in the loop.
/// </summary>
internal static class LoopStep
{
    /// <summary> Two loops count as made for each other when they are as long as each other to within this, in seconds (one frame of an animation). </summary>
    public const float SameLength = 1f / 30f;

    /// <summary> How much faster or slower the one that follows plays at the most, and for how far behind it plays that much, in seconds. </summary>
    public const float TrimMost = 0.25f, TrimFullAt = 0.5f;

    /// <summary> How far apart counts as in step, in seconds: below this nothing is changed. </summary>
    public const float InStep = 1f / 60f;

    /// <summary> How far the one that leads is ahead in the loop, in seconds, the short way round: below 0 for behind. </summary>
    public static float Ahead(float leadTime, float followTime, float length)
    {
        if (!(length > 1e-3f))
            return 0f;

        var d = (leadTime - followTime) % length;
        if (d > 0.5f * length)
            d -= length;
        else if (d < -0.5f * length)
            d += length;
        return d;
    }

    /// <summary> What the one that follows multiplies its speed by this frame: 1 when in step or when the two loops are not made for each other. </summary>
    public static float Trim(float leadTime, float leadLength, float followTime, float followLength, float most = TrimMost)
    {
        if (!(leadLength > 1e-3f) || MathF.Abs(leadLength - followLength) > SameLength)
            return 1f;

        var ahead = Ahead(leadTime, followTime, leadLength);
        if (MathF.Abs(ahead) < InStep)
            return 1f;

        return 1f + Math.Clamp(ahead / TrimFullAt, -1f, 1f) * most;
    }
}
