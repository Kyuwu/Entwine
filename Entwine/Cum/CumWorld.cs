using System.Numerics;

namespace Entwine.Cum;

/// <summary> One body as the cum sees it this frame. "Key" is who it is and never changes; pieces follow a body by it.
/// "Reach" is how far its skin goes from Root (m); "Size" is how big it is drawn. </summary>
internal readonly record struct CumBody(ulong Key, Vector3 Root, float Reach, float Size);

/// <summary> One opening this frame: its middle (At), the way out (Out), where drips hang (Low) and where it leaks (Leak).
/// "Depth" is how deep a penis is in (m); "By" is whose: Other for something else, 0 for unknown. </summary>
internal readonly record struct CumOpening(Vector3 At, Vector3 Out, Vector3 Low, float Depth, Vector3 Leak, ulong By = 0)
{
    /// <summary> In it is something that is no body's penis here (a finger, a tongue, a toy). </summary>
    public const ulong Other = ulong.MaxValue;
}

/// <summary> All the simulation knows of bodies and the floor; its only link to the game.
/// Bodies are numbered 0 to Bodies - 1 each frame; skin points by their number in that body's skin. </summary>
internal interface ICumWorld
{
    int Bodies { get; }

    CumBody BodyAt(int body);

    /// <summary> Whether cum from <paramref name="shooter"/> may land on this body (its own, a partner's, an agreed pair's; never a Lalafell). </summary>
    bool Takes(int body, ulong shooter);

    /// <summary> How far a shooter's cum may go on a body where it may land at all: less than anywhere is not on its face, less than inside fills nothing. </summary>
    Pairing.PairCum UpTo(int body, ulong shooter);

    /// <summary> True for a skin point of the face or anything else of the head. </summary>
    bool OnFace(int body, int point);

    /// <summary> Takes the body's bones as they are this frame, so single points can be placed (cheap); false without a skin. </summary>
    bool BeginSkin(int body);

    /// <summary> Places every skin point and sorts them by where they are, for <see cref="Hit"/> and <see cref="Nearest"/> (dearer: only near something flying). </summary>
    bool PoseSkin(int body);

    /// <summary> The first skin point a piece hits on its way from one place to another; -1 for none.
    /// Passes through skin the shooter's cum does not stay on. </summary>
    int Hit(int body, Vector3 from, Vector3 to, float radius, ulong shooter, out float along);

    bool PointAt(int body, int point, out Vector3 at, out Vector3 normal);

    /// <summary> The point nearest a place within a distance, whose skin faces about the way given; -1 for none. </summary>
    int Nearest(int body, Vector3 at, float within, Vector3 facing);

    /// <summary> As <see cref="Nearest"/>, among the points cum from <paramref name="shooter"/> stays on (<see cref="Excluded"/>). </summary>
    int NearestFor(int body, Vector3 at, float within, Vector3 facing, ulong shooter);

    /// <summary> How deep a place is under the skin near it, at most "deepest"; 0 when it is not under. Call PoseSkin first.
    /// Ignores the tongue, skin cum does not stay on, and the far side of a thin part. </summary>
    float Under(int body, Vector3 at, Vector3 facing, float deepest, int own, ulong shooter);

    /// <summary> A point next to this one on the skin (its nearest), which tells how the skin turns there; -1 for none. </summary>
    int Beside(int body, int point);

    /// <summary> From a point over its neighbours toward a place: the point the walk comes to. </summary>
    int Toward(int body, int point, Vector3 target);

    /// <summary> True for skin this cum does not stay on: hair, tails, the shooter's own penis and balls, and a face it may not go on.
    /// Cum passes through it to the skin behind; on such a face it is gone. </summary>
    bool Excluded(int body, int point, ulong shooter);

    /// <summary> Goes up when the body's skin is read anew (an outfit or a body mod changed): points of the old one mean nothing on it. </summary>
    int SkinVersion(int body);

    /// <summary> Where a point lies with the body at rest, and a key for the bone that carries most of it, the same on every read of the skin. </summary>
    bool RestOf(int body, int point, out Vector3 rest, out int bone);

    /// <summary> On the body's skin now: the point nearest a place at rest within a distance, one on the same bone first; -1 for none. </summary>
    int NearestAtRest(int body, Vector3 rest, int bone, float within);

    /// <summary> The floor's height under a place; NaN for none. </summary>
    float FloorUnder(Vector3 at);

    /// <summary> The tip of the body's penis and the way it points, this frame. </summary>
    bool TipOf(int body, out Vector3 at, out Vector3 way);

    /// <summary> One of the body's openings (0 vagina, 1 anus, 2 mouth), this frame. </summary>
    bool OpeningOf(int body, int socket, out CumOpening opening);

    /// <summary> Where one of the body's eyes is (0 left, 1 right). </summary>
    bool EyeAt(int body, int side, out Vector3 at);
}
