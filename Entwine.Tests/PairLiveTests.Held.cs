using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> What one holds, through live boxes: to whom it goes, how often, that it ends, and that it never takes a limb's place. </summary>
internal static partial class PairLiveTests
{
    public static void RunHeld(T t)
    {
        var scene = new Scene();
        List<HeldIn> Heard(PairLive who, double after = 1100)
        {
            scene.Clock.Pass(after);
            who.ReadAsync(default).Wait();
            var got = new List<HeldIn>();
            who.TakeHeld(got);
            return got;
        }

        var two = new HeldSaid(new HeldPart(HeldIs.Held, 2f, true, 0f, 0f), default, 1);
        List<string> toMira = [Mira];
        scene.A.SayHeld(toMira, two, true);
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        var (mira, brio) = (Heard(scene.M), Heard(scene.B));
        t.Check($"held news: it goes to who is to hear of it, and to nobody else ({mira.Count} and {brio.Count})",
            mira.Count == 1 && mira[0].From == Aria && mira[0].Said == two && mira[0].Age is >= 0 and < 3000 && !brio.Exists(static heard => !heard.Said.Nothing));

        var puts = scene.Box.LivePuts;
        for (var s = 0; s < 19; s++)
        {
            scene.A.SayHeld(toMira, two, false);
            scene.Clock.Pass(900);
            scene.A.WriteAsync(default).Wait();
        }

        var quiet = scene.Box.LivePuts - puts;
        for (var s = 0; s < 45; s++)
        {
            scene.A.SayHeld(toMira, two, false);
            scene.Clock.Pass(1000);
            scene.A.WriteAsync(default).Wait();
        }

        t.Check($"held news: with nothing new it is said again every 20 s and no more ({quiet} in 17 s, {scene.Box.LivePuts - puts} in a minute)", quiet == 0 && scene.Box.LivePuts - puts is 2 or 3);
        t.Check("held news: and that is heard", Heard(scene.M) is [{ From: Aria }]);

        List<string> both = [Mira, Brio];
        scene.A.SayHeld(both, two, false);
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        t.Check("held news: somebody who comes near later hears it at once", Heard(scene.B) is [{ From: Aria } late] && late.Said == two);

        scene.A.SayHeld(null, default, true);
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        (mira, brio) = (Heard(scene.M), Heard(scene.B));
        t.Check("held news: that it is over is said to both", mira is [{ Said.Nothing: true }] && brio is [{ Said.Nothing: true }]);
        void Quiet(int seconds)
        {
            for (var s = 0; s < seconds; s++)
            {
                scene.A.SayHeld(null, default, false);
                scene.Clock.Pass(1000);
                scene.A.WriteAsync(default).Wait();
            }
        }

        puts = scene.Box.LivePuts;
        Quiet(10);
        var more = scene.Box.LivePuts - puts;
        Quiet(40);
        t.Check($"held news: that is said a few times more, then nothing is written for it ({more} boxes in 10 s, {scene.Box.LivePuts - puts - more} in the 40 after)", more is >= 2 and <= 8 && scene.Box.LivePuts - puts == more);

        // Another box right behind the one that says it is over, before anybody has read.
        scene.A.SayHeld(toMira, two, true);
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        var held = Heard(scene.M) is [{ Said.Nothing: false }];
        scene.A.SayHeld(null, default, true);
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        scene.A.SayHeld(null, default, false);
        scene.A.SayCum(new CumNews(9, 0, 42, CumWhat.Shot, 0));
        scene.Clock.Pass(200);
        scene.A.WriteAsync(default).Wait();
        t.Check("held news: that it is over is in the next box as well", held && Heard(scene.M) is [{ Said.Nothing: true }]);
        Quiet(20);
        Heard(scene.M);

        // The mailbox does not answer as it ends: it is said for as long as it takes, also to one who was out of sight meanwhile.
        scene.A.SayHeld(both, two, true);
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        (mira, brio) = (Heard(scene.M), Heard(scene.B));
        var told = mira is [{ Said.Nothing: false }] && brio is [{ Said.Nothing: false }];
        scene.Box.Reachable = false;
        scene.A.SayHeld(null, default, true);
        for (var s = 0; s < 30; s++)
        {
            scene.Clock.Pass(1000);
            scene.A.SayHeld(null, default, false);
            scene.A.WriteAsync(default).Wait();
        }

        scene.Box.Reachable = true;
        for (var s = 0; s < 8; s++)
        {
            scene.Clock.Pass(1000);
            scene.A.SayHeld(null, default, false);
            scene.A.WriteAsync(default).Wait();
        }

        (mira, brio) = (Heard(scene.M), Heard(scene.B));
        t.Check($"held news: that it is over gets there after the mailbox was gone for half a minute ({told}; {string.Join(", ", mira)} | {string.Join(", ", brio)})", told && mira is [{ Said.Nothing: true }] && brio is [{ Said.Nothing: true }]);

        // Entwine began anew over there, and holds nothing now.
        scene.A.SayHeld(toMira, two, true);
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        Heard(scene.M);
        scene.A = new PairLive(scene.Box, scene.Clock.Read, scene.Clock.Read);
        scene.Meet();
        scene.A.SayCum(new CumNews(1, 0, 42, CumWhat.Shot, 0));
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        mira = Heard(scene.M);
        t.Check("held news: a pair whose Entwine began anew holds nothing", mira is [{ Said.Nothing: true }]);
    }
}
