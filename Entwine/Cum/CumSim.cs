using System;
using System.Numerics;
using Entwine.Pairing;

namespace Entwine.Cum;

/// <summary> Cum on an eye: the face shuts that eye as far as <see cref="Shut"/> says (1 shut, less a squint, 0 open again: its cum gone or cleaned). </summary>
internal struct CumEyeEvent
{
    public ulong Body;
    public int Side;
    public float Shut;
}

/// <summary> What happened so far, for the log, Diagnostics and the checks. </summary>
internal struct CumCounts
{
    public int Shots, Ropes, Drops, Splats, FloorSplats, Pools, Merged, Leaks, Gushes, Drips, Dripped, Snaps, Broke, PushOuts, Moved, Lost, Evicted, Cleaned, Beads;

    /// <summary> Pulses squirted, and drips from what they left wet. </summary>
    public int Squirts, Dribbles;

    /// <summary> Mouths spat out and swallowed. </summary>
    public int Spits, Swallows;

    /// <summary> Free drip and pull-out rope points looked at against the skin. </summary>
    public int KeptOut;

    /// <summary> How far apart the last pull-out rope's ends were when it snapped (m), how long it held the tip, and how long it was there in all (s). </summary>
    public float LastSnap, LastSnapAfter, LastPullFor;
}

internal enum CumPieceStage : byte
{
    Waiting,
    Flying,
    Skin,
    Floor,
    Held,
}

/// <summary> One piece as it is now: a drop or splat, or one point of a rope (its slot then the rope's tubes). </summary>
internal struct CumPieceView
{
    public CumKind Kind;
    public CumPieceStage Stage;
    public int Look, Stand, Bone, Stand1, Bone1;
    public ulong Body;
    public Vector3 At, Normal;
    public float Radius, Spacing;

    /// <summary> For what shows in a full opening: how high it stands, in metres. </summary>
    public float High;

    /// <summary> The rope and its point; for a drop or splat, -1 and its own number. </summary>
    public int Rope, Point;

    /// <summary> A shot's rope (tied at its spacing); a pool on the floor; drawn this frame; a strand of drool; the bead in a full opening. </summary>
    public bool Shot, Pool, Shown, Drool, Bead;
}

/// <summary> A small seeded random sequence (xorshift), the same on every computer for the same seed. </summary>
internal struct CumRandom
{
    private uint state;

    public CumRandom(uint seed)
    {
        state = (seed * 2654435761u) ^ 0x9E3779B9u;
        if (state == 0)
            state = 1;
        Next();
    }

    public uint Next()
    {
        var x = state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return state = x;
    }

    /// <summary> 0 to just under 1. </summary>
    public float Float() => (Next() >> 8) * (1f / 16777216f);

    public float Range(float low, float high) => low + (high - low) * Float();

    /// <summary> A way within <paramref name="cone"/> radians of <paramref name="way"/> (a whole vector). </summary>
    public Vector3 InCone(Vector3 way, float cone)
    {
        var side = CumSim.Across(way);
        var up = Vector3.Cross(way, side);
        var angle = cone * MathF.Sqrt(Float());
        var round = Float() * MathF.Tau;
        var (sin, cos) = MathF.SinCos(angle);
        var (rs, rc) = MathF.SinCos(round);
        return Vector3.Normalize(way * cos + (side * rc + up * rs) * sin);
    }
}

/// <summary> The cum simulation, with no game code in it: shots, landing, running, dripping and filled openings.
/// It sees bodies only through ICumWorld, so it also runs in the checks. Allocates nothing while running. </summary>
internal sealed partial class CumSim
{
    /// <summary> Flying things move in steps of this many seconds, at most <see cref="MostSubsteps"/> a frame. </summary>
    public const float Substep = 1f / 120f;
    public const int MostSubsteps = 4;

    public const float Gravity = 9.81f, Drag = 0.12f;

    /// <summary> A shot can't land on its own shooter until this far from the tip. </summary>
    public const float SelfClear = 0.04f;

    /// <summary> Landed pieces further than this from the camera are folded away, and shown again nearer than <see cref="ShowNear"/>. </summary>
    public const float FoldFar = 35f, ShowNear = 25f;

    /// <summary> A shooter's skin is posed for flying pieces nearer its root than its reach and this. </summary>
    public const float NearSkin = 0.3f;

    public const int MostBodies = 16, MostShooters = 16, MostEyes = 2 * 32;

    private readonly ICumWorld world;

    public readonly CumSlots Slots = new();

    /// <summary> Each look's stand-ins, at look * <see cref="CumSlots.StandIns"/> + stand-in; those past <see cref="Wanted"/> are empty. </summary>
    private readonly CumStandInPose[] poses = new CumStandInPose[CumSlots.Looks * CumSlots.StandIns];
    private readonly int[] drawnBefore = new int[CumSlots.Looks];

    public CumCounts Counts;

    /// <summary> Seconds simulated so far. </summary>
    public double Now { get; private set; }

    /// <summary> For the log (null: nothing is written, and nothing made to be written). </summary>
    public Action<string>? Note { get; set; }

    /// <summary> A name for a body in the log. </summary>
    public Func<ulong, string>? Who { get; set; }

    private float carried, lastStep = Substep;

    public CumSim(ICumWorld world)
    {
        this.world = world;
        for (var k = 0; k < poses.Length; k++)
            poses[k] = new CumStandInPose { Look = k / CumSlots.StandIns };
        for (var k = 0; k < holes.Length; k++)
            holes[k].Pull = holes[k].Drip = -1;
    }

    // ---- looks --------------------------------------------------------------------------------------------------------------------------------------------

    private struct LookSlot
    {
        public bool On, Own;
        public int Key;
        public CumLook Look;
    }

    private struct ShooterLook
    {
        public ulong Key;
        public CumLook Look;
        public bool Stranger;

        /// <summary> When it was last set, by the simulation's clock: with every place taken, whoever was set longest ago makes room. </summary>
        public double SetAt;
    }

    private readonly LookSlot[] looks = new LookSlot[CumSlots.Looks];
    private readonly ShooterLook[] shooters = new ShooterLook[MostShooters];
    private int shooterCount;
    private readonly int[] lookPieces = new int[CumSlots.Looks];

    /// <summary> Sets how a shooter's cum looks. "own" is the user's look, also used when all looks are taken.
    /// "stranger" is a pair who is not the partner; their cum stays for a shorter time. </summary>
    public void SetLook(ulong shooter, in CumLook look, bool own = false, bool stranger = false)
    {
        var k = ShooterIndex(shooter);
        if (k < 0 && shooterCount < shooters.Length)
        {
            k = shooterCount++;
        }
        else if (k < 0)
        {
            // Full: whoever was set longest ago makes room (those who are here are set every frame).
            k = 0;
            for (var i = 1; i < shooters.Length; i++)
            {
                if (shooters[i].SetAt < shooters[k].SetAt)
                    k = i;
            }
        }

        shooters[k] = new ShooterLook { Key = shooter, Look = look, Stranger = stranger && !own, SetAt = Now };
        if (!own)
            return;

        // A changed colour is a new look: the old one stays as long as its pieces do.
        for (var l = 0; l < looks.Length; l++)
        {
            if (looks[l].On && looks[l].Own && looks[l].Key != look.Key)
                looks[l].Own = false;
        }

        var at = LookIndex(look.Key, true);
        looks[at].Own = true;
        looks[at].Look = look;
    }

    /// <summary> Whether a look is in use, and what it is: the stand-ins of look l are drawn with its colour. </summary>
    public bool LookOn(int look) => look is >= 0 and < CumSlots.Looks && looks[look].On;

    public CumLook LookAt(int look) => look is >= 0 and < CumSlots.Looks && looks[look].On ? looks[look].Look : CumLook.Usual;

    private int ShooterIndex(ulong key)
    {
        for (var k = 0; k < shooterCount; k++)
        {
            if (shooters[k].Key == key)
                return k;
        }

        return -1;
    }

    private CumLook LookOf(ulong shooter, out bool stranger)
    {
        var k = ShooterIndex(shooter);
        stranger = k >= 0 && shooters[k].Stranger;
        if (k >= 0)
            return shooters[k].Look;

        for (var l = 0; l < looks.Length; l++)
        {
            if (looks[l].On && looks[l].Own)
                return looks[l].Look;
        }

        return CumLook.Usual;
    }

    /// <summary> The look slot for a colour: the one with it, else a free one, else the user's own. </summary>
    private int LookIndex(int colourKey, bool own = false)
    {
        for (var l = 0; l < looks.Length; l++)
        {
            if (looks[l].On && looks[l].Key == colourKey)
                return l;
        }

        for (var l = 0; l < looks.Length; l++)
        {
            if (looks[l].On)
                continue;

            looks[l] = new LookSlot { On = true, Key = colourKey };
            return l;
        }

        for (var l = 0; l < looks.Length; l++)
        {
            if (looks[l].Own)
                return l;
        }

        // Full and none of them the user's: the least used one is taken over.
        var least = 0;
        for (var l = 1; l < looks.Length; l++)
        {
            if (lookPieces[l] < lookPieces[least])
                least = l;
        }

        if (own)
            looks[least] = new LookSlot { On = true, Key = colourKey };
        return least;
    }

    private int LookFor(ulong shooter, out CumLook look, out float stays)
    {
        look = LookOf(shooter, out var stranger);
        var l = LookIndex(look.Key);
        if (!looks[l].Own && looks[l].Key == look.Key)
            looks[l].Look = look;
        stays = stranger ? MathF.Min(look.Seconds, CumLook.StrangerMost) : look.Seconds;
        return l;
    }

    /// <summary> How much this one gives, against <see cref="CumLook.UsualMuch"/>. </summary>
    public float MuchOf(ulong shooter) => LookOf(shooter, out _).Much / CumLook.UsualMuch;

    // ---- bodies -------------------------------------------------------------------------------------------------------------------------------------------

    private readonly CumBody[] bodies = new CumBody[MostBodies];
    private int bodyCount;

    // This frame, lazily: skin begun (single points), skin posed (hits and nearest), who may be landed on per shooter.
    private readonly sbyte[] begun = new sbyte[MostBodies], posed = new sbyte[MostBodies];
    private readonly ulong[] takesKey = new ulong[MostShooters];
    private readonly uint[] takesMask = new uint[MostShooters], bareMask = new uint[MostShooters], neverMask = new uint[MostShooters];
    private int takesCount;

    // Each body's skin version this frame, and how many pieces on it found their place on a new read of it, or lost it.
    private readonly int[] versions = new int[MostBodies], moved = new int[MostBodies], lost = new int[MostBodies];

    private int BodyIndex(ulong key)
    {
        if (key == 0)
            return -1;

        for (var b = 0; b < bodyCount; b++)
        {
            if (bodies[b].Key == key)
                return b;
        }

        return -1;
    }

    private bool Begun(int b)
    {
        if (b < 0)
            return false;
        if (begun[b] == 0)
            begun[b] = (sbyte)(world.BeginSkin(b) ? 1 : -1);
        return begun[b] > 0;
    }

    private bool Posed(int b)
    {
        if (b < 0)
            return false;
        if (posed[b] == 0)
        {
            posed[b] = (sbyte)(world.PoseSkin(b) ? 1 : -1);
            if (posed[b] > 0)
                begun[b] = 1;
        }

        return posed[b] > 0;
    }

    /// <summary> The bodies a shooter's cum may land on, one bit each. </summary>
    private uint Takes(ulong shooter) => Takes(shooter, out _, out _);

    /// <summary> The same, and those whose face it may not go on ("bare"), and those it may go nowhere on ("never"). </summary>
    private uint Takes(ulong shooter, out uint bare, out uint never)
    {
        for (var k = 0; k < takesCount; k++)
        {
            if (takesKey[k] == shooter)
            {
                (bare, never) = (bareMask[k], neverMask[k]);
                return takesMask[k];
            }
        }

        var mask = 0u;
        bare = never = 0u;
        for (var b = 0; b < bodyCount; b++)
        {
            if (world.Takes(b, shooter))
                mask |= 1u << b;
            var upTo = world.UpTo(b, shooter);
            if (upTo < PairCum.Anywhere)
                bare |= 1u << b;
            if (upTo == PairCum.Nowhere)
                never |= 1u << b;
        }

        if (takesCount < takesKey.Length)
        {
            takesKey[takesCount] = shooter;
            (bareMask[takesCount], neverMask[takesCount]) = (bare, never);
            takesMask[takesCount++] = mask;
        }

        return mask;
    }

    /// <summary> The bodies that what these gave may go nowhere on, and those whose face it may not go on: mixed, it may only go where all of theirs may. </summary>
    private uint Never(in Givers of, out uint bare)
    {
        bare = 0u;
        var never = 0u;
        for (var g = 0; g < MostGivers && of[g] != 0; g++)
        {
            Takes(of[g], out var face, out var whole);
            (bare, never) = (bare | face, never | whole);
        }

        return never;
    }

    /// <summary> A skin point of a face this cum may not go on. "Of": whose it is, where it comes out of an opening they filled; nobody for the shooter's own. </summary>
    private bool KeptBare(ulong shooter, in Givers of, int b, int point)
    {
        uint bare;
        if (of[0] != 0)
            Never(of, out bare);
        else
            Takes(shooter, out bare, out _);
        return (bare & (1u << b)) != 0 && world.OnFace(b, point);
    }

    /// <summary> No cum of one of these on this body's face, so none runs out of a mouth they fill. </summary>
    private bool KeptBare(in Givers of, int b)
    {
        Never(of, out var bare);
        return (bare & (1u << b)) != 0;
    }

    private void ReadBodies()
    {
        bodyCount = Math.Clamp(world.Bodies, 0, MostBodies);
        takesCount = 0;
        for (var b = 0; b < bodyCount; b++)
        {
            bodies[b] = world.BodyAt(b);
            begun[b] = posed[b] = 0;
            versions[b] = world.SkinVersion(b);
            moved[b] = lost[b] = 0;
        }
    }

    private bool NearBody(int b, Vector3 at)
        => Vector3.DistanceSquared(at, bodies[b].Root) <= Square(bodies[b].Reach + NearSkin);

    // ---- anchors on skin ----------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Where a piece sits on a body's skin: a skin point, and the piece's offset from it.
    /// It turns with the skin, and can be found again when the skin is read anew. </summary>
    private struct Anchor
    {
        public ulong Body;
        public int Point, Beside, Version, Bone;
        public Vector3 Rest, Local;
    }

    /// <summary> The skin's frame at a point now: where it is, and its x (toward the point beside it), y (out) and z. </summary>
    private bool SkinFrame(int b, int point, int beside, out Vector3 at, out Vector3 x, out Vector3 y, out Vector3 z)
    {
        (x, z) = (Vector3.UnitX, Vector3.UnitZ);
        if (!world.PointAt(b, point, out at, out y) || !float.IsFinite(at.X + at.Y + at.Z))
            return false;

        var toward = Vector3.Zero;
        if (beside >= 0 && world.PointAt(b, beside, out var next, out _))
            toward = next - at - y * Vector3.Dot(next - at, y);
        x = toward.LengthSquared() > 1e-10f ? Vector3.Normalize(toward) : Across(y);
        z = Vector3.Cross(x, y);
        return true;
    }

    /// <summary> Keeps a piece at <paramref name="at"/> on a point of a body's skin. </summary>
    private bool Pin(int b, int point, Vector3 at, ref Anchor anchor)
    {
        var beside = world.Beside(b, point);
        if (!SkinFrame(b, point, beside, out var p, out var x, out var y, out var z))
            return false;

        anchor.Body = bodies[b].Key;
        anchor.Point = point;
        anchor.Beside = beside;
        anchor.Version = versions[b];
        if (!world.RestOf(b, point, out anchor.Rest, out anchor.Bone))
            (anchor.Rest, anchor.Bone) = (default, 0);
        var d = at - p;
        anchor.Local = new Vector3(Vector3.Dot(d, x), Vector3.Dot(d, y), Vector3.Dot(d, z));
        return true;
    }

    /// <summary> Where an anchored piece is now, and which way the skin faces there; false where its body is not here or its skin was read anew. </summary>
    private bool Place(int b, in Anchor anchor, out Vector3 at, out Vector3 normal)
    {
        (at, normal) = (default, Vector3.UnitY);
        if (b < 0 || anchor.Version != versions[b] || !SkinFrame(b, anchor.Point, anchor.Beside, out var p, out var x, out normal, out var z))
            return false;

        at = p + x * anchor.Local.X + normal * anchor.Local.Y + z * anchor.Local.Z;
        return float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary> A way in the world, in an anchor's skin frame now; and back. </summary>
    private bool ToLocal(int b, in Anchor anchor, Vector3 way, out Vector3 local)
    {
        local = default;
        if (!SkinFrame(b, anchor.Point, anchor.Beside, out _, out var x, out var y, out var z))
            return false;

        local = new Vector3(Vector3.Dot(way, x), Vector3.Dot(way, y), Vector3.Dot(way, z));
        return true;
    }

    private bool ToWorld(int b, in Anchor anchor, Vector3 local, out Vector3 way)
    {
        way = default;
        if (!SkinFrame(b, anchor.Point, anchor.Beside, out _, out var x, out var y, out var z))
            return false;

        way = x * local.X + y * local.Y + z * local.Z;
        return true;
    }

    /// <summary> Whether an anchored piece's body is here with its skin ready, the piece found again on it first where the skin was read anew. False: wait. </summary>
    private bool Ready(int b, ref Anchor anchor, Vector3 last, bool lastKnown, out bool gone)
    {
        gone = false;
        if (!Begun(b))
            return false;
        if (anchor.Version == versions[b])
            return true;

        if (Reproject(b, ref anchor, last, lastKnown))
        {
            moved[b]++;
            return true;
        }

        lost[b]++;
        gone = true;
        return false;
    }

    /// <summary> After a body's skin was read anew: the piece's point found again on the new skin by where it lay at rest (on the same bone first). </summary>
    private bool Reproject(int b, ref Anchor anchor, Vector3 last, bool lastKnown)
    {
        var point = world.NearestAtRest(b, anchor.Rest, anchor.Bone, 0.03f);
        if (point < 0)
            return false;

        // Where it was last frame along the skin, kept, when that is near the new point; else the same place against the new point. Either way as high off
        // the new skin as it was off the old one, so a fuller new skin (a bulkier outfit, another body) never closes over it.
        var local = anchor.Local;
        if (lastKnown && world.PointAt(b, point, out var p, out _) && Vector3.DistanceSquared(p, last) < 0.03f * 0.03f)
        {
            if (!Pin(b, point, last, ref anchor))
                return false;
            anchor.Local.Y = local.Y;
            return true;
        }

        if (!Pin(b, point, default, ref anchor))
            return false;
        anchor.Local = local;
        return true;
    }

    // ---- shots, fills, push out, clean --------------------------------------------------------------------------------------------------------------------

    /// <summary> What one pulse let out. </summary>
    internal readonly record struct CumShot(int Ropes, int Drops);

    /// <summary> Pulses weaker than this let out no rope: a drop or two, then the tip drips. </summary>
    public const float Weak = 0.5f;

    /// <summary> With this much or more, a strong pulse lets out two ropes: from about 80 % on the slider. </summary>
    public const float TwoRopesFrom = 2f;

    /// <summary> One pulse out of a tip: a rope and drops, more and further when it is stronger.
    /// The same seed gives the same shapes on both screens. </summary>
    public CumShot Shoot(ulong shooter, Vector3 tip, Vector3 way, float strength, uint seed)
    {
        if (!float.IsFinite(tip.X + tip.Y + tip.Z))
            return default;

        way = Whole(way, -Vector3.UnitZ);
        var s = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0.5f;
        var look = LookFor(shooter, out var lk, out var stays);
        var (much, thick) = (lk.Much, lk.Thick);
        var random = new CumRandom(seed);
        var (ropes, drops) = (0, 0);
        Counts.Shots++;

        // More of it flies a little further too.
        var v0 = Speed(s, much) * (0.85f + 0.3f * random.Float());
        if (s >= Weak)
        {
            var length = (0.06f + 0.16f * s) * MathF.Sqrt(much);
            for (var r = 0; r < (much >= TwoRopesFrom ? 2 : 1); r++)
            {
                var aim = Vector3.Normalize(random.InCone(way, (3f + 9f * (1f - s)) * MathF.PI / 180f) + Vector3.UnitY * 0.08f);
                if (StartShotRope(shooter, look, stays, tip, aim, v0 * (r == 0 ? 1f : 0.8f), s, thick, length, ref random) >= 0)
                    ropes++;
            }
        }

        var count = s >= Weak ? (int)MathF.Round((0.5f + 2.5f * s) * much) : 1 + (int)(random.Float() * 2f);
        for (var k = 0; k < count; k++)
        {
            var dir = Vector3.Normalize(random.InCone(way, 12f * MathF.PI / 180f) + Vector3.UnitY * 0.08f);
            var speed = s >= Weak ? v0 * (0.55f + 0.4f * random.Float()) : 0.3f * (0.8f + 0.4f * random.Float());
            var radius = 0.0035f * thick * (0.7f + 0.6f * random.Float());
            var delay = random.Float() * 0.12f;
            if (StartDrop(shooter, look, stays, tip, dir * speed, radius, delay, false) >= 0)
                drops++;
        }

        if (s < Weak)
            StartTipDrip(shooter, look, stays, tip, way, ref random);
        return new CumShot(ropes, drops);
    }

    private static float Speed(float strength, float much) => (1.8f + 2.4f * strength) * MathF.Pow(much / CumLook.UsualMuch, 0.2f);

    /// <summary> How fast a shot of this strength leaves the tip, in metres a second, before what chance adds or takes. </summary>
    public float ShotSpeed(ulong shooter, float strength)
    {
        LookFor(shooter, out var look, out _);
        return Speed(float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0.5f, look.Much);
    }

    /// <summary> The way to shoot from one place so it lands on another at this speed: the flatter of the two arcs, and as far as it goes for a place out of range. </summary>
    public static Vector3 AimAt(Vector3 from, Vector3 to, float speed, Vector3 otherwise)
    {
        var d = to - from;
        var flat = new Vector3(d.X, 0f, d.Z);
        var far = flat.Length();
        if (!(speed > 0.1f) || !float.IsFinite(far + d.Y))
            return otherwise;
        if (far < 1e-3f)
            return d.Y >= 0f ? Vector3.UnitY : -Vector3.UnitY;

        var v2 = speed * speed;
        var under = v2 * v2 - Gravity * (Gravity * far * far + 2f * d.Y * v2);
        var rise = under >= 0f ? (v2 - MathF.Sqrt(under)) / (Gravity * far) : 1f;
        return Vector3.Normalize(flat / far + Vector3.UnitY * rise);
    }

    /// <summary> Wipes everything on a body: what landed on it, what hangs off it or drips from it, and what fills it. Its eyes open again. </summary>
    public int Clean(ulong body)
    {
        var ended = 0;
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Stage == BlobStage.Skin && blob.Anchor.Body == body)
            {
                EndBlob(k);
                ended++;
            }
        }

        for (var r = 0; r < ropes.Length; r++)
        {
            // On the body, or hanging from it (a drip from its tip or opening, a pull-out rope).
            if (ropes[r].On && ((ropes[r].Owner == body && ropes[r].Kind is RopeKind.Drip or RopeKind.Pull) || RopeOn(r, body)))
            {
                EndRope(r);
                ended++;
            }
        }

        for (var h = 0; h < holes.Length; h++)
        {
            if (holes[h].On && holes[h].Body == body)
                EndHole(h);
        }

        DrySquirts(body);
        OpenEye(body, 0, true);
        OpenEye(body, 1, true);
        Counts.Cleaned += ended;
        return ended;
    }

    /// <summary> A body takes no part any more: it is wiped, and all that came from it goes, wherever it lies or whatever it fills, with what was yet to come. </summary>
    public int TakeOut(ulong body)
    {
        var ended = Clean(body);
        for (var k = 0; k < blobs.Length; k++)
        {
            if ((blobs[k].Shooter == body || Has(blobs[k].Of, body)) && blobs[k].Stage != BlobStage.Free)
            {
                EndBlob(k);
                ended++;
            }
        }

        for (var r = 0; r < ropes.Length; r++)
        {
            if (ropes[r].On && (ropes[r].Owner == body || Has(ropes[r].Of, body)))
            {
                EndRope(r);
                ended++;
            }
        }

        return ended + Empty(0, body);
    }

    /// <summary> What this giver filled, alone or with others, is empty at once, with nothing running out of it: of one body, or with 0 of every body. How many openings that were. </summary>
    private int Empty(ulong body, ulong giver)
    {
        var emptied = 0;
        for (var h = 0; h < holes.Length; h++)
        {
            if (!holes[h].On || !Has(holes[h].Of, giver) || (body != 0 && holes[h].Body != body))
                continue;

            EndHole(h);
            emptied++;
        }

        return emptied;
    }

    /// <summary> This one's cum may go only so far on this body from now on: what of it lies or fills past that is gone at once. Everything with nowhere; else what is on the face,
    /// and what is inside where it may not be. How much went. </summary>
    public int KeepTo(ulong body, ulong shooter, PairCum upTo)
    {
        if (upTo >= PairCum.Anywhere || body == shooter)
            return 0;

        // By the world's bodies as they are now, as with a push: the last step's may stand in another order.
        var b = -1;
        for (var k = 0; k < world.Bodies && b < 0; k++)
        {
            if (world.BodyAt(k).Key == body)
                b = k;
        }

        var ended = upTo < PairCum.Inside ? Empty(body, shooter) : 0;
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Stage == BlobStage.Free || (blob.Shooter != shooter && !Has(blob.Of, shooter)))
                continue;

            // With nowhere also what has just come out of the body and is still in the air.
            if (blob.Stage == BlobStage.Skin && blob.Anchor.Body == body ? Bars(b, blob.Anchor, upTo) : upTo == PairCum.Nowhere && Has(blob.Of, shooter) && blob.Shooter == body)
            {
                EndBlob(k);
                ended++;
            }
        }

        for (var r = 0; r < ropes.Length; r++)
        {
            if (!ropes[r].On || (ropes[r].Shooter != shooter && !Has(ropes[r].Of, shooter)))
                continue;

            var goes = Has(ropes[r].Of, shooter) && ropes[r].Owner == body && (upTo == PairCum.Nowhere || ropes[r].Socket == Mouth);
            for (var i = 0; i < ropes[r].Count && !goes; i++)
            {
                ref var p = ref points[r * RopePoints + i];
                goes = p.State == PointState.Pinned && p.Anchor.Body == body && Bars(b, p.Anchor, upTo);
            }

            if (!goes)
                continue;

            EndRope(r);
            ended++;
        }

        return ended;
    }

    /// <summary> A place on a body where cum that may go only so far has nothing to do any more: all of it with nowhere, else the face. Found by where it lay at rest on a skin read anew. </summary>
    private bool Bars(int b, in Anchor anchor, PairCum upTo)
        => upTo == PairCum.Nowhere || (b >= 0 && world.OnFace(b, anchor.Version == world.SkinVersion(b) ? anchor.Point : world.NearestAtRest(b, anchor.Rest, anchor.Bone, 0.03f)));

    /// <summary> Wipes everything on this screen. </summary>
    public int CleanAll()
    {
        var ended = 0;
        for (var k = 0; k < blobs.Length; k++)
        {
            if (blobs[k].Stage != BlobStage.Free)
            {
                EndBlob(k);
                ended++;
            }
        }

        for (var r = 0; r < ropes.Length; r++)
        {
            if (ropes[r].On)
            {
                EndRope(r);
                ended++;
            }
        }

        for (var h = 0; h < holes.Length; h++)
        {
            if (holes[h].On)
                EndHole(h);
        }

        DrySquirts(0);

        // Every eye shut now (its pieces ended above opened it already) and every body here opens; each is told once.
        for (var e = 0; e < eyes.Length; e++)
        {
            if (eyes[e].Body != 0)
                OpenEye(eyes[e].Body, eyes[e].Side, true);
        }

        for (var b = 0; b < bodyCount; b++)
        {
            OpenEye(bodies[b].Key, 0, true);
            OpenEye(bodies[b].Key, 1, true);
        }

        Counts.Cleaned += ended;
        return ended;
    }

    // ---- eyes ---------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> One eye of one body: how shut it is, how many pieces on or by it keep it so, and whether that changed since last asked. </summary>
    private struct EyeState
    {
        public ulong Body;
        public int Side, Pieces;
        public float Shut;
        public bool Changed;
    }

    private readonly EyeState[] eyes = new EyeState[MostEyes];
    private readonly CumEyeEvent[] eyesTaken = new CumEyeEvent[MostEyes];

    /// <summary> The eyes that changed since last asked: shut by cum landing on or by them, open again once it is gone or cleaned. </summary>
    public ReadOnlySpan<CumEyeEvent> TakeEyes()
    {
        var n = 0;
        for (var e = 0; e < eyes.Length; e++)
        {
            ref var eye = ref eyes[e];
            if (!eye.Changed)
                continue;

            eyesTaken[n++] = new CumEyeEvent { Body = eye.Body, Side = eye.Side, Shut = eye.Shut };
            eye.Changed = false;
            if (eye.Pieces <= 0)
                eye = default;
        }

        return eyesTaken.AsSpan(0, n);
    }

    private int EyeOf(ulong body, int side, bool make)
    {
        var free = -1;
        for (var e = 0; e < eyes.Length; e++)
        {
            if (eyes[e].Body == body && eyes[e].Side == side && body != 0)
                return e;
            if (free < 0 && eyes[e].Body == 0)
                free = e;
        }

        if (!make || free < 0)
            return -1;

        eyes[free] = new EyeState { Body = body, Side = side };
        return free;
    }

    /// <summary> An eye opens: whatever was on it is forgotten. <paramref name="always"/> (a clean): told as opened even where it was not shut. </summary>
    private void OpenEye(ulong body, int side, bool always = false)
    {
        var e = EyeOf(body, side, always);
        if (e < 0)
            return;

        ref var eye = ref eyes[e];
        eye.Pieces = 0;
        eye.Changed |= always || eye.Shut > 0f;
        eye.Shut = 0f;
        if (!eye.Changed)
            eye = default;
    }

    /// <summary> A piece on or by a body's eyes (one bit a side) is gone: an eye with nothing left on it opens. </summary>
    private void LetEyes(ulong body, byte sides)
    {
        for (var side = 0; side < 2; side++)
        {
            if ((sides & (1 << side)) == 0)
                continue;

            var e = EyeOf(body, side, false);
            if (e >= 0 && --eyes[e].Pieces <= 0)
                OpenEye(body, side);
        }
    }

    /// <summary> Something landed on a body's skin here: an eye right under it shuts, one near it squints. The sides it keeps shut, one bit each. </summary>
    private byte NearEyes(int b, Vector3 at)
    {
        var size = MathF.Max(bodies[b].Size, 0.3f);
        byte sides = 0;
        for (var side = 0; side < 2; side++)
        {
            if (!world.EyeAt(b, side, out var eye))
                continue;

            var shut = Shut(Vector3.Distance(eye, at) / size);
            if (shut <= 0f)
                continue;

            var e = EyeOf(bodies[b].Key, side, true);
            if (e < 0)
                continue;

            eyes[e].Pieces++;
            if (shut > eyes[e].Shut)
                (eyes[e].Shut, eyes[e].Changed) = (shut, true);
            sides |= (byte)(1 << side);
        }

        return sides;
    }

    /// <summary> How shut an eye is with cum this far from it (as a share of the body's size). </summary>
    private static float Shut(float far) => far < 0.016f ? 1f : far < 0.035f ? 0.25f + 0.75f * (1f - (far - 0.016f) / 0.019f) : 0f;

    /// <summary> A splat that ran: the eyes it is now too far from to keep shut let go of it. </summary>
    private byte StillNearEyes(int b, Vector3 at, byte sides)
    {
        var size = MathF.Max(bodies[b].Size, 0.3f);
        for (var side = 0; side < 2; side++)
        {
            if ((sides & (1 << side)) == 0 || !world.EyeAt(b, side, out var eye) || Shut(Vector3.Distance(eye, at) / size) > 0f)
                continue;

            LetEyes(bodies[b].Key, (byte)(1 << side));
            sides &= (byte)~(1 << side);
        }

        return sides;
    }

    // ---- the step -----------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Moves everything on by <paramref name="dt"/> seconds (at most 0.1) and writes the stand-ins' poses. <paramref name="camera"/>: NaN for none. </summary>
    public void Step(float dt, Vector3 camera)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        ReadBodies();

        var before = Now;
        carried += dt;
        var (steps, h) = ((int)((carried + 1e-6f) / Substep), Substep);
        if (steps > MostSubsteps)
        {
            // A slow frame: as many steps as allowed, each longer, so nothing falls behind the clock.
            (steps, h) = (MostSubsteps, carried / MostSubsteps);
            carried = 0f;
        }
        else
        {
            carried = MathF.Max(0f, carried - steps * Substep);
        }

        FollowSkin();
        StepSources();
        for (var k = 0; k < steps; k++)
        {
            Now += h;
            FlyBlobs(h);
            FlyRopes(h);
            lastStep = h;
        }

        var frame = (float)(Now - before);
        SettleBlobs(frame);
        SettleRopes(frame);
        StepHoles(frame);
        StepSquirts();
        Draw(camera);

        for (var b = 0; b < bodyCount; b++)
        {
            Counts.Moved += moved[b];
            Counts.Lost += lost[b];
            if (Note != null && moved[b] + lost[b] > 0)
                Note($"cum: skin of {Name(bodies[b].Key)} changed; {moved[b]} kept pieces moved, {lost[b]} lost");
        }
    }

    private string Name(ulong key) => Who?.Invoke(key) ?? key.ToString("x");

    // ---- the poses ----------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> How many stand-ins a look needs now. </summary>
    public int Wanted(int look) => look is >= 0 and < CumSlots.Looks ? Slots.Wanted(look) : 0;

    /// <summary> A stand-in's pose after the last step (stand-in 0 to <see cref="Wanted"/> - 1 of a look). </summary>
    public CumStandInPose Pose(int look, int stand) => poses[look * CumSlots.StandIns + stand];

    /// <summary> Pieces alive now, of all kinds. </summary>
    public int Live { get; private set; }

    private void Draw(Vector3 camera)
    {
        var useCamera = float.IsFinite(camera.X + camera.Y + camera.Z);
        for (var l = 0; l < CumSlots.Looks; l++)
        {
            var wanted = Slots.Wanted(l);
            var clear = Math.Max(wanted, drawnBefore[l]);
            for (var s = 0; s < clear; s++)
            {
                var pose = poses[l * CumSlots.StandIns + s];
                Array.Clear(pose.Bones);
                pose.Look = l;
                pose.Used = s < wanted ? Slots.Used(l, s) : 0;
            }

            drawnBefore[l] = wanted;
            lookPieces[l] = 0;
        }

        var live = 0;
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Stage == BlobStage.Free)
                continue;

            live++;
            lookPieces[blob.Look]++;
            if (useCamera && blob.Placed)
            {
                var far = Vector3.DistanceSquared(blob.At, camera);
                if (blob.Far && far < ShowNear * ShowNear)
                    blob.Far = false;
                else if (!blob.Far && far > FoldFar * FoldFar)
                    blob.Far = true;
            }

            if (!blob.Far && blob.Placed)
                DrawBlob(ref blob, poses[blob.Look * CumSlots.StandIns + blob.Stand]);
        }

        for (var r = 0; r < ropes.Length; r++)
        {
            ref var rope = ref ropes[r];
            if (!rope.On)
                continue;

            live++;
            lookPieces[rope.Look]++;
            if (useCamera)
            {
                var far = Vector3.DistanceSquared(points[r * RopePoints].At, camera);
                if (rope.Far && far < ShowNear * ShowNear)
                    rope.Far = false;
                else if (!rope.Far && far > FoldFar * FoldFar)
                    rope.Far = true;
            }

            if (!rope.Far && !rope.Away)
                DrawRope(r);
        }

        // A filled opening keeps its giver's look: what runs out of it later is drawn in it.
        for (var h = 0; h < holes.Length; h++)
        {
            ref var hole = ref holes[h];
            if (hole.On && (hole.Fill > 0f || hole.Pull >= 0 || hole.Drip >= 0 || hole.PushLeft > 0))
                lookPieces[hole.Slot]++;
        }

        // A look whose last piece is gone is free for another colour (the user's own stays).
        for (var l = 0; l < CumSlots.Looks; l++)
        {
            if (looks[l].On && !looks[l].Own && lookPieces[l] == 0)
                looks[l].On = false;
        }

        Live = live;
    }

    // ---- what is where, for Diagnostics and the checks ------------------------------------------------------------------------------------------------

    /// <summary> Every piece alive now into <paramref name="into"/> (as many as fit); how many there are. </summary>
    public int Pieces(Span<CumPieceView> into)
    {
        var n = 0;
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Stage == BlobStage.Free)
                continue;

            if (n < into.Length)
            {
                var landed = blob.Stage is BlobStage.Skin or BlobStage.Floor;
                into[n] = new CumPieceView
                {
                    Kind = landed ? CumKind.Splat : CumKind.Drop, Look = blob.Look, Stand = blob.Stand, Bone = CumSlots.BoneOf(landed ? CumKind.Splat : CumKind.Drop, blob.Index),
                    Stage = blob.Stage switch { BlobStage.Waiting => CumPieceStage.Waiting, BlobStage.Flying => CumPieceStage.Flying, BlobStage.Skin => CumPieceStage.Skin, _ => CumPieceStage.Floor },
                    Body = blob.Stage == BlobStage.Skin ? blob.Anchor.Body : 0, At = blob.At, Normal = blob.Normal, Radius = blob.Radius, Rope = -1, Point = k,
                    Stand1 = -1, Bone1 = -1, Pool = blob.Pool, Shown = blob.Placed && !blob.Far, Bead = blob.Bead, High = blob.Bead ? blob.High : 0f,
                };
            }

            n++;
        }

        for (var r = 0; r < ropes.Length; r++)
        {
            ref var rope = ref ropes[r];
            if (!rope.On)
                continue;

            for (var i = 0; i < rope.Count; i++)
            {
                ref var p = ref points[r * RopePoints + i];
                if (n < into.Length)
                {
                    into[n] = new CumPieceView
                    {
                        Kind = CumKind.Tube, Look = rope.Look, Stand = rope.Stand0, Bone = CumSlots.BoneOf(CumKind.Tube, rope.Tube0), Stand1 = rope.Stand1,
                        Bone1 = rope.Tube1 >= 0 ? CumSlots.BoneOf(CumKind.Tube, rope.Tube1) : -1,
                        Stage = p.State switch
                        {
                            PointState.Waiting => CumPieceStage.Waiting, PointState.Pinned => CumPieceStage.Skin, PointState.Floor => CumPieceStage.Floor,
                            PointState.Held => CumPieceStage.Held, _ => CumPieceStage.Flying,
                        },
                        Body = p.State == PointState.Pinned ? p.Anchor.Body : 0, At = p.At, Normal = p.Normal, Radius = p.Radius, Rope = r, Point = i,
                        Spacing = rope.Spacing, Shot = rope.Kind is RopeKind.Shot or RopeKind.Stream, Shown = !rope.Far, Drool = rope.Kind == RopeKind.Drool,
                    };
                }

                n++;
            }
        }

        return n;
    }

    // ---- small maths --------------------------------------------------------------------------------------------------------------------------------------

    internal static float Square(float x) => x * x;

    internal static Vector3 Whole(Vector3 v, Vector3 otherwise)
    {
        var length = v.Length();
        return length > 1e-6f && float.IsFinite(length) ? v / length : otherwise;
    }

    /// <summary> Some way square to a whole vector. </summary>
    internal static Vector3 Across(Vector3 way)
        => Vector3.Normalize(MathF.Abs(way.Y) < 0.9f ? Vector3.Cross(way, Vector3.UnitY) : Vector3.Cross(way, Vector3.UnitX));

    /// <summary> The turn that takes the model's x, y, z to these (y and z whole and square to each other). </summary>
    internal static Quaternion Frame(Vector3 up, Vector3 along)
    {
        var across = Vector3.Cross(up, along);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            across.X, across.Y, across.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            along.X, along.Y, along.Z, 0f,
            0f, 0f, 0f, 1f)));
    }

    /// <summary> A frame whose z runs along <paramref name="along"/>, its y as near <paramref name="up"/> as can be. </summary>
    internal static Quaternion Along(Vector3 along, Vector3 up)
    {
        along = Whole(along, Vector3.UnitZ);
        var y = up - along * Vector3.Dot(up, along);
        if (y.LengthSquared() < 1e-8f)
            y = Vector3.Cross(along, Across(along));
        return Frame(Vector3.Normalize(y), along);
    }

    /// <summary> A frame whose y is <paramref name="up"/>, its z as near <paramref name="lay"/> as can be. </summary>
    internal static Quaternion Lying(Vector3 up, Vector3 lay)
    {
        up = Whole(up, Vector3.UnitY);
        var z = lay - up * Vector3.Dot(lay, up);
        if (z.LengthSquared() < 1e-8f)
            z = Across(up);
        return Frame(up, Vector3.Normalize(z));
    }

    internal static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
