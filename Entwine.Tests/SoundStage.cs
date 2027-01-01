using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Entwine.Deform;
using Entwine.Sound;

namespace Entwine.Tests;

/// <summary> Plays a round through the plugin's own sound engine, a hundredth of a second at a time, and mixes what is heard: by made-up strokes or by those of a real animation. </summary>
internal sealed class SoundStage
{
    public const float Dt = 0.01f;

    /// <summary> What goes on in one step: how deep it is in metres (null: out), how hard a stroke landed in it, how near the skins came, and the face's mood. </summary>
    public readonly record struct Now(float? Depth, float Landed, float Near = 1f, float Mood = 0f, bool KeptOut = false, bool Mouth = false);

    public sealed record Heard(float At, string Pool, int Card, float Gain, float Rate, float[] Level, float Lasts, float Heat, bool GoesOn, bool Muffled = false)
    {
        public bool Voice => SoundRecipes.GroupOf(Pool) == SoundGroup.Voice;
        public bool Hit => Pool.StartsWith("thrust.", StringComparison.Ordinal) && Pool != SoundRecipes.Low;
    }

    public readonly List<Heard> Sounds = new();
    public readonly List<float> Mixed = new(), Lands = new();
    public float ClimaxAt;

    public static Dictionary<string, float[][]> Pack => pack ??= SoundPack.Load(typeof(SoundStage).Assembly, SoundVoice.MixRate, []);
    private static Dictionary<string, float[][]>? pack;

    /// <summary> How late what one hears comes: what the sound card was handed ahead, in seconds. A landing is told a little late as well. </summary>
    public const float CardLate = 0.10f, ToldLate = 0.07f;

    public static SoundStage Play(Func<float, Now> round, float seconds, string takes, string gives, VoiceWays ways, float pressed = float.MaxValue, uint seed = 5, bool own = true, bool late = false, VoiceWays? his = null,
        SoundDirector? with = null)
    {
        const int step = SoundVoice.MixRate / 100;
        var stage = new SoundStage();
        var (director, moans, lanes, cues, flow, key) = (with ?? new SoundDirector(), new RoundMoans(seed), new SoundLanes(), new PulseCues(), new IntimateFlow(), new object());
        (moans.Takes.Own, moans.Gives.Own, moans.Takes.Ways, moans.Gives.Ways) = (own, own, ways, his ?? VoiceWays.Usual);
        var decks = Pack.ToDictionary(pool => pool.Key, pool => new SoundDeck(pool.Value.Length, seed + (uint)pool.Key.Length * 31));
        var (sounds, playing, layers, buffer, all) = (new List<(Heard Of, List<float> Level)>(), new List<(SoundVoice Voice, List<float> Level)>(), new List<SoundLayer>(), new float[step * 2], new float[step]);
        Span<PulseCue> due = stackalloc PulseCue[8];
        var has = false;
        for (var k = 0; k < (int)(seconds / Dt); k++)
        {
            var at = k * Dt;
            var clock = 1_000_000L + (long)(at * 1e6);
            if (at >= pressed && !has)
                has = flow.Press(IntimateButton.Climax, clock);
            var times = flow.Times(clock);
            if (stage.ClimaxAt == 0f && times.Phase == IntimatePhase.Climax)
                stage.ClimaxAt = at;
            var still = times.Phase is IntimatePhase.Climax or IntimatePhase.After;
            var now = round(at);
            if (now.Landed > 0f && !still)
                stage.Lands.Add(at);
            var told = late ? round(at - ToldLate).Landed : now.Landed;
            layers.Clear();
            var count = cues.Step(times, due);
            for (var i = 0; i < count; i++)
                director.Pulse(Math.Max(due[i].Pulse - 1, 0), due[i].Strength, layers);
            var inside = now.Depth != null;
            var hard = director.Step(inside, now.Mouth, still ? 0.1f : now.Depth ?? 0f, now.Mouth ? Math.Clamp(((now.Depth ?? 0f) - 0.02f) / 0.1f, 0f, 1f) : 0.5f, count > 0, Dt, layers, inside ? still ? 0f : told : null, now.Near);
            RoundMoans.HoldForGag(layers, moans.Takes);
            moans.Takes.Mood = now.Mood;
            var so = new RoundNow(times, count > 0, director.WentIn) { Filled = inside, KeptOut = now.KeptOut, Comes = still, Lands = director.Lands };
            if (moans.Begin(so, Dt))
                lanes.Hush(key, 0.4f, onlyVoices: true);
            Say(moans.Takes, takes, moans.StepTakes(hard, so, Dt));
            if (own)
                Say(moans.Gives, gives, moans.StepGives(hard, so, Dt));
            foreach (var layer in layers)
                Begin(layer, float.MaxValue, 0f, null);

            Array.Clear(all);
            for (var i = playing.Count - 1; i >= 0; i--)
            {
                Array.Clear(buffer);
                playing[i].Voice.Read(buffer, 0, buffer.Length);
                var sum = 0f;
                for (var j = 0; j < step; j++)
                {
                    all[j] += buffer[j * 2];
                    sum += buffer[j * 2] * buffer[j * 2];
                }

                playing[i].Level.Add(MathF.Sqrt(sum / step));
                if (playing[i].Voice.Done)
                    playing.RemoveAt(i);
            }

            stage.Mixed.AddRange(all);

            void Say(MoanBeat beat, string who, float loud)
            {
                if (loud > 0f)
                    beat.Played(Begin(SoundRecipes.Moan(Voices.Find(who)!, beat, now.Mouth), beat.Fits, beat.Heat, beat.Mouth));
            }

            float Begin(SoundLayer layer, float fits, float heat, Speaker? speaker)
            {
                var (clips, lane, card) = (Pack[layer.Pool], SoundRecipes.LaneOf(layer), 0);
                var voice = SoundRecipes.GroupOf(layer.Pool) == SoundGroup.Voice;
                var goes = layer.GoesOn;
                if (voice)
                {
                    if (speaker!.Pick.Say(layer, clips, fits) is not { } next)
                        return 0f;
                    (card, layer) = (next.Card, next.Said);
                    speaker.Last?.Fade(0.08f);
                }
                else
                {
                    card = decks[layer.Pool].Draw();
                }

                var sound = new SoundVoice(clips[card], layer.Rate, layer.Gain * (layer.Muffled ? MathF.Pow(MoanClip.Of(clips[card]).Lost, 0.8f) : 1f) * (lane != SoundLane.Voice && lanes.Speaks(key) ? SoundLanes.Under : 1f), layer.Strength, channels: 1, from: layer.From, muffled: layer.Muffled);
                if (voice)
                    speaker!.Last = sound;
                lanes.Begin(key, lane, sound);
                var lasts = ((voice ? MoanClip.Of(clips[card]).Ends : clips[card].Length / (float)SoundVoice.MixRate) - layer.From) / layer.Rate;
                var level = new List<float>();
                sounds.Add((new Heard(at, layer.Pool, card, layer.Gain, layer.Rate, [], lasts, heat, goes, layer.Muffled), level));
                playing.Add((sound, level));
                return lasts;
            }
        }

        stage.Sounds.AddRange(sounds.Select(sound => sound.Of with { Level = sound.Level.ToArray() }));
        return stage;
    }

    /// <summary> Made-up strokes: so many a second, in by this far, landing at full strength as animations do. </summary>
    public static Func<float, Now> Strokes(Func<float, float> hertz, float way = 0.045f, float near = 1f, float begins = 1f)
    {
        var (turned, last, lands) = (0f, 0f, new StrokeBeat());
        var seen = new SortedList<int, Now>();
        return at =>
        {
            for (; last <= at + 0.001f; last += Dt)
            {
                turned += hertz(last) * Dt;
                var deep = 0.07f + way * MathF.Sin(2f * MathF.PI * turned);
                seen[(int)MathF.Round(last / Dt)] = last < begins ? new Now(null, 0f) : new Now(deep, lands.Step(deep, Dt) > 0f ? 1f : 0f, near);
            }

            return seen.TryGetValue(Math.Max((int)MathF.Round(at / Dt), 0), out var now) ? now : default;
        };
    }

    /// <summary> Strokes that land after these gaps in turn, in seconds, each so deep and with the skins so near: a gap of over a second is mostly a hold deep in. "slips": it is out for a part of each. </summary>
    public static Func<float, Now> Pattern((float Gap, float Way, float Near)[] turn, bool slips = false, bool mouth = false)
    {
        var (seen, last, next, which, from) = (new List<Now>(), 0f, 1f, 0, 0f);
        return at =>
        {
            for (; seen.Count <= (int)MathF.Round(at / Dt); last += Dt)
            {
                var (gap, way, near) = turn[which % turn.Length];
                var moves = MathF.Min(gap, 0.9f);
                var along = Math.Clamp((last - from - (gap - moves)) / moves, 0f, 1f);
                var deep = 0.12f - way * 0.5f * (1f - MathF.Cos(2f * MathF.PI * along));
                var landed = last >= next;
                if (landed)
                    (from, which, next) = (next, which + 1, next + turn[(which + 1) % turn.Length].Gap);
                seen.Add(last < 1f ? new Now(null, 0f, Mouth: mouth) : new Now(slips && deep < 0.12f - way * 0.55f ? null : landed ? 0.12f : deep, landed ? 1f : 0f, landed ? near : 0f, Mouth: mouth));
            }

            return seen[Math.Max((int)MathF.Round(at / Dt), 0)];
        };
    }

    /// <summary> Thrusts that were not heard, and hits with no thrust to them, from when it got going. </summary>
    public (int Silent, int Stray, int All) Missed(float from = 1.5f)
    {
        var until = Mixed.Count / (float)SoundVoice.MixRate - MoanBeat.Ahead - 0.05f;
        var hits = Sounds.Where(sound => (sound.Hit || sound.Pool is SoundRecipes.MouthSoft or SoundRecipes.MouthWet or SoundRecipes.MouthHard) && sound.At < until).Select(sound => sound.At).Distinct().ToList();
        var lands = Lands.Where(land => land > from && land < until).ToList();
        static bool With(float hit, float land) => hit - land is > -MoanBeat.Ahead - 0.03f and < 0.03f;
        return (lands.Count(land => !hits.Exists(hit => With(hit, land))), hits.Count(hit => hit > from && !Lands.Exists(land => With(hit, land))), lands.Count);
    }

    /// <summary> The strokes of a recorded animation (Entwine.Preview animtrace), which goes round for ever at this pace. "paceOf" may change along the way. </summary>
    public static (Func<float, Now> Round, string Faces) Recorded(string file, Func<float, float> paceOf)
    {
        using var read = JsonDocument.Parse(File.ReadAllText(file));
        var frames = read.RootElement.GetProperty("frames").EnumerateArray().Select(frame => (Clock: frame[0].GetSingle(), His: frame[1].GetString()!, Hers: frame[2].GetString()!,
            Apart: new Vector3(frame[3][0].GetSingle() - frame[3][60].GetSingle(), frame[3][1].GetSingle() - frame[3][61].GetSingle(), frame[3][2].GetSingle() - frame[3][62].GetSingle()))).ToArray();
        var lengths = frames.Select(frame => frame.Apart.Length()).ToArray();

        // One whole round of it: where the two are as at the start again, and move the same way.
        var loop = Enumerable.Range(60, frames.Length - 61).MinBy(k => Vector3.Distance(frames[k].Apart, frames[0].Apart) + Vector3.Distance(frames[k + 1].Apart, frames[1].Apart) + k * 1e-6f);
        var (least, most) = (lengths.Take(loop).Min(), lengths.Take(loop).Max());
        var near = Math.Clamp((0.27f - least) / 0.07f, 0f, 1f);
        var (along, last, lands, seen) = (0f, 0f, new StrokeBeat(), new SortedList<int, Now>());
        return (at =>
        {
            for (; last <= at + 0.001f; last += Dt)
            {
                along += paceOf(last) * Dt * 60f;
                var i = (int)along % loop;
                var part = along - MathF.Floor(along);
                var deep = 0.02f + most - (lengths[i] + (lengths[(i + 1) % loop] - lengths[i]) * part);
                seen[(int)MathF.Round(last / Dt)] = last < 1f ? new Now(null, 0f) : new Now(deep, lands.Step(deep, Dt) > 0f ? 1f : 0f, near, FaceMood.Of(frames[i].Hers));
            }

            return seen.TryGetValue(Math.Max((int)MathF.Round(at / Dt), 0), out var now) ? now : default;
        }, string.Join(", ", frames.Take(loop).Select(frame => frame.Hers).Where(face => face.Length > 0).Distinct()));
    }

    public void Write(string file)
    {
        var stereo = Mixed.SelectMany(sample => new[] { sample, sample }).ToArray();
        new SoundLimit().Apply(stereo);
        SoundTests.WriteWav(file, stereo);
    }

    /// <summary> In a few words: how many moans a minute, how much of the time, how far each is from a stroke that lands as it is heard, and how many go on from the one before. </summary>
    public string Tells(float from, float to)
    {
        var moans = Sounds.Where(sound => sound.Voice && sound.At >= from && sound.At < to).ToList();
        var off = moans.Select(moan => Lands.Select(land => moan.At + CardLate - land).DefaultIfEmpty(9f).MinBy(MathF.Abs)).Select(one => one * 1000f).Order().ToList();
        var parts = string.Join(" ", moans.GroupBy(moan => moan.Pool.Split('.')[^1]).Select(part => $"{part.Count()} {part.Key}"));
        return FormattableString.Invariant($"{moans.Count / (to - from) * 60f:F0} moans a minute, {moans.Sum(moan => moan.Lasts) / (to - from) * 100f:F0} % of the time, {moans.Count(moan => moan.GoesOn) * 100f / Math.Max(moans.Count, 1):F0} % go on; heard {(off.Count > 0 ? off[off.Count / 10] : 0f):F0} to {(off.Count > 0 ? off[off.Count * 9 / 10] : 0f):F0} ms from a thrust; {parts}; {Sounds.Count(sound => sound.Hit && sound.At >= from && sound.At < to)} hits for {Lands.Count(land => land >= from && land < to)} thrusts");
    }

    /// <summary> "hear FOLDER OUT VOICE [PACE] [mouth]": every recorded animation in the folder, as it sounds with a few settings; 0.5 is half as fast. </summary>
    public static int Run(string folder, string target, string voice, float pace = 1f, bool mouth = false)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order())
        {
            var (round, faces) = Recorded(file, _ => pace);
            foreach (var (name, ways) in new[] { ("thrusts", VoiceWays.Usual), ("vibe", new VoiceWays(0.6f, 0.4f, true)) })
            {
                var strokes = Recorded(file, _ => pace).Round;
                var stage = Play(at => strokes(at) with { Mouth = mouth }, 40f, voice, "rough", ways, 24f, late: true);
                if (name == "thrusts" && stage.Lands.Count < 3)
                    break;
                stage.Write(Path.Combine(target, $"{Path.GetFileNameWithoutExtension(file)}-{voice}-{name}.wav"));
                Console.WriteLine($"{Path.GetFileNameWithoutExtension(file),-10} {name,-8} {stage.Tells(4f, 24f)} | {faces}");
            }
        }

        return 0;
    }
}
