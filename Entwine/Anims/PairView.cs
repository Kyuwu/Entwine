using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> The bed two lie in, from corner to corner of its mattress, with the end their heads are at: along X or along Z. Animations made for a bed have it where the floor is for the others. </summary>
internal readonly record struct AnimBed(Vector3 From, Vector3 To, Vector3 Head)
{
    /// <summary> The pillow, and the board behind it. </summary>
    public (Vector3 From, Vector3 To) Pillow => AtHead(0.07f, 0.42f, 0f, 0.07f, 0.12f);
    public (Vector3 From, Vector3 To) Board => AtHead(-0.05f, 0f, From.Y, 0.34f, 0f);

    /// <summary> Something across the end where the heads are: from so far to so far in from it, between two heights, and so far from its sides. </summary>
    private (Vector3 From, Vector3 To) AtHead(float near, float far, float low, float high, float aside)
    {
        var along = Vector3.Abs(Head);
        var across = Vector3.One - along - Vector3.UnitY;
        var end = Head.X + Head.Z > 0f ? To : From;
        var (one, two) = (end - Head * near, end - Head * far);
        return (along * Vector3.Min(one, two) + across * (From + new Vector3(aside)) + Vector3.UnitY * low, along * Vector3.Max(one, two) + across * (To - new Vector3(aside)) + Vector3.UnitY * high);
    }

    /// <summary> At least this long and wide, and this thick, in metres; and how far it goes on beyond them. </summary>
    private const float Long = 1.95f, Wide = 1.25f, Thick = 0.22f, Beyond = 0.06f;

    /// <summary> One for everybody who is between two corners, and whose heads are this way from their hips. </summary>
    public static AnimBed For(Vector3 low, Vector3 high, Vector3 way)
    {
        var along = MathF.Abs(way.X) > MathF.Abs(way.Z);
        var middle = (low + high) * 0.5f;
        var half = Vector3.Max((high - low) * 0.5f + new Vector3(Beyond), 0.5f * (along ? new Vector3(Long, 0f, Wide) : new Vector3(Wide, 0f, Long)));
        return new AnimBed(new Vector3(middle.X - half.X, -Thick, middle.Z - half.Z), new Vector3(middle.X + half.X, 0f, middle.Z + half.Z), along ? new Vector3(way.X < 0f ? -1f : 1f, 0f, 0f) : new Vector3(0f, 0f, way.Z < 0f ? -1f : 1f));
    }
}

/// <summary>
/// How the people of a preview are looked at: from the side that shows them apart and from the front, and how much room they take over the time they move. Worked out once for a
/// preview, in metres; whoever draws only has to make it fit. Those made to stand on spots of their own are put opposite each other here.
/// </summary>
internal sealed class PairView
{
    private const int Moments = 12, Ways = 24;

    /// <summary> How far apart the trunks of two stand who hold each other. </summary>
    private const float Close = 0.24f;

    /// <summary> How far the eye is away. </summary>
    public const float Far = 5.2f;

    private readonly IReadOnlyList<PreviewClip> clips;

    /// <summary> Where the second one stands when it has a spot of its own: turned round, and this far in front of the first. </summary>
    private readonly float? opposite;

    /// <summary> How far that is, in metres; null when they share one spot. </summary>
    public float? Opposite => opposite;

    /// <summary> Radians: round them from the front, and up. </summary>
    public float Round { get; }
    public float High { get; }

    /// <summary> The point the eye looks at, and the box they stay in as it is seen from there: its middle, right and up from that point, and its size. </summary>
    public Vector3 Middle { get; }
    public Vector2 BoxMiddle { get; }
    public Vector2 BoxSize { get; }

    public int People => clips.Count;

    /// <summary> What they sit or lie on, from corner to corner, when it is made for a chair or a bed and they would hang in the air without one; null when they do not. </summary>
    public (Vector3 From, Vector3 To)? Seat { get; }

    /// <summary> The bed under them, when it is made for one. </summary>
    public AnimBed? Bed { get; }

    /// <summary> How far under somebody's hips a seat is, how far it goes on round them, how thick it is, and what is too low for one. </summary>
    private const float UnderHips = 0.10f, Beside = 0.14f, Thick = 0.07f, Lowest = 0.15f;

    /// <summary> <paramref name="place"/> is the kind of spot the animation is made for. </summary>
    public PairView(IReadOnlyList<PreviewClip> clips, bool ownSpots, AnimPlace place = AnimPlace.Free)
    {
        this.clips = clips;
        if (ownSpots && clips.Count == 2)
            opposite = Apart();

        var seconds = 0f;
        foreach (var clip in clips)
            seconds = MathF.Max(seconds, clip.Shown);
        var people = new Vector3[Moments][][];
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        for (var k = 0; k < Moments; k++)
        {
            people[k] = new Vector3[clips.Count][];
            for (var p = 0; p < clips.Count; p++)
            {
                At(p, seconds * k / Moments, people[k][p] = new Vector3[PreviewClip.Joints]);
                foreach (var joint in people[k][p])
                    (low, high) = (Vector3.Min(low, joint), Vector3.Max(high, joint));
            }
        }

        // Who lies is looked at from above, also on a bench.
        var tall = high.Y - low.Y;
        High = tall < 0.75f ? 0.62f : tall < 1.15f ? 0.34f : 0.16f;
        if (place is AnimPlace.Chair or AnimPlace.Bed && Under(people) is { } seat)
        {
            Seat = seat;
            (low, high) = (Vector3.Min(low, seat.From with { Y = 0f }), Vector3.Max(high, seat.To));
        }
        else if (place == AnimPlace.Bed)
        {
            var way = Vector3.Zero;
            foreach (var moment in people)
                foreach (var joints in moment)
                    way += joints[(int)FigureJoint.Head] - joints[(int)FigureJoint.Hips];
            var bed = AnimBed.For(low, high, way);
            Bed = bed;
            (low, high) = (Vector3.Min(low, bed.From), Vector3.Max(high, bed.To));
        }

        Middle = (low + high) * 0.5f;
        var best = float.MinValue;
        for (var way = 0; way < Ways; way++)
        {
            var round = MathF.Tau * way / Ways;
            var (good, from, to) = Look(people, round);
            if (good <= best)
                continue;
            (best, Round) = (good, round);
            (BoxMiddle, BoxSize) = ((from + to) * 0.5f, to - from + new Vector2(0.1f));
        }
    }

    /// <summary> A seat under whoever sits lowest, as long and as wide as what of them is that high: a bench for two who sit, and one to lie on for who lies. </summary>
    private static (Vector3 From, Vector3 To)? Under(Vector3[][][] people)
    {
        var top = float.MaxValue;
        foreach (var moment in people)
            foreach (var joints in moment)
                top = MathF.Min(top, joints[(int)FigureJoint.Hips].Y - UnderHips);
        if (top < Lowest)
            return null;

        var (from, to) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var moment in people)
            foreach (var joints in moment)
                for (var j = 0; j < joints.Length; j++)
                    if (OnIt(joints, j))
                        (from, to) = (Vector2.Min(from, new Vector2(joints[j].X, joints[j].Z)), Vector2.Max(to, new Vector2(joints[j].X, joints[j].Z)));
        // A leg lies on it only when its foot does: the knees of who sits are over its edge.
        bool OnIt(Vector3[] joints, int joint)
        {
            var with = joint is >= (int)FigureJoint.KneeL and <= (int)FigureJoint.ToesL ? (int)FigureJoint.FootL : joint >= (int)FigureJoint.KneeR ? (int)FigureJoint.FootR : joint;
            return joint is <= (int)FigureJoint.Crown or >= (int)FigureJoint.HipL && joints[joint].Y > top - 0.05f && joints[joint].Y < top + 0.32f && joints[with].Y > top - 0.05f && joints[with].Y < top + 0.32f;
        }

        return from.X > to.X ? null : (new Vector3(from.X - Beside, top - Thick, from.Y - Beside), new Vector3(to.X + Beside, top, to.Y + Beside));
    }

    /// <summary> The joints of somebody at a moment, where they are to be drawn. </summary>
    public void At(int person, float time, Span<Vector3> joints)
    {
        clips[person].At(time, joints);
        if (person == 1 && opposite is { } far)
            for (var j = 0; j < joints.Length; j++)
                joints[j] = new Vector3(-joints[j].X, joints[j].Y, far - joints[j].Z);
    }

    /// <summary> The eye's own axes for a view: back towards it, to its right, and up. </summary>
    public static (Vector3 Back, Vector3 Right, Vector3 Up) Eye(float round, float high)
    {
        var (sinY, cosY) = MathF.SinCos(round);
        var (sinP, cosP) = MathF.SinCos(high);
        var back = new Vector3(sinY * cosP, sinP, cosY * cosP);
        var right = Vector3.Normalize(Vector3.Cross(-back, Vector3.UnitY));
        return (back, right, Vector3.Cross(right, -back));
    }

    /// <summary> How good a side is to look from, and the box they take there. </summary>
    private (float Good, Vector2 From, Vector2 To) Look(Vector3[][][] people, float round)
    {
        var (back, right, up) = Eye(round, High);
        var (from, to) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        var (apart, front, count) = (0f, 0f, 0);
        Span<Vector2> seen = stackalloc Vector2[PreviewClip.Joints * Math.Min(clips.Count, 8)];
        foreach (var moment in people)
        {
            var shown = Math.Min(moment.Length, 8);
            for (var p = 0; p < shown; p++)
            {
                var joints = moment[p];
                for (var j = 0; j < joints.Length; j++)
                {
                    var way = joints[j] - Middle;
                    var at = new Vector2(Vector3.Dot(way, right), Vector3.Dot(way, up)) * (Far / (Far - Vector3.Dot(way, back)));
                    seen[p * joints.Length + j] = at;
                    (from, to) = (Vector2.Min(from, at), Vector2.Max(to, at));
                }

                front += Vector3.Dot(Front(joints), back) / shown;
            }

            // Each joint of one counts by how far the nearest of somebody else is from it, up to a hand's length: what lies on top of each other cannot be told apart.
            for (var p = 0; p < shown; p++)
                for (var j = 0; j < PreviewClip.Joints; j++)
                {
                    var nearest = 0.04f;
                    for (var q = 0; q < shown; q++)
                        for (var i = 0; q != p && i < PreviewClip.Joints; i++)
                            nearest = MathF.Min(nearest, Vector2.DistanceSquared(seen[p * PreviewClip.Joints + j], seen[q * PreviewClip.Joints + i]));
                    apart += MathF.Sqrt(nearest) * 5f;
                    count++;
                }
        }

        // A seat down to the floor, where its legs stand.
        if (Seat is { } seat)
            Box(seat.From with { Y = 0f }, seat.To);
        if (Bed is { } bed)
        {
            Box(bed.From, bed.To);
            Box(bed.Board.From, bed.Board.To);
        }

        var size = to - from;
        var good = 2f * apart / Math.Max(count, 1) + 0.35f * front / people.Length - 0.25f * MathF.Max(size.X, size.Y);

        // Who lies, lies across the picture: up and down it would look like falling.
        if (High > 0.3f)
            good -= 0.8f * size.Y;
        return (good, from, to);

        void Box(Vector3 low, Vector3 high)
        {
            for (var corner = 0; corner < 8; corner++)
            {
                var way = new Vector3((corner & 1) == 0 ? low.X : high.X, (corner & 2) == 0 ? low.Y : high.Y, (corner & 4) == 0 ? low.Z : high.Z) - Middle;
                var at = new Vector2(Vector3.Dot(way, right), Vector3.Dot(way, up)) * (Far / (Far - Vector3.Dot(way, back)));
                (from, to) = (Vector2.Min(from, at), Vector2.Max(to, at));
            }
        }
    }

    /// <summary> Where somebody's chest is turned. </summary>
    private static Vector3 Front(ReadOnlySpan<Vector3> joints)
    {
        var up = joints[(int)FigureJoint.Neck] - joints[(int)FigureJoint.Waist];
        var front = Vector3.Cross(joints[(int)FigureJoint.ShoulderL] - joints[(int)FigureJoint.ShoulderR], up);
        return front.LengthSquared() > 1e-8f ? Vector3.Normalize(front) : Vector3.Zero;
    }

    /// <summary> Both face the same way on the same spot, so the second is turned round and comes nearer until their trunks are as close as in a hug. </summary>
    private float Apart()
    {
        Span<Vector3> one = stackalloc Vector3[PreviewClip.Joints], two = stackalloc Vector3[PreviewClip.Joints];
        clips[0].At(0f, one);
        clips[1].At(0f, two);
        for (var far = 1.6f; far > 0.1f; far -= 0.02f)
        {
            var least = float.MaxValue;
            for (var i = 0; i <= (int)FigureJoint.Crown; i++)
                for (var j = 0; j <= (int)FigureJoint.Crown; j++)
                    least = MathF.Min(least, Vector3.Distance(one[i], new Vector3(-two[j].X, two[j].Y, far - two[j].Z)));
            if (least < Close)
                return far;
        }

        return 0.1f;
    }
}
