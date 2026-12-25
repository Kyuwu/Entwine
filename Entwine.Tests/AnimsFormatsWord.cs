using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> "anims-formats [count] [seed]": the readers of quantized and predictive clips on the owner's mods, read only. Takes that many clips of the two formats at random, and as many plain
/// ones beside them, and prints for each kind what a movement that is read rightly has: turns that are turns, frames that follow each other, limbs as long as the body's, loops that close.
/// "anims-formats twins [count] [seed]" looks for clips that are in one of the two formats and in another one as well, and says how far apart the two are.
/// "anims-formats pairs FILE" does the same for pairs of paths, one pair a line, a tab in between; "anims-formats speed" says how long reading takes. </summary>
internal static class AnimsFormatsWord
{
    private const string Mods = "E:/DAWNTRAILMODS";

    private static readonly (byte[] Name, ClipFormat Format)[] Names =
    [
        ("hkaInterleavedUncompressedAnimation"u8.ToArray(), ClipFormat.Interleaved), ("hkaSplineCompressedAnimation"u8.ToArray(), ClipFormat.Spline),
        ("hkaQuantizedAnimation"u8.ToArray(), ClipFormat.Quantized), ("hkaPredictiveCompressedAnimation"u8.ToArray(), ClipFormat.Predictive),
    ];

    public static int Run(string[] args)
    {
        if (!Directory.Exists(Mods))
        {
            Console.WriteLine($"no mods at {Mods}");
            return 0;
        }

        if (args is ["pairs", var list])
            return Pairs(File.ReadLines(list).Select(l => l.Split('\t')).Where(p => p.Length == 2).Select(p => (p[0], p[1])).ToList());

        if (args is ["speed"])
            return Speed();

        var twins = args.Contains("twins");
        var numbers = args.Where(a => int.TryParse(a, out _)).Select(a => int.Parse(a, CultureInfo.InvariantCulture)).ToArray();
        var count = numbers.Length > 0 ? numbers[0] : 300;
        var seed = numbers.Length > 1 ? numbers[1] : 1;
        var files = Directory.EnumerateFiles(Mods, "*.pap", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        return twins ? Twins(files, count, seed) : Sample(files, count, seed);
    }

    // ---- a random sample ----

    private static int Sample(string[] files, int count, int seed)
    {
        new Random(seed).Shuffle(files);
        var bad = 0;
        foreach (var format in new[] { ClipFormat.Quantized, ClipFormat.Predictive, ClipFormat.Interleaved })
        {
            var took = new List<string>();
            foreach (var part in files.Chunk(512))
            {
                took.AddRange(part.AsParallel().AsOrdered().Where(f => Head(f, out _) == format));
                if (took.Count >= count)
                    break;
            }

            var all = new ConcurrentBag<Measured>();
            Parallel.ForEach(took.Take(count), f => Measure(f, all, format));
            bad += Print(format, took.Take(count).Count(), all.ToArray());
        }

        return bad == 0 ? 0 : 1;
    }

    /// <summary> What one clip looks like once read. Degrees and metres. </summary>
    private sealed record Measured(string Path, string Name, string? Refused)
    {
        public int Tracks, Frames, AtRest;
        public float Worst, Typical;
        public float[] Limbs = [];
        public float? Closing, Tail;
        public bool Moves;
        public long Steps, Jumps;
    }

    private static void Measure(string path, ConcurrentBag<Measured> into, ClipFormat format)
    {
        ClipFile file;
        try
        {
            file = ClipFile.Read(File.ReadAllBytes(path));
        }
        catch (InvalidDataException e)
        {
            into.Add(new Measured(path, "", "file: " + e.Message));
            return;
        }

        foreach (var entry in file.Pap.Entries)
        {
            var clip = file.Of(entry);
            if (clip.Format != format)
                continue;

            var body = file.Pap.IsHuman && entry.Face == 0 ? Body(file.Pap.ModelId, clip) : null;
            try
            {
                var tracks = ClipTracks.Open(clip, body)!;
                tracks.Check();
                into.Add(Look(path, entry.Name, clip, tracks, body));
            }
            catch (InvalidDataException e)
            {
                into.Add(new Measured(path, entry.Name, e.Message));
            }
        }
    }

    private static readonly string[] Limbs = ["j_ude_b_l", "j_ude_b_r", "j_te_l", "j_te_r", "j_asi_c_l", "j_asi_c_r", "j_asi_d_l", "j_asi_d_r", "j_sebo_b", "j_sebo_c", "j_kao"];

    private static Measured Look(string path, string name, Clip clip, IClipTracks tracks, ClipBody? body)
    {
        var made = new Measured(path, name, null) { Tracks = tracks.Tracks, Frames = tracks.Frames, AtRest = tracks is QuantizedTracks q ? q.AtRest : 0 };
        QsTransform[] before = new QsTransform[tracks.Tracks], now = new QsTransform[tracks.Tracks], first = new QsTransform[tracks.Tracks];
        var angles = new List<float>();
        var moved = new float[tracks.Frames];
        var limbs = new List<float>();
        for (var f = 0; f < tracks.Frames; f++)
        {
            tracks.Sample(TimeOf(tracks, f), default, now);
            for (var i = 0; i < now.Length; i++)
            {
                if (!(MathF.Abs(now[i].Rotation.Length() - 1f) < 1e-4f))
                    return new Measured(path, name, $"a turn of length {now[i].Rotation.Length()}");
                if (f == 0)
                    continue;
                var angle = Angle(before[i].Rotation, now[i].Rotation);
                angles.Add(angle);
                moved[f] += angle;
                made.Steps++;
                if (angle > 45f)
                    made.Jumps++;
            }

            if (f == 0)
                now.CopyTo(first, 0);
            if (body != null)
                foreach (var limb in Limbs)
                {
                    var bone = body.IndexOf(limb);
                    var track = Array.IndexOf(clip.Bones, bone);
                    if (bone >= 0 && track >= 0)
                        limbs.Add(Move(now[track]).Length() / Move(body.Rest[bone]).Length());
                }

            (before, now) = (now, before);
        }

        // The last frames are of a block that is not full. They must go on like the ones before: the last step beside the largest of the ten before it.
        if (tracks.Frames > 12 && moved.AsSpan(tracks.Frames - 11, 10).ToArray().Max() is > 1f and var usual)
            made.Tail = moved[^1] / usual;
        angles.Sort();
        made.Worst = angles.Count > 0 ? angles[^1] : 0f;
        made.Typical = angles.Count > 0 ? angles[(int)(0.99 * (angles.Count - 1))] : 0f;
        made.Moves = made.Worst > 0.05f;
        made.Limbs = limbs.ToArray();
        if (name.EndsWith("_loop", StringComparison.Ordinal) || name.EndsWith("_2lp", StringComparison.Ordinal))
            made.Closing = first.Select((t, i) => Angle(t.Rotation, before[i].Rotation)).Max();
        return made;
    }

    private static int Print(ClipFormat format, int files, Measured[] all)
    {
        var good = all.Where(m => m.Refused == null).ToArray();
        Console.WriteLine($"{format}: {files} files, {all.Length} clips, {good.Length} read, {all.Length - good.Length} refused");
        foreach (var why in all.Where(m => m.Refused != null).GroupBy(m => m.Refused).OrderByDescending(g => g.Count()).Take(8))
            Console.WriteLine($"  refused {why.Count()}: {why.Key}   ({why.First().Path[Mods.Length..]})");
        if (good.Length == 0)
            return all.Length;

        var moving = good.Where(m => m.Moves).ToArray();
        Console.WriteLine($"  {good.Sum(m => m.Frames)} frames, {good.Sum(m => m.Steps)} turns from one frame to the next; {moving.Length} clips move");
        Console.WriteLine($"  a turn from frame to frame, 99 in 100 under (median, 95 % and worst clip): {Three(moving.Select(m => m.Typical))} degrees; steps over 45 degrees: {good.Sum(m => m.Jumps)} in {good.Count(m => m.Jumps > 0)} clips");
        var tails = good.Where(m => m.Tail != null).Select(m => m.Tail!.Value).ToArray();
        Console.WriteLine($"  the last step beside the largest of the ten before it (median, 95 %, most): {Three(tails)}; over twice as large in {tails.Count(t => t > 2f)} of {tails.Length}");
        var limbs = good.SelectMany(m => m.Limbs).ToArray();
        if (limbs.Length > 0)
            Console.WriteLine($"  limbs against the body's rest: {limbs.Count(l => MathF.Abs(l - 1f) < 0.01f) / (double)limbs.Length:P2} within 1 %, {limbs.Count(l => MathF.Abs(l - 1f) < 0.1f) / (double)limbs.Length:P2} within 10 % (of {limbs.Length}); longest {limbs.Max():F2}");
        var loops = good.Where(m => m.Closing != null).ToArray();
        if (loops.Length > 0)
            Console.WriteLine($"  loops: {loops.Length}, of which {loops.Count(m => m.Closing < 1f)} close within 1 degree on every bone, {loops.Count(m => m.Closing < 5f)} within 5");
        if (good.Any(m => m.AtRest > 0))
            Console.WriteLine($"  {good.Count(m => m.AtRest > 0)} clips leave out something that is as the body rests, up to {good.Max(m => m.AtRest)} things");
        return all.Length - good.Length;
    }

    private static string Three(IEnumerable<float> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? "none" : $"{sorted[sorted.Length / 2]:F2}, {sorted[(int)(0.95 * (sorted.Length - 1))]:F2}, {sorted[^1]:F2}";
    }

    // ---- the same movement in two formats ----

    /// <summary> Where the bones are turned to at four moments of a clip: enough to tell whether another one is the same movement. </summary>
    private sealed record Print4(string File, ClipFormat Format, int Frames, Quaternion?[] Turns);

    private const int PrintBones = 100;

    private static int Twins(string[] files, int count, int seed)
    {
        // Mods with a clip in one of the two formats and one in another, all files of each such mod, until there are enough.
        var mods = files.AsParallel().AsOrdered().Select(f => (File: f, Format: Head(f, out _), Mod: f[(Mods.Length + 1)..].Split('/', '\\')[0])).Where(h => h.Format != ClipFormat.Unknown)
            .GroupBy(h => h.Mod).Select(g => g.ToArray()).Where(g => g.Any(h => IsOurs(h.Format)) && g.Select(h => h.Format).Distinct().Count() > 1).ToArray();
        new Random(seed).Shuffle(mods);
        var took = new List<string>();
        foreach (var mod in mods)
            if (took.Count < count)
                took.AddRange(mod.Take(count - took.Count).Select(h => h.File));

        var prints = new ConcurrentBag<Print4>();
        Parallel.ForEach(took, f =>
        {
            try
            {
                var (clip, tracks) = Open(f);
                var into = new QsTransform[tracks.Tracks];
                var turns = new Quaternion?[4 * PrintBones];
                for (var k = 0; k < 4; k++)
                {
                    tracks.Sample(TimeOf(tracks, k * tracks.Frames / 4), default, into);
                    for (var i = 0; i < into.Length; i++)
                        if (clip.Bones[i] < PrintBones)
                            turns[k * PrintBones + clip.Bones[i]] = into[i].Rotation;
                }

                prints.Add(new Print4(f, clip.Format, tracks.Frames, turns));
            }
            catch (InvalidDataException)
            {
                // The sample counts what is refused.
            }
        });

        var pairs = new ConcurrentBag<(string, string)>();
        Parallel.ForEach(prints.GroupBy(p => p.Frames).Select(g => g.ToArray()), same =>
        {
            foreach (var one in same.Where(p => IsOurs(p.Format)))
                foreach (var others in same.Where(p => p.Format != one.Format).GroupBy(p => p.Format))
                    if (others.Select(o => (o.File, Alike: Alike(one, o))).MaxBy(o => o.Alike) is { Alike: > 0.6f } best)
                        pairs.Add((one.File, best.File));
        });
        Console.WriteLine($"{took.Count} files, {pairs.Count} clips with another of nearly the same movement in another format");
        return Pairs(pairs.ToList());
    }

    private static bool IsOurs(ClipFormat format) => format is ClipFormat.Quantized or ClipFormat.Predictive;

    /// <summary> The share of the bones both have that are turned the same at all four moments. 0 for clips that hardly move or have few bones in common: those are alike by chance. </summary>
    private static float Alike(Print4 a, Print4 b)
    {
        int both = 0, same = 0;
        var moves = false;
        for (var bone = 0; bone < PrintBones; bone++)
        {
            if (a.Turns[bone] is not { } first || b.Turns[bone] == null)
                continue;
            both++;
            var alike = true;
            for (var k = 0; k < 4; k++)
            {
                alike &= Angle(a.Turns[k * PrintBones + bone]!.Value, b.Turns[k * PrintBones + bone]!.Value) < 0.2f;
                moves |= Angle(first, a.Turns[k * PrintBones + bone]!.Value) > 2f;
            }

            if (alike)
                same++;
        }

        return moves && both >= 15 ? same / (float)both : 0f;
    }

    private sealed record Twin(string Path, ClipFormat Format, ClipFormat Other, int Bones, float Turn, float Place, float Size, int[] Apart, string Why)
    {
        /// <summary> How far the other clip is from the body's rest in what this one leaves out, thing by thing: of the places in metres, of the turns in degrees, of the sizes. </summary>
        public List<float> Places = [], Turns = [], Sizes = [];
    }

    private static int Pairs(List<(string A, string B)> pairs)
    {
        var all = new ConcurrentBag<Twin>();
        Parallel.ForEach(pairs, new ParallelOptions { MaxDegreeOfParallelism = 12 }, p =>
        {
            try
            {
                if (Compare(p.A, p.B) is { } twin)
                    all.Add(twin);
            }
            catch (InvalidDataException e)
            {
                all.Add(new Twin(p.A, ClipFormat.Unknown, ClipFormat.Unknown, 0, 0f, 0f, 0f, [], e.Message));
            }
        });

        foreach (var why in all.Where(t => t.Why.Length > 0).GroupBy(t => t.Why).OrderByDescending(g => g.Count()).Take(8))
            Console.WriteLine($"  not compared {why.Count()}: {why.Key}");
        var (rests, turned, sized) = (all.SelectMany(t => t.Places).ToArray(), all.SelectMany(t => t.Turns).ToArray(), all.SelectMany(t => t.Sizes).ToArray());
        if (rests.Length + turned.Length + sized.Length > 0)
            Console.WriteLine($"left out because it is as the body rests, against the other clip: {rests.Length} numbers of places, furthest {rests.Append(0f).Max() * 1000f:F4} mm; {turned.Length} turns, {turned.Append(0f).Max():F4} degrees; {sized.Length} of sizes, {sized.Count(x => x > 0.001f)} of them over a thousandth ({sized.Append(0f).Max():E1})");
        foreach (var kind in all.Where(t => t.Why.Length == 0).GroupBy(t => (t.Format, t.Other)).OrderBy(g => g.Key))
        {
            // Apart in many bones is another movement under the same name. Apart in none is the same one, and those say how good the reader is.
            var same = kind.Where(t => t.Apart.Length == 0).ToArray();
            var some = kind.Where(t => t.Apart.Length > 0 && t.Apart.Length <= t.Bones / 2).ToArray();
            Console.WriteLine($"{kind.Key.Format} against {kind.Key.Other}: {kind.Count()} compared; {same.Length} the same in every bone, {some.Length} in more than half, {kind.Count() - same.Length - some.Length} another movement");
            if (same.Length > 0)
                Console.WriteLine($"  the same ones: {same.Sum(t => t.Bones)} bones, furthest apart {same.Max(t => t.Turn):F4} degrees, {same.Max(t => t.Place) * 1000f:F4} mm, size {same.Max(t => t.Size):E1}");
            foreach (var t in some.GroupBy(t => string.Join(' ', t.Apart)).OrderByDescending(g => g.Count()).Take(10))
                Console.WriteLine($"  {t.Count()} differ in {t.First().Apart.Length} of {t.First().Bones} bones: {t.Key}   ({Path.GetFileName(t.First().Path)}); the rest within {t.Max(x => x.Turn):F4} degrees, {t.Max(x => x.Place) * 1000f:F4} mm");
        }

        return 0;
    }

    /// <summary> Two clips frame by frame on the bones both have. Null when they are not of the same length. The furthest apart is of the bones that count as the same (within half a degree and half a millimetre). </summary>
    private static Twin? Compare(string a, string b)
    {
        var (one, oneTracks) = Open(a);
        var (two, twoTracks) = Open(b);
        if (oneTracks.Frames != twoTracks.Frames || MathF.Abs(oneTracks.Duration - twoTracks.Duration) > 0.001f)
            return null;

        var of = new Dictionary<int, int>();
        for (var i = 0; i < two.Bones.Length; i++)
            of[two.Bones[i]] = i;
        var x = new QsTransform[one.Tracks];
        var y = new QsTransform[two.Tracks];
        float[] turn = new float[one.Tracks], place = new float[one.Tracks], size = new float[one.Tracks];
        for (var f = 0; f < oneTracks.Frames; f++)
        {
            oneTracks.Sample(TimeOf(oneTracks, f), default, x);
            twoTracks.Sample(TimeOf(twoTracks, f), default, y);
            for (var i = 0; i < x.Length; i++)
            {
                if (!of.TryGetValue(one.Bones[i], out var k))
                    continue;
                turn[i] = MathF.Max(turn[i], Angle(x[i].Rotation, y[k].Rotation));
                place[i] = MathF.Max(place[i], (Move(x[i]) - Move(y[k])).Length());
                size[i] = MathF.Max(size[i], (Size(x[i]) - Size(y[k])).Length());
            }
        }

        var left = oneTracks is QuantizedTracks ? LeftOut(one) : [];
        List<float> places = [], turns = [], sizes = [];
        for (var i = 0; i < x.Length && left.Length > 0; i++)
        {
            if (!of.TryGetValue(one.Bones[i], out var k) || turn[i] >= 0.5f || place[i] >= 0.0005f)
                continue;
            twoTracks.Sample(0f, default, y);
            oneTracks.Sample(0f, default, x);
            for (var c = 0; c < 3; c++)
            {
                if (left[i].Translation[c] > 1e5f)
                    places.Add(MathF.Abs(x[i].Translation[c] - y[k].Translation[c]));
                if (left[i].Scale[c] > 1e5f)
                    sizes.Add(MathF.Abs(x[i].Scale[c] - y[k].Scale[c]));
            }

            if (left[i].Rotation.X > 1e5f)
                turns.Add(Angle(x[i].Rotation, y[k].Rotation));
        }

        var common = Enumerable.Range(0, one.Tracks).Where(i => of.ContainsKey(one.Bones[i])).ToArray();
        var same = common.Where(i => turn[i] < 0.5f && place[i] < 0.0005f).ToArray();
        return new Twin(a, one.Format, two.Format, common.Length, same.Max2(i => turn[i]), same.Max2(i => place[i]), same.Max2(i => size[i]), common.Except(same).Select(i => one.Bones[i]).ToArray(), "") { Places = places, Turns = turns, Sizes = sizes };
    }

    /// <summary> What a quantized clip leaves out: the numbers that come out of it as a body puts them in, on a body that rests a million metres away. </summary>
    private static QsTransform[] LeftOut(Clip clip)
    {
        var far = new ClipBody { Rest = new QsTransform[clip.BonesNeeded] };
        Array.Fill(far.Rest, new QsTransform(new Vector4(1e6f), new Quaternion(1e6f, 0f, 0f, 0f), new Vector4(1e6f)));
        var into = new QsTransform[clip.Tracks];
        new QuantizedTracks(clip, far).Sample(0f, default, into);
        return into;
    }

    private static float Max2(this int[] of, Func<int, float> value) => of.Length == 0 ? 0f : of.Max(value);

    private static (Clip Clip, IClipTracks Tracks) Open(string path)
    {
        var file = ClipFile.Read(File.ReadAllBytes(path));
        var entry = file.Pap.Entries[0];
        var clip = file.Of(entry);
        var body = file.Pap.IsHuman && entry.Face == 0 ? Body(file.Pap.ModelId, clip) : Face(path, clip);
        var tracks = ClipTracks.Open(clip, body) ?? throw new InvalidDataException("a format that is not read");
        tracks.Check();
        return (clip, tracks);
    }

    // ---- how long it takes ----

    /// <summary> One thread, on 60 clips of each format: opening and looking a clip through, and a pose of it while it plays. </summary>
    private static int Speed()
    {
        var files = Directory.EnumerateFiles(Mods, "*.pap", SearchOption.AllDirectories).ToArray();
        new Random(1).Shuffle(files);
        foreach (var format in new[] { ClipFormat.Quantized, ClipFormat.Predictive, ClipFormat.Interleaved })
        {
            double check = 0, sample = 0;
            long samples = 0, frames = 0;
            var clips = 0;
            foreach (var bytes in files.Where(f => Head(f, out _) == format).Take(60).Select(File.ReadAllBytes))
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var file = ClipFile.Read(bytes);
                var tracks = ClipTracks.Open(file.Of(file.Pap.Entries[0]), null)!;
                tracks.Check();
                check += clock.Elapsed.TotalMilliseconds;
                clips++;
                frames += tracks.Frames;
                var into = new QsTransform[tracks.Tracks];
                clock.Restart();
                for (var t = 0f; t < tracks.Duration; t += 1f / 60f, samples++)
                    tracks.Sample(t, default, into);
                sample += clock.Elapsed.TotalMilliseconds;
            }

            Console.WriteLine($"{format}: reading and looking through {check / clips:F2} ms a clip of {frames / clips} frames; a pose at 60 a second {1000 * sample / samples:F1} us");
        }

        return 0;
    }

    // ---- small things ----

    private static float TimeOf(IClipTracks tracks, int frame) => tracks.Frames < 2 ? 0f : tracks.Duration * frame / (tracks.Frames - 1);

    private static Vector3 Size(QsTransform t) => new(t.Scale.X, t.Scale.Y, t.Scale.Z);

    private static Vector3 Move(QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);

    /// <summary> Degrees between two turns, exact for small ones too. </summary>
    private static float Angle(Quaternion a, Quaternion b)
    {
        if (Quaternion.Dot(a, b) < 0f)
            b = -b;
        return 4f * MathF.Asin(MathF.Min(1f, 0.5f * (a - b).Length())) * 180f / MathF.PI;
    }

    private static readonly ConcurrentDictionary<int, Lazy<ClipBody[]>> Bodies = new();
    private static readonly Lazy<string[]> Skeletons = new(() => Directory.EnumerateFiles(Mods, "skl_c*b0001.sklb", SearchOption.AllDirectories).ToArray());

    /// <summary> The body a clip was made on: the game's own for its model, or where the clip knows of more bones, the first body mod's that has as many. Null when there is none. </summary>
    private static ClipBody? Body(int model, Clip clip)
    {
        var bodies = Bodies.GetOrAdd(model, m => new Lazy<ClipBody[]>(() =>
        {
            lock (Bodies)
            {
                var found = new List<ClipBody>();
                if (GameInstall.Read($"chara/human/c{m:D4}/skeleton/base/b0001/skl_c{m:D4}b0001.sklb") is { } own)
                    found.Add(ClipBody.Read(own));
                foreach (var path in Skeletons.Value.Where(p => Path.GetFileName(p).Equals($"skl_c{m:D4}b0001.sklb", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        found.Add(ClipBody.Read(File.ReadAllBytes(path)));
                    }
                    catch (InvalidDataException)
                    {
                        // A skeleton that cannot be read is no body to measure with.
                    }
                }

                return found.ToArray();
            }
        })).Value;
        return bodies.FirstOrDefault(b => b.Names.Length == clip.MadeForBones) ?? bodies.FirstOrDefault(b => b.Names.Length >= clip.BonesNeeded) ?? bodies.FirstOrDefault();
    }

    /// <summary> The game's face for a face's animation, which goes by the folder it is in (chara/human/c0801/animation/f0002/...). </summary>
    private static ClipBody? Face(string path, Clip clip)
    {
        var at = System.Text.RegularExpressions.Regex.Match(path, @"[\\/](c\d{4})[\\/]animation[\\/](f\d{4})[\\/]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!at.Success)
            return null;
        lock (Bodies)
        {
            var (body, face) = (at.Groups[1].Value.ToLowerInvariant(), at.Groups[2].Value.ToLowerInvariant());
            return GameInstall.Read($"chara/human/{body}/skeleton/face/{face}/skl_{body}{face}.sklb") is { } sklb && ReadFace(sklb) is var found && found.Rest.Length >= clip.BonesNeeded ? found : null;
        }
    }

    /// <summary> Faces' skeleton files have a header of another version than bodies', so only their Havok part is looked for. </summary>
    private static ClipBody ReadFace(byte[] sklb)
    {
        var at = sklb.AsSpan().IndexOf(HkTagfile.Magic);
        return at < 0 ? new ClipBody() : ClipBody.From(HavokSkeleton.Read(HkTagfile.Read(sklb.AsSpan(at))), 0);
    }

    /// <summary> The format of a file and its first animation's name, by its first bytes. Of a file with several formats it is the last of <see cref="Names"/>, so one of the two of here. </summary>
    private static ClipFormat Head(string path, out string name)
    {
        name = "";
        var bytes = new byte[6144];
        int length;
        using (var stream = File.OpenRead(path))
            length = stream.ReadAtLeast(bytes, bytes.Length, false);
        var head = bytes.AsSpan(0, length);
        if (!PapFile.Looks(head))
            return ClipFormat.Unknown;

        var table = BitConverter.ToInt32(head[14..]);
        if (table is > 0 and < 4096 && table + 32 <= length)
            name = Encoding.ASCII.GetString(head.Slice(table, 32)).TrimEnd('\0');
        var found = ClipFormat.Unknown;
        foreach (var (word, format) in Names)
        {
            if (head.IndexOf(word) < 0)
                continue;
            found = format;
        }

        return found;
    }
}
