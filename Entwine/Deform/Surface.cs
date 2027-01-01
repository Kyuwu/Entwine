using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What was measured for one place on one body, from the models that body shows: where the skin (or what is worn over it) really is, instead of the guess every body gets. </summary>
internal readonly record struct PlaceMeasure(float Depth, Vector3 Aside, float Round, float Rise, string SwellBone, float SwellDepth, int Vertices, int Source, SkinProfile? Profile = null);

/// <summary> The edge of an opening as the body's models have it: the skin along its two sides that their bones carry most and that lies nearest the middle. </summary>
internal sealed class RimSkin
{
    /// <summary> How many vertices a loop has at the most. </summary>
    public const int Most = 48;

    /// <summary> How many bones carry one vertex at the most. </summary>
    public const int Influences = 8;

    /// <summary> Every bone that carries any of the loop. </summary>
    public string[] Bones = [];

    /// <summary> The loop at rest, in the body's own space. </summary>
    public Vector3[] At = [];

    /// <summary> The loop's order: the vertices of the first side, one for the end they lead to (where <see cref="EndAfterFirst"/>). </summary>
    public int FirstSide, SecondSide;
    public bool EndAfterFirst, EndAfterSecond;

    /// <summary> Where in the loop the second side begins. </summary>
    public int SecondStart => FirstSide + (EndAfterFirst ? 1 : 0);

    /// <summary> Along the middle half of the opening, on average: how far its edge is from its middle at rest. </summary>
    public float HalfApart, Carry;

    /// <summary> Where the hole is along the opening, as a share of the way from the first edge point to the last.
    /// 0 when the skin does not show it. </summary>
    public float HoleShare;

    /// <summary> Where the opening leads on inside, the same way: the canal itself, between the edge's middle and the hole. What fills it shows there. </summary>
    public float CanalShare;

    /// <summary> The canal of the opening with its edge at <paramref name="placed"/>: where cum shows and leaves. </summary>
    public Vector3 CanalAt(ReadOnlySpan<Vector3> placed, Vector3 between)
        => CanalShare != 0f && FirstSide > 1 && placed.Length >= FirstSide ? between + (placed[FirstSide - 1] - placed[0]) * CanalShare : between;

    /// <summary> The hole of the opening with its edge at <paramref name="placed"/>: the point between its two sides, moved along it to where the hole's own skin is. </summary>
    public Vector3 HoleAt(ReadOnlySpan<Vector3> placed, Vector3 between)
        => HoleShare != 0f && FirstSide > 1 && placed.Length >= FirstSide ? between + (placed[FirstSide - 1] - placed[0]) * HoleShare : between;

    /// <summary> For every vertex, <see cref="Influences"/> entries: which of <see cref="Bones"/> (or <see cref="MdlGeometry.NoBone"/>). </summary>
    public ushort[] BoneOf = [];
    public float[] Weight = [];
    public Vector3[] Local = [];

    public int Count => At.Length;

    /// <summary> Where the loop is with its bones at <paramref name="now"/> (one for each of <see cref="Bones"/>, in the body's own space), as the game moves skin with its bones. </summary>
    public void Place(ReadOnlySpan<Xform> now, Span<Vector3> into)
    {
        for (var v = 0; v < At.Length && v < into.Length; v++)
        {
            var sum = Vector3.Zero;
            var total = 0f;
            for (var k = 0; k < Influences; k++)
            {
                var slot = v * Influences + k;
                int bone = BoneOf[slot];
                if (bone >= now.Length || Weight[slot] <= 0f)
                    continue;

                ref readonly var b = ref now[bone];
                sum += (b.Pos + Vector3.Transform(Local[slot] * b.Scale, b.Rot)) * Weight[slot];
                total += Weight[slot];
            }

            into[v] = total > 1e-6f ? sum / total : At[v];
        }
    }
}

/// <summary> Skin points as the models have them, with the bones that carry each point: where that skin is with its bones moved. </summary>
internal class SkinSample
{
    /// <summary> How many bones carry one point at the most. </summary>
    public const int Influences = 8;

    /// <summary> Every bone that carries any of it. </summary>
    public string[] Bones = [];

    /// <summary> The points at rest, in the body's own space. </summary>
    public Vector3[] At = [];

    /// <summary> For every point, <see cref="Influences"/> entries: which of <see cref="Bones"/> (or <see cref="MdlGeometry.NoBone"/>), how much of the point it carries, and where the point is in that bone's own space. </summary>
    public ushort[] BoneOf = [];
    public float[] Weight = [];
    public Vector3[] Local = [];

    public int Count => At.Length;

    /// <summary> Takes one in every <paramref name="every"/> points of the skin given. Says for each point given which one of the sample it became: -1 for one passed over, or carried mostly by bones the skeleton lacks. </summary>
    protected int[] Take(List<SurfaceCloud.EdgeVertex> skin, BindPose bind, int every = 1)
    {
        var bones = new List<string>();
        var rests = new List<Xform>();
        var at = new List<Vector3>();
        var (boneOf, weight, local) = (new List<ushort>(), new List<float>(), new List<Vector3>());
        var kept = new int[skin.Count];
        Span<int> order = stackalloc int[16];
        for (var v = 0; v < skin.Count; v++)
        {
            kept[v] = -1;
            if (every > 1 && v % every != 0)
                continue;

            var vertex = skin[v];
            var carried = Math.Min(vertex.Bones.Length, order.Length);
            for (var k = 0; k < carried; k++)
                order[k] = k;
            for (var k = 1; k < carried; k++)
            {
                for (var j = k; j > 0 && vertex.Shares[order[j]] > vertex.Shares[order[j - 1]]; j--)
                    (order[j], order[j - 1]) = (order[j - 1], order[j]);
            }

            var from = boneOf.Count;
            var total = 0f;
            for (var k = 0; k < carried && boneOf.Count - from < Influences; k++)
            {
                var name = vertex.Bones[order[k]];
                var share = vertex.Shares[order[k]];
                if (!(share > 0f))
                    continue;

                var known = bones.IndexOf(name);
                if (known < 0)
                {
                    if (!bind.TryGetRest(name, out var rest))
                        continue;

                    known = bones.Count;
                    bones.Add(name);
                    rests.Add(rest);
                }

                var bone = rests[known];
                boneOf.Add((ushort)known);
                weight.Add(share);
                local.Add(Vector3.Transform(vertex.At - bone.Pos, Quaternion.Conjugate(bone.Rot)) / bone.Scale);
                total += share;
            }

            if (total < 0.5f)
            {
                boneOf.RemoveRange(from, boneOf.Count - from);
                weight.RemoveRange(from, weight.Count - from);
                local.RemoveRange(from, local.Count - from);
                continue;
            }

            for (var k = from; k < weight.Count; k++)
                weight[k] /= total;
            while (boneOf.Count - from < Influences)
            {
                boneOf.Add(MdlGeometry.NoBone);
                weight.Add(0f);
                local.Add(Vector3.Zero);
            }

            kept[v] = at.Count;
            at.Add(vertex.At);
        }

        (Bones, At, BoneOf, Weight, Local) = (bones.ToArray(), at.ToArray(), boneOf.ToArray(), weight.ToArray(), local.ToArray());
        return kept;
    }

    /// <summary> Where the points are with the bones at <paramref name="now"/> (one for each of <see cref="Bones"/>, in the body's own space), as the game moves skin with its bones. </summary>
    public void Place(ReadOnlySpan<Xform> now, Span<Vector3> into)
    {
        for (var v = 0; v < At.Length && v < into.Length; v++)
        {
            var sum = Vector3.Zero;
            var total = 0f;
            for (var k = 0; k < Influences; k++)
            {
                var slot = v * Influences + k;
                int bone = BoneOf[slot];
                if (bone >= now.Length || Weight[slot] <= 0f)
                    continue;

                ref readonly var b = ref now[bone];
                sum += (b.Pos + Vector3.Transform(Local[slot] * b.Scale, b.Rot)) * Weight[slot];
                total += Weight[slot];
            }

            into[v] = total > 1e-6f ? sum / total : At[v];
        }
    }
}

/// <summary> A penis's skin as its models have it: its points, the triangles between them, and how far along its chain each lies. </summary>
internal sealed class ShaftSample : SkinSample
{
    /// <summary> How many points and triangles are kept at the most (a finer model is not followed). </summary>
    public const int MostPoints = 6000, MostTriangles = 12000;

    /// <summary> The skin between the points: three of them for each triangle. </summary>
    public int[] Triangles = [];

    /// <summary> The bones of the chain the skin lies along, and how far along it each is from the first at rest, in metres on the body at its usual size. </summary>
    public string[] Chain = [];
    public float[] ChainAlong = [];

    /// <summary> For every point: how far along the chain it lies at rest, as <see cref="ChainAlong"/>; below 0 before the first bone and on past the last. </summary>
    public float[] Along = [];

    /// <summary> How far along the chain at rest a bone of it is; false for a bone that is not of the chain. </summary>
    public bool TryAlong(string bone, out float along)
    {
        var at = Array.IndexOf(Chain, bone);
        along = at >= 0 ? ChainAlong[at] : 0f;
        return at >= 0;
    }

    /// <summary> The sample of the skin a cloud kept for a penis; null where there is too little or too much of it, or the skeleton lacks its bones. </summary>
    public static ShaftSample? From(List<SurfaceCloud.EdgeVertex> skin, List<int> triangles, BindPose bind)
    {
        if (skin.Count < SurfaceMeasure.ShaftLeast || skin.Count > MostPoints || triangles.Count < 3 || triangles.Count > 3 * MostTriangles)
            return null;

        var chain = new List<(string Name, Vector3 At, float Along)>();
        foreach (var name in SurfaceRules.ShaftChain)
        {
            if (bind.TryGet(name, out var joint))
                chain.Add((name, joint, chain.Count == 0 ? 0f : chain[^1].Along + Vector3.Distance(chain[^1].At, joint)));
        }

        if (chain.Count < 2)
            return null;

        float AlongOf(Vector3 p)
        {
            var (best, along) = (float.MaxValue, 0f);
            for (var i = 0; i + 1 < chain.Count; i++)
            {
                var ab = chain[i + 1].At - chain[i].At;
                var length = ab.Length();
                if (length < 1e-6f)
                    continue;

                var t = Vector3.Dot(p - chain[i].At, ab) / (length * length);
                var on = Math.Clamp(t, i == 0 ? float.MinValue : 0f, i + 2 == chain.Count ? float.MaxValue : 1f);
                var d = Vector3.DistanceSquared(p, chain[i].At + ab * on);
                if (d < best)
                    (best, along) = (d, chain[i].Along + on * length);
            }

            return along;
        }

        var sample = new ShaftSample();
        var kept = sample.Take(skin, bind);
        var alongs = new float[sample.Count];
        for (var v = 0; v < kept.Length; v++)
        {
            if (kept[v] >= 0)
                alongs[kept[v]] = AlongOf(skin[v].At);
        }

        var between = new List<int>(triangles.Count);
        for (var k = 0; k + 2 < triangles.Count; k += 3)
        {
            var (a, b, c) = (kept[triangles[k]], kept[triangles[k + 1]], kept[triangles[k + 2]]);
            if (a >= 0 && b >= 0 && c >= 0 && a != b && b != c && a != c)
                between.AddRange([a, b, c]);
        }

        if (sample.Count < SurfaceMeasure.ShaftLeast || between.Count < 3)
            return null;

        (sample.Triangles, sample.Chain, sample.ChainAlong, sample.Along) = (between.ToArray(), chain.ConvertAll(c => c.Name).ToArray(), chain.ConvertAll(c => c.Along).ToArray(), alongs);
        return sample;
    }
}

/// <summary> The skin of a neck as its models have it: how near it is to a place inside it. </summary>
internal sealed class NeckSample : SkinSample
{
    /// <summary> The bone whose skin it is, and how much of a point that bone has to carry for the point to be of it. </summary>
    public const string Bone = "j_kubi";
    public const float Share = 0.25f;

    /// <summary> How many points are kept at the most; with fewer than the second there is no sample. </summary>
    public const int Most = 600, Least = 24;

    /// <summary> The sample of the skin a cloud kept for the neck; null where there is too little of it. </summary>
    public static NeckSample? From(List<SurfaceCloud.EdgeVertex> skin, BindPose bind)
    {
        if (skin.Count < Least)
            return null;

        var sample = new NeckSample();
        sample.Take(skin, bind, (skin.Count + Most - 1) / Most);
        return sample.Count < Least ? null : sample;
    }

    /// <summary> How near the nearest of the points, as they were placed, is to a place. </summary>
    public static float Near(ReadOnlySpan<Vector3> placed, Vector3 at)
    {
        var least = float.MaxValue;
        foreach (var point in placed)
            least = MathF.Min(least, Vector3.DistanceSquared(point, at));
        return MathF.Sqrt(least);
    }
}

/// <summary> The measured places of one body, by the place they are for. </summary>
internal sealed class BodySurface
{
    private readonly Dictionary<string, PlaceMeasure> places = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RimSkin> rims = new(StringComparer.Ordinal);

    /// <summary> The edge of an opening, by the ready-made socket it is for (see <see cref="SurfaceRules.Openings"/>). </summary>
    public void SetRim(string template, RimSkin rim) => rims[template] = rim;

    /// <summary> The measured edge of a ready-made socket's opening; false where it was not measured. </summary>
    public bool TryRim(string template, out RimSkin rim) => rims.TryGetValue(template, out rim!);

    public int RimCount => rims.Count;

    public int Count => places.Count;

    /// <summary> Counts up whenever a place's measure is set: whoever remembers an answer of <see cref="TryGet"/> asks again when this has moved on. </summary>
    public int Version { get; private set; }

    public void Set(SpotSetup spot, in PlaceMeasure measure)
    {
        places[KeyOf(spot)] = measure;
        Version++;
    }

    public bool TryGet(string key, out PlaceMeasure measure) => places.TryGetValue(key, out measure);

    private readonly Dictionary<string, float> carries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> typicals = new(StringComparer.Ordinal);

    private readonly Dictionary<string, float> shaft = new(StringComparer.Ordinal);

    /// <summary> How thick a penis's skin is round one bone of its chain, as a radius in metres on the body at its usual size. </summary>
    public void SetShaft(string bone, float radius) => shaft[bone] = radius;

    /// <summary> How thick the skin was measured round a bone of a penis's chain (see <see cref="SetShaft"/>); false where it was not. </summary>
    public bool TryShaft(string bone, out float radius) => shaft.TryGetValue(bone, out radius);

    /// <summary> How many bones of a penis's chain have a measured thickness. </summary>
    public int ShaftCount => shaft.Count;

    /// <summary> How many shown vertices the penis chain's bones carry on the body's models, as SurfaceMeasure.Shaft counted them; -1 where it was not counted. </summary>
    public int ShaftSkin { get; set; } = -1;

    /// <summary> True where every model of the body was read and none shows a penis on the penis chain, nor one on other bones standing out in front where an erect one does (SurfaceMeasure.ShaftFront). </summary>
    public bool ShaftHidden { get; set; }

    /// <summary> How far a penis's skin goes on past the last bone of its chain, and how thick it is over the outer third of that, as a radius; in metres on the body at its usual size, 0 where not measured. </summary>
    public float ShaftTip { get; set; }

    public float ShaftTipRound { get; set; }

    /// <summary> A penis's skin with the bones that carry it, to see where it is with its bones moved; null where none was kept. </summary>
    public ShaftSample? ShaftSample { get; set; }

    /// <summary> The skin of its neck, kept to tell how much room there is in it; null where too little of it was seen. </summary>
    public NeckSample? NeckSample { get; set; }

    /// <summary> The whole body's skin as points (see Deform.WholeSkin); null where it was not asked for or could not be read. </summary>
    public WholeSkin? WholeSkin { get; set; }

    /// <summary> The shape of the skin past the last bone, in equal pieces from that bone to its end: how far it stands over and under the line the chain goes on in, and half as wide as it is from side to side; in metres on the body at its usual size, empty where not measured. </summary>
    public (float Over, float Under, float Half)[] ShaftTipShape { get; set; } = [];

    /// <summary> The shape of the skin along the chain, in <see cref="ShaftPieces"/> equal pieces from each bone of <see cref="ShaftShapeBones"/> to the next: over and under the line between the two and half as wide from side to side, as <see cref="ShaftTipShape"/> has it; empty where not measured. </summary>
    public (float Over, float Under, float Half)[] ShaftShape { get; set; } = [];

    /// <summary> The chain bones <see cref="ShaftShape"/> runs along, first to last. </summary>
    public string[] ShaftShapeBones { get; set; } = [];

    /// <summary> In how many pieces the skin between two chain bones is measured. </summary>
    public const int ShaftPieces = 4;

    /// <summary> <see cref="ShaftShape"/> this share of the way from a bone to the next one named; false where not measured there. </summary>
    public bool TryShaftShape(string bone, string next, float share, out float over, out float under, out float half)
    {
        (over, under, half) = (0f, 0f, 0f);
        var at = Array.IndexOf(ShaftShapeBones, bone);
        if (at < 0 || at + 1 >= ShaftShapeBones.Length || ShaftShapeBones[at + 1] != next || ShaftShape.Length != (ShaftShapeBones.Length - 1) * ShaftPieces)
            return false;

        var place = Math.Clamp((at + Math.Clamp(share, 0f, 1f)) * ShaftPieces - 0.5f, 0f, ShaftShape.Length - 1);
        var (before, after) = ((int)place, Math.Min((int)place + 1, ShaftShape.Length - 1));
        var (a, b, part) = (ShaftShape[before], ShaftShape[after], place - (int)place);
        (over, under, half) = (a.Over + (b.Over - a.Over) * part, a.Under + (b.Under - a.Under) * part, a.Half + (b.Half - a.Half) * part);
        return true;
    }

    /// <summary> <see cref="ShaftTipShape"/> so far along the tip (0 at the last bone, 1 at its end), going over from the last bone's own shape; false where not measured. </summary>
    public bool TryShaftTipShape(float share, float over, float under, float half, out float overThere, out float underThere, out float halfThere)
    {
        (overThere, underThere, halfThere) = (over, under, half);
        var pieces = ShaftTipShape;
        if (pieces.Length == 0 || !(share > 0f))
            return pieces.Length > 0;

        var at = Math.Clamp(share, 0f, 1f) * pieces.Length - 0.5f;
        var (before, after) = ((int)MathF.Floor(at), Math.Min((int)MathF.Floor(at) + 1, pieces.Length - 1));
        var part = at - MathF.Floor(at);
        var (a, b) = (before < 0 ? (over, under, half) : pieces[before], pieces[after]);
        (overThere, underThere, halfThere) = (a.Item1 + (b.Over - a.Item1) * part, a.Item2 + (b.Under - a.Item2) * part, a.Item3 + (b.Half - a.Item3) * part);
        return true;
    }

    private readonly Dictionary<string, float> across = new(StringComparer.Ordinal);

    /// <summary> How wide a penis's skin is from side to side round one bone of its chain, as half that width, in metres on the body at its usual size. </summary>
    public void SetShaftAcross(string bone, float half) => across[bone] = half;

    /// <summary> How wide the skin was measured round a bone of a penis's chain, as half the width (see <see cref="SetShaftAcross"/>); false where it was not. </summary>
    public bool TryShaftAcross(string bone, out float half) => across.TryGetValue(bone, out half);

    private readonly Dictionary<string, (float Over, float Under, Vector3 Way)> tall = new(StringComparer.Ordinal);

    /// <summary> How far a penis's skin lies from the line of its chain's bones on its upper and on its under side round one bone, in metres on the body at its usual size, and which way its upper side is, as the bone itself has it. </summary>
    public void SetShaftTall(string bone, float over, float under, Vector3 way) => tall[bone] = (over, under, way);

    /// <summary> What <see cref="SetShaftTall"/> has for a bone; false where it was not measured. </summary>
    public bool TryShaftTall(string bone, out float over, out float under, out Vector3 way)
    {
        var found = tall.TryGetValue(bone, out var had);
        (over, under, way) = (had.Over, had.Under, had.Way);
        return found;
    }

    /// <summary> How much of the skin a bone carries at the most, 0 to 1, for the bones in <see cref="SurfaceRules.Followed"/>. </summary>
    public void SetCarry(string bone, float most, float typical = 0f)
    {
        carries[bone] = most;
        if (typical > 0f)
            typicals[bone] = typical;
        else
            typicals.Remove(bone);
    }

    /// <summary> How much of the skin that moves with a bone follows it on average, 0 to 1. </summary>
    public bool TryTypical(string bone, out float typical) => typicals.TryGetValue(bone, out typical);

    /// <summary> How much of the skin that moves with a bone follows it at the most, 0 to 1: a bone moved one centimetre moves the skin it carries most by this much. </summary>
    public bool TryCarry(string bone, out float most) => carries.TryGetValue(bone, out most);

    /// <summary> What tells one place from another as far as measuring goes: which ready-made place it is, the bones it sits by, and where and which way from them. </summary>
    public static string KeyOf(SpotSetup spot)
        => FormattableString.Invariant($"{spot.Template}|{spot.Bone}|{spot.Toward}|{spot.Along:F3}|{spot.Out.X:F3},{spot.Out.Y:F3},{spot.Out.Z:F3}|{spot.Shift.X:F3},{spot.Shift.Y:F3},{spot.Shift.Z:F3}|{spot.Depth:F3}");
}

/// <summary> Which places are measured, by which bones' skin, and what counts as believable. </summary>
internal static class SurfaceRules
{
    /// <summary> How a place is measured. </summary>
    public enum Kind
    {
        /// <summary> Not measured: the guess stays. </summary>
        None,

        /// <summary> A round part: its middle goes to where it stands out furthest the way the place faces, and its radius is measured. </summary>
        Round,

        /// <summary> Anything else: how far out the surface is, straight out from the place's bone. </summary>
        Straight,
    }

    public readonly record struct Rule(Kind Kind, string[] Bones, float Grow, float Shrink, float Reach);

    private static readonly Rule None = new(Kind.None, [], 0f, 0f, 0f);

    private static readonly Rule Chest = new(Kind.Round, ["mune", "j_sebo_b", "j_sebo_c"], 0.22f, 0.045f, 0.13f);
    private static readonly Rule Butt = new(Kind.Round, ["j_kosi", "shiri", "j_asi_a"], 0.12f, 0.05f, 0.10f);

    private static readonly Rule Belly = new(Kind.Straight, ["j_sebo_a", "j_sebo_b", "j_kosi", "fukubu"], 0.12f, 0.03f, 0f);
    private static readonly Rule Hips = new(Kind.Straight, ["j_kosi", "j_asi_a", "shiri"], 0.08f, 0.03f, 0f);
    private static readonly Rule Thighs = new(Kind.Straight, ["j_asi_a", "j_asi_b", "daitai"], 0.08f, 0.03f, 0f);
    private static readonly Rule InnerThighs = new(Kind.Straight, ["j_asi_a", "j_asi_b", "daitai"], 0.06f, 0.03f, 0f);
    private static readonly Rule Waist = new(Kind.Straight, ["j_sebo_a", "j_sebo_b", "j_kosi", "fukubu"], 0.06f, 0.03f, 0f);

    private static readonly Rule Balls = new(Kind.Straight, ["kougan"], 0.06f, 0.03f, 0f);

    public static Rule For(string template) => template switch
    {
        PartTemplates.Chest => Chest,
        PartTemplates.Butt => Butt,
        PartTemplates.Belly => Belly,
        PartTemplates.Hips => Hips,
        PartTemplates.Thighs => Thighs,
        PartTemplates.InnerThighs => InnerThighs,
        PartTemplates.Waist => Waist,
        PartTemplates.Balls => Balls,
        _ => None,
    };

    /// <summary> The bones a body opens and bulges with by itself (see Entering.cs and Bulge.cs), whose share of the skin is measured. </summary>
    public static readonly string[] Followed =
        ["iv_inshin_l", "iv_inshin_r", "iv_omanko", "iv_koumon", "iv_koumon_l", "iv_koumon_r", "ya_fukubu_phys", "iv_fukubu_phys", "iv_fukubu_phys_l", "iv_fukubu_phys_r"];

    /// <summary> How many shown vertices a bone has to carry for its share to count: a stray weight or two says nothing. </summary>
    public const int FollowedFrom = 8;

    /// <summary> A ready-made socket whose opening has a bone on either side that moves its skin apart: the socket's own bone, and the two. </summary>
    public readonly record struct Opening(string Template, string Label, string Bone, string Left, string Right);

    public static readonly Opening[] Openings =
    [
        new(PartTemplates.Vagina, "vagina", "iv_omanko", "iv_inshin_l", "iv_inshin_r"),
        new(PartTemplates.Anus, "anus", "iv_koumon", "iv_koumon_l", "iv_koumon_r"),
    ];

    /// <summary> True for a socket whose opening's edge is measured (see <see cref="Openings"/>). </summary>
    public static bool HasEdge(string template)
    {
        foreach (var opening in Openings)
        {
            if (opening.Template == template)
                return true;
        }

        return false;
    }

    /// <summary> True for a bone on either side of an opening: the skin it carries is kept for the opening's edge. </summary>
    public static bool IsOpeningSide(string bone)
    {
        foreach (var opening in Openings)
        {
            if (opening.Left == bone || opening.Right == bone)
                return true;
        }

        return false;
    }

    /// <summary> True for the bone an opening itself sits on: the skin it carries is the hole. </summary>
    public static bool IsOpeningOwn(string bone)
    {
        foreach (var opening in Openings)
        {
            if (opening.Bone == bone)
                return true;
        }

        return false;
    }

    /// <summary> True when a bone's skin speaks for any measured place at all: whatever else a model shows is not kept. </summary>
    public static bool Counts(string bone)
        => Matches(bone, Chest.Bones) || Matches(bone, Butt.Bones) || Matches(bone, Belly.Bones) || Matches(bone, Thighs.Bones) || Matches(bone, Balls.Bones) || IsShaft(bone);

    /// <summary> The bones of a penis's chain, whose skin says how thick it is (see SurfaceMeasure.Shaft): IVCS's, first to last. </summary>
    public static readonly string[] ShaftChain = ["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];

    public static bool IsShaft(string bone) => Array.IndexOf(ShaftChain, bone) >= 0;

    /// <summary> How thick a penis is believed to be at the most and the least, as a radius in metres on a body of usual size: past that, taken for something else. </summary>
    public const float ShaftRoundLeast = 0.008f, ShaftRoundMost = 0.07f;

    /// <summary> True for a bone whose scale makes a chest larger or smaller: the game's own slider and body scaling plugins work on these. </summary>
    public static bool Swells(string bone) => bone.Contains("mune", StringComparison.Ordinal);

    public static bool Matches(string bone, string[] patterns)
    {
        foreach (var pattern in patterns)
        {
            if (bone.Contains(pattern, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary> The side a bone is on, from its name: 1 its body's left, -1 its right, 0 in the middle. </summary>
    public static int SideOf(string bone)
        => bone.EndsWith("_l", StringComparison.Ordinal) ? 1 : bone.EndsWith("_r", StringComparison.Ordinal) ? -1 : 0;

    /// <summary> The radius of the ball a round part is taken for where nothing was measured, in metres on a body of usual size. </summary>
    public static float RoundGuess(string template) => template switch
    {
        PartTemplates.Chest => 0.09f,
        PartTemplates.Butt => 0.11f,
        PartTemplates.Head => 0.09f,
        PartTemplates.Shoulders => 0.06f,
        PartTemplates.Cheeks => 0.07f,
        PartTemplates.Belly => 0.22f,
        _ => 0f,
    };

    /// <summary> How far such a ball is taken to stand out from the body it is part of where that was not measured, as a share of its radius. </summary>
    public static float RiseGuess(string template) => template switch
    {
        PartTemplates.Chest or PartTemplates.Butt => 0.6f,
        PartTemplates.Cheeks or PartTemplates.Belly => 0.3f,
        _ => 1f,
    };
}

/// <summary> The skin of one body as its models have it at rest: the vertices that are shown and that a measured place's bones carry. </summary>
internal sealed class SurfaceCloud
{
    public readonly List<Vector3> At = new();
    public readonly List<ushort> Bone = new();
    public readonly List<byte> Source = new();
    public readonly List<string> Bones = new();

    /// <summary> For each vertex, the bone that swells its part of the body and carries the most of it (see <see cref="SurfaceRules.Swells"/>). </summary>
    public readonly List<ushort> SwellBone = new();
    public readonly List<byte> SwellShare = new();
    private readonly Dictionary<string, ushort> boneIndex = new(StringComparer.Ordinal);

    /// <summary> How many vertices of the last model added were shown at all, and how many of those were kept. </summary>
    public int LastShown, LastKept;

    /// <summary> For each bone of <see cref="SurfaceRules.Followed"/> a shown vertex hangs on. </summary>
    public readonly Dictionary<string, (float Most, int Count, float Sum)> Carry = new(StringComparer.Ordinal);

    /// <summary> One shown vertex that a bone on either side of an opening carries some of: where it is, and every bone that carries it with its share (the shares add up to 1). </summary>
    public readonly record struct EdgeVertex(Vector3 At, string[] Bones, float[] Shares)
    {
        public float ShareOf(string bone)
        {
            var at = Array.IndexOf(Bones, bone);
            return at >= 0 ? Shares[at] : 0f;
        }
    }

    /// <summary> The skin by the openings (see <see cref="SurfaceRules.IsOpeningSide"/>), of every model added. </summary>
    public readonly List<EdgeVertex> Edge = new();

    /// <summary> The skin a penis chain's bones carry most, of every model added. </summary>
    public readonly List<EdgeVertex> Shaft = new();

    /// <summary> The triangles between the points of <see cref="Shaft"/>: three of them for each. </summary>
    public readonly List<int> ShaftTriangles = new();

    /// <summary> The skin the neck bone carries a good share of (see <see cref="NeckSample.Share"/>), of every model added. </summary>
    public readonly List<EdgeVertex> Neck = new();

    /// <summary> Adds what one model shows. </summary>
    public void Add(MdlGeometry model, uint enabledAttributes, IReadOnlyList<RaceDeform.Step>? reshape, BindPose? skeleton, int source)
    {
        LastShown = LastKept = 0;
        var counts = new bool[model.Bones.Length];
        var swells = new bool[model.Bones.Length];
        var index = new ushort[model.Bones.Length];
        var followed = new string?[model.Bones.Length];
        var anyFollowed = false;
        var side = new bool[model.Bones.Length];
        var anySide = false;
        var shaft = new bool[model.Bones.Length];
        var neckBone = -1;
        for (var b = 0; b < model.Bones.Length; b++)
        {
            if (model.Bones[b] == NeckSample.Bone)
                neckBone = b;
            shaft[b] = SurfaceRules.IsShaft(model.Bones[b]);
            side[b] = SurfaceRules.IsOpeningSide(model.Bones[b]) || SurfaceRules.IsOpeningOwn(model.Bones[b]);
            anySide |= side[b];
            if (Array.IndexOf(SurfaceRules.Followed, model.Bones[b]) >= 0)
            {
                followed[b] = model.Bones[b];
                anyFollowed = true;
            }

            counts[b] = SurfaceRules.Counts(model.Bones[b]);
            swells[b] = SurfaceRules.Swells(model.Bones[b]);
            if (!counts[b])
                continue;

            if (!boneIndex.TryGetValue(model.Bones[b], out index[b]))
            {
                index[b] = (ushort)Bones.Count;
                boneIndex[model.Bones[b]] = index[b];
                Bones.Add(model.Bones[b]);
            }
        }

        RaceDeform.Matrix[][]? matrices = null;
        if (reshape is { Count: > 0 })
        {
            matrices = new RaceDeform.Matrix[reshape.Count][];
            for (var s = 0; s < reshape.Count; s++)
            {
                matrices[s] = new RaceDeform.Matrix[model.Bones.Length];
                for (var b = 0; b < model.Bones.Length; b++)
                    matrices[s][b] = reshape[s].For(model.Bones[b], skeleton);
            }
        }

        foreach (var mesh in model.Meshes)
        {
            if (mesh.Influences == 0)
                continue;

            var used = new bool[mesh.Positions.Length];
            int[]? shaftAt = null;
            if (mesh.Parts.Length == 0)
            {
                foreach (var vertex in mesh.Indices)
                    used[vertex] = true;
            }
            else
            {
                foreach (var part in mesh.Parts)
                {
                    if ((part.AttributeMask & enabledAttributes) != part.AttributeMask)
                        continue;

                    for (var k = part.Start; k < part.Start + part.Count; k++)
                        used[mesh.Indices[k]] = true;
                }
            }

            for (var v = 0; v < used.Length; v++)
            {
                if (!used[v])
                    continue;

                LastShown++;
                var at = v * mesh.Influences;
                if (anyFollowed)
                {
                    for (var k = 0; k < mesh.Influences; k++)
                    {
                        int bone = mesh.BoneOf[at + k];
                        if (bone == MdlGeometry.NoBone || bone >= followed.Length || followed[bone] is not { } name || mesh.Weights[at + k] == 0)
                            continue;

                        Carry.TryGetValue(name, out var had);
                        Carry[name] = (MathF.Max(had.Most, mesh.Weights[at + k] / 255f), had.Count + 1, had.Sum + mesh.Weights[at + k] / 255f);
                    }
                }

                int best = MdlGeometry.NoBone, bestWeight = 0, total = 0;
                int swell = MdlGeometry.NoBone, swellWeight = 0, swellTotal = 0;
                for (var k = 0; k < mesh.Influences; k++)
                {
                    int weight = mesh.Weights[at + k];
                    int bone = mesh.BoneOf[at + k];
                    total += weight;
                    if (weight > bestWeight)
                        (best, bestWeight) = (bone, weight);

                    if (weight > 0 && bone != MdlGeometry.NoBone && swells[bone])
                    {
                        swellTotal += weight;
                        if (weight > swellWeight)
                            (swell, swellWeight) = (bone, weight);
                    }
                }

                var byOpening = false;
                for (var k = 0; anySide && k < mesh.Influences && !byOpening; k++)
                {
                    int bone = mesh.BoneOf[at + k];
                    byOpening = bone != MdlGeometry.NoBone && bone < side.Length && side[bone] && mesh.Weights[at + k] > 0;
                }

                var kept = best != MdlGeometry.NoBone && counts[best];
                if ((!kept && !byOpening) || total <= 0)
                    continue;

                var position = mesh.Positions[v];
                if (matrices != null)
                {
                    foreach (var step in matrices)
                    {
                        var moved = Vector3.Zero;
                        for (var k = 0; k < mesh.Influences; k++)
                        {
                            int weight = mesh.Weights[at + k];
                            if (weight > 0)
                                moved += step[mesh.BoneOf[at + k]].Apply(position) * (weight / (float)total);
                        }

                        position = moved;
                    }
                }

                if (!float.IsFinite(position.X + position.Y + position.Z))
                    continue;

                var onShaft = kept && shaft[best];
                var neckWeight = 0;
                for (var k = 0; kept && neckBone >= 0 && k < mesh.Influences; k++)
                {
                    if (mesh.BoneOf[at + k] == neckBone)
                        neckWeight += mesh.Weights[at + k];
                }

                var onNeck = neckWeight > 0 && neckWeight >= NeckSample.Share * total;
                if (byOpening || onShaft || onNeck)
                {
                    var carriers = new List<string>(mesh.Influences);
                    var shares = new List<float>(mesh.Influences);
                    for (var k = 0; k < mesh.Influences; k++)
                    {
                        int bone = mesh.BoneOf[at + k];
                        if (bone == MdlGeometry.NoBone || bone >= model.Bones.Length || mesh.Weights[at + k] == 0)
                            continue;

                        var known = carriers.IndexOf(model.Bones[bone]);
                        if (known >= 0)
                        {
                            shares[known] += mesh.Weights[at + k] / (float)total;
                        }
                        else
                        {
                            carriers.Add(model.Bones[bone]);
                            shares.Add(mesh.Weights[at + k] / (float)total);
                        }
                    }

                    var vertex = new EdgeVertex(position, carriers.ToArray(), shares.ToArray());
                    if (byOpening)
                        Edge.Add(vertex);
                    if (onNeck)
                        Neck.Add(vertex);
                    if (onShaft)
                    {
                        if (shaftAt == null)
                        {
                            shaftAt = new int[used.Length];
                            Array.Fill(shaftAt, -1);
                        }

                        shaftAt[v] = Shaft.Count;
                        Shaft.Add(vertex);
                    }
                }

                if (!kept)
                    continue;

                At.Add(position);
                Bone.Add(index[best]);
                Source.Add((byte)Math.Min(source, 255));
                SwellBone.Add(swell == MdlGeometry.NoBone ? MdlGeometry.NoBone : index[swell]);
                SwellShare.Add((byte)(total > 0 ? Math.Min(255, swellTotal * 255 / total) : 0));
                LastKept++;
            }

            if (shaftAt == null)
                continue;

            void Take(int first, int count)
            {
                for (var k = first; k + 2 < first + count && k + 2 < mesh.Indices.Length; k += 3)
                {
                    var (a, b, c) = (shaftAt[mesh.Indices[k]], shaftAt[mesh.Indices[k + 1]], shaftAt[mesh.Indices[k + 2]]);
                    if (a >= 0 && b >= 0 && c >= 0)
                        ShaftTriangles.AddRange([a, b, c]);
                }
            }

            if (mesh.Parts.Length == 0)
                Take(0, mesh.Indices.Length);
            foreach (var part in mesh.Parts)
            {
                if ((part.AttributeMask & enabledAttributes) == part.AttributeMask)
                    Take(part.Start, part.Count);
            }
        }
    }
}

/// <summary> Works out where the skin is at a place, from a body's skin at rest. </summary>
internal static class SurfaceMeasure
{
    /// <summary> As few vertices as a round part, and any other place, is measured from. </summary>
    private const int RoundLeast = 30, StraightLeast = 4;

    /// <summary> Measures one place. </summary>
    public static PlaceMeasure? Measure(SpotSetup spot, SurfaceCloud cloud, BindPose bind, out string why)
    {
        why = string.Empty;
        var rule = SurfaceRules.For(spot.Template);
        if (rule.Kind == SurfaceRules.Kind.None)
        {
            why = "not a place that is measured";
            return null;
        }

        if (!bind.TryGet(spot.Bone, out var bone))
        {
            why = $"the skeleton has no bone {spot.Bone}";
            return null;
        }

        var outward = spot.Out.LengthSquared() > 1e-6f ? Vector3.Normalize(spot.Out) : Vector3.UnitZ;
        var anchor = bone;
        if (spot.Toward.Length > 0)
        {
            if (!bind.TryGet(spot.Toward, out var end))
            {
                why = $"the skeleton has no bone {spot.Toward}";
                return null;
            }

            anchor = Vector3.Lerp(bone, end, spot.Along);
            var line = end - bone;
            if (line.LengthSquared() > 1e-8f)
            {
                line = Vector3.Normalize(line);
                var across = outward - line * Vector3.Dot(outward, line);
                if (across.LengthSquared() > 0.04f)
                    outward = Vector3.Normalize(across);
            }
        }

        anchor += spot.Shift;
        var guess = MathF.Max(spot.Depth, 0.01f);
        var (least, most) = (MathF.Max(guess - rule.Shrink, 0.01f), guess + rule.Grow);

        var side = SoftParts.SideOf(spot) switch { "l" => 1, "r" => -1, _ => 0 };
        var speaks = new bool[cloud.Bones.Count];
        for (var b = 0; b < speaks.Length; b++)
        {
            var boneSide = SurfaceRules.SideOf(cloud.Bones[b]);
            speaks[b] = SurfaceRules.Matches(cloud.Bones[b], rule.Bones) && (side == 0 || boneSide == 0 || boneSide == side);
        }

        var result = rule.Kind == SurfaceRules.Kind.Round
            ? Round(cloud, bind, speaks, side, anchor, outward, rule, most, spot.Bone, out why)
            : Straight(cloud, speaks, side, anchor, outward, most, out why);
        if (result is not { } measure)
            return null;

        if (!(measure.Depth >= least) || !float.IsFinite(measure.Depth))
        {
            why = $"what is there stands out {measure.Depth * 100f:F1} cm, a good deal less than the guess of {guess * 100f:F1} that was set by eye: taken for a body that does not stand as its skeleton rests, not used";
            return null;
        }

        if (measure.Depth > most)
        {
            why = $"what is there stands out {measure.Depth * 100f:F1} cm, further than that part of a body does (the guess is {guess * 100f:F1}): taken for something worn loosely, not used";
            return null;
        }

        return measure;
    }

    /// <summary> For the edge of an opening: a vertex is one of a side's own when that side's bone carries at least this share of what it carries at the most. </summary>
    internal const float RimOwn = 0.5f, RimReach = 0.035f, RimDeep = 0.03f, RimStep = 0.003f, RimTie = 0.0015f;

    /// <summary> A vertex this much deeper inside than most of its side's edge is skin within the opening, not its edge: left out. </summary>
    internal const float RimInside = 0.006f;

    /// <summary> A vertex this much further from the middle than most of its side's edge is where the opening has already ended, not its edge: left out. </summary>
    internal const float RimFlare = 0.004f, RimEnd = 0.008f;

    /// <summary> How few vertices along one side still make an edge. </summary>
    internal const int RimLeast = 3;

    /// <summary> The hole of an opening: skin its own bone carries at least this much of, no further to a side of the middle than this (metres), and at least this many vertices of it. </summary>
    internal const float HoleOwn = 0.3f, HoleAside = 0.015f;
    internal const int HoleLeast = 6;

    /// <summary> The canal of an opening: that skin from this far to this far inside the edge, no further to a side of the middle than this (metres), and at least this many vertices. </summary>
    internal const float CanalFrom = 0.004f, CanalTo = 0.010f, CanalAside = 0.004f;
    internal const int CanalLeast = 3;

    /// <summary> The edge of an opening from the skin its two side bones carry (<see cref="SurfaceCloud.Edge"/>). </summary>
    public static RimSkin? Rim(SurfaceCloud cloud, BindPose bind, SurfaceRules.Opening opening, out string why)
    {
        why = string.Empty;

        var inward = Vector3.UnitY;
        if (bind.TryGet(opening.Bone, out var socketAt) && bind.ParentOf(opening.Bone) is { } above && bind.TryGet(above, out var aboveAt) && (aboveAt - socketAt).LengthSquared() > 1e-8f)
            inward = Vector3.Normalize(aboveAt - socketAt);

        var (middleLeft, middleRight) = (Vector3.Zero, Vector3.Zero);
        var (sumLeft, sumRight, mostLeft, mostRight) = (0f, 0f, 0f, 0f);
        var sides = 0;
        foreach (var vertex in cloud.Edge)
        {
            var (l, r) = (vertex.ShareOf(opening.Left), vertex.ShareOf(opening.Right));
            if (l + r <= 0f)
                continue;

            sides++;
            middleLeft += vertex.At * l;
            middleRight += vertex.At * r;
            sumLeft += l;
            sumRight += r;
            mostLeft = MathF.Max(mostLeft, l - r);
            mostRight = MathF.Max(mostRight, r - l);
        }

        if (sides < 4 * RimLeast || sumLeft <= 0f || sumRight <= 0f)
        {
            why = $"only {sides} shown vertices hang on {opening.Left} and {opening.Right}";
            return null;
        }

        if (mostLeft < 0.05f || mostRight < 0.05f)
        {
            why = $"{opening.Left} and {opening.Right} carry too little of the skin there to tell its two sides apart";
            return null;
        }

        middleLeft /= sumLeft;
        middleRight /= sumRight;
        var middle = 0.5f * (middleLeft + middleRight);
        var across = middleLeft - middleRight;
        across -= inward * Vector3.Dot(across, inward);
        if (across.LengthSquared() < 2.5e-7f)
        {
            across = Vector3.UnitX - inward * Vector3.Dot(Vector3.UnitX, inward);
            if (across.LengthSquared() < 1e-6f)
                across = Vector3.UnitZ - inward * Vector3.Dot(Vector3.UnitZ, inward);
        }

        across = Vector3.Normalize(across);
        var along = Vector3.Cross(inward, across);

        List<(int Vertex, float Far, float Deep)> Side(string own, string other, float most, float sign)
        {
            var found = new List<(int Vertex, int Step, float Aside, float Deep)>();
            var nearest = new SortedDictionary<int, float>();
            for (var i = 0; i < cloud.Edge.Count; i++)
            {
                var vertex = cloud.Edge[i];
                if (vertex.ShareOf(own) - vertex.ShareOf(other) < RimOwn * most)
                    continue;

                var from = vertex.At - middle;
                var (aside, deep, far) = (Vector3.Dot(from, across) * sign, Vector3.Dot(from, inward), Vector3.Dot(from, along));
                if (MathF.Abs(far) > RimReach || MathF.Abs(deep) > RimDeep || aside < -RimTie)
                    continue;

                var step = (int)MathF.Floor(far / RimStep);
                found.Add((i, step, aside, deep));
                nearest[step] = nearest.TryGetValue(step, out var had) ? MathF.Min(had, aside) : aside;
            }

            var edge = new SortedDictionary<int, (int Vertex, float Aside, float Deep)>();
            foreach (var one in found)
            {
                if (one.Aside > nearest[one.Step] + RimTie)
                    continue;

                if (!edge.TryGetValue(one.Step, out var had) || one.Deep < had.Deep)
                    edge[one.Step] = (one.Vertex, one.Aside, one.Deep);
            }

            var (depths, asides) = (new List<float>(), new List<float>());
            foreach (var one in edge.Values)
            {
                depths.Add(one.Deep);
                asides.Add(one.Aside);
            }

            depths.Sort();
            asides.Sort();
            var (usualDeep, usualAside) = depths.Count > 0 ? (depths[depths.Count / 2], asides[asides.Count / 2]) : (0f, 0f);

            var picked = new List<(int Vertex, float Far, float Deep)>();
            foreach (var one in edge.Values)
            {
                if (one.Deep <= usualDeep + RimInside && one.Aside <= usualAside + RimFlare)
                    picked.Add((one.Vertex, Vector3.Dot(cloud.Edge[one.Vertex].At - middle, along), one.Deep));
            }

            return picked;
        }

        var left = Side(opening.Left, opening.Right, mostLeft, 1f);
        var right = Side(opening.Right, opening.Left, mostRight, -1f);
        if (left.Count < RimLeast || right.Count < RimLeast)
        {
            why = $"too little skin along its sides ({left.Count} and {right.Count} vertices)";
            return null;
        }

        while (left.Count + right.Count > RimSkin.Most - 2)
        {
            var longer = left.Count >= right.Count ? left : right;
            for (var i = longer.Count - 2; i > 0; i -= 2)
                longer.RemoveAt(i);
        }

        var deeps = new List<float>();
        foreach (var one in left)
            deeps.Add(one.Deep);
        foreach (var one in right)
            deeps.Add(one.Deep);
        deeps.Sort();
        var level = deeps[deeps.Count / 2];
        int End(bool far)
        {
            var last = far ? MathF.Max(left[^1].Far, right[^1].Far) : MathF.Min(left[0].Far, right[0].Far);
            var (best, bestGap) = (-1, RimEnd);
            for (var i = 0; i < cloud.Edge.Count; i++)
            {
                var vertex = cloud.Edge[i];
                var (l, r) = (vertex.ShareOf(opening.Left), vertex.ShareOf(opening.Right));
                if (l + r <= 0f || MathF.Abs(l - r) > 0.25f * MathF.Min(mostLeft, mostRight))
                    continue;

                var from = vertex.At - middle;
                var deep = Vector3.Dot(from, inward);
                if (MathF.Abs(Vector3.Dot(from, across)) > RimTie || deep > level + RimInside || deep < level - 2f * RimInside)
                    continue;

                var gap = far ? Vector3.Dot(from, along) - last : last - Vector3.Dot(from, along);
                if (gap < -0.5f * RimStep || gap >= bestGap)
                    continue;

                (best, bestGap) = (i, gap);
            }

            return best;
        }

        var (endFar, endNear) = (End(true), End(false));

        right.Reverse();
        var loop = new List<int>();
        foreach (var one in left)
            loop.Add(one.Vertex);
        if (endFar >= 0)
            loop.Add(endFar);
        foreach (var one in right)
            loop.Add(one.Vertex);
        if (endNear >= 0)
            loop.Add(endNear);

        var bones = new List<string>();
        var rests = new List<Xform>();
        var rim = new RimSkin
        {
            At = new Vector3[loop.Count], FirstSide = left.Count, SecondSide = right.Count, EndAfterFirst = endFar >= 0, EndAfterSecond = endNear >= 0,
            BoneOf = new ushort[loop.Count * RimSkin.Influences], Weight = new float[loop.Count * RimSkin.Influences], Local = new Vector3[loop.Count * RimSkin.Influences],
        };
        Array.Fill(rim.BoneOf, MdlGeometry.NoBone);
        for (var v = 0; v < loop.Count; v++)
        {
            var vertex = cloud.Edge[loop[v]];
            rim.At[v] = vertex.At;
            var total = 0f;
            var slot = v * RimSkin.Influences;
            for (var k = 0; k < vertex.Bones.Length && slot < (v + 1) * RimSkin.Influences; k++)
            {
                var at = bones.IndexOf(vertex.Bones[k]);
                if (at < 0)
                {
                    if (!bind.TryGetRest(vertex.Bones[k], out var rest))
                        continue;

                    at = bones.Count;
                    bones.Add(vertex.Bones[k]);
                    rests.Add(rest);
                }

                var bone = rests[at];
                rim.BoneOf[slot] = (ushort)at;
                rim.Weight[slot] = vertex.Shares[k];
                rim.Local[slot] = Vector3.Transform(vertex.At - bone.Pos, Quaternion.Conjugate(bone.Rot)) / bone.Scale;
                total += vertex.Shares[k];
                slot++;
            }

            if (total <= 1e-4f)
            {
                why = "the skeleton has none of the bones that carry its edge";
                return null;
            }

            for (var k = v * RimSkin.Influences; k < slot; k++)
                rim.Weight[k] /= total;
        }

        rim.Bones = bones.ToArray();

        var (ownLeft, ownRight) = (bones.IndexOf(opening.Left), bones.IndexOf(opening.Right));
        var (low, high) = (float.MaxValue, float.MinValue);
        for (var v = 0; v < rim.Count; v++)
        {
            var far = Vector3.Dot(rim.At[v] - middle, along);
            (low, high) = (MathF.Min(low, far), MathF.Max(high, far));
        }

        var (sumOut, sumCarry, counted) = (0f, 0f, 0);
        for (var v = 0; v < rim.Count; v++)
        {
            var first = v < rim.FirstSide;
            if (!first && (v < rim.SecondStart || v >= rim.SecondStart + rim.SecondSide))
                continue;

            var far = Vector3.Dot(rim.At[v] - middle, along);
            if (far < low + 0.25f * (high - low) || far > high - 0.25f * (high - low))
                continue;

            var (own, other) = (0f, 0f);
            for (var k = v * RimSkin.Influences; k < (v + 1) * RimSkin.Influences; k++)
            {
                if (rim.BoneOf[k] == (first ? ownLeft : ownRight))
                    own += rim.Weight[k];
                else if (rim.BoneOf[k] == (first ? ownRight : ownLeft))
                    other += rim.Weight[k];
            }

            sumOut += MathF.Abs(Vector3.Dot(rim.At[v] - middle, across));
            sumCarry += own - other;
            counted++;
        }

        if (counted > 0)
            (rim.HalfApart, rim.Carry) = (sumOut / counted, sumCarry / counted);

        // The hole: the skin the opening's own bone carries, at the level of the edge. Along the opening it need not lie in the middle.
        var chord = rim.At[rim.FirstSide - 1] - rim.At[0];
        if (rim.FirstSide > 1 && chord.LengthSquared() > 1e-8f && SidesApart(rim, rim.At, out var between) >= 0f)
        {
            var (sum, weight, found) = (0f, 0f, 0);
            var (canalSum, canalFound) = (0f, 0);
            var toward = Vector3.Normalize(chord);
            foreach (var vertex in cloud.Edge)
            {
                var own = vertex.ShareOf(opening.Bone);
                if (own < HoleOwn)
                    continue;

                var from = vertex.At - between;
                var deep = Vector3.Dot(vertex.At - middle, inward);
                var (far, aside) = (Vector3.Dot(from, toward), MathF.Abs(Vector3.Dot(from, across)));

                // Further inside and near the middle: the canal itself.
                if (deep > level + CanalFrom && deep <= level + CanalTo && aside <= CanalAside && MathF.Abs(far) <= chord.Length())
                    (canalSum, canalFound) = (canalSum + far, canalFound + 1);
                if (deep > level + RimInside || deep < level - 2f * RimInside || aside > HoleAside)
                    continue;

                if (MathF.Abs(far) > chord.Length())
                    continue;

                sum += far * own;
                weight += own;
                found++;
            }

            if (found >= HoleLeast && weight > 0f)
            {
                var (first, last) = (Vector3.Dot(rim.At[0] - between, toward), Vector3.Dot(rim.At[rim.FirstSide - 1] - between, toward));
                rim.HoleShare = Math.Clamp(sum / weight, first, last) / chord.Length();
            }

            // The canal: never outside the stretch from the edge's middle to the hole; where it is not seen, at the hole.
            rim.CanalShare = canalFound >= CanalLeast
                ? Math.Clamp(canalSum / canalFound / chord.Length(), MathF.Min(0f, rim.HoleShare), MathF.Max(0f, rim.HoleShare))
                : rim.HoleShare;
        }

        return rim;
    }

    /// <summary> For the log: how far apart the two sides of an edge are at rest, on average, and how long it is, in metres. </summary>
    public static (float Apart, float Length) RimSize(RimSkin rim)
    {
        var length = 0f;
        for (var v = 1; v < rim.FirstSide; v++)
            length += Vector3.Distance(rim.At[v - 1], rim.At[v]);
        return (SidesApart(rim, rim.At, out _), length);
    }

    /// <summary> How far apart the middles of a loop's two sides are, with the loop at <paramref name="placed"/>; and the point between them. </summary>
    public static float SidesApart(RimSkin rim, ReadOnlySpan<Vector3> placed, out Vector3 between)
    {
        var (first, second) = (Vector3.Zero, Vector3.Zero);
        between = Vector3.Zero;
        if (rim.FirstSide <= 0 || rim.SecondSide <= 0 || placed.Length < rim.SecondStart + rim.SecondSide)
            return 0f;

        for (var v = 0; v < rim.FirstSide; v++)
            first += placed[v];
        for (var v = rim.SecondStart; v < rim.SecondStart + rim.SecondSide; v++)
            second += placed[v];
        first /= rim.FirstSide;
        second /= rim.SecondSide;
        between = 0.5f * (first + second);
        return Vector3.Distance(first, second);
    }

    /// <summary> As few vertices round one bone of a penis's chain as its thickness there is measured from; and fewer than this on the whole chain is no penis shown. </summary>
    internal const int ShaftLeast = 12;

    /// <summary> Where a penis's skin is taken to end past its last bone: this share of the vertices out there lie before it; and how short and how long that may be, in metres. </summary>
    internal const float TipShare = 0.98f, TipLeast = 0.004f, TipMost = 0.12f;

    /// <summary> How near the outer part of an erect penis's line at rest skin counts as on it for <see cref="ShaftFront"/>,
    /// and how much further out the room round it is looked at, in metres. </summary>
    internal const float FrontNear = 0.07f, FrontRoom = 0.04f;

    /// <summary> How many vertices round a penis there may be for each one on it, at the most: clothes and a belly go on round the line, a penis ends. </summary>
    internal const float FrontRoundMost = 0.25f;

    /// <summary> What one model shows beside the outer part of an erect penis's line at rest, past its fourth bone: how many vertices near the line,
    /// how many more round those, and whether they go on along it. <see cref="Stands"/>: a penis stands there, not clothes or the body. </summary>
    public readonly record struct Front(int Model, int Near, int Round, bool Along)
    {
        public bool Stands => Near >= ShaftLeast && Along && Round <= Near * FrontRoundMost;
    }

    /// <summary> What stands beside the line an erect penis has at rest, from the fourth bone of its chain to its last and on past it:
    /// the model that shows a penis there, or else the one with the most near it. Null without that line. </summary>
    public static Front? ShaftFront(SurfaceCloud cloud, BindPose bind)
    {
        var line = new List<Vector3>();
        for (var i = 3; i < SurfaceRules.ShaftChain.Length; i++)
        {
            if (bind.TryGet(SurfaceRules.ShaftChain[i], out var at) && (line.Count == 0 || Vector3.DistanceSquared(at, line[^1]) > 1e-10f))
                line.Add(at);
        }

        var length = 0f;
        for (var i = 0; i + 1 < line.Count; i++)
            length += Vector3.Distance(line[i], line[i + 1]);
        if (line.Count < 2)
            return null;

        var (near, round, thirds) = (new int[256], new int[256], new int[256]);
        var reach = FrontNear + FrontRoom;
        var first = Vector3.Normalize(line[1] - line[0]);
        for (var v = 0; v < cloud.At.Count; v++)
        {
            // Behind the fourth bone is the body's side: its skin and what is worn on it are no part of what stands out.
            var p = cloud.At[v];
            if (Vector3.Dot(p - line[0], first) < 0f)
                continue;

            var (best, along, before) = (float.MaxValue, 0f, 0f);
            for (var i = 0; i + 1 < line.Count; i++)
            {
                // Past the last bone a penis goes on to its end.
                var ab = line[i + 1] - line[i];
                var span = ab.Length();
                var t = Vector3.Dot(p - line[i], ab) / (span * span);
                var held = i + 2 == line.Count ? Math.Clamp(t, 0f, 1f + TipMost / span) : Math.Clamp(t, 0f, 1f);
                var far = Vector3.DistanceSquared(p, line[i] + ab * held);
                if (far < best)
                    (best, along) = (far, before + span * MathF.Min(held, 1f));
                before += span;
            }

            if (best > reach * reach)
                continue;

            var model = cloud.Source[v];
            if (best > FrontNear * FrontNear)
            {
                round[model]++;
                continue;
            }

            near[model]++;
            thirds[model] |= 1 << Math.Min(2, (int)(3f * along / length));
        }

        Front? most = null;
        for (var model = 0; model < near.Length; model++)
        {
            // Along it: in two of the three thirds of that line at the least, so no knot or buckle that hangs there.
            var front = new Front(model, near[model], round[model], thirds[model] is 3 or 5 or 6 or 7);
            if (most == null || (front.Stands && !most.Value.Stands) || (front.Stands == most.Value.Stands && front.Near > most.Value.Near))
                most = front;
        }

        return most;
    }

    /// <summary> In how many pieces the skin past the last bone is measured (<see cref="BodySurface.ShaftTipShape"/>). </summary>
    private const int TipPieces = 4;

    /// <summary> How thick a penis is round each bone of its chain, from the skin its chain's bones carry. </summary>
    public static string? Shaft(SurfaceCloud cloud, BindPose bind, BodySurface into, out string why)
    {
        why = string.Empty;
        var chain = new List<(string Name, Vector3 At)>();
        foreach (var name in SurfaceRules.ShaftChain)
        {
            if (bind.TryGet(name, out var at))
                chain.Add((name, at));
        }

        if (chain.Count < 2)
        {
            why = "the skeleton has no penis chain";
            return null;
        }

        var near = new List<float>[chain.Count];
        var sides = new List<float>[chain.Count];
        var ups = new List<float>[chain.Count];
        var upper = new Vector3[chain.Count];
        var past = new List<(float Along, float Off)>();
        var pastShape = new List<(float Along, float Side, float Up)>();
        var pieceSides = new List<float>[(chain.Count - 1) * BodySurface.ShaftPieces];
        var pieceUps = new List<float>[pieceSides.Length];
        for (var i = 0; i < pieceSides.Length; i++)
            (pieceSides[i], pieceUps[i]) = (new List<float>(), new List<float>());
        for (var i = 0; i < near.Length; i++)
            (near[i], sides[i], ups[i]) = (new List<float>(), new List<float>(), new List<float>());
        for (var i = 0; i < chain.Count; i++)
        {
            var along = chain[Math.Min(i + 1, chain.Count - 1)].At - chain[Math.Min(i, chain.Count - 2)].At;
            if (along.LengthSquared() < 1e-10f)
                continue;
            along = Vector3.Normalize(along);
            var side = Vector3.UnitX - along * along.X;
            if (side.LengthSquared() > 1e-6f)
                upper[i] = Vector3.Normalize(Vector3.Cross(along, Vector3.Normalize(side)));
        }

        for (var v = 0; v < cloud.At.Count; v++)
        {
            if (!SurfaceRules.IsShaft(cloud.Bones[cloud.Bone[v]]))
                continue;

            var p = cloud.At[v];
            var (best, bestAt, bestT) = (float.MaxValue, 0, 0f);
            for (var i = 0; i + 1 < chain.Count; i++)
            {
                var (a, b) = (chain[i].At, chain[i + 1].At);
                var ab = b - a;
                var length = ab.LengthSquared();
                var t = length > 1e-10f ? Math.Clamp(Vector3.Dot(p - a, ab) / length, 0f, 1f) : 0f;
                var d = Vector3.Distance(p, a + ab * t);
                if (d < best)
                    (best, bestAt, bestT) = (d, i, t);
            }

            var bone = bestT < 0.5f ? bestAt : bestAt + 1;
            var (from, to) = (chain[bestAt].At, chain[bestAt + 1].At);
            var along = to - from;
            if (bestAt == chain.Count - 2 && bestT >= 1f && along.LengthSquared() > 1e-10f)
            {
                var beyond = Vector3.Dot(p - to, Vector3.Normalize(along));
                if (beyond > 0f)
                {
                    best = MathF.Sqrt(MathF.Max(best * best - beyond * beyond, 0f));
                    past.Add((beyond, best));
                    var line = Vector3.Normalize(along);
                    var aside = Vector3.UnitX - line * line.X;
                    if (aside.LengthSquared() > 1e-6f && upper[^1] != Vector3.Zero)
                        pastShape.Add((beyond, Vector3.Dot(p - (to + line * beyond), Vector3.Normalize(aside)), Vector3.Dot(p - (to + line * beyond), upper[^1])));
                }
            }

            near[bone].Add(best);
            if (along.LengthSquared() > 1e-10f && !(bestAt == 0 && bestT <= 0f) && !(bestAt == chain.Count - 2 && bestT >= 1f))
            {
                along = Vector3.Normalize(along);
                var side = Vector3.UnitX - along * along.X;
                if (side.LengthSquared() > 1e-6f)
                {
                    sides[bone].Add(Vector3.Dot(p - (from + (to - from) * bestT), Vector3.Normalize(side)));
                    if (upper[bone] != Vector3.Zero)
                        ups[bone].Add(Vector3.Dot(p - (from + (to - from) * bestT), upper[bone]));
                    if (upper[bestAt] != Vector3.Zero)
                    {
                        var piece = bestAt * BodySurface.ShaftPieces + Math.Min(BodySurface.ShaftPieces - 1, (int)(bestT * BodySurface.ShaftPieces));
                        pieceSides[piece].Add(Vector3.Dot(p - (from + (to - from) * bestT), Vector3.Normalize(side)));
                        pieceUps[piece].Add(Vector3.Dot(p - (from + (to - from) * bestT), upper[bestAt]));
                    }
                }
            }
        }

        var skin = 0;
        foreach (var list in near)
            skin += list.Count;
        into.ShaftSkin = skin;

        var found = new float[chain.Count];
        var any = 0;
        for (var i = 0; i < chain.Count; i++)
        {
            if (near[i].Count < ShaftLeast)
                continue;
            near[i].Sort();
            found[i] = near[i][Math.Min(near[i].Count - 1, (int)(near[i].Count * 0.75f))];
            if (found[i] is < SurfaceRules.ShaftRoundLeast or > SurfaceRules.ShaftRoundMost)
            {
                why = FormattableString.Invariant($"round {chain[i].Name} the skin is {found[i] * 100f:F1} cm from the chain, not as thick as a penis is: taken for something else");
                return null;
            }

            any++;
        }

        if (any == 0)
        {
            why = "too little of its skin is shown";
            return null;
        }

        for (var i = 0; i < chain.Count; i++)
        {
            if (found[i] > 0f)
                continue;
            for (var k = 1; k < chain.Count && found[i] <= 0f; k++)
                found[i] = i - k >= 0 && found[i - k] > 0f ? found[i - k] : i + k < chain.Count && found[i + k] > 0f ? found[i + k] : 0f;
        }

        var said = new List<string>();
        for (var i = 0; i < chain.Count; i++)
        {
            into.SetShaft(chain[i].Name, found[i]);
            said.Add(FormattableString.Invariant($"{chain[i].Name} {found[i] * 100f:F1}"));
        }

        var wide = new float[chain.Count];
        for (var i = 0; i < chain.Count; i++)
        {
            if (sides[i].Count < ShaftLeast)
                continue;
            sides[i].Sort();
            var (low, high) = (sides[i][(int)(sides[i].Count * 0.05f)], sides[i][Math.Min(sides[i].Count - 1, (int)(sides[i].Count * 0.95f))]);
            var half = 0.5f * (high - low);
            if (half is >= SurfaceRules.ShaftRoundLeast and <= SurfaceRules.ShaftRoundMost)
                wide[i] = half;
        }

        for (var i = 0; i < chain.Count; i++)
        {
            if (wide[i] > 0f)
                continue;
            for (var k = 1; k < chain.Count && wide[i] <= 0f; k++)
                wide[i] = i - k >= 0 && wide[i - k] > 0f ? wide[i - k] : i + k < chain.Count && wide[i + k] > 0f ? wide[i + k] : 0f;
        }

        var anyWide = false;
        foreach (var w in wide)
            anyWide |= w > 0f;

        var across = new List<string>();
        for (var i = 0; i < chain.Count && anyWide; i++)
        {
            into.SetShaftAcross(chain[i].Name, wide[i]);
            across.Add(FormattableString.Invariant($"{chain[i].Name} {wide[i] * 100f:F1}"));
        }

        var heights = new List<string>();
        for (var i = 0; i < chain.Count && anyWide; i++)
        {
            if (ups[i].Count < ShaftLeast || upper[i] == Vector3.Zero || !bind.TryGetRest(chain[i].Name, out var rest))
                continue;
            ups[i].Sort();
            var (under, over) = (-ups[i][(int)(ups[i].Count * 0.05f)], ups[i][Math.Min(ups[i].Count - 1, (int)(ups[i].Count * 0.95f))]);
            if (!(over > 0f && under > 0f) || 0.5f * (over + under) is < SurfaceRules.ShaftRoundLeast or > SurfaceRules.ShaftRoundMost)
                continue;
            into.SetShaftTall(chain[i].Name, over, under, Vector3.Transform(upper[i], Quaternion.Conjugate(rest.Rot)));
            heights.Add(FormattableString.Invariant($"{chain[i].Name} {over * 100f:F1}/{under * 100f:F1}"));
        }

        (into.ShaftShape, into.ShaftShapeBones) = ([], []);
        if (heights.Count > 0)
        {
            var shape = new (float Over, float Under, float Half)[pieceSides.Length];
            var known = new bool[shape.Length];
            var any2 = false;
            for (var i = 0; i < shape.Length; i++)
            {
                if (pieceUps[i].Count < ShaftLeast / 2)
                    continue;
                pieceUps[i].Sort();
                pieceSides[i].Sort();
                shape[i] = (pieceUps[i][Math.Min(pieceUps[i].Count - 1, (int)(pieceUps[i].Count * 0.95f))], -pieceUps[i][(int)(pieceUps[i].Count * 0.05f)],
                    0.5f * (pieceSides[i][Math.Min(pieceSides[i].Count - 1, (int)(pieceSides[i].Count * 0.95f))] - pieceSides[i][(int)(pieceSides[i].Count * 0.05f)]));
                known[i] = shape[i] is { Over: > 0f, Under: > 0f } && shape[i].Half is >= SurfaceRules.ShaftRoundLeast and <= SurfaceRules.ShaftRoundMost
                           && 0.5f * (shape[i].Over + shape[i].Under) is >= SurfaceRules.ShaftRoundLeast and <= SurfaceRules.ShaftRoundMost;
                any2 |= known[i];
            }

            for (var i = 0; i < shape.Length && any2; i++)
            {
                for (var k = 1; k < shape.Length && !known[i]; k++)
                {
                    var other = i - k >= 0 && known[i - k] ? i - k : i + k < shape.Length && known[i + k] ? i + k : -1;
                    if (other >= 0)
                        (shape[i], known[i]) = (shape[other], true);
                }
            }

            if (any2)
            {
                var names = new string[chain.Count];
                for (var i = 0; i < names.Length; i++)
                    names[i] = chain[i].Name;
                (into.ShaftShape, into.ShaftShapeBones) = (shape, names);
            }
        }

        (into.ShaftTip, into.ShaftTipRound, into.ShaftTipShape) = (0f, 0f, []);
        var end = string.Empty;
        if (past.Count >= ShaftLeast)
        {
            past.Sort((a, b) => a.Along.CompareTo(b.Along));
            var tip = past[Math.Min(past.Count - 1, (int)(past.Count * TipShare))].Along;
            if (tip is >= TipLeast and <= TipMost)
            {
                var outer = new List<float>();
                foreach (var (far, off) in past)
                {
                    if (far >= tip * (2f / 3f))
                        outer.Add(off);
                }

                outer.Sort();
                var round = outer.Count >= ShaftLeast / 2 ? outer[outer.Count / 2] : 0f;
                (into.ShaftTip, into.ShaftTipRound) = (tip, round >= SurfaceRules.ShaftRoundLeast * 0.5f ? MathF.Min(round, found[^1]) : 0f);
                end = FormattableString.Invariant($"; its skin goes on {tip * 100f:F1} cm past the last bone");
                var pieces = new (float Over, float Under, float Half)[TipPieces];
                var whole = true;
                for (var k = 0; k < TipPieces && whole; k++)
                {
                    var (ups2, sides2) = (new List<float>(), new List<float>());
                    foreach (var (far, aside, up) in pastShape)
                    {
                        if (far >= tip * k / TipPieces && far < tip * (k + 1) / TipPieces)
                        {
                            ups2.Add(up);
                            sides2.Add(aside);
                        }
                    }

                    if (ups2.Count < ShaftLeast / 2)
                    {
                        whole = false;
                        break;
                    }

                    ups2.Sort();
                    sides2.Sort();
                    pieces[k] = (ups2[Math.Min(ups2.Count - 1, (int)(ups2.Count * 0.95f))], -ups2[(int)(ups2.Count * 0.05f)],
                        0.5f * (sides2[Math.Min(sides2.Count - 1, (int)(sides2.Count * 0.95f))] - sides2[(int)(sides2.Count * 0.05f)]));
                    whole = pieces[k].Half > 0f && pieces[k].Over + pieces[k].Under > 0f && float.IsFinite(pieces[k].Over + pieces[k].Under + pieces[k].Half);
                }

                if (whole && heights.Count > 0)
                {
                    into.ShaftTipShape = pieces;
                    var shapes = new List<string>();
                    foreach (var piece in pieces)
                        shapes.Add(FormattableString.Invariant($"{piece.Over * 100f:F1}/{piece.Under * 100f:F1}/{piece.Half * 100f:F1}"));
                    end += $", there over/under/half as wide: {string.Join(", ", shapes)}";
                }
            }
        }

        return $"measured round its chain, as a radius in cm: {string.Join(", ", said)}"
               + (across.Count > 0 ? $"; half as wide from side to side: {string.Join(", ", across)}" : string.Empty)
               + (heights.Count > 0 ? $"; over and under the line of its bones: {string.Join(", ", heights)}" : string.Empty) + end;
    }

    private static PlaceMeasure? Round(SurfaceCloud cloud, BindPose bind, bool[] speaks, int side, Vector3 anchor, Vector3 outward, in SurfaceRules.Rule rule, float most, string placeBone, out string why)
    {
        why = string.Empty;
        var depths = new List<float>();
        var picked = new List<int>();
        for (var i = 0; i < cloud.At.Count; i++)
        {
            if (!speaks[cloud.Bone[i]])
                continue;

            var at = cloud.At[i];
            if (side != 0 && at.X * side < -0.01f)
                continue;

            var off = at - anchor;
            var depth = Vector3.Dot(off, outward);
            if (depth < -0.02f || depth > most + 0.05f || (off - outward * depth).LengthSquared() > rule.Reach * rule.Reach)
                continue;

            depths.Add(depth);
            picked.Add(i);
        }

        if (picked.Count < RoundLeast)
        {
            why = picked.Count == 0 ? "no model shows skin by that part's bones there" : $"too little skin by that part's bones there ({picked.Count} vertices)";
            return null;
        }

        var sorted = depths.ToArray();
        Array.Sort(sorted);
        var high = sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * 0.95f))];
        var top = Vector3.Zero;
        var tops = 0;
        var bones = new Dictionary<ushort, int>();
        var sources = new Dictionary<byte, int>();
        var share = 0f;
        for (var k = 0; k < picked.Count; k++)
        {
            if (depths[k] < high)
                continue;

            var off = cloud.At[picked[k]] - anchor;
            top += off - outward * depths[k];
            tops++;
            share += cloud.SwellShare[picked[k]] / 255f;
            if (cloud.SwellBone[picked[k]] is var carrier && carrier != MdlGeometry.NoBone)
                bones[carrier] = bones.GetValueOrDefault(carrier) + 1;
            sources[cloud.Source[picked[k]]] = sources.GetValueOrDefault(cloud.Source[picked[k]]) + 1;
        }

        var aside = top / Math.Max(tops, 1);
        var far = aside.Length();
        if (far > AsideMost)
            aside *= AsideMost / far;

        var near = new List<float>();
        for (var k = 0; k < picked.Count; k++)
        {
            var off = cloud.At[picked[k]] - anchor;
            if ((off - outward * depths[k] - aside).LengthSquared() <= TopWithin * TopWithin && depths[k] >= high - 0.03f)
                near.Add(depths[k]);
        }

        if (near.Count < 3)
        {
            why = "too little skin where that part stands out furthest";
            return null;
        }

        near.Sort();
        var depthThere = near[Math.Min(near.Count - 1, (int)(near.Count * 0.75f))];

        var (round, rise) = Roundness(cloud, picked, depths, anchor, outward, aside, depthThere);

        share /= Math.Max(tops, 1);
        var swell = string.Empty;
        var swellDepth = 0f;
        var mostVotes = 0;
        foreach (var (candidate, votes) in bones)
        {
            if (votes > mostVotes && bind.TryGet(cloud.Bones[candidate], out _))
                (swell, mostVotes) = (cloud.Bones[candidate], votes);
        }

        if (swell.Length == 0 && share > 0f && SurfaceRules.Swells(placeBone) && bind.TryGet(placeBone, out _))
            swell = placeBone;

        if (swell.Length > 0 && bind.TryGet(swell, out var swellAt))
            swellDepth = Vector3.Dot(anchor + aside + outward * depthThere - swellAt, outward) * share;

        var source = 0;
        mostVotes = 0;
        foreach (var (candidate, votes) in sources)
        {
            if (votes > mostVotes)
                (source, mostVotes) = (candidate, votes);
        }

        var profile = SkinProfile.Build(cloud, picked, depths, anchor, outward, aside, depthThere, round, share);
        return new PlaceMeasure(depthThere, aside, round, rise, swell, MathF.Max(swellDepth, 0f), picked.Count, source, profile);
    }

    /// <summary> Two directions at right angles to a third and to each other, unit length. </summary>
    internal static (Vector3 One, Vector3 Two) Across(Vector3 direction)
    {
        var one = Vector3.Cross(direction, MathF.Abs(direction.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
        one = Vector3.Normalize(one);
        return (one, Vector3.Cross(direction, one));
    }

    /// <summary> How far beside the line out of its bone a round part's middle may be taken to lie, in metres. </summary>
    private const float AsideMost = 0.07f;

    /// <summary> How near the middle skin has to be to say how far out the middle is, in metres. </summary>
    private const float TopWithin = 0.025f;

    /// <summary> The ring round a round part's middle that says how round it is, in metres. </summary>
    private const float RingFrom = 0.03f, RingStep = 0.01f;
    private const int RingSteps = 7, Directions = 8;

    /// <summary> How round a round part is, and how far its top stands out of the body round it, from the outermost skin only. </summary>
    internal static (float Round, float Rise) Roundness(SurfaceCloud cloud, List<int> picked, List<float> depths, Vector3 anchor, Vector3 outward, Vector3 aside, float top)
    {
        var (one, two) = Across(outward);
        const int cells = Directions * RingSteps;
        Span<float> highest = stackalloc float[cells];
        Span<float> second = stackalloc float[cells];
        Span<float> highestAt = stackalloc float[cells];
        Span<float> secondAt = stackalloc float[cells];
        highest.Fill(float.MaxValue);
        second.Fill(float.MaxValue);
        for (var k = 0; k < picked.Count; k++)
        {
            var flat = cloud.At[picked[k]] - anchor - outward * depths[k] - aside;
            var beside = flat.Length();
            var step = (int)MathF.Floor((beside - RingFrom) / RingStep);
            if (step < 0 || step >= RingSteps)
                continue;

            var cell = Direction(flat, one, two) * RingSteps + step;
            var drop = top - depths[k];
            if (drop < highest[cell])
            {
                (second[cell], secondAt[cell]) = (highest[cell], highestAt[cell]);
                (highest[cell], highestAt[cell]) = (drop, beside);
            }
            else if (drop < second[cell])
            {
                (second[cell], secondAt[cell]) = (drop, beside);
            }
        }

        Span<float> balls = stackalloc float[RingSteps];
        Span<float> perDirection = stackalloc float[Directions];
        var directions = 0;
        for (var d = 0; d < Directions; d++)
        {
            var count = 0;
            for (var s = 0; s < RingSteps; s++)
            {
                var cell = d * RingSteps + s;
                var (drop, beside) = second[cell] < float.MaxValue ? (second[cell], secondAt[cell]) : (highest[cell], highestAt[cell]);
                if (drop >= float.MaxValue || drop < 0.002f || drop >= beside)
                    continue;

                balls[count++] = (beside * beside + drop * drop) / (2f * drop);
            }

            if (count >= 2)
                perDirection[directions++] = Middle(balls[..count]);
        }

        if (directions < 4)
            return (0f, 0f);

        var round = Math.Clamp(Middle(perDirection[..directions]), 0.04f, 0.30f);

        Span<float> lowest = stackalloc float[Directions];
        lowest.Fill(float.MaxValue);
        for (var k = 0; k < picked.Count; k++)
        {
            var flat = cloud.At[picked[k]] - anchor - outward * depths[k] - aside;
            var beside = flat.Length();
            if (beside < round || beside > round * 1.4f)
                continue;

            var d = Direction(flat, one, two);
            lowest[d] = MathF.Min(lowest[d], top - depths[k]);
        }

        directions = 0;
        for (var d = 0; d < Directions; d++)
        {
            if (lowest[d] < float.MaxValue)
                perDirection[directions++] = lowest[d];
        }

        var rise = directions >= 4 ? Math.Clamp(Middle(perDirection[..directions]), round * 0.25f, round) : 0f;
        return (round, rise);
    }

    /// <summary> Which of eight directions round a line a step at a right angle to it goes, given two directions at right angles to the line and to each other. </summary>
    private static int Direction(Vector3 flat, Vector3 one, Vector3 two)
        => (int)((MathF.Atan2(Vector3.Dot(flat, two), Vector3.Dot(flat, one)) + MathF.PI) / (2f * MathF.PI / Directions)) & (Directions - 1);

    /// <summary> The middle one of some numbers (the mean of the two middle ones for an even count). </summary>
    private static float Middle(Span<float> values)
    {
        values.Sort();
        var half = values.Length / 2;
        return values.Length % 2 == 1 ? values[half] : 0.5f * (values[half - 1] + values[half]);
    }

    private static PlaceMeasure? Straight(SurfaceCloud cloud, bool[] speaks, int side, Vector3 anchor, Vector3 outward, float most, out string why)
    {
        why = string.Empty;
        var depths = new List<float>();
        var sources = new List<byte>();
        foreach (var within in (ReadOnlySpan<float>)[0.03f, 0.05f])
        {
            depths.Clear();
            sources.Clear();
            for (var i = 0; i < cloud.At.Count; i++)
            {
                if (!speaks[cloud.Bone[i]])
                    continue;

                var at = cloud.At[i];
                if (side != 0 && at.X * side < -0.01f)
                    continue;

                var off = at - anchor;
                var depth = Vector3.Dot(off, outward);
                if (depth < 0.01f || depth > most + 0.03f || (off - outward * depth).LengthSquared() > within * within)
                    continue;

                depths.Add(depth);
                sources.Add(cloud.Source[i]);
            }

            if (depths.Count >= 8)
                break;
        }

        if (depths.Count < StraightLeast)
        {
            why = depths.Count == 0 ? "no model shows skin by that part's bones there" : $"too little skin by that part's bones there ({depths.Count} vertices)";
            return null;
        }

        var order = new int[depths.Count];
        for (var k = 0; k < order.Length; k++)
            order[k] = k;
        Array.Sort(order, (a, b) => depths[a].CompareTo(depths[b]));
        var pick = order[Math.Min(order.Length - 1, (int)(order.Length * 0.8f))];
        return new PlaceMeasure(depths[pick], Vector3.Zero, 0f, 0f, string.Empty, 0f, depths.Count, sources[pick]);
    }
}

/// <summary> Everything it takes to measure one body, gathered from the game in one go so that the measuring can be done elsewhere. </summary>
internal sealed class SurfaceJob
{
    public readonly record struct ModelSeen(string Path, string GamePath, uint Attributes)
    {
        /// <summary> Where on the character it is shown: its materials are found by that. </summary>
        public int Slot { get; init; }
    }

    /// <summary> The kind of body this is, as the game numbers them (201 for c0201); 0 where that is not known. </summary>
    public ushort Kind;

    /// <summary> Its skeleton at rest. </summary>
    public BindPose? Bind;

    public readonly List<ModelSeen> Models = new();

    /// <summary> Its places, as they were when the job was made: copies, which nobody changes. </summary>
    public readonly List<SpotSetup> Spots = new();

    /// <summary> It has a penis plug switched on: the penis is measured, also without a penis place, so it is known whether one is shown. </summary>
    public bool PenisPlug;

    /// <summary> Its ready-made sockets whose opening's edge is to be measured (see <see cref="SurfaceRules.Openings"/>), by their template. </summary>
    public readonly List<string> Openings = new();

    /// <summary> The whole skin is gathered as well (Deform.WholeSkin). </summary>
    public bool WholeSkin;
}

/// <summary> Measures a body from what was gathered about it, and says in plain words what it did. </summary>
internal static class SurfaceWork
{
    /// <summary> Why a model was not read when its file is not on the disk (and it was never read before it went). </summary>
    public const string NotThere = "the file is not there";

    /// <summary> The path of a file the game loaded, from the bytes of its name. </summary>
    public static string FilePath(ReadOnlySpan<byte> name)
    {
        var path = System.Text.Encoding.UTF8.GetString(name);
        if (path.Length > 0 && path[0] == '|')
        {
            var end = path.IndexOf('|', 1);
            if (end > 0)
                return path[(end + 1)..];
        }

        return path;
    }

    /// <summary> The file's own name, without the folders it lies in: all that is ever written down of a path. </summary>
    public static string NameOf(string path)
    {
        var slash = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        return slash >= 0 ? path[(slash + 1)..] : path;
    }

    /// <summary> True for the game's own coarse stand-in of a whole body, by its file's name: every character lists it and none shows it. </summary>
    public static bool IsStandIn(string name)
        => name.Length == 18 && name[0] is 'c' or 'C' && name.EndsWith("b0003_top.mdl", StringComparison.OrdinalIgnoreCase);

    /// <summary> True for a tail's model, by its file's name: where it starts it hangs on the hips' bone, and it is no skin of the buttocks. </summary>
    public static bool IsTail(string name) => name.EndsWith("_til.mdl", StringComparison.OrdinalIgnoreCase);

    /// <summary> True for a model of hair, by its file's name. </summary>
    public static bool IsHair(string name) => name.EndsWith("_hir.mdl", StringComparison.OrdinalIgnoreCase);

    /// <summary> Measures every place of the job that is of a kind that is measured. </summary>
    public static BodySurface? Run(SurfaceJob job, Func<string, (MdlGeometry? Model, string Why)> read, RaceDeform? table, List<string> said)
    {
        var places = 0;
        var hasShaft = false;
        foreach (var spot in job.Spots)
        {
            if (SurfaceRules.For(spot.Template).Kind != SurfaceRules.Kind.None)
                places++;
            hasShaft |= spot.Template == PartTemplates.Shaft;
        }

        hasShaft |= job.PenisPlug;
        if (hasShaft)
            places++;

        if (places == 0 && job.Openings.Count == 0 && !job.WholeSkin)
            return null;

        if (job.Bind == null || job.Bind.Count == 0)
        {
            said.Add("its skeleton at rest could not be read: nothing measured, every place stays where the guess has it");
            return null;
        }

        if (job.Models.Count == 0)
        {
            said.Add("it shows no models yet: nothing measured, every place stays where the guess has it");
            return null;
        }

        var cloud = new SurfaceCloud();
        var whole = job.WholeSkin ? new WholeSkinBuilder() : null;
        var names = new List<string>();
        var without = 0;
        var unread = 0;
        foreach (var seen in job.Models)
        {
            var name = NameOf(seen.Path);
            if (seen.GamePath.Length > 0 && !string.Equals(NameOf(seen.GamePath), name, StringComparison.OrdinalIgnoreCase))
                name = $"{NameOf(seen.GamePath)} (file {name})";

            if (IsStandIn(NameOf(seen.GamePath.Length > 0 ? seen.GamePath : seen.Path)))
            {
                said.Add($"{name}: the game's stand-in for a whole body, which it never shows: left out");
                continue;
            }

            var (model, why) = read(seen.Path);
            if (model == null)
            {
                said.Add($"{name}: could not be read ({why}): left out");
                unread++;
                continue;
            }

            if (IsTail(NameOf(seen.GamePath.Length > 0 ? seen.GamePath : seen.Path))
                && !Array.Exists(model.Bones, bone => Array.IndexOf(SurfaceRules.ShaftChain, bone) >= 0 || SurfaceRules.IsOpeningSide(bone)))
            {
                said.Add($"{name}: a tail, which is no skin of a place that is measured: left out");
                continue;
            }

            var made = RaceDeform.KindIn(seen.GamePath);
            if (made == 0 || (table != null && !table.Knows(made)))
                made = RaceDeform.KindIn(seen.Path);
            if (table != null && !table.Knows(made))
                made = 0;

            IReadOnlyList<RaceDeform.Step>? reshape = null;
            string fit;
            if (made == 0)
                fit = "its name does not say which kind of body it was made for, taken as it is";
            else if (job.Kind == 0 || made == job.Kind)
                fit = $"made for c{made:D4}, this kind of body";
            else if (table == null)
                fit = $"made for c{made:D4}, and how that is reshaped for c{job.Kind:D4} could not be read: taken as it is";
            else if ((reshape = table.Chain(made, job.Kind)) == null)
                fit = $"made for c{made:D4}, which the game does not reshape for c{job.Kind:D4}: taken as it is";
            else
                fit = $"made for c{made:D4}, reshaped for c{job.Kind:D4} as the game does";

            try
            {
                whole?.Add(model, seen.Attributes, reshape, job.Bind, IsHair(NameOf(seen.GamePath.Length > 0 ? seen.GamePath : seen.Path)));
            }
            catch (Exception e)
            {
                // A fault in gathering the whole skin costs only that, never the places measured here.
                whole = null;
                said.Add($"the whole skin: given up ({e.GetType().Name}: {e.Message})");
            }

            var carries = false;
            foreach (var bone in model.Bones)
                carries |= SurfaceRules.Counts(bone) || (job.Openings.Count > 0 && SurfaceRules.IsOpeningSide(bone));

            if (!carries)
            {
                without++;
                continue;
            }

            cloud.Add(model, seen.Attributes, reshape, job.Bind, names.Count);
            names.Add(name);
            said.Add($"{name}: {fit}; {cloud.LastShown} vertices shown, {cloud.LastKept} of them on parts that are measured");
        }

        if (without > 0)
            said.Add($"{without} more model{(without == 1 ? " has" : "s have")} nothing on a measured part (hair, face, hands and such)");

        var surface = new BodySurface();
        var follows = new List<string>();
        foreach (var bone in SurfaceRules.Followed)
        {
            if (!cloud.Carry.TryGetValue(bone, out var carry) || carry.Count < SurfaceRules.FollowedFrom || carry.Most <= 0f)
                continue;

            var typical = carry.Sum / carry.Count;
            surface.SetCarry(bone, carry.Most, typical);
            follows.Add($"{bone} {carry.Most * 100f:F0} % ({typical * 100f:F0} on average)");
        }

        if (follows.Count > 0)
            said.Add($"how much of the skin follows the bones that open and bulge, at the most: {string.Join(", ", follows)}");

        foreach (var spot in job.Spots)
        {
            if (SurfaceRules.For(spot.Template).Kind == SurfaceRules.Kind.None)
                continue;

            var guess = $"{spot.Depth * 100f:F1}";
            if (SurfaceMeasure.Measure(spot, cloud, job.Bind, out var why) is not { } measure)
            {
                said.Add($"\"{spot.Name}\": not measured, the guess stays ({guess} cm): {why}");
                continue;
            }

            surface.Set(spot, measure);
            var from = measure.Source >= 0 && measure.Source < names.Count ? names[measure.Source] : "its models";
            var line = $"\"{spot.Name}\": measured from {from}: stands out {measure.Depth * 100f:F1} cm (guess was {guess})";
            if (measure.Aside.Length() >= 0.001f)
                line += $", middle moved {measure.Aside.Length() * 100f:F1} cm to where it stands out furthest";
            if (measure.Round > 0f)
                line += $", round as a ball of {measure.Round * 100f:F1} cm" + (measure.Rise > 0f ? $" that stands {measure.Rise * 100f:F1} cm out of the body" : string.Empty)
                        + (measure.Profile != null ? $", outer skin up to {measure.Profile.Above * 100f:F1} cm above the ball" : string.Empty);
            else if (SurfaceRules.For(spot.Template).Kind == SurfaceRules.Kind.Round)
                line += ", how round it is could not be told";
            line += $", {measure.Vertices} vertices";
            if (spot.Offset.LengthSquared() > 1e-8f)
                line += $"; its owner's own move of {spot.Offset.Length() * 100f:F1} cm goes on top";
            said.Add(line);
        }

        surface.NeckSample = NeckSample.From(cloud.Neck, job.Bind);
        if (surface.NeckSample is { } neck)
            said.Add($"the neck: {neck.Count} points of its skin kept to tell how much room there is in it");

        if (hasShaft)
        {
            if (SurfaceMeasure.Shaft(cloud, job.Bind, surface, out var shaftWhy) is { } shaftLine)
            {
                said.Add($"the penis: {shaftLine}");
                surface.ShaftSample = ShaftSample.From(cloud.Shaft, cloud.ShaftTriangles, job.Bind);
                if (surface.ShaftSample is { } kept)
                    said.Add($"the penis: its skin kept to follow it as it bends: {kept.Count} points and {kept.Triangles.Length / 3} triangles on {kept.Bones.Length} bones");
            }
            else if (surface.ShaftSkin is >= 0 and < SurfaceMeasure.ShaftLeast)
            {
                // What only lies near that line is clothes or the body itself: a penis goes on along it and has nothing round it.
                var front = SurfaceMeasure.ShaftFront(cloud, job.Bind);
                var seen = front is { Near: > 0 } f
                    ? $" ({f.Near} vertices of {names[f.Model]} lie near where one would stand, {(f.Along ? "on along it" : "not on along it")}, with {f.Round} more round them: clothes or the body, no penis)"
                    : string.Empty;
                if (front is { Stands: true } stands)
                {
                    said.Add($"the penis: none on the chain, but {stands.Near} vertices of {names[stands.Model]} stand out where one is, on along it and with {stands.Round} round them (a penis on other bones), so a penis plug takes part");
                }
                else if (unread == 0)
                {
                    surface.ShaftHidden = true;
                    said.Add($"the penis: no erect one is shown on its models, so a penis plug takes no part until one is{seen}");
                }
                else
                {
                    said.Add($"the penis: no erect one on the models that were read, but {unread} could not be read and may show one, so a penis plug takes part{seen}");
                }
            }
            else
            {
                said.Add($"the penis: not measured, how thick it is stays guessed: {shaftWhy}");
            }
        }

        foreach (var opening in SurfaceRules.Openings)
        {
            if (!job.Openings.Contains(opening.Template))
                continue;

            if (SurfaceMeasure.Rim(cloud, job.Bind, opening, out var rimWhy) is not { } rim)
            {
                said.Add($"the edge of the {opening.Label}: not measured: {rimWhy}");
                continue;
            }

            surface.SetRim(opening.Template, rim);
            var (wide, lengthOf) = SurfaceMeasure.RimSize(rim);
            var ends = (rim.EndAfterFirst ? 1 : 0) + (rim.EndAfterSecond ? 1 : 0);
            said.Add($"the edge of the {opening.Label}: {rim.FirstSide} and {rim.SecondSide} vertices along its two sides, {lengthOf * 100f:F1} cm long, {wide * 1000f:F0} mm apart at rest, "
                     + $"{(ends == 2 ? "closed at both ends" : ends == 1 ? "closed at one end" : "open at its ends")}, on {rim.Bones.Length} bones; "
                     + $"in its middle it follows its side bones {rim.Carry * 100f:F0} %; "
                     + (rim.HoleShare != 0f ? $"the hole itself lies {MathF.Abs(rim.HoleShare) * Vector3.Distance(rim.At[0], rim.At[rim.FirstSide - 1]) * 100f:F1} cm from its middle along it" : "the hole is taken to lie in its middle")
                     + (rim.CanalShare != rim.HoleShare ? $", and leads on inside {MathF.Abs(rim.CanalShare) * Vector3.Distance(rim.At[0], rim.At[rim.FirstSide - 1]) * 100f:F1} cm from that middle (cum shows there)" : string.Empty));
        }

        said.Add($"{surface.Count + (surface.ShaftCount > 0 ? 1 : 0)} of {places} places measured");
        if (whole != null && whole.Count > 0)
        {
            try
            {
                surface.WholeSkin = whole.Build(job.Bind);
            }
            catch (Exception e)
            {
                surface.WholeSkin = null;
                said.Add($"the whole skin: given up ({e.GetType().Name}: {e.Message})");
            }

            said.Add(surface.WholeSkin is { } skin
                ? $"the whole skin: {skin.Count} points on {skin.Bones.Length} bones"
                : "the whole skin: too little of it could be read");
        }

        return surface;
    }
}
