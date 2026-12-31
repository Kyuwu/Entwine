using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> Cum ropes: rows of points that fly, stick to skin, hang over edges and lie on the floor.
/// Also drips that hang from a tip, and ropes that stretch and snap on pull-out. </summary>
internal sealed partial class CumSim
{
    public const int MostRopes = CumSlots.Looks * CumSlots.StandIns * CumSlots.TubesEach;
    public const int RopePoints = 16;

    /// <summary> Times a substep the rope's points are pulled back to their spacing. </summary>
    public const int RopePasses = 6;

    /// <summary> Every other point of a rope is at least this many spacings apart: it bends to about a right angle at the most. </summary>
    public const float Unfold = 1.4f;

    /// <summary> A shot rope's points are this far apart (m), and leave the tip as soon as the one before is that far out. </summary>
    public const float ShotSpacing = 0.022f, LeastSpacing = 0.015f, MostSpacing = 0.03f;

    /// <summary> After this long a shot rope's free end hangs; longer than <see cref="LongestHang"/> its end drops off. </summary>
    public const float HangAfter = 1.2f, LongestHang = 0.04f;

    /// <summary> A pull-out rope snaps this far apart at the most, or after this long. </summary>
    public const float PullLeast = 0.06f, PullMost = 0.14f, PullLongest = 2.5f;

    /// <summary> How long a pull-out rope holds at least (s), how far it stretches (m),
    /// and how long its torn half still hangs from the opening (s). </summary>
    public const float PullHoldLeast = 0.4f, PullHoldMost = 0.7f, PullStretch = 0.25f, PullHangs = 0.35f;

    /// <summary> A torn pull-out rope draws back this fast (m/s) to hang this long between its points (m). </summary>
    public const float PullRecoil = 0.25f, PullDroop = 0.008f;

    /// <summary> A shot rope's radius before its look's thickness, the pulse's strength and its shape along it; a pull-out rope's at its ends. </summary>
    public const float ShotRadius = 0.0045f, PullRadius = 0.004f;

    private enum RopeKind : byte
    {
        Shot,
        Drip,
        Pull,
        Stream,

        /// <summary> Drool: laid on skin point by point by the bead running down it (see CumDrool). </summary>
        Drool,
    }

    private enum PointState : byte
    {
        /// <summary> Not out of the tip yet. </summary>
        Waiting,
        Free,

        /// <summary> On skin, going with it. </summary>
        Pinned,
        Floor,

        /// <summary> Held where the rope comes out of (a drip's top, a pull-out rope's ends). </summary>
        Held,
    }

    private struct Rope
    {
        /// <summary> In use; folded away for being far off; lying on a body that is not here now. </summary>
        public bool On, Far, Away;
        public RopeKind Kind;
        public byte Look;
        public short Stand0, Tube0, Stand1, Tube1;
        public int Count;
        public float Spacing, Stays, Thick;

        /// <summary> Whose tip it comes out of (<see cref="Socket"/> -1), or whose opening. </summary>
        public ulong Owner;
        public int Socket;

        /// <summary> Who it counts as from, for who it may land on (an opening's own body for what comes out of it); and whose it was then (nobody for their own). </summary>
        public ulong Shooter;
        public Givers Of;

        /// <summary> Where it comes out and which way, this frame; a pull-out rope's other end, the tip. </summary>
        public Vector3 From, Way, To, Launch;

        public double Born, Ends, DropAt;

        /// <summary> The step it was moved in last, by the simulation's clock. </summary>
        public double Flew;

        /// <summary> When its owner was last in the scene. </summary>
        public double Seen;
        public CumRandom Random;

        // A drip: the bead at its end now and to begin with, how long it grows before it snaps, how fast its spacing grows.
        public float Bead, BeadFrom, SnapAt, Grow;
        public int Snaps, SnapsMost;

        // Pulling out: who gave, how long it holds the tip at least, and torn off the tip before then.
        public ulong Giver;
        public float Hold;
        public bool Torn;

        /// <summary> A mouth's string (off the chin, to the tip): thin, with a small bead. </summary>
        public bool Fine;

        /// <summary> Drool: the bead that lays it. A drip: the bead of drool it hangs from. As its number + 1 and when it landed; 0 for none. </summary>
        public int Head;
        public double HeadLanded;
    }

    private struct RopePoint
    {
        public PointState State;
        public bool Clear;

        /// <summary> A drip's or pull-out rope's free point: where it was last kept out of the skin (<see cref="Looked"/>: it has been). </summary>
        public bool Looked;
        public Vector3 Checked;

        /// <summary> The eyes it keeps shut while pinned on or by them, one bit a side. </summary>
        public byte Eyes;
        public Vector3 At, Prev, Speed, Normal;
        public float Radius;
        public double OutAt;
        public Anchor Anchor;
    }

    private readonly Rope[] ropes = new Rope[MostRopes];
    private readonly RopePoint[] points = new RopePoint[MostRopes * RopePoints];

    /// <summary> A rope with its tubes taken (the oldest rope of the look ending when there are none); -1 for none. </summary>
    private int NewRope(int look, int tubes, RopeKind kind)
    {
        var r = -1;
        for (var k = 0; k < ropes.Length; k++)
        {
            if (!ropes[k].On)
            {
                r = k;
                break;
            }
        }

        if (r < 0)
            return -1;

        if (!TakeTube(look, out var stand0, out var tube0))
            return -1;

        var (stand1, tube1) = (-1, -1);
        if (tubes > 1 && !TakeTube(look, out stand1, out tube1))
            (stand1, tube1) = (-1, -1);

        ropes[r] = new Rope
        {
            On = true, Kind = kind, Look = (byte)look, Stand0 = (short)stand0, Tube0 = (short)tube0, Stand1 = (short)stand1, Tube1 = (short)tube1,
            Born = Now, Seen = Now, Ends = double.PositiveInfinity, Socket = -1, Thick = 1f,
        };
        Array.Clear(points, r * RopePoints, RopePoints);
        Counts.Ropes++;
        return r;
    }

    private bool TakeTube(int look, out int stand, out int tube)
    {
        if (Slots.Take(look, CumKind.Tube, out stand, out tube))
            return true;
        return EvictOldestRope(look) && Slots.Take(look, CumKind.Tube, out stand, out tube);
    }

    private bool EvictOldestRope(int look)
    {
        var (oldest, when) = (-1, double.MaxValue);
        for (var r = 0; r < ropes.Length; r++)
        {
            if (ropes[r].On && ropes[r].Look == look && ropes[r].Born < when)
                (oldest, when) = (r, ropes[r].Born);
        }

        if (oldest < 0)
            return false;

        EndRope(oldest);
        Counts.Evicted++;
        return true;
    }

    private void EndRope(int r)
    {
        ref var rope = ref ropes[r];
        if (!rope.On)
            return;

        Slots.Give(rope.Look, CumKind.Tube, rope.Stand0, rope.Tube0);
        if (rope.Tube1 >= 0)
            Slots.Give(rope.Look, CumKind.Tube, rope.Stand1, rope.Tube1);
        for (var i = 0; i < RopePoints; i++)
        {
            ref var p = ref points[r * RopePoints + i];
            if (p.Eyes != 0)
                LetEyes(p.Anchor.Body, p.Eyes);
            p.Eyes = 0;
        }

        for (var h = 0; h < holes.Length; h++)
        {
            if (holes[h].Pull == r)
                holes[h].Pull = -1;
            if (holes[h].Drip == r)
                holes[h].Drip = -1;
        }

        rope = default;
    }

    /// <summary> Whether any point of a rope lies on a body. </summary>
    private bool RopeOn(int r, ulong body)
    {
        for (var i = 0; i < ropes[r].Count; i++)
        {
            ref var p = ref points[r * RopePoints + i];
            if (p.State == PointState.Pinned && p.Anchor.Body == body)
                return true;
        }

        return false;
    }

    // ---- starting ropes -----------------------------------------------------------------------------------------------------------------------------------

    /// <summary> A shot's rope: its points out of the tip one after another, each a little slower, snaking a little, thickest a third of the way along, lumpy. </summary>
    private int StartShotRope(ulong shooter, int look, float stays, Vector3 tip, Vector3 aim, float v0, float s, float thick, float length, ref CumRandom random)
    {
        var n = Math.Clamp((int)MathF.Round(length / ShotSpacing) + 1, 4, RopePoints);
        var r = NewRope(look, n > RopePoints / 2 ? 2 : 1, RopeKind.Shot);
        if (r < 0)
            return -1;

        ref var rope = ref ropes[r];
        rope.Owner = rope.Shooter = shooter;
        rope.From = rope.Launch = tip;
        rope.Way = aim;
        rope.Count = n;
        rope.Stays = stays;
        rope.Ends = Now + 2.0 + stays;
        rope.Spacing = Math.Clamp(length / (n - 1), LeastSpacing, MostSpacing);
        var every = rope.Spacing / MathF.Max(v0, 0.5f);
        rope.Random = new CumRandom(random.Next());

        var side = Across(aim);
        var wiggle = 0.04f * (1f - s);
        var phase = random.Float() * MathF.Tau;
        for (var i = 0; i < n; i++)
        {
            ref var p = ref points[r * RopePoints + i];
            var t = i / (float)(n - 1);
            var way = Vector3.Normalize(aim + side * wiggle * MathF.Sin(phase + 1.3f * i));
            p.State = PointState.Waiting;
            p.OutAt = Now + i * every;
            p.Speed = way * v0 * (1f - 0.02f * i);
            var middle = 1f - MathF.Abs(t - 0.35f) / 0.65f;
            p.Radius = ShotRadius * thick * (0.65f + 0.35f * s) * (0.75f + 0.55f * middle) * (0.75f + 0.5f * random.Float()) * (i == n - 1 ? 0.85f : 1f);
            p.At = p.Prev = tip;
            p.Normal = Vector3.UnitY;
        }

        return r;
    }

    /// <summary> The tip drips for a while after coming outside: a thin string with a bead growing at its end, snapping off every few seconds. </summary>
    private void StartTipDrip(ulong shooter, int look, float stays, Vector3 tip, Vector3 way, ref CumRandom random, in Givers of = default)
    {
        for (var k = 0; k < ropes.Length; k++)
        {
            if (ropes[k].On && ropes[k].Kind == RopeKind.Drip && ropes[k].Owner == shooter && ropes[k].Socket < 0)
            {
                ropes[k].Ends = Math.Max(ropes[k].Ends, Now + random.Range(20f, 40f));
                return;
            }
        }

        var r = StartDrip(shooter, -1, look, stays, tip, way, random.Next(), 4f, 7f, of);
        if (r >= 0)
            ropes[r].Ends = Now + random.Range(20f, 40f);
    }

    /// <summary> A drip hanging from a tip (<paramref name="socket"/> -1) or an opening, laid out the way out of it and down to begin with (not into the body). </summary>
    private int StartDrip(ulong owner, int socket, int look, float stays, Vector3 from, Vector3 way, uint seed, float least, float most, in Givers of = default)
    {
        var r = NewRope(look, 1, RopeKind.Drip);
        if (r < 0)
            return -1;

        ref var rope = ref ropes[r];
        rope.Owner = rope.Shooter = owner;
        rope.Of = of;
        rope.Socket = socket;
        rope.From = rope.Launch = from;
        rope.Count = 6;
        rope.Stays = stays;
        rope.Random = new CumRandom(seed);
        rope.SnapsMost = int.MaxValue;
        rope.Thick = LookAt(look).Thick;
        NextDrip(ref rope, least, most);
        var lay = Whole(Whole(way, Vector3.Zero) - Vector3.UnitY * 0.7f, -Vector3.UnitY);
        for (var i = 0; i < rope.Count; i++)
        {
            ref var p = ref points[r * RopePoints + i];
            p.State = i == 0 ? PointState.Held : PointState.Free;
            p.At = p.Prev = from + lay * (rope.Spacing * i);
            p.Normal = Vector3.UnitY;
            p.Clear = true;

            // Skin right there (something under the opening): the rest starts bunched up on it, and draws out from there.
            if (i > 0 && HitSkin(owner, of, true, points[r * RopePoints + i - 1].At, p.At, 0.004f, out _, out _, out _))
                p.At = p.Prev = points[r * RopePoints + i - 1].At;
        }

        return r;
    }

    /// <summary> A drip begins anew: short, a small bead, how far it hangs before it snaps and how long it takes to get there. </summary>
    private static void NextDrip(ref Rope rope, float least, float most)
    {
        rope.Spacing = 0.003f;
        rope.BeadFrom = rope.Bead = 0.0018f * rope.Thick;
        rope.SnapAt = rope.Random.Range(0.05f, 0.09f);
        rope.Grow = (rope.SnapAt / (rope.Count - 1) - rope.Spacing) / rope.Random.Range(least, most);
    }

    // ---- moving -------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Once a frame: where each rope comes out (the tip or opening as it is now), and drops waiting at a tip. </summary>
    private void StepSources()
    {
        FollowTips();
        FollowOpenings();
        for (var r = 0; r < ropes.Length; r++)
        {
            ref var rope = ref ropes[r];
            if (!rope.On || rope.Kind == RopeKind.Drool)
                continue;

            // All of a shot is out: it needs its tip no more, and finding that for every rope that lies somewhere is work for nothing.
            if (rope.Kind == RopeKind.Shot && points[r * RopePoints + rope.Count - 1].State != PointState.Waiting)
                continue;

            var b = BodyIndex(rope.Owner);
            if (b < 0)
            {
                // A drip whose tip or opening has left the scene for a moment: its bead falls and it ends, so no string hangs in empty air.
                if (rope.Kind == RopeKind.Drip && Now - rope.Seen > OwnerGoneFor)
                    LetDripFall(r);
                continue;
            }

            rope.Seen = Now;
            if (rope.Socket < 0)
            {
                if (world.TipOf(b, out var tip, out var way) && float.IsFinite(tip.X + tip.Y + tip.Z))
                    (rope.From, rope.Way) = (tip, rope.Kind == RopeKind.Shot ? rope.Way : way);
            }
            else if (rope.Head > 0)
            {
                // Hanging from a bead of drool: it goes with the bead, and falls once that is gone.
                if (!DroolHolds(in rope, out var held))
                {
                    LetDripFall(r);
                    continue;
                }

                rope.From = held;
            }
            else if (world.OpeningOf(b, rope.Socket, out var opening))
            {
                rope.From = rope.Kind == RopeKind.Drip ? opening.Low : opening.At + opening.Out * 0.003f;
                rope.Way = opening.Out;
            }

            // The giver gone from the scene: the rope's far end stays where the tip was seen last.
            var g = rope.Kind == RopeKind.Pull ? BodyIndex(rope.Giver) : -1;
            if (g >= 0 && world.TipOf(g, out var giverTip, out _) && float.IsFinite(giverTip.X + giverTip.Y + giverTip.Z))
                rope.To = giverTip;
        }
    }

    /// <summary> A drip's owner gone this long (s): it lets go. </summary>
    public const float OwnerGoneFor = 0.5f;

    private void LetDripFall(int r)
    {
        ref var rope = ref ropes[r];
        ref var end = ref points[r * RopePoints + rope.Count - 1];
        var k = StartDrop(rope.Owner, rope.Look, rope.Stays, end.At, (end.At - end.Prev) / lastStep, MathF.Max(rope.Bead * 1.3f * (rope.Fine ? FineString : 1f), 0.0012f), 0f, true);
        if (k >= 0)
            (blobs[k].Clear, blobs[k].Of) = (true, rope.Of);
        EndRope(r);
    }

    /// <summary> Once a frame: points pinned on skin go with it; a rope on a body that is not here waits, not drawn. </summary>
    private void FollowSkin()
    {
        for (var r = 0; r < ropes.Length; r++)
        {
            if (!ropes[r].On)
                continue;

            ropes[r].Away = false;
            for (var i = 0; i < ropes[r].Count; i++)
            {
                ref var p = ref points[r * RopePoints + i];
                if (p.State != PointState.Pinned)
                    continue;

                var b = BodyIndex(p.Anchor.Body);
                if (Ready(b, ref p.Anchor, p.At, true, out var gone) && Place(b, p.Anchor, out var at, out var n))
                {
                    (p.At, p.Prev, p.Normal) = (at, at, n);
                }
                else if (gone)
                {
                    // Not found on a new read of the skin: it hangs free from there.
                    p.State = PointState.Free;
                    p.Prev = p.At;
                    if (p.Eyes != 0)
                        LetEyes(p.Anchor.Body, p.Eyes);
                    p.Eyes = 0;
                }
                else
                {
                    ropes[r].Away = true;
                }
            }

            if (!ropes[r].Away && ropes[r].Kind is RopeKind.Shot or RopeKind.Stream)
                BreakStretched(r);
        }
    }

    /// <summary> How far past its own length a rope between two points that are down may be drawn before it breaks: a share of it, in metres at least and at most. </summary>
    public const float BreakShare = 1.5f, BreakLeast = 0.04f, BreakMost = 0.15f;

    /// <summary> A rope stuck to two bodies, or to two parts of one, that moved apart: it breaks in the middle of the widest gap, once a frame at most. </summary>
    private void BreakStretched(int r)
    {
        var first = r * RopePoints;
        var (last, cut, worst) = (-1, -1, 0f);
        for (var i = 0; i < ropes[r].Count; i++)
        {
            var state = points[first + i].State;
            if (state == PointState.Waiting)
                return;
            if (state is not (PointState.Pinned or PointState.Floor))
                continue;

            if (last >= 0)
            {
                var length = (i - last) * ropes[r].Spacing;
                var past = Vector3.Distance(points[first + last].At, points[first + i].At) - length - Math.Clamp(length * BreakShare, BreakLeast, BreakMost);
                if (past > worst)
                    (worst, cut) = (past, (last + i + 1) / 2);
            }

            last = i;
        }

        if (cut > 0)
            Break(r, cut);
    }

    /// <summary> Breaks a rope in two before point "cut": each half goes on by itself, thin where it tore. A half of one point is gone.
    /// Gives the rope that begins at that point now, -1 for none. </summary>
    private int Break(int r, int cut)
    {
        Counts.Broke++;
        var first = r * RopePoints;
        var count = ropes[r].Count;
        var other = count - cut >= 2 && cut >= 2 ? HalfRope(r) : -1;
        if (other >= 0)
        {
            Array.Copy(points, first + cut, points, other * RopePoints, count - cut);
            ropes[other].Count = count - cut;
            points[other * RopePoints].Radius *= TornThin;
        }

        if (!ropes[r].On)
            return other; // it was the oldest, and made room for its own half

        // Without a rope for the other half, the longer one stays.
        var keepEnd = other < 0 && count - cut > cut;
        for (var i = 0; i < count; i++)
        {
            ref var p = ref points[first + i];
            if (keepEnd == i >= cut)
                continue;
            if (other < 0 && p.Eyes != 0)
                LetEyes(p.Anchor.Body, p.Eyes);
            p.Eyes = 0;
        }

        if (keepEnd)
            Array.Copy(points, first + cut, points, first, count - cut);
        ropes[r].Count = keepEnd ? count - cut : cut;
        for (var i = ropes[r].Count; i < RopePoints; i++)
            points[first + i] = default;
        if (ropes[r].Count < 2)
        {
            EndRope(r);
            return other;
        }

        points[first + (keepEnd ? 0 : cut - 1)].Radius *= TornThin;
        return keepEnd ? r : other;
    }

    /// <summary> A point of a flying rope is gone (it met a face it may not go on): the rope goes on without it, in two where it was in the middle. </summary>
    private void LosePoint(int r, int i)
    {
        if (i > 0 && i < ropes[r].Count - 1)
        {
            // Now it is the first of what broke off, which has still to land this step.
            var broke = Break(r, i);
            if (broke < 0)
                return;

            LosePoint(broke, 0);
            if (broke != r && ropes[broke].On)
                Land(broke);
            return;
        }

        var first = r * RopePoints;
        ref var rope = ref ropes[r];
        if (i == 0)
            Array.Copy(points, first + 1, points, first, rope.Count - 1);
        points[first + --rope.Count] = default;
        if (rope.Count < 2)
            EndRope(r);
    }

    /// <summary> How thin a torn end is, as a share of what it was. </summary>
    private const float TornThin = 0.45f;

    /// <summary> A rope for the half that breaks off, the same in all but its points: with the second tube of a long rope, else with one of its own. -1 for none. </summary>
    private int HalfRope(int r)
    {
        var made = -1;
        if (ropes[r].Tube1 >= 0)
        {
            made = Array.FindIndex(ropes, rope => !rope.On);
            if (made < 0)
                return -1;

            ropes[made] = ropes[r];
            (ropes[made].Stand0, ropes[made].Tube0) = (ropes[r].Stand1, ropes[r].Tube1);
            ropes[r].Stand1 = ropes[r].Tube1 = ropes[made].Stand1 = ropes[made].Tube1 = -1;
            Array.Clear(points, made * RopePoints, RopePoints);
        }
        else
        {
            var whole = ropes[r];
            made = NewRope(whole.Look, 1, whole.Kind);
            if (made < 0)
                return -1;

            (whole.Stand0, whole.Tube0) = (ropes[made].Stand0, ropes[made].Tube0);
            ropes[made] = whole;
        }

        ropes[made].Random = new CumRandom(ropes[r].Random.Next());
        return made;
    }

    private void FlyRopes(float h)
    {
        var fall = new Vector3(0f, -Gravity * h * h, 0f);
        for (var r = 0; r < ropes.Length; r++)
        {
            ref var rope = ref ropes[r];

            // Also not one that broke off another in this step, which had moved by then.
            if (!rope.On || rope.Flew == Now)
                continue;

            rope.Flew = Now;
            var first = r * RopePoints;
            var damp = (Now - rope.Born > 6.0 ? 0.95f : 0.995f) * (h / lastStep);
            for (var i = 0; i < rope.Count; i++)
            {
                ref var p = ref points[first + i];
                switch (p.State)
                {
                    case PointState.Waiting:
                        if (Now >= p.OutAt)
                        {
                            p.State = PointState.Free;
                            p.At = rope.From;
                            p.Prev = rope.From - p.Speed * h;
                            p.Clear = false;
                        }
                        else
                        {
                            p.At = p.Prev = rope.From;
                        }

                        break;
                    case PointState.Held:
                        p.At = p.Prev = rope.Kind == RopeKind.Pull && i == rope.Count - 1 ? rope.To : rope.From;
                        break;
                    case PointState.Free:
                        var moved = (p.At - p.Prev) * damp;
                        p.Prev = p.At;
                        p.At += moved + fall;
                        break;
                }
            }

            Tie(r);
            if (rope.Kind is RopeKind.Shot or RopeKind.Stream)
                Land(r);
            else
                KeepOut(r);
        }
    }

    /// <summary> A free point of a drip or pull-out rope is looked at again once it moved this far (m) since it was last: a slow creep adds up to it. </summary>
    public const float KeepOutEvery = 0.0005f;

    /// <summary> Keeps the loose points of a drip or pull-out rope on top of the skin, not through it.
    /// Checked only after a point has moved far enough, because posing the skin is slow. </summary>
    private void KeepOut(int r)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        for (var i = 0; i < rope.Count; i++)
        {
            ref var p = ref points[first + i];
            if (p.State != PointState.Free)
            {
                p.Looked = false;
                continue;
            }

            if (!p.Looked)
                (p.Checked, p.Looked) = (p.Prev, true);
            if (Vector3.DistanceSquared(p.At, p.Checked) < KeepOutEvery * KeepOutEvery)
                continue;

            var from = p.Checked;
            p.Checked = p.At;
            Counts.KeptOut++;
            if (!HitSkin(rope.Shooter, rope.Of, p.Clear, from, p.At, 0.004f + p.Radius, out var b, out var point, out _) || !world.PointAt(b, point, out var at, out var n))
                continue;

            var under = p.Radius + 0.0008f - Vector3.Dot(p.At - at, n);
            if (under <= 0f)
                continue;

            // Out onto the skin, and no more speed into it; a little slowed along it.
            p.At += n * under;
            p.Checked = p.At;
            var moved = p.At - p.Prev;
            moved -= n * MathF.Min(0f, Vector3.Dot(moved, n));
            p.Prev = p.At - moved * 0.8f;
        }
    }

    /// <summary> Pulls each point back to its distance from its neighbours and stops the rope folding onto itself.
    /// Points that are down or held do not move. </summary>
    private void Tie(int r)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        var least = Unfold * rope.Spacing;
        for (var pass = 0; pass < RopePasses; pass++)
        {
            // The last passes keep only the spacing, so it is what holds best.
            for (var i = 0; i + 2 < rope.Count && rope.Kind != RopeKind.Pull && pass < RopePasses - 2; i++)
            {
                ref var a = ref points[first + i];
                ref var c = ref points[first + i + 2];
                if (a.State == PointState.Waiting || c.State == PointState.Waiting)
                    continue;

                var wa = a.State == PointState.Free ? 1f : 0f;
                var wc = c.State == PointState.Free ? 1f : 0f;
                var d = c.At - a.At;
                var length = d.Length();
                if (wa + wc == 0f || length >= least || length < 1e-7f)
                    continue;

                var fix = d * ((length - least) / (length * (wa + wc)));
                a.At += fix * wa;
                c.At -= fix * wc;
            }

            for (var i = 0; i + 1 < rope.Count; i++)
            {
                ref var a = ref points[first + i];
                ref var b = ref points[first + i + 1];
                if (a.State == PointState.Waiting || b.State == PointState.Waiting)
                    continue;

                var wa = a.State == PointState.Free ? 1f : 0f;
                var wb = b.State == PointState.Free ? 1f : 0f;
                if (wa + wb == 0f)
                    continue;

                var d = b.At - a.At;
                var length = d.Length();
                if (length < 1e-7f)
                    continue;

                var fix = d * ((length - rope.Spacing) / (length * (wa + wb)));
                a.At += fix * wa;
                b.At -= fix * wb;
            }
        }
    }

    /// <summary> Free points of a shot or stream that touch skin are pinned there; those that reach the floor lie on it. </summary>
    private void Land(int r)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        for (var i = 0; i < rope.Count; i++)
        {
            ref var p = ref points[first + i];
            if (p.State != PointState.Free)
                continue;

            // A stream's point only once it was that far a step ago too: one just out of the opening and pulled on by the rope would land on the skin it
            // came out through (a lip, the face above it).
            if (!p.Clear && Vector3.DistanceSquared(p.At, rope.Launch) > SelfClear * SelfClear
                && (rope.Kind != RopeKind.Stream || Vector3.DistanceSquared(p.Prev, rope.Launch) > SelfClear * SelfClear))
                p.Clear = true;

            // Still (hanging): no need to look for skin, unless it hangs between points already down and sank into the skin there (a rope drawn
            // tight across a curve): then it is laid on the skin it sank into.
            if (Vector3.DistanceSquared(p.At, p.Prev) < 0.0005f * 0.0005f)
            {
                if (Sunk(r, i, out var under, out var into))
                    PinPoint(r, i, under, into, p.At);
                continue;
            }

            if (HitSkin(rope.Shooter, rope.Of, p.Clear, p.Prev, p.At, 0.006f + p.Radius, out var b, out var point, out var hit))
            {
                if (KeptBare(rope.Shooter, rope.Of, b, point))
                {
                    // The points after it are at other places now: looked at anew. With one left there is no rope.
                    LosePoint(r, i);
                    if (!rope.On)
                        return;
                    i = -1;
                    continue;
                }

                PinPoint(r, i, b, point, hit);
                continue;
            }

            var floor = world.FloorUnder(p.At);
            if (float.IsFinite(floor) && p.At.Y <= floor + p.Radius && p.Prev.Y >= floor - 0.05f)
                FloorPoint(r, i, floor);
        }
    }

    /// <summary> A free point with points down on both sides of it, lying under the skin of the body the one before is on: that body and its skin point there. </summary>
    private bool Sunk(int r, int i, out int b, out int point)
    {
        (b, point) = (-1, -1);
        var first = r * RopePoints;
        var (before, _) = Down(r, i, -1);
        var (after, _) = Down(r, i, 1);
        if (before < 0 || after < 0 || points[first + before].State != PointState.Pinned)
            return false;

        ref var p = ref points[first + i];
        b = BodyIndex(points[first + before].Anchor.Body);
        if (b < 0 || !Posed(b))
            return false;

        point = world.Nearest(b, p.At, 0.03f, points[first + before].Normal);
        return point >= 0 && !world.Excluded(b, point, ropes[r].Shooter) && world.PointAt(b, point, out var at, out var n)
            && Vector3.Dot(p.At - at, n) < 0.6f * p.Radius;
    }

    /// <summary> A rope's point onto skin, as high off it as a lying rope's middle, at its spacing from a neighbour already down. </summary>
    private void PinPoint(int r, int i, int b, int point, Vector3 hit)
    {
        ref var p = ref points[r * RopePoints + i];
        if (!world.PointAt(b, point, out var at, out var n))
            return;

        var lift = 0.6f * p.Radius + 0.0005f;
        var want = hit - n * Vector3.Dot(hit - at, n) + n * lift;
        want = KeepSpacing(r, i, want, n, Vector3.Dot(at, n) + lift);

        // Moved off its point by that: onto the point nearest where it ends up. Too far from any skin there (it hit the skin somewhere the rope cannot
        // lie), it flies on and lands later.
        if (Vector3.DistanceSquared(want, at) > 0.012f * 0.012f)
        {
            var nearer = world.Nearest(b, want, 0.03f, n);
            if (nearer >= 0 && nearer != point && !world.Excluded(b, nearer, ropes[r].Shooter) && world.PointAt(b, nearer, out var at2, out var n2))
            {
                (point, at, n) = (nearer, at2, n2);
                want = KeepSpacing(r, i, want, n, Vector3.Dot(at, n) + lift);
            }
        }

        if (OnTop(b, ropes[r].Shooter, ref want, ref point, ref at, ref n, lift))
            want = KeepSpacing(r, i, want, n, Vector3.Dot(at, n) + lift);
        var reached = InReach(r, i, ref want);

        // Drawn toward its neighbours (a rope across a curve, or a crease), it may cut into the skin there: lifted by as much as it would sink.
        want = OutOfSkin(b, want, n, Vector3.Zero, point, ropes[r].Shooter);
        var flat = want - at - n * Vector3.Dot(want - at, n);
        if (!reached || flat.LengthSquared() > 0.02f * 0.02f || Vector3.Dot(want - at, n) > 0.01f || !Pin(b, point, want, ref p.Anchor))
        {
            // Not down here: held where it would lie, outside the skin, to fall on from there.
            (p.At, p.Prev) = (want, want);
            return;
        }

        p.State = PointState.Pinned;
        (p.At, p.Prev, p.Normal) = (want, want, n);
        p.Eyes = NearEyes(b, want);
    }

    private void FloorPoint(int r, int i, float floor)
    {
        ref var p = ref points[r * RopePoints + i];
        var height = floor + 0.6f * p.Radius + 0.0003f;
        var want = new Vector3(p.At.X, height, p.At.Z);
        want = KeepSpacing(r, i, want, Vector3.UnitY, height);
        p.State = PointState.Floor;
        (p.At, p.Prev, p.Normal) = (want, want, Vector3.UnitY);
    }

    /// <summary> Where a point lands so the rope keeps its spacing to neighbours that are already down.
    /// It never goes further than the rope between them can reach. </summary>
    private Vector3 KeepSpacing(int r, int i, Vector3 want, Vector3 n, float height)
    {
        want += n * (height - Vector3.Dot(want, n));
        var (before, gapsBefore) = Down(r, i, -1);
        var (after, gapsAfter) = Down(r, i, 1);
        if (before < 0 && after < 0)
            return want;

        var first = r * RopePoints;
        var spacing = ropes[r].Spacing;
        var (c0, r0, c1, r1) = (Vector3.Zero, -1f, Vector3.Zero, -1f);
        // Where points in the air are left between, a little less than a whole stretch: room for them to lie over a curve, not cut through it.
        if (before >= 0)
            (c0, r0) = Circle(points[first + before].At, gapsBefore * spacing * Slack(gapsBefore), n, height);
        if (after >= 0)
            (c1, r1) = Circle(points[first + after].At, gapsAfter * spacing * Slack(gapsAfter), n, height);

        // One gap away: exactly on that circle. Further away on both sides: inside both circles.
        // Down on one side only: about a whole stretch away, so the points between do not fold into a loop.
        var exact0 = before >= 0 && gapsBefore == 1;
        var exact1 = after >= 0 && gapsAfter == 1;
        if (exact0 && exact1)
            return Meet(c0, r0, c1, r1, n, want, out var both) ? both : Between(points[first + before].At, points[first + after].At, spacing, want);
        var fromAfter = !exact0 && (exact1 || before < 0);
        var near = fromAfter ? after : before;
        if (fromAfter)
            (c0, r0, c1, r1) = (c1, r1, c0, r0);

        if (exact0 || exact1 || before < 0 || after < 0)
        {
            // It lies on from its neighbour the way the rope already lies, back the way it came and down the skin: each point of a shot flies a
            // little slower than the one before, so a rope lands from its front back toward the shooter, never past the front.
            var toward = want - c0;
            toward -= n * Vector3.Dot(toward, n);
            want = c0 + LayWay(r, i, near, n, toward, r0) * r0;
            if (r1 >= 0f && Vector3.Distance(want, c1) > r1 && Meet(c0, r0, c1, r1, n, want, out var edge))
                want = edge;
            return want;
        }

        if (r0 >= 0f && Vector3.Distance(want, c0) > r0)
            want = OnCircle(c0, r0, want);
        if (r1 >= 0f && Vector3.Distance(want, c1) > r1)
            want = OnCircle(c1, r1, want);
        return want;
    }

    /// <summary> The direction a rope keeps lying in: along itself, downhill, and a little toward where the next point hit.
    /// It turns by at most LayTurn, so it bends but never folds back. </summary>
    private Vector3 LayWay(int r, int i, int j, Vector3 n, Vector3 toward, float reach)
    {
        var first = r * RopePoints;
        var k = 2 * j - i;
        var along = Vector3.Zero;
        if (k >= 0 && k < ropes[r].Count && points[first + k].State is PointState.Pinned or PointState.Floor or PointState.Held)
            along = points[first + j].At - points[first + k].At;
        along -= n * Vector3.Dot(along, n);
        along = Whole(along, Vector3.Zero);

        // Back the way the shot flew, for the points after the front; the other way for those before it.
        var back = (i > j ? -ropes[r].Way : ropes[r].Way) - n * Vector3.Dot(i > j ? -ropes[r].Way : ropes[r].Way, n);
        var glancing = MathF.Min(back.Length(), 1f);

        var down = n * n.Y - Vector3.UnitY;
        var steep = 1f - MathF.Abs(n.Y);
        var far = reach > 1e-5f ? MathF.Min(toward.Length() / reach, 1f) : 0f;
        var way = along * 0.5f + Whole(back, Vector3.Zero) * (0.6f * glancing) + Whole(down, Vector3.Zero) * (0.6f * steep) + Whole(toward, Vector3.Zero) * (0.8f * far);
        way = Whole(way, Whole(toward, Whole(down, Across(n))));
        if (along == Vector3.Zero || Vector3.Dot(way, along) >= LayTurnCos)
            return way;

        var side = way - along * Vector3.Dot(way, along);
        side = Whole(side, Whole(Vector3.Cross(n, along), Across(n)));
        return along * LayTurnCos + side * LayTurnSin;
    }

    /// <summary> A rope lying down turns at most this much from one point to the next. </summary>
    private const float LayTurn = 50f * MathF.PI / 180f;

    private static readonly float LayTurnCos = MathF.Cos(LayTurn), LayTurnSin = MathF.Sin(LayTurn);

    /// <summary> How much of the whole stretch of rope between two points already down a point may be laid at, with this many gaps between. </summary>
    private static float Slack(int gaps) => gaps >= 3 ? 0.88f : gaps == 2 ? 0.95f : 1f;

    /// <summary> Pulls a point back to within reach of its neighbours that are already down.
    /// False when it cannot reach both; then it must not be pinned. </summary>
    private bool InReach(int r, int i, ref Vector3 want)
    {
        var first = r * RopePoints;
        var (before, gapsBefore) = Down(r, i, -1);
        var (after, gapsAfter) = Down(r, i, 1);
        var spacing = ropes[r].Spacing;
        for (var pass = 0; pass < 4; pass++)
        {
            if (before >= 0)
                want = Within(points[first + before].At, gapsBefore * spacing, want);
            if (after >= 0)
                want = Within(points[first + after].At, gapsAfter * spacing, want);
        }

        return (before < 0 || Vector3.Distance(want, points[first + before].At) <= gapsBefore * spacing * 1.02f)
            && (after < 0 || Vector3.Distance(want, points[first + after].At) <= gapsAfter * spacing * 1.02f);
    }

    private static Vector3 Within(Vector3 centre, float reach, Vector3 want)
    {
        var d = want - centre;
        var length = d.Length();
        return length > reach && length > 1e-7f ? centre + d * (reach / length) : want;
    }

    /// <summary> The nearest point already down on one side of a point, and how many gaps away; -1 where there is none (or one not out yet comes first). </summary>
    private (int Point, int Gaps) Down(int r, int i, int side)
    {
        var first = r * RopePoints;
        for (var m = 1; ; m++)
        {
            var j = i + side * m;
            if (j < 0 || j >= ropes[r].Count || points[first + j].State == PointState.Waiting)
                return (-1, 0);
            if (points[first + j].State is PointState.Pinned or PointState.Floor or PointState.Held)
                return (j, m);
        }
    }

    /// <summary> Where a ball round <paramref name="centre"/> meets a plane: a circle's middle and radius (0 where it does not reach). </summary>
    private static (Vector3 Middle, float Radius) Circle(Vector3 centre, float reach, Vector3 n, float height)
    {
        var off = Vector3.Dot(centre, n) - height;
        var middle = centre - n * off;
        var left = reach * reach - off * off;
        return (middle, left > 0f ? MathF.Sqrt(left) : 0f);
    }

    private static Vector3 OnCircle(Vector3 middle, float radius, Vector3 near)
    {
        var d = near - middle;
        var length = d.Length();
        return length > 1e-7f ? middle + d * (radius / length) : middle;
    }

    /// <summary> At the spacing from both neighbours, off the plane where on it there is no such place: the nearest such place to <paramref name="near"/>. </summary>
    private static Vector3 Between(Vector3 a, Vector3 b, float spacing, Vector3 near)
    {
        var d = b - a;
        var length = d.Length();
        var middle = a + d * 0.5f;
        if (length < 1e-7f || length >= 2f * spacing)
            return middle;

        var along = d / length;
        var off = near - middle;
        off -= along * Vector3.Dot(off, along);
        return middle + Whole(off, Across(along)) * MathF.Sqrt(spacing * spacing - length * length * 0.25f);
    }

    /// <summary> Where two circles on a plane meet, the meeting nearer <paramref name="near"/>; false where they do not. </summary>
    private static bool Meet(Vector3 c0, float r0, Vector3 c1, float r1, Vector3 n, Vector3 near, out Vector3 at)
    {
        at = near;
        var d = c1 - c0;
        var length = d.Length();
        if (length < 1e-7f || length > r0 + r1 || length < MathF.Abs(r0 - r1))
            return false;

        var a = (r0 * r0 - r1 * r1 + length * length) / (2f * length);
        var h = MathF.Sqrt(MathF.Max(0f, r0 * r0 - a * a));
        var middle = c0 + d * (a / length);
        var across = Vector3.Cross(n, d / length);
        var (one, two) = (middle + across * h, middle - across * h);
        at = Vector3.DistanceSquared(one, near) <= Vector3.DistanceSquared(two, near) ? one : two;
        return true;
    }

    // ---- once a frame -------------------------------------------------------------------------------------------------------------------------------------

    private void SettleRopes(float dt)
    {
        for (var r = 0; r < ropes.Length; r++)
        {
            ref var rope = ref ropes[r];
            if (!rope.On)
                continue;

            if (Now >= rope.Ends)
            {
                EndRope(r);
                continue;
            }

            switch (rope.Kind)
            {
                case RopeKind.Shot:
                case RopeKind.Stream:
                    SettleShot(r);
                    break;
                case RopeKind.Drip:
                    SettleDrip(r, dt);
                    break;
                case RopeKind.Pull:
                    SettlePull(r, dt);
                    break;
                case RopeKind.Drool:
                    // Its skin was read anew without this face (a mask, say): nothing holds it any more, and it would fall through the floor for ever.
                    if (!RopeOn(r, rope.Owner))
                        EndRope(r);
                    break;
            }
        }
    }

    private void SettleShot(int r)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;

        // A point on the floor pulled by one beside it that is not: lifted off to hang, and so on along the rope, so it never lies stretched from where
        // it landed to what it is caught on.
        for (var round = 0; round < rope.Count; round++)
        {
            var any = false;
            for (var i = 0; i < rope.Count; i++)
            {
                ref var p = ref points[first + i];
                if (p.State != PointState.Floor)
                    continue;

                if (Pulled(r, i, i - 1) || Pulled(r, i, i + 1))
                {
                    p.State = PointState.Free;
                    p.Prev = p.At;
                    any = true;
                }
            }

            if (!any)
                break;
        }

        var age = Now - rope.Born;
        var down = false;
        for (var i = 0; i < rope.Count && !down; i++)
            down = points[first + i].State is PointState.Pinned or PointState.Floor;
        if (!down && age > LongestFlight)
        {
            EndRope(r);
            return;
        }

        if (rope.Kind != RopeKind.Shot || age < HangAfter || !down)
            return;

        // The free end hanging off an edge: a long one drops its last point off now and then.
        var tail = 0;
        for (var i = rope.Count - 1; i >= 0 && points[first + i].State == PointState.Free; i--)
            tail++;

        if (tail * rope.Spacing <= LongestHang || tail == rope.Count)
        {
            rope.DropAt = 0;
            return;
        }

        if (rope.DropAt == 0)
        {
            rope.DropAt = Now + rope.Random.Range(2f, 5f);
            return;
        }

        if (Now < rope.DropAt)
            return;

        ref var end = ref points[first + rope.Count - 1];
        var k = StartDrop(rope.Shooter, rope.Look, rope.Stays, end.At, (end.At - end.Prev) / lastStep, MathF.Max(end.Radius * 1.2f, 0.0012f), 0f, true);
        if (k >= 0)
            (blobs[k].Clear, blobs[k].Of) = (true, rope.Of);
        rope.Count--;
        rope.DropAt = 0;
        if (rope.Count < 2)
            EndRope(r);
    }

    private bool Pulled(int r, int i, int j)
    {
        if (j < 0 || j >= ropes[r].Count)
            return false;

        ref var q = ref points[r * RopePoints + j];
        return q.State is PointState.Free or PointState.Pinned
            && Vector3.DistanceSquared(q.At, points[r * RopePoints + i].At) > Square(ropes[r].Spacing * 1.05f);
    }

    /// <summary> A drip draws out, its bead growing, until it snaps: the bead falls as a drop (into a pool on the floor) and the rest springs back up. </summary>
    private void SettleDrip(int r, float dt)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        rope.Spacing += rope.Grow * dt;
        rope.Bead += 0.0005f * dt;
        var fine = rope.Fine ? FineString : 1f;

        // A sticky string, thickest where it leaves and at the bead, thinning as it draws out.
        var draw = Math.Clamp(rope.Spacing * (rope.Count - 1) / MathF.Max(rope.SnapAt, 1e-3f), 0f, 1f);
        for (var i = 0; i < rope.Count; i++)
        {
            var t = i / (float)(rope.Count - 1);
            var neck = 1f - 0.35f * draw * MathF.Sin(MathF.PI * t);
            points[first + i].Radius = (0.0016f * rope.Thick * neck * (1.4f - 0.4f * t) + (i == rope.Count - 1 ? rope.Bead : 0f)) * fine;
        }

        if (rope.Spacing * (rope.Count - 1) < rope.SnapAt)
            return;

        ref var end = ref points[first + rope.Count - 1];
        var k = StartDrop(rope.Owner, rope.Look, rope.Stays, end.At, (end.At - end.Prev) / lastStep, rope.Bead * 1.3f * fine, 0f, true);
        if (k >= 0)
            (blobs[k].Launch, blobs[k].ClearAfter, blobs[k].Of) = (rope.From, OpeningClear, rope.Of);
        rope.Snaps++;
        Counts.Dripped++;
        if (rope.Snaps >= rope.SnapsMost || Now >= rope.Ends - ShrinkFor)
        {
            EndRope(r);
            return;
        }

        var cycle = rope.Socket < 0 ? 4f : 2.5f;
        NextDrip(ref rope, cycle, cycle * 1.6f);
    }

    /// <summary> A pull-out rope sags and thins as the two ends part, then snaps.
    /// Stretched too far it tears off the tip, and the rest hangs from the opening for a moment. </summary>
    private void SettlePull(int r, float dt)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        var after = (float)(Now - rope.Born);
        var start = PullRadius * rope.Thick * (rope.Fine ? FineString : 1f);
        if (rope.Torn)
        {
            HangTorn(r, after, dt);
            return;
        }

        var length = Vector3.Distance(rope.From, rope.To);

        // The tip gone far in one step (it was moved, not pulled): torn at once, never stretched after it.
        var jumped = length > 2f * PullStretch;
        var over = Math.Clamp((length - rope.SnapAt) / MathF.Max(PullStretch - rope.SnapAt, 1e-3f), 0f, 1f);
        if (!jumped)
            rope.Spacing = MathF.Max(rope.Spacing, length * (1.08f + 0.08f * over) / (rope.Count - 1));
        // Never thinner than about half in the middle, so it reads as a sticky string, not a wire; a little thinner stretched past where it would snap.
        var thin = Math.Clamp(MathF.Sqrt(0.02f / (length + 0.02f)), 0.55f - 0.2f * over, 1f);
        for (var i = 0; i < rope.Count; i++)
        {
            var e = MathF.Abs(i / (float)(rope.Count - 1) - 0.5f) * 2f;
            points[first + i].Radius = start * (thin + (1f - thin) * e * e);
        }

        var snaps = !float.IsFinite(length) || after >= PullLongest || length >= PullStretch || (length >= rope.SnapAt && after >= rope.Hold);
        if (!snaps)
            return;

        var torn = float.IsFinite(length) && (after < rope.Hold || jumped);
        Counts.Snaps++;
        Counts.LastSnap = length;
        Counts.LastSnapAfter = after;
        if (Note != null)
            Note($"cum: pull-out rope snapped at {length * 100f:F1} cm after {after:F1} s{(torn ? ", torn off the tip; the rest hangs a moment" : string.Empty)}");

        // The giver's half hangs from the tip and drips; the opening's falls back onto the rim, now or once it has hung a moment.
        var (look, stays, random, giver, of, tip, away) = (rope.Look, rope.Stays, rope.Random, rope.Giver, rope.Of, rope.To, Whole(rope.To - rope.From, -Vector3.UnitY));
        if (!torn)
        {
            var (owner, socket, thick, born) = (rope.Owner, rope.Socket, rope.Thick, rope.Born);
            EndRope(r);
            if (BodyIndex(giver) >= 0)
                StartTipDrip(giver, look, stays, tip, away, ref random, of);
            FallBack(owner, socket, look, stays, thick, born, ref random, of);
            return;
        }

        if (BodyIndex(giver) >= 0)
            StartTipDrip(giver, look, stays, tip, away, ref random, of);

        // A new drip may have taken this rope's tube.
        if (!rope.On)
            return;

        rope.Random = random;
        Tear(r);
    }

    /// <summary> The rope tore off the tip: shorten what is left to at most PullStretch and stop it moving,
    /// so it does not fly back. </summary>
    private void Tear(int r)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        rope.Torn = true;
        rope.Spacing = MathF.Min(rope.Spacing, PullStretch / (rope.Count - 1));
        points[first + rope.Count - 1].State = PointState.Free;
        for (var i = 1; i < rope.Count; i++)
        {
            ref var p = ref points[first + i];
            if (p.State != PointState.Free)
                continue;

            var d = p.At - rope.From;
            var length = d.Length();
            var most = i * rope.Spacing;
            if (!float.IsFinite(length))
                p.At = rope.From;
            else if (length > most)
                p.At = rope.From + d * (most / length);
            p.Prev = p.At;
        }
    }

    /// <summary> Torn off the tip: what is left draws back and hangs from the opening, thinning to its end, then falls back onto the rim. </summary>
    private void HangTorn(int r, float after, float dt)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        rope.Spacing = MathF.Max(PullDroop, rope.Spacing - PullRecoil * dt);
        for (var i = 0; i < rope.Count; i++)
            points[first + i].Radius = PullRadius * rope.Thick * (rope.Fine ? FineString : 1f) * (1f - 0.45f * i / (rope.Count - 1));

        if (after < rope.Hold + PullHangs)
            return;

        var (body, socket, look, stays, thick, born, random, of) = (rope.Owner, rope.Socket, rope.Look, rope.Stays, rope.Thick, rope.Born, rope.Random, rope.Of);
        EndRope(r);
        FallBack(body, socket, look, stays, thick, born, ref random, of);
    }

    /// <summary> The opening's half of a pull-out rope (ended) falls back onto the rim: two splats there. </summary>
    private void FallBack(ulong body, int socket, byte look, float stays, float thick, double born, ref CumRandom random, in Givers of)
    {
        Counts.LastPullFor = (float)(Now - born);
        var b = BodyIndex(body);
        if (b < 0 || !world.OpeningOf(b, socket, out var opening))
            return;

        var side = Across(opening.Out);
        for (var k = 0; k < 2; k++)
            SplatOn(b, body, look, stays, opening.At + side * random.Range(-0.012f, 0.012f) - Vector3.UnitY * random.Range(0f, 0.01f), opening.Out,
                (socket == Mouth ? LipSplat : PullRadius * 1.4f) * thick, socket, opening, of);
    }

    // ---- drawing ------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> A rope onto its tube(s): the points out so far smoothed through (Catmull-Rom) onto 8 rings a tube, two tubes meeting at a shared ring. </summary>
    private void DrawRope(int r)
    {
        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        var m = 0;
        while (m < rope.Count && points[first + m].State != PointState.Waiting)
            m++;
        if (m < 2)
            return;

        // Drool that has not run yet is only its bead.
        if (rope.Kind == RopeKind.Drool && Vector3.DistanceSquared(points[first].At, points[first + m - 1].At) < 1e-6f)
            return;

        var tubes = rope.Tube1 >= 0 ? 2 : 1;
        var shrink = Math.Clamp((float)((rope.Ends - Now) / ShrinkFor), 0f, 1f);
        var spans = (CumStandInPose.RingsPerTube - 1) * tubes;
        for (var t = 0; t < tubes; t++)
        {
            var pose = poses[rope.Look * CumSlots.StandIns + (t == 0 ? rope.Stand0 : rope.Stand1)];
            var tube = t == 0 ? rope.Tube0 : rope.Tube1;
            for (var k = 0; k < CumStandInPose.RingsPerTube; k++)
            {
                var u = (t * (CumStandInPose.RingsPerTube - 1) + k) / (float)spans * (m - 1);
                var i = Math.Min((int)u, m - 2);
                var f = u - i;
                var p0 = PointOf(first, m, i - 1);
                var p1 = points[first + i].At;
                var p2 = points[first + i + 1].At;
                var p3 = PointOf(first, m, i + 2);
                var at = CatmullRom(p0, p1, p2, p3, f);
                var slope = CatmullRomSlope(p0, p1, p2, p3, f);
                if (slope.LengthSquared() < 1e-12f)
                    slope = p2 - p1;

                ref var a = ref points[first + i];
                ref var b = ref points[first + i + 1];
                var radius = a.Radius + (b.Radius - a.Radius) * f;
                var flat = (a.State is PointState.Pinned or PointState.Floor ? 0.55f : 1f) * (1f - f) + (b.State is PointState.Pinned or PointState.Floor ? 0.55f : 1f) * f;
                var up = Vector3.Lerp(a.Normal, b.Normal, f);

                ref var piece = ref pose.Bones[CumStandInPose.Rings + tube * CumStandInPose.RingsPerTube + k];
                var wide = radius / CumModelWriter.RingRadius * shrink;
                piece.At = at;
                piece.Turn = Along(slope, up);
                // Lying on skin it spreads a little: wider as it is flatter.
                piece.Size = new Vector3(wide * (1.5f - 0.5f * flat), wide * flat, 1f);
                if (wide <= 0f)
                    piece.Size = Vector3.Zero;
            }
        }
    }

    /// <summary> A rope's point by number, past either end carried on straight. </summary>
    private Vector3 PointOf(int first, int m, int i)
    {
        if (i < 0)
            return 2f * points[first].At - points[first + 1].At;
        if (i >= m)
            return 2f * points[first + m - 1].At - points[first + m - 2].At;
        return points[first + i].At;
    }

    internal static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        var t2 = t * t;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * (t2 * t));
    }

    internal static Vector3 CatmullRomSlope(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        => 0.5f * (p2 - p0 + 2f * (2f * p0 - 5f * p1 + 4f * p2 - p3) * t + 3f * (3f * p1 - p0 - 3f * p2 + p3) * (t * t));
}
