using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> Two people of a saved scene on one spot, in what they stood in when it was saved, with an animation of the mods played on them. </summary>
    private sealed class PlayedStage : IDisposable
    {
        public readonly SavedScene Scene;
        public readonly World World = new() { HandsEnabled = true, Reactions = true };
        public readonly SavedBody[] Bodies;
        public readonly FakeCharacter[] Fakes;
        public readonly AnimPlay Play = new();
        public readonly Xform[] Roots;

        /// <summary> Every bone as the engine found it this frame: laid, or the game's own. And as the game had it, and whether each was laid. </summary>
        public readonly Xform[][] Found, Game;
        public readonly bool[] Laid;
        public float Speed = 1f;

        /// <summary> The moment of the animation it stands still at, as one that waits outside does; null while it goes. </summary>
        public double? HoldAt;

        /// <summary> The animation waits outside, as far as the engine is told. </summary>
        public bool Waits;
        public double LayMs;
        public int Lays;
        public long Bytes;
        public Action? AfterLay = null;

        /// <summary> How far all of each body was moved as it was laid this frame, in the world: nothing unless <see cref="WholeSlide"/>. </summary>
        public readonly Vector3[] Slid = new Vector3[2];

        /// <summary> A pull-out moves all of one body, as before the hips drew back for it. </summary>
        public bool WholeSlide;

        /// <summary> A pull-out has nobody draw at all: all else as ever, the clock and what is kept out alike, to tell what the draw itself does from all else the engine does. </summary>
        public bool NoDraw;

        /// <summary> The last thrust toward a climax, as the plugin has it: which comes how near. </summary>
        public LastThrust? Thrust;
        public Entwine.Companions.StrokeCue Cue;
        public float Deep = float.NaN, Plugged = float.NaN;
        public bool ByPose;
        private int otherFor;
        public Vector3 Inward;
        public bool FirstGives;

        /// <summary> The steps the legs of whoever carries the other go by, and whose they are; and what the game has somebody do instead of what was saved. </summary>
        public Strides? Steps;
        public int Walker;
        public Func<int, Xform[], float, Xform[]>? GameOf;

        private readonly int[] who;
        private readonly float length;
        private float clock;

        /// <summary> <paramref name="given"/>: whose every bone is taken from another stage instead of the saved animation, as if the game played it. </summary>
        public PlayedStage(SavedScene scene, int[] who, BodySurface?[]? skins, bool plays, float[]? sizes = null)
        {
            (Scene, this.who) = (scene, who);
            Bodies = who.Select(w => scene.Bodies[w]).ToArray();
            Fakes = Bodies.Select(FakeOf).ToArray();
            Found = new Xform[who.Length][];
            Game = new Xform[who.Length][];
            Laid = new bool[who.Length];
            World.Engine.AllowAdult = (bool?)scene.Engine?["adult"] ?? true;
            World.Engine.AllowActs = true;
            World.Engine.MouthFaces = (bool?)scene.Engine?["mouthFaces"] ?? true;
            World.Engine.SkinLive = true;
            Roots = new Xform[who.Length];
            for (var b = 0; b < who.Length; b++)
            {
                var member = World.Add(Fakes[b], $"Body{b + 1}", System.Text.Json.JsonSerializer.Deserialize<CharacterSetup>(System.Text.Json.JsonSerializer.Serialize(Bodies[b].Setup, Fields), Fields)!);
                (member.IsLocal, member.Kin, member.NoAdult) = (Bodies[b].Local, Bodies[b].Local ? Kin.Other : Kin.Pair, Bodies[b].NoAdult);
                member.Surface = skins?[b];
                var size = scene.Frames.First(f => f.Present[who[b]]).Root[who[b]].Scale;
                Roots[b] = new Xform(new Vector3(3f, 0.2f, -2f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.7f), sizes != null ? new Vector3(sizes[b]) : size);
            }

            length = scene.Frames.Skip(1).Sum(f => Math.Clamp(f.Dt, 1f / 240f, 0.1f));
            World.BeforeStep = () =>
            {
                if (plays)
                {
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    var began = Stopwatch.GetTimestamp();
                    // As the layer reads it (AnimLayer.SeeDepth): which way in is only while the last thrust is not on, and read another way only once it has stayed that.
                    var (way, gives, posed) = (Inward, FirstGives, false);
                    Deep = Thrust != null ? LastThrust.DepthOf(World.Members[0], World.Members[1], ref way, ref gives, out posed) : float.NaN;
                    if (Thrust != null && float.IsFinite(Deep))
                    {
                        if (!Thrust.On)
                            (Inward, FirstGives) = (way, gives);
                        if (posed == ByPose)
                        {
                            otherFor = 0;
                        }
                        else if (++otherFor < 3)
                        {
                            Deep = float.NaN;
                        }
                        else
                        {
                            (ByPose, otherFor) = (posed, 0);
                            if (!Thrust.On)
                                Thrust.Reset();
                        }
                    }

                    // How deep the plug itself is, whatever the last thrust goes by.
                    Plugged = float.NaN;
                    if (Thrust != null)
                    {
                        foreach (var plug in World.Members.Take(2).SelectMany(m => m.Plugs))
                        {
                            if (!plug.IsTongue && plug.Solved && plug.Weight >= 0.4f && plug.Target != null && float.IsFinite(plug.Depth) && !(plug.Depth <= Plugged))
                                Plugged = plug.Depth;
                        }
                    }

                    if (Thrust?.Step(Play.Clock, Deep, Cue, Speed, dt, Play.Round) is { } moment)
                    {
                        if (Thrust.WayInBegins)
                            Play.HearAgain();
                        if (Thrust.Lands)
                            World.Members[FirstGives ? 0 : 1].ThrustLanded = true;
                        Play.Go(moment, dt);
                    }
                    else if (HoldAt is { } held)
                    {
                        Play.Go(held, dt);
                    }
                    else
                    {
                        Play.Step(dt, Speed);
                    }

                    Steps?.See(World.Editors[Walker], dt);
                    for (var b = 0; b < who.Length; b++)
                    {
                        // As the layer does it (AnimLayer): nobody is moved for a pull-out, the engine has one of the two draw the hips back. "WholeSlide" moves all of one
                        // body instead, as it was before, for the measure of that.
                        var isGiver = (b == 0) == FirstGives;
                        var slide = Slid[b] = Thrust != null && WholeSlide ? Thrust.Slide(Inward, isGiver, moved: b == 1) : default;
                        Play.Tell(b, World.Members[b], Laid[b] = Play.Lay(b, World.Editors[b], default, slide, Steps), Waits, Thrust is { Clears: > 0f } && !WholeSlide);
                        World.Members[b].Strides = Play.WalksOn(b);
                        World.Members[b].NotDrawn();
                        if (Laid[b] && Thrust != null && !WholeSlide && !NoDraw && who.Length == 2)
                            (World.Members[b].DrawnWay, World.Members[b].DrawnGives, World.Members[b].DrawnWith) = (Thrust.Draw(Inward, isGiver), isGiver, World.Members[1 - b]);
                    }
                    LayMs += Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                    Bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    Lays += Laid.Count(l => l);
                }

                AfterLay?.Invoke();
                for (var b = 0; b < who.Length; b++)
                    Found[b] = NowOf(Fakes[b], Bodies[b]);
            };
        }

        private static readonly System.Text.Json.JsonSerializerOptions Fields = new() { IncludeFields = true };
        private float dt;

        /// <summary> The game's own pose of somebody at this moment, there and back again through the saved frames. </summary>
        private Xform[] GameAt(int b)
        {
            var t = clock % (2f * length);
            t = t > length ? 2f * length - t : t;
            var k = 0;
            for (; k + 2 < Scene.Frames.Count && t > Math.Clamp(Scene.Frames[k + 1].Dt, 1f / 240f, 0.1f); k++)
                t -= Math.Clamp(Scene.Frames[k + 1].Dt, 1f / 240f, 0.1f);
            var (from, to) = (Scene.Frames[k].Before[who[b]], Scene.Frames[k + 1].Before[who[b]]);
            from ??= to ?? Scene.Frames.First(f => f.Present[who[b]]).Before[who[b]];
            to ??= from;
            var share = Math.Clamp(t / Math.Clamp(Scene.Frames[k + 1].Dt, 1f / 240f, 0.1f), 0f, 1f);
            var mixed = new Xform[from.Length];
            for (var i = 0; i < mixed.Length; i++)
                mixed[i] = Mix(from[i], to[i], share);
            return mixed;
        }

        /// <summary> A frame. <paramref name="like"/>: every bone as the engine found it in that one, as if the game played it. </summary>
        public void Step(float dt, PlayedStage? like = null)
        {
            (this.dt, clock) = (dt, clock + dt);
            for (var b = 0; b < who.Length; b++)
            {
                Game[b] = like != null ? like.Found[b] : GameOf?.Invoke(b, GameAt(b), clock) ?? GameAt(b);
                if (like != null)
                    (World.Members[b].Laid, World.Members[b].Animated, World.Members[b].Everyday) = (like.World.Members[b].Laid, like.World.Members[b].Animated, like.World.Members[b].Everyday);
                Pose(Fakes[b], Bodies[b], Roots[b], Game[b]);
            }

            World.Frame(dt);
        }

        /// <summary> The bones of somebody as the plugin reads them off the body. </summary>
        public ClipBody BonesOf(int b)
        {
            Step(1f / 60f);
            ClipBody? bones = null;
            AfterLay = () => bones ??= AnimPose.BonesOf(World.Editors[b], Bodies[b].Kind);
            Step(1f / 60f);
            AfterLay = null;
            return bones!;
        }

        public void Dispose()
        {
            foreach (var fake in Fakes)
                fake.Dispose();
        }
    }

    /// <summary> One part of an animation as its file has it. </summary>
    private sealed record PlayedPart(BoneMotion Motion, ClipPose Clip, ClipBody Body, float Seconds);

    private static PlayedPart? OpenPart(ClipReader reader, string path, bool adult)
    {
        var file = ClipFile.Read(reader.Load(path).ToArray());
        var entry = file.Pap.Entries.First(e => e.Face == 0);
        var clip = file.Of(entry);
        return AnimsClipWord.Dressed(file.Pap.ModelId) is { } body && ClipTracks.Open(clip, body) is { } tracks && BoneMotion.Make(clip, tracks, body, adult: adult) is { } motion
            ? new PlayedPart(BoneMotion.Read(motion.Write()), new ClipPose(clip, ClipTracks.Open(clip, body)!, body, default), body, clip.Duration) : null;
    }

    private static readonly string[] SeenJoints = ["j_kosi", "j_sebo_c", "j_kao", "j_ude_a_l", "j_ude_a_r", "j_ude_b_l", "j_ude_b_r", "j_te_l", "j_te_r", "j_asi_b_l", "j_asi_b_r", "j_asi_d_l", "j_asi_d_r", "j_asi_e_l", "j_asi_e_r"];

    /// <summary> "anims-play saved FOLDER [scenes=N] [rates=30,60,144] [each=N] [adult]": the everyday animations of the mods on the bodies of the saved scenes, with the owner's own setups on top. </summary>
    internal static int AnimsSaved(string folder, string[] args)
    {
        string Arg(string name, string otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..] ?? otherwise;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        if (!Directory.Exists(root) || !Directory.Exists(AnimsFind.Mods))
            return 1;

        using var library = AnimsPlay.Library(folder);
        var adult = args.Contains("adult");
        var tiles = library.Tiles.Where(t => t.People == 2 && (adult || !t.Adult)).ToList();
        if (adult)
            tiles = [.. tiles.Where((_, i) => i % Math.Max(tiles.Count / int.Parse(Arg("each", "20")), 1) == 0)];
        var rates = Arg("rates", "30,60,144").Split(',').Select(int.Parse).ToArray();
        var scenes = Directory.GetDirectories(root).Order().TakeLast(1).Concat(Directory.GetDirectories(root).Order().Skip(3).Take(3)).Take(int.Parse(Arg("scenes", "2"))).ToArray();
        var reader = new ClipReader();
        var clockAll = Stopwatch.StartNew();
        foreach (var path in scenes)
        {
            var scene = ReadScene(path);
            var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
            var others = Enumerable.Range(0, scene.Bodies.Count).Where(i => i != me).ToArray();
            foreach (var other in others.Take(int.Parse(Arg("others", "1"))))
            {
                int[] who = [me, other];
                var skins = new BodySurface?[2];
                using (var first = new PlayedStage(scene, who, null, false))
                {
                    first.Step(1f / 60f);
                    for (var b = 0; b < 2; b++)
                        skins[b] = SkinAsInGame(scene, first.Bodies[b], first.World.Members[b]);
                }

                Console.WriteLine(FormattableString.Invariant($"== {Path.GetFileName(path)}: c{scene.Bodies[me].Kind:D4} and c{scene.Bodies[other].Kind:D4}"));
                foreach (var tile in tiles)
                {
                    var (_, files) = library.FilesFor(tile, [scene.Bodies[me].Kind, scene.Bodies[other].Kind]);
                    if (files.Any(f => f == null))
                    {
                        Console.WriteLine($"  {Shown(tile)}: no file for one of them");
                        continue;
                    }

                    var parts = files.Select(f => OpenPart(reader, f!, tile.Adult)).ToArray();
                    if (parts.Any(p => p == null))
                    {
                        Console.WriteLine($"  {Shown(tile)}: cannot be packed");
                        continue;
                    }

                    foreach (var rate in rates)
                        Console.WriteLine(PlayOne(scene, who, skins, tile, parts!, rate, library));
                }
            }
        }

        Console.WriteLine($"{clockAll.Elapsed.TotalSeconds:F0} s");
        return 0;
    }

    private static IReadOnlyList<PreviewClip> PreviewOf(AnimLibrary library, AnimTile tile)
    {
        IReadOnlyList<PreviewClip>? made;
        while ((made = library.Preview(tile)) == null)
            System.Threading.Thread.Sleep(5);
        return made;
    }

    /// <summary> "anims-play wild FOLDER [seconds=N] [seed=N]": on the bodies of every saved scene animations begin, change, change parts and stop at any moment, at any pace and frame rate, with the
    /// partner drawn elsewhere for a while: the engine must do as it does with the game's own pose all along, and in the end nothing may be left. </summary>
    internal static int AnimsWild(string folder, string[] args)
    {
        int Arg(string name, int otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal)) is { } one ? int.Parse(one[(name.Length + 1)..]) : otherwise;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        if (!Directory.Exists(root) || !Directory.Exists(AnimsFind.Mods))
            return 1;

        using var library = AnimsPlay.Library(folder);
        var random = new Random(Arg("seed", 1));
        var tiles = library.Tiles.Where(t => t.People == 2).OrderBy(_ => random.Next()).ToList();
        var reader = new ClipReader();
        var (alike, frames, bad, left, changes, most) = (0f, 0, 0, 0, 0, 0f);
        var (ms, lays) = (0d, 0);
        var (said, hurry, did) = (string.Empty, string.Empty, string.Empty);
        foreach (var path in Directory.GetDirectories(root).Order())
        {
            var scene = ReadScene(path);
            var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
            var others = Enumerable.Range(0, scene.Bodies.Count).Where(i => i != me && !scene.Bodies[i].NoAdult).ToArray();
            if (others.Length == 0)
                continue;

            int[] who = [me, others[random.Next(others.Length)]];
            using var laid = new PlayedStage(scene, who, null, true);
            using var plain = new PlayedStage(scene, who, null, false);
            var wearers = new[] { laid.BonesOf(0), laid.BonesOf(1) };
            plain.BonesOf(0);
            plain.BonesOf(1);
            var (casts, swapped) = (new List<FittedMotion[]>(), new List<FittedMotion[]>());
            foreach (var tile in tiles.Skip(random.Next(tiles.Count - 20)))
            {
                var races = who.Select(w => (int)scene.Bodies[w].Kind).ToArray();
                var (one, two) = (library.FilesFor(tile, races).Files, library.FilesFor(tile, [races[1], races[0]]).Files);
                if (casts.Count >= 4)
                    break;
                if (one.Concat(two).Any(f => f == null) || one.Concat(two).Select(f => OpenPart(reader, f!, tile.Adult)).ToArray() is not [{ } a, { } b, { } c, { } d])
                    continue;
                casts.Add(FittedMotion.For([new(a.Motion, a.Body, wearers[0], laid.Roots[0].Scale.Y), new(b.Motion, b.Body, wearers[1], laid.Roots[1].Scale.Y)])!);
                // The other way round: the first body has the second part.
                var turned = FittedMotion.For([new(c.Motion, c.Body, wearers[1], laid.Roots[1].Scale.Y), new(d.Motion, d.Body, wearers[0], laid.Roots[0].Scale.Y)], still: 1)!;
                swapped.Add([turned[1], turned[0]]);
            }

            var away = false;
            void Away(PlayedStage stage)
            {
                if (away)
                    stage.World.Editors[1].DrawAt(stage.Roots[1].Pos + new Vector3(0.4f, 0.05f, 0.3f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 2f));
            }

            var last = new Xform[2][];
            var now = 0;
            for (var clock = 0f; clock < Arg("seconds", 8);)
            {
                var dt = random.Next(4) switch { 0 => 1f / 30f, 1 => 1f / 144f, _ => 0.004f + 0.03f * random.NextSingle() };
                clock += dt;
                if (random.NextSingle() < dt * 2.5f)
                {
                    changes++;
                    var what = random.Next(5);
                    did = $"last change {what} at frame {frames}";
                    switch (what)
                    {
                        case 0: laid.Play.Stop(); break;
                        case 1: laid.Play.Swap(swapped[now]); break;
                        case 2: laid.Speed = 2f * random.NextSingle(); break;
                        case 3: away = !away; break;
                        default: laid.Play.Start(casts[now = random.Next(casts.Count)]); break;
                    }
                }

                // Drawn elsewhere after it was laid, as Line up does, in both; the found pose is kept before that.
                laid.AfterLay = () => Away(laid);
                plain.AfterLay = () => Away(plain);
                laid.World.AfterStep = () => laid.World.Editors[1].BakeDrawnAt();
                plain.World.AfterStep = () => plain.World.Editors[1].BakeDrawnAt();
                laid.Step(dt);
                plain.Step(dt, laid);
                frames++;
                for (var b = 0; b < 2; b++)
                {
                    var (one, two) = (NowOf(laid.Fakes[b], laid.Bodies[b]), NowOf(plain.Fakes[b], plain.Bodies[b]));
                    for (var i = 0; i < one.Length; i++)
                    {
                        bad += one[i].IsFinite ? 0 : 1;
                        var d = Vector3.Distance(one[i].Pos, two[i].Pos) + (one[i].Rot - two[i].Rot).Length() + Vector3.Distance(one[i].Scale, two[i].Scale);
                        if (d > alike)
                            (alike, said) = (d, $" {laid.Bodies[b].At.FirstOrDefault(a => a.Value == i).Key} in {Path.GetFileName(path)}");
                    }

                    if (last[b] != null && Vector3.Distance(laid.Found[b][laid.Bodies[b].At["j_kosi"]].Pos, last[b][laid.Bodies[b].At["j_kosi"]].Pos) / dt is var quick && quick > most)
                        (most, hurry) = (quick, $" ({Path.GetFileName(path)}, frame {frames}, dt {dt:F4}, laid {laid.Laid[b]}, come {laid.Play.Come(b):F2}, {did})");
                    last[b] = laid.Found[b];
                }
            }

            laid.Play.Stop();
            for (var k = 0; k < 60; k++)
                laid.Step(1f / 60f);
            for (var b = 0; b < 2; b++)
                left += laid.Found[b].Where((x, i) => !x.Equals(laid.Game[b][i])).Count();
            (ms, lays) = (ms + laid.LayMs, lays + laid.Lays);
        }

        Console.WriteLine(FormattableString.Invariant($"{frames} frames, {changes} changes: against the game's own {alike:E1}{said}; {bad} bad numbers, {left} bones left changed at the end; the hips go {most:F1} m/s at the most{(most > 10f ? hurry : "")}; {ms / Math.Max(lays, 1) * 1000:F0} us a body"));
        return 0;
    }

    private static readonly string[] Drawn1 =
        ["j_kosi", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao", "j_kao", "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_naka_b_l", "j_ude_a_r", "j_ude_b_r", "j_te_r", "j_naka_b_r",
            "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_e_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r", "j_asi_e_r"];

    /// <summary> "anims-play look FOLDER PICTURE [scene]": the everyday animations as figures of bones, a row each: the clip as it was made, laid on two real bodies, as the engine leaves them, and
    /// three moments of the way there from what they stood in. </summary>
    internal static int AnimsLook(string folder, string picture, int nth)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        if (!Directory.Exists(root) || !Directory.Exists(AnimsFind.Mods))
            return 1;

        using var library = AnimsPlay.Library(folder);
        var scene = ReadScene(Directory.GetDirectories(root).Order().ElementAt(nth));
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] who = [me, me == 0 ? 1 : 0];
        var tiles = library.Tiles.Where(t => t is { People: 2, Adult: false }).ToList();
        const int size = 230, columns = 6;
        var (width, height) = (size * columns, size * tiles.Count);
        var rgb = new byte[width * height * 3];
        for (var i = 0; i < rgb.Length; i += 3)
            (rgb[i], rgb[i + 1], rgb[i + 2]) = (24, 26, 32);
        for (var row = 0; row < tiles.Count; row++)
        {
            using var stage = new PlayedStage(scene, who, null, true);
            AnimBody[] bodies = [new(stage.BonesOf(0), stage.Roots[0].Scale.Y, true), new(stage.BonesOf(1), stage.Roots[1].Scale.Y, true)];
            if (AnimCast.Open(library, tiles[row], bodies, [0, 1], AnimsClipWord.Dressed, out var why) is not { } cast)
            {
                Console.WriteLine($"{tiles[row].Name}: {why}");
                continue;
            }

            Vector3[] Of(int b, Func<string, Xform> bone)
            {
                var joints = Drawn1.Select(name => bone(name).Pos * stage.Roots[b].Scale.Y).ToArray();
                var head = bone("j_kao");
                var neck = bone("j_kubi");
                joints[(int)FigureJoint.Crown] = joints[(int)FigureJoint.Head] + Vector3.Normalize(head.Pos - neck.Pos) * 0.17f * stage.Roots[b].Scale.Y;
                return joints;
            }

            Vector3[][] Found() => [Of(0, n => stage.Found[0][stage.Bodies[0].At[n]]), Of(1, n => stage.Found[1][stage.Bodies[1].At[n]])];
            var panels = new List<Vector3[][]>();
            var previews = PreviewOf(library, tiles[row]);
            var view = new PairView(previews, tiles[row].OwnSpots);
            var made = new[] { new Vector3[PreviewClip.Joints], new Vector3[PreviewClip.Joints] };
            view.At(0, 1f, made[0]);
            view.At(1, 1f, made[1]);
            panels.Add(made);
            for (var k = 0; k < 20; k++)
                stage.Step(1f / 60f);
            stage.Play.Start(cast);
            var way = new List<Vector3[][]>();
            for (var k = 1; k <= 60; k++)
            {
                stage.Step(1f / 60f);
                if (k is 7 or 13 or 19)
                    way.Add(Found());
            }

            panels.Add(Found());
            panels.Add([Of(0, n => stage.Fakes[0].Now(n, 0)), Of(1, n => stage.Fakes[1].Now(n, 0))]);
            panels.AddRange(way);
            var all = panels.Skip(1).SelectMany(p => p).SelectMany(p => p).ToArray();
            var (low, high) = (all.Aggregate(Vector3.Min), all.Aggregate(Vector3.Max));
            for (var c = 0; c < panels.Count; c++)
                AnimsClipLook.Panel(rgb, width, c * size, row * size, size, panels[c], (low + high) * 0.5f, MathF.Max((high - low).Length() * 0.95f, 1.2f), view.Round);
            Console.WriteLine($"row {row + 1}: {tiles[row].Name}");
        }

        File.WriteAllBytes(picture, HandPicture.Png(width, height, rgb));
        return 0;
    }

    private static string Shown(AnimTile tile) => tile.Adult ? $"no. {(uint)tile.Id.GetHashCode() % 10000}" : tile.Name;

    private static string PlayOne(SavedScene scene, int[] who, BodySurface?[] skins, AnimTile tile, PlayedPart[] parts, int rate, AnimLibrary library)
    {
        using var laid = new PlayedStage(scene, who, skins, true);
        using var plain = new PlayedStage(scene, who, skins, false);
        var wearers = new[] { laid.BonesOf(0), laid.BonesOf(1) };
        plain.BonesOf(0);
        plain.BonesOf(1);
        var roles = parts.Select((p, b) => new AnimRole(p.Motion, p.Body, wearers[b], laid.Roots[b].Scale.Y)).ToArray();
        var began = Stopwatch.GetTimestamp();
        var opposite = tile.OwnSpots ? new PairView(PreviewOf(library, tile), true).Opposite : null;
        var cast = FittedMotion.For(roles, opposite)!;
        var fitMs = Stopwatch.GetElapsedTime(began).TotalMilliseconds;

        var dt = 1f / rate;
        var seconds = Math.Clamp(parts.Max(p => p.Seconds), 2f, 20f);
        var (off, clipOff, floor, step, steady, blends, alike, wrong) = (new List<float>(), new List<float>(), new List<float>(), 0f, 0f, 0f, 0f, 0);
        var said = string.Empty;
        var last = new Xform[2][];
        var (fastest, stepAt) = (string.Empty, string.Empty);
        var dips = 0f;
        var lows = new[] { 0f, 0f };
        var frames = 0;
        void Frame(bool still)
        {
            laid.Step(dt);
            plain.Step(dt, laid);
            frames++;
            for (var b = 0; b < 2; b++)
            {
                var (one, two) = (NowOf(laid.Fakes[b], laid.Bodies[b]), NowOf(plain.Fakes[b], plain.Bodies[b]));
                for (var i = 0; i < one.Length; i++)
                {
                    if (!one[i].IsFinite)
                        wrong++;
                    var d = Vector3.Distance(one[i].Pos, two[i].Pos) + MathF.Sqrt(MathF.Max(0f, (one[i].Rot - two[i].Rot).LengthSquared())) + Vector3.Distance(one[i].Scale, two[i].Scale);
                    if (d > alike)
                        (alike, said) = (d, $"{laid.Bodies[b].At.FirstOrDefault(a => a.Value == i).Key} at {frames}");
                }

                if (last[b] != null)
                {
                    var (most, which) = (0f, string.Empty);
                    foreach (var name in still ? Enumerable.Range(0, parts[b].Motion.Count).Select(parts[b].Motion.Bone) : BoneMotion.Known.Where((_, i) => i < BoneMotion.FirstAdult || i >= BoneMotion.FirstHanging))
                    {
                        if (!laid.Bodies[b].At.TryGetValue(name, out var i) || Vector3.Distance(laid.Found[b][i].Pos, last[b][i].Pos) is var went && went <= most)
                            continue;
                        (most, which) = (went, name);
                    }

                    if (still && laid.Play.Come(b) >= 1f)
                    {
                        steady = MathF.Max(steady, most);
                    }
                    else if (most > blends) (blends, fastest) = (most, $" {which} of {b + 1} at {frames}");
                }

                // On the way there and back no foot goes deeper than where it comes from and where it goes.
                float Low(Xform[] of) => MathF.Min(of[laid.Bodies[b].At["j_asi_e_l"]].Pos.Y, of[laid.Bodies[b].At["j_asi_e_r"]].Pos.Y);
                if (!still)
                    dips = MathF.Min(dips, Low(laid.Found[b]) - lows[b]);
                lows[b] = still ? MathF.Min(lows[b], Low(laid.Found[b])) : lows[b];
                last[b] = laid.Found[b];
            }
        }

        for (var k = 0; k < rate / 2; k++)
            Frame(false);
        laid.Play.Start(cast);
        for (var b = 0; b < 2; b++)
        {
            // Where its feet are when it begins, before it is there.
            var into = GamePose(parts[b], cast[b], wearers[b], laid.Game[b], laid.Bodies[b], 0f);
            lows[b] = MathF.Min(0f, MathF.Min(into[laid.Bodies[b].At["j_asi_e_l"]].Y, into[laid.Bodies[b].At["j_asi_e_r"]].Y));
        }

        var (clipSteps, worst, worstAt) = (0f, 0f, string.Empty);
        var clipLast = new Vector3[2][];
        var foundLast = new Xform[2][];
        var beyond = 0f;
        for (var k = 0; k * dt < seconds + 0.5f; k++)
        {
            var settled = k * dt > AnimPose.BlendSeconds + 0.05f;
            Frame(settled);
            if (!settled)
                continue;
            for (var b = 0; b < 2; b++)
            {
                var time = AnimPlay.TimeOf(parts[b].Motion, laid.Play.Seconds, laid.Play.Clock);
                var want = GamePose(parts[b], cast[b], wearers[b], laid.Game[b], laid.Bodies[b], time);
                // On the way back to the beginning of one that does not go round there is nothing to hold it against.
                if (laid.Play.Come(b) < 1f)
                {
                    clipLast[b] = null!;
                    continue;
                }

                foreach (var joint in SeenJoints)
                {
                    var i = laid.Bodies[b].At[joint];
                    off.Add(Vector3.Distance(want[i], laid.Found[b][i].Pos) * 1000f);
                    if (off[^1] > MathF.Max(worst, 50f) && Environment.GetEnvironmentVariable("ANIMS_WHY") == "1")
                    {
                        foreach (var name in new[] { "n_hara", "j_kosi", "j_asi_a_r", "j_asi_b_r", "j_asi_c_r", "j_asi_d_r", "j_asi_e_r" })
                        {
                            var (n, w) = (laid.Bodies[b].At[name], parts[b].Body.IndexOf(name));
                            Console.WriteLine($"    {name} off {Vector3.Distance(want[n], laid.Found[b][n].Pos) * 1000f:F1}; clip {parts[b].Clip.Local(w).Translation} rest {parts[b].Body.Rest[w].Translation} wearer {wearers[b].Rest[wearers[b].IndexOf(name)].Translation}");
                        }
                    }

                    if (off[^1] > MathF.Max(worst, 5f))
                        (worst, worstAt) = (off[^1], $" ({joint} of {b + 1} at {time:F1} s)");
                }

                // Every bone the movement names: how much further it went in this frame than in the clip.
                if (clipLast[b] != null)
                {
                    for (var m = 0; m < parts[b].Motion.Count; m++)
                    {
                        if (!laid.Bodies[b].At.TryGetValue(parts[b].Motion.Bone(m), out var i))
                            continue;
                        var (went, meant) = (Vector3.Distance(laid.Found[b][i].Pos, foundLast[b][i].Pos), Vector3.Distance(want[i], clipLast[b][i]));
                        clipSteps = MathF.Max(clipSteps, meant);
                        if (went - meant > beyond)
                            (beyond, stepAt) = (went - meant, parts[b].Motion.Bone(m));
                    }
                }

                (clipLast[b], foundLast[b]) = (want, laid.Found[b]);
            }
        }

        // How the two meet: the places that touch in the clip, and how far each is from where the other one has it, for bodies between the two in size.
        var (metWith, metWithout, deepWith, deepWithout) = Meets(laid, parts, cast, opposite);
        var turned = laid.Laid.All(l => l);
        laid.Play.Stop();
        for (var k = 0; k < rate; k++)
            Frame(false);
        var after = 0;
        for (var b = 0; b < 2; b++)
            for (var i = 0; i < laid.Found[b].Length; i++)
                if (!laid.Found[b][i].Equals(laid.Game[b][i]))
                    after++;
        off.Sort();
        return FormattableString.Invariant($"  {Shown(tile),-24} {rate,3}/s: c{parts[0].Body.Model:D4}+c{parts[1].Body.Model:D4} {parts[0].Seconds:F1}/{parts[1].Seconds:F1} s{(parts.All(p => p.Motion.Loops) ? "" : " once")}{(opposite is { } apart ? $" from {apart:F2} m" : "")}; off the clip {off[off.Count / 2]:F1} mm, {off[(int)(off.Count * 0.99)]:F1} at 99, {off[^1]:F1} most{worstAt}; step {steady * 1000f:F0} mm (clip {clipSteps * 1000f:F0}, beyond it {beyond * 1000f:F1} {stepAt}), coming and going {blends * 1000f:F0}{(blends > 0.15f ? fastest : "")}; dips {dips * 100f:F1} cm; against the game's own {alike:E1}{(alike > 0f ? " " + said : "")}; left {after}, bad {wrong}{(turned ? "" : " NOT LAID")}; {laid.LayMs / Math.Max(laid.Lays, 1) * 1000f:F0} us a body, {laid.Bytes} bytes; sizes {roles[0].Size:F2}x{cast[0].Grown:F2} {roles[1].Size:F2}x{cast[1].Grown:F2}, lifts {cast[0].Highest * 100f:F1} {cast[1].Highest * 100f:F1} aside {cast[0].Aside.Y * 100f:F1} and {cast[1].Aside * 100f:F1} cm; the two meet within {metWith * 100f:F1} cm ({metWithout * 100f:F1} not set aside), trunks nearer than in the clip by {deepWith * 100f:F1} cm ({deepWithout * 100f:F1}); fit {fitMs:F1} ms");
    }

    /// <summary> The places that can touch, the trunk first, and how thick a body is there. </summary>
    private static readonly (string Bone, float Thick)[] Meeting =
    [
        ("j_kosi", 0.11f), ("j_sebo_a", 0.10f), ("j_sebo_b", 0.10f), ("j_sebo_c", 0.10f), ("j_kao", 0.09f), ("j_ude_a_l", 0.05f), ("j_ude_a_r", 0.05f),
        ("j_ude_b_l", 0.04f), ("j_ude_b_r", 0.04f), ("j_te_l", 0.03f), ("j_te_r", 0.03f), ("j_asi_a_l", 0.09f), ("j_asi_a_r", 0.09f), ("j_asi_b_l", 0.05f), ("j_asi_b_r", 0.05f),
    ];

    /// <summary> With both as they are laid now, and as they would be had nobody stood aside: how far the places that touch are off on average, and how much nearer two trunks are than in the clip. </summary>
    private static (float With, float Without, float Deep, float DeepWithout) Meets(PlayedStage laid, PlayedPart[] parts, FittedMotion[] cast, float? opposite)
    {
        var (theirs, own, bare) = (new Vector3[2][], new Vector3[2][], new Vector3[2][]);
        var grown = new float[2];
        for (var b = 0; b < 2; b++)
        {
            parts[b].Clip.Move(AnimPlay.TimeOf(parts[b].Motion, laid.Play.Seconds, laid.Play.Clock));
            var size = laid.Roots[b].Scale.Y;
            grown[b] = cast[b].Grown * size;
            theirs[b] = Meeting.Select(m => parts[b].Clip.Place(parts[b].Body.IndexOf(m.Bone))).ToArray();
            if (b == 1 && opposite is { } far)
                theirs[b] = theirs[b].Select(p => new Vector3(-p.X, p.Y, far - p.Z)).ToArray();
            own[b] = Meeting.Select(m => laid.Found[b][laid.Bodies[b].At[m.Bone]].Pos * size).ToArray();
            bare[b] = own[b].Select(p => p - cast[b].Aside * size).ToArray();
        }

        var between = 0.5f * (grown[0] + grown[1]);
        var (with, without, all) = (0f, 0f, 0f);

        // The trunks as they are filled: how much nearer their skins come than in the clip.
        static float Gap(Vector3[][] of, float size)
        {
            var least = float.MaxValue;
            for (var i = 0; i < 4; i++)
                for (var j = 0; j < 4; j++)
                    for (var s = 0; s <= 4; s++)
                        for (var t = 0; t <= 4; t++)
                            least = MathF.Min(least, Vector3.Distance(Vector3.Lerp(of[0][i], of[0][i + 1], s / 4f), Vector3.Lerp(of[1][j], of[1][j + 1], t / 4f)));
            return MathF.Min(least / size, 0.24f);
        }

        var (deep, deepWithout) = (Gap(theirs, 1f) - Gap(own, between), Gap(theirs, 1f) - Gap(bare, between));
        for (var i = 0; i < Meeting.Length; i++)
        {
            for (var j = 0; j < Meeting.Length; j++)
            {
                var way = theirs[0][i] - theirs[1][j];
                var gap = way.Length() - Meeting[i].Thick - Meeting[j].Thick;
                if (gap > 0.05f)
                    continue;
                var share = MathF.Exp(-MathF.Max(gap, 0f) / 0.03f);
                with += share * Vector3.Distance(own[0][i] - own[1][j], way * between);
                without += share * Vector3.Distance(bare[0][i] - bare[1][j], way * between);
                all += share;
            }
        }

        return all > 0f ? (with / all, without / all, deep, deepWithout) : default;
    }

    /// <summary> Where the main bones would be had the game played the clip itself on this body: every bone as the clip has it, on the body's own bones. By bone of the body. </summary>
    private static Vector3[] GamePose(PlayedPart part, FittedMotion fitted, ClipBody wearer, Xform[] game, SavedBody body, float time)
    {
        part.Clip.Move(time);
        var count = wearer.Names.Length;
        var (places, turns) = (new Vector3[body.Total], new Quaternion[count]);

        // How each bone would be turned as a whole on the body it was made on, and from there as far from its rest here as it is there.
        Quaternion Whole(ClipBody of, int bone, bool now)
        {
            var turn = Quaternion.Identity;
            for (var b = bone; b >= 0; b = of.Parents[b])
                turn = Quaternion.Normalize((now ? part.Clip.Local(b).Rotation : of.Rest[b].Rotation) * turn);
            return turn;
        }

        Quaternion Here(int bone) => part.Body.IndexOf(wearer.Names[bone]) is >= 0 and var there
            ? Quaternion.Normalize(Whole(part.Body, there, true) * Quaternion.Conjugate(Whole(part.Body, there, false)) * Whole(wearer, bone, false)) : Whole(wearer, bone, false);
        static Vector3 V(QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);
        for (var i = 0; i < count; i++)
        {
            var rest = wearer.Rest[i];
            var (place, turn) = (V(rest), rest.Rotation);
            var at = part.Body.IndexOf(wearer.Names[i]);
            var known = Array.IndexOf(BoneMotion.Known, wearer.Names[i]);
            if (at >= 0 && known >= 0)
            {
                var local = part.Clip.Local(at);
                var on = wearer.Parents[i];
                var (byTheirs, byOwn) = on < 0 ? (Quaternion.Identity, Quaternion.Identity) : (Whole(part.Body, part.Body.Parents[at], true), Here(on));
                place += Vector3.Transform(Vector3.Transform(V(local) - V(part.Body.Rest[at]), byTheirs), Quaternion.Conjugate(byOwn)) * fitted.Grown;
                turn = Quaternion.Normalize(Quaternion.Conjugate(byOwn) * Here(i));
                var name = wearer.Names[i];
                if (name.StartsWith("j_asi") && wearer.Parents[i] >= 0)
                {
                    // Longer legs by Customize+ are the body's own.
                    var (hip, own) = (game[wearer.Parents[i]], game[i]);
                    place += Vector3.Transform(own.Pos - hip.Pos, Quaternion.Conjugate(hip.Rot)) - V(rest);
                }
            }

            if (wearer.Names[i] == "n_hara")
                (place, turn) = fitted.Put(time, place, turn);
            var above = wearer.Parents[i];
            (places[i], turns[i]) = above < 0 ? (place, turn) : (places[above] + Vector3.Transform(place, turns[above]), Quaternion.Normalize(turns[above] * turn));
        }

        return places;
    }
}
