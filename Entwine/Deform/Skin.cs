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

    /// <summary> A round part whose roundness was measured (<see cref="SpotState.Round"/>). </summary>
    public float Round, Dome;

    /// <summary> How far round that ball its area goes before the body it is part of begins, as an angle from its top in radians. </summary>
    public float DomeMost;
}

/// <summary> A point on the skin, worked out from a place and how far from its middle. </summary>
internal readonly record struct SkinPoint(Vector3 At, Vector3 Out);

/// <summary> The skin of one body as far as its owner allows a hand on it, worked out from the places alone: there is no mesh to ask. </summary>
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
        PartTemplates.Lips => 0.035f,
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
        PartTemplates.LowerLegs => 0.09f,
        PartTemplates.Feet => 0.05f,
        PartTemplates.Shaft => 0.06f,
        PartTemplates.Balls => 0.045f,
        _ => 0.08f,
    };

    /// <summary> True when two ready-made places lie next to each other on a body, so that a hand can slide from the one to the other over skin. </summary>
    public static bool NextTo(string a, string b, bool sameSide)
    {
        if (string.CompareOrdinal(a, b) > 0)
            (a, b) = (b, a);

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
            (PartTemplates.Balls, PartTemplates.Crotch) => true,
            (PartTemplates.Balls, PartTemplates.InnerThighs) => true,
            (PartTemplates.Crotch, PartTemplates.InnerThighs) => true,
            (PartTemplates.InnerThighs, PartTemplates.Thighs) => sameSide,
            (PartTemplates.LowerLegs, PartTemplates.Thighs) => sameSide,
            (PartTemplates.InnerThighs, PartTemplates.LowerLegs) => sameSide,
            (PartTemplates.Feet, PartTemplates.LowerLegs) => sameSide,
            (PartTemplates.Ears, PartTemplates.Head) => true,
            (PartTemplates.Cheeks, PartTemplates.Head) => true,
            (PartTemplates.Cheeks, PartTemplates.Nose) => true,
            (PartTemplates.Cheeks, PartTemplates.Lips) => true,
            (PartTemplates.Lips, PartTemplates.Nose) => true,
            (PartTemplates.Cheeks, PartTemplates.Ears) => sameSide,
            _ => false,
        };
    }

    /// <summary> Works the map out anew from a body's places: those found on it this frame that a hand may be on for what it is about to do. </summary>
    public void Build(IReadOnlyList<SpotState> spots, Func<SpotState, bool> allowed) => Build(spots, allowed, hold: false, adult: false);

    /// <summary> The same for what a hand does in the game, every frame of an act, so without anything made anew for the asking. </summary>
    public void Build(List<SpotState> spots, bool hold, bool adult, bool stranger = false) => Build(spots, null, hold, adult, stranger: stranger);

    /// <summary> The same for a body's own hands on it: every place found on it but those on an arm (<see cref="SpotState.OnArm"/>), whatever others are allowed. </summary>
    public void BuildOwn(List<SpotState> spots, bool adult) => Build(spots, null, hold: false, adult, own: true);

    private void Build(IReadOnlyList<SpotState> spots, Func<SpotState, bool>? allowed, bool hold, bool adult, bool own = false, bool stranger = false)
    {
        Nodes.Clear();
        used = 0;
        var scale = 1f;

        for (var i = 0; i < spots.Count; i++)
        {
            var spot = spots[i];
            if (stranger && !ClosenessRules.ForStrangers(spot.Setup.Template))
                continue;
            if (!spot.Found || !(allowed != null ? allowed(spot) : (own ? !spot.OnArm : hold ? spot.Setup.Grab : spot.Setup.Pet) && (adult || !spot.Adult)))
                continue;

            scale = spot.Scale > 1e-3f && float.IsFinite(spot.Scale) ? spot.Scale : 1f;
            LinkEngine.SkinFrame(spot, out var across, out var along);
            var side = SoftParts.SideOf(spot.Setup);
            var line = spot.LineWorld - spot.WorldOut * Vector3.Dot(spot.LineWorld, spot.WorldOut);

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

    /// <summary> The nearest point to <paramref name="on"/> that is still on allowed skin, counted from the middle of place <paramref name="node"/>. </summary>
    public Vector2 Clamp(int node, Vector2 on, out Vector2 over)
    {
        over = Vector2.Zero;
        if (node < 0 || node >= used || !float.IsFinite(on.X + on.Y))
            return Vector2.Zero;

        var far = on.Length();
        if (far > OnMost)
            on *= OnMost / far;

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

        var reached = best.Length();
        if (reached > OnMost)
            best *= OnMost / reached;

        if (far > OnMost)
            on *= far / OnMost;
        over = on - best;
        return best;
    }

    /// <summary> How far a place has to stand out round as a ball before a hand no longer fits between it and its twin: not below the first, fully from the second, in metres. </summary>
    public const float BetweenFrom = 0.01f, BetweenAll = 0.03f;

    /// <summary> How much room a hand keeps to the middle between a place and its twin, on top of half its width, in metres. </summary>
    public const float BetweenGap = 0.015f;

    /// <summary> Where on a place a hand this wide goes when asked for <paramref name="on"/>: no nearer the middle between the place and its twin than the hand fits, where the place stands out round or the other hand is on the twin. </summary>
    public Vector2 ForHand(int node, Vector2 on, float width, bool both)
    {
        var twin = Twin(node);
        if (twin < 0 || !(width > 0f))
            return on;

        var here = Nodes[node];
        var share = both ? 1f : here.Dome > 0f ? DeformMath.SmoothStep(BetweenFrom, BetweenAll, here.Spot.Rise) : 0f;
        var across = here.At - Nodes[twin].At;
        if (share <= 0f || across.LengthSquared() < 1e-8f)
            return on;

        across = Vector3.Normalize(across);
        var middle = (here.At + Nodes[twin].At) * 0.5f;
        var least = (width * 0.5f + BetweenGap) * share;
        on = Clamp(node, on, out _);
        for (var k = 0; k < 4; k++)
        {
            if (At(node, on) is not { } point)
                break;

            var missing = least - Vector3.Dot(point.At - middle, across);
            if (missing <= 0.0005f)
                break;

            var slope = new Vector2(Vector3.Dot(Slope(node, on, Vector2.UnitX), across), Vector3.Dot(Slope(node, on, Vector2.UnitY), across));
            var steep = slope.LengthSquared();
            if (steep < 0.01f)
                break;

            on = Clamp(node, on + slope * (missing / steep), out _);
        }

        return on;
    }

    /// <summary> The point on the skin a place and a distance from its middle name, with the way the skin faces there. </summary>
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

        var point = Vector3.Zero;
        var normal = Vector3.Zero;
        var total = 0f;
        var free = 1f;
        var keepLift = 1f;
        foreach (var band in bands[node])
        {
            Along(node, band, on, out var along, out var beside, out var width);
            var inside = beside.Length() / MathF.Max(width, 1e-4f);
            var share = 1f - DeformMath.SmoothStep(0.55f, 1f, inside) + 1e-3f * (1f - DeformMath.SmoothStep(1f, 1.1f, inside));
            if (share <= 0f)
                continue;

            free *= 1f - MathF.Min(share, 1f);

            var there = Nodes[band.To];
            var t = along / band.Length;

            keepLift *= 1f - MathF.Min(share, 1f) * DeformMath.SmoothStep(0.25f, 0.5f, t);
            var centre = Curve(band, t, out var tangent);
            tangent = tangent.LengthSquared() > 1e-10f ? Vector3.Normalize(tangent) : Flat(band.To3 - band.From, here.Out);
            var facing = Vector3.Lerp(here.Out, there.Out, DeformMath.SmoothStep(0f, 1f, t));
            facing -= tangent * Vector3.Dot(facing, tangent);
            facing = facing.LengthSquared() > 1e-8f ? Vector3.Normalize(facing) : here.Out;
            var sideways = Vector3.Cross(facing, tangent);

            var ahead = Vector2.Dot(beside, band.Way);
            var aside = beside.X * -band.Way.Y + beside.Y * band.Way.X;
            point += (centre + tangent * ahead + sideways * aside) * share;
            normal += facing * share;
            total += share;
        }

        var within = 1f - DeformMath.SmoothStep(0.75f, 1f, far / MathF.Max(here.Radius, 1e-4f));
        var own = within * free + 1e-6f;
        point += flat * own;
        normal += facingHere * own;
        total += own;
        point /= total;
        normal = normal.LengthSquared() > 1e-8f ? Vector3.Normalize(normal) : here.Out;

        var lifted = within * keepLift;
        if (here.Dome > 0f && lifted > 0f)
        {
            point += lift * lifted;
            var turned = Vector3.Lerp(normal, facingHere, lifted * here.Dome);
            normal = turned.LengthSquared() > 1e-8f ? Vector3.Normalize(turned) : normal;
        }

        return new SkinPoint(point, normal);
    }

    /// <summary> How a point on the skin moves for a step along it, in the world, per metre of the step: <paramref name="way"/> is the step in the place's own two directions. </summary>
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

    /// <summary> From a point on a place on along the skin toward one in the world, as near that as the skin goes, still named from the same place. </summary>
    public Vector2 Toward(int node, Vector2 on, Vector3 point)
    {
        for (var round = 0; round < 4 && At(node, on) is { } skin; round++)
        {
            var (across, along) = (Slope(node, on, Vector2.UnitX), Slope(node, on, Vector2.UnitY));
            var step = new Vector2(Vector3.Dot(point - skin.At, across) / MathF.Max(across.LengthSquared(), 0.05f), Vector3.Dot(point - skin.At, along) / MathF.Max(along.LengthSquared(), 0.05f));
            if (step.Length() is var far and > 0.06f)
                step *= 0.06f / far;
            if (!(step.LengthSquared() > 1e-7f))
                break;
            on = Clamp(node, on + step, out _);
        }

        return on;
    }

    /// <summary> The point of the skin nearest to one in the world: the place it is named from, and where on it. False with no skin there. </summary>
    public bool NearestTo(Vector3 point, out int node, out Vector2 on)
    {
        (node, on) = (-1, Vector2.Zero);
        const int Starts = 3, Rounds = 5;
        Span<int> tried = stackalloc int[Starts];
        var best = float.MaxValue;
        for (var i = 0; i < Starts; i++)
        {
            var (start, off) = (-1, float.MaxValue);
            for (var n = 0; n < used; n++)
            {
                var away = Vector3.Distance(Nodes[n].At, point) - Nodes[n].Radius;
                if (!Nodes[n].Spot.IsShaft && away < off && !tried[..i].Contains(n))
                    (start, off) = (n, away);
            }

            if (start < 0)
                break;

            tried[i] = start;
            var (at, there) = (start, Vector2.Zero);
            for (var round = 0; round < Rounds && At(at, there) is { } skin; round++)
            {
                var gone = Vector3.Distance(skin.At, point);
                if (gone < best)
                    (best, node, on) = (gone, at, there);

                // As far along the skin as the point is from here, seen flat.
                var (across, along) = (Slope(at, there, Vector2.UnitX), Slope(at, there, Vector2.UnitY));
                var step = new Vector2(Vector3.Dot(point - skin.At, across) / MathF.Max(across.LengthSquared(), 0.05f), Vector3.Dot(point - skin.At, along) / MathF.Max(along.LengthSquared(), 0.05f));
                if (step.Length() is var far and > 0.12f)
                    step *= 0.12f / far;
                if (!(step.LengthSquared() > 1e-7f))
                    break;
                (at, there) = Nearest(at, Clamp(at, there + step, out _));
                if (Nodes[at].Spot.IsShaft)
                    break;
            }
        }

        return node >= 0;
    }

    /// <summary> The same point named from the place nearest to it: past the middle of a band, that is the neighbour at its other end. </summary>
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
