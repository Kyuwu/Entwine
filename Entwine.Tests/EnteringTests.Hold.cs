using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Seen in the game: a plug in a socket let go and took hold again every time its body's pose changed, and when that
/// body was put right where the other one stood (a companion standing in for an emote), so the opening started over
/// each time and the log said it opened again as it let go. And what opened and bulged moved bones whose skin follows
/// them only a third or a tenth (Rue+), so the skin hardly moved: the amounts are now for the skin, and said in the log.
/// </summary>
internal static partial class EnteringTests
{
    private static void RunHold(T t)
    {
        StaysInThroughPoseChanges(t);
        StaysInWhileStandingIn(t);
        LetsGoWhenPulledOut(t);
        ComesBackWithoutStartingOver(t);
        OpensBySkin(t);
        BulgesBySkin(t);
        SkinShareMeasured(t);
    }

    /// <summary> Points the plug body's chain up by so many degrees from straight ahead, as another pose of its animation would. </summary>
    private static void Aim(FakeCharacter plugBody, float upDegrees)
    {
        var way = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -upDegrees * MathF.PI / 180f));
        var root = new Vector3(0f, 0.85f, 0.05f);
        for (var i = 1; i < 6; i++)
            plugBody.Rest($"iv_ochinko_{(char)('a' + i)}").Pos = root + way * (0.025f * i);
    }

    private static int Count(World world, string text) => world.Notes.Count(n => n.Contains(text, StringComparison.Ordinal));

    private static void StaysInThroughPoseChanges(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.06f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(150);
        var plug = a.Plugs[0];
        var front = b.Sockets[0];
        t.Check($"stays in: in to begin with ({plug.Depth * 100f:F1} cm)", ReferenceEquals(plug.Target, front) && plug.Depth > 0.03f && Count(world, "\" -> ") == 1);

        // The animation turns the chain well up and back over a second and a half, past the widest angle a plug
        // takes a socket at, while the other body sways a little: a new pose, a step.
        var weakest = 1f;
        var shallowest = 1f;
        for (var k = 0; k < 90; k++)
        {
            Aim(plugBody, 85f * MathF.Sin(k / 90f * MathF.PI));
            body.Place(At(0.06f + 0.015f * MathF.Sin(k * 0.21f)) + new Vector3(0.01f * MathF.Sin(k * 0.13f), 0f, 0f), 180f, 1f);
            world.Frame();
            weakest = MathF.Min(weakest, plug.Weight);
            shallowest = MathF.Min(shallowest, plug.Depth);
        }

        Aim(plugBody, 0f);
        body.Place(At(0.06f), 180f, 1f);
        world.Run(60);
        t.Check($"stays in: a pose that points the plug up to 85 degrees away, and a sway, keep it in (strength at least {weakest:F2}, at least {shallowest * 100f:F1} cm in)",
            ReferenceEquals(plug.Target, front) && Count(world, "let go of") == 0 && Count(world, "\" -> ") == 1 && weakest > 0.8f && shallowest > 0f);
        t.Check($"stays in: and the log says it opens once ({Count(world, "opens:")})", Count(world, "opens:") == 1);
    }

    private static void StaysInWhileStandingIn(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.06f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(150);
        var plug = a.Plugs[0];
        var front = b.Sockets[0];
        var open = front.Enter.Open;

        // Put right where the other body stands, facing the way it faces, for a second: as a companion standing in
        // for its owner's emote is.
        plugBody.Place(At(0.06f), 180f, 1f);
        var weakest = 1f;
        var leastOpen = 1f;
        for (var k = 0; k < 60; k++)
        {
            world.Frame();
            weakest = MathF.Min(weakest, plug.Weight);
            leastOpen = MathF.Min(leastOpen, front.Enter.Open);
        }

        t.Check($"standing in: put where the other stands, the plug keeps its socket (strength at least {weakest:F2}, open at least {leastOpen:F2} of {open:F2})",
            ReferenceEquals(plug.Target, front) && Count(world, "let go of") == 0 && weakest > 0.35f && leastOpen > 0.5f);

        // Then it walks back to where it stood, turning round, in a second.
        for (var k = 1; k <= 60; k++)
        {
            var u = DeformMath.SmoothStep(0f, 1f, k / 60f);
            plugBody.Place(Vector3.Lerp(At(0.06f), Vector3.Zero, u), 180f * (1f - u), 1f);
            world.Frame();
        }

        world.Run(120);
        t.Check($"standing in: back in its place it is in again ({plug.Depth * 100f:F1} cm), the log saying it opens no more than once ({Count(world, "opens:")})",
            ReferenceEquals(plug.Target, front) && plug.Depth > 0.03f && plug.Weight > 0.9f && Count(world, "opens:") == 1);
    }

    private static void LetsGoWhenPulledOut(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.06f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(150);
        var plug = a.Plugs[0];

        // Walks away at a walking pace: it lets go within a second.
        var frames = 0;
        while (frames < 120 && plug.Target != null)
        {
            body.Place(At(0.06f + 1.4f * frames / 60f), 180f, 1f);
            world.Frame();
            frames++;
        }

        t.Check($"lets go: walked away from, it lets go within a second ({frames / 60f:F2} s)", plug.Target == null && frames < 60 && Count(world, "let go of") == 1);

        world.Run(150);
        t.Check($"lets go: the log says it opened once and closed once, nothing about opening as it let go ({Count(world, "opens:")} and {Count(world, "has closed again")})",
            Count(world, "opens:") == 1 && Count(world, "has closed again") == 1 && b.Sockets[0].Enter.Open == 0f && body.PoseIsUntouched(out _));

        // Pulled out slowly to just out of reach, and kept there: it lets go once that has lasted a moment.
        using var plugBody2 = PlugBody(Vector3.Zero, 0f);
        using var body2 = Body(At(0.06f), 180f);
        var (world2, a2, _) = Scene(plugBody2, body2);
        world2.Run(150);
        Walk(world2, body2, At, 0.06f, 0.40f, 0.004f);
        var waited = 0;
        while (waited < 240 && a2.Plugs[0].Target != null)
        {
            world2.Frame();
            waited++;
        }

        t.Check($"lets go: pulled out slowly and held out of reach, it lets go ({Count(world2, "let go of")} time, {waited / 60f:F2} s after)", a2.Plugs[0].Target == null && Count(world2, "let go of") == 1);
    }

    private static void ComesBackWithoutStartingOver(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.12f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(150);
        var plug = a.Plugs[0];
        t.Check("back: linked, the tip just in", ReferenceEquals(plug.Target, b.Sockets[0]));

        // The other body is out of reach for a third of a second, as during a step, then back: longer than the plug
        // takes to relax, shorter than it waits before letting go.
        body.Place(At(0.40f), 180f, 1f);
        world.Run(20);
        body.Place(At(0.12f), 180f, 1f);
        world.Run(90);
        t.Check($"back: out of reach for a moment, the plug keeps its socket: no letting go, no new start ({Count(world, "let go of")} let go, {Count(world, "\" -> ")} taken)",
            ReferenceEquals(plug.Target, b.Sockets[0]) && plug.Weight > 0.9f && Count(world, "let go of") == 0 && Count(world, "\" -> ") == 1);
    }

    // ---- the amounts, for the skin ----

    /// <summary> A measure of a body's models that says how much of the skin its bones carry, at the most and on average (0: not known). </summary>
    private static BodySurface Carrying(params (string Bone, float Most)[] bones) => Carrying(bones.Select(b => (b.Bone, b.Most, 0f)).ToArray());

    private static BodySurface Carrying(params (string Bone, float Most, float Typical)[] bones)
    {
        var surface = new BodySurface();
        foreach (var (bone, most, typical) in bones)
            surface.SetCarry(bone, most, typical);
        return surface;
    }

    private static void OpensBySkin(T t)
    {
        float SidesWith(BodySurface? surface, out World world, out Member socketBody)
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.03f), 180f);
            var (w, _, b) = Scene(plugBody, body, setup => setup.Reacts = false);
            b.Surface = surface;
            w.Run(240);
            (world, socketBody) = (w, b);
            return Spread(body, "iv_inshin_l", "iv_inshin_r");
        }

        // The edge goes out about as far as the plug is thick; the bones as much further as the edge follows them less
        // (on Rue+ 16 % on average), but never so far that the skin they carry most goes past 3.5 cm, nor past 11 cm.
        var guessed = SidesWith(null, out var world, out var b);
        var e = b.Sockets[0].Enter;
        var skin = LinkEngine.LabiaSkin * e.Open * Math.Clamp(e.Girth, 0.6f, 1.8f);
        float Bone(float edge, float most) => MathF.Min(MathF.Min(skin / edge, 0.035f / most), LinkEngine.SideBoneMost);
        t.Near("skin: all the way in, the sides' bones are as far apart as it takes for the edge to go round the plug, where the edge follows them 16 % as on Rue+",
            guessed, 2f * Bone(LinkEngine.SideEdgeCarry, LinkEngine.SideCarry), 0.002f);
        t.Check($"skin: that is {guessed * 100f:F1} cm between the bones for an edge {2f * skin * 100f:F1} cm wider, fully open ({e.Open:F2}), as thick as a plug ({skin * 100f:F1} cm a side)",
            e.Open > 0.9f && guessed > 0.15f && skin > 0.012f);

        var line = world.Notes.FirstOrDefault(n => n.Contains("opens ", StringComparison.Ordinal) && n.Contains(" cm across", StringComparison.Ordinal));
        var outEach = Bone(LinkEngine.SideEdgeCarry, LinkEngine.SideCarry);
        var said = line == null ? null : System.Text.RegularExpressions.Regex.Match(line, @"opens (\d+[.,]\d) cm across at its edge: .* each (\d+[.,]\d) cm out");
        float Said(int group) => said is { Success: true } ? float.Parse(said.Groups[group].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture) : -1f;
        t.Check($"skin: the log says how far its edge opens, and how far the bones went (\"{line}\")",
            MathF.Abs(Said(2) - outEach * 100f) < 0.15f && MathF.Abs(Said(1) - 2f * Said(2) * LinkEngine.SideEdgeCarry) < 0.06f
            && line!.Contains("not measured", StringComparison.Ordinal) && Count(world, " cm across") == 1);

        var half = SidesWith(Carrying(("iv_inshin_l", 0.6f, 0.5f), ("iv_inshin_r", 0.6f, 0.5f)), out var measuredWorld, out _);
        var whole = SidesWith(Carrying(("iv_inshin_l", 1f, 1f), ("iv_inshin_r", 1f, 1f)), out _, out _);
        var hardly = SidesWith(Carrying(("iv_inshin_l", 0.02f, 0.02f), ("iv_inshin_r", 0.02f, 0.02f)), out _, out _);
        var mostOnly = SidesWith(Carrying(("iv_inshin_l", 0.33f), ("iv_inshin_r", 0.33f)), out _, out _);
        t.Check($"skin: measured, the bones go as far as the edge follows them less ({half * 100f:F1} cm at a half, {whole * 100f:F1} at all of it), never absurdly far ({hardly * 100f:F1} cm where it hardly follows)",
            MathF.Abs(half - 2f * skin / 0.5f) < 0.002f && MathF.Abs(whole - 2f * skin) < 0.001f && MathF.Abs(hardly - 2f * LinkEngine.SideBoneMost) < 0.004f
            && measuredWorld.Notes.Any(n => n.Contains(" cm across", StringComparison.Ordinal) && n.Contains("(measured)", StringComparison.Ordinal)));
        t.Check($"skin: a measure of the most only leaves the edge as on Rue+ ({mostOnly * 100f:F1} cm, as unmeasured {guessed * 100f:F1})", MathF.Abs(mostOnly - guessed) < 0.002f);
    }

    private static void BulgesBySkin(T t)
    {
        (float Skin, float Bone, World World) BellyWith(BodySurface? surface)
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.025f), 180f);
            var (world, _, b) = Scene(plugBody, body, setup => setup.Reacts = false);
            b.Surface = surface;
            world.Run(240);
            var most = 0f;
            var bone = 0f;
            foreach (var name in new[] { "ya_fukubu_phys", "iv_fukubu_phys" })
            {
                var off = -SceneKit.Off(body, name).Z;
                var carry = surface != null && surface.TryCarry(name, out var c) ? c : LinkEngine.BellyCarry;
                if (off * carry > most)
                    (most, bone) = (off * carry, off);
            }

            return (most, bone, world);
        }

        var guessed = BellyWith(null);
        var line = guessed.World.Notes.FirstOrDefault(n => n.Contains("belly out", StringComparison.Ordinal));
        t.Check($"skin: deep in, the belly's skin comes out by the plug's thickness ({guessed.Skin * 100f:F1} cm), its bone ten times as far ({guessed.Bone * 100f:F0} cm), and the log says so (\"{line}\")",
            guessed.Skin > 0.015f && guessed.Skin <= LinkEngine.BellySkin + 1e-3f && MathF.Abs(guessed.Bone - guessed.Skin / LinkEngine.BellyCarry) < 0.002f
            && line != null && line.Contains($"belly out {guessed.Skin * 100f:F1} cm", StringComparison.Ordinal));

        var measured = BellyWith(Carrying(("ya_fukubu_phys", 0.4f), ("iv_fukubu_phys", 0.4f)));
        t.Check($"skin: measured to follow more, the belly's bones go less far for the same skin ({measured.Bone * 100f:F1} against {guessed.Bone * 100f:F1} cm)",
            MathF.Abs(measured.Skin - guessed.Skin) < 0.002f && MathF.Abs(measured.Bone - guessed.Bone * LinkEngine.BellyCarry / 0.4f) < 0.003f);
    }

    /// <summary> How much of the skin a bone carries is measured from the models a body shows, and a stray weight or two says nothing. </summary>
    private static void SkinShareMeasured(T t)
    {
        var bind = new BindPose();
        bind.Add("n_root", -1, Vector3.Zero);
        bind.Add("j_kosi", 0, new Vector3(0f, 1.0f, 0f));
        bind.Add("j_sebo_a", 0, new Vector3(0f, 1.0f, 0f));
        bind.Add("iv_inshin_l", 1, new Vector3(0.007f, 0.88f, -0.02f));
        bind.Add("ya_fukubu_phys", 1, new Vector3(0f, 1.0f, 0f));

        // Twenty vertices by the opening, a third at the most on its side bone; five on the belly's bone only.
        var at = new List<Vector3>();
        var carried = new List<(ushort Bone, byte Weight)[]>();
        for (var k = 0; k < 20; k++)
        {
            at.Add(new Vector3(0.002f + 0.0007f * k, 0.85f, 0.01f));
            var weight = (byte)(20 + 3 * k);
            carried.Add([(1, weight), (0, (byte)(255 - weight))]);
        }

        for (var k = 0; k < 5; k++)
        {
            at.Add(new Vector3(0.01f * k, 1.0f, 0.12f));
            carried.Add([(2, 25), (0, 230)]);
        }

        var mesh = new MdlGeometry.Mesh { Positions = at.ToArray(), Influences = 4, BoneOf = new ushort[at.Count * 4], Weights = new byte[at.Count * 4] };
        Array.Fill(mesh.BoneOf, MdlGeometry.NoBone);
        for (var v = 0; v < at.Count; v++)
        {
            for (var k = 0; k < carried[v].Length; k++)
                (mesh.BoneOf[v * 4 + k], mesh.Weights[v * 4 + k]) = carried[v][k];
        }

        var indices = new List<ushort>();
        for (var v = 0; v < at.Count; v++)
            indices.AddRange([(ushort)v, (ushort)((v + 1) % at.Count), (ushort)((v + 2) % at.Count)]);
        mesh.Indices = indices.ToArray();
        var model = new MdlGeometry { Version = MdlGeometry.Version6, Bones = ["j_kosi", "iv_inshin_l", "ya_fukubu_phys"], Meshes = [mesh] };

        var job = new SurfaceJob { Kind = 201, Bind = bind };
        job.Models.Add(new SurfaceJob.ModelSeen("c0201e0000_dwn.mdl", string.Empty, uint.MaxValue));
        job.Spots.AddRange(PartTemplates.NewSpots(PartTemplates.Belly));
        var said = new List<string>();
        var surface = SurfaceWork.Run(job, _ => (model, string.Empty), null, said);
        var line = said.FirstOrDefault(l => l.StartsWith("how much of the skin follows", StringComparison.Ordinal));
        t.Check($"skin: the share of the skin a side bone carries is measured from the models shown (\"{line}\")",
            surface != null && surface.TryCarry("iv_inshin_l", out var side) && MathF.Abs(side - 77f / 255f) < 1e-4f && line != null && line.Contains("iv_inshin_l 30 %", StringComparison.Ordinal));
        t.Check("skin: a bone only a few vertices hang on is not measured: the guess stays for it", surface != null && !surface.TryCarry("ya_fukubu_phys", out _));
    }
}
