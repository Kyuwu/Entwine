using System;
using System.Linq;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> What the user picked for a pair's animations: none at all, or a yes for good, with three seconds to stop each, and everything that has them asked all the same. </summary>
internal static partial class AnimsPairTests
{
    internal static void RunByItself(T t) => ByItself(t);

    private static void ByItself(T t)
    {
        var asks = PairLive.AskEvery;
        PairLive.AskEvery = TimeSpan.FromMilliseconds(1);
        try
        {
            StartsByItself(t);
            StartsEachAnew(t);
            StartsStopped(t);
            StartsStoppedLater(t);
            StartsAskedFirst(t);
            StartsNever(t);
            StartsNotInARow(t);
            StartsTick(t);
        }
        finally
        {
            PairLive.AskEvery = asks;
        }
    }

    /// <summary> Mira said yes to Aria for good, this far. </summary>
    private static Stage Allows(PairPlays yes)
    {
        var stage = new Stage();
        stage.M.Link(Aria).Yes = yes;
        return stage;
    }

    /// <summary> Aria asks, and Mira's Entwine says that it begins by itself. </summary>
    private static bool Begins(Stage stage, AnimParcel parcel)
    {
        var had = stage.M.Starts.Count;
        return stage.A.Ask(Mira, parcel) && stage.Run(9000, () => stage.M.Starts.Count > had);
    }

    private static bool Plays(Stage stage, double within = 6000) => stage.Run(within, () => stage.A.Plays != 0 && stage.A.Plays == stage.M.Plays && stage.A.Both(stage.M));

    private static void StartsByItself(T t)
    {
        var stage = Allows(PairPlays.Everyday);
        var (a, m) = (stage.A, stage.M);
        var begins = Begins(stage, Dance("Hug"));
        var (from, left) = (stage.Now, m.Anims.StartsIn);
        var quiet = !stage.Run(2800, () => a.Anims.Duet != null || m.Anims.Duet != null || !a.Anims.Asking);
        var half = m.Anims.StartsIn;
        var yes = stage.Run(400, () => m.Anims.Duet != null);
        var took = stage.Now - from;
        t.Check($"by itself: with a yes for good to everyday ones nobody is asked, they only see it come ({string.Join(", ", m.Starts)}), and the other side hears of the yes after {took / 1000.0:F2} s and no sooner",
            begins && quiet && yes && took is >= 2900 and <= 3100 && left > 2.9f && half is > 0f and < 0.3f && m.Toasts == 0);
        t.Check("by itself: then it plays on both like any other, where whoever started it stands, and nothing is laid that nobody said yes to", Plays(stage) && a.Anims.Duet is { AtMine: true } && m.Uncalled.Count + a.Uncalled.Count == 0 && a.Endings.Count + m.Endings.Count == 0);
        var number = a.Plays;
        stage.Run(3000);
        var next = Begins(stage, Dance("Dance"));
        var before = !stage.Run(2800, () => a.Plays != number || m.Plays != number);
        stage.Run(3000, () => a.Plays != number && a.Plays == m.Plays);
        t.Check($"by itself: the next one while it plays has its three seconds too, and the one before goes on until then ({string.Join(", ", m.Starts)})", next && before && a.Both(m) && a.Anims.Duet is { Parcel.Title: "Dance" } && m is { Starts.Count: 2, Toasts: 0 });
        a.Ask(Mira, Dance("Bed", adult: true));
        stage.Run(9000, () => m.Toasts == 1);
        t.Check("by itself: one for adults is asked, as the yes is for everyday ones", m is { Starts.Count: 2, Titles: ["Bed"] } && a.Both(m) && a.Anims.Duet is { Parcel.Title: "Dance" });

        stage = Allows(PairPlays.Everyday);
        stage.M.CallsAdult = true;
        stage.A.Ask(Mira, Dance("Nothing Special"));
        stage.Run(3000, () => stage.M.Toasts == 1);
        t.Check("by itself: so is one that only the user's own Entwine calls one for adults", stage.M is { Starts.Count: 0, Titles: ["Nothing Special"] });

        stage = Allows(PairPlays.Always);
        var bed = Begins(stage, Dance("Bed", adult: true));
        t.Check("by itself: with a yes to all of them one for adults begins too", bed && Plays(stage) && stage.M is { Toasts: 0, Uncalled.Count: 0 });

        // One the user asked for plays, everyday; the pair's own for adults takes its place, after its three seconds.
        stage = Allows(PairPlays.Always);
        stage.A.Says = true;
        stage.M.Ask(Aria, Dance("Hug"));
        var on = Plays(stage);
        stage.Run(1000);
        (from, number) = (stage.Now, stage.A.Plays);
        begins = Begins(stage, Dance("Bed", adult: true));
        var goesOn = !stage.Run(2500, () => stage.A.Plays != number || stage.M.Plays != number);
        stage.Run(3000, () => stage.A.Plays != number && stage.A.Plays == stage.M.Plays);
        t.Check("by itself: over one that plays it is said as well when the yes to that one does not cover it, and that one goes on until then", on && begins && goesOn && stage.A.Both(stage.M) && stage.A.Anims.Duet is { Parcel.Title: "Bed" } && stage.M.Toasts == 0);

        // A game that hangs shows nothing, so nobody could have stopped it.
        stage = Allows(PairPlays.Everyday);
        begins = Begins(stage, Dance("Hug"));
        stage.Run(500);
        stage.M.Off = true;
        stage.Run(5000);
        stage.M.Off = false;
        stage.Run(1500);
        var waits = stage.M.Anims is { Duet: null, Question: { Starts: true } };
        t.Check("by itself: while the user's game hangs the three seconds stand still", begins && waits && Plays(stage) && stage.M.Toasts == 0);
    }

    /// <summary> The yes for good is looked at anew for each one, also while one plays: what the user picked meanwhile holds for the very next. </summary>
    private static void StartsEachAnew(T t)
    {
        // One plays, begun by the yes for good or by Accept. Then something happens, and Aria clicks another: "Asked", "Starts" with its three seconds, "At once", or "Not" at all.
        string Next(PairPlays yes, bool adult, Action<Stage> how, bool byHand = false, bool nextAdult = false)
        {
            var stage = Allows(yes);
            var (a, m) = (stage.A, stage.M);
            m.Busy = byHand;
            var on = byHand ? stage.Together(Dance("First", adult)) : Begins(stage, Dance("First", adult)) && Plays(stage);
            m.Busy = false;
            stage.Run(6000);
            var number = m.Plays;
            how(stage);
            stage.Run(500);
            var (toasts, starts) = (m.Toasts, m.Starts.Count);
            a.Ask(Mira, Dance("Next", nextAdult));
            stage.Run(2500, () => m.Toasts > toasts || m.Starts.Count > starts || m.Plays != number);
            var said = !on || number == 0 ? "never on" : m.Toasts > toasts ? "Asked" : m.Starts.Count > starts ? "Starts" : m.Plays != number ? "At once" : "Not";
            return a.Uncalled.Count + m.Uncalled.Count > 0 ? "uncalled" : said is "Asked" or "Starts" && (m.Plays != number || m.Anims.Duet == null) ? "nothing goes on" : said;
        }

        void Yes(Stage stage, PairPlays yes) => (stage.M.Link(Aria).Yes, stage.M.Link(Aria).AsksAgain) = (yes, false);
        void Close(Stage stage, PairClose close) => stage.M.Pick(Aria, rule => rule.Close = close);

        // Aria's next one for adults comes up, and Mira presses something on it. Then the half minute goes by in which nobody is asked again.
        void OnToast(Stage stage, bool stop)
        {
            var starts = stage.M.Starts.Count;
            stage.A.Ask(Mira, Dance("Toast", adult: true));
            stage.Run(9000, () => stage.M.Starts.Count > starts);
            var question = stage.M.Anims.Question!;
            if (!stop)
                stage.M.Anims.AskFirst(question, fromNow: true);
            stage.M.Anims.Answer(question, stop ? false : null);
            stage.Run(31_000);
        }

        var stands = (Next(PairPlays.Everyday, false, _ => { }), Next(PairPlays.Always, true, _ => { }, nextAdult: true));
        t.Check($"each anew: with the yes still there the next one has its three seconds {stands}", stands == ("Starts", "Starts"));
        var (ask, hands, lowered, all) = (Next(PairPlays.Everyday, false, s => Yes(s, PairPlays.Ask)), Next(PairPlays.Everyday, false, s => Close(s, PairClose.HandsOff)),
            Next(PairPlays.Always, true, s => Yes(s, PairPlays.Everyday), nextAdult: true), Next(PairPlays.Always, true, s => Yes(s, PairPlays.Ask), nextAdult: true));
        t.Check($"each anew: a yes taken back while one plays holds for the very next: Ask me {ask}, Hands off {hands}, Everyday yes and one for adults {lowered}, and Ask me after one for adults {all}", (ask, hands, lowered, all) == ("Asked", "Asked", "Asked", "Asked"));
        var never = (Next(PairPlays.Everyday, false, s => s.M.Pick(Aria, rule => rule.NoPlays = true)), Next(PairPlays.Always, true, s => Close(s, PairClose.Everyday), nextAdult: true));
        t.Check($"each anew: with Never none comes, and with nothing 18+ none for adults {never}", never == ("Not", "Not"));
        var toast = (Next(PairPlays.Always, false, s => OnToast(s, stop: true)), Next(PairPlays.Always, false, s => OnToast(s, stop: false)));
        t.Check($"each anew: Stop on the next one, or Ask me again, holds for the one after it {toast}", toast == ("Asked", "Asked"));
        var busy = Next(PairPlays.Always, false, s => s.M.Busy = true);
        t.Check($"each anew: at something else by then the user is asked ({busy})", busy == "Asked");

        // A yes to a question covers the next ones as it did, and that is over with less picked, or a no to what begins by itself.
        var covers = (Next(PairPlays.Ask, false, _ => { }, byHand: true), Next(PairPlays.Always, true, _ => { }, byHand: true, nextAdult: true), Next(PairPlays.Everyday, false, _ => { }, byHand: true, nextAdult: true));
        t.Check($"each anew: what a yes by hand covers goes on at once, one for adults only after a yes to one {covers}", covers == ("At once", "At once", "Asked"));
        var less = (Next(PairPlays.Everyday, false, s => Yes(s, PairPlays.Ask), byHand: true), Next(PairPlays.Always, true, s => Yes(s, PairPlays.Everyday), byHand: true, nextAdult: true),
            Next(PairPlays.Ask, false, s => Close(s, PairClose.HandsOff), byHand: true), Next(PairPlays.Always, false, s => OnToast(s, stop: true), byHand: true), Next(PairPlays.Always, false, s => OnToast(s, stop: false), byHand: true));
        t.Check($"each anew: also after a yes by hand: Ask me, Everyday yes and one for adults, Hands off, Stop and Ask me again on the next one {less}", less == ("Asked", "Asked", "Asked", "Asked", "Asked"));
        var there = Next(PairPlays.Ask, false, s =>
        {
            Yes(s, PairPlays.Always);
            s.Run(200);
            Yes(s, PairPlays.Ask);
        }, byHand: true);
        t.Check($"each anew: more picked while it plays and taken back again is taken back ({there})", there == "Asked");
        var back = Next(PairPlays.Everyday, false, s =>
        {
            Yes(s, PairPlays.Ask);
            s.Run(200);
            Yes(s, PairPlays.Everyday);
        });
        t.Check($"each anew: and picked once more they begin by themselves again, with their three seconds ({back})", back == "Starts");

        // Mira says no to one for adults; an everyday one that begins by itself is no yes that has them forget it.
        var stage = Allows(PairPlays.Everyday);
        stage.M.Says = false;
        stage.A.Ask(Mira, Dance("Bed", adult: true));
        var no = stage.Run(3000, () => stage.A.Endings is [AnimEnding.SaidNo]);
        stage.M.Says = null;
        stage.A.Start();
        stage.Run(200);
        var on = Begins(stage, Dance("Hug")) && Plays(stage);
        stage.A.Endings.Clear();
        stage.A.Ask(Mira, Dance("Bed", adult: true));
        stage.Run(8000, () => stage.A.Endings.Count > 0 || stage.M.Toasts > 1);
        t.Check("each anew: one that begins by itself has nobody forget a no", no && on && stage.A.Endings is [AnimEnding.SaidNo] && stage.M.Toasts == 1);
    }

    private static void StartsStopped(T t)
    {
        var stage = Allows(PairPlays.Always);
        var (a, m) = (stage.A, stage.M);
        var begins = Begins(stage, Dance("Hug"));
        stage.Run(1000);
        m.Anims.Answer(m.Anims.Question!, false);
        stage.Run(1000);
        t.Check($"stopped: Stop before it begins is a no (\"{a.Anims.WhyNot(a.Pal(Mira))}\"), nothing plays, and they ask again though the yes is kept",
            begins && a.Endings is [AnimEnding.SaidNo] && a.Plays + m.Plays == 0 && m.Link(Aria) is { AsksAgain: true, Yes: PairPlays.Always } && m.Kept == 1);

        // One whose Entwine forgot the no asks on.
        a.Start();
        stage.Run(200);
        a.Endings.Clear();
        a.Ask(Mira, Dance("Hug"));
        stage.Run(8000, () => a.Endings.Count > 0);
        t.Check("stopped: until the half minute after a no is over it is that no, as with any other", a.Endings is [AnimEnding.SaidNo] && m is { Toasts: 0, Starts.Count: 1 });
        stage.Run(31_000);
        a.Ask(Mira, Dance("Hug"));
        var asked = stage.Run(9000, () => m.Toasts == 1);
        m.Says = true;
        var plays = Plays(stage);
        m.Says = null;
        t.Check("stopped: then they ask, and the user's next yes is one for good again", asked && plays && m is { Starts.Count: 1 } && !m.Link(Aria).AsksAgain && m.Link(Aria).Yes == PairPlays.Always);
        a.Anims.Stop();
        stage.Run(1000);
        t.Check("stopped: so the next one begins by itself", Begins(stage, Dance("Hug")) && m.Toasts == 1);

        // Stop on one that plays: by the user's hand it counts, any other end does not.
        (bool Again, bool Over) Ends(Action<Stage> how, Action<Stage>? first = null)
        {
            var other = Allows(PairPlays.Everyday);
            var on = Begins(other, Dance("Hug")) && Plays(other);
            other.Run(500);
            first?.Invoke(other);
            how(other);
            other.Run(1000);
            return (other.M.Link(Aria).AsksAgain, on && other.A.Plays + other.M.Plays == 0);
        }

        var (byHand, moved, theirs) = (Ends(s => s.M.Anims.Stop(byHand: true)), Ends(s => s.M.Anims.Stop()), Ends(s => s.A.Anims.Stop(byHand: true)));
        t.Check($"stopped: Stop on one that began by itself and plays has them ask again too ({byHand}); not when it ends because the user moved ({moved}), or by the other side ({theirs})",
            byHand == (true, true) && moved == (false, true) && theirs == (false, true));
        var own = Ends(s => s.M.Anims.Stop(byHand: true), s =>
        {
            var was = s.M.Plays;
            s.M.Ask(Aria, Dance("Dance"));
            s.Run(4000, () => s.M.Plays != was && s.A.Plays == s.M.Plays);
        });
        t.Check($"stopped: nor on one the user clicked themself after it ({own})", own == (false, true));

        // One of theirs that nobody was asked for, as it came over one of the user's own.
        var over = Ends(s => s.M.Anims.Stop(byHand: true), s =>
        {
            foreach (var (who, whom, title) in new[] { (s.M, Aria, "Dance"), (s.A, Mira, "Lap") })
            {
                var was = s.M.Plays;
                who.Ask(whom, Dance(title));
                s.Run(8000, () => s.M.Plays != was && s.A.Plays == s.M.Plays);
            }
        });
        t.Check($"stopped: but on one of theirs that came over that ({over})", over == (true, true));

        // One the user said yes to by hand: a Stop on it is a no as well.
        (bool Again, bool Asked) ByHand(PairPlays had, bool ticks, bool stoppedBefore, bool adult)
        {
            var other = Allows(had);
            other.M.Link(Aria).AsksAgain = stoppedBefore;
            (other.M.Ticks, other.M.Busy) = (ticks, !stoppedBefore && had > PairPlays.Ask);
            var on = other.Together(Dance("Hug", adult));
            (other.M.Ticks, other.M.Busy) = (false, false);
            var clear = on && !other.M.Link(Aria).AsksAgain;
            other.Run(3000);
            other.M.Anims.Stop(byHand: true);
            other.Run(1000);
            var (toasts, again) = (other.M.Toasts, clear && other.M.Link(Aria).AsksAgain);
            other.A.Ask(Mira, Dance("Hug", adult));
            other.Run(6000, () => other.M.Toasts > toasts || other.M.Plays != 0);
            return (again, other.M.Toasts > toasts && other.M.Plays == 0);
        }

        var (tick, twice, busy) = (ByHand(PairPlays.Ask, ticks: true, stoppedBefore: false, adult: false), ByHand(PairPlays.Always, ticks: false, stoppedBefore: true, adult: true), ByHand(PairPlays.Always, ticks: false, stoppedBefore: false, adult: false));
        t.Check($"stopped: soon after a yes by hand it counts too: with the tick {tick}, a second time {twice}, asked in group pose {busy}", tick == (true, true) && twice == (true, true) && busy == (true, true));

        // The press comes in the very moment it began.
        stage = Allows(PairPlays.Everyday);
        begins = Begins(stage, Dance("Hug"));
        var question = stage.M.Anims.Question!;
        stage.Run(4000, () => stage.M.Anims.Duet != null);
        stage.M.Anims.Answer(question, false);
        stage.Run(1500);
        t.Check("stopped: a Stop in the very moment it begins is one", begins && stage.A.Plays + stage.M.Plays == 0 && stage.M.Anims.Duet == null && stage.M.Link(Aria).AsksAgain);

        // "Ask me again": the yes is gone, and this one is a question with all its time.
        stage = Allows(PairPlays.Always);
        (a, m) = (stage.A, stage.M);
        begins = Begins(stage, Dance("Hug"));
        stage.Run(2500);
        m.Anims.AskFirst(m.Anims.Question!, fromNow: true);
        var turned = m.Anims.Question is { Show: true, Starts: false } && m.Link(Aria).Yes == PairPlays.Ask;
        var stays = !stage.Run(28_000, () => m.Anims.Question == null || a.Endings.Count > 0) && m.Toasts == 1;
        m.Says = true;
        t.Check("ask me again: the yes is taken back, the same one is asked for half a minute from then on, and plays with Accept", begins && turned && stays && Plays(stage) && m.Starts.Count == 1);
    }

    /// <summary> Stop after a while is no no: the yes stays, and the next one of theirs begins by itself, however soon it comes.
    /// Seen in the game on 2026-12-30: ended after a while, the next ones 12 and 28 seconds later were asked. </summary>
    private static void StartsStoppedLater(T t)
    {
        // One of theirs plays for so long and is over; so much later Aria asks again.
        (bool Again, string Next) After(double plays, double later, Action<Stage> how, bool byHand = false, bool own = false)
        {
            var stage = Allows(PairPlays.Everyday);
            var (a, m) = (stage.A, stage.M);
            (m.Busy, a.Says) = (byHand, own ? true : null);
            var on = own ? m.Ask(Aria, Dance("Hug")) && Plays(stage) : byHand ? stage.Together(Dance("Hug")) : Begins(stage, Dance("Hug")) && Plays(stage);
            (m.Busy, a.Says) = (false, null);
            stage.Run(plays);
            how(stage);
            stage.Run(later);
            var again = m.Link(Aria).AsksAgain;
            var (toasts, starts, over) = (m.Toasts, m.Starts.Count, m.Anims.Duet == null);
            a.Ask(Mira, Dance("Dance"));
            stage.Run(9000, () => m.Toasts > toasts || m.Starts.Count > starts);
            return (again, !on || !over ? "never on" : m.Toasts > toasts ? "asked" : m.Starts.Count > starts ? "starts" : "nothing");
        }

        void Stop(Stage stage) => stage.M.Anims.Stop(byHand: true);
        var soon = (After(27_000, 1000, Stop), After(27_000, 1000, Stop, byHand: true));
        t.Check($"stopped later: within half a minute it is a no, begun by itself or by Accept {soon}", soon == ((true, "asked"), (true, "asked")));
        var late = (After(33_000, 1000, Stop), After(33_000, 1000, Stop, byHand: true));
        t.Check($"stopped later: after that the yes stays, and their next one begins by itself {late}", late == ((false, "starts"), (false, "starts")));
        var (soonAfter, then) = (After(60_000, 12_000, Stop), After(60_000, 28_000, Stop));
        t.Check($"stopped later: twelve seconds after it {soonAfter} and 28 {then} as well", soonAfter == (false, "starts") && then == (false, "starts"));
        var mine = After(3000, 1000, Stop, own: true);
        t.Check($"stopped later: Stop on one the user clicked themself takes nothing back either ({mine})", mine == (false, "starts"));
        var (step, theirs) = (After(5000, 1000, s => s.M.Anims.Stop()), After(5000, 1000, s => s.A.Anims.Stop(byHand: true)));
        t.Check($"stopped later: a step, a fight or somebody else picked is no Stop ({step}), nor is theirs ({theirs})", step == (false, "starts") && theirs == (false, "starts"));

        // A pause ends a round with the same press, and is none either.
        var pause = After(5000, 1000, s =>
        {
            s.M.Pick(Aria, rule => rule.PausedUntil = PairRule.Forever);
            Stop(s);
            s.M.Pick(Aria, rule => rule.PausedUntil = 0);
        });
        t.Check($"stopped later: nor is a pause ({pause})", pause == (false, "starts"));
    }

    /// <summary> Every reason to be asked in spite of a yes for good. </summary>
    private static void StartsAskedFirst(T t)
    {
        (int Toasts, int Starts) With(Action<Stage> how, bool adult = false)
        {
            var stage = Allows(PairPlays.Always);
            how(stage);
            stage.A.Ask(Mira, Dance("Hug", adult));
            stage.Run(6000, () => stage.M.Toasts > 0 || stage.M.Plays != 0);
            return (stage.M.Toasts, stage.M.Starts.Count);
        }

        var usual = With(_ => { });
        var (off, busy, apart, again) = (With(s => s.M.Each = true), With(s => s.M.Busy = true), With(s => s.M.Pick(Aria, rule => rule.Close = PairClose.HandsOff)), With(s => s.M.Link(Aria).AsksAgain = true));
        t.Check($"asked first: with adult content off {off}, while the user is at something else {busy}, somebody who may not touch them {apart}, and since a Stop {again}; without any of that nobody is {usual}",
            usual == (0, 1) && off == (1, 0) && busy == (1, 0) && apart == (1, 0) && again == (1, 0));

        // Something else begins, or the user picks something else, while it is about to begin.
        (bool Asked, bool Quiet) Meanwhile(Action<Stage> how)
        {
            var stage = Allows(PairPlays.Everyday);
            Begins(stage, Dance("Hug"));
            stage.Run(1500);
            how(stage);
            var asked = !stage.Run(6000, () => stage.M.Plays != 0) && stage.M.Toasts == 1;
            return (asked, stage.M.Toasts == 0 && stage.M is { Plays: 0, Anims.Question: null } && stage.A.Endings is [AnimEnding.Cannot]);
        }

        var (began, picked, never) = (Meanwhile(s => s.M.Busy = true), Meanwhile(s => s.M.Link(Aria).Yes = PairPlays.Ask), Meanwhile(s => s.M.Pick(Aria, rule => rule.NoPlays = true)));
        t.Check($"asked first: something else that begins in those three seconds turns it into a question {began}, and so does another pick {picked}; Never takes it away {never}", began == (true, false) && picked == (true, false) && never == (false, true));

        // A box that names no pair of the user's changes nothing of anybody.
        var stage = Allows(PairPlays.Always);
        stage.B.Ask(Mira, Dance("Hug"));
        t.Check("asked first: a yes is for the one pair alone", stage.Run(6000, () => stage.M.Toasts == 1) && stage.M.Starts.Count == 0);
    }

    private static void StartsNever(T t)
    {
        void Pick(Stage stage, Action<PairRule> how) => stage.M.Pick(Aria, how);

        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        Pick(stage, rule => rule.NoPlays = true);
        m.Link(Aria).Yes = PairPlays.Always;
        a.Ask(Mira, Dance("Hug"));
        stage.Run(8000, () => a.Endings.Count > 0);
        t.Check("never: theirs is refused as one the Entwine here cannot play, without a word to the user", a.Endings is [AnimEnding.Cannot] && m is { Toasts: 0, Starts.Count: 0, Plays: 0 } && m.Endings.Count == 0);
        a.Says = true;
        m.Ask(Aria, Dance("Dance"));
        t.Check("never: the user can still ask them", Plays(stage) && m.Anims.Duet is { AtMine: true });
        var number = m.Plays;
        a.Endings.Clear();
        a.Ask(Mira, Dance("Lap"));
        stage.Run(8000, () => a.Endings.Count > 0);
        t.Check("never: and theirs takes the place of nothing that plays", a.Endings is [AnimEnding.Cannot] && a.Plays == number && m.Plays == number && a.Both(m));

        // Both ask at once: what the user asks is not lost to a question that may not be.
        var (own, all) = (0, 0);
        foreach (var (one, two) in new (ushort, ushort)[] { (9, 7), (7, 9), (7, 7) })
        {
            stage = new Stage();
            Pick(stage, rule => rule.NoPlays = true);
            (stage.A.Anims, stage.M.Anims) = (stage.A.Session(() => one), stage.M.Session(() => two));
            stage.Run(50);
            stage.A.Ask(Mira, Dance("Theirs"));
            stage.M.Ask(Aria, Dance("Own"));
            all++;
            own += stage.Run(5000, () => stage.A.Titles is ["Own"]) && stage.M.Toasts == 0 ? 1 : 0;
        }

        t.Check($"never: with both asking at once the user's own question is the one that counts ({own} of {all})", own == all);

        // A question that is up goes when the user picks so.
        stage = new Stage();
        stage.A.Ask(Mira, Dance("Hug"));
        var up = stage.Run(3000, () => stage.M.Toasts == 1);
        Pick(stage, rule => rule.NoPlays = true);
        t.Check("never: picked while they ask, the question is gone", up && stage.Run(500, () => stage.M.Anims.Question == null) && stage.Run(1000, () => stage.A.Endings is [AnimEnding.Cannot]));

        // Nothing 18+: refused quietly whatever yes there is; everyday ones as before.
        stage = Allows(PairPlays.Always);
        Pick(stage, rule => rule.Close = PairClose.Everyday);
        stage.A.Ask(Mira, Dance("Bed", adult: true));
        stage.Run(8000, () => stage.A.Endings.Count > 0);
        var refused = stage.A.Endings is [AnimEnding.Cannot] && stage.M is { Toasts: 0, Starts.Count: 0 };
        stage.Run(1000);
        t.Check("nothing 18+: one for adults is refused quietly, and an everyday one begins as before", refused && !stage.M.Anims.GrownWith(Aria) && stage.M.Anims.GrownWith(Brio) && Begins(stage, Dance("Hug")) && Plays(stage));
        stage = new Stage();
        Pick(stage, rule => rule.Close = PairClose.Friends);
        stage.M.CallsAdult = true;
        stage.A.Ask(Mira, Dance("Nothing Special"));
        stage.Run(8000, () => stage.A.Endings.Count > 0);
        t.Check("nothing 18+: also one that only the user's own Entwine calls so", stage.A.Endings is [AnimEnding.Cannot] && stage.M.Toasts == 0);
    }

    private static void StartsNotInARow(T t)
    {
        // Started and taken back, again and again, by somebody whose Entwine keeps no count of anything.
        var stage = Allows(PairPlays.Everyday);
        for (var k = 0; k < 400; k++)
        {
            if (k % 8 == 0)
                stage.A.Ask(Mira, Dance($"Number {k}"));
            else if (k % 8 == 6)
                stage.A.Anims.TakeBack();
            stage.Run(100);
        }

        var ups = stage.M.StartsAt;
        var least = ups.Zip(ups.Skip(1), (one, two) => two - one).DefaultIfEmpty(0).Min();
        t.Check($"in a row: started and taken back again and again for forty seconds, it shows {ups.Count} times, {least / 1000.0:F1} s apart at the least", ups.Count is >= 4 and <= 9 && least >= 5000);

        // And played and stopped by them.
        stage = Allows(PairPlays.Everyday);
        for (var k = 0; k < 6; k++)
        {
            stage.A.Ask(Mira, Dance("Hug"));
            stage.Run(9000, () => stage.A.Plays != 0);
            stage.A.Anims.Stop();
            stage.Run(100);
        }

        ups = stage.M.StartsAt;
        least = ups.Zip(ups.Skip(1), (one, two) => two - one).DefaultIfEmpty(0).Min();
        t.Check($"in a row: and as often as it plays and they stop it, {ups.Count} times, {least / 1000.0:F1} s apart", ups.Count == 6 && least >= 5000 && stage.M.Toasts == 0);

        // What the user said before they gave the yes keeps nothing back.
        stage = new Stage();
        stage.M.Says = false;
        stage.A.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => stage.A.Endings.Count > 0);
        stage.M.Says = null;
        stage.M.Link(Aria).Yes = PairPlays.Everyday;
        stage.A.Start();
        stage.Run(200);
        var begins = Begins(stage, Dance("Hug"));
        t.Check("in a row: a no from before the yes does not swallow it, nor the wait after a question", begins && Plays(stage) && stage.M.Toasts == 1);
        stage = new Stage();
        stage.M.Says = false;
        stage.A.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => stage.A.Endings.Count > 0);
        stage.M.Says = null;
        stage.M.Link(Aria).Yes = PairPlays.Everyday;
        stage.A.Start();
        stage.Run(200);
        stage.A.Endings.Clear();
        stage.A.Ask(Mira, Dance("Bed", adult: true));
        stage.Run(8000, () => stage.A.Endings.Count > 0);
        t.Check("in a row: but one the yes does not cover gets that no", stage.A.Endings is [AnimEnding.SaidNo] && stage.M is { Toasts: 1, Starts.Count: 0 });
    }

    private static void StartsTick(T t)
    {
        (bool May, PairPlays Yes, bool Plays) Accepts(bool adult, bool ticks, PairPlays had = PairPlays.Ask, Action<Stage>? how = null)
        {
            var stage = Allows(had);
            how?.Invoke(stage);
            stage.A.Ask(Mira, Dance("Hug", adult));
            var up = stage.Run(4000, () => stage.M.Toasts == 1);
            var may = up && stage.M.Anims.MayAlways(stage.M.Anims.Question!);
            (stage.M.Ticks, stage.M.Says) = (ticks, true);
            var plays = Plays(stage);
            return (may, stage.M.Link(Aria).Yes, plays);
        }

        t.Check("the tick: a yes without it is for this one; with it for everyday ones, or for all of them on one for adults",
            Accepts(false, false) == (true, PairPlays.Ask, true) && Accepts(false, true) == (true, PairPlays.Everyday, true) && Accepts(true, false) == (true, PairPlays.Ask, true) && Accepts(true, true) == (true, PairPlays.Always, true)
            && Accepts(true, true, PairPlays.Everyday) == (true, PairPlays.Always, true));
        void Apart(Stage stage) => stage.M.Pick(Aria, rule => rule.Close = PairClose.HandsOff);
        t.Check("the tick: not there where it would change nothing: a wider yes that stands and is never lowered, somebody who may not touch the user, and with adult content off",
            Accepts(false, true, PairPlays.Always, s => s.M.Busy = true) == (false, PairPlays.Always, true) && Accepts(false, true, how: Apart) == (false, PairPlays.Ask, true) && Accepts(false, true, how: s => s.M.Each = true) == (false, PairPlays.Ask, true));
        t.Check("the tick: with nothing 18+ picked it is there for an everyday one", Accepts(false, true, how: s => s.M.Pick(Aria, rule => rule.Close = PairClose.Friends)) == (true, PairPlays.Everyday, true));

        // And what it does, as its tooltip says: the next one follows at once until one of the two stops, and after that they are seen before they begin.
        var stage = new Stage();
        (stage.M.Ticks, stage.M.Says) = (true, true);
        stage.A.Ask(Mira, Dance("Hug"));
        var first = Plays(stage);
        stage.M.Says = null;
        var number = stage.M.Plays;
        stage.A.Ask(Mira, Dance("Lap"));
        t.Check("the tick: until one of them stops the next one follows at once, as after any yes", first && stage.Run(2000, () => stage.M.Plays != number && stage.M.Plays == stage.A.Plays) && stage.M is { Starts.Count: 0, Toasts: 1 });
        stage.A.Anims.Stop();
        stage.Run(1000);
        t.Check("the tick: and the next time it begins by itself", first && Begins(stage, Dance("Dance")) && stage.M.Toasts == 1 && Plays(stage));

        // A light pair: theirs are never played together, but a rule that asks says no.
        var light = new Stage();
        light.M.Links = [new PairLink { Identity = Aria, Name = "Aria Vale", World = "World", Secret = Convert.ToBase64String(light.AriaMira), Light = true, Yes = PairPlays.Always }];
        light.Run(100);
        light.A.Ask(Mira, Dance("Hug"));
        t.Check("the tick: not for a light pair, whose animations never begin by themselves", light.Run(5000, () => light.M.Toasts == 1) && light.M.Starts.Count == 0 && !light.M.Anims.MayAlways(light.M.Anims.Question!));
    }
}
