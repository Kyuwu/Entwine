using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Portraits;

/// <summary> What people with real bodies sit on: under their thighs, and no further than behind their knees, so that the shins hang before it; and the floor their feet are on.
/// The seat of a figure of bones (<see cref="PairView.Seat"/>) knows nothing of how thick a body is. </summary>
internal static class BodySeat
{
    /// <summary> How thick a body is round its bones, in metres on one of usual size: at the hips, along the thigh from its root to the knee, the shin and the trunk. </summary>
    private const float Hips = 0.115f, Thigh = 0.085f, Knee = 0.065f, Shin = 0.06f, Trunk = 0.11f;

    /// <summary> How deep flesh gives way on a seat, how thick the board is, how far it goes on round who sits on it, and how much room a shin has before it. </summary>
    private const float Gives = 0.02f, Thick = 0.06f, Beyond = 0.05f, Clear = 0.025f;

    /// <summary> Lower than this nobody sits on anything; what is this much higher than the lowest is on somebody and not on the seat; and a shin hangs when the foot is this
    /// far under the knee. </summary>
    private const float Lowest = 0.15f, OnSomebody = 0.13f, HangsFrom = 0.15f;

    /// <summary> How much lower than under the hips a seat is at the most, in metres. </summary>
    private const float Slopes = 0.045f;

    /// <summary> How much of the seat is always left before and behind the hips. </summary>
    private const float Least = 0.10f;

    private readonly record struct Ball(Vector3 At, float Round)
    {
        public float Under => At.Y - Round;
    }

    /// <summary> The board from corner to corner, and how high the floor is. "moments" has the joints of everybody at each moment that is looked at. Null when nobody sits. </summary>
    public static (Vector3 From, Vector3 To, float Floor)? For(IReadOnlyList<Vector3[]> moments, IReadOnlyList<float> sizes)
    {
        var (bears, shins, seats) = (new List<Ball>(), new List<Ball>(), new List<Ball>());
        var (foot, each) = (float.MaxValue, moments.Count / sizes.Count);
        for (var i = 0; i < moments.Count; i++)
            Gather(moments[i], sizes[i / each], bears, shins, seats, ref foot);

        var lowest = float.MaxValue;
        foreach (var hips in seats)
            lowest = MathF.Min(lowest, hips.Under);
        if (!(lowest >= Lowest && lowest < 3f))
            return null;

        // What lies on the seat itself, and how high that is: most of it, for a leg that is raised for a moment does not raise a seat.
        bears.RemoveAll(ball => ball.Under > lowest + OnSomebody || ball.Under < lowest - OnSomebody);
        seats.RemoveAll(ball => ball.Under > lowest + OnSomebody);
        var heights = bears.ConvertAll(ball => ball.Under);
        heights.Sort();
        // Thighs that go down to the knee do not lower it: who sits, sits on their hips first.
        var top = MathF.Max(heights[heights.Count / 10], lowest - Slopes) + Gives;

        var (from, to) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var ball in bears)
            (from, to) = (Vector2.Min(from, Flat(ball) - new Vector2(Beyond)), Vector2.Max(to, Flat(ball) + new Vector2(Beyond)));
        var (keepFrom, keepTo) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var hips in seats)
            (keepFrom, keepTo) = (Vector2.Min(keepFrom, Flat(hips) - new Vector2(Least)), Vector2.Max(keepTo, Flat(hips) + new Vector2(Least)));

        // A shin that would go through the board has it end before the shin, on the side where least of it is lost.
        foreach (var shin in shins)
        {
            var (at, round) = (Flat(shin), shin.Round + Clear);
            if (shin.Under > top || at.X + round <= from.X || at.X - round >= to.X || at.Y + round <= from.Y || at.Y - round >= to.Y)
                continue;

            Span<float> lost = [at.X + round - from.X, to.X - (at.X - round), at.Y + round - from.Y, to.Y - (at.Y - round)];
            Span<bool> may = [at.X + round <= keepFrom.X, at.X - round >= keepTo.X, at.Y + round <= keepFrom.Y, at.Y - round >= keepTo.Y];
            var best = -1;
            for (var side = 0; side < 4; side++)
            {
                if (may[side] && (best < 0 || lost[side] < lost[best]))
                    best = side;
            }

            switch (best)
            {
                case 0: from.X = at.X + round; break;
                case 1: to.X = at.X - round; break;
                case 2: from.Y = at.Y + round; break;
                case 3: to.Y = at.Y - round; break;
            }
        }

        // Feet that hang are on the floor, however high the seat was the animation was made for.
        var floor = foot < float.MaxValue ? Math.Clamp(foot, 0f, MathF.Max(top - 0.25f, 0f)) : 0f;
        return (new Vector3(from.X, top - Thick, from.Y), new Vector3(to.X, top, to.Y), floor);
    }

    private static Vector2 Flat(in Ball ball) => new(ball.At.X, ball.At.Z);

    /// <summary> What of somebody at a moment a seat can bear, what hangs before it, and where they sit. </summary>
    private static void Gather(Vector3[] joints, float size, List<Ball> bears, List<Ball> shins, List<Ball> seats, ref float foot)
    {
        Vector3 At(FigureJoint joint) => joints[(int)joint];
        var hips = At(FigureJoint.Hips);
        seats.Add(new Ball(hips, Hips * size));
        bears.Add(new Ball(hips, Hips * size));
        foreach (var (root, knee, ankle, toes) in new[] { (FigureJoint.HipL, FigureJoint.KneeL, FigureJoint.FootL, FigureJoint.ToesL), (FigureJoint.HipR, FigureJoint.KneeR, FigureJoint.FootR, FigureJoint.ToesR) })
        {
            var hangs = At(ankle).Y < At(knee).Y - HangsFrom;
            for (var k = 0; k <= 4; k++)
            {
                var part = k / 4f;
                // Behind the knee there is no seat any more where the shin hangs.
                if (!hangs || part < 0.8f)
                    bears.Add(new Ball(Vector3.Lerp(At(root), At(knee), part), float.Lerp(Thigh, Knee, part) * size));
                var shin = new Ball(Vector3.Lerp(At(knee), At(ankle), part), Shin * size);
                (hangs ? shins : bears).Add(shin);
            }

            if (hangs)
                foot = MathF.Min(foot, MathF.Min(At(toes).Y - 0.03f * size, At(ankle).Y - 0.09f * size));
        }

        if (At(FigureJoint.Chest).Y - hips.Y > 0.2f)
            return;
        foreach (var joint in new[] { FigureJoint.Waist, FigureJoint.Chest, FigureJoint.Head })
            bears.Add(new Ball(At(joint), Trunk * size));
    }
}
