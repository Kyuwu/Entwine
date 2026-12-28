using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "anims-thrust FOLDER [each=N] [skip=N] [scene=N] [other=N] [swap] [seconds=N] [out] [rest] [skin]": the last thrust toward a climax in the animations for two, on the bodies of a saved scene,
    /// with the engine on top. "rest": and the rest after it, a quarter of a minute of it: how far what is in goes back and in again, turn by turn. "skin": with the bodies' real skins. </summary>
    internal static int AnimsThrust(string folder, string[] args)
    {
        int Arg(string name, int otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal)) is { } one ? int.Parse(one[(name.Length + 1)..]) : otherwise;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        using var library = AnimsPlay.Library(folder);
        var outside = args.Contains("out");
        // "every" with "one": every frame of it, with what the last thrust knows.
        var every = args.Contains("every");
        var tiles = library.Tiles.Where(t => t.People == 2 && t.Adult).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
        tiles = [.. tiles.Skip(Arg("skip", 0)).Where((_, i) => i % Arg("each", 9) == 0)];
        // "one=N": only the N-th of them, with every other frame of it written out.
        var one = Arg("one", -1);
        if (one >= 0)
            tiles = [.. tiles.Skip(one).Take(1)];
        var (reader, all, path) = (new ClipReader(), Stopwatch.StartNew(), Directory.GetDirectories(root).Order().Skip(Arg("scene", 3)).First());
        var scene = ReadScene(path);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] who = [me, Enumerable.Range(0, scene.Bodies.Count).Where(i => i != me && !scene.Bodies[i].NoAdult).Skip(Arg("other", 0)).First()];
        // The parts the other way round: whoever of the two really has what goes in is not said by the scene.
        if (args.Contains("swap"))
            who = [who[1], who[0]];
        Console.WriteLine($"{Path.GetFileName(path)}: c{scene.Bodies[who[0]].Kind:D4} and c{scene.Bodies[who[1]].Kind:D4}, {tiles.Count} to try{(outside ? ", pulled out" : "")}");
        const float Dt = 1f / 60f;
        var (rest, skins) = (args.Contains("rest"), (BodySurface?[]?)null);
        if (args.Contains("skin"))
        {
            skins = new BodySurface?[2];
            using var first = new PlayedStage(scene, who, null, false);
            first.Step(Dt);
            for (var k = 0; k < 2; k++)
                skins[k] = SkinAsInGame(scene, first.Bodies[k], first.World.Members[k]);
        }

        var rests = new List<(float Shown, float Plug, float Pose, float Least)>();
        var (tried, joined, known, unread, shallow, byRound) = (0, 0, 0, 0, 0, 0);
        // How often it said that it landed, how often the engine told the hit of that stroke (as it landed, or as it came to rest just before), and how often it told a second
        // hard one in the second after. And how long before the climax the hit was told, at the most.
        var (landings, hitThen, hitTwice, hitEarly) = (0, 0, 0, 0f);
        var rows = new List<(float Off, float Stays, float Jerk, float Alive, float Fast, float After, float PoseOff)>();
        foreach (var tile in tiles)
        {
            if (all.Elapsed.TotalSeconds > Arg("seconds", 55))
                break;
            var (_, files) = library.FilesFor(tile, [scene.Bodies[who[0]].Kind, scene.Bodies[who[1]].Kind]);
            PlayedPart?[] parts;
            try
            {
                parts = files.Any(f => f == null) ? [] : [.. files.Select(f => OpenPart(reader, f!, true))];
            }
            catch (InvalidDataException)
            {
                // Too long to be sent to a pair, which is how this reads them.
                unread++;
                continue;
            }

            if (parts is not [{ } a, { } b])
                continue;
            using var stage = new PlayedStage(scene, who, skins, true) { Thrust = new LastThrust() };
            var cast = FittedMotion.For([new(a.Motion, a.Body, stage.BonesOf(0), stage.Roots[0].Scale.Y), new(b.Motion, b.Body, stage.BonesOf(1), stage.Roots[1].Scale.Y)])!;
            stage.Play.Start(cast);
            tried++;
            // Knees and elbows as well: they bend while hands and feet are held, and a snap there is seen at the hands and feet not at all.
            var spots = new[] { "j_kosi", "j_sebo_c", "j_kao", "j_te_l", "j_te_r", "j_asi_d_l", "j_asi_d_r", "j_asi_b_l", "j_asi_b_r", "j_ude_b_l", "j_ude_b_r" };
            Vector3[] last = [], before = [];
            float sudden = 0f, step = 0f;
            var frame = 0;
            void Go(string? says = null)
            {
                stage.Step(Dt);
                if (one >= 0 && says != null && (every || frame++ % 2 == 0))
                    Console.WriteLine($"    {says} clock {stage.Play.Clock:F3} deep {stage.Plugged * 100f:F1} pose {stage.Deep * 100f:F1} {(stage.Thrust.On ? "on" : "--")}{(stage.Thrust.WayInBegins ? " WAY-IN" : "")} clears {stage.Thrust.Clears * 100f:F1} step {step * 1000f:F0} jerk {sudden * 1000f:F0}{(every ? " | " + stage.Thrust.Tells : "")}");
                var now = Enumerable.Range(0, 2).SelectMany(k => spots.Select(s => stage.Fakes[k].Now(s, 0).Pos)).ToArray();
                step = last.Length == 0 ? 0f : now.Zip(last, Vector3.Distance).Max();
                sudden = before.Length == 0 ? 0f : now.Select((p, i) => (p - 2f * last[i] + before[i]).Length()).Max();
                (before, last) = (last, now);
            }

            // The same two in the same animation on a stage of their own, going by itself up to a moment of it: how suddenly they move and how deep the pose has the plug, moment by moment.
            // The first seconds of an animation say little of what it does further on, and many go round only after half a minute.
            List<(double Clock, float Jerk, float Pose)> Own(double till)
            {
                using var free = new PlayedStage(scene, who, null, true) { Thrust = new LastThrust() };
                free.Play.Start(FittedMotion.For([new(a.Motion, a.Body, free.BonesOf(0), free.Roots[0].Scale.Y), new(b.Motion, b.Body, free.BonesOf(1), free.Roots[1].Scale.Y)])!);
                var own = new List<(double, float, float)>();
                Vector3[] ownLast = [], ownBefore = [];
                while (free.Play.Clock < till && own.Count < 60 * 45)
                {
                    free.Step(Dt);
                    var now = Enumerable.Range(0, 2).SelectMany(k => spots.Select(s => free.Fakes[k].Now(s, 0).Pos)).ToArray();
                    own.Add((free.Play.Clock, ownBefore.Length == 0 ? 0f : now.Select((p, i) => (p - 2f * ownLast[i] + ownBefore[i]).Length()).Max(), free.Deep));
                    (ownBefore, ownLast) = (ownLast, now);
                }

                return own;
            }

            // How hard a stroke the engine told in its last step, of the one in the other; 0 for none.
            float Hit() => stage.World.Members.SelectMany(m => m.Sockets).Select(k => k.Enter.Hit).DefaultIfEmpty(0f).Max();

            void Outs(bool on)
            {
                stage.World.Members[0].KeepOut = on && stage.FirstGives ? stage.World.Members[1] : null;
                stage.World.Members[1].KeepOut = on && !stage.FirstGives ? stage.World.Members[0] : null;
            }

            var (usualDeep, usualJerk, usualFast, seen, usualPose) = (float.MinValue, 0f, 0f, 0, float.MinValue);
            // "usual=N" with "one": so long as it is by itself first, to see what is the animation's own further on.
            var usualFor = one >= 0 ? Arg("usual", 10) : 10;
            for (var t = 0f; t < usualFor; t += Dt)
            {
                Go(t > usualFor - 1.5f ? "usual" : null);
                if (t < 2f)
                    continue;
                if (one >= 0 && sudden > usualJerk && t > 4f)
                    Console.WriteLine($"    USUALLY {t:F2} clock {stage.Play.Clock:F3} jerk {sudden * 1000f:F1}");
                (usualJerk, usualFast) = (MathF.Max(usualJerk, sudden), MathF.Max(usualFast, step));
                if (float.IsFinite(stage.Plugged))
                    (usualDeep, seen, usualPose) = (MathF.Max(usualDeep, stage.Plugged), seen + 1, MathF.Max(usualPose, stage.Deep));
            }

            // "still" with "one": a stroke moment by moment with the animation standing still at each, against how deep it reads as it goes by.
            if (one >= 0 && args.Contains("still"))
            {
                for (var k = 0; k < 80; k++)
                {
                    stage.Speed = 1f;
                    stage.Step(Dt);
                    var (passing, posePassing) = (stage.Plugged, stage.Deep);
                    stage.Speed = 0f;
                    for (var w = 0; w < 30; w++)
                        stage.Step(Dt);
                    Console.WriteLine($"    still clock {stage.Play.Clock:F3} deep {stage.Plugged * 100f:F1} (in passing {passing * 100f:F1}) pose {stage.Deep * 100f:F1} (in passing {posePassing * 100f:F1})");
                }

                stage.Speed = 1f;
                continue;
            }

            // Nothing of the one is in the other, or only for a moment: no stroke to end on.
            if (seen < 200 || usualDeep < 0.01f)
            {
                shallow += seen >= 200 ? 1 : 0;
                continue;
            }

            joined++;
            var (began, strokeDeep, goesBy) = (-1f, float.MinValue, "");
            var (hitBefore, hitBeforeAt) = (0f, 0f);
            var (jerk, fast, atStart, least, back, poseAt) = (0f, 0f, float.NaN, float.MaxValue, float.MaxValue, float.NaN);
            var (clockAt, strokeFor) = (0.0, 0.0);
            for (var t = 6f; t > 0.5f * Dt; t -= Dt)
            {
                if (t > 2.4f && t < 4.2f && float.IsFinite(stage.Plugged))
                    strokeDeep = MathF.Max(strokeDeep, stage.Plugged);
                stage.Cue = new StrokeCue(true, t, PullOut: outside);
                Outs(outside && t <= IntimateState.PullOutLead);
                Go($"till {t:F2}");
                if (stage.Thrust.On && began < 0f)
                {
                    goesBy = stage.Thrust.ByRound ? "round" : "pace";
                    byRound += goesBy == "round" ? 1 : 0;
                    if (one >= 0)
                        Console.WriteLine($"    BEGINS round {stage.Play.Round:F3} {stage.Thrust.Tells}");
                }

                if (stage.Thrust.On)
                    (began, jerk, fast, back) = (began < 0f ? t : began, MathF.Max(jerk, sudden), MathF.Max(fast, step), float.IsFinite(stage.Plugged) ? MathF.Min(back, stage.Plugged) : back);
                // The stroke it ends on comes to rest, and the engine may tell its hit there, a moment before the climax: the last one told on its way in.
                if (stage.Thrust.On && t < 0.6f && Hit() is > 0f and var hard)
                    (hitBefore, hitBeforeAt) = (hard, t);
            }

            if (began < 0f)
            {
                Console.WriteLine($"  {tile.Anim.Cover}: joined, deep {usualDeep * 100f:F1} cm, no stroke known");
                continue;
            }

            known++;
            var (low, high) = (Enumerable.Repeat(new Vector3(float.MaxValue), 14).ToArray(), Enumerable.Repeat(new Vector3(float.MinValue), 14).ToArray());
            var (landedAt, hitAs, hitLater) = (float.NaN, 0f, 0f);
            for (var t = 0f; t < Climax.ClimaxFor; t += Dt)
            {
                stage.Cue = new StrokeCue(On: true, Since: t, PullOut: outside);
                Outs(outside);
                Go(t < 1.2f ? $"since {t:F2}" : null);
                (jerk, fast) = (MathF.Max(jerk, sudden), MathF.Max(fast, step));
                if (stage.Thrust.Lands)
                    (landedAt, hitAs) = (t, Hit());
                else if (t > landedAt && t < landedAt + 1f)
                    hitLater = MathF.Max(hitLater, Hit());
                if (t is > 0.05f and < 0.12f)
                {
                    (atStart, poseAt) = (float.IsNaN(atStart) ? stage.Plugged : MathF.Max(atStart, stage.Plugged), float.IsNaN(poseAt) ? stage.Deep : MathF.Max(poseAt, stage.Deep));
                    // Where it is held, and how long the stroke it ended on took to go in.
                    (clockAt, strokeFor) = (stage.Play.Clock, stage.Thrust.Stroke.Most - stage.Thrust.Stroke.Least);
                }

                if (t > 0.1f)
                    least = MathF.Min(least, float.IsFinite(stage.Plugged) ? stage.Plugged : 0f);
                if (t > 1f)
                    for (var i = 0; i < 14; i++)
                        (low[i], high[i]) = (Vector3.Min(low[i], last[i]), Vector3.Max(high[i], last[i]));
            }

            // The rest after it, as the round and the layer have it: both worn out, the climax's press easing out, and the round's time going on. How far what is in goes back and
            // in again, turn by turn: between the base and the other one's hips as they are drawn, by the plug's own depth, and by the pose alone.
            if (rest && !outside)
            {
                var gives = stage.FirstGives ? 0 : 1;
                var giver = stage.World.Members[gives];
                // The base against the other one's hips, along the way the plug points as the rest begins: what the eye sees go back and in.
                var (shownNow, shownWas, way, slides) = (float.NaN, float.NaN, Vector3.Zero, 0f);
                stage.World.AfterStep = () =>
                {
                    if (giver.Plugs.FirstOrDefault(p => p.Found && !p.IsTongue) is not { Count: >= 2 } plug || stage.World.Editors[gives] is not { } mine || stage.World.Editors[1 - gives] is not { } theirs)
                        return;
                    var root = mine.ToWorld(BodyFrame.At(mine, plug.Names[0], out var at) ? at : stage.Fakes[gives].Now(plug.Names[0]).Pos);
                    var hips = theirs.ToWorld(BodyFrame.At(theirs, "j_kosi", out var there) ? there : stage.Fakes[1 - gives].Now("j_kosi").Pos);
                    if (way == Vector3.Zero)
                        way = Vector3.Normalize(mine.DirectionToWorld(plug.Rest[1].Pos - plug.Rest[0].Pos));
                    shownNow = Vector3.Dot(root - hips, way);
                    if (float.IsFinite(shownWas))
                        slides = MathF.Max(slides, MathF.Abs(shownNow - shownWas) / Dt);
                    shownWas = shownNow;
                };
                var says = new List<string>();
                var (turnLow, turnHigh, plugLow, plugHigh, poseLow, poseHigh, turnAt) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue, float.MaxValue, float.MinValue, 0f);
                var (most, plugMost, poseMost, leastTurn, moves) = (0f, 0f, 0f, float.MaxValue, 0f);
                for (var t = 0f; t < 15f; t += Dt)
                {
                    stage.Cue = new StrokeCue(On: true, Since: Climax.ClimaxFor + t);
                    for (var k = 0; k < 2; k++)
                    {
                        var member = stage.World.Members[k];
                        (member.Spent, member.SpentTime) = (stage.Thrust.Rests, 1f);
                        member.Climax = new ClimaxBody { Gives = k == gives, Shown = 1f, RestFor = args.Contains("nohips") ? 0f : t, Press = 1f - DeformMath.SmoothStep(0f, 3f, t) };
                    }

                    Go();
                    moves = MathF.Max(moves, step);
                    if (float.IsFinite(shownNow))
                        (turnLow, turnHigh) = (MathF.Min(turnLow, shownNow), MathF.Max(turnHigh, shownNow));
                    if (float.IsFinite(stage.Plugged))
                        (plugLow, plugHigh) = (MathF.Min(plugLow, stage.Plugged), MathF.Max(plugHigh, stage.Plugged));
                    if (float.IsFinite(stage.Deep))
                        (poseLow, poseHigh) = (MathF.Min(poseLow, stage.Deep), MathF.Max(poseHigh, stage.Deep));
                    if (t - turnAt >= 2.4f)
                    {
                        // The first of them still has the climax's own press going out of it.
                        if (turnAt >= 2.4f)
                            (most, plugMost, poseMost, leastTurn) = (MathF.Max(most, turnHigh - turnLow), MathF.Max(plugMost, plugHigh - plugLow), MathF.Max(poseMost, poseHigh - poseLow), MathF.Min(leastTurn, turnHigh - turnLow));
                        says.Add(FormattableString.Invariant($"{(turnHigh - turnLow) * 1000f:F0}/{(plugHigh - plugLow) * 1000f:F0}/{(poseHigh - poseLow) * 1000f:F0}"));
                        (turnLow, turnHigh, plugLow, plugHigh, poseLow, poseHigh, turnAt) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue, float.MaxValue, float.MinValue, t);
                    }
                }

                stage.World.AfterStep = null;
                foreach (var member in stage.World.Members.Take(2))
                    (member.Spent, member.Climax) = (false, default);
                rests.Add((most, plugMost, poseMost, leastTurn));
                Console.WriteLine(FormattableString.Invariant($"    rest of {tile.Anim.Cover}: {(stage.Thrust.Rests ? "rests" : "does not rest")}; each 2.4 s, mm back and in between base and hips / by the plug's depth / by the pose: {string.Join(" ", says)}; the base goes at {slides * 100f:F1} cm/s at the most (anything of the two at {moves / Dt * 100f:F1})"));
            }

            var (after, letAt) = (0f, stage.Play.Clock);
            for (var t = 0f; t < 4f; t += Dt)
            {
                stage.Cue = default;
                Outs(false);
                Go();
                if (one >= 0 && sudden > usualJerk * 1.3f)
                    Console.WriteLine($"    AFTER {t:F2} clock {stage.Play.Clock:F3} jerk {sudden * 1000f:F1} deep {stage.Plugged * 100f:F1} {(stage.Thrust.On ? "on" : "--")}");
                after = MathF.Max(after, sudden);
            }

            var alive = low.Select((l, i) => (high[i] - l).Length()).Max();
            // Against what the animation does by itself right there, where it stands out against its first seconds: how deep the stroke it ended on goes, and how suddenly it moves
            // from where it is let go on.
            var (poseThere, afterOwn) = (usualPose, usualJerk);
            if (stage.ByPose && (after > 1.2f * usualJerk || usualPose - poseAt > 0.004f))
            {
                var own = Own(stage.Play.Clock + 0.1);
                var within = Math.Clamp(strokeFor, 0.1, 0.6);
                poseThere = own.Where(o => Math.Abs(o.Clock - clockAt) <= within && float.IsFinite(o.Pose)).Select(o => o.Pose).DefaultIfEmpty(usualPose).Max();
                afterOwn = MathF.Max(usualJerk, own.Where(o => o.Clock >= letAt - 0.05).Select(o => o.Jerk).DefaultIfEmpty(0f).Max());
            }

            (landings, hitThen, hitTwice) = (landings + (float.IsNaN(landedAt) ? 0 : 1), hitThen + (hitAs > 0f || hitBefore > 0f ? 1 : 0), hitTwice + (hitLater > 0.5f || hitAs > 0f && hitBefore > 0f ? 1 : 0));
            if (!(hitAs > 0f))
                hitEarly = MathF.Max(hitEarly, hitBeforeAt);
            rows.Add((usualDeep - atStart, least, jerk / MathF.Max(usualJerk, 1e-4f), alive, fast / Dt, after / MathF.Max(afterOwn, 1e-4f), poseThere - poseAt));
            Console.WriteLine($"  [{tiles.IndexOf(tile)}] {tile.Anim.Cover}: deep {usualDeep * 100f:F1} cm (the last one {strokeDeep * 100f:F1}), by {goesBy} (round {stage.Play.Round:F2}), pose {poseAt * 100f:F1} of {poseThere * 100f:F1} there ({usualPose * 100f:F1} at its deepest){(stage.ByPose ? "" : " (the plug's own)")}, least deep on its way {back * 100f:F1}, on from {began:F1} s before; at the climax {atStart * 100f:F1}, least in it {least * 100f:F1}; jerk {jerk * 1000f:F1} mm (usual {usualJerk * 1000f:F1}), fastest {fast / Dt:F1} m/s (usual {usualFast / Dt:F1}); {(float.IsNaN(landedAt) ? "not landed" : $"landed {landedAt:F2} s in, hit {hitAs:F2} then{(hitBefore > 0f ? $" ({hitBefore:F2} {hitBeforeAt:F2} s before the climax)" : "")}, {hitLater:F2} after")}; held, moves {alive * 1000f:F0} mm; after, jerk {after * 1000f:F1} (its own there {afterOwn * 1000f:F1}); on again: {!stage.Thrust.On}");
        }

        string Of(Func<(float Off, float Stays, float Jerk, float Alive, float Fast, float After, float PoseOff), float> what, float by)
        {
            var sorted = rows.Select(what).Order().ToArray();
            return sorted.Length == 0 ? "-" : string.Join(" / ", new[] { 0.1, 0.5, 0.9, 1.0 }.Select(q => (sorted[(int)Math.Min(sorted.Length - 1, q * sorted.Length)] * by).ToString("F1")));
        }

        if (rests.Count > 0)
        {
            string Line(Func<(float Shown, float Plug, float Pose, float Least), float> of) => string.Join(" ", rests.Select(of).Order().Select(v => (v * 1000f).ToString("F0", System.Globalization.CultureInfo.InvariantCulture)));
            Console.WriteLine($"rest, {rests.Count} of them, mm back and in at the most in a turn, between base and hips: {Line(r => r.Shown)}");
            Console.WriteLine($"  the least of their turns: {Line(r => r.Least)}");
            Console.WriteLine($"  by the plug's own depth: {Line(r => r.Plug)}");
            Console.WriteLine($"  by the pose alone: {Line(r => r.Pose)}");
        }

        Console.WriteLine($"tried {tried} (not read {unread}), in each other {joined} (touching only {shallow}), with a last thrust {known} ({byRound} by the round); it said that it landed in {landings}, the engine told the hit of that stroke in {hitThen} ({hitEarly:F2} s before the climax at the soonest) and a second one within a second in {hitTwice}. 10/50/90/100 %: the pose short of the deep end of its stroke at the climax {Of(r => r.PoseOff, 100f)} cm, the plug short of its deepest in passing {Of(r => r.Off, 100f)} cm; least deep in it {Of(r => r.Stays, 100f)} cm; jerk against usual x{Of(r => r.Jerk, 1f)}, after x{Of(r => r.After, 1f)}; held moves {Of(r => r.Alive, 1000f)} mm; fastest {Of(r => r.Fast, 1f)} m/s; {all.Elapsed.TotalSeconds:F0} s");
        return 0;
    }
}
