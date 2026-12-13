using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The game face's own skin round the shaft: a face model on this computer, carried by the face's bones as the game carries it. </summary>
internal static partial class EnteringTests
{
    /// <summary> A face model made for the game's face (<see cref="GameFace"/>), only ever read: the file named in the environment variable ENTWINE_FACE_FILE. </summary>
    private static readonly string FaceFile = Environment.GetEnvironmentVariable("ENTWINE_FACE_FILE") ?? string.Empty;

    private static MdlGeometry? FaceModel() => File.Exists(FaceFile) ? MdlGeometry.Parse(File.ReadAllBytes(FaceFile), out _) : null;

    /// <summary> Where the face's bones carry every vertex of one of the model's meshes now, in the face's model space. </summary>
    private static Vector3[] SkinNow(FakeCharacter face, MdlGeometry model, MdlGeometry.Mesh mesh)
    {
        var carry = new (bool Known, Vector3 From, Quaternion Turn, Vector3 Now, Vector3 Scale)[model.Bones.Length];
        for (var b = 0; b < model.Bones.Length; b++)
        {
            if (!model.Bones[b].StartsWith("j_f_", StringComparison.Ordinal))
            {
                if (skinBind.TryGetValue(model.Bones[b], out var bind) && face.Partials[0].IndexOf(model.Bones[b]) >= 0)
                {
                    var main = face.Now(model.Bones[b], 0);
                    carry[b] = (true, bind.Pos, main.Rot * Quaternion.Inverse(bind.Rot), main.Pos, main.Scale);
                }

                continue;
            }

            if (Array.FindIndex(GameFace, g => g.Name == model.Bones[b]) < 0)
                continue;

            var now = face.Now(model.Bones[b], 1);
            var rest = skinBind.TryGetValue("1:" + model.Bones[b], out var made) ? made : new Xform(face.Rest(model.Bones[b]).Pos, face.Rest(model.Bones[b]).Rot, Vector3.One);
            carry[b] = (true, rest.Pos, now.Rot * Quaternion.Inverse(rest.Rot), now.Pos, now.Scale);
        }

        var moved = new Vector3[mesh.Positions.Length];
        for (var v = 0; v < moved.Length; v++)
        {
            var (sum, total) = (Vector3.Zero, 0f);
            for (var k = 0; k < mesh.Influences; k++)
            {
                var (bone, weight) = (mesh.BoneOf[v * mesh.Influences + k], mesh.Weights[v * mesh.Influences + k]);
                if (weight == 0 || bone == MdlGeometry.NoBone || bone >= carry.Length)
                    continue;

                var c = carry[bone];
                sum += weight * (c.Known ? c.Now + Vector3.Transform((mesh.Positions[v] - c.From) * c.Scale, c.Turn) : mesh.Positions[v]);
                total += weight;
            }

            moved[v] = total > 0f ? sum / total : mesh.Positions[v];
        }

        return moved;
    }

    /// <summary> The game's face glided to so far in front of a plug of this thickness and left to settle. </summary>
    /// <summary> The face's bones as its skin was made, before any scene turned its head: the main skeleton's by name, the face's own with "1:" in front. </summary>
    private static readonly Dictionary<string, Xform> skinBind = new();

    /// <summary> Tips the head back on its neck in the animation's own pose (forward for less than 0), with everything that hangs on the head. </summary>
    private static void TipHead(FakeCharacter face, float degrees)
    {
        face.TakeReference();
        var head = face.Partials[0].Bones[face.Partials[0].IndexOf("j_kao")];
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -degrees * MathF.PI / 180f);
        head.Rot = Quaternion.Normalize(turn * head.Rot);
        foreach (var bone in face.Partials[1].Bones)
            (bone.Pos, bone.Rot) = (head.Pos + Vector3.Transform(bone.Pos - head.Pos, turn), Quaternion.Normalize(turn * bone.Rot));
    }

    private static unsafe (World World, Member Giver, Member Taker, FakeCharacter PlugBody, FakeCharacter Face) SkinScene(float girth, float distance, BodySurface? surface, float tilt = 0f, float fit = 1f, float tip = 0f)
    {
        void Place(FakeCharacter face, Vector3 at)
        {
            face.Place(at, 180f, 1f);
            if (tilt == 0f)
                return;

            var mouth = new Vector3(0f, GameMouthLine, GameTongueTip.Z + 0.02f);
            Quaternion plain = face.Skel->Transform.Rotation;
            var turned = plain * Quaternion.CreateFromAxisAngle(Vector3.UnitX, tilt * MathF.PI / 180f);
            face.Skel->Transform.Position = at + Vector3.Transform(mouth, plain) - Vector3.Transform(mouth, turned);
            face.Skel->Transform.Rotation = turned;
        }

        var (world, a, b, plugBody, face) = MouthScene(girth, setup =>
        {
            setup.Sockets!.First(s => s.Template == PartTemplates.Mouth).FitWidth = fit;
            setup.MouthLean = Environment.GetEnvironmentVariable("ENTWINE_LOOK_LEAN") == "1";
        });
        if (surface != null)
            a.Surface = surface;
        skinBind.Clear();
        foreach (var bone in face.Partials[0].Bones)
            skinBind[bone.Name] = new Xform(bone.Pos, bone.Rot, Vector3.One);
        foreach (var bone in face.Partials[1].Bones)
            skinBind["1:" + bone.Name] = new Xform(bone.Pos, bone.Rot, Vector3.One);
        if (tip != 0f)
            TipHead(face, tip);
        for (var k = 1; k <= 90; k++)
        {
            Place(face, FaceMouthAt(0.40f + (distance - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / 90f)));
            world.Frame();
        }

        world.Run(120);
        return (world, a, b, plugBody, face);
    }

    /// <summary> The face's outer skin inside the shaft, bone by bone: how many vertices each bone carries most of that are over 1 mm in, and the deepest of them in metres. Skin that faces into the mouth is left out. </summary>
    private static (float Deepest, int Count, string Bones) SkinInShaft(FakeCharacter face, Member giver, MdlGeometry model, int[] outer, float radius)
    {
        var chain = Enumerable.Range(0, giver.Plugs[0].Count + 1).Select(i => ModelOf(face, giver.Plugs[0].ChainWorld[i])).ToArray();
        var middle = new Vector3(0f, GameMouthLine + 0.02f, 0.03f);
        var byBone = new Dictionary<string, (int Count, float Deepest)>();
        var (deepest, count) = (0f, 0);
        foreach (var m in outer)
        {
            var mesh = model.Meshes[m];
            var now = SkinNow(face, model, mesh);
            var normals = new Vector3[now.Length];
            for (var i = 0; i + 2 < mesh.Indices.Length; i += 3)
            {
                var n = Vector3.Cross(now[mesh.Indices[i + 1]] - now[mesh.Indices[i]], now[mesh.Indices[i + 2]] - now[mesh.Indices[i]]);
                normals[mesh.Indices[i]] += n;
                normals[mesh.Indices[i + 1]] += n;
                normals[mesh.Indices[i + 2]] += n;
            }

            for (var v = 0; v < now.Length; v++)
            {
                var p = now[v];
                var (best, along) = (float.MaxValue, Vector3.UnitZ);
                for (var i = 0; i + 1 < chain.Length; i++)
                {
                    var (a, b) = (chain[i], chain[i + 1]);
                    var t = Math.Clamp(Vector3.Dot(p - a, b - a) / MathF.Max((b - a).LengthSquared(), 1e-12f), 0f, 1f);
                    var d = Vector3.Distance(p, a + (b - a) * t);
                    if (d < best)
                        (best, along) = (d, p - (a + (b - a) * t));
                }

                var inside = radius - best;
                if (inside <= 0.001f)
                    continue;

                var (heaviest, weight) = ("none", 0);
                for (var k = 0; k < mesh.Influences; k++)
                {
                    if (mesh.Weights[v * mesh.Influences + k] > weight && mesh.BoneOf[v * mesh.Influences + k] < model.Bones.Length)
                        (heaviest, weight) = (model.Bones[mesh.BoneOf[v * mesh.Influences + k]], mesh.Weights[v * mesh.Influences + k]);
                }

                if (!heaviest.StartsWith("j_f_", StringComparison.Ordinal) || Array.IndexOf(InsideMouth, heaviest) >= 0)
                    continue;

                var key = heaviest.EndsWith("_l", StringComparison.Ordinal) || heaviest.EndsWith("_r", StringComparison.Ordinal) ? heaviest[..^2] : heaviest;
                var was = byBone.GetValueOrDefault(key);
                byBone[key] = (was.Count + 1, MathF.Max(was.Deepest, inside));
                count++;
                deepest = MathF.Max(deepest, inside);
            }
        }

        return (deepest, count, string.Join(", ", byBone.OrderByDescending(b => b.Value.Deepest).Take(9).Select(b => $"{b.Key[4..]} {b.Value.Count}x {Mm(b.Value.Deepest)}")));
    }

    /// <summary> Bones that carry the inside of the mouth rather than the face's skin. </summary>
    private static readonly string[] InsideMouth = ["j_f_bero_01", "j_f_bero_02", "j_f_bero_03", "j_f_hagukiup", "j_f_hagukidn"];

    /// <summary> The face's skin cut across the shaft where it passes the lips, and a little before and after: pieces of the cut as (across, up) from the shaft's middle, and whether each is the mouth's inside. </summary>
    private static List<(Vector2 A, Vector2 B, bool Inside)> SkinAcross(FakeCharacter face, MdlGeometry model, int[] meshes, Vector3 at, Vector3 inward, float along)
    {
        var across = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, inward));
        var up = Vector3.Cross(inward, across);
        var middle = at + inward * along;
        var cut = new List<(Vector2, Vector2, bool)>();
        foreach (var m in meshes)
        {
            var mesh = model.Meshes[m];
            var now = SkinNow(face, model, mesh);
            var inside = new bool[now.Length];
            for (var v = 0; v < now.Length; v++)
            {
                var (heaviest, weight) = (-1, 0);
                for (var k = 0; k < mesh.Influences; k++)
                {
                    if (mesh.Weights[v * mesh.Influences + k] > weight && mesh.BoneOf[v * mesh.Influences + k] < model.Bones.Length)
                        (heaviest, weight) = (mesh.BoneOf[v * mesh.Influences + k], mesh.Weights[v * mesh.Influences + k]);
                }

                inside[v] = heaviest >= 0 && Array.IndexOf(InsideMouth, model.Bones[heaviest]) >= 0;
            }

            Span<Vector3> hit = stackalloc Vector3[3];
            for (var i = 0; i + 2 < mesh.Indices.Length; i += 3)
            {
                var (a, b, c) = (mesh.Indices[i], mesh.Indices[i + 1], mesh.Indices[i + 2]);
                var hits = 0;
                foreach (var (u, v) in new[] { (now[a], now[b]), (now[b], now[c]), (now[c], now[a]) })
                {
                    var (du, dv) = (Vector3.Dot(u - middle, inward), Vector3.Dot(v - middle, inward));
                    if (du * dv < 0f && hits < 3)
                        hit[hits++] = u + (v - u) * (du / (du - dv));
                }

                if (hits == 2)
                {
                    cut.Add((new Vector2(Vector3.Dot(hit[0] - middle, across), Vector3.Dot(hit[0] - middle, up)),
                        new Vector2(Vector3.Dot(hit[1] - middle, across), Vector3.Dot(hit[1] - middle, up)), inside[a] || inside[b] || inside[c]));
                }
            }
        }

        return cut;
    }

    /// <summary> "mouth-skin [folder] [word] [meshes]": the game face's skin round plugs of several thicknesses, seen from the front and cut level through the shaft's middle. </summary>
    public static void DrawGameMouthSkin(string folder, string word, string meshes)
    {
        if (FaceModel() is not { } model)
        {
            Console.WriteLine("no face model: set ENTWINE_FACE_FILE to a face model made for this face");
            return;
        }

        Directory.CreateDirectory(folder);
        var was = onGameFace;
        onGameFace = true;
        try
        {
            var shown = meshes.Length > 0 ? meshes.Split(',').Select(int.Parse).ToArray() : Enumerable.Range(0, model.Meshes.Length).ToArray();

            const int cell = 420, top = 28;
            const float scale = 5000f;
            var scenes = new List<(string Label, float Girth, float Distance, BodySurface? Surface, float Tilt, float Fit)>
            {
                ("usual, half in", 1f, 0.09f, null, 0f, 1f), ("5 cm, half in", 1.4f, 0.09f, null, 0f, 1f),
                ("6 cm, half in", 1.67f, 0.09f, null, 0f, 1f), ("6 cm, all in", 1.67f, GameAllIn, null, 0f, 1f),
                ("6 cm, half in, looking down 45", 1.67f, 0.09f, null, 45f, 1f), ("6 cm, half in, looking up 30", 1.67f, 0.09f, null, -30f, 1f),
            };
            var (width, height) = (cell * 2 * 2, (top + cell) * ((scenes.Count + 1) / 2));
            var rgb = new byte[width * height * 3];
            Array.Fill(rgb, (byte)24);
            var png = typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!;
            var text = typeof(HandPicture).GetMethod("Text", BindingFlags.NonPublic | BindingFlags.Static)!;
            var (clipX, clipY) = (0, 0);
            void Dot(float fx, float fy, int r, (byte R, byte G, byte B) c)
            {
                var (x, y) = ((int)fx, (int)fy);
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

            void Line((float X, float Y) p, (float X, float Y) q, (byte, byte, byte) c)
            {
                var steps = (int)Math.Min(MathF.Max(MathF.Abs(q.X - p.X), MathF.Abs(q.Y - p.Y)) + 1, 4000f);
                for (var k = 0; k <= steps; k++)
                    Dot(p.X + (q.X - p.X) * k / steps, p.Y + (q.Y - p.Y) * k / steps, 0, c);
            }

            var colours = new (byte, byte, byte)[] { (255, 150, 180), (120, 200, 255), (150, 230, 150), (230, 210, 90), (200, 150, 255), (150, 150, 150) };
            for (var s = 0; s < scenes.Count; s++)
            {
                var (label, girth, distance, surface, tilt, fit) = scenes[s];
                var (world, a, b, plugBody, face) = SkinScene(girth, distance, surface, tilt, fit);
                using var keepPlug = plugBody;
                using var keepFace = face;
                var e = MouthOf(b).Enter;
                var radius = LinkEngine.RadiusAtEntrance(a.Plugs[0], e.MouthAlong >= 0f ? e.MouthAlong : e.Outside, e.Girth);
                LipsCrossing(face, a.Plugs[0], out var crossing);
                var chain = Enumerable.Range(0, a.Plugs[0].Count + 1).Select(i => ModelOf(face, a.Plugs[0].ChainWorld[i])).ToArray();
                var (deep, count, bones) = SkinInShaft(face, a, model, shown, radius);
                Console.WriteLine($"{label}: {Cm(a.Plugs[0].Depth)} cm in, radius {Mm(radius)} mm, jaw {Jaw(face):F1} deg, plug {Mm(crossing.Y - GameMouthLine)} mm off the mouth line: "
                                  + $"corners {Mm(face.Now("j_f_uslip_l", 1).Pos.X)} mm out (at rest {Mm(face.Rest("j_f_uslip_l").Pos.X)}), "
                                  + $"upper lip {Mm(face.Now("j_f_ulip_02_l", 1).Pos.Y - face.Rest("j_f_ulip_02_l").Pos.Y)} mm up, lower lip {Mm(face.Rest("j_f_dlip_02_l").Pos.Y - face.Now("j_f_dlip_02_l", 1).Pos.Y)} mm down; "
                                  + $"{count} skin vertices over 1 mm inside the shaft, {Mm(deep)} mm at the most: {bones}");
                var inward = Vector3.UnitZ;
                var lipsFront = RestingLips(face).Max(l => face.Now(l.Name, 1).Pos.Z);
                for (var i = 0; i + 1 < chain.Length; i++)
                {
                    if ((chain[i].Z - lipsFront) * (chain[i + 1].Z - lipsFront) <= 0f && (chain[i + 1] - chain[i]).LengthSquared() > 1e-10f)
                        inward = Vector3.Normalize(chain[i + 1] - chain[i]);
                }

                foreach (var note in world.Notes.Where(n => n.Contains("stands like this", StringComparison.Ordinal)).Distinct())
                    Console.WriteLine("    " + note[(note.IndexOf("this: ", StringComparison.Ordinal) + 6)..]);

                var (cx, cy) = (s % 2 * cell * 2, s / 2 * (top + cell));
                (clipX, clipY) = (cx, cy);
                text.Invoke(null, [rgb, width, cx + 8, cy + 4, $"{label}  radius {Mm(radius)} mm  jaw {Jaw(face):F0} deg  skin {Mm(deep)} mm in shaft".ToUpperInvariant(), ((byte)230, (byte)230, (byte)230)]);

                (clipX, clipY) = (cx, cy + top);
                var centre = new Vector3(0f, GameMouthLine - 0.006f, 0.07f);
                (float X, float Y) Front(Vector3 p) => (cx + cell / 2 - (p.X - centre.X) * scale, cy + top + cell / 2 - (p.Y - centre.Y) * scale);
                                foreach (var m in shown)
                {
                    var (mesh, now, colour) = (model.Meshes[m], SkinNow(face, model, model.Meshes[m]), colours[m % colours.Length]);
                    for (var i = 0; i + 2 < mesh.Indices.Length; i += 3)
                    {
                        var (p, q, r) = (now[mesh.Indices[i]], now[mesh.Indices[i + 1]], now[mesh.Indices[i + 2]]);
                        (clipX, clipY) = (cx, cy + top);
                        if (Vector3.Cross(q - p, r - p).Z > 0f && MathF.Min(p.Z, MathF.Min(q.Z, r.Z)) > 0.045f)
                        {
                            Line(Front(p), Front(q), colour);
                            Line(Front(q), Front(r), colour);
                            Line(Front(r), Front(p), colour);
                        }

                    }
                }

                (clipX, clipY) = (cx, cy + top);
                var (fx, fy) = Front(crossing);
                for (var k = 0; k < 720; k++)
                    Dot(fx + MathF.Cos(k * MathF.PI / 360f) * radius * scale, fy + MathF.Sin(k * MathF.PI / 360f) * radius * scale, 0, (255, 255, 255));

                (clipX, clipY) = (cx + cell, cy + top);
                (float X, float Y) Cut(Vector2 p) => (cx + cell + cell / 2 - p.X * scale, cy + top + cell / 2 - p.Y * scale);
                foreach (var (p, q, inside) in SkinAcross(face, model, shown, crossing, inward, 0f))
                    Line(Cut(p), Cut(q), inside ? ((byte)90, (byte)90, (byte)90) : ((byte)255, (byte)150, (byte)180));
                for (var k = 0; k < 720; k++)
                    Dot(cx + cell + cell / 2 + MathF.Cos(k * MathF.PI / 360f) * radius * scale, cy + top + cell / 2 + MathF.Sin(k * MathF.PI / 360f) * radius * scale, 0, (255, 255, 255));

                foreach (var name in GameLips)
                {
                    (clipX, clipY) = (cx, cy + top);
                    Dot(Front(face.Now(name, 1).Pos).X, Front(face.Now(name, 1).Pos).Y, 2, (255, 255, 0));
                }
            }

            var path = Path.Combine(folder, $"mouth-skin-{word}.png");
            File.WriteAllBytes(path, (byte[])png.Invoke(null, [width, height, rgb])!);
            Console.WriteLine(path);
        }
        finally
        {
            onGameFace = was;
        }
    }
}
