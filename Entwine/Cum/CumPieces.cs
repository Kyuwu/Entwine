using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> Drops and splats: a drop flies; landed, it is a splat on the skin (that runs down where the skin is steep) or on the floor (where drops that land near a pool join it). </summary>
internal sealed partial class CumSim
{
    public const int MostBlobs = CumSlots.Looks * CumSlots.StandIns * (CumSlots.DropsEach + CumSlots.SplatsEach);

    /// <summary> A drop in the air longer than this, with nothing under it, is gone. </summary>
    public const float LongestFlight = 6f;

    /// <summary> How long a landed splat takes to spread to its size, and how long a piece shrinks away at its end. </summary>
    public const float Spread = 0.2f, ShrinkFor = 3f;

    /// <summary> Splats on skin steeper than this (its facing against up) run down for <see cref="RunFor"/> seconds at up to <see cref="RunSpeed"/>. </summary>
    public const float Steep = 0.55f, RunFor = 3f, RunSpeed = 0.014f;

    /// <summary> A running splat leaves smaller, longer splats behind it that overlap into one wet streak:
    /// their size, their stretch, and how often one is left. </summary>
    public const float TrailSize = 0.5f, TrailStretch = 2.4f, TrailEvery = 0.35f;

    /// <summary> Drops landing this near a pool join it; a pool grows to this radius at most. </summary>
    public const float PoolReach = 0.06f, PoolMost = 0.12f;

    private enum BlobStage : byte
    {
        Free,
        Waiting,
        Flying,
        Skin,
        Floor,
    }

    private struct Blob
    {
        public BlobStage Stage;
        public byte Look;

        /// <summary> Its slot: a drop's while waiting and flying, a splat's once landed. </summary>
        public short Stand, Index;

        /// <summary> Fell from a drip or a stream: where it lands on the floor it starts a pool. A thin wet trail left by a running splat. </summary>
        public bool Drip, Pool, Thin;

        /// <summary> Squirt: it runs down skin faster and longer. Of its stream: drawn long and thin while it flies. </summary>
        public bool Water, Jet;

        /// <summary> Drool from a mouth: the bead at the end of the strand it lays down the face (see CumDrool). </summary>
        public bool Fine;

        /// <summary> Drool stopped where the skin turns to face down (under the jaw): a drip may hang from it. </summary>
        public bool Hangs;

        /// <summary> What shows in a full opening (see CumHoles): its opening keeps and places it, and it never makes way for a newer piece.
        /// "High": how high it stands once it has spread, in metres. </summary>
        public bool Bead;
        public float High;

        /// <summary> The strand it lays, as its rope's number + 1 and when that rope began; 0 for none. </summary>
        public short Strand;
        public double StrandBorn;

        /// <summary> Drool: why it stopped (see CumDrool), and that the log has it. </summary>
        public byte Why;
        public bool Told;

        /// <summary> Clear of its shooter's tip, so it may land on the shooter: once this far from where it was let out. </summary>
        public bool Clear;
        public float ClearAfter;

        /// <summary> The eyes it keeps shut, one bit a side, while it lies on or by them. </summary>
        public byte Eyes;

        /// <summary> Placed this frame (drawn), and folded away for being far off. </summary>
        public bool Placed, Far;

        public ulong Shooter;

        /// <summary> Whose it was, where it ran out of an opening others filled: the shooter is then the one it came out of. Nobody for the shooter's own. </summary>
        public Givers Of;
        public Vector3 At, Speed, Launch, Normal, Lay;

        /// <summary> Its radius now, landed from, and spread to (m); stretched along <see cref="Lay"/> by <see cref="Stretch"/>. </summary>
        public float Radius, From, Wide, Stretch;

        public double Born, Landed, Ends, RunUntil;
        public float Stays;
        public Anchor Anchor;

        /// <summary> Which way it lies and runs, in its anchor's skin frame; how far it ran since it last left a trail. </summary>
        public Vector3 LayLocal;
        public float Ran;
    }

    private readonly Blob[] blobs = new Blob[MostBlobs];

    /// <summary> A drop let out at <paramref name="at"/> (after <paramref name="delay"/> seconds) with a speed; its index, -1 for none. </summary>
    private int StartDrop(ulong shooter, int look, float stays, Vector3 at, Vector3 speed, float radius, float delay, bool drip)
    {
        var k = NewBlob(shooter, look, stays, at, speed, radius, delay, drip);
        if (k >= 0)
            Counts.Drops++;
        return k;
    }

    private int NewBlob(ulong shooter, int look, float stays, Vector3 at, Vector3 speed, float radius, float delay, bool drip)
    {
        if (!Slots.Take(look, CumKind.Drop, out var stand, out var index))
        {
            if (!EvictOldest(look, CumKind.Drop) || !Slots.Take(look, CumKind.Drop, out stand, out index))
                return -1;
        }

        var k = FreeBlob();
        if (k < 0)
        {
            Slots.Give(look, CumKind.Drop, stand, index);
            return -1;
        }

        blobs[k] = new Blob
        {
            Stage = delay > 0f ? BlobStage.Waiting : BlobStage.Flying, Look = (byte)look, Stand = (short)stand, Index = (short)index, Drip = drip,
            Shooter = shooter, At = at, Launch = at, Speed = speed, Radius = radius, Wide = radius, Stretch = 1f, Born = Now + Math.Max(0f, delay),
            Stays = stays, Ends = double.PositiveInfinity, Normal = Vector3.UnitY, Lay = Vector3.UnitZ, ClearAfter = SelfClear,
        };
        return k;
    }

    private int FreeBlob()
    {
        for (var k = 0; k < blobs.Length; k++)
        {
            if (blobs[k].Stage == BlobStage.Free)
                return k;
        }

        return -1;
    }

    private void EndBlob(int k)
    {
        ref var blob = ref blobs[k];
        if (blob.Stage == BlobStage.Free)
            return;

        Slots.Give(blob.Look, blob.Stage is BlobStage.Waiting or BlobStage.Flying ? CumKind.Drop : CumKind.Splat, blob.Stand, blob.Index);
        if (blob.Eyes != 0)
            LetEyes(blob.Anchor.Body, blob.Eyes);
        blob = default;
    }

    /// <summary> The look's stand-ins are full of a kind: the oldest landed piece of that kind ends, for a new one. </summary>
    private bool EvictOldest(int look, CumKind kind)
    {
        var (oldest, when) = (-1, double.MaxValue);
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Look != look || blob.Stage == BlobStage.Free)
                continue;

            var landed = blob.Stage is BlobStage.Skin or BlobStage.Floor;
            if ((kind == CumKind.Splat) != landed || blob.Bead)
                continue;

            // Drops in the air have no landing yet: the one let out first goes.
            var at = landed ? blob.Landed : blob.Born;
            if (at < when)
                (oldest, when) = (k, at);
        }

        if (oldest < 0)
            return false;

        EndBlob(oldest);
        Counts.Evicted++;
        return true;
    }

    /// <summary> A shot's drops waiting to come out follow the tip they come out of (what runs out of an opening keeps its place). </summary>
    private void FollowTips()
    {
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Stage != BlobStage.Waiting || blob.Drip)
                continue;

            var b = BodyIndex(blob.Shooter);
            if (b >= 0 && world.TipOf(b, out var tip, out _) && float.IsFinite(tip.X + tip.Y + tip.Z))
                blob.At = blob.Launch = tip;
        }
    }

    private void FlyBlobs(float h)
    {
        var gravity = new Vector3(0f, -Gravity * h, 0f);
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Stage == BlobStage.Waiting)
            {
                if (Now < blob.Born)
                    continue;
                blob.Stage = BlobStage.Flying;
            }

            if (blob.Stage != BlobStage.Flying)
                continue;

            var from = blob.At;
            blob.Speed = (blob.Speed + gravity) * (1f - Drag * h);
            blob.At += blob.Speed * h;
            blob.Placed = true;
            if (!blob.Clear && Vector3.DistanceSquared(blob.At, blob.Launch) > blob.ClearAfter * blob.ClearAfter)
                blob.Clear = true;

            if (HitSkin(blob.Shooter, blob.Of, blob.Clear, from, blob.At, 0.006f + blob.Radius, out var b, out var point, out var hit))
            {
                // A face it may not go on: gone as it gets there, rather than out at the back of the head.
                if (KeptBare(blob.Shooter, blob.Of, b, point))
                    EndBlob(k);
                else
                    LandOnSkin(k, b, point, hit);
                continue;
            }

            var floor = world.FloorUnder(blob.At);
            if (float.IsFinite(floor) && blob.At.Y <= floor + blob.Radius && from.Y >= floor - 0.05f)
            {
                LandOnFloor(k, floor);
                continue;
            }

            if (Now - blob.Born > LongestFlight || !float.IsFinite(blob.At.X + blob.At.Y + blob.At.Z))
                EndBlob(k);
        }
    }

    /// <summary> The first skin a flying piece hits, among the bodies this cum may land on.
    /// Passes through hair, and through the shooter's own skin close to the tip. What ran out of the shooter ("of") lands on nobody who wants nothing of whoever left it there. </summary>
    private bool HitSkin(ulong shooter, in Givers of, bool clear, Vector3 from, Vector3 to, float radius, out int body, out int point, out Vector3 hit)
    {
        (body, point, hit) = (-1, -1, default);
        if (Vector3.DistanceSquared(from, to) < 1e-10f)
            return false;

        var takes = Takes(shooter) & ~Never(of, out _);
        var best = float.MaxValue;
        for (var b = 0; b < bodyCount; b++)
        {
            if ((takes & (1u << b)) == 0 || (!clear && bodies[b].Key == shooter) || !NearBody(b, to) || !Posed(b))
                continue;

            var found = world.Hit(b, from, to, radius, shooter, out var along);
            if (found >= 0 && along < best)
                (body, point, best) = (b, found, along);
        }

        if (body < 0)
            return false;

        hit = Vector3.Lerp(from, to, best);
        return true;
    }

    /// <summary> Where a splat landing on a skin point lies, pinned there, and which way it lies. </summary>
    private struct Landing
    {
        public Anchor Anchor;
        public Vector3 At, Normal, Flat, Lay;
        public float Wide;
    }

    /// <summary> Where a drop of this size and speed landing on a skin point at <paramref name="hit"/> lies as a splat; false where it cannot. Takes nothing. </summary>
    private bool LandingOn(int b, ulong shooter, int point, Vector3 hit, Vector3 speed, float radius, out Landing landing)
    {
        landing = default;
        if (!world.PointAt(b, point, out var p, out var n))
            return false;

        var flat = speed - n * Vector3.Dot(speed, n);
        var wide = radius * (2.2f + 0.25f * speed.Length());
        var lift = 0.0006f + wide * wide / (2f * 0.05f);
        var onPlane = hit - n * Vector3.Dot(hit - p, n) - p;
        if (onPlane.LengthSquared() > 0.012f * 0.012f)
            onPlane = Vector3.Normalize(onPlane) * 0.012f;
        var at = p + onPlane + n * lift;
        OnTop(b, shooter, ref at, ref point, ref p, ref n, lift);

        // The finished splat over the skin at its middle and its stretched ends: lifted by as much as the deepest would sink (in a crease the plane it
        // was laid on cuts into the skin beside it).
        var lay = Whole(flat, Across(n));
        at = OutOfSkin(b, at, n, lay * (wide * MathF.Min(1f + 0.2f * flat.Length(), 1.8f)), point, shooter);
        if (!Pin(b, point, at, ref landing.Anchor))
            return false;

        (landing.At, landing.Normal, landing.Flat, landing.Lay, landing.Wide) = (at, n, flat, lay, wide);
        return true;
    }

    /// <summary> A drop lands on skin: a splat there, lying in the skin, spreading out over <see cref="Spread"/> and stretched the way it came. </summary>
    private void LandOnSkin(int k, int b, int point, Vector3 hit)
    {
        ref var blob = ref blobs[k];
        if (!LandingOn(b, blob.Shooter, point, hit, blob.Speed, blob.Radius, out var landing))
        {
            EndBlob(k);
            return;
        }

        LandOnSkin(k, b, in landing);
    }

    /// <summary> A drop laid as a splat where <see cref="LandingOn"/> placed it (placed first: a drop that cannot be keeps its drop slot and gives it back). </summary>
    private void LandOnSkin(int k, int b, in Landing landing)
    {
        ref var blob = ref blobs[k];
        if (!ToSplat(k))
        {
            EndBlob(k);
            return;
        }

        var (anchor, at, n, flat, lay, wide) = (landing.Anchor, landing.At, landing.Normal, landing.Flat, landing.Lay, landing.Wide);
        blob.Stage = BlobStage.Skin;
        blob.Anchor = anchor;
        blob.At = at;
        blob.Normal = n;
        blob.Lay = lay;
        if (!ToLocal(b, blob.Anchor, blob.Lay, out blob.LayLocal))
            blob.LayLocal = Vector3.UnitX;
        blob.Stretch = MathF.Min(1f + 0.2f * flat.Length(), 1.8f);
        (blob.From, blob.Wide) = (blob.Radius, wide);
        blob.Landed = Now;
        blob.Ends = Now + blob.Stays;
        blob.RunUntil = n.Y < Steep ? Now + RunFor * (blob.Water ? WaterRunsFor : 1f) : 0;
        blob.Speed = Vector3.Zero;
        Counts.Splats++;
        blob.Eyes = NearEyes(b, at);
    }

    /// <summary> Where skin bends inward (a breast meeting the chest), a piece can sink into the skin beside it.
    /// Then it is lifted onto that skin and kept there instead. </summary>
    private bool OnTop(int b, ulong shooter, ref Vector3 at, ref int point, ref Vector3 p, ref Vector3 n, float lift)
    {
        var nearest = world.Nearest(b, at, 0.02f, n);
        if (nearest < 0 || nearest == point || world.Excluded(b, nearest, shooter) || !world.PointAt(b, nearest, out var q, out var nq))
            return false;

        var height = Vector3.Dot(at - q, nq);
        if (height >= lift * 0.8f)
            return false;

        at += nq * (lift - height);
        (point, p, n) = (nearest, q, nq);
        return true;
    }

    /// <summary> The most a piece is lifted off the skin it would sink into, in metres. </summary>
    private const float MostLift = 0.006f;

    /// <summary> Lifts a piece until its middle and both ends are above the skin, by at most MostLift.
    /// Checks again after each lift, since one lift can push it under another part. </summary>
    private Vector3 OutOfSkin(int b, Vector3 at, Vector3 n, Vector3 half, int own, ulong shooter)
    {
        var (lifted, before) = (0f, float.MaxValue);
        for (var pass = 0; pass < 3 && lifted < MostLift; pass++)
        {
            var here = at + n * lifted;
            var sink = SinkAt(b, here, n, own, shooter);
            if (half != Vector3.Zero)
                sink = MathF.Max(sink, MathF.Max(SinkAt(b, here + half, n, own, shooter), SinkAt(b, here - half, n, own, shooter)));

            // Over the skin, or the last lift did not help (it only went further under some plane): no more lifting.
            if (sink <= 0f || sink >= before)
                break;

            lifted = MathF.Min(lifted + sink, MostLift);
            before = sink;
        }

        return at + n * lifted;
    }

    /// <summary> How far a place lies under the skin about it (wanting a little over it): by the nearest point's plane, or under a part beside; 0 when it is over it. </summary>
    private float SinkAt(int b, Vector3 at, Vector3 n, int own, ulong shooter)
    {
        if (!Posed(b))
            return 0f;

        var q = world.Nearest(b, at, 0.02f, n);
        var sink = q >= 0 && world.PointAt(b, q, out var qp, out var qn) ? MathF.Max(0f, 0.0004f - Vector3.Dot(at - qp, qn)) : 0f;

        // Skin of another part over it that the nearest point does not see (a breast where it meets the chest).
        var under = world.Under(b, at, n, MostLift, own, shooter);
        return under > 0f ? MathF.Max(sink, under + 0.0004f) : sink;
    }

    /// <summary> A drop lands on the floor: a flat splat, fixed; near a pool it joins the pool. </summary>
    private void LandOnFloor(int k, float floor)
    {
        ref var blob = ref blobs[k];
        var flat = new Vector3(blob.Speed.X, 0f, blob.Speed.Z);
        var at = new Vector3(blob.At.X, floor + 0.0005f, blob.At.Z);
        // Squirt spreads far wider on the floor than cum: a few drips are a puddle.
        var wide = blob.Radius * (2f + 0.2f * blob.Speed.Length()) * (blob.Water ? WaterSpreads : 1f);

        // Into a pool of its look near it.
        for (var j = 0; j < blobs.Length; j++)
        {
            ref var pool = ref blobs[j];
            if (!pool.Pool || pool.Stage != BlobStage.Floor || pool.Look != blob.Look
                || Vector3.DistanceSquared(pool.At, at) > Square((blob.Water ? WaterPoolReach : PoolReach) + pool.Wide) || MathF.Abs(pool.At.Y - at.Y) > 0.05f)
                continue;

            pool.Wide = MathF.Min(PoolMost, MathF.Sqrt(pool.Wide * pool.Wide + wide * wide));
            pool.At = Vector3.Lerp(pool.At, at, 0.04f);
            pool.Ends = Math.Max(pool.Ends, Now + blob.Stays);
            Counts.Merged++;
            EndBlob(k);
            return;
        }

        if (!ToSplat(k))
        {
            EndBlob(k);
            return;
        }

        // Its splat slot taken: a floor splat from here on, whatever comes.
        blob.Stage = BlobStage.Floor;
        blob.At = at;
        blob.Normal = Vector3.UnitY;
        blob.Lay = Whole(flat, Vector3.UnitZ);
        blob.Stretch = blob.Drip ? 1f : MathF.Min(1f + 0.2f * flat.Length(), 1.8f);
        (blob.From, blob.Wide) = (blob.Radius, blob.Drip ? MathF.Max(wide, 0.012f) : wide);
        blob.Pool = blob.Drip;
        blob.Landed = Now;
        blob.Ends = Now + blob.Stays;
        blob.Speed = Vector3.Zero;
        Counts.FloorSplats++;
        if (blob.Pool)
            Counts.Pools++;
    }

    /// <summary> Moves a drop to a splat slot of its look (the oldest landed splat ending when there is none). </summary>
    private bool ToSplat(int k)
    {
        ref var blob = ref blobs[k];
        if (!Slots.Take(blob.Look, CumKind.Splat, out var stand, out var index))
        {
            if (!EvictOldest(blob.Look, CumKind.Splat) || !Slots.Take(blob.Look, CumKind.Splat, out stand, out index))
                return false;
        }

        Slots.Give(blob.Look, CumKind.Drop, blob.Stand, blob.Index);
        (blob.Stand, blob.Index) = ((short)stand, (short)index);
        return true;
    }

    /// <summary> Puts a splat straight onto the nearest skin, for a leak or what is left at an opening.
    /// Next to a mouth (socket 2) it never goes inside the mouth. </summary>
    private bool SplatOn(int b, ulong shooter, int look, float stays, Vector3 at, Vector3 facing, float radius, int socket = -1, in CumOpening opening = default, in Givers of = default)
        => SplatAt(b, shooter, look, stays, at, facing, radius, socket, opening, of) >= 0;

    /// <summary> As <see cref="SplatOn"/>; the splat's index, -1 for none. </summary>
    private int SplatAt(int b, ulong shooter, int look, float stays, Vector3 at, Vector3 facing, float radius, int socket = -1, in CumOpening opening = default, in Givers of = default)
    {
        if (!Posed(b))
            return -1;

        var point = world.NearestFor(b, at, 0.03f, facing, shooter);
        if (point < 0 || !world.PointAt(b, point, out var p, out _) || (socket == Mouth && InMouth(opening, p)))
            return -1;

        // Where it ends up as it is laid (lifted, or onto a point beside), before it takes a slot: by a mouth, never inside it.
        var speed = -Vector3.UnitY * 0.2f;
        if (!LandingOn(b, shooter, point, p, speed, radius, out var landing) || (socket == Mouth && InMouth(opening, landing.At)))
            return -1;

        var k = NewBlob(shooter, look, stays, at, speed, radius, 0f, false);
        if (k < 0)
            return -1;

        blobs[k].Of = of;
        LandOnSkin(k, b, in landing);
        if (blobs[k].Stage != BlobStage.Skin)
            return -1;

        // By a mouth it is drool: it runs only once it has a strand to lay, never leaving a row of pieces on a face.
        blobs[k].Fine = socket == Mouth;
        blobs[k].RunUntil = socket == Mouth ? 0 : Now + RunFor;
        return k;
    }

    /// <summary> Splats on skin go with it (and run down where it is steep); everything grows in, and shrinks away at its end. </summary>
    private void SettleBlobs(float dt)
    {
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Stage is BlobStage.Free or BlobStage.Waiting or BlobStage.Flying)
            {
                if (blob.Stage == BlobStage.Waiting)
                    blob.Placed = false;
                continue;
            }

            if (Now >= blob.Ends)
            {
                EndBlob(k);
                continue;
            }

            blob.Radius = blob.From + (blob.Wide - blob.From) * Smooth((float)((Now - blob.Landed) / Spread));
            if (blob.Stage != BlobStage.Skin)
                continue;

            var b = BodyIndex(blob.Anchor.Body);
            if (!Ready(b, ref blob.Anchor, blob.At, blob.Placed, out var gone) || !Place(b, blob.Anchor, out var at, out var n))
            {
                // Its body is not here now: kept, not drawn, until it comes back or its time is up. Not found on a new read of its skin: gone.
                blob.Placed = false;
                if (gone)
                    EndBlob(k);
                continue;
            }

            // Drool waits while the skin under it lies too flat to run on (a head tilted back): its time goes on once that is upright.
            if (blob.Fine && Now < blob.RunUntil && n.Y >= Steep)
                blob.RunUntil += dt;

            if (Now < blob.RunUntil && n.Y < Steep && dt > 0f)
            {
                Run(ref blob, b, n, dt);
                if (!Place(b, blob.Anchor, out at, out n))
                {
                    blob.Placed = false;
                    continue;
                }

                if (blob.Fine)
                {
                    LayStrand(ref blob, at, n);
                }
                else if (blob.Ran >= TrailStep(in blob) && !blob.Pool)
                {
                    blob.Ran = 0f;
                    Trail(k, b, at, n);
                }
            }

            if (blob.Fine && blob.Strand != 0 && !blob.Told && Now >= blob.RunUntil)
                TellDrool(ref blob);

            blob.At = at;
            blob.Normal = n;
            if (ToWorld(b, blob.Anchor, blob.LayLocal, out var lay))
                blob.Lay = lay;
            blob.Placed = true;
            if (blob.Eyes != 0 && Now < blob.RunUntil)
                blob.Eyes = StillNearEyes(b, at, blob.Eyes);
        }
    }

    /// <summary> A splat on steep skin runs down it: its place against its point moves downhill, and past a point's reach it moves on to the next point. </summary>
    private void Run(ref Blob blob, int b, Vector3 n, float dt)
    {
        var down = -Vector3.UnitY + n * n.Y;
        if (down.LengthSquared() < 1e-6f || !ToLocal(b, blob.Anchor, Vector3.Normalize(down), out var back))
            return;

        var step = RunSpeed * (blob.Water ? WaterRuns : 1f) * (1f - n.Y) * dt;
        blob.Anchor.Local += back * step;

        // Another part rising ahead under it (the top of a breast below the chest): it stops there, in the crease, out of the skin, before it runs in.
        // Not drool: a small bead on a face's tight curves always seems to be under the skin beside it, and it would stop at the lip.
        if (!blob.Fine && Place(b, blob.Anchor, out var ahead, out _) && Posed(b) && world.Under(b, ahead, n, MostLift, blob.Anchor.Point, blob.Shooter) > 0.0003f)
        {
            blob.Anchor.Local -= back * step;
            blob.RunUntil = 0;
            if (Place(b, blob.Anchor, out var stays, out _) && OutOfSkin(b, stays, n, Vector3.Zero, blob.Anchor.Point, blob.Shooter) is var lifted && lifted != stays)
                Pin(b, blob.Anchor.Point, lifted, ref blob.Anchor);
            return;
        }

        blob.Ran += step;
        blob.LayLocal = Whole(Vector3.Lerp(blob.LayLocal, back, 0.1f), back);
        blob.Stretch = MathF.Min(blob.Stretch + step * 4f, 1.8f);

        // Half way to the next point: on to the point nearest, as high off the skin as it was (so it follows the skin's bends, never sinking in).
        // Drool much sooner, to keep to a chin's curve.
        var local = blob.Anchor.Local;
        var hop = blob.Fine ? DroolHop : 0.006f;
        if (local.X * local.X + local.Z * local.Z < hop * hop || !Place(b, blob.Anchor, out var at, out _))
            return;

        var next = world.Toward(b, blob.Anchor.Point, at);
        if (next == blob.Anchor.Point || !world.PointAt(b, next, out var p, out var pn) || !ToWorld(b, blob.Anchor, blob.LayLocal, out var lay))
            return;

        // Skin it does not stay on below (hair, the shooter's own penis, a face it may not go on): it stops here.
        if (world.Excluded(b, next, blob.Shooter) || KeptBare(blob.Shooter, blob.Of, b, next))
        {
            (blob.RunUntil, blob.Why) = (0, StoppedNoSkin);
            return;
        }

        var onPlane = at - pn * Vector3.Dot(at - p, pn);
        if (Pin(b, next, onPlane + pn * local.Y, ref blob.Anchor) && !ToLocal(b, blob.Anchor, lay, out blob.LayLocal))
            blob.LayLocal = Vector3.UnitX;
    }

    /// <summary> How far a running splat goes before it leaves the next piece of its trail. </summary>
    private static float TrailStep(in Blob blob)
        => (blob.Water ? WaterTrailEvery : TrailEvery) * 2f * TrailSize * blob.Radius * TrailStretch;

    /// <summary> Leaves a thin splat behind a running one, lying the way it runs.
    /// It disappears together with the running splat, or before it. </summary>
    private void Trail(int k, int b, Vector3 at, Vector3 n)
    {
        ref var blob = ref blobs[k];
        var t = FreeBlob();
        if (t < 0 || !Slots.Take(blob.Look, CumKind.Splat, out var stand, out var index))
            return;

        ref var trail = ref blobs[t];
        trail = blob;
        (trail.Stand, trail.Index) = ((short)stand, (short)index);
        (trail.Eyes, trail.RunUntil, trail.Ran, trail.Pool, trail.Thin) = (0, 0, 0f, false, true);
        (trail.At, trail.Normal, trail.Placed) = (at, n, true);
        trail.From = trail.Wide = trail.Radius = blob.Radius * TrailSize;
        trail.Stretch = TrailStretch;
        trail.Landed = blob.Landed - 1e-3;
        if (ToWorld(b, blob.Anchor, blob.LayLocal, out var lay))
            trail.Lay = lay;

        // Its ends over the skin there: lifted by as much as either would sink.
        var reach = trail.Radius * TrailStretch;
        var sink = 0f;
        for (var end = -1; end <= 1 && Posed(b); end += 2)
        {
            var tip = at + trail.Lay * (reach * end);
            var q = world.Nearest(b, tip, 0.03f, n);
            if (q >= 0 && world.PointAt(b, q, out var qp, out var qn))
                sink = MathF.Max(sink, 0.0004f - Vector3.Dot(tip - qp, qn));
        }

        if (sink > 0f)
        {
            var lifted = at + n * MathF.Min(sink, 0.004f);
            if (Pin(b, trail.Anchor.Point, lifted, ref trail.Anchor))
                trail.At = lifted;
        }

        // What it leaves behind it has not got any more.
        blob.Wide = MathF.Max(blob.Wide * 0.96f, blob.From);
    }

    private void DrawBlob(ref Blob blob, CumStandInPose pose)
    {
        var bone = blob.Stage is BlobStage.Waiting or BlobStage.Flying ? CumSlots.BoneOf(CumKind.Drop, blob.Index) : CumSlots.BoneOf(CumKind.Splat, blob.Index);
        ref var piece = ref pose.Bones[bone];
        var shrink = Math.Clamp((float)((blob.Ends - Now) / ShrinkFor), 0f, 1f);
        if (blob.Stage == BlobStage.Flying)
        {
            // Stretched along the way it flies, thinner across so it holds as much.
            var speed = blob.Speed.Length();
            var stretch = blob.Jet ? MathF.Min(1f + JetBySpeed * speed, JetMost) : MathF.Min(1f + 0.06f * speed, 2.2f);
            var r = blob.Radius / CumModelWriter.DropRadius;
            var across = blob.Jet ? r * JetAcross : r / MathF.Sqrt(stretch);
            piece.At = blob.At;
            piece.Turn = Along(speed > 1e-4f ? blob.Speed / speed : Vector3.UnitZ, Vector3.UnitY);
            piece.Size = new Vector3(across, across, r * stretch);
            return;
        }

        if (blob.Stage != BlobStage.Skin && blob.Stage != BlobStage.Floor)
            return;

        // Lying in the skin or on the floor, its underside on it; sinking a millimetre as it shrinks away.
        var wide = blob.Radius / CumModelWriter.SplatRadius;
        var high = blob.Bead ? blob.High * (blob.Wide > 1e-6f ? MathF.Min(blob.Radius / blob.Wide, 1f) : 1f) / CumModelWriter.SplatThickness : MathF.Min(wide * (blob.Thin ? 0.35f : 0.8f), 0.9f);
        piece.At = blob.At - blob.Normal * (0.001f * (1f - shrink));
        piece.Turn = Lying(blob.Normal, blob.Lay);
        piece.Size = new Vector3(wide, high, wide * blob.Stretch) * shrink;
    }
}
