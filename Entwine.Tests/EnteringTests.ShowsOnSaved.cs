using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> One try of "shows-everywhere": how many of the penis's own vertices past the opening can be seen from outside the other body, of how many, and how far the
    /// furthest of those is from its skin, in metres; how thin the engine left it at its thinnest, how thin where it passes the opening, and what it was. </summary>
    private readonly record struct ShownTry(string Socket, string What, int Points, int Seen, float Far, float Thin, float AtOpening, float Jump = 0f, float Outside = 1f);

    /// <summary> "shows-everywhere SCENE.. [thick=1.0,1.35] [angles=0,30,55] [frames=1] [old] [socket=mouth|vagina|anus] [list=N]": every real penis of the saved scenes in every
    /// real mouth, vagina and anus of them, held in at several angles all the way round and as thick as asked: how much of it shows through the other body, by the models' own
    /// triangles. "old": without the check against the real skin. No name is printed. </summary>
    public static void ShowsEverywhere(string[] folders, float[] thicks, float[] angles, int frames, bool old, string? only, int list, bool moving, float longer)
    {
        var scenes = folders.Select(ReadScene).Where(s => s.Frames.Count > 1).ToList();
        var givers = new List<(SavedScene Scene, int Body)>();
        var takers = new List<(SavedScene Scene, int Body)>();
        var known = new HashSet<string>();
        foreach (var scene in scenes)
        {
            for (var b = 0; b < scene.Bodies.Count; b++)
            {
                var body = scene.Bodies[b];
                var looks = string.Join('|', body.Models.Select(m => m.Path));
                if (body.Setup.Plugs?.Any(p => p is { Enabled: true, Template: PartTemplates.Plug }) == true && known.Add("gives " + looks))
                    givers.Add((scene, b));
                if (body.Setup.Sockets?.Any(s => s.Enabled) == true && known.Add("takes " + looks + Path.GetFileName(scene.Folder.TrimEnd('\\', '/'))))
                    takers.Add((scene, b));
            }
        }

        Console.WriteLine($"{givers.Count} bodies with a penis, {takers.Count} bodies that take one (a body once per scene, in its pose there)");
        var tries = new List<ShownTry>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var (takerScene, t) in takers)
        {
            foreach (var (giverScene, g) in givers)
            {
                if (ReferenceEquals(takerScene, giverScene) && t == g)
                    continue;

                using var stage = new ShowStage(takerScene, t, giverScene, g, old);
                if (!stage.Ready)
                    continue;

                for (var f = 0; f < frames; f++)
                {
                    var frame = takerScene.Frames[(f * 2 + 1) * takerScene.Frames.Count / (2 * frames)];
                    if (!frame.Present[t])
                        continue;

                    foreach (var pick in new[] { PartTemplates.Mouth, PartTemplates.Vagina, PartTemplates.Anus })
                    {
                        if (only != null && !pick.EndsWith(only, StringComparison.OrdinalIgnoreCase))
                            continue;

                        foreach (var thick in thicks)
                        {
                            foreach (var angle in angles)
                            {
                                for (var round = 0; round < (angle == 0f ? 1 : 4); round++)
                                {
                                    if (stage.Try(frame, pick, thick, angle, round * 90f, moving, longer) is { } one)
                                        tries.Add(one with { What = $"taker {takers.IndexOf((takerScene, t)) + 1}, giver {givers.IndexOf((giverScene, g)) + 1}, x{thick:F2} thick, {angle:F0} deg toward {round * 90}: {one.What}" });
                                }
                            }
                        }
                    }
                }
            }
        }

        Console.WriteLine($"{(old ? "without" : "with")} the check against the real skin, {tries.Count} tries in {clock.Elapsed.TotalSeconds:F0} s:");
        if (moving)
            Console.WriteLine(FormattableString.Invariant($"  how closely packed what is in is changed by {ShowStage.shortJump:F3} in one frame at the most"));
        foreach (var by in tries.GroupBy(o => o.Socket))
        {
            var all = by.ToList();
            var seen = all.Where(o => o.Seen > 0).ToList();
            var clear = all.Where(o => o.Far > 0.003f && o.Seen >= 5).ToList();
            Console.WriteLine(FormattableString.Invariant($"  {by.Key,-8} {all.Count,4} tries: anything shows in {seen.Count} ({100f * seen.Count / all.Count:F0} %), plainly (5 points, over 3 mm) in {clear.Count} ({100f * clear.Count / all.Count:F0} %); ")
                              + FormattableString.Invariant($"{100.0 * all.Sum(o => (double)o.Seen) / Math.Max(all.Sum(o => (double)o.Points), 1):F2} % of the points; {all.Max(o => o.Far) * 100f:F1} cm at the most; thinnest {all.Min(o => o.Thin):F2}, {all.Average(o => o.Thin):F2} on average; at the opening {all.Average(o => o.AtOpening):F2} on average, {all.Min(o => o.AtOpening):F2} at the least; a bone's thickness changed by {all.Max(o => o.Jump):F2} in one frame at the most; what can be seen of it is left {all.Min(o => o.Outside):F2} as thick at the least, {all.Average(o => o.Outside):F2} on average"));
            foreach (var one in (Environment.GetEnvironmentVariable("ENTWINE_SHOWS_WHY") == "1" ? all.OrderBy(o => o.Outside).Take(list) : all.OrderByDescending(o => o.Seen * (o.Far + 0.002f)).Take(list).Where(o => o.Seen > 0)))
                Console.WriteLine(FormattableString.Invariant($"      {one.Seen} of {one.Points} points, {one.Far * 100f:F1} cm: {one.What}"));
        }
    }

    /// <summary> One saved body with a penis at another saved body, both real, on their own in a world. </summary>
    private sealed class ShowStage : IDisposable
    {
        private readonly SavedBody taker, giver;
        private readonly int takerAt;
        private readonly SavedFrame giverFrame;
        private readonly int giverAt;
        private readonly FakeCharacter takerFake, giverFake;
        private readonly World world = new() { Reactions = true };
        private readonly Member takes, gives;
        private readonly List<Drawn> takerDrawn, giverDrawn;
        private readonly Matrix4x4[] takerScratch, giverScratch;

        public bool Ready { get; }

        /// <summary> The most how closely packed what is in was changed in one frame, over every moving try. </summary>
        public static float shortJump;

        public ShowStage(SavedScene takerScene, int t, SavedScene giverScene, int g, bool old)
        {
            (taker, takerAt, giver, giverAt) = (takerScene.Bodies[t], t, giverScene.Bodies[g], g);
            giverFrame = giverScene.Frames.First(f => f.Present[g]);
            (takerFake, giverFake) = (FakeOf(taker), FakeOf(giver));
            (world.Engine.AllowAdult, world.Engine.SkinInside) = (true, !old);
            takes = world.Add(takerFake, "Taker", taker.Setup);
            gives = world.Add(giverFake, "Giver", giver.Setup);
            (takes.IsLocal, gives.Kin) = (true, Kin.Pair);
            (takerScratch, giverScratch) = (new Matrix4x4[taker.Total], new Matrix4x4[giver.Total]);

            Pose(takerFake, taker, giverFrame.Root[g], taker.RestModel);
            Pose(giverFake, giver, new Xform(new Vector3(0f, 0f, 50f), Quaternion.Identity, Vector3.One), giverFrame.Before[g]);
            world.Frame();
            (takes.Surface, gives.Surface) = (SkinAsInGame(takerScene, taker, takes), SkinAsInGame(giverScene, giver, gives));

            string[] skip = ["_hir", "_met", "_ear", "_nek", "_wrs", "_rir", "_ril", "b0003_top"];
            bool Wanted(string name) => !skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase));
            List<Drawn> Read(SavedScene scene, SavedBody body, CharacterSetup setup)
            {
                var plugs = new HashSet<string>(setup.Plugs?.Where(p => p.Enabled && p.Template == PartTemplates.Plug).SelectMany(p => p.Bones.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)) ?? [], StringComparer.Ordinal);
                var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(scene.Folder, "human.pbd");
                return ModelsOf(scene, body, BindOf(body), File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null, Wanted, plugs, new List<string>());
            }

            takerDrawn = Read(takerScene, taker, takes.Setup);
            giverDrawn = Read(giverScene, giver, gives.Setup).Where(d => d.Plug.Any(p => p >= 0.5f)).ToList();
            Ready = giverDrawn.Count > 0 && gives.Surface is { ShaftHidden: false, ShaftSample: not null } && takes.Surface?.WholeSkin != null;
        }

        public ShownTry? Try(SavedFrame frame, string pick, float thick, float angle, float round, bool moving = false, float longer = 1f)
        {
            var takerRoot = frame.Root[takerAt];
            var far = new Xform(takerRoot.Pos + new Vector3(0f, 0f, 60f), Quaternion.Identity, giverFrame.Root[giverAt].Scale);
            var bones = (Xform[])giverFrame.Before[giverAt].Clone();
            var plug = gives.Plugs.FirstOrDefault(p => p.Setup.Enabled && p.Setup.Template == PartTemplates.Plug);
            if (plug == null || plug.Names.Length == 0)
                return null;

            var chain = plug.Names.Take(plug.Count).Where(giver.At.ContainsKey).Select(n => giver.At[n]).ToArray();
            if (chain.Length < 2)
                return null;
            foreach (var i in chain)
                bones[i].Scale *= thick;
            var root0 = bones[chain[0]].Pos;
            foreach (var i in chain)
                bones[i].Pos = root0 + (bones[i].Pos - root0) * longer;

            foreach (var s in takes.Sockets)
                s.Setup.Enabled = s.Setup.Template == pick;
            for (var k = 0; k < 40; k++)
            {
                Pose(takerFake, taker, takerRoot, frame.Before[takerAt]);
                Pose(giverFake, giver, far, bones);
                world.Frame();
            }

            var socket = takes.Sockets.FirstOrDefault(s => s.Setup.Enabled && s.Found && s.Setup.Template == pick);
            if (socket is not { HasIntoBody: true })
                return null;

            // Its base just before the opening, its line at the angle asked to the way in, toward one of four sides.
            var (opening, into) = (socket.WorldPos, Vector3.Normalize(socket.WorldIntoBody));
            var side = Vector3.Normalize(Vector3.Cross(into, MathF.Abs(into.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ));
            side = Vector3.Transform(side, Quaternion.CreateFromAxisAngle(into, round * DeformMath.RadiansPerDegree));
            var way = Vector3.Transform(into, Quaternion.CreateFromAxisAngle(side, angle * DeformMath.RadiansPerDegree));
            var own = Vector3.Normalize(bones[chain[^1]].Pos - bones[chain[0]].Pos);
            var turn = DeformMath.FromTo(own, way);
            var root = new Xform(opening - way * 0.012f - Vector3.Transform(bones[chain[0]].Pos * far.Scale, turn), turn, far.Scale);
            for (var k = 0; k < 75; k++)
            {
                // It comes in over the first half second.
                var back = MathF.Max(0f, 1f - k / 30f) * 0.25f;
                Pose(takerFake, taker, takerRoot, frame.Before[takerAt]);
                Pose(giverFake, giver, root with { Pos = root.Pos - way * back }, bones);
                world.Frame();
            }

            if (!ReferenceEquals(plug.Target, socket) || plug.Weight < 0.95f || plug.Depth < 0.04f)
                return null;

            if (!moving)
                return Look(plug, socket, root, takerRoot, pick);

            // Strokes of 9 cm, two and a half a second at 60 frames a second: looked at in six moments of them, the worst kept.
            ShownTry? worst = null;
            var thinnestOutside = 1f;
            var (jump, before, wasShort) = (0f, new float[plug.Count], plug.Solver.Short);
            for (var k = 0; k < 60; k++)
            {
                for (var i = 0; i < plug.Count; i++)
                    before[i] = plug.ThinnedNow ? plug.Thinned[i] : 1f;
                var out1 = 0.045f * (1f - MathF.Cos(k / 60f * 2.5f * MathF.Tau));
                var now = root with { Pos = root.Pos - way * out1 };
                Pose(takerFake, taker, takerRoot, frame.Before[takerAt]);
                Pose(giverFake, giver, now, bones);
                world.Frame();
                for (var i = 0; i < plug.Count; i++)
                    jump = MathF.Max(jump, MathF.Abs((plug.ThinnedNow ? plug.Thinned[i] : 1f) - before[i]));
                (shortJump, wasShort) = (MathF.Max(shortJump, MathF.Abs(plug.Solver.Short - wasShort)), plug.Solver.Short);
                if (k % 10 != 7 || !ReferenceEquals(plug.Target, socket))
                    continue;

                var one = Look(plug, socket, now, takerRoot, pick);
                thinnestOutside = MathF.Min(thinnestOutside, one.Outside);
                if (worst is not { } had || one.Seen * (one.Far + 0.002f) > had.Seen * (had.Far + 0.002f))
                    worst = one;
            }

            return worst is { } most ? most with { Jump = jump, Outside = thinnestOutside } : null;
        }

        /// <summary> What shows of the plug as both bodies stand now. </summary>
        private ShownTry Look(PlugState plug, SocketState socket, Xform root, Xform takerRoot, string pick)
        {
            var (skin, corners) = (new List<Vector3>(), new List<int>());
            var takerNow = NowOf(takerFake, taker);
            foreach (var drawn in takerDrawn)
            {
                var from = skin.Count;
                skin.AddRange(Skinned(drawn, taker, takerRoot, takerNow, takerScratch));
                corners.AddRange(drawn.Corners.Select(c => c + from));
            }

            var cloud = new List<Vector3>();
            var giverNow = NowOf(giverFake, giver);

            // How thin the skin is made that is still outside, or no more than a centimetre in: what can be seen of it.
            var inward = Vector3.Normalize(socket.WorldIntoBody);
            var thinOf = new Dictionary<int, float>();
            for (var i = 0; i < plug.Count; i++)
            {
                if (giver.At.TryGetValue(plug.Names[i], out var at))
                    thinOf[at] = plug.ThinnedNow ? plug.Thinned[i] : 1f;
            }

            // How far along the chain a point is, by the nearest place on its line; and where that line goes through the opening. What is deep in can lie before the opening's plane again.
            var line = plug.ChainWorld.Take(plug.Count + 1).ToArray();
            float AlongOf(Vector3 p)
            {
                var (best, found, along) = (float.MaxValue, 0f, 0f);
                for (var i = 0; i + 1 < line.Length; i++)
                {
                    var piece = line[i + 1] - line[i];
                    var length = MathF.Max(piece.Length(), 1e-6f);
                    var on = Math.Clamp(Vector3.Dot(p - line[i], piece) / (length * length), 0f, 1f);
                    var off = Vector3.DistanceSquared(p, line[i] + piece * on);
                    if (off < best)
                        (best, found) = (off, along + on * length);
                    along += length;
                }

                return found;
            }

            var crosses = AlongOf(socket.WorldPos);
            var outside = 1f;
            var why = string.Empty;
            foreach (var drawn in giverDrawn)
            {
                var at = Skinned(drawn, giver, root, giverNow, giverScratch);
                foreach (var v in drawn.Corners.Distinct())
                {
                    if (drawn.Plug[v] < 0.5f)
                        continue;

                    cloud.Add(at[v]);
                    if (Vector3.Dot(at[v] - socket.WorldPos, inward) > 0.01f || AlongOf(at[v]) > crosses + 0.01f)
                        continue;

                    var (sum, total) = (0f, 0f);
                    for (var k = 0; k < drawn.Influences; k++)
                    {
                        var share = drawn.Share[v * drawn.Influences + k];
                        sum += share * thinOf.GetValueOrDefault(drawn.Bone[v * drawn.Influences + k], 1f);
                        total += share;
                    }

                    if (!(total > 0f) || sum / total >= outside)
                        continue;

                    outside = sum / total;
                    if (Environment.GetEnvironmentVariable("ENTWINE_SHOWS_WHY") == "1")
                        why = FormattableString.Invariant($"the thinnest seen {(AlongOf(at[v]) - crosses) * 100f:F1} cm past the opening along it, {Vector3.Dot(at[v] - socket.WorldPos, inward) * 100f:F1} by the plane, carried by ")
                              + string.Join(" ", Enumerable.Range(0, drawn.Influences).Where(k => drawn.Share[v * drawn.Influences + k] > 0.01f).Select(k => FormattableString.Invariant($"{Array.FindIndex(plug.Names, n => giver.At.TryGetValue(n, out var w) && w == drawn.Bone[v * drawn.Influences + k])}:{drawn.Share[v * drawn.Influences + k]:F2}")))
                              + "; joints past the opening by " + string.Join(" ", Enumerable.Range(0, plug.Count).Select(i => ((AlongOf(plug.ChainWorld[i]) - crosses) * 100f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)))
                              + "; shares " + string.Join(" ", Enumerable.Range(0, plug.Count).Select(i => plug.Solver.SkinShare(i).ToString("F2", System.Globalization.CultureInfo.InvariantCulture))) + FormattableString.Invariant($"; path {plug.Solver.PathLength * gives.Editor!.WorldPerModel * 100f:F1} entrance {plug.Solver.EntranceAt * gives.Editor!.WorldPerModel * 100f:F1} crosses {crosses * 100f:F1}; ");
                }
            }

            var into = Vector3.Normalize(socket.WorldIntoBody);
            var up = Vector3.Normalize(Vector3.Cross(into, MathF.Abs(into.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ));
            var past = cloud.Count(p => Vector3.Dot(p - socket.WorldPos, into) > 0.035f);
            var (points, most) = PlugOutside(cloud, skin, corners, socket.WorldPos, -into, up);
            var thinned = plug.ThinnedNow ? plug.Thinned.Take(plug.Count).ToArray() : Enumerable.Repeat(1f, plug.Count).ToArray();
            var atOpening = 1f;
            for (var i = 0; i < plug.Count; i++)
            {
                if (Vector3.Dot(plug.ChainWorld[i] - socket.WorldPos, into) <= 0f)
                    atOpening = thinned[i];
            }

            return new ShownTry(pick[(pick.IndexOf('.') + 1)..], why + FormattableString.Invariant($"in {plug.Depth * 100f:F1} cm, room {plug.Solver.Room * gives.Editor!.WorldPerModel * 100f:F1} cm, left as thick as {string.Join(" ", thinned.Select(x => x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}, its line under the skin by {string.Join(" ", plug.UnderSkin.Take(plug.Count).Select(x => (x * 100f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)))} cm"),
                past, points, most, thinned.Min(), atOpening, 0f, outside);
        }

        public void Dispose()
        {
            takerFake.Dispose();
            giverFake.Dispose();
        }
    }
}
