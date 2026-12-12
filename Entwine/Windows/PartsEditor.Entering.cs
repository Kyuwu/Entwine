using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

// The Intimate card: everything about being entered and entering for one character, in one place (Deform/Entering.cs,
// SocketReactions.cs, Intimate.cs). Only with adult content on, and for a body that may take part in it. What its
// sockets do by themselves is switched here for all of its sockets at once; how far each opens stays with the socket.
// So is whether its ready-made plugs bend out of a body's way while in no socket (PlugFree.cs).
// On the user's own card also intimate mode (Intimate.IntimateService): its switch, and whether this body takes part
// in its climax.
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
        Ui.Help(mine
            ? "Intimate mode, and what this body does by itself while something is in it. Seen the same by pairs who have adult content on."
            : "What this body does by itself while something is in it. Seen the same by pairs who have adult content on.");
        Ui.RowLine();

        // Intimate mode, on the user's own card only: its switch, and with it on what this body shows of the climax.
        // Another character's card has none of it; its setup takes part as a new one does.
        if (mine)
        {
            DrawModeRow();
            if (Config.IntimateMode)
                DrawClimaxRows(setup);
            Ui.RowLine();
        }

        // The body: each a single slider, where 0 is off.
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

        // The face round a plug in the mouth, on any character's card with intimate mode on, while a mouth is switched on to take one.
        if (Config.IntimateMode && sockets.Exists(s => s.Enabled && s.Template == PartTemplates.Mouth))
        {
            var mouthFace = setup.MouthFace;
            if (Ui.SwitchRow("Mouth face", "Lips and jaw open wide around what is in the mouth. Needs Opens up.", ref mouthFace))
            {
                setup.MouthFace = mouthFace;
                Config.Save();
            }
        }

        // Its ready-made plugs, all at once: whether they bend out of a body's way while in no socket (PlugFree.cs).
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

        // The sockets, all at once.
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

    /// <summary>
    /// Intimate mode's own switch, and beside it the way to the rest of its settings: they are set once and left
    /// alone, so they are a page of the settings.
    /// </summary>
    private void DrawModeRow()
    {
        var on = Config.IntimateMode;
        var gap = 4f * S;
        Ui.BeginRow("Intimate mode", "Starts by itself once a penis goes in. A small menu then sets the pace and the climax, for both of you.",
            ImGui.GetFrameHeight() + gap + Ui.SwitchSize.X);
        if (Ui.IconButton("intimate-settings", FontAwesomeIcon.Cog, "Its look, the climax, sounds and what your partner gets: Settings, Intimate."))
            plugin.OpenSettings(SettingsWindow.Page.Intimate);
        ImGui.SameLine(0f, gap);
        if (Ui.Switch("##mode", ref on))
        {
            Config.IntimateMode = on;
            Config.Save();
        }

        Ui.EndRow();

        // Switched on is not yet going on: it waits for a penis to go in.
        if (on && plugin.Intimate is { } intimate)
        {
            var (running, with) = intimate.Status;
            ImGui.TextColored(running ? Theme.Pink : Theme.Faint, running
                ? (with.Length > 0 ? $"Going on with {with}." : "Going on.")
                : "Waiting: it starts by itself once a penis goes in.");
        }
    }

    /// <summary>
    /// How much this body shows of the climax of intimate mode, and whether its face shows it. One slider as for the
    /// body's other reactions: 0 is off (it takes no part), 100 % as it comes.
    /// </summary>
    private void DrawClimaxRows(CharacterSetup setup)
    {
        var climax = LevelRow("climax", "Climax", "How much this body shows of the climax: a plug pumps, an entered body trembles and opens. 0 is off: it only keeps the pace.",
            setup.Climax, setup.ClimaxStrength, CharacterSetup.MaxClimaxStrength);
        if (climax is { } c)
            (setup.Climax, setup.ClimaxStrength) = (c > 0f, c > 0f ? c : setup.ClimaxStrength);

        // The face is a part of it: without the one there is none of the other.
        if (!setup.Climax)
            return;

        var face = setup.ClimaxFace;
        if (Ui.SwitchRow("Climax face", "Its face shows the climax.", ref face))
        {
            setup.ClimaxFace = face;
            Config.Save();
        }
    }

    /// <summary>
    /// One slider for something that can be off or more or less: 0 is off, 100 % usual. Shows 0 while it is off.
    /// Returns the new level when it changed (0 for off), else null; saves once let go.
    /// </summary>
    private float? LevelRow(string id, string label, string help, bool on, float level, float most)
    {
        ImGui.PushID(id);
        var percent = on ? level * 100f : 0f;
        float? changed = null;
        if (Ui.SliderRow(label, help, ref percent, 0f, most * 100f, percent < 0.5f ? "Off" : "%.0f %%", out var done))
            changed = percent < 0.5f ? 0f : Math.Clamp(percent / 100f, 0f, most);
        if (done)
            Config.Save();
        ImGui.PopID();
        return changed;
    }
}
