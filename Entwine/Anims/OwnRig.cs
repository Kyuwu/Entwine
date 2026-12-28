using System;
using System.Linq;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary>
/// Puts a figure of a few points on the bones of a body: where the hips are for how it stands, sits or lies, knees and elbows bent about the one axis they have, hands on the skin of whoever
/// they are on, and the feet on the floor. Measured on the game's own skeletons and emotes. For one body at a time; not for two threads at once.
/// </summary>
internal sealed class OwnRig
{
    /// <summary> How far a trunk, a head, a leg and an arm reach round their bones, in metres on a body of the usual size: to the sides and to the front for the trunk. </summary>
    internal const float TrunkWide = 0.155f, TrunkDeep = 0.11f, HeadRound = 0.10f, ThighRound = 0.08f, ShinRound = 0.055f, ArmRound = 0.045f;

    /// <summary> And in the figures. </summary>
    private const float FigureTrunk = 0.12f, FigureHead = 0.10f, FigureLeg = 0.07f;

    /// <summary> How far over the skin a wrist lies whose hand is on it. </summary>
    private const float WristOver = 0.035f;

    /// <summary> A limb of two bones, with the axis its joint bends about, as the upper bone has it. A knee is two bones, which share it. </summary>
    private readonly struct Limb
    {
        public readonly int Upper, Joint, Second, End;
        public readonly Vector3 Hinge, JointHinge, SecondHinge;
        public readonly float Sign;

        public Limb(OwnRig rig, string upper, string joint, string? second, string end, Vector3 hinge, float sign)
        {
            (Upper, Joint, Second, End) = (rig.Find(upper), rig.Find(joint), second != null ? rig.Find(second) : -1, rig.Find(end));
            Hinge = Vector3.Transform(hinge, Quaternion.Conjugate(rig.restTurn[Upper]));
            JointHinge = Vector3.Transform(hinge, Quaternion.Conjugate(rig.restTurn[Joint]));
            SecondHinge = Second >= 0 ? Vector3.Transform(hinge, Quaternion.Conjugate(rig.restTurn[Second])) : default;
            Sign = sign;
        }
    }

    public readonly ClipBody Body;
    private readonly Vector3[] restAt;
    private readonly Quaternion[] restTurn;
    private readonly bool[] used;
    private readonly int[] order;
    private readonly int hara, seat, neck, head, tail0;
    private readonly int[] spine, tail;
    private readonly Limb[] legs = new Limb[2], arms = new Limb[2];
    private readonly int[] collar = new int[2], helper = new int[2], foot = new int[2], hand = new int[2];
    private readonly int[][] fingers = new int[2][], tips = new int[2][], thumb = new int[2][];
    private readonly Vector3[] fingerAxis = new Vector3[2], palm = new Vector3[2], along = new Vector3[2], toes = new Vector3[2];
    private readonly float ankle, reach;

    /// <summary> How long the legs are, times those of a figure; and how many metres one of a figure's is in the arms. </summary>
    public readonly float Legs, Arms;

    // The pose being made: every bone against the one it hangs on, and in the world.
    public readonly Quaternion[] Local;
    public Vector3 HipsLocal;
    private readonly Vector3[] at;
    private readonly Quaternion[] turn;

    /// <summary> The joints of the body as it is now, in the order of a preview's. </summary>
    public readonly Vector3[] Joints = new Vector3[PreviewClip.Joints];
    private readonly Vector3[] figure = new Vector3[PreviewClip.Joints];
    private Quaternion pelvis = Quaternion.Identity;

    public OwnRig(ClipBody body)
    {
        Body = body;
        var count = body.Names.Length;
        (restAt, restTurn, at, turn, Local, used) = (new Vector3[count], new Quaternion[count], new Vector3[count], new Quaternion[count], new Quaternion[count], new bool[count]);
        for (var i = 0; i < count; i++)
        {
            var (up, own) = (body.Parents[i], body.Rest[i]);
            restAt[i] = up < 0 ? Of(own.Translation) : restAt[up] + Vector3.Transform(Of(own.Translation), restTurn[up]);
            restTurn[i] = Quaternion.Normalize(up < 0 ? own.Rotation : restTurn[up] * own.Rotation);
            for (var k = Array.IndexOf(BoneMotion.Known, body.Names[i]) >= 0 ? i : -1; k >= 0 && !used[k]; k = body.Parents[k])
                used[k] = true;
        }

        order = [.. Enumerable.Range(0, count).Where(i => used[i])];
        (hara, seat, neck, head) = (Find("n_hara"), Find("j_kosi"), Find("j_kubi"), Find("j_kao"));
        spine = [Find("j_sebo_a"), Find("j_sebo_b"), Find("j_sebo_c")];
        tail = Array.FindAll(Array.ConvertAll(new[] { "a", "b", "c", "d", "e" }, bone => body.IndexOf("n_sippo_" + bone)), i => i >= 0);
        tail0 = tail.Length > 0 ? tail[0] : -1;
        for (var s = 0; s < 2; s++)
        {
            var (side, name) = (s == 0 ? 1f : -1f, s == 0 ? "_l" : "_r");
            legs[s] = new Limb(this, "j_asi_a" + name, "j_asi_b" + name, "j_asi_c" + name, "j_asi_d" + name, Vector3.UnitX, 1f);
            (hand[s], foot[s], collar[s], helper[s]) = (Find("j_te" + name), Find("j_asi_d" + name), Find("j_sako" + name), body.IndexOf("n_hkata" + name));
            var way = Vector3.Normalize(restAt[hand[s]] - restAt[Find("j_ude_a" + name)]);
            arms[s] = new Limb(this, "j_ude_a" + name, "j_ude_b" + name, null, "j_te" + name, Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, way) * side) * side, -1f);
            fingers[s] = new int[8];
            for (var k = 0; k < 8; k++)
                fingers[s][k] = body.IndexOf("j_" + new[] { "hito", "naka", "kusu", "ko" }[k / 2] + (k % 2 == 0 ? "_a" : "_b") + name);

            tips[s] = Array.ConvertAll(new[] { "hito", "naka", "kusu", "ko" }, finger => body.IndexOf("iv_" + finger + "_c" + name));
            thumb[s] = [body.IndexOf("j_oya_a" + name), body.IndexOf("j_oya_b" + name)];

            // They close about the way ahead; the palm is where they close to.
            fingerAxis[s] = new Vector3(0f, 0f, side);
            var straight = Vector3.Normalize(restAt[Find("j_naka_a" + name)] - restAt[hand[s]]);
            var wrist = Quaternion.Conjugate(restTurn[hand[s]]);
            along[s] = Vector3.Transform(straight, wrist);
            palm[s] = Vector3.Transform(Vector3.Transform(straight, Quaternion.CreateFromAxisAngle(fingerAxis[s], -MathF.PI / 2f)), wrist);
            toes[s] = Vector3.Transform(Vector3.Normalize((restAt[Find("j_asi_e" + name)] - restAt[foot[s]]) with { X = 0f }), Quaternion.Conjugate(restTurn[foot[s]]));
        }

        ankle = restAt[foot[0]].Y;
        reach = restAt[legs[0].Upper].Y - ankle;
        Legs = reach / (OwnAnims.Thigh + OwnAnims.Shin - 0.005f);
        Arms = (Vector3.Distance(restAt[arms[0].Upper], restAt[arms[0].Joint]) + Vector3.Distance(restAt[arms[0].Joint], restAt[hand[0]])) / (OwnAnims.Upper + OwnAnims.Lower);
    }

    private static Vector3 Of(Vector4 v) => new(v.X, v.Y, v.Z);

    private int Find(string bone) => Body.IndexOf(bone) is >= 0 and var i ? i : throw new System.IO.InvalidDataException($"a body without {bone}");

    /// <summary> It has a tail to look after. </summary>
    public bool Tailed => tail.Length == 5;

    private void Forward()
    {
        foreach (var i in order)
        {
            var up = Body.Parents[i];
            var own = i == hara ? HipsLocal : Of(Body.Rest[i].Translation);
            (at[i], turn[i]) = up < 0 ? (own, Local[i]) : (at[up] + Vector3.Transform(own, turn[up]), Quaternion.Normalize(turn[up] * Local[i]));
        }
    }

    /// <summary> Turns a bone as the world has it: so far from how it rests. The bones it hangs on are done. </summary>
    private void World(int bone, Quaternion delta) => Set(bone, delta * restTurn[bone]);

    private void Set(int bone, Quaternion wanted)
    {
        var up = Body.Parents[bone];
        Local[bone] = Quaternion.Normalize(up < 0 ? wanted : Quaternion.Conjugate(turn[up]) * wanted);
        (at[bone], turn[bone]) = (up < 0 ? bone == hara ? HipsLocal : at[bone] : at[up] + Vector3.Transform(bone == hara ? HipsLocal : Of(Body.Rest[bone].Translation), turn[up]), Quaternion.Normalize(wanted));
    }

    /// <summary> The pose it was in, for trying another tail on it. </summary>
    public void Back(Quaternion[] local, Vector3 hips)
    {
        local.CopyTo(Local, 0);
        HipsLocal = hips;
        Forward();
        pelvis = Quaternion.Normalize(turn[hara] * Quaternion.Conjugate(restTurn[hara]));
    }

    // ---- the trunk and the legs ----

    private static bool Lies(in FigurePose pose) => MathF.Abs(pose.Lean) > 60f || MathF.Abs(pose.Tilt) > 60f;

    /// <summary> Where a thigh begins is this high, for a figure that has it so high: on the floor a body sits lower than its bones would have it, and on a chair as high as the game's are. </summary>
    private float Root(float y, bool onChair)
    {
        if (onChair)
            return 0.60f + (y - 0.47f) * Legs;
        ReadOnlySpan<(float From, float To)> ways = [(0f, 0.04f), (0.09f, 0.095f), (0.24f, 0.20f * MathF.Max(Legs, 0.9f)), (0.48f, ankle + 0.42f * Legs)];
        for (var i = 1; i < ways.Length; i++)
        {
            if (y < ways[i].From)
                return float.Lerp(ways[i - 1].To, ways[i].To, Math.Clamp((y - ways[i - 1].From) / (ways[i].From - ways[i - 1].From), 0f, 1f));
        }

        return ankle + (y - 0.06f) * Legs;
    }

    private static bool OnChair(in FigurePose pose, bool chair) => chair && pose.Hips.Y is > 0.38f and < 0.56f && !Lies(pose);

    /// <summary> Neither of the feet nor the seat is on anything: somebody has them. </summary>
    private static bool Carried(in FigurePose pose, in FigurePose other) => pose.Hips.Y > 0.52f && pose.Hips.Y > other.Hips.Y - 0.05f && MathF.Min(pose.FootL.Y, pose.FootR.Y) > 0.13f;

    /// <summary> The trunk, the head and the legs, for a figure beside another one or alone. <paramref name="wide"/>: how far apart the two are, times how the figures have it. </summary>
    public void Stand(in FigurePose pose, in FigurePose? other, OwnRig? with, float wide, bool chair, float breath)
    {
        OwnAnims.Joints(pose, figure);
        foreach (var i in order)
            Local[i] = Quaternion.Normalize(Body.Rest[i].Rotation);
        HipsLocal = Of(Body.Rest[hara].Translation);
        Forward();

        // Lying the whole trunk goes as one; otherwise the hips take half of a lean and the back the rest.
        var (lies, sits) = (Lies(pose), OnChair(pose, chair));
        var share = lies ? 1f : 0.5f;
        var (yaw, lean, tilt) = (pose.Yaw, pose.Lean, pose.Tilt);
        Quaternion Part(float much, float more = 0f) => OwnAnims.Turn(yaw, lean * much + more, tilt * much);
        pelvis = Part(share);
        var root = pose.Hips.Y - 0.02f;
        var high = Root(root, sits);
        if (other is { } them && with != null && Carried(pose, them))
            high = with.Root(them.Hips.Y - 0.02f, OnChair(them, chair)) + (pose.Hips.Y - them.Hips.Y) * (Legs + with.Legs) * 0.5f;
        var spot = new Vector3(pose.Hips.X * wide, lies ? pose.Hips.Y * 1.05f + 0.005f : high, pose.Hips.Z * wide + (chair ? -0.47f : 0f));
        var middle = lies ? (restAt[seat] + (restAt[legs[0].Upper] + restAt[legs[1].Upper]) * 0.5f) * 0.5f : (restAt[legs[0].Upper] + restAt[legs[1].Upper]) * 0.5f;
        var above = Body.Parents[hara];
        HipsLocal = Vector3.Transform(spot - Vector3.Transform(middle - restAt[hara], pelvis) - (above >= 0 ? at[above] : default), above >= 0 ? Quaternion.Conjugate(turn[above]) : Quaternion.Identity);
        World(hara, pelvis);
        World(seat, pelvis);
        for (var k = 0; k < 3; k++)
            World(spine[k], Part(share + (1f - share) * (k + 1) / 3f, k == 2 ? breath : 0f));
        var trunk = Part(1f);
        World(neck, trunk * About(Vector3.UnitY, pose.Look * 0.4f) * About(Vector3.UnitX, pose.Nod * 0.4f));
        World(head, trunk * About(Vector3.UnitY, pose.Look) * About(Vector3.UnitX, pose.Nod));
        Forward();

        var ahead = Vector3.Transform(Vector3.UnitZ, OwnAnims.Turn(pose.Yaw, pose.Lean, pose.Tilt));
        var aside = Vector3.Transform(Vector3.UnitX, OwnAnims.Turn(pose.Yaw, pose.Lean, pose.Tilt));
        for (var s = 0; s < 2; s++)
        {
            ref readonly var leg = ref legs[s];
            var (from, to, hint) = (figure[(int)(s == 0 ? FigureJoint.HipL : FigureJoint.HipR)], s == 0 ? pose.FootL : pose.FootR, s == 0 ? pose.KneeL : pose.KneeR);
            var goal = at[leg.Upper] + (to - from) * Legs;
            goal.Y = MathF.Max(goal.Y, to.Y < 0.13f && !Carried(pose, other ?? pose) ? 0.062f + (ankle - 0.062f) * Math.Clamp((pose.Hips.Y - 0.2f) / 0.2f, 0f, 1f) : 0.062f);
            Over(leg, goal, hint != Vector3.Zero ? hint : ahead + aside * (s == 0 ? 0.12f : -0.12f), 0.075f);
            Foot(s, pose.Yaw);
        }

        Forward();
        See(pose);
    }

    private static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f);

    /// <summary> The same, with its joint kept over the floor: turned up about the line of the limb as far as that takes. </summary>
    private void Over(in Limb limb, Vector3 goal, Vector3 toward, float least)
    {
        toward = Vector3.Normalize(toward);
        for (var i = 0; i <= 8; i++)
        {
            Bend(limb, goal, toward + Vector3.UnitY * (0.3f * i * i / 4f));
            Forward();
            if (at[limb.Joint].Y >= least)
                return;
        }
    }

    /// <summary> Bends a limb so that its end is there, or as near as it goes, with its joint toward a side. </summary>
    private void Bend(in Limb limb, Vector3 goal, Vector3 toward)
    {
        var way = goal - at[limb.Upper];
        var far = MathF.Max(way.Length(), 0.02f);
        var (least, most) = (0f, (limb.Second >= 0 ? 158f : 140f) * MathF.PI / 180f);
        for (var i = 0; i < 26; i++)
        {
            var half = (least + most) * 0.5f;
            if (End(limb, half, out _).Length() > far)
                least = half;
            else
                most = half;
        }

        var end = End(limb, least, out var joint);
        var (line, hinge) = (Vector3.Normalize(end), limb.Hinge);
        hinge = Vector3.Normalize(hinge - line * Vector3.Dot(hinge, line));

        // On which side of the line the joint is, for this axis: looked at bent, as a straight one has none.
        End(limb, 1f, out _);
        var bent = End(limb, 1f, out var out1);
        var side = Vector3.Dot(out1 - Vector3.Normalize(bent) * Vector3.Dot(out1, Vector3.Normalize(bent)), Vector3.Cross(Vector3.Normalize(bent), hinge)) >= 0f ? 1f : -1f;
        var to = way / way.Length();
        var knee = toward - to * Vector3.Dot(toward, to);
        knee = knee.LengthSquared() > 1e-6f ? Vector3.Normalize(knee) : Vector3.Normalize(Vector3.Cross(to, Vector3.UnitX + Vector3.UnitY * 0.01f));
        var turned = Vector3.Cross(knee * side, to);
        Set(limb.Upper, Quaternion.Normalize(Basis(to, turned) * Quaternion.Conjugate(Basis(line, hinge))));
        var (first, second) = Shared(limb, least);
        Local[limb.Joint] = Quaternion.Normalize(Quaternion.Normalize(Body.Rest[limb.Joint].Rotation) * Quaternion.CreateFromAxisAngle(limb.JointHinge, limb.Sign * first));
        if (limb.Second >= 0)
            Local[limb.Second] = Quaternion.Normalize(Quaternion.Normalize(Body.Rest[limb.Second].Rotation) * Quaternion.CreateFromAxisAngle(limb.SecondHinge, limb.Sign * second));
    }

    /// <summary> How a knee's two bones share a bend: the upper one a third, and nearly half of one that is all the way. </summary>
    private static (float First, float Second) Shared(in Limb limb, float bend)
    {
        if (limb.Second < 0)
            return (bend, 0f);
        var first = bend * float.Lerp(1f / 3f, 0.455f, Math.Clamp((bend - 1.4f) / 1.36f, 0f, 1f));
        return (first, bend - first);
    }

    /// <summary> Where the end of a limb is against its upper bone, bent by so much, and its joint. </summary>
    private Vector3 End(in Limb limb, float bend, out Vector3 joint)
    {
        var (first, second) = Shared(limb, bend);
        joint = Of(Body.Rest[limb.Joint].Translation);
        var t = Quaternion.Normalize(Quaternion.Normalize(Body.Rest[limb.Joint].Rotation) * Quaternion.CreateFromAxisAngle(limb.JointHinge, limb.Sign * first));
        var p = joint;
        if (limb.Second >= 0)
        {
            p += Vector3.Transform(Of(Body.Rest[limb.Second].Translation), t);
            t = Quaternion.Normalize(t * Quaternion.Normalize(Body.Rest[limb.Second].Rotation) * Quaternion.CreateFromAxisAngle(limb.SecondHinge, limb.Sign * second));
        }

        return p + Vector3.Transform(Of(Body.Rest[limb.End].Translation), t);
    }

    /// <summary> The turn that takes X to one way and Y to another across it. </summary>
    private static Quaternion Basis(Vector3 x, Vector3 y)
    {
        var z = Vector3.Cross(x, y);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f)));
    }

    /// <summary> A foot is flat under a leg that stands, goes with one that lies, and its toes never go into the floor. </summary>
    private void Foot(int s, float yaw)
    {
        var bone = foot[s];
        var shin = Vector3.Normalize(at[bone] - at[legs[s].Second]);
        var flat = OwnAnims.Turn(yaw, 0f, 0f) * restTurn[bone];
        var loose = Quaternion.Normalize(turn[Body.Parents[bone]] * Quaternion.Normalize(Body.Rest[bone].Rotation));
        var stands = Math.Clamp((-shin.Y - 0.55f) / 0.3f, 0f, 1f) * Math.Clamp((0.30f - at[bone].Y) / 0.15f, 0f, 1f);
        var way = Quaternion.Slerp(loose, Quaternion.Dot(loose, flat) < 0f ? -flat : flat, stands);
        var length = Vector3.Distance(restAt[Find(s == 0 ? "j_asi_e_l" : "j_asi_e_r")], restAt[bone]);
        for (var i = 0; i < 24; i++)
        {
            var toe = Vector3.Transform(toes[s], way);
            if (at[bone].Y + toe.Y * length >= 0.012f)
                break;

            // Stretched along the shin, as when kneeling: the short way up from the floor.
            var axis = Vector3.Cross(toe, shin.Y > -0.5f ? shin : Vector3.UnitY);
            if (axis.LengthSquared() < 1e-6f)
                break;
            way = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), 0.09f) * way);
        }

        Set(bone, way);
    }

    private void See(in FigurePose pose)
    {
        void Put(FigureJoint joint, Vector3 place) => Joints[(int)joint] = place;
        Put(FigureJoint.Hips, (at[seat] + (at[legs[0].Upper] + at[legs[1].Upper]) * 0.5f) * 0.5f);
        Put(FigureJoint.Waist, at[spine[1]]);
        Put(FigureJoint.Chest, at[spine[2]]);
        Put(FigureJoint.Neck, at[neck]);
        Put(FigureJoint.Head, at[head]);
        Put(FigureJoint.Crown, at[head] + Vector3.Transform(new Vector3(0f, 0.17f, 0.01f), Quaternion.Normalize(turn[head] * Quaternion.Conjugate(restTurn[head]))));
        for (var s = 0; s < 2; s++)
        {
            var (arm, leg) = (s == 0 ? FigureJoint.ShoulderL : FigureJoint.ShoulderR, s == 0 ? FigureJoint.HipL : FigureJoint.HipR);
            Put(arm, at[arms[s].Upper]);
            Put(arm + 1, at[arms[s].Joint]);
            Put(arm + 2, at[hand[s]]);
            Put(arm + 3, at[hand[s]] + Vector3.Transform(along[s], turn[hand[s]]) * 0.09f);
            Put(leg, at[legs[s].Upper]);
            Put(leg + 1, at[legs[s].Joint]);
            Put(leg + 2, at[foot[s]]);
            Put(leg + 3, at[foot[s]] + Vector3.Transform(toes[s], turn[foot[s]]) * 0.13f);
        }
    }

    // ---- the arms ----

    /// <summary> What a hand can be on: a line between two joints, how far it reaches round that in a figure, and in truth to the sides and to the front. </summary>
    private static readonly (FigureJoint From, FigureJoint To, float Figure, float Wide, float Deep)[] Skin =
    [
        (FigureJoint.Hips, FigureJoint.Chest, FigureTrunk, TrunkWide, TrunkDeep), (FigureJoint.Chest, FigureJoint.Neck, FigureTrunk, TrunkWide, TrunkDeep),
        (FigureJoint.Head, FigureJoint.Crown, FigureHead, HeadRound, HeadRound), (FigureJoint.HipL, FigureJoint.KneeL, FigureLeg, ThighRound, ThighRound),
        (FigureJoint.HipR, FigureJoint.KneeR, FigureLeg, ThighRound, ThighRound), (FigureJoint.KneeL, FigureJoint.FootL, FigureLeg, ShinRound, ShinRound),
        (FigureJoint.KneeR, FigureJoint.FootR, FigureLeg, ShinRound, ShinRound),
    ];

    /// <summary> Where a hand of the figure is on this body or the other one: null while it is on neither. </summary>
    private (float Off, Vector3 At, Vector3 Into)? On(Vector3 goal, OwnRig whose, bool own)
    {
        (float Off, Vector3 At, Vector3 Into)? best = null;
        var (ahead, aside) = (Vector3.Transform(Vector3.UnitZ, whose.pelvis), Vector3.Transform(Vector3.UnitX, whose.pelvis));
        foreach (var (from, to, round, wide, deep) in Skin)
        {
            var (a, b) = (whose.figure[(int)from], whose.figure[(int)to]);
            var share = Math.Clamp(Vector3.Dot(goal - a, b - a) / MathF.Max((b - a).LengthSquared(), 1e-6f), 0f, 1f);
            var out1 = goal - Vector3.Lerp(a, b, share);
            var off = out1.Length() - round + (own ? 0.02f : 0f);
            if (off > 0.075f || best is { } known && known.Off <= off)
                continue;

            var way = out1.LengthSquared() > 1e-5f ? Vector3.Normalize(out1) : ahead;
            var (x, z) = (Vector3.Dot(way, aside) / wide, Vector3.Dot(way, ahead) / deep);
            var skin = MathF.Min(1f / MathF.Sqrt(MathF.Max(x * x + z * z, 1f / (0.17f * 0.17f))), 0.17f);
            best = (off, Vector3.Lerp(whose.Joints[(int)from], whose.Joints[(int)to], share) + way * (skin * MathF.Max(whose.Legs, 0.92f) + MathF.Max(WristOver, off)), -way);
        }

        return best;
    }

    private Vector3 Free(int s, Vector3 goal)
        => at[arms[s].Upper] + (goal - figure[(int)(s == 0 ? FigureJoint.ShoulderL : FigureJoint.ShoulderR)]) * Arms;

    /// <summary> Where a hand at the groin goes: as far from between the legs as the figure has it, the way the hips are turned. </summary>
    private Vector3 ByHips(Vector3 goal, float yaw)
        => (at[legs[0].Upper] + at[legs[1].Upper]) * 0.5f
            + Vector3.Transform(goal - (figure[(int)FigureJoint.HipL] + figure[(int)FigureJoint.HipR]) * 0.5f, pelvis * Quaternion.Conjugate(OwnAnims.Turn(yaw, 0f, 0f))) * Legs;

    /// <summary> The arms and hands, once both bodies stand. </summary>
    public void Hold(in FigurePose pose, OwnRig? with, in FigurePose? other)
    {
        var trunk = OwnAnims.Turn(pose.Yaw, pose.Lean, pose.Tilt);
        var (ahead, aside, up) = (Vector3.Transform(Vector3.UnitZ, trunk), Vector3.Transform(Vector3.UnitX, trunk), Vector3.Transform(Vector3.UnitY, trunk));
        for (var s = 0; s < 2; s++)
        {
            var (goal, hint, sign) = (s == 0 ? pose.HandL : pose.HandR, s == 0 ? pose.ElbowL : pose.ElbowR, s == 0 ? pose.SignL : pose.SignR);
            var side = s == 0 ? 1f : -1f;

            // A raised arm takes its shoulder along.
            var way = Vector3.Normalize(goal - figure[(int)(s == 0 ? FigureJoint.ShoulderL : FigureJoint.ShoulderR)]);
            var (rise, front) = (Math.Clamp((Vector3.Dot(way, up) + 0.15f) / 1.1f, 0f, 1f) * 26f, Math.Clamp(Vector3.Dot(way, ahead), 0f, 1f) * 9f);
            Local[collar[s]] = Quaternion.Normalize(Body.Rest[collar[s]].Rotation);
            Forward();
            Set(collar[s], Quaternion.CreateFromAxisAngle(ahead, side * rise * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(up, -side * front * MathF.PI / 180f) * turn[collar[s]]);
            Forward();

            Vector3? into = null;
            var (curl, end) = (15f, 20f);
            var place = (s == 0 ? pose.GroinL : pose.GroinR) ? ByHips(goal, pose.Yaw) : Free(s, goal);
            (float Off, Vector3 At, Vector3 Into)? on = null;
            if (with != null && other is { } them && !sign.Made)
            {
                // Hand in hand they meet in the middle; and otherwise on whichever of the two bodies it is nearer to.
                for (var h = 0; h < 2; h++)
                {
                    var theirs = h == 0 ? them.HandL : them.HandR;
                    if (Vector3.Distance(theirs, goal) > 0.10f)
                        continue;
                    var meet = (place + with.Free(h, theirs)) * 0.5f;
                    (place, curl, end, on) = (meet - Vector3.Normalize(with.at[with.arms[h].Upper] - at[arms[s].Upper]) * 0.02f, 38f, 46f, (0f, default, default));
                }

                if (on == null)
                    on = On(goal, with, false);
                else
                    on = null;
            }

            if (curl < 30f && !sign.Made)
            {
                if (On(goal, this, true) is { } mine && (on is not { } theirs || mine.Off < theirs.Off))
                    on = mine;
                if (on is { } skin)
                    (place, into, curl, end) = (skin.At, skin.Into, 9f, 12f);
                else if (goal.Y < 0.13f)
                    (place, into, curl, end) = (place with { Y = 0.065f }, -Vector3.UnitY, 4f, 6f);
            }

            Over(arms[s], place, hint != Vector3.Zero ? hint : aside * (side * 0.7f) - ahead * 0.6f - Vector3.UnitY * 0.5f, 0.06f);

            // The helper of the shoulder takes half of the arm's turn about itself back.
            if (helper[s] >= 0)
            {
                var own = Quaternion.Normalize(Quaternion.Conjugate(Quaternion.Normalize(Body.Rest[arms[s].Upper].Rotation)) * Local[arms[s].Upper]);
                var twist = MathF.IEEERemainder(2f * MathF.Atan2(own.X, own.W), MathF.Tau);
                Local[helper[s]] = Quaternion.Normalize(Quaternion.Normalize(Body.Rest[helper[s]].Rotation) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.5f * twist));
            }

            if (sign.Made)
            {
                Sign(s, sign);
                continue;
            }

            Palm(s, into, up);
            for (var k = 0; k < 8; k++)
            {
                if (fingers[s][k] is not (>= 0 and var bone))
                    continue;
                var axis = Vector3.Transform(fingerAxis[s], Quaternion.Conjugate(restTurn[bone]));
                Local[bone] = Quaternion.Normalize(Quaternion.Normalize(Body.Rest[bone].Rotation) * Quaternion.CreateFromAxisAngle(axis, -(k % 2 == 0 ? curl : end) * MathF.PI / 180f));
            }
        }

        Forward();
        See(pose);
    }

    /// <summary> Lays the palm on what the hand is on, as far as a wrist goes. </summary>
    private void Palm(int s, Vector3? into, Vector3 up)
    {
        var bone = hand[s];
        var loose = Quaternion.Normalize(turn[Body.Parents[bone]] * Quaternion.Normalize(Body.Rest[bone].Rotation));
        if (into is not { } skin)
        {
            Set(bone, loose);
            return;
        }

        var ahead = Vector3.Transform(along[s], loose);
        ahead -= skin * Vector3.Dot(ahead, skin);
        if (ahead.LengthSquared() < 0.02f)
            ahead = up - skin * Vector3.Dot(up, skin);
        if (ahead.LengthSquared() < 1e-4f)
        {
            Set(bone, loose);
            return;
        }

        Lay(s, loose, Vector3.Normalize(ahead), skin, 65f);
    }

    /// <summary> Turns a hand so that its fingers go one way and its palm looks another across it, or as far that way as a wrist goes, in degrees from how it hangs on the arm. </summary>
    private void Lay(int s, Quaternion loose, Vector3 ahead, Vector3 looks, float most)
    {
        var own = Vector3.Normalize(palm[s] - along[s] * Vector3.Dot(palm[s], along[s]));
        var laid = Quaternion.Normalize(Basis(ahead, looks) * Quaternion.Conjugate(Basis(along[s], own)));
        most *= MathF.PI / 180f;
        var far = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(loose, laid)), 0f, 1f));
        Set(hand[s], far > most ? Quaternion.Normalize(Quaternion.Slerp(loose, Quaternion.Dot(loose, laid) < 0f ? -laid : laid, most / far)) : laid);
    }

    /// <summary> How far the joints of a finger are bent in a fist, from the knuckle, in degrees; and how far a wrist turns for a sign, which is as far as one goes. </summary>
    private static readonly float[] Fist = [78f, 96f, 48f];
    private const float SignTurn = 76f;

    /// <summary> Has a hand make its sign. </summary>
    private void Sign(int s, in HandSign sign)
    {
        var bone = hand[s];
        var ahead = Vector3.Normalize(sign.Along);
        Lay(s, Quaternion.Normalize(turn[Body.Parents[bone]] * Quaternion.Normalize(Body.Rest[bone].Rotation)), ahead, Vector3.Normalize(sign.Palm - ahead * Vector3.Dot(sign.Palm, ahead)), SignTurn);
        for (var k = 0; k < 4; k++)
        {
            var (closed, crook) = (sign.Finger(k), k == 1 ? sign.Crook : 0f);
            Close(fingers[s][2 * k], fingerAxis[s], -(closed + 0.3f * crook) * Fist[0]);
            Close(fingers[s][2 * k + 1], fingerAxis[s], -(closed + crook) * Fist[1]);
            Close(tips[s][k], fingerAxis[s], -(closed + crook) * Fist[2]);
        }

        // A thumb lies beside the hand, half over the palm: from there it goes across the fingers that are closed, or stands off.
        var (root, tip) = (thumb[s][0], thumb[s][1]);
        if (root < 0 || tip < 0)
            return;
        var (straight, inward) = (Vector3.Transform(along[s], restTurn[bone]), Vector3.Transform(palm[s], restTurn[bone]));
        var way = Vector3.Normalize(restAt[tip] - restAt[root]);
        var to = Vector3.Normalize(sign.Thumb < 0f ? straight * 0.42f + inward * 0.10f + Vector3.UnitZ * 0.90f : straight * 0.62f + inward * 0.76f - Vector3.UnitZ * 0.05f);
        var axis = Vector3.Cross(way, to);
        if (axis.LengthSquared() < 1e-6f)
            return;
        Close(root, Vector3.Normalize(axis), MathF.Abs(sign.Thumb) * MathF.Acos(Math.Clamp(Vector3.Dot(way, to), -1f, 1f)) * 180f / MathF.PI);
        Close(tip, Vector3.Normalize(Vector3.Cross(to, -Vector3.UnitZ)), MathF.Max(sign.Thumb, 0f) * 55f);
    }

    /// <summary> Turns a bone of a hand from how it rests about an axis, as the body at rest has that. </summary>
    private void Close(int bone, Vector3 axis, float degrees)
    {
        if (bone >= 0)
            Local[bone] = Quaternion.Normalize(Quaternion.Normalize(Body.Rest[bone].Rotation) * About(Vector3.Transform(axis, Quaternion.Conjugate(restTurn[bone])), degrees));
    }

    // ---- the tail ----

    /// <summary> How a tail is held all through an animation: how far up and to the side it begins, and how much each bone goes on from there, in degrees; and how far it wags. </summary>
    public readonly record struct TailWay(float Up, float Side, float Curl, float Sweep, float Wag);

    /// <summary> Puts the tail there. <paramref name="swing"/>: how far along its wag it is, in rounds. </summary>
    public void Tail(in TailWay way, float swing)
    {
        if (!Tailed)
            return;

        for (var k = 0; k < tail.Length; k++)
        {
            var side = way.Side + way.Sweep * k + way.Wag * (0.4f + 0.3f * k) * MathF.Sin(MathF.Tau * swing - 0.55f * k);
            World(tail[k], pelvis * About(Vector3.UnitY, side) * About(Vector3.UnitX, way.Up + way.Curl * k));
        }

        Forward();
    }

    /// <summary> The points of the tail now: each bone, the middle of each, and its tip. </summary>
    public void TailPoints(Span<Vector3> into)
    {
        for (var k = 0; k < 5; k++)
        {
            into[2 * k] = at[tail[k]];
            into[2 * k + 1] = k < 4 ? (at[tail[k]] + at[tail[k + 1]]) * 0.5f : at[tail[4]] + Vector3.Transform(Vector3.Transform(restAt[tail[4]] - restAt[tail[3]], Quaternion.Conjugate(restTurn[tail[4]])), turn[tail[4]]) * 0.7f;
        }
    }

    /// <summary> What of a body a tail stays clear of, as lines with how far they reach. Its own hips are left out where it begins. </summary>
    internal static readonly (FigureJoint From, FigureJoint To, float Round)[] Solid =
    [
        (FigureJoint.Hips, FigureJoint.Chest, 0.125f), (FigureJoint.Chest, FigureJoint.Neck, 0.12f), (FigureJoint.Neck, FigureJoint.Crown, HeadRound),
        (FigureJoint.HipL, FigureJoint.KneeL, ThighRound), (FigureJoint.KneeL, FigureJoint.FootL, ShinRound), (FigureJoint.FootL, FigureJoint.ToesL, 0.045f),
        (FigureJoint.HipR, FigureJoint.KneeR, ThighRound), (FigureJoint.KneeR, FigureJoint.FootR, ShinRound), (FigureJoint.FootR, FigureJoint.ToesR, 0.045f),
        (FigureJoint.ShoulderL, FigureJoint.ElbowL, ArmRound), (FigureJoint.ElbowL, FigureJoint.HandL, ArmRound), (FigureJoint.HandL, FigureJoint.FingersL, ArmRound),
        (FigureJoint.ShoulderR, FigureJoint.ElbowR, ArmRound), (FigureJoint.ElbowR, FigureJoint.HandR, ArmRound), (FigureJoint.HandR, FigureJoint.FingersR, ArmRound),
    ];
}
