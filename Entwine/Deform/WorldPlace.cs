using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Where a hand or foot is put on a thing in the world: the point, the way the surface faces there (toward the camera that found it), and the way the
/// fingers or toes lie along it. Once a limb has taken it, also where its body stood, how it was turned and in which zone. No game types. </summary>
internal sealed record WorldPlace(Vector3 Point, Vector3 Normal, Vector3 Along)
{
    /// <summary> How far the body may walk off, in metres, and turn, in degrees, before a limb on a thing lets go by itself. </summary>
    public const float WalkMost = 0.06f, TurnMost = 25f;

    /// <summary> Why a limb on a thing lets go for good: whoever keeps asking for it stops. </summary>
    public const string WalkedOff = "walked off", TurnedAway = "turned away", ZoneChanged = "the zone changed";

    /// <summary> Where the body's root stood, how it was turned and which zone it was in when the first of its limbs took a thing; known once <see cref="Placed"/>. </summary>
    public Vector3 Stood { get; init; }
    public Quaternion Turn { get; init; } = Quaternion.Identity;
    public uint Zone { get; init; }
    public bool Placed { get; init; }

    /// <summary> What stands behind it, as the wall behind a bench: the body's head keeps off it. </summary>
    public WallBehind Wall { get; init; }

    /// <summary> How far something flat goes on from the place toward the body before it ends, in metres (see WorldSpot.Edge). </summary>
    public float Edge { get; init; }

    /// <summary> A pair's plugin told of this place, for that pair's own limb: their screen judges walking off, turning, the zone and reach, and lets go there. </summary>
    public bool Told { get; init; }

    /// <summary> A wish for the way along that keeps less than this share of itself once laid into the surface says too little. </summary>
    private const float SteepShare = 0.2f;

    /// <summary> True for a reason that ends a limb on a thing for good. </summary>
    public static bool Final(string? why) => why is WalkedOff or TurnedAway or ZoneChanged;

    /// <summary> Every number a number, and the facing of length one. </summary>
    public bool IsFinite => Finite(Point) && Finite(Normal) && Finite(Along) && MathF.Abs(Normal.Length() - 1f) < 0.01f;

    /// <summary> The surface in one word: floor, slope, wall or underside; once a body has taken it, also a surface, as a table's top. </summary>
    public string Kind => new WorldSpot(Point, Normal, 0f, 0UL, false).Kind is var kind && kind == "floor" && Placed && Point.Y > Stood.Y + TopFrom ? "surface" : kind;

    /// <summary> Something flat this far above where the body stands is a table or a bench, not the floor, in metres. </summary>
    private const float TopFrom = 0.2f;

    /// <summary> The same place, its body standing there now, turned so, in that zone. </summary>
    public WorldPlace PlacedAt(Vector3 stood, Quaternion turn, uint zone)
        => this with { Stood = stood, Turn = Quaternion.Normalize(turn), Zone = zone, Placed = true };

    /// <summary> The same place, its body's stand taken from another place the same body holds, so all its limbs on things let go together. </summary>
    public WorldPlace StoodAs(WorldPlace other) => this with { Stood = other.Stood, Turn = other.Turn, Zone = other.Zone, Placed = true };

    /// <summary> Two surfaces that face as much the same way as this, as a cosine, are one for the way the fingers go: they keep it. </summary>
    private const float SameFacing = 0.85f;

    /// <summary> The place moved to where the mouse has it now; where its body stood stays. The way along is laid into the new surface; round a corner, as from a wall to a table's top,
    /// it is the body's own front, as the old way says nothing there. </summary>
    public WorldPlace MovedTo(WorldPlace asked)
    {
        if (ReferenceEquals(asked, this) || (asked.Point == Point && asked.Normal == Normal && asked.Wall == Wall && asked.Edge == Edge && (asked.Along == Vector3.Zero || asked.Along == Along)))
            return this;

        var front = Placed ? Vector3.Transform(Vector3.UnitZ, Turn) : Along;
        var wanted = asked.Along != Vector3.Zero ? asked.Along : Vector3.Dot(asked.Normal, Normal) > SameFacing ? Along : front;
        return this with { Point = asked.Point, Normal = asked.Normal, Along = Laid(asked.Normal, wanted, front), Wall = asked.Wall, Edge = asked.Edge };
    }

    /// <summary> Why a limb on this place lets go now that its body stands at <paramref name="stood"/>, turned so, in that zone; null while it stays.
    /// A place no limb has taken yet always stays. </summary>
    public string? Left(uint zone, Vector3 stood, Quaternion turn)
    {
        if (!Placed)
            return null;
        if (zone != Zone)
            return ZoneChanged;
        if (!(Vector3.Distance(stood, Stood) <= WalkMost))
            return WalkedOff;

        return Apart(turn, Turn) <= TurnMost ? null : TurnedAway;
    }

    /// <summary> How far two turns are from each other, in degrees; no number for one that is none. </summary>
    public static float Apart(Quaternion a, Quaternion b)
        => 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a), Quaternion.Normalize(b))), 0f, 1f)) / DeformMath.RadiansPerDegree;

    /// <summary> The place in its body's own terms, from where it stood and as it faced when it was taken: the point, the facing and the way along. </summary>
    public (Vector3 Point, Vector3 Normal, Vector3 Along) Own() => From(Stood, Turn);

    /// <summary> The place in its body's own terms from a root standing at <paramref name="root"/>, turned so: what a pair is told, from where the body
    /// stands now, as it may still turn a little from <see cref="Turn"/>. </summary>
    public (Vector3 Point, Vector3 Normal, Vector3 Along) From(Vector3 root, Quaternion turn)
    {
        var back = Quaternion.Conjugate(Quaternion.Normalize(turn));
        return (Vector3.Transform(Point - root, back), Vector3.Transform(Normal, back), Vector3.Transform(Along, back));
    }

    /// <summary> This place gone part of the way toward another, as a pair's limb follows their word: the facing and the way along turned, of length one;
    /// one turned right round goes there at once. Where its body stood stays as the other has it. </summary>
    public WorldPlace EasedTo(WorldPlace target, float share)
    {
        share = Math.Clamp(float.IsFinite(share) ? share : 1f, 0f, 1f);
        var normal = Mix(Normal, target.Normal, share);
        var along = target.Along == Vector3.Zero || Along == Vector3.Zero ? target.Along : Mix(Along, target.Along, share);
        return target with { Point = Vector3.Lerp(Point, target.Point, share), Normal = normal, Along = along };
    }

    private static Vector3 Mix(Vector3 from, Vector3 to, float share)
    {
        var mixed = Vector3.Lerp(from, to, share);
        return Vector3.Dot(from, to) > 0f && mixed.LengthSquared() > 1e-6f ? Vector3.Normalize(mixed) : to;
    }

    /// <summary> A place a pair told in their body's own terms, put back in the world from where that body's root stands here, turned so; no limb has taken it yet. </summary>
    public static WorldPlace FromOwn(Vector3 root, Quaternion turn, Vector3 point, Vector3 normal, Vector3 along)
    {
        turn = Quaternion.Normalize(turn);
        return new WorldPlace(root + Vector3.Transform(point, turn), Vector3.Transform(normal, turn), Vector3.Transform(along, turn)) { Told = true };
    }

    /// <summary> The way along a surface nearest <paramref name="wanted"/>, of length one; where that stands too steeply on the surface to say, nearest
    /// <paramref name="otherwise"/>; where that says nothing either, up the surface (or ahead on a floor). </summary>
    public static Vector3 Laid(Vector3 normal, Vector3 wanted, Vector3 otherwise)
    {
        if (!Flat(normal, wanted))
            wanted = Flat(normal, otherwise) ? otherwise : Vector3.Zero;

        WorldProbe.Lay(normal, wanted, out var along, out _);
        return along;
    }

    /// <summary> True when a way keeps enough of itself laid into the surface to say which way along it goes. </summary>
    private static bool Flat(Vector3 normal, Vector3 way)
    {
        if (!Finite(way))
            return false;

        var flat = way - normal * Vector3.Dot(way, normal);
        return flat.LengthSquared() > MathF.Max(SteepShare * SteepShare * way.LengthSquared(), 1e-10f);
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
