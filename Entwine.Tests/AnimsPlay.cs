using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> "anims-play ...": the player on the animations in the mods and the bodies in the saved scenes on this computer. Reads both, writes only into the folder given for the list. </summary>
internal static class AnimsPlay
{
    private static Vector3 V(QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);

    /// <summary> The animations of the mods, with what was seen of them kept in a folder. </summary>
    internal static AnimLibrary Library(string folder)
    {
        var library = new AnimLibrary(AnimsFind.Mods, folder, AnimsClipWord.Dressed);
        library.Refresh().Wait();
        return library;
    }

    /// <summary> "anims-play shifts FOLDER": which bones move away from where they are at rest, and whether the root does, in the game's own clips and in the mods'. </summary>
    public static int Shifts(string folder)
    {
        using var library = Library(folder);
        var keys = library.Tiles.SelectMany(t => t.Anim.Variants[0].Parts.Select(p => p.Emote.Key)).Distinct().ToArray();
        var reader = new ClipReader();
        foreach (var mods in new[] { false, true })
        {
            var clips = 0;
            var (roots, rootFar, rootTurn) = (0, 0f, 0f);
            var moved = new Dictionary<string, List<float>>();
            IEnumerable<(string Name, ClipFile File)> All()
            {
                if (!mods)
                {
                    foreach (var key in keys)
                        foreach (var model in new[] { 101, 801, 1401, 901 })
                            if (GameInstall.Read($"chara/human/c{model:D4}/animation/a0001/bt_common/{key}.pap") is { } bytes)
                                yield return ($"c{model:D4} {key}", ClipFile.Read(bytes));
                    yield break;
                }

                foreach (var tile in library.Tiles)
                    foreach (var part in tile.Anim.Parts)
                    {
                        ClipFile? file = null;
                        try { file = ClipFile.Read(reader.Load(library.PathOf(part, part.Shown!))); } catch (InvalidDataException) { }
                        if (file != null)
                            yield return (tile.Adult ? part.Mod : tile.Name, file);
                    }
            }

            foreach (var (name, file) in All())
            {
                var at = Array.FindIndex(file.Pap.Entries, e => e.Face == 0);
                if (at < 0 || !file.Pap.IsHuman || AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body)
                    continue;
                var clip = file.Of(file.Pap.Entries[at]);
                if (clip.Additive || ClipTracks.Open(clip, body) is not { } tracks)
                    continue;
                var pose = new ClipPose(clip, tracks, body, default);
                clips++;
                var most = new float[BoneMotion.Known.Length];
                var root = body.IndexOf("n_root");
                var (far, turn) = (0f, 0f);
                for (var k = 0; k <= 12; k++)
                {
                    pose.Move(clip.Duration * k / 12f);
                    far = MathF.Max(far, V(pose.Local(root)).Length());
                    turn = MathF.Max(turn, 2f * MathF.Acos(Math.Clamp(MathF.Abs(pose.Local(root).Rotation.W), 0f, 1f)));
                    for (var i = 0; i < most.Length; i++)
                        if (body.IndexOf(BoneMotion.Known[i]) is >= 0 and var b)
                            most[i] = MathF.Max(most[i], Vector3.Distance(V(pose.Local(b)), V(body.Rest[b])));
                }

                if (far > 0.001f || turn > 0.01f)
                    roots++;
                if (far > rootFar || turn > rootTurn)
                    Console.WriteLine($"  root {far * 100f:F1} cm {turn * 57.3f:F0} degrees: {name}");
                (rootFar, rootTurn) = (MathF.Max(rootFar, far), MathF.Max(rootTurn, turn));
                for (var i = 0; i < most.Length; i++)
                    (moved.TryGetValue(BoneMotion.Known[i], out var list) ? list : moved[BoneMotion.Known[i]] = []).Add(most[i]);
            }

            Console.WriteLine($"{(mods ? "mods" : "game")}: {clips} clips, the root moves in {roots}, {rootFar * 100f:F1} cm and {rootTurn * 57.3f:F0} degrees at the most");
            foreach (var (bone, list) in moved.Where(m => m.Value.Count(v => v > 0.001f) > 0).OrderByDescending(m => m.Value.Count(v => v > 0.001f)))
                Console.WriteLine($"  {bone}: beyond 1 mm in {list.Count(v => v > 0.001f)}, 5 mm in {list.Count(v => v > 0.005f)}, 20 mm in {list.Count(v => v > 0.02f)}, {list.Max() * 1000f:F0} mm at the most");
        }

        return 0;
    }

    /// <summary> "anims-play missing FOLDER": which of the everyday bones the clips do not name. </summary>
    public static int Missing(string folder)
    {
        using var library = Library(folder);
        var reader = new ClipReader();
        var (all, whole) = (0, 0);
        var missing = new Dictionary<string, int>();
        foreach (var tile in library.Tiles)
            foreach (var part in tile.Anim.Parts)
            {
                var file = ClipFile.Read(reader.Load(library.PathOf(part, part.Shown!)));
                var at = Array.FindIndex(file.Pap.Entries, e => e.Face == 0);
                if (at < 0 || AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body)
                    continue;
                var clip = file.Of(file.Pap.Entries[at]);
                var lacks = BoneMotion.Known.Take(BoneMotion.FirstAdult).Where(n => !n.StartsWith("iv_") && body.IndexOf(n) is >= 0 and var b && Array.IndexOf(clip.Bones, b) < 0).ToArray();
                all++;
                if (lacks.Length == 0)
                    whole++;
                else if (lacks.Length < 60)
                    Console.WriteLine($"  {(tile.Adult ? "-" : tile.Name)} person {tile.Anim.Parts.ToList().IndexOf(part) + 1} c{body.Model:D4} {clip.Format} {clip.Tracks} tracks lacks {string.Join(' ', lacks)}");
                foreach (var lack in lacks)
                    missing[lack] = missing.GetValueOrDefault(lack) + 1;
            }

        Console.WriteLine($"{all} clips, {whole} name every bone; missing: {string.Join(", ", missing.OrderByDescending(m => m.Value).Select(m => $"{m.Key} {m.Value}"))}");
        return 0;
    }

    /// <summary> "anims-play one FOLDER NAME": how far each bone of the packed movement is from the clip at its moments. </summary>
    public static int One(string folder, string name)
    {
        using var library = Library(folder);
        var reader = new ClipReader();
        foreach (var tile in library.Tiles.Where(t => !t.Adult && t.Name.Contains(name)))
            foreach (var part in tile.Anim.Parts)
            {
                var file = ClipFile.Read(reader.Load(library.PathOf(part, part.Shown!)));
                var clip = file.Of(file.Pap.Entries[Array.FindIndex(file.Pap.Entries, e => e.Face == 0)]);
                var body = AnimsClipWord.Dressed(file.Pap.ModelId)!;
                var motion = BoneMotion.Make(clip, ClipTracks.Open(clip, body)!, body, adult: false)!;
                Console.WriteLine($"{tile.Name}: c{body.Model:D4} {clip.Format} {clip.Duration:F2} s off {motion.Off}, {motion.Write().Length} bytes, twice {string.Join(' ', clip.Bones.GroupBy(b => b).Where(g => g.Count() > 1).Select(g => body.Names[g.Key]))}");
                var pose = new ClipPose(clip, ClipTracks.Open(clip, body)!, body, default);
                var turns = new BoneTurn[motion.Count];
                for (var k = 0; k < 3; k++)
                {
                    var time = clip.Duration * k / 3f;
                    pose.Move(time);
                    motion.Sample(time, turns);
                    for (var i = 0; i < motion.Count; i++)
                    {
                        var b = body.IndexOf(motion.Bone(i));
                        var turn = turns[i].Unturned ? Quaternion.Normalize(body.Rest[b].Rotation) : turns[i].Turn;
                        var angle = 114.6f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(turn, Quaternion.Normalize(pose.Local(b).Rotation))), 0f, 1f));
                        var move = Vector3.Distance(turns[i].Move, V(pose.Local(b)) - V(body.Rest[b]));
                        if (angle > 2f || move > 0.004f)
                            Console.WriteLine($"   {time:F1} s {motion.Bone(i)}: {angle:F1} degrees, {move * 1000f:F1} mm; scale {pose.Local(b).Scale}");
                    }
                }
            }

        return 0;
    }

    /// <summary> "anims-play rests": how the bodies of the game differ at rest, bone by bone: the turn against the parent and in the body's space, and how long each leg is for its hips. </summary>
    public static int Rests()
    {
        static (Vector3 At, Quaternion Turn) Model(ClipBody body, int bone)
        {
            var (at, turn) = (Vector3.Zero, Quaternion.Identity);
            for (var b = bone; b >= 0; b = body.Parents[b])
                (at, turn) = (V(body.Rest[b]) + Vector3.Transform(at, body.Rest[b].Rotation), Quaternion.Normalize(body.Rest[b].Rotation * turn));
            return (at, turn);
        }

        static float Angle(Quaternion a, Quaternion b) => 114.6f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a), Quaternion.Normalize(b))), 0f, 1f));
        var one = AnimsBodies.Body(101)!;
        foreach (var model in Bodies.All.Where(m => !Bodies.TakesNoPart(m)))
        {
            var body = AnimsBodies.Body(model)!;
            var far = new List<string>();
            foreach (var name in BoneMotion.Known.Take(BoneMotion.FirstAdult))
            {
                var (a, b) = (one.IndexOf(name), body.IndexOf(name));
                if (a < 0 || b < 0 || name.EndsWith("_r"))
                    continue;
                var (local, whole) = (Angle(one.Rest[a].Rotation, body.Rest[b].Rotation), Angle(Model(one, a).Turn, Model(body, b).Turn));
                if (local > 1.5f)
                    far.Add($"{name} {local:F0}/{whole:F0}");
            }

            float Y(string name) => Model(body, body.IndexOf(name)).At.Y;
            Console.WriteLine($"c{model:D4}: hips {Y("j_kosi"):F3} ({Y("j_kosi") / Model(one, one.IndexOf("j_kosi")).At.Y:F2}), chest {Y("j_sebo_c"):F3}, head {Y("j_kao"):F3}, thigh joint {Y("j_asi_a_l"):F3}, knee {Y("j_asi_b_l"):F3}, ankle {Y("j_asi_d_l"):F3}, toe {Y("j_asi_e_l"):F3}; turned otherwise than c0101 (local/whole degrees): {string.Join(", ", far)}");
        }

        return 0;
    }

    /// <summary> "anims-play builds FOLDER [each=N]": the animations on every pair of the game's own bodies at heights drawn by lot: whether what bears them is where the movement has it, and how
    /// the two meet, with and without being made to measure. </summary>
    public static int Builds(string folder, int each)
    {
        using var library = Library(folder);
        var reader = new ClipReader();
        var random = new Random(3);
        var two = library.Tiles.Where(t => t.People == 2 && !t.OwnSpots).ToList();
        var tiles = two.Where(t => !t.Adult).Concat(two.Where(t => t.Adult).Where((_, i) => i % Math.Max(two.Count / Math.Max(each, 1), 1) == 0)).ToList();
        var races = Bodies.All.Where(m => !Bodies.TakesNoPart(m)).ToArray();
        var parts = new Dictionary<string, (BoneMotion Motion, ClipBody Body)?>();
        (BoneMotion Motion, ClipBody Body)? Open(string path)
        {
            if (parts.TryGetValue(path, out var known))
                return known;
            var file = ClipFile.Read(reader.Load(path));
            var clip = file.Of(file.Pap.Entries[Array.FindIndex(file.Pap.Entries, e => e.Face == 0)]);
            return parts[path] = AnimsClipWord.Dressed(file.Pap.ModelId) is { } body && ClipTracks.Open(clip, body) is { } tracks && BoneMotion.Make(clip, tracks, body) is { } motion ? (motion, body) : null;
        }

        var (floor, bare, high, meets, apart, ms) = (new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>());
        var worst = new List<(double Off, string What)>();
        foreach (var tile in tiles)
        {
            foreach (var a in races)
            {
                var b = races[random.Next(races.Length)];
                var files = library.FilesFor(tile, [a, b]).Files;
                if (files.Any(f => f == null) || Open(files[0]!) is not { } one || Open(files[1]!) is not { } two2)
                    continue;

                var (sizeA, sizeB) = (0.93f + 0.14f * random.NextSingle(), 0.93f + 0.14f * random.NextSingle());
                AnimRole[] roles = [new(one.Motion, one.Body, AnimsClipWord.Dressed(a)!, sizeA), new(two2.Motion, two2.Body, AnimsClipWord.Dressed(b)!, sizeB)];
                var began = System.Diagnostics.Stopwatch.GetTimestamp();
                var cast = FittedMotion.For(roles)!;
                ms.Add(System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                var (theirs, own) = (roles.Select(r => new Figure(r.Motion, r.MadeOn!)).ToArray(), roles.Select((r, i) => new Figure(r.Motion, r.Wearer, cast[i])).ToArray());
                var seconds = roles.Max(r => r.Motion.Duration);
                var (met, unmet, all) = (0f, 0f, 0f);
                var between = 0.5f * (cast[0].Grown * sizeA + cast[1].Grown * sizeB);
                for (var k = 0; k < 12; k++)
                {
                    for (var p = 0; p < 2; p++)
                    {
                        var time = AnimPlay.TimeOf(roles[p].Motion, seconds, seconds * (k + 0.4) / 12);
                        theirs[p].At(time);
                        own[p].At(time, null, true);
                        // What the body stands or lies on, by the lowest places it has.
                        float Lowest(Figure of) => Enumerable.Range(0, Figure.Points).Min(of.Under);
                        var off = Lowest(own[p]) - cast[p].Aside.Y - Lowest(theirs[p]) * cast[p].Grown;
                        floor.Add(Math.Abs(off) * 100);
                        own[p].At(time);
                        bare.Add(Math.Abs(Lowest(own[p]) - Lowest(theirs[p]) * cast[p].Grown) * 100);
                        own[p].At(time, null, true);
                        if (Math.Abs(off) > 0.03f)
                            worst.Add((Math.Abs(off) * 100, $"{(tile.Adult ? "-" : tile.Name)} c{roles[p].MadeOn!.Model:D4} on c{roles[p].Wearer.Model:D4}: {off * 100f:F1} cm"));
                    }

                    for (var i = 0; i < Figure.Points; i++)
                        for (var j = 0; j < Figure.Points; j++)
                        {
                            var way = theirs[0].Place(i) - theirs[1].Place(j);
                            var gap = way.Length() - theirs[0].Thick(i) - theirs[1].Thick(j);
                            if (gap > 0.05f)
                                continue;
                            var share = MathF.Exp(-MathF.Max(gap, 0f) / 0.03f);
                            met += share * Vector3.Distance(own[0].Place(i) * sizeA - own[1].Place(j) * sizeB, way * between);
                            unmet += share * Vector3.Distance((own[0].Place(i) - cast[0].Aside) * sizeA - (own[1].Place(j) - cast[1].Aside) * sizeB, way * between);
                            all += share;
                        }
                }

                high.Add(Math.Max(Math.Abs(cast[0].Highest), Math.Abs(cast[1].Highest)) * 100);
                if (all > 0f)
                {
                    meets.Add(met / all * 100);
                    apart.Add(unmet / all * 100);
                }
            }
        }

        string Say(List<double> of) => $"{AnimsClipWord.Mid(of):F1} in the middle, {AnimsClipWord.At(of, 0.9):F1} at 90 in 100, {AnimsClipWord.At(of, 0.99):F1} at 99, {of.DefaultIfEmpty().Max():F1} most";
        Console.WriteLine($"{tiles.Count} animations ({tiles.Count(t => !t.Adult)} everyday), {ms.Count} pairs of bodies");
        Console.WriteLine($"what bears a body off its height, in cm: {Say(floor)}; by the hips alone {Say(bare)}; hips set higher or lower by {Say(high)}");
        Console.WriteLine($"places that touch off each other, in cm: {Say(meets)}; without setting anybody aside {Say(apart)}");
        Console.WriteLine($"made to measure in {Say(ms)} ms");
        foreach (var (_, what) in worst.OrderByDescending(w => w.Off).DistinctBy(w => w.What.Split(':')[0]).Take(12))
            Console.WriteLine($"  {what}");
        return 0;
    }

    /// <summary> "anims-play out FOLDER [N]": where so many of the animations for two in the mods stand still outside (<see cref="OutMoment"/>), opened as the plugin would on two usual bodies: how many have
    /// such a moment, when it is, and how far apart the hips are there against where they are nearest. Names none of them. </summary>
    public static int Outs(string folder, int each)
    {
        using var library = Library(folder);
        AnimBody[] bodies = [new(AnimsClipWord.Dressed(801)!, 0.96f, true), new(AnimsClipWord.Dressed(1401)!, 1.04f, true)];
        var two = library.Tiles.Where(t => t.People == 2 && t.Adult).ToList();
        var tiles = two.Where((_, i) => i % Math.Max(two.Count / Math.Max(each, 1), 1) == 0).ToList();
        var (when, out_, strokes, lengths, ms) = (new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>());
        var (opened, far, atHead, atStart, hardly) = (0, 0, 0, 0, 0);
        foreach (var tile in tiles)
        {
            if (AnimCast.Open(library, tile, bodies, [0, 1], AnimsClipWord.Dressed, out _) is not { } cast)
                continue;

            opened++;
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            var at = OutMoment.Of(cast, bodies);
            ms.Add(System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);

            // The hips of the two over its first twelve seconds, as that looks at them.
            var longest = MathF.Max(cast[0].Motion.Duration, cast[1].Motion.Duration);
            var (one, other) = (new Figure(cast[0].Motion, bodies[0].Bones, cast[0]), new Figure(cast[1].Motion, bodies[1].Bones, cast[1]));
            var apart = new float[Math.Clamp((int)(MathF.Min(longest, 12f) * 30f), 1, 360)];
            for (var s = 0; s < apart.Length; s++)
            {
                one.At(AnimPlay.TimeOf(cast[0].Motion, longest, s / 30f), null, true);
                other.At(AnimPlay.TimeOf(cast[1].Motion, longest, s / 30f), null, true);
                apart[s] = Vector3.Distance(one.Place(Figure.FirstOfTrunk) * bodies[0].Size, other.Place(Figure.FirstOfTrunk) * bodies[1].Size);
            }

            var (least, most) = (apart.Min(), apart.Max());
            if (at is not { } moment)
            {
                (far, atHead) = least > 0.42f ? (far + 1, atHead) : (far, atHead + 1);
                continue;
            }

            var there = apart[Math.Clamp((int)Math.Round(moment * 30.0), 0, apart.Length - 1)];
            when.Add(moment);
            out_.Add((there - least) * 100.0);
            strokes.Add((most - least) * 100.0);
            lengths.Add(longest);
            atStart += moment == 0.0 ? 1 : 0;
            hardly += most - least < 0.012f ? 1 : 0;
        }

        string Say(List<double> of) => of.Count == 0 ? "none" : $"{AnimsClipWord.At(of, 0.1):F1} at 10 in 100, {AnimsClipWord.Mid(of):F1} in the middle, {AnimsClipWord.At(of, 0.9):F1} at 90, {of.Max():F1} most";
        Console.WriteLine($"{tiles.Count} of {two.Count} animations for two looked at, {opened} opened");
        Console.WriteLine($"stand still outside: {when.Count}; never: {far} whose hips are never near each other, {atHead} with the hips of one at the other's head");
        Console.WriteLine($"the moment, in seconds: {Say(when)}; at the very beginning {atStart}, of which {hardly} hardly move at all; they are {Say(lengths)} s long");
        Console.WriteLine($"the hips there, in cm further apart than where they are nearest: {Say(out_)}; of all they go in the first twelve seconds: {Say(strokes)}");
        Console.WriteLine($"found in {Say(ms)} ms");
        return 0;
    }

    /// <summary> "anims-play open FOLDER": every fifth animation for two and all everyday ones opened as the plugin would, both ways round: how many can be played, and how long that takes a worker. </summary>
    public static int Open(string folder)
    {
        using var library = Library(folder);
        AnimBody[] bodies = [new(AnimsClipWord.Dressed(801)!, 0.96f, true), new(AnimsClipWord.Dressed(1401)!, 1.04f, true)];
        var (ms, why, both, one) = (new List<double>(), new SortedDictionary<string, int>(), 0, 0);
        var tiles = library.Tiles.Where((t, i) => t.People == 2 && (!t.Adult || i % 5 == 0)).ToList();
        foreach (var tile in tiles)
        {
            var came = 0;
            foreach (var parts in new[] { new[] { 0, 1 }, [1, 0] })
            {
                var began = System.Diagnostics.Stopwatch.GetTimestamp();
                var cast = AnimCast.Open(library, tile, bodies, parts, AnimsClipWord.Dressed, out var said);
                ms.Add(System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                came += cast != null ? 1 : 0;
                if (cast == null)
                    why[said.Contains(':') ? said[(said.IndexOf(':') + 1)..] : said.Contains(".pap") ? said[(said.IndexOf(".pap") + 4)..] : said] = why.GetValueOrDefault(said) + 1;
            }

            both += came == 2 ? 1 : 0;
            one += came == 1 ? 1 : 0;
        }

        Console.WriteLine($"{tiles.Count} animations for two: {both} play both ways round, {one} one way; opened in {AnimsClipWord.Mid(ms):F0} ms in the middle, {AnimsClipWord.High(ms):F0} at 95 in 100, {ms.Max():F0} most");
        foreach (var (what, n) in why)
            Console.WriteLine($"  {n} {what}");
        return 0;
    }
}
