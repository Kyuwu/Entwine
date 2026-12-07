using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;

namespace Entwine.Companions;

/// <summary> Where paths come from: the vnavmesh plugin in the game, made-up walls in the offline checks. </summary>
internal interface IPathSource
{
    /// <summary> It can be asked: the plugin is there and has a mesh for this place. </summary>
    bool Ready { get; }

    /// <summary> Nothing stands in the way on the straight line between the two, at about knee height. </summary>
    bool Clear(Vector3 from, Vector3 to);

    /// <summary> Asks for a way from one point to another, worked out off the game's main thread; null when it cannot be asked now. </summary>
    Task<List<Vector3>>? Ask(Vector3 from, Vector3 to);
}

/// <summary>
/// A companion finding its way round walls and up stairs to its spot. While the straight line to the spot is clear,
/// or the spot is near, it goes straight, as it always did. When something is in the way it asks for a path, keeps
/// going straight until the path is there, then heads for one point of it after the other, and as soon as the
/// straight line is clear again it goes straight once more. A path is asked for again when the spot has moved well
/// away from where the path ends, never more often than <see cref="AskEvery"/>; a path that does not come, or comes
/// empty, means straight lines for a while. Whatever happens, the steering still puts it on its spot when it is
/// too far or too long behind. Plain arithmetic on the ground plane, so the offline checks run it.
/// </summary>
internal sealed class PathFollower
{
    /// <summary> Nearer to its spot than this, in metres, it goes straight. </summary>
    public const float StraightWithin = 1.5f;

    /// <summary> How often a path is asked for at most, in seconds. </summary>
    public const float AskEvery = 0.6f;

    /// <summary> A path is asked for anew once the spot is this far, in metres, from where the path ends. </summary>
    public const float GoalMoved = 1.5f;

    /// <summary> Within this of a point of the path, in metres, it heads for the next. </summary>
    public const float PointWithin = 0.5f;

    /// <summary> A path not there after this many seconds is not waited for. </summary>
    public const float WaitMost = 3f;

    /// <summary> After a path that failed, straight lines for this many seconds. </summary>
    public const float RestAfterFail = 3f;

    private List<Vector3>? path;
    private int next;
    private Vector3 pathGoal;
    private Task<List<Vector3>>? pending;
    private Vector3 pendingGoal;
    private float pendingFor;
    private float sinceAsk = AskEvery;
    private float rest;

    /// <summary> What happened last that the log should hear about, once; empty when nothing new. Read and cleared by whoever logs. </summary>
    public string Said { get; private set; } = string.Empty;

    /// <summary> It heads for a point of a path right now. </summary>
    public bool OnPath => path != null && next < path.Count;

    /// <summary> How many paths came, and how many were asked for, since it was made. </summary>
    public int Asked { get; private set; }

    public int Came { get; private set; }

    /// <summary> How long the way still is along the path, in metres, from here; 0 while it goes straight. </summary>
    public float WayLeft { get; private set; }

    public string TakeSaid()
    {
        var said = Said;
        Said = string.Empty;
        return said;
    }

    public void Reset()
    {
        path = null;
        next = 0;
        pending = null;
        pendingFor = 0f;
        WayLeft = 0f;
    }

    /// <summary>
    /// One frame. <paramref name="position"/> is where the companion is, <paramref name="goal"/> its spot. Returns
    /// the point to head for this frame, or null to go straight to the spot.
    /// </summary>
    public Vector3? Via(Vector3 position, Vector3 goal, float dt, IPathSource? source)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        sinceAsk += dt;
        rest = MathF.Max(0f, rest - dt);
        WayLeft = 0f;

        if (source == null || !source.Ready)
        {
            Reset();
            return null;
        }

        Collect(position, dt);

        // Near, or nothing in the way: straight, and a path that was followed is done with.
        if (Flat(goal - position) <= StraightWithin || source.Clear(position, goal))
        {
            if (path != null)
                Said = "the way is clear again: straight on";
            path = null;
            return null;
        }

        // Something is in the way. A path that still ends near the spot is followed; otherwise one is asked for.
        var fresh = path != null && next < path.Count && Flat(goal - pathGoal) <= GoalMoved;
        if (!fresh && pending == null && rest <= 0f && sinceAsk >= AskEvery)
        {
            sinceAsk = 0f;
            pending = source.Ask(position, goal);
            if (pending != null)
            {
                pendingGoal = goal;
                pendingFor = 0f;
                Asked++;
            }
        }

        if (path == null || next >= path.Count)
            return null;

        // On to the next point once this one is reached, and past points it has gone by.
        while (next < path.Count && Flat(path[next] - position) <= PointWithin)
            next++;

        if (next >= path.Count)
        {
            path = null;
            return null;
        }

        // How far it still is: to the next point, along the rest of the path, and from its end to the spot.
        var left = Flat(path[next] - position);
        for (var i = next + 1; i < path.Count; i++)
            left += Flat(path[i] - path[i - 1]);
        WayLeft = left + Flat(goal - path[^1]);
        return path[next];
    }

    /// <summary> A path that came is taken up; one that failed or took too long is let go. </summary>
    private void Collect(Vector3 position, float dt)
    {
        if (pending == null)
            return;

        if (!pending.IsCompleted)
        {
            pendingFor += dt;
            if (pendingFor > WaitMost)
            {
                pending = null;
                rest = RestAfterFail;
                Said = "no path came in time: straight lines for a moment";
            }

            return;
        }

        var task = pending;
        pending = null;
        if (!task.IsCompletedSuccessfully || task.Result is not { Count: > 0 } points)
        {
            rest = RestAfterFail;
            Said = task.IsFaulted ? $"no path ({task.Exception?.GetBaseException().Message}): straight lines for a moment" : "no path there: straight lines for a moment";
            return;
        }

        var kept = new List<Vector3>(points.Count);
        foreach (var point in points)
        {
            if (float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z))
                kept.Add(point);
        }

        if (kept.Count == 0)
        {
            rest = RestAfterFail;
            Said = "the path made no sense: straight lines for a moment";
            return;
        }

        // The first point is where it was when it asked; it goes on from the first one ahead of it.
        path = kept;
        next = kept.Count > 1 && Flat(kept[0] - position) <= PointWithin * 2f ? 1 : 0;
        pathGoal = pendingGoal;
        Came++;
        Said = $"a path round what is in the way: {kept.Count} points, {Length(kept):F1} m";
    }

    private static float Length(List<Vector3> points)
    {
        var length = 0f;
        for (var i = 1; i < points.Count; i++)
            length += Flat(points[i] - points[i - 1]);
        return length;
    }

    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
}
