using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Portraits;

namespace Entwine.Windows;

/// <summary> The people of the animations' pictures as themselves, in the place of the figures of bones. </summary>
internal sealed partial class MainWindow
{
    /// <summary> Shows them in a place, painted again when it is time for that ("due"). False while they cannot be shown: then the bones are. </summary>
    private static bool DrawThemselves(ImDrawListPtr list, IBodyPictures? pictures, BodyFigure figure, BodyScene? scene, Vector2 min, Vector2 room, bool due, float time, in BodyLight light, float scale)
    {
        if (pictures == null)
            return false;
        if (scene == null)
        {
            if (figure.Painted)
                pictures.Drop(figure);
            return false;
        }

        room = new Vector2(MathF.Floor(room.X), MathF.Floor(room.Y));
        if ((due || !figure.Painted) && !pictures.Paint(figure, scene, room, scale, time, light))
        {
            pictures.Drop(figure);
            return false;
        }

        if (pictures.Shown(figure) is not (not 0 and var shown))
            return false;

        list.AddImage(new ImTextureID(shown), min, min + room, Vector2.Zero, Vector2.One, Theme.U32(new Vector4(1f, 1f, 1f, light.Lit)));
        return true;
    }

    /// <summary> Who is to be shown, and how they move; null for bones, also where nobody could be painted. </summary>
    private static BodyScene? Themselves(IBodyPictures? pictures, Anims.IAnimStage stage, Anims.AnimPicture picture, string who) => pictures is { Works: true } ? stage.Themselves(picture, who) : null;

    /// <summary> How those of an animation are lit: the giver's colour and the receiver's, and the seat as quiet as under the bones. </summary>
    private static BodyLight Lights(bool gives, int mine, bool alone, float lit, float there)
        => new(Ui.RoleColour(gives ? 1 : 2), alone ? Theme.Muted : Ui.RoleColour(gives ? 2 : 1), Vector4.Lerp(Theme.Card, Vector4.Lerp(Theme.Muted, Theme.Blue, 0.2f), 0.55f), Theme.Card, mine, lit, there);
}
