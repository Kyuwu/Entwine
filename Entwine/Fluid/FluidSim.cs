using System;
using System.Numerics;

namespace Entwine.Fluid;

/// <summary> Where a drop is: nowhere (a free slot), flying, on someone's skin, or lying on the floor. </summary>
internal enum DropState : byte
{
    Free = 0,
    Air = 1,
    Stuck = 2,
    Floor = 3,
}

/// <summary> A point of someone's skin a drop met: whose body, which of its points, where it is and which way it faces, in the world. </summary>
internal readonly record struct SkinHit(int Body, int Point, Vector3 At, Vector3 Normal);

/// <summary> What the drops ask of the scene they fly through: the bodies' skin as it is this frame and the floor. </summary>
internal interface IFluidWorld
{
    /// <summary> The first skin a drop of this size meets on its way from one point to another; <paramref name="skipBody"/> is a body it may not land on (-1 for none). </summary>
    bool Hit(Vector3 from, Vector3 to, float radius, int skipBody, out SkinHit hit);

    /// <summary> Where a point of a body's skin is now and which way it faces; false where that body or point is gone. </summary>
    bool SkinAt(int body, int point, out Vector3 at, out Vector3 normal);

    /// <summary> The point of a body's skin nearest a place, within a distance; -1 for none (or where that body's skin is not all placed this frame). </summary>
    int Nearest(int body, Vector3 at, float within);

    /// <summary> As <see cref="Nearest(int, Vector3, float)"/>, among the points whose skin faces about the way given (not across a fold, nor on a leg pressed against it). </summary>
    int Nearest(int body, Vector3 at, float within, Vector3 facing) => Nearest(body, at, within);

    /// <summary> From one point of a body's skin over its neighbours toward a place: the nearest point to it that is found (the same point where none is nearer). </summary>
    int Toward(int body, int point, Vector3 target);

    /// <summary> How high the floor is under a place; NaN where there is none to be found. </summary>
    float FloorUnder(Vector3 at);
}

/// <summary>
/// The cum itself: drops that fly, tie together into strings that stretch and snap, cling to each other, land and stick on skin, run down it, drip off it
/// on strings of their own, and pool on the floor. Plain numbers, no game types: the scene (FluidScene) feeds it and draws it.
/// </summary>
/// <remarks> Written for Entwine from the usual methods: position-based dynamics with distance constraints for the strings, XSPH-style smoothing for
/// how thick it is, and drops kept by the skin point they landed on so they follow the body for free. </remarks>
internal sealed class FluidSim
{
    /// <summary> Gravity, in metres a second squared, down the world's Y. </summary>
    public static readonly Vector3 Gravity = new(0f, -9.81f, 0f);

    /// <summary> How many drops there are at the most, and how many the user may ask for. </summary>
    public const int MostDrops = 6000, LeastDrops = 500;

    /// <summary> Air drag, per second; and how much a string between two flying drops may stretch before it snaps, as times its length. </summary>
    public const float Drag = 0.35f, SnapAt = 3.5f;

    /// <summary> How far a drop on skin runs per second at most (a heavy run on steep skin), and from how many neighbours it counts as heavy. </summary>
    public const float RunMost = 0.05f, HeavyFrom = 5f;

    /// <summary> How long a drop on skin keeps running, in seconds (it slows over this time and then stays). </summary>
    public const float RunsFor = 4f;

    /// <summary>
    /// How close two drops on the same skin run into one, as times their radii together, and how big one may grow so (metres): side by side runs join
    /// into fewer, heavier ones that run on further, as cum does, instead of a curtain of beads.
    /// </summary>
    public const float MergeWithin = 0.75f, MergeMost = 0.008f;

    /// <summary> How many points of the skin a drop's run is remembered by (the newest kept), and how far apart they are at least, in metres. </summary>
    public const int TrailPoints = 10;
    public const float TrailStep = 0.007f;

    // The skin points a drop on skin has run over since it landed, oldest first.
    private int[] trail = [];
    private byte[] trailCount = [];

    /// <summary> How long a drop takes to fade once its time is up, in seconds; a drop that has been in the air this long without landing is let go. </summary>
    public const float FadeFor = 3f, AirMost = 12f;

    /// <summary> How far a drop sits out of the skin, as a share of its size, and how much flatter it is there and on the floor. </summary>
    public const float SitsOut = 0.35f, CoatFlat = 0.45f, PoolFlat = 0.25f;

    private readonly IFluidWorld world;

    public int Capacity { get; private set; }

    public readonly Vector3[] At, Velocity, Spread;
    private readonly Vector3[] predicted, offset;
    public readonly float[] Radius, Age, Stays, Fade;
    public readonly DropState[] State;

    /// <summary> Each drop's string: the drop it hangs on (-1 for none) and how long the string is at rest. </summary>
    public readonly int[] Link;
    private readonly float[] rest, snap;

    /// <summary> How many times each slot has been let go: a string, a shot or a flow that holds on to a slot checks it is still the drop it meant. </summary>
    public readonly int[] Generation;
    private readonly int[] linkGeneration;

    /// <summary> Whose cum it is (a look of <see cref="FluidScene"/>), and the body it may not land on as it leaves (its own giver's, for a moment). </summary>
    public readonly byte[] Owner;
    private readonly int[] skip;
    private readonly float[] skipFor;

    /// <summary> On skin: whose body, which point, and the way the skin faces there. </summary>
    public readonly int[] Body, Point;
    public readonly Vector3[] Normal;

    /// <summary> How many neighbours each drop on skin has close by, from the last step: what makes it heavy enough to run and drip. </summary>
    private readonly byte[] crowd;
    private readonly float[] dripWait, airFor;

    private readonly int[] freeList;
    private int freeCount;

    // The neighbours: a fixed table of cells hashed from their coordinates (two cells sharing a slot only cost a few extra checks).
    private const int Cells = 8192;
    private readonly int[] head = new int[Cells];
    private readonly int[] next;
    private float cell = 0.02f;

    /// <summary> How many drops there are now, by where they are. </summary>
    public int Flying { get; private set; }
    public int OnSkin { get; private set; }
    public int OnFloor { get; private set; }

    /// <summary> How many slots are in use (the drawer looks through these). </summary>
    public int Used { get; private set; }

    /// <summary> A drop landed this step: where, and whether on skin (else the floor); for sounds and the eyes. </summary>
    public event Action<Vector3, bool, int>? Landed;

    public FluidSim(IFluidWorld world, int capacity = MostDrops)
    {
        this.world = world;
        Capacity = Math.Clamp(capacity, 16, MostDrops);
        var n = Capacity;
        (At, Velocity, Spread, predicted, offset, Normal) = (new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n]);
        (Radius, Age, Stays, Fade, rest, skipFor, dripWait) = (new float[n], new float[n], new float[n], new float[n], new float[n], new float[n], new float[n]);
        snap = new float[n];
        (Generation, linkGeneration) = (new int[n], new int[n]);
        airFor = new float[n];
        State = new DropState[n];
        (Link, skip, Body, Point, next) = (new int[n], new int[n], new int[n], new int[n], new int[n]);
        Owner = new byte[n];
        crowd = new byte[n];
        (trail, trailCount) = (new int[n * TrailPoints], new byte[n]);
        freeList = new int[n];
        Array.Fill(head, -1);
        Clear();
    }

    /// <summary> Every drop gone. </summary>
    public void Clear()
    {
        Array.Clear(State);
        Array.Fill(Link, -1);
        for (var i = 0; i < Capacity; i++)
            freeList[i] = Capacity - 1 - i;
        freeCount = Capacity;
        Used = 0;
        Flying = OnSkin = OnFloor = 0;
    }

    /// <summary> Every drop of one owner gone (a clean on that one's screen). </summary>
    public void Clear(byte owner)
    {
        for (var i = 0; i < Used; i++)
        {
            if (State[i] != DropState.Free && Owner[i] == owner)
                Release(i);
        }
    }

    /// <summary> Every drop on one body's skin let go: it falls (that body's skin is gone, or changed). </summary>
    public void Drop(int body)
    {
        for (var i = 0; i < Used; i++)
        {
            if (State[i] == DropState.Stuck && Body[i] == body)
                Unstick(i);
        }
    }

    // A body's skin being measured anew: where each drop on it and each point of their runs is, and which way the skin faces there, to put them on the
    // new skin.
    private Vector3[] held = [], heldFacing = [], heldAt = [], heldAtFacing = [];
    private bool[] holding = [];

    /// <summary> Before a body's skin is taken anew: where each drop on it and each point of their runs is now (see <see cref="Reattach"/>). </summary>
    public void Hold(int body)
    {
        if (holding.Length < Capacity)
        {
            (held, heldFacing) = (new Vector3[Capacity * TrailPoints], new Vector3[Capacity * TrailPoints]);
            (heldAt, heldAtFacing, holding) = (new Vector3[Capacity], new Vector3[Capacity], new bool[Capacity]);
        }

        for (var i = 0; i < Used; i++)
        {
            if (State[i] != DropState.Stuck || Body[i] != body)
                continue;

            holding[i] = true;
            // Its own place on the skin (else where it was last).
            (heldAt[i], heldAtFacing[i]) = world.SkinAt(body, Point[i], out var on, out var onFacing)
                ? (on + offset[i], SafeNormal(onFacing))
                : (At[i] - Normal[i] * Radius[i] * SitsOut, Normal[i]);
            for (var k = 0; k < trailCount[i]; k++)
            {
                var slot = i * TrailPoints + k;
                (held[slot], heldFacing[slot]) = world.SkinAt(body, trail[slot], out var at, out var facing) ? (at, SafeNormal(facing)) : (new Vector3(float.NaN), Vector3.UnitY);
            }
        }
    }

    /// <summary>
    /// Once the new skin is placed: each drop held on that body moved to the point of the new skin nearest it, and its run to the points nearest where it
    /// ran. A drop with no skin near it falls.
    /// </summary>
    public void Reattach(int body)
    {
        for (var i = 0; i < Used && i < holding.Length; i++)
        {
            // Only this body's: the other may be held in the same frame.
            if (!holding[i] || Body[i] != body)
                continue;

            holding[i] = false;
            if (State[i] != DropState.Stuck)
                continue;

            var under = heldAt[i];
            var point = world.Nearest(body, under, 0.02f, heldAtFacing[i]);
            if (point < 0 || !world.SkinAt(body, point, out var skinAt, out var normal))
            {
                Unstick(i);
                continue;
            }

            normal = SafeNormal(normal);
            (Point[i], Normal[i]) = (point, normal);
            var along = under - skinAt;
            along -= normal * Vector3.Dot(along, normal);
            offset[i] = along.LengthSquared() < 0.012f * 0.012f ? along : Vector3.Normalize(along) * 0.012f;
            At[i] = skinAt + offset[i] + normal * Radius[i] * SitsOut;
            predicted[i] = At[i];

            var (kept, last) = (0, -1);
            for (var k = 0; k < trailCount[i]; k++)
            {
                var was = held[i * TrailPoints + k];
                var p = float.IsFinite(was.X) ? world.Nearest(body, was, 0.02f, heldFacing[i * TrailPoints + k]) : -1;
                if (p < 0 || p == last)
                    continue;

                trail[i * TrailPoints + kept++] = p;
                last = p;
            }

            trailCount[i] = (byte)kept;
        }
    }

    /// <summary> Every drop on skin let go of the body index it was on (bodies are numbered anew): those of a body that is still there take its new number. </summary>
    public void Renumber(ReadOnlySpan<int> newIndex)
    {
        for (var i = 0; i < Used; i++)
        {
            if (State[i] != DropState.Stuck)
                continue;

            var b = Body[i];
            var to = b >= 0 && b < newIndex.Length ? newIndex[b] : -1;
            if (to < 0)
                Unstick(i);
            else
                Body[i] = to;
        }
    }

    /// <summary> A new flying drop; -1 when there is no room left (the oldest landed drops make room first). </summary>
    public int Emit(Vector3 at, Vector3 velocity, float radius, byte owner, float stays, int linkTo = -1, int skipBody = -1, float skipFor = 0.25f)
    {
        if (!float.IsFinite(at.X + at.Y + at.Z + velocity.X + velocity.Y + velocity.Z) || !(radius > 0f))
            return -1;

        if (freeCount == 0 && !MakeRoom())
            return -1;

        var i = freeList[--freeCount];
        Used = Math.Max(Used, i + 1);
        State[i] = DropState.Air;
        (At[i], predicted[i], Velocity[i], Spread[i], offset[i], Normal[i]) = (at, at, velocity, Vector3.Zero, Vector3.Zero, Vector3.UnitY);
        (Radius[i], Age[i], Stays[i], Fade[i], Owner[i]) = (radius, 0f, stays, 1f, owner);
        (Body[i], Point[i], crowd[i], dripWait[i], airFor[i]) = (-1, -1, 0, 0f, 0f);
        (skip[i], this.skipFor[i]) = (skipBody, skipFor);
        trailCount[i] = 0;
        Link[i] = -1;
        if (linkTo >= 0 && linkTo < Capacity && State[linkTo] != DropState.Free && linkTo != i)
        {
            Link[i] = linkTo;
            linkGeneration[i] = Generation[linkTo];
            rest[i] = MathF.Max(Vector3.Distance(at, At[linkTo]), 0.2f * (radius + Radius[linkTo]));
            snap[i] = MathF.Max(rest[i] * SnapAt, rest[i] + 0.004f);
        }

        Flying++;
        return i;
    }

    /// <summary> A drop put straight onto someone's skin (what seeps out of an opening): -1 where there is no room or no skin there. </summary>
    public int Place(int body, int point, float radius, byte owner, float stays, int linkTo = -1)
    {
        if (!world.SkinAt(body, point, out var at, out var normal))
            return -1;

        var i = Emit(at + normal * radius * SitsOut, Vector3.Zero, radius, owner, stays, linkTo);
        if (i < 0)
            return -1;

        Stick(i, new SkinHit(body, point, at, normal), quiet: true);
        return i;
    }

    /// <summary> How many points of skin a drop on skin has run over since it landed (where it landed first). </summary>
    public int TrailCount(int i) => State[i] == DropState.Stuck ? trailCount[i] : 0;

    /// <summary> Where one point of a drop's run is now (0 where it landed) and which way the skin faces there; false where that skin is gone. </summary>
    public bool TrailAt(int i, int k, out Vector3 at, out Vector3 normal)
    {
        (at, normal) = (Vector3.Zero, Vector3.UnitY);
        return k >= 0 && k < TrailCount(i) && world.SkinAt(Body[i], trail[i * TrailPoints + k], out at, out normal);
    }

    /// <summary> A point a drop ran over, kept at the end of its run (the oldest let go when there are too many). </summary>
    private void Remember(int i, int point)
    {
        var count = trailCount[i];
        var at = i * TrailPoints;
        if (count > 0)
        {
            var last = trail[at + count - 1];
            if (last == point || !world.SkinAt(Body[i], last, out var was, out _) || !world.SkinAt(Body[i], point, out var now, out _) || Vector3.Distance(was, now) < TrailStep)
                return;

            // A run goes down: a step to the side or up (handed to a point beside it) is not part of it.
            var step = now - was;
            if (-step.Y < 0.3f * step.Length())
                return;
        }

        if (count == TrailPoints)
        {
            Array.Copy(trail, at + 1, trail, at, TrailPoints - 1);
            count--;
        }

        trail[at + count] = point;
        trailCount[i] = (byte)(count + 1);
    }

    /// <summary> The drop this one hangs on, if that is still the same drop (not let go, its slot not handed to another since). </summary>
    public bool Linked(int i, out int j)
    {
        j = Link[i];
        if (j < 0)
            return false;

        if (State[j] != DropState.Free && Generation[j] == linkGeneration[i])
            return true;

        Link[i] = j = -1;
        return false;
    }

    /// <summary> A slot still holds the drop it held when <paramref name="generation"/> was read. </summary>
    public bool Alive(int i, int generation) => i >= 0 && i < Capacity && State[i] != DropState.Free && Generation[i] == generation;

    /// <summary> How far a drop's string may be drawn out before it snaps, in metres from where it hangs. </summary>
    public void SnapsAt(int i, float length)
    {
        if (i >= 0 && i < Capacity && Link[i] >= 0)
            snap[i] = MathF.Max(length, rest[i] + 0.002f);
    }

    /// <summary> How heavy a drop is, from how many are crowded round it: 0 alone, 1 at <see cref="HeavyFrom"/> or more. </summary>
    public float Heaviness(int i) => Math.Clamp(crowd[i] / HeavyFrom, 0f, 1f);

    /// <summary> One frame: <paramref name="run"/> scales how readily drops on skin run (0 to 1, by thickness), the same for both bodies' cum. </summary>
    public void Step(float dt, float run = 0.5f, float viscosity = 0.5f) => Step(dt, [run, run], [viscosity, viscosity]);

    /// <summary> One frame, each body's cum by its own thickness: <paramref name="run"/> and <paramref name="viscosity"/> have one each, by <see cref="Owner"/>. </summary>
    public void Step(float dt, ReadOnlySpan<float> run, ReadOnlySpan<float> viscosity)
    {
        if (!(dt > 0f) || Used == 0 || run.Length < 2 || viscosity.Length < 2)
            return;

        // As much time as went by, in substeps of no more than 25 ms: below 20 frames a second the drops would otherwise move slower than they are shot.
        dt = MathF.Min(dt, 0.1f);
        var substeps = Math.Clamp((int)MathF.Ceiling(dt / 0.025f), 2, 4);
        var h = dt / substeps;
        Span<float> stretch = [StretchSpeed(viscosity[0]), StretchSpeed(viscosity[1])];
        for (var s = 0; s < substeps; s++)
            Substep(h, run, viscosity, stretch, s == 0);

        Tick(dt);
    }

    /// <summary> How fast a string under its own weight is drawn out, in metres a second for a drop of half a centimetre: thin cum faster than thick. </summary>
    public static float StretchSpeed(float viscosity) => 0.012f + 0.05f * (1f - Math.Clamp(viscosity, 0f, 1f));

    private void Substep(float dt, ReadOnlySpan<float> run, ReadOnlySpan<float> viscosity, ReadOnlySpan<float> stretch, bool countCrowd)
    {
        // Flying drops: gravity and drag, then where they want to go.
        var damp = MathF.Max(0f, 1f - Drag * dt);
        for (var i = 0; i < Used; i++)
        {
            if (State[i] != DropState.Air)
                continue;

            Velocity[i] = (Velocity[i] + Gravity * dt) * damp;
            predicted[i] = At[i] + Velocity[i] * dt;
            if (skipFor[i] > 0f)
                skipFor[i] -= dt;
        }

        // Drops on skin ride it, and run down it when heavy.
        for (var i = 0; i < Used; i++)
        {
            if (State[i] == DropState.Stuck)
                Ride(i, dt, run[Math.Min((int)Owner[i], 1)]);
            else if (State[i] == DropState.Floor)
                predicted[i] = At[i];
        }

        // Strings: each drop held to the one it hangs on, stretching like goo and snapping when pulled too far.
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < Used; i++)
            {
                if (State[i] == DropState.Free || !Linked(i, out var j))
                    continue;

                var mineMoves = State[i] == DropState.Air;
                var theirsMoves = State[j] == DropState.Air;
                if (!mineMoves && !theirsMoves)
                    continue;

                var d = predicted[i] - predicted[j];
                var length = d.Length();
                if (length < 1e-6f)
                    continue;

                if (length > snap[i])
                {
                    Link[i] = -1;
                    continue;
                }

                if (length <= rest[i])
                    continue;

                var weight = Math.Clamp(Radius[i] * Radius[i] / (0.005f * 0.005f), 0.3f, 3f);
                rest[i] = MathF.Min(length, rest[i] + stretch[Math.Min((int)Owner[i], 1)] * weight * dt);
                var fix = (length - rest[i]) / length * d;
                if (mineMoves && theirsMoves)
                {
                    predicted[i] -= 0.5f * fix;
                    predicted[j] += 0.5f * fix;
                }
                else if (mineMoves)
                {
                    predicted[i] -= fix;
                }
                else
                {
                    predicted[j] += fix;
                }
            }
        }

        // Thickness: flying drops near each other keep apart a little, pull together a little, and move alike.
        Neighbours(dt, viscosity, countCrowd);

        // Where the flying drops end up: on skin, on the floor, or on through the air.
        for (var i = 0; i < Used; i++)
        {
            if (State[i] != DropState.Air)
                continue;

            var to = predicted[i];
            var skipBody = skipFor[i] > 0f ? skip[i] : -1;
            if (world.Hit(At[i], to, Radius[i], skipBody, out var hit))
            {
                Stick(i, hit, quiet: false);
                continue;
            }

            var floor = world.FloorUnder(to);
            if (float.IsFinite(floor) && to.Y - Radius[i] * PoolFlat < floor && At[i].Y >= floor - 0.05f)
            {
                Pool(i, floor);
                continue;
            }

            Velocity[i] = (to - At[i]) / dt;
            At[i] = to;
        }
    }

    /// <summary>
    /// The drops near each other. Flying ones keep apart where they overlap, pull softly together and move alike (how thick it is), every substep; drops on
    /// skin only count how many are round them (what makes them heavy enough to run and drip), once a frame. Drops on the floor take no part: they cost nothing.
    /// </summary>
    private void Neighbours(float dt, ReadOnlySpan<float> viscosity, bool countCrowd)
    {
        var biggest = 0.004f;
        var flying = 0;
        for (var i = 0; i < Used; i++)
        {
            var state = State[i];
            if (state is DropState.Air or DropState.Stuck)
                biggest = MathF.Max(biggest, Radius[i]);
            if (state == DropState.Air)
                flying++;
        }

        if (flying == 0 && !countCrowd)
            return;

        cell = 2.2f * biggest;
        Array.Fill(head, -1);
        for (var i = 0; i < Used; i++)
        {
            if (State[i] is not (DropState.Air or DropState.Stuck))
                continue;

            var slot = Slot(predicted[i]);
            next[i] = head[slot];
            head[slot] = i;
        }

        Span<float> smoothOf = [Math.Clamp(viscosity[0], 0f, 1f) * 0.3f, Math.Clamp(viscosity[1], 0f, 1f) * 0.3f];
        var enough = (int)(HeavyFrom * 2f);
        for (var i = 0; i < Used; i++)
        {
            var state = State[i];
            if (state == DropState.Stuck && countCrowd)
            {
                if (MergeRound(i))
                    crowd[i] = (byte)CountRound(i, enough);
                continue;
            }

            if (state != DropState.Air)
                continue;

            var p = predicted[i];
            var (cx, cy, cz) = CellOf(p);
            var velocitySum = Vector3.Zero;
            var weightSum = 0f;
            var push = Vector3.Zero;
            for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
            for (var dz = -1; dz <= 1; dz++)
            {
                for (var j = head[Hash(cx + dx, cy + dy, cz + dz)]; j >= 0; j = next[j])
                {
                    if (j == i || State[j] != DropState.Air)
                        continue;

                    var d = p - predicted[j];
                    var reach = Radius[i] + Radius[j];
                    var distance2 = d.LengthSquared();
                    if (distance2 > reach * reach * 1.44f || distance2 < 1e-12f)
                        continue;

                    var distance = MathF.Sqrt(distance2);
                    var near = 1f - distance / (1.2f * reach);
                    velocitySum += (Velocity[j] - Velocity[i]) * near;
                    weightSum += near;

                    // Kept apart where they overlap too far (drops of a string may touch), else pulled softly together.
                    var overlap = 0.8f * reach - distance;
                    if (overlap > 0f && Link[i] != j && Link[j] != i)
                        push += d / distance * (overlap * 0.25f);
                    else
                        push -= d / distance * (near * reach * 0.02f);
                }
            }

            // Keeping apart and together only shifts the drop (where it is and where it goes alike), so it never turns into speed and throws
            // drops about; moving alike goes into where it ends up, so it lasts into its speed (worked out from the move at the end of the substep).
            At[i] += push;
            predicted[i] += push + (weightSum > 0f ? velocitySum / weightSum * smoothOf[Math.Min((int)Owner[i], 1)] * dt : Vector3.Zero);
        }
    }

    /// <summary> How many drops on skin or in the air are close round one, up to <paramref name="most"/>. </summary>
    /// <summary> Drops on the same skin that touch this one taken into it (or it into a bigger one): false where it is gone so. </summary>
    private bool MergeRound(int i)
    {
        var p = predicted[i];
        var (cx, cy, cz) = CellOf(p);
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var j = head[Hash(cx + dx, cy + dy, cz + dz)]; j >= 0; j = next[j])
            {
                if (j == i || State[j] != DropState.Stuck || Body[j] != Body[i] || Owner[j] != Owner[i])
                    continue;

                var reach = (Radius[i] + Radius[j]) * MergeWithin;
                if (Vector3.DistanceSquared(p, predicted[j]) > reach * reach)
                    continue;

                var joined = MathF.Cbrt(Radius[i] * Radius[i] * Radius[i] + Radius[j] * Radius[j] * Radius[j]);
                if (joined > MergeMost)
                    continue;

                // The bigger keeps its place and its run; it is as fresh as the fresher (so it runs on) and stays as long as the longer.
                var (keep, gone) = Radius[i] >= Radius[j] ? (i, j) : (j, i);
                Radius[keep] = joined;
                Age[keep] = MathF.Min(Age[keep], Age[gone]);
                Stays[keep] = MathF.Max(Stays[keep], Stays[gone]);
                Fade[keep] = MathF.Max(Fade[keep], Fade[gone]);
                Spread[keep].X = MathF.Max(Spread[keep].X, Spread[gone].X);
                Release(gone);
                if (gone == i)
                    return false;
            }
        }

        return true;
    }

    private int CountRound(int i, int most)
    {
        var count = 0;
        var p = predicted[i];
        var (cx, cy, cz) = CellOf(p);
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var j = head[Hash(cx + dx, cy + dy, cz + dz)]; j >= 0; j = next[j])
            {
                if (j == i)
                    continue;

                var reach = (Radius[i] + Radius[j]) * 1.2f;
                if (Vector3.DistanceSquared(p, predicted[j]) <= reach * reach && ++count >= most)
                    return count;
            }
        }

        return count;
    }

    /// <summary> A drop meets skin: kept by that point from now on, a little flatter, and slowed to nothing. </summary>
    private void Stick(int i, in SkinHit hit, bool quiet)
    {
        if (State[i] == DropState.Air)
            Flying--;
        State[i] = DropState.Stuck;
        OnSkin++;
        (Body[i], Point[i], Normal[i]) = (hit.Body, hit.Point, SafeNormal(hit.Normal));
        trailCount[i] = 0;
        if (i < holding.Length)
            holding[i] = false;
        Remember(i, hit.Point);
        var along = (At[i] - hit.At) - Normal[i] * Vector3.Dot(At[i] - hit.At, Normal[i]);
        offset[i] = along.LengthSquared() < 0.012f * 0.012f ? along : Vector3.Normalize(along) * 0.012f;

        // A fast drop spreads wider where it lands.
        var speed = Velocity[i].Length();
        Spread[i] = new Vector3(Math.Clamp(1.2f + speed * 0.25f, 1.2f, 2.2f), 0f, 0f);
        Velocity[i] = Vector3.Zero;
        At[i] = hit.At + offset[i] + Normal[i] * Radius[i] * SitsOut;
        predicted[i] = At[i];
        if (!quiet)
            Landed?.Invoke(At[i], true, Body[i]);
    }

    /// <summary> A drop that falls off skin it can no longer keep to. </summary>
    private void Unstick(int i)
    {
        if (State[i] != DropState.Stuck)
            return;

        OnSkin--;
        Flying++;
        State[i] = DropState.Air;
        trailCount[i] = 0;
        if (i < holding.Length)
            holding[i] = false;
        (Body[i], Point[i], skip[i], skipFor[i], airFor[i]) = (-1, -1, -1, 0f, 0f);
        Velocity[i] = Vector3.Zero;
        predicted[i] = At[i];
    }

    private void Pool(int i, float floor)
    {
        Flying--;
        OnFloor++;
        State[i] = DropState.Floor;
        var speed = Velocity[i].Length();
        Spread[i] = new Vector3(Math.Clamp(1.3f + speed * 0.15f, 1.3f, 2.4f), 0f, 0f);
        Normal[i] = Vector3.UnitY;
        Velocity[i] = Vector3.Zero;
        // Splashed out a little, the harder the more: drops that fall in one place make a puddle that grows, not one spot.
        var angle = MathF.Tau * Hash01(i, (int)(Age[i] * 1000f));
        var reach = MathF.Min(0.035f, Radius[i] * (1f + speed) * (0.5f + Hash01(i + 7, (int)(Age[i] * 1000f))));
        At[i] = new Vector3(predicted[i].X + MathF.Cos(angle) * reach, floor + Radius[i] * PoolFlat * 0.5f, predicted[i].Z + MathF.Sin(angle) * reach);
        predicted[i] = At[i];
        Landed?.Invoke(At[i], false, -1);
    }

    /// <summary> A drop on skin this substep: where its point is now, and a run down the skin when it is heavy; one heavy enough under an overhang lets a drip down. </summary>
    private void Ride(int i, float dt, float run)
    {
        if (!world.SkinAt(Body[i], Point[i], out var skinAt, out var normal))
        {
            Unstick(i);
            return;
        }

        normal = SafeNormal(normal);
        Normal[i] = normal;
        var heavy = Heaviness(i);
        var downhill = Gravity - normal * Vector3.Dot(Gravity, normal);
        var steep = downhill.Length() / Gravity.Length();
        // It runs while fresh and slows to a stop as it leaves itself behind on the skin: a few centimetres, not on and on.
        var speed = RunMost * Math.Clamp(run, 0f, 1f) * heavy * steep * (0.4f + 0.6f * Radius[i] / 0.005f) * MathF.Exp(-Age[i] / RunsFor);
        if (speed > 1e-5f && downhill.LengthSquared() > 1e-8f)
            offset[i] += Vector3.Normalize(downhill) * speed * dt;

        // Kept on the skin's plane, and handed to the next point along once it has run past this one.
        offset[i] -= normal * Vector3.Dot(offset[i], normal);
        if (offset[i].LengthSquared() > 0.008f * 0.008f)
        {
            var nearer = world.Toward(Body[i], Point[i], skinAt + offset[i]);
            if (nearer >= 0 && nearer != Point[i] && world.SkinAt(Body[i], nearer, out var nextAt, out var nextNormal))
            {
                var was = skinAt + offset[i];
                (Point[i], skinAt, normal) = (nearer, nextAt, SafeNormal(nextNormal));
                Remember(i, nearer);
                offset[i] = was - skinAt;
                offset[i] -= normal * Vector3.Dot(offset[i], normal);
                Normal[i] = normal;
            }

            if (offset[i].LengthSquared() > 0.02f * 0.02f)
                offset[i] = Vector3.Normalize(offset[i]) * 0.02f;
        }

        At[i] = skinAt + offset[i] + normal * Radius[i] * SitsOut;
        predicted[i] = At[i];

        // Hanging under skin that faces down (a chin, the underside of a breast, the edge of an opening) a heavy drop lets a drip down on a string.
        dripWait[i] -= dt;
        if (normal.Y < -0.5f && heavy >= 0.8f && dripWait[i] <= 0f && Age[i] > 0.6f)
        {
            dripWait[i] = 1.2f + 0.8f * Hash01(i, (int)(Age[i] * 10f));
            Drip(i, normal);
        }
        else if (normal.Y < -0.6f && heavy >= 0.4f && dripWait[i] <= 0f && Age[i] > 1.5f && Hash01(i, (int)(Age[i] * 4f)) < 0.02f)
        {
            // A lighter drop under steep skin falls off whole, now and then: off the skin a little and not caught by the same body at once, as a drip.
            var body = Body[i];
            dripWait[i] = 2f;
            Unstick(i);
            (skip[i], skipFor[i]) = (body, 0.12f);
            At[i] += normal * Radius[i] * 0.3f;
            Velocity[i] = normal * 0.05f;
            predicted[i] = At[i];
        }
    }

    /// <summary> A drop on skin lets go and hangs on a string from the nearest drop that stays there, drawing it out under its weight until it snaps. </summary>
    private void Drip(int i, Vector3 normal)
    {
        var body = Body[i];
        var holder = -1;
        var best = float.MaxValue;
        var reach = 3f * Radius[i] + 0.004f;
        var (cx, cy, cz) = CellOf(predicted[i]);
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var j = head[Hash(cx + dx, cy + dy, cz + dz)]; j >= 0; j = next[j])
            {
                if (j == i || State[j] != DropState.Stuck || Body[j] != body || Link[j] == i)
                    continue;

                var d = Vector3.DistanceSquared(At[i], At[j]);
                if (d < best && d < reach * reach)
                    (holder, best) = (j, d);
            }
        }

        Unstick(i);
        (skip[i], skipFor[i]) = (body, 0.6f);
        At[i] += normal * Radius[i] * 0.3f;
        predicted[i] = At[i];
        if (holder < 0)
            return;

        Link[i] = holder;
        linkGeneration[i] = Generation[holder];
        rest[i] = MathF.Max(MathF.Sqrt(best), Radius[i]);
        snap[i] = rest[i] + 0.012f + 0.03f * Hash01(i, holder);
    }

    private void Tick(float dt)
    {
        Flying = OnSkin = OnFloor = 0;
        var highest = 0;
        for (var i = 0; i < Used; i++)
        {
            var state = State[i];
            if (state == DropState.Free)
                continue;

            Age[i] += dt;
            var landed = state != DropState.Air;
            if (!landed)
                airFor[i] += dt;
            var gone = state == DropState.Air ? airFor[i] > AirMost : float.IsFinite(Stays[i]) && Age[i] > Stays[i];
            if (gone)
            {
                Fade[i] -= dt / FadeFor;
                if (Fade[i] <= 0f || state == DropState.Air)
                {
                    Release(i);
                    continue;
                }
            }

            if (landed)
                Spread[i].Y = MathF.Min(1f, Spread[i].Y + dt * 2f);
            highest = i + 1;
            switch (state)
            {
                case DropState.Air:
                    Flying++;
                    break;
                case DropState.Stuck:
                    OnSkin++;
                    break;
                default:
                    OnFloor++;
                    break;
            }
        }

        Used = highest;
    }

    /// <summary> No free slot: the oldest landed drop goes (a quarter of the oldest, to not do this every drop). </summary>
    private bool MakeRoom()
    {
        var oldest = -1;
        var age = -1f;
        for (var i = 0; i < Used; i++)
        {
            if (State[i] is DropState.Stuck or DropState.Floor && Age[i] > age)
                (oldest, age) = (i, Age[i]);
        }

        if (oldest < 0)
            return false;

        Release(oldest);
        return true;
    }

    private void Release(int i)
    {
        if (State[i] == DropState.Free)
            return;

        State[i] = DropState.Free;
        Link[i] = -1;
        Generation[i]++;
        freeList[freeCount++] = i;
    }

    private (int, int, int) CellOf(Vector3 p) => ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell));

    private int Slot(Vector3 p)
    {
        var (x, y, z) = CellOf(p);
        return Hash(x, y, z);
    }

    private static int Hash(int x, int y, int z) => (int)((uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791) % Cells);

    private static float Hash01(int a, int b) => (uint)(a * 2654435761u ^ b * 40503u) % 10007 / 10007f;

    private static Vector3 SafeNormal(Vector3 v)
    {
        var length = v.Length();
        return length > 1e-6f && float.IsFinite(length) ? v / length : Vector3.UnitY;
    }
}
