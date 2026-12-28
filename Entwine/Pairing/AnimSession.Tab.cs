using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> What the Animations tab asks and says. </summary>
internal sealed partial class AnimSession
{
    /// <summary> Why somebody cannot be asked, as far as pairing knows. </summary>
    public const string Older = "They need a newer Entwine.", NotHeard = "Nothing heard from their Entwine yet.", NoLive = "The mailbox does not carry this.";
    private const string NotInSight = "They are not in sight.", DidNotAnswer = "They did not answer. Try again in a moment.";

    public IReadOnlyList<AnimPal> Pals { get; private set; } = [];

    public string WhyNot(in AnimPal pal)
    {
        if (!peers.TryGetValue(pal.Identity, out var peer) || !peer.InSight)
            return NotInSight;
        if (whyNot.TryGetValue(pal.Identity, out var why) && why.Length > 0)
            return why;

        // While something is on with them the next one may be covered by their yes, which only they can tell.
        var now = ticks();
        return Duet != null && with == peer ? string.Empty : peer.There.Holds(now) switch { AnimReply.No => SaidNo(peer, peer.There.NoFor(now)), AnimReply.RanOut => DidNotAnswer, _ => string.Empty };
    }

    /// <summary> They said no, and when the user may ask again: in minutes, and at the end in tens of seconds. </summary>
    private static string SaidNo(Peer peer, long left)
    {
        var (minutes, tens) = ((int)((left + 59_999) / 60_000), (int)((left + 9_999) / 10_000));
        var many = left > 60_000 ? minutes : -tens;
        if (peer.Not.For != many)
            peer.Not = (many, $"They said no. You can ask again in {(many > 0 ? $"{minutes} minutes" : $"{tens * 10} seconds")}.");
        return peer.Not.Words;
    }

    public bool Ask(in AnimPal pal, AnimParcel parcel, in LineUpOffset apart = default)
    {
        if (WhyNot(pal).Length > 0 || LinkWith(pal.Identity) == null)
            return false;

        var now = ticks();
        var peer = peers[pal.Identity];
        if (with != peer)
        {
            // The user turns to somebody else: with the one before it is over.
            Stop();
        }
        else if (theirs is { } question)
        {
            // Both ask, and the later number counts: they hear of it as soon as this one lies in the boxes, and wait until then.
            Forget(peer, now, answered: true);
            Reply(peer, question.Number, AnimReply.Heard);
        }

        before = asks is { SaidAt: null } ? before : asks;
        if (asks is { } last)
            lately.Add((last, now, false));

        // One past the latest of either side, so that whoever hears two knows which one is meant. 0 is none.
        peer.Latest = peer.Latest == 0 ? Math.Max(first(), (ushort)1) : peer.Latest == ushort.MaxValue ? (ushort)1 : (ushort)(peer.Latest + 1);
        peer.There.Asked(now);
        (with, asks, lies) = (peer, new Mine(peer.Latest, parcel, now, apart), parcel);
        return true;
    }

    public bool Asking => asks != null;

    public void TakeBack()
    {
        if (asks is not { } mine)
            return;

        lately.Add((mine, ticks(), true));
        (asks, lies) = (null, null);
        Settle();
    }

    public AnimQuestion? Question { get; private set; }

    /// <summary> The question this is about, if it is still open: by its number, as the object is another one once it is shown. </summary>
    private Theirs? Open(AnimQuestion question)
        => theirs is { Parcel: not null } open && open.Number == question.Number && with!.Pal.Identity == question.Pal.Identity ? open : null;

    public void Judge(AnimQuestion question, bool may, bool adult, bool each = false)
    {
        if (Open(question) is not { } open)
            return;

        // For adults when either side says so.
        (open.Judged, open.May, open.Adult) = (true, may, open.Adult || adult || open.Parcel!.Adult);
        if (open.ShownAt != null)
        {
            if (!may)
                Refuse(with!, open, AnimReply.Cannot, ticks());
            return;
        }

        // One that the yes does not cover is shown when that may be, and one that is not played here is refused no sooner.
        if (may && !each && covers >= (open.Adult ? Adults : Everyday))
            SayYes(with!, open, ticks());
    }

    public void Answer(AnimQuestion question, bool? yes)
    {
        if (Open(question) is not { ShownAt: not null } open)
            return;

        var now = ticks();
        var peer = with!;
        if (yes == true)
        {
            SayYes(peer, open, now);
            return;
        }

        if (yes == false)
            peer.Here.No(now);
        else
            peer.Here.RanOut(now);
        Refuse(peer, open, yes == false ? AnimReply.No : AnimReply.RanOut, now, answered: true);
    }

    /// <summary> The user plays it with them: this screen is the last one to be ready, so it says when both begin. </summary>
    private void SayYes(Peer peer, Theirs question, long now)
    {
        Forget(peer, now, answered: true);
        Reply(peer, question.Number, AnimReply.None);

        // A question of the user's own that is still open goes on: it is the next one.
        Begin(peer, question.Number, question.Parcel!, false, Duet is { AtMine: true }, question.Adult, new AnimBeat(now, -Lead.TotalSeconds - question.Parcel!.LeadSeconds, question.Speed), 1, true, false, question.Apart);
    }

    public AnimDuet? Duet { get; private set; }

    public AnimBeat Beat { get; private set; }

    public void Goes(double clock, float wished)
    {
        var now = ticks();
        var (speed, last) = (PaceModel.Clamp(wished), wish);
        if (Duet == null)
        {
            wish = speed;
            return;
        }

        var where = Beat.Where(now);
        begun |= where >= 0.0 && Math.Abs(clock - where) < Begun;
        var here = begun && double.IsFinite(clock) ? Math.Max(clock, 0.0) : where;

        // Whoever asked did not say how fast they would let it run before, so theirs counts from the first moment on; the other one's only once they change it.
        var changed = fresh ? Duet.AtMine : !float.IsNaN(last) && MathF.Abs(speed - last) >= PaceStep;
        if (fresh || float.IsNaN(last) || changed)
            wish = speed;
        fresh = false;
        if (!changed || MathF.Abs(speed - Beat.Speed) < PaceStep)
            return;

        Take();
        (Beat, pacedAt) = (new AnimBeat(now, here, speed), now);
    }

    public void GoesFrom(double clock)
    {
        if (Duet == null || !double.IsFinite(clock))
            return;

        // Another turn also where this screen led already: so it is news, and theirs follows it whatever it had.
        var now = ticks();
        (turn, leads, begun) = ((byte)(turn + 1), true, true);
        (Beat, pacedAt) = (new AnimBeat(now, Math.Max(clock, 0.0), Beat.Speed), now);
    }

    public void Swap()
    {
        if (Duet is not { } on)
            return;

        // From here on this screen's clock counts, which is a little off from theirs at the most.
        Take();
        (swapped, Duet) = (!swapped, on with { Mine = 1 - on.Mine });
    }

    public LineUpOffset Apart { get; private set; }

    public LineUpOffset Host { get; private set; }

    public bool ApartShared => with is { KnowsApart: true };

    public void SetApart(in LineUpOffset apart, in LineUpOffset host = default)
    {
        if (Duet == null || apart == Apart && host == Host)
            return;

        Take();
        (Apart, Host) = (apart, host);
    }

    /// <summary> The user changed something, so the other screen goes by this one from now on. </summary>
    private void Take()
    {
        if (leads)
            return;
        (turn, leads) = ((byte)(turn + 1), true);
    }

    public void Stop() => End(null);

    public bool TakeEnding(out AnimPal pal, out AnimEnding why)
    {
        var any = endings.TryDequeue(out var ending);
        (pal, why) = any ? ending : default;
        return any;
    }
}
