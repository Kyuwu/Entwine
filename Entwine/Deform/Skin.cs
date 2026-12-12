using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> One allowed place as the skin's map sees it: where it is, which way the skin faces, and how far its area goes. </summary>
internal struct SkinNode
{
    public SpotState Spot;
    public Vector3 At, Out;

    /// <summary> The two directions along the skin that "where on the place" is counted in: see <see cref="LinkEngine.SkinFrame"/>. </summary>
    public Vector3 Across, Along;

    /// <summary> How far the place's own area goes from its middle, in metres in the world. </summary>
    public float Radius;

    /// <summary> Which side of the body it is on: 1 its left, -1 its right, 0 in the middle. </summary>
    public int Side;

    /// <summary> The way a hand strokes there by itself, along the skin: down an arm, front to back over the head, up and down elsewhere. </summary>
    public Vector3 Line;

    /// <summary>
    /// A round part whose roundness was measured (<see cref="SpotState.Round"/>): the radius of the ball its own area
    /// is the cap of, in metres in the world, and how far the area follows that ball instead of lying flat, 0 to 1.
    /// </summary>
    public float Round, Dome;

    /// <summary> How far round that ball its area goes before the body it is part of begins, as an angle from its top in radians. </summary>
    public float DomeMost;
}

/// <summary> A point on the skin, worked out from a place and how far from its middle. </summary>
internal readonly record struct SkinPoint(Vector3 At, Vector3 Out);

/// <summary>
/// The skin of one body as far as its owner allows a hand on it, worked out from the places alone: there is no
/// mesh to ask. Every allowed place is an area round its middle, and two allowed places that lie next to each
/// other on a body (a shoulder and its upper arm, the waist and the hip, the chest and the belly) are joined by a
/// band of skin between them, curved as the two say the skin faces. A point is named by a place and a distance
/// along the skin from its middle (<see cref="ActAsk.On"/>); going from the middle toward a neighbour, the way
/// bends over with the skin and arrives at the neighbour's own middle. Outside the areas and bands there is
/// nothing: <see cref="Clamp"/> brings any point back to the nearest edge, so a hand only ever is where the
/// body's owner allows it, whoever asks.
/// </summary>
internal sealed class SkinMap
{
    /// <summary> How far from a place's middle a point may be named at the very most, in metres: a little under what goes to pairs. </summary>
    public const float OnMost = 0.32f;

    /// <summary> Two places further apart than this are not joined, whatever they are, in metres on a body of usual size. </summary>
    private const float JoinWithin = 0.42f;

    private struct Band
    {
        public int To;

        /// <summary> The way to the neighbour in the place's own two directions along the skin, as a unit. </summary>
        public Vector2 Way;

        /// <summary> The band's own length along the skin. </summary>
        public float Length;

        /// <summary> A curve from this place to the neighbour that leaves along this place's skin and arrives along the neighbour's. </summary>
        public Vector3 From, Leave, To3, Arrive;
    }

    public readonly List<SkinNode> Nodes = new();
    private readonly List<List<Band>> bands = new();
    private int used;

    /// <summary> Which step of the engine this was worked out in, for whoever keeps one a frame. </summary>
    public long Step = -1;

    /// <summary> How far a ready-made place's own area goes from its middle, in metres on a body of usual size. </summary>
    public static float Radius(string template) => template switch
    {
        PartTemplates.Head => 0.09f,
        PartTemplates.Cheeks => 0.04f,
        PartTemplates.Nose => 0.03f,
        PartTemplates.Ears => 0.04f,
        PartTemplates.Tail => 0.06f,
        PartTemplates.Shoulders => 0.07f,
        PartTemplates.UpperArms => 0.08f,
        PartTemplates.Waist => 0.10f,
        PartTemplates.Hips => 0.10f,
        PartTemplates.Back => 0.11f,
        PartTemplates.Thighs => 0.10f,
        PartTemplates.Belly => 0.10f,
        PartTemplates.Chest => 0.09f,
        PartTemplates.Butt => 0.10f,
        PartTemplates.Crotch => 0.06f,
        PartTemplates.InnerThighs => 0.07f,
        PartTemplates.Feet => 0.05f,
        PartTemplates.Shaft => 0.06f,
        _ => 0.08f,
    };

    /// <summary>
    /// True when two ready-made places lie next to each other on a body, so that a hand can slide from the one to
    /// the other over skin. <paramref name="sameSide"/>: both on the left, both on the right, or one of them in the middle.
    /// </summary>
    public static bool NextTo(string a, string b, bool sameSide)
    {
        if (string.CompareOrdinal(a, b) > 0)
            (a, b) = (b, a);

        // The two sides of one part meet in the middle where the part goes across it.
        if (a == b)
            return !sameSide && a is PartTemplates.Chest or PartTemplates.Back or PartTemplates.Butt;

        return (a, b) switch
        {
            (PartTemplates.Shoulders, PartTemplates.UpperArms) => sameSide,
            (PartTemplates.Back, PartTemplates.Shoulders) => sameSide,
            (PartTemplates.Chest, PartTemplates.Shoulders) => sameSide,
            (PartTemplates.Hips, PartTemplates.Waist) => sameSide,
            (PartTemplates.Belly, PartTemplates.Waist) => true,
            (PartTemplates.Back, PartTemplates.Waist) => sameSide,
            (PartTemplates.Chest, PartTemplates.Waist) => sameSide,
            (PartTemplates.Belly, PartTemplates.Chest) => true,
            (PartTemplates.Hips, PartTemplates.Thighs) => sameSide,
            (PartTemplates.Butt, PartTemplates.Hips) => sameSide,
            (PartTemplates.Butt, PartTemplates.Thighs) => sameSide,
            (PartTemplates.Belly, PartTemplates.Hips) => true,
            (PartTemplates.Belly, PartTemplates.Crotch) => true,
            (PartTemplates.Crotch, PartTemplates.InnerThighs) => true,
            (PartTemplates.InnerThighs, PartTemplates.Thighs) => sameSide,
            (PartTemplates.Ears, PartTemplates.Head) => true,
            (PartTemplates.Cheeks, PartTemplates.Head) => true,
            (PartTemplates.Cheeks, PartTemplates.Nose) => true,
            (PartTemplates.Cheeks, PartTemplates.Ears) => sameSide,
            _ => false,
        };
    }

    /// <summary>
    /// Works the map out anew from a body's places: those found on it this frame that a hand may be on for what it
    /// is about to do.
    /// </summary>
    public void Build(IReadOnlyList<SpotState> spots, Func<SpotState, bool> allowed) => Build(spots, allowed, hold: false, adult: false);

    /// <summary> The same for what a hand does in the game, every frame of an act, so without anything made anew for the asking. </summary>
    /// <param name="hold"> For taking hold: the places that may be held. Otherwise those that may be petted. </param>
    /// <param name="adult"> The places for adults count too. </param>
    public void Build(List<SpotState> spots, bool hold, bool adult) => Build(spots, null, hold, adult);

    /// <summary> The same for a body's own hands on it: every place found on it but those on an arm (<see cref="SpotState.OnArm"/>), whatever others are allowed. </summary>
    /// <param name="adult"> The places for adults count too. </param>
    public void BuildOwn(List<SpotState> spots, bool adult) => Build(spots, null, hold: false, adult, own: true);

    private void Build(IReadOnlyList<SpotState> spots, Func<SpotState, bool>? allowed, bool hold, bool adult, bool own = false)
    {
        Nodes.Clear();
        used = 0;
        var scale = 1f;

        for (var i = 0; i < spots.Count; i++)
        {
            var spot = spots[i];
            if (!spot.Found || !(allowed != null ? allowed(spot) : (own ? !spot.OnArm : hold ? spot.Setup.Grab : spot.Setup.Pet) && (adult || !spot.Adult)))
                continue;

            scale = spot.Scale > 1e-3f && float.IsFinite(spot.Scale) ? spot.Scale : 1f;
            LinkEngine.SkinFrame(spot, out var across, out var along);
            var side = SoftParts.SideOf(spot.Setup);
            var line = spot.LineWorld - spot.WorldOut * Vector3.Dot(spot.LineWorld, spot.WorldOut);

            // A round part that was measured: its area goes as far round it as a hand can lie on it, and no further
            // than half as far again as the usual, so that places next to it stay where they are.
            var usual = Radius(spot.Setup.Template) * scale;
            var dome = spot.Round > 1e-4f && float.IsFinite(spot.Round) ? Math.Clamp(spot.Dome, 0f, 1f) : 0f;
            var radius = usual + (Math.Clamp(spot.Round * 0.95f, usual, usual * 1.5f) - usual) * dome;
            Nodes.Add(new SkinNode
            {
                Spot = spot,
                At = spot.WorldPos,
                Out = spot.WorldOut,
                Across = across,
                Along = along,
                Radius = radius,
                Round = dome > 0f ? spot.Round : 0f,
                Dome = dome,
                DomeMost = dome > 0f && spot.Rise > 0f && spot.Rise < spot.Round ? MathF.Acos(1f - spot.Rise / spot.Round) : 1.35f,
                Side = side == "l" ? 1 : side == "r" ? -1 : 0,

                // Down a limb toward its far end; elsewhere downward, and over the top of the head from the front to the back.
                Line = line.LengthSquared() > 0.04f ? Vector3.Normalize(line) : -along,
            });
        }

        for (var a = 0; a < Nodes.Count; a++)
        {
            if (bands.Count <= a)
                bands.Add(new List<Band>());
            bands[a].Clear();
        }

        used = Nodes.Count;
        for (var a = 0; a < Nodes.Count; a++)
        {
            for (var b = a + 1; b < Nodes.Count; b++)
            {
                var (one, two) = (Nodes[a], Nodes[b]);
                var sameSide = one.Side == 0 || two.Side == 0 || one.Side == two.Side;
                if (!NextTo(one.Spot.Setup.Template, two.Spot.Setup.Template, sameSide))
                    continue;

                // Not across a gap a place was moved over, and not where the two face away from each other through the body.
                var chord = two.At - one.At;
                var length = chord.Length();
                if (length < 1e-4f || length > JoinWithin * scale || Vector3.Dot(one.Out, two.Out) < -0.5f)
                    continue;

                var leave = Flat(chord, one.Out);
                var arrive = Flat(chord, two.Out);
                var there = new Band { To = b, From = one.At, To3 = two.At, Leave = leave * length, Arrive = arrive * length };
                there.Length = Measure(there);
                there.Way = new Vector2(Vector3.Dot(leave, one.Across), Vector3.Dot(leave, one.Along));
                there.Way = there.Way.LengthSquared() > 1e-8f ? Vector2.Normalize(there.Way) : Vector2.UnitX;

                // The same band from the other end: the same curve walked back, so both ends put a point on it in the same place.
                var back = new Band { To = a, From = two.At, To3 = one.At, Leave = -arrive * length, Arrive = -leave * length, Length = there.Length };
                back.Way = new Vector2(Vector3.Dot(-arrive, two.Across), Vector3.Dot(-arrive, two.Along));
                back.Way = back.Way.LengthSquared() > 1e-8f ? Vector2.Normalize(back.Way) : Vector2.UnitX;
                bands[a].Add(there);
                bands[b].Add(back);
            }
        }
    }

    /// <summary> A direction as it lies along skin facing <paramref name="normal"/>; the direction itself where it points straight out of it. </summary>
    private static Vector3 Flat(Vector3 direction, Vector3 normal)
    {
        var flat = direction - normal * Vector3.Dot(direction, normal);
        if (flat.LengthSquared() < 1e-6f * direction.LengthSquared())
            flat = direction;

        return flat.LengthSquared() > 1e-12f ? Vector3.Normalize(flat) : Vector3.UnitX;
    }

    private static Vector3 Curve(in Band band, float t, out Vector3 tangent)
    {
        var (t2, t3) = (t * t, t * t * t);
        var point = band.From * (2f * t3 - 3f * t2 + 1f) + band.Leave * (t3 - 2f * t2 + t) + band.To3 * (-2f * t3 + 3f * t2) + band.Arrive * (t3 - t2);
        tangent = band.From * (6f * t2 - 6f * t) + band.Leave * (3f * t2 - 4f * t + 1f) + band.To3 * (-6f * t2 + 6f * t) + band.Arrive * (3f * t2 - 2f * t);
        return point;
    }

    private static float Measure(in Band band)
    {
        const int pieces = 8;
        var length = 0f;
        var last = band.From;
        for (var k = 1; k <= pieces; k++)
        {
            var point = Curve(band, k / (float)pieces, out _);
            length += Vector3.Distance(last, point);
            last = point;
        }

        return MathF.Max(length, 1e-4f);
    }

    /// <summary> The way a hand strokes at a place by itself, in the place's own two directions along the skin, as a unit. </summary>
    public Vector2 LineOf(int node)
    {
        if (node < 0 || node >= used)
            return Vector2.UnitY;

        var here = Nodes[node];
        var line = new Vector2(Vector3.Dot(here.Line, here.Across), Vector3.Dot(here.Line, here.Along));
        return line.LengthSquared() > 1e-6f ? Vector2.Normalize(line) : Vector2.UnitY;
    }

    /// <summary> How many places a hand may be on. </summary>
    public int Count => used;

    /// <summary> Which of the places a spot is, or -1 when a hand may not be on it. </summary>
    public int IndexOf(SpotState? spot)
    {
        for (var i = 0; i < used; i++)
        {
            if (ReferenceEquals(Nodes[i].Spot, spot))
                return i;
        }

        return -1;
    }

    /// <summary> The place on the other side of the body that is the same part, or -1: the other shoulder, the other buttock. </summary>
    public int Twin(int node)
    {
        if (node < 0 || node >= used || Nodes[node].Side == 0)
            return -1;

        for (var i = 0; i < used; i++)
        {
            if (i != node && Nodes[i].Side == -Nodes[node].Side && Nodes[i].Spot.Setup.Template == Nodes[node].Spot.Setup.Template)
                return i;
        }

        return -1;
    }

    /// <summary> How far along a band a point is, and how far beside it, with how wide the band is there. </summary>
    private void Along(int node, in Band band, Vector2 on, out float along, out Vector2 beside, out float width)
    {
        along = Math.Clamp(Vector2.Dot(on, band.Way), 0f, band.Length);
        beside = on - band.Way * along;
        width = Nodes[node].Radius + (Nodes[band.To].Radius - Nodes[node].Radius) * (along / band.Length);
    }

    /// <summary>
    /// The nearest point to <paramref name="on"/> that is still on allowed skin, counted from the middle of place
    /// <paramref name="node"/>: its own area, the bands to its neighbours, and their areas at the far ends.
    /// <paramref name="over"/> is how far past the edge the point asked for was, the same way counted.
    /// </summary>
    public Vector2 Clamp(int node, Vector2 on, out Vector2 over)
    {
        over = Vector2.Zero;
        if (node < 0 || node >= used || !float.IsFinite(on.X + on.Y))
            return Vector2.Zero;

        var far = on.Length();
        if (far > OnMost)
            on *= OnMost / far;

        // Its own area.
        var radius = Nodes[node].Radius;
        var length = on.Length();
        var best = length > radius ? on * (radius / length) : on;
        var bestOff = Vector2.DistanceSquared(best, on);
        foreach (var band in bands[node])
        {
            Along(node, band, on, out var along, out var beside, out var width);
            var off = beside.Length();
            var inside = off > width ? band.Way * along + beside * (width / off) : on;
            var miss = Vector2.DistanceSquared(inside, on);
            if (miss < bestOff)
                (best, bestOff) = (inside, miss);
        }

        // On a large body a band may run on further than a point can be named from here: toward the place's own
        // middle from anywhere allowed is allowed too, so it is brought in along that line.
        var reached = best.Length();
        if (reached > OnMost)
            best *= OnMost / reached;

        if (far > OnMost)
            on *= far / OnMost;
        over = on - best;
        return best;
    }

    /// <summary>
    /// The point on the skin a place and a distance from its middle name, with the way the skin faces there. The
    /// distance is brought within what is allowed first. Null for a place that is not on the map.
    /// </summary>
    public SkinPoint? At(int node, Vector2 on)
    {
        if (node < 0 || node >= used)
            return null;

        on = Clamp(node, on, out _);
        var here = Nodes[node];
        var flat = here.At + here.Across * on.X + here.Along * on.Y;
        var facingHere = here.Out;
        var far = on.Length();
        var lift = Vector3.Zero;
        if (here.Dome > 0f && far > 1e-6f)
        {
            // Its own area is the cap of a ball: a step along the skin goes round it, and the skin turns with it,
            // as far round as the ball stands out of the body. Past that the way goes on straight, over the body.
            var way = (here.Across * on.X + here.Along * on.Y) / far;
            var most = MathF.Min(here.DomeMost, 1.35f);
            var angle = MathF.Min(far / here.Round, most);
            var (sin, cos) = MathF.SinCos(angle);
            var facing = here.Out * cos + way * sin;
            var onBall = here.At + (facing - here.Out) * here.Round + way * (far - angle * here.Round);
            lift = (onBall - flat) * here.Dome;
            facing = Vector3.Lerp(here.Out, facing, here.Dome);
            facingHere = facing.LengthSquared() > 1e-8f ? Vector3.Normalize(facing) : here.Out;
        }

        if (bands[node].Count == 0)
            return new SkinPoint(flat + lift, facingHere);

        // Each band says where the point is as it sees it; the one the point lies well inside counts alone, and
        // between two of them, or near the place's own middle where all of them are flat, they share.
        var point = Vector3.Zero;
        var normal = Vector3.Zero;
        var total = 0f;
        var free = 1f;
        var keepLift = 1f;
        foreach (var band in bands[node])
        {
            Along(node, band, on, out var along, out var beside, out var width);
            // A band counts in full for a point well inside it and fades toward its edge; right at the edge it still
            // counts a little, so that a point there, with nothing else to say where it is, lies on the band.
            var inside = beside.Length() / MathF.Max(width, 1e-4f);
            var share = 1f - DeformMath.SmoothStep(0.55f, 1f, inside) + 1e-3f * (1f - DeformMath.SmoothStep(1f, 1.1f, inside));
            if (share <= 0f)
                continue;

            free *= 1f - MathF.Min(share, 1f);

            var there = Nodes[band.To];
            var t = along / band.Length;

            // Halfway along a band the point is named from the neighbour instead: by then the ball counts no more.
            keepLift *= 1f - MathF.Min(share, 1f) * DeformMath.SmoothStep(0.25f, 0.5f, t);
            var centre = Curve(band, t, out var tangent);
            tangent = tangent.LengthSquared() > 1e-10f ? Vector3.Normalize(tangent) : Flat(band.To3 - band.From, here.Out);
            var facing = Vector3.Lerp(here.Out, there.Out, DeformMath.SmoothStep(0f, 1f, t));
            facing -= tangent * Vector3.Dot(facing, tangent);
            facing = facing.LengthSquared() > 1e-8f ? Vector3.Normalize(facing) : here.Out;
            var sideways = Vector3.Cross(facing, tangent);

            // Beside the band's middle line, and before its start or past its end, the point lies as flat skin there does.
            var ahead = Vector2.Dot(beside, band.Way);
            var aside = beside.X * -band.Way.Y + beside.Y * band.Way.X;
            point += (centre + tangent * ahead + sideways * aside) * share;
            normal += facing * share;
            total += share;
        }

        // The place's own area is flat where no band has the point, and counts for less toward its edge.
        var within = 1f - DeformMath.SmoothStep(0.75f, 1f, far / MathF.Max(here.Radius, 1e-4f));
        var own = within * free + 1e-6f;
        point += flat * own;
        normal += facingHere * own;
        total += own;
        point /= total;
        normal = normal.LengthSquared() > 1e-8f ? Vector3.Normalize(normal) : here.Out;

        // A round part that was measured is the cap of its ball within its own area, whatever the bands to its
        // neighbours say: near its middle they are flat. Toward the area's edge, and toward the middle of a band to a
        // neighbour, the bands take over again, so the same point named from either end is the same.
        var lifted = within * keepLift;
        if (here.Dome > 0f && lifted > 0f)
        {
            point += lift * lifted;
            var turned = Vector3.Lerp(normal, facingHere, lifted * here.Dome);
            normal = turned.LengthSquared() > 1e-8f ? Vector3.Normalize(turned) : normal;
        }

        return new SkinPoint(point, normal);
    }

    /// <summary>
    /// How a point on the skin moves for a step along it, in the world, per metre of the step: <paramref name="way"/>
    /// is the step in the place's own two directions. Right at the edge of what is allowed, where a step further comes
    /// to nothing, the step back says the same.
    /// </summary>
    public Vector3 Slope(int node, Vector2 on, Vector2 way)
    {
        const float step = 0.01f;
        if (node < 0 || node >= used || way == Vector2.Zero)
            return Vector3.Zero;

        on = Clamp(node, on, out _);
        var here = At(node, on)!.Value.At;
        Clamp(node, on + way * step, out var over);
        if (over.LengthSquared() < 1e-10f)
            return (At(node, on + way * step)!.Value.At - here) / step;

        Clamp(node, on - way * step, out over);
        if (over.LengthSquared() < 1e-10f)
            return (here - At(node, on - way * step)!.Value.At) / step;

        return Nodes[node].Across * way.X + Nodes[node].Along * way.Y;
    }

    /// <summary>
    /// The same point named from the place nearest to it: past the middle of a band, that is the neighbour at its
    /// other end. A point is always named from the nearest place, so what goes to pairs stays short.
    /// </summary>
    public (int Node, Vector2 On) Nearest(int node, Vector2 on)
    {
        if (node < 0 || node >= used)
            return (node, on);

        on = Clamp(node, on, out _);
        var bestOff = float.MaxValue;
        var best = -1;
        for (var i = 0; i < bands[node].Count; i++)
        {
            var band = bands[node][i];
            Along(node, band, on, out var along, out var beside, out var width);
            if (along <= band.Length * 0.5f || beside.Length() > width)
                continue;

            var off = beside.LengthSquared();
            if (off < bestOff)
                (bestOff, best) = (off, i);
        }

        if (best < 0)
            return (node, on);

        // The band seen from its other end: as far from there as is left of it, and on the other hand's side.
        var chosen = bands[node][best];
        var ahead = Vector2.Dot(on, chosen.Way);
        var aside = on.X * -chosen.Way.Y + on.Y * chosen.Way.X;
        foreach (var back in bands[chosen.To])
        {
            if (back.To != node)
                continue;

            var seen = back.Way * (chosen.Length - ahead) + new Vector2(-back.Way.Y, back.Way.X) * -aside;
            return (chosen.To, Clamp(chosen.To, seen, out _));
        }

        return (node, on);
    }
}
