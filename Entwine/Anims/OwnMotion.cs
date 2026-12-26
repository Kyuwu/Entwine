using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> One of Entwine's own animations as somebody moves in it, on their own bones: what a clip out of a mod's file is. For a worker, and for one of them at a time. </summary>
internal sealed class OwnMotion : IClipTracks
{
    /// <summary> How far a tail stays from everything, on top of how thick it is, in metres; and how thick that is at its bones and between them. </summary>
    private const float Clear = 0.012f;
    private static readonly float[] Thick = [0.045f, 0.04f, 0.035f, 0.035f, 0.03f, 0.03f, 0.028f, 0.026f, 0.024f, 0.02f];

    private readonly OwnRig rig;
    private readonly OwnRig? with;
    private readonly Func<float, (FigurePose Mine, FigurePose? Theirs)> pose;
    private readonly bool chair;
    private readonly float wide;
    private readonly OwnRig.TailWay tail;
    private readonly int swings;

    public ClipBody Body => rig.Body;
    public Clip Clip { get; }
    public int Tracks => rig.Body.Names.Length;
    public int Frames { get; }
    public float Duration { get; }

    /// <summary> How deep the tail goes into anything at the worst moment, in metres; 0 for clear of all. </summary>
    public float TailIn { get; }

    /// <param name="theirs"> The bones of the other one, for two. </param>
    /// <param name="pose"> The two of them at a moment, whose movement this is first. </param>
    public OwnMotion(ClipBody body, ClipBody? theirs, float seconds, bool chair, IReadOnlyList<FaceCue> faces, Func<float, (FigurePose Mine, FigurePose? Theirs)> pose)
    {
        (rig, with, this.pose, this.chair, Duration, Frames) = (new OwnRig(body), theirs != null ? new OwnRig(theirs) : null, pose, chair, seconds, (int)MathF.Round(seconds * 30f) + 1);
        wide = with != null ? (rig.Legs + with.Legs) * 0.5f : rig.Legs;
        swings = Math.Max(1, (int)MathF.Round(seconds / 2.4f));
        Clip = new Clip { Animation = null!, File = null!, Duration = seconds, Tracks = Tracks, Bones = [.. Enumerable.Range(0, Tracks)], BonesNeeded = Tracks, Faces = faces };
        if (rig.Tailed)
            (tail, TailIn) = FindWay();
    }

    private void Pose(float time)
    {
        var (mine, theirs) = pose(Math.Clamp(time, 0f, Duration));
        var breath = 0.7f * MathF.Sin(MathF.Tau * swings * time / Duration);
        rig.Stand(mine, theirs, with, wide, chair, breath);
        if (with == null || theirs is not { } them)
        {
            rig.Hold(mine, null, null);
            return;
        }

        with.Stand(them, mine, rig, wide, chair, breath);
        rig.Hold(mine, with, them);
        with.Hold(them, rig, mine);
    }

    public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
    {
        Pose(time);
        rig.Tail(tail, swings * time / Duration);
        var hips = Body.IndexOf("n_hara");
        for (var i = 0; i < Tracks; i++)
        {
            if (wanted.Length > 0 && !wanted[i])
                continue;

            var rest = Body.Rest[i];
            into[i] = new QsTransform(i == hips ? new Vector4(rig.HipsLocal, 0f) : rest.Translation, rig.Local[i] == default ? Quaternion.Normalize(rest.Rotation) : rig.Local[i], rest.Scale);
        }
    }

    public void Check()
    {
    }

    /// <summary> Looks for one way to hold the tail that is clear of both bodies and the floor all the time, and as near to how a tail hangs as that goes: one way for all of it, so it never leaps. </summary>
    private (OwnRig.TailWay Way, float In) FindWay()
    {
        const int moments = 10;
        var solid = new (Vector3 From, Vector3 To, float Round, bool Own)[moments][];
        var (first, second) = (new List<OwnRig.TailWay>(), (Way: default(OwnRig.TailWay), Cost: float.MaxValue, In: 0f));
        var states = new (Quaternion[] Local, Vector3 Hips)[moments];
        for (var m = 0; m < moments; m++)
        {
            Pose(Duration * m / moments);
            var all = new List<(Vector3, Vector3, float, bool)>();
            foreach (var (from, to, round) in OwnRig.Solid)
            {
                all.Add((rig.Joints[(int)from], rig.Joints[(int)to], round * MathF.Max(rig.Legs, 0.92f), true));
                if (with != null)
                    all.Add((with.Joints[(int)from], with.Joints[(int)to], round * MathF.Max(with.Legs, 0.92f), false));
            }

            (solid[m], states[m]) = ([.. all], ((Quaternion[])rig.Local.Clone(), rig.HipsLocal));
        }

        foreach (var up in new[] { -34f, -14f, 6f, 24f, 42f, 60f, 80f, 100f })
            foreach (var side in new[] { 0f, 25f, -25f, 50f, -50f, 78f, -78f })
                foreach (var curl in new[] { 11f, 18f, 5f, 0f, -9f, -18f })
                    foreach (var sweep in new[] { 0f, 13f, -13f })
                        first.Add(new OwnRig.TailWay(up, side, curl, sweep, 7f));

        // First roughly, at every other moment and without the wag, and then the best of those with all of it.
        var rough = first.Select(way => (Way: way, Cost: Cost(way with { Wag = 0f }, 3, out _))).OrderBy(w => w.Cost).Take(30).ToArray();
        foreach (var (way, _) in rough)
        {
            foreach (var wag in new[] { 7f, 3f, 0f })
            {
                var one = way with { Wag = wag };
                var cost = Cost(one, 1, out var deep) + (7f - wag) * 0.002f;
                if (cost < second.Cost)
                    second = (one, cost, deep);
            }
        }

        return (second.Way, second.In);

        float Cost(in OwnRig.TailWay way, int step, out float deep)
        {
            Span<Vector3> points = stackalloc Vector3[10];
            var (cost, most) = (0.0012f * MathF.Abs(way.Up + 14f) / 10f + 0.0014f * MathF.Abs(way.Side) / 10f + 0.0014f * MathF.Abs(way.Curl - 11f) / 5f + 0.0006f * MathF.Abs(way.Sweep - 4f) / 5f, 0f);
            for (var m = 0; m < moments; m += step)
            {
                rig.Back(states[m].Local, states[m].Hips);
                rig.Tail(way, swings * (float)m / moments);
                rig.TailPoints(points);
                for (var k = 1; k < points.Length; k++)
                {
                    var worst = MathF.Max(Thick[k] - points[k].Y + 0.004f, 0f);
                    for (var i = 0; i < solid[m].Length; i++)
                    {
                        // It begins inside its own hips and beside its own thighs.
                        ref readonly var part = ref solid[m][i];
                        if (part.Own && k < 3 && i < 1 || part.Own && k < 2)
                            continue;
                        worst = MathF.Max(worst, part.Round + Thick[k] + Clear - Off(points[k], part.From, part.To));
                    }

                    most = MathF.Max(most, worst - Clear);
                    cost += worst * worst * 40f / moments * step;
                }
            }

            deep = MathF.Max(most, 0f);
            return cost;
        }
    }

    internal static float Off(Vector3 point, Vector3 from, Vector3 to)
    {
        var line = to - from;
        var share = Math.Clamp(Vector3.Dot(point - from, line) / MathF.Max(line.LengthSquared(), 1e-8f), 0f, 1f);
        return Vector3.Distance(point, from + line * share);
    }
}
