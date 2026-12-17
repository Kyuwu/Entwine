using System.Collections.Generic;
using Entwine.Cum;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Cum news through live boxes: a shot, a clean, and news that waited too long. </summary>
internal static partial class PairLiveTests
{
    public static void RunCum(T t)
    {
        var scene = new Scene();
        // Long enough for a reader that found nothing new last time to ask again.
        List<CumIn> Heard(PairLive who)
        {
            scene.Clock.Pass(PairLive.AskEvery.TotalMilliseconds + 100);
            who.ReadAsync(default).Wait();
            var got = new List<CumIn>();
            who.TakeCum(got);
            return got;
        }

        scene.A.SayCum(new CumNews(1, 0, 42, CumWhat.Shot, 0));
        scene.Clock.Pass(100);
        scene.A.WriteAsync(default).Wait();
        var mira = Heard(scene.M);
        var brio = Heard(scene.B);
        t.Check($"cum news: a shot goes to every pair in sight, with its seed and how long ago it was ({mira.Count} and {brio.Count})",
            mira.Count == 1 && brio.Count == 1 && mira[0] is { From: Aria, Shot: true, Clean: false, News.Seed: 42, News.What: CumWhat.Shot } && mira[0].Age >= 100 && mira[0].Age < 2500);

        scene.A.WriteAsync(default).Wait();
        t.Check("cum news: read again, the same shot is not new", Heard(scene.M).Count == 0);

        scene.A.SayCum(new CumNews(1, 900, 42, CumWhat.Shot, 1));
        scene.Clock.Pass(100);
        scene.A.WriteAsync(default).Wait();
        mira = Heard(scene.M);
        t.Check("cum news: a clean is heard as a clean, not as the shot again", mira.Count == 1 && mira[0] is { Shot: false, Clean: true });

        scene.A.SayCum(new CumNews(2, 3500, 9, CumWhat.Shot, 1));
        scene.Clock.Pass(100);
        scene.A.WriteAsync(default).Wait();
        mira = Heard(scene.M);
        t.Check($"cum news: a shot that happened long ago says so, for the cum to leave it out ({(mira.Count > 0 ? mira[0].Age : -1)} ms)",
            mira.Count == 1 && mira[0].Shot && mira[0].Age > CumWire.Fresh);

        scene.A.SayCum(new CumNews(3, 0, 11, CumWhat.PushVagina, 1));
        scene.Clock.Pass(CumWire.Fresh + 500);
        scene.A.WriteAsync(default).Wait();
        t.Check("cum news: news not written within 3 s is dropped, never sent late", Heard(scene.M).Count == 0);

        var fresh = new Scene();
        fresh.A.SayCum(new CumNews(5, 0, 1, CumWhat.Shot, 7));
        fresh.Clock.Pass(100);
        fresh.A.WriteAsync(default).Wait();
        fresh.Clock.Pass(300);
        fresh.M.ReadAsync(default).Wait();
        var first = new List<CumIn>();
        fresh.M.TakeCum(first);
        t.Check("cum news: the first record heard from a pair plays its shot but takes its clean count as it stands", first.Count == 1 && first[0] is { Shot: true, Clean: false });

        // News after news, written as fast as it comes (no gap between writes): it keeps to the pairing budget and never runs it dry.
        var gap = PairLive.NewGap;
        PairLive.NewGap = System.TimeSpan.FromMilliseconds(1);
        try
        {
            var busy = new Scene();
            var least = double.MaxValue;
            for (var k = 0; k < 200; k++)
            {
                busy.A.SayCum(new CumNews((byte)(k % 250 + 1), 0, 1, CumWhat.Shot, 0));
                busy.Clock.Pass(20);
                busy.A.WriteAsync(default).Wait();
                least = System.Math.Min(least, busy.A.Budget);
            }

            t.Check($"cum news: told fifty times a second for 4 s, it keeps to the pairing budget (least left {least:F1})", least >= 3);
        }
        finally
        {
            PairLive.NewGap = gap;
        }
    }
}
