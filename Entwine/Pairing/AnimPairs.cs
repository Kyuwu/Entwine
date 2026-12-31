using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> A pair of the user's who is in sight, as the Animations tab offers them: <paramref name="Name"/> is that of their character, and the place and id say which body in the game's table it is,
/// as two can have one name. </summary>
internal readonly record struct AnimPal(string Identity, string Name, int ObjectIndex, ulong GameObjectId);

/// <summary> An animation a pair would like to play with the user, fetched and read. A new object for each question.
/// "Show": ask the user now, or with "Starts" only say that it begins by itself; before that it waits for Judge. "Apart" is how the two would be set apart as it begins. </summary>
internal sealed record AnimQuestion(AnimPal Pal, ushort Number, AnimParcel Parcel, bool Show, LineUpOffset Apart = default, bool Starts = false);

/// <summary> What the user and a pair play. Another "Number" is another animation; the same one with another "Mine" has its parts swapped and goes on.
/// "Mine" is the user's movement, 0 or 1. "AtMine": it is played where the user stands, for as long as a yes lasts. </summary>
internal sealed record AnimDuet(AnimPal Pal, ushort Number, AnimParcel Parcel, int Mine, bool AtMine);

/// <summary> What became of a question of the user's, or of what the two played, when the user did not end it themself. </summary>
internal enum AnimEnding : byte
{
    /// <summary> They pressed Decline, or did so a short while ago. </summary>
    SaidNo,

    /// <summary> Their question ran out unanswered. </summary>
    RanOut,

    /// <summary> Their Entwine does not play this one, or nothing at all just now. It does not say why. </summary>
    Cannot,

    /// <summary> They were asked a few times in a row already, and the questions were gone again before they answered: for a while nobody is asked. </summary>
    Later,

    /// <summary> No word came of the user's question, or of whether they began. </summary>
    Silent,

    /// <summary> The question never got into the mailbox: they know nothing of it. </summary>
    NotSent,

    /// <summary> It was on, and nothing is heard of them any more. </summary>
    Gone,

    /// <summary> They stopped, moved, or play something else. </summary>
    Over,
}

/// <summary> Where an animation is that two screens play: at a moment of this computer's clock (<see cref="Environment.TickCount64"/>) it was so far, in its own seconds, and goes on this fast.
/// Below 0 it has not begun, and does in so many seconds of the world. </summary>
internal readonly record struct AnimBeat(long At, double Clock, float Speed)
{
    /// <summary> How much faster or slower a screen lets it run while it is off from the other one, at the most. </summary>
    public const float CatchUp = 0.25f;

    /// <summary> And so much of what the two are off by in a second, while that is less: a twentieth of a second is gone in three, and nobody sees it go. </summary>
    private const float PerSecond = 0.6f;

    /// <summary> So near is together, in seconds. </summary>
    private const double Near = 0.01;

    /// <summary> How far it is now. </summary>
    public double Where(long now)
    {
        var past = (now - At) / 1000.0;
        if (Clock >= 0)
            return Clock + past * Speed;
        return past < -Clock ? Clock + past : (past + Clock) * Speed;
    }

    /// <summary> What is added to the speed this frame so that the two screens come together without a jump.
    /// "round" is after how many seconds it repeats, so whole rounds apart do not count (0 for never). "most" is the limit. </summary>
    public float Catch(double clock, long now, double round = 0.0, float most = CatchUp)
    {
        var off = Where(now) - clock;
        if (round > 0.0)
            off = Math.IEEERemainder(off, round);
        return !double.IsFinite(off) || Math.Abs(off) < Near ? 0f : Math.Clamp((float)Math.Clamp(off, -1.0, 1.0) * (most > CatchUp ? 2f * PerSecond : PerSecond), -most, most);
    }

    /// <summary> How fast a screen lets it run this frame, on its way to the clock of the two: never under half the pace, so that nobody ever stands still for it. </summary>
    /// <param name="back"> It left that clock for a while, as for a last thrust, and comes back: as much as the pace itself faster, and never more than the game's own speed. </param>
    public float Toward(double clock, long now, double round = 0.0, bool back = false)
        => MathF.Max(0.5f * Speed, Speed + Catch(clock, now, round, back ? Math.Clamp(Speed, CatchUp, 1f) : CatchUp));
}

/// <summary> How far an animation is on its way to a pair or from one, in bytes: nothing of nothing when none is. </summary>
internal readonly record struct AnimWay(int Done, int All)
{
    public float Share => All > 0 ? Math.Clamp((float)Done / All, 0f, 1f) : 0f;

    /// <summary> The same in whole kilobytes, and in words. </summary>
    public (int Done, int All) Kilobytes => ((Done + 1023) / 1024, (All + 1023) / 1024);
    public string Words => $"{Kilobytes.Done} of {Kilobytes.All} KB";
}

/// <summary> One that comes from a pair: whose it is, its number, and how much of it is here. How large it is, is only known to a box. </summary>
internal readonly record struct AnimComes(AnimPal Pal, ushort Number, AnimWay Way);

/// <summary> Playing an animation with a pair, as the Animations tab needs it: the seam between the mailbox and what is laid on the bodies.
/// On the game's main thread. Of a pair only what AnimParcel.Read lets through is believed. </summary>
internal interface IAnimPairs
{
    /// <summary> Every pair in sight, also those who cannot. The same list object until it changes. </summary>
    IReadOnlyList<AnimPal> Pals { get; }

    /// <summary> Why this one cannot be asked now, in a few words for a tooltip; empty when they can. Only what pairing knows: an older Entwine, a no, and how long that counts. Cheap, and makes no new
    /// text each time. </summary>
    string WhyNot(in AnimPal pal);

    /// <summary> Asks a pair to play this; it replaces an open question. Nobody is asked when they play already and the yes covers it.
    /// False, with nothing sent, when there is a WhyNot. "apart" is how the two are set apart as it begins, on both screens. </summary>
    bool Ask(in AnimPal pal, AnimParcel parcel, in LineUpOffset apart = default);

    /// <summary> Their Entwine plays a long one too, which takes more boxes than the usual three (<see cref="AnimParcel.UsualBoxes"/>). </summary>
    bool TakesLong(string identity) => true;

    /// <summary> A question of the user's is out and not answered yet. </summary>
    bool Asking { get; }

    /// <summary> How much of the user's question is in the boxes, until all of it is; and of what a pair asks, until it is here. </summary>
    AnimWay Sending => default;
    AnimComes? Receiving => null;

    /// <summary> Takes that question back; what plays goes on. </summary>
    void TakeBack();

    /// <summary> What a pair asks; null for nothing. One at a time. </summary>
    AnimQuestion? Question { get; }

    /// <summary> Says whether this Entwine would play what a pair asks, and whether it is for adults by its own rules. Without a yes that covers it, the user is asked.
    /// A later no takes the question away. "each": ask for every single one, as with adult content off. "busy": the user is at something else, so it does not begin by itself. </summary>
    void Judge(AnimQuestion question, bool may, bool adult, bool each = false, bool busy = false);

    /// <summary> The user's own answer; null when the question ran out. For one that is no longer asked it does nothing. "always": with a yes, the next ones of its kind need not be asked. A no to one
    /// that begins by itself stops it, and has the pair ask again. </summary>
    void Answer(AnimQuestion question, bool? yes, bool always = false);

    /// <summary> How long until the one that begins by itself does, in seconds. </summary>
    float StartsIn => 0f;

    /// <summary> One that was to begin by itself is asked like any other. "fromNow": and so are the next ones, the user's yes for good is taken back. </summary>
    void AskFirst(AnimQuestion question, bool fromNow = false)
    {
    }

    /// <summary> With a yes to this one the user may say yes to the next ones of its kind as well. Not where they did already, nor where it would change nothing. </summary>
    bool MayAlways(AnimQuestion question) => false;

    /// <summary> What is for adults may be played with this pair, as far as the user picked (<see cref="PairClose"/>). </summary>
    bool GrownWith(string identity) => true;

    /// <summary> What plays began by the user's yes for good, and that yes is for everyday ones only: the pair may not make one for adults of it with Adjust. </summary>
    bool EverydayOnly => false;

    /// <summary> What the two play from now on; null for nothing, and then it is over: both go back. </summary>
    AnimDuet? Duet { get; }

    /// <summary> Where that is on both screens, and the pace of both. </summary>
    AnimBeat Beat { get; }

    /// <summary> Every frame while <see cref="Duet"/> plays here: how far it is on this screen, and how fast this screen alone would let it run (the user's own speed, or intimate mode's pace).
    /// When that changes the user changed it, and it is the pace of both from then on. </summary>
    void Goes(double clock, float wish);

    /// <summary> The user had the two go on from this moment of it, as with a place picked while it stood still outside (<see cref="Anims.OutHold"/>): it is where both screens are from now on, at the
    /// pace they had. Told at once. </summary>
    void GoesFrom(double clock);

    /// <summary> The two change parts, on both screens. </summary>
    void Swap();

    /// <summary> How the two are set apart by hand on both screens, the second movement against the first (<see cref="Anims.AnimApart.Kept"/>). </summary>
    LineUpOffset Apart { get; }

    /// <summary> And where the one whose spot it is was put, against where the animation has them (<see cref="Anims.AnimApart.Host"/>): nothing as each begins. An Entwine from before 1.10.0 shows the two just as they
    /// are to each other, but that one where they stand. </summary>
    LineUpOffset Host { get; }

    /// <summary> Their screen shows how the two are set apart. False for an Entwine from before: what the user sets is on this screen alone then. </summary>
    bool ApartShared { get; }

    /// <summary> The user set the two apart another way, and it is so on both screens from then on. </summary>
    void SetApart(in LineUpOffset apart, in LineUpOffset host = default);

    /// <summary> The user's side is over, whatever the reason: the question, what plays, and the yes with it.
    /// "byHand": they pressed Stop. Soon after one of the pair's began that has the pair ask again; at any other time nothing of theirs begins by itself for a while. </summary>
    void Stop(bool byHand = false);

    /// <summary> What ended since the last call without the user having ended it, once. </summary>
    bool TakeEnding(out AnimPal pal, out AnimEnding why);
}
