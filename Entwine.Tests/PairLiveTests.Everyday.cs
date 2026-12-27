using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Light pairs with whom nothing for adults goes: none of it is in the box they get, looked at as a changed Entwine would, that shows whatever it finds. </summary>
internal static partial class PairLiveTests
{
    private static void Everyday(T t)
    {
        var scene = new Scene();
        void Meet(bool everyday) => scene.A.Update(Aria, scene.DeviceA, [Link(Mira, scene.AriaMira), Link(Brio, scene.AriaBrio)], [Link(Mira, scene.AriaMira), Link(Brio, scene.AriaBrio)], Everyone,
            everyday: everyday ? new HashSet<string> { Brio } : null);

        // The records in the box that lies there for somebody: 17 bytes come first, then 30 each, the first four a number and the fifth what it is.
        List<byte[]> In(byte[] secret)
        {
            var address = PairCrypto.LiveAddress(secret, Aria);
            if (scene.Box.Peek(MailKind.Live, address) is not { } data || !PairCrypto.TryOpenLive(secret, Aria, address, data, out var plain))
                return [];
            return [.. Enumerable.Range(0, 10).Select(i => plain.AsSpan(17 + i * 30, 30).ToArray()).Where(record => record.Any(b => b != 0))];
        }

        void Write(double after = 1200)
        {
            scene.Clock.Pass(after);
            scene.A.WriteAsync(default).Wait();
        }

        bool Says(byte[] secret, string place) => In(secret).Any(record => BitConverter.ToUInt32(record, 10) == PairCrypto.PlaceTag(place));

        Meet(everyday: true);
        scene.A.Did(new LiveOut(1, true, ActKind.Hold, Mira, "Left shoulder", Vector2.Zero, 1f, Vector2.Zero, Vector3.Zero, true, 0));
        Write();
        t.Check("everyday: a hand on a shoulder is told to a friend and to a stranger", Says(scene.AriaMira, "Left shoulder") && Says(scene.AriaBrio, "Left shoulder"));

        scene.A.HoldOn(1, true, Vector2.Zero, Vector3.Zero, "Left chest", adult: true);
        Write();
        t.Check("everyday: gone on to a place for adults, the friend hears where and in the stranger's box there is nothing of it", Says(scene.AriaMira, "Left chest") && In(scene.AriaBrio).Count == 0);
        scene.A.HoldOn(1, true, Vector2.Zero, Vector3.Zero, "Left shoulder", adult: false);
        Write();
        t.Check("everyday: back on the shoulder, both hear of it", Says(scene.AriaMira, "Left shoulder") && Says(scene.AriaBrio, "Left shoulder"));
        scene.A.LetGo(1, true);
        Write();

        scene.A.Did(new LiveOut(2, true, ActKind.Hold, Mira, "Left chest", Vector2.Zero, 1f, Vector2.Zero, Vector3.Zero, true, 0, Adult: true));
        scene.A.Did(new LiveOut(3, false, ActKind.Hold, Brio, "Right chest", Vector2.Zero, 1f, Vector2.Zero, Vector3.Zero, true, 0, Adult: true));
        scene.A.SayCum(new CumNews(1, 0, 42, CumWhat.Shot, 0));
        Write(300);
        t.Check($"everyday: hands on places for adults, on others or on themself, and cum are in the friend's box ({In(scene.AriaMira).Count} records) and nowhere in the stranger's ({In(scene.AriaBrio).Count})",
            In(scene.AriaMira).Count >= 3 && In(scene.AriaBrio).Count == 0);

        Meet(everyday: false);
        Write();
        t.Check("everyday: with both agreed they get it", Says(scene.AriaBrio, "Left chest") && Says(scene.AriaBrio, "Right chest"));
        Meet(everyday: true);
        Write(PairLive.WatcherGap.TotalMilliseconds + 50);
        t.Check($"everyday: and with that taken back it is out of their box within {PairLive.WatcherGap.TotalSeconds:0.#} s", In(scene.AriaBrio).Count == 0 && Says(scene.AriaMira, "Left chest"));

        scene.A.LetGo(2, true);
        scene.A.LetGo(3, false);
        Meet(everyday: false);
        scene.A.SayLineUp(Brio, new LineUpShared(4, true, new LineUpOffset(0.1f, 0f, 0f, 0f), true), true);
        Write();
        bool LinesUp() => In(scene.AriaBrio).Any(record => record[4] == LineUpWire.Kind);
        var before = LinesUp();
        Meet(everyday: true);
        Write();
        t.Check("everyday: a line-up that was on is out of their box too once that is taken back", before && !LinesUp());
    }
}
