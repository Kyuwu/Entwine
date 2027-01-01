using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> Openings filled by a climax: they leak, string on pull-out, gush, drip, and empty on Push out.
/// A mouth drips off the chin and then swallows, or spits on Push out. </summary>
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

    /// <summary> How big what lies on the lips is before it spreads to over twice that (m, times the look's thickness),
    /// and how thin a mouth's strings are against others. </summary>
    public const float LipSplat = 0.001f, FineString = 0.5f;

    /// <summary> What shows in a vagina or anus that is full with nothing in: a rounded fill as wide as it is open, at least and at most so wide (m, its radius).
    /// It comes so long after something left, and goes so long after the opening is empty or as something goes in, in seconds. </summary>
    public const float BeadLeast = 0.004f, BeadMost = 0.018f, BeadAfter = 0.6f, BeadGoes = 1f, BeadIn = 0.25f;

    /// <summary> Its underside lies so far under the opening's middle, against its radius and at the most (m): down in the hole, its rim hidden by the walls.
    /// Its top stands over that middle by this (m) and so much of its radius, with little in it and full, and at the most (m). </summary>
    public const float BeadSunk = 0.6f, BeadSunkMost = 0.006f, BeadLift = 0.0015f, BeadLow = 0.1f, BeadHigh = 0.35f, BeadTopMost = 0.0045f;

    /// <summary> How full an opening is for what shows in it, 0 to 1: nearly all of it from three loads. </summary>
    public static float BeadFull(float loads) => loads > 0f && float.IsFinite(loads) ? MathF.Tanh(0.5f * loads) : 0f;

    /// <summary> What shows in a full opening whose edge is so far from its middle: its radius, and how far its top stands over
    /// and its underside lies under the opening's middle, in metres. </summary>
    public static (float Wide, float Top, float Sunk) BeadShape(float half, float loads)
    {
        var wide = Math.Clamp(float.IsFinite(half) ? half : 0f, BeadLeast, BeadMost);
        return (wide, MathF.Min(BeadLift + wide * (BeadLow + (BeadHigh - BeadLow) * BeadFull(loads)), BeadTopMost), MathF.Min(wide * BeadSunk, BeadSunkMost));
    }

    /// <summary> Half a mouth's width on a face of usual size (m): the lips' sizes are by it. </summary>
    public const float UsualMouthHalf = 0.025f;

    /// <summary> The giver's tip this near an opening (m, past how deep it is) counts as the giver in it, when the opening does not say whose penis is in. </summary>
    public const float GiverNear = 0.05f;

    /// <summary> Whose cum it is that others left in an opening: the last few who gave, the newest first; nobody (0) for the shooter's own.
    /// In there it is mixed, so what is picked for any of them goes for all of it. </summary>
    [System.Runtime.CompilerServices.InlineArray(MostGivers)]
    private struct Givers
    {
        private ulong newest;
    }

    private const int MostGivers = 4;

    private static bool Has(in Givers of, ulong giver)
    {
        for (var g = 0; g < MostGivers && of[g] != 0; g++)
        {
            if (of[g] == giver)
                return true;
        }

        return false;
    }

    /// <summary> With one more who gave, now the newest. Without room for them all, whoever gave longest ago is no longer known. </summary>
    private static Givers With(Givers of, ulong giver)
    {
        if (giver == 0)
            return of;

        var at = 0;
        while (at < MostGivers - 1 && of[at] != 0 && of[at] != giver)
            at++;
        for (; at > 0; at--)
            of[at] = of[at - 1];
        of[0] = giver;
        return of;
    }

    /// <summary> The two run together. </summary>
    private static Givers With(Givers of, in Givers more)
    {
        for (var g = MostGivers - 1; g >= 0; g--)
            of = With(of, more[g]);
        return of;
    }

    private struct Hole
    {
        public bool On, In;
        public ulong Body, Giver;

        /// <summary> All who gave what is in it: the look is the last one's, the rules are everybody's. </summary>
        public Givers Of;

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

        /// <summary> The loads it holds by the count with nothing keeping them in, and how open it is (<see cref="Brim"/>), said anew each frame.
        /// Its fill as a splat's number + 1 and when that landed, 0 for none; and when one may be laid again. </summary>
        public float Brims, BrimHalf;
        public int Bead;
        public double BeadLanded, NextBead;
    }

    private readonly Hole[] holes = new Hole[MostHoles];

    /// <summary> Pulses filled with no seed so far. </summary>
    private uint unseeded;

    /// <summary> One climax pulse inside an opening (0 vagina, 1 anus, 2 mouth) fills it by the pulse's strength.
    /// The seed makes what comes out look the same on both screens (0: this screen's own). </summary>
    public void Fill(ulong receiver, int socket, float strength, ulong giver, int seed = 0)
    {
        var h = HoleOf(receiver, socket, true);
        if (h < 0)
            return;

        ref var hole = ref holes[h];
        var look = LookFor(giver, out var lk, out var stays);
        var s = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0.5f;
        hole.Giver = giver;
        // Nothing left in it, nor yet to come out of a push: from here on it is only the new one's.
        hole.Of = With(hole.Fill > 0f || hole.PushLeft > 0 ? hole.Of : default, giver);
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

    /// <summary> Said each frame while a vagina (0) or anus (1) holds so many loads with no plug keeping them in: it shows in the opening.
    /// "Half": how far its edge is from its middle now (m). "Giver": whose it is, for its colour where this screen saw nothing go in. </summary>
    public void Brim(ulong body, int socket, float loads, ulong giver, float half = 0f)
    {
        if (socket is < 0 or >= Mouth || !(loads > 0f) || !float.IsFinite(loads))
            return;

        var h = HoleOf(body, socket, false);
        if (h < 0)
        {
            // Two are left free for a climax to fill: a bead never takes the last ones.
            var free = 0;
            for (var k = 0; k < holes.Length; k++)
                free += holes[k].On ? 0 : 1;
            h = free > 2 ? HoleOf(body, socket, true) : -1;
            if (h < 0)
                return;

            // Nothing was seen to go in here: it looks as its giver's does, and lies there as the body's own.
            ref var made = ref holes[h];
            made.Slot = (byte)LookFor(giver != 0 ? giver : body, out made.Look, out made.Stays);
            (made.Giver, made.Seen) = (giver, Now);
        }

        (holes[h].Brims, holes[h].BrimHalf) = (loads, float.IsFinite(half) ? MathF.Max(half, 0f) : 0f);
    }

    /// <summary> The opening's bead as its splat's number, while that still lies there; below 0 for none. </summary>
    private int BeadOf(in Hole hole)
    {
        var k = hole.Bead - 1;
        return k >= 0 && blobs[k].Stage == BlobStage.Skin && blobs[k].Bead && blobs[k].Landed == hole.BeadLanded ? k : -1;
    }

    /// <summary> Its bead is gone within so long: something goes in, or there is no opening to show it in. </summary>
    private void LoseBead(ref Hole hole, float within)
    {
        if (BeadOf(hole) is >= 0 and var k)
            blobs[k].Ends = Math.Min(blobs[k].Ends, Now + within);
        hole.Bead = 0;
    }

    /// <summary> What shows in an opening that is full by the count, with nothing in: a rounded fill in its middle, as wide as it is open.
    /// The fuller, the higher it stands. Once nothing fills it any more it shrinks away there in a few seconds. </summary>
    private void KeepBead(ref Hole hole, int b, in CumOpening opening, float loads, float dt)
    {
        var k = BeadOf(hole);
        if (k < 0)
            hole.Bead = 0;
        if (!(loads > 0f) && k < 0)
            return;

        if (loads > 0f)
        {
            var (wide, top, sunk) = BeadShape(hole.BrimHalf, loads);
            if (k < 0)
            {
                if (Now < hole.NextBead)
                    return;

                // Kept as a splat of the skin beside the opening, so it goes with its body; it is drawn in the opening's middle (below).
                hole.NextBead = Now + 1.0;
                k = SplatAt(b, hole.Body, HoleSlot(ref hole), hole.Stays, opening.At, opening.Out, wide / 2.25f, of: hole.Of);
                if (k < 0)
                    return;

                (blobs[k].Bead, blobs[k].RunUntil, blobs[k].Stretch, blobs[k].Wide, blobs[k].High) = (true, 0, 1f, wide, top + sunk);
                (hole.Bead, hole.BeadLanded) = (k + 1, blobs[k].Landed);
                Counts.Beads++;
                if (Note != null)
                    Note($"cum: {Name(hole.Body)}'s {OpeningName(hole.Socket)} shows what fills it ({loads:F1} loads): {wide * 2000f:F0} mm across in the middle of the opening "
                         + $"({hole.BrimHalf * 2000f:F0} mm across now), its top {top * 1000f:F1} mm over it");
            }

            var ease = 1f - MathF.Exp(-dt / 0.3f);
            blobs[k].Wide += (wide - blobs[k].Wide) * ease;
            blobs[k].High += (top + sunk - blobs[k].High) * ease;
            blobs[k].Ends = Now + ShrinkFor + BeadGoes;
        }

        // In the middle of the opening until it is gone, its underside under the skin there: the fuller, the higher it stands between the edges.
        ref var bead = ref blobs[k];
        var lay = bead.Lay - opening.Out * Vector3.Dot(bead.Lay, opening.Out);
        bead.At = opening.At - opening.Out * MathF.Min(bead.Wide * BeadSunk, BeadSunkMost);
        (bead.Normal, bead.Lay) = (opening.Out, Whole(lay, Across(opening.Out)));
    }

    public static string OpeningName(int socket) => socket == 0 ? "vagina" : socket == 1 ? "anus" : socket == Mouth ? "mouth" : $"opening {socket}";

    /// <summary> How full an opening is, 0 to 1. </summary>
    public float FillOf(ulong receiver, int socket)
    {
        var h = HoleOf(receiver, socket, false);
        return h >= 0 ? holes[h].Fill : 0f;
    }

    /// <summary> Whether <see cref="PushOut(ulong, int)"/> would empty this one: filled, and with nothing in it. </summary>
    public bool MayPush(ulong receiver, int socket) => HoleOf(receiver, socket, false) is >= 0 and var h && holes[h] is { Fill: > 0f, In: false, PushLeft: 0 };

    /// <summary> Empties one filled opening as a stream onto the floor; a mouth spits.
    /// Takes "only" if given, or else the first filled of vagina, anus, mouth. </summary>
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

    /// <summary> A pair pushed out: empty the same opening here.
    /// If that one is not filled on this screen, try the other of vagina and anus. A mouth is only ever the mouth. </summary>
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

    /// <summary> A place along a mouth's lower lip: from one corner (-1) over the middle (0) to the other (1). </summary>
    internal static Vector3 AlongLip(in CumOpening opening, float across)
    {
        var side = Whole(Vector3.Cross(MouthUp(opening), opening.Out), Across(opening.Out));
        var corner = opening.Leak - opening.At;
        var along = Vector3.Dot(corner, side);
        var half = MathF.Max(MathF.Abs(along), 0.012f * MouthScale(opening));

        // The corner told of is the one on one side; the other is its mirror. Up and back the lip curves to both alike, and no further past a corner.
        return opening.At + side * (half * across) + (corner - side * along) * MathF.Min(across * across, 1f);
    }

    /// <summary> How big a mouth is against one of usual size, by half its width (from the front of its lower lip to its lower corner). </summary>
    internal static float MouthScale(in CumOpening opening)
    {
        var half = Vector3.Distance(opening.Leak, opening.At);
        return half > 0.004f && float.IsFinite(half) ? Math.Clamp(half / UsualMouthHalf, 0.5f, 2f) : 1f;
    }

    /// <summary> True for a place behind the lips, where the teeth and tongue are.
    /// Cum must not lie there, or it would seem to float in the face. </summary>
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

    /// <summary> A splat by a vagina or an anus, on its body's skin; what runs out of a mouth is drool (<see cref="LipSplatAt"/>). </summary>
    private bool OpeningSplat(int b, ref Hole hole, in CumOpening opening, Vector3 at, float radius)
        => SplatOn(b, hole.Body, HoleSlot(ref hole), hole.Stays, at, opening.Out, radius, of: hole.Of);

    /// <summary> Drool by a mouth: more down the strand that already begins there, else a new bead that runs down for its own while and lays one. </summary>
    private bool LipSplatAt(int b, ref Hole hole, in CumOpening opening, Vector3 at, float radius, float runs)
    {
        var look = HoleSlot(ref hole);
        if (FeedStrand(hole.Body, look, at, runs, hole.Look.Thick, hole.Stays, hole.Of))
            return true;

        var k = SplatAt(b, hole.Body, look, hole.Stays, at, opening.Out, radius, hole.Socket, opening, hole.Of);
        if (k < 0)
            return false;

        StartStrand(k, b, runs);
        return true;
    }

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
        var l = LookIndex(hole.Look.Key);
        if (!looks[l].Own && looks[l].Key == hole.Look.Key)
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
        if (BeadOf(hole) is >= 0 and var k)
            EndBlob(k);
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
                // No opening to show its fill in. Its body gone a long while: forgotten.
                LoseBead(ref hole, 0f);
                if (Now - hole.Seen > NotSeenFor)
                    EndHole(h);
                continue;
            }

            hole.Seen = Now;
            var brims = hole.Brims;
            hole.Brims = 0f;

            // None of it on this face, as one who gave may not be there: what fills the mouth stays in it until it is swallowed or spat.
            var mouth = hole.Socket == Mouth;
            var bare = mouth && KeptBare(hole.Of, b);
            if (opening.Depth > 0.001f)
            {
                // Back in before the rope snapped: it was a stroke.
                if (hole.Pull >= 0)
                    EndRope(hole.Pull);
                LoseBead(ref hole, BeadIn);
                hole.NextBead = Now + BeadAfter;
                if (!hole.In && mouth)
                    hole.NextDrip = 0;
                hole.In = true;
                hole.GiverIn = GiverIsIn(hole, opening);
                var leaking = hole.Fill > 0f && Now - hole.LastPulse < LeakFor && !bare;
                if (leaking && Now >= hole.NextLeak)
                {
                    // A mouth less often: each leak is a streak down the chin, and many would make a beard of it.
                    hole.NextLeak = Now + (mouth ? hole.Leaks.Range(4f, 7f) : hole.Leaks.Range(2f, 4f));
                    var size = (mouth ? LipSplat : 0.0028f) * hole.Look.Thick * hole.Leaks.Range(0.8f, 1.2f);

                    // A mouth drools out of either corner, and each leak runs on down the strand that is there.
                    var leaked = mouth
                        ? LipSplatAt(b, ref hole, opening, AlongLip(opening, ((hole.Leaks.Next() & 1) == 0 ? -1f : 1f) * hole.Leaks.Range(CornerFrom, CornerTo)), size, hole.Leaks.Range(0.8f, 2.2f))
                        : OpeningSplat(b, ref hole, opening, opening.Low, size);
                    if (leaked)
                        Counts.Leaks++;
                }

                // A mouth: what ran down the chin drips off it now and then, the first a while after it began to leak.
                if (mouth && leaking && hole.Drip < 0)
                {
                    if (hole.NextDrip == 0)
                        hole.NextDrip = Now + hole.Leaks.Range(4f, 6f);
                    else if (Now >= hole.NextDrip)
                    {
                        // No drool has run to an edge yet: nothing to drip, look again in a moment.
                        var (wait, seed) = (hole.Leaks.Range(5f, 8f), hole.Leaks.Next());
                        hole.NextDrip = Now + (ChinDrip(ref hole, opening, seed) ? wait : 1f);
                    }
                }

                continue;
            }

            if (hole.In)
            {
                hole.In = false;
                if (hole.Fill > PullOutFill && !bare)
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
                    // What is left is swallowed after a moment. The drool on the chin drips a while longer: it is outside already.
                    hole.SwallowFrom = Now + SwallowAfter;
                    hole.SwallowRate = 0f;
                    hole.DripsUntil = hole.SwallowFrom + DroolDripsFor;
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
                if (!bare)
                    LipSplatAt(b, ref hole, opening, opening.At - MouthUp(opening) * 0.002f, LipSplat * 1.2f * hole.Look.Thick, 0.5f);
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

            // A chin drips while the string from the lip still hangs: they are not in the same place, as at other openings.
            if (hole.Fill > 0f && !bare && (mouth || hole.Pull < 0) && hole.Drip < 0 && hole.PushLeft == 0 && Now >= hole.NextDrip && Now < hole.DripsUntil)
            {
                var takes = true;
                if (mouth)
                {
                    // Only what is still in the mouth is taken from; once it swallows, a drip is of what lies outside.
                    var (seed, wait) = (hole.Random.Next(), hole.Random.Range(2.5f, 4f));
                    var dripped = ChinDrip(ref hole, opening, seed);
                    hole.NextDrip = Now + (dripped ? wait : 0.5f);
                    takes = dripped && Now < hole.SwallowFrom;
                }
                else
                {
                    var r = StartDrip(hole.Body, hole.Socket, HoleSlot(ref hole), hole.Stays, opening.Low, opening.Out, hole.Random.Next(), 2.5f, 4f, hole.Of);
                    if (r >= 0)
                    {
                        ropes[r].SnapsMost = 1;
                        ropes[r].Ends = Now + 20.0;
                        hole.Drip = r;
                    }

                    hole.NextDrip = Now + hole.Random.Range(3f, 7f);
                    Counts.Drips++;
                }

                if (takes)
                    hole.Fill = MathF.Max(0f, hole.Fill - DripTakes);
            }

            KeepBead(ref hole, b, opening, brims, dt);

            // A mouth is done once it is empty (swallowed or spat); an opening also once it has dripped long enough. One full by the count, or whose fill still shows, is kept.
            var busy = hole.Pull >= 0 || hole.Drip >= 0 || hole.PushLeft > 0 || brims > 0f || hole.Bead > 0;
            if (!busy && (hole.Fill <= 0f || (!mouth && Now >= hole.DripsUntil)))
                EndHole(h);
        }
    }

    /// <summary> A thin drip off the end of a strand of drool, where one has run down from this mouth. False while none has:
    /// a drip from bare skin would seem to leak out of the chin or the neck. </summary>
    private bool ChinDrip(ref Hole hole, in CumOpening opening, uint seed)
    {
        var head = DroolEnd(hole.Body, opening.At, DroolFrom * MouthScale(opening));
        if (head < 0)
            return false;

        var r = StartDrip(hole.Body, hole.Socket, HoleSlot(ref hole), hole.Stays, blobs[head].At, Vector3.Normalize(opening.Out - MouthUp(opening)), seed, 2.5f, 4.5f, With(blobs[head].Of, hole.Of));
        if (r < 0)
            return false;

        (ropes[r].Head, ropes[r].HeadLanded) = (head + 1, blobs[head].Landed);
        ropes[r].SnapsMost = 1;
        ropes[r].Ends = Now + 12.0;
        ropes[r].Fine = true;
        hole.Drip = r;
        Counts.Drips++;
        return true;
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
        (rope.Giver, rope.Of) = (hole.Giver, hole.Of);
        rope.From = rope.Launch = opening.At + opening.Out * 0.003f;
        var g = BodyIndex(hole.Giver);
        rope.To = g >= 0 && world.TipOf(g, out var tip, out _) && float.IsFinite(tip.X + tip.Y + tip.Z) ? tip : rope.From;
        rope.Count = 8;
        rope.Stays = hole.Stays;
        rope.Thick = hole.Look.Thick;
        rope.Fine = hole.Socket == Mouth;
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
            p.Radius = PullRadius * rope.Thick * (rope.Fine ? FineString : 1f);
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

            (blobs[d].ClearAfter, blobs[d].Of) = (OpeningClear, hole.Of);
            Counts.Gushes++;
        }

        var side = Across(opening.Out);
        for (var k = 0; k < 2; k++)
            SplatOn(b, hole.Body, look, hole.Stays, opening.Low + side * hole.Random.Range(-0.008f, 0.008f), opening.Out, 0.0042f * thick * hole.Random.Range(0.85f, 1.15f), of: hole.Of);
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
                (blobs[d].ClearAfter, blobs[d].Of) = (OpeningClear, hole.Of);
            hole.PushLeft--;
        }
    }

    /// <summary> Pulled out of a mouth: drool out of both corners, one of them running as far as the jaw, a little over the lower lip,
    /// and now and then a small drop off the lip. </summary>
    private void Spill(int h, int b, in CumOpening opening)
    {
        ref var hole = ref holes[h];
        var thick = hole.Look.Thick;
        var up = MouthUp(opening);
        var far = (hole.Random.Next() & 1) == 0 ? -1f : 1f;
        for (var k = 0; k < 3; k++)
        {
            Vector3 at;
            float runs;
            if (k < 2)
            {
                at = AlongLip(opening, (k == 0 ? far : -far) * hole.Random.Range(CornerFrom, CornerTo));
                runs = k == 0 ? ToTheJaw : hole.Random.Range(0.5f, 1.1f);
            }
            else
            {
                // Under the lower lip, to one side of its middle.
                at = AlongLip(opening, ((hole.Random.Next() & 1) == 0 ? -1f : 1f) * hole.Random.Range(0.25f, 0.6f)) - up * (hole.Random.Range(0.005f, 0.008f) * MouthScale(opening));
                runs = hole.Random.Range(0.3f, 0.8f);
            }

            if (LipSplatAt(b, ref hole, opening, at, LipSplat * thick * hole.Random.Range(0.9f, 1.3f), runs))
                Counts.Gushes++;
        }

        var look = HoleSlot(ref hole);
        var drops = hole.Random.Float() < 0.5f ? 1 : 0;
        var down = Vector3.Normalize(opening.Out - up * 0.8f);
        for (var k = 0; k < drops; k++)
        {
            var d = StartDrop(hole.Body, look, hole.Stays, opening.At + opening.Out * 0.004f - up * 0.002f, hole.Random.InCone(down, 0.4f) * hole.Random.Range(0.1f, 0.3f),
                0.0016f * thick * hole.Random.Range(0.8f, 1.2f), 0.15f + k * 0.2f, true);
            if (d < 0)
                continue;

            (blobs[d].ClearAfter, blobs[d].Of) = (OpeningClear, hole.Of);
            Counts.Gushes++;
        }
    }

    /// <summary> Starts the rope that comes out on Push out, one point after another.
    /// Slow from a vagina or anus, faster and thinner from a mouth. </summary>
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
        rope.Of = hole.Of;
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
