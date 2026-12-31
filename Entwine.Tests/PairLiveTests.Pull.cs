using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Clothes;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> A pull at a pair's clothes through live boxes: to that one pair alone, once, never late, and the answer back. </summary>
internal static partial class PairLiveTests
{
    private static void Pulls(T t)
    {
        var scene = new Scene();
        List<PullIn> Heard(PairLive who, double after = 300)
        {
            for (var passed = 0.0; passed < after; passed += 50)
            {
                scene.Clock.Pass(50);
                foreach (var one in new[] { scene.A, scene.M, scene.B })
                    one.WriteAsync(default).Wait();
            }

            scene.Clock.Pass(1100);
            who.ReadAsync(default).Wait();
            var got = new List<PullIn>();
            who.TakePulls(got);
            return got;
        }

        Heard(scene.M);
        var said = scene.A.SayPull(Mira, 7, Piece.Bottom, off: true);
        var (mira, brio) = (Heard(scene.M), Heard(scene.B));
        t.Check($"a pull: the one pulled at hears it, with what and which way, and nobody else does ({string.Join("; ", mira)}; {brio.Count})", said && mira is [{ From: Aria, Number: 7, Piece: Piece.Bottom, Off: true, Answer: PullAnswer.None }] && brio.Count == 0);
        t.Check("a pull: read again it is not a second one", Heard(scene.M).Count == 0);

        scene.M.SayPullAnswer(Aria, 7, PullAnswer.Heard);
        var asked = Heard(scene.A);
        scene.M.SayPullAnswer(Aria, 7, PullAnswer.Done);
        var done = Heard(scene.A);
        t.Check($"a pull: the answers come back, each once ({string.Join("; ", asked)} / {string.Join("; ", done)})", asked is [{ From: Mira, Number: 7, Answer: PullAnswer.Heard }] && done is [{ From: Mira, Number: 7, Answer: PullAnswer.Done }] && Heard(scene.A).Count == 0 && Heard(scene.B).Count == 0);

        // Written, but only read long after: that moment is over.
        scene.A.SayPull(Mira, 8, Piece.Top, off: true);
        scene.Clock.Pass(300);
        scene.A.WriteAsync(default).Wait();
        scene.Clock.Pass(PullWire.Fresh + 500);
        scene.M.ReadAsync(default).Wait();
        var late = new List<PullIn>();
        scene.M.TakePulls(late);
        t.Check($"a pull: one that took over {PullWire.Fresh / 1000} s to get there is left ({late.Count})", late.Count == 0);

        // After its time it is in no box any more.
        var before = scene.Box.LivePuts;
        for (var s = 0; s < 20; s++)
        {
            scene.Clock.Pass(1000);
            scene.A.WriteAsync(default).Wait();
        }

        t.Check($"a pull: and it is not said on and on ({scene.Box.LivePuts - before} boxes in 20 s)", scene.Box.LivePuts - before <= 2);

        // Somebody with whom nothing for adults happens is never told, nor answered.
        scene.A.Update(Aria, scene.DeviceA, [Link(Mira, scene.AriaMira), Link(Brio, scene.AriaBrio)], [Link(Mira, scene.AriaMira), Link(Brio, scene.AriaBrio)], Everyone, everyday: new HashSet<string> { Brio });
        var refused = !scene.A.SayPull(Brio, 9, Piece.Top, off: true);
        scene.A.SayPullAnswer(Brio, 3, PullAnswer.Done);
        t.Check("a pull: none goes to somebody with whom nothing for adults happens, and no answer either", refused && Heard(scene.B).Count == 0);

        // Other kinds of record are none of these, and the other way round.
        var record = new byte[PullWire.Bytes];
        PullWire.Write(record, new PullSaid(9, Piece.Top, true, 10, 0, PullAnswer.None));
        t.Check("a pull: no other reader takes it for its own, and it takes no other for one", !IntimateWire.TryRead(record, out _, out _, out _) && !LineUpWire.TryRead(record, out _) && !PullWire.TryRead(EdgeRecord(), out _) && !PullWire.TryRead(LineUpRecord(), out _) && !PullWire.TryRead(PressRecord(), out _));

        // What a pair may do goes with the setup, and a setup from before says nothing of it.
        var setup = CharacterSetup.CreateDefault("Aria Vale");
        setup.Sanitize();
        setup.Clothes.On = true;
        var plain = ShareCode.EncodeFor(setup, PairClose.All, PairCum.Anywhere);
        var with = ShareCode.EncodeFor(setup, PairClose.All, PairCum.Anywhere, loose: Loose.TopOff);
        ShareCode.TryDecode(plain, out var none, out _);
        ShareCode.TryDecode(with, out var top, out _);
        setup.Clothes.On = false;
        t.Check($"a pull: a setup without any of it is the very code it was before ({none.Loose}, {top.Loose})", none.Loose == 0 && top.Loose == (int)Loose.TopOff && plain == ShareCode.EncodeFor(setup, PairClose.All, PairCum.Anywhere) && plain != with);
        none.Loose = 255;
        none.Sanitize();
        t.Check($"a pull: what no Entwine writes there is cut off ({none.Loose})", none.Loose is >= 0 and <= (int)Loose.All);
    }
}
