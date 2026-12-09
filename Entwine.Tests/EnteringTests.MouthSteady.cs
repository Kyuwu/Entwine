using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The mouth face over many still scenes and strokes (MouthFace.cs): it settles and stays still when nothing moves; a
/// plug counts as in for intimate mode as it does with the mouth face off; the lips keep off the shaft at the deep end
/// of a stroke as well as the face can; and with "Opens up" off the mouth stays shut.
/// </summary>
internal static partial class EnteringTests
{
    public static void RunMouthSteady(T t)
    {
        MouthSettles(t);
        MouthCountsAsIn(t);
        MouthDeepEnd(t);
        MouthStaysShut(t);
        MouthRound(t);
        MouthSwitchedOnWhileIn(t);
    }

    /// <summary>
    /// The same on the game's own face ("only mouthsteadygame"). Not in the whole run: the game's face has the tip of its
    /// tongue far behind its lips, and there the jaw, the plug's aim and the plug do not yet settle in every scene (a plug
    /// coming down steeply from 8 cm above with its tip just past the lips, fast strokes all the way in).
    /// </summary>
    public static void RunMouthSteadyGame(T t)
    {
        onGameFace = true;
        try
        {
            RunMouthSteady(t);
        }
        finally
        {
            onGameFace = false;
        }
    }

    /// <summary>
    /// What one still mouth scene showed once it had settled: the jaw's least and most, the fastest face bone, the mouth
    /// face's least and most, the depth, how many frames it counted as in, the worst lip into the shaft and which, and the
    /// furthest an upper lip went up.
    /// </summary>
    private sealed record MouthStill(float JawLow, float JawHigh, float Speed, float MouthLow, float MouthHigh, float DepthLow, float DepthHigh, int InFrames, int Frames, float Lips, string LipsWhere, float UpperUp)
    {
        public float JawSwing => JawHigh - JawLow;
        public bool Moving => JawSwing >= 0.5f || Speed >= 0.01f;
        public bool In => InFrames == Frames;
        public bool Out => InFrames == 0;
    }

    /// <summary>
    /// Brio's face before Aria's plug, the mouth <paramref name="dy"/> above the plug's line, turned <paramref name="turn"/>
    /// degrees, the tip of its tongue <paramref name="distance"/> in front of the plug's base: glided there, left to
    /// settle, then watched for <paramref name="watch"/> seconds with nothing moving.
    /// </summary>
    private static MouthStill StillMouth(float girth, bool mouthFace, float dy, float turn, float distance, float fps = 60f, float settle = 3f, float watch = 3f, Action<CharacterSetup>? setUp = null)
    {
        var (world, a, b, plugBody, face) = MouthScene(girth, s =>
        {
            s.MouthFace = mouthFace;
            setUp?.Invoke(s);
        });
        using var keepPlug = plugBody;
        using var keepFace = face;
        var dt = 1f / fps;
        var glide = (int)MathF.Round(1.5f * fps);
        for (var k = 1; k <= glide; k++)
        {
            face.Place(FaceMouthAt(0.40f + (distance - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / (float)glide)) + new Vector3(0f, dy, 0f), 180f + turn, 1f);
            world.Frame(dt);
        }

        world.Run((int)MathF.Round(settle * fps), dt);
        float jawLow = float.MaxValue, jawHigh = float.MinValue, speed = 0f, mouthLow = float.MaxValue, mouthHigh = float.MinValue, depthLow = float.MaxValue, depthHigh = float.MinValue, lips = float.MinValue, upperUp = 0f;
        var (inFrames, lipsWhere) = (0, string.Empty);
        var frames = (int)MathF.Round(watch * fps);
        var last = MouthWatched.ToDictionary(n => n, n => FaceMoved(face, n));
        for (var k = 0; k < frames; k++)
        {
            world.Frame(dt);
            var e = MouthOf(b).Enter;
            var jaw = Jaw(face);
            (jawLow, jawHigh) = (MathF.Min(jawLow, jaw), MathF.Max(jawHigh, jaw));
            (mouthLow, mouthHigh) = (MathF.Min(mouthLow, e.Mouth), MathF.Max(mouthHigh, e.Mouth));
            (depthLow, depthHigh) = (MathF.Min(depthLow, e.Depth), MathF.Max(depthHigh, e.Depth));
            if (IntimateWatch.CountsAsIn(e.Depth, e.Length, e.Strength))
                inFrames++;
            foreach (var name in MouthWatched)
            {
                var now = FaceMoved(face, name);
                speed = MathF.Max(speed, Vector3.Distance(now, last[name]) / dt);
                last[name] = now;
            }

            upperUp = MathF.Max(upperUp, MathF.Max(FaceMoved(face, UpperMiddle).Y, FaceMoved(face, UpperMiddle[..^1] + "r").Y));
            if (a.Plugs[0].Depth > 0f && LipsInto(a, face, LinkEngine.RadiusAtEntrance(a.Plugs[0], e.Outside, e.Girth)) is var into && into.Inner > lips)
                (lips, lipsWhere) = (into.Inner, into.Where);
        }

        return new MouthStill(jawLow, jawHigh, speed, mouthLow, mouthHigh, depthLow, depthHigh, inFrames, frames, lips, lipsWhere, upperUp);
    }

    /// <summary>
    /// Strokes in and out of Brio's mouth between two distances, so many a second, at a frame rate: the worst any lip went
    /// into the shaft, which lip, and how deep the plug was then; and the worst of the lower lip and the corners alone.
    /// </summary>
    private static (float Inner, string Where, float Depth, float Lower, string LowerWhere) StrokeMouth(float girth, float near, float far, float hertz, float fps, bool mouthFace = true, float seconds = 4f)
    {
        var (world, a, b, plugBody, face) = MouthScene(girth, s => s.MouthFace = mouthFace);
        using var keepPlug = plugBody;
        using var keepFace = face;
        var dt = 1f / fps;
        MouthGlide(world, face, 0.40f, far, 1.5f, fps);
        world.Run((int)fps, dt);
        var (inner, where, depth, lower, lowerWhere) = (float.MinValue, string.Empty, 0f, float.MinValue, string.Empty);
        var frames = (int)MathF.Round(seconds * fps);
        for (var k = 1; k <= frames; k++)
        {
            face.Place(FaceMouthAt(far + (near - far) * 0.5f * (1f - MathF.Cos(2f * MathF.PI * hertz * k * dt))), 180f, 1f);
            world.Frame(dt);
            var e = MouthOf(b).Enter;
            if (a.Plugs[0].Depth <= 0f)
                continue;

            var radius = LinkEngine.RadiusAtEntrance(a.Plugs[0], e.Outside, e.Girth);
            var r = LipsInto(a, face, radius);
            if (r.Inner > inner)
                (inner, where, depth) = (r.Inner, r.Where, a.Plugs[0].Depth);
            var down = LipsInto(a, face, radius, upper: false);
            if (down.Inner > lower)
                (lower, lowerWhere) = (down.Inner, down.Where);
        }

        return (inner, where, depth, lower, lowerWhere);
    }

    /// <summary>
    /// Aria's plug in Brio's mouth with intimate mode run as the plugin runs it (Brio reacts, trembles and has a chosen
    /// face), Brio's mouth <paramref name="dy"/> above the plug's line and stroking between two distances for 10 s: when
    /// intimate mode began (below 0: never), how much of the time after that it stayed on, and the deepest the plug went.
    /// </summary>
    private static (float From, float Share, float Most) CoupleStrokes(bool mouthFace, float dy, float near, float far, float hertz, float fps = 60f)
    {
        var dt = 1f / fps;
        var face = onGameFace ? GameFaceBody(FaceMouthAt(0.40f), 180f) : FaceBody(FaceMouthAt(0.40f), 180f);
        using var c = new Couple(taker: face) { Where = d => FaceMouthAt(d) + new Vector3(0f, dy, 0f) };
        PartTemplates.Set(c.B.Setup, PartTemplates.Mouth, true);
        c.B.Setup.MouthFace = mouthFace;
        c.GlideTo(0.40f, far, 1.5f, dt);
        var began = (float)c.Seconds;
        c.Distance = s => 0.5f * (near + far) + 0.5f * (far - near) * MathF.Cos(2f * MathF.PI * hertz * (s - began));
        float from = -1f, most = 0f;
        int on = 0, after = 0;
        c.Run(10f, dt, () =>
        {
            most = MathF.Max(most, MouthOf(c.B).Enter.Depth);
            if (c.State.Active && from < 0f)
                from = (float)c.Seconds - began;
            if (from < 0f)
                return;

            after++;
            if (c.State.Active)
                on++;
        });

        return (from, after > 0 ? on / (float)after : 0f, most);
    }

    private static string Cm(float metres) => (metres * 100f).ToString("F2", CultureInfo.InvariantCulture);

    private static string Scene(float girth, float dy, float turn, float distance)
        => $"{girth:F1} thick, the mouth {dy * 100f:F0} cm off the plug's line, turned {turn:F0} deg, {distance * 100f:F0} cm away";

    // ---- still when nothing moves ----

    private static void MouthSettles(T t)
    {
        var (scenes, moving) = (0, 0);
        var (swing, speed, where) = (0f, 0f, string.Empty);
        void Play(float fps, float[] heights, float[] turns, float[] distances)
        {
            foreach (var girth in new[] { 1.0f, 1.4f })
            foreach (var dy in heights)
            foreach (var turn in turns)
            foreach (var distance in distances)
            {
                var r = StillMouth(girth, true, dy, turn, distance, fps);
                scenes++;
                if (r.Moving)
                    moving++;
                if (r.JawSwing > swing || r.Speed > speed)
                    where = $"{Scene(girth, dy, turn, distance)}, {fps:F0} fps";
                (swing, speed) = (MathF.Max(swing, r.JawSwing), MathF.Max(speed, r.Speed));
            }
        }

        // The mouth level with the plug's line and below it at 60 fps; above it, where the plug comes up steeply, at 30 and 144 fps too.
        Play(60f, [-0.08f, -0.06f, -0.04f, -0.02f, 0f], [0f, 20f, 40f], [0.05f, 0.07f, 0.09f, 0.11f, 0.13f]);
        foreach (var fps in new[] { 30f, 60f, 144f })
            Play(fps, [0.02f, 0.04f, 0.06f], [0f, 20f], [0.05f, 0.07f, 0.09f]);
        t.Check($"mouth{FaceWord}, still: in {scenes} scenes where nothing moves the face settles; watched for 3 s once it has, {moving} still move: the jaw swings at most {swing:F2} deg "
                + $"and no face bone moves faster than {speed * 100f:F2} cm/s (worst: {where})",
            moving == 0);

        var rows = new List<(float Fps, MouthStill Run)>();
        foreach (var fps in new[] { 30f, 60f, 144f })
            rows.Add((fps, StillMouth(1.4f, true, 0f, 20f, 0.13f, fps, settle: 6.5f, watch: 4f)));
        t.Check($"mouth{FaceWord}, still: {Scene(1.4f, 0f, 20f, 0.13f)}, between 8 and 12 s: "
                + string.Join("; ", rows.Select(r => $"{r.Fps:F0} fps: jaw {r.Run.JawLow:F1} to {r.Run.JawHigh:F1} deg, face bones at most {r.Run.Speed * 100f:F2} cm/s, mouth face {r.Run.MouthLow:F2} to {r.Run.MouthHigh:F2}")),
            rows.All(r => !r.Run.Moving));
    }

    // ---- as far in with it as without ----

    private static void MouthCountsAsIn(T t)
    {
        // A plug from a little below, from below and the side, and straight on.
        var named = new List<string>();
        var namedOk = true;
        foreach (var (girth, dy, turn, distance) in new[] { (1.4f, -0.04f, 0f, 0.10f), (1.4f, -0.02f, 0f, 0.12f), (1.0f, -0.06f, 20f, 0.08f), (1.4f, 0f, 0f, 0.09f) })
        {
            var (on, off) = (StillMouth(girth, true, dy, turn, distance), StillMouth(girth, false, dy, turn, distance));
            named.Add($"{Scene(girth, dy, turn, distance)}: {Cm(on.DepthHigh)} cm in with it on, {Cm(off.DepthHigh)} off");
            namedOk &= on.In && off.In && MathF.Abs(on.DepthHigh - off.DepthHigh) < 0.003f;
        }

        t.Check($"mouth{FaceWord}, in: with the mouth face on a plug is as far in as with it off, within 3 mm, and counts as in ({string.Join("; ", named)})", namedOk);

        var (inOff, lost, gained) = (0, 0, 0);
        var (most, where) = (0f, string.Empty);
        foreach (var girth in new[] { 1.0f, 1.4f })
        foreach (var dy in new[] { -0.06f, -0.04f, -0.02f, 0f, 0.02f })
        foreach (var turn in new[] { 0f, 20f })
        foreach (var distance in new[] { 0.05f, 0.07f, 0.09f, 0.11f, 0.13f })
        {
            var (on, off) = (StillMouth(girth, true, dy, turn, distance, settle: 2f, watch: 1f), StillMouth(girth, false, dy, turn, distance, settle: 2f, watch: 1f));
            if (off.In)
                inOff++;
            if (off.In && !on.In)
                lost++;
            if (on.In && off.Out)
                gained++;
            if (off.DepthHigh > 0f && MathF.Abs(on.DepthHigh - off.DepthHigh) > most)
                (most, where) = (MathF.Abs(on.DepthHigh - off.DepthHigh), $"{Scene(girth, dy, turn, distance)}: {Cm(on.DepthHigh)} against {Cm(off.DepthHigh)} cm");
        }

        t.Check($"mouth{FaceWord}, in: of the still scenes that count as in with the mouth face off ({inOff}), {lost} do not with it on, and {gained} count only with it on; "
                + $"it reads at most {Cm(most)} cm apart ({where})",
            inOff > 40 && lost == 0 && gained == 0 && most < 0.006f);

        // Intimate mode as the plugin runs it, with strokes: it begins as soon with the mouth face on as with it off, and stays on.
        var runs = new List<string>();
        var runsOk = true;
        foreach (var (dy, near, far) in new[] { (-0.06f, 0.05f, 0.07f), (-0.06f, 0.055f, 0.075f) })
        {
            var (on, off) = (CoupleStrokes(true, dy, near, far, 1f), CoupleStrokes(false, dy, near, far, 1f));
            runs.Add($"the mouth {dy * 100f:F0} cm off the line, strokes from {far * 100f:F1} to {near * 100f:F1} cm: on after {on.From:F2} s with it on (at most {Cm(on.Most)} cm in), {off.From:F2} s off ({Cm(off.Most)} cm)");
            runsOk &= on.From >= 0f && off.From >= 0f && on.From < off.From + 0.3f && on.Share == 1f && off.Share == 1f;
        }

        t.Check($"mouth{FaceWord}, in: intimate mode begins with the mouth face on as with it off, and stays on ({string.Join("; ", runs)})", runsOk);
    }

    // ---- the deep end ----

    /// <summary> How far in front of the plug's base the tip of the tongue is with the plug all the way in, its base just short of the lips, on the face the checks play on. </summary>
    private static float DeepIn => onGameFace ? GameAllIn : 0.02f;

    /// <summary> How far the upper lip goes up at the most round a plug this thick, in metres, on the face the checks play on (as the mouth face has it). </summary>
    private static float UpperMost(float girth)
    {
        var scale = onGameFace ? Vector3.Distance(GameFace.First(b => b.Name == "j_f_hoho_l").X * Vector3.UnitX, GameFace.First(b => b.Name == "j_f_hoho_r").X * Vector3.UnitX) / 0.09f : 1f;
        return LinkEngine.UpperLipMost * scale * Math.Clamp(girth / scale, 1f, 2f);
    }

    private static void MouthDeepEnd(T t)
    {
        // Strokes all the way in. The plug then passes the lips about as high as its base, which is as high as the lips'
        // own line: the lower lip and the corners stay on it, and the upper lip goes up as far as it can, short of its top.
        var usual = new List<string>();
        var (usualWorst, lowerWorst) = (0f, 0f);
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            foreach (var hertz in new[] { 0.5f, 1.5f, 3f })
            {
                var r = StrokeMouth(1f, DeepIn, 0.10f, hertz, fps);
                usual.Add($"{hertz:F1} Hz at {fps:F0} fps: {Mm(r.Inner)} ({r.Where}, {Cm(r.Depth)} cm in), lower lip and corners {Mm(r.Lower)} ({r.LowerWhere})");
                (usualWorst, lowerWorst) = (MathF.Max(usualWorst, r.Inner), MathF.Max(lowerWorst, r.Lower));
            }
        }

        var usualOff = StrokeMouth(1f, DeepIn, 0.10f, 1.5f, 60f, mouthFace: false);
        t.Check($"mouth{FaceWord}, deep: strokes from 10 cm away to all the way in, a usual plug: the lower lip and the corners go at most 3.5 mm into the shaft as it moves, "
                + $"any lip at most 6 mm (the upper one, short of the top of a plug as high as the lips' own line), in mm ({string.Join("; ", usual)}; {Mm(usualOff.Inner)} with the mouth face off)",
            lowerWorst <= 0.0035f && usualWorst <= 0.006f && usualWorst < 0.6f * usualOff.Inner);

        var thick = new List<string>();
        var thickOk = true;
        foreach (var hertz in new[] { 0.5f, 1.5f, 3f })
        {
            var (on, off) = (StrokeMouth(1.4f, DeepIn, 0.10f, hertz, 60f), StrokeMouth(1.4f, DeepIn, 0.10f, hertz, 60f, mouthFace: false));
            thick.Add($"{hertz:F1} Hz: {Mm(on.Inner)} ({on.Where}) against {Mm(off.Inner)}, lower lip and corners {Mm(on.Lower)}");
            thickOk &= on.Inner < 0.6f * off.Inner && on.Lower <= 0.005f;
        }

        t.Check($"mouth{FaceWord}, deep: the same with a 1.4 plug: the lips go less than 60 % as far into it as with the mouth face off, the lower lip and the corners at most 5 mm as it moves, in mm ({string.Join("; ", thick)})", thickOk);

        // Held all the way in, the plug as high as the lips' own line: the upper lip goes up onto its top, as far as that is,
        // and no lip goes more than a little into it.
        var (still, stillOff) = (StillMouth(1f, true, 0f, 0f, DeepIn), StillMouth(1f, false, 0f, 0f, DeepIn));
        var (stillThick, stillThickOff) = (StillMouth(1.4f, true, 0f, 0f, DeepIn), StillMouth(1.4f, false, 0f, 0f, DeepIn));
        t.Check($"mouth{FaceWord}, deep: held all the way in, the plug as high as the lips' own line: {Mm(still.Lips)} mm into a usual plug ({Mm(stillOff.Lips)} off), there {still.LipsWhere}, "
                + $"the upper lip {Mm(still.UpperUp)} mm up of the {Mm(UpperMost(1f))} it goes at the most; {Mm(stillThick.Lips)} mm into a 1.4 one ({Mm(stillThickOff.Lips)} off), "
                + $"there {stillThick.LipsWhere}, the upper lip {Mm(stillThick.UpperUp)} of {Mm(UpperMost(1.4f))} mm up",
            still.Lips <= 0.002f && stillThick.Lips <= 0.002f && still.Lips < stillOff.Lips && stillThick.Lips < stillThickOff.Lips
            && still.UpperUp > 0.004f && stillThick.UpperUp > still.UpperUp && still.UpperUp <= UpperMost(1f) + 1e-4f && stillThick.UpperUp <= UpperMost(1.4f) + 1e-4f);
    }

    // ---- "Opens up" off ----

    private static void MouthStaysShut(T t)
    {
        // The same plug in, held and stroking, with the mouth face on and off: frame by frame the same face, and the jaw shut.
        var faces = new List<List<Vector3>>();
        var jaws = new List<List<float>>();
        var (shown, depth) = (0f, 0f);
        foreach (var mouthFace in new[] { true, false })
        {
            var (world, a, b, plugBody, face) = MouthScene(1f, s => (s.MouthFace, MouthSetup(s).AutoOpen) = (mouthFace, false));
            using var keepPlug = plugBody;
            using var keepFace = face;
            var (bones, jaw) = (new List<Vector3>(), new List<float>());
            void Watch()
            {
                bones.AddRange(MouthWatched.Select(n => FaceMoved(face, n)));
                jaw.Add(Jaw(face));
                if (mouthFace)
                    (shown, depth) = (MathF.Max(shown, MouthOf(b).Enter.Mouth), MathF.Max(depth, a.Plugs[0].Depth));
            }

            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f, Watch);
            for (var k = 1; k <= 240; k++)
            {
                face.Place(FaceMouthAt(0.09f - 0.02f * (1f - MathF.Cos(2f * MathF.PI * k / 60f))), 180f, 1f);
                world.Frame();
                Watch();
            }

            MouthGlide(world, face, 0.09f, 0.40f, 1.0f, 60f, Watch);
            faces.Add(bones);
            jaws.Add(jaw);
        }

        var apart = faces[0].Zip(faces[1]).Max(p => Vector3.Distance(p.First, p.Second));
        var jawApart = jaws[0].Zip(jaws[1]).Max(p => MathF.Abs(p.First - p.Second));
        t.Check($"mouth{FaceWord}, shut: with \"Opens up\" off the mouth face never shows ({shown:F2}) with the plug {Cm(depth)} cm in: the jaw stays shut ({jaws[0].Max():F2} deg at most) "
                + $"and the face is as with the mouth face off on every frame ({apart * 1000f:F4} mm, {jawApart:F4} deg apart)",
            shown == 0f && depth > 0.03f && jaws[0].Max() < 0.01f && apart < 1e-7f && jawApart < 1e-4f);
    }

    // ---- the numbers, for looking into it ----

    /// <summary>
    /// "mouthsweep [still|in|deep] [fps=N]": the mouth face over many more scenes than the checks play. still: which never
    /// settle, with the mouth face on and off; in: which count as in with it off but not on, and how far apart it reads;
    /// deep: strokes to the deep end and still scenes there, the worst lip into the shaft.
    /// </summary>
    public static void ProbeMouth(string? word, float fps)
    {
        if (word is null or "still" or "in")
        {
            int scenes = 0, moving = 0, offMoving = 0, inOff = 0, lost = 0, gained = 0;
            var diffs = new List<float>();
            foreach (var girth in new[] { 0.8f, 1.0f, 1.2f, 1.4f, 1.6f, 1.8f })
            foreach (var dy in new[] { -0.08f, -0.06f, -0.04f, -0.02f, 0f, 0.02f, 0.04f, 0.06f })
            foreach (var turn in new[] { 0f, 20f, 40f })
            foreach (var distance in new[] { 0.05f, 0.07f, 0.09f, 0.11f, 0.13f })
            {
                var (on, off) = (StillMouth(girth, true, dy, turn, distance, fps), StillMouth(girth, false, dy, turn, distance, fps));
                scenes++;
                offMoving += off.Moving ? 1 : 0;
                if (on.Moving)
                {
                    moving++;
                    if (word != "in")
                        Console.WriteLine($"  {Scene(girth, dy, turn, distance)}: jaw {on.JawLow:F1} to {on.JawHigh:F1} deg, {on.Speed * 100f:F1} cm/s, mouth face {on.MouthLow:F2} to {on.MouthHigh:F2}; off: jaw {off.JawLow:F1} to {off.JawHigh:F1}, {off.Speed * 100f:F1} cm/s");
                }

                if (word == "still")
                    continue;

                if (off.In)
                {
                    inOff++;
                    diffs.Add(on.DepthHigh - off.DepthHigh);
                }

                var (isLost, isGained) = (off.In && !on.In, on.In && off.Out);
                (lost, gained) = (lost + (isLost ? 1 : 0), gained + (isGained ? 1 : 0));
                if (isLost || isGained)
                    Console.WriteLine($"  {(isLost ? "lost" : "gained")}: {Scene(girth, dy, turn, distance)}: {Cm(on.DepthHigh)} cm in with the mouth face on, {Cm(off.DepthHigh)} off");
            }

            if (diffs.Count > 0)
                Console.WriteLine($"depth with the mouth face on less off, where off counts as in: {Cm(diffs.Min())} to {Cm(diffs.Max())} cm, mean {Cm(diffs.Average())}, {diffs.Count(d => MathF.Abs(d) > 0.005f)} beyond 0.5 cm");
            Console.WriteLine($"{scenes} still scenes at {fps:F0} fps: {moving} never settle ({offMoving} with the mouth face off)"
                              + (word == "still" ? string.Empty : $"; {inOff} in with the mouth face off, {lost} of them not with it on, {gained} in only with it on"));
        }

        if (word is null or "deep")
        {
            foreach (var girth in new[] { 1.0f, 1.4f })
            {
                foreach (var rate in new[] { 30f, 60f, 144f })
                {
                    foreach (var hertz in new[] { 0.5f, 1.5f, 3f })
                    {
                        var (on, off) = (StrokeMouth(girth, 0.02f, 0.10f, hertz, rate), StrokeMouth(girth, 0.02f, 0.10f, hertz, rate, mouthFace: false));
                        Console.WriteLine($"  strokes 10 to 2 cm, {girth:F1} thick, {hertz:F1} Hz, {rate:F0} fps: worst {Mm(on.Inner)} mm ({on.Where}) at {Cm(on.Depth)} cm in; off {Mm(off.Inner)} mm");
                    }
                }
            }

            foreach (var girth in new[] { 0.8f, 1.0f, 1.2f, 1.4f })
            {
                foreach (var distance in new[] { 0.02f, 0.03f, 0.04f })
                {
                    var r = StillMouth(girth, true, 0f, 0f, distance, fps);
                    Console.WriteLine($"  held {distance * 100f:F0} cm away, {girth:F1} thick: lips {Mm(r.Lips)} mm into the shaft, {Cm(r.DepthHigh)} cm in, jaw {r.JawHigh:F1} deg");
                }
            }
        }
    }
}
