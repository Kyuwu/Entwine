using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> The same two on a way where boxes are lost, late, doubled and overtake each other, with people who press whatever there is. </summary>
internal static partial class AnimsPairTests
{
    private static void Rough(T t)
    {
        var asks = PairLive.AskEvery;
        PairLive.AskEvery = TimeSpan.FromMilliseconds(1);
        try
        {
            var many = int.TryParse(Environment.GetEnvironmentVariable("ENTWINE_ANIM_ROUGH"), out var asked) ? asked : 40;
            var (agreed, uncalled, played, alone, wrong) = (0, 0, 0, 0.0, new List<string>());
            for (var seed = 1; seed <= many; seed++)
            {
                var (same, laid, both, longest, how) = OneRough(seed);
                agreed += same ? 1 : 0;
                uncalled += laid;
                played += both;
                alone = Math.Max(alone, longest);
                if (!same || laid > 0)
                    wrong.Add($"{seed}: {how}");
            }

            t.Check($"a rough way: {many} evenings of a minute with boxes lost, late, doubled and out of order: {played} animations played by both, and {uncalled} on a screen whose user never said yes or asked{string.Concat(wrong.Take(5).Select(w => "; " + w))}", uncalled == 0 && played > 3 * many);
            t.Check($"a rough way: once it is calm again both screens have the same one with the same pace, or neither has any ({agreed} of {many}{string.Concat(wrong.Take(5).Select(w => "; " + w))})", agreed == many);
            // Up to 5 s of that are of a computer that stood still, and its picture with it.
            t.Check($"a rough way: never did it play on for one alone for longer than {alone:F1} s", alone < 9.0);
        }
        finally
        {
            PairLive.AskEvery = asks;
        }
    }

    private static (bool Same, int Uncalled, int Both, double Alone, string How) OneRough(int seed)
    {
        var random = new Random(seed);
        var stage = new Stage(() => (ushort)random.Next(1, 65536));
        var (a, m) = (stage.A, stage.M);
        Func<MailKind, long[]?> fate = _ => random.Next(100) switch
        {
            < 8 => null,
            < 14 => [],
            < 20 => [random.Next(300), random.Next(2500)],
            _ => [random.Next(random.Next(10) == 0 ? 900 : 120)],
        };
        (a.Line.Fate, m.Line.Fate) = (fate, fate);

        var (both, last, alone, longest) = (0, (ushort)0, 0.0, 0.0);
        var back = new Dictionary<Screen, long>();
        bool Watch()
        {
            if (a.Plays != 0 && a.Plays == m.Plays && a.Plays != last)
                (both, last) = (both + 1, a.Plays);
            alone = a.Plays != 0 != (m.Plays != 0) ? alone + 0.05 : 0.0;
            longest = Math.Max(longest, alone);
            return false;
        }

        for (var step = 0; step < 60 * 20; step++)
        {
            foreach (var (one, other) in new[] { (a, m), (m, a) })
            {
                if (back.TryGetValue(one, out var till) && stage.Now >= till)
                {
                    back.Remove(one);
                    one.Off = false;
                    one.Sight.Add(other.Me);
                }

                if (random.Next(30) != 0 || one.Off)
                    continue;

                switch (random.Next(20))
                {
                    case < 9: one.Ask(other.Me, Dance($"Number {random.Next(100)}", random.Next(4) == 0, random.Next(2))); break;
                    case 9: one.Anims.TakeBack(); break;
                    case 10: one.Anims.Stop(); break;
                    case 11: one.Anims.Swap(); break;
                    case 12: one.Anims.SetApart(new LineUpOffset(random.Next(-70, 71) / 100f, random.Next(-70, 71) / 100f, 0f, random.Next(-1799, 1801) / 10f)); break;
                    case 13 or 14: one.Wish = 0.2f + 1.5f * random.NextSingle(); break;
                    case 15: one.Says = random.Next(3) == 0 ? false : null; break;
                    case 16 or 17: one.Says = true; break;
                    case 18:
                        one.Off = random.Next(2) == 0;
                        if (!one.Off)
                            one.Sight.Remove(other.Me);
                        back[one] = stage.Now + random.Next(200, 5000);
                        break;
                    default: one.CallsAdult = random.Next(3) == 0; break;
                }
            }

            stage.Run(50, Watch);
        }

        foreach (var (one, other) in new[] { (a, m), (m, a) })
        {
            (one.Off, one.Line.Fate, one.Says) = (false, null, null);
            one.Sight.Add(other.Me);
        }

        stage.Run(16_000, Watch);
        var same = a.Anims.Duet == null && m.Anims.Duet == null
            || a.Both(m) && MathF.Abs(a.Anims.Beat.Speed - m.Anims.Beat.Speed) < 0.006f && stage.Apart < 0.15 && a.Anims.Apart.Near(m.Anims.Apart);
        string Tell(Screen one) => one.Anims.Duet is { } on ? $"{on.Parcel.Title} #{on.Number} part {on.Mine} at {(on.AtMine ? "own" : "their")} spot {one.Clock:F2} s x{one.Anims.Beat.Speed:F2}, {one.Anims.Apart}" : "nothing";
        return (same, a.Uncalled.Count + m.Uncalled.Count, both, longest, $"{Tell(a)} / {Tell(m)}, {stage.Apart * 1000:F0} ms, uncalled {string.Join(" ", a.Uncalled.Concat(m.Uncalled))}");
    }
}
