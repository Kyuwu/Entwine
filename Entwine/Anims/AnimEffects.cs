using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Entwine.Anims;

/// <summary> Where one effect is to be this frame: on whom of the animation, where on the body, and where that is in the world. Filled by the layer once the bodies are where they end up. </summary>
internal sealed class EffectSpot
{
    public required EffectCue Cue;
    public required AttachPoint On;
    public required int Person;
    public float Time;

    /// <summary> In the world, as last drawn; not to be used before <see cref="Known"/>. </summary>
    public Vector3 At, Size = Vector3.One;
    public Quaternion Turn = Quaternion.Identity;
    public bool Known;
}

/// <summary> Shows the effects of an animation in the game, or in the checks. On the game's main thread. </summary>
internal interface IEffectOut
{
    /// <summary> From now on these paths of Entwine's own lead to these files on this computer; empty for none any more. False when that cannot be, and then nothing is to be shown. </summary>
    bool Carry(IReadOnlyDictionary<string, string> files);

    /// <summary> Shows one from the next frame on, for so long at the most; 0 when nothing will be shown. </summary>
    nint Show(string path, Vector3 at, Quaternion turn, Vector3 size, float seconds);

    /// <summary> Where it is now. False when it is not there any more. </summary>
    bool Move(nint effect, Vector3 at, Quaternion turn, Vector3 size);

    void End(nint effect);
}

/// <summary> Shows the effects of the animation of the tab that is on, on whoever makes them and only on this computer. Once a frame in the game's update. </summary>
internal sealed class AnimEffects
{
    /// <summary> One that is read too late is left out unless it still has this long to go, in seconds. And how many there are at once. </summary>
    private const float StillWorth = 0.5f;
    private const int Most = 40;

    /// <summary> So near the beginning or the end of a round is at it, in seconds. </summary>
    private const float Together = 0.1f;

    /// <summary> How long the files stay after the last one is gone, in seconds: the game may still be reading one. </summary>
    private const float Stays = 3f;

    private sealed class Shown
    {
        public required EffectCue Cue;
        public required int Person;
        public EffectPart? Part;
        public EffectSpot? Spot;
        public nint Handle;
        public float For;
    }

    private readonly List<Shown> shown = new();
    private readonly List<(int Person, EffectCue Cue)> due = new();
    private readonly Dictionary<string, string> carried = new(StringComparer.Ordinal);
    private int turn = -1;

    /// <summary> The sounds the effects make: in how many seconds, whose, and which. </summary>
    private readonly List<(float In, int Person, SoundCue Cue)> sounds = new();
    private bool fails, told;

    /// <summary> Where the animation was a frame ago, and how much of its time went by since: what lasts as long as the animation says goes by that, also at another pace. </summary>
    private double clock;
    private float went;
    private float idle;

    /// <summary> How many there are right now, for the checks. </summary>
    public int Count => shown.Count;

    /// <summary> One frame. <paramref name="adult"/>: adult content is on, so what nobody looked at may be shown too. </summary>
    /// <param name="shows"> The user has them on. </param>
    public void Tick(AnimLayer layer, object gate, IEffectOut? effects, bool adult, float dt, bool shows = true)
    {
        lock (gate)
        {
            due.Clear();
            layer.TakeEffects(due);
            var over = layer.Turn != turn || !layer.Sounds || effects == null || !shows;
            if (over)
                Over(layer, effects);
            turn = layer.Turn;
            // Only what the animation had not shown before: toward a climax its clock is turned back and rocks about one moment (LastThrust), and that is no time gone by for what lasts as long as it.
            var till = over ? layer.Clock : Math.Max(clock, layer.Clock);
            (went, clock) = (over ? 0f : (float)Math.Min(till - clock, 1.0), till);
            if (effects == null || !shows)
                return;

            foreach (var (person, cue) in due)
            {
                if (over && !layer.Sounds || cue.Effect == null || shown.Count >= Most)
                    continue;

                if (!GoesOn(person, cue))
                    shown.Add(new Shown { Cue = cue, Person = person });
            }

            for (var i = shown.Count - 1; i >= 0; i--)
            {
                if (!Goes(shown[i], layer, effects, adult, dt))
                    Remove(i, layer, effects);
            }

            idle = shown.Count > 0 || layer.Sounds ? 0f : idle + dt;
            if (idle > Stays && told)
            {
                carried.Clear();
                effects.Carry(carried);
                told = false;
            }
        }
    }

    /// <summary> An effect comes up once more in the next round. One without an end that is there all of the round just goes on, or it would blink each time; of any other one without an end the one from
    /// before is over now, and one that ends by itself still flies out. </summary>
    private bool GoesOn(int person, EffectCue cue)
    {
        var (on, others) = (false, false);
        foreach (var before in CollectionsMarshal.AsSpan(shown))
        {
            if (before.Person != person || !ReferenceEquals(before.Cue, cue) || before.Part is not { } part)
                continue;
            if (!float.IsInfinity(part.Seconds))
                others = true;
            else if (cue.At <= Together && LastsFor(cue, part) >= cue.Rest)
                (before.For, on) = (LastsFor(cue, part), true);
            else
                before.For = 0f;
        }

        return on && !others;
    }

    /// <summary> The sounds of the effects that are to begin now. </summary>
    public void TakeSounds(List<(int Person, SoundCue Cue)> into, float dt)
    {
        for (var i = sounds.Count - 1; i >= 0; i--)
        {
            sounds[i] = sounds[i] with { In = sounds[i].In - dt };
            if (sounds[i].In > 0f)
                continue;
            into.Add((sounds[i].Person, sounds[i].Cue));
            sounds.RemoveAt(i);
        }
    }

    /// <summary> False for one that is over, or is not to be seen. </summary>
    private bool Goes(Shown one, AnimLayer layer, IEffectOut effects, bool adult, float dt)
    {
        if (one.Part == null)
        {
            var task = one.Cue.Effect!;
            if (!task.IsCompleted)
                return (one.For += dt) < 20f;
            if (!task.IsCompletedSuccessfully || task.Result is not { Parts.Count: > 0 } effect || effect.OfMod && (one.Cue.Unseen && !adult || layer.Shy))
                return false;

            foreach (var (at, path, index) in effect.Sounds)
            {
                if (one.Cue.Voice?.Invoke(path) is { } voice && sounds.Count < 32)
                    sounds.Add((MathF.Max(at - one.For, 0f), one.Person, new SoundCue(at, path, index, false) { Sound = voice }));
            }

            // One for each attach point; this is the first, and the others come behind.
            var waited = one.For;
            for (var i = effect.Parts.Count - 1; i >= 0; i--)
            {
                var next = i == 0 ? one : new Shown { Cue = one.Cue, Person = one.Person };
                (next.Part, next.For) = (effect.Parts[i], LastsFor(one.Cue, effect.Parts[i]) - waited);
                next.Spot = new EffectSpot { Cue = one.Cue, Person = one.Person, On = one.Cue.Places.Of(effect.Parts[i].Point >= 0 ? effect.Parts[i].Point : one.Cue.Point) };
                layer.Spots.Add(next.Spot);
                if (i > 0 && shown.Count < Most)
                    shown.Add(next);
                else if (i > 0)
                    layer.Spots.Remove(next.Spot);
            }

            return waited <= 0f || one.For > StillWorth;
        }

        one.For -= one.Cue.Seconds > 0f || float.IsInfinity(one.Part.Seconds) ? went : dt;
        if (one.For <= 0f || fails)
            return false;
        if (one.Spot is not { Known: true } spot)
            return true;
        if (one.Handle != 0)
            return effects.Move(one.Handle, spot.At, spot.Turn, spot.Size);
        if (!Carries(one.Part.Files, effects))
            return false;
        one.Handle = effects.Show(one.Part.Path, spot.At, spot.Turn, spot.Size, one.For);
        return one.Handle != 0;
    }

    /// <summary> As long as the animation says; where it does not, as long as the effect does; and one that goes on by itself is shown to the end of the round. </summary>
    private static float LastsFor(EffectCue cue, EffectPart part)
        => MathF.Min(cue.Seconds > 0f && (float.IsFinite(part.Seconds) || cue.Seconds < cue.Rest - Together) ? MathF.Min(cue.Seconds, part.Seconds) : float.IsFinite(part.Seconds) ? part.Seconds : cue.Rest + Together, 1800f);

    /// <summary> The files behind it are known to the game from now on. All of an animation's stay until it is over. </summary>
    private bool Carries(IReadOnlyDictionary<string, string> files, IEffectOut effects)
    {
        var more = false;
        foreach (var (path, file) in files)
        {
            if (carried.TryAdd(path, file))
                more = true;
            else if (carried[path] != file)
                return false;
        }

        if (!more)
            return true;
        (told, fails) = effects.Carry(carried) ? (true, false) : (false, true);
        return !fails;
    }

    private void Remove(int i, AnimLayer layer, IEffectOut? effects)
    {
        if (shown[i].Spot is { } spot)
            layer.Spots.Remove(spot);
        if (shown[i].Handle != 0)
            effects?.End(shown[i].Handle);
        shown.RemoveAt(i);
    }

    private void Over(AnimLayer layer, IEffectOut? effects)
    {
        for (var i = shown.Count - 1; i >= 0; i--)
            Remove(i, layer, effects);
        layer.Spots.Clear();
        sounds.Clear();

        // The next one's files take the place of these; with no next one they stay for a moment.
        carried.Clear();
        fails = false;
    }
}
