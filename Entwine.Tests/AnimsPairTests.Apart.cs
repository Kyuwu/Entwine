using System;
using System.Linq;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> How the two are set apart by hand (Adjust), over the mailbox: whose counts, on both screens, and beside a build that knows nothing of it. </summary>
internal static partial class AnimsPairTests
{
    private static readonly LineUpOffset Near = new(0.05f, -0.123f, 0.07f, -25.3f);

    private static void Apart(T t)
    {
        ApartRecord(t);
        var asks = PairLive.AskEvery;
        PairLive.AskEvery = TimeSpan.FromMilliseconds(1);
        try
        {
            ApartOnBoth(t);
            ApartOlder(t);
        }
        finally
        {
            PairLive.AskEvery = asks;
        }
    }

    private static void ApartRecord(T t)
    {
        // As far as each goes, and at every step of the turn.
        var most = 0f;
        foreach (var set in Enumerable.Range(-1799, 3600).Select(turn => Near with { Turn = turn / 10f })
                     .Concat([default, new(1f, 0f, 0.5f, 180f), new(-1f, 0f, -0.5f, -179.9f), new(0f, 1f, 0f, 0f), new(0f, -1f, 0f, 90f), new(0.001f, -0.001f, 0.001f, 0.1f)]))
        {
            var fine = AnimWire.TryRead(Written(Full with { Apart = set }, 5200), 900_000, out var back) && back with { Beat = default, Apart = null } == Full with { Beat = default };
            most = MathF.Max(most, fine && back.Apart is { } apart && apart.Near(set) ? System.Numerics.Vector3.Distance(apart.Local, set.Local) + MathF.Abs(LineUpOffset.Wrap(apart.Turn - set.Turn)) : 1f);
        }

        t.Check($"apart record: how the two are set apart comes back at every step, and all the rest beside it ({most:F6} out)", most < 1e-4f);
        t.Check("apart record: nothing set is said too, and one from before says nothing", AnimWire.TryRead(Written(Full with { Apart = LineUpOffset.Zero }, 0), 0, out var zero) && zero.Apart == LineUpOffset.Zero && AnimWire.TryRead(Written(Full, 0), 0, out var before) && before.Apart == null);

        // The builds from before look at the lowest three bits of byte 6 and at nothing after byte 24.
        var (with, without) = (Written(Full with { Apart = Near }, 0), Written(Full, 0));
        with[6] &= 7;
        with.AsSpan(25).Clear();
        t.Check("apart record: for a build from before it is the same record as ever", with.SequenceEqual(without));

        bool Refused(int from, ulong value, int bits)
        {
            var record = Written(Full with { Apart = Near }, 0);
            var all = (ulong)(record[6] >> 4) | (ulong)BitConverter.ToUInt32(record, 25) << 4 | (ulong)record[29] << 36;
            all = all & ~(((1UL << bits) - 1) << from) | value << from;
            record[6] = (byte)(record[6] & 15 | (byte)((all & 15) << 4));
            BitConverter.GetBytes((uint)(all >> 4)).CopyTo(record, 25);
            record[29] = (byte)(all >> 36);
            return !AnimWire.TryRead(record, 0, out _);
        }

        t.Check("apart record: a number that nobody writes is refused, and a metre each of two ways is one metre",
            Refused(0, 2001, 11) && Refused(11, 2047, 11) && Refused(22, 1001, 10) && Refused(32, 3600, 12) && !Refused(0, 2000, 11) && !Refused(32, 3599, 12)
            && AnimWire.TryRead(Written(Full with { Apart = new LineUpOffset(9f, 9f, 9f, 0f) }, 0), 0, out var far) && far.Apart is { } held && MathF.Abs(held.Forward - 0.707f) < 0.001f && MathF.Abs(held.Right - 0.707f) < 0.001f && held.Up == 0.5f);
    }

    private static void ApartOnBoth(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        bool Both(LineUpOffset set) => a.Anims.Apart.Near(set) && m.Anims.Apart.Near(set);

        // Kept from the last time by whoever chose it: there on both screens before it begins.
        m.Says = true;
        a.Ask(Mira, Dance("Hug"), Near);
        var began = stage.Run(4000, () => a.Anims.Duet != null && m.Anims.Duet != null);
        m.Says = null;
        t.Check($"apart: it begins as whoever chose it has the two, on both screens ({a.Anims.Beat.Where(a.Now):F2} s in), and each knows that the other shows it", began && Both(Near) && a.Anims.Beat.Where(a.Now) < 0.0 && a.Anims.ApartShared && m.Anims.ApartShared);

        stage.Run(2000);
        var (clock, live) = (m.Clock, m.Line.Live);
        var set = new LineUpOffset(-0.2f, 0.01f, 0f, 90f);
        m.Anims.SetApart(set);
        var quick = stage.Run(1000, () => Both(set));
        stage.Run(500);
        t.Check($"apart: set by the other one it is theirs on both, and the clock goes on ({stage.Apart * 1000:F0} ms apart)", quick && a.Both(m) && m.Clock - clock is > 0 and < 2 && stage.Apart < 0.05 && m.Line.Live - live <= 4);

        a.Anims.SetApart(Near);
        m.Anims.SetApart(set with { Up = 0.1f });
        stage.Run(1500);
        t.Check("apart: set on both at once one of the two counts, the same on both", Both(Near) || Both(set with { Up = 0.1f }));

        // The arrows held down: told as it goes.
        live = a.Line.Live;
        var step = 0;
        stage.Run(3000, () =>
        {
            a.Anims.SetApart(default(LineUpOffset) with { Forward = ++step * 0.01f });
            return false;
        });
        var often = (a.Line.Live - live) / 3.0;
        stage.Run(600);
        t.Check($"apart: an arrow held for three seconds takes {often:F1} boxes a second, and both are at its end", often < 4.5 && Both(new LineUpOffset(0.6f, 0f, 0f, 0f)));

        a.Anims.Swap();
        stage.Run(600);
        t.Check("apart: a swap leaves the second as far from the first", Both(new LineUpOffset(0.6f, 0f, 0f, 0f)) && a.Both(m) && a.Anims.Duet!.Mine == 1);

        // While he asks for another one for adults, she sets the one that plays another way, and so does he: hers comes at once, his with her answer.
        a.Ask(Mira, Dance("Another", adult: true), Near);
        stage.Run(2000, () => m.Toasts == 2);
        m.Anims.SetApart(set);
        var hers = stage.Run(1500, () => Both(set));
        a.Anims.SetApart(set with { Forward = 0f });
        stage.Run(1000);
        var waits = m.Anims.Apart.Near(set) && a.Anims.Apart.Near(set with { Forward = 0f });
        m.Says = false;
        stage.Run(1500);
        m.Says = null;
        t.Check("apart: what is said beside a question is of the one that is asked for, so the one that plays stays as it is there, and is told once she said no", hers && waits && Both(set with { Forward = 0f }) && a.Anims.Duet != null);

        // The next one, by the other one, who has nothing kept for it.
        var number = a.Plays;
        a.Says = true;
        m.Ask(Aria, Dance("Dance"));
        stage.Run(4000, () => a.Plays != number && a.Plays == m.Plays);
        t.Check("apart: the next animation begins as the one who chose it has the two: here as it is made", a.Plays != number && Both(default));
        a.Anims.Stop();
        a.Anims.SetApart(Near);
        stage.Run(500);
        t.Check("apart: with nothing on there is nothing to set", m.Anims.Duet == null && a.Anims.Apart == default);
    }

    /// <summary> A pair on the first build that plays together: it says nothing of how the two are set apart, and skips what it is told. </summary>
    private static void ApartOlder(T t)
    {
        foreach (var older in new[] { "the pair", "the user" })
        {
            var stage = new Stage();
            var (a, m) = (stage.A, stage.M);
            (older == "the pair" ? m : a).BeforeApart = true;
            var now = older == "the pair" ? a : m;
            m.Says = true;
            a.Ask(Mira, Dance("Hug"), older == "the pair" ? Near : default);
            var plays = stage.Run(4000, () => a.Plays != 0 && a.Plays == m.Plays && a.Both(m));
            var begins = now.Anims.Apart.Near(older == "the pair" ? Near : default);
            now.Anims.SetApart(Near with { Up = 0.2f });
            stage.Run(1000);
            var other = now == a ? m : a;
            other.Wish = 0.6f;
            stage.Run(500);
            other.Anims.Swap();
            stage.Run(3000);
            t.Check($"apart: where {older} has a build from before the animation plays all the same, with its pace and swaps, and what is set stays on the one screen that shows it",
                plays && begins && a.Both(m) && a.Anims.Duet!.Mine == 1 && MathF.Abs(now.Anims.Beat.Speed - 0.6f) < 0.006f && stage.Apart < 0.05 && now.Anims.Apart.Near(Near with { Up = 0.2f }) && !now.Anims.ApartShared && now.Endings.Count == 0);
        }
    }
}
