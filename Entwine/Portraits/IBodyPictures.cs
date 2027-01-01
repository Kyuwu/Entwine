using System;
using System.Numerics;

namespace Entwine.Portraits;

/// <summary> How a picture is lit: the colours of the user's part and of the other's, and of what they sit on; which of them the user is; how bright all of it is, and how much the other one is there.
/// "Ground" is the colour it lies on, and "Here" how much the user is there. </summary>
internal readonly record struct BodyLight(Vector4 Mine, Vector4 Others, Vector4 Seat, Vector4 Ground, int Me, float Lit = 1f, float There = 1f, float Here = 1f);

/// <summary> A place in a window where people are shown as themselves: its picture, which is painted again as they move. </summary>
internal sealed class BodyFigure
{
    internal BodyPicture? Picture;

    /// <summary> How much of them has come, 0 to 1: they come up softly where bones were. </summary>
    internal float Come;

    /// <summary> When it was painted last, in milliseconds. </summary>
    internal long PaintedAt;

    /// <summary> There is a picture of them to show. </summary>
    public bool Painted { get; internal set; }

    /// <summary> They are still coming up. </summary>
    public bool Comes => Painted && Come < 1f;
}

/// <summary> Shows the people of the previews as themselves instead of as bones. There is none where the game's graphics card is not there: in the offline pictures and on the website. </summary>
internal interface IBodyPictures
{
    /// <summary> Nothing went wrong so far. </summary>
    bool Works { get; }

    /// <summary> Paints them as they are at a moment of their movement. False while nobody of them can be shown as themselves: then it is for the bones. </summary>
    bool Paint(BodyFigure figure, BodyScene scene, Vector2 room, float scale, float time, in BodyLight light);

    /// <summary> The same for two who were put there by hand, seen from a place of their own. </summary>
    bool Paint(BodyFigure figure, PairSitting two, in BodyCamera camera, Vector2 room, in BodyLight light);

    /// <summary> And for somebody's face alone. </summary>
    bool Paint(BodyFigure figure, FaceSitting one, Vector2 room, in BodyLight light);

    /// <summary> What the window draws for it, 0 for nothing. </summary>
    nint Shown(BodyFigure figure);

    /// <summary> Nobody shows this one any more. </summary>
    void Drop(BodyFigure figure);
}
