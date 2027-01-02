using System;
using System.Collections.Generic;

namespace Entwine.Pops;

/// <summary> A moodle Entwine put on for a moment and did not take off yet. It is in the settings, so it goes after a crash too. </summary>
public sealed class WornMoodle
{
    public Guid Moodle { get; set; }

    /// <summary> The character who has it on. </summary>
    public string Who { get; set; } = string.Empty;

    /// <summary> Those that make sense, each once; never null. </summary>
    internal static List<WornMoodle> SanitizeAll(List<WornMoodle>? saved)
    {
        var all = new List<WornMoodle>();
        foreach (var one in saved ?? [])
        {
            if (one is { Who.Length: > 0 } && one.Moodle != Guid.Empty && !all.Exists(other => other.Moodle == one.Moodle && other.Who == one.Who))
                all.Add(one);
        }

        return all;
    }
}

/// <summary> Puts moodles on while they are wanted and takes them off after, only those it put on itself. On the game's main thread. </summary>
internal sealed class MomentMoodles(IMoodles moodles)
{
    /// <summary> How long it waits before it asks again for what could not be taken off, in seconds: Moodles may be away. </summary>
    public const float AsksAgain = 5f;

    /// <summary> The wanted ones it has seen to already: what happens to them after that is the user's doing. </summary>
    private readonly HashSet<Guid> seenTo = new();
    private float waits;

    /// <summary> One that should be on and did not go on: once each time it is wanted. </summary>
    public Action<Guid>? NotTaken { get; init; }

    /// <summary> Once a frame with those wanted on this character now, and what it put on so far. Says whether one was added to that list, and whether one left it. </summary>
    public (bool On, bool Off) Step(HashSet<Guid> wanted, List<WornMoodle> worn, string who, float dt)
    {
        var (on, off) = (false, false);
        waits = MathF.Max(0f, waits - dt);
        for (var i = worn.Count - 1; i >= 0 && waits <= 0f; i--)
        {
            var one = worn[i];
            if (one.Who != who || wanted.Contains(one.Moodle))
                continue;

            // Taken off by hand, or over by itself: there is nothing left to do.
            if (moodles.IsOn(one.Moodle) != false && !moodles.Set(one.Moodle, false))
            {
                waits = AsksAgain;
                break;
            }

            worn.RemoveAt(i);
            off = true;
        }

        seenTo.IntersectWith(wanted);
        foreach (var one in wanted)
        {
            // One that is on is the user's own, or still there from the moment before.
            if (!seenTo.Add(one) || moodles.IsOn(one) == true)
                continue;
            if (!moodles.Set(one, true) || moodles.IsOn(one) == false)
            {
                NotTaken?.Invoke(one);
                continue;
            }

            if (!worn.Exists(there => there.Moodle == one && there.Who == who))
                worn.Add(new WornMoodle { Moodle = one, Who = who });
            on = true;
        }

        return (on, off);
    }

    /// <summary> The user put this one on or took it off by a key: from now on it is theirs, and no moment takes it off. </summary>
    public static bool ByHand(Guid moodle, List<WornMoodle> worn, string who) => worn.RemoveAll(one => one.Moodle == moodle && one.Who == who) > 0;
}
