using System;
using Dalamud.Bindings.ImGui;
using Entwine.Pops;

namespace Entwine.Windows;

/// <summary> The page Moodles and effects of the Intimate tab: a row for each moment, and what comes at it. </summary>
internal sealed partial class IntimatePanel
{
    /// <summary> What the page always says, before anything is picked. </summary>
    internal const string MomentsWords = "A moodle stays as long as the moment does; an effect shows once as it begins. Only you see effects; everybody you sync with can read your moodles.";

    private const string CumOff = "Cum is off. Click to go to its switch.";
    private const string PickList = "moment-pick", WhereTitle = "Where it is", WhatTitle = "What goes on";
    private PopPicker? momentPicker;

    /// <summary> The moment whose row opened the list. </summary>
    private string pickingFor = string.Empty;

    private void DrawMomentsPage(PartsEditor parts, string? name)
    {
        var on = Config.MomentPopsOn;
        var begun = Pages.Begin(Topic.Moments, null, null, Changed(Topic.Moments, parts, name), () => BackToUsual(Topic.Moments, parts, name), ref on, true, out var flipped);
        if (flipped)
        {
            Config.MomentPopsOn = on;
            Config.Save();
        }

        if (!begun || plugin.Pops is not { } service)
        {
            TopicPages.End();
            return;
        }

        Ui.Wrapped(MomentsWords, Theme.Muted);
        ImGui.Spacing();
        var opens = false;
        foreach (var (moment, key, title, when) in Moments.All)
        {
            if (moment is Moment.Vagina or Moment.Thrusting)
                Ui.Section(moment == Moment.Vagina ? WhereTitle : WhatTitle);
            var (why, go) = WhyNever(moment, on);
            HelpLine.Because(why, go);
            var pick = service.PickOf(key);
            Ui.NotUsual = pick != null;
            Ui.BeginRow(title, when, Ui.RowControl);
            var words = pick == null ? PopPicker.None : Ui.Fit(pick.Title, Ui.RowControl - 16f * S);
            if (Ui.Button($"{words}###pick", width: Ui.RowControl, dim: pick == null, tooltip: pick == null ? "Pick a moodle or an effect for this moment." : TipOf(pick, service.WhyNot(key))))
                (pickingFor, opens) = (key, true);
            PopPicker.See($"row {title}");
            Ui.EndRow();
            HelpLine.Works();
        }

        // Opened here and not in the row, as one list is there for all of them.
        var picker = momentPicker ??= new PopPicker(plugin, none: true);
        if (opens)
            picker.Open(PickList, withMoodles: true, withEffects: true);
        if (picker.Draw(PickList, out var picked))
            service.Pick(pickingFor, picked);
        TopicPages.End();
    }

    /// <summary> Why nothing comes at this moment as the switches are now, and what a click on its row does about it; empty where it can come. </summary>
    private (string Why, Action? Go) WhyNever(Moment moment, bool on)
    {
        if (!on)
            return ("Moodles and effects are off: switch them on above.", null);
        if (!Config.IntimateMode && moment is Moment.Close or Moment.Climax or Moment.PulledOut or Moment.Resting)
            return (ModeOff, () => Pages.Open = Topic.Home);
        return moment == Moment.Full && !Config.CumEnabled ? (CumOff, () => Pages.Open = Topic.Cum) : (string.Empty, null);
    }

    /// <summary> What is picked, whole, as the button may have cut its name off; and why it did not come the last time. </summary>
    private static string TipOf(KeyPop pick, string whyNot)
        => $"{pick.Title}: {(pick.Kind == KeyPopKind.Moodle ? "a moodle of yours" : $"an effect from {pick.Mod}")}. {(whyNot.Length > 0 ? $"It did not come last time. {whyNot} " : string.Empty)}Click to pick another one, or none.";
}
