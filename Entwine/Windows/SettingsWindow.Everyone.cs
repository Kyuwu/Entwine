using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> Anyone near on the Pairs page: what is said before it is picked for the first time, its switch for adult content, and the card of somebody just met. </summary>
internal sealed partial class SettingsWindow
{
    internal const string EveryoneAdultTitle = "18+ with people I just met";
    private const string EveryoneAdultHelp = "With people you don't know who have this on too: they get all your pairs get, 18+ and kisses too. Only starting animations is left out.";

    /// <summary> Anyone near was picked for the first time, and the question before it is on the card. </summary>
    private bool everyoneAsks;

    /// <summary> For the offline checks: what of this was drawn last. </summary>
    internal static (bool Asks, bool Switch, string Line, List<(string Name, string Pill)> Rows) EveryoneSeen = (false, false, string.Empty, []);

    /// <summary> Before Anyone near is picked for the first time: what it means, and the two answers. </summary>
    private void DrawEveryoneAsk()
    {
        Gap(12f);
        var list = ImGui.GetWindowDrawList();
        var (min, wide) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X);
        list.ChannelsSplit(2);
        list.ChannelsSetCurrent(1);
        ImGui.Indent(13f * S);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wide - 26f * S);
        Gap(10f);
        CardTitle("Pair with anyone near you?", keep: 13f * S);
        Gap(2f);
        const string words = $"Whoever is near and picked this too is paired with you, without a question, until you part. {MetSees}", all = $"{words}{MetTouch}";
        ImGui.TextColored(Theme.Muted, (PairRules.ForRest(Config).Close, Config.AdultContent) switch
        {
            (PairClose.HandsOff, _) => $"{words}{MetNoTouch}everyone else.",
            (PairClose.All, true) => $"{all} Nothing 18+, unless you switch that on too.",
            (_, true) => $"{all} Nothing 18+.",
            _ => all,
        });
        Gap(3f);
        ImGui.TextColored(Theme.Muted, "Nobody checks who is who.");
        Gap(3f);
        ImGui.TextColored(Theme.Muted, "Anyone who knows your name can look up that you use Entwine, and when you are on. See it as public.");
        Gap(9f);
        if (CardButton("Turn on", FontAwesomeIcon.Globe, primary: true))
            TurnOnEveryone(plugin.Pairing);
        ImGui.SameLine(0f, 8f * S);
        if (CardButton("Not now", null))
            everyoneAsks = false;
        Gap(12f);
        ImGui.PopTextWrapPos();
        ImGui.Unindent(13f * S);
        var max = new Vector2(min.X + wide, ImGui.GetCursorScreenPos().Y);
        list.ChannelsSetCurrent(0);
        list.AddRectFilled(min, max, Theme.U32(Theme.Window, 0.35f), 8f * S);
        list.AddRect(min, max, Theme.U32(Theme.Line), 8f * S, ImDrawFlags.None, S);
        list.ChannelsMerge();
        EveryoneSeen.Asks = true;
    }

    private void TurnOnEveryone(PairService pairing)
    {
        everyoneAsks = false;
        Config.EveryoneKnown = true;
        pairing.SetStage(PairStage.Everyone);
        plugin.Deformer.Refresh();
    }

    /// <summary> What keeps anybody from being met right now, for the head of the page; empty while nothing does. </summary>
    private (string Words, bool Warns) EveryoneTrouble(PairService pairing)
    {
        var trouble = pairing.EveryoneFits == false ? ("This server can't do Anyone near yet", true)
            : pairing.EveryoneTaken ? ("Entwine is on with your name on another computer, so nobody finds you here", true)
            : Config.Paused.Length > 0 ? (pairsSays.Get(30, Config.Paused, string.Empty, static (a, _) => $"Meeting people waits while you're {a}"), false)
            : (string.Empty, false);
        EveryoneSeen.Line = trouble.Item1;
        return trouble;
    }

    private const string MetSees = "They see your companions, your dances and solos, and what your hands do", MetTouch = ", can hug you, and can touch your head, shoulders, arms and back.", MetNoTouch = ". No hugs and no touch, as you picked Hands off for ";

    /// <summary> What somebody just met gets, as it is with what the user picked for them, or else for everyone. </summary>
    private string MetGets(PairService pairing, string identity, bool grown)
    {
        const string sees = $"Paired until you part, without a question. {MetSees}", touch = $"{sees}{MetTouch} No kisses";
        if (grown)
            return "Paired until you part. 18+ is on for you both, so they get what your pairs get: kisses, and every place you have open. They can't start animations with you.";
        if (pairing.CloseOf(identity) > PairClose.HandsOff)
            return Config.AdultContent ? $"{touch}, nothing 18+." : $"{touch}.";

        // Their own choice counts in full while a pair of before is on the list still, and otherwise only where it is less than everyone's.
        var own = PairRules.IsOwn(Config, pairing.Identity, identity) && (PairRules.ForRest(Config).Close > PairClose.HandsOff || EndedPair(pairing, identity) != null);
        return own ? $"{sees}{MetNoTouch}them." : $"{sees}{MetNoTouch}everyone else.";
    }

    /// <summary> The pair they were until they ended it: it is still on the user's list, and goes with them. </summary>
    private PairLink? EndedPair(PairService pairing, string identity)
    {
        foreach (var link in Config.Links ?? [])
        {
            if (link.Identity == identity && link.IsFor(pairing.Identity))
                return link;
        }

        return null;
    }

    /// <summary> Somebody just met, or who only lets others find them: what they get, the way to pair, and the way to be rid of them. </summary>
    private void DrawMet(PairService pairing, PairsName row, bool narrow)
    {
        var light = row.Kind == NameKind.Met;
        CardPicture(row.Here ? PairScene.Of(PairStand.Met, lit: row.Grown) : PairScene.Of(PairStand.Apart), row.Identity, FirstOf(pairsSays, row.Name), OtherHigh(narrow), who: row.Name);
        CardTitle(row.Name, row.World, grown: row.Grown && row.Here);
        var silent = light && row.Here && pairing.IsSilent(row.Identity);
        CardWords(!row.Here ? "Not near you any more." : silent ? "They share nothing with you now. You can ask them to pair."
            : light ? MetGets(pairing, row.Identity, row.Grown) : "Has Entwine too. Not paired with you.");

        var seen = light ? pairing.SeenHere(row.Identity) : pairing.NearbyOf(row.Identity);
        var why = string.Empty;
        if (seen is not { } near || !row.Here)
            why = "They are not near you now.";
        else if (!row.Takes)
            why = pairsSays.Get(25, row.Name, string.Empty, static (a, _) => $"{ToolsView.FirstName(a)} lets nobody ask them.");
        else
            pairing.CanAsk(near, out why);
        if (CardButton(AskLabel, FontAwesomeIcon.Link, primary: true, tip: "Then you stay paired, and each of you picks what the other may do.", why: why) && seen is { } them)
            AskThem(them);
        if (light && row.Here)
        {
            ImGui.SameLine(0f, 8f * S);
            if (CardButton(KeepAwayLabel, FontAwesomeIcon.Times, tip: "Not paired with them by itself again. You can let them back."))
                SendOff(row.Identity, row.Name, EndedPair(pairing, row.Identity));
        }

        if (why.Length > 0 && row.Here)
            CardWords(why, Theme.Faint, 0f);
        EveryoneSeen.Rows.Add((row.Name, row.Grown ? "18+" : silent ? "Silent" : row.Here ? "Here" : "Gone"));
    }
}
