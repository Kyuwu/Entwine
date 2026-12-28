using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Adjust while an animation of the tab plays, as it is seen: on an Overview card and in the intimate menu, in the narrowest window and with large text. </summary>
internal static partial class Shots
{
    /// <summary> An animation plays with them, and Adjust is open on what was set. </summary>
    private static void Playing(ToolsView tools, string partner, LineUpOffset set, bool both = true)
    {
        Ready(tools, partner);
        (tools.MaySync, tools.SyncTip, tools.NudgesOpen) = (false, AnimLayer.Words, true);
        var line = tools.LineUp;
        (line.InAnimation, line.On, line.Offset, line.Each[0], line.Home, line.Both, line.Alone, line.Mover) = (true, true, set, set, set == LineUpOffset.Zero, both, !both, static _ => { });
    }

    private static void ToolsInAnimation()
    {
        try
        {
            foreach (var scale in new[] { 1f, 1.5f })
            {
                var size = new Vector2(470, 760) * scale;
                var (_, main, tools) = InStepScene(t => Playing(t, Juno, Nudged));
                var calls = new ToolsCalls();
                calls.Wire(tools);
                PartsEditor.ToolsFor = _ => tools;
                using var rig = new ToolsRig(main, size + new Vector2(40), new Vector2(20), size, scale, Palette.Entwine);
                var (_, row) = CardSeen(rig);
                var right = 20f + size.X - 14f * scale;
                ToolsCheck($"card at {scale * 100f:0} %, an animation plays: Adjust is lit and open (\"{row.AdjustStatus}\"), Sync rests, and all of it is inside the card",
                    row is { LineUpLit: true, LineUpPressable: true, NudgesShown: true, SyncPressable: false, AdjustStatus: "Both screens" } && row.NudgeAt.Concat(row.WhoAt).All(p => p.X > 20f && p.X < right) && row.ResetAt.X < right && row.WhoEnds < row.BesideBegins);
                var exact = row.ExactAt == Vector2.Zero ? string.Empty : "there";
                rig.Click(row.NudgeAt[1]);
                rig.Click(row.HalfTurnAt);
                rig.Click(row.ResetAt);
                ToolsCheck($"card at {scale * 100f:0} %, an animation plays: there is no Line up, the arrows, the half turn and Reset do what they do ({exact}{calls.Take()})", exact.Length == 0 && calls.Nudges is [{ Axis: LineUpAxis.Forward, Way: 1 }]);
                calls.Nudges.Clear();
            }

            var words = new ToolsView();
            Playing(words, Juno, LineUpOffset.Zero, both: false);
            ToolsCheck($"an animation plays, nothing set: it is not called lined up (\"{words.Status()}\"), folded it reads \"{words.LineUp.Story()}\", and the tips say what is so (\"{words.LineUp.LineUpTip()}\", \"{words.LineUp.ResetTip()}\", \"{words.LineUp.ButtonTip()}\")",
                words.Status() == "adjusting with Juno" && words.LineUp is { Exact: false, AtReal: true } && words.LineUp.LineUpTip() == AnimLayer.Words && words.LineUp.ResetTip() == "You are both as the animation has you."
                && words.LineUp.ButtonTip() == "On, only on your screen. Click to hide the arrows: what you set stays." && words.LineUp.Story() == "as the animation has you" && !words.LineUp.MayReset && Told(new LineUpOffset(0.03f, 0f, 0f, 14f), default, new LineUpOffset(0f, 0f, 0.05f, 0f)) == "Juno 3 cm ahead, 14\u00B0 left; you 5 cm up" && Told(default, new LineUpOffset(0f, 0f, 0.05f, 0f), default) == "both 5 cm up");
            string Told(LineUpOffset them, LineUpOffset both, LineUpOffset me)
            {
                (words.LineUp.Each[0], words.LineUp.Each[1], words.LineUp.Each[2]) = (them, both, me);
                return words.LineUp.Story();
            }

            words.LineUp.Offset = new LineUpOffset(0.8f, 0.6f, 0.5f, 0f);
            ToolsCheck("an animation plays: at the edge the arrows that go on are dim, and those back are not", words.LineUp.AtEdge(LineUpAxis.Forward, 1) && words.LineUp.AtEdge(LineUpAxis.Right, 1) && words.LineUp.AtEdge(LineUpAxis.Up, 1) && !words.LineUp.AtEdge(LineUpAxis.Forward, -1) && !words.LineUp.AtEdge(LineUpAxis.Turn, 1));
            (words.LineUp.Offset, words.LineUp.Stuck) = (new LineUpOffset(0.5f, 0f, 0f, 70f), Anims.AnimApart.HalfRound | Anims.AnimApart.Bit(LineUpAxis.Turn, 1));
            ToolsCheck($"an animation plays, opposite each other: what has no room is dim and says so (\"{words.LineUp.HalfTurnTip()}\"), and the rest is not, however far off she is",
                words.LineUp is { MayHalfTurn: false } && words.LineUp.HalfTurnTip() == LineUpView.AsFar && words.LineUp.AtEdge(LineUpAxis.Turn, 1) && !words.LineUp.AtEdge(LineUpAxis.Turn, -1) && !words.LineUp.AtEdge(LineUpAxis.Forward, 1) && !words.LineUp.AtEdge(LineUpAxis.Right, 1));

            // Whoever moves themselves goes by their own eyes, wherever they face; the numbers are the same ones.
            var own = new LineUpView { Who = LineUpWho.Me, On = true };
            var (rowsWrong, eyes) = (0, 0f);
            foreach (var opposite in new[] { false, true })
            foreach (var turn in new[] { 0f, 30f, 44f, 46f, 90f, 134f, 180f, -170f, -90f, -46f, -30f })
            {
                (own.Faces, own.Offset) = (turn + (opposite ? 180f : 0f), new LineUpOffset(0.3f, -0.2f, 0.1f, turn));
                foreach (var row in LineUpView.Rows)
                {
                    foreach (var way in new[] { 1, -1 })
                    {
                        var next = LineUpOffset.Zero;
                        own.Nudge = (axis, direction, _) => next = own.Offset.With(axis, own.Offset.Of(axis) + 0.01f * direction);
                        own.NudgeRow(row, way, LineUpStep.Small);
                        rowsWrong += next.Near(own.WithRow(row, own.RowValue(row) + 0.01f * way)) ? 0 : 1;
                        var (least, most) = own.RowRange(row);
                        rowsWrong += least <= own.RowValue(row) && own.RowValue(row) <= most ? 0 : 1;
                        if (row is not (LineUpAxis.Forward or LineUpAxis.Right))
                            continue;

                        // The way they go in the world, against the way they face or their right.
                        var faces = new LineUpOffset(0f, 0f, 0f, turn + (opposite ? 180f : 0f)).Turning;
                        var wants = Vector3.Transform(row == LineUpAxis.Forward ? Vector3.UnitZ : -Vector3.UnitX, faces) * way;
                        eyes = MathF.Max(eyes, MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(next.Local - own.Offset.Local), wants), -1f, 1f)) * 180f / MathF.PI);
                    }
                }
            }

            (own.Who, own.Offset) = (LineUpWho.Them, new LineUpOffset(0.3f, -0.2f, 0.1f, 180f));
            ToolsCheck(FormattableString.Invariant($"who moves themselves goes ahead the way they face, never more than an eighth of the way round off it ({eyes:F0} degrees), and the other one as ever ({rowsWrong} wrong)"), rowsWrong == 0 && eyes <= 45.1f && own.AllRows == own.Offset);

            // Who moves is to choose there too: beside Line up and Reset, also with a long name.
            foreach (var scale in new[] { 1f, 1.5f })
            {
                foreach (var who in new[] { Juno, LongPartner })
                {
                    var size = new Vector2(470, 760) * scale;
                    var movers = new List<LineUpWho>();
                    var (_, main, tools) = InStepScene(t =>
                    {
                        Playing(t, who, Nudged, both: false);
                        t.LineUp.Mover = movers.Add;
                    });
                    PartsEditor.ToolsFor = _ => tools;
                    using var rig = new ToolsRig(main, size + new Vector2(40), new Vector2(20), size, scale, Palette.Entwine);
                    var (_, row) = CardSeen(rig);
                    rig.Click(row.WhoAt[2]);
                    rig.Click(row.WhoAt[1]);
                    ToolsCheck($"card at {scale * 100f:0} %, an animation with a companion plays: who moves is to choose, and fits beside the buttons ({row.WhoEnds:F0} before {row.BesideBegins:F0}); clicks on Me and on Both pick those ({string.Join(", ", movers)})",
                        row.WhoEnds < row.BesideBegins && movers is [LineUpWho.Me, LineUpWho.Both]);
                }
            }

            foreach (var (name, scale) in new[] { ("100", 1f), ("150", 1.5f) })
            {
                var both = new IntimateWindow(ToolsMoment(t => { Playing(t, "Lina Faye", Nudged, both: false); (t.LineUp.Who, t.LineUp.Mover) = (LineUpWho.Both, static _ => { }); Array.Fill(t.LineUp.Room, (-1f, 1f)); }, partner: "Lina Faye", paired: false, sockets: new PickSockets()), () => true) { WindowName = $"Entwine intimate###tools-animation-both-{name}" };
                Compose($"intimate-menu-tools-animation-both-{name}", new Vector2(470, 640) * scale, scale, null, new Placed(both, new Vector2(24, 24) * scale, Look: Palette.Intimate));

                var (_, main, tools) = InStepScene(t => Playing(t, Juno, Nudged));
                PartsEditor.ToolsFor = _ => tools;
                Shoot($"overview-tools-animation-{name}", main, new Vector2(470, 760) * scale, scale);

                var menu = new IntimateWindow(ToolsMoment(t => Playing(t, "Lina Faye", Nudged, both: false), partner: "Lina Faye", paired: false, sockets: new PickSockets()), () => true) { WindowName = $"Entwine intimate###tools-animation-{name}" };
                var (at, screen) = (new Vector2(24, 24) * scale, new Vector2(470, 640) * scale);
                DrawOnce(menu, at, screen, scale);
                Compose($"intimate-menu-tools-animation-{name}", screen, scale, null, new Placed(menu, at, Look: Palette.Intimate));
                hoverNext = menu.LineUpAt;
                Compose($"intimate-menu-tools-animation-{name}-tip", screen, scale, null, new Placed(menu, at, Look: Palette.Intimate));
                hoverNext = menu.Rows.WhoAt[1];
                Compose($"intimate-menu-tools-animation-{name}-line-up", screen, scale, null, new Placed(menu, at, Look: Palette.Intimate));
            }
        }
        finally
        {
            PartsEditor.ToolsFor = null;
        }
    }
}
