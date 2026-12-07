using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

// The Intimate card: everything about being entered and entering for one character, in one place (Deform/Entering.cs,
// SocketReactions.cs, Intimate.cs). Only with adult content on, and for a body that may take part in it. What its
// sockets do by themselves is switched here for all of its sockets at once; how far each opens stays with the socket.
internal sealed partial class PartsEditor
{
    private static readonly string[] FaceChoices = BuildFaceChoices();

    private static string[] BuildFaceChoices()
    {
        var choices = new string[Expressions.All.Length + 1];
        choices[0] = "None";
        for (var i = 0; i < Expressions.All.Length; i++)
            choices[i + 1] = Expressions.All[i].Label;
        return choices;
    }

    /// <summary> True when the Intimate card is shown for this character: adult content on, and a body that takes part in it (or one not here to tell). </summary>
    private bool IntimateShown(SceneMember? member) => Config.AdultContent && member?.Runtime.NoAdult != true;

    /// <summary> The card. Called with the deformer's gate held. </summary>
    private void DrawIntimateCard(CharacterSetup setup, bool mine)
    {
        var sockets = (setup.Sockets ?? []).FindAll(s => s != null);
        var lively = setup.Reacts || setup.Excited || setup.Expression.Length > 0;
        if (!Ui.BeginCard("intimate", lively ? Theme.Pink : null, mine ? "mine-intimate" : null))
        {
            Ui.EndCard();
            return;
        }

        Ui.Icon(FontAwesomeIcon.Fire, Theme.Pink);
        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Intimate");
        Ui.Help("What this body does by itself while something is in it. Seen the same by pairs who have adult content on.");
        Ui.RowLine();

        // The body.
        var reacts = setup.Reacts;
        if (Ui.SwitchRow("Reacts", "Back, head, hips and toes move while something is in. Lightly while its own plug is in.", ref reacts))
        {
            setup.Reacts = reacts;
            Config.Save();
        }

        if (setup.Reacts)
            setup.ReactStrength = StrengthRow("react", setup.ReactStrength, CharacterSetup.MaxReactStrength);

        Ui.RowLine();
        var face = Array.FindIndex(Expressions.All, e => e.Id == setup.Expression) + 1;
        if (Ui.ChoiceRow("Face", Expressions.Find(setup.Expression)?.Description ?? "A face it makes while something is in, more the deeper. Only the face moves.", ref face, FaceChoices))
        {
            setup.Expression = face <= 0 ? Expressions.None : Expressions.All[face - 1].Id;
            Config.Save();
        }

        Ui.RowLine();
        var excited = setup.Excited;
        if (Ui.SwitchRow("Excited", "Trembles a little while something is in, more the deeper and harder, and when touched at an intimate place.", ref excited))
        {
            setup.Excited = excited;
            Config.Save();
        }

        if (setup.Excited)
            setup.ExcitedStrength = StrengthRow("excited", setup.ExcitedStrength, CharacterSetup.MaxExcitedStrength);

        // The sockets, all at once.
        Ui.RowLine();
        if (sockets.Count == 0)
        {
            Ui.Wrapped("No socket switched on: Spread, Bulge and Jiggle need one. Switch one on under Parts.", Theme.Muted);
            Ui.EndCard();
            return;
        }

        var opening = sockets.FindAll(s => PartTemplates.Find(s.Template) is { Kind: PartKind.Socket });
        if (opening.Count > 0)
        {
            var spread = opening.TrueForAll(s => s.AutoOpen);
            if (Ui.SwitchRow("Spread", "Opens a little as something comes close, by its thickness once in, and closes slowly after. A mouth drops its jaw.", ref spread))
            {
                opening.ForEach(s => s.AutoOpen = spread);
                Config.Save();
            }
        }

        var bulge = sockets.TrueForAll(s => s.Bulge);
        if (Ui.SwitchRow("Bulge", "The belly bulges where the tip is; the throat, for a mouth.", ref bulge))
        {
            sockets.ForEach(s => s.Bulge = bulge);
            Config.Save();
        }

        if (bulge)
        {
            var size = sockets[0].BulgeSize * 100f;
            if (Ui.SliderRow("Size", "A thicker plug bulges more.", ref size, 0f, CharacterSetup.MaxBulgeSize * 100f, "%.0f %%", out var done))
                sockets.ForEach(s => s.BulgeSize = Math.Clamp(size / 100f, 0f, CharacterSetup.MaxBulgeSize));
            if (done)
                Config.Save();
        }

        var jiggle = sockets.TrueForAll(s => s.Impacts);
        if (Ui.SwitchRow("Jiggle at the base", "When a plug meets the body at speed, it jiggles. How soft sets how much.", ref jiggle))
        {
            sockets.ForEach(s => s.Impacts = jiggle);
            Config.Save();
        }

        Ui.EndCard();
    }

    /// <summary> A "how much" slider in percent, saved once let go. Returns the value as it is now. </summary>
    private float StrengthRow(string id, float value, float most)
    {
        ImGui.PushID(id);
        var percent = value * 100f;
        if (Ui.SliderRow("How much", "100 % is usual.", ref percent, 0f, most * 100f, "%.0f %%", out var done))
            value = Math.Clamp(percent / 100f, 0f, most);
        if (done)
            Config.Save();
        ImGui.PopID();
        return value;
    }
}
