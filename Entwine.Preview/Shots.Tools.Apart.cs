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
        (line.InAnimation, line.On, line.Offset, line.Both, line.Alone) = (true, true, set, both, !both);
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
                ToolsCheck($"card at {scale * 100f:0} %, an animation plays: Adjust is lit and open (\"{row.Status}\"), Sync rests, and all of it is inside the card",
                    row is { LineUpLit: true, LineUpPressable: true, NudgesShown: true, SyncPressable: false, Status: "adjusting with Juno" } && row.NudgeAt.All(p => p.X > 20f && p.X < right) && row.FoldAt.X < right && row.MoverEnds < row.ExactBegins);
                rig.Click(row.ExactAt);
                var exact = calls.Take();
                rig.Click(row.NudgeAt[1]);
                rig.Click(row.HalfTurnAt);
                rig.Click(row.ResetAt);
                ToolsCheck($"card at {scale * 100f:0} %, an animation plays: Line up does nothing, the arrows, the half turn and Reset do what they do ({exact}{calls.Take()})", exact.Length == 0 && calls.Nudges is [{ Axis: LineUpAxis.Forward, Way: 1 }]);
                calls.Nudges.Clear();
            }

            var words = new ToolsView();
            Playing(words, Juno, LineUpOffset.Zero, both: false);
            ToolsCheck($"an animation plays, nothing set: it is not called lined up (\"{words.Status()}\"), folded it reads \"{LineUpNudges.Summary(default, inAnimation: true)}\", and the tips say what is so (\"{words.LineUp.LineUpTip()}\", \"{words.LineUp.ResetTip()}\", \"{words.LineUp.ButtonTip()}\")",
                words.Status() == "adjusting with Juno" && words.LineUp is { Exact: false, AtReal: true } && words.LineUp.LineUpTip() == AnimLayer.Words && words.LineUp.ResetTip() == "You are both as the animation has you."
                && words.LineUp.ButtonTip() == "On, only on your screen. Click to hide the arrows: what you set stays." && LineUpNudges.Summary(default, inAnimation: true) == "as the animation has you" && LineUpNudges.Summary(default, me: true, inAnimation: true, bothMoved: true) == "both moved together");
            words.LineUp.Offset = new LineUpOffset(0.8f, 0.6f, 0.5f, 0f);
            ToolsCheck("an animation plays: at the edge the arrows that go on are dim, and those back are not", words.LineUp.AtEdge(LineUpAxis.Forward, 1) && words.LineUp.AtEdge(LineUpAxis.Right, 1) && words.LineUp.AtEdge(LineUpAxis.Up, 1) && !words.LineUp.AtEdge(LineUpAxis.Forward, -1) && !words.LineUp.AtEdge(LineUpAxis.Turn, 1));
            (words.LineUp.Offset, words.LineUp.Opposite, words.LineUp.Stuck) = (new LineUpOffset(1.5f, 0f, 0f, 70f), true, Anims.AnimApart.HalfRound | Anims.AnimApart.Bit(LineUpAxis.Turn, 1));
            ToolsCheck($"an animation plays, opposite each other: what has no room is dim and says so (\"{words.LineUp.HalfTurnTip()}\"), and the rest is not, however far off she is",
                words.LineUp is { MayHalfTurn: false } && words.LineUp.HalfTurnTip() == LineUpView.AsFar && words.LineUp.AtEdge(LineUpAxis.Turn, 1) && !words.LineUp.AtEdge(LineUpAxis.Turn, -1) && !words.LineUp.AtEdge(LineUpAxis.Forward, 1) && !words.LineUp.AtEdge(LineUpAxis.Right, 1));

            // With a companion who moves is to choose there too: beside Line up and Reset, also with a long name.
            foreach (var scale in new[] { 1f, 1.5f })
            {
                foreach (var who in new[] { Juno, LongPartner })
                {
                    var size = new Vector2(470, 760) * scale;
                    var movers = new List<bool>();
                    var (_, main, tools) = InStepScene(t =>
                    {
                        Playing(t, who, Nudged, both: false);
                        (t.LineUp.Chooses, t.LineUp.Mover) = (true, movers.Add);
                    });
                    PartsEditor.ToolsFor = _ => tools;
                    using var rig = new ToolsRig(main, size + new Vector2(40), new Vector2(20), size, scale, Palette.Entwine);
                    var (_, row) = CardSeen(rig);
                    rig.Click(new Vector2(row.MoverEnds - 8f * scale, row.ResetAt.Y));
                    ToolsCheck($"card at {scale * 100f:0} %, an animation with a companion plays: who moves is to choose, and fits beside Line up ({row.MoverEnds:F0} before {row.ExactBegins:F0}); a click on Me picks that ({string.Join(", ", movers)})",
                        row.MoverEnds < row.ExactBegins && movers is [true]);
                }
            }

            foreach (var (name, scale) in new[] { ("100", 1f), ("150", 1.5f) })
            {
                var both = new IntimateWindow(ToolsMoment(t => { Playing(t, "Lina Faye", Nudged, both: false); (t.LineUp.Chooses, t.LineUp.MoveMe, t.LineUp.Mover) = (true, true, static _ => { }); Array.Fill(t.LineUp.Room, (-1f, 1f)); }, partner: "Lina Faye", paired: false, sockets: new PickSockets()), () => true) { WindowName = $"Entwine intimate###tools-animation-both-{name}" };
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
                hoverNext = menu.Rows.ExactAt;
                Compose($"intimate-menu-tools-animation-{name}-line-up", screen, scale, null, new Placed(menu, at, Look: Palette.Intimate));
            }
        }
        finally
        {
            PartsEditor.ToolsFor = null;
        }
    }
}
