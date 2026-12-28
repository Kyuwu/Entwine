using System;
using Entwine.Pairing;

namespace Entwine.Tests;

internal static partial class AnimsPairTests
{
    internal static void RunGoesFrom(T t) => GoesFrom(t);

    /// <summary> Two stood still outside and one of them picked a place: that screen says where both go on from, and the other one's clock is there at once, whoever led before. </summary>
    private static void GoesFrom(T t)
    {
        var stage = new Stage();
        var (a, m) = (stage.A, stage.M);
        var began = stage.Together(Dance("Hug"));
        stage.Run(3000);

        // How far the clocks of the two screens are apart, each read on its own computer.
        double Beats() => Math.Abs(a.Anims.Beat.Where(a.Now) - m.Anims.Beat.Where(m.Now));
        var (before, was) = (Beats(), m.Anims.Beat.Where(m.Now));

        // Whoever did not ask says it: theirs counts.
        m.Anims.GoesFrom(0.25);
        m.Clock = 0.25;
        var atOnce = Math.Abs(m.Anims.Beat.Where(m.Now) - 0.25) < 0.001;
        stage.Run(1500);
        var (first, there) = (Beats(), a.Anims.Beat.Where(a.Now));
        t.Check($"goes on from: both played {was:F1} s in, {before * 1000:F0} ms apart; one says they go on from 0.25 s and has that at once, and 1.5 s later the other one's clock is there as well ({there:F2} s, {first * 1000:F0} ms apart)",
            began && before < 0.08 && was > 2.0 && atOnce && first < 0.08 && there is > 1.5 and < 2.0);

        // Said again by the same one, who leads already: it is news all the same. Then by the other one.
        m.Anims.GoesFrom(4.0);
        m.Clock = 4.0;
        stage.Run(1500);
        var (again, thereAgain) = (Beats(), a.Anims.Beat.Where(a.Now));
        a.Anims.GoesFrom(1.0);
        a.Clock = 1.0;
        stage.Run(1500);
        var (other, thereOther) = (Beats(), m.Anims.Beat.Where(m.Now));
        t.Check($"goes on from: said once more by the one who leads already it is heard again ({thereAgain:F2} s, {again * 1000:F0} ms apart), and said by the other one it is theirs ({thereOther:F2} s, {other * 1000:F0} ms apart); the pace stays as it was ({a.Anims.Beat.Speed:F2}, {m.Anims.Beat.Speed:F2})",
            again < 0.08 && thereAgain is > 5.2 and < 5.8 && other < 0.08 && thereOther is > 2.2 and < 2.8 && a.Anims.Beat.Speed == m.Anims.Beat.Speed && a.Anims.Duet != null && m.Anims.Duet != null);

        // With nothing played, or to a moment that is none: nothing.
        var idle = new Stage();
        idle.A.Anims.GoesFrom(3.0);
        var beat = m.Anims.Beat;
        m.Anims.GoesFrom(double.NaN);
        t.Check("goes on from: with nothing played nothing is said, and a moment that is none is not gone to", idle.A.Anims.Duet == null && idle.A.Anims.Beat == default && m.Anims.Beat == beat);
    }
}
