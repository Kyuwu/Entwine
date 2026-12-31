using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> A made-up body for the cum checks: a skeleton with a skin of capsules and balls round its bones.
/// Can also be only a penis tip, for a shooter. </summary>
internal sealed class CumTestBody : IDisposable
{
    public readonly ulong Key;
    public readonly FakeCharacter? Character;
    public readonly PoseEditor? Editor;
    public WholeSkin? Skin;

    /// <summary> Goes up when the skin is read anew. </summary>
    public int Version = 1;

    /// <summary> Cum may land on it. </summary>
    public bool Takes = true;

    /// <summary> A penis tip and the way it points, in the world. </summary>
    public bool HasTip;
    public Vector3 Tip, TipWay = -Vector3.UnitZ;

    /// <summary> An opening (socket 0) in the body's model space: where, the way out, how deep a penis is in it. </summary>
    public bool HasOpening;
    public Vector3 Opening, OpeningOut;
    public float Depth;

    /// <summary> A mouth (socket 2) on the front of the head's ball, and how deep a penis is in it. </summary>
    public bool HasMouth;
    public float MouthDepth;

    /// <summary> An anus (socket 1) in the body's model space: where, the way out, how deep a penis is in it. </summary>
    public bool HasAnus;
    public Vector3 Anus, AnusOut;
    public float AnusDepth;

    /// <summary> Whose penis is in its openings, as the game tells it (0 not told, <see cref="CumOpening.Other"/> something else). </summary>
    public ulong InBy;

    /// <summary> How the head is turned on its ball (the mouth and the eyes go with it; the ball's skin is the same). </summary>
    public Quaternion HeadTurn = Quaternion.Identity;

    /// <summary> The capsules of its skin at rest, in its model space. </summary>
    public readonly List<(string Bone, Vector3 From, Vector3 To, float Round)> Pieces = new();

    /// <summary> Hair: a cap of skin points <see cref="HairOff"/> over the top and back of the head, which cum does not stay on. </summary>
    public bool Hair;
    public float HairOff = 0.02f;

    /// <summary> Thin parts (a lip, an ear, thin cloth): flat boxes carried by a bone, skin on both faces; the front face at At facing Out, in model space. </summary>
    public readonly List<(string Bone, Vector3 At, Vector3 Out, Vector3 Up, float Wide, float High, float Thick)> Sheets = new();

    /// <summary> One mark per skin point: hair (cum never stays), penis (its own cum never stays),
    /// or tongue (cum lands on it, but it lifts nothing beside it). </summary>
    public byte[] NoCum = [];

    public const byte HairMark = 1, PenisMark = 2, TongueMark = 4;

    /// <summary> How much fuller than its capsules the skin is read (as a bulkier outfit or body would give), in metres. </summary>
    public float Fuller;

    // The skin's state this frame, as the world leaves it: begun and posed.
    public int Begun = -1, Posed = -1;

    public const float Gap = 0.012f;

    /// <summary> A body standing at <paramref name="at"/>, turned by <paramref name="yaw"/> degrees, its skin's points <paramref name="gap"/> apart. </summary>
    public unsafe CumTestBody(ulong key, Vector3 at, float yaw, float scale = 1f, float gap = Gap, float phase = 0f)
    {
        Key = key;
        Character = FakeCharacter.Soft(at, yaw, scale);
        Editor = new PoseEditor(0, key);
        Editor.Begin(Character.Skel);
        MakePieces();
        Skin = MakeSkin(gap, phase);
    }

    /// <summary> A shooter that is only a tip. </summary>
    public CumTestBody(ulong key, Vector3 tip, Vector3 way)
    {
        Key = key;
        (HasTip, Tip, TipWay) = (true, tip, Vector3.Normalize(way));
        Takes = false;
    }

    public void Dispose() => Character?.Dispose();

    /// <summary> Reads the skin anew, its points laid out a little differently (as another outfit would give); <paramref name="fuller"/>: that much bigger all over. </summary>
    public void ReadSkinAnew(float gap, float phase, float fuller = 0f)
    {
        Fuller = fuller;
        Skin = MakeSkin(gap, phase);
        Version++;
        (Begun, Posed) = (-1, -1);
    }

    /// <summary> Gives the body hair <paramref name="off"/> over the scalp (before any cum is on it). </summary>
    public void GrowHair(float gap = Gap, float off = 0.02f)
    {
        Hair = true;
        HairOff = off;
        Skin = MakeSkin(gap, 0f);
        (Begun, Posed) = (-1, -1);
    }

    /// <summary> Adds a thin part, its back face <paramref name="thick"/> behind its front (before any cum is on it). </summary>
    public void AddSheet(string bone, Vector3 at, Vector3 way, Vector3 up, float wide, float high, float thick, float gap = Gap)
    {
        way = Vector3.Normalize(way);
        Sheets.Add((bone, at, way, Vector3.Normalize(up - way * Vector3.Dot(up, way)), wide, high, thick));
        Skin = MakeSkin(gap, 0f);
        (Begun, Posed) = (-1, -1);
    }

    private void MakePieces()
    {
        Vector3 At(string bone) => Editor!.TryGet(Editor.Find(bone), out var x) ? x.Pos : new Vector3(float.NaN);
        Pieces.Add(("j_kosi", At("j_kosi"), At("j_sebo_a"), 0.13f));
        Pieces.Add(("j_sebo_a", At("j_sebo_a"), At("j_sebo_b"), 0.12f));
        Pieces.Add(("j_sebo_b", At("j_sebo_b"), At("j_sebo_c"), 0.12f));
        Pieces.Add(("j_sebo_c", At("j_sebo_c"), At("j_kubi"), 0.09f));
        Pieces.Add(("j_kubi", At("j_kubi"), At("j_kao"), 0.05f));
        var head = At("j_kao") + new Vector3(0f, 0.08f, 0.01f);
        Pieces.Add(("j_kao", head, head, 0.095f));
        foreach (var side in new[] { "l", "r" })
        {
            var sign = side == "l" ? 1f : -1f;
            var chest = new Vector3(sign * 0.065f, 1.19f, 0.07f);
            Pieces.Add(($"j_mune_{side}", chest, chest, 0.07f));
            Pieces.Add(($"j_ude_a_{side}", At($"j_ude_a_{side}"), At($"j_ude_b_{side}"), 0.045f));
            Pieces.Add(($"j_ude_b_{side}", At($"j_ude_b_{side}"), At($"j_te_{side}"), 0.04f));
            Pieces.Add(($"j_asi_a_{side}", At($"j_asi_a_{side}"), At($"j_asi_b_{side}"), 0.075f));
            Pieces.Add(($"j_asi_b_{side}", At($"j_asi_b_{side}"), At($"j_asi_d_{side}"), 0.05f));
        }
    }

    /// <summary> Where the head's ball is, in model space. </summary>
    public Vector3 HeadModel => Pieces[5].From;

    /// <summary> The mouth on the head's ball, in model space: the front of the lower lip, the bottom of the chin, a lower corner (0 left, at +x). </summary>
    public Vector3 LipModel => OnHead(new Vector3(0f, -0.45f, 0.89f));

    public Vector3 ChinModel => OnHead(new Vector3(0f, -0.78f, 0.62f));

    public Vector3 CornerModel(int side) => OnHead(new Vector3(side == 0 ? 0.3f : -0.3f, -0.4f, 0.86f));

    private Vector3 OnHead(Vector3 way) => HeadModel + Vector3.Transform(Vector3.Normalize(way), HeadTurn) * (Pieces[5].Round + Fuller + 0.001f);

    /// <summary> The face's front, in model space. </summary>
    public Vector3 FaceModel => Vector3.Transform(Vector3.UnitZ, HeadTurn);

    private WholeSkin MakeSkin(float gap, float phase)
    {
        var points = new List<(string Bone, Vector3 At, Vector3 Out)>();
        foreach (var piece in Pieces)
        {
            foreach (var (at, way) in Surface(piece.From, piece.To, piece.Round + Fuller, gap, phase))
            {
                var inside = false;
                foreach (var other in Pieces)
                    inside |= other != piece && other.Round + Fuller - Vector3.Distance(at, Closest(at, other.From, other.To)) > 0.0005f;
                if (!inside)
                    points.Add((piece.Bone, at, way));
            }
        }

        foreach (var sheet in Sheets)
        {
            var side = Vector3.Cross(sheet.Up, sheet.Out);
            var (across, along) = (Math.Max(1, (int)MathF.Round(sheet.Wide / gap)), Math.Max(1, (int)MathF.Round(sheet.High / gap)));
            for (var i = 0; i <= across; i++)
            for (var j = 0; j <= along; j++)
            {
                var at = sheet.At + side * (sheet.Wide * (i / (float)across - 0.5f)) + sheet.Up * (sheet.High * (j / (float)along - 0.5f));
                points.Add((sheet.Bone, at, sheet.Out));
                points.Add((sheet.Bone, at - sheet.Out * sheet.Thick, -sheet.Out));
            }
        }

        var skin = points.Count;
        if (Hair)
        {
            // Over the top of the head and down its back, standing off the scalp.
            foreach (var (at, way) in Surface(HeadModel, HeadModel, Pieces[5].Round + Fuller + HairOff, gap, phase))
            {
                if (way.Y > 0.25f || (way.Z < -0.2f && way.Y > -0.5f))
                    points.Add(("j_kao", at, way));
            }
        }

        NoCum = new byte[points.Count];
        for (var v = skin; v < points.Count; v++)
            NoCum[v] = HairMark;
        for (var v = 0; v < skin; v++)
            NoCum[v] |= points[v].Bone.StartsWith("j_f_bero", StringComparison.Ordinal) ? TongueMark : (byte)0;

        var bones = new List<string>();
        foreach (var p in points)
        {
            if (!bones.Contains(p.Bone))
                bones.Add(p.Bone);
        }

        var rests = new List<Xform>();
        foreach (var bone in bones)
            rests.Add(Editor!.TryGet(Editor.Find(bone), out var x) ? x : new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One));

        var n = points.Count;
        var (boneOf, weight, local, localNormal) = (new ushort[n * WholeSkin.Influences], new float[n * WholeSkin.Influences], new Vector3[n * WholeSkin.Influences], new Vector3[n * WholeSkin.Influences]);
        var rest = new Vector3[n];
        for (var v = 0; v < n; v++)
        {
            var b = bones.IndexOf(points[v].Bone);
            var bone = rests[b];
            var back = Quaternion.Conjugate(bone.Rot);
            var slot = v * WholeSkin.Influences;
            (boneOf[slot], weight[slot]) = ((ushort)b, 1f);
            local[slot] = Vector3.Transform(points[v].At - bone.Pos, back) / bone.Scale;
            localNormal[slot] = Vector3.Transform(points[v].Out, back) * bone.Scale;
            rest[v] = points[v].At;
        }

        return new WholeSkin
        {
            Bones = bones.ToArray(), RestAt = rest, BoneOf = boneOf, Weight = weight, Local = local, LocalNormal = localNormal, Around = WholeSkin.AroundOf(rest, gap), Gap = gap,
        };
    }

    /// <summary> Points all over a capsule (or ball) about <paramref name="gap"/> apart, each with the way it faces; <paramref name="phase"/> turns the rings. </summary>
    private static IEnumerable<(Vector3 At, Vector3 Out)> Surface(Vector3 from, Vector3 to, float r, float gap, float phase)
    {
        var axis = to - from;
        var length = axis.Length();
        if (length > 1e-4f)
        {
            var dir = axis / length;
            var one = Vector3.Normalize(MathF.Abs(dir.Y) < 0.9f ? Vector3.Cross(dir, Vector3.UnitY) : Vector3.Cross(dir, Vector3.UnitX));
            var two = Vector3.Cross(dir, one);
            var rings = Math.Max(1, (int)MathF.Ceiling(length / gap));
            var around = Math.Max(6, (int)MathF.Ceiling(MathF.Tau * r / gap));
            for (var i = 0; i <= rings; i++)
            {
                for (var k = 0; k < around; k++)
                {
                    var (sin, cos) = MathF.SinCos(MathF.Tau * (k + 0.5f * (i & 1) + phase) / around);
                    var way = one * cos + two * sin;
                    yield return (from + axis * (i / (float)rings) + way * r, way);
                }
            }
        }

        var count = Math.Max(24, (int)(4f * MathF.PI * r * r / (gap * gap)));
        var golden = MathF.PI * (3f - MathF.Sqrt(5f));
        for (var i = 0; i < count; i++)
        {
            var y = 1f - 2f * (i + 0.5f) / count;
            var ring = MathF.Sqrt(MathF.Max(0f, 1f - y * y));
            var (sin, cos) = MathF.SinCos(golden * i + phase);
            var way = new Vector3(ring * cos, y, ring * sin);
            if (length <= 1e-4f)
            {
                yield return (from + way * r, way);
                continue;
            }

            yield return Vector3.Dot(way, axis / length) < 0f ? (from + way * r, way) : (to + way * r, way);
        }
    }

    private static Vector3 Closest(Vector3 point, Vector3 a, Vector3 b)
    {
        var line = b - a;
        var length = line.LengthSquared();
        return length < 1e-10f ? a : a + line * Math.Clamp(Vector3.Dot(point - a, line) / length, 0f, 1f);
    }

    /// <summary> How far a place in the world is outside the body's skin as read last (below zero: inside), with the body as it stands now (its bones at rest). </summary>
    public float Outside(Vector3 world)
    {
        if (Character == null)
            return float.PositiveInfinity;

        var model = ToModel(world);
        var best = float.PositiveInfinity;
        foreach (var piece in Pieces)
            best = MathF.Min(best, Vector3.Distance(model, Closest(model, piece.From, piece.To)) - piece.Round - Fuller);
        foreach (var sheet in Sheets)
        {
            var d = model - (sheet.At - sheet.Out * (sheet.Thick * 0.5f));
            var side = Vector3.Cross(sheet.Up, sheet.Out);
            var q = new Vector3(MathF.Abs(Vector3.Dot(d, side)) - sheet.Wide * 0.5f, MathF.Abs(Vector3.Dot(d, sheet.Up)) - sheet.High * 0.5f,
                MathF.Abs(Vector3.Dot(d, sheet.Out)) - sheet.Thick * 0.5f);
            best = MathF.Min(best, Vector3.Max(q, Vector3.Zero).Length() + MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0f));
        }

        return best * Scale;
    }

    public unsafe Vector3 ToWorld(Vector3 model) => Character!.World(model);

    public unsafe Vector3 ToModel(Vector3 world)
    {
        var t = Character!.Skel->Transform;
        return Vector3.Transform(world - (Vector3)t.Position, Quaternion.Conjugate(t.Rotation)) / t.Scale.Y;
    }

    public unsafe float Scale => Character == null ? 1f : Character.Skel->Transform.Scale.Y;

    public unsafe Vector3 DirectionToWorld(Vector3 model) => Vector3.Transform(model, Character!.Skel->Transform.Rotation);
}

/// <summary> The cum's world without the game: made-up bodies on a flat floor.
/// "Still" means the bodies never move, so each skin is posed only once. </summary>
internal sealed class CumTestWorld : ICumWorld, IDisposable
{
    public readonly List<CumTestBody> All = new();
    public bool Still = true;
    public float Floor = 0f;

    /// <summary> Instead of the flat <see cref="Floor"/>: the first surface under a place (a table over a floor). </summary>
    public Func<Vector3, float>? Ray;
    public readonly CumFloor FloorCache;
    private int frame;

    public CumTestWorld() => FloorCache = new CumFloor(at => Ray?.Invoke(at) ?? Floor);

    public CumTestBody Add(CumTestBody body)
    {
        All.Add(body);
        return body;
    }

    public void Dispose()
    {
        foreach (var body in All)
            body.Dispose();
    }

    /// <summary> A new frame: moving bodies are taken as they stand now. </summary>
    public unsafe void Frame()
    {
        frame++;
        if (Still)
            return;

        foreach (var body in All)
        {
            if (body.Character == null)
                continue;

            body.Editor!.End();
            body.Character.ResetPose();
            body.Editor.Begin(body.Character.Skel);
        }
    }

    public int Bodies => All.Count;

    public CumBody BodyAt(int body)
    {
        var b = All[body];
        return b.Character == null
            ? new CumBody(b.Key, b.Tip, 0.05f, 1f)
            : new CumBody(b.Key, b.ToWorld(Vector3.Zero), 1.3f * b.Scale, b.Scale);
    }

    public bool Takes(int body, ulong shooter) => All[body].Takes && All[body].Skin != null && UpTo(body, shooter) > PairCum.Nowhere;

    /// <summary> How far one's cum may go on another, by the two keys (whose body, whose cum); anywhere for two not in here. </summary>
    public readonly Dictionary<(ulong Body, ulong Shooter), PairCum> Rules = new();

    public PairCum UpTo(int body, ulong shooter) => Rules.TryGetValue((All[body].Key, shooter), out var upTo) ? upTo : PairCum.Anywhere;

    public bool OnFace(int body, int point) => All[body].Skin is { } skin && point >= 0 && point < skin.Count && skin.MainBone(point) is >= 0 and var bone && TouchSkin.OfHead(skin.Bones[bone]);

    public bool BeginSkin(int body)
    {
        var b = All[body];
        if (b.Skin == null || b.Editor == null)
            return false;

        var now = Still ? 0 : frame;
        if (b.Begun == now || (Still && b.Begun >= 0))
            return true;

        if (!b.Skin.Begin(b.Editor))
            return false;
        b.Begun = now;
        b.Posed = -1;
        return true;
    }

    public bool PoseSkin(int body)
    {
        var b = All[body];
        if (!BeginSkin(body))
            return false;

        var now = Still ? 0 : frame;
        if (b.Posed != now)
        {
            b.Skin!.PoseAll();
            b.Posed = now;
        }

        return true;
    }

    public int Hit(int body, Vector3 from, Vector3 to, float radius, ulong shooter, out float along)
    {
        along = 0f;
        var b = All[body];
        return b.Skin?.Hit(from, to, radius, out along, b.NoCum, Marks(b, shooter)) ?? -1;
    }

    private static byte Marks(CumTestBody body, ulong shooter) => body.Key == shooter ? (byte)(CumTestBody.HairMark | CumTestBody.PenisMark) : CumTestBody.HairMark;

    public bool PointAt(int body, int point, out Vector3 at, out Vector3 normal)
    {
        (at, normal) = (default, Vector3.UnitY);
        return All[body].Skin?.PointAt(point, out at, out normal) ?? false;
    }

    public int Nearest(int body, Vector3 at, float within, Vector3 facing) => All[body].Skin?.Nearest(at, within, facing) ?? -1;

    public int NearestFor(int body, Vector3 at, float within, Vector3 facing, ulong shooter)
        => All[body] is { Skin: { } skin } b && skin.Nearest(at, within, facing, b.NoCum, Marks(b, shooter)) is >= 0 and var point && !Excluded(body, point, shooter) ? point : -1;

    public int Toward(int body, int point, Vector3 target) => All[body].Skin?.Toward(point, target) ?? point;

    public float Under(int body, Vector3 at, Vector3 facing, float deepest, int own, ulong shooter)
        => All[body] is { Skin: { } skin } b ? skin.Under(at, facing, deepest, own, b.NoCum, (byte)(Marks(b, shooter) | CumTestBody.TongueMark)) : 0f;

    public int Beside(int body, int point)
        => All[body].Skin is { } skin && point >= 0 && point < skin.Count && skin.Around.Length == skin.Count * WholeSkin.AroundEach ? skin.Around[point * WholeSkin.AroundEach] : -1;

    public bool Excluded(int body, int point, ulong shooter)
        => (All[body].NoCum is { } no && point >= 0 && point < no.Length && (no[point] & Marks(All[body], shooter)) != 0) || (UpTo(body, shooter) < PairCum.Anywhere && OnFace(body, point));

    public int SkinVersion(int body) => All[body].Version;

    public bool RestOf(int body, int point, out Vector3 rest, out int bone)
    {
        (rest, bone) = (default, 0);
        if (All[body].Skin is not { } skin || point < 0 || point >= skin.Count)
            return false;

        (rest, bone) = (skin.RestAt[point], skin.BoneKeyOf(point));
        return true;
    }

    public int NearestAtRest(int body, Vector3 rest, int bone, float within) => All[body].Skin?.NearestAtRest(rest, within, bone) ?? -1;

    public float FloorUnder(Vector3 at) => FloorCache.Under(at);

    public bool TipOf(int body, out Vector3 at, out Vector3 way)
    {
        var b = All[body];
        (at, way) = (b.Tip, b.TipWay);
        return b.HasTip;
    }

    public bool OpeningOf(int body, int socket, out CumOpening opening)
    {
        opening = default;
        var b = All[body];
        if (socket == CumSim.Mouth && b.HasMouth && b.Character != null)
        {
            var lip = b.ToWorld(b.LipModel);
            var (left, right) = (b.ToWorld(b.CornerModel(0)), b.ToWorld(b.CornerModel(1)));
            opening = new CumOpening(lip, Vector3.Normalize(b.DirectionToWorld(b.FaceModel)), b.ToWorld(b.ChinModel), b.MouthDepth, left.Y < right.Y ? left : right,
                b.MouthDepth > 0f ? b.InBy : 0);
            return true;
        }

        if (socket == 1 && b.HasAnus && b.Character != null)
        {
            var back = b.ToWorld(b.Anus);
            var away = Vector3.Normalize(b.DirectionToWorld(b.AnusOut));
            var under = back - Vector3.UnitY * 0.008f * b.Scale + away * 0.002f;
            opening = new CumOpening(back, away, under, b.AnusDepth, under, b.AnusDepth > 0f ? b.InBy : 0);
            return true;
        }

        if (!b.HasOpening || socket != 0 || b.Character == null)
            return false;

        var at = b.ToWorld(b.Opening);
        var way = Vector3.Normalize(b.DirectionToWorld(b.OpeningOut));
        var low = at - Vector3.UnitY * 0.008f * b.Scale + way * 0.002f;
        opening = new CumOpening(at, way, low, b.Depth, low, b.Depth > 0f ? b.InBy : 0);
        return true;
    }

    public bool EyeAt(int body, int side, out Vector3 at)
    {
        at = default;
        var b = All[body];
        if (b.Character == null)
            return false;

        at = b.ToWorld(EyeModel(b, side));
        return true;
    }

    /// <summary> An eye on the front of the head's ball, in model space (0 left, at +x). </summary>
    public static Vector3 EyeModel(CumTestBody body, int side) => body.HeadModel + Vector3.Transform(new Vector3(side == 0 ? 0.032f : -0.032f, 0.01f, 0.089f), body.HeadTurn);
}
