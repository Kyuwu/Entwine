using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Sound;

/// <summary> Which sounds of one round make room for each other: in a lane only one is heard at a time. </summary>
internal enum SoundLane
{
    /// <summary> In no lane: it plays beside everything, as a slap or a drip. </summary>
    None,
    Slide,
    Hit,
    Weight,
    Throat,
    Pulse,
    PulseWeight,

    /// <summary> Going in, or coming out all the way: heard to its end beside the strokes. </summary>
    Entry,

    /// <summary> What comes from a mouth: a moan or a gag. Two may be heard at the first pulse of a climax. </summary>
    Voice,
}

/// <summary> Lets the sounds of each round make room for each other, as they would run into a blur: the tail of a hit goes as the next one lands, a slide ends where its stroke does,
/// and all of it steps back a little while somebody moans. Two rounds never cut into one another. With the mixer's gate held. </summary>
internal sealed class SoundLanes
{
    /// <summary> How loud the other sounds of a round are while one of its voices is heard, as a share. </summary>
    public const float Under = 0.7f;

    private readonly Dictionary<(object Round, SoundLane Lane), SoundVoice> last = new();
    private readonly List<(object Round, SoundVoice Sound)> voices = new();

    /// <summary> Which lanes give way as a sound begins in this one, and how soon, in seconds: long enough that no click is heard. </summary>
    public static ReadOnlySpan<(SoundLane Lane, float Within)> GiveWay(SoundLane lane) => lane switch
    {
        SoundLane.Slide => Slides,
        SoundLane.Hit => Hits,
        SoundLane.Weight => Weights,
        SoundLane.Throat => Throats,
        SoundLane.Pulse => Pulses,
        SoundLane.PulseWeight => PulseWeights,
        _ => default,
    };

    private static readonly (SoundLane, float)[] Slides = [(SoundLane.Slide, 0.08f)], Hits = [(SoundLane.Hit, 0.05f), (SoundLane.Weight, 0.05f), (SoundLane.Throat, 0.05f), (SoundLane.Slide, 0.06f)],
        Weights = [(SoundLane.Weight, 0.05f)], Throats = [(SoundLane.Throat, 0.05f)], Pulses = [(SoundLane.Pulse, 0.18f), (SoundLane.PulseWeight, 0.18f)], PulseWeights = [(SoundLane.PulseWeight, 0.18f)];

    /// <summary> True while a voice of this round is heard. </summary>
    public bool Speaks(object round) => voices.Exists(voice => voice.Round.Equals(round) && !voice.Sound.Done);

    /// <summary> A sound of this round begins: whatever it takes the place of fades. </summary>
    public void Begin(object round, SoundLane lane, SoundVoice sound)
    {
        if (lane == SoundLane.None)
            return;

        if (lane == SoundLane.Voice)
        {
            voices.RemoveAll(static voice => voice.Sound.Done);
            voices.Add((round, sound));
            return;
        }

        foreach (var (gives, within) in GiveWay(lane))
        {
            // What began in this very moment belongs to it: a hit and the thump under it come one after the other.
            if (last.TryGetValue((round, gives), out var was) && was.Begun)
                was.Fade(within);
        }

        last[(round, lane)] = sound;
        if (last.Count <= 48)
            return;

        foreach (var key in last.Where(one => one.Value.Done).Select(one => one.Key).ToList())
            last.Remove(key);
    }

    /// <summary> Everything of this round that is still heard fades, or only its voices: it is over, or there is no more reason for them. </summary>
    public void Hush(object round, float within, bool onlyVoices = false)
    {
        foreach (var (of, sound) in voices)
        {
            if (of.Equals(round))
                sound.Fade(within);
        }

        if (onlyVoices)
            return;

        foreach (var ((of, _), sound) in last)
        {
            if (of.Equals(round))
                sound.Fade(within);
        }
    }

    public void Clear()
    {
        last.Clear();
        voices.Clear();
    }
}
