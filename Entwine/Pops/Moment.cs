using System;
using System.Collections.Generic;

namespace Entwine.Pops;

/// <summary> A moment of a round or an animation at which a moodle or an effect of the user's own may come. Saved by these names. </summary>
[Flags]
internal enum Moment : ushort
{
    None = 0,
    Vagina = 1 << 0,
    Anus = 1 << 1,
    Mouth = 1 << 2,
    Thrusting = 1 << 3,
    Close = 1 << 4,
    Climax = 1 << 5,
    PulledOut = 1 << 6,
    Full = 1 << 7,
    Resting = 1 << 8,
}

/// <summary> Every moment there is, as the page lists them, and what is saved for them. </summary>
internal static class Moments
{
    /// <summary> What the id of an effect of a moment begins with: no key has such an id. </summary>
    public const string IdPrefix = "moment.";

    /// <summary> How many places there are. </summary>
    public const int PlacesCount = 3;

    /// <summary> Where it is, and how far the two are: of each only one goes on after the other. </summary>
    public const Moment Places = Moment.Vagina | Moment.Anus | Moment.Mouth, Stages = Moment.Close | Moment.Climax | Moment.Resting;

    /// <summary> Each one: what it is saved by, its name and when it is. </summary>
    public static readonly (Moment Is, string Key, string Name, string When)[] All =
    [
        Of(Moment.Vagina, "In the vagina", "While something is in a vagina: in yours, or you in theirs."),
        Of(Moment.Anus, "In the anus", "While something is in an anus: in yours, or you in theirs."),
        Of(Moment.Mouth, "In the mouth", "While something is in a mouth: in yours, or you in theirs. Not at a kiss."),
        Of(Moment.Thrusting, "Thrusting starts", "From the second thrust on, until they stop."),
        Of(Moment.Close, "Close", "The lead-up, until it comes: after one of you pressed Climax, or it began by itself."),
        Of(Moment.Climax, "Climax", "While it comes."),
        Of(Moment.PulledOut, "Pulled out", "While it is kept out after it was in: pulled out to cum, or with Outside on the menu."),
        Of(Moment.Full, "Full", "While your vagina or anus holds cum. A plug keeps it in."),
        Of(Moment.Resting, "Resting after", "After the climax, until you go on or the round is over."),
    ];

    private static (Moment, string, string, string) Of(Moment moment, string name, string when) => (moment, moment.ToString(), name, when);

    /// <summary> Those of a saved list that can be used, each by the name of a moment there is; never null. </summary>
    internal static Dictionary<string, KeyPop> Sanitize(Dictionary<string, KeyPop>? saved)
    {
        var picks = new Dictionary<string, KeyPop>(StringComparer.Ordinal);
        foreach (var (_, key, _, _) in All)
        {
            if (saved?.GetValueOrDefault(key) is { } one && KeyPop.SanitizeAll([one]) is [var sound])
                picks[key] = sound;
        }

        return picks;
    }
}

/// <summary> Which moments are on, by what is seen in each frame: one has to last a little before it counts, and be gone a little before it is over. </summary>
internal sealed class MomentWatch
{
    /// <summary> How long that is, in seconds: nothing flickers as a stroke slips out for a moment. </summary>
    public const float Begins = 0.3f, Ends = 1f;

    /// <summary> A frame counts for no more than this, in seconds: after a long one nothing begins at once. </summary>
    private const float LongestFrame = 0.1f;

    private readonly float[] there = new float[Moments.All.Length], gone = new float[Moments.All.Length];

    public Moment On { get; private set; }

    public void Clear()
    {
        On = Moment.None;
        Array.Clear(there);
        Array.Clear(gone);
    }

    /// <summary> Once a frame with those that are there in it. Gives the ones that begin now. </summary>
    public Moment Step(Moment seen, float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, LongestFrame) : 0f;
        var begun = Moment.None;
        for (var i = 0; i < there.Length; i++)
        {
            var one = Moments.All[i].Is;
            if ((seen & one) != 0)
            {
                (there[i], gone[i]) = (there[i] + dt, 0f);
                if (there[i] >= Begins && (On & one) == 0)
                    begun |= one;
            }
            else if ((gone[i] += dt) >= Ends)
            {
                there[i] = 0f;
                On &= ~one;
            }
        }

        On |= begun;

        // Another place, or the next stage: the one before ends with it, if it is not there any more.
        foreach (var group in (ReadOnlySpan<Moment>)[Moments.Places, Moments.Stages])
        {
            if ((begun & group) != 0)
                End(On & group & ~seen);
        }

        return begun;
    }

    private void End(Moment over)
    {
        On &= ~over;
        for (var i = 0; i < there.Length; i++)
        {
            if ((over & Moments.All[i].Is) != 0)
                there[i] = 0f;
        }
    }
}

/// <summary> Whether strokes go on: from the second one on, until none came for clearly longer than they were apart. One push is no thrusting. </summary>
internal sealed class StrokesGoOn
{
    /// <summary> How long they are waited for at the least and at the most, in seconds, and how much slower the next may be. </summary>
    public const float Least = 1.5f, Most = 5f;
    private const float Slower = 1.6f;

    private float since = float.MaxValue, waits;

    public void Clear() => (since, waits) = (float.MaxValue, 0f);

    /// <summary> What went on there goes on here: its last stroke counts as one of these. </summary>
    public void GoesOnFrom(StrokesGoOn other) => since = MathF.Min(since, other.since);

    /// <summary> Once a frame; "lands": a stroke was at its deepest in it. </summary>
    public bool Step(bool lands, float dt)
    {
        since += MathF.Max(dt, 0f);
        if (lands)
            (waits, since) = (since <= Most ? Math.Clamp(since * Slower, Least, Most) : 0f, 0f);
        else if (since > waits)
            waits = 0f;
        return waits > 0f;
    }
}

/// <summary> The same for every place at once: first those in the user's own body, then those of the user in somebody else's. Each goes by its own strokes. </summary>
internal sealed class StrokesByPlace
{
    private readonly StrokesGoOn[] places = Array.ConvertAll(new int[Moments.PlacesCount * 2], static _ => new StrokesGoOn());

    public void Clear() => Array.ForEach(places, static place => place.Clear());

    /// <summary> Once a frame: where a stroke lands in it, and where nothing goes to at all. True while strokes go on anywhere. </summary>
    public bool Step(ReadOnlySpan<bool> lands, ReadOnlySpan<bool> left, float dt)
    {
        // From one place to another they are the same strokes: the first one there follows the last one where it was.
        for (var i = 0; i < places.Length; i++)
        {
            for (var j = 0; lands[i] && j < places.Length; j++)
            {
                if (left[j] && i / Moments.PlacesCount == j / Moments.PlacesCount)
                    places[i].GoesOnFrom(places[j]);
            }
        }

        var goOn = false;
        for (var i = 0; i < places.Length; i++)
            goOn |= places[i].Step(lands[i], dt);
        return goOn;
    }
}

/// <summary> Whether something counts as in each of the places, in the same order. Slow strokes may be all the way out for a while: a place waits for the next one. </summary>
internal sealed class PlacesLast
{
    private readonly float[] outFor = new float[Moments.PlacesCount * 2];

    public PlacesLast() => Clear();

    public void Clear() => Array.Fill(outFor, StrokesGoOn.Most);

    /// <summary> Once a frame: where something is in, where somebody's plug goes to, and the moments that are on. Only one that is on waits: what slips in once is none. </summary>
    public Moment Step(ReadOnlySpan<bool> isIn, ReadOnlySpan<bool> goesTo, Moment on, float dt)
    {
        var seen = Moment.None;
        for (var i = 0; i < outFor.Length; i++)
        {
            var place = (Moment)(1 << (i % Moments.PlacesCount));
            outFor[i] = isIn[i] ? 0f : goesTo[i] ? outFor[i] + MathF.Max(dt, 0f) : StrokesGoOn.Most;
            if (isIn[i] || ((on & place) != 0 && outFor[i] < StrokesGoOn.Most))
                seen |= place;
        }

        return seen;
    }
}
