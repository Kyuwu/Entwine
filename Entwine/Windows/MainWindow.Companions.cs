using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The Companions tab: the user's own characters as a list, each on one line with its Summon or Dismiss button. </summary>
internal sealed partial class MainWindow
{
    private const string LookMe = "Me, as I look now";
    private const string LookLeave = "Glamourer's own choice";
    private const string CollectionMine = "Same collection as mine";
    private const string CollectionLeave = "Penumbra's own choice";
    private const string ProfileLeave = "Customize+'s own choice";
    private const string ProfileMine = "Same profile as mine";

    /// <summary> What the Profile row says while the look comes from an MCDF, which brings its own body. </summary>
    internal const string ProfileFromFile = "From the MCDF";

    /// <summary> For the checks: what the Collection row said last, and whether it was greyed. </summary>
    internal static string CollectionSeen { get; set; } = string.Empty;

    internal static bool CollectionGreyed { get; private set; }

    /// <summary> For the checks: what the Profile row said last, and whether it was greyed. </summary>
    internal static string ProfileSeen { get; set; } = string.Empty;

    internal static bool ProfileGreyed { get; private set; }

    private CompanionConfig? companionOpen;
    private CompanionConfig? companionNamed;
    private string companionName = string.Empty;
    private string companionFilter = string.Empty;
    private CompanionConfig? companionDelete;
    private long companionDeleteAt;

    /// <summary> Picks the companion whose details show. </summary>
    internal void ShowCompanion(CompanionConfig? companion) => companionOpen = companion;

    /// <summary> The button under a companion's details that opens its body. </summary>
    internal const string EditBodyLabel = "Edit body";

    /// <summary> The row that picks what a companion does for adults. </summary>
    internal const string RoleRowLabel = "What it does";

    /// <summary> For the checks: the details card's title, and what its role row showed ("" when it was not drawn). </summary>
    internal static string DetailsTitleSeen { get; private set; } = string.Empty;

    internal static string CompanionRoleSeen { get; private set; } = string.Empty;

    private static readonly PlayRole[] CompanionRoles = [PlayRole.Touch, PlayRole.Give, PlayRole.Receive, PlayRole.Both];

    /// <summary> What a companion does in adult play, on the user's screen only. Picked from its body the first time.
    /// Hidden with adult content off; a body that takes no part gets nothing. </summary>
    private void DrawCompanionRole(CompanionConfig companion)
    {
        CompanionRoleSeen = string.Empty;
        if (!Config.AdultContent)
            return;

        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            var member = deformer.Find(companion.Name);
            Ui.BeginRow(RoleRowLabel, "What it does with you and others for adults. Only on your screen.", Ui.RowControl);
            if (member is { Runtime.NoAdult: true })
            {
                CompanionRoleSeen = "Nothing for adults with this body.";
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Muted, CompanionRoleSeen);
                Ui.EndRow();
                return;
            }

            var setup = Config.SetupFor(companion.Name);
            var body = parts.BodyFor(companion.Name);
            if (setup.Role == PlayRole.Unset && body.Read && PlayRoles.Guess(body, setup) is { } guess)
            {
                PlayRoles.Pick(setup, guess.Role, body);
                if (guess.MouthOn)
                    PlayRoles.Choose(setup, setup.Role, mouthOn: true);
                Config.Save();
                deformer.Refresh();
                FileLog.Write($"companions: {companion.Name} does \"{PlayRoles.Name(guess.Role)}\", picked from its body ({guess.Because})");
            }

            var shown = PlayRoles.Name(setup.Role);
            CompanionRoleSeen = shown;
            if (ImGui.BeginCombo("##role", shown))
            {
                foreach (var role in CompanionRoles)
                {
                    if (ImGui.Selectable(PlayRoles.Name(role), PlayRoles.Effective(setup.Role) == role) && PlayRoles.Effective(setup.Role) != role)
                    {
                        PlayRoles.Pick(setup, role, body);
                        Config.Save();
                        deformer.Refresh();
                    }
                }

                ImGui.EndCombo();
            }

            Ui.EndRow();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 2f * Theme.Scale);
            ImGui.TextColored(Theme.Faint, "Only on your screen.");
        }
    }

    private static readonly string[] AtOnce = ["1 at once", "2 at once", "3 at once", "4 at once"];

    private bool companionOptionsOpen;

    /// <summary> Under the list, folded shut: what goes for every companion, the user's own and their pairs'. </summary>
    private void DrawCompanionOptions(CompanionService service)
    {
        if (!(SettingsWindow.BeginFold("companion-options", FontAwesomeIcon.SlidersH, "Options", ref companionOptionsOpen) || Ui.AllMoreOpen))
        {
            Ui.EndCard();
            return;
        }

        var paths = Config.CompanionPaths;
        if (Ui.SwitchRow("Walk round walls", "With the vnavmesh plugin they take the stairs too. Without it they come straight.", ref paths))
        {
            Config.CompanionPaths = paths;
            Config.Save();
            FileLog.Write(paths ? "companions: paths round walls on" : "companions: paths round walls off: companions come straight");
        }

        if (paths && !service.PathsPresent)
            Ui.Wrapped("vnavmesh is not installed.", Theme.Muted);

        var most = Math.Clamp(Config.PairsCompanionsMost, 1, AtOnce.Length) - 1;
        if (Ui.ChoiceRow("My pairs' companions", "How many of your pairs' companions show at once. The game has few slots for them.", ref most, AtOnce))
        {
            Config.PairsCompanionsMost = most + 1;
            Config.Save();
            service.AskReplan();
        }

        Ui.EndCard();
    }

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

        if (companionOpen == null || !list.Contains(companionOpen))
            companionOpen = list[0];
        var picked = companionOpen;

        var width = ImGui.GetContentRegionAvail().X;
        var beside = width >= 760f * scale;
        if (!beside)
        {
            DrawCompanionList(service, list);
            DrawCompanionDetails(service, picked, service.View(picked));
            DrawOrbiter();
            DrawPairsCompanions(service);
            DrawCompanionOptions(service);
            return;
        }

        var left = MathF.Min(MathF.Max(width * 0.42f, 330f * scale), 420f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.BeginChild("companion-list", new Vector2(left, 0f), false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            DrawCompanionList(service, list);
            DrawOrbiter();
            DrawPairsCompanions(service);
            DrawCompanionOptions(service);
            Ui.SeePage("companions-list");
        }

        ImGui.EndChild();

        ImGui.SameLine(0f, 8f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        shown = ImGui.BeginChild("companion-details", Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown)
        {
            DrawCompanionDetails(service, picked, service.View(picked));
            Ui.SeePage("companions-details");
        }

        ImGui.EndChild();
    }

    private const string CompanionsHelp = "Characters of your own, summoned beside you. You and your pairs see them. Up to four at once.";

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
        if (Ui.Button(label, FontAwesomeIcon.Plus, primary: true, tooltip: "It starts out looking like you. You pick its name, look and what it does."))
        {
            if (service.New() is { } made)
                companionOpen = made;
        }

        GuideMarks.Item("companions-new");

        Ui.Help(CompanionsHelp);
        ImGui.Dummy(new Vector2(0f, 14f * scale));
        DrawOrbiter();
        DrawPairsCompanions(service);
        DrawCompanionOptions(service);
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
        Search.Named("Companions", CompanionsHelp, title: true);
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

        GuideMarks.Item("companions-new");

        ImGui.EndDisabled();
        ImGui.Dummy(new Vector2(0f, 2f * scale));

        for (var i = 0; i < list.Count; i++)
        {
            ImGui.PushID(i);
            DrawCompanionRow(service, list[i], service.View(list[i]));
            ImGui.PopID();
        }

        Ui.EndCard();
    }

    /// <summary> The pairs' companions near the user, each on a line: shown, with a button to hide it; hidden, with a button to show it again; or not shown, and why. </summary>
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
        Search.Named("Pairs' companions", "Companions your pairs nearby have out.", title: true);
        Ui.Help($"Companions your pairs nearby have out. Touch them where their owner allows. At most {Config.PairsCompanionsMost} show at once.");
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
        if (Ui.Button(hidden ? "Show" : "Hide", width: buttonWidth, tooltip: hidden ? "Shows it again." : $"Hides it until Entwine restarts. {owner} is not told."))
            service.AskHideMirror(row.Key, !hidden);
    }

    /// <summary> The chip that says what a companion's pairs see of its look, and its tooltips. </summary>
    internal const string SyncedPill = "look synced";

    private const string SyncedTip = "Sync plugins send only one collection to others: yours. Pairs you sync with see this copy of you in it.";

    private const string NoSyncTip = "No sync plugin found: pairs see it without mods.";

    internal const string VanillaPill = "vanilla synced", SyncedShort = "synced", VanillaShort = "vanilla";

    private const string VanillaTip = "Sync plugins send only one collection to others: yours. Use the look \"Me, as I look now\" with your own collection for pairs to see it as you do.";

    /// <summary> For the offline checks: each companion's row as drawn last, with its chip and the chip that says what its pairs see of its look; empty for none. </summary>
    internal static List<(string Name, string Pill, string Synced)>? CompanionPillsSeen { get; set; }

    /// <summary> True when a sync plugin is there to carry the user's mods to their pairs; asked now and then while a row needs to know. </summary>
    private bool LookSynced()
    {
        if (plugin.Pairing is not { } pairing)
            return false;

        pairing.LookForSyncPlugins();
        return pairing.SyncPluginsFound.Count > 0;
    }

    /// <summary> One companion on one line: whether it is out, its name, what it is doing, and its buttons. </summary>
    private void DrawCompanionRow(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        var scale = Theme.Scale;
        var active = view.Out || view.ComingBack;
        var picked = ReferenceEquals(companionOpen, companion);
        var frame = ImGui.GetFrameHeight();
        var actionWidth = MathF.Max(Ui.ButtonWidth("Dismiss"), Ui.ButtonWidth("Summon"));
        var stayWidth = MathF.Max(Ui.ButtonWidth("Stay"), Ui.ButtonWidth("Come"));
        var rightStart = ImGui.GetContentRegionMax().X - actionWidth - frame - stayWidth - 10f * scale;

        var start = ImGui.GetCursorPos();
        var min = ImGui.GetCursorScreenPos() - new Vector2(5f * scale, 1f * scale);
        var max = new Vector2(ImGui.GetWindowPos().X + rightStart - 4f * scale, min.Y + frame + 2f * scale);
        if (ImGui.InvisibleButton("pick", new Vector2(MathF.Max(rightStart - start.X - 6f * scale, 10f), frame)))
            companionOpen = companion;

        ImGui.SetItemAllowOverlap();
        var hovered = ImGui.IsItemHovered();
        if (picked || hovered)
            ImGui.GetWindowDrawList().AddRectFilled(min, max, Theme.U32(Theme.Raised, picked ? 0.9f : 0.45f), 5f * scale);
        if (picked)
            ImGui.GetWindowDrawList().AddRectFilled(min, new Vector2(min.X + 3f * scale, max.Y), Theme.U32(Theme.Pink), 1.5f * scale);
        ImGui.SetCursorPos(start);

        Ui.Dot(view.Out && view.Drawn ? Theme.Good : active ? Theme.Warn : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();

        var (pill, colour, tip) = !active ? (string.Empty, Theme.Faint, string.Empty)
            : view.ComingBack ? ("coming back", Theme.Warn, "It comes back once you're in the world again.")
            : !view.Drawn ? ("appearing", Theme.Muted, "The game is making it.")
            : view.StandingIn ? ("in your place", Theme.Lilac, "It stands where you stand for your emote, then steps out.")
            : view.Seated ? ("resting", Theme.Muted, "It sits or lies here. Stop its pose or call it to make it follow.")
            : view.Mode switch
            {
                CompanionMode.Following => ("following", Theme.Blue, "It keeps its spot beside you."),
                CompanionMode.Coming => ("coming", Theme.Blue, "It is on its way to you."),
                _ => ("staying", Theme.Muted, "It stays where it is until you call it."),
            };

        // What its pairs see of it. A copy of the user is the one look a sync plugin carries: they have the user's mods already. Any other look goes without mods.
        var shared = view.Out && view.Drawn && Config.PairingEnabled;
        var synced = shared && companion.Look == CompanionLook.Me && LookSynced();
        var (syncPill, syncShort, syncColour, syncTip) = synced ? (SyncedPill, SyncedShort, Theme.Good, SyncedTip)
            : (VanillaPill, VanillaShort, Theme.Muted, companion.Look == CompanionLook.Me ? NoSyncTip : VanillaTip);

        var room = rightStart - ImGui.GetCursorPosX() - 8f * scale;
        var forName = 80f * scale;
        var pillWidth = pill.Length > 0 ? Ui.PillWidth(pill) + 8f * scale : 0f;
        var showPill = pill.Length > 0 && room - pillWidth >= forName;

        // In a narrow window the chip is one word, so it is there at the usual width too.
        if (room - pillWidth - Ui.PillWidth(syncPill) - 6f * scale < forName)
            syncPill = syncShort;
        var syncWidth = Ui.PillWidth(syncPill) + 6f * scale;
        var showSynced = shared && showPill && room - pillWidth - syncWidth >= forName;

        // No room for it at all: the state's own chip says it when pointed at.
        if (shared && !showSynced)
            tip = tip + "\n" + syncTip;
        var shown = Ui.Fit(companion.Name, room - (showPill ? pillWidth : 0f) - (showSynced ? syncWidth : 0f));
        ImGui.TextColored(active || picked ? Theme.Text : Theme.Muted, shown);
        if (showPill)
        {
            ImGui.SameLine(0f, 8f * scale);
            Ui.Pill(pill, colour, tip);
        }

        if (showSynced)
        {
            ImGui.SameLine(0f, 6f * scale);
            Ui.Pill(syncPill, syncColour, syncTip);
        }

        CompanionPillsSeen?.Add((companion.Name, showPill ? pill : string.Empty, showSynced ? syncPill : string.Empty));

        ImGui.SameLine(rightStart);
        if (active)
        {
            if (Ui.Button("Dismiss", width: actionWidth, tooltip: "Sends it away. It keeps its name, look and parts."))
                service.AskDismiss(companion.Name);
        }
        else if (Ui.Button("Summon", width: actionWidth, tooltip: "Appears beside you. Only you and your pairs see it."))
        {
            service.AskSummon(companion);
        }

        ImGui.SameLine(0f, 6f * scale);
        if (view.Out)
        {
            if (Ui.IconButton("target", FontAwesomeIcon.Crosshairs,
                    view.Targeted ? "The emote wheel plays for this one. Click to let it go." : "Pick it for the emote wheel.",
                    view.Targeted ? Theme.Pink : null))
                service.AskTarget(companion);

            ImGui.SameLine(0f, 4f * scale);
            var staying = view.Mode == CompanionMode.Staying || view.Seated;
            if (Ui.Button(staying ? "Come###staycome" : "Stay###staycome", width: stayWidth,
                    tooltip: staying ? (view.Seated ? (companion.Follows ? "It gets up and walks to you. Then it follows you again." : "It gets up and walks to you.") : (companion.Follows ? "It walks to you. Then it follows you again." : "It walks to you."))
                        : "It stays where it is until you call it."))
                service.AskStayOrCome(companion);
        }
        else
        {
            ImGui.Dummy(new Vector2(frame + 4f * scale + stayWidth, frame));
        }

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
            if (Ui.Button(again, tooltip: "Puts its look on again."))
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
        Search.Named(title, title: true);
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
            ScrollToEditBody();
            return;
        }

        Ui.Icon(FontAwesomeIcon.Walking, Theme.Pink);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(companion.Name);
        DetailsTitleSeen = companion.Name;
        Ui.RowLine();

        if (!ReferenceEquals(companionNamed, companion))
        {
            companionNamed = companion;
            companionName = companion.Name;
        }

        Ui.BeginRow("Name", "Two words, like any character's name. Glamourer and Penumbra know it by this name too.", Ui.RowControl);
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

        DrawCompanionRole(companion);

        CompanionSection("Its look");
        Ui.BeginRow("Look", "Your look now, glamour included, a Glamourer design of yours, an MCDF, or left to Glamourer.", Ui.RowControl);
        var lookShown = companion.Look switch
        {
            CompanionLook.Me => LookMe,
            CompanionLook.Leave => LookLeave,
            CompanionLook.File => LookFileShown(companion),
            _ => companion.DesignName.Length > 0 ? companion.DesignName : "A design",
        };
        if (ImGui.BeginCombo("##look", lookShown, ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.Selectable(LookMe, companion.Look == CompanionLook.Me))
                LookChanged(service, companion, () => companion.Look = CompanionLook.Me);
            if (ImGui.Selectable(LookLeave, companion.Look == CompanionLook.Leave))
                LookChanged(service, companion, () => companion.Look = CompanionLook.Leave);
            LookFileChoice(service, companion);
            if (PickFrom("My designs", looks.Designs, looks.Glamourer ? "You have no designs yet." : "Glamourer is not here.",
                    companion.Look == CompanionLook.Design ? companion.Design : Guid.Empty) is { } design)
                LookChanged(service, companion, () => (companion.Look, companion.Design, companion.DesignName) = (CompanionLook.Design, design.Id, design.Name));
            ImGui.EndCombo();
        }

        Ui.EndRow();
        DrawLookFileRow(service, companion);

        // As in Brio, an MCDF brings its mods and its body: the Collection and Profile rows are greyed while it is on, and say what it uses instead.
        var fromFile = companion.Look == CompanionLook.File && companion.LookFile.Length > 0;
        var temporary = McdfLook.CollectionName(companion.Name);
        Ui.BeginRow("Collection", "The Penumbra collection it wears: the same as yours, one you pick, or left to Penumbra.", Ui.RowControl);
        ImGui.BeginDisabled(fromFile);
        var collectionShown = fromFile ? temporary : companion.Collection switch
        {
            CompanionCollection.Mine => CollectionMine,
            CompanionCollection.Leave => CollectionLeave,
            _ => companion.CollectionName.Length > 0 ? companion.CollectionName : "A collection",
        };
        if (ImGui.BeginCombo("##collection", collectionShown, ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.Selectable(CollectionMine, companion.Collection == CompanionCollection.Mine))
                LookChanged(service, companion, () => companion.Collection = CompanionCollection.Mine);
            if (ImGui.Selectable(CollectionLeave, companion.Collection == CompanionCollection.Leave))
                LookChanged(service, companion, () => companion.Collection = CompanionCollection.Leave);
            if (PickFrom("My collections", looks.Collections, "Penumbra is not here.",
                    companion.Collection == CompanionCollection.Chosen ? companion.CollectionId : Guid.Empty) is { } collection)
                LookChanged(service, companion, () => (companion.Collection, companion.CollectionId, companion.CollectionName) = (CompanionCollection.Chosen, collection.Id, collection.Name));
            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        if (fromFile && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip($"Can't pick a collection while it wears an MCDF.\nThe file's mods are in a temporary one: {temporary}.");
        (CollectionSeen, CollectionGreyed) = (collectionShown, fromFile);
        Ui.EndRow();

        Ui.BeginRow("Profile", "The Customize+ profile for its body: your active one, one you pick, or none from Entwine.", Ui.RowControl);
        ImGui.BeginDisabled(fromFile);
        var profileShown = fromFile ? ProfileFromFile : companion.Profile switch
        {
            CompanionProfile.Leave => ProfileLeave,
            CompanionProfile.Mine => ProfileMine,
            _ => companion.ProfileName.Length > 0 ? companion.ProfileName : "A profile",
        };
        if (ImGui.BeginCombo("##profile", profileShown, ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.Selectable(ProfileMine, companion.Profile == CompanionProfile.Mine))
                LookChanged(service, companion, () => companion.Profile = CompanionProfile.Mine);
            if (ImGui.Selectable(ProfileLeave, companion.Profile == CompanionProfile.Leave))
                LookChanged(service, companion, () => companion.Profile = CompanionProfile.Leave);
            if (PickFrom("My profiles", looks.Profiles, looks.Customize ? "You have no profiles yet." : "Customize+ is not here.",
                    companion.Profile == CompanionProfile.Chosen ? companion.ProfileId : Guid.Empty) is { } profile)
                LookChanged(service, companion, () => (companion.Profile, companion.ProfileId, companion.ProfileName) = (CompanionProfile.Chosen, profile.Id, profile.Name));
            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        if (fromFile && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip("Can't pick a profile while it wears an MCDF: its body comes from the file.");
        (ProfileSeen, ProfileGreyed) = (profileShown, fromFile);
        Ui.EndRow();

        CompanionSection("With me");
        var follows = companion.Follows;
        if (Ui.SwitchRow("Follows me", "It walks along when you move off. Off: it stays where it is.", ref follows))
        {
            companion.Follows = follows;
            Config.Save();
            service.AskFollowChanged(companion);
        }

        DrawHandInHandRow(companion);
        DrawFollowDistanceRow(companion);

        var looksAtMe = companion.LooksAtMe != CompanionGaze.Never;
        if (Ui.SwitchRow("Looks at me", "It turns to you, head and eyes too. Off: it keeps facing where it is.", ref looksAtMe))
        {
            companion.LooksAtMe = looksAtMe ? CompanionGaze.Always : CompanionGaze.Never;
            Config.Save();
        }

        DrawWhenPettedRow(companion);

        CompanionSection("Emotes");
        var emotes = service.Emotes;
        var has = emotes.TryGet(companion.Emote, out var chosen);
        var frame = ImGui.GetFrameHeight();
        Ui.BeginRow("Emote or pose", "Plays at once when picked. A pose lasts until you stop it or call it.", Ui.RowControl);
        ImGui.SetNextItemWidth(Ui.RowControl - frame * 2f - 6f * scale);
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

        ImGui.SameLine(0f, 2f * scale);
        DrawWheelPin(service, companion, has ? chosen : null);
        Ui.EndRow();

        var mirrors = companion.Mirrors;
        if (Ui.SwitchRow("Does what I do", "It plays the emotes you start, and sits or lies with you.", ref mirrors))
        {
            companion.Mirrors = mirrors;
            Config.Save();
        }

        var standsIn = companion.StandsInMe;
        var canStandIn = companion.Mirrors || (has && !chosen.StandsUp);
        ImGui.BeginDisabled(!canStandIn && !standsIn);
        if (Ui.SwitchRow("Stands in me for emotes", "It stands where you are when you start an emote, so emotes for two line up.\nNeeds Does what I do or a picked emote.", ref standsIn))
        {
            companion.StandsInMe = standsIn;
            Config.Save();
        }

        ImGui.EndDisabled();

        ImGui.Dummy(new Vector2(0f, 2f * scale));
        Ui.RowLine();
        if (Ui.Button(EditBodyLabel, FontAwesomeIcon.UserEdit, tooltip: CompanionEditTip))
            GoToCharacter(companion.Name);
        GuideMarks.Item("companions-edit");

        var asking = ReferenceEquals(companionDelete, companion) && Environment.TickCount64 - companionDeleteAt < 4000;
        var label = asking ? "Really delete?" : "Delete";
        ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(label, FontAwesomeIcon.TrashAlt));
        if (Ui.Button($"{label}###delete", FontAwesomeIcon.TrashAlt, tooltip: asking ? "Click again to delete it for good." : "Deletes this companion. Its parts stay saved."))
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
        ScrollToEditBody();
    }

    /// <summary> The guide asks for Edit body: the bottom of the details comes into view when it is below what the tab shows, drawn or not. </summary>
    private static void ScrollToEditBody()
    {
        if (GuideMarks.TakeScroll("companions-edit") && ImGui.GetCursorScreenPos().Y > ImGui.GetWindowPos().Y + ImGui.GetWindowHeight())
            ImGui.SetScrollHereY(1f);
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

    /// <summary> Inside an open drop-down: the poses first, a group for each kind (standing, sitting on a chair, sitting on the ground, asleep), then every emote by name. </summary>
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
