using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary>
/// Openings filled by a climax inside: a little leaks out while the penis stays in; pulled out, a rope strings from the opening to the tip and snaps, a gush
/// runs out, and it drips for a while after until it is empty. Push out lets it all out at once as a stream that pools on the floor. A mouth leaks at a
/// corner and down the chin, spills over the lower lip when pulled out of, drips off the chin a little and is swallowed; pushed out, it is spat.
/// </summary>
internal sealed partial class CumSim
{
    public const int MostHoles = 8;

    /// <summary> The openings by number: 0 vagina, 1 anus, 2 mouth. </summary>
    public const int Mouth = 2, Openings = 3;

    /// <summary> How full a pulse makes an opening (times its strength and the giver's amount factor). </summary>
    public const float FillEach = 0.12f;

    /// <summary> Fuller than this when pulled out of: a pull-out rope and a gush, which empties it by <see cref="GushTakes"/>. Each drip after takes <see cref="DripTakes"/>. </summary>
    public const float PullOutFill = 0.1f, GushTakes = 0.25f, DripTakes = 0.04f;

    /// <summary> It drips for this long after pulling out at the most; it leaks while the penis stays in for this long after the last pulse. </summary>
    public const float DripsFor = 90f, LeakFor = 60f;

    /// <summary> A filled opening whose body is not seen for this long is forgotten. </summary>
    public const float NotSeenFor = 120f;

    /// <summary> Push out: this many drops over this long, with a rope. </summary>
    public const float PushFor = 1.8f;
    public const int PushDrops = 14;

    /// <summary> What runs out of an opening leaves it this far from where it came out before it may land on the opening's body. </summary>
    public const float OpeningClear = 0.015f;

    /// <summary> A mouth pulled out of drips off the chin for this long, then swallows what is left over <see cref="SwallowFor"/> while it stays closed. </summary>
    public const float SwallowAfter = 3f, SwallowFor = 10f;

    /// <summary> Spitting: this many drops over this long, with a stream. </summary>
    public const float SpitFor = 0.45f;
    public const int SpitDrops = 6;

    /// <summary> Spat at most this far up (the world-up part of its way), so a head tilted back does not spit onto its own face. </summary>
    public const float SpitRise = 0.35f;

    /// <summary> Half a mouth's width on a face of usual size (m): the lips' sizes are by it. </summary>
    public const float UsualMouthHalf = 0.025f;

    /// <summary> The giver's tip this near an opening (m, past how deep it is) counts as the giver in it, when the opening does not say whose penis is in. </summary>
    public const float GiverNear = 0.05f;

    private struct Hole
    {
        public bool On, In;
        public ulong Body, Giver;

        /// <summary> What was in it last is the giver's penis: only then does a rope string to the giver's tip on pulling out. </summary>
        public bool GiverIn;
        public int Socket, Pull, Drip;

        /// <summary> The giver's look, and the look slot it was drawn in last (found again each time something runs out: another colour may have it now). </summary>
        public CumLook Look;
        public byte Slot;
        public float Stays, Fill;
        public double LastPulse, NextLeak, NextDrip, DripsUntil, PushFrom, Seen;
        public int PushLeft;

        /// <summary> A mouth: when it begins to swallow (0 not yet), and how much a second; spat, a little to run over the lower lip at the next step. </summary>
        public double SwallowFrom;
        public float SwallowRate;
        public bool Dribble;

        /// <summary> The pull-out, gush and drips, from the last pulse's seed; the leaks while it is held in, on their own (they come by the clock). </summary>
        public CumRandom Random, Leaks;
    }

    private readonly Hole[] holes = new Hole[MostHoles];

    /// <summary> Pulses filled with no seed so far. </summary>
    private uint unseeded;

    /// <summary>
    /// A pulse inside an opening (0 vagina, 1 anus, 2 mouth) of <paramref name="receiver"/>, from <paramref name="giver"/>: it fills by the pulse's strength. The
    /// pull-out rope, gush and drips after are made from the last pulse's <paramref name="seed"/>, so two screens make the same shapes (0: this screen's own).
    /// </summary>
    public void Fill(ulong receiver, int socket, float strength, ulong giver, int seed = 0)
    {
        var h = HoleOf(receiver, socket, true);
        if (h < 0)
            return;

        ref var hole = ref holes[h];
        var look = LookFor(giver, out var lk, out var stays);
        var s = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0.5f;
        hole.Giver = giver;
        hole.Look = lk;
        hole.Slot = (byte)look;
        hole.Stays = stays;
        hole.Fill = MathF.Min(1f, hole.Fill + FillEach * s * lk.Much);
        hole.In = hole.GiverIn = true;
        (hole.SwallowFrom, hole.SwallowRate) = (0, 0f);
        hole.LastPulse = hole.Seen = Now;
        // No seed heard: this screen's own, a new one each pulse so no two pull-outs come out the same.
        hole.Random = new CumRandom(seed != 0 ? (uint)seed : SeedOf(receiver, socket) ^ (++unseeded * 0x9E3779B9u));
        hole.NextLeak = Now + hole.Leaks.Range(2f, 4f);
        if (Note != null)
            Note($"cum: {Name(receiver)}'s {OpeningName(socket)} filled to {hole.Fill * 100f:F0}%");
    }

    public static string OpeningName(int socket) => socket == 0 ? "vagina" : socket == 1 ? "anus" : socket == Mouth ? "mouth" : $"opening {socket}";

    /// <summary> How full an opening is, 0 to 1. </summary>
    public float FillOf(ulong receiver, int socket)
    {
        var h = HoleOf(receiver, socket, false);
        return h >= 0 ? holes[h].Fill : 0f;
    }

    /// <summary>
    /// Lets out what fills one of the body's openings (<paramref name="only"/>, or the vagina first, then the anus, then the mouth): a stream and a rope out
    /// of it, pooling on the floor; out of a mouth it is spat. Which one it was in <paramref name="socket"/>.
    /// </summary>
    public bool PushOut(ulong receiver, int only = -1) => PushOut(receiver, only, out _);

    public bool PushOut(ulong receiver, int only, out int socket)
    {
        var h = -1;
        socket = -1;
        for (var s = 0; s < Openings && h < 0; s++)
        {
            if (only >= 0 && s != only)
                continue;

            var k = HoleOf(receiver, s, false);
            if (k >= 0 && holes[k].Fill > 0f && !holes[k].In && holes[k].PushLeft == 0)
                h = k;
        }

        // The world's bodies as they are now: a push may come before this frame's step has read them.
        var b = -1;
        for (var k = 0; k < world.Bodies && b < 0; k++)
        {
            if (world.BodyAt(k).Key == receiver)
                b = k;
        }

        if (h < 0 || b < 0 || !world.OpeningOf(b, holes[h].Socket, out var opening))
            return false;

        ref var hole = ref holes[h];
        socket = hole.Socket;
        if (hole.Drip >= 0)
            EndRope(hole.Drip);
        hole.PushFrom = Now;
        hole.Fill = 0f;
        hole.DripsUntil = Now + DripsFor;
        if (hole.Socket == Mouth)
        {
            hole.PushLeft = SpitDrops;
            hole.NextDrip = Now + SpitFor + hole.Random.Range(3f, 7f);
            StartStream(h, opening, SpitWay(opening), 0.8f, 1.3f, 0.04f, 0.0018f);
            hole.Dribble = true;
            Counts.Spits++;
        }
        else
        {
            hole.PushLeft = PushDrops;
            hole.NextDrip = Now + PushFor + hole.Random.Range(3f, 7f);
            StartStream(h, opening, opening.Out, 0.3f, 0.6f, 0.06f, 0.0022f);
        }

        Counts.PushOuts++;
        if (Note != null)
            Note($"cum: {Name(receiver)} {(hole.Socket == Mouth ? "spat out what filled the mouth" : $"pushed out of the {OpeningName(hole.Socket)}")}");
        return true;
    }

    /// <summary>
    /// A pair's push out, as heard: the opening they pushed out of; for a vagina or an anus, whichever of the two is filled here if that one is not (this
    /// screen may have missed that fill). A mouth is only ever the mouth.
    /// </summary>
    public bool PushHeard(ulong receiver, CumWhat what)
    {
        var socket = CumWire.SocketOf(what);
        if (socket < 0)
            return false;

        return PushOut(receiver, socket) || (socket != Mouth && (PushOut(receiver, 0) || PushOut(receiver, 1)));
    }

    /// <summary> Up the face of a mouth: from its chin to its lower lip, square to the way out. </summary>
    internal static Vector3 MouthUp(in CumOpening opening)
    {
        var up = opening.At - opening.Low;
        return Whole(up - opening.Out * Vector3.Dot(up, opening.Out), Vector3.UnitY);
    }

    /// <summary> Spat: forward out of the mouth and a little up; never steeply up, however far back the head is tilted. </summary>
    internal static Vector3 SpitWay(in CumOpening opening)
    {
        var way = Whole(opening.Out + MouthUp(opening) * 0.2f, opening.Out);
        if (way.Y <= SpitRise)
            return way;

        // Ahead of the face on level ground: the way out laid flat, or for a face turned right up, from the lip toward the chin.
        var flat = new Vector3(way.X, 0f, way.Z);
        if (flat.LengthSquared() < 0.01f)
        {
            var down = -MouthUp(opening);
            flat = new Vector3(down.X, 0f, down.Z);
        }

        return Whole(flat, Across(Vector3.UnitY)) * MathF.Sqrt(1f - SpitRise * SpitRise) + Vector3.UnitY * SpitRise;
    }

    /// <summary> How big a mouth is against one of usual size, by half its width (from the front of its lower lip to its lower corner). </summary>
    internal static float MouthScale(in CumOpening opening)
    {
        var half = Vector3.Distance(opening.Leak, opening.At);
        return half > 0.004f && float.IsFinite(half) ? Math.Clamp(half / UsualMouthHalf, 0.5f, 2f) : 1f;
    }

    /// <summary>
    /// A place behind the lips of a mouth, between its corners and no lower than the lower lip: the teeth and the tongue, where nothing out of the mouth may
    /// lie (it would float in the face). The further to a side, the further back the lips themselves are. Sizes by the face's (<see cref="MouthScale"/>).
    /// </summary>
    internal static bool InMouth(in CumOpening opening, Vector3 at)
    {
        var up = MouthUp(opening);
        var side = Whole(Vector3.Cross(up, opening.Out), Across(opening.Out));
        var scale = MouthScale(opening);
        var d = at - opening.At;
        var half = MathF.Max(MathF.Abs(Vector3.Dot(opening.Leak - opening.At, side)), 0.012f * scale);
        var across = Vector3.Dot(d, side) / half;
        var high = Vector3.Dot(d, up);
        return MathF.Abs(across) < 1f && high > -0.006f * scale && high < 0.03f * scale
            && Vector3.Dot(d, opening.Out) < -(0.004f + 0.008f * across * across) * scale;
    }

    /// <summary> Whether what is in an opening now is the giver's penis: as the opening says, else by the giver's tip being right there. </summary>
    private bool GiverIsIn(in Hole hole, in CumOpening opening)
    {
        if (opening.By != 0)
            return opening.By == hole.Giver;

        var g = BodyIndex(hole.Giver);
        return g >= 0 && world.TipOf(g, out var tip, out _) && Vector3.Distance(tip, opening.At) < GiverNear + opening.Depth;
    }

    /// <summary> A splat by an opening, on its body's skin; by a mouth only on the lips and the chin, never inside. </summary>
    private bool OpeningSplat(int b, ref Hole hole, in CumOpening opening, Vector3 at, float radius)
        => SplatOn(b, hole.Body, HoleSlot(ref hole), hole.Stays, at, opening.Out, radius, hole.Socket, opening);

    private int HoleOf(ulong body, int socket, bool make)
    {
        var free = -1;
        for (var h = 0; h < holes.Length; h++)
        {
            if (holes[h].On && holes[h].Body == body && holes[h].Socket == socket)
                return h;
            if (free < 0 && !holes[h].On)
                free = h;
        }

        if (!make || free < 0)
            return -1;

        holes[free] = new Hole
        {
            On = true, Body = body, Socket = socket, Pull = -1, Drip = -1, Look = CumLook.Usual,
            Random = new CumRandom(SeedOf(body, socket)), Leaks = new CumRandom(SeedOf(body, socket) ^ 0x5bd1e995u),
        };
        return free;
    }

    private static uint SeedOf(ulong body, int socket) => (uint)(body ^ (body >> 32)) * 31u + (uint)socket;

    /// <summary> The look slot what runs out of an opening is drawn in now: its giver's colour's, taken again if another colour took it meanwhile. </summary>
    private int HoleSlot(ref Hole hole)
    {
        var l = LookIndex(hole.Look.ColourKey);
        if (!looks[l].Own && looks[l].Key == hole.Look.ColourKey)
            looks[l].Look = hole.Look;
        hole.Slot = (byte)l;
        return l;
    }

    private void EndHole(int h)
    {
        ref var hole = ref holes[h];
        if (hole.Pull >= 0)
            EndRope(hole.Pull);
        if (hole.Drip >= 0)
            EndRope(hole.Drip);
        hole = default;
        hole.Pull = hole.Drip = -1;
    }

    private void StepHoles(float dt)
    {
        for (var h = 0; h < holes.Length; h++)
        {
            ref var hole = ref holes[h];
            if (!hole.On)
                continue;

            var b = BodyIndex(hole.Body);
            if (b < 0 || !world.OpeningOf(b, hole.Socket, out var opening))
            {
                // Its body gone a long while: forgotten.
                if (Now - hole.Seen > NotSeenFor)
                    EndHole(h);
                continue;
            }

            hole.Seen = Now;

            var mouth = hole.Socket == Mouth;
            if (opening.Depth > 0.001f)
            {
                // Back in before the rope snapped: it was a stroke.
                if (hole.Pull >= 0)
                    EndRope(hole.Pull);
                if (!hole.In && mouth)
                    hole.NextDrip = 0;
                hole.In = true;
                hole.GiverIn = GiverIsIn(hole, opening);
                var leaking = hole.Fill > 0f && Now - hole.LastPulse < LeakFor;
                if (leaking && Now >= hole.NextLeak)
                {
                    hole.NextLeak = Now + hole.Leaks.Range(2f, 4f);
                    var size = (mouth ? 0.0022f : 0.0028f) * hole.Look.Thick * hole.Leaks.Range(0.8f, 1.2f);
                    if (OpeningSplat(b, ref hole, opening, mouth ? opening.Leak : opening.Low, size))
                        Counts.Leaks++;
                }

                // A mouth: what ran down the chin drips off it now and then, the first a while after it began to leak.
                if (mouth && leaking && hole.Drip < 0)
                {
                    if (hole.NextDrip == 0)
                        hole.NextDrip = Now + hole.Leaks.Range(4f, 6f);
                    else if (Now >= hole.NextDrip)
                    {
                        hole.NextDrip = Now + hole.Leaks.Range(5f, 8f);
                        ChinDrip(ref hole, opening, hole.Leaks.Next());
                    }
                }

                continue;
            }

            if (hole.In)
            {
                hole.In = false;
                if (hole.Fill > PullOutFill)
                {
                    // A rope strings to the giver's tip only; out from under anything else it only spills.
                    if (hole.GiverIn)
                        StartPull(h, opening);
                    if (mouth)
                        Spill(h, b, opening);
                    else
                        Gush(h, b, opening);
                    hole.Fill = MathF.Max(0f, hole.Fill - GushTakes);
                }

                if (mouth)
                {
                    // Drips off the chin for a moment, then is swallowed.
                    hole.SwallowFrom = Now + SwallowAfter;
                    hole.SwallowRate = 0f;
                    hole.DripsUntil = hole.SwallowFrom;
                    hole.NextDrip = Now + hole.Random.Range(0.8f, 1.6f);
                }
                else
                {
                    hole.DripsUntil = Now + DripsFor;
                    hole.NextDrip = Now + hole.Random.Range(3f, 7f);
                }
            }

            if (hole.PushLeft > 0)
                Push(ref hole, opening);

            if (hole.Dribble)
            {
                hole.Dribble = false;
                OpeningSplat(b, ref hole, opening, opening.At - MouthUp(opening) * 0.002f, 0.003f * hole.Look.Thick);
            }

            if (mouth && hole.SwallowFrom > 0 && Now >= hole.SwallowFrom && hole.PushLeft == 0 && hole.Fill > 0f)
            {
                if (hole.SwallowRate <= 0f)
                    hole.SwallowRate = MathF.Max(hole.Fill, 0.01f) / SwallowFor;
                hole.Fill = MathF.Max(0f, hole.Fill - hole.SwallowRate * dt);
                if (hole.Fill <= 0f)
                {
                    Counts.Swallows++;
                    if (Note != null)
                        Note($"cum: {Name(hole.Body)} swallowed what filled the mouth");
                }
            }

            if (hole.Fill > 0f && hole.Pull < 0 && hole.Drip < 0 && hole.PushLeft == 0 && Now >= hole.NextDrip && Now < hole.DripsUntil)
            {
                if (mouth)
                {
                    ChinDrip(ref hole, opening, hole.Random.Next());
                    hole.NextDrip = Now + hole.Random.Range(1.2f, 2.2f);
                }
                else
                {
                    var r = StartDrip(hole.Body, hole.Socket, HoleSlot(ref hole), hole.Stays, opening.Low, opening.Out, hole.Random.Next(), 2.5f, 4f);
                    if (r >= 0)
                    {
                        ropes[r].SnapsMost = 1;
                        ropes[r].Ends = Now + 20.0;
                        hole.Drip = r;
                    }

                    hole.NextDrip = Now + hole.Random.Range(3f, 7f);
                    Counts.Drips++;
                }

                hole.Fill = MathF.Max(0f, hole.Fill - DripTakes);
            }

            // A mouth is done once it is empty (swallowed or spat); an opening also once it has dripped long enough.
            var busy = hole.Pull >= 0 || hole.Drip >= 0 || hole.PushLeft > 0;
            if (!busy && (hole.Fill <= 0f || (!mouth && Now >= hole.DripsUntil)))
                EndHole(h);
        }
    }

    /// <summary> A short drip off the bottom of a mouth's chin, of what ran down it. </summary>
    private void ChinDrip(ref Hole hole, in CumOpening opening, uint seed)
    {
        var r = StartDrip(hole.Body, hole.Socket, HoleSlot(ref hole), hole.Stays, opening.Low, Vector3.Normalize(opening.Out - MouthUp(opening)), seed, 1.5f, 2.5f);
        if (r < 0)
            return;

        ropes[r].SnapsMost = 1;
        ropes[r].Ends = Now + 12.0;
        ropes[r].Bead *= 0.8f;
        hole.Drip = r;
        Counts.Drips++;
    }

    /// <summary> The rope from the opening to the tip leaving it: both ends held, the middle sagging. </summary>
    private void StartPull(int h, in CumOpening opening)
    {
        ref var hole = ref holes[h];
        var r = NewRope(HoleSlot(ref hole), 1, RopeKind.Pull);
        if (r < 0)
            return;

        // The giver gone from the scene already: the rope starts at the opening and is left where the tip was seen last.
        ref var rope = ref ropes[r];
        rope.Owner = rope.Shooter = hole.Body;
        rope.Socket = hole.Socket;
        rope.Giver = hole.Giver;
        rope.From = rope.Launch = opening.At + opening.Out * 0.003f;
        var g = BodyIndex(hole.Giver);
        rope.To = g >= 0 && world.TipOf(g, out var tip, out _) && float.IsFinite(tip.X + tip.Y + tip.Z) ? tip : rope.From;
        rope.Count = 8;
        rope.Stays = hole.Stays;
        rope.Thick = hole.Look.Thick;
        rope.Random = new CumRandom(hole.Random.Next());
        rope.SnapAt = rope.Random.Range(PullLeast, PullMost - 0.005f);
        rope.Hold = rope.Random.Range(PullHoldLeast, PullHoldMost);
        // Laid out no further than it may stretch: a tip already far off tears it at the next step.
        var length = Vector3.Distance(rope.From, rope.To);
        var reach = float.IsFinite(length) ? MathF.Min(length, PullStretch) : 0f;
        var way = length > 1e-6f && float.IsFinite(length) ? (rope.To - rope.From) / length : Vector3.Zero;
        rope.Spacing = MathF.Max(reach * 1.08f / (rope.Count - 1), 0.001f);
        rope.Ends = Now + PullLongest + 1.0;
        for (var i = 0; i < rope.Count; i++)
        {
            ref var p = ref points[r * RopePoints + i];
            p.State = i == 0 || i == rope.Count - 1 ? PointState.Held : PointState.Free;
            p.At = p.Prev = rope.From + way * (reach * i / (rope.Count - 1));
            p.Normal = Vector3.UnitY;
            p.Radius = PullRadius * rope.Thick;
            p.Clear = true;
        }

        hole.Pull = r;
    }

    /// <summary> Pulled out: a few drops run out of the opening, onto the thighs or the floor, and some wells out over the rim and runs down. </summary>
    private void Gush(int h, int b, in CumOpening opening)
    {
        ref var hole = ref holes[h];
        var count = 3 + (int)(hole.Random.Float() * 4f);
        var thick = hole.Look.Thick;
        var look = HoleSlot(ref hole);
        for (var k = 0; k < count; k++)
        {
            var way = hole.Random.InCone(opening.Out, 0.5f);
            var at = opening.At + opening.Out * 0.004f;
            var d = StartDrop(hole.Body, look, hole.Stays, at, way * hole.Random.Range(0.3f, 0.8f), 0.003f * thick * hole.Random.Range(0.8f, 1.3f), k * 0.05f, true);
            if (d < 0)
                continue;

            blobs[d].ClearAfter = OpeningClear;
            Counts.Gushes++;
        }

        var side = Across(opening.Out);
        for (var k = 0; k < 2; k++)
            SplatOn(b, hole.Body, look, hole.Stays, opening.Low + side * hole.Random.Range(-0.008f, 0.008f), opening.Out, 0.0042f * thick * hole.Random.Range(0.85f, 1.15f));
    }

    /// <summary> Push out, once a frame: the drops due by now let out; spat out of a mouth, quicker and forward. </summary>
    private void Push(ref Hole hole, in CumOpening opening)
    {
        var thick = hole.Look.Thick;
        var look = -1;
        var spit = hole.Socket == Mouth;
        var (all, every) = spit ? (SpitDrops, SpitFor / SpitDrops) : (PushDrops, PushFor / PushDrops);
        while (hole.PushLeft > 0 && Now >= hole.PushFrom + (all - hole.PushLeft) * every)
        {
            if (look < 0)
                look = HoleSlot(ref hole);
            var way = spit ? hole.Random.InCone(SpitWay(opening), 0.25f) : hole.Random.InCone(opening.Out, 0.35f);
            var speed = spit ? hole.Random.Range(0.7f, 1.3f) : hole.Random.Range(0.2f, 0.7f);
            var d = StartDrop(hole.Body, look, hole.Stays, opening.At + opening.Out * 0.004f, way * speed,
                (spit ? 0.0026f : 0.0032f) * thick * hole.Random.Range(0.8f, 1.3f), 0f, true);
            if (d >= 0)
                blobs[d].ClearAfter = OpeningClear;
            hole.PushLeft--;
        }
    }

    /// <summary> Pulled out of a mouth: some spills over the lower lip and runs down the chin, and a drop or two falls off the lip. </summary>
    private void Spill(int h, int b, in CumOpening opening)
    {
        ref var hole = ref holes[h];
        var thick = hole.Look.Thick;
        var up = MouthUp(opening);
        var side = Whole(Vector3.Cross(up, opening.Out), Across(opening.Out));
        var count = 2 + (int)(hole.Random.Float() * 2f);
        for (var k = 0; k < count; k++)
        {
            var at = opening.At + side * hole.Random.Range(-0.01f, 0.01f) - up * hole.Random.Range(0f, 0.004f);
            if (OpeningSplat(b, ref hole, opening, at, 0.0034f * thick * hole.Random.Range(0.85f, 1.15f)))
                Counts.Gushes++;
        }

        var look = HoleSlot(ref hole);
        var drops = 1 + (int)(hole.Random.Float() * 2f);
        var down = Vector3.Normalize(opening.Out - up * 0.8f);
        for (var k = 0; k < drops; k++)
        {
            var d = StartDrop(hole.Body, look, hole.Stays, opening.At + opening.Out * 0.004f - up * 0.002f, hole.Random.InCone(down, 0.4f) * hole.Random.Range(0.1f, 0.3f),
                0.0026f * thick * hole.Random.Range(0.8f, 1.2f), 0.15f + k * 0.2f, true);
            if (d < 0)
                continue;

            blobs[d].ClearAfter = OpeningClear;
            Counts.Gushes++;
        }
    }

    /// <summary>
    /// Push out's rope: its points out of the opening one after another along <paramref name="aim"/>; slow out of a vagina or an anus, so it runs down more than
    /// it shoots, quicker and thinner out of a mouth.
    /// </summary>
    private void StartStream(int h, in CumOpening opening, Vector3 aim, float least, float most, float every, float radius)
    {
        ref var hole = ref holes[h];
        var r = NewRope(HoleSlot(ref hole), 1, RopeKind.Stream);
        if (r < 0)
            return;

        ref var rope = ref ropes[r];
        rope.Owner = rope.Shooter = hole.Body;
        rope.Socket = hole.Socket;
        rope.From = rope.Launch = opening.At + opening.Out * 0.003f;
        rope.Way = opening.Out;
        rope.Count = 8;
        rope.Stays = hole.Stays;
        rope.Thick = hole.Look.Thick;
        rope.Random = new CumRandom(hole.Random.Next());
        rope.Ends = Now + 2.0 + hole.Stays;
        var speed = rope.Random.Range(least, most);
        rope.Spacing = Math.Clamp(speed * every, LeastSpacing, MostSpacing);
        for (var i = 0; i < rope.Count; i++)
        {
            ref var p = ref points[r * RopePoints + i];
            var t = i / (float)(rope.Count - 1);
            p.State = PointState.Waiting;
            p.OutAt = Now + i * every;
            p.Speed = rope.Random.InCone(aim, 0.3f) * speed * rope.Random.Range(0.7f, 1.2f);
            p.Radius = radius * rope.Thick * (0.6f + 0.4f * MathF.Sin(MathF.PI * MathF.Pow(t, 0.7f)));
            p.At = p.Prev = rope.From;
            p.Normal = Vector3.UnitY;
        }
    }
}
