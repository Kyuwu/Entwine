using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Entwine.Deform;
using Entwine.Sound;

namespace Entwine.Tests;

/// <summary> The voice of a round: Entwine's own moans, from the first stroke through the climax and after it. </summary>
internal static partial class SoundPackTests
{
    private static void TheVoice(T t)
    {
        var pack = SoundStage.Pack;
        var bright = Voices.All[0];
        var (open, shut) = (SoundRecipes.Moan(bright, 0.8f, 0.5f), SoundRecipes.Moan(bright, 0.8f, 0.5f, full: true));
        t.Check("voice: with the mouth full it is one with the mouth shut, and muffled", shut is { Muffled: true } && shut.Pool == Voices.Pool(bright, VoiceStage.Mouth) && !open.Muffled);
        foreach (var voice in Voices.All)
        {
            // How loud all of it is and how loud what is above 1 kHz, in dB, as it goes to the mixer.
            (float All, float High) Heard(bool muffled)
            {
                var (all, high, buffer) = (0.0, 0.0, new float[960]);
                foreach (var clip in pack[Voices.Pool(voice, VoiceStage.Full)])
                {
                    // Above 1 kHz: a fourth-order high pass, as two of the second order after each other.
                    var played = new SoundVoice(clip, 1f, muffled ? MathF.Pow(MoanClip.Of(clip).Lost, 0.8f) : 1f, 1f, channels: 1, muffled: muffled);
                    var (cos, alpha) = (Math.Cos(2 * Math.PI * 1000 / SoundVoice.MixRate), Math.Sin(2 * Math.PI * 1000 / SoundVoice.MixRate) / Math.Sqrt(2));
                    var state = new double[8];
                    double Pass(double x, int at)
                    {
                        var y = ((1 + cos) / 2 * (x - 2 * state[at] + state[at + 1]) + 2 * cos * state[at + 2] - (1 - alpha) * state[at + 3]) / (1 + alpha);
                        (state[at + 1], state[at], state[at + 3], state[at + 2]) = (state[at], x, state[at + 2], y);
                        return y;
                    }

                    while (!played.Done)
                    {
                        var got = played.Read(buffer, 0, buffer.Length);
                        for (var i = 0; i < got; i += 2)
                        {
                            var above = Pass(Pass(buffer[i], 0), 4);
                            (all, high) = (all + buffer[i] * buffer[i], high + above * above);
                        }
                    }
                }

                return (10f * (float)Math.Log10(all), 10f * (float)Math.Log10(high));
            }

            var (bare, full) = (Heard(false), Heard(true));
            t.Check(FormattableString.Invariant($"{voice.Id}: through a full mouth what is above 1 kHz is {bare.High - bare.All - full.High + full.All:F0} dB further down, and all of it {bare.All - full.All:F1} dB"),
                bare.High - bare.All - (full.High - full.All) > 8f && bare.All - full.All is > -1.5f and < 4f);
        }

        t.Check("voice: calm, then full, then wild, by how worked up it is",
            SoundRecipes.Moan(bright, 0f, 0.5f).Pool == Voices.Pool(bright, VoiceStage.Soft) && SoundRecipes.Moan(bright, 0.5f, 0.5f).Pool == Voices.Pool(bright, VoiceStage.Full) && SoundRecipes.Moan(bright, 1f, 0.5f).Pool == Voices.Pool(bright, VoiceStage.High));

        // The same recording in two parts of a voice, cut and kept twice, would be heard twice in a row.
        var twins = new List<string>();
        foreach (var voice in Voices.All)
        {
            var all = Enum.GetValues<VoiceStage>().SelectMany(stage => pack[Voices.Pool(voice, stage)].Select((clip, i) => (Name: $"{voice.Id}.{stage} {i + 1}", Clip: clip))).ToList();
            for (var i = 0; i < all.Count; i++)
            {
                for (var j = i + 1; j < all.Count; j++)
                {
                    if (Math.Abs(all[i].Clip.Length - all[j].Clip.Length) < SoundVoice.MixRate / 50 && Alike(all[i].Clip, all[j].Clip) > 0.9f)
                        twins.Add($"{all[i].Name} and {all[j].Name}");
                }
            }
        }

        t.Check($"voices: no recording is in one voice twice ({(twins.Count == 0 ? "none" : string.Join(", ", twins))})", twins.Count == 0);
        t.Check("voice: it goes by the volume of the moans", Voices.Pools.All(pool => SoundRecipes.GroupOf(pool) == SoundGroup.Voice));
    }

    /// <summary> How much two sounds are the same one, 0 to 1, however loud each is: over a few milliseconds of difference in where they begin. </summary>
    private static float Alike(float[] a, float[] b)
    {
        var best = 0f;
        for (var late = -240; late <= 240; late += 4)
        {
            var (both, one, two) = (0d, 1e-9, 1e-9);
            for (var i = 2000; i < Math.Min(a.Length, b.Length) - 2000; i += 3)
            {
                both += a[i] * b[i + late];
                one += a[i] * a[i];
                two += b[i + late] * b[i + late];
            }

            best = MathF.Max(best, (float)(Math.Abs(both) / Math.Sqrt(one * two)));
        }

        return best;
    }

    /// <summary> Who has which voice: the one picked, silence where that is picked, else one of their sex that stays theirs; two together never sound the same by themselves. </summary>
    private static void WhoseVoice(T t)
    {
        var names = Enumerable.Range(0, 300).Select(i => $"Somebody Number{i}").ToList();
        var (women, men) = (names.Select(name => Voices.Of("", true, name)!).ToList(), names.Select(name => Voices.Of("", false, name)!).ToList());
        var shares = women.Concat(men).GroupBy(voice => voice.Id).Select(voices => $"{voices.Key} {voices.Count()}");
        t.Check($"voices: by itself a woman has a woman's and a man a man's, always the same for the same name, and all of them come up ({string.Join(", ", shares)})",
            women.All(voice => voice is { Woman: true }) && men.All(voice => !voice.Woman) && women.Distinct().Count() == 4 && men.Distinct().Count() == 2
            && women.GroupBy(voice => voice).All(voices => voices.Count() > 35) && men.GroupBy(voice => voice).All(voices => voices.Count() > 100) && names.All(name => Voices.Of("", true, name) == Voices.Of("", true, name)));
        // What pairs get of a profile: the voice and its numbers, never which one it was; nothing of it with adult content off; and odd numbers of theirs do no harm.
        var mine = new CharacterSetup { Voice = "warm", VoiceMuch = 0.8f, VoiceIntense = 0.3f, VoiceByVibe = true, VoiceProfile = "mine:0123abcd" };
        var read = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine), out var got1, out _) ? got1 : null;
        var plain = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var got2, out _) ? got2 : null;
        t.Check("voices: a pair hears a profile as it is set, and is not told its name", read is { Voice: "warm", VoiceByVibe: true, VoiceProfile: "" } && MathF.Abs(read.VoiceMuch - 0.8f) < 0.01f && MathF.Abs(read.VoiceIntense - 0.3f) < 0.01f
            && plain is { Voice: "", VoiceByVibe: false } silent && silent.VoiceWays == VoiceWays.Usual);
        t.Check("voices: numbers that are none count as usual", new CharacterSetup { VoiceMuch = float.NaN, VoiceIntense = 7f }.VoiceWays == new VoiceWays(0.5f, 1f, false));
        t.Check("voices: what is picked counts, whatever the body; silent is silent; and a voice nobody knows is as none picked",
            Voices.Of("rough", true, "A")!.Id == "rough" && Voices.Of(Voices.None, true, "A") == null && Voices.Of("no such voice", true, "A") == Voices.Of("", true, "A"));
        t.Check("voices: with somebody who has the same one by itself, it is another of the same sex", names.All(name => Voices.Of("", true, name, Voices.Of("", true, name)) is { Woman: true } other && other != Voices.Of("", true, name))
            && names.All(name => Voices.Of("", false, name, Voices.Of("", false, name)) is { Woman: false } other && other != Voices.Of("", false, name)));

        // Asked for both bodies on every frame of a round.
        var counted = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            (_, _, _) = (Voices.Find("gentle"), Voices.Of("", i % 2 == 0, "Somebody"), Voices.Of("warm", true, "Somebody"));
        counted = GC.GetAllocatedBytesForCurrentThread() - counted;
        t.Check($"voices: looking up whose voice it is leaves nothing behind ({counted} bytes in a thousand times)", counted < 1000);

        var setup = new CharacterSetup { Voice = "husky" };
        var (sent, noAdult) = (ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var got, out _) ? got.Voice : "?", ShareCode.Trimmed(setup, adult: false).Voice);
        var odd = new CharacterSetup { Voice = "something new" };
        odd.Sanitize();
        t.Check($"voices: a pair gets the one picked (\"{sent}\"), nothing of it with adult content off, and one this Entwine does not have is as none picked; with none picked the code is as it was",
            sent == "husky" && noAdult.Length == 0 && odd.Voice.Length == 0 && !JsonOf(new CharacterSetup()).Contains("Voice", StringComparison.Ordinal) && JsonOf(setup).Contains("\"Voice\":\"husky\"", StringComparison.Ordinal));

        // What is in a code that goes to a pair, as text.
        static string JsonOf(CharacterSetup of)
        {
            var code = ShareCode.EncodeForPairs(of);
            using var packed = new MemoryStream(Convert.FromBase64String(code[(code.IndexOf(':') + 1)..]));
            using var text = new StreamReader(new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionMode.Decompress));
            return text.ReadToEnd();
        }
    }


    /// <summary> The sound card's queue: pieces asked for in time leave no hole, however unevenly they are asked for; all of them at once say it had run dry. </summary>
    private static void TheQueue(T t)
    {
        static long Ms(double ms) => (long)(ms / 1000.0 * System.Diagnostics.Stopwatch.Frequency);
        static (int Times, double Worst) Told(int ahead, int pieces, IEnumerable<double> asked)
        {
            var queue = new SoundQueue(ahead, pieces);
            foreach (var at in Enumerable.Repeat(0.0, pieces).Concat(asked))
                queue.Reads(Ms(at));
            return queue.Take();
        }

        var even = Told(100, 10, Enumerable.Range(1, 300).Select(k => k * 10.0));
        var clumsy = Told(100, 10, Enumerable.Range(0, 300).Select(k => (k / 4 + 1) * 40.0));
        var hole = Told(100, 10, Enumerable.Range(1, 20).Select(k => k * 10.0).Concat(Enumerable.Range(0, 10).Select(k => 350.0 + 0.1 * k)).Concat(Enumerable.Range(1, 50).Select(k => 350.0 + 10.0 * k)));
        t.Check($"sound output: pieces in time, or four at once every 40 ms, never run dry ({even.Times}, {clumsy.Times}); a wait of 150 ms with 100 at hand does, once, for 50 ms ({hole.Times}, {hole.Worst:F0} ms)",
            even.Times == 0 && clumsy.Times == 0 && hole is { Times: 1, Worst: > 45 and < 55 });

        // The card's clock is never quite the computer's: an hour of it a little slower and a little faster.
        var (slow, fast) = (Told(100, 10, Enumerable.Range(1, 360_000).Select(k => k * 10.0005)), Told(100, 10, Enumerable.Range(1, 360_000).Select(k => k * 9.9995)));
        var old = Told(60, 3, Enumerable.Range(0, 300).Select(k => (k / 3 + 1) * 62.0 + 0.1 * (k % 3)));
        t.Check($"sound output: an hour with a card a little slower or faster than the computer counts nothing ({slow.Times}, {fast.Times}); three pieces of 20 ms asked for all at once every 62 ms run dry each time ({old.Times} of 100)",
            slow.Times == 0 && fast.Times == 0 && old.Times == 100);
        var told = new SoundQueue(60, 3);
        foreach (var at in new[] { 0.0, 0, 0, 200, 200, 200 })
            told.Reads(Ms(at));
        t.Check("sound output: what was told is not told again", told.Take().Times == 1 && told.Take() == (0, 0.0));
    }

    /// <summary> For the ear: each voice in a round that goes from slow to fast and to its climax, by the thrusts and by its vibe. </summary>
    public static void WriteRound(string folder)
    {
        foreach (var voice in Voices.All)
        {
            foreach (var vibe in new[] { false, true })
            {
                var round = SoundStage.Play(SoundStage.Strokes(at => 0.7f + 1.8f * Math.Clamp((at - 8f) / 26f, 0f, 1f)), 62f, voice.Id, voice.Woman ? "rough" : "gentle", new VoiceWays(0.5f, 0.5f, vibe), 38f, late: true);
                round.Write(Path.Combine(folder, $"{voice.Id}-{(vibe ? "vibe" : "thrusts")}.wav"));
            }
        }
    }
}
