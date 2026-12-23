using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> How far a kiss has the body up on its toes (above zero) or down in its knees (below), in metres, and how fast that changes. </summary>
    public float KissLift, KissLiftVelocity;

    /// <summary> Scratch for this step: what its legs are asked for, and how far up the body was really moved (below zero: down), in metres. </summary>
    public float KissLiftWanted, KissUp;

    /// <summary> How far its legs go for its kiss once that is there, up or down, in metres; and the same a step ago. </summary>
    public float KissLiftFull, KissLiftWas;

    /// <summary> Scratch for this step: how far its legs moved the whole body for its kiss, in the world, back with the hips as it goes down. </summary>
    public Vector3 KissShift;

    /// <summary> Which way the other of its kiss is, in its own model space; and how far each knee turns outward as it goes down, in radians: picked as its legs begin, kept until they are back. </summary>
    public Vector3 KissLegsTo;
    public Vector2 KissKnees;

    /// <summary> Scratch for this step: how firmly its hips are with another body's, 0 to 1, by the plugs in or lying along (see <see cref="LinkEngine.HipsJoined"/>). </summary>
    public float KissJoined;

    /// <summary> How much of the kiss the two heads showed last, 0 to 1: the same for both. </summary>
    public float KissShown;
}

/// <summary> The legs' share of a kiss between two of different height: the lower one rises on its toes, the higher one goes down in its knees. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> Of what two mouths are apart in height beyond what necks do easily (KissRise), the share the legs take, half each. </summary>
    public const float KissLegsShare = 0.6f;

    /// <summary> How far a heel comes up at the most, in degrees; how far a body goes down in its knees, as a share of its leg's length; and how far its hips go back with that,
    /// as a share of the way down: that is how anybody goes down, and it leaves the back room to bow. </summary>
    public const float KissHeelMost = 30f, KissDuckMost = 0.15f, KissHipsBack = 0.5f;

    /// <summary> How long the legs take to go for a kiss, and to come back, in seconds. </summary>
    private const float KissLiftIn = 0.45f, KissLiftOut = 0.3f;

    /// <summary> How far a knee that bends for a kiss may turn outward, in degrees, and how far it does with room all round; how much room before the other's legs is enough, in metres on a
    /// body of usual size, and what a degree away from the easy way is worth; and from how many degrees on the foot turns along, by which share, so the ankle does not take it all. </summary>
    private static readonly float[] KneeTurns = [-10f, 0f, 10f, 20f, 30f, 40f];
    private const float KneeEasy = 12f, KneeRoom = 0.16f, KneeWorth = 0.0005f, KneeFootFrom = 15f, KneeFoot = 0.6f;

    /// <summary> One leg's part: the toes that stay, the ball the heel turns on, where ankle, knee and shin go, and how each piece turns. </summary>
    private struct KissLeg
    {
        public BoneRef Toes;
        public Vector3 Ball, Ankle, Knee, Mid;
        public Quaternion Heel, Thigh, Piece, Shin;

        /// <summary> For a knee that goes outward: how the foot turns with it about its ankle. </summary>
        public Quaternion? Out;
    }

    private readonly KissLeg[] kissLegs = new KissLeg[2];

    /// <summary> Two who kiss and differ in height meet with their legs first. Run before anything is paired or leaned, so all that follows sees the bodies where they are. </summary>
    private void LiftForKisses(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            // One whose other is not drawn stays up on its toes, or down in its knees, for as long as its head stays in the kiss.
            var alone = member.KissPartner is { } gone && ReferenceEquals(gone.KissPartner, member) && !(gone.Ready && Contains(members, gone));
            member.KissLiftWas = member.KissLiftFull;
            (member.KissLiftFull, member.KissUp, member.KissJoined, member.KissShift) = (alone ? member.KissLiftFull : 0f, 0f, 0f, Vector3.Zero);
            member.KissLiftWanted = member.KissLiftFull * member.KissShown;
        }

        // Hips are joined by a plug that is in a socket or lies along the other body; a socket alone, empty, joins nothing. Tongues and throats do not count.
        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
            {
                if (plug.IsTongue)
                    continue;
                if (plug.Target is { } socket && !InThroat(socket))
                    Joins(member, socket.Owner, plug.Weight);
                if (plug.OutOf is { } beside && !InThroat(beside))
                    Joins(member, beside.Owner, plug.OutWeight);
            }
        }

        foreach (var a in members)
        {
            if (a.KissPartner is not { } b || a.Id >= b.Id || !ReferenceEquals(b.KissPartner, a) || !a.Ready || !b.Ready)
                continue;

            // Legs that are in the kiss stay as they are once the hips are joined: going back for that would take the hips apart again, the legs would go again, and so on without end.
            var shown = MathF.Min(a.KissShown, b.KissShown);
            var stay = shown > 0.05f && (a.KissLiftWas != 0f || b.KissLiftWas != 0f) && MathF.Max(HipsJoined(a), HipsJoined(b)) > 0f && StaysUp(a) && StaysUp(b);
            (a.KissLiftFull, b.KissLiftFull) = stay ? (a.KissLiftWas, b.KissLiftWas) : LegsFor(a, b);
            (a.KissLiftWanted, b.KissLiftWanted) = (a.KissLiftFull * shown, b.KissLiftFull * shown);
            PickKnees(a, b);
        }

        // Up on the toes for a hand high up on a thing, the same way, unless a kiss has it down in its knees.
        foreach (var member in members)
        {
            if (member.KissLiftWanted >= 0f)
                member.KissLiftWanted = MathF.Max(member.KissLiftWanted, member.ReachRise);
        }

        var moved = false;
        foreach (var member in members)
        {
            if (member.KissLiftWanted == 0f && member.KissLift == 0f)
                continue;

            // Back a little sooner than out: a body that sits down or begins an emote is on its feet again before it shows.
            var time = MathF.Abs(member.KissLiftWanted) < MathF.Abs(member.KissLift) ? KissLiftOut : KissLiftIn;
            member.KissLift = DeformMath.Ease(member.KissLift, member.KissLiftWanted, ref member.KissLiftVelocity, dt, time);
            if (!float.IsFinite(member.KissLift))
                member.KissLift = member.KissLiftVelocity = 0f;

            if (member.KissLift != 0f && member.Ready && member.Editor is { } editor && WriteKissLift(member, editor, member.KissLift))
            {
                Read(member);
                moved = true;
            }
        }

        // The real skin is taken on its first asking in a step and nothing asks before this; counted on all the same.
        if (moved)
            touchStamp++;
    }

    /// <summary> How far the legs of a body move all of it in the world as they go so far up or down for its kiss, the other being <paramref name="way"/> along the ground. </summary>
    private static Vector3 LegsShift(float lift, Vector3 way) => Vector3.UnitY * lift + way * (KissHipsBack * MathF.Min(lift, 0f));

    /// <summary> Which way the other of a kiss is for each one's legs; and for one who goes down, how far its knees turn outward to pass the other's legs. </summary>
    private void PickKnees(Member a, Member b)
    {
        if (a.Editor is not { } ea || b.Editor is not { } eb || !BodyFrame.At(ea, "j_kosi", out var mine) || !BodyFrame.At(eb, "j_kosi", out var theirs) || a.Feet.Count != 2 || b.Feet.Count != 2)
            return;

        var way = eb.ToWorld(theirs) - ea.ToWorld(mine);
        way.Y = 0f;
        var far = way.Length();
        if (far < 1e-3f)
            return;

        (a.KissLegsTo, b.KissLegsTo) = (ea.DirectionToModel(way / far), eb.DirectionToModel(-way / far));
        PickKnees(a, ea, b, eb);
        PickKnees(b, eb, a, ea);
    }

    /// <summary> Of the ways each knee may turn as this one goes down for its kiss, the one that leaves the most room before the other's legs. Only as the legs begin: a knee that has
    /// picked its side stays there, however both sway. </summary>
    private void PickKnees(Member member, PoseEditor editor, Member other, PoseEditor theirs)
    {
        if (member.KissLift != 0f || !(member.KissLiftFull < 0f))
            return;

        var by = member.KissLiftFull / MathF.Max(editor.WorldPerModel, 1e-4f);
        var shift = editor.DirectionToModel(Vector3.UnitY) * by + member.KissLegsTo * (KissHipsBack * by);
        var middle = 0.5f * (member.Feet[0].RestUpper.Pos + member.Feet[1].RestUpper.Pos);
        for (var i = 0; i < 2; i++)
        {
            var foot = member.Feet[i];
            ref var leg = ref kissLegs[i];
            leg.Ankle = foot.RestEnd.Pos;
            var (best, turn) = (float.MinValue, KneeEasy);
            if (BendLeg(foot, shift, ref leg))
            {
                foreach (var angle in KneeTurns)
                {
                    var tried = leg;
                    KneeOut(foot, shift, foot.RestUpper.Pos - middle, angle * DeformMath.RadiansPerDegree, ref tried);
                    var (hip, knee, ankle) = (editor.ToWorld(foot.RestUpper.Pos + shift), editor.ToWorld(tried.Knee), editor.ToWorld(tried.Ankle));
                    var room = KneeRoom * editor.WorldPerModel;
                    foreach (var near in other.Feet)
                    {
                        var (high, bent, low) = (theirs.ToWorld(near.RestUpper.Pos), theirs.ToWorld(near.RestLower.Pos), theirs.ToWorld(near.RestEnd.Pos));
                        room = MathF.Min(room, MathF.Min(MathF.Min(Apart(hip, knee, high, bent), Apart(hip, knee, bent, low)), MathF.Min(Apart(knee, ankle, high, bent), Apart(knee, ankle, bent, low))));
                    }

                    var worth = room - KneeWorth * MathF.Abs(angle - KneeEasy);
                    if (worth > best)
                        (best, turn) = (worth, angle);
                }
            }

            member.KissKnees[i] = turn * DeformMath.RadiansPerDegree;
        }

        static float Apart(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Closest(a, b, c, d, out var one, out var two);
            return Vector3.Distance(one, two);
        }
    }

    /// <summary> How long the shorter of a body's legs is, in metres in the world. </summary>
    private static float LegLong(Member member, PoseEditor editor)
    {
        var leg = float.MaxValue;
        foreach (var foot in member.Feet)
            leg = MathF.Min(leg, (foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin) * editor.WorldPerModel);
        return leg < float.MaxValue ? leg : 0f;
    }

    /// <summary> True while a body stands on its feet, whatever its hips are joined to: what its legs do for a kiss may stay. </summary>
    private static bool StaysUp(Member member) => member.Editor is { } editor && StandsOnBoth(member, editor, editor.DirectionToModel(Vector3.UnitY), written: false, joined: false) > 0.2f;

    /// <summary> How far the legs of two go for a kiss as the two stand now: up on the toes (above zero) or down in the knees, in metres. Of what their mouths are apart in height
    /// beyond what necks do easily the legs take a share: half each, and what one cannot do the other adds. Once what the hips do for hands on things is <paramref name="written"/>, it is
    /// left out: a body comes up from that for a kiss. </summary>
    private static (float A, float B) LegsFor(Member a, Member b, bool written = false)
    {
        if (a.Editor is not { } ea || b.Editor is not { } eb || !MouthOf(ea, out var mouthA, out _, out _) || !MouthOf(eb, out var mouthB, out _, out _))
            return default;

        var (atA, atB) = (ea.ToWorld(mouthA), eb.ToWorld(mouthB));
        if (written)
            (atA, atB) = (a.Unmoved(atA), b.Unmoved(atB));
        var apart = atA.Y - atB.Y;
        var (low, high) = apart < 0f ? (a, b) : (b, a);
        var over = (MathF.Abs(apart) - KissRise * 0.5f * (FaceScale(ea) * ea.WorldPerModel + FaceScale(eb) * eb.WorldPerModel)) * KissLegsShare;
        if (!(over > 0f))
            return default;

        var (rise, duck) = (RiseMost(low, written: written), DuckMost(high, written));
        var up = MathF.Min(rise, MathF.Max(over * 0.5f, over - duck));
        var down = MathF.Min(duck, over - up);
        return apart < 0f ? (up, -down) : (-down, up);
    }

    /// <summary> How far a body gets up on its toes at the most, in metres: as far as the foot that gets less far, and less the less it stands. </summary>
    private static float RiseMost(Member member, float heel = KissHeelMost, bool written = false)
    {
        if (member.Editor is not { } editor)
            return 0f;

        var up = editor.DirectionToModel(Vector3.UnitY);
        var stands = StandsOnBoth(member, editor, up, written);
        var most = float.MaxValue;
        foreach (var foot in member.Feet)
        {
            if (!(stands > 0f) || !HeelOf(foot, editor, up, out _, out _, out var arm, out _))
                return 0f;

            var (length, height) = (arm.Length(), Vector3.Dot(arm, up));
            var slope = MathF.Asin(Math.Clamp(height / MathF.Max(length, 1e-5f), -1f, 1f));
            most = MathF.Min(most, length * MathF.Sin(MathF.Min(slope + heel * DeformMath.RadiansPerDegree, MathF.PI * 0.5f)) - height);
        }

        return most < float.MaxValue ? MathF.Max(most, 0f) * stands * editor.WorldPerModel : 0f;
    }

    /// <summary> How far a body goes down in its knees at the most, in metres: a share of its leg, less the less it stands. </summary>
    private static float DuckMost(Member member, bool written)
    {
        if (member.Editor is not { } editor)
            return 0f;

        var stands = StandsOnBoth(member, editor, editor.DirectionToModel(Vector3.UnitY), written);
        return stands > 0f ? KissDuckMost * LegLong(member, editor) * stands : 0f;
    }

    /// <summary> How well a body stands on both its feet, 0 to 1: upright, legs down and all but straight, soles flat and level, no foot busy, hips not <paramref name="joined"/>. With what the hips
    /// do for hands on things <paramref name="written"/>, as it would stand without. </summary>
    private static float StandsOnBoth(Member member, PoseEditor editor, Vector3 up, bool written = false, bool joined = true)
    {
        if (member.Emoting || member.Feet.Count != 2 || !editor.Find("n_hara").Valid)
            return 0f;

        written &= member.Stands;
        var upright = written ? KissUpright(member, editor) : Vector3.Dot(BodyFrame.Of(editor).Up, up);
        var stands = DeformMath.SmoothStep(0.85f, 0.95f, upright) * (joined ? 1f - HipsJoined(member) : 1f);
        var first = 0f;
        for (var i = 0; i < 2; i++)
        {
            // A foot that is only asked for stands where it stood.
            var foot = member.Feet[i];
            if (!(stands > 0f) || foot.Act != null || !HeelOf(foot, editor, up, out _, out var ball, out _, out _))
                return 0f;

            var line = foot.RestEnd.Pos - (written ? editor.ToModel(member.Unmoved(editor.ToWorld(foot.RestUpper.Pos))) : foot.RestUpper.Pos);
            var (far, length) = (line.Length(), foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin);
            if (far < 1e-4f || length < 1e-4f)
                return 0f;

            stands *= DeformMath.SmoothStep(0.80f, 0.92f, -Vector3.Dot(line, up) / far) * DeformMath.SmoothStep(0.86f, 0.94f, far / length)
                      * DeformMath.SmoothStep(0.60f, 0.85f, -Vector3.Dot(foot.PalmModel, up));
            var height = Vector3.Dot(ball, up);
            if (i == 1)
                stands *= 1f - DeformMath.SmoothStep(0.03f, 0.08f, MathF.Abs(height - first) / length);
            first = height;
        }

        return stands;
    }

    /// <summary> How firmly a body's hips are joined to another's, 0 to 1, as worked out at the start of this step's <see cref="LiftForKisses"/>. </summary>
    internal static float HipsJoined(Member member) => Math.Clamp(member.KissJoined * 4f, 0f, 1f);

    private static void Joins(Member one, Member other, float weight)
    {
        if (!(weight > 0f))
            return;
        one.KissJoined = MathF.Max(one.KissJoined, weight);
        other.KissJoined = MathF.Max(other.KissJoined, weight);
    }

    /// <summary> A foot as it stands, in model space: its toes' bone, the ball it turns on, the way from there to the ankle, and the axis its heel comes up about. </summary>
    private static bool HeelOf(HandState foot, PoseEditor editor, Vector3 up, out BoneRef toes, out Vector3 ball, out Vector3 arm, out Vector3 axis)
    {
        (toes, ball, arm, axis) = (BoneRef.None, default, default, default);
        if (!foot.Found || !foot.HasLeg)
            return false;

        toes = editor.Find(foot.Setup.Grip);
        if (!toes.Valid || toes.Partial != foot.End.Partial || !editor.IsDescendant(toes.Partial, toes.Index, foot.End.Index) || !editor.TryGet(toes, out var at))
            return false;

        (ball, arm) = (at.Pos, foot.RestEnd.Pos - at.Pos);
        var flat = arm - up * Vector3.Dot(arm, up);
        if (flat.LengthSquared() < 1e-8f)
            return false;

        axis = Vector3.Normalize(Vector3.Cross(flat, up));
        return true;
    }

    /// <summary> Moves a body up onto its toes (above zero) or down into its knees (below) by so many metres: all of it from the belly on, the balls of its feet staying.
    /// False, and nothing written, when a leg cannot do it. </summary>
    private bool WriteKissLift(Member member, PoseEditor editor, float lift)
    {
        var belly = editor.Find("n_hara");
        if (member.Feet.Count != 2 || !belly.Valid || !editor.TryGet(belly, out var bellyAt))
            return false;

        var up = editor.DirectionToModel(Vector3.UnitY);
        var metres = lift / MathF.Max(editor.WorldPerModel, 1e-4f);
        var by = metres;
        for (var i = 0; i < 2; i++)
        {
            var foot = member.Feet[i];
            ref var leg = ref kissLegs[i];
            if (!HeelOf(foot, editor, up, out leg.Toes, out leg.Ball, out var arm, out var axis))
                return false;

            (leg.Heel, leg.Ankle) = (Quaternion.Identity, foot.RestEnd.Pos);
            if (!(metres > 0f))
                continue;

            var (length, height) = (arm.Length(), Vector3.Dot(arm, up));
            var slope = MathF.Asin(Math.Clamp(height / MathF.Max(length, 1e-5f), -1f, 1f));
            var angle = Math.Clamp(MathF.Asin(Math.Clamp((height + metres) / MathF.Max(length, 1e-5f), -1f, 1f)) - slope, 0f, MathF.Max(KissHeelMost, ReachHeelMost) * DeformMath.RadiansPerDegree);
            leg.Heel = Quaternion.CreateFromAxisAngle(axis, angle);
            leg.Ankle = leg.Ball + Vector3.Transform(arm, leg.Heel);

            // The hips come up only as far as keeps the leg as long as it is: no leg is pulled straighter than the animation has it.
            var line = leg.Ankle - foot.RestUpper.Pos;
            var along = Vector3.Dot(line, up);
            var room = Vector3.DistanceSquared(foot.RestEnd.Pos, foot.RestUpper.Pos) - (line - up * along).LengthSquared();
            by = MathF.Min(by, room > 0f ? along + MathF.Sqrt(room) : 0f);
        }

        if (metres > 0f && !(by > 0f))
            return false;

        // Down in the knees the hips go back a little, and the knees go apart, each foot a little with its knee.
        var shift = up * by + member.KissLegsTo * (KissHipsBack * MathF.Min(by, 0f));
        var apart = DeformMath.SmoothStep(0f, 0.06f * LegLong(member, editor), -by * editor.WorldPerModel);
        var middle = 0.5f * (member.Feet[0].RestUpper.Pos + member.Feet[1].RestUpper.Pos);
        for (var i = 0; i < 2; i++)
        {
            if (!BendLeg(member.Feet[i], shift, ref kissLegs[i]))
                return false;
            kissLegs[i].Out = null;
            if (member.KissKnees[i] * apart is var angle && MathF.Abs(angle) > 1e-4f)
            {
                var outward = member.Feet[i].RestUpper.Pos - middle;
                KneeOut(member.Feet[i], shift, outward, angle, ref kissLegs[i]);
                var side = MathF.Sign(Vector3.Dot(Vector3.Cross(up, Vector3.UnitZ), outward));
                if (angle > KneeFootFrom * DeformMath.RadiansPerDegree)
                    kissLegs[i].Out = Quaternion.CreateFromAxisAngle(up, KneeFoot * (angle - KneeFootFrom * DeformMath.RadiansPerDegree) * side);
            }
        }

        editor.MoveSubtree(belly, bellyAt.Pos, bellyAt.Pos + shift, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        for (var i = 0; i < 2; i++)
            PutLeg(member.Feet[i], editor, shift, kissLegs[i]);

        member.KissUp = by * editor.WorldPerModel;
        member.KissShift = editor.DirectionToWorld(shift) * editor.WorldPerModel;
        return true;
    }

    /// <summary> Turns a leg that is worked out about the line from its hip to its ankle, so its knee goes outward and the foot stays. </summary>
    private static void KneeOut(HandState foot, Vector3 shift, Vector3 outward, float angle, ref KissLeg leg)
    {
        var hip = foot.RestUpper.Pos + shift;
        var line = leg.Ankle - hip;
        if (line.LengthSquared() < 1e-8f)
            return;

        line = Vector3.Normalize(line);
        var knee = leg.Knee - hip;
        knee -= line * Vector3.Dot(knee, line);
        var turn = Quaternion.CreateFromAxisAngle(line, Vector3.Dot(Vector3.Cross(line, knee), outward) < 0f ? -angle : angle);
        (leg.Thigh, leg.Piece, leg.Shin) = (Quaternion.Normalize(turn * leg.Thigh), Quaternion.Normalize(turn * leg.Piece), Quaternion.Normalize(turn * leg.Shin));
        (leg.Knee, leg.Mid) = (hip + Vector3.Transform(leg.Knee - hip, turn), hip + Vector3.Transform(leg.Mid - hip, turn));
    }

    /// <summary> Works out how a leg's pieces turn so its hip can move by "shift" with its ankle at leg.Ankle: the knee bends about its own axis,
    /// then the whole leg swings from the hip. False when the leg cannot. </summary>
    private static bool BendLeg(HandState foot, Vector3 shift, ref KissLeg leg)
    {
        var (hip, knee, ankle) = (foot.RestUpper.Pos, foot.RestLower.Pos, foot.RestEnd.Pos);
        var jointed = foot.Mid.Valid;
        var mid = jointed ? foot.RestMid.Pos : knee;
        var axis = foot.Leg.AxisWas;
        var to = leg.Ankle - (hip + shift);
        var wanted = to.Length();
        if (wanted < 1e-4f || !float.IsFinite(wanted))
            return false;

        Vector3 AnkleAt(float more, out Quaternion piece, out Quaternion shin, out Vector3 midAt)
        {
            shin = Quaternion.CreateFromAxisAngle(axis, more);
            piece = jointed ? Quaternion.CreateFromAxisAngle(axis, 0.5f * more) : shin;
            midAt = knee + Vector3.Transform(mid - knee, piece);
            return midAt + Vector3.Transform(ankle - mid, shin);
        }

        // The further the knee bends the nearer the ankle comes to the hip: halved until it is as far as wanted.
        var (low, high) = (-MathF.Max(foot.Leg.Was.Bend, 0f), MathF.Max(LegSolve.BendMost - foot.Leg.Was.Bend, 0f));
        for (var i = 0; i < 24; i++)
        {
            var middle = 0.5f * (low + high);
            if (Vector3.Distance(AnkleAt(middle, out _, out _, out _), hip) > wanted)
                low = middle;
            else
                high = middle;
        }

        var bent = AnkleAt(0.5f * (low + high), out var pieceTurn, out var shinTurn, out var midBent) - hip;
        var far = bent.Length();
        if (far < 1e-4f || MathF.Abs(far - wanted) > 0.002f * (foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin))
            return false;

        var swing = DeformMath.FromToExact(bent / far, to / wanted);
        (leg.Thigh, leg.Piece, leg.Shin) = (swing, Quaternion.Normalize(swing * pieceTurn), Quaternion.Normalize(swing * shinTurn));
        leg.Knee = hip + shift + Vector3.Transform(knee - hip, swing);
        leg.Mid = hip + shift + Vector3.Transform(midBent - hip, swing);
        return float.IsFinite(leg.Knee.X + leg.Knee.Y + leg.Knee.Z + leg.Mid.X + leg.Mid.Y + leg.Mid.Z);
    }

    /// <summary> Writes one leg as worked out, the body having moved by "shift" with the leg on it: thigh, knee and shin as they turn,
    /// the foot back on its ball with the heel up, the toes where they were. </summary>
    private static void PutLeg(HandState foot, PoseEditor editor, Vector3 shift, in KissLeg leg)
    {
        var (hip, knee) = (foot.RestUpper.Pos + shift, foot.RestLower.Pos + shift);
        var jointed = foot.Mid.Valid;
        editor.MoveSubtree(foot.Upper, hip, hip, leg.Thigh, includeSelf: false, exclude: foot.Lower);
        editor.Set(foot.Upper, new Xform(hip, Quaternion.Normalize(leg.Thigh * foot.RestUpper.Rot), foot.RestUpper.Scale));

        editor.MoveSubtree(foot.Lower, knee, leg.Knee, leg.Piece, includeSelf: false, exclude: jointed ? foot.Mid : foot.End);
        editor.Set(foot.Lower, new Xform(leg.Knee, Quaternion.Normalize(leg.Piece * foot.RestLower.Rot), foot.RestLower.Scale));

        if (jointed)
        {
            editor.MoveSubtree(foot.Mid, foot.RestMid.Pos + shift, leg.Mid, leg.Shin, includeSelf: false, exclude: foot.End);
            editor.Set(foot.Mid, new Xform(leg.Mid, Quaternion.Normalize(leg.Shin * foot.RestMid.Rot), foot.RestMid.Scale));
        }

        // With a knee that goes outward the whole foot turns a little on its ankle.
        if (leg.Out is { } turn)
        {
            editor.MoveSubtree(foot.End, foot.RestEnd.Pos + shift, leg.Ankle, turn, includeSelf: true, exclude: BoneRef.None);
            return;
        }

        // The foot goes back onto the ball it stands on, heel up as far as asked; the toes stay flat where they were.
        editor.MoveSubtree(foot.End, leg.Ball + shift, leg.Ball, leg.Heel, includeSelf: true, exclude: leg.Toes);
        editor.MoveSubtree(leg.Toes, leg.Ball + shift, leg.Ball, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
    }
}
