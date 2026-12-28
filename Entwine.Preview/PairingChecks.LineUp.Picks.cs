using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> Going back and forth between who moves, as somebody does who tries the buttons: it moves nobody and changes no number, and "Both" only ever says how far the two went as one. </summary>
    private static void LineUpPicks()
    {
        foreach (var companion in new[] { false, true })
        {
            using var scene = new LineUpScene(adult: false, companion: companion);
            var with = companion ? "a companion" : "a person";
            LineUpView Line() => scene.Card().LineUp;
            LineUpOffset Rows() => Line().AllRows;
            void Pick(LineUpWho who, int frames = 40)
            {
                Line().Mover!(who);
                scene.Frames(frames);
            }

            // A companion is asked to stand somewhere, and is not drawn there.
            Vector3 Theirs() => !companion ? scene.Hers.WorldNow("n_root") : scene.Tools.LineUpWith("Lina") is { } state && state.Spots(LineUpMath.Between(new LineUpAnchor(Vector3.Zero, 0f), new LineUpAnchor(LineUpScene.MiraAt, MathF.PI / 2f))).Them is var at ? at.Local : default;
            (Vector3 Me, Vector3 Them) Places() => (scene.Mine.WorldNow("n_root"), Theirs());

            // Picked at random, in a hurry: what each of the three says every time, and how far anybody went by it.
            (float Off, float Moved, string Said) Spam(int presses)
            {
                var random = new Random(5);
                var said = new Dictionary<LineUpWho, LineUpOffset>();
                var words = new SortedSet<string>(StringComparer.Ordinal);
                var (off, moved) = (0f, 0f);
                Pick(LineUpWho.Them);
                var before = Places();
                for (var k = 0; k < presses; k++)
                {
                    Pick((LineUpWho)random.Next(3), 1 + random.Next(4));
                    var (who, rows) = (Line().Who, Rows());
                    if (!said.TryAdd(who, rows))
                        off = MathF.Max(off, MathF.Max(Vector3.Distance(rows.Local, said[who].Local), MathF.Abs(LineUpOffset.Wrap(rows.Turn - said[who].Turn)) * 0.01f));
                    if (who == LineUpWho.Both)
                        words.Add(LineUpMath.Describe(rows));
                }

                scene.Frames(40);
                var after = Places();
                moved = MathF.Max(Vector3.Distance(before.Me, after.Me), Vector3.Distance(before.Them, after.Them));
                return (off, moved, string.Join(" / ", words));
            }

            Line().Toggle!();
            scene.Frames(40);
            Pick(LineUpWho.Me);
            Line().LineUp!();
            scene.Frames(40);
            var alone = Spam(120);
            Pick(LineUpWho.Both);
            Check(FormattableString.Invariant($"adjust with {with}: only Aria was moved, and 120 picks back and forth leave every number as it was ({alone.Off * 1000f:F1} mm at most) and both where they were ({alone.Moved * 1000f:F2} mm); Both says nobody was moved as one ({alone.Said})"),
                alone.Off < 1e-3f && alone.Moved < 1e-3f && Rows().Near(LineUpOffset.Zero) && Line().MayReset);

            var from = Places();
            for (var k = 0; k < 5; k++)
                Line().NudgeRow(LineUpAxis.Forward, 1, LineUpStep.Small);
            Line().NudgeRow(LineUpAxis.Turn, 1, LineUpStep.Big);
            scene.Frames(40);
            var set = Rows();
            var asOne = Spam(120);
            Pick(LineUpWho.Both);
            var kept = Rows();
            Check(FormattableString.Invariant($"adjust with {with}: then both 5 cm ahead and 15 degrees round; after 120 more picks Both still says so ({LineUpMath.Describe(kept)}; {asOne.Off * 1000f:F1} mm, {asOne.Moved * 1000f:F2} mm)"),
                set == kept && MathF.Abs(kept.Forward - 0.05f) < 1e-4f && MathF.Abs(kept.Right) < 1e-4f && MathF.Abs(kept.Turn - 15f) < 1e-2f && asOne.Off < 1e-3f && asOne.Moved < 1e-3f);

            // Each number back to nothing by hand: only what the two did as one is taken back.
            foreach (var axis in LineUpView.Rows)
                Line().Place!(Line().WithRow(axis, 0f), true);
            scene.Frames(40);
            var to = Places();
            Check(FormattableString.Invariant($"adjust with {with}: Both set back to nothing has the two where they were before they went as one ({Vector3.Distance(from.Me, to.Me) * 1000f:F2} and {Vector3.Distance(from.Them, to.Them) * 1000f:F2} mm), and what Aria was moved by herself stays"),
                Vector3.Distance(from.Me, to.Me) < 1.5e-3f && Vector3.Distance(from.Them, to.Them) < 1.5e-3f && Rows().Near(LineUpOffset.Zero) && !Line().AtReal);
        }
    }
}
