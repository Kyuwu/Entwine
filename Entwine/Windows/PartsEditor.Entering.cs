using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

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

    /// <summary> The card. </summary>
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
        ImGui.TextUnformatted(mine ? "My body" : "Intimate");
        Ui.Help(mine
            ? "What your body does by itself while something is in it. Seen the same by pairs who have adult content on."
            : "What this body does by itself while something is in it. Seen the same by pairs who have adult content on.");
        Ui.RowLine();

        if (mine && Config.IntimateMode)
        {
            DrawClimaxRows(setup);
            Ui.RowLine();
        }

        Ui.Section("Body");
        var reacts = LevelRow("react", "Body reacts", "Back arches, head tilts, toes curl. 0 is off.",
            setup.Reacts, setup.ReactStrength, CharacterSetup.MaxReactStrength);
        if (reacts is { } r)
            (setup.Reacts, setup.ReactStrength) = (r > 0f, r > 0f ? r : setup.ReactStrength);

        var trembles = LevelRow("excited", "Trembles", "Shakes a little, more when deep or touched. 0 is off.",
            setup.Excited, setup.ExcitedStrength, CharacterSetup.MaxExcitedStrength);
        if (trembles is { } t)
            (setup.Excited, setup.ExcitedStrength) = (t > 0f, t > 0f ? t : setup.ExcitedStrength);

        var face = Array.FindIndex(Expressions.All, e => e.Id == setup.Expression) + 1;
        if (Ui.ChoiceRow("Face", Expressions.Find(setup.Expression)?.Description ?? "A face it makes, more the deeper.", ref face, FaceChoices))
        {
            setup.Expression = face <= 0 ? Expressions.None : Expressions.All[face - 1].Id;
            Config.Save();
        }

        if (Config.IntimateMode && sockets.Exists(s => s.Enabled && s.Template == PartTemplates.Mouth))
        {
            var mouthFace = setup.MouthFace;
            if (Ui.SwitchRow("Mouth face", "Lips and jaw open wide around what is in the mouth. Needs Opens up.", ref mouthFace))
            {
                setup.MouthFace = mouthFace;
                Config.Save();
            }
        }

        var bending = (setup.Plugs ?? []).FindAll(p => p != null && PartTemplates.BendsFree(p));
        if (bending.Count > 0)
        {
            Ui.RowLine();
            Ui.Section("Plug");
            var bends = bending.TrueForAll(p => p.FreeBend);
            if (Ui.SwitchRow("Bends against bodies", "Bends out of the way when it bumps into a body. Off, it follows its animation.", ref bends))
            {
                bending.ForEach(p => p.FreeBend = bends);
                Config.Save();
            }
        }

        Ui.RowLine();
        Ui.Section("Opening");
        if (sockets.Count == 0)
        {
            Ui.Wrapped("Switch on a socket under My character first.", Theme.Muted);
            Ui.EndCard();
            return;
        }

        var opening = sockets.FindAll(s => PartTemplates.Find(s.Template) is { Kind: PartKind.Socket });
        if (opening.Count > 0)
        {
            var spread = opening.TrueForAll(s => s.AutoOpen);
            if (Ui.SwitchRow("Opens up", "Widens as something goes in. A mouth opens. Off, it stays shut.", ref spread))
            {
                opening.ForEach(s => s.AutoOpen = spread);
                Config.Save();
            }

            var fitting = opening.FindAll(s => SurfaceRules.HasEdge(s.Template));
            if (fitting.Count > 0)
            {
                ImGui.BeginDisabled(!spread);
                var fits = fitting.TrueForAll(s => s.OpenToFit);
                if (Ui.SwitchRow("As wide as what is in", "A vagina or anus spreads as wide as the penis or toy in it is thick. Off, it opens a set amount.", ref fits))
                {
                    fitting.ForEach(s => s.OpenToFit = fits);
                    Config.Save();
                }

                if (fits)
                {
                    var wide = fitting[0].FitWidth * 100f;
                    if (Ui.SliderRow("How wide", "100 % is just as wide as what is in. Less is tighter, more is looser.", ref wide,
                            CharacterSetup.MinFitWidth * 100f, CharacterSetup.MaxFitWidth * 100f, "%.0f %%", 100f, out var settled))
                        fitting.ForEach(s => s.FitWidth = Math.Clamp(wide / 100f, CharacterSetup.MinFitWidth, CharacterSetup.MaxFitWidth));
                    if (settled)
                        Config.Save();
                }

                ImGui.EndDisabled();
            }
        }

        var bulge = LevelRow("bulge", "Bulge", "Belly, or throat, bulges where the tip is. 0 is off.",
            sockets.TrueForAll(s => s.Bulge), sockets[0].BulgeSize, CharacterSetup.MaxBulgeSize);
        if (bulge is { } g)
            sockets.ForEach(s => (s.Bulge, s.BulgeSize) = (g > 0f, g > 0f ? g : s.BulgeSize));

        var jiggle = sockets.TrueForAll(s => s.Impacts);
        if (Ui.SwitchRow("Jiggle", "Jiggles when a plug hits home.", ref jiggle))
        {
            sockets.ForEach(s => s.Impacts = jiggle);
            Config.Save();
        }

        Ui.EndCard();
    }

    /// <summary> How much this body shows of the climax of intimate mode, and whether its face shows it. </summary>
    private void DrawClimaxRows(CharacterSetup setup)
    {
        var climax = LevelRow("climax", "Climax", "How much this body shows of the climax: a plug pumps, an entered body trembles and opens. 0 is off: it only keeps the pace.",
            setup.Climax, setup.ClimaxStrength, CharacterSetup.MaxClimaxStrength);
        if (climax is { } c)
            (setup.Climax, setup.ClimaxStrength) = (c > 0f, c > 0f ? c : setup.ClimaxStrength);

        if (!setup.Climax)
            return;

        var face = setup.ClimaxFace;
        if (Ui.SwitchRow("Climax face", "Its face shows the climax.", ref face))
        {
            setup.ClimaxFace = face;
            Config.Save();
        }
    }

    /// <summary> One slider for something that can be off or more or less: 0 is off, 100 % usual. </summary>
    private float? LevelRow(string id, string label, string help, bool on, float level, float most)
    {
        ImGui.PushID(id);
        var percent = on ? level * 100f : 0f;
        float? changed = null;
        if (Ui.SliderRow(label, help, ref percent, 0f, most * 100f, percent < 0.5f ? "Off" : "%.0f %%", 100f, out var done, "100 %"))
            changed = percent < 0.5f ? 0f : Math.Clamp(percent / 100f, 0f, most);
        if (done)
            Config.Save();
        ImGui.PopID();
        return changed;
    }
}
