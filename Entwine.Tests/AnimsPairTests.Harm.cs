using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Somebody who gives no rest, listens for what is not said, or is the mailbox itself; and a line that is away for a moment or slow, which must not be taken for any of that. </summary>
internal static partial class AnimsPairTests
{
    private static void Harm(T t)
    {
        var asks = PairLive.AskEvery;
        PairLive.AskEvery = TimeSpan.FromMilliseconds(1);
        try
        {
            GivesNoRest(t);
            Listens(t);
            HoldsStay(t);
            KeepsBack(t);
            SlowLine(t);
        }
        finally
        {
            PairLive.AskEvery = asks;
        }
    }

    /// <summary> Asks, takes it back after a moment and asks again. </summary>
    private static void GivesNoRest(T t)
    {
        (int Asked, List<AnimEnding> Told, Stage Stage) Again(double seconds, Action<Stage>? each = null)
        {
            var stage = new Stage();
            for (var from = stage.Now; stage.Now - from < seconds * 1000.0;)
            {
                each?.Invoke(stage);
                var shown = stage.M.Toasts;
                stage.A.Ask(Mira, Dance("Hug"));
                stage.Run(12_000, () => stage.M.Toasts > shown || !stage.A.Anims.Asking);
                stage.Run(1000);
                stage.A.Anims.TakeBack();
                stage.Run(200);
            }

            return (stage.M.Toasts, stage.A.Endings, stage);
        }

        var (asked, told, stage) = Again(600);
        t.Check($"no rest: asked and taken back again and again for ten minutes puts {asked} questions up, each after twice as long as the one before, and whoever asks is told ({told.LastOrDefault()})",
            asked is >= 5 and <= 8 && told.Count > 0 && told.All(e => e == AnimEnding.Later));

        // Whoever begins anew each time is another one to nobody.
        var fresh = Again(300, s =>
        {
            s.A.Start();
            s.Run(100);
        });
        t.Check($"no rest: nor does it help to begin their Entwine anew each time ({fresh.Asked} in five minutes)", fresh.Asked is >= 4 and <= 7);

        // Once there is time for it they are asked, and a yes forgets it all.
        stage.Run(601_000);
        stage.A.Endings.Clear();
        var yes = stage.Together(Dance("Hug"));
        stage.M.Anims.Stop();
        var shown = stage.M.Toasts;
        stage.Run(300);
        stage.A.Ask(Mira, Dance("Hug"));
        t.Check("no rest: after the wait they are asked as before, and a yes forgets it all", yes && stage.Run(6000, () => stage.M.Toasts > shown));
    }

    /// <summary> Asks for one for adults right after another question, to hear what the user's switch says without the user seeing anything of it. </summary>
    private static void Listens(T t)
    {
        (double Told, int Asked, string Said) Hears(bool may, bool plays)
        {
            var stage = new Stage();
            var (a, m) = (stage.A, stage.M);
            if (plays && stage.Together(Dance("Hug")))
                stage.Run(5000);
            var number = m.Toasts;
            a.Ask(Mira, plays ? Dance("Bed", adult: true) : Dance("Hug"));
            stage.Run(3000, () => m.Toasts > number);
            stage.Run(300);
            a.Anims.TakeBack();
            stage.Run(300);
            number = m.Toasts;
            m.May = may;
            a.Ask(Mira, Dance("Bed", adult: true));
            var from = stage.Now;
            stage.Run(9000, () => a.Endings.Count > 0 || m.Toasts > number);
            return ((stage.Now - from) / 1000.0, m.Toasts - number, string.Join(" ", a.Endings));
        }

        foreach (var plays in new[] { false, true })
        {
            var (on, off) = (Hears(true, plays), Hears(false, plays));
            t.Check($"listens{(plays ? ", while an everyday one plays" : string.Empty)}: asked too soon after another question nobody hears how adult content is set: with it on the user is asked after {on.Told:F1} s, and only then, after {off.Told:F1} s, a refusal goes out with it off ({off.Said})",
                on is { Asked: 1, Said: "", Told: > 3.5 and < 5.5 } && off is { Asked: 0, Said: "Cannot", Told: > 3.5 and < 5.8 });
        }
    }

    /// <summary> Mira holds Aria, and Brio asks anew ten times a second. </summary>
    private static void HoldsStay(T t)
    {
        var stage = new Stage();
        stage.B.Off = true;
        stage.M.Live.Did(new LiveOut(1, true, ActKind.Hold, Aria, "Left side of the waist", default, 0f, default, default, true));
        var (heard, number, ends, seen, least) = (new List<LiveIn>(), (ushort)100, 0, 0, 50.0);
        var (live, record) = (stage.M.Line.Live, new byte[AnimWire.Bytes]);
        for (var step = 0; step < 40 * 20; step++)
        {
            if (step % 2 == 0)
            {
                AnimWire.Write(record, new AnimShared(0, ++number, 1, 77, Beat: new AnimBeat(0, 0, 1f)), 0);
                PlantLive(stage, stage.MiraBrio, Brio, stage.Now + step, record);
            }

            stage.Run(50);
            heard.Clear();
            stage.A.Live.Take(heard);
            seen += heard.Count;
            ends += heard.Count(one => one.Ended);
            least = Math.Min(least, stage.M.Live.Budget);
        }

        t.Check($"no rest: whoever asks anew ten times a second for 40 s does not make the user's hold on somebody else drop ({ends} times), and leaves {least:F0} of 50 boxes to write; {(stage.M.Line.Live - live) / 40.0:F1} a second go out",
            ends == 0 && seen > 0 && least > 25);
    }

    private static void PlantLive(Stage stage, byte[] secret, string from, long time, byte[] record)
    {
        var address = PairCrypto.LiveAddress(secret, from);
        var plain = new byte[PairCrypto.LiveBytes];
        BinaryPrimitives.WriteUInt64LittleEndian(plain, 9);
        BinaryPrimitives.WriteInt64LittleEndian(plain.AsSpan(8), time);
        plain[16] = 1;
        record.CopyTo(plain, 17);
        stage.Box.Plant(MailKind.Live, address, PairCrypto.SealLive(secret, from, address, plain));
    }

    /// <summary> A mailbox that gives each of a pair's boxes on a little later than the last, and calls it new. </summary>
    private static void KeepsBack(T t)
    {
        var stage = new Stage();
        var on = stage.Together(Dance("Hug"));
        var from = stage.Now;
        stage.A.Line.Fate = kind => [kind == MailKind.Live ? Math.Min((long)((stage.Now - from) * 0.95), 55_000) : 0];
        stage.Run(40_000, () => stage.M.Anims.Duet == null);
        stage.A.Anims.Stop();
        stage.A.Sight.Clear();
        var stopped = stage.Now;
        stage.Run(60_000, () => stage.M.Anims.Duet == null);
        t.Check($"mailbox: one that keeps the boxes back and calls them new does not keep it on for longer than {(stage.Now - stopped) / 1000.0:F1} s after they stopped", on && stage.M.Anims.Duet == null && stage.Now - stopped < 3500);

        // A clock on the wall that is put right is no such thing: after a while they are heard again.
        var clock = new Stage();
        clock.Together(Dance("Hug"));
        clock.A.Wall -= 4500;
        clock.Run(4600);
        var away = clock.M.Anims.Duet == null;
        clock.Run(160_000);
        t.Check("mailbox: and a clock that is put back by some seconds ends it once, but is no reason not to hear them any more", away && clock.Together(Dance("Dance")));
    }

    /// <summary> Lines that are away for a moment, and one on which every word takes seconds. </summary>
    private static void SlowLine(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => m.Toasts == 1);
        a.Line.Down = true;
        var stood = !stage.Run(5000, () => m.Anims.Question == null);
        a.Line.Down = false;
        stage.Run(1000);
        m.Says = true;
        var plays = stage.Run(4000, () => a.Plays != 0 && a.Both(m));
        t.Check("a slow line: away for 5 s while they are asked, the question stays where it is, and their yes begins it on both", stood && m.Toasts == 1 && plays);

        // His line is away again just as she says yes: she does not wait alone for good, and nobody is said to have stopped.
        stage = new Stage();
        (a, m) = (stage.A, stage.M);
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => m.Toasts == 1);
        a.Line.Down = true;
        stage.Run(3500);
        m.Says = true;
        stage.Run(100);
        var began = m.Anims.Duet != null;
        a.Line.Down = false;
        t.Check("a slow line: a yes after 3 s without a word is still one", began && stage.Run(4000, () => a.Plays != 0 && a.Both(m)) && a.Endings.Count + m.Endings.Count == 0);

        // Every box of hers takes 4 s to get there: for him nothing is heard, and he asks and asks.
        stage = new Stage();
        (a, m) = (stage.A, stage.M);
        a.Ask(Mira, Dance("Hug"));
        stage.Run(3000, () => m.Toasts == 1);
        m.Line.Fate = kind => kind == MailKind.Live ? [] : [0];
        m.Says = true;
        stage.Run(500, () => m.Anims.Duet != null);
        var from = stage.Now;
        stage.Run(8000);
        var waits = m.Anims.Duet != null;
        stage.Run(6000, () => m.Endings.Count > 0);
        t.Check($"a slow line: while they still ask for it they have not heard the yes, which is no stop: it is over after {(stage.Now - from) / 1000.0:F0} s, for want of an answer ({string.Join(" ", m.Endings)})",
            waits && m.Endings is [AnimEnding.Silent] && stage.Now - from is > 9_500 and < 11_500);
    }
}
