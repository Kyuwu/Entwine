using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> Its throat and chest as a kiss keeps out of them: round shapes down the front from the neck, their middles on the chest bone, and how big each is, in metres. </summary>
    public readonly Vector3[] KissRoundAt = new Vector3[KissRounds.Length];
    public readonly float[] KissRoundSize = new float[KissRounds.Length];

    /// <summary> How many of those are known, the step they were last measured in, and by which skin. </summary>
    public int KissRoundCount;
    public long KissRoundStep = -1;
    public WholeSkin? KissRoundSkin;

    /// <summary> How long ago one of them was measured last, in seconds, and which is next. </summary>
    public float KissRoundAge;
    public int KissRoundNext;

    /// <summary> How its back, neck and head bend for the kiss, as worked out for both this step before the backs lean; the way along the ground to the other then; and
    /// how far apart the lips stay all the same, in metres on a face of usual size. </summary>
    public KissBend KissBends;

    /// <summary> The same as the search has it, to go on from; and while the two go over to another way of standing for it, how far they were from that, and how long ago. </summary>
    public KissBend KissAnswer, KissOff;
    public float KissOffAge;
    public Vector3 KissWay;
    public float KissLeft;

    /// <summary> How far past what a body does at the most the kiss asks it to bend, in degrees. </summary>
    public float KissStrain;
    public long KissBendStep = -1;
    public Member? KissBendWith;

    /// <summary> How it bent for the kiss last, its back and then its neck and head, and the way to the other then, in the world and in its own model space: what it comes back from as
    /// the kiss ends, whatever the other does meanwhile and however it turns itself. </summary>
    public KissBend KissBent, KissHeadBent;
    public Vector3 KissBentWay, KissBentIn;

    /// <summary> How long the other of its kiss has not been drawn, in seconds: it is waited for a moment. </summary>
    public float KissAway;

    /// <summary> How far its mouth went the last bit, in its own model space, and the steps in which that and its head's bend were last worked out. </summary>
    public Vector3 KissMouthWent;
    public long KissMouthStep = -1, KissHeadStep = -1;

    /// <summary> For the first of two who kiss: how far apart the two stand along the ground, how fast that grows, taken up softly, and the step it was last looked at in. </summary>
    public float KissApart, KissApartPace;
    public long KissApartStep = -1;

    /// <summary> How far its back has come of what the kiss asks of it, 0 to 1, the most so far: the head waits for it, or the neck would stretch first. </summary>
    public float KissBackCame;

    /// <summary> For the first of two who kiss: how well their heads face each other, taken up softly, the step that was last worked out in, and
    /// whether the log was told this kiss that the heads were let go of for it. </summary>
    public float KissFacing;
    public long KissFacingStep = -1;
    public bool KissFacingSaid;
}

/// <summary> What the kiss's arithmetic (<see cref="KissSolve"/>) is given: two bodies in the plane between them, with their chests and throats by the real skin where there is one. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> On a face of usual size, in metres: how far below the lips the chin is, and how far behind them. </summary>
    private const float KissChin = 0.042f, KissChinBack = 0.004f;

    /// <summary> How round a throat and a chest are, as radii in metres on a body of usual size; with no real skin, how far a throat stands before the spine. </summary>
    private const float KissThroatRound = 0.045f, KissChestRound = 0.075f, KissThroat = 0.05f;

    /// <summary> How far to either side of the middle a throat and a chest are measured, and how far above and below each height, in metres on a body of usual size; and how slowly
    /// a new measure is taken up, in seconds: on the chest bone it hardly changes, and a breast that jiggles is nothing for a whole back to follow. </summary>
    private const float KissAside = 0.035f, KissBand = 0.02f, KissRoundTime = 1.5f, KissRoundAgain = 0.05f;

    /// <summary> How long how well two heads face each other takes to follow, in seconds; and how long two take to go over to another way of standing for their kiss. </summary>
    private const float KissFacingTime = 0.12f, KissChangeTime = 0.9f;

    /// <summary> Bowed further than this for a hand on a thing, in radians, a chest hangs and is not measured anew: it is known from when the body stood. </summary>
    private const float KissBowed = 0.12f;

    /// <summary> Whose front points further aside than this from the way to the other (a cosine, about 80 degrees) has the other beside or behind it: no kiss bends a body that way. </summary>
    private const float KissAhead = 0.17f;

    /// <summary> The spine a chest is measured from, lowest first. </summary>
    private static readonly string[] KissSpine = ["j_sebo_b", "j_sebo_c", "j_kubi"];

    /// <summary> Measures a body's throat and chest for a kiss: all of it the first time and when its clothes change, then one height a step, taken up slowly. </summary>
    private void MeasureKissRounds(Member member, PoseEditor editor, float dt)
    {
        if (member.KissRoundStep == stepCount)
            return;

        var skin = TouchOf(member)?.Skin;
        var goes = member.KissRoundStep == stepCount - 1 && member.KissRoundCount == KissRounds.Length && ReferenceEquals(member.KissRoundSkin, skin);
        (member.KissRoundStep, member.KissRoundSkin) = (stepCount, skin);
        member.KissRoundAge += MathF.Max(dt, 0f);
        if (goes && (member.KissRoundAge < KissRoundAgain || member.StanceBow > KissBowed))
            return;

        if (!ChestBone(editor, out var bone) || !NeckRoot(editor, out var neck) || ChestFront(editor) is var front && front == Vector3.Zero)
        {
            member.KissRoundCount = 0;
            return;
        }

        var back = Quaternion.Conjugate(Quaternion.Normalize(bone.Rot));
        var chest = MathF.Min(BreastsHigh(editor, editor.ToWorld(bone.Pos).Y), neck.Y - 0.06f * editor.WorldPerModel);
        var share = goes ? 1f - MathF.Exp(-member.KissRoundAge * KissRounds.Length / KissRoundTime) : 1f;
        (member.KissRoundAge, member.KissRoundNext) = (0f, (member.KissRoundNext + 1) % KissRounds.Length);
        for (var i = 0; i < KissRounds.Length; i++)
        {
            if (goes && i != member.KissRoundNext)
                continue;

            var down = i / (float)(KissRounds.Length - 1);
            var size = (KissThroatRound + (KissChestRound - KissThroatRound) * down) * editor.WorldPerModel;
            if (!KissSkinAhead(member, editor, bone, neck.Y + (chest - neck.Y) * down, neck.Y, chest, front, i == KissRounds.Length - 1, out var inside, out var ahead))
            {
                if (goes)
                    continue;
                member.KissRoundCount = 0;
                return;
            }

            var at = Vector3.Transform(editor.ToModel(inside + front * (ahead - size)) - bone.Pos, back);
            (member.KissRoundAt[i], member.KissRoundSize[i]) = (goes ? Vector3.Lerp(member.KissRoundAt[i], at, share) : at, size);
        }

        member.KissRoundCount = KissRounds.Length;
    }

    /// <summary> Which way a chest faces along the ground, as its own bone is turned: a body that stands on one leg has its chest turned from where it looks as a whole. </summary>
    private static Vector3 ChestFront(PoseEditor editor)
    {
        foreach (var name in (ReadOnlySpan<string>)["j_sebo_c", "j_sebo_b"])
        {
            var bone = editor.Find(name);
            if (bone.Valid && editor.TryGet(bone, out var now) && editor.TryGetRestModelTurn(bone, out var rest)
                && LevelWay(editor.DirectionToWorld(Vector3.Transform(Vector3.UnitZ, Quaternion.Normalize(now.Rot) * Quaternion.Inverse(rest)))) is var front && front != Vector3.Zero)
                return front;
        }

        return LevelWay(editor.DirectionToWorld(Vector3.UnitZ));
    }

    /// <summary> How far a body's skin is before its spine at a height, a little to either side counted, and at the breasts as wide as they are. By the real skin where it was read,
    /// else by the guess from its chest bones, rounding off to its throat at the neck as a breast's top does. </summary>
    private bool KissSkinAhead(Member member, PoseEditor editor, Xform bone, float height, float neck, float chest, Vector3 front, bool breasts, out Vector3 inside, out float ahead)
    {
        ahead = 0f;
        if (!SpineAt(editor, height, out inside))
            return false;

        if (TouchOf(member) != null && RealSkinAhead(member, inside, front, breasts ? BreastsWide(editor, inside, front) : KissAside, KissBand, out ahead))
            return true;

        var t = neck > chest + 1e-3f ? Math.Clamp((height - chest) / (neck - chest), 0f, 1f) : 0f;
        var throat = KissThroat * editor.WorldPerModel;
        ahead = throat + MathF.Max(ChestDepth(editor, bone.Pos) - throat, 0f) * MathF.Sqrt(1f - t * t);
        return true;
    }

    /// <summary> How far to either side of a point in the spine a body's breasts reach, in metres on a body of usual size. </summary>
    private static float BreastsWide(PoseEditor editor, Vector3 inside, Vector3 front)
    {
        var (side, wide) = (Vector3.Cross(Vector3.UnitY, front), 0f);
        foreach (var name in ChestBones)
        {
            if (BodyFrame.At(editor, name, out var at))
                wide = MathF.Max(wide, MathF.Abs(Vector3.Dot(editor.ToWorld(at) - inside, side)));
        }

        return Math.Clamp(wide / MathF.Max(editor.WorldPerModel, 1e-4f), KissAside, 0.12f);
    }

    /// <summary> A body in the plane of a kiss, seen from a point in the world, <paramref name="way"/> along the ground toward the other: as it is right now, or with <paramref name="legs"/> as it
    /// will stand in the kiss: moved so by its legs, leaned by its hug, its head turned to the other, no longer bowed for a hand on a thing. False without a mouth or a neck. </summary>
    private bool KissBodyOf(Member member, PoseEditor editor, Vector3 origin, Vector3 way, Vector3? legs, out KissBody body)
    {
        body = default;
        if (!MouthOf(editor, out var mouth, out _, out var head) || !BodyFrame.At(editor, "j_kubi", out var neck))
            return false;

        var turn = Quaternion.Identity;
        if (legs != null)
        {
            HugLeaned(member, editor, Vector3.Zero, out turn);
            body.Leaned = 2f * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), Vector3.Cross(Vector3.UnitY, way)), turn.W);
            turn = Quaternion.Normalize(Quaternion.Conjugate(member.StanceTurn) * turn);
        }

        Vector2 In(Vector3 world)
        {
            var from = (legs is { } moved ? member.Unmoved(HugLeaned(member, editor, world, out _)) + moved : world) - origin;
            return new Vector2(Vector3.Dot(from, way), from.Y);
        }

        // The head turns to the other before it bends, so the mouth is where that brings it.
        var face = BodyFrame.OfFace(editor, BodyFrame.Of(editor));
        var (front, crown) = (Vector3.Normalize(editor.DirectionToWorld(face.Front)), Vector3.Normalize(editor.DirectionToWorld(face.Up)));
        var (lips, skull) = (editor.ToWorld(mouth), editor.ToWorld(head.Pos));
        if (legs != null && TurnsTo(editor, way) is var aside && MathF.Abs(aside) > 1e-3f)
        {
            var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, aside);
            (front, crown, lips) = (Vector3.Transform(front, turned), Vector3.Transform(crown, turned), skull + Vector3.Transform(lips - skull, turned));
        }

        body.Size = FaceScale(editor) * editor.WorldPerModel;
        (body.Neck, body.Head, body.Mouth) = (In(editor.ToWorld(neck)), In(skull), In(lips));
        body.Chin = In(lips - crown * (KissChin * body.Size) - front * (KissChinBack * body.Size));
        front = Vector3.Transform(front, turn);
        body.Look = MathF.Atan2(front.Y, MathF.Max(MathF.Sqrt(front.X * front.X + front.Z * front.Z), 0.05f));

        if (legs != null)
        {
            for (var i = 0; i < LeanSpine.Bones.Length; i++)
            {
                var bone = LeanBone(editor, member, i);
                if (!bone.Valid || !editor.TryGet(bone, out var at))
                {
                    if (i == 0)
                        break;
                    continue;
                }

                var here = In(editor.ToWorld(at.Pos));
                if (body.Bones == 0)
                    body.A = here;
                else if (body.Bones == 1)
                    body.B = here;
                else
                    body.C = here;
                body.Bones++;
            }
        }

        if (member.KissRoundCount > 0 && ChestBone(editor, out var chest))
        {
            var turned = Quaternion.Normalize(chest.Rot);
            for (var i = 0; i < member.KissRoundCount; i++)
                body.Chest[i] = new Vector3(In(editor.ToWorld(chest.Pos + Vector3.Transform(member.KissRoundAt[i], turned))), member.KissRoundSize[i]);
            body.Rounds = member.KissRoundCount;
        }

        return float.IsFinite(body.Look + body.Size + body.Neck.X + body.Neck.Y + body.Head.X + body.Head.Y + body.Mouth.X + body.Mouth.Y);
    }

    /// <summary> For the offline checks: the last two bodies a kiss was worked out for. </summary>
    internal (KissBody One, KissBody Two) KissSeen;

    /// <summary> For the offline checks: two bodies as a kiss between them would be worked out for, whatever stands in its way. </summary>
    internal unsafe (KissBody One, KissBody Two)? KissSeenFor(Member a, Member b, PoseEditor ea, PoseEditor eb, FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton* sa, FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton* sb)
    {
        ea.Begin(sa);
        eb.Begin(sb);
        (a.Editor, b.Editor) = (ea, eb);
        stepCount++;
        (a.KissRoundCount, b.KissRoundCount) = (0, 0);
        foreach (var member in new[] { a, b })
            member.Sync();
        ReadTouchSkins([a, b]);
        var works = BendForKiss(a, b, 1f / 60f);
        ea.End();
        eb.End();
        (a.Editor, b.Editor) = (null, null);
        return works ? KissSeen : null;
    }

    /// <summary> Works out, once a step for both, how two who kiss (or stand for it) bend their backs, necks and heads for their lips to meet, from how the animation has
    /// them and their hug leans them, with their legs up or down as far as they go for it in the end: so it is the same from before a kiss until its end. </summary>
    private bool BendForKiss(Member a, Member b, float dt)
    {
        var together = ReferenceEquals(a.KissBendWith, b) && ReferenceEquals(b.KissBendWith, a) && a.KissBendStep == b.KissBendStep;
        if (together && a.KissBendStep == stepCount)
            return a.KissLeft < float.MaxValue;

        (KissBend, KissBend)? was = together && a.KissBendStep == stepCount - 1 && a.KissLeft < float.MaxValue ? (a.KissAnswer, b.KissAnswer) : null;
        var (shownA, shownB) = (a.KissBends, b.KissBends);
        (a.KissBendStep, b.KissBendStep, a.KissBendWith, b.KissBendWith) = (stepCount, stepCount, b, a);
        (a.KissBends, b.KissBends, a.KissLeft, b.KissLeft) = (default, default, float.MaxValue, float.MaxValue);
        if (a.Editor is not { } ea || b.Editor is not { } eb || !NeckRoot(ea, out var neckA) || !NeckRoot(eb, out var neckB))
            return false;

        // Both by where they will stand in the kiss: a body bowed for a hand on a thing comes up for it. One who walks through the other has it behind: they are not bent back after each other.
        // By their chests, not by where the game has their characters face: an animation may turn a body right round on its place.
        (neckA, neckB) = (a.Unmoved(neckA), b.Unmoved(neckB));
        var way = LevelWay(neckB - neckA);
        if (way == Vector3.Zero || Vector3.Dot(way, ChestFront(ea)) <= KissAhead || Vector3.Dot(-way, ChestFront(eb)) <= KissAhead)
            return false;

        MeasureKissRounds(a, ea, dt);
        MeasureKissRounds(b, eb, dt);
        var kissing = ReferenceEquals(a.KissPartner, b) && ReferenceEquals(b.KissPartner, a);
        var (liftA, liftB) = kissing ? (a.KissLiftFull, b.KissLiftFull) : LegsFor(a, b, written: true);
        if (!KissBodyOf(a, ea, neckA, way, LegsShift(liftA, way), out var one) || !KissBodyOf(b, eb, neckA, -way, LegsShift(liftB, -way), out var two))
            return false;

        KissSeen = (one, two);
        var size = 0.5f * (one.Size + two.Size);
        var (left, changed) = (0f, false);
        (a.KissAnswer, b.KissAnswer) = was is { } last
            ? KissSolve.GoOn(one, two, KissLips * size, last, dt, (stepCount & 7) switch { 0 => 0, 4 => 1, _ => -1 }, out left, out changed)
            : KissSolve.Solve(one, two, KissLips * size, out left);
        a.KissLeft = b.KissLeft = left / MathF.Max(size, 1e-3f);
        a.KissStrain = b.KissStrain = KissSolve.Strain(a.KissAnswer, b.KissAnswer, one.Leaned, two.Leaned);
        (a.KissWay, b.KissWay) = (way, -way);

        // To another way of standing for it both go calmly, not from one step to the next.
        var age = changed ? 0f : was == null ? KissChangeTime : a.KissOffAge + MathF.Max(dt, 0f);
        if (changed)
            (a.KissOff, b.KissOff) = (shownA.Plus(a.KissAnswer, -1f), shownB.Plus(b.KissAnswer, -1f));
        var still = 1f - DeformMath.SmoothStep(0f, KissChangeTime, age);
        (a.KissOffAge, b.KissOffAge) = (age, age);
        (a.KissBends, b.KissBends) = (a.KissAnswer.Plus(a.KissOff, still), b.KissAnswer.Plus(b.KissOff, still));
        return true;
    }

    /// <summary> Whether two bodies as they stand get their lips together without bending further than bodies do; one that goes on is given more room than one that begins. </summary>
    private bool BendsStand(Member a, Member b, bool keeps, float dt)
        => BendForKiss(a, b, dt) && a.KissLeft <= (keeps ? KissLeftKeeps : KissLeftBegins) && a.KissStrain <= (keeps ? KissStrainKeeps : KissStrainBegins);

    /// <summary> Takes up softly a value that two who kiss work out anew each step, so it does not jump from one frame to the next; taken as it is on the
    /// first step it is asked for. </summary>
    private float Softly(float was, ref long step, float now, float dt, float time)
    {
        var fresh = step != stepCount - 1 || !float.IsFinite(was);
        step = stepCount;
        return fresh ? now : was + (now - was) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / time));
    }

    /// <summary> The spine at a height in the world, between the chest and the root of the neck; straight up or down from the end bone past either end. </summary>
    private static bool SpineAt(PoseEditor editor, float height, out Vector3 at)
    {
        at = default;
        var (was, any) = (Vector3.Zero, false);
        foreach (var name in KissSpine)
        {
            if (!BodyFrame.At(editor, name, out var model))
                continue;

            var now = editor.ToWorld(model);
            if (height <= now.Y && (!any || now.Y - was.Y > 1e-4f))
            {
                at = any ? Vector3.Lerp(was, now, Math.Clamp((height - was.Y) / (now.Y - was.Y), 0f, 1f)) : now with { Y = height };
                return true;
            }

            (was, any) = (now, true);
        }

        at = was with { Y = height };
        return any;
    }

    /// <summary> The root of a body's neck in the world. </summary>
    private static bool NeckRoot(PoseEditor editor, out Vector3 neck)
    {
        neck = default;
        if (!BodyFrame.At(editor, "j_kubi", out var at))
            return false;

        neck = editor.ToWorld(at);
        return true;
    }

    /// <summary> The bone the chest hangs on as it is now, the one the hug and the kiss go by: the middle of the back, else its lowest. </summary>
    private static bool ChestBone(PoseEditor editor, out Xform at)
    {
        at = default;
        var bone = editor.Find("j_sebo_b");
        if (!bone.Valid)
            bone = editor.Find("j_sebo_a");
        return bone.Valid && editor.TryGet(bone, out at) && at.IsFinite;
    }

    /// <summary> How high in the world a body's chest bones are; <paramref name="otherwise"/> with none. </summary>
    private static float BreastsHigh(PoseEditor editor, float otherwise)
    {
        var high = float.MinValue;
        foreach (var name in ChestBones)
        {
            if (BodyFrame.At(editor, name, out var at))
                high = MathF.Max(high, editor.ToWorld(at).Y);
        }

        return high > float.MinValue ? high : otherwise;
    }

    /// <summary> A way in the world made level and of length one; zero when it points straight up or down. </summary>
    private static Vector3 LevelWay(Vector3 way)
    {
        way.Y = 0f;
        return way.LengthSquared() > 1e-6f ? Vector3.Normalize(way) : Vector3.Zero;
    }
}
