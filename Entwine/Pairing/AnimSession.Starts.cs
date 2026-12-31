using System;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> What the user picked for a pair (<see cref="PairRules"/>): one who may never start an animation, one whose animations begin without a question, and what takes that yes back. </summary>
internal sealed partial class AnimSession
{
    /// <summary> How long the user sees that one begins by itself, and can stop it: only then the pair hears of the yes. </summary>
    public static readonly TimeSpan StartsAfter = TimeSpan.FromSeconds(3);

    /// <summary> From one that begins by itself to the next, at the least, whoever's they are. </summary>
    public static readonly TimeSpan BetweenStarts = TimeSpan.FromSeconds(5);

    /// <summary> So soon after one of theirs began Stop is a no to it, and they ask again. Later the user only had enough of that one: the yes stays, and the next may begin at once. </summary>
    public static readonly TimeSpan NoWithin = TimeSpan.FromSeconds(30);

    /// <summary> A frame counts for no more of that time than this, in milliseconds: while the game hangs nobody sees what is about to begin. </summary>
    private const long MostOfAFrame = 250;

    /// <summary> Which of a pair's animations play, if the user had said this yes to them. Without it every one is asked. </summary>
    internal Func<PairLink, PairPlays, PairPlays> Plays { private get; init; } = static (_, _) => PairPlays.Ask;

    /// <summary> What is for adults may be played with this pair, as far as the user picked. </summary>
    internal Func<PairLink, bool> Grown { private get; init; } = static _ => true;

    /// <summary> Keeps the user's yes to a pair for good, or takes it back. </summary>
    internal Action<PairLink, PairPlays>? Picks { private get; init; }

    /// <summary> Keeps that a pair asks again, though the user said yes for good; or that they need not any more. </summary>
    internal Action<PairLink, bool>? AsksAgain { private get; init; }

    /// <summary> The user paused this pair: what ends by that is no Stop. </summary>
    internal Func<PairLink, bool> Paused { private get; init; } = static _ => false;

    /// <summary> What plays began by the user's yes for good: not by a question they answered, nor by a click of theirs. </summary>
    private bool unasked;

    /// <summary> What plays is one the pair chose, whoever said yes to it and how. </summary>
    private bool byThem;

    /// <summary> What the user's picks allowed this pair a frame ago, now and with every yes there is. </summary>
    private (PairPlays Now, PairPlays Most, bool Grown) allowed;

    /// <summary> When one that begins by itself last came up before the user. </summary>
    private long startedAt = LongAgo;

    /// <summary> What this pair's animations may do now: no more than ask once the user stopped one, until their next yes. </summary>
    private PairPlays Allowed(Peer peer)
        => LinkWith(peer.Pal.Identity) is not { } link ? PairPlays.Ask : Plays(link, link.Yes) is var plays && plays > PairPlays.Ask && link.AsksAgain ? PairPlays.Ask : plays;

    /// <summary> Every frame, and before a question is judged: with less picked than before, what the user said yes to covers no other one any more. </summary>
    private void SeePicks(Peer peer)
    {
        var was = allowed;
        allowed = LinkWith(peer.Pal.Identity) is { } link ? (Allowed(peer), Plays(link, PairPlays.Always), Grown(link)) : default;
        if (allowed.Now < was.Now || allowed.Most < was.Most || was.Grown && !allowed.Grown)
            covers = 0;
    }

    /// <summary> What the user picked for this pair lets one of this kind be played, asked or not. </summary>
    private bool Lets(Peer peer, bool adult) => Allowed(peer) != PairPlays.Never && (!adult || GrownWith(peer.Pal.Identity));

    /// <summary> This question of theirs is not asked: the user's yes for good covers it, and nothing is in the way of that. </summary>
    private bool ByItself(Peer peer, Theirs question)
        => question is { Judged: true, May: true, AsksFirst: false } && Allowed(peer) >= Wanted(question);

    /// <summary> The yes for good that one like this takes. </summary>
    private static PairPlays Wanted(Theirs question) => question.Adult ? PairPlays.Always : PairPlays.Everyday;

    /// <summary> Every frame while the user sees that one is about to begin. </summary>
    private void StepStarts(Peer peer, Theirs question, long now)
    {
        if (!ByItself(peer, question))
        {
            TurnToQuestion(peer, question, now);
            return;
        }

        (question.Left, question.CountedAt) = (question.Left - Math.Clamp(now - question.CountedAt, 0, MostOfAFrame), now);
        if (question.Left <= 0)
            SayYes(peer, question, now, byItself: true);
    }

    /// <summary> It does not begin by itself after all: the user is asked like for any other, with all the time there is for that. </summary>
    private void TurnToQuestion(Peer peer, Theirs question, long now)
    {
        (question.AsksFirst, question.Starts, question.ShownAt) = (true, false, now);
        Question = new AnimQuestion(peer.Pal, question.Number, question.Parcel!, true, question.Apart);
    }

    /// <summary> The user pressed Stop while something was on with them. Soon after one of theirs began that is a no; one the user clicked themself says nothing about the yes. </summary>
    private void Stopped(Peer peer)
    {
        var now = ticks();
        if (LinkWith(peer.Pal.Identity) is not { } link || Paused(link))
            return;
        if (byThem && now - beganAt <= Milliseconds(Lead + NoWithin))
            AskAgain(peer.Pal.Identity);
    }

    /// <summary> The user does not want one of theirs: this pair asks again until their next yes, also for what an earlier yes covers. </summary>
    private void AskAgain(string identity)
    {
        covers = 0;
        if (LinkWith(identity) is { Light: false, AsksAgain: false, Yes: > PairPlays.Ask } link)
            AsksAgain?.Invoke(link, true);
    }

    /// <summary> This one is on already, begun by itself: the press came in the very moment it did. </summary>
    private bool JustBegan(AnimQuestion question) => unasked && Duet is { } on && on.Number == question.Number && on.Pal.Identity == question.Pal.Identity;

    // ---- for the tab ----

    public bool GrownWith(string identity) => LinkWith(identity) is not { } link || Grown(link);

    public bool EverydayOnly => unasked && with is { } peer && Allowed(peer) < PairPlays.Always;

    public float StartsIn => theirs is { Starts: true } question ? Math.Max(question.Left, 0) / 1000f : 0f;

    public void AskFirst(AnimQuestion question, bool fromNow = false)
    {
        if (fromNow && LinkWith(question.Pal.Identity) is { Light: false } link)
            Picks?.Invoke(link, PairPlays.Ask);
        if (fromNow)
            covers = 0;
        if (Open(question) is { Starts: true } open)
            TurnToQuestion(with!, open, ticks());
        else if (fromNow && JustBegan(question))
            Stop();
    }

    public bool MayAlways(AnimQuestion question)
        => Open(question) is { Judged: true, Each: false } open && LinkWith(question.Pal.Identity) is { Light: false } link && link.Yes < Wanted(open) && Plays(link, Wanted(open)) >= Wanted(open);
}
