using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Portraits;

namespace Entwine.Windows;

/// <summary> The small round faces on Animations and Overview: somebody as they look, or the first letter of their name while that is not known. With Real bodies off everybody is a letter. </summary>
internal sealed partial class MainWindow
{
    /// <summary> Somebody's face as it was painted last. </summary>
    private sealed class KeptFace
    {
        public FaceSitting? Sits;
        public readonly BodyFigure Figure = new();

        /// <summary> When it was painted, and until when it is left alone after nothing came of it (ImGui's time). </summary>
        public double PaintedAt = double.MinValue, RestsUntil;

        /// <summary> In how many frames it was tried in vain, and the frame it was in sight last. </summary>
        public int Tries, Seen;
    }

    /// <summary> How large a face is painted, whatever size it is shown at: the painter has room for few sizes. </summary>
    private const float FacePainted = 48f;

    /// <summary> Seconds after which one is painted again, as somebody may look different by then; and for how long one is left alone that did not come. </summary>
    private const double FaceAgain = 4.0, FaceRests = 2.0;

    /// <summary> So many are tried in one frame, as only few looks are kept, and each in so many frames; and so many faces are kept before those nobody sees are let go of. </summary>
    private const int FacesAtOnce = 2, FaceTries = 240, MostFaces = 24;

    /// <summary> With more in sight than this they are painted once and not again: their looks would push each other out. </summary>
    private const int MostAgain = 5;

    private readonly Dictionary<string, KeptFace> faces = new(StringComparer.Ordinal);
    private readonly List<string> facesGone = new();
    private (int Frame, int Tried, int InSight) facesNow;
    private int facesBefore;

    /// <summary> Somebody in a ring of this colour; an empty name is nobody. "again": it is painted anew now and then. </summary>
    private void DrawFace(ImDrawListPtr list, Vector2 middle, float radius, string name, Vector4 ink, float scale, bool again = true)
    {
        list.AddCircleFilled(middle, radius, Theme.U32(Vector4.Lerp(Theme.Card, ink, 0.2f)), 32);
        if (name.Length == 0)
            Ui.IconAt(list, FontAwesomeIcon.User, middle, Theme.U32(Theme.Faint), 0.6f * radius / (10f * scale));
        else if (!ShowFace(list, middle, radius, name, 1f, scale, again))
            DrawLetter(list, middle, name, Theme.U32(Vector4.Lerp(ink, Theme.Text, 0.35f)));

        list.AddCircle(middle, radius, Theme.U32(ink), 32, 1.6f * scale);
    }

    /// <summary> The first letter of a name in the middle of its circle, where there is no face to show. </summary>
    private void DrawLetter(ImDrawListPtr list, Vector2 middle, string name, uint ink)
    {
        var letter = phrases.Get(128, name, string.Empty, static (a, _) => a.Length > 0 ? System.Globalization.StringInfo.GetNextTextElement(a).ToUpperInvariant() : "?");
        var size = ImGui.CalcTextSize(letter);
        list.AddText(new Vector2(MathF.Round(middle.X - size.X * 0.5f), MathF.Round(middle.Y - size.Y * 0.5f)), ink, letter);
    }

    /// <summary> Lays somebody's real face in a circle; false while there is none to show. </summary>
    private bool ShowFace(ImDrawListPtr list, Vector2 middle, float radius, string name, float solid, float scale, bool again = true)
    {
        var (min, max) = (middle - new Vector2(radius), middle + new Vector2(radius));
        if (Ui.Unseen || !Config.RealBodies || name.Length == 0 || !ImGui.IsRectVisible(min, max) || plugin.Portraits is not { Works: true } pictures || FaceOf(pictures, name, scale, again) is not (not 0 and var face))
            return false;

        list.AddImageRounded(new ImTextureID(face), min, max, Vector2.Zero, Vector2.One, Theme.U32(Vector4.One, solid), radius);
        return true;
    }

    private nint FaceOf(IBodyPictures pictures, string name, float scale, bool again)
    {
        var (frame, now) = (ImGui.GetFrameCount(), ImGui.GetTime());
        if (facesNow.Frame != frame)
        {
            facesBefore = facesNow.InSight;
            facesNow = (frame, 0, 0);
            DropFaces(pictures, frame);
        }

        if (!faces.TryGetValue(name, out var kept))
            faces[name] = kept = new KeptFace();
        var first = kept.Seen != frame;

        // Come back into sight it is tried anew, for as long as any other.
        if (frame - kept.Seen > 1)
            kept.Tries = 0;
        kept.Seen = frame;
        facesNow.InSight += first ? 1 : 0;
        var due = !kept.Figure.Painted || kept.Figure.Comes || again && facesBefore <= MostAgain && now - kept.PaintedAt > FaceAgain;
        if (first && due && now >= kept.RestsUntil && facesNow.Tried < FacesAtOnce)
        {
            facesNow.Tried++;
            if (PaintFace(pictures, kept, name, scale))
                (kept.PaintedAt, kept.Tries) = (now, 0);
            else if (++kept.Tries > FaceTries)
                (kept.Tries, kept.RestsUntil) = (0, now + FaceRests);
        }

        return pictures.Shown(kept.Figure);
    }

    private bool PaintFace(IBodyPictures pictures, KeptFace kept, string name, float scale)
    {
        if (plugin.Animations?.BodyFor(name) is not { } body || (kept.Sits = FaceSitting.Of(kept.Sits, name, body)) is not { } sits)
            return false;
        return pictures.Paint(kept.Figure, sits, new Vector2(MathF.Floor(FacePainted * scale)), new BodyLight(Theme.Muted, Theme.Muted, Theme.Raised, Theme.Raised, 0));
    }

    /// <summary> Lets go of faces nobody saw for a while, once there are many. </summary>
    private void DropFaces(IBodyPictures pictures, int frame)
    {
        if (faces.Count <= MostFaces)
            return;
        foreach (var (name, face) in faces)
        {
            if (frame - face.Seen > 60)
                facesGone.Add(name);
        }

        foreach (var name in facesGone)
        {
            pictures.Drop(faces[name].Figure);
            faces.Remove(name);
        }

        facesGone.Clear();
    }
}
