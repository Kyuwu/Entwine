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
    /// <summary> "anims-look FOLDER [each=N] [skip=N] [scene=N] [other=N] [first] [seconds=N] [name=TEXT] [for=N] [most=N] [swaps] [redraw] [trace] [dips] [heads]": the animations for two on the bodies
    /// of a saved scene, each of the two looking at the other as one who targets them does. Each for one whole round of it after its way in, and <c>for</c> seconds at the least, <c>most</c>
    /// at the most. All in degrees, each with its middle over the frames and its worst frame, and the animation and the moment that is in:
    /// how far the eyes are from straight ahead as the animation lays them, before the engine; how far off the face the other one is; how far the head ends from where the animation lays
    /// it, and of that how much the look's own is (against the same run without the look); how far the eyes miss the other one's; and how fast head and eyes turn from one frame to the
    /// next, against how fast the animation turns them. "swaps": each is gone over to from the one before, two and a half seconds in, as the tab does it. "redraw": the other one is drawn
    /// anew for three quarters of a second in the middle. It says when it stops for time. </summary>
    internal static int AnimsLook(string folder, string[] args)
    {
        string Word(string name) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..] ?? string.Empty;
        int Arg(string name, int otherwise) => Word(name) is { Length: > 0 } one ? int.Parse(one) : otherwise;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        using var library = AnimsPlay.Library(folder);
        var tiles = library.Tiles.Where(t => t.People == 2 && t.Adult).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
        var named = Word("name").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var everyOne = tiles;
        tiles = named.Length > 0 ? [.. tiles.Where(t => named.Any(n => t.Anim.Cover.Contains(n.Replace('_', ' '), StringComparison.OrdinalIgnoreCase)))]
            : [.. tiles.Skip(Arg("skip", 0)).Where((_, i) => i % Arg("each", 9) == 0)];
        var (all, path) = (Stopwatch.StartNew(), Directory.GetDirectories(root).Order().Skip(Arg("scene", 11)).First());
        var scene = ReadScene(path);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] who = [me, Enumerable.Range(0, scene.Bodies.Count).Where(i => i != me && !scene.Bodies[i].NoAdult).Skip(Arg("other", 0)).First()];
        int[] plays = args.Contains("first") ? [0, 1] : [1, 0];
        var (least, longest, swaps, redraw) = (Arg("for", 4), Arg("most", 30), args.Contains("swaps"), args.Contains("redraw"));
        Console.WriteLine($"{Path.GetFileName(path)}: c{scene.Bodies[who[0]].Kind:D4} and c{scene.Bodies[who[1]].Kind:D4}, {tiles.Count} to try, each one whole round after its way in, {least} s at the least and {longest} at the most"
                          + $"{(swaps ? ", each gone over to from the one before 2.5 s in" : string.Empty)}{(redraw ? ", the other one drawn anew for 0.75 s in the middle" : string.Empty)}");

        const float Dt = 1f / 60f;
        var rows = new List<LookRow>();
        var tried = 0;
        foreach (var tile in tiles)
        {
            if (all.Elapsed.TotalSeconds > Arg("seconds", 90))
            {
                Console.WriteLine($"  stopped for time after {tried} of {tiles.Count}");
                break;
            }

            // The one it is gone over to from: the one before it in the whole list, as the tab has them.
            var from = swaps ? everyOne[(everyOne.IndexOf(tile) + everyOne.Count - 1) % everyOne.Count] : null;
            var (frames, swappedAt, awayFrom, awayTo) = (0, -1, -1, -1);

            (Shot[][] Laid, Shot[][] After)? Run(bool looks)
            {
                using var stage = new PlayedStage(scene, who, null, true);
                AnimBody[] bodies = [new(stage.BonesOf(0), stage.Roots[0].Scale.Y, true), new(stage.BonesOf(1), stage.Roots[1].Scale.Y, true)];
                if (AnimCast.Open(library, tile, bodies, plays, AnimsClipWord.Dressed, out var why) is not { } cast)
                {
                    Console.WriteLine($"  {tile.Anim.Cover}: cannot be played ({why})");
                    return null;
                }

                var first = from != null && AnimCast.Open(library, from, bodies, plays, AnimsClipWord.Dressed, out _) is { } before ? before : null;
                stage.Play.Start(first ?? cast);
                var (laid, shots) = (new List<Shot[]>(), new List<Shot[]>());
                var count = 0;
                stage.AfterLay = () =>
                {
                    if (looks)
                    {
                        for (var b = 0; b < 2; b++)
                            (stage.World.Members[b].LookAt, stage.World.Members[b].LookWho) = (stage.Roots[1 - b].Pos + new Vector3(0f, 1.5f, 0f), stage.World.Members[1 - b]);
                    }

                    // As the animation lays them, before the engine: what the look is a turn on top of.
                    var now = new Shot[2];
                    for (var b = 0; b < 2; b++)
                        now[b] = ShotOf(stage.World.Editors[b], stage.World.Members[b]);
                    laid.Add(now);
                };

                stage.World.AfterStep = () =>
                {
                    var now = new Shot[2];
                    for (var b = 0; b < 2; b++)
                        now[b] = ShotOf(stage.World.Editors[b], stage.World.Members[b]);
                    shots.Add(now);

                    // "trace": four times a second, for each of the two, how much it looks, how far off its face and how near the other one's eyes are, and whether its mouth has something in.
                    if (looks && args.Contains("trace") && (shots.Count % 15 == 0 || (args.Contains("dips") && shots.Count > 75 && stage.World.Members.Any(m => m.Gaze.Weight < 0.9f))))
                    {
                        for (var b = 0; b < 2; b++)
                        {
                            var m = stage.World.Members[b];
                            var lookWorld = stage.World.Editors[b] is { Ready: true } ed ? ed.DirectionToWorld(m.Gaze.Look) : Vector3.Zero;
                            Console.WriteLine(FormattableString.Invariant($"    {tile.Anim.Cover} {shots.Count / 60f:F2} s {(b == 0 ? "you" : "the other")}: looking {m.Gaze.Weight:F2}, {Angle(now[b].Head, now[1 - b].EyesAt - now[b].EyesAt):F0} off the face, {Vector3.Distance(now[b].EyesAt, now[1 - b].EyesAt) * 100f:F0} cm to their eyes, slow {m.Gaze.OffSlow * 180f / MathF.PI:F0} and {m.Gaze.NearSlow * 100f:F0}, the look's way {Angle(lookWorld, now[1 - b].EyesAt - now[b].EyesAt):F0} off theirs, carry {m.Gaze.CarryLeft:F2}, mouth {(now[b].Mouth ? "taken" : "free")}, animated {m.Animated}"));
                        }
                    }
                };

                // As long as one round of it after its way in, and as long as the first run went.
                var middle = -1;
                for (; frames > 0 ? count < frames : count < longest * 60 && (count < least * 60 || stage.Play.Clock < stage.Play.Seconds || count < swappedAt + 60); count++)
                {
                    if (first != null && count == (int)(2.5f / Dt))
                    {
                        // Gone over to from the one before, as the tab does it: from how the two are shown now.
                        stage.Play.Start(cast);
                        swappedAt = count;
                    }

                    if (redraw && count == (frames > 0 ? frames / 2 : 150))
                        middle = count;
                    if (middle >= 0 && count >= middle && count < middle + 45)
                        stage.World.Away.Add(stage.Fakes[1]);
                    else
                        stage.World.Away.Remove(stage.Fakes[1]);
                    stage.Step(Dt);
                }

                (awayFrom, awayTo) = middle >= 0 ? (middle, middle + 45) : (-1, -1);
                stage.World.AfterStep = null;
                frames = count;
                return ([.. laid], [.. shots]);
            }

            if (Run(false) is not { } plain || Run(true) is not { } looked || plain.After.Length != looked.After.Length || looked.Laid.Length != looked.After.Length)
                continue;

            tried++;
            for (var b = 0; b < 2; b++)
            {
                var row = new LookRow($"{tile.Anim.Cover}, {(b == 0 ? "you" : "the other")}");
                var (roundWas, roundNow, past, weightLeast, weightMost, leastAt, mouthed) = (0f, 0f, 0, 1f, 0f, -1, 0);
                Shot? lastAfter = null, lastLaid = null, lastPlain = null;
                for (var f = args.Contains("fromstart") ? 1 : 30; f < looked.After.Length; f++)
                {
                    var (a, l, laid) = (plain.After[f][b], looked.After[f][b], looked.Laid[f][b]);
                    if (!a.Ok || !l.Ok || !laid.Ok || !plain.After[f][1 - b].Ok || !looked.After[f][1 - b].Ok)
                    {
                        (lastAfter, lastLaid, lastPlain) = (null, null, null);
                        continue;
                    }

                    // How far round against the shoulders the head is, as the animation has it and with the look; and how much the look comes and goes once it is there.
                    (roundWas, roundNow) = (MathF.Max(roundWas, a.Round), MathF.Max(roundNow, l.Round));
                    if (l.Round > 90.5f && l.Round > a.Round + 0.5f)
                        past++;
                    if (f >= looked.After.Length / 2)
                    {
                        if (l.Weight < weightLeast)
                            leastAt = f;
                        if (l.Mouth)
                            mouthed++;
                        (weightLeast, weightMost) = (MathF.Min(weightLeast, l.Weight), MathF.Max(weightMost, l.Weight));
                    }

                    var at = f / 60f;
                    row.Before.Add(laid.EyesOff, at);
                    row.Off.Add(Angle(laid.Head, looked.After[f][1 - b].EyesAt - l.EyesAt), at);
                    row.Head.Add(Angle(laid.Head, l.Head), at);
                    row.Own.Add(Angle(a.Head, l.Head), at);
                    row.Miss.Add(Angle(l.Eyes, looked.After[f][1 - b].EyesAt - l.EyesAt), at);
                    row.Weight.Add(l.Weight, at);
                    if (lastAfter is { } was && lastLaid is { } wasLaid && lastPlain is { } wasPlain)
                    {
                        // How fast the head and the eyes turn, in degrees a frame: how much faster than the animation turns them, all of the engine with it; and how much faster than
                        // without the look, the look's own.
                        var (head, eyes) = (Angle(was.Head, l.Head), Angle(was.Eyes, l.Eyes));
                        var (animHead, animEyes) = (Angle(wasLaid.Head, laid.Head), Angle(wasLaid.Eyes, laid.Eyes));
                        var (plainHead, plainEyes) = (Angle(wasPlain.Head, a.Head), Angle(wasPlain.Eyes, a.Eyes));
                        row.HeadFast.Add(head, at);
                        row.HeadAdded.Add(head - animHead, at);
                        row.EyesAdded.Add(eyes - animEyes, at);
                        row.HeadOwn.Add(head - plainHead, at);
                        row.EyesOwn.Add(eyes - plainEyes, at);
                        if (args.Contains("heads") && f % 2 == 0)
                            Console.WriteLine(FormattableString.Invariant($"    {row.Name} {at:F2} s: head {Angle(laid.Head, l.Head):F1} from as laid, the look's own {Angle(a.Head, l.Head):F1}, a frame {head:F2} (laid {animHead:F2}, without the look {plainHead:F2}), eyes a frame {eyes:F2} (without the look {plainEyes:F2}), looking {l.Weight:F2}"));
                    }

                    (lastAfter, lastLaid, lastPlain) = (l, laid, a);
                }

                if (row.Head.Count == 0)
                {
                    Console.WriteLine($"  {row.Name}: no head or no eyes to read");
                    continue;
                }

                rows.Add(row with { RoundWas = roundWas, RoundNow = roundNow, Past = past, Swing = MathF.Max(weightMost - weightLeast, 0f) });
                Console.WriteLine(FormattableString.Invariant($"  {row.Name}: eyes {row.Before.Middle:F0} from straight as the animation lays them (most {row.Before.Most:F0}); the other is {row.Off.Middle:F0} off the face (least {row.Off.Least:F0}, most {row.Off.Most:F0}); looking {row.Weight.Middle:F2}: head {row.Head.Middle:F0} from the animation as laid (most {row.Head.Most:F0} at {row.Head.MostAt:F1} s), the look's own {row.Own.Middle:F0} (most {row.Own.Most:F0}), eyes miss by {row.Miss.Middle:F0} (most {row.Miss.Most:F0} at {row.Miss.MostAt:F1} s); a frame faster than the animation: head {row.HeadAdded.Most:F1} at {row.HeadAdded.MostAt:F2} s, eyes {row.EyesAdded.Most:F1} at {row.EyesAdded.MostAt:F2} s; than without the look: head {row.HeadOwn.Most:F1} at {row.HeadOwn.MostAt:F2} s, eyes {row.EyesOwn.Most:F1} at {row.EyesOwn.MostAt:F2} s"));
                if (past > 0 || weightMost - weightLeast > 0.15f)
                    Console.WriteLine(FormattableString.Invariant($"    {row.Name}: its head is at the most {roundWas:F0} round against the shoulders as the animation has it and {roundNow:F0} with the look, past 90 by the look in {past} frames; over the second half the look goes from {weightLeast:F2} (frame {leastAt} of {looked.After.Length}) to {weightMost:F2} of itself; something in its mouth in {mouthed} of those frames"));
                if (swappedAt >= 0 || awayFrom >= 0)
                {
                    // Around the swap, and while the other one is drawn anew: the most the look adds to a frame of the head's own turn.
                    var (from_, to_) = swappedAt >= 0 ? (swappedAt - 5, swappedAt + 60) : (awayFrom, awayTo + 30);
                    var added = 0f;
                    for (var f = Math.Max(from_, 1); f < to_ && f < looked.After.Length; f++)
                    {
                        var (l, was, laid, wasLaid) = (looked.After[f][b], looked.After[f - 1][b], looked.Laid[f][b], looked.Laid[f - 1][b]);
                        if (!l.Ok || !was.Ok || !laid.Ok || !wasLaid.Ok)
                            continue;
                        added = MathF.Max(added, Angle(was.Head, l.Head) - Angle(wasLaid.Head, laid.Head));
                    }

                    Console.WriteLine(FormattableString.Invariant($"    {row.Name}: {(swappedAt >= 0 ? "gone over to it" : "the other one drawn anew")}: the look adds at most {added:F1} degrees to a frame of the head's own turn"));
                    rows[^1] = rows[^1] with { Around = added };
                }
            }
        }

        if (rows.Count > 0)
        {
            string Say(Func<LookRow, float> of)
            {
                var worst = rows.MaxBy(of)!;
                return FormattableString.Invariant($"{AnimsClipWord.At(rows.Select(r => (double)of(r)).ToList(), 0.5):F0} in the middle, {AnimsClipWord.At(rows.Select(r => (double)of(r)).ToList(), 0.9):F0} at 90 in a hundred, {of(worst):F0} at the most ({worst.Name})");
            }

            string Fast(Func<LookRow, float> of)
            {
                var worst = rows.MaxBy(of)!;
                return FormattableString.Invariant($"{AnimsClipWord.At(rows.Select(r => (double)of(r)).ToList(), 0.5):F1} in the middle, {AnimsClipWord.At(rows.Select(r => (double)of(r)).ToList(), 0.9):F1} at 90 in a hundred, {of(worst):F1} at the most ({worst.Name})");
            }

            Console.WriteLine($"{rows.Count} bodies of {tried} animations in {all.Elapsed.TotalSeconds:F0} s");
            Console.WriteLine($"eyes from straight ahead as the animation lays them: {Say(r => r.Before.Middle)}");
            Console.WriteLine($"head from the animation as laid while it looks, by its middle: {Say(r => r.Head.Middle)}; at its worst frame: {Say(r => r.Head.Most)}");
            Console.WriteLine($"of that the look's own, against the run without it, by its middle: {Say(r => r.Own.Middle)}; at its worst frame: {Say(r => r.Own.Most)}");
            Console.WriteLine($"head round against the shoulders at its most, as the animation has it: {Say(r => r.RoundWas)}; with the look: {Say(r => r.RoundNow)}; taken past 90 by the look in {rows.Count(r => r.Past > 0)} of {rows.Count}");
            Console.WriteLine(FormattableString.Invariant($"the look comes and goes over the second half by, in 100 of itself: {AnimsClipWord.At(rows.Select(r => (double)r.Swing * 100).ToList(), 0.5):F0} in the middle, {AnimsClipWord.At(rows.Select(r => (double)r.Swing * 100).ToList(), 0.9):F0} at 90 in 100, {rows.Max(r => r.Swing) * 100f:F0} at the most ({rows.MaxBy(r => r.Swing)!.Name})"));
            Console.WriteLine($"the head a frame faster than the animation turns it, in degrees, all of the engine with it: {Fast(r => r.HeadAdded.Most)}; the eyes: {Fast(r => r.EyesAdded.Most)}; the head at its fastest: {Fast(r => r.HeadFast.Most)}");
            Console.WriteLine($"the head a frame faster than without the look, the look's own: {Fast(r => r.HeadOwn.Most)}; the eyes: {Fast(r => r.EyesOwn.Most)}");
            if (rows.Any(r => r.Around >= 0f))
                Console.WriteLine($"around the {(swaps ? "swap" : "redraw")}, the most the look adds to a frame of the head's own turn: {Fast(r => MathF.Max(r.Around, 0f))}");
            var looking = rows.Where(r => r.Weight.Middle > 0.5f).ToList();
            Console.WriteLine($"eyes miss the other one's by, in the middle of each: {Say(r => r.Miss.Middle)}; of those that look at all ({looking.Count}): {(looking.Count > 0 ? FormattableString.Invariant($"{AnimsClipWord.At(looking.Select(r => (double)r.Miss.Middle).ToList(), 0.5):F0} in the middle, {looking.Max(r => r.Miss.Middle):F0} at the most ({looking.MaxBy(r => r.Miss.Middle)!.Name}); at the worst frame once the look is on, {looking.Max(r => r.Miss.MostOn(r.Weight)):F0}") : "none")}");
        }

        return 0;

        static float Angle(Vector3 one, Vector3 two)
            => one.LengthSquared() < 1e-12f || two.LengthSquared() < 1e-12f ? 0f : MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(one), Vector3.Normalize(two)), -1f, 1f)) * 180f / MathF.PI;
    }

    /// <summary> One measure over the frames of a run: every value with its moment, its middle, and its worst with when that was. </summary>
    private sealed class LookSeries
    {
        private readonly List<(float Value, float At)> values = new();

        public int Count => values.Count;
        public void Add(float value, float at) => values.Add((value, at));
        public float Middle => values.Count == 0 ? 0f : (float)AnimsClipWord.At(values.Select(v => (double)v.Value).ToList(), 0.5);
        public float Least => values.Count == 0 ? 0f : values.Min(v => v.Value);
        public float Most => values.Count == 0 ? 0f : values.Max(v => v.Value);
        public float MostAt => values.Count == 0 ? 0f : values.MaxBy(v => v.Value).At;

        /// <summary> The worst of these in the frames in which the look is mostly on, by the weight's own series. </summary>
        public float MostOn(LookSeries weight)
        {
            var most = 0f;
            for (var i = 0; i < values.Count && i < weight.values.Count; i++)
            {
                if (weight.values[i].Value > 0.9f)
                    most = MathF.Max(most, values[i].Value);
            }

            return most;
        }
    }

    /// <summary> What one body did in one animation, for the summary. </summary>
    private sealed record LookRow(string Name)
    {
        public LookSeries Before { get; } = new();
        public LookSeries Off { get; } = new();
        public LookSeries Head { get; } = new();
        public LookSeries Own { get; } = new();
        public LookSeries Miss { get; } = new();
        public LookSeries Weight { get; } = new();
        public LookSeries HeadFast { get; } = new();
        public LookSeries HeadAdded { get; } = new();
        public LookSeries EyesAdded { get; } = new();
        public LookSeries HeadOwn { get; } = new();
        public LookSeries EyesOwn { get; } = new();
        public float RoundWas { get; init; }
        public float RoundNow { get; init; }
        public int Past { get; init; }
        public float Swing { get; init; }
        public float Around { get; init; } = -1f;
    }

    /// <summary> A head and its eyes at one moment, in the world: which way the face points, where the eyes are, which way they look, and how far they are turned from straight ahead in the head, in degrees. </summary>
    private readonly record struct Shot(bool Ok, Vector3 Head, Vector3 EyesAt, Vector3 Eyes, float EyesOff, float Weight, float Round, bool Mouth = false);

    private static Shot ShotOf(PoseEditor editor, Member member)
    {
        if (editor is not { Ready: true })
            return default;

        var head = editor.Find("j_kao");
        if (!head.Valid || !editor.TryGet(head, out var at) || !at.IsFinite)
            return default;

        var forward = Gaze.HeadForward(at.Rot);
        var (place, look, off, count) = (Vector3.Zero, Vector3.Zero, 0f, 0);
        foreach (var name in (ReadOnlySpan<string>)["j_f_eye_l", "j_f_eye_r"])
        {
            var eye = editor.Find(name);
            if (!eye.Valid || !editor.TryGet(eye, out var now) || editor.ParentOf(eye) is not { Valid: true } above || !editor.TryGet(above, out var carried) || !editor.TryGetRestLocal(eye, out var rest))
                continue;

            // Straight ahead is how the eye sits at rest on the bone it hangs on.
            var turned = Quaternion.Normalize(now.Rot * Quaternion.Conjugate(Quaternion.Normalize(carried.Rot * Quaternion.Normalize(rest.Rot))));
            off = MathF.Max(off, 2f * MathF.Acos(Math.Clamp(MathF.Abs(turned.W), 0f, 1f)) * 180f / MathF.PI);
            look += Vector3.Transform(forward, turned);
            place += now.Pos;
            count++;
        }

        if (count == 0)
            return default;

        var round = editor.Find("j_sebo_c") is { Valid: true } upper && editor.TryGet(upper, out var shoulders) && shoulders.IsFinite
            ? MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(Gaze.ChestFrame(shoulders.Rot).Forward), Vector3.Normalize(forward)), -1f, 1f)) * 180f / MathF.PI
            : 0f;
        var mouth = member.Sockets.Any(s => s.Occupant != null && s.Setup.Template == PartTemplates.Mouth);
        return new Shot(true, editor.DirectionToWorld(forward), editor.ToWorld(place / count), editor.DirectionToWorld(Vector3.Normalize(look)), off, member.Gaze.Weight, round, mouth);
    }
}
