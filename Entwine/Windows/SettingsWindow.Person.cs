using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> The card about the user and one pair: a picture of the two, and bars with how close that one may come, their animations and their cum, and the user's own clothes.
/// The same card is there for everyone else, whoever has no choices of their own. </summary>
internal sealed partial class SettingsWindow
{
    private PairLink? removeArmed;
    private long removeArmedAt;

    private readonly PairPicture picture = new();
    private readonly Phrases personSays = new();

    private const string PausedTip = "Resume first.", RestYesTip = "Only for one person at a time.", LightestTip = "Not while it is hands off.", NoAdultTip = "Not while nothing 18+ happens with them.";

    /// <summary> For the offline checks: the card as last drawn, null while another one is there instead. </summary>
    internal static PersonSeen? PersonPageSeen { get; private set; }

    /// <summary> What stood on the card, and where the middle of each thing to press was: zero for one that was not there. </summary>
    internal sealed class PersonSeen
    {
        public string Name = string.Empty, Pill = string.Empty, First = string.Empty, Second = string.Empty;
        public Vector2 BackAt, PauseAt, ForeverAt, HourAt, LikeAt, BinAt;

        /// <summary> How far the bar on the picture goes that says for how long, while there is one. </summary>
        public Vector2 BarMin, BarMax;
        public bool Paused;
        public float Height;
    }

    /// <summary> The name at the top of a card, against the other words. </summary>
    private const float NameSize = 1.22f;

    /// <summary> How high a bar of the card is, before scaling. </summary>
    private const float BarHigh = 38f;

    /// <summary> The card of a pair, or with none that of everyone else. "placedHere": they stand under Here in the list. </summary>
    private void DrawPerson(PairService pairing, PairLink? link, bool placedHere, bool narrow)
    {
        var seen = PersonPageSeen = new PersonSeen { Paused = link != null && Config.IsPaused(link) };
        var top = ImGui.GetCursorPosY();
        var standing = link != null ? StandingOf(pairing, link, placedHere) : default;
        seen.Pill = standing.Word ?? string.Empty;
        DrawPersonPicture(link, seen, link == null || ShowsClothes(link) ? 84f : narrow ? 112f : 128f, standing.Warns);
        DrawPersonHead(pairing, link, seen);
        DrawPersonBars(pairing, link, seen.Paused, narrow);
        DrawPersonFoot(pairing, link, standing, seen);
        seen.Height = ImGui.GetCursorPosY() - top;
    }

    /// <summary> Who it is, and at the right the pause, always at the same spot. With a pair that has come apart the way to ask them again stands there. </summary>
    private void DrawPersonHead(PairService pairing, PairLink? link, PersonSeen seen)
    {
        if (link == null)
        {
            (seen.Name, seen.BackAt) = (PairPicks.Rest, DrawBackTitle(PairPicks.Rest, PairPicks.RestHelp, PairsView.How, sign: PersonHelp()));
            Gap(3f);
            return;
        }

        var (min, high) = (ImGui.GetCursorScreenPos(), 27f * S);
        var room = ImGui.GetContentRegionAvail().X;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 3.5f * S));
        var ends = Config.PairingEnabled && !seen.Paused && !Waits(link) && link.IsFor(pairing.Identity) && CameApart(pairing.StatusOf(link));

        // As wide as the wider of its two words, so it never moves.
        var wide = ends ? Ui.ButtonWidth(AskLabel, FontAwesomeIcon.Link) : MathF.Max(Ui.ButtonWidth("Pause", FontAwesomeIcon.Pause), Ui.ButtonWidth("Resume", FontAwesomeIcon.Play));
        ImGui.SetCursorScreenPos(new Vector2(min.X + room - wide, MathF.Round(min.Y + (high - ImGui.GetFrameHeight()) * 0.5f)));
        if (ends)
        {
            var near = pairing.SeenHere(link.Identity) ?? pairing.NearbyOf(link.Identity);
            var why = "They are not near you now. Ask them when you meet.";
            if (near is { } them)
                pairing.CanAsk(them, out why);
            if (CardButton(AskLabel, FontAwesomeIcon.Link, primary: true, tip: PairRules.Plays(Config, link) > PairPlays.Ask ? PairedAgainAsks : PairedAgain, why: why) && near is { } asked)
                AskThem(asked);
        }
        else if (seen.Paused ? Ui.Button("Resume", FontAwesomeIcon.Play, primary: true, width: wide) : Ui.Button("Pause", FontAwesomeIcon.Pause, width: wide, tooltip: "Nothing goes to them and nothing comes from them, until you resume."))
        {
            if (seen.Paused)
                pairing.Resume(link.Mine, link.Identity);
            else
                PairPrompts.Pause(plugin, link.Mine, link.Identity, null);
        }

        seen.PauseAt = ItemMiddle();
        ImGui.PopStyleVar();
        ImGui.SetCursorScreenPos(min);
        var name = link.Name.Length > 0 ? link.Name : link.Identity;
        var keep = wide + 15f * S + ImGui.GetTextLineHeight();
        CardTitle(name, keep: keep);
        seen.Name = Ui.Fit(name, (room - keep) / NameSize);
        TitleSign(min, seen.Name, PersonHelp(), link.World.Length > 0 && ReferenceEquals(seen.Name, name) ? pairsSays.Get(8, name, link.World, static (a, b) => $"{a}, {b}") : link.World);
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(room, high + 4f * S));
    }

    /// <summary> What asking a pair anew brings: a yes to their animations belonged to the old one. </summary>
    private const string PairedAgain = "They say yes, and you are paired again.", PairedAgainAsks = $"{PairedAgain} Their animations ask first again.";

    /// <summary> Behind the title of a card, as wide as it is drawn, the small sign with what it says under the mouse.
    /// "tip" is what the title itself says there; of one that is cut the whole of it stands above that already. </summary>
    private static void TitleSign(Vector2 min, string shown, string help, string tip = "")
    {
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(ImGui.CalcTextSize(shown).X * NameSize, 26f * S));
        if (tip.Length > 0 && ImGui.IsItemHovered())
            Ui.Tooltip(tip);
        Ui.Help(help);
    }

    /// <summary> What a pick on this card is worth, said as it is. </summary>
    private string PersonHelp()
    {
        const string honest = "What you pick holds on your screen at once. It takes away from what Touch, Body and Settings allow. Only a yes to somebody's animations adds something: they start without a question.\nA friend of you both may still see the two of you together.";
        const string adult = "\nA very still 18+ animation can't always be told from an everyday one.";
        return Config.AdultContent ? honest + adult : honest;
    }

    /// <summary> Whether My clothes has a bar: only once they come off at all, and for a pair made by hand, as nobody can prove who the others are. </summary>
    private bool ShowsClothes(PairLink? link) => link is { Auto: false, Light: false } && Config.AdultContent && Config.SavedSetup(plugin.Deformer.LocalName)?.Clothes.On == true;

    /// <summary> The two of them, and while the pair is paused for how long, on the picture. </summary>
    private void DrawPersonPicture(PairLink? link, PersonSeen seen, float high, bool faint)
    {
        var picks = PairPicks.Picks.Of(Config, link);
        var asks = picks.Yes == PairPlays.Ask || picks.Again;
        var scene = new PairScene(picks.Close, asks, !asks && picks.Yes == PairPlays.Everyday && picks.Close == PairClose.All, !asks && picks.Yes > PairPlays.Ask, seen.Paused) { Off = link != null && !Config.PairingEnabled, Faint = faint };
        var (corner, scroll, full) = (ImGui.GetWindowPos(), ImGui.GetScrollY(), ImGui.GetWindowSize().X);
        var (least, room) = (Ui.PickBarWidth(PauseLabels), PairPicture.Between((full - 2f) / S, high) * S);

        // As wide as looks well, but between the legs of the two: a little closer round its words where it has to be.
        var wide = MathF.Round(MathF.Min(least + 26f * S, MathF.Max(room, least - 8f * S)));
        CardPicture(scene, link?.Identity ?? string.Empty, link == null ? string.Empty : FirstOf(pairsSays, link.Name), high, who: link?.Name ?? string.Empty);
        if (link == null || !seen.Paused)
            return;

        var below = ImGui.GetCursorScreenPos();
        var until = PairRules.PausedUntil(Config, link.Mine, link.Identity);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 3.5f * S));
        var at = new Vector2(MathF.Round(corner.X + (full - wide) * 0.5f), MathF.Round(corner.Y - scroll + high * S - ImGui.GetFrameHeight() - 11f * S));
        ImGui.SetCursorScreenPos(at);
        var picked = until == PairRule.Forever ? 0 : 1;
        var pressed = Ui.PickBar("howlong", picked, PauseLabels, wide);
        (seen.BarMin, seen.BarMax) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (picked == 1 && ImGui.IsItemHovered())
            Ui.Tooltip(PairPicks.Left(until));
        (seen.ForeverAt, seen.HourAt) = (at + new Vector2(wide * 0.3f, 12f * S), at + new Vector2(wide * 0.8f, 12f * S));
        ImGui.PopStyleVar();

        // An hour pressed again is an hour from now on.
        if (pressed == 1 || pressed == 0 && picked != 0)
            plugin.Pairing.Pause(link.Mine, link.Identity, pressed == 1 ? TimeSpan.FromHours(1) : null);
        ImGui.SetCursorScreenPos(below);
    }

    private static readonly string[] PauseLabels = ["Until I resume", "For 1 hour"];

    /// <summary> Whose Nothing 18+ was lowered while adult content is off. </summary>
    private (string Mine, string Identity)? everydayWas;

    /// <summary> The bars. One that means nothing as things are is dim and says why; what can't be picked is only shown. </summary>
    private void DrawPersonBars(PairService pairing, PairLink? link, bool paused, bool narrow)
    {
        var adult = Config.AdultContent;
        var picks = PairPicks.Picks.Of(Config, link);
        var grown = adult && picks.Close == PairClose.All;
        var name = link != null ? FirstOf(pairsSays, link.Name) : string.Empty;
        var (mine, identity) = (link?.Mine ?? string.Empty, link?.Identity ?? string.Empty);
        var still = paused ? PausedTip : string.Empty;

        // With adult content off there is no step without it either: everything is without it.
        var close = adult || picks.Close < PairClose.Everyday ? (int)picks.Close : 2;
        var (closes, plays) = adult ? (PairPicks.CloseLabels, PairPicks.PlaysLabels) : (PairPicks.CloseLabelsEveryday, PairPicks.PlaysLabelsEveryday);
        var closeIcons = adult ? PairPicks.CloseIcons : PairPicks.CloseIconsEveryday;
        var wide = ImGui.GetContentRegionAvail().X;
        var icons = Ui.StageFits(closes, closeIcons, wide) && Ui.StageFits(plays, PairPicks.PlaysIcons, wide) && (!adult || Ui.StageFits(PairPicks.CumLabels, PairPicks.CumIcons, wide));
        var words = MathF.Min(MathF.Min(Ui.StageWords(closes, wide), Ui.StageWords(plays, wide)), adult ? Ui.StageWords(PairPicks.CumLabels, wide) : 1f);
        var pressed = Ui.StageRow("close", PairPicks.Close, PairPicks.CloseHelp, close, closes, icons ? closeIcons : [], adult ? PairPicks.CloseMeans : PairPicks.CloseMeansEveryday, still: still, keeps: true, tall: BarHigh, size: words, quiet: narrow);
        if (pressed >= 0 && pressed != close)
        {
            // With adult content off Nothing 18+ shows as Everything: back at that stop it is what it was, or a no would be lost unseen.
            var next = adult || pressed != 2 ? (PairClose)pressed : everydayWas == (mine, identity) ? PairClose.Everyday : PairClose.All;
            if (!adult && close == 2)
                everydayWas = (link != null ? PairRules.For(Config, link.Mine, link.Identity) : PairRules.ForRest(Config)).Close == PairClose.Everyday ? (mine, identity) : null;
            pairing.Pick(mine, identity, rule => rule.Close = next);
        }

        // A yes is for one pair, and only as far as they may come.
        Gap(5f);
        var yes = !adult ? -1 : link == null || picks.Close == PairClose.HandsOff ? (int)PairPlays.Everyday : grown ? -1 : (int)PairPlays.Always;
        var means = PairPicks.PlaysMeans(name, adult, grown, picks.Again ? picks.Yes : null);

        // With a longer name there is no room for it beside the title. Whose card it is stands at its top.
        if (ImGui.CalcTextSize(means[(int)picks.Yes]).X > wide - ImGui.CalcTextSize(PairPicks.Plays).X - 14f * S)
            means = PairPicks.PlaysMeans(string.Empty, adult, grown, picks.Again ? picks.Yes : null);
        pressed = Ui.StageRow("plays", PairPicks.Plays, PairPicks.PlaysHelp, (int)picks.Yes, plays, icons ? PairPicks.PlaysIcons : [], means, yes,
             link == null ? RestYesTip : picks.Close == PairClose.HandsOff ? LightestTip : NoAdultTip, still, keeps: true, tall: BarHigh, size: words, quiet: narrow);
        if (pressed >= 0)
            PickPlays(pairing, link, (PairPlays)pressed, picks.Yes);

        if (!adult)
            return;
        Gap(5f);
        var off = grown ? still : link == null ? "Off, as nothing 18+ happens." : personSays.Get(2, name, string.Empty, static (a, _) => $"Off, as nothing 18+ happens with {a}.");
        var cum = grown ? (int)picks.Cum : (int)PairCum.Nowhere;
        pressed = Ui.StageRow("cum", PairPicks.Cum, PairPicks.CumHelp, cum, PairPicks.CumLabels, icons ? PairPicks.CumIcons : [], PairPicks.CumMeans, still: off, keeps: grown, tall: BarHigh, size: words, quiet: narrow);
        if (pressed >= 0 && pressed != cum)
            pairing.Pick(mine, identity, rule => rule.Cum = (PairCum)pressed);

        if (!ShowsClothes(link))
            return;
        Gap(5f);
        var clothes = grown ? Math.Max(0, Array.IndexOf(PairPicks.ClothesStops, link!.Clothes)) : 0;
        pressed = Ui.StageRow("clothes", PairPicks.Clothes, PairPicks.ClothesHelp, clothes, PairPicks.ClothesLabels, icons ? PairPicks.ClothesIcons : [], PairPicks.ClothesMeans, still: off, keeps: grown, tall: BarHigh, size: words, quiet: narrow);
        if (pressed >= 0 && pressed != clothes)
            pairing.PickClothes(link!, PairPicks.ClothesStops[pressed]);
    }

    /// <summary> A stop of Animations was pressed. The one that shows picked counts too: a yes that a Stop took back holds again, and Ask me takes back one that only waits. </summary>
    private static void PickPlays(PairService pairing, PairLink? link, PairPlays plays, PairPlays shown)
    {
        if (link == null)
        {
            if (plays != shown)
                pairing.Pick(string.Empty, string.Empty, rule => rule.NoPlays = plays == PairPlays.Never);
            return;
        }

        if (plays == PairPlays.Never ? shown != plays : plays != shown || link.Yes != plays || link.AsksAgain)
            pairing.PickPlays(link, plays);
    }

    /// <summary> Something was picked for this pair alone, or the user said yes to their animations for good. </summary>
    private bool HasOwn(PairLink link) => PairRules.IsOwn(Config, link.Mine, link.Identity) || link.Yes > PairPlays.Ask || link.Clothes != PairClothes.Ask;

    /// <summary> Said while it is not known how old their Entwine is. </summary>
    private const string NewerOnly = "On an Entwine from before 1.11 it can still land elsewhere.";

    /// <summary> How high the words at the bottom were at the most since this card was opened: with fewer words it keeps that length, so nothing moves while it is scrolled to its end. </summary>
    private (string Identity, float Wide, float High, int Frame) footWas = (string.Empty, 0f, 0f, -10);

    /// <summary> The line at the bottom: what does not work or is different with them, else what holds. At the right the way back to what holds for everyone, and the bin.
    /// Under it stands what an older Entwine on their side won't keep, where there is any such thing. Neither is ever cut. </summary>
    private void DrawPersonFoot(PairService pairing, PairLink? link, in Standing standing, PersonSeen seen)
    {
        Gap(5f);
        var (min, line, high, side) = (ImGui.GetCursorScreenPos(), ImGui.GetTextLineHeight(), 26f * S, 24f * S);
        var width = ImGui.GetContentRegionAvail().X;
        var from = min.X + width;
        var (first, ink, second, tone) = ("For pairs without their own, and new people.", Theme.Faint, string.Empty, Theme.Faint);
        if (link == null && Config.AdultContent && PairPicks.Picks.Of(Config, null) is { Close: PairClose.All, Cum: < PairCum.Anywhere })
            second = NewerOnly;
        if (link != null)
        {
            var name = FirstOf(pairsSays, link.Name);
            var now = Environment.TickCount64;
            var armed = ReferenceEquals(removeArmed, link) && now - removeArmedAt < 4000;

            // The bin asks in the line that is there anyway, so nothing moves.
            from -= side;
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 3.5f * S));
            ImGui.SetCursorScreenPos(new Vector2(from, min.Y + 1f * S));
            var removing = Ui.IconButton("##remove", FontAwesomeIcon.TrashAlt, armed ? "Click again to remove them. They are kept away then, until you let them back." : pairsSays.Get(33, name, string.Empty, static (a, _) => $"Remove {a}"), armed ? Theme.Bad : null, 0.86f);
            seen.BinAt = ItemMiddle();
            Note("bin");
            if (armed)
                ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), Theme.U32(Theme.Bad), 6f * S, ImDrawFlags.None, 1.5f * S);

            var picks = PairPicks.Picks.Of(Config, link);
            var own = HasOwn(link);
            (first, ink) = armed ? (personSays.Get(3, name, string.Empty, static (a, _) => $"Click again to remove {a}."), Theme.Bad)
                : standing.Says && !seen.Paused ? (standing.Tip, standing.Warns ? Theme.Warn : Theme.Faint)
                : seen.Paused ? (own && PairRules.PausedUntil(Config, link.Mine, link.Identity) == PairRule.Forever ? personSays.Get(4, name, string.Empty, static (a, _) => $"Your picks for {a} are kept.") : standing.Tip, Theme.Faint)
                : picks.Again ? (personSays.Get(5, name, string.Empty, static (a, _) => $"You pressed Stop, so {a} asks until your next yes."), Theme.Lilac)
                : own ? (personSays.Get(6, name, string.Empty, static (a, _) => $"Only for {a}."), Theme.Faint)
                : ("Same as everyone else.", Theme.Faint);
            if (own)
                DrawLikeRest(pairing, link, min, ref from, seen);
            ImGui.PopStyleVar();

            var keeps = Config.AdultContent && !seen.Paused && !standing.Warns && picks.Close == PairClose.All && picks.Cum < PairCum.Anywhere ? pairing.KeepsCum(link.Identity) : true;
            if (keeps == null)
                second = NewerOnly;
            else if (keeps == false)
                (tone, second) = (Theme.Warn, picks.Cum switch
                {
                    PairCum.Nowhere => personSays.Get(7, name, string.Empty, static (a, _) => $"On {a}'s older Entwine it can still land on you."),
                    PairCum.Body => personSays.Get(8, name, string.Empty, static (a, _) => $"On {a}'s older Entwine it can still go on your face or in you."),
                    _ => personSays.Get(9, name, string.Empty, static (a, _) => $"On {a}'s older Entwine it can still land on your face."),
                });

            if (removing && armed)
                SendOff(link.Identity, link.Name, link);
            else if (removing)
                (removeArmed, removeArmedAt) = (link, now);
        }

        // The first line is level with the two signs, and goes on under it where it does not fit beside them.
        var above = (high - line) * 0.5f;
        var tall = MathF.Max(high, above + FootWords(first, ink, new Vector2(min.X, min.Y + above), from - min.X - 8f * S));
        if (second.Length > 0)
            tall += 1f * S + FootWords(second, tone, new Vector2(min.X, min.Y + tall + 1f * S), width);
        (seen.First, seen.Second) = (first, second);
        var (who, frame) = (link?.Identity ?? string.Empty, ImGui.GetFrameCount());
        var same = footWas.Identity == who && footWas.Wide == width && frame - footWas.Frame <= 1;
        footWas = (who, width, same ? MathF.Max(tall, footWas.High) : tall, frame);
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, footWas.High));
    }

    /// <summary> The sign that lets a pair go by what counts for everyone else again. </summary>
    private void DrawLikeRest(PairService pairing, PairLink link, Vector2 min, ref float from, PersonSeen seen)
    {
        from -= 24f * S + 5f * S;
        ImGui.SetCursorScreenPos(new Vector2(from, min.Y + 1f * S));
        var pressed = Ui.IconButton("##like", FontAwesomeIcon.Undo, "Like everyone else: takes back what you picked for them, a yes too.", times: 0.86f);
        seen.LikeAt = ItemMiddle();
        Note("like");
        if (!pressed)
            return;

        if (PairRules.IsOwn(Config, link.Mine, link.Identity))
            pairing.PickLikeRest(link);

        // A yes is something of this pair alone as well: with it they would not be like everyone else.
        if (link.Yes > PairPlays.Ask)
            pairing.PickPlays(link, PairRules.ForRest(Config).NoPlays ? PairPlays.Never : PairPlays.Ask);
        if (link.Clothes != PairClothes.Ask)
            pairing.PickClothes(link, PairClothes.Ask);
    }

    /// <summary> Words in as many lines as they need in this much room. Returns how high that is. </summary>
    private static float FootWords(string words, Vector4 ink, Vector2 at, float room)
    {
        if (words.Length == 0)
            return 0f;

        ImGui.SetCursorScreenPos(new Vector2(at.X, MathF.Round(at.Y)));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + room);
        ImGui.TextColored(ink, words);
        ImGui.PopTextWrapPos();
        return ImGui.GetItemRectSize().Y;
    }
}
