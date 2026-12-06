using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary>
/// The Companions card on the Scene tab: the user's own characters, each on one line with its Summon or Dismiss
/// button, and everything about one of them folded away behind its sliders button.
/// </summary>
internal sealed partial class MainWindow
{
    private const string LookMe = "Me, as I look now";
    private const string LookLeave = "Glamourer's own choice";
    private const string ModsMine = "Same collection as mine";
    private const string ModsLeave = "Penumbra's own choice";
    private const string BodyLeave = "Customize+'s own choice";
    private const string BodyMine = "Same profile as mine";

    // Whose settings are folded open, whose name is being typed, and who is about to be deleted.
    private CompanionConfig? companionOpen;
    private CompanionConfig? companionNamed;
    private string companionName = string.Empty;
    private string companionFilter = string.Empty;
    private CompanionConfig? companionDelete;
    private long companionDeleteAt;

    /// <summary> Folds one companion's settings open, or all of them shut. The preview takes its pictures with it. </summary>
    internal void ShowCompanion(CompanionConfig? companion) => companionOpen = companion;

    private void DrawCompanionsCard()
    {
        var service = plugin.Companions;
        if (service == null)
            return;

        var scale = Theme.Scale;
        var list = Config.Companions ?? [];
        var anyOut = false;
        foreach (var companion in list)
            anyOut |= service.View(companion).Out;

        if (!Ui.BeginCard("companions", anyOut ? Theme.Lilac : null))
        {
            Ui.EndCard();
            return;
        }

        Ui.Icon(FontAwesomeIcon.Walking, Theme.Pink);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Companions");
        Ui.Help("Characters of your own that you summon beside you. They walk with you, and hold hands, hug and touch like anybody else in the scene. They exist on your computer only: nobody else sees them, the game's server is told nothing, and nothing about them is sent to your pairs. Up to four can be out at once. They step aside for GPose and cutscenes and come back after.");

        var full = list.Count >= CompanionConfig.MaxSaved;
        ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth("New", FontAwesomeIcon.Plus));
        ImGui.BeginDisabled(full);
        if (Ui.Button("New", FontAwesomeIcon.Plus,
                tooltip: full ? $"{CompanionConfig.MaxSaved} companions can be saved." : "A new companion. It starts out looking like you; its name, look and what it does are behind its sliders button."))
        {
            if (service.New() is { } made)
                companionOpen = made;
        }

        ImGui.EndDisabled();

        for (var i = 0; i < list.Count; i++)
        {
            ImGui.PushID(i);
            var companion = list[i];
            var view = service.View(companion);
            DrawCompanionRow(service, companion, view);
            if (ReferenceEquals(companionOpen, companion))
                DrawCompanionDetails(service, companion, view);
            ImGui.PopID();
        }

        Ui.EndCard();
    }

    /// <summary> One companion on one line: whether it is out, its name, what it is doing, and its buttons. </summary>
    private void DrawCompanionRow(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        var scale = Theme.Scale;
        var active = view.Out || view.ComingBack;
        var frame = ImGui.GetFrameHeight();
        var actionWidth = MathF.Max(Ui.ButtonWidth("Dismiss"), Ui.ButtonWidth("Summon"));
        var rightStart = ImGui.GetContentRegionMax().X - actionWidth - frame * 2f - 8f * scale;

        Ui.Dot(view.Out && view.Drawn ? Theme.Good : active ? Theme.Warn : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();

        // What it is doing, in a word, when there is room for it beside the name.
        var (pill, colour, tip) = !active ? (string.Empty, Theme.Faint, string.Empty)
            : view.ComingBack ? ("coming back", Theme.Warn, "It was out, and comes back by itself once you stand in the world again.")
            : !view.Drawn ? ("appearing", Theme.Muted, "The game is making it.")
            : view.Mode switch
            {
                CompanionMode.Following => ("following", Theme.Blue, "It keeps its spot beside you."),
                CompanionMode.Coming => ("coming", Theme.Blue, "It is on its way to you."),
                _ => ("staying", Theme.Muted, "It stays where it is until you call it."),
            };

        var room = rightStart - ImGui.GetCursorPosX() - 8f * scale;
        var pillWidth = pill.Length > 0 ? Ui.PillWidth(pill) + 8f * scale : 0f;
        var showPill = pill.Length > 0 && room - pillWidth >= 80f * scale;
        var shown = Ui.Fit(companion.Name, room - (showPill ? pillWidth : 0f));
        ImGui.TextColored(active ? Theme.Text : Theme.Muted, shown);
        if (!ReferenceEquals(shown, companion.Name) && ImGui.IsItemHovered())
            Ui.Tooltip(companion.Name);
        if (showPill)
        {
            ImGui.SameLine(0f, 8f * scale);
            Ui.Pill(pill, colour, tip);
        }

        ImGui.SameLine(rightStart);
        if (active)
        {
            if (Ui.Button("Dismiss", width: actionWidth, tooltip: "Sends it away. It keeps its name, look and parts for next time."))
                service.AskDismiss(companion.Name);
        }
        else if (Ui.Button("Summon", width: actionWidth, tooltip: "Makes it appear beside you. Only you see it."))
        {
            service.AskSummon(companion);
        }

        ImGui.SameLine(0f, 6f * scale);
        if (view.Out)
        {
            var staying = view.Mode == CompanionMode.Staying;
            if (Ui.IconButton("staycome", staying ? FontAwesomeIcon.Walking : FontAwesomeIcon.MapMarkerAlt,
                    staying ? "Come here: it walks to you." + (companion.Follows ? " Then it follows you again." : string.Empty) : "Stay here: it stays where it is until you call it."))
                service.AskStayOrCome(companion);
        }
        else
        {
            ImGui.Dummy(new Vector2(frame, frame));
        }

        ImGui.SameLine(0f, 2f * scale);
        var open = ReferenceEquals(companionOpen, companion);
        if (Ui.IconButton("details", FontAwesomeIcon.SlidersH, open ? "Fold its settings away." : "Its name, its look and what it does.", open ? Theme.Pink : null))
            companionOpen = open ? null : companion;

        if (!string.IsNullOrEmpty(view.Note))
            Ui.Wrapped(view.Note, Theme.Warn);
    }

    /// <summary> Everything about one companion, a row each. </summary>
    private void DrawCompanionDetails(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        var scale = Theme.Scale;
        var active = view.Out || view.ComingBack;
        var looks = service.Looks;
        looks.Refresh();

        Ui.RowLine();
        ImGui.Indent(17f * scale);

        // ---- its name ----
        if (!ReferenceEquals(companionNamed, companion))
        {
            companionNamed = companion;
            companionName = companion.Name;
        }

        Ui.BeginRow("Name", "Its name in the game: two words of letters, like any character's. Glamourer and Penumbra know it by this name too, so you can also give it a design or a collection there yourself.", Ui.RowControl);
        ImGui.BeginDisabled(active);
        ImGui.InputText("##name", ref companionName, 32);
        var typed = ImGui.IsItemDeactivatedAfterEdit();
        ImGui.EndDisabled();
        if (active && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip("Dismiss it first to give it another name.");
        Ui.EndRow();

        var tidy = CompanionNames.Tidy(companionName);
        var nameProblem = tidy == companion.Name ? string.Empty : service.NameProblem(companion, tidy);
        if (nameProblem.Length > 0)
            Ui.Wrapped(nameProblem, Theme.Warn);
        else if (typed && tidy != companion.Name && service.Rename(companion, tidy))
            companionName = tidy;

        // ---- its look ----
        Ui.BeginRow("Look", "What it wears and how its body is made. \"Me, as I look now\" copies your character the moment it is summoned, glamour included. A design is one of your own from Glamourer. With \"Glamourer's own choice\" Entwine leaves it alone: it then looks like your character without glamour, unless you give its name a design in Glamourer.", Ui.RowControl);
        var lookShown = companion.Look switch
        {
            CompanionLook.Me => LookMe,
            CompanionLook.Leave => LookLeave,
            _ => companion.DesignName.Length > 0 ? companion.DesignName : "A design",
        };
        if (ImGui.BeginCombo("##look", lookShown, ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.Selectable(LookMe, companion.Look == CompanionLook.Me))
                LookChanged(service, companion, () => companion.Look = CompanionLook.Me);
            if (ImGui.Selectable(LookLeave, companion.Look == CompanionLook.Leave))
                LookChanged(service, companion, () => companion.Look = CompanionLook.Leave);
            if (PickFrom("My designs", looks.Designs, looks.Glamourer ? "You have no designs yet." : "Glamourer is not here.",
                    companion.Look == CompanionLook.Design ? companion.Design : Guid.Empty) is { } design)
                LookChanged(service, companion, () => (companion.Look, companion.Design, companion.DesignName) = (CompanionLook.Design, design.Id, design.Name));
            ImGui.EndCombo();
        }

        Ui.EndRow();

        Ui.BeginRow("Mods", "The Penumbra collection its mods come from. \"Same collection as mine\" is the one your own character uses. Penumbra remembers it as an assignment for the companion's name. With \"Penumbra's own choice\" Entwine leaves that to what you set up in Penumbra yourself.", Ui.RowControl);
        var modsShown = companion.Collection switch
        {
            CompanionCollection.Mine => ModsMine,
            CompanionCollection.Leave => ModsLeave,
            _ => companion.CollectionName.Length > 0 ? companion.CollectionName : "A collection",
        };
        if (ImGui.BeginCombo("##mods", modsShown, ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.Selectable(ModsMine, companion.Collection == CompanionCollection.Mine))
                LookChanged(service, companion, () => companion.Collection = CompanionCollection.Mine);
            if (ImGui.Selectable(ModsLeave, companion.Collection == CompanionCollection.Leave))
                LookChanged(service, companion, () => companion.Collection = CompanionCollection.Leave);
            if (PickFrom("My collections", looks.Collections, "Penumbra is not here.",
                    companion.Collection == CompanionCollection.Chosen ? companion.CollectionId : Guid.Empty) is { } collection)
                LookChanged(service, companion, () => (companion.Collection, companion.CollectionId, companion.CollectionName) = (CompanionCollection.Chosen, collection.Id, collection.Name));
            ImGui.EndCombo();
        }

        Ui.EndRow();

        Ui.BeginRow("Body shape", "A Customize+ profile for its body. \"Same profile as mine\" is the one active on your own character when it is summoned. With \"Customize+'s own choice\" Entwine gives it none.", Ui.RowControl);
        var bodyShown = companion.Profile switch
        {
            CompanionProfile.Leave => BodyLeave,
            CompanionProfile.Mine => BodyMine,
            _ => companion.ProfileName.Length > 0 ? companion.ProfileName : "A profile",
        };
        if (ImGui.BeginCombo("##body", bodyShown, ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.Selectable(BodyLeave, companion.Profile == CompanionProfile.Leave))
                LookChanged(service, companion, () => companion.Profile = CompanionProfile.Leave);
            if (ImGui.Selectable(BodyMine, companion.Profile == CompanionProfile.Mine))
                LookChanged(service, companion, () => companion.Profile = CompanionProfile.Mine);
            if (PickFrom("My profiles", looks.Profiles, looks.Customize ? "You have no profiles yet." : "Customize+ is not here.",
                    companion.Profile == CompanionProfile.Chosen ? companion.ProfileId : Guid.Empty) is { } profile)
                LookChanged(service, companion, () => (companion.Profile, companion.ProfileId, companion.ProfileName) = (CompanionProfile.Chosen, profile.Id, profile.Name));
            ImGui.EndCombo();
        }

        Ui.EndRow();

        // ---- what it does ----
        var follows = companion.Follows;
        if (Ui.SwitchRow("Follows me", "It keeps a spot beside you and walks or runs along when you move off. Step up to it and it stays where it stands, so you can touch. Off: it stays where it is. The pin button on its line makes it stay for now, or calls it to you.", ref follows))
        {
            companion.Follows = follows;
            Config.Save();
            service.AskFollowChanged(companion);
        }

        var stays = companion.StaysThroughZones;
        if (Ui.SwitchRow("Stays with me through zone changes", "The game removes it whenever you change zone. On: it is summoned again by itself once you have arrived. Off: it is gone until you summon it.", ref stays))
        {
            companion.StaysThroughZones = stays;
            Config.Save();
        }

        var mirrors = companion.Mirrors;
        if (Ui.SwitchRow("Does what I do", "It plays the emotes you start yourself: wave and it waves, dance and it dances along until you stop.", ref mirrors))
        {
            companion.Mirrors = mirrors;
            Config.Save();
        }

        // ---- an emote of its own ----
        var emotes = service.Emotes;
        var has = emotes.TryGet(companion.Emote, out var chosen);
        var frame = ImGui.GetFrameHeight();
        Ui.BeginRow("Emote", "An emote for it to play. Picking one plays it at once; the button plays it again. A dance or a pose goes on until it has to walk, or until you stop it with the same button.", Ui.RowControl);
        ImGui.SetNextItemWidth(Ui.RowControl - frame - 4f * scale);
        if (ImGui.BeginCombo("##emote", has ? chosen.Name : "Pick one", ImGuiComboFlags.HeightLarge))
        {
            if (PickEmote(emotes, companion.Emote) is { } emote)
            {
                companion.Emote = emote.Id;
                Config.Save();
                if (view.Out)
                    service.AskPlay(companion, emote);
            }

            ImGui.EndCombo();
        }

        ImGui.SameLine(0f, 4f * scale);
        var can = view.Out && (has || view.Looping);
        if (Ui.IconButton("play", view.Looping ? FontAwesomeIcon.Stop : FontAwesomeIcon.Play,
                !view.Out ? "Summon it first." : view.Looping ? "Stop what it is playing." : has ? $"Play {chosen.Name}." : "Pick an emote first.", can ? Theme.Pink : Theme.Faint) && can)
        {
            if (view.Looping)
                service.AskStopEmote(companion);
            else
                service.AskPlay(companion, chosen);
        }

        Ui.EndRow();

        // ---- its parts, and deleting it ----
        ImGui.Spacing();
        if (Ui.Button("Parts", FontAwesomeIcon.HandPaper, tooltip: "Its hands, the places it may be touched and everything else it links with: set up like any character, in the settings."))
            plugin.OpenSettings(SettingsWindow.Page.Others, companion.Name);

        var asking = ReferenceEquals(companionDelete, companion) && Environment.TickCount64 - companionDeleteAt < 4000;
        var label = asking ? "Really delete?" : "Delete";
        ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(label, FontAwesomeIcon.TrashAlt));
        if (Ui.Button($"{label}###delete", FontAwesomeIcon.TrashAlt, tooltip: asking ? "Click again to delete this companion for good." : "Deletes this companion. Its parts stay saved under its name."))
        {
            if (asking)
            {
                service.AskDelete(companion);
                companionOpen = null;
                companionDelete = null;
            }
            else
            {
                companionDelete = companion;
                companionDeleteAt = Environment.TickCount64;
            }
        }

        ImGui.Unindent(17f * scale);
        ImGui.Spacing();
    }

    /// <summary> A change to a companion's look: saved, and put on it at once when it is out. </summary>
    private void LookChanged(CompanionService service, CompanionConfig companion, Action change)
    {
        change();
        Config.Save();
        service.AskLookChanged(companion);
    }

    /// <summary> Inside an open drop-down: a titled list of the user's own things to pick from, with a search box when it is long. </summary>
    private LookChoice? PickFrom(string title, List<LookChoice> choices, string whenEmpty, Guid current)
    {
        LookChoice? picked = null;
        ImGui.Spacing();
        ImGui.TextColored(Theme.Faint, title);
        ImGui.Separator();
        if (choices.Count == 0)
        {
            ImGui.TextColored(Theme.Muted, whenEmpty);
            return null;
        }

        var search = choices.Count > 12;
        if (search)
        {
            if (ImGui.IsWindowAppearing())
                companionFilter = string.Empty;

            ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X, 160f * Theme.Scale));
            ImGui.InputTextWithHint("##search", "search", ref companionFilter, 48);
        }

        ImGui.PushID(title);
        foreach (var choice in choices)
        {
            if (search && companionFilter.Length > 0 && !choice.Name.Contains(companionFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            ImGui.PushID(choice.Id.GetHashCode());
            if (ImGui.Selectable(choice.Name, choice.Id == current))
                picked = choice;
            ImGui.PopID();
        }

        ImGui.PopID();
        return picked;
    }

    /// <summary> Inside an open drop-down: every emote by name, with a search box. </summary>
    private EmoteChoice? PickEmote(EmoteBook emotes, uint current)
    {
        if (emotes.Choices.Count == 0)
        {
            ImGui.TextColored(Theme.Muted, "The emotes could not be read.");
            return null;
        }

        if (ImGui.IsWindowAppearing())
        {
            companionFilter = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X, 160f * Theme.Scale));
        ImGui.InputTextWithHint("##search", "search, e.g. wave or dance", ref companionFilter, 48);

        EmoteChoice? picked = null;
        foreach (var emote in emotes.Choices)
        {
            if (companionFilter.Length > 0 && !emote.Name.Contains(companionFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            ImGui.PushID((int)emote.Id);
            if (ImGui.Selectable(emote.Name, emote.Id == current))
                picked = emote;
            ImGui.PopID();
        }

        return picked;
    }
}
