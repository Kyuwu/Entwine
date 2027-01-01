using System;
using Entwine.Deform;

namespace Entwine.Sound;

/// <summary> How somebody sounds, as its player set it: how much they say, how intense it is, and whether it goes by the thrusts or keeps a mood of its own. All from 0 to
/// 1; "Much" in the middle is one moan for each thrust. </summary>
internal readonly record struct VoiceWays(float Much, float Intense, bool ByVibe)
{
    public static readonly VoiceWays Usual = new(0.5f, 0.5f, false);

    /// <summary> What somebody else's computer or a file says is not always a number. </summary>
    public static float Sane(float one) => float.IsFinite(one) ? Math.Clamp(one, 0f, 1f) : 0.5f;
}

/// <summary> The mood of an animation, by the faces it asks for: the two are smiling, or it is a lot. </summary>
internal static class FaceMood
{
    /// <summary> From -1 for tender over 0 for nothing said to 1 for wild. </summary>
    public static float Of(string face)
    {
        if (face.Length == 0)
            return 0f;
        foreach (var (word, mood) in Moods)
        {
            if (face.Contains(word, StringComparison.OrdinalIgnoreCase))
                return mood;
        }

        return 0f;
    }

    private static readonly (string Word, float Mood)[] Moods =
    [
        ("wrysmile", 0f), ("smile", -1f), ("relie", -0.8f), ("kiss", -1f), ("sigh", -0.5f), ("bow", -0.5f), ("grin", 0f),
        ("ouch", 1f), ("clench", 1f), ("cry", 0.8f), ("pant", 0.8f), ("bad", 0.5f), ("freeze", 0.5f), ("surprise", 0.4f), ("bossy", 0.3f), ("worry", 0.2f),
    ];
}

/// <summary> The voice of a round: when a moan is due, and how worked up it is. By the thrusts each one that lands has its moan, over before the next, now and then two where there is time for them.
/// By its vibe it talks for a while, in the order the performance was recorded, and then it breathes for a while. </summary>
internal sealed class MoanBeat(uint seed = 0)
{
    /// <summary> How long after a round begins the first one may come, in seconds; and how long it sighs after a climax, and takes to calm down. </summary>
    public const float FirstAfter = 0.8f, SighsFor = 7f, CalmsIn = 6f;

    /// <summary> How long before the climax begins it holds its breath, in seconds: nothing plays over the first pulse. </summary>
    public const float HoldsFor = 0.35f;

    /// <summary> How much of the time it says something, as a share, at "How much" all the way down and all the way up. </summary>
    public const float LeastShare = 0.06f, MostShare = 0.9f;

    /// <summary> How loud the softest moan of the user's own files is, as a share of the loudest. Entwine's own voices go by Heat themselves (SoundRecipes.Moan). </summary>
    public const float Softest = 0.6f;

    /// <summary> How long a pause may be, in seconds, and how long it takes to follow a change of pace. </summary>
    public const float LeastPause = 0.7f, MostPause = 11f, Follows = 3.5f;

    /// <summary> How long before it lands a thrust is known, in seconds: the sound card is handed everything that much ahead, and a landing is told a moment late. </summary>
    public const float Ahead = 0.17f;

    /// <summary> With no stroke for this long, in seconds, there is nothing to moan for by the thrusts. </summary>
    private const float StillAfter = 3f;

    /// <summary> By the thrusts: how much more worked up one of a few is than those before it, at a slow pace; and from how much time between two thrusts there may be a second
    /// moan, in seconds, at "How much" all the way down and up. </summary>
    private const float Accent = 0.24f, TwiceLeast = 0.8f, TwiceMost = 0.45f;

    private readonly StrokePace pace = new();
    private float owes = 1f, toNext, second = -1f, warmth, accent, room;
    private int inRow, plain = 2;
    private bool twice, wasTwice, one, wasEach;
    private float wait = FirstAfter, playing, felt, sinceStroke, sinceEnter = 6f, until = float.MaxValue, owed;
    private int left;
    private bool coming, holds, came, gasped, on;
    private Chances random = new((seed != 0 ? seed * 0x9E3779B1u : (uint)Random.Shared.Next(1, int.MaxValue)) | 1u);

    /// <summary> How worked up it is, 0 to 1: which of the performances it is heard from, and how loud. </summary>
    public float Heat => Math.Clamp(warmth + accent, 0f, 1f);

    /// <summary> As its player set it; and the mood of the animation's face, -1 for tender to 1 for wild. </summary>
    public VoiceWays Ways = VoiceWays.Usual;
    public float Mood;

    /// <summary> Something goes on in this body or at it: by its vibe it may speak without a stroke then, else never. </summary>
    public bool Stirs = true;

    /// <summary> What goes on has no thrusts to it, as fingers alone: also by the thrusts it speaks without one then, fairly calm. </summary>
    public bool Plays;

    /// <summary> Whose mouth it is: where it is in each performance, and what it said last. </summary>
    public Speaker Mouth { get; } = new(seed);

    /// <summary> Entwine's own voice, not the user's files: it also gasps at going in, and sighs after a climax. </summary>
    public bool Own;

    /// <summary> The one who gives: only heard as the climax begins. Two who moan all along are two voices that go back and forth. </summary>
    public bool Shy;

    public bool Speaks => playing > 0f;
    public bool Came => came;
    public bool Coming => coming;
    public bool Over { get; private set; }

    /// <summary> How long the moan that is due may be, in seconds: one of the build-up is over before the first pulse of the climax, the second of two before the next thrust.
    /// And how long it is best to be (SoundLayer.Room). </summary>
    public float Fits => Extra ? MathF.Min(until, toNext - 0.05f) : until;
    public float Room => room;

    /// <summary> It is the second moan to one thrust. </summary>
    public bool Extra => second == 0f;

    /// <summary> Each thrust has its moan: not by its vibe, and not with fingers alone, which have none. </summary>
    private bool EachThrust => !Ways.ByVibe && !Plays;

    /// <summary> It goes on with the performance from the one before it; else it takes up another piece of it. And how this run is said: one number from 0 to 1 for all of it. </summary>
    public bool GoesOn { get; private set; }
    public float Tone { get; private set; } = 0.5f;

    /// <summary> The same mouth makes another sound for so many seconds, as a gag: nothing is said over it, nor right after. </summary>
    public void Hold(float seconds) => (playing, wait, left, second) = (MathF.Max(playing, seconds), MathF.Max(wait, seconds + (EachThrust ? 0f : 0.3f)), 0, -1f);

    /// <summary> What it is saying is cut short, as there is no more reason for it. </summary>
    public void Stop() => (playing, left, owed, second, inRow) = (0f, 0, 0f, -1f, 0);

    public void Reset()
    {
        pace.Reset();
        (wait, playing, felt, sinceStroke, sinceEnter, until, owed, left) = (FirstAfter, 0f, 0f, 0f, 6f, float.MaxValue, 0f, 0);
        (coming, holds, came, gasped, on, Over, GoesOn, warmth, Tone) = (false, false, false, false, false, false, false, 0f, 0.5f);
        (owes, toNext, second, accent, room, inRow, plain, twice, wasTwice, one) = (1f, 0f, -1f, 0f, 0f, 0, 2, false, false, false);
    }

    /// <summary> Once a frame with how hard a stroke landed in it (0 for none), whether a climax pulses, where the round is and whether it just went in: how loud a moan to play now, or 0. "waits":
    /// the other one is heard just now. "feels": there is something in this body for strokes to be felt. "told": a thrust is to be heard from now on, null where only "hard" tells it. </summary>
    public float Step(float hard, bool climax, float dt, in IntimateTimes times = default, bool wentIn = false, bool waits = false, bool feels = true, bool? told = null)
    {
        dt = float.IsFinite(dt) ? MathF.Max(dt, 0f) : 0f;
        hard = float.IsFinite(hard) ? Math.Clamp(hard, 0f, 1f) : 0f;
        if (!feels)
            (hard, wentIn, owed, left, second) = (0f, false, 0f, 0, -1f);
        toNext -= dt;

        // Gone over to the thrusts, the rest it was to take by its vibe does not count.
        if (EachThrust && !wasEach)
            wait = MathF.Min(wait, FirstAfter);
        wasEach = EachThrust;
        (wait, playing, sinceEnter) = (MathF.Max(0f, wait - dt), MathF.Max(0f, playing - dt), sinceEnter + dt);
        var foretold = pace.Step(hard > 0f, dt, Ahead);
        var lands = feels && (told ?? foretold);
        Warm(hard, dt, times);
        came &= coming || Over;

        var first = coming && times.StageTime < PulseCues.IntoClimax[0] + 0.3f;
        if ((Shy || waits) && !(climax && first))
            return 0f;
        if (climax && playing <= 0f)
        {
            on = false;
            return Now(came, full: true);
        }

        if (coming || Over)
            (left, second, inRow) = (0, -1f, 0);
        if (coming || holds || playing > (EachThrust && lands ? 0.05f : 0f))
        {
            owed = 0f;
            return 0f;
        }

        // A gasp that found nothing to play, as while the voice is still being read, is owed for a moment.
        owed = wentIn && sinceEnter >= 6f ? 1f : MathF.Max(0f, owed - dt);
        if (Own && owed > 0f)
        {
            (gasped, on) = (true, false);
            return Now(false);
        }

        if (Over)
            return Own && came && wait <= 0f && times.StageTime < SighsFor ? Now(true) : 0f;

        if (EachThrust)
            return feels ? WithThrust(lands, hard > 0f, dt) : 0f;

        // Only a new run begins with a thrust, where there are any.
        var thrusts = lands || sinceStroke < StillAfter;
        if (!feels || (!thrusts && !((Plays || Ways.ByVibe && Own) && Stirs)) || (left <= 0 && wait > 0f) || (thrusts && !lands && !(Ways.ByVibe && left > 0)))
            return 0f;

        on = left > 0;
        if (!on)
        {
            left = Own ? Math.Max(1, (int)(Run() + 0.5f)) : 1;
            Tone = Chance();
        }

        left--;
        return Now(on);
    }

    /// <summary> By the thrusts: with each that is heard one moan, and now and then a second right after it. With less than the half of "How much" some have none, as regularly as it goes. </summary>
    private float WithThrust(bool lands, bool landed, float dt)
    {
        if (!lands)
        {
            // The second of two: only as long as it is over before the next thrust.
            if (second < 0f)
                return 0f;
            second = MathF.Max(second - dt, 0f);
            if (second > 0f)
                return 0f;
            if (toNext < 0.2f)
            {
                second = -1f;
                return 0f;
            }

            return Now(true);
        }

        second = -1f;
        if (wait > 0f)
            return 0f;
        owes += MathF.Max(Math.Clamp(2f * Ways.Much, 0.12f, 1f), building);
        if (owes < 1f)
        {
            inRow = 0;
            return 0f;
        }

        // How long there is to the next one; from one that landed on, as that one is told ahead.
        owes = MathF.Min(owes - 1f, 1f);
        var known = landed ? pace.Next : pace.Then;
        toNext = known > 0f ? MathF.Max(known - (landed ? Ahead : 0f), 0.12f) : pace.Usual;
        twice = Own && known >= TwiceLeast + (TwiceMost - TwiceLeast) * Ways.Much && !wasTwice && Chance() < 0.6f * (Ways.Much - 0.3f);
        (wasTwice, one) = (twice, true);
        room = twice ? 0.45f * toNext : MathF.Max(toNext - 0.02f, 0.1f);

        // One of a few is a bigger one, most of all at a slow pace; a quick one has its ups and downs from the performance.
        accent = --plain <= 0 ? Accent * (1f - pace.Pace) : 0f;
        if (plain <= 0)
            plain = 2 + (int)(2.99f * Chance());

        // So many in a row are said alike and go on from each other; then it takes up another piece of the performance.
        var goes = inRow > 0;
        if (!goes)
            (inRow, Tone) = (5 + (int)(4.99f * Chance()), Chance());
        inRow--;
        return Now(goes);
    }

    /// <summary> A moan of this length began, 0 where nothing could play. </summary>
    public void Played(float seconds)
    {
        var gasp = gasped;
        if (gasped)
        {
            gasped = false;
            if (seconds <= 0f)
                return;
            (owed, sinceEnter) = (0f, 0f);
        }

        // Only what was heard counts: a body with no voice leaves the sighs to the other one.
        came |= coming && seconds > 0f;
        said = on ? said + seconds : seconds;
        playing = MathF.Max(seconds, 0f);
        if (seconds <= 0f)
            left = 0;

        // Moan-moan: with a short breath between, a little longer the slower it goes. Else the next one comes with the next thrust; after a long file of the user's own it rests first.
        if (one || second == 0f || gasp && EachThrust)
        {
            second = one && twice && seconds > 0f ? 0.04f + 0.05f * Chance() + 0.03f * toNext : -1f;
            (one, twice, wait) = (false, false, !Own && seconds > MathF.Max(1.2f, 1.5f * toNext) ? seconds + Pause() : 0f);
            return;
        }

        // By its vibe the next one comes as it was performed, with hardly a breath between; after a run it rests, as long as how much it says leaves.
        wait = left > 0 ? 0f : playing + (coming || Over ? 0.4f + 1.1f * Chance() : Pause());
        if (left > 0 && Ways.ByVibe)
            playing += 0.04f + 0.14f * Chance();
    }

    private float said;

    /// <summary> How much of the time it says something now, as a share. </summary>
    private float Share
    {
        get
        {
            var share = LeastShare + (MostShare - LeastShare) * MathF.Pow(Math.Clamp(Ways.Much, 0f, 1f), 1.4f);
            return Math.Clamp(Ways.ByVibe ? share : share * (0.55f + 0.75f * Drive) + 0.25f * building, 0.05f, 0.95f);
        }
    }

    /// <summary> How many in a row: a few, more where it says much, and never the same number. </summary>
    private float Run() => (1.2f + 6.5f * Share * Share) * (0.6f + 0.8f * Chance());

    private float Pause() => Math.Clamp(MathF.Max(said, 0.5f) * (1f - Share) / Share * (0.6f + 0.8f * Chance()), LeastPause * (1f - Share), MostPause);

    /// <summary> How hard it is taken, 0 to 1: by how quickly the strokes come and by how hard they land. </summary>
    private float Drive => MathF.Max(0.6f * pace.Pace + 0.4f * felt, Plays && Stirs ? 0.4f : 0f);

    private float building;

    /// <summary> It speaks now. "goes": it goes on from the one before it. "full": as loud as it gets, whatever its Heat. </summary>
    private float Now(bool goes, bool full = false)
    {
        if (!one)
            (room, accent) = (0f, 0f);
        GoesOn = goes;
        return Own || full ? 1f : Softest + (1f - Softest) * Heat;
    }

    private void Warm(float hard, float dt, in IntimateTimes times)
    {
        sinceStroke += dt;
        if (hard > 0f)
            (felt, sinceStroke, sinceEnter) = (felt + (hard - felt) * 0.35f, 0f, 0f);

        coming = times.Phase == IntimatePhase.Climax;
        Over = times.Phase == IntimatePhase.After;
        var along = times.StageLength > 0f ? Math.Clamp(times.StageTime / times.StageLength, 0f, 1f) : 0f;
        var builds = times.Phase == IntimatePhase.Build || times is { Phase: IntimatePhase.Flow, Leading: true };
        building = builds ? 0.4f + 0.6f * along : 0f;
        until = builds ? MathF.Max(0f, times.StageLength - times.StageTime + PulseCues.IntoClimax[0] - 0.05f) : float.MaxValue;
        holds = builds && times.StageLength - times.StageTime < HoldsFor;

        // By the thrusts the slider moves all of it up or down; by its vibe it is the slider. The face of the animation tips it a little.
        var usual = Ways.ByVibe ? Ways.Intense : 0.08f + 0.72f * Drive + 0.9f * (Ways.Intense - 0.5f);
        var goal = coming ? 1f : Over ? 0f : Math.Clamp(usual + 0.1f * Math.Clamp(Mood, -1f, 1f), 0f, 1f);
        if (builds)
            goal = MathF.Max(goal, MathF.Min(goal + 0.45f * building, 1f));
        var takes = coming ? 0.4f : Over ? CalmsIn : builds ? 1f : Follows;
        warmth = Math.Clamp(warmth + (goal - warmth) * (1f - MathF.Exp(-dt / takes)), 0f, 1f);
    }

    /// <summary> A number from 0 to 1, by chance. </summary>
    public float Chance() => random.Share();
}
