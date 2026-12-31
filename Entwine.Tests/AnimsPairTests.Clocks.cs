using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Entwine.Pairing;
using Entwine.Relay;

namespace Entwine.Tests;

/// <summary> Two whose computers' clocks are minutes apart: what they do live was believed by neither, so a question came to nothing without a word (a user's log of 2026-12-30). </summary>
internal static partial class AnimsPairTests
{
    private const long Behind = -3 * 60_000;

    private static void Clocks(T t)
    {
        ClockAlone(t);
        ClocksApart(t);
        ClocksThroughTheServer(t);
    }

    private static void ClockAlone(T t)
    {
        long tick = 500, real = 1_800_000_000_000, off = Behind;
        MailClock Made() => new(() => tick, () => real + off);
        DateTimeOffset At(long time) => DateTimeOffset.FromUnixTimeMilliseconds(time);
        void Pass(long time) => (tick, real) = (tick + time, real + time);

        var clock = Made();
        var before = clock.Now - real;
        clock.Heard(At(real));
        var after = clock.Now - real;
        Pass(60_000);
        t.Check($"clock: 3 minutes behind, it goes by the mailbox's time once that was heard ({before} ms, then {after} ms off), and says how far off it is", before == Behind && after == 0 && clock.Now == real && clock.Off == Behind);

        off = 0;
        var jump = clock.Now - real;
        clock.Heard(At(real));
        t.Check("clock: set right meanwhile it makes no jump", jump == 0 && clock.Now == real);

        off = 12_000;
        var near = Made();
        near.Heard(At(real));
        t.Check("clock: a few seconds off it stays the computer's own, as an Entwine from before has it", near.Now - real == off && near.Off == 0);

        var (last, back) = (near.Now, false);
        for (var i = 0; i < 200; i++)
        {
            Pass(700);
            near.Heard(At(real - real % 1000 - i % 5 * 1000));
            (last, back) = (near.Now, back || near.Now <= last);
        }

        t.Check("clock: answers that take a while never put it back", !back);

        off = Behind;
        var (lied, silent) = (Made(), Made());
        lied.Heard(At(real - 3 * MailClock.Far));
        silent.Heard(null);
        t.Check("clock: a mailbox that is days off, or says no time, is not followed", lied.Now - real == Behind && silent.Now - real == Behind && lied.Off == 0);
    }

    private static void ClocksApart(T t)
    {
        var stage = new Stage();
        stage.A.Wall = Behind;
        stage.M.Says = true;
        var asked = stage.A.Ask(Mira, Dance("Floor"));
        stage.Run(12_000);
        t.Check($"clocks apart: without the mailbox's time the question comes to nothing, as in the log ({string.Join(", ", stage.A.Endings)}, asked {stage.M.Toasts} times)",
            asked && stage.A.Endings.SequenceEqual([AnimEnding.Silent]) && stage.M.Toasts == 0);

        var mended = new Stage();
        var a = mended.A;
        a.Wall = Behind;
        var clock = new MailClock(() => a.Now, () => mended.Now + a.Wall);
        clock.Heard(DateTimeOffset.FromUnixTimeMilliseconds(mended.Now));
        a.Live = new PairLive(a.Line, () => a.Now, () => clock.Now);
        mended.Run(200);
        t.Check("clocks apart: with it the other one is asked, and both play", mended.Together(Dance("Floor")) && a.Endings.Count == 0 && mended.M.Toasts == 1);
    }

    /// <summary> The same through the real mailbox: it says the time in each answer. </summary>
    private static void ClocksThroughTheServer(T t)
    {
        var app = RelayApp.Build(["--urls", "http://127.0.0.1:0"]);
        app.StartAsync().Wait();
        try
        {
            HttpMailbox.TryParseAddress(app.Urls.First(), out var address);
            long Off() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Behind;
            var secret = RandomNumberGenerator.GetBytes(32);

            (AnimShared? Said, bool Apart, long Off) Heard(bool mended)
            {
                using var one = new HttpMailbox(address, "test", new MailClock(own: Off));
                using var two = new HttpMailbox(address, "test");
                one.HelloAsync(default).Wait();
                two.HelloAsync(default).Wait();
                var (a, m) = (new PairLive(one, wallClock: mended ? () => one.Clock.Now : Off), new PairLive(two, wallClock: () => two.Clock.Now));
                a.Update(Aria, new byte[32], [Pair(Mira, secret)], [Pair(Mira, secret)], [Aria, Mira]);
                m.Update(Mira, new byte[32], [Pair(Aria, secret)], [Pair(Aria, secret)], [Aria, Mira]);
                a.SayAnim(Mira, new AnimShared(0, 7, 1, 99, Beat: new AnimBeat(0, 0.0, 1f)), true);
                a.WriteAsync(default).Wait();
                m.ReadAsync(default).Wait();
                var came = new List<AnimIn>();
                m.TakeAnims(came);
                m.Look(Aria, out var look);
                return (came.FirstOrDefault().Said, look.ClocksApart, one.Clock.Off);
            }

            var (was, now) = (Heard(false), Heard(true));
            t.Check($"clocks, real server: 3 minutes behind, a question is not believed by the computer's own time, and heard by the mailbox's (it is {now.Off / 1000.0:F0} s off)",
                was is { Said: null, Apart: true } && now is { Said.Asks: 7, Apart: false } && Math.Abs(now.Off - Behind) < 3000);
        }
        finally
        {
            app.StopAsync().Wait();
        }
    }
}
