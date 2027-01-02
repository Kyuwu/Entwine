using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The card above the animations: who plays, each of the two picked by themself with the swap between them, and under that what plays or played last with its buttons.
/// Everything on it has one place, whatever goes on: what does nothing now is grey there. </summary>
internal sealed partial class MainWindow
{
    /// <summary> What the button at the end of the card does. </summary>
    private enum CardButton
    {
        Again,
        Stop,
        Cancel,
    }

    /// <summary> What the card says of what plays, or played last: its name, a few words behind it, and the tile it is, null for one that a pair chose. "Goes": it is on, or waited for.
    /// "Not": why the button does nothing. "Asks": a pair is asked for the next one meanwhile. </summary>
    private readonly record struct CardSays(string Title, string Words, AnimTile? Tile, CardButton Does, string Not = "", string Tip = "", bool Goes = false, bool Warns = false, bool Asks = false);

    /// <summary> How much the card takes of the colours of the two while something plays, and while nothing does. </summary>
    private const float CardLit = 0.17f, CardQuiet = 0.09f;

    /// <summary> The list under a name, and how much is left for what plays before the small faces of others give way. </summary>
    private const float PeopleWide = 262f, LeastSaid = 96f;

    private const string WhoTip = "Who you play with.", TheirWhoTip = "Who it plays with.", NothingYet = "Nothing played yet", SwapTip = "Swap: the two change parts.", SwapNotTip = "Two who play can change parts here.",
        AdjustTip = "Adjust: move the two a bit. Opens it on Overview.", AdjustNotTip = "Adjust is for two who play, and you are one of them.", PicksNotTip = "This one has no song, lights or version to pick.",
        ShotTheirsTip = "The good shot is for what you play yourself.", ShotNotTip = "A good shot of it, once something plays.", RecordTip = "Record mode: films it with OBS, for as many loops as you pick.", RecordNotTip = "Films it with OBS, once something plays.", RecordTheirsTip = "Record mode is for what you play yourself.", TakeBackTip = "Take the question back.";

    /// <summary> What the button did last, and since when it does something else: the second click of a double click is not meant for that. </summary>
    private (CardButton Does, double At) cardDid;

    private bool CardSettled(CardButton does)
    {
        var now = ImGui.GetTime();
        if (cardDid.Does != does)
            cardDid = (does, now);
        else if (now < cardDid.At)
            cardDid.At = now - 1.0;
        return now - cardDid.At > SwapWaits;
    }

    private void DrawAnimCard(in AnimNow now)
    {
        var (scale, frame, list) = (Theme.Scale, ImGui.GetFrameHeight(), ImGui.GetWindowDrawList());
        var (min, width) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X);
        var plate = new Vector2(MathF.Floor((width - 35f * scale - 2f * frame) * 0.5f), frame + 11f * scale);
        var max = min + new Vector2(width, plate.Y + frame + 23f * scale);
        var says = SaysOf(now);
        var lit = says.Goes ? CardLit : CardQuiet;
        Ui.GradientFill(list, min, max, 10f * scale, Vector4.Lerp(Theme.Card, now.Mine(says.Tile), lit), Vector4.Lerp(Theme.Card, now.Alone ? now.Mine(says.Tile) : now.Theirs(says.Tile), lit));

        // Who, and between the two what makes them change parts.
        var top = min + new Vector2(8f * scale);
        var middle = MathF.Round(top.Y + (plate.Y - frame) * 0.5f);
        var (swapAt, whoAt) = (top.X + plate.X + 6f * scale, top.X + plate.X + frame + 12f * scale);
        var leads = now.Stage.Leads.Count > 1;
        var lead = now.Led ? now.Stage.Lead.Name : Me;
        if (DrawPlate("lead", top, plate, lead, now.Led ? now.Stage.Lead.Name : plugin.Deformer.LocalName, now.Led ? now.Stage.Lead.Actor ? BrioActor : "companion" : string.Empty, now.Mine(says.Tile), leads, ImGui.IsPopupOpen("first"), leads ? LeadTip : string.Empty, scale))
            ImGui.OpenPopup("first");
        if (DrawPlate("with", new Vector2(whoAt, top.Y), plate, now.Alone ? Nobody : now.With.Name, now.With.Name, WhoNote(now), now.Alone ? Theme.Muted : now.Theirs(says.Tile), true, ImGui.IsPopupOpen("who"),
                now.Led ? TheirWhoTip : WhoTip, scale))
            ImGui.OpenPopup("who");
        GuideMarks.Item("animations-with");
        Search.Named("Play with", "Who animations are played with: a companion, a pair, an actor of Brio's in group pose, or just you.");

        var swaps = now.State == AnimState.Playing && !now.Alone && now.On is not { Solo: true };
        ImGui.SetCursorScreenPos(new Vector2(swapAt, middle));
        list.AddCircleFilled(new Vector2(swapAt + frame * 0.5f, middle + frame * 0.5f), frame * 0.5f, Theme.U32(Theme.Window, 0.45f), 32);
        if (CardSign("swap", FontAwesomeIcon.ExchangeAlt, swaps ? SwapTip : SwapNotTip, swaps))
            now.Stage.Swap();
        if (AnimSeen is { } seen)
            seen.Swap = swaps ? Middle() : default;

        ImGui.SetCursorScreenPos(new Vector2(max.X - 9f * scale - frame, middle));
        if (Ui.IconButton("options", FontAwesomeIcon.Cog, "Options: walking, sounds, effects, pictures and the shot.", animPages.Open == Topic.AnimOptions ? Theme.Pink : null) && !SecondClick)
        {
            animPages.Open = animPages.Open == Topic.AnimOptions ? Topic.Home : Topic.AnimOptions;
            Turned();
        }

        if (AnimSeen is { } tools)
            (tools.Tools, tools.Who, tools.WhoEnd, tools.Lead) = (Middle(), new Vector2(whoAt, top.Y) + plate * 0.5f, new Vector2(whoAt, top.Y) + plate, leads ? top + plate * 0.5f : default);

        DrawCardLine(now, says, list, new Vector2(min.X, top.Y + plate.Y + 7f * scale), width, frame, scale);

        // Where the other one is not there yet, and something is on its way to them.
        if (now.Waiting && now.Stage.Load is { } load)
            Ui.LoadBar(list, new Vector2(min.X + 12f * scale, max.Y - 5f * scale), new Vector2(width - 24f * scale, 3f * scale), load, now.Mine(says.Tile), now.Theirs(says.Tile));

        var under = top.Y + plate.Y + 4f * scale;
        DrawAnimPeople(now, "who", new Vector2(MathF.Min(whoAt, MathF.Max(min.X, max.X - PeopleWide * scale)), under));
        if (leads)
            DrawAnimPeople(now, "first", new Vector2(top.X, under));

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, max.Y - min.Y + scale));
    }

    private const string Me = "Me", Nobody = "Nobody", BrioActor = "Brio actor";

    /// <summary> One of the two: a face, a name in the colour of their part, and a few words that are worth a second line. A click opens who else it can be; one that cannot be
    /// another has no arrow. </summary>
    private bool DrawPlate(string id, Vector2 at, Vector2 size, string name, string face, string note, Vector4 ink, bool picks, bool open, string tip, float scale)
    {
        var list = ImGui.GetWindowDrawList();
        ImGui.SetCursorScreenPos(at);
        var clicked = ImGui.InvisibleButton(id, size) && picks && !SecondClick;
        var hovered = ImGui.IsItemHovered() && picks;
        list.AddRectFilled(at, at + size, Theme.U32(Theme.Window, hovered || open ? 0.75f : 0.45f), 8f * scale);

        var (middle, line) = (at.Y + size.Y * 0.5f, ImGui.GetTextLineHeight());
        DrawFace(list, new Vector2(at.X + 19f * scale, middle), 14f * scale, name == Nobody ? string.Empty : face, name == Nobody ? Theme.Faint : ink, scale);
        var left = MathF.Round(at.X + 41f * scale);
        var room = at.X + size.X - left - (picks ? 23f : 8f) * scale;
        var shown = Ui.Fit(name, room);
        list.AddText(new Vector2(left, MathF.Round(note.Length > 0 ? middle - line + scale : middle - line * 0.5f)), Theme.U32(name == Nobody ? Theme.Muted : ink), shown);
        if (note.Length > 0)
            list.AddText(new Vector2(left, MathF.Round(middle - scale)), Theme.U32(Theme.Muted), Ui.Fit(note, room));
        if (picks)
            Ui.IconAt(list, FontAwesomeIcon.ChevronDown, new Vector2(at.X + size.X - 13f * scale, middle), Theme.U32(hovered ? Theme.Text : Theme.Muted), 0.62f);
        if (hovered && !open)
            Ui.Tooltip(ReferenceEquals(shown, name) ? tip : phrases.Get(170, name, tip, static (a, b) => $"{a}\n{b}"));
        return clicked;
    }

    /// <summary> What is to be known of the other one before a click, or while they are waited for. </summary>
    private static string WhoNote(in AnimNow now) => now.With.Joins switch
    {
        AnimJoins.SaysYes => now.Stage.Still != null || now.Waiting && now.On is not { Solo: true } ? "asked" : now.State == AnimState.Playing ? "pair" : now.Stage.WhyNotWith(now.With).Length > 0 ? "not now" : "has to say yes",
        AnimJoins.Summoned => "will be summoned",
        AnimJoins.AtOnce => now.With.Actor ? BrioActor : "companion",
        _ => string.Empty,
    };

    /// <summary> One of the card's signs; one that does nothing now stays where it is, grey, and says why. </summary>
    private static bool CardSign(string id, FontAwesomeIcon icon, string tip, bool may, bool on = false)
    {
        ImGui.BeginDisabled(!may);
        var clicked = Ui.IconButton(id, icon, tip, on ? Theme.Pink : may ? null : Theme.Faint);
        ImGui.EndDisabled();
        return clicked && may;
    }

    // ---- what plays ----

    private CardSays SaysOf(in AnimNow now)
    {
        var stage = now.Stage;
        if (now.State != AnimState.Nothing)
        {
            var title = now.On?.Name ?? stage.Shown?.Title ?? string.Empty;
            if (stage.Still is { } still)
                return new CardSays(still.Title, phrases.Get(171, title, Quietly(stage.Words), static (a, b) => $"{a}: {b}"), still.Tile, CardButton.Stop, Goes: true, Asks: true);
            if (now.Waiting)
                return new CardSays(title, Quietly(stage.Words), now.On, CardButton.Cancel, Goes: true);
            return new CardSays(title, now.On == null ? phrases.Get(172, now.With.First, string.Empty, static (a, _) => a.Length > 0 ? $"{a} chose it" : "plays") : "plays", now.On, CardButton.Stop, Goes: true);
        }

        // For a moment why one came to nothing; the button tries that one again, with whoever is picked now.
        if (stage.Refused is { Length: > 0 } why && stage.Now is { } refused && (!refused.Adult || Config.AdultContent))
            return new CardSays(refused.Name, why, refused, CardButton.Again, stage.WhyNot(refused), OnceMore(refused.Name, refused.Solo ? string.Empty : now.With.First), Warns: true);
        if (stage.Last is { } last)
        {
            // It is played again with who it was played with: said where somebody else is picked by now.
            var (title, solo) = (last.Picture.Title, last.Picture.Solo);
            var with = solo ? string.Empty : now.Led ? now.With.First : last.With.First;
            var ended = last.Why.Length > 0 ? phrases.Get(173, last.Why, string.Empty, static (a, _) => $"ended: {a}") : "stopped";
            if (!solo && !now.Led && with.Length > 0 && (last.With.Name != now.With.Name || last.With.Pair != now.With.Pair))
                ended = phrases.Get(179, with, ended, static (a, b) => $"with {a}, {b}");
            return new CardSays(title, ended, last.Picture.Tile, CardButton.Again, stage.WhyNotAgain, OnceMore(title, with));
        }

        if (stage.Lately.Count > 0)
            return new CardSays(stage.Lately[0].Name, "played last", stage.Lately[0], CardButton.Again, stage.WhyNot(stage.Lately[0]), OnceMore(stage.Lately[0].Name, stage.Lately[0].Solo ? string.Empty : now.With.First));

        // While the mods are read, or cannot be, nobody knows what was played.
        return new CardSays(stage.Ready && stage.Problem.Length == 0 ? NothingYet : string.Empty, string.Empty, null, CardButton.Again);
    }

    private string OnceMore(string title, string with)
        => phrases.Get(174, title, with, static (a, b) => b.Length > 0 ? $"{a} once more, with {b}." : $"{a} once more.");

    /// <summary> As it goes on behind a name: "Waiting for Mira" is "waiting for Mira" there. What begins with somebody's name stays as it is. </summary>
    private string Quietly(string words)
        => phrases.Get(175, words, string.Empty, static (a, _) => a.StartsWith("Waiting ", StringComparison.Ordinal) || a.StartsWith("Getting ", StringComparison.Ordinal) || a.StartsWith("Sending ", StringComparison.Ordinal)
            || a.StartsWith("Stand ", StringComparison.Ordinal) ? char.ToLowerInvariant(a[0]) + a[1..] : a);

    /// <summary> The lower line of the card: what plays, who else does, and the buttons, each in a place of its own. </summary>
    private void DrawCardLine(in AnimNow now, in CardSays says, ImDrawListPtr list, Vector2 at, float width, float frame, float scale)
    {
        var (gap, right) = (3f * scale, at.X + width - 9f * scale);
        var wide = MathF.Max(Ui.ButtonWidth(AgainLabel, FontAwesomeIcon.Play), MathF.Max(Ui.ButtonWidth("Stop", FontAwesomeIcon.Stop), Ui.ButtonWidth("Cancel", FontAwesomeIcon.Times)));
        right -= wide;
        ImGui.SetCursorScreenPos(new Vector2(right, at.Y));
        DrawCardButton(now, says, wide);

        // The shot of what plays, and setting the two apart.
        var shots = plugin.Shots;
        var mayShot = !now.Led && shots is { } control && (now.State == AnimState.Playing || says.Asks || control.On || control.Plays);
        var cannot = mayShot && shots!.Note.Length > 0;
        right -= frame + 5f * scale;
        ImGui.SetCursorScreenPos(new Vector2(right, at.Y));
        if (CardSign("shot", FontAwesomeIcon.Video, now.Led ? ShotTheirsTip : !mayShot ? ShotNotTip : cannot ? phrases.Get(176, shots!.Note, string.Empty, static (a, _) => $"{IntimateWindow.ShotCannotTip}{a}.") : shots!.On ? IntimateWindow.ShotOnTip : AnimShotTip,
                mayShot && !cannot, mayShot && shots!.On) && shots!.Set(!shots.On, "the Animations tab") is { Length: > 0 } words)
            plugin.Toasts.Say(ShotControl.Name, words, ToastKind.Info, TimeSpan.FromSeconds(3));
        if (AnimSeen is { } seen)
            seen.Shot = mayShot ? Middle() : default;

        // Record mode, for who has it: it films what plays.
        if (Config.ObsEnabled && plugin.Records is { } records)
        {
            right -= frame + gap;
            ImGui.SetCursorScreenPos(new Vector2(right, at.Y));
            var mayFilm = !now.Led && (now.State == AnimState.Playing || says.Asks || records.On);
            if (CardSign("record", FontAwesomeIcon.Circle, now.Led ? RecordTheirsTip : mayFilm ? RecordTip : RecordNotTip, mayFilm, records.On) && records.Turn(!records.On, "the Animations tab") is { Length: > 0 } not)
                plugin.Toasts.Say(Recording.RecordService.Name, not, ToastKind.Info, TimeSpan.FromSeconds(3));
            if (AnimSeen is { } filmed)
                filmed.Record = mayFilm ? Middle() : default;
        }

        right -= frame + gap;
        ImGui.SetCursorScreenPos(new Vector2(right, at.Y));
        DrawCardAdjust(now);

        // The song and lights of what the card names.
        right -= frame + gap;
        ImGui.SetCursorScreenPos(new Vector2(right, at.Y));
        var picks = says.Tile is { } tile && now.Stage.Choices(tile) is { Settings.Count: > 0 };
        if (CardSign("picks", FontAwesomeIcon.SlidersH, picks ? ChoicesSign : PicksNotTip, picks, picks && PicksSeen(says.Tile!)) && !SecondClick)
            PicksFromCard(says.Tile!);
        if (AnimSeen is { } signs)
            signs.Picks = picks ? Middle() : default;

        var left = at.X + 12f * scale;
        right = DrawBesides(now, list, left, right - 6f * scale, at.Y + frame * 0.5f, scale);
        if (says.Asks)
        {
            // The question to a pair, which can be taken back while the other one plays on.
            right -= frame;
            ImGui.SetCursorScreenPos(new Vector2(right, at.Y));
            if (Ui.IconButton("take-back", FontAwesomeIcon.Times, TakeBackTip, times: 0.8f))
                now.Stage.Stop();
            if (AnimSeen is { } asked)
                asked.TakeBack = Middle();
        }

        SayCard(now, says, list, new Vector2(left, MathF.Round(at.Y + (frame - ImGui.GetTextLineHeight()) * 0.5f)), right - left, scale);
    }

    private void DrawCardButton(in AnimNow now, in CardSays says, float wide)
    {
        var (word, icon) = says.Does switch
        {
            CardButton.Stop => ("Stop", FontAwesomeIcon.Stop),
            CardButton.Cancel => ("Cancel", FontAwesomeIcon.Times),
            _ => (AgainLabel, FontAwesomeIcon.Play),
        };

        var settled = CardSettled(says.Does);
        var may = says.Does != CardButton.Again || says.Tile != null && says.Not.Length == 0;
        ImGui.BeginDisabled(!may);
        var pressed = Ui.Button(word, icon, primary: says.Does == CardButton.Again && may, width: wide);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            if (says.Does == CardButton.Again && (says.Not.Length > 0 || says.Tip.Length > 0))
                Ui.Tooltip(says.Not.Length > 0 ? says.Not : says.Tip);
        }

        if (AnimSeen is { } seen)
        {
            (seen.Main, seen.MainAt) = (word, Middle());
            (seen.End, seen.Again) = (says.Does == CardButton.Again ? default : seen.MainAt, says.Does == CardButton.Again && may ? seen.MainAt : default);
        }

        if (!pressed || !may || !settled)
            return;

        if (says.Asks)
            now.Stage.StopAll("stopped by hand");
        else if (says.Does != CardButton.Again)
            now.Stage.Stop();
        else if (!says.Warns && now.Stage.Last != null)
            now.Stage.Again();
        else
            now.Stage.Play(says.Tile!);
    }

    /// <summary> Adjust lives on Overview, on the card of whoever it is about: there its arrows open, and stay open when they were. </summary>
    private void DrawCardAdjust(in AnimNow now)
    {
        var plays = !now.Led && !now.Alone && now.State == AnimState.Playing && now.On is not { Solo: true };
        var tools = plays ? PartsEditor.ToolsFor?.Invoke(now.With.Name) ?? plugin.Tools?.ViewOf(plugin.Tools.Who(now.With.Name)) : null;
        var may = tools is { LineUp: { } line } && (line.May || line.On);
        if (CardSign("adjust", FontAwesomeIcon.ArrowsAlt, may ? AdjustTip : tools?.LineUp.WhyNot is { Length: > 0 } not ? not : AdjustNotTip, may))
        {
            if (!(tools!.LineUp.On && tools.NudgesOpen))
                tools.OpenAdjust();
            GoTo(Tab.Overview);
        }

        if (AnimSeen is { } seen)
            seen.Adjust = may ? Middle() : default;
    }

    /// <summary> The panel is there for this one, and in sight: one that was opened from its tile is not beside the folders. </summary>
    private bool PicksSeen(AnimTile tile) => animPages.Open == Topic.Home && tile.Id == animPicks && (animPicksCard || !ShowsFolders);

    /// <summary> The panel with a mod's settings, from the card: it stands beside the folders as well as beside a wall. </summary>
    private void PicksFromCard(AnimTile tile)
    {
        var shut = PicksSeen(tile);
        animPages.Open = Topic.Home;
        ShowPicks(shut ? null : tile);
        animPicksCard = !shut;
        Turned();
    }

    /// <summary> The name of what plays and the words behind it; where both do not fit, the name gives way first, but not for more than half. </summary>
    private void SayCard(in AnimNow now, in CardSays says, ImDrawListPtr list, Vector2 at, float room, float scale)
    {
        const string between = " \u00b7 ";
        var dot = says.Words.Length > 0 ? ImGui.CalcTextSize(between).X : 0f;
        var words = says.Words.Length > 0 ? ImGui.CalcTextSize(says.Words).X : 0f;
        var title = Ui.Fit(says.Title, MathF.Max(room - dot - words, says.Words.Length > 0 ? room * 0.45f : room));
        var wide = ImGui.CalcTextSize(title).X;
        var behind = says.Words.Length > 0 ? Ui.Fit(says.Words, room - dot - wide) : string.Empty;
        list.AddText(at, Theme.U32(says.Goes ? Theme.Lilac : says.Tile != null || says.Title != NothingYet ? Theme.Muted : Theme.Faint), title);
        if (behind.Length > 0)
        {
            list.AddText(at + new Vector2(wide, 0f), Theme.U32(Theme.Muted), between);
            list.AddText(new Vector2(MathF.Round(at.X + wide + dot), at.Y), Theme.U32(says.Warns ? Theme.Warn : Theme.Muted), behind);
        }

        if (AnimSeen is { } seen)
            (seen.Title, seen.Said) = (says.Title, says.Words);
        if ((!ReferenceEquals(title, says.Title) || !ReferenceEquals(behind, says.Words)) && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at, at + new Vector2(room, ImGui.GetTextLineHeight())))
            Ui.Tooltip(says.Title, says.Words, string.Empty);
    }

    // ---- who else plays ----

    /// <summary> Two small faces for each of the others who play meanwhile: a click goes to them. They stand at the end of what the card says, and the last ones are only counted where that gets
    /// short. Where they begin. </summary>
    private float DrawBesides(in AnimNow now, ImDrawListPtr list, float left, float right, float middle, float scale)
    {
        var others = now.Stage.Besides;
        AnimSeen?.Besides.Clear();
        var (radius, hidden) = (10.5f * scale, 0);
        for (var i = 0; i < others.Count; i++)
        {
            var other = others[i];
            var two = other.Other.Length > 0;
            var wide = (two ? 43f : 29f) * scale;
            if (right - wide - left < LeastSaid * scale)
            {
                hidden = others.Count - i;
                break;
            }

            right -= wide;
            var (min, size) = (new Vector2(right, middle - 13.5f * scale), new Vector2(wide - 3f * scale, 27f * scale));
            ImGui.SetCursorScreenPos(min);
            ImGui.PushID(i);
            var clicked = ImGui.InvisibleButton("beside", size) && !SecondClick;
            ImGui.PopID();
            var hovered = ImGui.IsItemHovered();
            list.AddRectFilled(min, min + size, Theme.U32(hovered ? Theme.RaisedHover : Theme.Window, hovered ? 1f : 0.45f), size.Y * 0.5f);
            var user = other.One.Length == 0;
            DrawFace(list, new Vector2(min.X + 13f * scale, middle), radius, user ? plugin.Deformer.LocalName : other.One, Ui.RoleColour(other.Gives ? 1 : 2), scale);
            if (two)
                DrawFace(list, new Vector2(min.X + 27f * scale, middle), radius, other.Other, Ui.RoleColour(other.Gives ? 2 : 1), scale);
            AnimSeen?.Besides.Add((other.One, other.Other, other.Title, min + size * 0.5f));
            if (hovered)
            {
                var who = phrases.Get(177, user ? "you" : other.One, other.Other, static (a, b) => b.Length > 0 ? $"{a} and {b}" : $"{a} alone");
                Ui.Tooltip(phrases.Get(178, other.Title, who, static (a, b) => $"{a}: {b}."), other.Waits ? "Waits to begin. Click to go there." : "Plays meanwhile. Click to go there.", string.Empty);
            }

            // Others stand there then: a second click is not meant for them.
            if (!clicked)
                continue;
            Turned();
            GoBeside(now.Stage, other.One);
        }

        if (hidden == 0)
            return right;

        var more = hidden switch { 1 => "+1", 2 => "+2", 3 => "+3", _ => "+" };
        right -= ImGui.CalcTextSize(more).X + 5f * scale;
        list.AddText(new Vector2(MathF.Round(right), MathF.Round(middle - ImGui.GetTextLineHeight() * 0.5f)), Theme.U32(Theme.Muted), more);
        return right - 3f * scale;
    }

    private static void GoBeside(IAnimStage stage, string one)
    {
        foreach (var person in stage.Leads)
        {
            if (person.Name != one)
                continue;
            stage.PickLead(person);
            return;
        }
    }
}
