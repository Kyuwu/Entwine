using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> The Editing bar at the top of Body and Touch while they show someone else: a companion, or a character set up by hand. Edit on their card opens it; Done goes back to the user's own. </summary>
internal sealed partial class MainWindow
{
    /// <summary> The other character the two tabs show; empty for the user's own. One name for both windows, as the two can be spread over them. </summary>
    private string editing
    {
        get => plugin.EditingWho;
        set => (plugin.EditingWho, editingHere) = (value, value);
    }

    // The name this window last drew for: when the other window changed it, this one starts its editor afresh.
    private string editingHere = string.Empty;

    /// <summary> Takes over a change of who is edited that the other window made. </summary>
    private void FollowEditing()
    {
        if (editingHere == plugin.EditingWho)
            return;

        editingHere = plugin.EditingWho;
        forgetAsked = null;
        parts.Reset();
    }

    private string? forgetAsked;
    private long forgetAskedAt;

    private string editingTitleFor = string.Empty, editingTitle = string.Empty;

    /// <summary> The line under the Editing bar while the character is not around: a companion that is not summoned, or someone else. </summary>
    internal const string NotOutWords = "Not out now. Summon it on Companions to see it on the body.", NotHereWords = "Not here now. It shows up on Overview once it is close.";

    /// <summary> What Done says on the Editing bar. </summary>
    internal const string DoneLabel = "Done";

    /// <summary> For the offline checks: the Editing bar's title as last drawn; empty when there was no bar. </summary>
    internal static string WhoSeen = string.Empty;

    /// <summary> For the offline checks: the line under the Editing bar while the character is not around; empty when there was none. </summary>
    internal static string WhoNoteSeen = string.Empty;

    /// <summary> For the offline checks: the switch to set up a pair by hand, "on" when it was last drawn (only left on from before); empty when there was none. </summary>
    internal static string OverrideSeen = string.Empty;

    /// <summary> For the offline checks: where the middle of Done was drawn last; zero while there was no bar. </summary>
    internal static System.Numerics.Vector2 DoneAt;

    /// <summary> The Editing bar's title for a character: a companion is the user's own and its pairs see much of it; one set up by hand is only on the user's screen. </summary>
    internal static string EditingTitle(string name, bool companion = false) => companion ? $"Editing {name} · your companion" : $"Editing {name} · only on your screen";

    /// <summary> Opens Body on another character, with the Editing bar: this one, or with none given the first that can be edited. One that cannot be edited (a pair, someone gone) leaves the user's own. </summary>
    public void ShowCharacter(string? name)
    {
        var local = Plugin.ObjectTable.LocalPlayer?.Name.TextValue;
        string? pick;
        lock (plugin.Deformer.Gate)
            pick = name != null ? (CanEdit(name, local) ? name : null) : FirstEditable(local);

        var was = editing;
        Show(Tab.Body);
        if (pick != null)
        {
            editing = pick;
            if (pick != was)
                parts.Reset();
        }

        BringToFront();
    }

    /// <summary> Who is still edited after going to something the search found: whoever was, when their page has it; nobody for what only the user has. </summary>
    internal static string KeptFor(Plugin plugin, SearchEntry entry)
    {
        var who = plugin.EditingWho;
        if (who.Length == 0 || Search.ItemOf(entry.Place) is not { } item || !ShowsWho((Tab)item))
            return string.Empty;

        var companion = plugin.Configuration.IsCompanion(who);

        // What a body that takes no part has no page for: the user's own may have it.
        if (entry.Needs.HasFlag(SearchNeeds.Adult) || entry.Card == TopicPages.Card(Topic.TouchKiss))
        {
            lock (plugin.Deformer.Gate)
            {
                if (plugin.Deformer.Find(who) is { Runtime.NoAdult: true })
                    return string.Empty;
            }
        }

        var clothes = entry.Card == TopicPages.Card(Topic.Clothes) || entry.Label == TopicPages.Name(Topic.Clothes);
        var has = item == MainItem.Body
            ? (companion || !clothes) && entry.Label is not (PartsEditor.PullRow or IntimatePanel.SizeRow or IntimatePanel.RockRow or PartsEditor.ClimaxFaceRow) && (companion || entry.Label is not (PartsEditor.SpeedRow or PartsEditor.SpeedName))
            : companion || entry.Card != TopicPages.Card(Topic.TouchClicks) && (entry.Card != "touch" || entry.Label == PartsEditor.TouchTitle);
        return has ? who : string.Empty;
    }

    /// <summary> Back to the user's own setup. </summary>
    internal void StopEditing()
    {
        if (editing.Length == 0)
            return;

        editing = string.Empty;
        forgetAsked = null;
        parts.Reset();
    }

    /// <summary> Whether the two tabs can show this character: one of the user's companions always; with setting up by hand on, anyone in the scene who sends no setup of their own, and anyone set up before. Never a pair. </summary>
    private bool CanEdit(string name, string? local)
    {
        if (name.Length == 0 || name == local)
            return false;
        if (Config.IsCompanion(name))
            return true;
        if (!Config.DebugSetups)
            return false;

        var member = plugin.Deformer.Find(name);
        return member != null ? member.Source == SetupSource.Debug : Config.SavedSetup(name) != null;
    }

    /// <summary> The first character that can be edited: a companion, then someone set up by hand in the scene, then one set up before. </summary>
    private string? FirstEditable(string? local)
    {
        foreach (var companion in Config.Companions ?? [])
        {
            if (CanEdit(companion.Name, local))
                return companion.Name;
        }

        if (!Config.DebugSetups)
            return null;

        foreach (var member in plugin.Deformer.Scene)
        {
            if (CanEdit(member.Name, local))
                return member.Name;
        }

        foreach (var saved in Config.Setups ?? [])
        {
            if (CanEdit(saved.Name, local))
                return saved.Name;
        }

        return null;
    }

    /// <summary> The Editing bar, while the tabs show someone else. Returns that character, or null for the user's own. theirOwn: it sends its own setup, so there is nothing to set. </summary>
    private string? DrawWho(string? local, out bool theirOwn)
    {
        theirOwn = false;
        WhoSeen = string.Empty;
        WhoNoteSeen = string.Empty;
        OverrideSeen = string.Empty;
        DoneAt = default;
        if (editing.Length > 0 && !CanEdit(editing, local))
            StopEditing();
        if (editing.Length == 0)
            return null;

        var scale = Theme.Scale;
        if (!ReferenceEquals(editingTitleFor, editing))
            (editingTitleFor, editingTitle) = (editing, EditingTitle(editing, Config.IsCompanion(editing)));

        // Known before the bar: scrolled out of view it draws nothing, and what is under it must not come and go with it.
        theirOwn = plugin.Deformer.Find(editing)?.Source == SetupSource.Pair;
        if (Ui.BeginCard("who", Theme.Lilac))
        {
            var right = ImGui.GetContentRegionMax().X;
            var doneWidth = Ui.ButtonWidth(DoneLabel, FontAwesomeIcon.Check);
            Ui.Icon(FontAwesomeIcon.UserEdit, Theme.Lilac);
            ImGui.SameLine(0f, 7f * scale);
            ImGui.AlignTextToFramePadding();
            var shown = Ui.Fit(editingTitle, MathF.Max(60f * scale, right - ImGui.GetCursorPosX() - doneWidth - 10f * scale));
            ImGui.TextUnformatted(shown);
            if (!ReferenceEquals(shown, editingTitle) && ImGui.IsItemHovered())
                Ui.Tooltip(editingTitle);
            WhoSeen = editingTitle;

            ImGui.SameLine(right - doneWidth);
            DoneAt = ImGui.GetCursorScreenPos() + new System.Numerics.Vector2(doneWidth, ImGui.GetFrameHeight()) * 0.5f;
            if (Ui.Button(DoneLabel, FontAwesomeIcon.Check, primary: true, tooltip: "Back to your own."))
            {
                StopEditing();
                Ui.EndCard();
                return null;
            }

            theirOwn = DrawWhoNote(plugin.Deformer.Find(editing));
        }

        Ui.EndCard();
        return editing.Length > 0 ? editing : null;
    }

    /// <summary> A line under the bar only when there is something to say: not here now (with Forget for one set up by hand), or a pair's own setup set aside from before. Returns whether it sends its own setup. </summary>
    private bool DrawWhoNote(SceneMember? member)
    {
        var name = editing;
        var deformer = plugin.Deformer;
        var companion = Config.IsCompanion(name);
        var theirOwn = member?.Source == SetupSource.Pair;

        if (member == null)
        {
            var forgettable = !companion && Config.SavedSetup(name) != null;
            var right = ImGui.GetContentRegionMax().X;
            var asking = forgetAsked == name && Environment.TickCount64 - forgetAskedAt < 4000;
            var label = asking ? "Really forget?###forget" : "Forget this setup###forget";
            var buttonWidth = forgettable ? Ui.ButtonWidth(label, FontAwesomeIcon.TrashAlt) + 10f * Theme.Scale : 0f;

            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + MathF.Max(80f * Theme.Scale, right - buttonWidth - ImGui.GetCursorPosX()));
            ImGui.AlignTextToFramePadding();
            WhoNoteSeen = companion ? NotOutWords : NotHereWords;
            ImGui.TextColored(Theme.Muted, WhoNoteSeen);
            ImGui.PopTextWrapPos();

            if (forgettable)
            {
                ImGui.SameLine(right - buttonWidth + 10f * Theme.Scale);
                if (Ui.Button(label, FontAwesomeIcon.TrashAlt, tooltip: asking ? "Click again to forget it for good." : "Forgets what you set up for this character."))
                {
                    if (asking)
                    {
                        Config.ForgetSetup(name);
                        Config.Save();
                        deformer.Refresh();
                        FileLog.Write($"main window: the setup made by hand for {name} is forgotten");
                        StopEditing();
                        return false;
                    }

                    forgetAsked = name;
                    forgetAskedAt = Environment.TickCount64;
                }
            }

            return false;
        }

        // A pair's own setup set aside with a switch from an older version: shown here so it can be switched off. Once off, they are a pair again and the bar closes.
        if (member.Received != null && Config.PrefersOwn(name))
        {
            Ui.Wrapped($"{name} sends their own setup, but you set it aside. You see this instead.", Theme.Blue);
            var prefer = true;
            OverrideSeen = "on";
            if (Ui.LabeledSwitch($"Set {name} up myself instead", ref prefer,
                    "On from before. Switch it off to see what they chose. Once off, it stays off while you are paired."))
            {
                Config.SetPrefersOwn(name, prefer);
                Config.Save();
                deformer.Refresh();
                theirOwn = !prefer;
            }
        }

        return theirOwn;
    }
}
