using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary>
/// The Companions tab: the user's own characters as a list, each on one line with its Summon or Dismiss button, and
/// everything about the one that is picked in a card of its own: under the list, or beside it in a wide window.
/// </summary>
internal sealed partial class MainWindow
{
    private const string LookMe = "Me, as I look now";
    private const string LookLeave = "Glamourer's own choice";
    private const string ModsMine = "Same collection as mine";
    private const string ModsLeave = "Penumbra's own choice";
    private const string BodyLeave = "Customize+'s own choice";
    private const string BodyMine = "Same profile as mine";

    private static readonly string[] GazeChoices = ["Never", "When I pick it", "Always"];

    // Whose details show, whose name is being typed, and who is about to be deleted.
    private CompanionConfig? companionOpen;
    private CompanionConfig? companionNamed;
    private string companionName = string.Empty;
    private string companionFilter = string.Empty;
    private CompanionConfig? companionDelete;
    private long companionDeleteAt;

    /// <summary> Picks the companion whose details show. The preview takes its pictures with it. </summary>
    internal void ShowCompanion(CompanionConfig? companion) => companionOpen = companion;

    private void DrawCompanionsTab()
    {
        var service = plugin.Companions;
        if (service == null)
            return;

        var scale = Theme.Scale;
        var list = Config.Companions ?? [];
        if (list.Count == 0)
        {
            DrawNoCompanions(service);
            return;
        }

        // One is always picked: the one last clicked, or the first.
        if (companionOpen == null || !list.Contains(companionOpen))
            companionOpen = list[0];
        var picked = companionOpen;

        // In a wide window the details stand beside the list; otherwise under it.
        var width = ImGui.GetContentRegionAvail().X;
        var beside = width >= 760f * scale;
        if (!beside)
        {
            DrawCompanionList(service, list);
            DrawCompanionDetails(service, picked, service.View(picked));
            DrawPairsCompanions(service);
            return;
        }

        var left = MathF.Min(MathF.Max(width * 0.42f, 330f * scale), 420f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("companion-list", new Vector2(left, 0f), false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            DrawCompanionList(service, list);
            DrawPairsCompanions(service);
        }

        ImGui.EndChild();

        ImGui.SameLine(0f, 8f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        shown = ImGui.BeginChild("companion-details", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
            DrawCompanionDetails(service, picked, service.View(picked));
        ImGui.EndChild();
    }

    private const string CompanionsHelp = "Characters of your own that you summon beside you. They walk with you, and hold hands, hug and touch like anybody else in the scene. They are made on your computer and the game's server is told nothing, so nobody else in the game sees them; only your pairs in Entwine do, while you are near each other, if you let them (the switch under the list). Up to four can be out at once. They step aside for GPose and cutscenes and come back after.";

    private const string ShowToPairsHelp = "While you are near each other, your pairs in Entwine (auto-paired ones too) see your companions that are out: their Entwine shows the same companion on their screen, and it follows you and plays what yours plays there. They see its look as the game has it: body, gear and weapons, without your mods. A companion that is a copy of you looks as modded as you do for a pair whose sync plugin syncs you. A pair you share nothing with sees none. It goes through the mailbox, locked for each pair, like your setup. Off: your pairs see none of them.";

    /// <summary> Nobody yet: what companions are, and the one button that makes the first. </summary>
    private void DrawNoCompanions(CompanionService service)
    {
        var scale = Theme.Scale;
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.Dummy(new Vector2(0f, 26f * scale));

        var min = ImGui.GetCursorScreenPos();
        Ui.Rings(ImGui.GetWindowDrawList(), min + new Vector2(width * 0.5f, 26f * scale), 22f * scale, 5f * scale, 0.55f);
        ImGui.Dummy(new Vector2(width, 60f * scale));

        Centred("No companions yet", Theme.Text);
        ImGui.Dummy(new Vector2(0f, 2f * scale));
        Centred("A character of your own, summoned beside you.", Theme.Muted);
        Centred("Only you and your pairs see it.", Theme.Muted);
        ImGui.Dummy(new Vector2(0f, 10f * scale));

        const string label = "New companion";
        var button = Ui.ButtonWidth(label, FontAwesomeIcon.Plus);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (width - button - ImGui.GetFrameHeight()) * 0.5f);
        if (Ui.Button(label, FontAwesomeIcon.Plus, primary: true, tooltip: "It starts out looking like you. Its name, its look and what it does are yours to choose."))
        {
            if (service.New() is { } made)
                companionOpen = made;
        }

        Ui.Help(CompanionsHelp);
        ImGui.Dummy(new Vector2(0f, 14f * scale));
        DrawPairsCompanions(service);
    }

    /// <summary> The list: a heading with the New button, then every companion on a line of its own. </summary>
    private void DrawCompanionList(CompanionService service, List<CompanionConfig> list)
    {
        var scale = Theme.Scale;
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
        Ui.Help(CompanionsHelp);

        var full = list.Count >= CompanionConfig.MaxSaved;
        ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth("New", FontAwesomeIcon.Plus));
        ImGui.BeginDisabled(full);
        if (Ui.Button("New", FontAwesomeIcon.Plus,
                tooltip: full ? $"{CompanionConfig.MaxSaved} companions can be saved." : "A new companion. It starts out looking like you."))
        {
            if (service.New() is { } made)
                companionOpen = made;
        }

        ImGui.EndDisabled();
        ImGui.Dummy(new Vector2(0f, 2f * scale));

        for (var i = 0; i < list.Count; i++)
        {
            ImGui.PushID(i);
            DrawCompanionRow(service, list[i], service.View(list[i]));
            ImGui.PopID();
        }

        // Whether pairs see them: one line under the list it is about.
        Ui.RowLine();
        var toPairs = Config.ShowCompanionsToPairs;
        if (Ui.SwitchRow("Pairs see my companions", ShowToPairsHelp, ref toPairs))
        {
            Config.ShowCompanionsToPairs = toPairs;
            Config.Save();
            FileLog.Write(toPairs ? "companions: your pairs see your companions again" : "companions: your pairs see none of your companions from now");
        }

        Ui.EndCard();
    }

    /// <summary>
    /// The pairs' companions near the user, each on a line: shown, with a button to hide it; hidden, with a button to
    /// show it again; or not shown, and why. Nothing while there are none.
    /// </summary>
    private void DrawPairsCompanions(CompanionService service)
    {
        var views = service.PairCompanions();
        if (views.Count == 0)
            return;

        var scale = Theme.Scale;
        var anyShown = views.Exists(view => view.Out);
        if (!Ui.BeginCard("pairs-companions", anyShown ? Theme.Blue : null))
        {
            Ui.EndCard();
            return;
        }

        Ui.Icon(FontAwesomeIcon.UserFriends, Theme.Blue);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Pairs' companions");
        Ui.Help($"The companions of your pairs near you, as their Entwine says they are out. They are made on your computer like your own, follow their owner and play what they play there; you can touch, hold and hug one as its owner allows you to touch them, and what you do to it stays on your screen. Each shows its look as the game has it, without mods; one that is a copy of its owner also wears the mods your sync plugin gives that owner. Hide one for as long as Entwine runs. At most {Config.PairsCompanionsMost} show at once; that and the switch for all of them are on the Pairs page of the settings.");
        ImGui.Dummy(new Vector2(0f, 2f * scale));

        for (var i = 0; i < views.Count; i++)
        {
            ImGui.PushID(1000 + i);
            DrawPairCompanionRow(service, views[i]);
            ImGui.PopID();
        }

        Ui.EndCard();
    }

    /// <summary> One pair's companion on one line: whether it shows, its name, whose it is, what it does, and Hide or Show. </summary>
    private static void DrawPairCompanionRow(CompanionService service, PairCompanionView view)
    {
        var scale = Theme.Scale;
        var row = view.Row;
        var owner = row.OwnerName.Split(' ')[0];
        var buttonWidth = MathF.Max(Ui.ButtonWidth("Hide"), Ui.ButtonWidth("Show"));
        var rightStart = ImGui.GetContentRegionMax().X - buttonWidth;

        Ui.Dot(view.Out && view.Drawn ? Theme.Good : view.Out ? Theme.Warn : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();

        var look = row.Modded ? $"A copy of {owner}, wearing the look and mods your sync plugin gives {owner}." : $"Its look as the game has it: body, gear and weapons, without {owner}'s mods.";
        var (pill, colour, tip) = row.Status switch
        {
            MirrorStatus.Hidden => ("hidden", Theme.Faint, "You hid it. Show brings it back."),
            MirrorStatus.NotShown => ("not shown", Theme.Faint, $"Not shown: {row.Why}."),
            _ when !view.Out => ("waiting", Theme.Muted, $"It appears as soon as you stand in the world. {look}"),
            _ when !view.Drawn => ("appearing", Theme.Muted, $"The game is making it. {look}"),
            _ when view.StandingIn => ("in their place", Theme.Lilac, $"It stands in {owner} for their emote. {look}"),
            _ when view.Seated => ("resting", Theme.Muted, $"It sits or lies, as on {owner}'s screen. {look}"),
            _ => view.Mode == CompanionMode.Staying
                ? ("staying", Theme.Muted, $"It stays where it stays on {owner}'s screen. {look}")
                : ("following", Theme.Blue, $"It keeps its spot beside {owner}. {look}"),
        };

        var whose = $"{owner}'s";
        var pillWidth = Ui.PillWidth(pill) + 8f * scale;
        var whoseWidth = ImGui.CalcTextSize(whose).X + 6f * scale;
        var room = rightStart - ImGui.GetCursorPosX() - 10f * scale;
        var showWhose = room - pillWidth - whoseWidth >= 70f * scale;
        var shown = Ui.Fit(view.Shown, room - pillWidth - (showWhose ? whoseWidth : 0f));
        ImGui.TextColored(row.Status == MirrorStatus.Shown ? Theme.Text : Theme.Muted, shown);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(view.Shown != row.Original ? $"{row.OwnerName}'s companion {row.Original}, called {view.Shown} here because its own name is taken here." : $"{row.OwnerName}'s companion.");
        if (showWhose)
        {
            ImGui.SameLine(0f, 6f * scale);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, whose);
        }

        ImGui.SameLine(0f, 8f * scale);
        Ui.Pill(pill, colour, tip);

        if (row.Status == MirrorStatus.NotShown)
            return;

        ImGui.SameLine(rightStart);
        var hidden = row.Status == MirrorStatus.Hidden;
        if (Ui.Button(hidden ? "Show" : "Hide", width: buttonWidth, tooltip: hidden ? "Shows it again." : $"Takes it away from your screen for as long as Entwine runs. {owner} is not told."))
            service.AskHideMirror(row.Key, !hidden);
    }

    /// <summary> One companion on one line: whether it is out, its name, what it is doing, and its buttons. A click on the line picks it. </summary>
    private void DrawCompanionRow(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        var scale = Theme.Scale;
        var active = view.Out || view.ComingBack;
        var picked = ReferenceEquals(companionOpen, companion);
        var frame = ImGui.GetFrameHeight();
        var actionWidth = MathF.Max(Ui.ButtonWidth("Dismiss"), Ui.ButtonWidth("Summon"));
        var rightStart = ImGui.GetContentRegionMax().X - actionWidth - frame * 2f - 8f * scale;

        // The line as a whole picks the companion; the one picked is marked, as is the one under the mouse.
        var start = ImGui.GetCursorPos();
        var min = ImGui.GetCursorScreenPos() - new Vector2(5f * scale, 1f * scale);
        var max = new Vector2(ImGui.GetWindowPos().X + rightStart - 4f * scale, min.Y + frame + 2f * scale);
        if (ImGui.InvisibleButton("pick", new Vector2(MathF.Max(rightStart - start.X - 6f * scale, 10f), frame)))
            companionOpen = companion;

        // What lies on the line (the word for what it is doing) keeps its own explanation under the mouse.
        ImGui.SetItemAllowOverlap();
        var hovered = ImGui.IsItemHovered();
        if (picked || hovered)
            ImGui.GetWindowDrawList().AddRectFilled(min, max, Theme.U32(Theme.Raised, picked ? 0.9f : 0.45f), 5f * scale);
        ImGui.SetCursorPos(start);

        Ui.Dot(view.Out && view.Drawn ? Theme.Good : active ? Theme.Warn : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();

        // What it is doing, in a word, when there is room for it beside the name.
        var (pill, colour, tip) = !active ? (string.Empty, Theme.Faint, string.Empty)
            : view.ComingBack ? ("coming back", Theme.Warn, "It was out, and comes back by itself once you stand in the world again.")
            : !view.Drawn ? ("appearing", Theme.Muted, "The game is making it.")
            : view.StandingIn ? ("in your place", Theme.Lilac, "It stands exactly where you stand for your emote, and steps back out when the emote is over.")
            : view.Seated ? ("resting", Theme.Muted, "It sits or lies where it is, and does not follow until it stands: stop its pose, pick Stand pose 1, or call it.")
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
        ImGui.TextColored(active || picked ? Theme.Text : Theme.Muted, shown);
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
        else if (Ui.Button("Summon", width: actionWidth, tooltip: Config.ShowCompanionsToPairs ? "Makes it appear beside you. Only you and your pairs in Entwine see it." : "Makes it appear beside you. Only you see it."))
        {
            service.AskSummon(companion);
        }

        ImGui.SameLine(0f, 6f * scale);
        if (view.Out)
        {
            if (Ui.IconButton("target", FontAwesomeIcon.Eye,
                    view.Targeted ? "Picked. Click to let it go." : "Pick it" + (companion.LooksAtMe == CompanionGaze.WhenTargeted ? ": it looks at you while it is picked." : ".") + " Only Entwine knows: it is never the game's target, so nothing of it reaches the game's server.",
                    view.Targeted ? Theme.Pink : null))
                service.AskTarget(companion);

            ImGui.SameLine(0f, 2f * scale);
            var staying = view.Mode == CompanionMode.Staying || view.Seated;
            if (Ui.IconButton("staycome", staying ? FontAwesomeIcon.Walking : FontAwesomeIcon.MapMarkerAlt,
                    staying ? (view.Seated ? "Come here: it gets up and walks to you." : "Come here: it walks to you.") + (companion.Follows ? " Then it follows you again." : string.Empty)
                        : "Stay here: it stays where it is until you call it."))
                service.AskStayOrCome(companion);
        }
        else
        {
            ImGui.Dummy(new Vector2(frame * 2f + 2f * scale, frame));
        }

        // A look that could not be put on, and why, with the way to try once more.
        if (view.Out && !string.IsNullOrEmpty(view.LookProblem))
        {
            const string again = "Try again";
            var buttonWidth = Ui.ButtonWidth(again);
            var lineStart = ImGui.GetCursorPos();
            ImGui.AlignTextToFramePadding();
            ImGui.PushTextWrapPos(ImGui.GetContentRegionMax().X - buttonWidth - 10f * scale);
            ImGui.TextColored(Theme.Warn, view.LookProblem);
            ImGui.PopTextWrapPos();
            var lineEnd = ImGui.GetCursorPos();
            ImGui.SetCursorPos(new Vector2(ImGui.GetContentRegionMax().X - buttonWidth, lineStart.Y));
            if (Ui.Button(again, tooltip: "Puts its look on once more: its collection, what it wears and its body shape."))
                service.AskLookAgain(companion);
            ImGui.SetCursorPos(new Vector2(lineStart.X, MathF.Max(lineEnd.Y, lineStart.Y + frame + ImGui.GetStyle().ItemSpacing.Y)));
            ImGui.Dummy(Vector2.Zero);
        }

        if (!string.IsNullOrEmpty(view.Note))
            Ui.Wrapped(view.Note, Theme.Warn);
    }

    /// <summary> A small title above a group of rows in the details. </summary>
    private static void CompanionSection(string title)
    {
        ImGui.Dummy(new Vector2(0f, 2f * Theme.Scale));
        Ui.RowLine();
        ImGui.TextColored(Theme.Faint, title);
    }

    /// <summary> Everything about one companion in a card of its own, a row each. </summary>
    private void DrawCompanionDetails(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        var scale = Theme.Scale;
        var active = view.Out || view.ComingBack;
        var looks = service.Looks;
        looks.Refresh();

        ImGui.PushID("details");
        if (!Ui.BeginCard("companion", Theme.Pink))
        {
            Ui.EndCard();
            ImGui.PopID();
            return;
        }

        Ui.Icon(FontAwesomeIcon.SlidersH, Theme.Pink);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Ui.Fit(companion.Name, ImGui.GetContentRegionAvail().X - 4f * scale));
        ImGui.Dummy(new Vector2(0f, 1f * scale));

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
        CompanionSection("Its look");
        Ui.BeginRow("Look", "What it wears and how its body is made. \"Me, as I look now\" copies your character, glamour included, the moment the look is put on. A design is one of your own from Glamourer, worn over your own look. With \"Glamourer's own choice\" Entwine leaves it alone: it then looks like your character without glamour, unless you give its name a design in Glamourer.", Ui.RowControl);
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

        Ui.BeginRow("Body shape", "A Customize+ profile for its body. \"Same profile as mine\" is the one active on your own character when the look is put on. With \"Customize+'s own choice\" Entwine gives it none.", Ui.RowControl);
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
        CompanionSection("What it does");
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

        var gaze = (int)companion.LooksAtMe;
        if (Ui.ChoiceRow("Looks at me", "It turns its head and eyes toward you, and a little of its upper body when you stand far to one side. \"When I pick it\": while it is picked with the eye button on its line, which only Entwine knows of (it is never the game's target). Not from behind its back, not while it hugs, plays an emote, sleeps or stands in your place. Entwine has to be switched on: it is done with its bones.", ref gaze, GazeChoices))
        {
            companion.LooksAtMe = (CompanionGaze)gaze;
            Config.Save();
        }

        var mirrors = companion.Mirrors;
        if (Ui.SwitchRow("Does what I do", "It plays the emotes you start yourself: wave and it waves, dance and it dances along until you stop. It sits down, lies down and changes pose with you too.", ref mirrors))
        {
            companion.Mirrors = mirrors;
            Config.Save();
        }

        // ---- an emote or a pose of its own ----
        var emotes = service.Emotes;
        var has = emotes.TryGet(companion.Emote, out var chosen);
        var frame = ImGui.GetFrameHeight();
        Ui.BeginRow("Emote or pose", "An emote or a pose for it to play. Picking one plays it at once; the button plays it again. A dance or a way of standing goes on until it has to walk, or until you stop it with the same button. Sitting and lying it stays where it is and does not follow, until you stop the pose, pick Stand pose 1, or call it with the button on its line.", Ui.RowControl);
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
                !view.Out ? "Summon it first." : view.Seated ? "Stand up." : view.Looping ? "Stop what it is playing." : has ? $"Play {chosen.Name}." : "Pick an emote or a pose first.", can ? Theme.Pink : Theme.Faint) && can)
        {
            if (view.Looping)
                service.AskStopEmote(companion);
            else
                service.AskPlay(companion, chosen);
        }

        Ui.EndRow();

        var standsIn = companion.StandsInMe;
        var canStandIn = companion.Mirrors || (has && !chosen.StandsUp);
        ImGui.BeginDisabled(!canStandIn && !standsIn);
        if (Ui.SwitchRow("Stands in me for emotes", "Whenever you start an emote, it is put exactly where you stand, facing the same way, and plays its own from the start: the same emote with \"Does what I do\" on, otherwise the one picked above. Animations made for two characters then line up. It stays in your place while your emote lasts, sitting and lying too, and steps back out after. Needs \"Does what I do\" or a picked emote.", ref standsIn))
        {
            companion.StandsInMe = standsIn;
            Config.Save();
        }

        ImGui.EndDisabled();

        // ---- its parts, and deleting it ----
        ImGui.Dummy(new Vector2(0f, 2f * scale));
        Ui.RowLine();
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

        Ui.EndCard();
        ImGui.PopID();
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

    /// <summary>
    /// Inside an open drop-down: the poses first, a group for each kind (standing, sitting on a chair, sitting on
    /// the ground, asleep), then every emote by name; with a search box that looks through all of them.
    /// </summary>
    private EmoteChoice? PickEmote(EmoteBook emotes, uint current)
    {
        if (emotes.Choices.Count == 0 && emotes.Poses.Count == 0)
        {
            ImGui.TextColored(Theme.Muted, "The emotes could not be read.");
            return null;
        }

        if (ImGui.IsWindowAppearing())
        {
            companionFilter = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X, 180f * Theme.Scale));
        ImGui.InputTextWithHint("##search", "search, e.g. wave or ground", ref companionFilter, 48);

        EmoteChoice? picked = null;
        var any = false;
        foreach (var group in emotes.Poses)
        {
            var titled = false;
            foreach (var pose in group.Poses)
            {
                if (companionFilter.Length > 0 && !pose.Name.Contains(companionFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!titled)
                {
                    titled = true;
                    PickTitle(group.Title);
                }

                any = true;
                ImGui.PushID(unchecked((int)pose.Id));
                if (ImGui.Selectable(pose.Name, pose.Id == current))
                    picked = pose;
                ImGui.PopID();
            }
        }

        var emotesTitled = false;
        foreach (var emote in emotes.Choices)
        {
            if (companionFilter.Length > 0 && !emote.Name.Contains(companionFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!emotesTitled)
            {
                emotesTitled = true;
                PickTitle("Emotes");
            }

            any = true;
            ImGui.PushID(unchecked((int)emote.Id));
            if (ImGui.Selectable(emote.Name, emote.Id == current))
                picked = emote;
            ImGui.PopID();
        }

        if (!any)
            ImGui.TextColored(Theme.Muted, "Nothing by that name.");

        return picked;
    }

    private static void PickTitle(string title)
    {
        ImGui.Spacing();
        ImGui.TextColored(Theme.Faint, title);
        ImGui.Separator();
    }
}
