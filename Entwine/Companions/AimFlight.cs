using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> The floating friend, pulled out, on its way from before the opening to an aimed place on the user's body, there, and back. It leaves along its own line, keeps its distance
/// from the body with its tip toward it, so the rest of it is further out than its tip, and comes to the place from outside. As it sets off it takes the way that is clearest of trunk, arms and
/// legs, and keeps to it there and back. The body moves meanwhile: where that way leads is worked out anew every frame, and only how far along it is is kept. Pure arithmetic. </summary>
internal sealed class AimFlight
{
    /// <summary> How far from the place its tip hovers, and how far out it comes from, in metres at its own size. </summary>
    public const float Away = 0.2f, Comes = 0.35f;

    /// <summary> The ways it may go: how far it leaves along its own line, and how far to the body's left (below zero: right) it goes round. </summary>
    private static readonly float[] Leaves = [0.15f, 0.35f, 0.6f], Rounds = [0f, 0.3f, -0.3f, 0.6f, -0.6f, 0.9f, -0.9f];

    /// <summary> Not to a place where its tip would be nearer to the ground than this, in metres: the back of somebody who lies on it. </summary>
    private const float OverGround = 0.08f;

    /// <summary> How clear of the body it goes where it can, in metres at its own size. </summary>
    private const float Clear = 0.03f;

    /// <summary> In so many steps its turning is followed along the way. </summary>
    private const int Steps = 12;

    private FriendAim to;
    private bool known, chosen, rolled;
    private float roll, leaves, round, seconds;

    /// <summary> How it is turned before the opening, as its way goes by it: that may change sides from one frame to the next with the hips, and this follows it as fast as it turns anywhere. </summary>
    private Quaternion stood = Quaternion.Identity;

    /// <summary> The place it flies to: it goes back before it goes to another. </summary>
    public FinishAim For { get; private set; }

    /// <summary> How far along its way it is: 0 before the opening, 1 at the place. </summary>
    public float Share { get; private set; }

    /// <summary> Off the opening: on its way, there or on its way back. </summary>
    public bool Off => Share > 0f;

    /// <summary> There is such a place, as far as is known. </summary>
    public bool Known => known;

    /// <summary> At the place: that place. </summary>
    public Vector3? At => Share >= 1f ? to.At : null;

    /// <summary> How far to the body's left of straight out from the place it hovers, as a share (below zero: to the right): so two at one place are beside each other. </summary>
    public float Beside { get; init; }

    public void Reset() => (known, chosen, rolled, roll, For, Share) = (false, false, false, 0f, FinishAim.Auto, 0f);

    /// <summary> The place the menu says now, and what the engine's step answered for the one it was asked for: null while it says nothing. </summary>
    public void Sees(FinishAim picked, FriendAim? answer, float size)
    {
        if (!Off && For != picked)
            (For, known) = (picked, false);
        else if (answer is { } place && For != FinishAim.Auto)
            (to, known) = (place, Off || Spot(place, size, Beside).Y > place.Ground + OverGround * size);
        else if (!Off)
            known = false;
    }

    /// <summary> One frame on, there or back. </summary>
    public void Step(bool there, float seconds)
    {
        this.seconds = MathF.Max(seconds, 0f);
        Share = Math.Clamp(Share + (there && known ? 1f : -1f) * this.seconds / InAndOut.AimFly, 0f, 1f);
        if (!Off)
            chosen = rolled = false;
    }

    /// <summary> Where its tip hovers to cum on a place: that far out from it, square to the body there and a little above, and as far to its left as "beside" says. </summary>
    public static Vector3 Spot(in FriendAim place, float size, float beside = 0f)
        => place.At + Vector3.Normalize(place.Out * 0.95f + Vector3.UnitY * 0.3f + place.Side * beside) * (Away * size);

    /// <summary> Where its tip is and how it is turned (+y toward its tip, +z its underside), from its place and turn before the opening. "bars": the body; "length" and "thick": its own, from its
    /// tip and as a radius. </summary>
    public (Vector3 Point, Quaternion Turn) Along(Vector3 point, Quaternion turn, float size, ReadOnlySpan<BodyBar> bars, float length, float thick)
    {
        var angle = 2f * MathF.Acos(MathF.Min(MathF.Abs(Quaternion.Dot(stood, turn)), 1f));
        stood = Off && angle > Flight.TurnFastest * seconds ? Quaternion.Slerp(stood, turn, Flight.TurnFastest * seconds / angle) : turn;
        if (!Off)
            return (point, turn);

        turn = stood;
        var points = Vector3.Transform(Vector3.UnitY, turn);
        if (!chosen)
            Choose(point, points, size, bars, length, thick);
        var way = new Way(point, points, to, size, leaves, round, Beside);
        var s = DeformMath.SmoothStep(0f, 1f, Share);

        // Turned along with its way, without rolling: where that has it now, and at the end.
        var (now, here, before, all) = (way.Points(s), turn, way.Points(0f), turn);
        for (var i = 1; i <= Steps; i++)
        {
            if (s >= (i - 1f) / Steps)
                here = Quaternion.Normalize(Between(before, now) * all);
            var next = way.Points((float)i / Steps);
            all = Quaternion.Normalize(Between(before, next) * all);
            before = next;
        }

        // There its underside is down; where it looks straight up or down itself, toward the feet. What is left to roll for that goes with the way, always the same way round.
        var end = way.Points(1f);
        var feet = to.Hips - to.Head;
        var under = -Vector3.UnitY + (feet.LengthSquared() > 1e-8f ? Vector3.Normalize(feet) * 0.5f : Vector3.Zero);
        var lies = Vector3.Transform(Vector3.UnitZ, all);
        var across = Vector3.Cross(end, lies);
        var left = MathF.Atan2(Vector3.Dot(under, across), Vector3.Dot(under, lies));
        roll = !float.IsFinite(left) ? roll : rolled ? roll + MathF.IEEERemainder(left - roll, MathF.Tau) : left;
        rolled = true;
        return (way.At(s), Quaternion.Normalize(Quaternion.CreateFromAxisAngle(now, roll * s) * here));
    }

    /// <summary> The way that goes least through the body, and of those alike the shortest; what it is in before the opening already does not count. </summary>
    private void Choose(Vector3 point, Vector3 points, float size, ReadOnlySpan<BodyBar> bars, float length, float thick)
    {
        var best = float.MaxValue;
        foreach (var far in Leaves)
        foreach (var side in Rounds)
        {
            var way = new Way(point, points, to, size, far, side, Beside);
            var cost = 0.02f * (far + MathF.Abs(side));
            for (var k = 2; k < 12; k++)
            {
                var (at, back) = (way.At(k / 12f), way.Points(k / 12f) * (length / 4f));
                var deep = 0f;
                for (var j = 0; j <= 4; j++)
                {
                    foreach (var bar in bars)
                        deep = MathF.Max(deep, bar.Deep(at - back * j, thick + Clear * size));
                }

                cost += deep;
            }

            if (cost < best)
                (best, leaves, round) = (cost, far, side);
        }

        chosen = true;
    }

    /// <summary> The least turn that takes one way to another. </summary>
    private static Quaternion Between(Vector3 from, Vector3 to)
    {
        var turn = new Quaternion(Vector3.Cross(from, to), 1f + Vector3.Dot(from, to));
        return turn.LengthSquared() > 1e-8f ? Quaternion.Normalize(turn) : Quaternion.Identity;
    }

    /// <summary> The way itself: a curve from before the opening to the place, and which way it points along it. </summary>
    private readonly struct Way
    {
        private readonly Vector3 from, leaves, comes, spot, points, aims, hips, head;

        public Way(Vector3 point, Vector3 way, in FriendAim place, float size, float far, float side, float beside)
        {
            (from, points, hips, head, spot) = (point, way, place.Hips, place.Head, Spot(place, size, beside));
            aims = Vector3.Normalize(place.At - spot);
            var round = place.Side * (side * size / 0.75f);
            (leaves, comes) = (point - way * (far * size) + round, spot - aims * (Comes * size) + round);
        }

        public Vector3 At(float s)
        {
            var r = 1f - s;
            return from * (r * r * r) + leaves * (3f * r * r * s) + comes * (3f * r * s * s) + spot * (s * s * s);
        }

        /// <summary> As it lay before the opening, then toward the nearest of the body, then at the place. </summary>
        public Vector3 Points(float s)
        {
            var (first, last) = (1f - DeformMath.SmoothStep(0f, 0.45f, s), DeformMath.SmoothStep(0.55f, 1f, s));
            var (at, trunk) = (At(s), head - hips);
            var toward = hips + trunk * Math.Clamp(Vector3.Dot(at - hips, trunk) / MathF.Max(trunk.LengthSquared(), 1e-6f), 0f, 1f) - at;
            toward = toward.LengthSquared() > 1e-8f ? Vector3.Normalize(toward) : aims;
            var way = points * first + toward * (1f - first - last) + aims * last;
            return way.LengthSquared() > 1e-6f ? Vector3.Normalize(way) : aims;
        }
    }
}
