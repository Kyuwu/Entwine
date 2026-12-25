using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "shows-saved SCENE.. [noskin] [nosize] [pick=vagina|anus] [seconds=5] [every=20]": saved scenes as they stood, in their own animations: how much of a penis
    /// shows through the body it is in, by the models' own triangles. "noskin", "nosize": without the check against the real skin, without its own size kept. No name is printed. </summary>
    public static void ShowsInScene(string folder, bool skinInside, bool ownSize, SocketPick pick, float seconds, int every)
    {
        using var stage = new SavedTogether(folder);
        (stage.World.Engine.SkinInside, stage.World.Engine.KeepOwnSize) = (skinInside, ownSize);
        stage.Step(1f / 60f);
        var bodies = stage.All;
        var binds = bodies.Select(b => BindOf(b.Body)).ToArray();
        string[] skip = ["_hir", "_met", "_ear", "_nek", "_wrs", "_rir", "_ril", "b0003_top"];
        var drawn = new List<Drawn>?[bodies.Count];
        List<Drawn> DrawnOf(int b)
        {
            if (drawn[b] is { } had)
                return had;

            var body = bodies[b].Body;
            var plugs = new HashSet<string>(SurfaceRules.ShaftChain, StringComparer.Ordinal);
            var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(stage.Scene.Folder, "human.pbd");
            return drawn[b] = ModelsOf(stage.Scene, body, binds[b], File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null,
                name => !skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)), plugs, new List<string>());
        }

        foreach (var (body, _, member) in bodies)
            (member.Surface, member.InAnimation) = (SkinAsInGame(stage.Scene, body, member), true);
        if (pick != SocketPick.None)
        {
            foreach (var one in bodies)
                (one.Member.Pick, one.Member.PickIn) = (pick, bodies.Select(b => b.Member).FirstOrDefault(m => !ReferenceEquals(m, one.Member)));
        }

        var rows = new Dictionary<string, List<(int Points, int Seen, float Far, float Thin, float Short, float Depth, string How)>>();
        for (var k = 0; k < seconds * 60f; k++)
        {
            stage.Step(1f / 60f);
            if (k < 60 || k % every != 0)
                continue;

            for (var g = 0; g < bodies.Count; g++)
            {
                foreach (var plug in bodies[g].Member.Plugs)
                {
                    if (plug.Setup.Template != PartTemplates.Plug || plug.Target is not { Found: true, HasIntoBody: true } socket || plug.Weight < 0.5f || plug.Depth < 0.02f)
                        continue;

                    var t = bodies.FindIndex(b => ReferenceEquals(b.Member, socket.Owner));
                    if (t < 0 || !stage.Now.From.Present[g] || !stage.Now.From.Present[t] || !stage.Now.To.Present[g] || !stage.Now.To.Present[t])
                        continue;

                    Xform RootOf(int b) => Mix(stage.Now.From.Root[b], stage.Now.To.Root[b], stage.Now.Share);
                    var (skin, corners, cloud) = (new List<Vector3>(), new List<int>(), new List<Vector3>());
                    var (now, scratch) = (NowOf(bodies[t].Fake, bodies[t].Body), new Matrix4x4[bodies[t].Body.Total]);
                    foreach (var mesh in DrawnOf(t))
                    {
                        var from = skin.Count;
                        var at = Skinned(mesh, bodies[t].Body, RootOf(t), now, scratch);
                        skin.AddRange(at);
                        // Its own penis, if it has one, hides nothing of the other's.
                        for (var c = 0; c + 2 < mesh.Corners.Length; c += 3)
                        {
                            if (mesh.Plug[mesh.Corners[c]] < 0.5f)
                                corners.AddRange([mesh.Corners[c] + from, mesh.Corners[c + 1] + from, mesh.Corners[c + 2] + from]);
                        }
                    }

                    (now, scratch) = (NowOf(bodies[g].Fake, bodies[g].Body), new Matrix4x4[bodies[g].Body.Total]);
                    foreach (var mesh in DrawnOf(g))
                    {
                        var at = Skinned(mesh, bodies[g].Body, RootOf(g), now, scratch);
                        foreach (var v in mesh.Corners.Distinct())
                        {
                            if (mesh.Plug[v] >= 0.5f)
                                cloud.Add(at[v]);
                        }
                    }

                    var into = Vector3.Normalize(socket.WorldIntoBody);
                    var up = Vector3.Normalize(Vector3.Cross(into, MathF.Abs(into.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ));
                    var past = cloud.Count(p => Vector3.Dot(p - socket.WorldPos, into) > 0.035f);
                    var (seen, far) = PlugOutside(cloud, skin, corners, socket.WorldPos, -into, up);
                    var name = $"body {g + 1} in body {t + 1}'s {socket.Setup.Name}";
                    if (!rows.TryGetValue(name, out var list))
                        rows[name] = list = [];
                    var c1 = System.Globalization.CultureInfo.InvariantCulture;
                    list.Add((past, seen, far, plug.Solver.Thin, plug.Solver.Short, plug.Depth,
                        $"in {(plug.Depth * 100f).ToString("F1", c1)} cm, thick {string.Join(" ", plug.Thinned.Take(plug.Count).Select(x => (plug.ThinnedNow ? x : 1f).ToString("F2", c1)))}, under {string.Join(" ", plug.UnderSkin.Take(plug.Count).Select(x => (x * 100f).ToString("F1", c1)))}, short {plug.Solver.Short.ToString("F2", c1)}, room {(plug.Room * 100f).ToString("F1", c1)}"));
                }
            }
        }

        Console.WriteLine($"{Path.GetFileName(folder.TrimEnd('\\', '/'))}{(rows.Count == 0 ? ": nobody in anybody" : string.Empty)}");
        foreach (var (name, list) in rows)
        {
            var worst = list.OrderByDescending(r => r.Seen * (r.Far + 0.002f)).First();
            Console.WriteLine(FormattableString.Invariant($"   {name}: {list.Count(r => r.Seen >= 5 && r.Far > 0.003f)} of {list.Count} looks show it plainly, {100.0 * list.Sum(r => (double)r.Seen) / Math.Max(1, list.Sum(r => (double)r.Points)):F1} % of its points, {list.Max(r => r.Far) * 100f:F1} cm at the most; {list.Average(r => r.Depth) * 100f:F1} cm in"));
            if (worst.Seen > 0)
                Console.WriteLine($"      worst: {worst.Seen} of {worst.Points}; {worst.How}");
        }
    }
}
