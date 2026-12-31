using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Preview;

/// <summary> The seam between pairing and the Animations tab (<see cref="IAnimPairs"/>) without a mailbox: a check says what the pair does, or two of these are one computer's end each
/// (<see cref="Join"/>), and then what one says comes to the other a while later. Keeps to what the seam promises; the rules of the real one have their own checks. </summary>
internal sealed class MadeUpPairs(Func<long> now) : IAnimPairs
{
    /// <summary> From a yes to the beginning, in seconds. </summary>
    public const double Lead = 1.0;

    public readonly List<AnimPal> Seen = new();
    public readonly Dictionary<string, string> Not = new(StringComparer.Ordinal);

    /// <summary> What the tab did with it, in order: "ask", "take back", "judge yes adult", "answer yes", "swap", "stop". </summary>
    public readonly List<string> Did = new();

    /// <summary> What was sent, the last one last; how often it was said how far it is, and what was said then. </summary>
    public readonly List<AnimParcel> Sent = new();
    public int Said;
    public double Clock;
    public float Wish = float.NaN;

    /// <summary> How the two are set apart in what the user asked for last; and what the pair's screen says of it: false for one from before. </summary>
    public LineUpOffset AskedApart;
    public bool ApartShared { get; set; } = true;

    private readonly List<(long At, Action Does)> post = new();
    private readonly Queue<(AnimPal, AnimEnding)> endings = new();
    private MadeUpPairs? other;
    private string mine = string.Empty;
    private long trip;
    private ushort number;
    private bool yes, adultYes, atMine, leads;
    private AnimBeat beat;

    /// <summary> Two ends that hear each other, each by the name the other one knows it by. </summary>
    public static void Join(MadeUpPairs one, string oneIs, MadeUpPairs two, string twoIs, long trip)
        => (one.other, one.mine, one.trip, two.other, two.mine, two.trip) = (two, oneIs, trip, one, twoIs, trip);

    private AnimPal Pal(string identity) => Seen.First(pal => pal.Identity == identity);

    private void Post(Action<MadeUpPairs> does)
    {
        if (other is { } there)
            there.post.Add((now() + trip, () => does(there)));
    }

    /// <summary> Once a frame: what came meanwhile. </summary>
    public void Step()
    {
        for (var i = 0; i < post.Count; i++)
        {
            if (post[i].At > now())
                continue;
            var does = post[i].Does;
            post.RemoveAt(i--);
            does();
        }
    }

    // ---- what a check has the pair do ----

    /// <summary> Their yes to what the user asked: it began, or does in a moment, by their clock. </summary>
    public void SaysYes(double where = -0.5, float speed = 1f)
    {
        var parcel = Sent[^1];
        (Asking, yes, leads) = (false, true, false);
        adultYes |= parcel.Adult;
        if (Duet == null)
            atMine = true;
        (Apart, Host) = (AskedApart, default);
        beat = new AnimBeat(now(), where, speed);
        Duet = new AnimDuet(Pal(asked), ++number, parcel, parcel.AskerPlays, atMine);
    }

    private string asked = string.Empty;

    /// <summary> Pairing gone wrong: the two are said to play something nobody here was asked for. </summary>
    public void Forces(string identity, AnimParcel parcel)
    {
        beat = new AnimBeat(now(), 0.0, 1f);
        Duet = new AnimDuet(Pal(identity), ++number, parcel, 1, false);
    }

    public void Ends(AnimEnding why, string identity)
    {
        if (why is AnimEnding.Over or AnimEnding.Gone || why is AnimEnding.Silent && !Asking)
            (Duet, yes, adultYes) = (null, false, false);
        Asking = false;
        endings.Enqueue((Pal(identity), why));
    }

    public void Asks(string identity, AnimParcel parcel) => Question = new AnimQuestion(Pal(identity), ++number, parcel, false);

    /// <summary> They changed the pace, the parts, or only say where it is on their screen. </summary>
    public void Leads(double clock, float speed) => (beat, leads) = (new AnimBeat(now(), clock, speed), false);
    public void Swaps() => Duet = Duet! with { Mine = 1 - Duet.Mine };

    /// <summary> They set the two apart another way. </summary>
    public void Moves(in LineUpOffset apart, in LineUpOffset host = default) => (Apart, Host) = (apart, host);

    /// <summary> Their question is gone. </summary>
    public void Forgets() => Question = null;

    // ---- the seam ----

    public IReadOnlyList<AnimPal> Pals => Seen;
    public string WhyNot(in AnimPal pal) => Not.GetValueOrDefault(pal.Identity, string.Empty);
    public bool Asking { get; private set; }
    public AnimWay Sending { get; set; }
    public AnimComes? Receiving { get; set; }
    public AnimQuestion? Question { get; private set; }
    public AnimDuet? Duet { get; private set; }
    public AnimBeat Beat => beat;

    public bool Ask(in AnimPal pal, AnimParcel parcel, in LineUpOffset apart = default)
    {
        if (WhyNot(pal).Length > 0)
            return false;

        Did.Add("ask");
        Sent.Add(parcel);
        (Asking, asked, AskedApart) = (true, pal.Identity, apart);
        var (from, so) = (mine, apart);
        Post(there =>
        {
            there.theirsApart = so;
            there.number = Math.Max(there.number, number);
            there.Question = new AnimQuestion(there.Pal(from), ++there.number, parcel, false, so);
        });
        return true;
    }

    public void TakeBack()
    {
        Did.Add("take back");
        Asking = false;
        Post(there => there.Question = null);
    }

    /// <summary> The last one judged is asked for whatever yes there was before; and whatever yes for good, as the user is at something else. </summary>
    public bool Each { get; private set; }
    public bool Busy { get; private set; }

    /// <summary> What the user picked for the pair: a yes for good to theirs, what is for adults left out, and that a question may have the tick. </summary>
    public bool ForGood, NotGrown, Tick;
    public bool EverydayOnly { get; set; }
    public float StartsIn { get; set; }
    public bool GrownWith(string identity) => !NotGrown;
    public bool MayAlways(AnimQuestion question) => Tick;

    public void AskFirst(AnimQuestion question, bool fromNow = false)
    {
        Did.Add(fromNow ? "ask first, always" : "ask first");
        ForGood &= !fromNow;
        if (Question?.Number == question.Number)
            Question = Question with { Starts = false };
    }

    /// <summary> The three seconds are over: it begins. That covers no other one. </summary>
    public void Starts()
    {
        var question = Question!;
        var had = (yes, adultYes);
        Question = null;
        Plays(question);
        (yes, adultYes) = had;
    }

    public void Judge(AnimQuestion question, bool may, bool adult, bool each = false, bool busy = false)
    {
        Busy = busy;
        Did.Add($"judge {(may ? "yes" : "no")}{(adult ? " adult" : string.Empty)}");
        Each = each;
        if (!ReferenceEquals(question, Question))
            return;
        // The user's yes from before covers it: then nobody is asked again.
        var covered = may && yes && !each && (!adult || adultYes);
        var starts = ForGood && !each && !busy;
        StartsIn = 3f;
        Question = may && !covered ? question with { Show = true, Starts = starts } : null;
        if (covered)
            Plays(question);
        else if (!may)
            Post(there => there.Ends(AnimEnding.Cannot, mine));
    }

    public void Answer(AnimQuestion question, bool? answer, bool always = false)
    {
        Did.Add($"answer {(answer switch { true => "yes", false => "no", _ => "none" })}{(always ? ", always" : string.Empty)}");
        if (Question?.Number != question.Number)
            return;
        if (answer == true)
            Plays(question);
        else
            Post(there => there.Ends(answer == false ? AnimEnding.SaidNo : AnimEnding.RanOut, mine));
        Question = null;
    }

    /// <summary> The user's own yes: it begins in a moment, and the other one hears when. </summary>
    private void Plays(AnimQuestion question)
    {
        yes = true;
        adultYes |= question.Parcel.Adult;
        if (Duet == null)
            atMine = false;
        (number, leads, Apart, Host) = (question.Number, true, theirsApart, default);
        beat = new AnimBeat(now(), -Lead - question.Parcel.LeadSeconds, 1f);
        Duet = new AnimDuet(question.Pal, number, question.Parcel, 1 - question.Parcel.AskerPlays, atMine);
        var (begins, which) = (beat, number);
        Post(there =>
        {
            there.Asking = false;
            (there.Apart, there.Host) = (there.AskedApart, default);
            (there.yes, there.adultYes, there.leads, there.number, there.beat) = (true, there.adultYes || question.Parcel.Adult, false, which, begins);
            if (there.Duet == null)
                there.atMine = true;
            there.Duet = new AnimDuet(there.Pal(mine), which, question.Parcel, question.Parcel.AskerPlays, there.atMine);
        });
    }

    public void Goes(double clock, float wish)
    {
        if (Duet == null)
        {
            Wish = wish;
            return;
        }

        (Said, Clock) = (Said + 1, clock);
        var changed = MathF.Abs(wish - Wish) > 0.001f && !float.IsNaN(Wish);
        Wish = wish;
        if (changed)
            leads = true;
        if (!leads)
            return;
        beat = new AnimBeat(now(), clock, changed ? wish : beat.Speed);
        var (said, which) = (beat, number);

        // A word about the one before that is still on its way says nothing of the next one, as in the real one (AnimSession: only of the same number).
        if (changed || Said % 60 == 0)
        {
            Post(there =>
            {
                if (there.number == which)
                    (there.beat, there.leads) = (said, false);
            });
        }
    }

    public void GoesFrom(double clock)
    {
        if (Duet == null)
            return;

        Did.Add("goes from");
        (beat, leads) = (new AnimBeat(now(), Math.Max(clock, 0.0), beat.Speed), true);
        var (said, which) = (beat, number);
        Post(there =>
        {
            if (there.number == which)
                (there.beat, there.leads) = (said, false);
        });
    }

    private LineUpOffset theirsApart;
    public LineUpOffset Apart { get; private set; }
    public LineUpOffset Host { get; private set; }

    public void SetApart(in LineUpOffset apart, in LineUpOffset host = default)
    {
        Did.Add("apart");
        (Apart, Host) = (apart, host);
        var (so, put) = (AnimApart.Rounded(apart), AnimApart.Rounded(host));
        Post(there => (there.Apart, there.Host) = (so, put));
    }

    public void Swap()
    {
        Did.Add("swap");
        if (Duet == null)
            return;
        Swaps();
        Post(there => there.Swaps());
    }

    /// <summary> The last Stop was the user's own press. </summary>
    public bool ByHand { get; private set; }

    public void Stop(bool byHand = false)
    {
        ByHand = byHand;
        Did.Add("stop");
        var on = Duet != null;
        (Duet, Question, Asking, yes, adultYes) = (null, null, false, false, false);
        if (on)
            Post(there => there.Ends(AnimEnding.Over, mine));
    }

    public bool TakeEnding(out AnimPal pal, out AnimEnding why)
    {
        if (!endings.TryDequeue(out var ending))
        {
            (pal, why) = (default, default);
            return false;
        }

        (pal, why) = ending;
        return true;
    }
}
