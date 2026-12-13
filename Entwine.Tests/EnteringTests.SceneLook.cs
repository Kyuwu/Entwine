using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;

namespace Entwine.Tests;

/// <summary> Reads a scene the plugin saved (Tools, Diagnostics, Save this scene) and draws it: as the game had it, and as this build makes it from the same bones. </summary>
internal static partial class EnteringTests
{
    private sealed class SavedBody
    {
        public string Label = string.Empty;
        public bool Local, NoAdult;
        public Kin Kin;
        public ushort Kind;
        public string? Table;
        public CharacterSetup Setup = null!;
        public readonly List<(string Path, string GamePath, uint Attributes, string? Copy)> Models = new();
        public readonly List<(int HangsOn, int HangsBy, string[] Names, int[] Parents, Xform[] AtRest)> Skeletons = new();
        public int[] First = [];
        public int Total;

        /// <summary> Every bone at rest in the body's own space, and where each name is found. </summary>
        public Xform[] RestModel = [];
        public readonly Dictionary<string, int> At = new(StringComparer.Ordinal);
    }

    private sealed class SavedFrame
    {
        public float Dt;
        public bool[] Present = [];
        public Xform[] Root = [];
        public Xform[][] Before = [], After = [];
    }

    private sealed class SavedScene
    {
        public string Folder = string.Empty;
        public readonly List<SavedBody> Bodies = new();
        public readonly List<SavedFrame> Frames = new();
        public JsonNode? Engine;
    }

    private static Xform Then(in Xform above, in Xform local)
        => new(above.Pos + Vector3.Transform(local.Pos * above.Scale, above.Rot), Quaternion.Normalize(above.Rot * local.Rot), above.Scale * local.Scale);

    private static Xform Back(in Xform x)
    {
        var rot = Quaternion.Conjugate(x.Rot);
        var scale = new Vector3(1f / x.Scale.X, 1f / x.Scale.Y, 1f / x.Scale.Z);
        return new Xform(Vector3.Transform(-x.Pos, rot) * scale, rot, scale);
    }

    private static SavedScene ReadScene(string folder)
    {
        var options = new JsonSerializerOptions { IncludeFields = true };
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "scene.json")))!;
        var scene = new SavedScene { Folder = folder, Engine = json["engine"] };
        foreach (var node in json["members"]!.AsArray())
        {
            var body = new SavedBody
            {
                Label = (string?)node!["label"] ?? string.Empty, Local = (bool)node["local"]!, NoAdult = (bool)node["noAdult"]!,
                Kin = Enum.Parse<Kin>((string)node["kin"]!), Kind = (ushort)(int)node["kind"]!, Table = (string?)node["table"],
                Setup = node["setup"].Deserialize<CharacterSetup>(options)!,
            };
            foreach (var model in node["models"]!.AsArray())
                body.Models.Add(((string)model!["path"]!, (string?)model["gamePath"] ?? string.Empty, (uint)model["attributes"]!, (string?)model["copy"]));

            var first = new List<int>();
            foreach (var skeleton in node["skeletons"]!.AsArray())
            {
                var names = skeleton!["bones"]!.AsArray().Select(n => (string?)n ?? string.Empty).ToArray();
                var parents = skeleton["parents"]!.AsArray().Select(n => (int)n!).ToArray();
                var values = skeleton["rest"]!.AsArray().Select(n => (float)n!).ToArray();
                var rest = new Xform[names.Length];
                for (var i = 0; i < rest.Length; i++)
                    rest[i] = Ten(values, i * 10);
                first.Add(body.Total);
                body.Total += names.Length;
                body.Skeletons.Add(((int)skeleton["hangsOn"]!, (int)skeleton["hangsBy"]!, names, parents, rest));
            }

            body.First = first.ToArray();
            scene.Bodies.Add(body);
        }

        using var reader = new BinaryReader(File.OpenRead(Path.Combine(folder, "poses.bin")));
        if (reader.ReadInt32() != SceneRecorder.Magic || reader.ReadInt32() != SceneRecorder.Version)
            throw new InvalidDataException("poses.bin is not a saved scene of this version");
        var count = reader.ReadInt32();
        for (var b = 0; b < count; b++)
        {
            var partials = reader.ReadInt32();
            for (var p = 0; p < partials; p++)
                reader.ReadInt32();
        }

        Xform One() => new(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
            new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
            new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));

        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            var frame = new SavedFrame { Dt = reader.ReadSingle(), Present = new bool[count], Root = new Xform[count], Before = new Xform[count][], After = new Xform[count][] };
            for (var b = 0; b < count; b++)
            {
                frame.Present[b] = reader.ReadBoolean();
                if (!frame.Present[b])
                    continue;

                frame.Root[b] = One();
                frame.Before[b] = new Xform[scene.Bodies[b].Total];
                frame.After[b] = new Xform[scene.Bodies[b].Total];
                for (var i = 0; i < frame.Before[b].Length; i++)
                    frame.Before[b][i] = One();
                for (var i = 0; i < frame.After[b].Length; i++)
                    frame.After[b][i] = One();
            }

            scene.Frames.Add(frame);
        }

        for (var b = 0; b < scene.Bodies.Count; b++)
            SettleRest(scene.Bodies[b], scene.Frames.FirstOrDefault(f => f.Present[b])?.Before[b]);
        return scene;
    }

    private static Xform Ten(float[] v, int at)
        => new(new Vector3(v[at], v[at + 1], v[at + 2]), new Quaternion(v[at + 3], v[at + 4], v[at + 5], v[at + 6]), new Vector3(v[at + 7], v[at + 8], v[at + 9]));

    /// <summary> Every bone at rest in the body's own space: the main skeleton down from its roots, and every other one placed so that the bone it hangs by goes with the main bone it hangs on, as a saved pose has the two. </summary>
    private static void SettleRest(SavedBody body, Xform[]? pose)
    {
        body.RestModel = new Xform[body.Total];
        for (var p = 0; p < body.Skeletons.Count; p++)
        {
            var (on, by, names, parents, rest) = body.Skeletons[p];
            var chain = new Xform[names.Length];
            for (var i = 0; i < names.Length; i++)
                chain[i] = parents[i] >= 0 && parents[i] < i ? Then(chain[parents[i]], rest[i]) : rest[i];

            var hung = new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One);
            if (p > 0 && pose != null && on >= 0 && on < body.Skeletons[0].Names.Length && by >= 0 && by < names.Length)
                hung = Then(Then(body.RestModel[on], Then(Back(pose[on]), pose[body.First[p] + by])), Back(chain[by]));
            for (var i = 0; i < names.Length; i++)
            {
                body.RestModel[body.First[p] + i] = p > 0 ? Then(hung, chain[i]) : chain[i];
                if (names[i].Length > 0)
                    body.At.TryAdd(names[i], body.First[p] + i);
            }
        }
    }

    /// <summary> The body's skeleton at rest as the plugin reads it for measuring. </summary>
    private static BindPose BindOf(SavedBody body)
    {
        var bind = new BindPose();
        for (var p = 0; p < body.Skeletons.Count; p++)
        {
            var (_, _, names, parents, rest) = body.Skeletons[p];
            var first = bind.Count;
            var at = new Xform[names.Length];
            for (var i = 0; i < names.Length; i++)
            {
                var x = rest[i];
                if (parents[i] >= 0 && parents[i] < i)
                    x = Then(at[parents[i]], x);
                else if (p > 0 && names[i].Length > 0 && bind.TryGet(names[i], out var main))
                    x.Pos = main;
                at[i] = x;
                bind.Add(names[i], parents[i] >= 0 && parents[i] < i ? first + parents[i] : -1, x.Pos, x.Rot, x.Scale);
            }
        }

        return bind;
    }

    private static unsafe FakeCharacter FakeOf(SavedBody body)
    {
        var partials = new FakePartial[body.Skeletons.Count];
        for (var p = 0; p < partials.Length; p++)
        {
            var (on, by, names, parents, _) = body.Skeletons[p];
            partials[p] = new FakePartial { ConnectedParent = (short)on, ConnectedBone = (short)by };
            for (var i = 0; i < names.Length; i++)
            {
                var rest = body.RestModel[body.First[p] + i];
                partials[p].Bones.Add(new FakeBone { Name = names[i], Parent = parents[i], Pos = rest.Pos, Rot = rest.Rot, Scale = rest.Scale });
            }
        }

        var fake = new FakeCharacter(Vector3.Zero, 0f, 1f, partials);
        for (var p = 0; p < partials.Length; p++)
        {
            var rig = fake.Skel->PartialSkeletons[p].GetHavokPose(0)->Skeleton;
            var rest = body.Skeletons[p].AtRest;
            for (var i = 0; i < rest.Length && i < rig->ReferencePose.Length; i++)
            {
                var t = rig->ReferencePose.Data + i;
                (t->Translation.X, t->Translation.Y, t->Translation.Z, t->Translation.W) = (rest[i].Pos.X, rest[i].Pos.Y, rest[i].Pos.Z, 0f);
                (t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W) = (rest[i].Rot.X, rest[i].Rot.Y, rest[i].Rot.Z, rest[i].Rot.W);
                (t->Scale.X, t->Scale.Y, t->Scale.Z, t->Scale.W) = (rest[i].Scale.X, rest[i].Scale.Y, rest[i].Scale.Z, 0f);
            }
        }

        return fake;
    }

    private static unsafe void Pose(FakeCharacter fake, SavedBody body, Xform root, Xform[] bones)
    {
        fake.Skel->Transform.Position = root.Pos;
        fake.Skel->Transform.Rotation = root.Rot;
        fake.Skel->Transform.Scale = root.Scale;
        for (var p = 0; p < fake.Partials.Length; p++)
        {
            for (var i = 0; i < fake.Partials[p].Bones.Count; i++)
            {
                var (bone, now) = (fake.Partials[p].Bones[i], bones[body.First[p] + i]);
                (bone.Pos, bone.Rot, bone.Scale) = (now.Pos, now.Rot, now.Scale);
            }
        }
    }

    private static Xform Mix(in Xform a, in Xform b, float t)
        => new(Vector3.Lerp(a.Pos, b.Pos, t), Quaternion.Normalize(Quaternion.Slerp(a.Rot, b.Rot, t)), Vector3.Lerp(a.Scale, b.Scale, t));

    private static Matrix4x4 MatrixOf(in Xform x) => Matrix4x4.CreateScale(x.Scale) * Matrix4x4.CreateFromQuaternion(x.Rot) * Matrix4x4.CreateTranslation(x.Pos);

    /// <summary> One mesh of a body's model, ready to be drawn in any pose: its vertices at rest in the body's own shape, what carries each, and its shown triangles. </summary>
    private sealed class Drawn
    {
        public string Name = string.Empty;
        public Vector3[] At = [];
        public int[] Bone = [];
        public float[] Share = [];
        public int Influences;
        public int[] Corners = [];
        public float[] Lip = [], Inside = [], Plug = [];
    }

    private static List<Drawn> ModelsOf(SavedScene scene, SavedBody body, BindPose bind, RaceDeform? table, Func<string, bool> wanted, HashSet<string> plugBones, List<string> said)
    {
        var all = new List<Drawn>();
        foreach (var seen in body.Models)
        {
            var name = SurfaceWork.NameOf(seen.GamePath.Length > 0 ? seen.GamePath : seen.Path);
            if (!wanted(name))
                continue;

            var model = ReadModel(scene, seen.Path, seen.Copy, out var why);
            if (model == null)
            {
                said.Add($"{body.Label}: {name} could not be read ({why})");
                continue;
            }

            var made = RaceDeform.KindIn(seen.GamePath);
            if (made == 0 || (table != null && !table.Knows(made)))
                made = RaceDeform.KindIn(seen.Path);
            var reshape = table != null && made != 0 && body.Kind != 0 && made != body.Kind && table.Knows(made) ? table.Chain(made, body.Kind) : null;
            RaceDeform.Matrix[][]? matrices = null;
            if (reshape is { Count: > 0 })
                matrices = reshape.Select(step => model.Bones.Select(bone => step.For(bone, bind)).ToArray()).ToArray();

            var to = model.Bones.Select(bone => body.At.TryGetValue(bone, out var at) ? at : -1).ToArray();
            var shown = 0;
            foreach (var mesh in model.Meshes)
            {
                if (mesh.Influences == 0)
                    continue;

                var drawn = new Drawn
                {
                    Name = name, Influences = mesh.Influences, At = new Vector3[mesh.Positions.Length],
                    Bone = new int[mesh.Positions.Length * mesh.Influences], Share = new float[mesh.Positions.Length * mesh.Influences],
                    Lip = new float[mesh.Positions.Length], Inside = new float[mesh.Positions.Length], Plug = new float[mesh.Positions.Length],
                };
                for (var v = 0; v < mesh.Positions.Length; v++)
                {
                    var at = v * mesh.Influences;
                    var total = 0;
                    for (var k = 0; k < mesh.Influences; k++)
                        total += mesh.BoneOf[at + k] != MdlGeometry.NoBone && mesh.BoneOf[at + k] < to.Length ? mesh.Weights[at + k] : 0;

                    var position = mesh.Positions[v];
                    for (var k = 0; k < mesh.Influences; k++)
                    {
                        int bone = mesh.BoneOf[at + k];
                        var share = total > 0 && bone != MdlGeometry.NoBone && bone < to.Length ? mesh.Weights[at + k] / (float)total : 0f;
                        (drawn.Bone[at + k], drawn.Share[at + k]) = (share > 0f ? to[bone] : -1, share);
                        if (share <= 0f)
                            continue;
                        if (plugBones.Contains(model.Bones[bone]))
                            drawn.Plug[v] += share;
                        if (Array.IndexOf(InsideMouth, model.Bones[bone]) >= 0)
                            drawn.Inside[v] += share;
                        else if (model.Bones[bone].Contains("lip", StringComparison.Ordinal))
                            drawn.Lip[v] += share;
                    }

                    if (matrices != null && total > 0)
                    {
                        foreach (var step in matrices)
                        {
                            var moved = Vector3.Zero;
                            for (var k = 0; k < mesh.Influences; k++)
                            {
                                if (drawn.Share[at + k] > 0f)
                                    moved += step[mesh.BoneOf[at + k]].Apply(position) * drawn.Share[at + k];
                            }

                            position = moved;
                        }
                    }

                    drawn.At[v] = position;
                }

                var corners = new List<int>();
                if (mesh.Parts.Length == 0)
                {
                    corners.AddRange(mesh.Indices.Select(i => (int)i));
                }
                else
                {
                    foreach (var part in mesh.Parts)
                    {
                        if ((part.AttributeMask & seen.Attributes) != part.AttributeMask)
                            continue;
                        for (var k = part.Start; k < part.Start + part.Count && k < mesh.Indices.Length; k++)
                            corners.Add(mesh.Indices[k]);
                    }
                }

                drawn.Corners = corners.ToArray();
                shown += drawn.Corners.Length / 3;
                if (Environment.GetEnvironmentVariable("ENTWINE_SCENE_PARTS") == "1")
                    said.Add($"   {name}: a mesh of {mesh.Positions.Length} vertices, {mesh.Indices.Length / 3} triangles, {drawn.Corners.Length / 3} shown; parts: {string.Join(", ", mesh.Parts.Select(p => $"{p.Count / 3} [{string.Join("+", model.Attributes.Where((_, a) => (p.AttributeMask >> a & 1) != 0))}]{((p.AttributeMask & seen.Attributes) != p.AttributeMask ? " hidden" : "")}"))}");
                if (drawn.Corners.Length >= 3)
                    all.Add(drawn);
            }

            said.Add($"{body.Label}: {name}: {shown} triangles" + (reshape is { Count: > 0 } ? $", reshaped from c{made:D4}" : string.Empty));
        }

        return all;
    }

    private static readonly Dictionary<string, MdlGeometry?> readModels = new(StringComparer.OrdinalIgnoreCase);

    private static MdlGeometry? ReadModel(SavedScene scene, string path, string? copy, out string why)
    {
        why = string.Empty;
        var file = copy != null ? Path.Combine(scene.Folder, copy) : path;
        if (readModels.TryGetValue(file, out var had))
            return had;
        if (!File.Exists(file))
        {
            why = "the file is not there";
            return readModels[file] = null;
        }

        return readModels[file] = MdlGeometry.Parse(File.ReadAllBytes(file), out why);
    }

    /// <summary> Where every vertex of a mesh is in the world, for a body's bones as they are. </summary>
    private static Vector3[] Skinned(Drawn drawn, SavedBody body, Xform root, Xform[] bones, Matrix4x4[] scratch)
    {
        for (var i = 0; i < bones.Length; i++)
            scratch[i] = MatrixOf(Back(body.RestModel[i])) * MatrixOf(bones[i]);

        var world = MatrixOf(root);
        var at = new Vector3[drawn.At.Length];
        for (var v = 0; v < at.Length; v++)
        {
            var sum = Vector3.Zero;
            var known = 0f;
            for (var k = 0; k < drawn.Influences; k++)
            {
                var (bone, share) = (drawn.Bone[v * drawn.Influences + k], drawn.Share[v * drawn.Influences + k]);
                if (share <= 0f || bone < 0)
                    continue;
                sum += Vector3.Transform(drawn.At[v], scratch[bone]) * share;
                known += share;
            }

            at[v] = Vector3.Transform(known > 1e-4f ? sum / known : drawn.At[v], world);
        }

        return at;
    }

    private static Xform[] NowOf(FakeCharacter fake, SavedBody body)
    {
        var now = new Xform[body.Total];
        for (var p = 0; p < fake.Partials.Length; p++)
        {
            for (var i = 0; i < fake.Partials[p].Bones.Count; i++)
                now[body.First[p] + i] = fake.Now(fake.Partials[p].Bones[i].Name, p);
        }

        return now;
    }

    /// <summary> How the lips and the rest of the face stand against the plug that passes them, as distances from the plug's own skin. </summary>
    private static List<string> LipsOnPlug(Vector3[] axis, List<Vector3> plug, List<Vector3> lips, List<(Vector3 At, string Bone)> face, Vector3 up, Vector3 left)
    {
        var lines = new List<string>();
        if (axis.Length < 2 || plug.Count == 0 || lips.Count == 0)
        {
            lines.Add("no plug or no lips to measure");
            return lines;
        }

        (float S, Vector3 Out, float R, Vector3 Dir) On(Vector3 p)
        {
            var best = (S: 0f, Out: Vector3.Zero, R: float.MaxValue, Dir: Vector3.UnitZ);
            var run = 0f;
            for (var i = 0; i + 1 < axis.Length; i++)
            {
                var d = axis[i + 1] - axis[i];
                var len = d.Length();
                if (len < 1e-5f)
                    continue;
                var dir = d / len;
                var t = Math.Clamp(Vector3.Dot(p - axis[i], dir), i == 0 ? -0.03f : 0f, i + 2 == axis.Length ? len + 0.08f : len);
                var off = p - (axis[i] + dir * t);
                var r = off.Length();
                if (r < best.R)
                    best = (run + t, r > 1e-6f ? off / r : Vector3.Zero, r, dir);
                run += len;
            }

            return best;
        }

        var skin = plug.Select(On).ToArray();
        var end = skin.Max(q => q.S);
        float RadiusAt(float s, Vector3 outward)
        {
            foreach (var (along, cos) in new[] { (0.005f, 0.94f), (0.01f, 0.82f), (0.02f, 0.7f) })
            {
                var (most, n) = (0f, 0);
                foreach (var q in skin)
                {
                    if (MathF.Abs(q.S - s) < along && Vector3.Dot(q.Out, outward) > cos)
                    {
                        most = MathF.Max(most, q.R);
                        n++;
                    }
                }

                if (n >= 2)
                    return most;
            }

            return float.NaN;
        }

        string[] names = ["top", "top, its left", "its left corner", "bottom, its left", "bottom", "bottom, its right", "its right corner", "top, its right"];
        var (low, high, where, count) = (new float[8], new float[8], new float[8], new int[8]);
        var fine = new float[24];
        Array.Fill(fine, float.MaxValue);
        Array.Fill(low, float.MaxValue);
        Array.Fill(high, float.MinValue);
        var middle = 0f;
        var counted = 0;
        foreach (var p in lips)
        {
            var on = On(p);
            if (on.S > end + 0.002f)
                continue;
            var r = RadiusAt(on.S, on.Out);
            if (float.IsNaN(r))
                continue;
            var upAcross = Vector3.Normalize(up - on.Dir * Vector3.Dot(up, on.Dir));
            var leftAcross = Vector3.Normalize(Vector3.Cross(on.Dir, upAcross));
            if (Vector3.Dot(leftAcross, left) < 0f)
                leftAcross = -leftAcross;
            var angle = MathF.Atan2(Vector3.Dot(on.Out, leftAcross), Vector3.Dot(on.Out, upAcross)) * 180f / MathF.PI;
            var sector = ((int)MathF.Round(angle / 45f) % 8 + 8) % 8;
            var gap = on.R - r;
            var bin = ((int)MathF.Floor((angle + 22.5f) / 15f) % 24 + 24) % 24;
            fine[bin] = MathF.Min(fine[bin], gap);
            if (gap < low[sector])
                (low[sector], where[sector]) = (gap, on.S);
            high[sector] = MathF.Max(high[sector], gap);
            count[sector]++;
            middle += on.S;
            counted++;
        }

        if (counted == 0)
        {
            lines.Add("the lips are not beside the plug anywhere");
            return lines;
        }

        middle /= counted;
        var dirAt = On(lips[0]).Dir;
        var acrossUp = Vector3.Normalize(up - dirAt * Vector3.Dot(up, dirAt));
        var acrossLeft = Vector3.Normalize(Vector3.Cross(dirAt, acrossUp));
        float Half(Vector3 toward) => RadiusAt(middle, toward);
        if (Environment.GetEnvironmentVariable("ENTWINE_SCENE_SHAPE") == "1")
        {
            for (var along = 0f; along <= end + 0.001f; along += 0.01f)
                lines.Add($"   shape at {along * 100f:F0} cm: up {RadiusAt(along, acrossUp) * 1000f:F0} down {RadiusAt(along, -acrossUp) * 1000f:F0} left {RadiusAt(along, acrossLeft) * 1000f:F0} right {RadiusAt(along, -acrossLeft) * 1000f:F0}");
        }
        lines.Add($"the lips sit {middle * 100f:F1} cm along the plug from its first bone (it ends {end * 100f:F1} cm along); there it is {(Half(acrossUp) + Half(-acrossUp)) * 100f:F1} cm from top to bottom and {(Half(acrossLeft) + Half(-acrossLeft)) * 100f:F1} cm from side to side (from the line of its bones: {Half(acrossUp) * 1000f:F0} mm up, {Half(-acrossUp) * 1000f:F0} down, {Half(acrossLeft) * 1000f:F0} and {Half(-acrossLeft) * 1000f:F0} to the sides)");
        if (Environment.GetEnvironmentVariable("ENTWINE_SCENE_ROUND") == "1")
        {
            var (plugAt, lipNear, lipAlong) = (new float[24], new float[24], new float[24]);
            Array.Fill(lipNear, float.MaxValue);
            foreach (var p in lips)
            {
                var on = On(p);
                if (on.S > end + 0.002f)
                    continue;
                var upThere = Vector3.Normalize(up - on.Dir * Vector3.Dot(up, on.Dir));
                var leftThere = Vector3.Normalize(Vector3.Cross(on.Dir, upThere));
                if (Vector3.Dot(leftThere, left) < 0f)
                    leftThere = -leftThere;
                var bin = ((int)MathF.Floor((MathF.Atan2(Vector3.Dot(on.Out, leftThere), Vector3.Dot(on.Out, upThere)) * 180f / MathF.PI + 7.5f) / 15f) % 24 + 24) % 24;
                if (on.R < lipNear[bin])
                    (lipNear[bin], lipAlong[bin]) = (on.R, on.S);
            }

            for (var b = 0; b < 24; b++)
            {
                var toward = acrossUp * MathF.Cos(b * 15f * MathF.PI / 180f) + (Vector3.Dot(acrossLeft, left) < 0f ? -acrossLeft : acrossLeft) * MathF.Sin(b * 15f * MathF.PI / 180f);
                plugAt[b] = lipNear[b] == float.MaxValue ? float.NaN : RadiusAt(lipAlong[b], toward);
            }

            lines.Add("round the plug from the top toward its left, every 15 degrees: the plug's skin from its line, the nearest lip skin from its line, and how far along (mm): "
                      + string.Join("  ", Enumerable.Range(0, 24).Select(b => lipNear[b] == float.MaxValue ? $"{b * 15}: -" : $"{b * 15}: {plugAt[b] * 1000f:F0}/{lipNear[b] * 1000f:F0}@{lipAlong[b] * 1000f:F0}")));
        }

        lines.Add("lip skin against the plug's skin in mm: the lip's edge where it stands furthest off within the place, to the farthest lip skin (above 0 is air, below 0 is inside the plug), and how far along the plug the nearest is:");
        for (var s = 0; s < 8; s++)
        {
            // the edge of the lip in each third of the place: the place is only closed where the worst third is
            var worst = float.MinValue;
            for (var b = 0; b < 3; b++)
                worst = MathF.Max(worst, fine[s * 3 + b] == float.MaxValue ? 0.03f : fine[s * 3 + b]);
            if (count[s] > 0)
                low[s] = worst;
            lines.Add(count[s] == 0
                ? $"   {names[s],-18} no lip skin there"
                : $"   {names[s],-18} {low[s] * 1000f,5:+0;-0} to {high[s] * 1000f,4:+0;-0}   at {where[s] * 100f:F1} cm   ({count[s]} points){(low[s] > 0.0015f ? "   AIR" : high[s] < 0.001f ? "   ALL INSIDE" : string.Empty)}");
        }

        var sunk = new Dictionary<string, (float Deep, int N)>(StringComparer.Ordinal);
        foreach (var (at, bone) in face)
        {
            var on = On(at);
            if (on.S > end + 0.002f)
                continue;
            var r = RadiusAt(on.S, on.Out);
            if (float.IsNaN(r) || on.R - r > -0.002f)
                continue;
            var had = sunk.TryGetValue(bone, out var found) ? found : (0f, 0);
            sunk[bone] = (MathF.Max(had.Item1, r - on.R), had.Item2 + 1);
        }

        lines.Add(sunk.Count == 0
            ? "no other skin of the face is inside the plug"
            : "other skin of the face inside the plug, deepest first: " + string.Join(", ", sunk.OrderByDescending(e => e.Value.Deep).Take(10).Select(e => $"{e.Key} {e.Value.Deep * 1000f:F0} mm ({e.Value.N} points)")));
        return lines;
    }

    /// <summary> The same measure as one line: nearest/farthest for each of the eight places round the plug. </summary>
    /// <summary> How much of the plug's skin behind the lips shows outside the body, looked at from the sides, the back and below: how many of its points, and how far from the body's skin at the most, in metres. </summary>
    private static (int Points, float Far) PlugOutside(List<Vector3> plug, List<Vector3> skin, List<int> corners, Vector3 lips, Vector3 front, Vector3 up, List<Vector3>? which = null)
    {
        const float pixel = 0.0015f, behind = 0.035f;
        var inside = plug.Where(p => Vector3.Dot(p - lips, front) < -behind).ToList();
        if (inside.Count == 0 || corners.Count < 3)
            return (0, 0f);

        var seen = new bool[inside.Count];
        var side = Vector3.Normalize(Vector3.Cross(up, front));
        foreach (var lift in (ReadOnlySpan<float>)[0f, -35f])
        {
            foreach (var turn in (ReadOnlySpan<float>)[70f, 110f, 150f, 180f, 210f, 250f, 290f])
            {
                var (a, e) = (turn * DeformMath.RadiansPerDegree, lift * DeformMath.RadiansPerDegree);
                var from = Vector3.Normalize((front * MathF.Cos(a) + side * MathF.Sin(a)) * MathF.Cos(e) + up * MathF.Sin(e));
                var way = -from;
                var u = Vector3.Normalize(Vector3.Cross(up, way));
                var v = Vector3.Cross(way, u);
                var (lowU, highU, lowV, highV) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
                foreach (var p in inside)
                    (lowU, highU, lowV, highV) = (MathF.Min(lowU, Vector3.Dot(p, u)), MathF.Max(highU, Vector3.Dot(p, u)), MathF.Min(lowV, Vector3.Dot(p, v)), MathF.Max(highV, Vector3.Dot(p, v)));
                (lowU, lowV) = (lowU - 4f * pixel, lowV - 4f * pixel);
                var (wide, tall) = ((int)((highU - lowU) / pixel) + 5, (int)((highV - lowV) / pixel) + 5);
                if (wide <= 0 || tall <= 0 || wide * (long)tall > 4_000_000)
                    continue;

                var depth = new float[wide * tall];
                Array.Fill(depth, float.MaxValue);
                for (var c = 0; c + 2 < corners.Count; c += 3)
                {
                    var (p0, p1, p2) = (skin[corners[c]], skin[corners[c + 1]], skin[corners[c + 2]]);
                    var (x0, y0, z0) = ((Vector3.Dot(p0, u) - lowU) / pixel, (Vector3.Dot(p0, v) - lowV) / pixel, Vector3.Dot(p0, way));
                    var (x1, y1, z1) = ((Vector3.Dot(p1, u) - lowU) / pixel, (Vector3.Dot(p1, v) - lowV) / pixel, Vector3.Dot(p1, way));
                    var (x2, y2, z2) = ((Vector3.Dot(p2, u) - lowU) / pixel, (Vector3.Dot(p2, v) - lowV) / pixel, Vector3.Dot(p2, way));
                    var (fromX, toX) = ((int)MathF.Floor(MathF.Min(x0, MathF.Min(x1, x2))) - 1, (int)MathF.Ceiling(MathF.Max(x0, MathF.Max(x1, x2))) + 1);
                    var (fromY, toY) = ((int)MathF.Floor(MathF.Min(y0, MathF.Min(y1, y2))) - 1, (int)MathF.Ceiling(MathF.Max(y0, MathF.Max(y1, y2))) + 1);
                    if (toX < 0 || toY < 0 || fromX >= wide || fromY >= tall)
                        continue;
                    var area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                    var near = MathF.Min(z0, MathF.Min(z1, z2));
                    for (var y = Math.Max(fromY, 0); y <= Math.Min(toY, tall - 1); y++)
                    {
                        for (var x = Math.Max(fromX, 0); x <= Math.Min(toX, wide - 1); x++)
                        {
                            var z = near;
                            if (MathF.Abs(area) > 1e-6f)
                            {
                                var (px, py) = (x + 0.5f, y + 0.5f);
                                var w1 = ((px - x0) * (y2 - y0) - (x2 - x0) * (py - y0)) / area;
                                var w2 = ((x1 - x0) * (py - y0) - (px - x0) * (y1 - y0)) / area;
                                var slack = MathF.Min(0.6f, 1f / MathF.Sqrt(MathF.Abs(area)));
                                if (w1 < -slack || w2 < -slack || w1 + w2 > 1f + slack)
                                    continue;
                                z = z0 + (z1 - z0) * Math.Clamp(w1, 0f, 1f) + (z2 - z0) * Math.Clamp(w2, 0f, 1f);
                            }

                            if (z < depth[y * wide + x])
                                depth[y * wide + x] = z;
                        }
                    }
                }

                for (var i = 0; i < inside.Count; i++)
                {
                    if (seen[i])
                        continue;
                    var (x, y) = ((int)((Vector3.Dot(inside[i], u) - lowU) / pixel), (int)((Vector3.Dot(inside[i], v) - lowV) / pixel));
                    var nearest = float.MaxValue;
                    for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        if (x + dx >= 0 && x + dx < wide && y + dy >= 0 && y + dy < tall)
                            nearest = MathF.Min(nearest, depth[(y + dy) * wide + x + dx]);
                    }

                    seen[i] = Vector3.Dot(inside[i], way) < nearest - 0.002f;
                }
            }
        }

        var far = 0f;
        var points = 0;
        for (var i = 0; i < inside.Count; i++)
        {
            if (!seen[i])
                continue;
            points++;
            which?.Add(inside[i]);
            var least = float.MaxValue;
            foreach (var q in skin)
                least = MathF.Min(least, Vector3.DistanceSquared(q, inside[i]));
            far = MathF.Max(far, MathF.Sqrt(least));
        }

        return (points, far);
    }

    private static string LipsOnPlugShort(Vector3[] axis, List<Vector3> plug, List<Vector3> lips, Vector3 up, Vector3 left)
    {
        var lines = LipsOnPlug(axis, plug, lips, [], up, left);
        if (lines.Count < 10)
            return lines[0];
        var places = lines.Skip(2).Take(8).Select(l =>
        {
            var words = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var to = Array.IndexOf(words, "to");
            return to > 0 ? $"{words[to - 1],3}/{words[to + 1],-3}{(l.Contains("AIR", StringComparison.Ordinal) ? "!" : l.Contains("ALL INSIDE", StringComparison.Ordinal) ? "#" : " ")}" : "  none  ";
        });
        return string.Join(" ", places) + "   " + lines[0].Split(' ')[3];
    }

    /// <summary> The bones a frame's work moved against the bone each hangs on, largest first. </summary>
    private static List<string> WhatMoved(SavedBody body, Xform[] before, Xform[] after, string[] names)
    {
        var moved = new List<(float Size, string Text)>();
        for (var p = 0; p < body.Skeletons.Count; p++)
        {
            var skeleton = body.Skeletons[p];
            for (var i = 0; i < skeleton.Names.Length; i++)
            {
                var at = body.First[p] + i;
                var above = skeleton.Parents[i] >= 0 ? body.First[p] + skeleton.Parents[i] : p > 0 && skeleton.HangsOn >= 0 ? skeleton.HangsOn : -1;
                if (above < 0 || (p > 0 && skeleton.Parents[i] < 0 && i == skeleton.HangsBy))
                    continue;
                static Vector3 Under(in Xform parent, Vector3 p) => Vector3.Transform(p - parent.Pos, Quaternion.Conjugate(parent.Rot)) / parent.Scale;
                var (was, now) = (Then(Back(before[above]), before[at]), Then(Back(after[above]), after[at]));
                var slid = (Under(after[above], after[at].Pos) * after[above].Scale - Under(before[above], before[at].Pos) * before[above].Scale).Length() * 1000f;
                var turned = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(was.Rot), Quaternion.Normalize(now.Rot))), 0f, 1f)) * 180f / MathF.PI;
                var grew = now.Scale / new Vector3(MathF.Max(was.Scale.X, 1e-4f), MathF.Max(was.Scale.Y, 1e-4f), MathF.Max(was.Scale.Z, 1e-4f));
                var swell = MathF.Max(MathF.Abs(grew.X - 1f), MathF.Max(MathF.Abs(grew.Y - 1f), MathF.Abs(grew.Z - 1f)));
                if (slid < 1f && turned < 1f && swell < 0.02f)
                    continue;
                moved.Add((slid + turned + swell * 100f, $"{names[at]}{(slid >= 1f ? $" {slid:F0} mm" : string.Empty)}{(turned >= 1f ? $" {turned:F0} deg" : string.Empty)}{(swell >= 0.02f ? $" x{grew.X:F2}/{grew.Y:F2}/{grew.Z:F2}" : string.Empty)}"));
            }
        }

        var lines = new List<string>();
        if (moved.Count == 0)
        {
            lines.Add("the frame's work moved no bone of this body");
            return lines;
        }

        var sorted = moved.OrderByDescending(m => m.Size).Select(m => m.Text).ToList();
        lines.Add($"the frame's work moved {sorted.Count} bones against what each hangs on:");
        for (var i = 0; i < Math.Min(sorted.Count, 60); i += 6)
            lines.Add("   " + string.Join("; ", sorted.Skip(i).Take(6)));
        return lines;
    }

    /// <summary> "scene-look [scene folder] [picture folder] [word] [frames]": draws a saved scene, as the game had it and as this build makes it. </summary>
    public static void DrawSavedScene(string folder, string into, string word, string which)
    {
        var scene = ReadScene(folder);
        Console.WriteLine($"{scene.Frames.Count} frames, {scene.Frames.Sum(f => f.Dt):F2} s, of {string.Join(" and ", scene.Bodies.Select(b => $"{b.Label} ({b.Total} bones, {b.Models.Count} models, c{b.Kind:D4})"))}");
        if (scene.Frames.Count == 0)
            return;

        var said = new List<string>();
        var fakes = scene.Bodies.Select(FakeOf).ToArray();
        var world = new World { Reactions = true, HandsEnabled = (bool?)scene.Engine?["hands"] ?? false };
        world.Engine.AllowAdult = (bool?)scene.Engine?["adult"] ?? true;
        world.Engine.MouthFaces = (bool?)scene.Engine?["mouthFaces"] ?? true;
        world.Engine.SkinLive = Environment.GetEnvironmentVariable("ENTWINE_SCENE_RESTSKIN") != "1";
        var members = new Member[fakes.Length];
        for (var b = 0; b < fakes.Length; b++)
        {
            if (float.TryParse(Environment.GetEnvironmentVariable("ENTWINE_SCENE_BULGE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bulges))
            {
                foreach (var socket in scene.Bodies[b].Setup.Sockets ?? [])
                    socket.BulgeSize *= bulges;
            }

            if (float.TryParse(Environment.GetEnvironmentVariable("ENTWINE_SCENE_WIDE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wides))
            {
                foreach (var socket in scene.Bodies[b].Setup.Sockets ?? [])
                    socket.FitWidth = wides;
            }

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
            foreach (var line in measured.Where(l => l.Contains("penis", StringComparison.Ordinal) || l.Contains("could not", StringComparison.Ordinal) || l.Contains("places measured", StringComparison.Ordinal)))
                Console.WriteLine($"skin: {body.Label}: {line}");
        }

        var taker = Array.FindIndex(members, m => m.Sockets.Any(s => s.Setup.Enabled && s.Setup.Template == PartTemplates.Mouth && s.Weight > 0.01f));
        if (taker < 0)
            taker = scene.Bodies.FindIndex(body => body.Local);
        if (taker < 0)
            taker = 0;

        string[] skipAlways = ["_hir", "_met", "_ear", "b0003_top"], skipTaker = ["_nek", "_wrs", "_rir", "_ril"];
        var only = Environment.GetEnvironmentVariable("ENTWINE_SCENE_ONLY");
        var models = new List<Drawn>[fakes.Length];
        for (var b = 0; b < fakes.Length; b++)
        {
            var own = b;
            var plugBones = new HashSet<string>(members[b].Setup.Plugs?.Where(p => p.Enabled && p.Template == PartTemplates.Plug).SelectMany(p => p.Bones.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)) ?? [], StringComparer.Ordinal);
            models[b] = ModelsOf(scene, scene.Bodies[b], binds[b], tables[b], name =>
                !skipAlways.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)) && !(own == taker && skipTaker.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)))
                && (only == null || only.Split(',').Any(o => name.Contains(o, StringComparison.OrdinalIgnoreCase))), plugBones, said);
        }

        foreach (var line in said)
            Console.WriteLine(line);

        int[] picked = which.Length > 0 ? which.Split(',').Select(int.Parse).Select(k => Math.Clamp(k, 0, scene.Frames.Count - 1)).ToArray() : [0, scene.Frames.Count / 3, 2 * scene.Frames.Count / 3];
        var replayed = new Dictionary<int, Xform[][]>();
        var stood = new Dictionary<int, string>();
        var skinShown = new Dictionary<int, Vector3[]>();
        var table = Environment.GetEnvironmentVariable("ENTWINE_SCENE_TABLE") == "1";
        for (var k = 0; k < 90; k++)
            Play(0, 1f / 60f, 0f);
        for (var k = 0; k < scene.Frames.Count; k++)
        {
            var dt = Math.Clamp(scene.Frames[Math.Min(k + 1, scene.Frames.Count - 1)].Dt, 1f / 240f, 0.1f);
            Play(k, dt / 2f, 0f);
            if (picked.Contains(k) || table)
            {
                replayed[k] = Enumerable.Range(0, fakes.Length).Select(b => NowOf(fakes[b], scene.Bodies[b])).ToArray();
                var now = members[taker].Sockets.First(s => s.Setup.Template == PartTemplates.Mouth).Enter;
                var crossedNow = now.MouthCrossAt - now.MouthGuess;
                if (now.Plug is { SkinPlaced: true } placed && members[taker].Editor is { } takerEditor)
                    skinShown[k] = placed.SkinShown.Select(takerEditor.ToWorld).ToArray();
                stood[k] = $"   skin {now.MouthSkin:F1} by {now.MouthSkinBy:F2} x{now.MouthSkinWide:F2} tall x{now.MouthSkinTall:F2} off {now.MouthSkinOff.X:+0.00;-0.00}/{now.MouthSkinOff.Y:+0.00;-0.00} oval {now.MouthOval:F2} at {now.MouthOff.X:+0.00;-0.00}/{now.MouthOff.Y:+0.00;-0.00} fit {now.MouthFit:F2}   in {now.Depth * 100f:F1} gap {now.Gap * 100f:F1} past {now.MouthPast * 100f:F1} level {now.Mouth:F2} jaw {now.MouthJawEased / DeformMath.RadiansPerDegree:F0} off {Vector3.Dot(crossedNow, now.MouthFrame.Side) * 1000f:F0}/{Vector3.Dot(crossedNow, now.MouthFrame.Up) * 1000f:F0} girth {now.Girth:F2}{(now.Plug is { } pt ? " thin " + string.Join(",", Enumerable.Range(0, pt.Count).Select(q => $"{pt.Thinned[q]:F2}")) : "")}{(now.Plug is { Owner.Editor: { } ne } pn ? " neck " + string.Join(",", Enumerable.Range(0, pn.Count).Select(q => $"{pn.Solver.SkinNear[q] * ne.WorldPerModel * 1000f:F0}")) : "")}{(now.Plug is { Owner.Editor: { } ge } ? $" wpm {ge.WorldPerModel:F2} wide {now.MouthWide:F2} before {now.MouthAcrossBefore * 1000f:F0}" : "")}{(now.Plug is { } pb ? " bends " + string.Join(",", Enumerable.Range(1, pb.Count - 1).Select(q => $"{MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(pb.ChainWorld[q] - pb.ChainWorld[q - 1]), Vector3.Normalize(pb.ChainWorld[q + 1] - pb.ChainWorld[q])), -1f, 1f)) * 180f / MathF.PI:F0}")) : "")} r {now.MouthAcross * 1000f:F0} oval {now.MouthOval:F2} off {now.MouthOff.X:F2}/{now.MouthOff.Y:F2} fit {now.MouthFit:F2} slope {now.MouthSlope:F2} lift {now.MouthLift * 1000f:F0} along {now.MouthAlong * 100f:F1}{(now.Plug is { Solved: true } pl ? $" chain {string.Join("+", Enumerable.Range(0, Math.Min(pl.Count, pl.ChainWorld.Length - 1)).Select(i => (Vector3.Distance(pl.ChainWorld[i], pl.ChainWorld[i + 1]) * 100f).ToString("F1")))}" : string.Empty)}";
            }
            Play(k, dt / 2f, 0.5f);
        }

        foreach (var note in world.Notes.Where(n => n.Contains("Mouth", StringComparison.Ordinal) || n.Contains("throat", StringComparison.Ordinal)).Distinct().Take(40))
            Console.WriteLine("now: " + note);

        (string Name, float Turn, float Nod, bool Cut)[] views = [("front", 0f, 0f, false), ("from below", 0f, -48f, false), ("from its left, below", 58f, -25f, false), ("from its right, below", -58f, -25f, false), ("side", 88f, 0f, false), ("cut through the middle", 90f, 0f, true)];
        const int top = 26;
        var cell = int.TryParse(Environment.GetEnvironmentVariable("ENTWINE_LOOK_CELL"), out var cellAsked) ? Math.Clamp(cellAsked, 200, 1200) : 440;
        var onlyGame = Environment.GetEnvironmentVariable("ENTWINE_LOOK_ROWS") is { } rowsAsked ? rowsAsked : string.Empty;
        var scale = float.TryParse(Environment.GetEnvironmentVariable("ENTWINE_LOOK_SCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var asked) ? asked : 2300f;
        var near = float.TryParse(Environment.GetEnvironmentVariable("ENTWINE_LOOK_NEAR"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var within) ? within : 0.2f;
        var whole = Environment.GetEnvironmentVariable("ENTWINE_LOOK_WHOLE") == "1";
        var rows = picked.Length * 2;
        var (width, height) = (cell * views.Length, (cell + top) * rows);
        var rgb = new byte[width * height * 3];
        var depth = new float[width * height];
        Array.Fill(rgb, (byte)20);
        Array.Fill(depth, float.MinValue);
        var png = typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!;
        var text = typeof(HandPicture).GetMethod("Text", BindingFlags.NonPublic | BindingFlags.Static)!;
        var scratch = scene.Bodies.Select(body => new Matrix4x4[body.Total]).ToArray();
        var flat = scene.Bodies.Select(body =>
        {
            var names = new string[body.Total];
            for (var p = 0; p < body.Skeletons.Count; p++)
            {
                for (var i = 0; i < body.Skeletons[p].Names.Length; i++)
                    names[body.First[p] + i] = body.Skeletons[p].Names[i];
            }

            return names;
        }).ToArray();
        var skin = new[] { new Vector3(236f, 190f, 170f), new Vector3(150f, 160f, 215f), new Vector3(170f, 215f, 160f), new Vector3(215f, 200f, 150f) };

        if (table)
        {
            var parts = models.Select((list, b) => list.Where(d => b == taker ? d.Name.Contains("_fac", StringComparison.OrdinalIgnoreCase) : d.Plug.Any(p => p >= 0.5f)).ToList()).ToArray();
            foreach (var game in (ReadOnlySpan<bool>)[true, false])
            {
                Console.WriteLine($"every frame, {(game ? "as the game had it" : "as this build makes it")}: lip skin against the plug's skin in mm, nearest/farthest, for top, top-left, left corner, bottom-left, bottom, bottom-right, right corner, top-right; then how far along the plug the lips sit, in cm");
                for (var k = 0; k < scene.Frames.Count; k++)
                {
                    var frame = scene.Frames[k];
                    if (!frame.Present[taker] || (!game && !replayed.ContainsKey(k)))
                        continue;
                    var bones = Enumerable.Range(0, fakes.Length).Select(b => !frame.Present[b] ? null : game ? frame.After[b] : replayed[k][b]).ToArray();
                    var (plugCloud, lipCloud) = (new List<Vector3>(), new List<Vector3>());
                    var giver = -1;
                    for (var b = 0; b < fakes.Length; b++)
                    {
                        if (bones[b] == null)
                            continue;
                        foreach (var drawn in parts[b])
                        {
                            var at = Skinned(drawn, scene.Bodies[b], frame.Root[b], bones[b]!, scratch[b]);
                            var used = new bool[at.Length];
                            foreach (var corner in drawn.Corners)
                                used[corner] = true;
                            for (var v = 0; v < at.Length; v++)
                            {
                                if (!used[v])
                                    continue;
                                if (b != taker && drawn.Plug[v] >= 0.5f)
                                {
                                    plugCloud.Add(at[v]);
                                    giver = b;
                                }
                                else if (b == taker && drawn.Inside[v] < 0.5f && drawn.Lip[v] >= 0.5f)
                                    lipCloud.Add(at[v]);
                            }
                        }
                    }

                    if (giver < 0)
                        continue;
                    var who = scene.Bodies[taker];
                    var headAt = who.At.TryGetValue("j_kao", out var foundHead) ? foundHead : 0;
                    var turned = Quaternion.Normalize(frame.Root[taker].Rot * frame.Before[taker][headAt].Rot * Quaternion.Conjugate(who.RestModel[headAt].Rot));
                    var (up, front) = (Vector3.Transform(Vector3.UnitY, turned), Vector3.Transform(Vector3.UnitZ, turned));
                    var chain = members[giver].Setup.Plugs!.First(p => p.Enabled && p.Template == PartTemplates.Plug).Bones.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
                    var givers = MatrixOf(frame.Root[giver]);
                    var axis = chain.Where(scene.Bodies[giver].At.ContainsKey).Select(n => Vector3.Transform(bones[giver]![scene.Bodies[giver].At[n]].Pos, givers)).ToArray();
                    var shows = string.Empty;
                    if (k % 3 == 0)
                    {
                        var (bodySkin, bodyCorners) = (new List<Vector3>(), new List<int>());
                        foreach (var drawn in models[taker].Where(d => d.Name.Contains("_fac", StringComparison.OrdinalIgnoreCase) || d.Name.Contains("_top", StringComparison.OrdinalIgnoreCase)))
                        {
                            var first = bodySkin.Count;
                            bodySkin.AddRange(Skinned(drawn, who, frame.Root[taker], bones[taker]!, scratch[taker]));
                            bodyCorners.AddRange(drawn.Corners.Select(c => c + first));
                        }

                        var lipsMiddle = lipCloud.Count > 0 ? lipCloud.Aggregate(Vector3.Zero, (sum, p) => sum + p) / lipCloud.Count : Vector3.Transform(bones[taker]![headAt].Pos, MatrixOf(frame.Root[taker]));
                        var outside = Environment.GetEnvironmentVariable("ENTWINE_SCENE_DIFF") == "1" ? new List<Vector3>() : null;
                        var (outPoints, outFar) = PlugOutside(plugCloud, bodySkin, bodyCorners, lipsMiddle, front, up, outside);
                        shows = $"   shows {outPoints,4} pts {outFar * 1000f,3:F0} mm";
                        if (outside is { Count: > 0 } && who.At.TryGetValue("j_kubi", out var neckBone))
                        {
                            var neck = Vector3.Transform(bones[taker]![neckBone].Pos, MatrixOf(frame.Root[taker]));
                            var sideways = Vector3.Cross(up, front);
                            shows += "   outside, from the neck bone (side/front/up mm, nearest plug bone): " + string.Join("; ", outside.Select(p =>
                            {
                                var nearest = Enumerable.Range(0, axis.Length).OrderBy(i => Vector3.Distance(axis[i], p)).First();
                                return $"{Vector3.Dot(p - neck, sideways) * 1000f:F0}/{Vector3.Dot(p - neck, front) * 1000f:F0}/{Vector3.Dot(p - neck, up) * 1000f:F0} {(char)('a' + nearest)} {Vector3.Distance(axis[nearest], p) * 1000f:F0}";
                            })) + "  ";
                        }
                    }

                    if (!game && skinShown.TryGetValue(k, out var kept) && plugCloud.Count > 0 && Environment.GetEnvironmentVariable("ENTWINE_SCENE_DIFF") == "1")
                    {
                        var (sum, most) = (0f, 0f);
                        foreach (var p in kept)
                        {
                            var nearest = float.MaxValue;
                            foreach (var q in plugCloud)
                                nearest = MathF.Min(nearest, Vector3.DistanceSquared(p, q));
                            nearest = MathF.Sqrt(nearest);
                            (sum, most) = (sum + nearest, MathF.Max(most, nearest));
                        }

                        shows += $"   kept skin {kept.Length} pts: {sum / kept.Length * 1000f:F1} mm from the drawn skin on average, {most * 1000f:F1} at the most";
                    }

                    Console.WriteLine($"   {k,3}  " + LipsOnPlugShort(axis, plugCloud, lipCloud, up, Vector3.Cross(up, front)) + shows + (game || !stood.TryGetValue(k, out var stand) ? string.Empty : stand));
                    if (!game && Environment.GetEnvironmentVariable("ENTWINE_SCENE_DIFF") == "1" && frame.After[giver] is { } hadPlug && frame.After[taker] is { } hadBody)
                    {
                        string Against(SavedBody body, string[] names, Xform[] had, Xform[] now, Matrix4x4 root) => string.Join(", ", names.Where(body.At.ContainsKey).Select(n =>
                        {
                            var i = body.At[n];
                            var off = Vector3.Transform(now[i].Pos, root) - Vector3.Transform(had[i].Pos, root);
                            return $"{n} {off.Length() * 1000f:F0} mm (up {Vector3.Dot(off, up) * 1000f:F0}, front {Vector3.Dot(off, front) * 1000f:F0}, side {Vector3.Dot(off, Vector3.Cross(up, front)) * 1000f:F0}) scale {had[i].Scale.X:F2}/{had[i].Scale.Y:F2}/{had[i].Scale.Z:F2} now {now[i].Scale.X:F2}/{now[i].Scale.Y:F2}/{now[i].Scale.Z:F2}";
                        }));
                        Console.WriteLine("        this build against the game, plug: " + Against(scene.Bodies[giver], chain, hadPlug, bones[giver]!, givers));
                        Console.WriteLine("        this build against the game, body: " + Against(who, ["j_kubi", "j_kao", "j_f_ago", "j_sebo_c"], hadBody, bones[taker]!, MatrixOf(frame.Root[taker])));
                        if (who.At.TryGetValue("j_kubi", out var neckAt))
                        {
                            var neck = Vector3.Transform(bones[taker]![neckAt].Pos, MatrixOf(frame.Root[taker]));
                            var sideways = Vector3.Cross(up, front);
                            string From(Xform[] of) => string.Join(", ", chain.Where(scene.Bodies[giver].At.ContainsKey).Select(n =>
                            {
                                var off = Vector3.Transform(of[scene.Bodies[giver].At[n]].Pos, givers) - neck;
                                return $"{n[^1]} side {Vector3.Dot(off, sideways) * 1000f:F0} front {Vector3.Dot(off, front) * 1000f:F0} up {Vector3.Dot(off, up) * 1000f:F0}";
                            }));
                            Console.WriteLine("        plug bones from the neck bone, mm, the game: " + From(hadPlug));
                            Console.WriteLine("        plug bones from the neck bone, mm, this build: " + From(bones[giver]!));
                        }
                    }
                }
            }

            return;
        }

        for (var row = 0; row < rows; row++)
        {
            var (k, game) = (picked[row / 2], row % 2 == 0);
            var frame = scene.Frames[k];
            if (!frame.Present[taker] || (onlyGame == "game" && !game) || (onlyGame == "build" && game))
                continue;

            var bones = Enumerable.Range(0, fakes.Length).Select(b => !frame.Present[b] ? null : game ? frame.After[b] : replayed.TryGetValue(k, out var made) ? made[b] : frame.Before[b]).ToArray();
            var who = scene.Bodies[taker];
            var rootOf = MatrixOf(frame.Root[taker]);
            var lipNames = who.At.Keys.Where(n => n.StartsWith("j_f_ulip", StringComparison.Ordinal) || n.StartsWith("j_f_dlip", StringComparison.Ordinal)).ToArray();
            var headAt = who.At.TryGetValue("j_kao", out var foundHead) ? foundHead : 0;
            var centre = lipNames.Length > 0
                ? lipNames.Aggregate(Vector3.Zero, (sum, n) => sum + Vector3.Transform(frame.Before[taker][who.At[n]].Pos, rootOf)) / lipNames.Length
                : Vector3.Transform(frame.Before[taker][headAt].Pos, rootOf);
            var turned = Quaternion.Normalize(frame.Root[taker].Rot * frame.Before[taker][headAt].Rot * Quaternion.Conjugate(who.RestModel[headAt].Rot));
            var (up, front) = (Vector3.Transform(Vector3.UnitY, turned), Vector3.Transform(Vector3.UnitZ, turned));
            var side = Vector3.Cross(up, front);

            var corners = new List<Vector3>();
            var colours = new List<Vector3>();
            var (plugCloud, lipCloud, faceCloud) = (new List<Vector3>(), new List<Vector3>(), new List<(Vector3 At, string Bone)>());
            var giver = -1;
            for (var b = 0; b < fakes.Length; b++)
            {
                if (bones[b] == null)
                    continue;
                foreach (var drawn in models[b])
                {
                    var at = Skinned(drawn, scene.Bodies[b], frame.Root[b], bones[b]!, scratch[b]);
                    var used = new bool[at.Length];
                    foreach (var corner in drawn.Corners)
                        used[corner] = true;
                    for (var v = 0; v < at.Length; v++)
                    {
                        if (!used[v])
                            continue;
                        if (b != taker)
                        {
                            if (drawn.Plug[v] >= 0.5f)
                            {
                                plugCloud.Add(at[v]);
                                giver = b;
                            }

                            continue;
                        }

                        if (!drawn.Name.Contains("_fac", StringComparison.OrdinalIgnoreCase) || drawn.Inside[v] >= 0.5f)
                            continue;
                        if (drawn.Lip[v] >= 0.5f)
                        {
                            lipCloud.Add(at[v]);
                            continue;
                        }

                        var (heavy, most) = (-1, 0f);
                        for (var j = 0; j < drawn.Influences; j++)
                        {
                            if (drawn.Share[v * drawn.Influences + j] > most && drawn.Bone[v * drawn.Influences + j] >= 0)
                                (heavy, most) = (drawn.Bone[v * drawn.Influences + j], drawn.Share[v * drawn.Influences + j]);
                        }

                        faceCloud.Add((at[v], heavy >= 0 ? flat[taker][heavy] : "?"));
                    }
                    var tone = skin[b == taker ? 0 : 1 + (b > taker ? b - 1 : b) % 3];
                    for (var c = 0; c + 2 < drawn.Corners.Length; c += 3)
                    {
                        var (i0, i1, i2) = (drawn.Corners[c], drawn.Corners[c + 1], drawn.Corners[c + 2]);
                        if (MathF.Min((at[i0] - centre).LengthSquared(), MathF.Min((at[i1] - centre).LengthSquared(), (at[i2] - centre).LengthSquared())) > near * near)
                            continue;
                        if (b != taker && !whole && drawn.Plug[i0] + drawn.Plug[i1] + drawn.Plug[i2] < 1.2f)
                            continue;
                        foreach (var corner in (ReadOnlySpan<int>)[i0, i1, i2])
                        {
                            corners.Add(at[corner]);
                            colours.Add(Vector3.Lerp(Vector3.Lerp(tone, new Vector3(214f, 96f, 120f), Math.Clamp(drawn.Lip[corner] * 1.2f, 0f, 1f)), new Vector3(110f, 30f, 44f), Math.Clamp(drawn.Inside[corner] * 1.5f, 0f, 1f)));
                        }
                    }
                }
            }

            Console.WriteLine($"frame {k}, {(game ? "as the game had it" : "as this build makes it")}:");
            if (giver >= 0)
            {
                var chain = members[giver].Setup.Plugs!.First(p => p.Enabled && p.Template == PartTemplates.Plug).Bones.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
                var givers = MatrixOf(frame.Root[giver]);
                var axis = chain.Where(scene.Bodies[giver].At.ContainsKey).Select(n => Vector3.Transform(bones[giver]![scene.Bodies[giver].At[n]].Pos, givers)).ToArray();
                foreach (var line in LipsOnPlug(axis, plugCloud, lipCloud, faceCloud, up, side))
                    Console.WriteLine("  " + line);
            }

            foreach (var line in WhatMoved(who, frame.Before[taker], bones[taker]!, flat[taker]))
                Console.WriteLine("  " + line);
            if (giver >= 0 && Environment.GetEnvironmentVariable("ENTWINE_SCENE_LIPS") == "1")
            {
                var chain = members[giver].Setup.Plugs!.First(p => p.Enabled && p.Template == PartTemplates.Plug).Bones.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
                var givers = MatrixOf(frame.Root[giver]);
                var axis = chain.Where(scene.Bodies[giver].At.ContainsKey).Select(n => Vector3.Transform(bones[giver]![scene.Bodies[giver].At[n]].Pos, givers)).ToArray();
                var lipBones = who.At.Keys.Where(n => n.StartsWith("j_f_", StringComparison.Ordinal) && n.Contains("lip", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToArray();
                Vector3 World(Xform[] pose, string n) => Vector3.Transform(pose[who.At[n]].Pos, rootOf);
                var mid = lipBones.Aggregate(Vector3.Zero, (sum, n) => sum + World(frame.Before[taker], n)) / lipBones.Length;
                // where the plug's line passes the plane of the lips (through their middle, facing the head's front)
                var (cross, way) = (mid, front);
                for (var i = 0; i + 1 < axis.Length; i++)
                {
                    var (a, b) = (Vector3.Dot(axis[i] - mid, front), Vector3.Dot(axis[i + 1] - mid, front));
                    if ((a > 0f) != (b > 0f) || i + 2 == axis.Length)
                    {
                        var t = MathF.Abs(a - b) > 1e-6f ? a / (a - b) : 0f;
                        (cross, way) = (axis[i] + (axis[i + 1] - axis[i]) * t, Vector3.Normalize(axis[i + 1] - axis[i]));
                        if ((a > 0f) != (b > 0f))
                            break;
                    }
                }

                Console.WriteLine($"  lip bones in the head's own frame, in mm from the middle of the lips as the animation has them (to its left, up, forward): the plug's line passes at {Vector3.Dot(cross - mid, side) * 1000f:F0}, {Vector3.Dot(cross - mid, up) * 1000f:F0}, {Vector3.Dot(cross - mid, front) * 1000f:F0}, going {Vector3.Dot(way, side):F2}, {Vector3.Dot(way, up):F2}, {Vector3.Dot(way, front):F2}");
                foreach (var n in lipBones)
                {
                    var (was, now) = (World(frame.Before[taker], n) - mid, World(bones[taker]!, n) - mid);
                    // distance of the bone from the plug's line, now
                    var off = World(bones[taker]!, n) - cross;
                    var from = (off - way * Vector3.Dot(off, way)).Length();
                    Console.WriteLine($"     {n,-16} was {Vector3.Dot(was, side) * 1000f,4:F0} {Vector3.Dot(was, up) * 1000f,4:F0} {Vector3.Dot(was, front) * 1000f,4:F0}   now {Vector3.Dot(now, side) * 1000f,4:F0} {Vector3.Dot(now, up) * 1000f,4:F0} {Vector3.Dot(now, front) * 1000f,4:F0}   {from * 1000f,3:F0} from the plug's line");
                }

                foreach (var n in new[] { "j_f_ago", "j_f_hoho_l", "j_f_hoho_r", "j_f_dhoho_l", "j_f_dhoho_r", "j_f_shoho_l", "j_f_shoho_r", "j_f_hana", "j_f_face", "j_kao", "j_kubi" })
                {
                    if (!who.At.ContainsKey(n))
                        continue;
                    var (was, now) = (World(frame.Before[taker], n) - mid, World(bones[taker]!, n) - mid);
                    Console.WriteLine($"     {n,-16} was {Vector3.Dot(was, side) * 1000f,4:F0} {Vector3.Dot(was, up) * 1000f,4:F0} {Vector3.Dot(was, front) * 1000f,4:F0}   now {Vector3.Dot(now, side) * 1000f,4:F0} {Vector3.Dot(now, up) * 1000f,4:F0} {Vector3.Dot(now, front) * 1000f,4:F0}");
                }
            }

            if (giver >= 0)
            {
                foreach (var line in WhatMoved(scene.Bodies[giver], frame.Before[giver], bones[giver]!, flat[giver]))
                    Console.WriteLine("  the other body: " + line);
            }

            for (var w = 0; w < views.Length; w++)
            {
                var (cx, cy) = (w * cell, row * (cell + top) + top);
                var (turn, nod) = (views[w].Turn * MathF.PI / 180f, views[w].Nod * MathF.PI / 180f);
                var toEye = Vector3.Normalize(front * (MathF.Cos(turn) * MathF.Cos(nod)) + side * (MathF.Sin(turn) * MathF.Cos(nod)) + up * MathF.Sin(nod));
                var right = Vector3.Normalize(Vector3.Cross(MathF.Abs(Vector3.Dot(up, toEye)) > 0.95f ? -front : up, toEye));
                var above = Vector3.Cross(toEye, right);
                Vector3 Seen(Vector3 p)
                {
                    var d = p - centre;
                    return new Vector3(cx + cell / 2 + Vector3.Dot(d, right) * scale, cy + cell / 2 - Vector3.Dot(d, above) * scale, Vector3.Dot(d, toEye));
                }

                for (var i = 0; i + 2 < corners.Count; i += 3)
                {
                    var (p, q, r) = (Seen(corners[i]), Seen(corners[i + 1]), Seen(corners[i + 2]));
                    var normal = Vector3.Cross(corners[i + 1] - corners[i], corners[i + 2] - corners[i]);
                    if (normal.LengthSquared() < 1e-20f)
                        continue;
                    normal = Vector3.Normalize(normal);
                    var lit = 0.3f + 0.7f * MathF.Abs(Vector3.Dot(normal, Vector3.Normalize(toEye * 0.9f + above * 0.35f + right * 0.25f)));
                    var area = (q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y);
                    if (MathF.Abs(area) < 1e-6f)
                        continue;

                    var (x0, x1) = ((int)MathF.Max(cx, MathF.Floor(MathF.Min(p.X, MathF.Min(q.X, r.X)))), (int)MathF.Min(cx + cell - 1, MathF.Ceiling(MathF.Max(p.X, MathF.Max(q.X, r.X)))));
                    var (y0, y1) = ((int)MathF.Max(cy, MathF.Floor(MathF.Min(p.Y, MathF.Min(q.Y, r.Y)))), (int)MathF.Min(cy + cell - 1, MathF.Ceiling(MathF.Max(p.Y, MathF.Max(q.Y, r.Y)))));
                    for (var y = y0; y <= y1; y++)
                    {
                        for (var x = x0; x <= x1; x++)
                        {
                            var (fx, fy) = (x + 0.5f, y + 0.5f);
                            var wp = ((q.X - fx) * (r.Y - fy) - (r.X - fx) * (q.Y - fy)) / area;
                            var wq = ((r.X - fx) * (p.Y - fy) - (p.X - fx) * (r.Y - fy)) / area;
                            var wr = 1f - wp - wq;
                            if (wp < 0f || wq < 0f || wr < 0f)
                                continue;

                            var z = wp * p.Z + wq * q.Z + wr * r.Z;
                            if ((views[w].Cut && z > 0f) || z <= depth[y * width + x])
                                continue;

                            depth[y * width + x] = z;
                            var c = (colours[i] * wp + colours[i + 1] * wq + colours[i + 2] * wr) * lit;
                            (rgb[(y * width + x) * 3], rgb[(y * width + x) * 3 + 1], rgb[(y * width + x) * 3 + 2]) = ((byte)Math.Clamp(c.X, 0f, 255f), (byte)Math.Clamp(c.Y, 0f, 255f), (byte)Math.Clamp(c.Z, 0f, 255f));
                        }
                    }
                }
            }

            text.Invoke(null, [rgb, width, 8, row * (cell + top) + 7, $"frame {k}  {(game ? "as the game had it" : "as this build makes it")}  ({string.Join(", ", views.Select(v => v.Name))})".ToUpperInvariant(), ((byte)230, (byte)230, (byte)230)]);
        }

        Directory.CreateDirectory(into);
        var file = Path.Combine(into, $"scene-{word}.png");
        File.WriteAllBytes(file, (byte[])png.Invoke(null, [width, height, rgb])!);
        Console.WriteLine(file);
    }

    /// <summary> "scene-record [folder]": saves a made-up scene with the plugin's own recorder, to try the reading and drawing on. </summary>
    public static void RecordMadeUpScene(string folder)
    {
        var was = onGameFace;
        onGameFace = true;
        try
        {
            var (world, _, b, plugBody, face) = MouthScene(1.67f);
            using var keepPlug = plugBody;
            using var keepFace = face;
            var recorder = new SceneRecorder { Note = Console.WriteLine };
            var job = new SurfaceJob { Kind = 801 };
            if (File.Exists(FaceFile))
                job.Models.Add(new SurfaceJob.ModelSeen(FaceFile, "chara/human/c0801/obj/face/f0101/model/c0801f0101_fac.mdl", uint.MaxValue));
            world.BeforeStep = () => recorder.Before(world.Members, 1f / 60f);
            world.AfterStep = () => recorder.After(member => member == b ? (job, null) : null, () => new JsonObject { ["hands"] = false, ["adult"] = true, ["mouthFaces"] = true });
            for (var k = 1; k <= 90; k++)
            {
                face.Place(FaceMouthAt(0.40f + (0.07f - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / 90f)), 180f, 1f);
                world.Frame();
            }

            world.Run(60);
            recorder.Start(folder);
            for (var k = 0; k < 800 && recorder.Busy; k++)
            {
                face.Place(FaceMouthAt(0.07f + 0.02f * MathF.Sin(k * 0.05f)), 180f, 1f);
                world.Frame();
            }

            for (var wait = 0; wait < 100 && recorder.Busy; wait++)
                System.Threading.Thread.Sleep(50);
            Console.WriteLine(recorder.Status);
        }
        finally
        {
            onGameFace = was;
        }
    }
}
