using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Puts the face an animation brings itself on one body, right after the body was laid (<see cref="AnimPose"/>). What Entwine does to a face goes on top of it, and nothing snaps:
/// whenever something else is asked of the face, what was shown fades over into that. </summary>
internal sealed class FacePose
{
    /// <summary> How long the face takes from one thing to the next, in seconds: lips that come in later than this miss the first word. </summary>
    public const float BlendSeconds = 0.15f;

    /// <summary> A face that was away for longer than this shows what it does by then at once. </summary>
    private const float Away = 0.25f;

    /// <summary> The bone a face is known by: the jaw. </summary>
    public const string Known = "j_f_ago";

    private sealed class Bone
    {
        public BoneRef At;
        public int Parent = -1;
        public bool Mouth;

        /// <summary> This frame: as the game has it, against the one it hangs on too, and what is asked of it. </summary>
        public Xform Now, Local;
        public FaceChange Goal;
        public bool Said;

        /// <summary> How much larger it and what hangs on it became. </summary>
        public Vector3 Grew;

        /// <summary> What it was shown as last, off from what the game had, and when something else was asked. </summary>
        public FaceChange Last = Nothing, From = Nothing;
    }

    private static readonly FaceChange Nothing = new(Quaternion.Identity, Vector3.Zero, Vector3.One);

    private PoseEditor? boundTo;
    private int boundRig = -1;
    private Bone[] bones = [];
    private readonly Dictionary<string, int> byName = new(StringComparer.Ordinal);

    private FacePiece? face, lips;
    private int[] faceAt = [], lipsAt = [];
    private FaceChange[] sampled = [];
    private float time, age = BlendSeconds, gone = float.MaxValue;

    /// <summary> Something of it is on the face, if only on the way back. </summary>
    public bool Shows => face != null || lips != null || age < BlendSeconds;

    /// <summary> Time goes by, whether the body is there or not. Once a frame, before <see cref="Lay"/>. </summary>
    public void Pass(float dt) => (age, gone) = (MathF.Min(age + dt, BlendSeconds), MathF.Min(gone + dt, 1e6f));

    /// <summary> Forgets everything at once: the face is the game's again. </summary>
    public void Drop()
    {
        (face, lips, age, gone, boundTo) = (null, null, BlendSeconds, float.MaxValue, null);
        foreach (var bone in bones)
            bone.Last = Nothing;
    }

    /// <summary> Lays the face on at a moment of the animation, or takes it back (null). "share" is how much of it there is beside what Entwine does to the face, and "mouth" the same for the mouth
    /// alone. </summary>
    public void Lay(PoseEditor editor, FaceMotion? motion, float at, float share, float mouth)
    {
        var (nowFace, nowLips) = (motion?.At(at, lips: false), motion?.At(at, lips: true));
        if (!Shows && nowFace == null && nowLips == null || !editor.Ready || !Bind(editor))
            return;

        // Another face, or the same from its beginning: it goes there from how it is shown.
        if (!ReferenceEquals(nowFace, face) || !ReferenceEquals(nowLips, lips) || (nowFace ?? nowLips) != null && at < time - 0.05f)
        {
            // Away meanwhile with something on it: nobody saw that, so it is there at once. With nothing on it, it comes in from the game's own face.
            age = gone > Away && (face ?? lips) != null ? BlendSeconds : 0f;
            foreach (var bone in bones)
                bone.From = gone > Away ? Nothing : bone.Last;
            if (!ReferenceEquals(nowFace, face))
                faceAt = Places(nowFace);
            if (!ReferenceEquals(nowLips, lips))
                lipsAt = Places(nowLips);
            (face, lips) = (nowFace, nowLips);
        }

        (time, gone) = (at, 0f);
        if (!Shows)
            return;

        foreach (var bone in bones)
        {
            if (!editor.TryGet(bone.At, out bone.Now))
                return;
            bone.Local = bone.Parent < 0 ? bone.Now : Against(bones[bone.Parent].Now, bone.Now);
            bone.Said = false;
        }

        Say(face, faceAt);
        Say(lips, lipsAt);

        var left = 1f - age / BlendSeconds;
        left = left * left * (3f - 2f * left);
        for (var i = 0; i < bones.Length; i++)
        {
            var bone = bones[i];
            bone.Grew = Vector3.One;
            if (bone.Parent < 0)
                continue;

            var on = bones[bone.Parent];
            var to = Nothing;
            if (bone.Said)
            {
                // Kept as how far the bone goes: shown by half it goes half as far. A head drawn larger has its bones as much further apart.
                var by = Math.Clamp(bone.Mouth ? MathF.Min(share, mouth) : share, 0f, 1f);
                var size = on.Now.Scale / Vector3.Max(on.Grew, new Vector3(0.01f));
                var away = Vector3.Transform(bone.Local.Pos, bone.Goal.Turn) + bone.Goal.Shift * Math.Clamp((size.X + size.Y + size.Z) / 3f, 0.3f, 3f) - bone.Local.Pos;
                to = Between(Nothing, bone.Goal with { Shift = away }, by);
            }

            if (left > 0f)
                to = Between(to, bone.From, left);
            bone.Grew = on.Grew * to.Size;
            var now = new Xform(on.Now.Pos + Vector3.Transform(bone.Local.Pos + to.Shift, on.Now.Rot), Quaternion.Normalize(on.Now.Rot * to.Turn * bone.Local.Rot), bone.Now.Scale * bone.Grew);
            if (!now.IsFinite)
                return;
            bone.Last = to;
            if ((now.Pos - bone.Now.Pos).LengthSquared() > 1e-14f || MathF.Abs(Quaternion.Dot(now.Rot, bone.Now.Rot)) < 1f - 1e-7f || (now.Scale - bone.Now.Scale).LengthSquared() > 1e-10f)
                editor.Set(bone.At, now);
            bone.Now = now;
        }
    }

    private static FaceChange Between(in FaceChange a, in FaceChange b, float part)
        => new(Quaternion.Normalize(Quaternion.Slerp(a.Turn, b.Turn, part)), Vector3.Lerp(a.Shift, b.Shift, part), Vector3.Lerp(a.Size, b.Size, part));

    private void Say(FacePiece? piece, int[] places)
    {
        if (piece == null)
            return;
        if (sampled.Length < places.Length)
            sampled = new FaceChange[places.Length];
        piece.Sample(time, sampled);
        for (var k = 0; k < places.Length; k++)
        {
            if (places[k] < 0)
                continue;
            var bone = bones[places[k]];
            (bone.Goal, bone.Said) = (bone.Said && piece.OnTop ? sampled[k].After(bone.Goal) : sampled[k], true);
        }
    }

    private int[] Places(FacePiece? piece)
        => piece == null ? [] : Array.ConvertAll(piece.Bones, name => name.Length > 0 && byName.TryGetValue(name, out var at) && bones[at].Parent >= 0 ? at : -1);

    private static Xform Against(in Xform on, in Xform bone)
    {
        var back = Quaternion.Conjugate(on.Rot);
        return new Xform(Vector3.Transform(bone.Pos - on.Pos, back), Quaternion.Normalize(back * bone.Rot), bone.Scale);
    }

    /// <summary> Finds the bones of the face, once for each skeleton: those of the part that has the jaw. A bone comes after the one it hangs on. </summary>
    private bool Bind(PoseEditor editor)
    {
        if (ReferenceEquals(editor, boundTo) && boundRig == editor.Rigs)
            return bones.Length > 0;
        if (AnimPose.FaceOf(editor) is not ({ } made, var partial))
            return false;

        (boundTo, boundRig) = (editor, editor.Rigs);
        byName.Clear();
        bones = new Bone[made.Names.Length];
        for (var i = 0; i < bones.Length; i++)
        {
            bones[i] = new Bone { At = new BoneRef(partial, i), Parent = made.Parents[i], Mouth = LinkEngine.IsMouthBone(made.Names[i]) };
            byName.TryAdd(made.Names[i], i);
        }

        (faceAt, lipsAt, age) = (Places(face), Places(lips), BlendSeconds);
        return bones.Length > 0;
    }
}
