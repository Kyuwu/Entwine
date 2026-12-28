using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> A pair of the user's who is in sight, as the Animations tab offers them: <paramref name="Name"/> is that of their character, and the place and id say which body in the game's table it is,
/// as two can have one name. </summary>
internal readonly record struct AnimPal(string Identity, string Name, int ObjectIndex, ulong GameObjectId);

/// <summary> An animation a pair would like to play with the user: all of it is here and was read. A new object for each question. </summary>
/// <param name="Show"> The user is to be asked now. Before that it only waits for <see cref="IAnimPairs.Judge"/>. </param>
/// <param name="Apart"> How the two would be set apart in it as it begins (<see cref="IAnimPairs.Apart"/>). </param>
internal sealed record AnimQuestion(AnimPal Pal, ushort Number, AnimParcel Parcel, bool Show, LineUpOffset Apart = default);

/// <summary> What the user and a pair play. A new object whenever that changes: another <paramref name="Number"/> is another animation, begun as <see cref="IAnimPairs.Beat"/> says; the same one with
/// another <paramref name="Mine"/> has the parts swapped and goes on where it is. </summary>
/// <param name="Mine"> Which of the two movements the user has, 0 or 1. </param>
/// <param name="AtMine"> It is played where the user stands and faces; false: where the pair does. The same for as long as a yes lasts. </param>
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

    /// <summary> What is added to the speed this frame on a screen that has it at <paramref name="clock"/>, so that the two come together: never a jump. </summary>
    /// <param name="round"> After how many seconds everybody in it begins again together: so many of those the two are apart are nothing to take up. 0 when they never do. </param>
    /// <param name="most"> How much at the most: more than usual for a screen that left the clock of the two for a while, as for a last thrust, and is to be back soon. </param>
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

/// <summary>
/// Playing an animation together with a pair, as the Animations tab needs it: the seam between what goes over the mailbox (Pairing) and what is laid on the bodies (Anims).
/// On the game's main thread. Nothing here is about the bodies, and nothing is believed of a pair beyond what <see cref="AnimParcel.Read"/> lets through.
/// </summary>
internal interface IAnimPairs
{
    /// <summary> Every pair in sight, also those who cannot. The same list object until it changes. </summary>
    IReadOnlyList<AnimPal> Pals { get; }

    /// <summary> Why this one cannot be asked now, in a few words for a tooltip; empty when they can. Only what pairing knows: an older Entwine, a no, and how long that counts. Cheap, and makes no new
    /// text each time. </summary>
    string WhyNot(in AnimPal pal);

    /// <summary> The user would like to play this with them. In place of a question of the user's that is still open. Where the two play together already and their yes covers it, nobody is asked.
    /// False, and nothing is sent, when there is a <see cref="WhyNot"/>. </summary>
    /// <param name="apart"> How the two are set apart in it as it begins, on both screens (<see cref="Apart"/>). </param>
    bool Ask(in AnimPal pal, AnimParcel parcel, in LineUpOffset apart = default);

    /// <summary> A question of the user's is out and not answered yet. </summary>
    bool Asking { get; }

    /// <summary> Takes that question back; what plays goes on. </summary>
    void TakeBack();

    /// <summary> What a pair asks; null for nothing. One at a time. </summary>
    AnimQuestion? Question { get; }

    /// <summary> Says of a question that is not to be shown yet whether this Entwine would play it at all (the bodies, adult content, what the user does), and whether it is for adults by its own rules.
    /// Without a yes that covers it the user is asked then (<see cref="AnimQuestion.Show"/>). Said again of one that is shown, a no takes it away: something is another way now, and nobody answered. </summary>
    /// <param name="each"> No yes from before covers it, so the user is asked for every single one: with adult content off, for what moves as little as a cuddle cannot be told from one. </param>
    void Judge(AnimQuestion question, bool may, bool adult, bool each = false);

    /// <summary> The user's own answer; null when the question ran out. For one that is no longer asked it does nothing. </summary>
    void Answer(AnimQuestion question, bool? yes);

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

    /// <summary> The user's side is over, whatever the reason: the question, what plays, and the yes with it. </summary>
    void Stop();

    /// <summary> What ended since the last call without the user having ended it, once. </summary>
    bool TakeEnding(out AnimPal pal, out AnimEnding why);
}
