using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> A <see cref="BoneMotion"/> on a body that is not there: where the places are that a body stands, lies and touches with, at a moment. For working things out on a worker. </summary>
internal sealed class Figure
{
    /// <summary> The places: a bone, what is added to where it is when the body is at rest, and how thick the body is there, in metres on a body whose hips are 0.9 high. </summary>
    private static readonly (string Bone, Vector3 Off, float Thick)[] Made =
    [
        // The sole under the ankle and under the toes; then what else one can kneel, sit, lie and lean on.
        ("j_asi_d_l", new(0f, float.NaN, 0f), 0f), ("j_asi_d_r", new(0f, float.NaN, 0f), 0f), ("j_asi_e_l", new(0f, float.NaN, 0f), 0f), ("j_asi_e_r", new(0f, float.NaN, 0f), 0f),
        ("j_asi_b_l", default, 0.045f), ("j_asi_b_r", default, 0.045f), ("j_asi_a_l", default, 0.08f), ("j_asi_a_r", default, 0.08f),
        ("j_kosi", default, 0.10f), ("j_sebo_a", default, 0.10f), ("j_sebo_b", default, 0.10f), ("j_sebo_c", default, 0.10f), ("j_kao", new(0f, 0.06f, 0f), 0.09f),
        ("j_ude_a_l", default, 0.05f), ("j_ude_a_r", default, 0.05f), ("j_ude_b_l", default, 0.035f), ("j_ude_b_r", default, 0.035f), ("j_te_l", default, 0.03f), ("j_te_r", default, 0.03f),
    ];

    public static readonly int Points = Made.Length;

    /// <summary> The first and the last place of the trunk, hips to chest. </summary>
    public static readonly int FirstOfTrunk = Array.FindIndex(Made, m => m.Bone == "j_kosi"), LastOfTrunk = Array.FindIndex(Made, m => m.Bone == "j_sebo_c");

    /// <summary> And the head. </summary>
    public static readonly int Head = Array.FindIndex(Made, m => m.Bone == "j_kao");

    private readonly BoneMotion motion;
    private readonly BoneTurn[] turns;
    private readonly FittedMotion? fitted;

    // The bones that matter, a parent before its children.
    private readonly int[] parent, sent;
    private readonly Vector3[] rest, places;
    private readonly Quaternion[] restTurn, turned;
    private readonly int hips;

    private readonly int[] on = new int[Made.Length];
    private readonly Vector3[] off = new Vector3[Made.Length];
    private readonly float[] thick = new float[Made.Length];
    private readonly Quaternion[] untilt = new Quaternion[Made.Length];
    private readonly float size;

    /// <summary> On the body the movement was made on, or on another one it is <paramref name="fitted"/> to. </summary>
    public Figure(BoneMotion motion, ClipBody body, FittedMotion? fitted = null)
    {
        (this.motion, this.fitted) = (motion, fitted);
        turns = new BoneTurn[motion.Count];
        var wanted = new SortedSet<int>();
        foreach (var (bone, _, _) in Made)
            for (var b = body.IndexOf(bone); b >= 0 && wanted.Add(b); b = body.Parents[b])
            {
            }

        // The skeleton files have a parent before its children.
        int[] all = [.. wanted];
        (parent, sent) = (new int[all.Length], new int[all.Length]);
        (rest, places, restTurn, turned) = (new Vector3[all.Length], new Vector3[all.Length], new Quaternion[all.Length], new Quaternion[all.Length]);
        var (atRest, turnAtRest) = (new Vector3[all.Length], new Quaternion[all.Length]);
        for (var i = 0; i < all.Length; i++)
        {
            var local = body.Rest[all[i]];
            parent[i] = body.Parents[all[i]] is >= 0 and var above ? Array.IndexOf(all, above) : -1;
            (rest[i], restTurn[i]) = (V(local), Quaternion.Normalize(local.Rotation));
            sent[i] = -1;
            for (var k = 0; k < motion.Count && sent[i] < 0; k++)
                sent[i] = body.Names[all[i]] == motion.Bone(k) ? k : -1;
            (atRest[i], turnAtRest[i]) = parent[i] < 0 ? (rest[i], restTurn[i])
                : (atRest[parent[i]] + Vector3.Transform(rest[i], turnAtRest[parent[i]]), Quaternion.Normalize(turnAtRest[parent[i]] * restTurn[i]));
        }

        hips = Array.IndexOf(all, body.IndexOf("n_hara"));
        size = HipsAtRest(body) / 0.9f;
        for (var p = 0; p < Made.Length; p++)
        {
            var (bone, add, wide) = Made[p];
            on[p] = body.IndexOf(bone) is >= 0 and var at ? Array.IndexOf(all, at) : -1;
            if (on[p] < 0)
                continue;
            // A sole is where the floor is while the body stands at rest.
            var there = float.IsNaN(add.Y) ? new Vector3(0f, -atRest[on[p]].Y, 0f) : add * size;
            untilt[p] = Quaternion.Conjugate(turnAtRest[on[p]]);
            (off[p], thick[p]) = (Vector3.Transform(there, untilt[p]), wide * size);
        }
    }

    private static Vector3 V(in QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);

    /// <summary> How high the hips of a body are at rest, in metres. </summary>
    public static float HipsAtRest(ClipBody body)
    {
        var (place, bone) = (Vector3.Zero, body.IndexOf("j_kosi"));
        for (var b = bone; b >= 0; b = body.Parents[b])
            place = V(body.Rest[b]) + Vector3.Transform(place, Quaternion.Normalize(body.Rest[b].Rotation));
        return bone < 0 ? 0f : place.Y;
    }

    /// <summary> Puts the body in the pose of a moment of the movement, in its own seconds: on its spot, or facing the first one from so far off, or (<paramref name="put"/>) where it is fitted to be. </summary>
    public void At(float time, float? opposite = null, bool put = false)
    {
        motion.Sample(time, turns);
        for (var i = 0; i < places.Length; i++)
        {
            var (place, turn) = (rest[i], restTurn[i]);
            if (sent[i] >= 0)
            {
                ref readonly var bone = ref turns[sent[i]];
                (place, turn) = fitted != null ? fitted.Bone(sent[i], bone, place, turn) : (place + bone.Move, bone.Unturned ? turn : bone.Turn);
            }

            if (i == hips && put && fitted != null)
                (place, turn) = fitted.Put(time, place, turn);
            if (i == hips && opposite is { } far)
                (place, turn) = (new Vector3(-place.X, place.Y, far - place.Z), Quaternion.Normalize(new Quaternion(0f, 1f, 0f, 0f) * turn));
            (places[i], turned[i]) = parent[i] < 0 ? (place, turn)
                : (places[parent[i]] + Vector3.Transform(place, turned[parent[i]]), Quaternion.Normalize(turned[parent[i]] * turn));
        }
    }

    public bool Has(int point) => on[point] >= 0;

    public Vector3 Place(int point) => on[point] >= 0 ? places[on[point]] + Vector3.Transform(off[point], turned[on[point]]) : Vector3.Zero;

    /// <summary> Somewhere else by the bone of a place, which turns with it: so far from the bone as the body stands at rest, in metres on a body whose hips are 0.9 high. </summary>
    public Vector3 PlaceBy(int point, Vector3 add) => on[point] >= 0 ? places[on[point]] + Vector3.Transform(Vector3.Transform(add * size, untilt[point]), turned[on[point]]) : Vector3.Zero;

    public float Thick(int point) => thick[point];

    /// <summary> How far under the floor and over it the sole of somebody who stands may be, in metres (made for high heels the toes are in it), and how high a knee is that is not knelt on. </summary>
    private const float SoleUnder = 0.15f, SoleOver = 0.04f, KneeOver = 0.1f;

    /// <summary> Whether it stands on a foot: the sole is on the floor and the knee is not, and the thigh goes up from there. On a seat that is about level. </summary>
    public bool OnFeet
    {
        get
        {
            // Of each side the ankle and the toes, the knee and the thigh, in the order they are listed above.
            for (var side = 0; side < 2; side++)
            {
                var (sole, knee, thigh) = (MathF.Min(Under(side), Under(2 + side)), 4 + side, 6 + side);
                if (sole is > -SoleUnder and < SoleOver && Has(knee) && Has(thigh) && Under(knee) > KneeOver && Place(thigh).Y - Place(knee).Y > 0.5f * Vector3.Distance(Place(thigh), Place(knee)))
                    return true;
            }

            return false;
        }
    }

    /// <summary> How high the skin under a place is. </summary>
    public float Under(int point) => on[point] >= 0 ? Place(point).Y - thick[point] : float.MaxValue;
}
