using System;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Anims;

/// <summary> Where one foot is in a step, as the game has it, seen from the spot of whoever walks. </summary>
internal struct Stride
{
    /// <summary> The ankle, in metres: over the ground from the spot, and up from where it is as the body stands at rest. </summary>
    public Vector3 At;

    /// <summary> How the foot tips on the ground; which way its toes and the knee cap point, about the upright from the front of the body; and how the toes bend. </summary>
    public Quaternion Tips, ToesOut, KneeOut, Toes;
}

/// <summary> The steps of whoever really walks, out of the game's own pose under an animation: walking, running or sideways, as the game has it.
/// Whoever carries somebody in the animation takes them over (<see cref="AnimPose"/>). See once a frame, before anybody is laid. </summary>
internal sealed class Strides
{
    /// <summary> Faster than the first over the ground, in metres a second, somebody walks, and slower than the second they stand. </summary>
    private const float SetsOff = 0.8f, Stands = 0.3f;

    /// <summary> How long the speed is evened out over, in seconds: a place that comes over the net jumps a little. </summary>
    private const float Evens = 0.05f;

    /// <summary> With the lower ankle this much further up than at rest nobody is on the ground, and with the hips so low over it they swim or lie:
    /// as shares of the height of the hips at rest. </summary>
    private const float InAir = 0.4f, Upright = 0.6f;

    /// <summary> As far as this the hips turn aside in the game's own steps to the side, as a cosine; further only an emote has them. </summary>
    private const float Straight = -0.2f;

    /// <summary> How long the way the hips face is evened out over, in seconds: they swing with every step, by no more than the angle (as a cosine). Further off they turn. </summary>
    private const float Swings = 1f, Turns = 0.15f, SwingMost = 0.9f;

    private static readonly string[] Names = ["j_asi_a_l", "j_asi_d_l", "j_asi_e_l", "j_asi_a_r", "j_asi_d_r", "j_asi_e_r"];

    private readonly BoneRef[] bones = new BoneRef[Names.Length];
    private readonly Xform[] rest = new Xform[Names.Length];
    private readonly Stride[] sides = new Stride[2];
    private PoseEditor? boundTo;
    private int boundRig;
    private bool whole, moves, over = true;
    private Vector3 was = new(float.NaN);
    private Vector2 faces;
    private float speed, went;

    /// <summary> They walk on their own feet now. </summary>
    public bool Walks { get; private set; }

    /// <summary> The middle between their hip joints, from their spot, in metres. </summary>
    public Vector3 Middle { get; private set; }

    /// <summary> Which way the hips face, in radians to the left of the body: going to the side the game turns them that way. </summary>
    public float Faces { get; private set; }

    /// <summary> How much higher the ground of whoever walks is than that of the one to be laid next, in metres. Said before each. </summary>
    public float Floor { get; set; }

    /// <summary> The left foot (0) or the right one (1). </summary>
    public ref readonly Stride Of(int side) => ref sides[side];

    /// <summary> Nobody walks, and nobody was seen. </summary>
    public void Forget() => (Walks, moves, over, speed, went, was, faces) = (false, false, true, 0f, 0f, new Vector3(float.NaN), Vector2.Zero);

    public void See(PoseEditor? walker, float dt)
    {
        if (walker is not { Ready: true } || !Bind(walker))
        {
            Forget();
            return;
        }

        var place = walker.GameRootPosition;
        if (dt > 0f && float.IsFinite(dt))
        {
            var pace = new Vector2(place.X - was.X, place.Z - was.Z).Length() / dt;
            // A leap is a teleport, or a body that is drawn anew.
            if (pace <= MoveWatch.Jump)
                speed += (pace - speed) * (1f - MathF.Exp(-MathF.Min(dt, 0.25f) / Evens));
            was = place;
        }

        moves = speed > (moves ? Stands : SetsOff);
        went = moves ? MathF.Min(went + (dt > 0f ? dt : 0f), Swings) : 0f;

        // Once they stand it is still read, for legs that are on their way back: the game has them stand in the same moment. What it has them do after that is no step of theirs.
        var steps = (moves || !over) && Read(walker, MathF.Abs(walker.RootScale.Y), dt);
        (over, Walks) = (!moves && !steps, moves && steps);
    }

    /// <summary> Takes the steps from the pose; false when that is not somebody on their feet who faces the way their body does, or not whole: then the last ones stay. </summary>
    private bool Read(PoseEditor walker, float size, float dt)
    {
        Span<Xform> now = stackalloc Xform[Names.Length];
        for (var i = 0; i < now.Length; i++)
        {
            if (!walker.TryGet(bones[i], out now[i]))
                return false;
        }

        var middle = 0.5f * (now[0].Pos + now[3].Pos);
        var high = 0.5f * (rest[0].Pos.Y + rest[3].Pos.Y);
        var up = MathF.Min(now[1].Pos.Y - rest[1].Pos.Y, now[4].Pos.Y - rest[4].Pos.Y);
        var across = now[0].Pos - now[3].Pos;
        if (!(up < InAir * high && middle.Y - up > Upright * high) || !(across.X > Straight * across.Length()) || new Vector2(across.X, across.Z).LengthSquared() < 1e-6f)
            return false;

        Middle = middle * size;
        var front = Vector2.Normalize(new Vector2(-across.Z, across.X));
        var evens = Vector2.Dot(front, faces) < SwingMost * faces.Length() ? Turns : MathF.Max(went, Turns);
        faces += (front - faces) * (faces == Vector2.Zero ? 1f : 1f - MathF.Exp(-Math.Clamp(dt, 0f, 0.25f) / evens));
        Faces = MathF.Atan2(faces.X, faces.Y);
        for (var side = 0; side < 2; side++)
        {
            var (thigh, foot, toes) = (3 * side, 3 * side + 1, 3 * side + 2);
            var turned = Quaternion.Normalize(now[foot].Rot * Quaternion.Conjugate(rest[foot].Rot));
            var about = About(turned);
            var cap = Vector3.Transform(Vector3.UnitZ, now[thigh].Rot * Quaternion.Conjugate(rest[thigh].Rot));
            sides[side] = new Stride
            {
                At = (now[foot].Pos - new Vector3(0f, rest[foot].Pos.Y, 0f)) * size,
                Tips = Quaternion.Normalize(turned * Quaternion.Conjugate(about)),
                ToesOut = about,
                KneeOut = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(cap.X, cap.Z)),
                Toes = Quaternion.Normalize(Quaternion.Conjugate(Quaternion.Conjugate(rest[foot].Rot) * rest[toes].Rot) * Quaternion.Conjugate(now[foot].Rot) * now[toes].Rot),
            };
        }

        return true;
    }

    private bool Bind(PoseEditor editor)
    {
        if (ReferenceEquals(boundTo, editor) && boundRig == editor.Rigs)
            return whole;

        Forget();
        (boundTo, boundRig, whole) = (editor, editor.Rigs, true);
        for (var i = 0; i < Names.Length; i++)
        {
            bones[i] = editor.Find(Names[i]);
            whole &= bones[i] is { Valid: true, Partial: 0 } && AtRest(editor, bones[i], out rest[i]);
        }

        return whole;
    }

    /// <summary> Where a bone of the main skeleton is on the body at rest, and how it is turned there. </summary>
    private static bool AtRest(PoseEditor editor, BoneRef bone, out Xform value)
    {
        value = new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One);
        for (var guard = 0; bone.Valid && guard < 64; guard++)
        {
            if (!editor.TryGetRestLocal(bone, out var on))
                return false;
            value = Hangs.Under(on with { Rot = Quaternion.Normalize(on.Rot) }, value);
            bone = editor.ParentOf(bone);
        }

        return value.IsFinite;
    }

    /// <summary> What a turn turns about the upright, as it was done first. </summary>
    private static Quaternion About(Quaternion turn)
    {
        var about = new Quaternion(0f, turn.Y, 0f, turn.W);
        return about.LengthSquared() > 1e-6f ? Quaternion.Normalize(about) : Quaternion.Identity;
    }
}
