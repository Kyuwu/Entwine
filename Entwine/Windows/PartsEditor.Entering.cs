using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

internal sealed partial class PartsEditor
{
    private static readonly string[] FaceChoices = BuildFaceChoices();

    private static string[] BuildFaceChoices() => BuildFaceChoices(Expressions.All);

    private static string[] BuildFaceChoices(Expression[] faces)
    {
        var choices = new string[faces.Length + 1];
        choices[0] = "None";
        for (var i = 0; i < faces.Length; i++)
            choices[i + 1] = faces[i].Label;
        return choices;
    }

    /// <summary> The faces that are not for adults only, and their names. </summary>
    private static readonly Expression[] PlainFaces = Array.FindAll(Expressions.All, e => !e.Adult);
    private static readonly string[] PlainFaceChoices = BuildFaceChoices(PlainFaces);

    private static readonly string[] FeelChoices = ["Firm", "Soft", "Heavy"];

    private (int Mask, string Words) swayMissing = (0, string.Empty);

    /// <summary> The line for the soft parts the body that is here can't move: "Your body mod doesn't move the butt or belly."; empty when it moves all three or is not here. </summary>
    private string SwayMissing(HashSet<string>? has)
    {
        if (has == null)
            return string.Empty;

        var mask = (SwayParts.Has(SwayParts.Butt, has) ? 0 : 1) | (SwayParts.Has(SwayParts.Thigh, has) ? 0 : 2) | (SwayParts.Has(SwayParts.Belly, has) ? 0 : 4);
        if (mask == swayMissing.Mask)
            return swayMissing.Words;

        var names = new List<string>(3);
        if ((mask & 1) != 0)
            names.Add("butt");
        if ((mask & 2) != 0)
            names.Add("thighs");
        if ((mask & 4) != 0)
            names.Add("belly");
        var words = names.Count switch
        {
            0 => string.Empty,
            1 => $"Your body mod doesn't move the {names[0]}.",
            2 => $"Your body mod doesn't move the {names[0]} or {names[1]}.",
            _ => "Your body mod doesn't move the butt, thighs or belly.",
        };
        swayMissing = (mask, words);
        return words;
    }

    /// <summary> One part's amount; a line instead where the body that is here has no bone for it. </summary>
    private void JiggleRow(SwayPart part, string label, HashSet<string>? has, float amount, Action<float> set, string help = "How much it moves. 0 is off.", float usual = 1f)
    {
        if (has != null && !SwayParts.Has(part, has))
            return;

        Ui.NotUsual = MathF.Abs(amount - usual) > 0.004f;
        if (LevelRow(part.Label, label, help, amount > 0f, amount, CharacterSetup.MaxSway, usual) is { } level)
            set(level);
    }

    /// <summary> True when this character has what is for adults: adult content on, and a body that takes part in it (or one not here to tell). <paramref name="smallOutOfScene"/>: the user's own body, read out of the scene, is drawn as a Lalafell. </summary>
    private bool IntimateShown(SceneMember? member, bool smallOutOfScene = false) => Config.AdultContent && !(member?.Runtime.NoAdult ?? smallOutOfScene);

    /// <summary> How far a row that hangs on the row above it stands in. </summary>
    private static float Under => 14f * S;

    /// <summary> How much the user's own body shows of the climax of intimate mode; its face at the climax is on Body, under Face. </summary>
    private void DrawClimaxRows(CharacterSetup setup)
    {
        Ui.NotUsual = !setup.Climax || MathF.Abs(setup.ClimaxStrength - 1f) > 0.004f;
        var climax = LevelRow("climax", "My climax", "How much your body shows of the climax. 0: it only keeps the pace.",
            setup.Climax, setup.ClimaxStrength, CharacterSetup.MaxClimaxStrength);
        if (climax is { } c)
            (setup.Climax, setup.ClimaxStrength) = (c > 0f, c > 0f ? c : setup.ClimaxStrength);
    }

    /// <summary> Whether My climax of the user's own body is not as it comes; never for a body that has no such row. </summary>
    internal bool ClimaxChanged(string name) => IntimateShown(plugin.Deformer.Find(name)) && Config.SavedSetup(name) is { } setup && (!setup.Climax || MathF.Abs(setup.ClimaxStrength - 1f) > 0.004f);

    /// <summary> My climax back to how it comes; what it gives back puts it as it was. Null where there is no such row. </summary>
    internal Action? ClimaxToUsual(string name)
    {
        if (!IntimateShown(plugin.Deformer.Find(name)))
            return null;

        lock (plugin.Deformer.Gate)
        {
            var setup = Config.SetupFor(name);
            var was = (setup.Climax, setup.ClimaxStrength);
            (setup.Climax, setup.ClimaxStrength) = (true, 1f);
            return () => (setup.Climax, setup.ClimaxStrength) = was;
        }
    }

    /// <summary> One slider for something that can be off or more or less: 0 is off. "usual" is how it comes, for a right click. </summary>
    private float? LevelRow(string id, string label, string help, bool on, float level, float most, float usual = 1f, string? usualShown = null)
    {
        ImGui.PushID(id);
        var percent = on ? level * 100f : 0f;
        float? changed = null;
        if (Ui.SliderRow(label, help, ref percent, 0f, most * 100f, percent < 0.5f ? "Off" : "%.0f %%", usual * 100f, out var done, usualShown ?? (usual > 0f ? "100 %" : "Off")))
            changed = percent < 0.5f ? 0f : Math.Clamp(percent / 100f, 0f, most);
        if (done)
            Config.Save();
        ImGui.PopID();
        return changed;
    }
}
