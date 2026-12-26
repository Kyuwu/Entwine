using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> A companion's page on the Companions tab (see MainWindow.CompanionList.cs), what goes for all of them, and the companions of pairs. </summary>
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

    /// <summary> Picks the companion whose details show. </summary>
    internal void ShowCompanion(CompanionConfig? companion) => (companionOpen, friendOpen) = (companion, -1);

    /// <summary> Rows of its page: the Penumbra collection and the Customize+ profile by what they are for, and whom the emote wheel is for. </summary>
    internal const string ModsRow = "Mods", ShapeRow = "Body shape", WheelRow = "Emote wheel is for it";

    /// <summary> The button on a companion's page that opens its body. </summary>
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
        if (Ui.SwitchRow("Walk round walls", "With the MappingTheRealm plugin they take the stairs too. Without it they come straight.", ref paths))
        {
            Config.CompanionPaths = paths;
            Config.Save();
            FileLog.Write(paths ? "companions: paths round walls on" : "companions: paths round walls off: companions come straight");
        }

        if (paths && !service.PathsPresent)
            Ui.Wrapped("MappingTheRealm is not installed.", Theme.Muted);

        var targetable = Config.CompanionsTargetable;
        if (Ui.SwitchRow("Can be targeted", "Click one to target it, as you would a player. Not in fights or duties. Only you know: nothing of it is sent.", ref targetable))
        {
            Config.CompanionsTargetable = targetable;
            Config.Save();
            FileLog.Write(targetable ? "companions: can be targeted: on" : "companions: can be targeted: off");
        }

        var most = Math.Clamp(Config.PairsCompanionsMost, 1, AtOnce.Length) - 1;
        if (Ui.ChoiceRow("My pairs' companions", "How many of your pairs' companions show at once. The game has few slots for them.", ref most, AtOnce))
        {
            Config.PairsCompanionsMost = most + 1;
            Config.Save();
            service.AskReplan();
        }

        Ui.EndCard();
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
            NewCompanion(service);
        }

        Ui.Help(CompanionsHelp);
        ImGui.Dummy(new Vector2(0f, 14f * scale));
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

        Ui.Dot(view.Out && view.Drawn && view.NoMods.Length == 0 ? Theme.Good : view.Out ? Theme.Warn : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();

        var look = row.Modded ? $"A copy of {owner}, wearing the look and mods your sync plugin gives {owner}." : $"Its look as the game has it: body, gear and weapons, without {owner}'s mods.";
        var (pill, colour, tip) = row.Status switch
        {
            MirrorStatus.Hidden => ("hidden", Theme.Faint, "You hid it. Show brings it back."),
            MirrorStatus.NotShown => ("not shown", Theme.Faint, $"Not shown: {row.Why}."),
            _ when !view.Out => ("waiting", Theme.Muted, $"It appears as soon as you stand in the world. {look}"),
            _ when !view.Drawn => ("appearing", Theme.Muted, $"The game is making it. {look}"),
            _ when view.NoMods.Length > 0 => ("no mods", Theme.Warn, $"A copy of {owner} without their mods. {view.NoMods}"),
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

    /// <summary> What a companion's page says of what the user's pairs see of its look, and its tooltips. </summary>
    internal const string SyncedPill = "pairs see its look";

    private const string SyncedTip = "Sync plugins send only one collection to others: yours. Pairs you sync with see this copy of you in it.";

    private const string NoSyncTip = "No sync plugin found: pairs see it without mods.";

    internal const string VanillaPill = "pairs see it without mods";

    private const string VanillaTip = "Sync plugins send only one collection to others: yours. Use the look \"Me, as I look now\" with your own collection for pairs to see it as you do.";

    /// <summary> For the offline checks: each companion's row as drawn last, with what it does, empty while it is at home, and what its pairs see of its look. </summary>
    internal static List<(string Name, string Pill, string Synced)>? CompanionPillsSeen { get; set; }

    /// <summary> True when a sync plugin is there to carry the user's mods to their pairs; asked now and then while a row needs to know. </summary>
    private bool LookSynced()
    {
        if (plugin.Pairing is not { } pairing)
            return false;

        pairing.LookForSyncPlugins();
        return pairing.SyncPluginsFound.Count > 0;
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

        CompanionTop(service, companion, view);
        DetailsTitleSeen = companion.Name;
        PageParts("companion-parts", CompanionPages, ref companionPage);
        CompanionProblem(service, companion, view);
        if (Part(CompanionPages, 0, companionPage))
            CompanionLookPart(service, companion, looks, active);
        if (Part(CompanionPages, 1, companionPage))
            CompanionWithMePart(service, companion);
        if (Part(CompanionPages, 2, companionPage))
            CompanionEmotesPart(service, companion, view);
        CompanionRoleSeen = string.Empty;
        if (Part(CompanionPages, 3, companionPage))
        {
            DrawCompanionRole(companion);
            Ui.BeginRow("Body", "Its touch, its parts and how it jiggles. Its parts work only on your screen.", Ui.ButtonWidth(EditBodyLabel, FontAwesomeIcon.UserEdit));
            if (Ui.Button(EditBodyLabel, FontAwesomeIcon.UserEdit, tooltip: CompanionEditTip))
                GoToCharacter(companion.Name);
            GuideMarks.Item("companions-edit");
            Ui.EndRow();
        }

        Ui.EndCard();
        ImGui.PopID();
        ScrollToEditBody();
    }

    /// <summary> What the page said is wrong with it, for the checks. </summary>
    internal string CompanionProblemSeen { get; private set; } = string.Empty;

    /// <summary> Why it could not come, and why it does not look as it should, with a way to try that again. </summary>
    private void CompanionProblem(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        CompanionProblemSeen = view is { Out: true, LookProblem.Length: > 0 } ? view.LookProblem : view.Note ?? string.Empty;
        if (view is { Out: true, LookProblem.Length: > 0 })
        {
            const string again = "Try again";
            var (width, start, right) = (Ui.ButtonWidth(again), ImGui.GetCursorPos(), ImGui.GetContentRegionMax().X);
            ImGui.AlignTextToFramePadding();
            ImGui.PushTextWrapPos(right - width - 10f * Theme.Scale);
            ImGui.TextColored(Theme.Warn, view.LookProblem);
            ImGui.PopTextWrapPos();
            var end = ImGui.GetCursorPos();
            ImGui.SetCursorPos(new Vector2(right - width, start.Y));
            if (Ui.Button(again, tooltip: "Puts its look on again."))
                service.AskLookAgain(companion);
            ImGui.SetCursorPos(new Vector2(start.X, MathF.Max(end.Y, start.Y + ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y)));
            ImGui.Dummy(Vector2.Zero);
        }

        if (view.Note is { Length: > 0 })
            Ui.Wrapped(view.Note, Theme.Warn);
    }

    /// <summary> Who it is and what it does, and what is asked of it most: to stay or to come, and an emote. </summary>
    private void CompanionTop(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        var scale = Theme.Scale;
        var staying = view.Mode == CompanionMode.Staying || view.Seated;
        var (stay, emote) = (MathF.Max(Ui.ButtonWidth("Stay here"), Ui.ButtonWidth("Come to me")), MathF.Max(Ui.ButtonWidth("Emote", FontAwesomeIcon.Smile), Ui.ButtonWidth("Stop", FontAwesomeIcon.Stop)));
        var state = StateOf(view);
        var (words, tip) = SharedOf(companion, view);
        PageTop(FontAwesomeIcon.Walking, companion.Name, state.Words, state.Ink, words, tip, view.Out ? stay + emote + 6f * scale : 0f);
        if (!view.Out)
            return;

        if (Ui.Button(staying ? "Come to me###staycome" : "Stay here###staycome", width: stay,
                tooltip: !staying ? "It stays where it is until you call it."
                    : (view.Seated ? "It gets up and walks to you." : "It walks to you.") + (companion.Follows ? " Then it follows you again." : string.Empty)))
            service.AskStayOrCome(companion);
        ImGui.SameLine(0f, 6f * scale);
        if (view.Looping)
        {
            if (Ui.Button("Stop###emote", FontAwesomeIcon.Stop, width: emote, tooltip: view.Seated ? "Stand up." : "Stop what it is playing."))
                service.AskStopEmote(companion);
        }
        else if (Ui.Button("Emote###emote", FontAwesomeIcon.Smile, width: emote, tooltip: "Pick an emote or a pose: it plays at once."))
        {
            ImGui.OpenPopup("top-emote");
        }

        ImGui.SetNextWindowSizeConstraints(new Vector2(Ui.RowControl, 0f), new Vector2(Ui.RowControl * 1.6f, 360f * scale));
        if (!ImGui.BeginPopup("top-emote"))
            return;

        if (PickEmote(service.Emotes, companion.Emote) is { } chosen)
        {
            companion.Emote = chosen.Id;
            Config.Save();
            service.AskPlay(companion, chosen);
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void CompanionLookPart(CompanionService service, CompanionConfig companion, CompanionLooks looks, bool active)
    {
        if (!ReferenceEquals(companionNamed, companion))
        {
            companionNamed = companion;
            companionName = companion.Name;
        }

        Ui.BeginRow("Name", "Like any character's name in your game. Glamourer and Penumbra know it by this name too.", Ui.RowControl);
        ImGui.BeginDisabled(active);
        ImGui.InputText("##name", ref companionName, 32);
        var typed = ImGui.IsItemDeactivatedAfterEdit();
        ImGui.EndDisabled();
        if (active && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip("Dismiss it first to give it another name.");
        Ui.EndRow();

        var tidy = CompanionNames.Tidy(companionName);
        var nameProblem = tidy == companion.Name ? ClientNames.Problem(tidy) : service.NameProblem(companion, tidy);
        if (nameProblem.Length > 0)
            Ui.Wrapped(nameProblem, Theme.Warn);
        else if (typed && tidy != companion.Name && service.Rename(companion, tidy))
            companionName = tidy;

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
        Ui.BeginRow(ModsRow, "The Penumbra collection it wears: the same as yours, one you pick, or left to Penumbra.", Ui.RowControl);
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

        Ui.BeginRow(ShapeRow, "The Customize+ profile for its body: your active one, one you pick, or none from Entwine.", Ui.RowControl);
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

        if (DeleteButton(companion, "Deletes this companion. Its parts stay saved."))
        {
            service.AskDelete(companion);
            companionOpen = null;
        }
    }

    private void CompanionWithMePart(CompanionService service, CompanionConfig companion)
    {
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
    }

    private void CompanionEmotesPart(CompanionService service, CompanionConfig companion, CompanionView view)
    {
        var scale = Theme.Scale;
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

        var targeted = view.Targeted;
        ImGui.BeginDisabled(!view.Out);
        if (Ui.SwitchRow(WheelRow, "The emote wheel plays for the one that has this on. Its key is in Settings, Keys.", ref targeted))
            service.AskTarget(companion);
        ImGui.EndDisabled();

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
