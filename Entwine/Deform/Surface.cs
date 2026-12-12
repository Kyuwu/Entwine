using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary>
/// What was measured for one place on one body, from the models that body shows: where the skin (or what is worn
/// over it) really is, instead of the guess every body gets. Lengths in metres on the body at its usual size, as a
/// place's own depth is; directions in the body's own space (+X its left, +Y up, +Z its front).
/// </summary>
/// <param name="Depth"> How far the surface stands out from the place's bone along the way the place faces. </param>
/// <param name="Aside"> How far the place's middle lies beside that line: on a round part, to where it stands out furthest. At a right angle to the way the place faces. </param>
/// <param name="Round"> A round part's own radius where the hand lies: the ball it is the cap of. 0 where that was not measured. </param>
/// <param name="Rise"> A round part: how far its top stands out from the body round it, which is less than its radius for a part that is half sunk in the body it is on. 0 where that was not measured. </param>
/// <param name="SwellBone"> The bone that carries the surface there, whose scale makes it stand out further (a body scaling plugin, the game's own slider). Empty for none. </param>
/// <param name="SwellDepth"> How far the surface stands out from that bone, along the way the place faces. </param>
/// <param name="Vertices"> How many vertices spoke for it. </param>
/// <param name="Source"> Which of the models the top of the surface comes from: its place in the list the measure was made from. </param>
/// <param name="Profile"> A round part: where its outer skin is all round its top (see <see cref="SkinProfile"/>). Null where that was not measured. </param>
internal readonly record struct PlaceMeasure(float Depth, Vector3 Aside, float Round, float Rise, string SwellBone, float SwellDepth, int Vertices, int Source, SkinProfile? Profile = null);

/// <summary> The measured places of one body, by the place they are for. Made once and never changed, so any thread may read it. </summary>
internal sealed class BodySurface
{
    private readonly Dictionary<string, PlaceMeasure> places = new(StringComparer.Ordinal);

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

    /// <summary>
    /// True where every model of the body was read and none shows a penis on the penis chain, nor anything out in front
    /// where an erect one stands (SurfaceMeasure.ShaftFront): a penis plug then takes no part (LinkEngine.Undrawn),
    /// however its bones move. False where that could not be told.
    /// </summary>
    public bool ShaftHidden { get; set; }

    private readonly Dictionary<string, float> across = new(StringComparer.Ordinal);

    /// <summary>
    /// How wide a penis's skin is from side to side round one bone of its chain, as half that width, in metres on the body
    /// at its usual size: unlike <see cref="SetShaft"/> it does not care where the chain runs inside it, nor what hangs below it.
    /// </summary>
    public void SetShaftAcross(string bone, float half) => across[bone] = half;

    /// <summary> How wide the skin was measured round a bone of a penis's chain, as half the width (see <see cref="SetShaftAcross"/>); false where it was not. </summary>
    public bool TryShaftAcross(string bone, out float half) => across.TryGetValue(bone, out half);

    /// <summary>
    /// How much of the skin a bone carries at the most, 0 to 1, for the bones in <see cref="SurfaceRules.Followed"/>;
    /// and, when known, how much it carries on average of the vertices it carries at all (0 for not known).
    /// </summary>
    public void SetCarry(string bone, float most, float typical = 0f)
    {
        carries[bone] = most;
        if (typical > 0f)
            typicals[bone] = typical;
        else
            typicals.Remove(bone);
    }

    /// <summary>
    /// How much of the skin that moves with a bone follows it on average, 0 to 1: at the edge of an opening, where the
    /// skin of both sides and of the socket meet, it is about this much rather than the most. False when not measured.
    /// </summary>
    public bool TryTypical(string bone, out float typical) => typicals.TryGetValue(bone, out typical);

    /// <summary>
    /// How much of the skin that moves with a bone follows it at the most, 0 to 1: a bone moved one centimetre moves
    /// the skin it carries most by this much. False for a bone that no shown model carries (enough of).
    /// </summary>
    public bool TryCarry(string bone, out float most) => carries.TryGetValue(bone, out most);

    /// <summary>
    /// What tells one place from another as far as measuring goes: which ready-made place it is, the bones it sits
    /// by, and where and which way from them. What its owner moved it by (<see cref="SpotSetup.Offset"/>) is not
    /// part of it: that goes on top of the measure, as it goes on top of the guess.
    /// </summary>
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

    /// <param name="Kind"> How it is measured. </param>
    /// <param name="Bones"> A vertex speaks for the place when the bone that carries most of it has one of these in its name. </param>
    /// <param name="Grow"> How much further out than the guess a measure may be and still be believed, in metres. </param>
    /// <param name="Shrink"> How much further in than the guess, in metres. </param>
    /// <param name="Reach"> For a round part: how far beside the line out from the bone its skin is looked for, in metres. </param>
    public readonly record struct Rule(Kind Kind, string[] Bones, float Grow, float Shrink, float Reach);

    private static readonly Rule None = new(Kind.None, [], 0f, 0f, 0f);

    // A breast hangs on the chest's own bones and on whatever more a body mod adds to them (iv_c_mune of IVCS, for
    // one), which all carry "mune"; on many bodies most of it is carried by the spine behind it, with the chest's
    // bone only as a lesser weight for the jiggle. So the spine's skin counts as well, and where the place is on
    // the body says the rest.
    private static readonly Rule Chest = new(Kind.Round, ["mune", "j_sebo_b", "j_sebo_c"], 0.22f, 0.045f, 0.13f);
    private static readonly Rule Butt = new(Kind.Round, ["j_kosi", "shiri", "j_asi_a"], 0.12f, 0.05f, 0.10f);

    // Places that are not round were set by eye on bodies in the game: a measure may take them out to a larger
    // body or to what is worn, and in by no more than a little.
    private static readonly Rule Belly = new(Kind.Straight, ["j_sebo_a", "j_sebo_b", "j_kosi", "fukubu"], 0.12f, 0.03f, 0f);
    private static readonly Rule Hips = new(Kind.Straight, ["j_kosi", "j_asi_a", "shiri"], 0.08f, 0.03f, 0f);
    private static readonly Rule Thighs = new(Kind.Straight, ["j_asi_a", "j_asi_b", "daitai"], 0.08f, 0.03f, 0f);
    private static readonly Rule InnerThighs = new(Kind.Straight, ["j_asi_a", "j_asi_b", "daitai"], 0.06f, 0.03f, 0f);
    private static readonly Rule Waist = new(Kind.Straight, ["j_sebo_a", "j_sebo_b", "j_kosi", "fukubu"], 0.06f, 0.03f, 0f);

    public static Rule For(string template) => template switch
    {
        PartTemplates.Chest => Chest,
        PartTemplates.Butt => Butt,
        PartTemplates.Belly => Belly,
        PartTemplates.Hips => Hips,
        PartTemplates.Thighs => Thighs,
        PartTemplates.InnerThighs => InnerThighs,
        PartTemplates.Waist => Waist,
        _ => None,
    };

    /// <summary>
    /// The bones a body opens and bulges with by itself (see Entering.cs and Bulge.cs), whose share of the skin is
    /// measured: on many bodies they carry only a small part of it (on Rue+ the sides of an opening a third, the belly
    /// a tenth), so the bone has to move that much further for the skin to move as far as it should.
    /// </summary>
    public static readonly string[] Followed =
        ["iv_inshin_l", "iv_inshin_r", "iv_omanko", "iv_koumon", "iv_koumon_l", "iv_koumon_r", "ya_fukubu_phys", "iv_fukubu_phys", "iv_fukubu_phys_l", "iv_fukubu_phys_r"];

    /// <summary> How many shown vertices a bone has to carry for its share to count: a stray weight or two says nothing. </summary>
    public const int FollowedFrom = 8;

    /// <summary> True when a bone's skin speaks for any measured place at all: whatever else a model shows is not kept. </summary>
    public static bool Counts(string bone)
        => Matches(bone, Chest.Bones) || Matches(bone, Butt.Bones) || Matches(bone, Belly.Bones) || Matches(bone, Thighs.Bones) || IsShaft(bone);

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

    /// <summary>
    /// The radius of the ball a round part is taken for where nothing was measured, in metres on a body of usual
    /// size: what a holding hand's fingers go round. 0 for a place that is not round.
    /// </summary>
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

    /// <summary>
    /// How far such a ball is taken to stand out from the body it is part of where that was not measured, as a
    /// share of its radius: a breast or a buttock is half sunk in the body, a head or a shoulder is not.
    /// </summary>
    public static float RiseGuess(string template) => template switch
    {
        PartTemplates.Chest or PartTemplates.Butt => 0.6f,
        PartTemplates.Cheeks or PartTemplates.Belly => 0.3f,
        _ => 1f,
    };
}

/// <summary>
/// The skin of one body as its models have it at rest: the vertices that are shown and that a measured place's
/// bones carry, each where the body's own skeleton has it, with the bone that carries most of it.
/// </summary>
internal sealed class SurfaceCloud
{
    public readonly List<Vector3> At = new();
    public readonly List<ushort> Bone = new();
    public readonly List<byte> Source = new();
    public readonly List<string> Bones = new();

    /// <summary>
    /// For each vertex, the bone that swells its part of the body and carries the most of it (see
    /// <see cref="SurfaceRules.Swells"/>), as a place in <see cref="Bones"/>, and how much of the vertex it and its
    /// like carry, 0 to 255. <see cref="MdlGeometry.NoBone"/> and 0 for a vertex none of them carries.
    /// </summary>
    public readonly List<ushort> SwellBone = new();
    public readonly List<byte> SwellShare = new();
    private readonly Dictionary<string, ushort> boneIndex = new(StringComparer.Ordinal);

    /// <summary> How many vertices of the last model added were shown at all, and how many of those were kept. </summary>
    public int LastShown, LastKept;

    /// <summary> For each bone of <see cref="SurfaceRules.Followed"/> a shown vertex hangs on: the most of a vertex it carries, 0 to 1, how many it carries, and the sum of what it carries of them. </summary>
    public readonly Dictionary<string, (float Most, int Count, float Sum)> Carry = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds what one model shows. <paramref name="enabledAttributes"/>: which of its switchable parts are on, one
    /// bit per attribute in the file's own order; a part is shown while all of its attributes are.
    /// <paramref name="reshape"/>: the steps that fit a model made for another kind of body to this one, or null.
    /// </summary>
    public void Add(MdlGeometry model, uint enabledAttributes, IReadOnlyList<RaceDeform.Step>? reshape, BindPose? skeleton, int source)
    {
        LastShown = LastKept = 0;
        var counts = new bool[model.Bones.Length];
        var swells = new bool[model.Bones.Length];
        var index = new ushort[model.Bones.Length];
        var followed = new string?[model.Bones.Length];
        var anyFollowed = false;
        for (var b = 0; b < model.Bones.Length; b++)
        {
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

        // The matrices of each step, once per bone of this model.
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

            // Only what a shown triangle uses: parts switched off, and vertices that only a shape uses, are not on show.
            var used = new bool[mesh.Positions.Length];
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

                if (best == MdlGeometry.NoBone || !counts[best])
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

                At.Add(position);
                Bone.Add(index[best]);
                Source.Add((byte)Math.Min(source, 255));
                SwellBone.Add(swell == MdlGeometry.NoBone ? MdlGeometry.NoBone : index[swell]);
                SwellShare.Add((byte)(total > 0 ? Math.Min(255, swellTotal * 255 / total) : 0));
                LastKept++;
            }
        }
    }
}

/// <summary> Works out where the skin is at a place, from a body's skin at rest. Pure maths. </summary>
internal static class SurfaceMeasure
{
    /// <summary> As few vertices as a round part, and any other place, is measured from. </summary>
    private const int RoundLeast = 30, StraightLeast = 4;

    /// <summary>
    /// Measures one place. Null, with the reason in <paramref name="why"/>, where that cannot be done or the answer
    /// is not believable; the guess stays then.
    /// </summary>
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

        // The place's own line out of the body, as the engine has it (LinkEngine.ReadSpot), on the body at rest.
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

        // Which side of the body the place is on: skin of the other side's bones, or across the middle, is another place's.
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

    /// <summary> As few vertices round one bone of a penis's chain as its thickness there is measured from; and fewer than this on the whole chain is no penis shown. </summary>
    internal const int ShaftLeast = 12;

    /// <summary> How near the outer part of an erect penis's line at rest skin counts for <see cref="ShaftFront"/>, in metres. </summary>
    internal const float FrontNear = 0.05f;

    /// <summary>
    /// How many vertices lie near the line an erect penis has at rest, from the fourth bone of its chain to its last:
    /// out in front of the body, where only a penis is (one on bones of its own: rigid on the waist, a strap-on) or
    /// clothes that stand out (a loose skirt). Any bone's skin counts. Where none is, no erect penis is there at all.
    /// -1 where the skeleton has no such chain.
    /// </summary>
    public static int ShaftFront(SurfaceCloud cloud, BindPose bind)
    {
        var line = new List<Vector3>();
        for (var i = 3; i < SurfaceRules.ShaftChain.Length; i++)
        {
            if (bind.TryGet(SurfaceRules.ShaftChain[i], out var at))
                line.Add(at);
        }

        if (line.Count < 2)
            return -1;

        var near = 0;
        for (var v = 0; v < cloud.At.Count; v++)
        {
            var p = cloud.At[v];
            for (var i = 0; i + 1 < line.Count; i++)
            {
                var ab = line[i + 1] - line[i];
                var span = ab.LengthSquared();
                var t = span > 1e-10f ? Math.Clamp(Vector3.Dot(p - line[i], ab) / span, 0f, 1f) : 0f;
                if (Vector3.DistanceSquared(p, line[i] + ab * t) <= FrontNear * FrontNear)
                {
                    near++;
                    break;
                }
            }
        }

        return near;
    }

    /// <summary>
    /// How thick a penis is round each bone of its chain, from the skin its chain's bones carry: how far that skin is
    /// from the chain's line at rest, the outer part of it (what three in four lie within), round each bone. Set on
    /// <paramref name="into"/>, with a line for the log; null and why where it cannot be told or is not believable.
    /// </summary>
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
        for (var i = 0; i < near.Length; i++)
            (near[i], sides[i]) = (new List<float>(), new List<float>());

        for (var v = 0; v < cloud.At.Count; v++)
        {
            if (!SurfaceRules.IsShaft(cloud.Bones[cloud.Bone[v]]))
                continue;

            // The nearest piece of the chain's line, and which bone of it the point is nearest along it.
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
            near[bone].Add(best);

            // From side to side, square to the chain there: only what lies along the chain, not past either end of it.
            var (from, to) = (chain[bestAt].At, chain[bestAt + 1].At);
            var along = to - from;
            if (along.LengthSquared() > 1e-10f && !(bestAt == 0 && bestT <= 0f) && !(bestAt == chain.Count - 2 && bestT >= 1f))
            {
                along = Vector3.Normalize(along);
                var side = Vector3.UnitX - along * along.X;
                if (side.LengthSquared() > 1e-6f)
                    sides[bone].Add(Vector3.Dot(p - (from + (to - from) * bestT), Vector3.Normalize(side)));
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

        // A bone without enough skin round it takes its neighbour's.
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

        // Half as wide from side to side, between where the outermost few lie on either side.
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

        return $"measured round its chain, as a radius in cm: {string.Join(", ", said)}"
               + (across.Count > 0 ? $"; half as wide from side to side: {string.Join(", ", across)}" : string.Empty);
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

        // Where it stands out furthest: the middle of the vertices furthest out, one in twenty of them. On a rounded
        // part the skin faces the way the place faces there, so a palm laid on it lies flat on it.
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

        // How far out it is there: among the skin right round that middle, what most of the outermost layer says.
        // A little under the very tip, which on a chest is not what a palm lies on.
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

        // How round it is where a hand lies on it, and how far its top stands out of the body round it: see Roundness.
        var (round, rise) = Roundness(cloud, picked, depths, anchor, outward, aside, depthThere);

        // The bone whose scale makes the part stand out further, and how much of the top it carries: skin that hangs
        // on it only in part goes out by only that part.
        share /= Math.Max(tops, 1);
        var swell = string.Empty;
        var swellDepth = 0f;
        var mostVotes = 0;
        foreach (var (candidate, votes) in bones)
        {
            if (votes > mostVotes && bind.TryGet(cloud.Bones[candidate], out _))
                (swell, mostVotes) = (cloud.Bones[candidate], votes);
        }

        // A body mod's own breast bones that this skeleton does not have hang on the chest's bone where they are: its
        // scale is what makes them larger then.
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

        // Where its outer skin is all round the top, past what one ball says.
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

    /// <summary>
    /// The ring round a round part's middle that says how round it is, in metres: from the edge of a palm laid on its
    /// top to about the middle of the fingers, where they go round it. In steps of a centimetre, in eight directions.
    /// </summary>
    private const float RingFrom = 0.03f, RingStep = 0.01f;
    private const int RingSteps = 7, Directions = 8;

    /// <summary>
    /// How round a round part is, and how far its top stands out of the body round it, from the outermost skin only:
    /// what is worn over the body where something is, and never the layer under it, the underside of the part or the
    /// inside of a garment. In each of eight directions round the middle and each centimetre of the ring, the skin
    /// that lies highest says what ball it would be on (the second highest where there is more, so that one stray
    /// vertex does not speak for it); each direction says what most of its centimetres say, and the part is what most
    /// of the directions say. A patch with many vertices in it so counts for no more than one with few.
    /// </summary>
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

        // Each direction: the ball through the top and the highest skin of each of its centimetres, as long as that
        // skin lies before the ball's widest (past that it is the part's underside, or the body beyond it).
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

        // How far the top stands out of the body round it: the highest skin just past where a ball that round is at
        // its widest, in each direction, and what most directions say.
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

    /// <summary> The middle one of some numbers (the mean of the two middle ones for an even count). Sorts them. </summary>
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

                // Only what lies out from the bone the way the place faces, and no further than is believable: the far
                // side of the body, and the other leg, are not this place's skin.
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

        // The outermost layer: what four in five lie under.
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
    /// <param name="Path"> The file the game loaded for it: a file on this computer for a modded one, the game's own path otherwise. </param>
    /// <param name="GamePath"> The game's own path it stands in for, where that is known; empty otherwise. </param>
    /// <param name="Attributes"> Which of its switchable parts are shown, one bit per attribute in the file's own order. </param>
    public readonly record struct ModelSeen(string Path, string GamePath, uint Attributes);

    /// <summary> The kind of body this is, as the game numbers them (201 for c0201); 0 where that is not known. </summary>
    public ushort Kind;

    /// <summary> Its skeleton at rest. </summary>
    public BindPose? Bind;

    public readonly List<ModelSeen> Models = new();

    /// <summary> Its places, as they were when the job was made: copies, which nobody changes. </summary>
    public readonly List<SpotSetup> Spots = new();

    /// <summary> It has a penis plug switched on: the penis is measured, also without a penis place, so it is known whether one is shown. </summary>
    public bool PenisPlug;
}

/// <summary> Measures a body from what was gathered about it, and says in plain words what it did. No game types: files come in through <c>read</c>. </summary>
internal static class SurfaceWork
{
    /// <summary> Why a model was not read when its file is not on the disk (and it was never read before it went). </summary>
    public const string NotThere = "the file is not there";

    /// <summary>
    /// The path of a file the game loaded, from the bytes of its name: UTF-8, as Penumbra writes it (a mod's folder
    /// may have any letter or sign in its name), without the "|collection|" Penumbra puts before a path it resolved.
    /// </summary>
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

    /// <summary>
    /// Measures every place of the job that is of a kind that is measured. <paramref name="read"/> gives a model by
    /// its path, or null and why not. <paramref name="table"/>: how a model made for another kind of body is
    /// reshaped, or null where that could not be read. Every line added to <paramref name="said"/> is one for the log.
    /// Returns null when there was nothing to measure from at all.
    /// </summary>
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

        if (places == 0)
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
        var names = new List<string>();
        var without = 0;
        var unread = 0;
        foreach (var seen in job.Models)
        {
            // A sync plugin's files go by made-up names: the game's own file it stands in for says more.
            var name = NameOf(seen.Path);
            if (seen.GamePath.Length > 0 && !string.Equals(NameOf(seen.GamePath), name, StringComparison.OrdinalIgnoreCase))
                name = $"{NameOf(seen.GamePath)} (file {name})";

            var (model, why) = read(seen.Path);
            if (model == null)
            {
                // The game has it loaded, so it may show anything: a penis too.
                said.Add($"{name}: could not be read ({why}): left out");
                unread++;
                continue;
            }

            // Hair, a face, a ring: nothing on it that a measured part's bones carry.
            var carries = false;
            foreach (var bone in model.Bones)
                carries |= SurfaceRules.Counts(bone);

            if (!carries)
            {
                without++;
                continue;
            }

            // Which kind of body the file was made for: by the game's own path for it, failing that by the file's name.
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

        // A penis: how thick its skin is round each bone of its chain, for a hand that closes round it.
        if (hasShaft)
        {
            if (SurfaceMeasure.Shaft(cloud, job.Bind, surface, out var shaftWhy) is { } shaftLine)
            {
                said.Add($"the penis: {shaftLine}");
            }
            else if (surface.ShaftSkin is >= 0 and < SurfaceMeasure.ShaftLeast && SurfaceMeasure.ShaftFront(cloud, job.Bind) is var front and >= SurfaceMeasure.ShaftLeast)
            {
                // No skin on the chain, but skin out in front where an erect penis is: one on bones of its own, or
                // clothes that stand out. Which it is cannot be told, so the plug takes part as it always did.
                said.Add($"the penis: none on the chain, but {front} vertices stand out where one is (a penis on other bones, or clothes), so a penis plug takes part");
            }
            else if (surface.ShaftSkin is >= 0 and < SurfaceMeasure.ShaftLeast && unread == 0)
            {
                // Every model was read and none has skin on the chain that moves an erect penis, nor anything out in front
                // where one is: one switched off, hidden, never put on, or soft (a soft one hangs down on bones of its own).
                surface.ShaftHidden = true;
                said.Add("the penis: no erect one is shown on its models, so a penis plug takes no part until one is");
            }
            else if (surface.ShaftSkin is >= 0 and < SurfaceMeasure.ShaftLeast)
            {
                said.Add($"the penis: no erect one on the models that were read, but {unread} could not be read and may show one, so a penis plug takes part");
            }
            else
            {
                said.Add($"the penis: not measured, how thick it is stays guessed: {shaftWhy}");
            }
        }

        said.Add($"{surface.Count + (surface.ShaftCount > 0 ? 1 : 0)} of {places} places measured");
        return surface;
    }
}
