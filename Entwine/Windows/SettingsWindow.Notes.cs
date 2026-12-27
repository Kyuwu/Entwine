using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> On General, folded: where notifications show, with which sound, and for how long. </summary>
internal sealed partial class SettingsWindow
{
    private static readonly string[] NoteWheres = ["Pop-up", "Pop-up, chat", "Chat", "Off"];

    private static readonly string[] NoteSounds = MakeNoteSounds();

    private static readonly string[] NoteSides = ["Right", "Left"];

    private bool showNotes;

    private static string[] MakeNoteSounds()
    {
        var names = new string[NoteChoice.Sounds + 1];
        names[0] = "Silent";
        for (var i = 1; i < names.Length; i++)
            names[i] = $"Sound {i}";
        return names;
    }

    private void DrawNotesFold()
    {
        if (BeginFold("notes", FontAwesomeIcon.Bell, "Notifications", ref showNotes, "notes"))
        {
            NoteRow("Requests", "Pair requests, and pairs who want to play an animation with you. They always pop up, so you can answer.", ToastKind.Request);
            NoteRow("Paired", "You and somebody are paired.", ToastKind.Success);
            NoteRow("Problems", "Pairing did not work, or you could not ask somebody.", ToastKind.Warning);
            NoteRow("Everything else", "What a key just did, a round that is over, a request you sent.", ToastKind.Info);

            Ui.RowLine();
            var side = Config.NotesLeft ? 1 : 0;
            if (Ui.ChoiceRow("Side of the screen", "", ref side, NoteSides))
            {
                Config.NotesLeft = side == 1;
                Config.Save();
            }

            var down = Config.NotesDown;
            var moved = Ui.SliderRow("Distance from the top", "Lower them when another plugin's notifications are in the same place.", ref down, 0f, Configuration.NotesDownMost, "%.0f", Configuration.Defaults.NotesDown, out var settled);
            if (moved)
                Config.NotesDown = down;
            var time = Config.NotesTime;
            if (Ui.SliderRow("How long they stay", "Times the usual few seconds. Requests stay until they run out.", ref time, Configuration.NotesTimeLeast, Configuration.NotesTimeMost, "%.1fx", Configuration.Defaults.NotesTime, out var timed))
                Config.NotesTime = time;
            if (settled || timed)
                Config.Save();

            var click = Config.NotesClickCloses;
            if (Ui.SwitchRow("Click to close", "A click closes a notification that asks nothing.", ref click))
            {
                Config.NotesClickCloses = click;
                Config.Save();
            }
        }

        Ui.EndCard();
    }

    /// <summary> One kind: where it shows, its sound, and a button that shows one. </summary>
    private void NoteRow(string label, string description, ToastKind kind)
    {
        var note = Config.NoteOf(kind);
        var gap = 6f * S;
        var (whereWidth, soundWidth, button) = (118f * S, 96f * S, ImGui.GetFrameHeight());
        Ui.BeginRow(label, description, whereWidth + soundWidth + button + 2f * gap);

        ImGui.SetNextItemWidth(whereWidth);
        var choices = kind == ToastKind.Request ? 2 : NoteWheres.Length;
        if (NoteCombo("##where", NoteWheres.AsSpan(0, choices), (int)note.Where, out var where))
        {
            note.Where = (NoteWhere)where;
            Config.Save();
        }

        ImGui.SameLine(0f, gap);
        ImGui.BeginDisabled(note.Where == NoteWhere.Off);
        ImGui.SetNextItemWidth(soundWidth);
        if (NoteCombo("##sound", NoteSounds, note.Sound, out var sound))
        {
            note.Sound = sound;
            Config.Save();
            if (sound > 0)
                plugin.Toasts.Ring?.Invoke(sound);
        }

        if (ImGui.IsItemHovered())
            Ui.Tooltip("The game's chat sounds, <se.1> to <se.16>. As loud as the game's system sounds.");

        ImGui.SameLine(0f, gap);
        if (Ui.IconButton("try", FontAwesomeIcon.Play, "Show one."))
            TryNote(kind);
        ImGui.EndDisabled();
        Ui.EndRow();
    }

    private static bool NoteCombo(string id, ReadOnlySpan<string> choices, int now, out int picked)
    {
        picked = now;
        if (!ImGui.BeginCombo(id, now >= 0 && now < choices.Length ? choices[now] : string.Empty))
            return false;

        for (var i = 0; i < choices.Length; i++)
        {
            if (ImGui.Selectable(choices[i], i == now))
                picked = i;
        }

        ImGui.EndCombo();
        return picked != now;
    }

    /// <summary> Shows a notification of this kind, as the user has it set. Its buttons do nothing. </summary>
    private void TryNote(ToastKind kind)
    {
        if (kind == ToastKind.Request)
        {
            // One at a time: with many, the oldest would make room, and that one can be real.
            var asks = PairPrompts.ToAutoPair("try_request", "Somebody", "a sync plugin", asks: false, static () => { }, static () => { });
            (asks.Title, asks.Message, asks.Duration) = ("Pair request", "Only a try: the buttons do nothing.", TimeSpan.FromSeconds(8));
            plugin.Toasts.Show(asks);
            return;
        }

        var title = kind switch { ToastKind.Success => "Paired", ToastKind.Warning => "Problem", _ => "Notification" };
        plugin.Toasts.Say(title, "Only a try: this is how it comes.", kind, TimeSpan.FromSeconds(4));
    }
}
