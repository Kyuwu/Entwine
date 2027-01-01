using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> Behind the cog of the Pairs page, in the card: how far pairing goes, who may ask, and the ways to what everyone else may do, who is kept away and what others can see. </summary>
internal sealed partial class SettingsWindow
{
    private static readonly string[] StageLabels = ["By asking", "Synced people too", "Anyone near too"], StageLabelsShort = ["By asking", "Synced too", "Anyone near"];
    private static readonly FontAwesomeIcon[] StageIcons = [FontAwesomeIcon.UserPlus, FontAwesomeIcon.Sync, FontAwesomeIcon.Globe];
    private readonly string[] stageHints = [StageLine(PairStage.ByHand), StageLine(PairStage.AutoAsk), StageLine(PairStage.Everyone)];

    internal const string RealPairsLabel = "Real bodies in the picture";
    private const string RealPairsHelp = "You and whoever the card is about stand there as you look, or as they were last seen. Only on your screen. Off: figures of bones.";
    private const string MayAskLabel = "Others may ask me", MayAskHelp = "Players near you can ask to pair with you. For that, Entwine looks up the players near you on its server, without names.",
        FindLabel = "Others can find me", FindHelp = "Others near you with this on see you in their list, and you them. Anyone who knows your name could look up, from anywhere, that you use Entwine and roughly when you're online.",
        RestDoor = "What everyone else may do", KeptTitle = "Kept away", SeeTitle = "What others can see", OldServer = "This server can't do Anyone near yet.", NoSyncPlugin = "No sync plugin found. This needs Lightless, Snowcloak or PlayerSync.",
        KeptWords = "You removed them, said no, or let a question run out. Entwine doesn't ask about them or pair you with them by itself. They can still ask you.";

    /// <summary> For the offline checks: how many the page said last are kept away. </summary>
    internal static int KeptAwaySeen;

    /// <summary> What each step means, said under the bar while it is picked. </summary>
    internal static string StageLine(PairStage stage) => stage switch
    {
        PairStage.Off => "Nobody. Entwine connects to nothing.",
        PairStage.ByHand => "You ask them or they ask you. Both say yes.",
        PairStage.AutoAsk => "Also synced people who picked this too. Both say yes once.",
        _ => "Also anyone near who picked this. Only these are not asked.",
    };

    private void DrawHow(PairService pairing)
    {
        Gap(8f);
        DrawBackTitle(HowTitle, "Only by asking, synced people too, or anyone near.", PairsView.Somebody);
        Gap(6f);

        var stage = Config.Stage;
        var wide = ImGui.GetContentRegionAvail().X;
        var bar = ImGui.GetCursorScreenPos();

        // Where the names have no room around them, shorter ones: the line under the bar says the rest.
        var steps = Array.Exists(StageLabels, label => ImGui.CalcTextSize(label).X + 24f * S > wide / StageLabels.Length) ? StageLabelsShort : StageLabels;
        var pressed = Ui.StageBar("pair-stage", (int)stage - 1, steps, StageIcons, StageHints(), pairing.EveryoneFits == false && stage != PairStage.Everyone ? 2 : -1, OldServer,
            asks: everyoneAsks ? 2 : -1, words: Ui.StageWords(steps, wide), offFirst: false, found: StageLabels);
        GuideMarks.Rect("pairs-switch", bar, ImGui.GetItemRectMax());
        if (Config.AdultContent && stage != PairStage.Everyone)
            Search.Named(EveryoneAdultTitle, EveryoneAdultHelp);
        if (PairsNow is { } seen)
        {
            for (var i = 0; i < StageLabels.Length; i++)
                seen.At[StageLabels[i]] = Ui.StagesSeen[i];
        }

        if (pressed != (int)stage - 1)
        {
            // The first time it is said what it means before it is on.
            everyoneAsks = pressed == 2 && !Config.EveryoneKnown;
            if (!everyoneAsks)
                SetStage((PairStage)(pressed + 1));
        }

        stage = Config.Stage;
        Gap(8f);
        var top = ImGui.GetCursorPosY();
        Ui.Wrapped(StageLine(stage));
        if (everyoneAsks)
        {
            DrawEveryoneAsk();
            return;
        }

        DrawStageMore(pairing, stage);

        // As much room as the longest needs, so nothing under it moves from step to step.
        float High(string one, string two) => ImGui.CalcTextSize(one, false, wide).Y + ImGui.CalcTextSize(two, false, wide).Y;
        var high = MathF.Max(High(StageLine(PairStage.Everyone), PublicLine), High(StageLine(PairStage.AutoAsk), NoSyncPlugin));
        ImGui.SetCursorPosY(top);
        ImGui.Dummy(new Vector2(wide, high));

        DrawLine(10f, 4f);
        var from = ImGui.GetCursorScreenPos();
        var ask = Config.AcceptPairRequests;
        if (HowSwitch(MayAskLabel, MayAskHelp, ref ask, ask ? string.Empty : stage >= PairStage.AutoAsk ? "Only synced people can" : "Friends can't ask you now"))
        {
            Config.AcceptPairRequests = ask;
            Config.Save();
        }

        // On Anyone near one is found already. There it is about what is for adults.
        if ((stage == PairStage.Off ? KeptStage : stage) != PairStage.Everyone)
        {
            var find = Config.Findable;
            if (HowSwitch(FindLabel, FindHelp, ref find, string.Empty))
            {
                Config.Findable = find;
                Config.Save();
            }
        }
        else if (Config.AdultContent)
        {
            DrawEveryoneAdult();
        }

        GuideMarks.Rect("pairs-more", from, new Vector2(from.X + wide, ImGui.GetCursorScreenPos().Y));
        DrawLine(4f, 4f);
        if (Door(RestDoor, PairPicks.Of(PairPicks.Picks.Of(Config, null), PairPicks.Picks.Usual), Theme.Lilac))
            OpenView(PairsView.Rest);
        KeptAwaySeen = Math.Max((Config.AutoPairSkip ?? []).Count, (Config.EveryoneSkip ?? []).Count);
        if (Door(KeptTitle, KeptAwaySeen == 0 ? "Nobody" : pairsSays.Get(31, Number(KeptAwaySeen), string.Empty, static (a, _) => a == "1" ? "1 person" : $"{a} people"), Theme.Faint))
            OpenView(PairsView.Kept);
        if (Door(SeeTitle, string.Empty, Theme.Faint))
            OpenView(PairsView.See);
        DrawLine(4f, 4f);
        var real = Config.RealBodiesPairs;
        if (HowSwitch(RealPairsLabel, RealPairsHelp, ref real, string.Empty))
        {
            Config.RealBodiesPairs = real;
            Config.Save();
        }
    }

    /// <summary> What each step means, under the mouse. While there are synced pairs that go on now, the lowest one says that they wait then. </summary>
    private string[] StageHints()
    {
        var synced = 0;
        if (Config.AutoPair)
        {
            foreach (var link in Config.Links ?? [])
                synced += link.Auto ? 1 : 0;
        }

        stageHints[0] = synced == 0 ? StageLine(PairStage.ByHand) : pairsSays.Get(60, Number(synced), string.Empty, static (a, _) =>
            $"{StageLine(PairStage.ByHand)} {(a == "1" ? "Your synced pair then waits" : $"Your {a} synced pairs then wait")} until you pick Synced people too again.");
        return stageHints;
    }

    /// <summary> Under what a step means: what more there is to say on it right now. </summary>
    private void DrawStageMore(PairService pairing, PairStage stage)
    {
        var through = stage >= PairStage.AutoAsk && pairing.SyncPluginsFound is { Count: > 0 } found ? ThroughWords(found, pairing.AutoNearby) : string.Empty;
        if (stage == PairStage.Everyone)
        {
            if (through.Length > 0 && ImGui.IsItemHovered())
                Ui.Tooltip(through);
            if (pairing.EveryoneFits == false)
                Ui.Wrapped(OldServer, Theme.Warn);
            else
                Ui.Wrapped(PublicLine, Vector4.Lerp(Theme.Pink, Theme.Text, 0.4f));
        }
        else if (stage == PairStage.AutoAsk)
        {
            Ui.Wrapped(through.Length > 0 ? through : NoSyncPlugin, through.Length > 0 ? Theme.Faint : Theme.Warn);
        }
        else if (stage == PairStage.ByHand)
        {
            var waiting = 0;
            foreach (var link in Config.Links ?? [])
                waiting += Waits(link) ? 1 : 0;
            if (waiting > 0)
                Ui.Wrapped(pairsSays.Get(32, Number(waiting), string.Empty, static (a, _) => a == "1" ? "1 synced pair waits until you pick Synced people too." : $"{a} synced pairs wait until you pick Synced people too."), Theme.Faint);
        }
    }

    private (string[] Names, int Near, string Words) throughWas = ([], -1, string.Empty);

    /// <summary> Which sync plugins it goes by, and how many of their people are near. With none it says nothing of that, as it may only not have looked yet. </summary>
    private string ThroughWords(IReadOnlyList<string> found, int near)
    {
        var same = throughWas.Near == near && throughWas.Names.Length == found.Count;
        for (var i = 0; same && i < found.Count; i++)
            same = throughWas.Names[i] == found[i];
        if (same)
            return throughWas.Words;

        var all = string.Join(", ", found);
        throughWas = ([.. found], near, near == 0 ? $"Through {all}." : $"Through {all}. {Words.Count(near, "synced player")} near you.");
        return throughWas.Words;
    }

    /// <summary> Whether people just met see and do what is for adults: only as long as everyone else may do everything. </summary>
    private void DrawEveryoneAdult()
    {
        EveryoneSeen.Switch = true;
        var close = PairRules.ForRest(Config).Close;
        var why = close switch
        {
            PairClose.HandsOff => "Everyone else is on Hands off",
            PairClose.Friends => "Everyone else is on As friends",
            PairClose.Everyday => "Everyone else is on Nothing 18+",
            _ => string.Empty,
        };
        var on = Config.EveryoneAdult;
        if (!HowSwitch(EveryoneAdultTitle, EveryoneAdultHelp, ref on, why, dim: why.Length > 0))
            return;
        Config.EveryoneAdult = on;
        Config.Save();
    }

    private static void DrawLine(float over, float under)
    {
        Gap(over);
        var min = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(min, min + new Vector2(ImGui.GetContentRegionAvail().X, 0f), Theme.U32(Theme.Line, 0.8f), S);
        Gap(under);
    }

    /// <summary> How high a line with a switch, or one that leads on, is before scaling. </summary>
    private const float HowRow = 33f;

    /// <summary> A switch with its name and a small sign that says what it does. "note" stands before the switch where there is room.
    /// "dim": it can't be flipped now, and the note under it says why. </summary>
    private static bool HowSwitch(string label, string help, ref bool on, string note, bool dim = false)
    {
        var (min, high, line) = (ImGui.GetCursorScreenPos(), HowRow * S, ImGui.GetTextLineHeight());
        var (list, wide) = (ImGui.GetWindowDrawList(), ImGui.GetContentRegionAvail().X);
        var text = new Vector2(min.X, MathF.Round(min.Y + (high - line) * 0.5f));
        var label1 = ImGui.CalcTextSize(label).X;
        ImGui.SetCursorScreenPos(text);
        ImGui.TextColored(dim ? Theme.Muted : Theme.Text, label);
        Search.Named(label, help, row: true);
        if (dim && ImGui.IsItemHovered())
            Ui.Tooltip(note);
        Ui.Help(help);

        var right = min.X + wide - Ui.SwitchSize.X;
        var from = min.X + label1 + line + 18f * S;
        if (dim)
            list.AddText(new Vector2(min.X, text.Y + line), Theme.U32(Theme.Faint), Ui.Fit(note, right - 9f * S - min.X));
        else if (note.Length > 0 && ImGui.CalcTextSize(note).X <= right - 9f * S - from)
            list.AddText(new Vector2(MathF.Round(right - 9f * S - ImGui.CalcTextSize(note).X), text.Y), Theme.U32(Theme.Faint), note);

        ImGui.PushID(label);
        ImGui.SetCursorScreenPos(new Vector2(right, min.Y + (high - ImGui.GetFrameHeight()) * 0.5f));
        ImGui.BeginDisabled(dim);
        var flipped = Ui.Switch("##switch", ref on);
        ImGui.EndDisabled();
        if (dim && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip(note);
        Note(label);
        ImGui.PopID();
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(wide, dim ? high + line : high));
        return flipped && !dim;
    }

    /// <summary> A line that leads on to a card of its own, with a few words at its right. </summary>
    private static bool Door(string label, string note, Vector4 ink)
    {
        var (min, high, line) = (ImGui.GetCursorScreenPos(), HowRow * S, ImGui.GetTextLineHeight());
        var (list, wide) = (ImGui.GetWindowDrawList(), ImGui.GetContentRegionAvail().X);
        var pressed = ImGui.InvisibleButton(label, new Vector2(wide, high));
        var over = ImGui.IsItemHovered();
        Note(label);
        if (over)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            list.AddRectFilled(min - new Vector2(5f * S, 0f), min + new Vector2(wide + 5f * S, high), Theme.U32(Theme.Raised, 0.7f), 6f * S);
        }

        var y = MathF.Round(min.Y + (high - line) * 0.5f);
        list.AddText(new Vector2(min.X, y), Theme.U32(Theme.Text), label);
        Ui.IconAt(list, FontAwesomeIcon.ChevronRight, new Vector2(min.X + wide - 5f * S, min.Y + high * 0.5f), Theme.U32(over ? Theme.Text : Theme.Faint), 0.72f);
        var room = wide - ImGui.CalcTextSize(label).X - 32f * S;
        var shown = Ui.Fit(note, room);
        if (room > 40f * S)
            list.AddText(new Vector2(MathF.Round(min.X + wide - 19f * S - ImGui.CalcTextSize(shown).X), y), Theme.U32(ink), shown);
        if (over && !ReferenceEquals(shown, note))
            Ui.Tooltip(note);
        return pressed;
    }

    /// <summary> The top of a card that is behind another one: the way back, and what it is; "sign" is behind a small sign there. Returns where the arrow back is. </summary>
    private Vector2 DrawBackTitle(string title, string help, PairsView back, string sign = "")
    {
        var min = ImGui.GetCursorScreenPos();
        var side = ImGui.GetFrameHeight();
        ImGui.SetCursorScreenPos(min - new Vector2(6f * S, 0f));
        if (Ui.IconButton("##back", FontAwesomeIcon.ChevronLeft, "Back"))
            OpenView(back);
        Note("back");
        var arrow = ItemMiddle();
        var at = min + new Vector2(side, (side - 26f * S) * 0.5f);
        ImGui.SetCursorScreenPos(at);
        CardTitle(title);
        Search.Named(title, help, title: true);
        if (sign.Length > 0)
            TitleSign(at, title, sign);
        ImGui.SetCursorScreenPos(new Vector2(min.X, min.Y + side));
        return arrow;
    }

    // ---- who is kept away ----

    private static string WhyKept(KeptWhy why) => why switch
    {
        KeptWhy.Removed => "Removed",
        KeptWhy.SaidNo => "You said no",
        KeptWhy.RanOut => "No answer in time",
        KeptWhy.SentAway => "You sent them away",
        _ => "From before",
    };

    /// <summary> Everybody on the card: who was kept away when it was opened, and under them whoever came in since.
    /// A line stays until the card is left, so a second click never hits somebody else. </summary>
    private readonly List<KeptOne> keptShown = [];

    /// <summary> The list they were read from and for which width, whether every reason has a line of its own as a name did not fit beside it then, and in which frame the card was drawn last. </summary>
    private (List<string>? From, float Wide, bool Two, int Frame) keptWas;

    private void DrawKept(PairService pairing)
    {
        Gap(8f);
        DrawBackTitle(KeptTitle, KeptWords, PairsView.How);
        CardWords(KeptWords, under: 8f);
        const string label = "Let back", done = "Done";
        var (wide, line, frame) = (ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeight(), ImGui.GetFrameCount());
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8f, 3.5f) * S);
        var button = Ui.ButtonWidth(label);
        if (frame - keptWas.Frame > 1)
        {
            keptShown.Clear();
            keptWas = default;
        }

        // The list is never changed in place, so another one is news.
        if (Config.AutoPairSkip is { } skip && (!ReferenceEquals(keptWas.From, skip) || keptWas.Wide != wide))
        {
            foreach (var one in pairing.KeptAway)
            {
                var had = keptShown.FindIndex(old => old.Identity == one.Identity);
                if (had >= 0)
                    keptShown[had] = one;
                else
                    keptShown.Add(one);
            }

            // Whoever comes in later makes no line higher.
            var tight = keptWas.Wide == wide ? keptWas.Two : keptShown.Exists(one => ImGui.CalcTextSize(NameOfKept(one)).X + ImGui.CalcTextSize(WhyKept(one.Why)).X > wide - button - 17f * S);
            keptWas = (skip, wide, tight, frame);
        }

        keptWas.Frame = frame;
        KeptAwaySeen = Config.AutoPairSkip?.Count ?? 0;
        var (two, high) = (keptWas.Two, (keptWas.Two ? 42f : 31f) * S);
        foreach (var one in keptShown)
        {
            var (min, list) = (ImGui.GetCursorScreenPos(), ImGui.GetWindowDrawList());
            ImGui.Dummy(new Vector2(wide, high));
            var over = ImGui.IsItemHovered();
            var visible = ImGui.IsItemVisible();
            var next = ImGui.GetCursorScreenPos();
            if (!visible)
                continue;
            if (!ReferenceEquals(one, keptShown[0]))
                list.AddLine(min, min + new Vector2(wide, 0f), Theme.U32(Theme.Line, 0.6f), S);

            // The name as far as it goes beside the reason, or over it; the world only where there is room for it too.
            var (name, why, y) = (NameOfKept(one), WhyKept(one.Why), MathF.Round(min.Y + (two ? high * 0.5f - line : (high - line) * 0.5f)));
            var reason = MathF.Round(two ? min.X : min.X + wide - button - 9f * S - ImGui.CalcTextSize(why).X);
            var room = two ? wide - button - 9f * S : reason - min.X - 8f * S;
            var shown = Ui.Fit(name, room);
            list.AddText(new Vector2(min.X, y), Theme.U32(Theme.Text), shown);
            var after = ImGui.CalcTextSize(shown).X + 7f * S;
            var world = one.World.Length > 0 && after + ImGui.CalcTextSize(one.World).X <= room;
            if (world)
                list.AddText(new Vector2(MathF.Round(min.X + after), y), Theme.U32(Theme.Faint), one.World);
            list.AddText(new Vector2(reason, two ? y + line : y), Theme.U32(Theme.Faint), why);
            ImGui.PushID(one.Identity);
            ImGui.SetCursorScreenPos(new Vector2(min.X + wide - button, MathF.Round(min.Y + (high - ImGui.GetFrameHeight()) * 0.5f)));
            var back = !pairing.IsKeptAway(one.Identity);
            if (back)
            {
                ImGui.Dummy(new Vector2(button, ImGui.GetFrameHeight()));
                list.AddText(new Vector2(MathF.Round(min.X + wide - (button + ImGui.CalcTextSize(done).X) * 0.5f), MathF.Round(min.Y + (high - line) * 0.5f)), Theme.U32(Theme.Muted), done);
            }
            else if (Ui.Button(label))
            {
                pairing.LetBack(one.Identity);
            }

            var pressable = ImGui.IsItemHovered();
            if (PairsNow is { } seen)
                seen.Rows.Add((name, "Kept", false, back ? done : why, ItemMiddle()));
            ImGui.PopID();
            if (over && !pressable && (!ReferenceEquals(shown, name) || !world && one.World.Length > 0))
                Ui.Tooltip(name, one.World, string.Empty);
            ImGui.SetCursorScreenPos(next);
        }

        ImGui.PopStyleVar();
        if (KeptAwaySeen > 0)
            return;
        Gap(keptShown.Count > 0 ? 6f : 0f);
        Ui.Wrapped("Nobody.", Theme.Faint);
    }

    private string NameOfKept(KeptOne one) => pairsSays.Get(34, one.Identity, string.Empty, static (a, _) => a.Split('@')[0]);
}
