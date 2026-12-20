using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> Who this character is to kiss this frame, and who it kisses. </summary>
    public Member? KissWanted, KissPartner;

    /// <summary> How far the kiss has come, 0 to 1, and how fast that changes. </summary>
    public float KissWeight, KissVelocity;

    /// <summary> How much of the kiss's face shows, 0 to 1: eyes shut and lips out, as the lips come near. </summary>
    public float KissFace;

    /// <summary> How far apart the two mouths were last, in metres; -1 while not kissing. </summary>
    public float KissGap = -1f;

    /// <summary> How long it has kissed, in seconds: the heads move a little by it. </summary>
    public float KissClock;

    /// <summary> How far its chest's real skin is before its chest bone, in metres, as last measured for a hug; 0 with none measured. </summary>
    public float HugDepth;
}

/// <summary> The kiss: two who both have it on and stand close, face to face, lean in until their lips meet, tilt their heads and shut their eyes. It goes with a hug. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How long a kiss takes to come and to go, in seconds. </summary>
    public const float KissTime = 1.0f;

    /// <summary> How far an upper body leans in for a kiss at most, how far a head turns to the other and tilts aside, and how far the neck and the head bend to bring the lips there, in degrees. </summary>
    public const float KissLeanMost = 26f, KissTurnMost = 30f, KissTilt = 13f, KissNeckMost = 14f, KissHeadMost = 18f;

    /// <summary> How near two chests have to be for a kiss with no hug, in metres: nearer than for a hug, so the bodies stay upright and the heads do it. </summary>
    public const float KissDistance = 0.38f;

    /// <summary> While they kiss the heads move a little: how far the tilt sways, in degrees, and how far the lips press to and fro, in metres on a face of usual size; and how often, in turns a second. </summary>
    public const float KissSway = 5f, KissPress = 0.008f, KissSwayHertz = 0.23f, KissPressHertz = 0.31f;

    /// <summary> How much of the way to where the lips meet a head and its neck cover by themselves, in metres on a face of usual size: the back leans for the rest. </summary>
    private const float KissHeadReach = 0.012f;

    /// <summary> On a face of usual size, in metres: how far apart the lips stay, and between which two distances apart the kiss's face comes on. </summary>
    private const float KissLips = 0.004f, KissFaceNear = 0.03f, KissFaceFar = 0.12f;

    /// <summary> How far a mouth comes up for a kiss with somebody taller, in metres on a face of usual size: the taller one bows down for the rest. </summary>
    private const float KissRise = 0.025f;

    /// <summary> Where two mouths meet, in the world: half way between them, but no higher above the lower one than its head tilts back for. </summary>
    private static Vector3 KissPoint(Vector3 a, Vector3 b, float scale)
    {
        var point = (a + b) * 0.5f;
        point.Y = MathF.Min(point.Y, MathF.Min(a.Y, b.Y) + KissRise * scale);
        return point;
    }

    /// <summary> Where the mouth is when the body has no lip bones to tell: below the eyes' height and in front of the head bone, in the model's own measure. </summary>
    private const float MouthAbove = 0.02f, MouthInFront = 0.085f;

    private static readonly string[] LipBones = ["j_f_ulip_01_l", "j_f_ulip_01_r", "j_f_dlip_01_l", "j_f_dlip_01_r"];

    private readonly Dictionary<(int, int), (float Seconds, long Step)> kissesNear = new();
    private readonly List<(float Score, Member A, Member B)> kissPairs = new();

    /// <summary> Every hand of a setup is switched off, which switches all of its touch off: the card's own switch. </summary>
    internal static bool TouchOff(CharacterSetup setup) => setup.Hands is { Count: > 0 } hands && hands.TrueForAll(static hand => hand is not { Enabled: true });

    /// <summary> A character kisses, and may be kissed: it has kisses on, and its touch is not switched off. </summary>
    private static bool Kisses(Member member) => member.Setup.Kiss && !TouchOff(member.Setup);

    /// <summary> The same for hugs. </summary>
    private static bool HugsOn(Member member) => member.Setup.Hugs && !TouchOff(member.Setup);

    /// <summary> Decides who kisses whom: two who both have kisses on, placed as for a hug, for a moment. </summary>
    private void PairKisses(List<Member> members, bool allowed, float dt)
    {
        var any = false;
        foreach (var member in members)
        {
            member.KissWanted = null;
            any |= member.KissPartner != null || member.KissWeight > 0f || member.Setup.Kiss;
        }

        if (!any)
            return;

        if (allowed)
        {
            kissPairs.Clear();
            for (var i = 0; i < members.Count; i++)
            {
                var a = members[i];
                if (!Kisses(a) || a.Emoting || !Chest(a, out var chestA, out var frontA, out _, out _))
                    continue;

                for (var j = i + 1; j < members.Count; j++)
                {
                    var b = members[j];
                    if (!Kisses(b) || b.Emoting || !MayLink(a, b) || !Chest(b, out var chestB, out var frontB, out _, out _))
                        continue;

                    var kissing = ReferenceEquals(a.KissPartner, b) && ReferenceEquals(b.KissPartner, a);
                    if (!PlacedForHug(chestA, frontA, chestB, frontB, kissing, out var distance, out _))
                        continue;

                    // In a hug the chests come together by themselves; without one the two have to stand nearer.
                    var hugged = ReferenceEquals(a.HugPartner, b) && ReferenceEquals(b.HugPartner, a) && MathF.Min(a.HugWeight, b.HugWeight) > 0.3f;
                    if (!hugged && distance >= KissDistance * (kissing ? StayFactor : 1f))
                        continue;

                    if (!kissing)
                    {
                        var key = a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);
                        var seconds = kissesNear.TryGetValue(key, out var near) && near.Step == stepCount - 1 ? near.Seconds + dt : 0f;
                        kissesNear[key] = (seconds, stepCount);
                        if (seconds < TakeAfter)
                            continue;
                    }

                    kissPairs.Add((kissing ? distance * 0.5f : distance, a, b));
                }
            }

            kissPairs.Sort(static (x, y) => x.Score.CompareTo(y.Score));
            foreach (var (_, a, b) in kissPairs)
            {
                if (a.KissWanted == null && b.KissWanted == null)
                    (a.KissWanted, b.KissWanted) = (b, a);
            }

            if (kissesNear.Count > 32)
                kissesNear.Clear();
        }

        foreach (var member in members)
        {
            if (!ReferenceEquals(member.KissPartner, member.KissWanted) && (member.KissWeight <= 0.02f || member.KissPartner == null))
            {
                if (member.KissWanted != null)
                    Note?.Invoke($"{member.Label} kisses {member.KissWanted.Label}");
                else if (member.KissPartner != null)
                    Note?.Invoke($"{member.Label} ends the kiss with {member.KissPartner.Label}");

                member.KissPartner = member.KissWanted;
                member.KissWeight = member.KissVelocity = member.KissFace = 0f;
                member.KissGap = -1f;
            }

            var other = member.KissPartner;
            var want = other != null && member.Ready && other.Ready && ReferenceEquals(member.KissWanted, other) && ReferenceEquals(other.KissPartner, member) ? 1f : 0f;
            member.KissWeight = other == null ? 0f : DeformMath.Ease(member.KissWeight, want, ref member.KissVelocity, dt, KissTime);
            if (!float.IsFinite(member.KissWeight) || (want <= 0f && member.KissWeight < 1e-3f))
                member.KissWeight = member.KissVelocity = member.KissFace = 0f;
            member.KissClock = member.KissWeight > 0f ? member.KissClock + dt : 0f;
        }
    }

    /// <summary> Where a character's mouth is, in its own model space: between its lips, or with no lip bones a little in front of the head bone. </summary>
    internal static bool MouthOf(PoseEditor editor, out Vector3 mouth, out BoneRef head, out Xform headAt)
    {
        mouth = default;
        headAt = default;
        head = editor.Find("j_kao");
        if (!head.Valid || !editor.TryGet(head, out headAt) || !headAt.IsFinite)
            return false;

        var (sum, count) = (Vector3.Zero, 0);
        foreach (var name in LipBones)
        {
            var lip = editor.Find(name);
            if (lip.Valid && editor.TryGet(lip, out var at) && at.IsFinite)
                (sum, count) = (sum + at.Pos, count + 1);
        }

        if (count == LipBones.Length)
        {
            mouth = sum / count;
        }
        else
        {
            var face = BodyFrame.OfFace(editor, BodyFrame.Of(editor));
            mouth = headAt.Pos + face.Up * MouthAbove + face.Front * MouthInFront;
        }

        return float.IsFinite(mouth.X + mouth.Y + mouth.Z);
    }

    /// <summary> How far an upper body leans in for its kiss, as a turn in its own model space: until its mouth is as near to where the two meet
    /// as its head and neck bring it the rest of the way. With the curved back of a reach. None in a hug, which brings the chests together itself. </summary>
    private Vector3 KissLean(Member member, PoseEditor editor)
    {
        var weight = member.KissWeight * (1f - Math.Clamp(member.HugWeight, 0f, 1f));
        if (weight <= 1e-4f || member.KissPartner is not { Ready: true, Editor: { } theirs } || !member.HasLeanPivot
            || !MouthOf(editor, out var mine, out _, out _) || !MouthOf(theirs, out var other, out _, out _))
            return Vector3.Zero;

        var (from, to, scale) = (editor.ToWorld(mine), theirs.ToWorld(other), FaceScale(editor));
        var spine = member.LeanSpine;
        spine.Low = 0f;

        // Too far for the back to get it there: it leans as far as it may all the same, and the lips stay apart.
        spine.For(from, KissHeadReach * scale, KissPoint(from, to, scale), out var lean, KissLeanMost);
        return float.IsFinite(lean.X + lean.Y + lean.Z) ? editor.DirectionToModel(lean) * weight : Vector3.Zero;
    }

    /// <summary> Brings the mouths of those who kiss together, after the bodies have leaned: each head turns to the other, tilts aside, and its neck and head bend until the lips all but meet. </summary>
    private bool WriteKisses(List<Member> members)
    {
        var any = false;
        foreach (var a in members)
        {
            if (a.KissPartner is not { } b || a.Id >= b.Id || !ReferenceEquals(b.KissPartner, a))
                continue;

            var weight = MathF.Min(a.KissWeight, b.KissWeight);
            if (weight <= 1e-4f || !a.Ready || !b.Ready || a.Editor is not { } ea || b.Editor is not { } eb
                || !MouthOf(ea, out _, out _, out var headA) || !MouthOf(eb, out _, out _, out var headB))
            {
                (a.KissFace, b.KissFace, a.KissGap, b.KissGap) = (0f, 0f, -1f, -1f);
                continue;
            }

            var toward = eb.ToWorld(headB.Pos) - ea.ToWorld(headA.Pos);
            if (toward.LengthSquared() < 1e-6f)
                continue;

            toward = Vector3.Normalize(toward);

            // Only two who face each other: with a head beside or past the other one, as bodies bent some other way have it, the heads are left alone.
            var (frontA, frontB) = (ea.DirectionToWorld(BodyFrame.OfFace(ea, BodyFrame.Of(ea)).Front), eb.DirectionToWorld(BodyFrame.OfFace(eb, BodyFrame.Of(eb)).Front));
            weight *= DeformMath.SmoothStep(0.2f, 0.6f, Vector3.Dot(Vector3.Normalize(frontA), toward)) * DeformMath.SmoothStep(0.2f, 0.6f, -Vector3.Dot(Vector3.Normalize(frontB), toward));
            if (weight <= 1e-4f)
            {
                (a.KissFace, b.KissFace, a.KissGap, b.KissGap) = (0f, 0f, -1f, -1f);
                continue;
            }

            var sway = KissSway * MathF.Sin(2f * MathF.PI * KissSwayHertz * a.KissClock);
            FaceTo(ea, toward, weight, sway);
            FaceTo(eb, -toward, weight, sway);

            // Both mouths as they are now, turned: each goes half the way, the lips a little apart.
            if (!MouthOf(ea, out var mouthA, out _, out _) || !MouthOf(eb, out var mouthB, out _, out _))
                continue;

            var (wa, wb) = (ea.ToWorld(mouthA), eb.ToWorld(mouthB));
            var apart = KissLips * 0.5f * (FaceScale(ea) + FaceScale(eb));
            var mid = KissPoint(wa, wb, apart / KissLips) + toward * (apart / KissLips * KissPress * weight * MathF.Sin(2f * MathF.PI * KissPressHertz * a.KissClock + 1f));
            MouthTo(ea, Vector3.Lerp(wa, mid - toward * apart * 0.5f, weight));
            MouthTo(eb, Vector3.Lerp(wb, mid + toward * apart * 0.5f, weight));

            var gap = MouthOf(ea, out mouthA, out _, out _) && MouthOf(eb, out mouthB, out _, out _) ? Vector3.Distance(ea.ToWorld(mouthA), eb.ToWorld(mouthB)) : float.MaxValue;
            var scale = 0.5f * (FaceScale(ea) + FaceScale(eb));
            var face = DeformMath.SmoothStep(0.25f, 0.85f, weight) * (1f - DeformMath.SmoothStep(KissFaceNear * scale, KissFaceFar * scale, gap));
            (a.KissFace, b.KissFace, a.KissGap, b.KissGap) = (face, face, gap, gap);
            a.GiveMoved = b.GiveMoved = true;
            any = true;
        }

        return any;
    }

    /// <summary> Turns a head toward a direction in the world, as far as the kiss has come, and tilts it over to its own side so two noses pass. </summary>
    private static void FaceTo(PoseEditor editor, Vector3 toward, float weight, float sway)
    {
        var head = editor.Find("j_kao");
        if (!head.Valid || !editor.TryGet(head, out var at))
            return;

        var forward = BodyFrame.OfFace(editor, BodyFrame.Of(editor)).Front;
        var wanted = editor.DirectionToModel(toward);
        var axis = Vector3.Cross(forward, wanted);
        var turn = Quaternion.Identity;
        if (axis.LengthSquared() > 1e-10f)
        {
            var angle = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(forward), Vector3.Normalize(wanted)), -1f, 1f));
            turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Min(angle, KissTurnMost * DeformMath.RadiansPerDegree) * weight);
        }

        var tilt = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Transform(forward, turn)), (KissTilt + sway) * DeformMath.RadiansPerDegree * weight);
        editor.MoveSubtree(head, at.Pos, at.Pos, Quaternion.Normalize(tilt * turn), includeSelf: true, exclude: BoneRef.None);
    }

    /// <summary> Brings a mouth to a point in the world with the neck and the head, as an arm reaches with two bones: the head bends on the neck until the mouth is as far from the neck's root as the point is, then the neck turns it there. </summary>
    private static void MouthTo(PoseEditor editor, Vector3 point)
    {
        var neck = editor.Find("j_kubi");
        if (!MouthOf(editor, out var mouth, out var head, out var headAt) || !neck.Valid || !editor.TryGet(neck, out var neckAt))
            return;

        var target = editor.ToModel(point);
        var (upper, lower) = (headAt.Pos - neckAt.Pos, mouth - headAt.Pos);
        var (l1, l2) = (upper.Length(), lower.Length());
        if (l1 > 1e-4f && l2 > 1e-4f)
        {
            var reach = Math.Clamp(Vector3.Distance(target, neckAt.Pos), MathF.Abs(l1 - l2) + 1e-4f, l1 + l2 - 1e-4f);
            var now = MathF.Acos(Math.Clamp(Vector3.Dot(-upper / l1, lower / l2), -1f, 1f));
            var wanted = MathF.Acos(Math.Clamp((l1 * l1 + l2 * l2 - reach * reach) / (2f * l1 * l2), -1f, 1f));
            var axis = Vector3.Cross(-upper, lower);
            if (axis.LengthSquared() > 1e-10f)
            {
                var most = KissHeadMost * DeformMath.RadiansPerDegree;
                var bend = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), Math.Clamp(wanted - now, -most, most));
                editor.MoveSubtree(head, headAt.Pos, headAt.Pos, bend, includeSelf: true, exclude: BoneRef.None);
            }
        }

        if (!MouthOf(editor, out mouth, out _, out _))
            return;

        var (u, v) = (mouth - neckAt.Pos, target - neckAt.Pos);
        var about = Vector3.Cross(u, v);
        if (about.LengthSquared() < 1e-10f || u.LengthSquared() < 1e-8f || v.LengthSquared() < 1e-8f)
            return;

        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(u), Vector3.Normalize(v)), -1f, 1f));
        var swing = Quaternion.CreateFromAxisAngle(Vector3.Normalize(about), MathF.Min(angle, KissNeckMost * DeformMath.RadiansPerDegree));
        editor.MoveSubtree(neck, neckAt.Pos, neckAt.Pos, swing, includeSelf: true, exclude: BoneRef.None);
    }
}
