using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The lips on the shaft, on the game's own face (<see cref="GameFaceBody"/>): the edge of every lip rests on the
/// shaft's skin where it passes the lips, half and all the way in, thin, usual and thick; the outer row of each lip
/// follows its edge; each corner moves as one; the jaw opens no wider than the lower lip needs; and how thick the plug is
/// taken to be at the lips is how thick it is there, whatever its base or tip is.
/// </summary>
internal static partial class EnteringTests
{
    /// <summary> The game's face: the bones at the edge of each lip, where the lips meet, and the outer bone each hangs on, in the same order. </summary>
    private static readonly string[] GameEdges =
        ["j_f_ulip_02_l", "j_f_ulip_02_r", "j_f_umlip_02_l", "j_f_umlip_02_r", "j_f_dlip_02_l", "j_f_dlip_02_r", "j_f_dmlip_02_l", "j_f_dmlip_02_r"];

    private static readonly string[] GameOuter =
        ["j_f_ulip_01_l", "j_f_ulip_01_r", "j_f_umlip_01_l", "j_f_umlip_01_r", "j_f_dlip_01_l", "j_f_dlip_01_r", "j_f_dmlip_01_l", "j_f_dmlip_01_r"];

    /// <summary> The game's face: the two bones at each corner of the mouth, upper and lower, left then right. </summary>
    private static readonly string[] GameCorners = ["j_f_uslip_l", "j_f_dslip_l", "j_f_uslip_r", "j_f_dslip_r"];

    /// <summary> Every lip bone of the game's face. </summary>
    private static readonly string[] GameLips = GameEdges.Concat(GameOuter).Concat(GameCorners).ToArray();

    /// <summary> How far in front of the plug's base the tip of the game face's tongue is with the plug all the way in: its base just short of the lips. </summary>
    private const float GameAllIn = 0.035f;

    /// <summary>
    /// How far the inside of a lip lies from the bone at its edge, in metres: half the gap between the edges of the upper
    /// and the lower lip at the same place, in the reference pose (where the lips meet). 0 for a corner.
    /// </summary>
    private static float GameInside(string edge)
    {
        if (edge.Contains("slip", StringComparison.Ordinal))
            return 0f;

        var other = edge.StartsWith("j_f_u", StringComparison.Ordinal) ? "j_f_d" + edge[5..] : "j_f_u" + edge[5..];
        var (a, b) = (GameFace.First(x => x.Name == edge), GameFace.First(x => x.Name == other));
        return 0.5f * MathF.Abs(a.Y - b.Y);
    }

    /// <summary> Where the plug's chain crosses the front of the face's lips, in its model space; false where it does not. </summary>
    private static bool LipsCrossing(FakeCharacter face, PlugState plug, out Vector3 at)
    {
        var lips = RestingLips(face).Max(l => face.Now(l.Name, 1).Pos.Z);
        var chain = Enumerable.Range(0, plug.Count + 1).Select(i => ModelOf(face, plug.ChainWorld[i])).ToArray();
        at = chain[0];
        for (var i = 0; i + 1 < chain.Length; i++)
        {
            var (p, q) = (chain[i], chain[i + 1]);
            if ((p.Z - lips) * (q.Z - lips) <= 0f && MathF.Abs(q.Z - p.Z) > 1e-7f)
            {
                at = p + (q - p) * ((lips - p.Z) / (q.Z - p.Z));
                return true;
            }
        }

        return false;
    }

    /// <summary> How far the two bones of a corner are apart now, against the reference pose, in metres: the most of the two corners. </summary>
    private static float GameCornerSplit(FakeCharacter face)
    {
        var most = 0f;
        for (var i = 0; i < GameCorners.Length; i += 2)
        {
            var now = Vector3.Distance(face.Now(GameCorners[i], 1).Pos, face.Now(GameCorners[i + 1], 1).Pos);
            var rest = Vector3.Distance(face.Rest(GameCorners[i]).Pos, face.Rest(GameCorners[i + 1]).Pos);
            most = MathF.Max(most, MathF.Abs(now - rest));
        }

        return most;
    }

    /// <summary> How far a lip bone moved up by itself, in metres along the face's up (below 0: down): a lower lip against where the jaw alone takes it. </summary>
    private static float OwnUp(FakeCharacter face, string bone)
    {
        if (bone.StartsWith("j_f_u", StringComparison.Ordinal))
            return FaceMoved(face, bone).Y;

        var jaw = face.Now("j_f_ago", 1);
        var rest = face.Rest("j_f_ago");
        var carried = jaw.Pos + Vector3.Transform(face.Rest(bone).Pos - rest.Pos, jaw.Rot * Quaternion.Conjugate(rest.Rot));
        return face.Now(bone, 1).Pos.Y - carried.Y;
    }

    /// <summary>
    /// How far the outer row of a lip lies from its edge (upper lip: above it, lower lip: below it), now and as the face
    /// has it at rest, in metres: a lower lip in the jaw's own frame, so the jaw's turn does not count.
    /// </summary>
    private static (float Now, float AtRest) RowGap(FakeCharacter face, string outer, string edge)
    {
        if (outer.StartsWith("j_f_u", StringComparison.Ordinal))
            return (face.Now(outer, 1).Pos.Y - face.Now(edge, 1).Pos.Y, face.Rest(outer).Pos.Y - face.Rest(edge).Pos.Y);

        var (jaw, rest) = (face.Now("j_f_ago", 1), face.Rest("j_f_ago"));
        float OnJaw(string bone) => Vector3.Transform(face.Now(bone, 1).Pos - jaw.Pos, Quaternion.Conjugate(jaw.Rot)).Y;
        float AtRest(string bone) => Vector3.Transform(face.Rest(bone).Pos - rest.Pos, Quaternion.Conjugate(rest.Rot)).Y;
        return (OnJaw(edge) - OnJaw(outer), AtRest(edge) - AtRest(outer));
    }

    /// <summary> How big the game's face is against a face of usual size, by how far apart its cheeks are (as the mouth face measures it). </summary>
    private static float GameFaceScale => Math.Clamp(2f * GameFace.First(b => b.Name == "j_f_hoho_l").X / 0.09f, 0.6f, 1.6f);

    /// <summary> How far the jaw opens at the least round a plug of this radius at the lips on the game's face, in degrees (see LinkEngine.MouthJaw). </summary>
    private static float GameJawLeast(float radius)
        => LinkEngine.JawMost * LinkEngine.MouthJawLeast * Math.Clamp(radius / (LinkEngine.ShaftRadiusUsual * GameFaceScale), 0.6f, 1.5f);

    /// <summary> What one scene on the game's face left once it had settled. </summary>
    private sealed record SealShot(float Girth, string Label, float Radius, float Inner, float Clear, string Where, string ClearWhere, float EdgesInner, float EdgesClear, float Jaw, float Least, float CornerSplit,
        float LowerOwn, float RowsKept, string RowsWhere, float OuterShort, float OuterPast, string OuterWhere, float CrossY, float Depth, List<string> Notes);

    /// <summary>
    /// The game's face glided to so far in front of a plug of this thickness, raised by <paramref name="dy"/> (the plug
    /// passes its mouth that much lower), and left to settle; with the plug measured as <paramref name="surface"/> has it.
    /// </summary>
    private static SealShot SealScene(float girth, float distance, float dy, string label, BodySurface? surface = null)
    {
        var (world, a, b, plugBody, face) = MouthScene(girth);
        using var keepPlug = plugBody;
        using var keepFace = face;
        if (surface != null)
            a.Surface = surface;
        for (var k = 1; k <= 90; k++)
        {
            face.Place(FaceMouthAt(0.40f + (distance - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / 90f)) + new Vector3(0f, dy, 0f), 180f, 1f);
            world.Frame();
        }

        world.Run(120);
        // As thick as the plug is where it passes the lips.
        var e = MouthOf(b).Enter;
        var radius = LinkEngine.RadiusAtEntrance(a.Plugs[0], e.MouthAlong >= 0f ? e.MouthAlong : e.Outside, e.Girth);
        var (inner, clear, where, clearWhere) = LipsInto(a, face, radius);
        LipsCrossing(face, a.Plugs[0], out var crossing);

        // The edges of the lips alone, without the corners: a plug far wider than the mouth stretches the corners as far as they go.
        var edges = GameEdges.Where(n => LipsCrossing(face, a.Plugs[0], out var at) && MathF.Abs(face.Now(n, 1).Pos.X - at.X) < 0.97f * radius)
            .Select(n => LipInto(a, face, n, radius)).DefaultIfEmpty(0f).ToList();

        // The outer row of each lip: how much of its gap to the edge it kept, and how far it went with the edge, against
        // the share it goes (below it: short) and the edge's own way (past it).
        var (kept, keptWhere, shortBy, pastBy, outerWhere) = (float.MaxValue, string.Empty, 0f, 0f, string.Empty);
        for (var i = 0; i < GameEdges.Length; i++)
        {
            var (now, rest) = RowGap(face, GameOuter[i], GameEdges[i]);
            if (now / rest < kept)
                (kept, keptWhere) = (now / rest, GameOuter[i]);

            var sign = GameEdges[i].StartsWith("j_f_u", StringComparison.Ordinal) ? 1f : -1f;
            var (edge, outer) = (sign * OwnUp(face, GameEdges[i]), sign * OwnUp(face, GameOuter[i]));
            var (low, high) = (LinkEngine.OuterFollows * edge, MathF.Max(edge, LinkEngine.OuterFollows * edge));
            if (low - outer > shortBy || outer - high > pastBy)
                (shortBy, pastBy, outerWhere) = (MathF.Max(shortBy, low - outer), MathF.Max(pastBy, outer - high), GameOuter[i]);
        }

        var lowerOwn = MathF.Max(OwnUp(face, "j_f_dlip_02_l"), OwnUp(face, "j_f_dlip_02_r"));
        return new SealShot(girth, label, radius, inner, clear, where, clearWhere, edges.Max(), edges.Min(), Jaw(face), GameJawLeast(e.MouthAcross), GameCornerSplit(face), lowerOwn,
            kept, keptWhere, shortBy, pastBy, outerWhere, crossing.Y, a.Plugs[0].Depth, world.Notes.ToList());
    }

    /// <summary> A plug's chain measured round its bones only, as one of the game's bodies can be: 2.5, 2.5, 2.3, 2.5, 2.6 and 4.3 cm (as a radius), nothing from side to side. </summary>
    private static BodySurface RoundOnly()
    {
        var surface = new BodySurface();
        var round = new[] { 0.025f, 0.025f, 0.023f, 0.025f, 0.026f, 0.043f };
        for (var i = 0; i < SurfaceRules.ShaftChain.Length; i++)
            surface.SetShaft(SurfaceRules.ShaftChain[i], round[i]);
        return surface;
    }

    /// <summary>
    /// The scenes of <see cref="MouthSeal"/>: thin, usual and thick half in, all the way in straight, and all the way in
    /// with the mouth where it took the plug half in (it passes the lips lower); all the way in straight also between and
    /// thicker; and a plug measured round its bones only (see <see cref="RoundOnly"/>), half and all the way in.
    /// </summary>
    private static List<SealShot> SealScenes()
    {
        var shots = new List<SealShot>();
        foreach (var girth in new[] { 0.6f, 1.0f, 1.4f })
        {
            var half = SealScene(girth, 0.09f, 0f, "half in");
            shots.Add(half);
            shots.Add(SealScene(girth, GameAllIn, 0f, "all the way in"));
            shots.Add(SealScene(girth, GameAllIn, GameTongueTip.Y - half.CrossY, "all the way in, mouth as half in"));
        }

        foreach (var girth in new[] { 0.8f, 1.2f, 1.7f })
            shots.Add(SealScene(girth, GameAllIn, 0f, "all the way in"));

        shots.Add(SealScene(1f, 0.09f, 0f, "measured round only, half in", RoundOnly()));
        shots.Add(SealScene(1f, GameAllIn, 0f, "measured round only, all the way in", RoundOnly()));
        return shots;
    }

    private static void MouthSeal(T t)
    {
        var shots = SealScenes();
        string Row(SealShot s) => $"{s.Girth:F1} {s.Label} ({Cm(s.Depth)} cm, radius {Mm(s.Radius)} mm): {Mm(s.Clear)} ({s.ClearWhere}) to {Mm(s.Inner)} ({s.Where})";
        var sealing = shots.Where(s => s.Girth <= 1.4f).ToList();
        t.Check($"mouth{FaceWord}, sealed: up to 1.4 thick, half and all the way in, the inside of every lip edge and corner over or under the plug rests on its skin "
                + $"where it passes the lips, from 0.5 mm clear of it to 2 mm into it, in mm ({string.Join("; ", sealing.Select(Row))})",
            sealing.All(s => s.Inner <= 0.002f && s.Clear >= -0.0005f));
        var wide = shots.Where(s => s.Girth > 1.4f).ToList();
        t.Check($"mouth{FaceWord}, sealed: 1.7 thick all the way in, wider than the mouth: the edges of both lips still rest on it, the corners go out as far as they go "
                + $"({string.Join("; ", wide.Select(s => $"{Row(s)}; edges {Mm(s.EdgesClear)} to {Mm(s.EdgesInner)}"))})",
            wide.All(s => s.EdgesInner <= 0.002f && s.EdgesClear >= -0.0005f));

        t.Check($"mouth{FaceWord}, corners: the two bones of each corner move as one, their gap changing at most {Mm(shots.Max(s => s.CornerSplit))} mm in these scenes",
            shots.All(s => s.CornerSplit < 0.001f));

        // However far the edge of a lip goes, its outer row keeps at least RowsKeep of the gap to it: never turned inside out.
        var kept = shots.MinBy(s => s.RowsKept)!;
        t.Check($"mouth{FaceWord}, rows: the outer row of each lip keeps at least {LinkEngine.RowsKeep:F1} of its gap to the edge, never crossing it: "
                + $"{kept.RowsKept:F2} at the least ({kept.Girth:F1} {kept.Label}, {kept.RowsWhere})",
            shots.All(s => s.RowsKept >= LinkEngine.RowsKeep - 0.05f));
        var outer = shots.MaxBy(s => MathF.Max(s.OuterShort, s.OuterPast))!;
        t.Check($"mouth{FaceWord}, rows: the outer row goes {LinkEngine.OuterFollows:F1} as far as its edge, further only to keep that gap and never further than the edge, "
                + $"within {Mm(MathF.Max(outer.OuterShort, outer.OuterPast))} mm ({outer.Girth:F1} {outer.Label}, {outer.OuterWhere})",
            shots.All(s => s.OuterShort < 0.0005f && s.OuterPast < 0.0005f));

        // The jaw goes by where the plug passes the front of the lips: where it rises a little further in, the lower lip
        // comes up the last bit by itself. At its least for the plug's thickness the jaw opens no less, however high it passes.
        t.Check($"mouth{FaceWord}, jaw: it opens no wider than the lower lip needs or its least for that thickness: the lower lip comes up by itself at most 2 mm, "
                + $"or the jaw is at its least ({string.Join("; ", shots.Select(s => $"{s.Girth:F1} {s.Label}: jaw {s.Jaw:F1} deg (least {s.Least:F1}), lower lip {Mm(s.LowerOwn)} mm up by itself"))})",
            shots.All(s => (s.LowerOwn < 0.002f || s.Jaw <= s.Least + 1f) && s.Jaw >= s.Least - 0.5f && s.Jaw <= LinkEngine.MouthJawMost + LinkEngine.MouthJawDeep + 0.05f));

        var said = shots.SelectMany(s => s.Notes).Where(n => n.Contains("the mouth goes round the plug", StringComparison.Ordinal)).Distinct().ToList();
        t.Check($"mouth{FaceWord}, log: it says how thick the plug is where it passes the lips, and that the corners are the outermost lip bones ({said.FirstOrDefault()})",
            said.Count > 0 && said.All(n => n.Contains("20 lip bones, 2 corners", StringComparison.Ordinal) && n.Contains("cm from its base", StringComparison.Ordinal)));

        // Through strokes the corners stay as one too.
        var (world, _, _, plugBody, face) = MouthScene(1f);
        using (plugBody)
        using (face)
        {
            MouthGlide(world, face, 0.40f, 0.10f, 1.5f, 60f);
            var split = 0f;
            for (var k = 1; k <= 240; k++)
            {
                face.Place(FaceMouthAt(0.10f + (GameAllIn - 0.10f) * 0.5f * (1f - MathF.Cos(2f * MathF.PI * 1.5f * k / 60f))), 180f, 1f);
                world.Frame();
                split = MathF.Max(split, GameCornerSplit(face));
            }

            t.Check($"mouth{FaceWord}, corners: through strokes all the way in and out, the gap of a corner's two bones changes at most {Mm(split)} mm", split < 0.001f);
        }

        MouthSealSteady(t);
    }

    // ---- one jaw for one place ----

    /// <summary>
    /// The game's face all the way in, or as far as <paramref name="distance"/> has it, raised by <paramref name="dy"/>,
    /// glided there and left to settle; then watched for 2 s: the jaw's least and most, and the plug's depth.
    /// </summary>
    private static (float JawLow, float JawHigh, float Depth) SealStill(float girth, float distance, float dy, float fps = 60f)
    {
        var (world, a, _, plugBody, face) = MouthScene(girth);
        using var keepPlug = plugBody;
        using var keepFace = face;
        var dt = 1f / fps;
        var glide = (int)(1.5f * fps);
        for (var k = 1; k <= glide; k++)
        {
            face.Place(FaceMouthAt(0.40f + (distance - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / (float)glide)) + new Vector3(0f, dy, 0f), 180f, 1f);
            world.Frame(dt);
        }

        world.Run((int)(2.5f * fps), dt);
        var (low, high) = (float.MaxValue, float.MinValue);
        for (var k = 0; k < (int)(2f * fps); k++)
        {
            world.Frame(dt);
            (low, high) = (MathF.Min(low, Jaw(face)), MathF.Max(high, Jaw(face)));
        }

        return (low, high, a.Plugs[0].Depth);
    }

    /// <summary>
    /// The jaw has one angle for each place, whichever way it got there: all the way in, the face moved slowly from a
    /// plug 2 cm below to 4 cm above and back gives the same jaw both ways, without a jump; the same still scene a little
    /// thicker, or the face a little closer, a little different; it settles in each; and through strokes it never closes
    /// past its least nor swings faster than the plug's moves need. Each of these caught a jaw that could stay shut or
    /// wide open with the plug all the way in.
    /// </summary>
    private static void MouthSealSteady(T t)
    {
        // The face moved slowly up and down with the plug all the way in, there and back.
        var (world, a, _, plugBody, face) = MouthScene(1f);
        using (plugBody)
        using (face)
        {
            const float fps = 60f, dt = 1f / fps, from = 0.02f, to = -0.04f, seconds = 6f;
            for (var k = 1; k <= 90; k++)
            {
                face.Place(FaceMouthAt(0.40f + (GameAllIn - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / 90f)) + new Vector3(0f, from, 0f), 180f, 1f);
                world.Frame(dt);
            }

            world.Run(90, dt);
            var frames = (int)(seconds * fps);
            var (there, back) = (new float[frames + 1], new float[frames + 1]);
            var (step, lastJaw, depthStep, lastDepth) = (0f, Jaw(face), 0f, a.Plugs[0].Depth);
            for (var pass = 0; pass < 2; pass++)
            {
                for (var k = 0; k <= frames; k++)
                {
                    var share = pass == 0 ? k / (float)frames : 1f - k / (float)frames;
                    face.Place(FaceMouthAt(GameAllIn) + new Vector3(0f, from + (to - from) * share, 0f), 180f, 1f);
                    world.Frame(dt);
                    var jaw = Jaw(face);
                    (step, depthStep) = (MathF.Max(step, MathF.Abs(jaw - lastJaw)), MathF.Max(depthStep, MathF.Abs(a.Plugs[0].Depth - lastDepth)));
                    (lastJaw, lastDepth) = (jaw, a.Plugs[0].Depth);
                    if (pass == 0)
                        there[k] = jaw;
                    else
                        back[frames - k] = jaw;
                }

                world.Run(60, dt);
                lastJaw = Jaw(face);
            }

            var (low, high) = (there.Min(), there.Max());

            // And in steps of 5 mm, held still at each: the same jaw at each height both ways.
            const int steps = 12;
            var (down, up) = (new float[steps + 1], new float[steps + 1]);
            for (var pass = 0; pass < 2; pass++)
            {
                for (var k = 0; k <= steps; k++)
                {
                    var at = pass == 0 ? k : steps - k;
                    face.Place(FaceMouthAt(GameAllIn) + new Vector3(0f, from + (to - from) * at / steps, 0f), 180f, 1f);
                    world.Run(90, dt);
                    (pass == 0 ? down : up)[at] = Jaw(face);
                }
            }

            var apart = down.Zip(up, (p, q) => MathF.Abs(p - q)).Max();
            t.Check($"mouth{FaceWord}, steady: all the way in, the face moved from a plug 2 cm below to 4 cm above in {seconds:F0} s and back: the jaw goes {low:F1} to {high:F1} deg, "
                    + $"{step:F2} deg a frame at the most ({step * fps:F0} deg/s), the depth {Mm(depthStep)} mm a frame; held still every 5 mm, the jaw is the same both ways "
                    + $"within {apart:F2} deg ({string.Join(", ", down.Select(j => j.ToString("F1", CultureInfo.InvariantCulture)))})",
                step < 0.4f && apart < 0.5f && depthStep < 0.002f);
        }

        // A little thicker, from 3 cm above, all the way in: a little more jaw each time.
        var sweep = new List<(float Girth, float JawLow, float JawHigh, float Depth)>();
        for (var girth = 1f; girth <= 1.2501f; girth += 0.025f)
        {
            var (low, high, depth) = SealStill(girth, GameAllIn, -0.03f);
            sweep.Add((girth, low, high, depth));
        }

        var thicker = sweep.Zip(sweep.Skip(1), (p, q) => (Jaw: MathF.Abs(q.JawHigh - p.JawHigh), Depth: MathF.Abs(q.Depth - p.Depth))).ToList();
        t.Check($"mouth{FaceWord}, steady: from 3 cm above, all the way in, 1.0 to 1.25 thick in steps of 0.025: the jaw {string.Join(", ", sweep.Select(s => s.JawHigh.ToString("F1", CultureInfo.InvariantCulture)))} deg, "
                + $"at most {thicker.Max(d => d.Jaw):F2} deg and {Mm(thicker.Max(d => d.Depth))} mm of depth from one to the next; each settles (swing at most {sweep.Max(s => s.JawHigh - s.JawLow):F2} deg)",
            thicker.All(d => d.Jaw < 1.5f && d.Depth < 0.003f) && sweep.All(s => s.JawHigh - s.JawLow < 0.3f));

        // The face a little closer each time, straight and from 3 cm above: the plug never ends up less far in.
        var closer = new List<string>();
        var closerOk = true;
        foreach (var dy in new[] { 0f, -0.03f })
        {
            var rows = new List<(float Distance, float JawLow, float JawHigh, float Depth)>();
            for (var distance = 0.07f; distance >= GameAllIn - 1e-4f; distance -= 0.005f)
            {
                var (low, high, depth) = SealStill(1f, distance, dy);
                rows.Add((distance, low, high, depth));
            }

            closerOk &= rows.Zip(rows.Skip(1), (p, q) => q.Depth >= p.Depth - 0.0025f).All(x => x) && rows.All(r => r.JawHigh - r.JawLow < 0.3f);
            closer.Add($"{(dy == 0f ? "straight" : "from 3 cm above")}: " + string.Join(", ", rows.Select(r => $"{r.Distance * 100f:F1} cm {Cm(r.Depth)} in, jaw {r.JawHigh:F1}")));
        }

        t.Check($"mouth{FaceWord}, steady: the face 7 to 3.5 cm away in steps of 0.5 cm: the plug never ends up more than 2.5 mm less far in as the face comes 5 mm closer "
                + $"(where the jaw closes to the plug, the tip of the tongue comes forward with it), and the jaw settles in each ({string.Join("; ", closer)})", closerOk);

        // Strokes from 6 cm to all the way in, straight and from 1 to 3 cm above.
        var strokes = new List<string>();
        var strokesOk = true;
        var (fastest, fastestWhere) = (0f, string.Empty);
        foreach (var girth in new[] { 0.8f, 1.0f, 1.2f })
        foreach (var dy in new[] { 0f, -0.01f, -0.02f, -0.03f })
        foreach (var fps in new[] { 60f, 144f })
        {
            var (w, plug, mouth, body, f) = MouthScene(girth);
            using var keepPlug = body;
            using var keepFace = f;
            var dt = 1f / fps;
            for (var k = 1; k <= (int)(1.5f * fps); k++)
            {
                f.Place(FaceMouthAt(0.40f + (0.06f - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / (1.5f * fps))) + new Vector3(0f, dy, 0f), 180f, 1f);
                w.Frame(dt);
            }

            w.Run((int)(1.5f * fps), dt);
            var (speed, lowest, lastJaw, least) = (0f, float.MaxValue, Jaw(f), float.MaxValue);
            for (var k = 1; k <= (int)(4f * fps); k++)
            {
                f.Place(FaceMouthAt(0.06f + (GameAllIn - 0.06f) * 0.5f * (1f - MathF.Cos(MathF.PI * k * dt))) + new Vector3(0f, dy, 0f), 180f, 1f);
                w.Frame(dt);
                var jaw = Jaw(f);
                (speed, lowest, lastJaw) = (MathF.Max(speed, MathF.Abs(jaw - lastJaw) / dt), MathF.Min(lowest, jaw), jaw);
                least = MathF.Min(least, GameJawLeast(MouthOf(mouth).Enter.MouthAcross));
            }

            var label = $"{girth:F1} {(dy == 0f ? "straight" : $"{-dy * 100f:F0} cm above")}";
            strokesOk &= speed < 100f && lowest > least - 0.5f;
            if (speed > fastest)
                (fastest, fastestWhere) = (speed, $"{label} at {fps:F0} fps");
            if (fps == 60f)
                strokes.Add($"{label}: jaw {lowest:F1} (least {least:F1}) up, {speed:F0} deg/s");
        }

        t.Check($"mouth{FaceWord}, steady: strokes from 6 cm to all the way in, twice in 4 s, 0.8 to 1.2 thick, straight and from 1 to 3 cm above, at 60 and 144 fps: "
                + $"the jaw never closes past its least nor turns faster than 100 deg/s, at the most {fastest:F0} ({fastestWhere}); at 60 fps: {string.Join("; ", strokes)}", strokesOk);
    }

    // ---- how thick the plug is at the lips ----

    /// <summary>
    /// A plug's chain measured as a modelled penis can be: round its chain far thicker at its base (what hangs below it)
    /// and at its tip than along it, from side to side as thick as it is (a little more at its base), but for a tip that
    /// flares as wide as <paramref name="tip"/>, in metres.
    /// </summary>
    private static BodySurface ThickEnds(float tip = 0.018f)
    {
        var surface = new BodySurface();
        var (round, across) = (new[] { 0.045f, 0.03f, 0.016f, 0.016f, 0.017f, 0.043f }, new[] { 0.020f, 0.018f, 0.016f, 0.016f, 0.017f, tip });
        for (var i = 0; i < SurfaceRules.ShaftChain.Length; i++)
        {
            surface.SetShaft(SurfaceRules.ShaftChain[i], round[i]);
            surface.SetShaftAcross(SurfaceRules.ShaftChain[i], across[i]);
        }

        return surface;
    }

    private static void MouthSizeAtLips(T t)
    {
        // Half in and all the way in, the mouth goes round the shaft as thick as it is where it passes the lips.
        var rows = new List<(float Distance, float Across, float Along, string Note)>();
        foreach (var distance in new[] { 0.09f, 0.02f })
        {
            var (world, a, b, plugBody, face) = MouthScene(1f);
            using var keepPlug = plugBody;
            using var keepFace = face;
            a.Surface = ThickEnds();
            MouthGlide(world, face, 0.40f, distance, 1.5f, 60f);
            world.Run(120);
            var e = MouthOf(b).Enter;
            rows.Add((distance, e.MouthAcross, e.MouthAlong, world.Notes.FirstOrDefault(n => n.Contains("the mouth goes round the plug", StringComparison.Ordinal)) ?? "nothing said"));
        }

        t.Check($"mouth, size: a plug measured round its chain 9 cm across at its base and 8.6 at its tip, 3.2 along its middle (side to side 4, 3.6 and 3.2): "
                + $"at the lips the mouth takes it as thick as it is from side to side where it passes them ({string.Join("; ", rows.Select(r => $"{r.Distance * 100f:F0} cm away: {Cm(2f * r.Across)} cm across, {Cm(r.Along)} cm from its base"))})",
            rows.All(r => r.Across is > 0.0155f and < 0.0205f) && rows[0].Across < 0.017f);

        var said = rows[0].Note;
        t.Check($"mouth, size: the log says how thick it is where it passes the lips and where that was ({said})",
            said.Contains("cm across where it passes the lips (at iv_ochinko_", StringComparison.Ordinal) && said.Contains("cm from its base", StringComparison.Ordinal));

        // A tip that flares far wider is kept to what its middle allows.
        var middle = 0.5f * (0.017f + 0.018f);
        var tip = RadiusFor(ThickEnds(0.040f), 1f, out var before);
        t.Check($"mouth, size: at a tip measured {Cm(2f * before)} cm across it is taken as {Cm(2f * tip)} cm across: {LinkEngine.ShaftMiddleMost:F2} times its middle at the most",
            MathF.Abs(tip - LinkEngine.ShaftMiddleMost * middle) < 0.0005f && before > 0.035f);

        ShaftAcross(t);
    }

    /// <summary> How thick the made-up plug with a measured chain is so far along it as a share of its length, as the mouth takes it, and before that was kept to its middle. </summary>
    private static float RadiusFor(BodySurface surface, float share, out float before)
    {
        using var body = PlugBody(Vector3.Zero, 0f);
        var world = new World();
        var a = world.Add(body, "Aria");
        a.Surface = surface;
        world.Frame();
        var plug = a.Plugs[0];

        // The chain straight, as it rests: from its base along each bone, and on as far again past the last.
        var length = 0f;
        for (var i = 0; i <= plug.Count; i++)
        {
            var bone = SurfaceRules.ShaftChain[Math.Min(i, SurfaceRules.ShaftChain.Length - 1)];
            plug.ChainWorld[i] = body.WorldNow(bone) + (i >= SurfaceRules.ShaftChain.Length ? new Vector3(0f, 0f, -0.025f * (i - SurfaceRules.ShaftChain.Length + 1)) : Vector3.Zero);
            if (i > 0)
                length += Vector3.Distance(plug.ChainWorld[i - 1], plug.ChainWorld[i]);
        }

        return LinkEngine.RadiusAtLips(plug, share * length, 1f, out _, out before);
    }

    /// <summary>
    /// The skin of a penis measured from side to side, from a made-up model whose chain runs along the top of the shaft
    /// and whose base has more hanging below it: half as wide as the shaft is, where the measure round the chain is far more.
    /// </summary>
    private static void ShaftAcross(T t)
    {
        var bind = new BindPose();
        bind.Add("n_root", -1, Vector3.Zero);
        bind.Add("j_kosi", 0, new Vector3(0f, 0.9f, 0f));
        for (var i = 0; i < 6; i++)
            bind.Add(SurfaceRules.ShaftChain[i], i == 0 ? 1 : i + 1, new Vector3(0f, 0.85f, 0.05f + 0.025f * i));

        const float radius = 0.016f;
        var bones = new List<string> { "j_kosi" };
        bones.AddRange(SurfaceRules.ShaftChain);
        var at = new List<Vector3>();
        var carried = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            for (var k = 0; k < 24; k++)
            {
                for (var ring = 0; ring < 2; ring++)
                {
                    // The shaft's middle 1.2 cm below its chain.
                    var angle = k * MathF.PI * 2f / 24f;
                    at.Add(new Vector3(MathF.Cos(angle) * radius, 0.838f + MathF.Sin(angle) * radius, 0.05f + 0.025f * i + (ring - 0.5f) * 0.008f));
                    carried.Add(1 + i);
                }
            }
        }

        // What hangs below the base, carried by the base's bone.
        for (var k = 0; k < 40; k++)
        {
            var angle = k * MathF.PI * 2f / 40f;
            at.Add(new Vector3(MathF.Cos(angle) * 0.012f, 0.80f + MathF.Sin(angle) * 0.02f, 0.055f));
            carried.Add(1);
        }

        var mesh = new MdlGeometry.Mesh { Positions = at.ToArray(), Influences = 4, BoneOf = new ushort[at.Count * 4], Weights = new byte[at.Count * 4] };
        Array.Fill(mesh.BoneOf, MdlGeometry.NoBone);
        var indices = new List<ushort>();
        for (var v = 0; v < at.Count; v++)
        {
            (mesh.BoneOf[v * 4], mesh.Weights[v * 4]) = ((ushort)carried[v], 255);
            indices.AddRange([(ushort)v, (ushort)((v + 1) % at.Count), (ushort)((v + 2) % at.Count)]);
        }

        mesh.Indices = indices.ToArray();
        var model = new MdlGeometry { Version = MdlGeometry.Version6, Bones = bones.ToArray(), Meshes = [mesh] };
        var job = new SurfaceJob { Kind = 101, Bind = bind };
        job.Models.Add(new SurfaceJob.ModelSeen("made-up.mdl", string.Empty, uint.MaxValue));
        job.Spots.Add(PartTemplates.NewSpots(PartTemplates.Shaft)[0]);
        var said = new List<string>();
        var surface = SurfaceWork.Run(job, _ => (model, string.Empty), null, said);
        var (round, across) = (0f, 0f);
        if (surface != null)
        {
            surface.TryShaft("iv_ochinko_c", out round);
            surface.TryShaftAcross("iv_ochinko_c", out across);
        }

        var line = said.FirstOrDefault(x => x.Contains("penis", StringComparison.Ordinal)) ?? "nothing said";
        t.Check($"mouth, size: a shaft {Cm(2f * radius)} cm across whose chain runs 1.2 cm above its middle: from side to side it is measured {Cm(2f * across)} cm across, "
                + $"round its chain {Cm(2f * round)} ({line})",
            MathF.Abs(across - radius) < 0.0015f && round > radius + 0.004f && line.Contains("half as wide from side to side", StringComparison.Ordinal));
    }

    // ---- a picture ----

    /// <summary>
    /// The game face's lips from the front: above, round a thin, a usual and a thick plug half in, and the usual one all
    /// the way in with the mouth where it took it half in; below, round a thin, a usual, a thick and a thicker plug all the
    /// way in, straight. Each lip edge (pink) and corner (blue), the outer rows (dark pink), and the plug's round where it
    /// passes the front of the lips (orange) and where it passes the middle of the lower lip, which the jaw takes back
    /// into the mouth (yellow). Grey dots are where the animation has the bones, small white ones the inside of each lip
    /// edge. "mouth-pictures FOLDER WORD game" writes FOLDER\mouth-seal-WORD.png.
    /// </summary>
    public static void DrawGameMouth(string folder, string word)
    {
        Directory.CreateDirectory(folder);
        var was = onGameFace;
        onGameFace = true;
        try
        {
            const int cell = 300, top = 28;
            const float scale = 4000f;
            var scenes = new List<(string Label, float Girth, float Distance, float Dy)>();
            foreach (var girth in new[] { 0.6f, 1.0f, 1.4f })
                scenes.Add(($"{girth:F1} half in", girth, 0.09f, 0f));
            var usualHalf = SealScene(1f, 0.09f, 0f, "half in");
            scenes.Add(("1.0 all in, mouth as half in", 1f, GameAllIn, GameTongueTip.Y - usualHalf.CrossY));
            foreach (var girth in new[] { 0.6f, 1.0f, 1.4f, 1.7f })
                scenes.Add(($"{girth:F1} all the way in", girth, GameAllIn, 0f));

            const int columns = 4;
            var rows = (scenes.Count + columns - 1) / columns;
            var width = cell * columns;
            var height = (top + cell) * rows;
            var rgb = new byte[width * height * 3];
            Array.Fill(rgb, (byte)24);
            var png = typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!;
            var text = typeof(HandPicture).GetMethod("Text", BindingFlags.NonPublic | BindingFlags.Static)!;
            void Say(int x, int y, string words, (byte, byte, byte) colour) => text.Invoke(null, [rgb, width, x, y, words.ToUpperInvariant(), colour]);
            var (clipX, clipY) = (0, 0);
            void Dot(int x, int y, int r, (byte R, byte G, byte B) c)
            {
                for (var dy = -r; dy <= r; dy++)
                {
                    for (var dx = -r; dx <= r; dx++)
                    {
                        var (px, py) = (x + dx, y + dy);
                        if (dx * dx + dy * dy <= r * r && px >= clipX + 1 && px < clipX + cell - 1 && py >= clipY + 1 && py < clipY + cell - 1)
                            (rgb[(py * width + px) * 3], rgb[(py * width + px) * 3 + 1], rgb[(py * width + px) * 3 + 2]) = c;
                    }
                }
            }

            void Line(float x0, float y0, float x1, float y1, (byte, byte, byte) c)
            {
                var steps = (int)Math.Min(MathF.Max(MathF.Abs(x1 - x0), MathF.Abs(y1 - y0)) + 1, 4000f);
                for (var k = 0; k <= steps; k++)
                    Dot((int)(x0 + (x1 - x0) * k / steps), (int)(y0 + (y1 - y0) * k / steps), 0, c);
            }

            string[] upper = ["j_f_uslip_r", "j_f_umlip_02_r", "j_f_ulip_02_r", "j_f_ulip_02_l", "j_f_umlip_02_l", "j_f_uslip_l"];
            string[] lower = ["j_f_dslip_r", "j_f_dmlip_02_r", "j_f_dlip_02_r", "j_f_dlip_02_l", "j_f_dmlip_02_l", "j_f_dslip_l"];
            string[] upperOut = ["j_f_umlip_01_r", "j_f_ulip_01_r", "j_f_ulip_01_l", "j_f_umlip_01_l"];
            string[] lowerOut = ["j_f_dmlip_01_r", "j_f_dlip_01_r", "j_f_dlip_01_l", "j_f_dmlip_01_l"];
            for (var c = 0; c < scenes.Count; c++)
            {
                var (label, girth, distance, rise) = scenes[c];
                var (world, a, b, plugBody, face) = MouthScene(girth);
                using var keepPlug = plugBody;
                using var keepFace = face;
                for (var k = 1; k <= 90; k++)
                {
                    face.Place(FaceMouthAt(0.40f + (distance - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / 90f)) + new Vector3(0f, rise, 0f), 180f, 1f);
                    world.Frame();
                }

                world.Run(120);
                var e = MouthOf(b).Enter;
                var radius = LinkEngine.RadiusAtEntrance(a.Plugs[0], e.MouthAlong >= 0f ? e.MouthAlong : e.Outside, e.Girth);
                var (inner, clear, _, _) = LipsInto(a, face, radius);
                var (cx, cy) = (c % columns * cell, c / columns * (top + cell));
                (clipX, clipY) = (cx, cy);
                Say(cx + 8, cy + 4, label, (230, 230, 230));
                Say(cx + 8, cy + 14, $"jaw {Jaw(face):F1} deg  lips {Mm(clear)} to {Mm(inner)} mm in", (170, 170, 170));
                (clipX, clipY) = (cx, cy + top);
                var (ox, oy) = (clipX + cell / 2, clipY + cell / 2);
                var centre = new Vector3(0f, GameMouthLine - 0.006f, 0f);

                // From the front the face's left is on the right, as seen by someone before it.
                (float X, float Y) At(Vector3 p) => (ox - (p.X - centre.X) * scale, oy - (p.Y - centre.Y) * scale);

                // The plug where it passes the front of the lips, and where it passes the middle of the lower lip.
                var chain = Enumerable.Range(0, a.Plugs[0].Count + 1).Select(i => ModelOf(face, a.Plugs[0].ChainWorld[i])).ToArray();
                var front = RestingLips(face).Max(l => face.Now(l.Name, 1).Pos.Z);
                foreach (var (depth, colour) in new[] { (front, ((byte)240, (byte)150, (byte)60)), (face.Now("j_f_dlip_02_l", 1).Pos.Z, ((byte)230, (byte)210, (byte)80)) })
                {
                    for (var i = 0; i + 1 < chain.Length; i++)
                    {
                        if ((chain[i].Z - depth) * (chain[i + 1].Z - depth) > 0f || MathF.Abs(chain[i + 1].Z - chain[i].Z) < 1e-7f)
                            continue;

                        var mid = chain[i] + (chain[i + 1] - chain[i]) * ((depth - chain[i].Z) / (chain[i + 1].Z - chain[i].Z));
                        var (sx, sy) = At(mid);
                        for (var k = 0; k < 720; k++)
                            Dot((int)(sx + MathF.Cos(k * MathF.PI / 360f) * radius * scale), (int)(sy + MathF.Sin(k * MathF.PI / 360f) * radius * scale), 0, colour);
                        break;
                    }
                }

                foreach (var (line, colour) in new[] { (upper, ((byte)255, (byte)120, (byte)170)), (lower, ((byte)255, (byte)120, (byte)170)), (upperOut, ((byte)150, (byte)90, (byte)120)), (lowerOut, ((byte)150, (byte)90, (byte)120)) })
                {
                    for (var k = 0; k + 1 < line.Length; k++)
                    {
                        var (p, q) = (At(face.Now(line[k], 1).Pos), At(face.Now(line[k + 1], 1).Pos));
                        Line(p.X, p.Y, q.X, q.Y, colour);
                    }
                }

                foreach (var name in GameLips)
                {
                    var rest = At(face.Rest(name).Pos);
                    Dot((int)rest.X, (int)rest.Y, 2, (90, 90, 90));
                }

                foreach (var name in GameLips)
                {
                    var now = At(face.Now(name, 1).Pos);
                    var colour = name.Contains("slip", StringComparison.Ordinal) ? ((byte)120, (byte)200, (byte)255)
                        : name.Contains("01_", StringComparison.Ordinal) ? ((byte)170, (byte)110, (byte)140) : ((byte)255, (byte)120, (byte)170);
                    Dot((int)now.X, (int)now.Y, 3, colour);
                }

                // Where the inside of each lip edge lies, toward the other lip: what rests on the plug's skin.
                foreach (var name in GameEdges)
                {
                    var inside = At(face.Now(name, 1).Pos + Vector3.UnitY * (name.StartsWith("j_f_u", StringComparison.Ordinal) ? -GameInside(name) : GameInside(name)));
                    Dot((int)inside.X, (int)inside.Y, 1, (240, 240, 240));
                }
            }

            var path = Path.Combine(folder, $"mouth-seal-{word}.png");
            File.WriteAllBytes(path, (byte[])png.Invoke(null, [width, height, rgb])!);
            Console.WriteLine(path);
        }
        finally
        {
            onGameFace = was;
        }
    }

    // ---- the numbers, for looking into it ----

    /// <summary> "mouthsweep game": the game's face in the scenes of <see cref="MouthSeal"/>, lip by lip. </summary>
    public static void ProbeGameMouth()
    {
        var was = onGameFace;
        onGameFace = true;
        try
        {
            foreach (var s in SealScenes())
            {
                Console.WriteLine($"{s.Girth:F1} {s.Label}: radius {Mm(s.Radius)} mm, {Cm(s.Depth)} cm in, the plug {Mm(s.CrossY - GameMouthLine)} mm off the mouth line at the lips: "
                                  + $"jaw {s.Jaw:F1} deg (least {s.Least:F1}), lips {Mm(s.Clear)} ({s.ClearWhere}) to {Mm(s.Inner)} mm ({s.Where}) into its skin, corners split {Mm(s.CornerSplit)} mm, "
                                  + $"lower lip {Mm(s.LowerOwn)} mm up by itself, outer rows keep {s.RowsKept:F2} of their gap ({s.RowsWhere})");
            }
        }
        finally
        {
            onGameFace = was;
        }
    }
}
