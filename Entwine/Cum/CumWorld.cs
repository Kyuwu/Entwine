using System.Numerics;

namespace Entwine.Cum;

/// <summary>
/// One body as the cum sees it this frame. <paramref name="Key"/>: who it is, the same from frame to frame (the scene key), never 0; pieces follow a body by
/// it. <paramref name="Root"/>, <paramref name="Reach"/>: where it stands and how far from there its skin reaches at most (m). <paramref name="Size"/>: how big
/// it is drawn (1 usual), for how near an eye counts.
/// </summary>
internal readonly record struct CumBody(ulong Key, Vector3 Root, float Reach, float Size);

/// <summary>
/// An opening as the cum sees it this frame: its middle on the skin (<paramref name="At"/>) and the way out of the body there (<paramref name="Out"/>), the
/// lowest point of its rim where drips hang from (<paramref name="Low"/>), how deep a penis is in it (<paramref name="Depth"/>, m; 0 when nothing is), and
/// where it leaks while a penis is in (<paramref name="Leak"/>). A mouth: the front of the lower lip, the face's front, the chin's lowest point, the lower
/// corner of the lips. <paramref name="By"/>: whose penis is in it (its body's key), <see cref="Other"/> for something else, 0 when not known.
/// </summary>
internal readonly record struct CumOpening(Vector3 At, Vector3 Out, Vector3 Low, float Depth, Vector3 Leak, ulong By = 0)
{
    /// <summary> In it is something that is no body's penis here (a finger, a tongue, a toy). </summary>
    public const ulong Other = ulong.MaxValue;
}

/// <summary>
/// Everything the cum knows of the bodies and the place: the only way from the simulation to the game, so it can run offline. Bodies are asked for by their
/// place in this frame's list, always 0 to <see cref="Bodies"/> - 1 (one not in the list is never asked about); skin points by their number in that body's
/// whole skin.
/// </summary>
internal interface ICumWorld
{
    int Bodies { get; }

    CumBody BodyAt(int body);

    /// <summary> Whether cum from <paramref name="shooter"/> may land on this body (its own, a partner's, an agreed pair's; never a Lalafell). </summary>
    bool Takes(int body, ulong shooter);

    /// <summary> Takes the body's bones as they are this frame, so single points can be placed (cheap); false without a skin. </summary>
    bool BeginSkin(int body);

    /// <summary> Places every skin point and sorts them by where they are, for <see cref="Hit"/> and <see cref="Nearest"/> (dearer: only near something flying). </summary>
    bool PoseSkin(int body);

    /// <summary>
    /// The first skin point a piece of this size from <paramref name="shooter"/> meets going from one place to another, from outside, going through skin its
    /// cum does not stay on (<see cref="Excluded"/>); -1 for none.
    /// </summary>
    int Hit(int body, Vector3 from, Vector3 to, float radius, ulong shooter, out float along);

    bool PointAt(int body, int point, out Vector3 at, out Vector3 normal);

    /// <summary> The point nearest a place within a distance, whose skin faces about the way given; -1 for none. </summary>
    int Nearest(int body, Vector3 at, float within, Vector3 facing);

    /// <summary> As <see cref="Nearest"/>, among the points cum from <paramref name="shooter"/> stays on (<see cref="Excluded"/>). </summary>
    int NearestFor(int body, Vector3 at, float within, Vector3 facing, ulong shooter);

    /// <summary>
    /// How deep a place lies under the skin about it (up to <paramref name="deepest"/>), skin cum from <paramref name="shooter"/> does not stay on and the
    /// tongue left out, and skin facing away from <paramref name="facing"/> on the part of <paramref name="own"/> (the far side of a thin part); 0 for none.
    /// Only once the skin is posed (<see cref="PoseSkin"/>).
    /// </summary>
    float Under(int body, Vector3 at, Vector3 facing, float deepest, int own, ulong shooter);

    /// <summary> A point next to this one on the skin (its nearest), which tells how the skin turns there; -1 for none. </summary>
    int Beside(int body, int point);

    /// <summary> From a point over its neighbours toward a place: the point the walk comes to. </summary>
    int Toward(int body, int point, Vector3 target);

    /// <summary>
    /// Skin cum from <paramref name="shooter"/> does not stay on: hair and a tail on anyone, and the shooter's own penis and balls (cum lands on another's).
    /// What meets it goes on through, to the skin past it.
    /// </summary>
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
