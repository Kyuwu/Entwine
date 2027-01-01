using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The edge of an opening for the guide lines: found on a model, moved with its bones, and shown only while a plug is at the opening. </summary>
internal static partial class EnteringTests
{
    private const byte RimShare = 80;

    /// <summary> A slit of eight steps of 4 mm, front to back, round <paramref name="middle"/>; with a hole of its own bone's skin that far along it, if any,
    /// and that skin leading on inside (7 to 9 mm in) at <paramref name="canal"/> along it, if any. </summary>
    private static MdlGeometry SlitModel(Vector3 middle, float hole = float.NaN, float canal = float.NaN)
    {
        var at = new List<Vector3>();
        var carried = new List<(ushort Bone, byte Weight)[]>();
        for (var k = 0; float.IsFinite(canal) && k < 4; k++)
        {
            at.Add(middle + new Vector3(k % 2 == 0 ? 0.001f : -0.001f, 0.007f + 0.001f * (k / 2) * 2f, canal + 0.001f * (k / 2 == 0 ? -1f : 1f)));
            carried.Add([(3, 128), (0, 127)]);
        }

        for (var k = 0; float.IsFinite(hole) && k < 8; k++)
        {
            at.Add(middle + new Vector3(0.003f * MathF.Cos(k * MathF.PI / 4f), 0f, hole + 0.003f * MathF.Sin(k * MathF.PI / 4f)));
            carried.Add([(3, 128), (0, 127)]);
        }

        for (var k = 0; k < 8; k++)
        {
            var z = -0.014f + 0.004f * k;
            foreach (var (sign, own) in new[] { (1f, (ushort)1), (-1f, (ushort)2) })
            {
                at.Add(middle + new Vector3(sign * 0.002f, 0f, z));
                carried.Add([(own, RimShare), (0, (byte)(255 - RimShare))]);
                at.Add(middle + new Vector3(sign * 0.008f, 0f, z));
                carried.Add([(own, RimShare), (0, (byte)(255 - RimShare))]);
                at.Add(middle + new Vector3(sign * 0.001f, 0.005f, z));
                carried.Add([(own, RimShare), (0, (byte)(255 - RimShare))]);
            }

            at.Add(middle + new Vector3(0f, 0f, z));
            carried.Add([(1, 40), (2, 40), (0, 175)]);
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
        return new MdlGeometry { Version = MdlGeometry.Version6, Bones = ["j_kosi", "iv_inshin_l", "iv_inshin_r", "iv_omanko"], Meshes = [mesh] };
    }

    private static BodySurface? MeasureSlit(BindPose bind, Vector3 middle, List<string> said, float hole = float.NaN, float canal = float.NaN)
    {
        var job = new SurfaceJob { Kind = 201, Bind = bind };
        job.Models.Add(new SurfaceJob.ModelSeen("c0201e0000_dwn.mdl", string.Empty, uint.MaxValue));
        job.Openings.Add(PartTemplates.Vagina);
        var model = SlitModel(middle, hole, canal);
        return SurfaceWork.Run(job, _ => (model, string.Empty), null, said);
    }

    /// <summary> Only these checks: "Entwine.Tests.exe only edge". </summary>
    public static void RunEdge(T t)
    {
        RunRim(t);
        RunFit(t);
    }

    /// <summary> What a plug in the made-up body's opening comes to, with the opening set to fit it or not. </summary>
    private readonly record struct Fitted(float Wide, float Asked, float Radius, float AfterWide, float AfterFit, List<string> Notes);

    /// <summary> A plug of this <paramref name="girth"/> goes into the made-up body's opening and stays <paramref name="near"/> its base, then leaves. </summary>
    private static Fitted Fit(bool fit, float width, float girth, bool measured, float near = 0.03f)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f, girth);
        using var body = RueBody(At(0.30f), 180f);
        var world = new World { Reactions = true, HandsEnabled = true };
        world.Add(plugBody, "Mira Sol");
        var b = world.Add(body, "Aria Vale");
        if (measured)
        {
            var own = new BindPose();
            own.Add("n_root", -1, Vector3.Zero);
            foreach (var bone in new[] { "j_kosi", "iv_inshin_l", "iv_inshin_r" })
            {
                var rest = body.Now(bone);
                own.Add(bone, bone == "j_kosi" ? 0 : 1, rest.Pos, rest.Rot, rest.Scale);
            }

            b.Surface = MeasureSlit(own, 0.5f * (body.Now("iv_inshin_l").Pos + body.Now("iv_inshin_r").Pos), new List<string>());
        }

        world.Run(30);
        var socket = b.Sockets[0];
        (socket.Setup.OpenToFit, socket.Setup.FitWidth) = (fit, width);
        world.Engine.WantRims = true;
        Glide(world, body, At, 0.30f, near, 1.5f);
        world.Run(180);
        var e = socket.Enter;
        var radius = e.Plug != null ? LinkEngine.RadiusAtEntrance(e.Plug, e.Outside, e.Girth) : 0f;
        var wide = socket.RimCount == 18 ? Vector3.Distance(socket.RimWorld[3], socket.RimWorld[13]) : -1f;
        var asked = e.AskedOut;
        Glide(world, body, At, near, 0.60f, 1.5f);
        world.Run(300);
        return new Fitted(wide, asked, radius, Spread(body, "iv_inshin_l", "iv_inshin_r"), e.FitHalf, world.Notes.ToList());
    }

    private static void RunFit(T t)
    {
        var share = RimShare / 255f;
        var plain = Fit(true, 1f, 1f, measured: true);
        t.Check($"fit: an opening set to it opens as wide as the plug in it is thick ({plain.Wide * 1000f:F1} mm across at its edge, the plug {plain.Radius * 2000f:F1} mm)",
            plain.Radius > 0.01f && MathF.Abs(plain.Wide - 2f * plain.Radius) < 0.001f);
        t.Check($"fit: its side bones go as far as its own skin needs for that ({plain.Asked * 100f:F1} cm each)", MathF.Abs(plain.Asked - (plain.Radius - 0.002f) / share) < 0.002f);
        t.Check("fit: the log says so", plain.Notes.Any(n => n.Contains("opens to fit what is in it", StringComparison.Ordinal) && n.Contains("as its skin was measured", StringComparison.Ordinal)));
        t.Check($"fit: with the plug gone it shuts again ({plain.AfterWide * 1000f:F2} mm)", plain.AfterWide < 1e-4f && plain.AfterFit == 0f);

        var shallow = Fit(true, 1f, 1f, measured: true, near: 0.09f);
        t.Check($"fit: only a little in, it is as wide as deep in ({shallow.Wide * 1000f:F1} mm, the plug {shallow.Radius * 2000f:F1} mm there)",
            shallow.Radius > 0.01f && MathF.Abs(shallow.Wide - 2f * shallow.Radius) < 0.0015f);

        var thick = Fit(true, 1f, 1.4f, measured: true);
        t.Check($"fit: a thicker plug opens it wider, as wide as it is ({thick.Wide * 1000f:F1} mm, the plug {thick.Radius * 2000f:F1} mm)",
            thick.Radius > plain.Radius * 1.3f && MathF.Abs(thick.Wide - 2f * thick.Radius) < 0.0015f);

        var tight = Fit(true, 0.6f, 1f, measured: true);
        var loose = Fit(true, 1.4f, 1f, measured: true);
        t.Check($"fit: set tighter or looser, it is that much of the plug ({tight.Wide * 1000f:F1} and {loose.Wide * 1000f:F1} mm)",
            MathF.Abs(tight.Wide - 1.2f * tight.Radius) < 0.001f && MathF.Abs(loose.Wide - 2.8f * loose.Radius) < 0.0015f);

        var usual = Fit(false, 1f, 1f, measured: true);
        var usualThick = Fit(false, 1f, 1.4f, measured: true);
        t.Check($"fit: switched off, it opens its set amount, not what its skin would need ({usual.Asked * 100f:F1} cm a side, {usualThick.Asked * 100f:F1} cm for the thicker one; to fit {plain.Asked * 100f:F1} and {thick.Asked * 100f:F1} cm)",
            usual.Asked > 0.01f && MathF.Abs(usual.Asked - plain.Asked) > 0.001f && MathF.Abs(usualThick.Asked - thick.Asked) > 0.001f
            && !usual.Notes.Any(n => n.Contains("opens to fit", StringComparison.Ordinal)));

        var guessed = Fit(true, 1f, 1f, measured: false);
        t.Check($"fit: on a body whose skin was not measured the bones go by what such skin follows on average ({guessed.Asked * 100f:F1} cm each)",
            MathF.Abs(guessed.Asked - (guessed.Radius - LinkEngine.FitRestHalf) / LinkEngine.SideEdgeCarry) < 0.003f
            && guessed.Notes.Any(n => n.Contains("its skin not measured", StringComparison.Ordinal)));

        var mine = CharacterSetup.CreateDefault("Me");
        var front = mine.Sockets!.First(s => s.Template == PartTemplates.Vagina);
        (front.OpenToFit, front.FitWidth) = (true, 1.3f);
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine), out var sent, out _);
        var got = ok ? sent.Sockets!.First(s => s.Template == PartTemplates.Vagina) : null;
        t.Check("fit: a pair gets the setting", got is { OpenToFit: true } && MathF.Abs(got.FitWidth - 1.3f) < 1e-6f && sent.Sockets!.Where(s => s.Template != PartTemplates.Vagina).All(s => !s.OpenToFit));

        ok = ShareCode.TryDecode(Strip(ShareCode.EncodeForPairs(mine), "OpenToFit", "FitWidth"), out var before, out _);
        t.Check("fit: a setup from before it opens its set amount", ok && before.Sockets!.Count > 0 && before.Sockets.All(s => !s.OpenToFit && s.FitWidth == 1f));

        var odd = new CharacterSetup { Sockets = [new SocketSetup { Bone = "iv_omanko", FitWidth = 9f }, new SocketSetup { Bone = "iv_koumon", FitWidth = float.NaN }, new SocketSetup { Bone = "iv_omanko", FitWidth = 0f }] };
        odd.Sanitize();
        t.Check("fit: a width that makes no sense is put right",
            odd.Sockets![0].FitWidth == CharacterSetup.MaxFitWidth && odd.Sockets[1].FitWidth == 1f && odd.Sockets[2].FitWidth == CharacterSetup.MinFitWidth);
    }

    private static void RunRim(T t)
    {
        var bind = new BindPose();
        var turnLeft = Quaternion.CreateFromYawPitchRoll(0.6f, -0.3f, 1.1f);
        var turnRight = Quaternion.CreateFromYawPitchRoll(-0.6f, -0.3f, -1.1f);
        bind.Add("n_root", -1, Vector3.Zero);
        bind.Add("j_kosi", 0, new Vector3(0f, 0.90f, 0f), Quaternion.CreateFromYawPitchRoll(0.1f, 0.2f, 0f), Vector3.One);
        bind.Add("iv_omanko", 1, new Vector3(0f, 0.80f, 0f));
        bind.Add("iv_inshin_l", 2, new Vector3(0.01f, 0.80f, 0f), turnLeft, Vector3.One);
        bind.Add("iv_inshin_r", 2, new Vector3(-0.01f, 0.80f, 0f), turnRight, Vector3.One);
        var middle = new Vector3(0f, 0.79f, 0f);
        var said = new List<string>();
        var surface = MeasureSlit(bind, middle, said);
        var line = said.FirstOrDefault(l => l.StartsWith("the edge of the vagina", StringComparison.Ordinal));
        var found = surface != null && surface.TryRim(PartTemplates.Vagina, out _);
        t.Check($"edge: the edge of an opening is found on the models shown, without a place to measure (\"{line}\")", found && line != null && line.Contains("8 and 8 vertices", StringComparison.Ordinal));
        if (!found)
            return;

        surface!.TryRim(PartTemplates.Vagina, out var rim);
        var (one, other) = (rim.At.Take(rim.FirstSide).ToList(), rim.At.Skip(rim.SecondStart).Take(rim.SecondSide).ToList());
        t.Check("edge: it is the skin nearest the middle that a side carries most, and of that the outermost: not what both sides carry alike, not further out, not inside",
            rim.FirstSide == 8 && rim.SecondSide == 8 && one.Concat(other).All(p => MathF.Abs(MathF.Abs(p.X) - 0.002f) < 1e-5f && MathF.Abs(p.Y - middle.Y) < 1e-5f)
            && one.All(p => p.X > 0f) && other.All(p => p.X < 0f));
        t.Check("edge: at either end it closes on the skin in the middle that both sides carry alike",
            rim is { EndAfterFirst: true, EndAfterSecond: true, Count: 18 } && MathF.Abs(rim.At[8].X) < 1e-6f && MathF.Abs(rim.At[17].X) < 1e-6f
            && MathF.Abs(MathF.Abs(rim.At[8].Z - middle.Z) - 0.014f) < 1e-5f && MathF.Abs(rim.At[8].Z + rim.At[17].Z - 2f * middle.Z) < 1e-5f);
        var loop = Enumerable.Range(0, rim.Count).Select(v => Vector3.Distance(rim.At[v], rim.At[(v + 1) % rim.Count])).ToList();
        t.Check($"edge: it is a loop, down one side and back up the other (steps of at most {loop.Max() * 1000f:F1} mm)", loop.Max() < 0.0045f);
        t.Check("edge: an opening the body has no socket for is not looked at", !surface.TryRim(PartTemplates.Anus, out _));

        Xform[] Now(Func<string, Xform, Xform> move) => rim.Bones.Select(b => bind.TryGetRest(b, out var rest) ? move(b, rest) : default).ToArray();
        var placed = new Vector3[rim.Count];
        rim.Place(Now((_, rest) => rest), placed);
        t.Check("edge: with every bone at rest it is where the model has it", Enumerable.Range(0, rim.Count).All(v => Vector3.Distance(placed[v], rim.At[v]) < 1e-5f));

        const float Out = 0.03f;
        rim.Place(Now((bone, rest) => bone == "iv_inshin_l" ? rest with { Pos = rest.Pos + Vector3.UnitX * Out } : bone == "iv_inshin_r" ? rest with { Pos = rest.Pos - Vector3.UnitX * Out } : rest), placed);
        var share = RimShare / 255f;
        var apart = placed[0].X - placed[rim.SecondStart + rim.SecondSide - 1].X;
        t.Check($"edge: side bones {Out * 100f:F0} cm out each take it apart by their share of it ({apart * 1000f:F1} mm across, from 4), and its ends stay where they are",
            MathF.Abs(apart - (0.004f + 2f * share * Out)) < 1e-4f && Enumerable.Range(0, rim.Count).All(v => MathF.Abs(placed[v].Z - rim.At[v].Z) < 1e-5f)
            && Vector3.Distance(placed[8], rim.At[8]) < 1e-5f && Vector3.Distance(placed[17], rim.At[17]) < 1e-5f);

        var turn = Quaternion.CreateFromYawPitchRoll(0.5f, 0.2f, -0.3f);
        var move = new Vector3(0.1f, -0.2f, 0.3f);
        rim.Place(Now((_, rest) => new Xform(move + Vector3.Transform(rest.Pos * 1.1f, turn), Quaternion.Normalize(turn * rest.Rot), rest.Scale * 1.1f)), placed);
        var worst = Enumerable.Range(0, rim.Count).Max(v => Vector3.Distance(placed[v], move + Vector3.Transform(rim.At[v] * 1.1f, turn)));
        t.Check($"edge: bones turned, moved and grown together take it with them whole (at most {worst * 1000f:F3} mm off)", worst < 1e-5f);

        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = RueBody(At(0.30f), 180f);
        var world = new World { Reactions = true, HandsEnabled = true };
        world.Add(plugBody, "Mira Sol");
        var b = world.Add(body, "Aria Vale");
        var own = new BindPose();
        own.Add("n_root", -1, Vector3.Zero);
        foreach (var bone in new[] { "j_kosi", "iv_inshin_l", "iv_inshin_r" })
        {
            var rest = body.Now(bone);
            own.Add(bone, bone == "j_kosi" ? 0 : 1, rest.Pos, rest.Rot, rest.Scale);
        }

        var between = 0.5f * (body.Now("iv_inshin_l").Pos + body.Now("iv_inshin_r").Pos);
        b.Surface = MeasureSlit(own, between, new List<string>());
        world.Run(30);
        var socket = b.Sockets[0];
        float Wide() => socket.RimCount == 18 ? Vector3.Distance(socket.RimWorld[3], socket.RimWorld[9 + 4]) : -socket.RimCount;
        t.Check("edge in the engine: no plug at the opening, no edge", socket.RimCount == 0);

        Glide(world, body, At, 0.30f, 0.03f, 1.5f);
        world.Run(120);
        t.Check("edge in the engine: nobody shows guide lines, so nothing is worked out", socket.RimCount == 0 && socket.Enter.AskedOut > 1e-3f);

        world.Engine.WantRims = true;
        world.Run(2);
        var asked = socket.Enter.AskedOut;
        var wide = Wide();
        t.Check($"edge in the engine: with a plug in, the edge is as far apart as the side bones took it ({wide * 1000f:F1} mm, the bones {asked * 100f:F1} cm out each)",
            socket.RimCount == 18 && MathF.Abs(wide - (0.004f + 2f * share * asked)) < 5e-4f);

        Glide(world, body, At, 0.03f, 0.60f, 1.5f);
        world.Run(240);
        t.Check("edge in the engine: the plug gone, the edge is gone", socket.RimCount == 0);

        t.Check($"aim: plugs aim for the middle of the edge the skin has ({Vector3.Distance(socket.WorldPos, body.World(between)) * 1000f:F2} mm from it)",
            Vector3.Distance(socket.WorldPos, body.World(between)) < 5e-4f);

        var aside = new Vector3(0f, -0.02f, 0.03f);
        b.Surface = MeasureSlit(own, between + aside, new List<string>());
        world.Run(2);
        var moved = Vector3.Distance(socket.WorldPos, body.World(between + aside));
        t.Check($"aim: skin whose opening lies {aside.Length() * 100f:F1} cm from the bone is aimed for where it is, not at the bone ({moved * 1000f:F2} mm from the opening, {Vector3.Distance(socket.WorldPos, socket.BoneWorld) * 100f:F1} cm from the bone)",
            moved < 5e-4f && Vector3.Distance(socket.WorldPos, socket.BoneWorld) > 0.02f);
        t.Check("aim: the way on inside starts there", socket.ChannelCount > 0 && Vector3.Distance(socket.ChannelWorld[0], socket.WorldPos) < 1e-5f);

        var shift = body.World(between + aside) - body.World(between);
        Vector3 Onto(float far) => At(far) - shift;
        Glide(world, body, Onto, 0.60f, 0.03f, 1.5f);
        world.Run(120);
        var through = float.MaxValue;
        if (socket.Enter.Plug is { } inIt)
        {
            for (var i = 0; i < inIt.Count; i++)
            {
                var (from, to) = (inIt.ChainWorld[i], inIt.ChainWorld[i + 1]);
                var along = Math.Clamp(Vector3.Dot(socket.WorldPos - from, to - from) / MathF.Max((to - from).LengthSquared(), 1e-9f), 0f, 1f);
                through = MathF.Min(through, Vector3.Distance(from + (to - from) * along, socket.WorldPos));
            }
        }

        // How near the middle it passes goes by how far in it has stopped: from 2.4 to 6.5 mm between 10.5 and 13.6 cm in, with nothing moving the body at all.
        // The hips going along with the plug stop it a little elsewhere on that stretch, so the bound is the whole of it and not one point on it.
        t.Check($"aim: a plug headed for that opening goes in through it, in {socket.Enter.Depth * 100f:F1} cm ({through * 1000f:F1} mm from its middle)",
            socket.Enter.Depth > 0.02f && through < 0.008f);
        Glide(world, body, Onto, 0.03f, 0.60f, 1.5f);
        world.Run(240);

        b.Surface = MeasureSlit(own, between + new Vector3(0f, 0f, 0.2f), new List<string>());
        world.Run(2);
        t.Check("aim: an edge measured further from the bone than any opening is, is not believed", Vector3.Distance(socket.WorldPos, socket.BoneWorld) < 1e-5f);

        var back = new Vector3(0f, 0f, -0.008f);
        b.Surface = MeasureSlit(own, between, new List<string>(), back.Z);
        world.Run(2);
        var onHole = Vector3.Distance(socket.WorldPos, body.World(between + back));
        t.Check($"aim: where the hole itself lies toward one end of the lips, plugs aim for the hole, not the middle of the lips ({onHole * 1000f:F2} mm from the hole, {Vector3.Distance(socket.WorldPos, body.World(between)) * 1000f:F1} mm from the middle)",
            onHole < 5e-4f);

        b.Surface = MeasureSlit(own, between, new List<string>(), -0.05f);
        world.Run(2);
        var kept = Vector3.Distance(socket.WorldPos, body.World(between));
        t.Check($"aim: skin of the hole's bone far past the lips does not take the aim off them ({kept * 1000f:F1} mm from their middle)", kept <= 0.0141f);

        // Where the hole's own skin leads on inside: cum shows and leaves there, plugs aim as before.
        float Leads(float hole, float canal)
        {
            b.Surface = MeasureSlit(own, between, new List<string>(), hole, canal);
            world.Run(2);
            return Vector3.Distance(socket.CanalWorld, body.World(between + new Vector3(0f, 0f, float.IsFinite(canal) ? Math.Clamp(canal, MathF.Min(hole, 0f), MathF.Max(hole, 0f)) : hole)));
        }

        var inside = Leads(back.Z, -0.004f);
        var aimKept = Vector3.Distance(socket.WorldPos, body.World(between + back));
        var (past, before, unseen) = (Leads(back.Z, -0.013f), Leads(back.Z, 0.006f), Leads(back.Z, float.NaN));
        t.Check($"aim: where the hole's skin leads on inside nearer the middle of the lips, cum shows there ({inside * 1000f:F2} mm from it) and plugs aim as before ({aimKept * 1000f:F2} mm from the hole); "
                + $"it is never past the hole ({past * 1000f:F2} mm from the hole) nor before the middle ({before * 1000f:F2} mm from it), and not seen it is the hole ({unseen * 1000f:F2})",
            inside < 6e-4f && aimKept < 5e-4f && past < 6e-4f && before < 6e-4f && unseen < 5e-4f);

        b.Surface = null;
        world.Run(2);
        t.Check("aim: a body whose skin was not measured keeps the bone", Vector3.Distance(socket.WorldPos, socket.BoneWorld) < 1e-5f && socket.CanalWorld == socket.WorldPos);
    }
}
