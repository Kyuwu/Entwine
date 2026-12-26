using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Anims;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Asking, the yes and the no, what they cover, and how it ends: between two that hear each other through the mailbox. </summary>
internal static partial class AnimsPairTests
{
    private static void Rules(T t)
    {
        var asks = PairLive.AskEvery;
        PairLive.AskEvery = TimeSpan.FromMilliseconds(1);
        try
        {
            AsksAndPlays(t);
            SaysNo(t);
            NoAnswer(t);
            NextOnes(t);
            ItEnds(t);
            AtOnce(t);
            AThirdOne(t);
            PaceAndParts(t);
            FromBothSides(t);
        }
        finally
        {
            PairLive.AskEvery = asks;
        }
    }

    private static void AsksAndPlays(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        var hug = Dance("Bench Hug", asker: 1);
        t.Check("asking: every pair in sight is offered, the same list until it changes, and nothing goes to the mailbox before anybody asks",
            a.Anims.Pals.Count == 2 && a.Anims.Pals is { } before && !stage.Run(500) && ReferenceEquals(before, a.Anims.Pals) && stage.Box.Puts == 0 && a.Anims.WhyNot(a.Pal(Mira)).Length == 0);

        var asked = a.Ask(Mira, hug);
        var shown = stage.Run(3000, () => m.Toasts == 1);
        t.Check($"asking: they are asked once their own Entwine had a look at it ({m.Titles.FirstOrDefault()}), and nothing plays on either screen before their yes",
            asked && shown && a.Anims.Asking && m.Titles is ["Bench Hug"] && !stage.Run(3000, () => a.Anims.Duet != null || m.Anims.Duet != null) && m.Toasts == 1);

        m.Says = true;
        stage.Run(100);
        var (from, till) = (m.Anims.Beat.Where(m.Now), stage.Run(3000, () => m.Plays != 0));
        stage.Run(1000);
        t.Check($"asking: a yes, and it begins {-from:F2} s later on both screens, each with their own part, at the spot of whoever asked; {stage.Apart * 1000:F0} ms apart",
            till && from is < -0.8 and >= -1.0 && a.Both(m) && a.Anims.Duet is { Mine: 1, AtMine: true } && m.Anims.Duet is { Mine: 0, AtMine: false } && stage.Apart < 0.03 && !a.Anims.Asking && a.Endings.Count + m.Endings.Count == 0);
        t.Check("asking: both have the very same movements, and the third one who sees them hears of nothing",
            a.Anims.Duet!.Parcel.Bytes.SequenceEqual(m.Anims.Duet!.Parcel.Bytes) && stage.B.Anims is { Question: null, Duet: null } && a.Line.Live > 0 && stage.Box.Peek(MailKind.Live, PairCrypto.LiveAddress(stage.AriaBrio, Aria)) == null);

        var lies = stage.Lies(Aria, stage.AriaMira);
        a.Anims.Stop();
        stage.Run(1000);
        t.Check($"asking: what was sent lies in the boxes while it plays ({lies[0]} bytes) and is taken away when it is over; nothing was ever put in more boxes than it takes",
            lies is [> 1000, -1, -1] && stage.Lies(Aria, stage.AriaMira) is [0, -1, -1] && m.Anims.Duet == null);
        var puts = stage.Box.Puts;
        stage.Run(12_000);
        var after = stage.Box.Puts - puts;
        puts = stage.Box.Puts;
        stage.Run(5000);
        t.Check($"asking: and then nothing is written any more ({after} boxes in the 12 s after, {stage.Box.Puts - puts} in the 5 s after that)", stage.Box.Puts == puts && after <= 2);
    }

    private static void SaysNo(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        m.Says = false;
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => a.Endings.Count > 0);
        var (first, words) = (a.Anims.WhyNot(a.Pal(Mira)), new List<string>());
        t.Check($"a no: whoever asked is told, and cannot ask again at once (\"{first}\")", a.Endings is [AnimEnding.SaidNo] && a.Anims is { Asking: false, Duet: null } && m.Toasts == 1 && first == "They said no. You can ask again in 30 seconds."
            && !a.Ask(Mira, Dance("Hug")) && a.Anims.WhyNot(a.Pal(Brio)).Length == 0);
        stage.Run(1000);
        t.Check("a no: what was sent is taken away", stage.Lies(Aria, stage.AriaMira) is [0, -1, -1]);

        // Longer after each. Whoever asks tells it themself as well, so neither has to be sent.
        var waits = new List<int>();
        for (var k = 0; k < 4; k++)
        {
            var since = stage.Now;
            words.Add(a.Anims.WhyNot(a.Pal(Mira))[35..^1]);
            stage.Run(700_000, () => a.Anims.WhyNot(a.Pal(Mira)).Length == 0);
            waits.Add((int)Math.Round((stage.Now - since) / 1000.0));
            a.Ask(Mira, Dance("Hug"));
            stage.Run(8000, () => a.Endings.Count > k + 1);
        }

        t.Check($"a no: after the first one can ask again after about 30 s, then 2 min, then 10 min and no longer ({string.Join(", ", waits)} s)",
            waits is [>= 27 and <= 31, >= 118 and <= 121, >= 598 and <= 601, >= 598 and <= 601] && words is ["30 seconds", "2 minutes", "10 minutes", "10 minutes"] && m.Toasts == 5 && a.Endings.Count == 5 && a.Endings.All(e => e == AnimEnding.SaidNo));

        // One whose Entwine forgot all that asks on and on.
        a.Start();
        a.Endings.Clear();
        a.Line.Asked.Clear();
        m.Line.Asked.Clear();
        stage.Run(200);
        a.Ask(Mira, Dance("Hug"));
        stage.Run(8000, () => a.Endings.Count > 0);
        t.Check("a no: until then an Entwine that forgot gets the same no at once: nobody is asked, and nothing of it is even fetched", a.Endings is [AnimEnding.SaidNo] && m.Toasts == 5 && m.Line.Asked.Count == 0);

        stage.Now += 3_700_000;
        stage.Run(200);
        a.Endings.Clear();
        m.Says = null;
        a.Ask(Mira, Dance("Hug"));
        var again = stage.Run(3000, () => m.Toasts == 6);
        m.Says = false;
        stage.Run(3000, () => a.Endings.Count > 0);
        var began = stage.Now;
        stage.Run(100_000, () => a.Anims.WhyNot(a.Pal(Mira)).Length == 0);
        t.Check($"a no: an hour without a question forgets them, and the next no counts as the first ({(stage.Now - began) / 1000} s)", again && stage.Now - began is > 28_000 and < 31_000);

        stage = new Stage();
        (a, m) = (stage.A, stage.M);
        m.Says = false;
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => a.Endings.Count > 0);
        stage.Run(31_000);
        var yes = stage.Together(Dance("Hug"));
        a.Anims.Stop();
        stage.Run(6000);
        m.Says = false;
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => a.Endings.Count > 1);
        began = stage.Now;
        stage.Run(200_000, () => a.Anims.WhyNot(a.Pal(Mira)).Length == 0);
        t.Check($"a no: a yes forgets them too ({(stage.Now - began) / 1000} s)", yes && stage.Now - began is > 28_000 and < 31_000);
    }

    private static void NoAnswer(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => m.Toasts == 1);
        var began = stage.Now;
        stage.Run(40_000, () => a.Endings.Count > 0);
        t.Check($"no answer: the question is gone by itself after {(stage.Now - began) / 1000.0:F0} s, and whoever asked is told so, not that they said no (\"{a.Anims.WhyNot(a.Pal(Mira))}\")",
            stage.Now - began is > 29_500 and < 31_500 && a.Endings is [AnimEnding.RanOut] && m.Anims.Question == null && a.Anims.WhyNot(a.Pal(Mira)) == "They did not answer. Try again in a moment.");

        // Away from the keyboard all evening: that is no no, so the wait after it stays as short as it is.
        var waits = new List<int>();
        for (var k = 0; k < 4; k++)
        {
            began = stage.Now;
            stage.Run(700_000, () => a.Anims.WhyNot(a.Pal(Mira)).Length == 0);
            waits.Add((int)Math.Round((stage.Now - began) / 1000.0));
            a.Ask(Mira, Dance("Hug"));
            stage.Run(45_000, () => a.Endings.Count > k + 1);
        }

        t.Check($"no answer: however often, half a minute later they may be asked again ({string.Join(", ", waits)} s)", waits.TrueForAll(w => w is >= 27 and <= 31) && m.Toasts == 5 && a.Endings.All(e => e == AnimEnding.RanOut));

        (string Said, double After, bool Told) Without(Action<Stage> how, AnimParcel? parcel = null)
        {
            var other = new Stage();
            how(other);
            other.A.Ask(Mira, parcel ?? Dance("Hug"));
            var from = other.Now;
            var over = other.Run(60_000, () => other.A.Endings.Count > 0);
            return (over ? $"{other.A.Endings[0]}" : "nothing", (other.Now - from) / 1000.0, other.M.Toasts > 0);
        }

        var silent = Without(s => s.M.Off = true);
        var down = Without(s => s.A.Line.Down = true);
        var refused = Without(s => s.Box.PutAnswer = (kind, _) => kind == MailKind.Box ? PutResult.Refused : null);
        var taken = Without(s => s.Box.Plant(MailKind.Box, PairCrypto.AnimAddress(s.AriaMira, Aria, 0), [1]));
        t.Check($"no answer: an Entwine that is not there says nothing for 10 s ({silent}); that a question never got into the mailbox is another thing ({down}), and one that will not have it is known at once ({refused}, {taken})",
            silent is ("Silent", > 9.5 and < 11.5, false) && down is ("NotSent", > 9.5 and < 10.5, false) && refused is ("NotSent", < 0.5, false) && taken is ("NotSent", < 0.5, false));

        var may = Without(s => s.M.May = false);
        var half = Without(s => s.Box.OnRead = (kind, address, data) => kind == MailKind.Box ? data[..^1] : data);
        t.Check($"no answer: one their Entwine does not play is refused without a question and without saying why ({may}), one that never comes whole after 10 s ({half})",
            may is ("Cannot", < 3, false) && half is ("Cannot", > 9.5 and < 12, false));

        // The question goes away with whoever asked it.
        stage = new Stage();
        (a, m) = (stage.A, stage.M);
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => m.Toasts == 1);
        a.Anims.TakeBack();
        var gone = stage.Run(600, () => m.Anims.Question == null);
        var back = a.Ask(Mira, Dance("Dance"));
        began = stage.Now;
        stage.Run(10_000, () => m.Toasts == 2);
        t.Check($"no answer: taken back the question goes away, and the next one waits until {(stage.Now - began) / 1000.0:F1} s later: nobody is asked twice in a blink",
            gone && back && a.Endings.Count == 0 && stage.Now - began is > 4000 and < 5500 && m.Titles is ["Hug", "Dance"]);
        a.Off = true;
        t.Check("no answer: and so it does when nothing is heard of them for as long as they would wait for a word, 10 s; not for less, as their line may be away for a moment",
            !stage.Run(9000, () => m.Anims.Question == null) && stage.Run(2500, () => m.Anims.Question == null) && m.Endings.Count == 0);
    }

    private static void NextOnes(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        t.Check("next ones: the first with a question", stage.Together(Dance("Hug")) && m.Toasts == 1);
        stage.Run(1000);
        var number = a.Plays;
        a.Ask(Mira, Dance("Dance"));
        var without = !stage.Run(1000, () => a.Anims.Duet == null || m.Anims.Duet == null);
        stage.Run(3000, () => a.Plays != number && a.Plays == m.Plays);
        stage.Run(500);
        t.Check($"next ones: another click, and both go over to it without a question ({a.Anims.Duet?.Parcel.Title}, {stage.Apart * 1000:F0} ms apart)",
            without && a.Both(m) && a.Anims.Duet is { Parcel.Title: "Dance", AtMine: true } && m.Toasts == 1 && stage.Apart < 0.03);

        // The other one clicks: still where the first one asked.
        number = a.Plays;
        m.Ask(Aria, Dance("Lap", asker: 1));
        stage.Run(3000, () => a.Plays != number && a.Plays == m.Plays);
        t.Check("next ones: the other one may click too, it stays where it was, and nobody is asked", a.Both(m) && m.Anims.Duet is { Parcel.Title: "Lap", AtMine: false, Mine: 1 } && a.Toasts == 0);
        stage.Run(500);
        t.Check("next ones: only what is on now lies in anybody's boxes", stage.Lies(Aria, stage.AriaMira) is [0, -1, -1] && stage.Lies(Mira, stage.AriaMira) is [> 1000, -1, -1]);

        // The first one for adults asks again, and a no to it ends nothing.
        number = a.Plays;
        m.Says = false;
        a.Ask(Mira, Dance("Bed", adult: true));
        stage.Run(3000, () => a.Endings.Count > 0);
        t.Check("next ones: the first one for adults asks again, while the one before goes on; with a no that goes on still",
            m.Titles is ["Hug", "Bed"] && a.Endings is [AnimEnding.SaidNo] && a.Both(m) && a.Plays == number && m.Plays == number);
        a.Endings.Clear();
        a.Ask(Mira, Dance("Bed", adult: true));
        stage.Run(3000, () => a.Endings.Count > 0);
        a.Ask(Mira, Dance("Nap"));
        stage.Run(3000, () => a.Plays != number && a.Plays == m.Plays);
        t.Check("next ones: asked for again at once it gets the no without a question, and everyday ones go on as before",
            a.Endings is [AnimEnding.SaidNo] && m.Toasts == 2 && a.Both(m) && a.Anims.Duet is { Parcel.Title: "Nap" });

        stage.Run(30_000);
        number = a.Plays;
        m.Says = true;
        a.Ask(Mira, Dance("Bed", adult: true));
        stage.Run(3000, () => a.Plays != number && a.Plays == m.Plays);
        number = a.Plays;
        a.Ask(Mira, Dance("Bed Two", adult: true));
        stage.Run(3000, () => a.Plays != number && a.Plays == m.Plays);
        t.Check("next ones: with a yes to that, the next ones for adults need none", m.Titles is ["Hug", "Bed", "Bed"] && a.Both(m) && a.Anims.Duet is { Parcel.Title: "Bed Two" });

        // With adult content off no yes covers the next one: what moves as little as a cuddle cannot be told from one.
        var plain = new Stage();
        plain.M.Each = true;
        var first = plain.Together(Dance("Hug")) && plain.M.Toasts == 1;
        plain.Run(1000);
        var was = plain.A.Plays;
        plain.M.Says = null;
        plain.A.Ask(Mira, Dance("Dance"));
        var waits = plain.Run(9000, () => plain.M.Toasts == 2) && !plain.Run(2000, () => plain.A.Plays != was || plain.M.Plays != was);
        plain.M.Says = true;
        plain.Run(3000, () => plain.A.Plays != was && plain.A.Plays == plain.M.Plays);
        plain.Run(1000);
        was = plain.A.Plays;
        plain.M.Ask(Aria, Dance("Lap", asker: 1));
        plain.Run(3000, () => plain.A.Plays != was && plain.A.Plays == plain.M.Plays);
        t.Check($"next ones: with adult content off every one asks, and plays only after its own yes ({string.Join(", ", plain.M.Titles)}); what they click themself, and the other one covers, does not ({plain.A.Toasts})",
            first && waits && plain.M.Titles is ["Hug", "Dance"] && plain.A.Toasts == 0 && plain.A.Both(plain.M) && plain.A.Anims.Duet is { Parcel.Title: "Lap" });

        // What the one says is everyday the other one's own rules may call one for adults.
        stage = new Stage();
        (a, m) = (stage.A, stage.M);
        stage.Together(Dance("Hug"));
        number = a.Plays;
        a.CallsAdult = true;
        m.Ask(Aria, Dance("Nothing Special"));
        stage.Run(3000, () => a.Toasts > 0);
        t.Check("next ones: whose own rules call it one for adults is asked, whatever the sender says", a.Titles is ["Nothing Special"] && a.Plays == number && m.Plays == number);
        a.Says = true;
        stage.Run(3000, () => a.Plays != number && a.Plays == m.Plays);
        t.Check("next ones: and a yes begins it", a.Both(m) && m.Anims.Duet is { AtMine: false });

        // Several clicks in a row: the last one plays, and no more than a set of boxes a second is sent.
        stage = new Stage();
        (a, m) = (stage.A, stage.M);
        stage.Together(Dance("Hug"));
        var boxes = a.Line.Boxes;
        for (var k = 0; k < 20; k++)
        {
            a.Ask(Mira, Dance($"Number {k}"));
            stage.Run(100);
        }

        var clicked = a.Line.Boxes - boxes;
        stage.Run(4000);
        t.Check($"next ones: twenty clicks in two seconds put {clicked} boxes, and the last one plays on both screens ({a.Anims.Duet?.Parcel.Title})",
            clicked <= 3 && a.Both(m) && a.Anims.Duet is { Parcel.Title: "Number 19" } && !a.Anims.Asking && m.Toasts == 1 && a.Endings.Count == 0);
    }

    private static void ItEnds(T t)
    {
        (double After, Stage Stage, bool Over) Ends(Action<Stage> how, bool andWait = true)
        {
            var stage = new Stage();
            var came = stage.Together(Dance("Hug"));
            stage.Run(500);
            how(stage);
            var from = stage.Now;
            var over = andWait && stage.Run(8000, () => stage.M.Anims.Duet == null);
            return ((stage.Now - from) / 1000.0, stage, came && over);
        }

        var stop = Ends(s => s.A.Anims.Stop());
        var other = Ends(s => s.M.Anims.Stop());
        other.Stage.Run(300);
        t.Check($"it ends: with a stop on one screen it is over on the other {stop.After:F2} s later, and only that one is told",
            stop is { Over: true, After: < 0.3 } && stop.Stage.Run(100) == false && stop.Stage.A.Endings.Count == 0 && stop.Stage.M.Endings is [AnimEnding.Over]
            && other.Over && other.Stage.A is { Anims.Duet: null, Endings: [AnimEnding.Over] } && other.Stage.M.Endings.Count == 0);
        var next = stop.Stage;
        next.Run(5000);
        next.A.Ask(Mira, Dance("Hug"));
        next.Run(3000, () => next.M.Toasts == 2);
        t.Check("it ends: and the yes with it: the next one asks again", next.M is { Toasts: 2, Anims.Duet: null });

        // A stop, and a click right after it, in one word: not taken for the next one of the same yes.
        var click = Ends(s =>
        {
            s.A.Anims.Stop();
            s.A.Ask(Mira, Dance("Dance"));
        });
        click.Stage.Run(5500);
        t.Check("it ends: a click right after the stop asks again too", click.Over && click.Stage.M is { Toasts: 2, Anims.Duet: null });

        // The same when the word in between is lost: they hear at once that nothing is on there any more, and of the next question.
        var lost = Ends(s =>
        {
            s.A.Line.Fate = kind => kind == MailKind.Live ? [] : [0];
            s.A.Anims.Stop();
            s.A.Ask(Mira, Dance("Dance"));
            s.Run(400);
            s.A.Line.Fate = null;
        });
        lost.Stage.Run(5500);
        t.Check("it ends: also when they hear of both in one word", lost.Over && lost.Stage.M is { Toasts: 2, Anims.Duet: null });

        // What the mailbox work cannot give by itself: words that still come of one who is out of sight, and one who says for good that another one is on there.
        var (hidden, another) = (Heard(a => a, false), Heard(a => a with { Plays = 9999 }, true));
        t.Check($"it ends: 3 s after they are out of sight, whatever is heard of them ({hidden:F1} s), and when something else is on there for 3 s ({another:F1} s); not while the same is ({Heard(a => a, true):F1} s)",
            hidden is > 2.9 and < 3.3 && another is > 2.9 and < 3.3 && Heard(a => a, true) == 8.0);

        var crash = Ends(s => s.A.Off = true);
        var net = Ends(s => s.A.Line.Down = true);
        t.Check($"it ends: 3 s after nothing is heard of the other one any more ({crash.After:F1} s, {net.After:F1} s), on the screen that is cut off as well", crash is { Over: true, After: > 1.9 and < 3.2 } && net is { Over: true, After: > 1.9 and < 3.2 }
            && net.Stage.A.Anims.Duet == null | net.Stage.Run(1500, () => net.Stage.A.Anims.Duet == null));

        var blink = Ends(s => s.A.Sight.Remove(Mira), false).Stage;
        blink.Run(1200);
        blink.A.Sight.Add(Mira);
        blink.Run(5000);
        t.Check("it ends: not when one is out of sight for a second", blink.A.Both(blink.M));
        var hold = Ends(s =>
        {
            s.A.Live.Did(new LiveOut(1, true, Deform.ActKind.Hold, Mira, "Left side of the waist", default, 0f, default, default, true));
            s.Run(300);
            s.A.Sight.Remove(Mira);
            s.Run(200);
            s.A.Sight.Add(Mira);
        }, false).Stage;
        hold.Run(3000);
        t.Check("it ends: nor when a hold is on besides, whose last word to them goes out then", hold.A.Both(hold.M));
        var sight = Ends(s => s.M.Sight.Remove(Aria));
        t.Check($"it ends: but after 3 s ({sight.After:F1} s)", sight is { Over: true, After: > 2.5 and < 3.5 });
        var unpaired = Ends(s => s.M.Links.RemoveAll(l => l.Identity == Aria));
        t.Check("it ends: at once with somebody who is no longer a pair", unpaired is { Over: true, After: < 0.11 });

        var anew = Ends(s =>
        {
            s.A.Start();
        });
        t.Check($"it ends: when the other one's Entwine begins anew ({anew.After:F1} s)", anew is { Over: true, After: < 3.2 } && anew.Stage.A.Anims.Duet == null);

        // They are gone before it began, or were never told that it did.
        var early = new Stage();
        early.M.Says = true;
        early.A.Ask(Mira, Dance("Hug"));
        early.Run(3000, () => early.M.Anims.Duet != null);
        early.A.Anims.Stop();
        early.Run(500);
        t.Check("it ends: before it began, when whoever asked is gone by then", early.M is { Plays: 0, Anims.Duet: null } && early.A is { Plays: 0, Anims.Duet: null } && early.A.Uncalled.Count == 0);
        var late = new Stage();
        late.M.Says = true;
        late.A.Ask(Mira, Dance("Hug"));
        late.Run(3000, () => late.M.Anims.Duet != null);
        late.M.Anims.Stop();
        late.Run(700);
        t.Check("it ends: a yes and a stop at once is a stop, and whoever asked does not wait for more", late.A is { Plays: 0, Anims: { Duet: null, Asking: false } } && late.A.Endings.Count == 1);
        var unheard = new Stage();
        unheard.A.Ask(Mira, Dance("Hug"));
        unheard.Run(3000, () => unheard.M.Toasts == 1);
        unheard.M.Line.Fate = kind => kind == MailKind.Live ? [] : [0];
        unheard.M.Says = true;
        unheard.Run(500, () => unheard.M.Anims.Duet != null);
        unheard.M.Anims.Stop();
        unheard.Run(50);
        unheard.M.Line.Fate = null;
        t.Check("it ends: also when they never heard of the yes", unheard.Run(1500, () => unheard.A.Endings is [AnimEnding.Cannot]) && unheard.A is { Plays: 0, Anims: { Duet: null, Asking: false } });

        // Whose Entwine begins anew counts its questions from anywhere, so also from one that was answered long ago.
        var number = new Stage(() => 7);
        number.Together(Dance("Hug"));
        number.A.Anims.Stop();
        number.Run(6000);
        number.Box.Remove(MailKind.Live, PairCrypto.LiveAddress(number.AriaMira, Mira));
        number.A.Start();
        number.Run(200);
        number.A.Ask(Mira, Dance("Dance"));
        t.Check("it ends: and after that a question with a number from before is a question", number.Run(3000, () => number.M.Titles is ["Hug", "Dance"]));
    }

    /// <summary> How long an animation goes on while the other one says this every 50 ms, in sight or not: 8 s at the most. </summary>
    private static double Heard(Func<AnimShared, AnimShared> says, bool sight)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        stage.Together(Dance("Hug"));
        var run = Math.Max((uint)(ulong)typeof(PairLive).GetField("session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(a.Live)!, 1u);
        var from = stage.Now;
        for (; m.Anims.Duet is { } on && stage.Now - from < 8000; stage.Now += 50)
        {
            m.Anims.See(Mira, m.Device, m.Links, sight ? [m.Pal(Aria)] : [], new Dictionary<string, string>());
            m.Anims.Hear(new AnimIn(Aria, says(new AnimShared(on.Number, Beat: m.Anims.Beat)), m.Now, run, true));
            m.Anims.Step(m.Boxes);
        }

        return (stage.Now - from) / 1000.0;
    }

    private static void AtOnce(T t)
    {
        // Neither has heard of the other yet: the numbers are random, or the very same.
        var (same, right) = (0, 0);
        foreach (var (one, two) in new (ushort, ushort)[] { (7, 7), (9, 7), (7, 9), (65535, 1), (1, 65535), (40000, 7232) })
        {
            var stage = new Stage(null);
            var (a, m) = (stage.A, stage.M);
            (a.Anims, m.Anims) = (new AnimSession(() => a.Now, () => one), new AnimSession(() => m.Now, () => two));
            stage.Run(50);
            a.Ask(Mira, Dance("Hers"));
            m.Ask(Aria, Dance("His"));
            stage.Run(3000);
            var (asked, other) = a.Toasts > 0 ? (a, m) : (m, a);
            same += a.Toasts + m.Toasts == 1 && asked.Titles[0] == (asked == a ? "His" : "Hers") && !asked.Anims.Asking && other.Anims.Asking && a.Endings.Count + m.Endings.Count == 0 ? 1 : 0;
            asked.Says = true;
            stage.Run(2500);
            right += a.Both(m) && other.Anims.Duet is { AtMine: true } ? 1 : 0;
        }

        t.Check($"both at once: of two questions one counts, the same on both screens, and the other one is gone without a word ({same} of 6); a yes to it plays it ({right} of 6)", same == 6 && right == 6);

        // While one plays, nobody is asked: both screens go to the same one of the two.
        var on = new Stage();
        on.Together(Dance("Hug"));
        on.A.Ask(Mira, Dance("Hers"));
        on.M.Ask(Aria, Dance("His"));
        on.Run(5000);
        t.Check($"both at once: while something plays both go over to the same one ({on.A.Anims.Duet?.Parcel.Title}, {on.M.Anims.Duet?.Parcel.Title})",
            on.A.Both(on.M) && on.A.Anims.Duet is { Parcel.Title: "Hers" or "His" } && !on.A.Anims.Asking && !on.M.Anims.Asking);

        // Asked by them, the user clicks one of their own instead: they are asked, and theirs is gone.
        var own = new Stage();
        own.A.Ask(Mira, Dance("Hers"));
        own.Run(3000, () => own.M.Toasts == 1);
        own.M.Ask(Aria, Dance("His"));
        var away = own.M.Anims.Question == null;
        own.Run(3000, () => own.A.Toasts == 1);
        t.Check("both at once: whoever is asked and clicks one of their own asks with that", away && own.A.Titles is ["His"] && !own.A.Anims.Asking && own.M.Anims.Asking && own.A.Endings.Count == 0);

        // Their yes and the user's next click cross.
        var cross = new Stage();
        cross.A.Ask(Mira, Dance("Hug"));
        cross.Run(3000, () => cross.M.Toasts == 1);
        cross.M.Says = true;
        cross.A.Ask(Mira, Dance("Dance"));
        cross.Run(4000);
        t.Check($"both at once: a yes to one and a click on the next cross: the last click plays ({cross.A.Anims.Duet?.Parcel.Title}), with one question", cross.A.Both(cross.M) && cross.A.Anims.Duet is { Parcel.Title: "Dance" } && cross.M.Toasts == 1);

        // Hers is taken back as he says yes to it and asks with one of his own; she says yes to that before he hears that hers is gone. For him it is the next one, for her the first.
        var spot = new Stage();
        spot.A.Ask(Mira, Dance("Hers"));
        spot.Run(3000, () => spot.M.Toasts == 1);
        spot.A.Line.Fate = kind => kind == MailKind.Live ? [] : [0];
        spot.A.Anims.TakeBack();
        (spot.A.Says, spot.M.Says) = (true, true);
        spot.Run(500, () => spot.M.Anims.Duet != null);
        spot.M.Ask(Aria, Dance("His"));
        spot.Run(2000, () => spot.A.Anims.Duet != null);
        spot.A.Line.Fate = null;
        spot.Run(2500);
        t.Check($"both at once: however the two crossed, it is played at one spot ({spot.A.Anims.Duet?.Parcel.Title}, {spot.A.Anims.Duet?.AtMine}, {spot.M.Anims.Duet?.AtMine})", spot.A.Both(spot.M) && spot.A.Anims.Duet is { Parcel.Title: "His", AtMine: false });

        var takes = new Stage();
        takes.Together(Dance("Hug"));
        takes.A.Ask(Mira, Dance("Dance"));
        takes.Run(1500, () => takes.M.Anims.Duet is { Parcel.Title: "Dance" });
        takes.A.Anims.TakeBack();
        takes.Run(3500);
        t.Check("both at once: one that is taken back when they go over to it already plays on both, or the two would part", takes.A.Both(takes.M) && takes.A.Anims.Duet is { Parcel.Title: "Dance" });
    }

    private static void AThirdOne(T t)
    {
        var stage = new Stage();
        var (a, m, b) = (stage.A, stage.M, stage.B);
        stage.Together(Dance("Hug"));
        b.Ask(Mira, Dance("Dance"));
        stage.Run(3000, () => b.Endings.Count > 0);
        t.Check("a third one: is told at once that it cannot be, without a question, and the two go on", b.Endings is [AnimEnding.Cannot] && m.Toasts == 1 && a.Both(m) && m.Line.Asked.Count > 0 && b.Anims.WhyNot(b.Pal(Mira)).Length == 0);

        stage = new Stage();
        (a, m, b) = (stage.A, stage.M, stage.B);
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => m.Toasts == 1);
        b.Ask(Mira, Dance("Dance"));
        stage.Run(3000, () => b.Endings.Count > 0);
        t.Check("a third one: and while the user is asked: one question at a time", b.Endings is [AnimEnding.Cannot] && m is { Toasts: 1, Anims.Question.Pal.Identity: Aria });
        m.Says = true;
        stage.Run(2500);
        a.Ask(Brio, Dance("Lap"));
        stage.Run(1000);
        t.Check("a third one: whoever plays and asks somebody else stops the one before", a.Anims is { Duet: null, Asking: true } && m.Anims.Duet == null && m.Endings is [AnimEnding.Over] && a.Endings.Count == 0);
    }

    private static void PaceAndParts(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        a.Wish = 1.3f;
        m.Wish = 0.6f;
        stage.Together(Dance("Hug"));
        stage.Run(1000);
        t.Check($"pace: it begins at the pace of whoever asked ({a.Anims.Beat.Speed:F2}, {m.Anims.Beat.Speed:F2})", a.Anims.Beat.Speed == 1.3f && MathF.Abs(m.Anims.Beat.Speed - 1.3f) < 0.006f);
        m.Wish = 0.7f;
        stage.Run(500);
        t.Check($"pace: changed by the other one it is theirs for both ({a.Anims.Beat.Speed:F2}, {m.Anims.Beat.Speed:F2}), {stage.Apart * 1000:F0} ms apart", MathF.Abs(a.Anims.Beat.Speed - 0.7f) < 0.006f && m.Anims.Beat.Speed == 0.7f && stage.Apart < 0.08);
        (a.Wish, m.Wish) = (1.5f, 0.4f);
        stage.Run(1000);
        t.Check($"pace: changed by both at once one of the two counts, the same on both screens ({a.Anims.Beat.Speed:F2}, {m.Anims.Beat.Speed:F2})",
            MathF.Abs(a.Anims.Beat.Speed - m.Anims.Beat.Speed) < 0.006f && (MathF.Abs(a.Anims.Beat.Speed - 1.5f) < 0.006f || MathF.Abs(a.Anims.Beat.Speed - 0.4f) < 0.006f));
        stage.Run(6000);
        t.Check($"pace: and what that put between them is taken up softly ({stage.Apart * 1000:F0} ms)", stage.Apart < 0.05);

        // Changed in turns, more often than a byte counts.
        var turns = new Stage();
        turns.Together(Dance("Hug"));
        var agreed = 0;
        for (var k = 0; k < 270; k++)
        {
            var who = k % 2 == 0 ? turns.A : turns.M;
            who.Wish = 0.5f + k % 9 * 0.1f + (k % 2 == 0 ? 0.05f : 0f);
            turns.Run(400);
            agreed += MathF.Abs(turns.A.Anims.Beat.Speed - who.Wish) < 0.006f && MathF.Abs(turns.M.Anims.Beat.Speed - who.Wish) < 0.006f ? 1 : 0;
        }

        t.Check($"pace: changed 270 times in turns it is always that of the last one ({agreed})", agreed == 270);

        // One that glides, as intimate mode's does: told as it goes, and not with every frame.
        a.Wish = 1.4f;
        stage.Run(4000);
        var (live, most) = (a.Line.Live, 0.0);
        stage.Run(3000, () =>
        {
            a.Wish = MathF.Max(a.Wish - 0.02f, 0.33f);
            most = Math.Max(most, stage.Apart);
            return false;
        });
        t.Check($"pace: one that glides takes {(a.Line.Live - live) / 3.0:F1} boxes a second and keeps the two within {most * 1000:F0} ms", (a.Line.Live - live) / 3.0 is > 2 and < 9 && most < 0.2);

        var (mine, theirs, clock) = (a.Anims.Duet!.Mine, m.Anims.Duet!.Mine, m.Clock);
        m.Anims.Swap();
        stage.Run(400);
        t.Check("parts: changed on one screen they are on both, and it goes on where it is", a.Anims.Duet!.Mine == 1 - mine && m.Anims.Duet!.Mine == 1 - theirs && a.Both(m) && m.Clock - clock is > 0 and < 1);
        a.Anims.Swap();
        m.Anims.Swap();
        stage.Run(1000);
        t.Check("parts: changed on both at once they are changed once", a.Both(m) && a.Anims.Duet!.Mine == mine);
        var number = a.Plays;
        a.Ask(Mira, Dance("Dance", asker: 1));
        stage.Run(3000, () => a.Plays != number && a.Plays == m.Plays);
        t.Check($"parts: the next animation begins with the parts as they were sent, at the pace of both ({a.Anims.Beat.Speed:F2})", a.Both(m) && a.Anims.Duet is { Mine: 1 } && MathF.Abs(a.Anims.Beat.Speed - 0.33f) < 0.006f && MathF.Abs(m.Anims.Beat.Speed - 0.33f) < 0.006f);

        // The way to the mailbox takes a while, and longer for the one than for the other.
        var slow = new Stage();
        (slow.A.Line.Way, slow.M.Line.Way) = (40, 140);
        slow.Together(Dance("Hug"));
        slow.Run(15_000);
        t.Check($"phase: with 0.04 s to the mailbox from the one and 0.14 s from the other the two are {slow.Apart * 1000:F0} ms apart after a while: each takes off its own way", slow.A.Both(slow.M) && slow.Apart < 0.04);

        // A screen that stood still for two seconds, as while a place loads, catches up without a jump.
        var stood = new Stage();
        stood.Together(Dance("Hug"));
        stood.Run(500);
        var (leader, other) = stood.M.Anims.Beat.At == stood.M.Now ? (stood.M, stood.A) : (stood.A, stood.M);
        other.Clock -= 0.8;
        var (last, jump) = (other.Clock, 0.0);
        stood.Run(10_000, () =>
        {
            jump = Math.Max(jump, Math.Abs(other.Clock - last));
            last = other.Clock;
            return false;
        });
        t.Check($"phase: 0.8 s behind is {stood.Apart * 1000:F0} ms after ten seconds, never more than {jump / 0.05:F2} times as fast", stood.Apart < 0.09 && jump / 0.05 < 1.0 + AnimBeat.CatchUp + 0.01);
    }

    /// <summary> What nobody may be asked, and what somebody who does as they like gets out of it. </summary>
    private static void FromBothSides(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        a.Older.Add(Mira);
        stage.Run(100);
        var puts = stage.Box.Puts;
        t.Check($"older: a pair whose Entwine does not know this is there with the reason (\"{a.Anims.WhyNot(a.Pal(Mira))}\"), and is never asked", a.Anims.Pals.Count == 2 && a.Anims.WhyNot(a.Pal(Mira)) == AnimSession.Older
            && !a.Ask(Mira, Dance("Hug")) && !stage.Run(1000) && stage.Box.Puts == puts);
        a.Sight.Remove(Brio);
        stage.Run(100);
        t.Check("older: nor somebody out of sight, or whom one is not paired with", !a.Ask(Brio, Dance("Hug")) && !a.Anims.Ask(new AnimPal("Nobody At All@1", "Nobody At All", 5, 5), Dance("Hug")));
        a.Older.Clear();
        stage.Run(100);

        // A question that is answered twice, or by somebody who was not asked.
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => m.Toasts == 1);
        var question = m.Anims.Question!;
        m.Anims.Answer(question with { Number = (ushort)(question.Number + 1) }, true);
        m.Anims.Answer(question with { Pal = m.Pal(Brio) }, true);
        var none = m.Anims.Duet == null;
        a.Anims.TakeBack();
        stage.Run(500);
        m.Anims.Answer(question, true);
        t.Check("answers: one to a question that is gone, or to another one, does nothing", none && m.Anims.Duet == null);

        // An Entwine that says yes to a question nobody asked, or plays without a yes.
        var liar = new Stage();
        var play = Forged(liar, new AnimShared(77, Turn: 1, Leads: true, Beat: new AnimBeat(0, 5.0, 1f)));
        liar.Run(2000, play);
        t.Check("a liar: one who says that something is on puts nothing on the other screen", liar.M.Anims is { Duet: null, Question: null } && liar.M.Uncalled.Count == 0);
        liar.M.Ask(Aria, Dance("Hug"));
        liar.Run(2000, play);
        t.Check("a liar: nor when the user asked, but with another number", liar.M.Anims is { Duet: null, Asking: true });
    }

    /// <summary> Aria's own Entwine is gone, and somebody writes her boxes who has her keys and does as they like. </summary>
    private static Func<bool> Forged(Stage stage, AnimShared says)
    {
        stage.A.Off = true;
        var address = PairCrypto.LiveAddress(stage.AriaMira, Aria);
        var session = 0x1234_5678_9ABCUL;
        return () =>
        {
            var plain = new byte[PairCrypto.LiveBytes];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(plain, session);
            System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(plain.AsSpan(8), stage.Now);
            plain[16] = 1;
            AnimWire.Write(plain.AsSpan(17, 30), says, says.Beat.At);
            stage.Box.Plant(MailKind.Live, address, PairCrypto.SealLive(stage.AriaMira, Aria, address, plain));
            return false;
        };
    }
}
