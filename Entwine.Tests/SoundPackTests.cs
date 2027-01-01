using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Sound;

namespace Entwine.Tests;

/// <summary> The sounds Entwine brings along and how they are mixed: the pack inside the plugin, the shuffled decks, and which sounds a stroke makes by how fast, how hard and how wet. </summary>
internal static partial class SoundPackTests
{
    public static void Run(T t)
    {
        ThePack(t);
        Decks(t);
        Recipes(t);
        Slides(t);
        Entries(t);
        WetBuilds(t);
        AScene(t);
        Places(t);
        Choices(t);
        MouthsAndClimaxes(t);
        TheVoice(t);
        TheQueue(t);
        WhoseVoice(t);
        TheMix(t);
    }

    /// <summary> A mouth's own sounds, and each pulse of a climax by where it lands. </summary>
    private static void MouthsAndClimaxes(T t)
    {
        var layers = new SoundLayer[3];
        string[] Mix(int count) => layers.Take(count).Select(layer => layer.Pool).ToArray();

        t.Check("mouth: slow strokes are soft, middling ones wet, fast ones hard",
            Mix(SoundRecipes.MouthHit(0.2f, 0.3f, false, layers))[0] == SoundRecipes.MouthSoft && Mix(SoundRecipes.MouthHit(0.55f, 0.3f, false, layers))[0] == SoundRecipes.MouthWet
            && Mix(SoundRecipes.MouthHit(0.9f, 0.3f, false, layers))[0] == SoundRecipes.MouthHard);
        t.Check("mouth: a shallow stroke is one sound; a deep one has the wet layer from inside, louder the deeper",
            SoundRecipes.MouthHit(0.5f, 0.4f, false, layers) == 1 && Mix(SoundRecipes.MouthHit(0.5f, 0.7f, false, layers)).SequenceEqual([SoundRecipes.MouthWet, SoundRecipes.MouthDeep])
            && layers[1].Gain < new Func<float>(() => { SoundRecipes.MouthHit(0.5f, 1f, false, layers); return layers[1].Gain; })());
        t.Check("mouth: a gag is a third sound on top", Mix(SoundRecipes.MouthHit(0.7f, 0.95f, true, layers)).SequenceEqual([SoundRecipes.MouthWet, SoundRecipes.MouthDeep, SoundRecipes.MouthGag]));
        t.Check("mouth: going in and the pop on leaving have their own sounds", SoundRecipes.MouthEntry(true).Pool == SoundRecipes.MouthIn && SoundRecipes.MouthEntry(false).Pool == SoundRecipes.MouthOut);

        t.Check("climax: inside, the first pulse is the big one with weight under it, the later ones are smaller",
            Mix(SoundRecipes.Pulse(0, 1f, SoundRecipes.Inside, layers)).SequenceEqual([SoundRecipes.CumFirst, SoundRecipes.CumLow]) && Mix(SoundRecipes.Pulse(3, 0.4f, SoundRecipes.Inside, layers)).SequenceEqual([SoundRecipes.CumInside]));
        t.Check("climax: in a mouth, the first pulse fills the throat and each later one is a swallow",
            Mix(SoundRecipes.Pulse(0, 1f, SoundRecipes.InMouth, layers)).SequenceEqual([SoundRecipes.CumThroat]) && Mix(SoundRecipes.Pulse(2, 0.8f, SoundRecipes.InMouth, layers)).SequenceEqual([SoundRecipes.MouthSwallow]));
        t.Check("climax: outside, a pulse lands on skin", Mix(SoundRecipes.Pulse(0, 1f, SoundRecipes.Outside, layers)).SequenceEqual([SoundRecipes.CumOutside]));
        SoundRecipes.Pulse(1, 0.2f, SoundRecipes.Inside, layers);
        var weak = layers[0].Gain;
        SoundRecipes.Pulse(1, 1f, SoundRecipes.Inside, layers);
        t.Check($"climax: a stronger pulse is louder ({weak:F2} then {layers[0].Gain:F2})", weak < layers[0].Gain && layers[0].Gain <= 1f);

        // Rubbing along the outside for ten seconds, then lying still there for ten.
        var outside = new SoundDirector();
        var (rubs, slides, ways) = (new List<SoundLayer>(), 0, 0);
        for (var k = 0; k < 1200; k++)
        {
            if (k == 600)
                slides = rubs.Count;
            outside.Step(false, false, 0f, 0f, false, 1f / 60f, rubs);
            if (outside.Rub(0.09f + (k < 600 ? 0.03f * MathF.Sin(2f * MathF.PI * k / 60f) : 0f), 1f / 60f, rubs) > 0f)
                ways++;
        }

        var inside = SoundRecipes.Slide(1, 1f, 0.5f).Gain;
        t.Check($"outside: rubbing there is a soft slide now and then, no hit and nothing else ({slides} in ten seconds for {ways} strokes), and lying still there is silent",
            slides is >= 6 and <= 14 && rubs.Count == slides && ways is >= 9 and <= 11 && rubs.All(layer => layer.Pool is SoundRecipes.SlideSlow or SoundRecipes.SlideFast && layer.Gain < 0.75f * inside));

        var light = SoundRecipes.SlapHit(0.4f, layers);
        var (lightPool, lightGain) = (layers[0].Pool, layers[0].Gain);
        var hard = SoundRecipes.SlapHit(1f, layers);
        t.Check("slap: a light one is a smack, a hard one is louder with weight under it", light == 1 && lightPool == SoundRecipes.Slap && hard == 2 && layers[0].Pool == SoundRecipes.Slap && layers[0].Gain > lightGain && layers[1].Pool == SoundRecipes.Low);
        t.Check("groups: each category goes by its own switch and volume, the gags by their own switch",
            SoundRecipes.GroupOf(SoundRecipes.Sticky) == SoundGroup.Thrust && SoundRecipes.GroupOf(SoundRecipes.Enter) == SoundGroup.Slide && SoundRecipes.GroupOf(SoundRecipes.SlideFast) == SoundGroup.Slide
            && SoundRecipes.GroupOf(SoundRecipes.MouthOut) == SoundGroup.Mouth && SoundRecipes.GroupOf(SoundRecipes.MouthGag) == SoundGroup.Gag && SoundRecipes.GroupOf(SoundRecipes.CumDrip) == SoundGroup.Climax);

        List<string> InAMouth(bool gags, float share, float seconds = 30f)
        {
            var director = new SoundDirector { Gags = gags };
            var now = new List<SoundLayer>();
            var pools = new List<string>();
            for (var k = 0; k < (int)(seconds * 60f); k++)
            {
                now.Clear();
                director.Step(true, true, 0.08f + 0.04f * MathF.Sin(2f * MathF.PI * 1.5f * k / 60f), share, false, 1f / 60f, now);
                pools.AddRange(now.Select(layer => layer.Pool));
            }

            now.Clear();
            for (var k = 0; k < 60; k++)
                director.Step(false, true, 0f, 0f, false, 1f / 60f, now);
            pools.AddRange(now.Select(layer => layer.Pool));
            return pools;
        }

        var shallow = InAMouth(true, 0.4f);
        var deepNoGags = InAMouth(false, 0.95f);
        var deep = InAMouth(true, 0.95f);
        t.Check("a mouth: it begins with going in and ends with the pop, and has no thrust or slide sounds",
            shallow[0] == SoundRecipes.MouthIn && shallow[^1] == SoundRecipes.MouthOut && shallow.All(pool => SoundRecipes.GroupOf(pool) is SoundGroup.Mouth or SoundGroup.Gag));
        t.Check("a mouth: shallow strokes have no deep layer and no gags, even with gags on", !shallow.Contains(SoundRecipes.MouthDeep) && !shallow.Contains(SoundRecipes.MouthGag));
        t.Check("a mouth: with gags off, deep strokes have the deep layer and no gag", deepNoGags.Contains(SoundRecipes.MouthDeep) && !deepNoGags.Contains(SoundRecipes.MouthGag));
        var gagCount = deep.Count(pool => pool == SoundRecipes.MouthGag);
        t.Check($"a mouth: with gags on, deep hard strokes gag now and then, not with every stroke ({gagCount} in 45 strokes)", gagCount is >= 4 and <= 19);

        var scene = new SoundDirector();
        var heard = new List<SoundLayer>();
        void Strokes(float seconds, bool isIn = true, bool mouth = false)
        {
            for (var k = 0; k < (int)(seconds * 60f); k++)
                scene.Step(isIn, mouth, isIn ? 0.08f + 0.04f * MathF.Sin(2f * MathF.PI * 1.2f * k / 60f) : 0f, 0.5f, false, 1f / 60f, heard);
        }

        Strokes(5f);
        heard.Clear();
        scene.Pulse(0, 1f, heard);
        scene.Pulse(1, 0.6f, heard);
        t.Check("a climax: while inside, its pulses are the inside ones", heard.Select(layer => layer.Pool).SequenceEqual([SoundRecipes.CumFirst, SoundRecipes.CumLow, SoundRecipes.CumInside, SoundRecipes.CumLow]));
        heard.Clear();
        Strokes(1f, isIn: false);
        t.Check($"a climax: coming out afterwards drips, once ({string.Join(", ", heard.Select(layer => layer.Pool))})",
            heard.Count(layer => layer.Pool == SoundRecipes.CumDrip) == 1 && heard.Any(layer => layer.Pool == SoundRecipes.SlideFast && layer.Rate == SoundRecipes.LeaveRate));
        heard.Clear();
        scene.Pulse(2, 0.8f, heard);
        t.Check("a climax: a pulse after it has come out lands outside", heard.Select(layer => layer.Pool).SequenceEqual([SoundRecipes.CumOutside]));
        heard.Clear();
        Strokes(3f);
        Strokes(1f, isIn: false);
        t.Check("a climax: going in and out again without a new climax inside does not drip again", heard.All(layer => layer.Pool != SoundRecipes.CumDrip));

        Strokes(3f, mouth: true);
        heard.Clear();
        scene.Pulse(0, 1f, heard);
        scene.Pulse(1, 0.7f, heard);
        t.Check("a climax: in a mouth, the throat first and then a swallow", heard.Select(layer => layer.Pool).SequenceEqual([SoundRecipes.CumThroat, SoundRecipes.MouthSwallow]));

        var own = new SoundDirector { CumPack = false };
        heard.Clear();
        t.Check("a climax: with the user's own climax files, the pack adds nothing and says so", !own.Pulse(0, 1f, heard) && heard.Count == 0);
    }

    /// <summary> Where a sound comes from: quieter and duller with distance, and more on the side it is on. </summary>
    private static void Places(T t)
    {
        var ear = new Ear(new System.Numerics.Vector3(0f, 2f, 0f), System.Numerics.Vector3.UnitX);
        System.Numerics.Vector3 At(float right, float ahead) => new(right, 2f, ahead);

        t.Check("places: with no camera known, or no place, a sound is heard as if right here",
            SoundPlace.From(At(3f, 3f), null, 30f, true) == Heard.Here && SoundPlace.From(null, ear, 30f, true) == Heard.Here);

        var near = SoundPlace.From(At(0f, 6f), ear, 30f, true);
        var mid = SoundPlace.From(At(0f, 18f), ear, 30f, true);
        var edge = SoundPlace.From(At(0f, 30f), ear, 30f, true);
        t.Check($"places: straight ahead and near, it is full and the same in both ears ({near.Left:F2} / {near.Right:F2})", MathF.Abs(near.Left - 1f) < 0.01f && MathF.Abs(near.Right - 1f) < 0.01f);
        t.Check($"places: further away it is quieter and duller, and gone where sounds stop carrying ({mid.Left:F2} at 18 m, {edge.Left:F2} at 30 m)",
            mid.Left is > 0.2f and < 0.8f && mid.Clear < near.Clear && edge.Left < 0.001f);

        var last = 2f;
        var falls = true;
        for (var metres = 0f; metres <= 40f; metres += 0.5f)
        {
            var loud = SoundPlace.Loudness(metres, 30f);
            falls &= loud <= last + 1e-6f && loud is >= 0f and <= 1f;
            last = loud;
        }

        t.Check("places: it never gets louder with distance, and has no step in it", falls);
        t.Check("places: carrying further makes a far sound louder", SoundPlace.Loudness(15f, 60f) > SoundPlace.Loudness(15f, 20f));

        var right = SoundPlace.From(At(4f, 1f), ear, 30f, true);
        var left = SoundPlace.From(At(-4f, 1f), ear, 30f, true);
        t.Check($"places: to the right it is louder in the right ear, to the left in the left ({right.Left:F2} / {right.Right:F2})",
            right.Right > right.Left && left.Left > left.Right && MathF.Abs(right.Right - left.Left) < 0.001f);
        t.Check($"places: never all of it in one ear ({right.Left:F2} in the far ear)", right.Left > 0.2f);
        t.Check("places: to the side it is as loud in all as straight ahead", MathF.Abs(right.Left * right.Left + right.Right * right.Right - 2f) < 0.01f);

        var flat = SoundPlace.From(At(4f, 1f), ear, 30f, false);
        t.Check("places: with left and right off, both ears get the same", MathF.Abs(flat.Left - flat.Right) < 1e-6f && flat.Left > 0.99f);
        t.Check("places: a place that is no place is heard as if right here", SoundPlace.From(new System.Numerics.Vector3(float.NaN, 0f, 0f), ear, 30f, true) == Heard.Here);
    }

    /// <summary> The user's choices of how wet and how heavy it sounds. </summary>
    private static void Choices(T t)
    {
        t.Check("choices: Builds by itself follows the scene; the others hold it dry, wet or sloppy",
            SoundRecipes.Wetness(0.4f, 0) == 0.4f && SoundRecipes.Wetness(0.9f, 1) < SoundRecipes.DryBelow
            && SoundRecipes.Wetness(0f, 2) is > SoundRecipes.DryBelow and < SoundRecipes.SoakedFrom && SoundRecipes.Wetness(0f, 3) >= SoundRecipes.SoakedFrom);

        var layers = new SoundLayer[3];
        var softThump = Enumerable.Range(0, 11).Any(i => SoundRecipes.Hit(SoundRecipes.Weighted(i / 10f, 0), 0.5f, 0.5f, layers) > 1);
        var natural = Enumerable.Range(0, 11).Count(i => SoundRecipes.Hit(SoundRecipes.Weighted(i / 10f, 1), 0.5f, 0.5f, layers) > 1);
        var heavy = Enumerable.Range(0, 11).Count(i => SoundRecipes.Hit(SoundRecipes.Weighted(i / 10f, 2), 0.5f, 0.5f, layers) > 1);
        t.Check($"choices: Soft never has the thump, Heavy has it under more hits than Natural ({natural} then {heavy} of 11)", !softThump && heavy > natural && natural > 0);

        List<string> HitsWith(int wetChoice)
        {
            var director = new SoundDirector { WetChoice = wetChoice };
            var now = new List<SoundLayer>();
            var pools = new List<string>();
            for (var k = 0; k < 60 * 90; k++)
            {
                now.Clear();
                director.Step(true, false, 0.08f + 0.04f * MathF.Sin(2f * MathF.PI * 1.2f * k / 60f), 0.5f, false, 1f / 60f, now);
                pools.AddRange(now.Select(layer => layer.Pool).Where(pool => pool.StartsWith("thrust", StringComparison.Ordinal) && pool != SoundRecipes.Low));
            }

            return pools;
        }

        var dry = HitsWith(1);
        var sloppy = HitsWith(3);
        t.Check($"choices: Always dry stays dry through a long scene ({dry.Count} hits)", dry.Count > 60 && dry.All(pool => pool == SoundRecipes.Dry));
        t.Check("choices: Always sloppy is sticky from the first stroke", sloppy.Count > 60 && sloppy.Take(5).All(pool => pool is SoundRecipes.Sticky or SoundRecipes.Soft) && sloppy.Contains(SoundRecipes.Sticky) && !sloppy.Contains(SoundRecipes.Dry));
    }

    private static void ThePack(T t)
    {
        var here = typeof(SoundPackTests).Assembly;
        var list = SoundPack.ReadList(here);
        t.Check("sound pack: its list is inside the plugin and reads", list is { Pools.Count: > 0 });
        if (list == null)
            return;

        var missing = SoundRecipes.All.Concat(Voices.Pools).Where(name => list.Pools.All(pool => pool.Id != name)).ToList();
        t.Check($"sound pack: every category a recipe names is in it ({(missing.Count == 0 ? "all" : string.Join(", ", missing) + " missing")})", missing.Count == 0);
        t.Check($"sound pack: every category has 1 to 8 sounds, one of a voice up to 24, to stay small ({string.Join(", ", list.Pools.Select(pool => $"{pool.Id} {pool.Clips.Count}"))})",
            list.Pools.All(pool => pool.Clips.Count >= 1 && pool.Clips.Count <= (Voices.IdOf(pool.Id).Length > 0 ? 24 : 8)));

        var bytes = 0L;
        var unread = new List<string>();
        var offLength = new List<string>();
        foreach (var clip in list.Pools.SelectMany(pool => pool.Clips))
        {
            var data = SoundPack.Bytes(here, clip.File);
            bytes += data?.Length ?? 0;
            var read = data == null ? null : ScdReader.OggVorbis(data, SoundFiles.MostSeconds);
            if (read == null || read.Samples.Length == 0)
            {
                unread.Add(clip.File);
                continue;
            }

            var seconds = read.Samples.Length / (float)(read.Channels * read.Rate);
            if (MathF.Abs(seconds - clip.Seconds) > 0.06f || seconds < 0.05f || seconds > (clip.File.Contains(".peak.", StringComparison.Ordinal) ? 3.5f : 3f))
                offLength.Add($"{clip.File} {seconds:F2} s");
        }

        t.Check($"sound pack: every sound in the list is there and plays ({(unread.Count == 0 ? "all" : string.Join(", ", unread))})", unread.Count == 0);
        t.Check($"sound pack: each is as long as the list says, and short ({(offLength.Count == 0 ? "all" : string.Join(", ", offLength))})", offLength.Count == 0);
        t.Check($"sound pack: it stays under 7 MB ({bytes / 1024} KB)", bytes is > 0 and < 7L * 1024 * 1024);

        var said = new List<string>();
        var loaded = SoundPack.Load(here, SoundVoice.MixRate, said);
        t.Check($"sound pack: read for the mixer, every category has its sounds ({loaded.Values.Sum(pool => pool.Length)} sounds{(said.Count > 0 ? "; " + string.Join("; ", said) : string.Empty)})",
            said.Count == 0 && list.Pools.All(pool => loaded.TryGetValue(pool.Id, out var clips) && clips.Length == pool.Clips.Count));

        var thanked = Contributors.Groups.SelectMany(group => group.People).Select(person => person.Name).ToHashSet(StringComparer.Ordinal);
        var makers = list.Pools.SelectMany(pool => pool.Clips).Select(clip => clip.By).Where(name => name.Length > 0).Distinct().ToList();
        var unthanked = makers.Where(name => !thanked.Contains(name)).ToList();
        t.Check($"sound pack: everyone whose sounds are in it is on the Contributors tab ({string.Join(", ", makers)})", makers.Count > 0 && unthanked.Count == 0);
        t.Check("sound pack: every sound says who made it, and the pack says on what terms",
            list.Pools.All(pool => pool.Clips.All(clip => clip.By.Length > 0)) && makers.All(name => list.Credits.Any(credit => credit.Name == name && credit.Terms.Length > 0)));
    }

    private static void Decks(T t)
    {
        var deck = new SoundDeck(5, 12345);
        var drawn = Enumerable.Range(0, 200).Select(_ => deck.Draw()).ToList();
        var rounds = Enumerable.Range(0, 40).All(r => drawn.Skip(r * 5).Take(5).Distinct().Count() == 5);
        var twice = Enumerable.Range(1, 199).Any(i => drawn[i] == drawn[i - 1]);
        t.Check("sound deck: every sound plays once before any plays twice", rounds);
        t.Check("sound deck: never the same one twice in a row, also where the deck is shuffled anew", !twice);
        var orders = Enumerable.Range(0, 40).Select(r => string.Join("", drawn.Skip(r * 5).Take(5))).Distinct().Count();
        t.Check($"sound deck: the order changes from round to round ({orders} orders in 40 rounds)", orders >= 15);
        var alone = new SoundDeck(1, 1);
        t.Check("sound deck: one sound alone just plays, again and again; none at all says so", alone.Draw() == 0 && alone.Draw() == 0 && new SoundDeck(0, 1).Draw() == -1);

        // The checks with a fixed seed are tuned to these numbers: with others they would hear another round.
        var (one, none) = (new Chances(1), new Chances(0));
        var numbers = new[] { one.Next(), one.Next(), one.Next() };
        t.Check($"chance: the same numbers for the same seed ({string.Join(", ", numbers)}), and a seed of 0 is no dead end", numbers is [270369u, 67634689u, 2647435461u] && none.Next() != none.Next() && none.Share() is >= 0f and <= 1f);
    }

    private static string PoolOf(float hard, float wet, float chance = 0.5f)
    {
        var layers = new SoundLayer[3];
        SoundRecipes.Hit(hard, wet, chance, layers);
        return layers[0].Pool;
    }

    private static void Recipes(T t)
    {
        t.Check("recipes: a slow stroke in a wet scene is a soft hit", PoolOf(0.2f, 0.5f) == SoundRecipes.Soft);
        t.Check("recipes: a middling one a wet hit, a hard one a hard hit", PoolOf(0.55f, 0.5f) == SoundRecipes.Wet && PoolOf(0.9f, 0.5f) == SoundRecipes.Hard);
        t.Check("recipes: while the scene is dry, every hit is a dry one", PoolOf(0.2f, 0.1f) == SoundRecipes.Dry && PoolOf(0.9f, 0.1f) == SoundRecipes.Dry);
        t.Check("recipes: once soaked, middling and hard hits are sticky; soft ones stay soft", PoolOf(0.55f, 0.9f) == SoundRecipes.Sticky && PoolOf(0.9f, 0.9f) == SoundRecipes.Sticky && PoolOf(0.2f, 0.9f) == SoundRecipes.Soft);

        var layers = new SoundLayer[3];
        var soft = SoundRecipes.Hit(0.5f, 0.5f, 0.5f, layers);
        var hard = SoundRecipes.Hit(0.95f, 0.5f, 0.5f, layers);
        t.Check("recipes: only a hard hit has the low thump under it", soft == 1 && hard == 2 && layers[1].Pool == SoundRecipes.Low);
        var harder = layers[1].Gain;
        SoundRecipes.Hit(0.75f, 0.5f, 0.5f, layers);
        t.Check($"recipes: the harder the hit, the more of the thump ({layers[1].Gain:F2} then {harder:F2})", layers[1].Gain < harder && harder <= 1f);

        var near = Enumerable.Range(0, 11).Select(i => PoolOf(0.55f, SoundRecipes.SoakedFrom, i / 10f)).Distinct().ToList();
        t.Check("recipes: at the border between wet and soaked, hits come from both sets rather than switching at once", near.Contains(SoundRecipes.Wet) && near.Contains(SoundRecipes.Sticky));

        var slowIn = SoundRecipes.Slide(1, 0.1f, 0.5f);
        var slowOut = SoundRecipes.Slide(-1, 0.1f, 0.5f);
        var fastIn = SoundRecipes.Slide(1, 0.9f, 0.5f);
        t.Check("recipes: the way in sounds lower than the way out", slowIn.Rate < slowOut.Rate);
        t.Check("recipes: a slow stroke takes a slow slide, a fast one a fast slide played quicker and louder",
            slowIn.Pool == SoundRecipes.SlideSlow && fastIn.Pool == SoundRecipes.SlideFast && fastIn.Rate > slowIn.Rate && fastIn.Gain > slowIn.Gain);
        t.Check("recipes: slides stay under the hits, and are quieter while it is dry", fastIn.Gain < 0.6f && SoundRecipes.Slide(1, 0.5f, 0f).Gain < SoundRecipes.Slide(1, 0.5f, 1f).Gain);
        t.Check("recipes: going in has its own sound; coming out is a quick wet slide, quicker than a slow stroke's", SoundRecipes.Entry(true, 0.5f).Pool == SoundRecipes.Enter
            && SoundRecipes.Entry(false, 0.5f).Pool == SoundRecipes.SlideFast && SoundRecipes.Entry(false, 0.5f).Rate > SoundRecipes.Slide(-1, 0f, 0.5f).Rate);

        var every = new List<SoundLayer> { slowIn, slowOut, fastIn, SoundRecipes.Entry(true, 1f), SoundRecipes.Entry(false, 1f) };
        for (var h = 0; h <= 10; h++)
        {
            for (var w = 0; w <= 10; w++)
            {
                var count = SoundRecipes.Hit(h / 10f, w / 10f, 0.5f, layers);
                every.AddRange(layers.Take(count));
            }
        }

        t.Check("recipes: no sound is louder than full, and each plays near its own speed",
            every.All(layer => layer.Gain is > 0f and <= 1f && layer.Rate is > 0.8f and < 1.4f && layer.Strength is >= 0f and <= 1f && SoundRecipes.All.Contains(layer.Pool)));
    }

    /// <summary> Strokes into a SlideBeat: the ways it told, in order, with how fast. </summary>
    private static List<(int Way, float Fast, float At)> SlidesOf(float hertz, float halfWay, float seconds, float fps, float jitter = 0f)
    {
        var beat = new SlideBeat();
        var told = new List<(int, float, float)>();
        var dt = 1f / fps;
        for (var k = 0; k < (int)(seconds * fps); k++)
        {
            var time = k * dt;
            var depth = 0.10f + halfWay * MathF.Sin(2f * MathF.PI * hertz * time) + jitter * MathF.Sin(2f * MathF.PI * 11f * time);
            var way = beat.Step(depth, dt, out var fast);
            if (way != 0)
                told.Add((way, fast, time));
        }

        return told;
    }

    private static void Slides(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var slow = SlidesOf(0.5f, 0.03f, 8f, fps);
            var alternates = Enumerable.Range(1, slow.Count - 1).All(i => slow[i].Way == -slow[i - 1].Way);
            t.Check($"slides at {fps:0} fps: slow strokes give one slide each way, in turn ({slow.Count} in 4 strokes)", slow.Count is >= 7 and <= 9 && alternates);
            t.Check($"slides at {fps:0} fps: a slow stroke is a slow slide ({slow.Max(s => s.Fast):F2})", slow.All(s => s.Fast < 0.5f));

            var quick = SlidesOf(1.5f, 0.04f, 4f, fps);
            t.Check($"slides at {fps:0} fps: quick deep strokes are fast slides ({quick.Min(s => s.Fast):F2} at the least)", quick.Count >= 6 && quick.All(s => s.Fast >= 0.5f));

            var racing = SlidesOf(3.5f, 0.03f, 4f, fps);
            var closest = Enumerable.Range(1, Math.Max(0, racing.Count - 1)).Select(i => racing[i].At - racing[i - 1].At).DefaultIfEmpty(1f).Min();
            t.Check($"slides at {fps:0} fps: at a racing pace they do not pile up ({racing.Count} in 4 s, {closest:F2} s apart at the least)", racing.Count is >= 6 and <= 16 && closest >= SlideBeat.LeastApart - 0.04f);

            t.Check($"slides at {fps:0} fps: a shake, or a plug held still, makes none", SlidesOf(1f, 0.0015f, 4f, fps).Count == 0 && SlidesOf(1f, 0f, 4f, fps, jitter: 0.0015f).Count == 0);
        }

        var first = SlidesOf(1f, 0.03f, 1.2f, 60f);
        t.Check($"slides: a way in is told while the plug is still going in, before the hit at the bottom ({(first.Count > 0 ? first[0].At : -1f):F2} s into a stroke that bottoms at 0.25 s)",
            first.Count > 0 && first[0].Way == 1 && first[0].At < 0.25f);
    }

    private static void Entries(T t)
    {
        var beat = new EntryBeat();
        var dt = 1f / 60f;
        var told = new List<int>();
        void Hold(bool isIn, float seconds)
        {
            for (var k = 0; k < (int)(seconds * 60f); k++)
            {
                var said = beat.Step(isIn, dt);
                if (said != 0)
                    told.Add(said);
            }
        }

        Hold(false, 1f);
        Hold(true, 2f);
        Hold(false, 1f);
        t.Check("entries: going in and coming out are each told once", told.SequenceEqual([1, -1]));

        told.Clear();
        Hold(true, 2f);
        for (var k = 0; k < 6; k++)
        {
            Hold(false, 0.05f);
            Hold(true, 0.05f);
        }

        t.Check($"entries: a flicker at the opening is told once at the most ({told.Count(said => said != 0) - 1} more after the first)", told.Count <= 3 && told[0] == 1);
    }

    private static void WetBuilds(T t)
    {
        var wet = new Wetness();
        t.Check("wetness: a scene starts dry", wet.Level < SoundRecipes.DryBelow);
        var dt = 1f / 60f;
        var strokes = 0;
        var wetAt = -1;
        var soakedAt = -1;
        for (var k = 0; k < 60 * 240; k++)
        {
            var hit = k % 60 == 0 ? 0.6f : 0f;
            strokes += hit > 0f ? 1 : 0;
            wet.Step(true, hit, false, dt);
            if (wetAt < 0 && wet.Level >= SoundRecipes.DryBelow)
                wetAt = strokes;
            if (soakedAt < 0 && wet.Level >= SoundRecipes.SoakedFrom)
                soakedAt = strokes;
        }

        t.Check($"wetness: it is wet after some strokes and soaked after many more ({wetAt} and {soakedAt} strokes at one a second)", wetAt is >= 5 and <= 30 && soakedAt is >= 30 and <= 120);
        t.Check("wetness: it never goes past soaked", wet.Level <= 1f);

        var before = wet.Level;
        for (var k = 0; k < 60 * 60; k++)
            wet.Step(false, 0f, false, dt);
        t.Check($"wetness: with nothing in, it dries slowly ({before:F2} to {wet.Level:F2} in a minute)", wet.Level < before && wet.Level > before - 0.4f);

        var fresh = new Wetness();
        fresh.Step(true, 0f, true, dt);
        t.Check("wetness: a climax inside makes it wet at once", fresh.Level >= SoundRecipes.DryBelow);
    }

    /// <summary> A whole scene through the director: going in, forty strokes that get quicker, a climax, more strokes, coming out. </summary>
    private static void AScene(T t)
    {
        var director = new SoundDirector();
        var dt = 1f / 60f;
        var heard = new List<(float At, SoundLayer Layer)>();
        var now = new List<SoundLayer>();
        var time = 0f;
        var hits = 0;
        void Run(float seconds, Func<float, (bool In, float Depth)> where, bool mouth = false, bool layered = true, bool pulseAtStart = false)
        {
            for (var k = 0; k < (int)(seconds * 60f); k++)
            {
                var (isIn, depth) = where(k * dt);
                now.Clear();
                (director.PlapPack, director.MouthPack) = (layered, layered);
                hits += director.Step(isIn, mouth, depth, 0.5f, pulseAtStart && k == 0, dt, now) > 0f ? 1 : 0;
                foreach (var layer in now)
                    heard.Add((time, layer));
                time += dt;
            }
        }

        for (var k = 0; k < 60; k++)
            director.Rest(dt);
        Run(20f, at => (true, 0.08f + 0.03f * MathF.Sin(2f * MathF.PI * 0.7f * at - MathF.PI / 2f)));
        var early = heard.ToList();
        Run(40f, at => (true, 0.08f + 0.04f * MathF.Sin(2f * MathF.PI * 1.6f * at - MathF.PI / 2f)));
        var beforeClimax = heard.Count;
        Run(20f, at => (true, 0.08f + 0.04f * MathF.Sin(2f * MathF.PI * 1.6f * at - MathF.PI / 2f)), pulseAtStart: true);
        var late = heard.Skip(beforeClimax).ToList();
        Run(1f, _ => (false, 0f));

        t.Check("a scene: it begins with going in and ends with the quick slide of coming out", heard.Count > 2 && heard[0].Layer.Pool == SoundRecipes.Enter
            && heard[^1].Layer.Pool == SoundRecipes.SlideFast && heard[^1].Layer.Rate == SoundRecipes.LeaveRate);
        t.Check($"a scene: the first hits are dry ({string.Join(", ", early.Select(h => h.Layer.Pool).Where(p => p.StartsWith("thrust", StringComparison.Ordinal)).Distinct())})",
            early.Where(h => h.Layer.Pool.StartsWith("thrust", StringComparison.Ordinal)).Take(3).All(h => h.Layer.Pool == SoundRecipes.Dry));
        t.Check($"a scene: after a climax inside, quick hard strokes are sticky ({string.Join(", ", late.Select(h => h.Layer.Pool).Distinct())})",
            late.Count(h => h.Layer.Pool == SoundRecipes.Sticky) > late.Count(h => h.Layer.Pool is SoundRecipes.Wet or SoundRecipes.Hard or SoundRecipes.Dry));
        var slides = heard.Count(h => h.Layer.Pool.StartsWith("slide", StringComparison.Ordinal));
        t.Check($"a scene: strokes have slides as well as hits ({slides} slides, {hits} hits)", hits > 80 && slides > hits / 2);
        t.Check("a scene: the hard strokes have the thump under them", heard.Any(h => h.Layer.Pool == SoundRecipes.Low));

        var pools = heard.Select(h => h.Layer.Pool).Distinct().ToList();
        t.Check($"a scene: it draws on most of the thrust and slide sounds ({pools.Count} categories)", pools.Count >= 7);

        heard.Clear();
        hits = 0;
        director = new SoundDirector();
        Run(6f, at => (true, 0.08f + 0.03f * MathF.Sin(2f * MathF.PI * 1f * at - MathF.PI / 2f)), mouth: true);
        Run(1f, _ => (false, 0f), mouth: true);
        t.Check($"a scene: in a mouth the strokes are told and only a mouth's sounds play ({hits} strokes, {heard.Count} sounds)",
            hits >= 5 && heard.Count >= hits && heard.All(h => SoundRecipes.GroupOf(h.Layer.Pool) == SoundGroup.Mouth));

        heard.Clear();
        hits = 0;
        director = new SoundDirector();
        Run(6f, at => (true, 0.08f + 0.03f * MathF.Sin(2f * MathF.PI * 1f * at - MathF.PI / 2f)), layered: false);
        t.Check($"a scene: with the user's own files, the strokes are still told and the pack stays silent ({hits} strokes)", hits >= 5 && heard.Count == 0);
    }
}
