using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The Body tab: what a character does for adults (one role over its parts), and below it Fine-tune for the parts one by one. </summary>
internal sealed partial class PartsEditor
{
    private static readonly string[] RoleLabels = ["Just touch", "I give", "I receive", "Both"];

    /// <summary> The same choices for someone else, as a companion: the words of the pills on the cards, so "I receive" never stands next to another's name. </summary>
    private static readonly string[] OthersRoleLabels = ["Just touch", "Gives", "Receives", "Both"];
    private static readonly FontAwesomeIcon[] RoleIcons = [FontAwesomeIcon.HandPaper, FontAwesomeIcon.LongArrowAltRight, FontAwesomeIcon.DotCircle, FontAwesomeIcon.SyncAlt];
    private static readonly PlayRole[] RoleValues = [PlayRole.Touch, PlayRole.Give, PlayRole.Receive, PlayRole.Both];

    private static readonly string[] PenisLabels = ["Hard", "Soft"];
    private static readonly FontAwesomeIcon[] PenisIcons = [FontAwesomeIcon.ArrowUp, FontAwesomeIcon.ArrowDown];

    /// <summary> For the offline checks: what the Body tab showed last. </summary>
    internal static BodySeen? Seen { get; set; }

    /// <summary> What the Body tab drew, for the offline checks. </summary>
    internal sealed class BodySeen
    {
        public bool Asked, RoleCard, GuessLine, FineTune, NoAdultLine, PenisChoice;
        public string RoleLine = string.Empty, RightNow = string.Empty, Missing = string.Empty, Guess = string.Empty, GuessedLine = string.Empty, Message = string.Empty;
        public readonly List<string> Warnings = new(), Rows = new(), GroupLines = new(), Buttons = new();

        /// <summary> Forgets the last frame, so what is seen is one frame's. </summary>
        public void Clear()
        {
            Asked = RoleCard = GuessLine = FineTune = NoAdultLine = PenisChoice = false;
            RoleLine = RightNow = Missing = Guess = GuessedLine = Message = string.Empty;
            Warnings.Clear();
            Rows.Clear();
            GroupLines.Clear();
            Buttons.Clear();
        }
    }

    private static readonly string[] KeepLabels = ["Keep Just touch", "Keep I give", "Keep I receive", "Keep Both"];

    private (RoleGuess? Guess, string Words) guessWords;
    private (PlayRole Role, string? Says, string Words) guessedLine;

    /// <summary> The pick on the first question, before Done; null while nothing is picked by hand. </summary>
    private PlayRole? rolePick;

    private bool fineTune, addingPart;

    /// <summary> "Really reset?" was asked at this time; 0 when not. </summary>
    private long resetAsked;

    /// <summary> What a setup was before the last reset or paste, to put back with Undo for a few seconds. </summary>
    private CharacterSetup? undoSetup;
    private string undoFor = string.Empty, undoWords = string.Empty;
    private long undoUntil;

    private const long UndoFor = 10_000, AskFor = 6_000;

    private readonly List<(object Part, string Label, string? Note, string? Description, PartKind Kind, bool? OnBody, string? Template)> fineRows = new();
    private readonly List<string> missing = new(), missingLast = new();
    private string missingWords = string.Empty;
    private readonly Dictionary<(PlayRole, BodyHas, int), string> roleLines = new();
    private (object? A, object? B, bool Inside, bool Mine, string Words) rightNow = (null, null, false, true, "Nothing in or out.");

    /// <summary> What a character's body has for adults, read now; unknown while it is not here. Call with the scene's lock held. </summary>
    internal BodyHas BodyFor(string name)
    {
        var (_, member, has) = Look(name);
        return BodyOf(member, has);
    }

    /// <summary> What the user's own body has for adults, read now, in the scene or not. Call with the scene's lock held. </summary>
    internal BodyHas OwnBodyFor(string name)
    {
        var (_, member, has) = Look(name, ownOutOfScene: true);
        return BodyOf(member, has);
    }

    /// <summary> What the body that is here has for adults; unknown while it could not be read. The user's own body out of the scene is read too (see <see cref="Look"/>). </summary>
    private BodyHas BodyOf(SceneMember? member, HashSet<string>? has)
    {
        if (has == null)
            return BodyHas.Unknown;
        bool? hidden = member?.Runtime.Surface is { } surface ? surface.ShaftHidden : null;
        return BodyHas.From(has, hidden, member != null ? member.Runtime.NoAdult : lookedSmall);
    }

    /// <summary> The card at the top of Body with adult content on: the first question, or the role with what goes with it, and Fine-tune. </summary>
    private void DrawRoleCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, BodyHas body, bool mine, string name)
    {
        var seen = Seen;
        if (!Ui.BeginCard("role", Theme.Pink, mine ? "mine-parts" : null))
        {
            Ui.EndCard();
            return;
        }

        var title = mine ? "What I do" : touchWords.Get(100, name, string.Empty, static (a, _) => $"What {a} does");
        if (body.NoAdult)
        {
            Ui.CardTitle(FontAwesomeIcon.PuzzlePiece, title);
            Ui.Wrapped("This body takes no part in anything for adults.");
            if (seen != null)
                seen.NoAdultLine = true;
            DrawFineTune(setup, member, has, body, mine, name, adult: false);
            Ui.EndCard();
            return;
        }

        if (mine && setup.Role == PlayRole.Unset)
        {
            DrawFirstAsk(setup, body);
            Ui.EndCard();
            return;
        }

        if (seen != null)
            seen.RoleCard = true;
        Ui.CardTitle(FontAwesomeIcon.PuzzlePiece, title, mine
            ? "Picks which of your parts take part. Your pairs see it."
            : Config.IsCompanion(name) ? "Picks which of its parts take part. Only on your screen: your pairs' copy of it takes no part." : "Picks which of its parts take part, on your screen only.");
        if (mine && setup.RoleGuessed && body.Read)
            DrawGuessedLine(setup, body);

        var role = PlayRoles.Effective(setup.Role);
        var at = Array.IndexOf(RoleValues, role);
        var picked = Ui.Segmented("role", at, mine ? RoleLabels : OthersRoleLabels, RoleIcons);
        if (picked != at && picked >= 0)
        {
            PlayRoles.Pick(setup, RoleValues[picked], body);
            Config.Save();
            role = RoleValues[picked];
        }

        var line = RoleLine(role, body, setup, mine);
        Ui.Wrapped(line);
        if (seen != null)
            seen.RoleLine = line;
        if (member != null && has == null)
            Ui.Wrapped("Not here right now, so its body can't be checked.", Theme.Faint);

        if (PlayRoles.Gives(role) && body.BothPenises && (PartTemplates.IsWanted(setup, PartTemplates.Plug) || PartTemplates.IsWanted(setup, PartTemplates.SoftPlug)))
        {
            var soft = PartTemplates.SoftPenis(setup) ? 1 : 0;
            Ui.BeginRow("Penis", "Hard stands and goes into others. Soft hangs and goes in nowhere.", Ui.ChoicePillWidth(PenisLabels, PenisIcons));
            var now = Ui.ChoicePill("penis", soft, PenisLabels, PenisIcons, Theme.Pink);
            Ui.EndRow();
            if (now != soft)
            {
                PartTemplates.SetSoftPenis(setup, now == 1);
                Config.Save();
            }

            if (seen != null)
                seen.PenisChoice = true;
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, "Right now:");
        ImGui.SameLine(0f, 6f * S);
        var words = RightNow(member, mine);
        Ui.Wrapped(words, words == "Nothing in or out." ? Theme.Muted : Theme.Blend(0.5f));
        if (seen != null)
            seen.RightNow = words;

        DrawWarnings(setup, body, role, mine);
        Ui.RowLine();
        DrawFineTune(setup, member, has, body, mine, name, adult: true);
        Ui.EndCard();
    }

    /// <summary> The first time adult content is on: one question with a pick from the body, and Done. </summary>
    private void DrawFirstAsk(CharacterSetup setup, BodyHas body)
    {
        var guess = PlayRoles.Guess(body, setup);
        var pick = rolePick ?? guess?.Role;
        if (Seen is { } seen)
        {
            seen.Asked = true;
            seen.Guess = guess is { } g ? $"Picked for your body: {PlayRoles.Name(g.Role)} ({g.Because})." : string.Empty;
        }

        Ui.CardTitle(FontAwesomeIcon.PuzzlePiece, "What do you do?");
        Ui.Wrapped("You can change this any time on Body.", Theme.Faint);
        var at = pick is { } p ? Array.IndexOf(RoleValues, p) : -1;
        var picked = Ui.Segmented("first-role", at, RoleLabels, RoleIcons);
        if (picked != at && picked >= 0)
            rolePick = RoleValues[picked];

        if (guess is { } known)
        {
            if (guessWords.Guess != known)
                guessWords = (known, $"Picked for your body: {PlayRoles.Name(known.Role)} ({known.Because}).");
            Ui.Wrapped(guessWords.Words, Theme.Faint);
        }
        else
        {
            var waiting = Plugin.ObjectTable.LocalPlayer == null ? "Stand in the world so Entwine can look at your body." : "Waiting for your body to show.";
            Ui.Wrapped(waiting, Theme.Faint);
            if (Seen is { } waited)
                waited.Guess = waiting;
        }

        const string done = "Done";
        ImGui.SetCursorPosX(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(done, FontAwesomeIcon.Check));
        ImGui.BeginDisabled(pick == null);
        if (Ui.Button(done, FontAwesomeIcon.Check, primary: pick != null) && pick is { } chosen)
        {
            PlayRoles.Choose(setup, chosen, guess is { MouthOn: true } m && m.Role == chosen);
            rolePick = null;
            Config.Save();
        }

        ImGui.EndDisabled();

        // Right after Reset everything the question is back: Undo stays here for its few seconds.
        if (undoSetup != null && undoFor == setup.Name && Environment.TickCount64 < undoUntil)
            DrawReset(setup);
    }

    /// <summary> Shown once after the update that added roles: the role we picked from the old setup, with a Keep button.
    /// If the body can do only one side of Both, that side is offered first. </summary>
    private void DrawGuessedLine(CharacterSetup setup, BodyHas body)
    {
        var role = PlayRoles.Effective(setup.Role);
        var fits = role == PlayRole.Both ? OneSide(setup, body) : null;
        if (guessedLine.Role != role || !ReferenceEquals(guessedLine.Says, FitsWords(fits)))
        {
            var words = fits switch
            {
                PlayRole.Receive => $"From your old setup, we picked {PlayRoles.Name(role)}. Your body has no penis, so it works as I receive.",
                PlayRole.Give => $"From your old setup, we picked {PlayRoles.Name(role)}. Your body has no vagina or anus, so it works as I give.",
                _ => $"From your old setup, we picked {PlayRoles.Name(role)}. Pick another below if it is wrong.",
            };
            guessedLine = (role, FitsWords(fits), words);
        }

        var line = guessedLine.Words;
        Ui.Wrapped(line, Theme.Text);
        if (Seen is { } seen)
            (seen.GuessLine, seen.GuessedLine) = (true, line);

        if (fits is { } side)
        {
            if (Ui.Button(PlayRoles.Name(side), primary: true))
            {
                PlayRoles.Choose(setup, side);
                Config.Save();
            }

            ImGui.SameLine(0f, 4f * S);
        }

        if (Ui.Button(KeepLabels[Array.IndexOf(RoleValues, role)], primary: fits == null))
        {
            PartTemplates.SetRole(setup, role);
            Config.Save();
        }

        Ui.RowLine();
    }

    private static string? FitsWords(PlayRole? fits) => fits switch { PlayRole.Give => "give", PlayRole.Receive => "receive", _ => null };

    /// <summary> The one side of Both this body can do: Receive with nothing to go in with, Give with nothing to take in (the mouth and the tongue left out); null when it can do both, or neither. </summary>
    private static PlayRole? OneSide(CharacterSetup setup, BodyHas body)
    {
        bool modPlug = false, modSocket = false;
        foreach (var plug in setup.Plugs ?? [])
            modPlug |= plug != null && plug.Template.Length == 0 && PartTemplates.IsWanted(plug);
        foreach (var socket in setup.Sockets ?? [])
            modSocket |= socket != null && socket.Template.Length == 0 && PartTemplates.IsWanted(socket);

        var gives = body.HardPenis || body.PenisHidden || modPlug;
        var takes = body.Vagina || body.Anus || modSocket;
        return gives == takes ? null : gives ? PlayRole.Give : PlayRole.Receive;
    }

    /// <summary> One grey line for each thing that keeps the role from working, only when it is true. </summary>
    private void DrawWarnings(CharacterSetup setup, BodyHas body, PlayRole role, bool mine)
    {
        var penisOn = PartTemplates.IsWanted(setup, PartTemplates.Plug) && !PartTemplates.SoftPenis(setup);
        if (PlayRoles.Gives(role) && body.PenisHidden && penisOn)
            Warn(mine ? "Your penis isn't showing on your body. Show it with your body mod and it works." : "Its penis isn't showing on its body. Show it with the body mod and it works.");
        if (body.Read && !body.HardPenis && !body.PenisHidden && !body.SoftPenis && !body.Vagina && !body.Anus)
            Warn(mine ? "Your body mod has no penis, vagina or anus. Hands, hugs, mouth and tongue still work." : "Its body mod has no penis, vagina or anus. Hands, hugs, mouth and tongue still work.");
        if (role == PlayRole.Give && !PlayRoles.CanGive(body, setup))
            Warn(mine ? "Nothing to give with. Switch on My tongue in them under Fine-tune, or add a part from a mod." : "Nothing to give with. Switch on Tongue in others under Fine-tune, or add a part from a mod.");
        if (role == PlayRole.Receive && !PlayRoles.CanReceive(body, setup))
            Warn(mine ? "Nothing to take in. Switch on Penis in my mouth under Fine-tune, or add a part from a mod." : "Nothing to take in. Switch on Penis in the mouth under Fine-tune, or add a part from a mod.");
    }

    private void Warn(string words)
    {
        Ui.Wrapped(words, Theme.Warn);
        Seen?.Warnings.Add(words);
    }

    /// <summary> The role's line for this body, worked out once for each role, body and set of parts switched on. </summary>
    private string RoleLine(PlayRole role, BodyHas body, CharacterSetup setup, bool mine)
    {
        var wanted = 0;
        var bit = 0;
        foreach (var plug in setup.Plugs ?? [])
        {
            if (plug != null && bit < 30)
                wanted |= (PartTemplates.IsWanted(plug) ? 1 : 0) << bit++;
        }

        foreach (var socket in setup.Sockets ?? [])
        {
            if (socket != null && bit < 30)
                wanted |= (PartTemplates.IsWanted(socket) ? 1 : 0) << bit++;
        }

        wanted ^= bit << 26;
        if (!mine)
            wanted ^= 1 << 31;
        var key = (role, body, wanted);
        if (roleLines.TryGetValue(key, out var known) && ReferenceEquals(setup, lineSetup))
            return known;

        if (!ReferenceEquals(setup, lineSetup) || roleLines.Count > 64)
            roleLines.Clear();
        lineSetup = setup;
        return roleLines[key] = PlayRoles.Says(role, body, setup, mine);
    }

    private CharacterSetup? lineSetup;

    /// <summary> What goes in or out right now, in a few words; the same string while nothing changes. </summary>
    private string RightNow(SceneMember? member, bool mine)
    {
        object? a = null, b = null;
        var inside = false;
        if (member != null && member.Present && Config.Enabled)
        {
            foreach (var plug in member.Runtime.Plugs)
            {
                if (Words.IsLinked(plug) && Words.IsInside(plug))
                {
                    (a, b, inside) = (plug, plug.Target, true);
                    break;
                }
            }

            if (a == null)
            {
                foreach (var socket in member.Runtime.Sockets)
                {
                    if (Words.IsReacting(socket))
                    {
                        (a, b) = (socket, socket.Occupant);
                        break;
                    }
                }
            }
        }

        if (ReferenceEquals(a, rightNow.A) && ReferenceEquals(b, rightNow.B) && inside == rightNow.Inside && mine == rightNow.Mine)
            return rightNow.Words;

        // First names, as on the Overview cards: "In Brio's vagina."
        var words = a switch
        {
            PlugState { Target: { } target } => $"In {ToolsView.FirstName(target.Owner.Label)}'s {Words.NameOf(target.Setup).ToLowerInvariant()}.",
            SocketState { Occupant: { } plug } socket => mine
                ? $"{ToolsView.FirstName(plug.Owner.Label)} is in your {Words.NameOf(socket.Setup).ToLowerInvariant()}."
                : $"{ToolsView.FirstName(plug.Owner.Label)} is in {Words.SocketLabel(socket)}.",
            _ => "Nothing in or out.",
        };
        rightNow = (a, b, inside, mine, words);
        return words;
    }

    /// <summary> A line that folds what follows open and shut, like More but with its own name: the arrow points down while shut and up while open, as on every fold. </summary>
    private static bool Fold(string id, string label, ref bool open)
    {
        ImGui.PushID(id);
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var height = ImGui.GetFrameHeight();
        if (ImGui.InvisibleButton("##fold", new Vector2(MathF.Max(width, 1f), height)))
            open = !open;
        var hovered = ImGui.IsItemHovered();
        var shown = open || Ui.AllMoreOpen;
        var list = ImGui.GetWindowDrawList();
        var middle = min.Y + height * 0.5f;
        var colour = Theme.U32(hovered ? Theme.Text : Theme.Muted);
        Ui.IconAt(list, shown ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, new Vector2(min.X + 7f * S, middle), colour);
        var size = ImGui.CalcTextSize(label);
        list.AddText(new Vector2(min.X + 20f * S, middle - size.Y * 0.5f), colour, label);
        ImGui.PopID();
        return shown;
    }

    /// <summary> With adult content off: Fine-tune on its own card at the end, for the hands. </summary>
    private void DrawFineTuneCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool mine, string name)
    {
        if (!Ui.BeginCard("fine-tune"))
        {
            Ui.EndCard();
            return;
        }

        DrawFineTune(setup, member, has, BodyOf(member, has), mine, name, adult: false);
        Ui.EndCard();
    }

    /// <summary> Fine-tune, closed as it comes: the parts one by one, grouped by what they do, a way to add one from a mod, and Reset everything. </summary>
    private void DrawFineTune(CharacterSetup setup, SceneMember? member, HashSet<string>? has, BodyHas body, bool mine, string name, bool adult)
    {
        if (!Fold("fine-tune", "Fine-tune", ref fineTune))
            return;

        var seen = Seen;
        if (seen != null)
            seen.FineTune = true;

        missing.Clear();
        var role = PlayRoles.Effective(setup.Role);
        if (adult)
        {
            GatherGiving(setup, has, body);
            DrawGroup(setup, member, has != null, mine ? "When I give" : "When it gives", PlayRoles.Gives(role) ? null : OffLine(role, giving: true, mine));
            GatherReceiving(setup, has);
            DrawGroup(setup, member, has != null, mine ? "When I receive" : "When it receives", PlayRoles.Receives(role) ? null : OffLine(role, giving: false, mine));
            GatherOral(setup, has, mine);
            DrawGroup(setup, member, has != null, "Oral", role == PlayRole.Touch ? OffLine(role, giving: true, mine) : null);
        }

        GatherHands(setup, has);
        DrawGroup(setup, member, has != null, "Hands", null);

        if (missing.Count > 0)
        {
            if (!missing.SequenceEqual(missingLast))
            {
                missingLast.Clear();
                missingLast.AddRange(missing);
                missingWords = $"Not on this body: {string.Join(", ", missing)}.";
            }

            Ui.Wrapped(missingWords, Theme.Faint);
            if (seen != null)
                seen.Missing = missingWords;
        }

        ImGui.Spacing();
        DrawAddPart(setup, member, has != null, adult);
        if (message.Length > 0)
        {
            Ui.Wrapped(message, messageBad ? Theme.Bad : offerBoth ? Theme.Warn : Theme.Good);
            if (seen != null)
                seen.Message = message;
        }

        if (offerBoth && message.Length > 0 && PlayRoles.Effective(setup.Role) != PlayRole.Both)
        {
            const string both = "Switch to Both";
            if (Ui.Button(both, FontAwesomeIcon.SyncAlt, tooltip: "You give and receive, so the part you added works."))
            {
                PartTemplates.SetRole(setup, PlayRole.Both);
                Say("Switched to Both.", bad: false);
                Config.Save();
            }

            seen?.Buttons.Add(both);
        }

        ImGui.Spacing();
        DrawReset(setup);
        ImGui.SameLine();
        const string more = "Back up and more";
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - Ui.ButtonWidth(more, FontAwesomeIcon.Wrench)));
        if (Ui.Button(more, FontAwesomeIcon.Wrench, tooltip: "Back up or restore this setup, in Settings, Help and fixes. Every setting of every part is there too, under Developer tools."))
            plugin.OpenSetupTools(name);
        seen?.Buttons.Add(more);
    }

    private const string OpensWords = "Opens as something goes in.";

    private static string OffLine(PlayRole role, bool giving, bool mine) => role switch
    {
        PlayRole.Touch => "Off with Just touch.",
        _ when giving => mine ? "Off while you only receive." : "Off while it only receives.",
        _ => mine ? "Off while you only give." : "Off while it only gives.",
    };

    /// <summary> The giving parts: one Penis row for the hard and the soft one, then the plugs from mods. Not the tongue: it is under Oral. </summary>
    private void GatherGiving(CharacterSetup setup, HashSet<string>? has, BodyHas body)
    {
        fineRows.Clear();
        var soft = PartTemplates.SoftPenis(setup) || (body.Read && body.SoftPenis && !body.HardPenis && !body.PenisHidden);
        softPick = soft;
        var penis = PartTemplates.Find(soft ? PartTemplates.SoftPlug : PartTemplates.Plug)!;
        var part = TemplatePart(setup, penis) ?? TemplatePart(setup, PartTemplates.Find(soft ? PartTemplates.Plug : PartTemplates.SoftPlug)!);
        bool? onBody = has == null ? null : body.HardPenis || body.PenisHidden || body.SoftPenis;
        if (part != null)
            fineRows.Add((part, "Penis", null, "Goes into others when it is hard. Hard or soft is picked above.", PartKind.Plug, onBody, PartTemplates.Plug));
        else if (onBody != false)
            fineRows.Add((penis, "Penis", null, "Goes into others when it is hard.", PartKind.Plug, onBody, PartTemplates.Plug));
        else
            missing.Add("penis");

        foreach (var plug in setup.Plugs ?? [])
        {
            if (plug == null || PartTemplates.IsOral(plug) || plug.Template.Length > 0)
                continue;

            bool? there = has == null ? null : FirstBone(plug.Bones) is { Length: > 0 } first && has.Contains(first);
            fineRows.Add((plug, plug.Name.Length > 0 ? plug.Name : "Unnamed", "from a mod", null, PartKind.Plug, there, null));
        }
    }

    /// <summary> The receiving parts: vagina and anus, then the sockets from mods. Not the mouth: it is under Oral. </summary>
    private void GatherReceiving(CharacterSetup setup, HashSet<string>? has)
    {
        fineRows.Clear();
        foreach (var id in (ReadOnlySpan<string>)[PartTemplates.Vagina, PartTemplates.Anus])
        {
            var template = PartTemplates.Find(id)!;
            bool? onBody = has == null ? null : HasAll(has, template.Needs);
            var part = TemplatePart(setup, template);
            if (onBody == false)
                missing.Add(template.Label.ToLowerInvariant());
            else
                fineRows.Add(((object?)part ?? template, template.Label, null, OpensWords, PartKind.Socket, onBody, id));
        }

        foreach (var socket in setup.Sockets ?? [])
        {
            if (socket == null || PartTemplates.IsOral(socket) || socket.Template.Length > 0)
                continue;

            fineRows.Add((socket, socket.Name.Length > 0 ? socket.Name : "Unnamed", "from a mod", null, PartKind.Socket, has?.Contains(socket.Bone), null));
        }
    }

    /// <summary> The mouth and the tongue: in use in every role but Just touch, so in a group of their own. </summary>
    private void GatherOral(CharacterSetup setup, HashSet<string>? has, bool mine)
    {
        fineRows.Clear();
        foreach (var id in (ReadOnlySpan<string>)[PartTemplates.Mouth, PartTemplates.Tongue])
        {
            var template = PartTemplates.Find(id)!;
            bool? onBody = has == null ? null : HasAll(has, template.Needs);
            if (onBody == false)
            {
                missing.Add(template.Label.ToLowerInvariant());
                continue;
            }

            var mouth = id == PartTemplates.Mouth;
            var label = mouth ? (mine ? "Penis in my mouth" : "Penis in the mouth") : mine ? "My tongue in them" : "Tongue in others";
            var description = mouth ? "Kneel in a looping emote and the mouth is found. The jaw opens by itself." : "The tongue goes in when the face is a few centimetres away.";
            fineRows.Add(((object?)TemplatePart(setup, template) ?? template, label, null, description, template.Kind, onBody, id));
        }
    }

    /// <summary> The hands: right and left, then hands from mods. </summary>
    private void GatherHands(CharacterSetup setup, HashSet<string>? has)
    {
        fineRows.Clear();
        foreach (var id in (ReadOnlySpan<string>)[PartTemplates.RightHand, PartTemplates.LeftHand])
        {
            var template = PartTemplates.Find(id)!;
            bool? onBody = has == null ? null : HasAll(has, template.Needs);
            var part = TemplatePart(setup, template);
            if (onBody == false)
                missing.Add(template.Label.ToLowerInvariant());
            else
                fineRows.Add(((object?)part ?? template, template.Label, null, template.Description, PartKind.Hand, onBody, id));
        }

        foreach (var hand in setup.Hands ?? [])
        {
            if (hand == null || hand.Template.Length > 0)
                continue;

            bool? there = has == null ? null : has.Contains(hand.Upper) && has.Contains(hand.Lower) && has.Contains(hand.End);
            fineRows.Add((hand, hand.Name.Length > 0 ? hand.Name : "Unnamed", "from a mod", null, PartKind.Hand, there, null));
        }
    }

    /// <summary> One group of Fine-tune: its title, the line that says the role leaves it out, and its rows; rows the body lacks are left out and named once below. </summary>
    private void DrawGroup(CharacterSetup setup, SceneMember? member, bool bodyHere, string title, string? offLine)
    {
        var seen = Seen;
        for (var i = fineRows.Count - 1; i >= 0; i--)
        {
            if (fineRows[i].OnBody == false)
            {
                missing.Add(fineRows[i].Template != null ? fineRows[i].Label.ToLowerInvariant() : fineRows[i].Label);
                fineRows.RemoveAt(i);
            }
        }

        if (fineRows.Count == 0)
            return;

        ImGui.TextColored(Theme.Faint, title);
        if (offLine != null)
        {
            ImGui.SameLine(0f, 8f * S);
            ImGui.TextColored(Theme.Faint, offLine);
            seen?.GroupLines.Add($"{title}: {offLine}");
        }

        if (offLine != null)
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.55f);

        ImGui.PushID(title);
        for (var i = 0; i < fineRows.Count; i++)
        {
            var (part, label, note, description, kind, onBody, template) = fineRows[i];
            ImGui.PushID(i);
            var real = part is PartTemplate ? null : part;
            var on = real switch
            {
                PlugSetup when template == PartTemplates.Plug => PartTemplates.IsWanted(setup, PartTemplates.Plug) || PartTemplates.IsWanted(setup, PartTemplates.SoftPlug),
                PlugSetup plug => PartTemplates.IsWanted(plug),
                SocketSetup socket => PartTemplates.IsWanted(socket),
                HandSetup hand => hand.Enabled,
                _ => false,
            };
            var used = real != null && IsEnabled(real);
            if (template == PartTemplates.Plug && real is PlugSetup)
                used = PartTemplates.IsOn(setup, PartTemplates.Plug) || PartTemplates.IsOn(setup, PartTemplates.SoftPlug);
            seen?.Rows.Add(label);

            if (DrawRow(label, note, description, ref on, used, member, real, onBody, kind, real != null && (used || ReferenceEquals(adjusting, real))))
            {
                Flip(setup, real, template, on);
                Config.Save();
            }

            if (real != null && ReferenceEquals(adjusting, real))
                DrawAdjustPanel(setup, member, bodyHere, real, own: template == null);

            ImGui.PopID();
        }

        ImGui.PopID();
        if (offLine != null)
            ImGui.PopStyleVar();
        ImGui.Spacing();
    }

    /// <summary> The penis Fine-tune's Penis row switches on: the soft one when it is picked, or when the body has only that one. </summary>
    private bool softPick;

    /// <summary> A switch in Fine-tune: what the player wants, kept under the role; it never changes the role. </summary>
    private void Flip(CharacterSetup setup, object? part, string? template, bool on)
    {
        if (template == PartTemplates.Plug)
        {
            if (on)
                PartTemplates.Set(setup, softPick ? PartTemplates.SoftPlug : PartTemplates.Plug, true);
            else
            {
                PartTemplates.Set(setup, PartTemplates.Plug, false);
                PartTemplates.Set(setup, PartTemplates.SoftPlug, false);
            }

            return;
        }

        if (template != null)
        {
            PartTemplates.Set(setup, template, on);
            return;
        }

        switch (part)
        {
            case PlugSetup plug:
                PartTemplates.Wish(setup, plug, on);
                break;
            case SocketSetup socket:
                PartTemplates.Wish(setup, socket, on);
                break;
            case HandSetup hand:
                PartTemplates.SetOn(hand, on);
                break;
        }
    }

    /// <summary> "+ Add a part from a mod": a quiet link that opens the three kinds, each picked by clicking on the body. </summary>
    private void DrawAddPart(CharacterSetup setup, SceneMember? member, bool bodyHere, bool adult)
    {
        var text = adult ? "+ Add a part from a mod (strap-on, tail, toy, extra arm)" : "+ Add a part from a mod (extra arm)";
        ImGui.TextColored(addingPart ? Theme.Text : Theme.Blue, text);
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            Ui.Tooltip("For a part your body mod adds. You click it on the body.");
        }

        if (ImGui.IsItemClicked())
            addingPart = !addingPart;
        Seen?.Buttons.Add(text);
        if (!addingPart && !Ui.AllMoreOpen)
            return;

        var can = member != null && bodyHere;
        ImGui.Indent(14f * S);
        if (adult)
        {
            ImGui.BeginDisabled(!can || (setup.Plugs?.Count ?? 0) >= MaxPlugs);
            if (Ui.Button("It goes into others", FontAwesomeIcon.LongArrowAltRight, tooltip: "A strap-on, a tail or a toy. Click where it starts, shift-click where it ends."))
                PickPlug(setup, member!, null);
            ImGui.EndDisabled();
            ImGui.SameLine(0f, 4f * S);
            ImGui.BeginDisabled(!can || (setup.Sockets?.Count ?? 0) >= MaxSockets);
            if (Ui.Button("Others go into it", FontAwesomeIcon.DotCircle, tooltip: "Click where things go in."))
                PickSocket(setup, member!, null);
            ImGui.EndDisabled();
            ImGui.SameLine(0f, 4f * S);
        }

        ImGui.BeginDisabled(!can || (setup.Hands?.Count ?? 0) >= MaxHands);
        if (Ui.Button("An extra arm", FontAwesomeIcon.HandPaper, tooltip: "Click its hand. The arm comes along by itself."))
            PickHand(setup, member!, null);
        ImGui.EndDisabled();
        if (!can)
            Ui.Wrapped("The character must be in the scene and on screen.", Theme.Faint);
        ImGui.Unindent(14f * S);
    }

    /// <summary> "Reset everything", asked once more, then Undo for a few seconds. </summary>
    private void DrawReset(CharacterSetup setup)
    {
        var now = Environment.TickCount64;
        if (undoSetup != null && undoFor == setup.Name && now < undoUntil)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Good, undoWords);
            ImGui.SameLine(0f, 8f * S);
            if (Ui.Button("Undo", FontAwesomeIcon.Undo, tooltip: "Puts back what you had."))
                Undo(setup);
            Seen?.Buttons.Add("Undo");
            return;
        }

        if (resetAsked != 0 && now - resetAsked < AskFor)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Warn, "Really reset?");
            ImGui.SameLine(0f, 8f * S);
            if (Ui.Button("Yes", primary: true, tooltip: "Parts, touch, places, jiggle, face, speed and climax go back to how they come."))
            {
                Remember(setup, "Reset.");
                ResetToDefaults(Config, setup);
                adjusting = null;
                adjustingPlace = null;
                resetAsked = 0;
                message = string.Empty;
                Config.Save();
            }

            ImGui.SameLine(0f, 4f * S);
            if (Ui.Button("No"))
                resetAsked = 0;
            Seen?.Buttons.Add("Really reset?");
            return;
        }

        resetAsked = 0;
        if (Ui.Button("Reset everything", FontAwesomeIcon.Undo, tooltip: "Everything on Body, Touch and Intimate for this character back to how it comes. You can undo it."))
            resetAsked = now;
        Seen?.Buttons.Add("Reset everything");
    }

    /// <summary> Keeps a copy of the setup as it is now, for Undo. </summary>
    private void Remember(CharacterSetup setup, string words)
    {
        undoSetup = Newtonsoft.Json.JsonConvert.DeserializeObject<CharacterSetup>(Newtonsoft.Json.JsonConvert.SerializeObject(setup));
        undoFor = setup.Name;
        undoWords = words;
        undoUntil = Environment.TickCount64 + UndoFor;
    }

    private void Undo(CharacterSetup setup)
    {
        if (undoSetup == null)
            return;

        CopyInto(undoSetup, setup);
        setup.RoleGuessed = undoSetup.RoleGuessed;
        undoSetup = null;
        undoUntil = 0;
        adjusting = null;
        adjustingPlace = null;
        message = string.Empty;
        Config.Save();
    }

    /// <summary> Everything a setup holds that Reset everything and Paste code replace; its name stays. </summary>
    internal static void CopyInto(CharacterSetup from, CharacterSetup setup)
    {
        setup.Plugs = from.Plugs;
        setup.Sockets = from.Sockets;
        (setup.Role, setup.RoleGuessed) = (from.Role, false);
        setup.Hands = from.Hands;
        setup.Spots = from.Spots;
        setup.Give = from.Give;
        setup.Hugs = from.Hugs;
        setup.Holding = from.Holding;
        setup.PlacedHands = from.PlacedHands;
        setup.HugArms = from.HugArms;
        setup.Reacts = from.Reacts;
        setup.ReactStrength = from.ReactStrength;
        (setup.Sway, setup.SwayChest, setup.SwayButt, setup.SwayThighs, setup.SwayBelly, setup.SwayFeel) = (from.Sway, from.SwayChest, from.SwayButt, from.SwayThighs, from.SwayBelly, from.SwayFeel);
        setup.Expression = from.Expression;
        setup.ExpressionStrength = from.ExpressionStrength;
        setup.HeldFace = from.HeldFace;
        setup.HeldFaceStrength = from.HeldFaceStrength;
        setup.AnimSpeed = from.AnimSpeed;
        setup.Excited = from.Excited;
        setup.ExcitedStrength = from.ExcitedStrength;
        setup.MouthFace = from.MouthFace;
        setup.MouthLean = from.MouthLean;
        setup.Climax = from.Climax;
        setup.ClimaxFace = from.ClimaxFace;
        setup.ClimaxStrength = from.ClimaxStrength;
        PartTemplates.ApplyRole(setup);
    }

    /// <summary> How fast the character's looping animations play, on a card of its own. </summary>
    private void DrawSpeedCard(CharacterSetup setup, SceneMember? member, bool mine, string name)
    {
        if (!mine && !Config.IsCompanion(name))
            return;

        if (!Ui.BeginCard("speed", setup.AnimSpeed is < 0.995f or > 1.005f ? Theme.Blend(0.5f) : null))
        {
            Ui.EndCard();
            return;
        }

        Ui.CardTitle(FontAwesomeIcon.Running, "Speed", mine ? "How fast your looping emotes play." : touchWords.Get(101, name, string.Empty, static (a, _) => $"How fast {a}'s looping emotes play."));
        Ui.RowLine();
        DrawSpeedRow(setup, member, mine, Config.Enabled);
        if (!Config.Enabled)
            Ui.Wrapped("Entwine is off.", Theme.Faint);
        Ui.EndCard();
    }

    /// <summary> Settings, Help and fixes: a copy of the setup as one line of text, and putting one back, with Undo. </summary>
    public void DrawBackup(string name)
    {
        var setup = Config.SetupFor(name);
        ImGui.PushID(name);
        if (Ui.Button("Copy code", FontAwesomeIcon.Copy, tooltip: "Copies this setup as one line of text, to keep as a backup or send to a friend."))
        {
            ImGui.SetClipboardText(ShareCode.Encode(setup));
            Say("Copied. Keep it as a backup, or send it to a friend.", bad: false);
        }

        ImGui.SameLine();
        if (Ui.Button("Paste code", FontAwesomeIcon.Paste, tooltip: "Replaces this setup with the code on the clipboard. You can undo it."))
        {
            if (ShareCode.TryDecode(ImGui.GetClipboardText(), out var pasted, out var problem))
            {
                Remember(setup, $"Pasted: {Words.Summary(pasted, Config.AdultContent)}.");
                CopyInto(pasted, setup);
                adjusting = null;
                adjustingPlace = null;
                message = string.Empty;
                Config.Save();
            }
            else
            {
                Say(problem, bad: true);
            }
        }

        var now = Environment.TickCount64;
        if (undoSetup != null && undoFor == setup.Name && now < undoUntil)
        {
            ImGui.SameLine(0f, 12f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Good, Ui.Fit(undoWords, MathF.Max(40f * S, ImGui.GetContentRegionAvail().X - Ui.ButtonWidth("Undo", FontAwesomeIcon.Undo) - 10f * S)));
            ImGui.SameLine(0f, 8f * S);
            if (Ui.Button("Undo", FontAwesomeIcon.Undo, tooltip: "Puts back what you had."))
                Undo(setup);
        }
        else if (message.Length > 0)
        {
            Ui.Wrapped(message, messageBad ? Theme.Bad : Theme.Good);
        }

        ImGui.PopID();
    }

    /// <summary> Settings, Help and fixes, under Developer tools: every setting of every part, bone names too. </summary>
    public void DrawAdvanced(string name)
    {
        var (setup, member, _) = Look(name);
        ImGui.PushID(name);
        Func<List<string>> bones = () => member != null ? plugin.Deformer.BoneNamesOf(member) : [];
        DrawEverySetting(setup, member, bones);
        ImGui.PopID();
    }
}
