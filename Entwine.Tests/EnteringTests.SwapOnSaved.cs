using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "swap-saved CACHE [scene=N] [each=N] [skip=N] [other=N] [swap] [skin] [seconds=N] [rows]": the animations for two on the bodies of a saved scene, the plug in the vagina;
    /// the anus is picked and later the vagina again, and it tells how each glide and break-in went. </summary>
    internal static int SwapOnSaved(string cache, string[] args)
    {
        // CACHE is a folder of one's own for the library's cache; "rows" tells the path frame by frame around each glide.
        int Arg(string name, int otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal)) is { } one ? int.Parse(one[(name.Length + 1)..]) : otherwise;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        using var library = AnimsPlay.Library(cache);
        var tiles = library.Tiles.Where(t => t.People == 2 && t.Adult).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
        tiles = [.. tiles.Skip(Arg("skip", 0)).Where((_, i) => i % Arg("each", 9) == 0)];
        // "name=Bed_10": only that one, its name with _ for a space.
        if (args.FirstOrDefault(a => a.StartsWith("name=", StringComparison.Ordinal)) is { } named)
            tiles = [.. library.Tiles.Where(t => t.People == 2 && t.Adult && t.Anim.Cover == named[5..].Replace('_', ' '))];
        var (reader, all, path) = (new ClipReader(), Stopwatch.StartNew(), Directory.GetDirectories(root).Order().Skip(Arg("scene", 11)).First());
        var scene = ReadScene(path);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] who = [me, Enumerable.Range(0, scene.Bodies.Count).Where(i => i != me && !scene.Bodies[i].NoAdult).Skip(Arg("other", 0)).First()];
        if (args.Contains("swap"))
            who = [who[1], who[0]];
        Console.WriteLine($"{Path.GetFileName(path)}: c{scene.Bodies[who[0]].Kind:D4} and c{scene.Bodies[who[1]].Kind:D4}, {tiles.Count} to try");
        const float Dt = 1f / 60f;
        BodySurface?[]? skins = null;
        if (args.Contains("skin"))
        {
            skins = new BodySurface?[2];
            using var first = new PlayedStage(scene, who, null, false);
            first.Step(Dt);
            for (var k = 0; k < 2; k++)
                skins[k] = SkinAsInGame(scene, first.Bodies[k], first.World.Members[k]);
        }

        var (tried, inVagina, glided, summaries) = (0, 0, 0, new List<string>());
        foreach (var tile in tiles)
        {
            if (all.Elapsed.TotalSeconds > Arg("seconds", 120))
                break;
            var (_, files) = library.FilesFor(tile, [scene.Bodies[who[0]].Kind, scene.Bodies[who[1]].Kind]);
            PlayedPart?[] parts;
            try
            {
                parts = files.Any(f => f == null) ? [] : [.. files.Select(f => OpenPart(reader, f!, true))];
            }
            catch (InvalidDataException)
            {
                continue;
            }

            if (parts is not [{ } a, { } b])
                continue;
            // The same animation twice, frame by frame alike: the second never changes its pick, so what differs between the two is what the switch does.
            using var stage = new PlayedStage(scene, who, skins, true);
            using var control = new PlayedStage(scene, who, skins, true);
            foreach (var one in new[] { stage, control })
                one.Play.Start(FittedMotion.For([new(a.Motion, a.Body, one.BonesOf(0), one.Roots[0].Scale.Y), new(b.Motion, b.Body, one.BonesOf(1), one.Roots[1].Scale.Y)])!);
            tried++;
            var members = stage.World.Members;
            void Pick(SocketPick pick, PlayedStage? also = null)
            {
                foreach (var on in also == null ? new[] { members } : new[] { members, also.World.Members })
                {
                    (on[0].Pick, on[0].PickIn) = (pick, on[1]);
                    (on[1].Pick, on[1].PickIn) = (pick, on[0]);
                }
            }

            if (!args.Contains("nopick"))
                Pick(SocketPick.Vagina, control);
            for (var k = 0; k < (int)(6f / Dt); k++)
            {
                stage.Step(Dt);
                control.Step(Dt);
            }

            // The plug that is in the other's vagina now, of either of the two.
            var plug = members.Take(2).SelectMany(m => m.Plugs).FirstOrDefault(p => !p.IsTongue && p.Target is { } socket && LinkEngine.PickOf(socket) == SocketPick.Vagina && p.Weight > 0.9f);
            if (plug?.Target is not { } vagina || vagina.Owner.Sockets.FirstOrDefault(s => s.Setup.Enabled && s.Found && LinkEngine.PickOf(s) == SocketPick.Anus) is not { } anus)
            {
                var plugs = string.Join(", ", members.Take(2).SelectMany(m => m.Plugs).Where(p => p.Setup.Template == PartTemplates.Plug).Select(p => $"{p.Owner.Label} \"{p.Setup.Name}\" {(p.Found ? "found" : p.Problem)} in {p.Target?.Owner.Label} {p.Target?.Setup.Name ?? "nothing"} at {p.Weight:F2}, "
                    + FormattableString.Invariant($"nearest {p.Nearest?.Owner.Label} {p.Nearest?.Setup.Name} {p.NearestDistance * 100f:F0} cm at {p.NearestAngle:F0} deg, reach {p.ReachWorld * 100f:F0} cm{(p.Owner.Setup.Adult ? "" : ", not adult")}")));
                var sockets = string.Join(", ", members.Take(2).SelectMany(m => m.Sockets).Select(s => $"{s.Owner.Label} {s.Setup.Name} ({LinkEngine.PickOf(s)}, {(s.Setup.Enabled ? "on" : "off")}, {(s.Found ? "found" : s.Problem)})"));
                Console.WriteLine($"  {tile.Anim.Cover}: never in a vagina with an anus beside it; plugs: {plugs}; sockets: {sockets}");
                continue;
            }

            inVagina++;
            var line = $"  {tile.Anim.Cover}: {plug.Owner.Label} in {vagina.Owner.Label}, openings {Vector3.Distance(vagina.WorldPos, anus.WorldPos) * 100f:F1} cm apart";
            var (owner, index) = (members.IndexOf(plug.Owner), plug.Owner.Plugs.IndexOf(plug));
            var twin = (control, control.World.Members[owner].Plugs[index]);
            var strokes = Measured(stage, plug, Dt, 6f, null, anus, vagina, control: twin);
            var over = Measured(stage, plug, Dt, 6f, () => Pick(SocketPick.Anus), anus, vagina, args.Contains("rows"), twin);
            var back = Measured(stage, plug, Dt, 6f, () => Pick(SocketPick.Vagina), vagina, anus, args.Contains("rows"), twin);
            glided += over.Began >= 0f ? 1 : 0;
            Console.WriteLine(line);
            Console.WriteLine($"    strokes alone, 6 s: {strokes.Low * 100f:F1} to {strokes.High * 100f:F1} cm in; against its base the chain at most {strokes.ElseFastest:F2} m/s, its pace changing by at most {strokes.ElseKick:F1} m/s each second ({strokes.Where}); "
                              + $"strength never under {strokes.Least * 100f:F0} %; openings change at most {strokes.OpenPace:F2} a second");
            Console.WriteLine($"    the twin without a switch, over the same 6 s: {strokes.Twin}");
            foreach (var (what, run) in new[] { ("to the anus", over), ("back to the vagina", back) })
                Console.WriteLine($"    {what}: {run.Told}\n      against the same animation without the switch: {run.Twin}\n"
                                  + $"      waited {run.Began:F2} s; at the start {run.DepthAt * 100f:F1} cm in, over in {run.GlideFor:F2} s; against its base, gliding: at most {run.Fastest:F2} m/s and a change of pace of {run.Kick:F1} m/s each second ({run.GlideWhere}); "
                                  + $"the rest of the 6 s {run.ElseFastest:F2} m/s and {run.ElseKick:F1} ({run.Where}); strength never under {run.Least * 100f:F0} %; openings change at most {run.OpenPace:F2} a second; "
                                  + $"where it meets the body (from the one it leaves / to the one it goes into): {run.Path}; {run.Broke}");
            summaries.Add($"{tile.Anim.Cover}: waits {over.Began:F2} s, glides {over.GlideFor:F2} s at {over.DepthAt * 100f:F1} cm in; the switch itself {over.Twin}; "
                          + $"back: waits {back.Began:F2} s, glides {back.GlideFor:F2} s; {back.Twin}");
        }

        Console.WriteLine($"{tried} tried, {inVagina} in a vagina, {glided} glided over; {all.Elapsed.TotalSeconds:F0} s");
        foreach (var summary in summaries)
            Console.WriteLine($"  {summary}");
        return 0;
    }

    /// <summary> What the plug did over some seconds of the animation, after <paramref name="act"/>: see <see cref="SwapOnSaved"/>. The fastest and the largest change of pace are of its
    /// chain against its own base (so the hips' own thrusts count for nothing), while it glides and the rest of the time. </summary>
    private sealed record SwapMeasure(float Began, float GlideFor, float DepthAt, float Low, float High, float Fastest, float Kick, float Least, float OpenPace, string Path, string Told, string Broke,
        float ElseFastest = 0f, float ElseKick = 0f, string Where = "", string GlideWhere = "", string Twin = "");

    /// <summary> "control": the same animation on a stage of its own, stepped alike with no switch, and its plug: what differs between the two chains, against their bases, is the switch's. </summary>
    private static SwapMeasure Measured(PlayedStage stage, PlugState plug, float dt, float seconds, Action? act, SocketState? to = null, SocketState? from = null, bool rows = false,
        (PlayedStage Stage, PlugState Plug)? control = null)
    {
        var notes = stage.World.Notes.Count;
        act?.Invoke();
        var n = plug.Count + 1;
        string Tip(PlugSolver solver)
        {
            var at = (solver.TipEnd - solver.Bones[0].Pos) * (plug.Owner.Editor?.WorldPerModel ?? 1f) * 100f;
            return FormattableString.Invariant($"{at.X:F1} {at.Y:F1} {at.Z:F1}");
        }

        Vector3 Apart(int i) => plug.ChainWorld[i] - plug.ChainWorld[0] - (control!.Value.Plug.ChainWorld[i] - control.Value.Plug.ChainWorld[0]);
        var (apartWas, apartStep, apartHad) = (new Vector3[n], new Vector3[n], 0);
        var (apartMost, apartFastest, apartKick, apartWhere) = (0f, 0f, 0f, string.Empty);
        if (control != null)
        {
            for (var i = 0; i < n; i++)
                apartWas[i] = Apart(i);
        }
        var (time, began, ended, depthAt, low, high, least, fastest, kick, openPace) = (0f, -1f, -1f, float.NaN, float.MaxValue, float.MinValue, 1f, 0f, 0f, 0f);
        var (elseFastest, elseKick, where, glideWhere) = (0f, 0f, string.Empty, string.Empty);
        var (was, step, had) = (plug.ChainWorld.Take(plug.Count + 1).Select(p => p - plug.ChainWorld[0]).ToArray(), new Vector3[plug.Count + 1], false);
        var (openTo, openFrom) = (to?.Enter.Open ?? 0f, from?.Enter.Open ?? 0f);
        var path = new List<string>();
        var (broke, tight) = ("no break-in", float.NaN);
        while (time < seconds)
        {
            stage.Step(dt);
            control?.Stage.Step(dt);
            time += dt;
            if (control != null && control.Value.Plug.Count + 1 == n)
            {
                var (framePace, frameKick, frameBone) = (0f, 0f, -1);
                for (var i = 0; i < n; i++)
                {
                    var apart = Apart(i);
                    var moved = apart - apartWas[i];
                    var (pace, change) = (moved.Length() / dt, apartHad > 0 ? (moved - apartStep[i]).Length() / (dt * dt) : 0f);
                    apartMost = MathF.Max(apartMost, apart.Length());
                    apartFastest = MathF.Max(apartFastest, pace);
                    if (change > apartKick)
                        (apartKick, apartWhere) = (change, FormattableString.Invariant($"{time:F2} s bone {i}, {LinkEngine.Glided(plug) * 100f:F0} % over, {plug.Depth * 100f:F1} cm in"));
                    if (change > frameKick)
                        (framePace, frameKick, frameBone) = (pace, change, i);
                    (apartStep[i], apartWas[i]) = (moved, apart);
                }

                apartHad++;
                if (rows && act != null && (plug.SwapFrom != null || time < 0.6f))
                    Console.WriteLine(FormattableString.Invariant($"      {time:F3} s {(plug.SwapFrom != null ? LinkEngine.Glided(plug) * 100f : -1f):F0} % over, {plug.Target?.Setup.Name} w {plug.Weight:F2} {plug.Depth * 100f:F1} cm in ")
                        + FormattableString.Invariant($"(twin {control.Value.Plug.Depth * 100f:F1}); apart most {Enumerable.Range(0, n).Max(k => apartWas[k].Length()) * 100f:F2} cm, bone {frameBone} moving {framePace:F2} m/s, kick {frameKick:F1}")
                        + (plug.SwapFrom != null ? FormattableString.Invariant($"; into: tip {Tip(plug.Solver)}, engage {plug.Solver.Engage:F2}{(plug.Solver.BendLimited ? " bend-limited" : "")}; leaving: tip {Tip(plug.SwapSolver)}, engage {plug.SwapSolver.Engage:F2}{(plug.SwapSolver.BendLimited ? " bend-limited" : "")}; free {plug.FreeShown}") : string.Empty));
            }
            if (act == null || began < 0f)
                (low, high) = (MathF.Min(low, plug.Depth), MathF.Max(high, plug.Depth));
            least = MathF.Min(least, plug.Weight);
            var gliding = plug.SwapFrom != null || (ended >= 0f && time - ended < 2f * dt);
            for (var i = 0; i <= plug.Count; i++)
            {
                var at = plug.ChainWorld[i] - plug.ChainWorld[0];
                var moved = at - was[i];
                var (pace, change) = (moved.Length() / dt, had ? (moved - step[i]).Length() / (dt * dt) : 0f);
                if (gliding && change > kick)
                    (fastest, kick, glideWhere) = (MathF.Max(fastest, pace), change, FormattableString.Invariant($"{time:F2} s bone {i}, {LinkEngine.Glided(plug) * 100f:F0} % over, {plug.Depth * 100f:F1} cm in"));
                else if (gliding)
                    fastest = MathF.Max(fastest, pace);
                else if (change > elseKick)
                    (elseFastest, elseKick, where) = (MathF.Max(elseFastest, pace), change, FormattableString.Invariant($"{time:F2} s bone {i}, {plug.Target?.Setup.Name} at {plug.Weight:F2}, {plug.Depth * 100f:F1} cm in"));
                else
                    elseFastest = MathF.Max(elseFastest, pace);
                (step[i], was[i]) = (moved, at);
            }

            had = true;
            if (to != null && from != null)
            {
                openPace = MathF.Max(openPace, MathF.Max(MathF.Abs(to.Enter.Open - openTo), MathF.Abs(from.Enter.Open - openFrom)) / dt);
                (openTo, openFrom) = (to.Enter.Open, from.Enter.Open);
            }

            if (to != null && from != null && act != null)
            {
                if (began < 0f && plug.SwapFrom != null)
                    (began, depthAt) = (time - dt, plug.Depth);
                if (began >= 0f && ended < 0f && plug.SwapFrom == null)
                    ended = time;

                // Where it meets the body, against the two openings, every tenth of a second from a little before the glide to a little after it.
                var near = began >= 0f && (ended < 0f || time - ended < 0.6f);
                if (near && ((int)MathF.Round(time / dt) % 6 == 0 || rows))
                    path.Add(FormattableString.Invariant($"{time:F2} s {Vector3.Distance(plug.SocketWorld, from.WorldPos) * 100f:F1}/{Vector3.Distance(plug.SocketWorld, to.WorldPos) * 100f:F1} cm, {plug.Depth * 100f:F1} in, open {from.Enter.Open:F2}/{to.Enter.Open:F2}"));
                if (ReferenceEquals(plug.BreakIn, to) && float.IsNaN(tight))
                    tight = to.Enter.Open;
                if (plug.BreakGave && broke == "no break-in")
                    broke = FormattableString.Invariant($"tight at first ({tight:F2} open), it gave way {time - began:F2} s after the glide began");
            }
        }

        if (to != null && broke != "no break-in")
            broke += FormattableString.Invariant($", open {to.Enter.Open:F2} by the end");
        var told = string.Join(" | ", stage.World.Notes.Skip(notes).Where(n => n.Contains("glides", StringComparison.Ordinal) || n.Contains("out and in", StringComparison.Ordinal)));
        var twin = control == null ? string.Empty
            : FormattableString.Invariant($"the chains at most {apartMost * 100f:F1} cm apart, that moving at most {apartFastest:F2} m/s and changing its pace by at most {apartKick:F1} m/s each second ({apartWhere})");
        return new SwapMeasure(began, ended >= 0f ? ended - began : -1f, depthAt, low, high, fastest, kick, least, openPace, string.Join("; ", path), told.Length > 0 ? told : "no glide", broke,
            elseFastest, elseKick, where, glideWhere, twin);
    }
}
