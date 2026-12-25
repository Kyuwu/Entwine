using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary>
/// An animation that plays: who does what, and the one clock they all go by. Nobody can drift from the others, however fast or slowly it is let run, because there is nothing else that
/// says how far anybody is.
/// <para> Each frame: <see cref="Step"/> once, then <see cref="Lay"/> for every body right after its editor began. What a body plays then is what the animation has it do for all
/// that comes after, as if the game had played it as a loop. </para>
/// With the gate held; makes nothing new in a frame.
/// </summary>
internal sealed class AnimPlay
{
    /// <summary> The most people one animation is for. </summary>
    public const int Most = 8;

    /// <summary> Two lengths of which one goes into the other this nearly are meant to: so much of the longer one may be over or missing. </summary>
    private const float Nearly = 0.06f;

    /// <summary> What is over sooner than this and does not go round is a pose, in seconds. </summary>
    private const float Still = 0.2f;

    /// <summary> How many times as fast as it was made it runs at the most. </summary>
    private const float Fastest = 4f;

    private readonly AnimPose[] poses = MakePoses();
    private readonly double[] rounds = new double[Most];
    private readonly bool[] everyday = new bool[Most];
    private int people;
    private double clock;
    private float seconds;

    private static AnimPose[] MakePoses()
    {
        var made = new AnimPose[Most];
        for (var i = 0; i < Most; i++)
            made[i] = new AnimPose();
        return made;
    }

    /// <summary> Something plays: not over yet and not stopped. </summary>
    public bool Playing => people > 0;

    /// <summary> Somebody is still shown in it, if only on the way back. </summary>
    public bool Shows
    {
        get
        {
            foreach (var pose in poses)
            {
                if (pose.Shows)
                    return true;
            }

            return false;
        }
    }

    /// <summary> The same for one of them. </summary>
    public bool ShowsOn(int person) => poses[person].Shows;

    /// <summary> How long it is, by the longest part; how long it has run, in its own seconds; and how many people are in it. </summary>
    public float Seconds => seconds;
    public double Clock => clock;
    public int People => people;

    /// <summary> What one of them does; null for nothing. </summary>
    public FittedMotion? MotionOf(int person) => poses[person].Motion;

    /// <summary> How much of the way into it somebody has gone, 0 to 1. </summary>
    public float Come(int person) => poses[person].Motion != null ? poses[person].Come : 0f;

    /// <summary> Plays an animation from its beginning, in place of what plays. Everybody goes there from how they are shown now. </summary>
    public void Start(IReadOnlyList<FittedMotion> cast, double at = 0)
    {
        clock = double.IsFinite(at) && at > 0 ? at : 0;
        Take(cast);
    }

    /// <summary> The same animation with the parts given out anew, made to measure for who has them now: goes on where it is. </summary>
    public void Swap(IReadOnlyList<FittedMotion> cast) => Take(cast);

    private void Take(IReadOnlyList<FittedMotion> cast)
    {
        people = Math.Min(cast.Count, Most);
        seconds = 0f;
        for (var i = 0; i < people; i++)
            seconds = MathF.Max(seconds, cast[i].Motion.Duration);
        for (var i = 0; i < Most; i++)
        {
            poses[i].Play(i < people ? cast[i] : null);
            if (i < people)
                everyday[i] = cast[i].Everyday;
            rounds[i] = i < people ? Math.Floor(clock / RoundOf(cast[i].Motion, seconds, out _)) : 0;
        }
    }

    /// <summary> Everybody goes back to what the game has them do. </summary>
    public void Stop()
    {
        people = 0;
        foreach (var pose in poses)
            pose.Play(null);
    }

    /// <summary> Lets go of everybody at once, without a way back: the bodies are gone, or Entwine is. </summary>
    public void Drop()
    {
        people = 0;
        foreach (var pose in poses)
            pose.Drop();
    }

    /// <summary> Time goes on: <paramref name="dt"/> seconds of the world, <paramref name="speed"/> times as fast as it was made (the pace; 0 holds it still). Once a frame, before <see cref="Lay"/>. </summary>
    public void Step(float dt, float speed = 1f)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        clock += dt * (float.IsFinite(speed) ? Math.Clamp(speed, 0f, Fastest) : 1f);
        for (var i = 0; i < Most; i++)
        {
            poses[i].Pass(dt);
            if (i >= people || poses[i].Motion is not { Motion: { Loops: false } motion } fitted)
                continue;

            // One that does not end as it begins is over and begins again: softly.
            var round = RoundOf(motion, seconds, out _);
            var now = Math.Floor(clock / round);
            if (now != rounds[i])
                poses[i].Play(fitted, MathF.Min(AnimPose.BlendSeconds, (float)(0.4 * round)));
            rounds[i] = now;
        }
    }

    /// <summary> Lays somebody's part on their body, right after its editor began. False when nothing was laid: then the game's own pose is shown. </summary>
    public bool Lay(int person, PoseEditor editor)
    {
        var pose = poses[person];
        return pose.Lay(editor, pose.Motion is { } fitted ? TimeOf(fitted.Motion, seconds, clock) : 0f);
    }

    /// <summary> Tells the engine what a body is shown in this frame, after it was laid or was not. </summary>
    public void Tell(int person, Member member, bool laid)
        => (member.Laid, member.Animated, member.Everyday) = (laid, laid && poses[person].Motion != null, laid && everyday[person]);

    /// <summary> How long somebody takes until they begin again, on a clock on which the longest part of all takes <paramref name="longest"/> seconds. One that goes into that nearly a whole number
    /// of times is <paramref name="fits"/>: it is let run that little bit faster or slower, so that all begin together again. </summary>
    private static double RoundOf(BoneMotion motion, float longest, out bool fits)
    {
        fits = true;
        if (motion.Duration <= 0f || longest <= 0f || !motion.Loops && motion.Duration < Still)
            return double.PositiveInfinity;

        var times = Math.Max(MathF.Round(longest / motion.Duration), 1f);
        fits = MathF.Abs(times * motion.Duration - longest) <= Nearly * longest;
        // Otherwise a loop goes round at its own pace, and anything else waits at its end for the longest.
        return fits ? (double)longest / times : motion.Loops ? motion.Duration : longest;
    }

    /// <summary> How far somebody is in their own movement, in its seconds, when the clock of all is at <paramref name="clock"/>. </summary>
    public static float TimeOf(BoneMotion motion, float longest, double clock)
    {
        var round = RoundOf(motion, longest, out var fits);
        if (double.IsInfinity(round))
            return 0f;

        var into = clock - Math.Floor(clock / round) * round;
        return (float)Math.Min(fits ? into * (motion.Duration / round) : into, motion.Duration);
    }
}
