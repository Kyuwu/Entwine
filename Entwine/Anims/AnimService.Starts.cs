using System;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Anims;

/// <summary> A pair's animation that begins without a question, by the yes the user gave them for good: seen for three seconds first, with a way to stop it.
/// And what may not be played with a pair by what the user picked for them. </summary>
internal sealed partial class AnimService
{
    /// <summary> The toast of what a pair asks or starts, while it is up; and the tick on it that says yes to the next ones as well, null where there is none. </summary>
    private Toast? asksToast;
    private ToastTick? always;

    /// <summary> The user is at something else, so nothing begins by itself on them: a round that is not with this one, group pose, one alone, with a companion or with somebody else.
    /// Nor does it while Entwine's windows are hidden, as they would not see it come. </summary>
    private bool AtSomethingElse(in AnimPal pal) => AtWhat(pal).Length > 0;

    /// <summary> What the user is at, in a few words for the log; empty for nothing that is in the way. </summary>
    private string AtWhat(in AnimPal pal)
        => !Config.AdultContent ? "adult content is off" : Plugin.ClientState.IsGPosing ? "you are in group pose" : Plugin.GameGui.GameUiHidden ? "the windows are hidden"
            : plugin.Intimate?.State.Active == true && !RoundWith(pal) ? "you are in a round that is not with them"
            : round is { } own && own.Pair != pal.Identity || (coming ?? duo) is { } both && both.With.Pair != pal.Identity ? "you play something else" : string.Empty;

    /// <summary> The round that goes on is with this very pair: no reason to ask for the next one, whether an animation plays in it, has just ended or never was. </summary>
    private bool RoundWith(in AnimPal pal)
    {
        lock (deformer.Gate)
            return plugin.Intimate?.State.Partner is { } partner && ReferenceEquals(MemberOf(pal)?.Runtime, partner);
    }

    /// <summary> Every frame while one is about to begin by itself: how long that still takes. With anything in the way by now the user is asked instead. </summary>
    private void TickStarts(IAnimPairs pairs, AnimQuestion question)
    {
        if (question.Starts && (asksToast is not { Leaving: false } || AtSomethingElse(question.Pal) || WhyNotYet(question.Pal, waits: true).Length > 0))
        {
            pairs.AskFirst(question);
            question = pairs.Question ?? question;
        }

        if (question.Starts)
        {
            if (asksToast != null)
                asksToast.Left = pairs.StartsIn / (float)AnimSession.StartsAfter.TotalSeconds;
            return;
        }

        // Asked anew, with all the time there is to answer.
        FileLog.Write($"animations: {question.Pal.Name} asks first");
        shown = null;
        ShowToast(question);
    }

    /// <summary> The tick on a question goes once it would change nothing, as with adult content off by now. </summary>
    private void KeepTick(IAnimPairs pairs, AnimQuestion question)
    {
        if (always != null && (!Config.AdultContent || !pairs.MayAlways(question)))
            always = null;
        if (asksToast is { } toast)
            toast.Tick = always;
    }

    /// <summary> "Ask me again" on one that is about to begin: the yes for good is taken back, and this one is asked like any other. </summary>
    private void AskFromNow(AnimQuestion question)
    {
        if (Pairs is not { } pairs)
            return;

        FileLog.Write($"animations: from now on {question.Pal.Name} asks for each one again");
        pairs.AskFirst(question, fromNow: true);
        if (shown is { Starts: true } && pairs.Question is { Starts: false, Show: true } asks && Same(asks, shown))
        {
            shown = null;
            ShowToast(asks);
        }
    }

    private (string Who, string Words) notGrown = (string.Empty, string.Empty);

    /// <summary> Why one for adults cannot be played with this pair: the user picked so. Empty when it can; makes no new text each time. </summary>
    private string WhyNotGrown(AnimPerson person)
    {
        if (person.Joins != AnimJoins.SaysYes || Pairs is not { } pairs || pairs.GrownWith(person.Pair))
            return string.Empty;
        if (notGrown.Who != person.Name)
            notGrown = (person.Name, $"Nothing 18+ with {person.First}.");
        return notGrown.Words;
    }
}
