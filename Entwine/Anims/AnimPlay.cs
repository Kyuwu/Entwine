using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> An animation that plays: who does what, and the one clock they all go by, so nobody can drift from the others.
/// Each frame call Step once, then Lay for every body right after its editor began. </summary>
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
    private readonly FacePose[] faces = Array.ConvertAll(new FacePose[Most], _ => new FacePose());
    private readonly double[] rounds = new double[Most];
    private readonly FittedMotion?[] mains = new FittedMotion?[Most];

    /// <summary> Where the movement somebody just came into from the way in would have been a frame ago; not a number in any other frame. </summary>
    private readonly float?[] before = new float?[Most];
    private readonly float[] heard = new float[Most];

    /// <summary> The furthest its clock was when something was last listened for: back of that nothing comes up (<see cref="Go"/>). </summary>
    private double heardTill = double.NegativeInfinity;
    private readonly List<(int Person, SoundCue Cue)> due = new();
    private readonly List<(int Person, EffectCue Cue)> dueEffects = new();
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

    /// <summary> After how many of its seconds everybody in it begins again together; 0 when they never do, as two loops that do not go into each other. </summary>
    public double Round { get; private set; }

    /// <summary> Somebody in it carries another, or their legs still walk from that: they are to be told of the steps (<see cref="Lay"/>). </summary>
    public bool Carries
    {
        get
        {
            foreach (var pose in poses)
            {
                if (pose.Carries)
                    return true;
            }

            return false;
        }
    }

    /// <summary> How much the legs of one of them walk now, 0 to 1, whatever the movement has them do. </summary>
    public float WalksOn(int person) => poses[person].Walks;

    /// <summary> What one of them does; null for nothing. </summary>
    public FittedMotion? MotionOf(int person) => poses[person].Motion;

    /// <summary> How much of the way into it somebody has gone, 0 to 1. </summary>
    public float Come(int person) => poses[person].Motion != null ? poses[person].Come : 0f;

    /// <summary> Plays an animation from its beginning, in place of what plays. Everybody goes there from how they are shown now. </summary>
    public void Start(IReadOnlyList<FittedMotion> cast, double? at = null)
    {
        // Before its beginning is the way in, for as long as the longest of theirs takes: all come into the movement together.
        // With a pair it is as far as both screens have it, which can be in the middle of that.
        var before = 0.0;
        for (var i = 0; i < cast.Count && i < Most; i++)
            before = Math.Min(before, -(cast[i].Lead?.Motion.Duration ?? 0f));
        clock = at is { } there ? double.IsFinite(there) ? Math.Max(there, -60.0) : 0.0 : before;

        Take(cast);
        due.Clear();
        dueEffects.Clear();
        Array.Fill(heard, float.NaN);
        heardTill = double.NegativeInfinity;
    }

    /// <summary> To another moment of it, at once on its clock and softly on the bodies, which take <paramref name="blend"/> seconds to get there. What sounds from there on is heard. </summary>
    public void Jump(double to, float blend)
    {
        if (people == 0 || !double.IsFinite(to))
            return;

        clock = heardTill = to;
        for (var i = 0; i < people; i++)
        {
            poses[i].Play(Wanted(i), blend);
            (before[i], heard[i]) = (null, Now(i));
            rounds[i] = mains[i] is { } main ? Math.Floor(clock / RoundOf(main.Motion, seconds, out _)) : 0;
        }
    }

    /// <summary> What comes up from this moment on is heard and shown, also where the clock was there before: for whoever let it go back and now has it go that way once more (the last thrust, where a pull-out is taken back: <see cref="LastThrust.WayInBegins"/>). </summary>
    public void HearAgain()
    {
        if (!(clock < heardTill))
            return;

        heardTill = clock;
        for (var i = 0; i < people; i++)
            heard[i] = poses[i].Motion != null ? Now(i) : float.NaN;
    }

    /// <summary> The effects that came up since they were last asked for, and who makes them. </summary>
    public void TakeEffects(List<(int Person, EffectCue Cue)> into)
    {
        into.AddRange(dueEffects);
        dueEffects.Clear();
    }

    /// <summary> Where somebody is in what they do now, in its own seconds, and whether a cue is of that. </summary>
    public bool TimeIn(int person, EffectCue cue, out float time)
    {
        time = Now(person);
        return poses[person].Motion is { } does && does.Motion.Effects.Count > 0 && System.Linq.Enumerable.Contains(does.Motion.Effects, cue);
    }

    /// <summary> The sounds that came up since they were last asked for, and who makes them. </summary>
    public void TakeSounds(List<(int Person, SoundCue Cue)> into)
    {
        into.AddRange(due);
        due.Clear();
    }

    /// <summary> What sounds as somebody's time goes on: every cue between where it was and where it is, also over the end of a round. One that comes in later than its beginning, as with a pair's
    /// clock, has not heard what was before that. </summary>
    private void Hear(int person, BoneMotion motion)
    {
        if (motion.Sounds.Count == 0 && motion.Effects.Count == 0)
            return;

        var now = Now(person);
        var was = float.IsNaN(heard[person]) ? now < 0.3f ? -1f : now - 0.01f : heard[person];

        // A little way back is no new round: what sounded there is not heard once more until it is past that again.
        if (now < was && was - now < motion.Duration * 0.5f)
            return;
        heard[person] = now;
        foreach (var cue in motion.Sounds)
        {
            if ((now >= was ? cue.At > was && cue.At <= now : cue.At > was || cue.At <= now) && due.Count < 64)
                due.Add((person, cue));
        }

        foreach (var cue in motion.Effects)
        {
            if ((now >= was ? cue.At > was && cue.At <= now : cue.At > was || cue.At <= now) && dueEffects.Count < 64)
                dueEffects.Add((person, cue));
        }
    }

    /// <summary> The same animation with the parts given out anew, made to measure for who has them now: goes on where it is. </summary>
    public void Swap(IReadOnlyList<FittedMotion> cast) => Take(cast);

    private void Take(IReadOnlyList<FittedMotion> cast)
    {
        people = Math.Min(cast.Count, Most);
        seconds = 0f;
        for (var i = 0; i < people; i++)
            seconds = MathF.Max(seconds, cast[i].Motion.Duration);
        Round = seconds;
        for (var i = 0; i < Most; i++)
        {
            mains[i] = i < people ? cast[i] : null;
            poses[i].Play(Wanted(i));
            if (i < people)
                everyday[i] = cast[i].Everyday;
            var fits = true;
            rounds[i] = i < people ? Math.Floor(clock / RoundOf(cast[i].Motion, seconds, out fits)) : 0;
            // Anything but a loop waits for the longest, so it begins again with that.
            if (!fits && cast[i].Motion.Loops)
                Round = 0.0;
        }
    }

    /// <summary> How long the way in takes to go over into the movement, in seconds. </summary>
    private const float LeadBlend = 0.2f;

    /// <summary> Everybody, or some of them, are still on the way into the movement. </summary>
    public bool Leads => clock < 0.0 && people > 0;

    /// <summary> What somebody does at this time: the way in before the beginning, and then the movement. One without a way in does the movement from the start. </summary>
    private FittedMotion? Wanted(int person) => mains[person] is { } main ? clock < 0.0 && main.Lead is { } lead ? lead : main : null;

    /// <summary> Where somebody is in what they do now, in its own seconds. Whose way in is shorter than the other's stands at the beginning of it until it is time. </summary>
    private float Now(int person)
    {
        if (poses[person].Motion is not { } fitted)
            return 0f;
        return !ReferenceEquals(fitted, mains[person]) ? Math.Clamp((float)clock + fitted.Motion.Duration, 0f, fitted.Motion.Duration) : TimeOf(fitted.Motion, seconds, clock);
    }

    /// <summary> Everybody goes back to what the game has them do. </summary>
    public void Stop()
    {
        people = 0;
        Array.Clear(mains);
        foreach (var pose in poses)
            pose.Play(null);
    }

    /// <summary> One of them goes back to that, or <paramref name="atOnce"/> without a way back, and the others go on by the same clock. </summary>
    public void Leave(int person, bool atOnce)
    {
        if (atOnce)
        {
            poses[person].Drop();
            faces[person].Drop();
        }
        else
            poses[person].Play(null);
    }

    /// <summary> Lets go of everybody at once, without a way back: the bodies are gone, or Entwine is. </summary>
    public void Drop()
    {
        people = 0;
        Array.Clear(mains);
        foreach (var pose in poses)
            pose.Drop();
        foreach (var face in faces)
            face.Drop();
    }

    /// <summary> Time goes on: <paramref name="dt"/> seconds of the world, <paramref name="speed"/> times as fast as it was made (the pace; 0 holds it still). Once a frame, before <see cref="Lay"/>. </summary>
    public void Step(float dt, float speed = 1f)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        Go(clock + dt * (float.IsFinite(speed) ? Math.Clamp(speed, 0f, Fastest) : 1f), dt);
    }

    /// <summary> The same, to this moment of it, which may be back of where it is (<see cref="LastThrust"/>). </summary>
    public void Go(double to, float dt)
    {
        var was = clock;
        if (double.IsFinite(to))
            clock = to;

        // Back on its clock nothing sounds or begins: not on the way back, and not once more on the way to where it was. Gone by what somebody is in, it would look like a round begun
        // anew where the way back goes over its end, and all of it would come up at once.
        var back = clock < heardTill;
        if (!back)
            heardTill = clock;
        for (var i = 0; i < Most; i++)
        {
            poses[i].Pass(dt);
            faces[i].Pass(dt);
            if (i < people && poses[i].Motion is { } does && Wanted(i) is { } wanted && !ReferenceEquals(does, wanted))
            {
                // The way in is over.
                poses[i].Play(wanted, LeadBlend);
                before[i] = wanted.Motion.Loops ? TimeOf(wanted.Motion, seconds, was) : 0f;
                (heard[i], rounds[i]) = (float.NaN, Math.Floor(clock / RoundOf(wanted.Motion, seconds, out _)));
            }

            if (!back && i < people && poses[i].Motion is { } sounding)
                Hear(i, sounding.Motion);
            if (i >= people || !ReferenceEquals(poses[i].Motion, mains[i]) || poses[i].Motion is not { Motion: { Loops: false } motion } fitted)
                continue;

            // One that does not end as it begins is over and begins again: softly.
            var round = RoundOf(motion, seconds, out _);
            var now = Math.Floor(clock / round);
            if (now != rounds[i])
                poses[i].Play(fitted, MathF.Min(AnimPose.BlendSeconds, (float)(0.4 * round)));
            rounds[i] = now;
        }
    }

    /// <summary> Lays somebody's part on their body, right after its editor began. False when nothing was laid: then the game's own pose is shown. <paramref name="apart"/>: how far off the user set them by
    /// hand. <paramref name="slide"/>: how much further off it is all drawn for now, in the world, in metres (<see cref="LastThrust.Slide"/>). <paramref name="steps"/>: of whoever walks. </summary>
    public bool Lay(int person, PoseEditor editor, in LineUpOffset apart = default, Vector3 slide = default, Strides? steps = null)
    {
        var pose = poses[person];
        var flowsFrom = before[person] ?? float.NaN;
        before[person] = null;
        return pose.Lay(editor, Now(person), apart, slide, flowsFrom, steps);
    }

    /// <summary> What a posing tool has otherwise on somebody's body (<see cref="AnimPose.Edits"/>). </summary>
    public (int Count, string Most, float Degrees) EditsOn(int person) => poses[person].Edits;

    /// <summary> Tells the engine what a body is shown in this frame. "waits": it stands still and nothing has begun, so its faces wait too.
    /// "still": it stands still, whatever has begun. </summary>
    public void Tell(int person, Member member, bool laid, bool waits = false, bool still = false)
    {
        var motion = laid ? poses[person].Motion?.Motion : null;
        (member.Laid, member.Animated, member.Everyday, member.Waits, member.Still) = (laid, motion != null, laid && everyday[person], motion != null && waits, motion != null && (still || waits));
        member.FaceCue = motion is { Faces.Count: > 0 } && !waits ? ClipFaces.At(motion.Faces, Now(person)) : string.Empty;
    }

    /// <summary> Lays the face a mod made for this movement on somebody, once their body is laid and it was told (<see cref="Tell"/>). One of their own wins, and so does all
    /// that Entwine does to a face. </summary>
    public void Face(int person, PoseEditor editor, Member member)
    {
        var moves = member is { Animated: true, Waits: false } ? poses[person].Motion?.Motion.Moves : null;
        var now = Now(person);
        (member.FaceMoves, member.FaceMoved) = (moves != null, moves?.At(now, lips: false) != null);
        var react = member.React;
        var kept = (1f - MathF.Max(member.KissFace, member.KissEyes)) * (1f - react.Peak) * (1f - react.Held) * (1f - react.Face) * (1f - LinkEngine.SpentFace(member));
        faces[person].Lay(editor, member.OwnFace ? null : moves, now, Math.Clamp(kept, 0f, 1f), 1f - LinkEngine.MouthFilled(member));
    }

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
