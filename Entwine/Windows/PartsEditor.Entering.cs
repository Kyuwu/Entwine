using System;
using Entwine.Deform;

namespace Entwine.Windows;

// What a body does by itself as something goes in (Deform/Entering.cs): a socket's own switches, and whether the
// body reacts at all.
internal sealed partial class PartsEditor
{
    /// <summary> A socket's switches for opening by itself, bulging and jiggling at the base. </summary>
    private void DrawSocketFeel(SocketSetup socket)
    {
        var mouth = socket.Template == PartTemplates.Mouth;
        if (PartTemplates.Find(socket.Template) is { Kind: PartKind.Socket })
        {
            var open = socket.AutoOpen;
            if (Ui.LabeledSwitch("Opens by itself", ref open, mouth
                    ? "The jaw drops as something comes in, and closes slowly after. Off: open the mouth yourself."
                    : "Opens a little as something comes close, by its thickness once in, and closes slowly after."))
            {
                socket.AutoOpen = open;
                Config.Save();
            }
        }

        var bulge = socket.Bulge;
        if (Ui.LabeledSwitch("Bulge", ref bulge, mouth ? "The throat bulges where the tip is." : "The belly bulges where the tip is."))
        {
            socket.Bulge = bulge;
            Config.Save();
        }

        if (socket.Bulge)
        {
            Slider("Bulge size", socket.BulgeSize * 100f, 0f, CharacterSetup.MaxBulgeSize * 100f, "%.0f %%", v => socket.BulgeSize = v / 100f,
                "A thicker plug bulges more.");
        }

        var impacts = socket.Impacts;
        if (Ui.LabeledSwitch("Jiggle at the base", ref impacts, "When a plug meets the body at speed, the body jiggles. How soft sets how much."))
        {
            socket.Impacts = impacts;
            Config.Save();
        }
    }

    /// <summary> Whether the body moves by itself while something is in it, and how much. Under the parts. </summary>
    private void DrawReacts(CharacterSetup setup)
    {
        Ui.RowLine();
        var reacts = setup.Reacts;
        if (Ui.SwitchRow("Reacts to being entered", "Back, head, hips and toes move a little while something is in. Lightly while its own plug is in.", ref reacts))
        {
            setup.Reacts = reacts;
            Config.Save();
        }

        if (!setup.Reacts)
            return;

        var strength = setup.ReactStrength * 100f;
        if (Ui.SliderRow("How much", "100 % is usual.", ref strength, 0f, CharacterSetup.MaxReactStrength * 100f, "%.0f %%", out var done))
            setup.ReactStrength = Math.Clamp(strength / 100f, 0f, CharacterSetup.MaxReactStrength);
        if (done)
            Config.Save();
    }
}
