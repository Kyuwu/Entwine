using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Sound;

namespace Entwine.Anims;

/// <summary> Plays the sounds of the animation of the tab that is on, where whoever makes them is, on this computer only. Once a frame in the game's update. </summary>
internal sealed class AnimSounds
{
    /// <summary> A short sound that is read too late is left out, and one longer than this comes in where it is by then, in seconds. </summary>
    private const float TooLate = 0.25f, Song = 3f;

    /// <summary> How long the sounds of an animation take to go when it is over, in seconds; and how many play at once. </summary>
    private const float Leaves = 0.35f;

    public int Most { get; init; } = 24;

    private sealed class Playing
    {
        public required SoundCue Cue;
        public required int Person;
        public ModVoice? Voice;
        public required Task<ModSound?> Sound;
        public float Loud = 1f;
        public float Waits;
    }

    private readonly List<Playing> playing = new();

    /// <summary> What it sounds like when a foot of somebody in the animation comes down where they are; null for nothing. </summary>
    public Func<int, Vector3, Task<ModSound?>?>? Steps { get; set; }
    private readonly List<(int Person, SoundCue Cue)> due = new();
    private int turn = -1, any;

    /// <summary> How many sound right now, for the checks. </summary>
    public int Count => playing.Count;

    public void Tick(AnimLayer layer, object gate, ISoundOut? sounds, bool muted, float dt, AnimEffects? effects = null)
    {
        Span<Vector3> places = stackalloc Vector3[AnimPlay.Most];
        int now;
        bool on;
        lock (gate)
        {
            due.Clear();
            layer.TakeSounds(due);
            (now, on) = (layer.Turn, layer.Sounds);
            for (var i = 0; i < places.Length; i++)
                places[i] = layer.PlaceOf(i);
        }

        effects?.TakeSounds(due, dt);

        Step(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(due), now, on, muted, sounds, places, dt);
    }

    /// <summary> One frame: what came up, of which animation, whether one is on and may be heard, and where everybody in it is. </summary>
    internal void Step(ReadOnlySpan<(int Person, SoundCue Cue)> came, int now, bool on, bool muted, ISoundOut? sounds, ReadOnlySpan<Vector3> places, float dt)
    {
        // Another animation, or none: what the one before sounded like goes with it.
        if (now != turn || !on || muted || sounds == null)
            Silence();
        turn = now;
        if (!on || muted || sounds == null)
            return;

        sounds.Needed();
        foreach (var (person, cue) in came)
        {
            var before = playing.Find(p => p.Person == person && ReferenceEquals(p.Cue, cue));
            if (before != null && cue.Endless)
                continue;
            if (before is { Voice: { } old } && old.Seconds > Song)
                old.Stop(0.05f);
            if (playing.Count < Most && (cue.Foot ? Steps?.Invoke(person, places[person]) : cue.Sound) is { } sound)
                playing.Add(new Playing { Cue = cue, Person = person, Sound = sound });
        }

        for (var i = playing.Count - 1; i >= 0; i--)
        {
            var one = playing[i];
            if (one.Voice == null && !Begin(one, sounds, dt) || one.Voice is { Done: true })
            {
                playing.RemoveAt(i);
                continue;
            }

            if (one.Voice is { } voice)
            {
                var (left, right) = sounds.HeardAt(places[one.Person]);
                voice.Place(left * one.Loud, right * one.Loud);
                if (one.Waits >= 0f)
                {
                    one.Waits = -1f;
                    sounds.Start(voice);
                }
            }
        }
    }

    /// <summary> False for one that will not be heard: it is nowhere, or it came too late. </summary>
    private bool Begin(Playing one, ISoundOut sounds, float dt)
    {
        var task = one.Sound;
        if (!task.IsCompleted)
        {
            one.Waits += dt;
            return one.Waits < 20f;
        }

        if (!task.IsCompletedSuccessfully || task.Result?.Of(one.Cue.Index, any++) is not { } take)
            return false;
        one.Loud = task.Result.LoudOf(one.Cue.Index);

        // One that had to be read first is where it would have been by now.
        if (one.Waits > TooLate && take.Seconds < MathF.Max(Song, one.Waits))
            return false;
        one.Voice = new ModVoice(take, one.Cue.Endless, one.Waits > TooLate ? one.Waits : 0f);
        return true;
    }

    private void Silence()
    {
        foreach (var one in playing)
            one.Voice?.Stop(Leaves);
        playing.Clear();
    }
}
