using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "opening-saved [scene folder]": replays a saved scene and says, for every opening with a plug at it, where plugs aim against where the edge of the opening is on the skin, and where the plug passes. </summary>
    public static void MeasureSavedOpening(string folder)
    {
        var scene = ReadScene(folder);
        Console.WriteLine($"{scene.Frames.Count} frames, {scene.Frames.Sum(f => f.Dt):F2} s, of {string.Join(" and ", scene.Bodies.Select(b => $"{b.Label} (c{b.Kind:D4})"))}");
        if (scene.Frames.Count == 0)
            return;

        var fakes = scene.Bodies.Select(FakeOf).ToArray();
        var world = new World { Reactions = true, HandsEnabled = (bool?)scene.Engine?["hands"] ?? false };
        world.Engine.AllowAdult = (bool?)scene.Engine?["adult"] ?? true;
        world.Engine.MouthFaces = (bool?)scene.Engine?["mouthFaces"] ?? true;
        world.Engine.SkinLive = true;
        world.Engine.WantRims = true;
        var members = new Member[fakes.Length];
        for (var b = 0; b < fakes.Length; b++)
        {
            members[b] = world.Add(fakes[b], scene.Bodies[b].Label, scene.Bodies[b].Setup);
            (members[b].IsLocal, members[b].Kin, members[b].NoAdult) = (scene.Bodies[b].Local, scene.Bodies[b].Kin, scene.Bodies[b].NoAdult);
        }

        var binds = scene.Bodies.Select(BindOf).ToArray();
        var tables = scene.Bodies.Select(body =>
        {
            var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(scene.Folder, "human.pbd");
            return File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null;
        }).ToArray();

        void Play(int k, float dt, float along)
        {
            var (frame, next) = (scene.Frames[k], scene.Frames[Math.Min(k + 1, scene.Frames.Count - 1)]);
            for (var b = 0; b < fakes.Length; b++)
            {
                if (!frame.Present[b])
                    continue;
                var to = next.Present[b] ? next : frame;
                var bones = new Xform[frame.Before[b].Length];
                for (var i = 0; i < bones.Length; i++)
                    bones[i] = Mix(frame.Before[b][i], to.Before[b][i], along);
                Pose(fakes[b], scene.Bodies[b], Mix(frame.Root[b], to.Root[b], along), bones);
            }

            world.Frame(dt);
        }

        Play(0, 1f / 60f, 0f);
        for (var b = 0; b < fakes.Length; b++)
        {
            var (body, member) = (scene.Bodies[b], members[b]);
            var job = new SurfaceJob { Kind = body.Kind, Bind = binds[b], PenisPlug = member.Plugs.Any(p => p.Setup.Enabled && p.Setup.Template == PartTemplates.Plug) };
            foreach (var seen in body.Models)
                job.Models.Add(new SurfaceJob.ModelSeen(seen.Copy != null ? Path.Combine(scene.Folder, seen.Copy) : seen.Path, seen.GamePath.Length > 0 ? seen.GamePath : seen.Path, seen.Attributes));
            foreach (var spot in member.Spots)
            {
                var setup = spot.Setup;
                if (SurfaceRules.For(setup.Template).Kind == SurfaceRules.Kind.None && setup.Template != PartTemplates.Shaft)
                    continue;
                job.Spots.Add(new SpotSetup { Name = setup.Name, Template = setup.Template, Bone = setup.Bone, Toward = setup.Toward, Along = setup.Along, Out = setup.Out, Depth = setup.Depth, Shift = setup.Shift, Offset = setup.Offset });
            }

            foreach (var socket in member.Sockets)
            {
                if (socket.Setup.Enabled && SurfaceRules.HasEdge(socket.Setup.Template) && !job.Openings.Contains(socket.Setup.Template))
                    job.Openings.Add(socket.Setup.Template);
            }

            var measured = new List<string>();
            member.Surface = SurfaceWork.Run(job, path => (File.Exists(path) ? MdlGeometry.Parse(File.ReadAllBytes(path), out _) : null, "the file is not there"), tables[b], measured);
            foreach (var line in measured.Where(l => l.Contains("edge", StringComparison.Ordinal) || l.Contains("opening", StringComparison.Ordinal) || l.Contains("could not", StringComparison.Ordinal)))
                Console.WriteLine($"skin: {body.Label}: {line}");
        }

        static string Cm(Vector3 v) => $"{v.X * 100f:+0.0;-0.0} side, {v.Y * 100f:+0.0;-0.0} up, {v.Z * 100f:+0.0;-0.0} front";

        var said = new List<string>();
        var models = new List<Drawn>[fakes.Length];
        for (var b = 0; b < fakes.Length; b++)
        {
            var plugBones = new HashSet<string>(members[b].Setup.Plugs?.Where(p => p.Enabled && p.Template == PartTemplates.Plug).SelectMany(p => p.Bones.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)) ?? [], StringComparer.Ordinal);
            models[b] = ModelsOf(scene, scene.Bodies[b], binds[b], tables[b], _ => true, plugBones, said);
        }

        var scratch = scene.Bodies.Select(body => new Matrix4x4[body.Total]).ToArray();

        // The drawn skin a pair of side bones carries most, with the bodies as the game had them at frame k: the middle between its two sides.
        bool DrawnBetween(int b, int k, bool game, string left, string right, out Vector3 between, out int count)
        {
            (between, count) = (Vector3.Zero, 0);
            var (body, frame) = (scene.Bodies[b], scene.Frames[k]);
            if (!frame.Present[b] || (game ? frame.After[b] : NowOf(fakes[b], body)) is not { } bones || !body.At.TryGetValue(left, out var l) || !body.At.TryGetValue(right, out var r))
                return false;

            var (sumL, sumR, nL, nR) = (Vector3.Zero, Vector3.Zero, 0, 0);
            foreach (var drawn in models[b])
            {
                var at = Skinned(drawn, body, frame.Root[b], bones, scratch[b]);
                for (var v = 0; v < at.Length; v++)
                {
                    var (onL, onR) = (0f, 0f);
                    for (var i = 0; i < drawn.Influences; i++)
                    {
                        var (bone, share) = (drawn.Bone[v * drawn.Influences + i], drawn.Share[v * drawn.Influences + i]);
                        if (bone == l)
                            onL += share;
                        else if (bone == r)
                            onR += share;
                    }

                    if (onL >= 0.25f)
                        (sumL, nL) = (sumL + at[v], nL + 1);
                    if (onR >= 0.25f)
                        (sumR, nR) = (sumR + at[v], nR + 1);
                }
            }

            if (nL == 0 || nR == 0)
                return false;
            (between, count) = (0.5f * (sumL / nL + sumR / nR), nL + nR);
            return true;
        }

        // Where the drawn skin of every plug crosses the flat through a point, across a way in: the middle of what lies within a centimetre of it.
        bool PlugCrosses(int taker, int k, bool game, Vector3 through, Vector3 into, out Vector3 middle, out float across)
        {
            (middle, across) = (Vector3.Zero, 0f);
            var frame = scene.Frames[k];
            var near = new List<Vector3>();
            for (var b = 0; b < fakes.Length; b++)
            {
                if (b == taker || !frame.Present[b] || (game ? frame.After[b] : NowOf(fakes[b], scene.Bodies[b])) is not { } bones)
                    continue;
                foreach (var drawn in models[b])
                {
                    if (!drawn.Plug.Any(p => p >= 0.5f))
                        continue;
                    var at = Skinned(drawn, scene.Bodies[b], frame.Root[b], bones, scratch[b]);
                    for (var v = 0; v < at.Length; v++)
                    {
                        if (drawn.Plug[v] >= 0.5f && MathF.Abs(Vector3.Dot(at[v] - through, into)) < 0.01f && Vector3.Distance(at[v], through) < 0.15f)
                            near.Add(at[v]);
                    }
                }
            }

            if (near.Count < 6)
                return false;
            middle = near.Aggregate(Vector3.Zero, (sum, p) => sum + p) / near.Count;
            var mid = middle;
            across = 2f * near.Average(p => Vector3.Distance(p, mid));
            return true;
        }

        // At rest, in the body's own space: where the skin the opening's own bone carries lies against the edge.
        for (var b = 0; b < fakes.Length; b++)
        {
            var body = scene.Bodies[b];
            foreach (var (template, own, left, right) in new[] { (PartTemplates.Vagina, "iv_omanko", "iv_inshin_l", "iv_inshin_r"), (PartTemplates.Anus, "iv_koumon", "iv_koumon_l", "iv_koumon_r") })
            {
                if (members[b].Surface is not { } surface || !surface.TryRim(template, out var rim) || !body.At.TryGetValue(own, out var ownAt))
                    continue;
                SurfaceMeasure.SidesApart(rim, rim.At, out var middle);
                var (l, r) = (body.At.GetValueOrDefault(left, -1), body.At.GetValueOrDefault(right, -1));
                Console.WriteLine($"rest: {body.Label} {template}: edge middle ({Cm(middle)}), first side from ({Cm(rim.At[0] - middle)}) to ({Cm(rim.At[rim.FirstSide - 1] - middle)}); its bone {own} at ({Cm(body.RestModel[ownAt].Pos - middle)}) from the middle");
                foreach (var least in new[] { 0.3f, 0.6f, 0.9f })
                {
                    var pts = new List<Vector3>();
                    var sides = new List<Vector3>();
                    foreach (var drawn in models[b])
                    {
                        for (var v = 0; v < drawn.At.Length; v++)
                        {
                            var (on, onSides) = (0f, 0f);
                            for (var i = 0; i < drawn.Influences; i++)
                            {
                                var (bone, share) = (drawn.Bone[v * drawn.Influences + i], drawn.Share[v * drawn.Influences + i]);
                                if (bone == ownAt)
                                    on += share;
                                if (bone == l || bone == r)
                                    onSides += share;
                            }

                            if (on >= least)
                                pts.Add(drawn.At[v] - middle);
                            if (onSides >= least)
                                sides.Add(drawn.At[v] - middle);
                        }
                    }

                    string Span(List<Vector3> of) => of.Count == 0 ? "none" : $"{of.Count} vertices, middle ({Cm(of.Aggregate(Vector3.Zero, (s, q) => s + q) / of.Count)}), up {of.Min(q => q.Y) * 100f:F1}..{of.Max(q => q.Y) * 100f:F1}, front {of.Min(q => q.Z) * 100f:F1}..{of.Max(q => q.Z) * 100f:F1}, side {of.Min(q => q.X) * 100f:F1}..{of.Max(q => q.X) * 100f:F1}";
                    Console.WriteLine($"   skin at least {least * 100f:F0} % on {own}: {Span(pts)}");
                    Console.WriteLine($"   skin at least {least * 100f:F0} % on its side bones: {Span(sides)}");

                    // By how deep it lies (up, at rest): where along the opening the skin its own bone carries is, within 4 mm of the middle plane.
                    if (least == 0.3f)
                    {
                        foreach (var from in new[] { -0.002f, 0f, 0.002f, 0.004f, 0.006f, 0.008f, 0.010f, 0.014f })
                        {
                            var band = pts.Where(q => q.Y >= from && q.Y < from + (from >= 0.010f ? 0.004f : 0.002f) && MathF.Abs(q.X) <= 0.004f).ToList();
                            if (band.Count > 0)
                                Console.WriteLine(FormattableString.Invariant($"      {from * 1000f:F0} mm up and further: {band.Count} of them, front {band.Min(q => q.Z) * 1000f:F0}..{band.Max(q => q.Z) * 1000f:F0} mm, on average {band.Average(q => q.Z) * 1000f:F1}"));
                        }
                    }
                }
            }
        }

        for (var k = 0; k < 90; k++)
            Play(0, 1f / 60f, 0f);
        var every = Math.Max(1, scene.Frames.Count / 14);
        for (var k = 0; k < scene.Frames.Count; k++)
        {
            var dt = Math.Clamp(scene.Frames[Math.Min(k + 1, scene.Frames.Count - 1)].Dt, 1f / 240f, 0.1f);
            Play(k, dt / 2f, 0f);
            if (k % every == 0)
            {
                foreach (var member in members)
                {
                    if (member.Editor is not { } editor)
                        continue;

                    foreach (var socket in member.Sockets)
                    {
                        if (socket.Enter.Plug is not { } plug || !socket.Found)
                            continue;

                        var line = $"frame {k,3} {member.Label} \"{socket.Setup.Name}\" <- {plug.Owner.Label}: in {socket.Enter.Depth * 100f:F1} cm, gap {(float.IsFinite(socket.Enter.Gap) ? socket.Enter.Gap * 100f : -1f):F1}";
                        var into = socket.HasIntoBody ? Vector3.Normalize(socket.WorldIntoBody) : Vector3.Zero;
                        line += $"; way in ({Cm(editor.DirectionToModel(into) * 0.01f)})";
                        if (socket.RimCount > 0 && socket.RimSaid is { } rim)
                        {
                            var apart = SurfaceMeasure.SidesApart(rim, socket.RimWorld.AsSpan(0, socket.RimCount), out var middle);
                            var off = middle - socket.WorldPos;
                            line += $"\n          edge: sides {apart * 100f:F1} cm apart; its middle is {off.Length() * 100f:F1} cm from the aim spot ({Cm(editor.DirectionToModel(off))}); {Vector3.Dot(off, into) * 100f:+0.0;-0.0} cm along the way in, {(off - into * Vector3.Dot(off, into)).Length() * 100f:F1} cm across it";
                            var (best, at) = (float.MaxValue, Vector3.Zero);
                            for (var i = 0; i < plug.Count; i++)
                            {
                                var (a, c) = (plug.ChainWorld[i], plug.ChainWorld[i + 1]);
                                var along = Vector3.Dot(middle - a, c - a) / MathF.Max((c - a).LengthSquared(), 1e-9f);
                                var near = a + (c - a) * Math.Clamp(along, 0f, 1f);
                                if (Vector3.Distance(near, middle) < best)
                                    (best, at) = (Vector3.Distance(near, middle), near);
                            }

                            line += $"\n          plug: its middle line passes {best * 100f:F1} cm from the edge's middle ({Cm(editor.DirectionToModel(at - middle))}); tip {Vector3.Distance(plug.ChainWorld[plug.Count], socket.WorldPos) * 100f:F1} cm from the aim spot";
                        }
                        else
                        {
                            line += "; no edge of the skin read for it";
                        }

                        var b = Array.IndexOf(members, member);
                        var (leftBone, rightBone) = socket.Setup.Template == PartTemplates.Anus ? ("iv_koumon_l", "iv_koumon_r") : ("iv_inshin_l", "iv_inshin_r");
                        line += $"\n          aim spot: {Vector3.Distance(socket.WorldPos, socket.BoneWorld) * 100f:F1} cm from its bone";
                        foreach (var game in (ReadOnlySpan<bool>)[true, false])
                        {
                            if (!DrawnBetween(b, k, game, leftBone, rightBone, out var drawnMiddle, out var drawnCount))
                                continue;
                            var off = drawnMiddle - socket.WorldPos;
                            line += $"\n          {(game ? "the game's" : "this build's")} drawn skin on {leftBone}/{rightBone} ({drawnCount} vertices): its middle is {off.Length() * 100f:F1} cm from the aim spot; {Vector3.Dot(off, into) * 100f:+0.0;-0.0} cm along the way in, {(off - into * Vector3.Dot(off, into)).Length() * 100f:F1} cm across it";
                            if (PlugCrosses(b, k, game, drawnMiddle, into, out var crossing, out var thick))
                                line += $"; drawn plug at that level: {thick * 100f:F1} cm thick, its middle {Vector3.Distance(crossing, drawnMiddle) * 100f:F1} cm from the drawn opening ({Cm(editor.DirectionToModel(crossing - drawnMiddle))})";
                            else
                                line += "; drawn plug: not at that level";
                        }

                        Console.WriteLine(line);
                    }
                }
            }

            Play(k, dt / 2f, 0.5f);
        }

        foreach (var member in members)
        {
            foreach (var socket in member.Sockets.Where(s => s.Found && SurfaceRules.HasEdge(s.Setup.Template)))
                Console.WriteLine($"at the end: {member.Label} \"{socket.Setup.Name}\"{(socket.Setup.Enabled ? string.Empty : " (off)")}: aim spot {Vector3.Distance(socket.WorldPos, socket.BoneWorld) * 100f:F1} cm from its bone{(socket.HasIntoBody ? $", {Vector3.Dot(socket.WorldPos - socket.BoneWorld, socket.WorldIntoBody) * 100f:+0.0;-0.0} cm along the way in" : string.Empty)}; way on inside: {string.Join(" > ", Enumerable.Range(1, Math.Max(0, socket.ChannelCount - 1)).Select(i => $"{Vector3.Distance(socket.ChannelWorld[i - 1], socket.ChannelWorld[i]) * 100f:F1}"))} cm");
        }

        foreach (var note in world.Notes.Where(n => (n.Contains("Vagina", StringComparison.Ordinal) || n.Contains("Anus", StringComparison.Ordinal)) && !n.Contains("found;", StringComparison.Ordinal)).Distinct().Take(60))
            Console.WriteLine("now: " + note);
    }
}
