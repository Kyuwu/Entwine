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
    /// <summary> "anims-keptout FOLDER [each=N] [skip=N] [scene=N] [other=N] [first] [seconds=N] [name=TEXT] [go] [trace]": the animations for two on the bodies of a saved scene, standing still
    /// at the moment they wait outside at, with the plug kept out: how deep the pose has it there and where in the animation it is least deep, how far it is turned at its root and which way,
    /// how sharply it bends and how deep its line is under the other's real skin. With "go" the animation goes on meanwhile; with "trace" every tenth of a second is said. </summary>
    internal static int AnimsKeptOut(string folder, string[] args)
    {
        string Word(string name) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..] ?? string.Empty;
        int Arg(string name, int otherwise) => Word(name) is { Length: > 0 } one ? int.Parse(one) : otherwise;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        using var library = AnimsPlay.Library(folder);
        var tiles = library.Tiles.Where(t => t.People == 2 && t.Adult).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
        var named = Word("name").Split(',', StringSplitOptions.RemoveEmptyEntries);
        tiles = named.Length > 0 ? [.. tiles.Where(t => named.Any(n => string.Equals(t.Anim.Cover, n.Replace('_', ' '), StringComparison.OrdinalIgnoreCase)))]
            : [.. tiles.Skip(Arg("skip", 0)).Where((_, i) => i % Arg("each", 9) == 0)];
        var (reader, all, path) = (new ClipReader(), Stopwatch.StartNew(), Directory.GetDirectories(root).Order().Skip(Arg("scene", 11)).First());
        var scene = ReadScene(path);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] who = [me, Enumerable.Range(0, scene.Bodies.Count).Where(i => i != me && !scene.Bodies[i].NoAdult).Skip(Arg("other", 0)).First()];
        // The user is the second of the two unless "first" says otherwise: as the plugin has it, the user's body first and which part each plays beside it.
        int[] plays = args.Contains("first") ? [0, 1] : [1, 0];
        var goes = args.Contains("go");
        Console.WriteLine($"{Path.GetFileName(path)}: c{scene.Bodies[who[0]].Kind:D4} and c{scene.Bodies[who[1]].Kind:D4}, {tiles.Count} to try{(goes ? ", going on" : ", standing still")}");

        var skins = new BodySurface?[2];
        using (var first = new PlayedStage(scene, who, null, false))
        {
            first.Step(1f / 60f);
            for (var b = 0; b < 2; b++)
                skins[b] = SkinAsInGame(scene, first.Bodies[b], first.World.Members[b]);
        }

        const float Dt = 1f / 60f;
        var rows = new List<(float Pose, float Bend, float Under, float Root)>();
        long stamp = 1L << 40;
        foreach (var tile in tiles)
        {
            if (all.Elapsed.TotalSeconds > Arg("seconds", 90))
                break;
            using var stage = new PlayedStage(scene, who, skins, true) { Thrust = new LastThrust() };
            AnimBody[] bodies = [new(stage.BonesOf(0), stage.Roots[0].Scale.Y, true), new(stage.BonesOf(1), stage.Roots[1].Scale.Y, true)];
            if (AnimCast.Open(library, tile, bodies, plays, AnimsClipWord.Dressed, out var why) is not { } cast)
            {
                Console.WriteLine($"  {tile.Anim.Cover}: cannot be played ({why})");
                continue;
            }

            if (OutMoment.Of(cast, bodies) is not { } at)
            {
                Console.WriteLine($"  {tile.Anim.Cover}: never stands still outside");
                continue;
            }

            stage.Play.Start(cast);
            // By itself first: who of the two gives, how deep it usually is, and where in it the pose has it least deep.
            var usual = float.MinValue;
            var (least, leastAt, looked) = (float.MaxValue, 0f, MathF.Max(3f, MathF.Min(cast.Max(c => c.Motion.Duration), 12f)));
            var series = args.Contains("far") && cast is [var one, var two] ? OutMoment.Far(one, bodies[0], two, bodies[1]) : null;
            var line = new System.Text.StringBuilder();
            for (var t = 0f; t < looked; t += Dt)
            {
                stage.Step(Dt);
                if (float.IsFinite(stage.Plugged))
                    usual = MathF.Max(usual, stage.Plugged);
                if (float.IsFinite(stage.Deep) && stage.Deep < least)
                    (least, leastAt) = (stage.Deep, (float)stage.Play.Clock);
                // The hips' distance the moment is picked by, beside how deep the pose really has it: every fifth of a second.
                if (series != null && (int)(t * 60f + 0.5f) % 12 == 0 && (int)(stage.Play.Clock * OutMoment.PerSecond) is var s && s >= 0 && s < series.Length)
                    line.Append(FormattableString.Invariant($" {stage.Play.Clock:F1}:{series[s] * 100f:F0}/{(float.IsFinite(stage.Deep) ? stage.Deep * 100f : -99f):F0}"));
            }

            if (series != null)
                Console.WriteLine($"    hips apart / in, cm, by the second:{line}");

            var gives = stage.FirstGives ? 0 : 1;
            var (giver, taker) = (stage.World.Members[gives], stage.World.Members[1 - gives]);
            if (giver.Plugs.FirstOrDefault(p => p.Found && !p.IsTongue) is not { } plug)
            {
                Console.WriteLine($"  {tile.Anim.Cover}: nothing that goes in");
                continue;
            }

            // The plug's line as it is drawn, in the world: its joints and its end.
            Vector3[] Line()
            {
                var editor = stage.World.Editors[gives];
                var points = new List<Vector3>();
                // As the engine's own look at the body has them: the body as it is drawn stands where the game has it, and the animation may have it elsewhere.
                for (var i = 0; i < plug.Count; i++)
                    points.Add(editor.ToWorld(BodyFrame.At(editor, plug.Names[i], out var at) ? at : stage.Fakes[gives].Now(plug.Names[i]).Pos));
                if (points.Count >= 2)
                    points.Add(points[^1] + (points[^1] - points[^2]) * MathF.Max(plug.Setup.TipLength, 0f));
                return [.. points];
            }

            if (!goes)
                (stage.HoldAt, stage.Waits) = (at, true);
            Vector3[] was = [];
            stage.World.AfterStep = () => was = Line();
            for (var t = 0f; t < 0.6f; t += Dt)
                stage.Step(Dt);
            stage.World.AfterStep = null;
            var (pose, solved) = (stage.Deep, stage.Plugged);
            var length = 0f;
            for (var i = 0; i + 1 < was.Length; i++)
                length += Vector3.Distance(was[i], was[i + 1]);

            giver.KeepOut = taker;
            var (bend, under, turned, worstAt, clock) = (0f, -1f, 0f, 0f, 0f);
            var (tipOff, own, aside) = (float.NaN, 0f, 0f);
            var said = string.Empty;
            // After the engine has written, while the bodies can still be read.
            stage.World.AfterStep = () =>
            {
                if (clock < (args.Contains("trace") ? 0f : 1.2f))
                    return;

                var t = clock;
                var now = Line();
                var sharpest = 0f;
                for (var i = 1; i + 1 < now.Length; i++)
                    sharpest = MathF.Max(sharpest, Angle(now[i] - now[i - 1], now[i + 1] - now[i]));
                // How deep its line is under the other's skin, walked out from its root: deep in a body no skin is near, and there it is still under it.
                var (deepest, inside) = (-1f, false);
                if (taker.Touch is { } skin && stage.World.Editors[1 - gives] is { } body && skin.Begin(body, stamp++))
                {
                    for (var i = 0; i + 1 < now.Length; i++)
                    {
                        for (var k = i == 0 ? 1 : 0; k <= 3; k++)
                        {
                            var off = skin.Off(Vector3.Lerp(now[i], now[i + 1], k / 3f), LinkEngine.RestSkips);
                            if (float.IsNaN(off))
                                off = inside ? -TouchSkin.Reach * skin.Size : TouchSkin.Reach * skin.Size;
                            else
                                inside = off < 0f;
                            deepest = MathF.Max(deepest, -off);
                            if (i + 2 == now.Length && k == 3)
                                tipOff = off;
                        }
                    }
                }

                // As the animation alone has it: how far each of its joints, and its end, is off the other's skin.
                if (args.Contains("trace") && (int)(t * 60f + 0.5f) % 30 == 0 && taker.Touch is { } seen && stage.World.Editors[gives] is { } own1)
                {
                    var posed = new List<string>();
                    for (var i = 0; i < plug.Count; i++)
                        posed.Add(FormattableString.Invariant($"{seen.Off(own1.ToWorld(plug.Rest[i].Pos), LinkEngine.RestSkips) * 100f:F1}"));
                    posed.Add(FormattableString.Invariant($"{seen.Off(own1.ToWorld(plug.Rest[plug.Count - 1].Pos + (plug.Rest[plug.Count - 1].Pos - plug.Rest[plug.Count - 2].Pos) * MathF.Max(plug.Setup.TipLength, 0f)), LinkEngine.RestSkips) * 100f:F1}"));
                    var shownOff = new List<string>();
                    foreach (var point in now)
                        shownOff.Add(FormattableString.Invariant($"{seen.Off(point, LinkEngine.RestSkips) * 100f:F1}"));
                    Console.WriteLine($"      as posed, off the skin at each joint, cm: {string.Join(" ", posed)}; as shown: {string.Join(" ", shownOff)}");
                }

                if (args.Contains("trace") && (int)(t * 60f + 0.5f) % 6 == 0)
                    Console.WriteLine(FormattableString.Invariant($"    {t:F2} s: turned {plug.OutSwing * 180f / MathF.PI:F0} ({plug.OutTurnPick}), under {deepest * 100f:F1}, tip off {tipOff * 100f:F1}, lying {plug.OutLies * 100f:F1}, shown {plug.OutWeight:F2}"));
                // And how sharply the animation itself has it bend, before anything here moves it.
                for (var i = 1; i + 1 < plug.Count; i++)
                    own = MathF.Max(own, Angle(plug.Rest[i].Pos - plug.Rest[i - 1].Pos, plug.Rest[i + 1].Pos - plug.Rest[i].Pos));

                var atRoot = now.Length >= 2 && was.Length >= 2 ? Angle(was[1] - was[0], now[1] - now[0]) : 0f;
                // Which way it is turned, by the other body: how much of that is to its side rather than up, down, to its front or its back.
                if (now.Length >= 2 && stage.World.Editors[gives] is { } mine && stage.World.Editors[1 - gives] is { } theirs && plug.OutRests && plug.OutSwing > 0.05f && plug.Count >= 2)
                {
                    var posed = Vector3.Normalize(mine.DirectionToWorld(plug.Rest[plug.Count - 1].Pos - plug.Rest[0].Pos));
                    var shown = Vector3.Normalize(now[^1] - now[0]);
                    var turns = shown - posed * Vector3.Dot(shown, posed);
                    if (turns.LengthSquared() > 1e-8f)
                        aside = MathF.Abs(Vector3.Dot(Vector3.Normalize(turns), Vector3.Normalize(theirs.DirectionToWorld(BodyFrame.Of(theirs).Side))));
                }

                if (sharpest > bend || deepest > under)
                    (worstAt, said) = (t, $"beside {plug.OutOf?.Setup.Name ?? "nothing"}, side {plug.OutSide}, shown {plug.OutWeight:F2}{(plug.OutOnSkin ? ", on the skin" : plug.OutSolved ? ", by the bones" : ", not laid")}, {plug.OutLies * 100f:F1} lying");
                (bend, under, turned) = (MathF.Max(bend, sharpest), MathF.Max(under, deepest), MathF.Max(turned, plug.OutRests || plug.OutStraight ? plug.OutSwing * 180f / MathF.PI : atRoot));
            };
            for (clock = 0f; clock < (goes ? 6f : 2.5f); clock += Dt)
                stage.Step(Dt);
            stage.World.AfterStep = null;

            rows.Add((pose * 100f, bend, under * 100f, turned));
            Console.WriteLine(FormattableString.Invariant($"  {tile.Anim.Cover}: at {at:F2} s the pose has it {pose * 100f:F1} cm in (least in all of it {(least < float.MaxValue ? least * 100f : float.NaN):F1} at {leastAt:F2} s; solved {solved * 100f:F1}, usually up to {usual * 100f:F1}) of {length * 100f:F1}; kept out: sharpest bend {bend:F0} deg (the animation's own {own:F0}), turned {turned:F0} deg at its root (way {plug.OutTurnPick}, {aside:F2} to the side), its line {under * 100f:F1} cm under the skin at the most, its tip {tipOff * 100f:F1} cm off it ({said})"));
        }

        if (rows.Count > 0)
        {
            string Say(Func<(float Pose, float Bend, float Under, float Root), float> of) => FormattableString.Invariant($"{AnimsClipWord.At(rows.Select(r => (double)of(r)).ToList(), 0.1):F1} at 10 in 100, {AnimsClipWord.Mid(rows.Select(r => (double)of(r)).ToList()):F1} in the middle, {AnimsClipWord.At(rows.Select(r => (double)of(r)).ToList(), 0.9):F1} at 90, {rows.Max(of):F1} most");
            Console.WriteLine($"{rows.Count} tried in {all.Elapsed.TotalSeconds:F0} s");
            Console.WriteLine($"in by the pose, cm: {Say(r => r.Pose)}");
            Console.WriteLine($"sharpest bend, degrees: {Say(r => r.Bend)}; over 40: {rows.Count(r => r.Bend > 40f)}");
            Console.WriteLine($"turned at its root, degrees: {Say(r => r.Root)}; over 45: {rows.Count(r => r.Root > 45f)}");
            Console.WriteLine($"its line under the skin, cm: {Say(r => r.Under)}; under at all: {rows.Count(r => r.Under > 0f)}");
        }

        return 0;

        static float Angle(Vector3 one, Vector3 two)
            => one.LengthSquared() < 1e-12f || two.LengthSquared() < 1e-12f ? 0f : MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(one), Vector3.Normalize(two)), -1f, 1f)) * 180f / MathF.PI;
    }
}
