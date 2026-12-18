using System;
using System.Numerics;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The intimate menu's last row: Cum now (just me) for a giver with a penis, and Push out while filled. </summary>
internal static partial class Shots
{
    private static void ToolsMenuCum()
    {
        var menuAt = new Vector2(24, 24);
        var size = new Vector2(376, 560);
        var (cums, pushes) = (0, 0);
        IntimateView Cum(bool coming, bool filled, Action<IntimateRun>? then = null)
        {
            var view = ToolsMoment(_ => { }, then);
            (view.Cum.Shows, view.Cum.Coming, view.Cum.MayCum, view.Cum.MayPushOut) = (true, coming, !coming, filled);
            view.Cum.Cum = () => cums++;
            view.Cum.PushOut = () => pushes++;
            return view;
        }

        var ready = Cum(false, false);
        var readyMenu = new IntimateWindow(ready, () => true) { WindowName = "Entwine intimate###intimate-menu-cum" };
        Compose("intimate-menu-cum", size, 1f, null, new Placed(readyMenu, menuAt, Look: Palette.Intimate));

        var plain = ToolsMoment(_ => { });
        var plainMenu = new IntimateWindow(plain, () => true) { WindowName = "Entwine intimate###intimate-menu-no-cum" };
        DrawOnce(plainMenu, menuAt, size, 1f);
        ToolsCheck($"menu with cum: Sync and Line up stay halves, Cum now (just me) on its own row under them, as wide as the menu (at {readyMenu.SyncAt.Y:F0} and {readyMenu.CumAt.Y:F0})",
            readyMenu.CumAt != Vector2.Zero && readyMenu.CumAt.Y > readyMenu.SyncAt.Y + 20f && MathF.Abs(readyMenu.LineUpAt.X - readyMenu.SyncAt.X - (plainMenu.LineUpAt.X - plainMenu.SyncAt.X)) < 0.5f
            && MathF.Abs(readyMenu.CumAt.X - (readyMenu.SyncAt.X + readyMenu.LineUpAt.X) * 0.5f) < 30f && readyMenu.PushOutAt == Vector2.Zero);

        var coming = Cum(true, true, run => run.Press(IntimateButton.Faster).To(IntimatePhase.Climax).Wait(1f));
        var comingMenu = new IntimateWindow(coming, () => true) { WindowName = "Entwine intimate###intimate-menu-coming" };
        Compose("intimate-menu-coming", size, 1f, null, new Placed(comingMenu, menuAt, Look: Palette.Intimate));
        ToolsCheck("menu while coming and filled: Cum greyed, and Push out beside it on the same row, to its right",
            comingMenu.CumAt != Vector2.Zero && comingMenu.PushOutAt != Vector2.Zero && MathF.Abs(comingMenu.CumAt.Y - comingMenu.PushOutAt.Y) < 0.5f && comingMenu.PushOutAt.X > comingMenu.CumAt.X);

        ToolsCheck("menu without cum: Sync and Line up as halves, no Cum row", plainMenu.CumAt == Vector2.Zero && plainMenu.PushOutAt == Vector2.Zero && plainMenu.SyncAt != Vector2.Zero);

        var filled = ToolsMoment(_ => { }, gives: false);
        (filled.Cum.Shows, filled.Cum.MayCum, filled.Cum.MayPushOut) = (false, false, true);
        filled.Cum.PushOut = () => pushes++;
        var filledMenu = new IntimateWindow(filled, () => true) { WindowName = "Entwine intimate###intimate-menu-push-out" };
        Compose("intimate-menu-push-out", size, 1f, null, new Placed(filledMenu, menuAt, Look: Palette.Intimate));
        ToolsCheck("menu for the one entered, filled: no Cum, Push out on its own row as wide as the menu",
            filledMenu.CumAt == Vector2.Zero && filledMenu.PushOutAt != Vector2.Zero && MathF.Abs(filledMenu.PushOutAt.X - (filledMenu.SyncAt.X + filledMenu.LineUpAt.X) * 0.5f) < 30f);

        using (var rig = new ToolsRig(readyMenu, new Vector2(400, 640), menuAt, null, 1f, Palette.Intimate))
        {
            rig.Frames(30);
            rig.Click(readyMenu.CumAt);
            ToolsCheck($"menu: Cum reaches what it does once ({cums})", cums == 1);
            (ready.Cum.Coming, ready.Cum.MayCum) = (true, false);
            rig.Frames(2);
            rig.Click(readyMenu.CumAt);
            ToolsCheck($"menu: greyed while coming, Cum does nothing ({cums})", cums == 1);
        }

        using (var rig = new ToolsRig(comingMenu, new Vector2(400, 640), menuAt, null, 1f, Palette.Intimate))
        {
            rig.Frames(30);
            rig.Click(comingMenu.PushOutAt);
            ToolsCheck($"menu: Push out reaches what it does once ({pushes})", pushes == 1);
        }

        using (var rig = new ToolsRig(filledMenu, new Vector2(400, 640), menuAt, null, 1f, Palette.Intimate))
        {
            (filled.Cum.Shows, filled.Cum.MayPushOut) = (false, false);
            rig.Frames(30);
            (filled.Cum.Shows, filled.Cum.MayCum, filled.Cum.MayPushOut) = (true, true, true);
            rig.Frames(2);
            var before = (cums, pushes);
            rig.Click(filledMenu.PushOutAt);
            var early = (cums, pushes) == before;
            rig.Frames(30);
            rig.Click(filledMenu.PushOutAt);
            ToolsCheck($"menu: right after Cum and Push out show up, a click on them does nothing; a moment later it works ({cums - before.cums}, {pushes - before.pushes})",
                early && cums == before.cums && pushes == before.pushes + 1);
        }

        var moving = Cum(false, false);
        moving.ShowSockets = true;
        (moving.SocketNames[0], moving.SocketNames[1]) = ("Vagina", "Anus");
        var movingMenu = new IntimateWindow(moving, () => true) { WindowName = "Entwine intimate###intimate-menu-cum-moves" };
        using (var rig = new ToolsRig(movingMenu, new Vector2(400, 640), menuAt, null, 1f, Palette.Intimate))
        {
            rig.Frames(30);
            var wasAt = movingMenu.CumAt;
            moving.ShowSockets = false;
            rig.Frames(2);
            var nowAt = movingMenu.CumAt;
            var before = cums;
            rig.Click(nowAt);
            var early = cums == before;
            rig.Frames(30);
            rig.Click(movingMenu.CumAt);
            ToolsCheck($"menu: when the Into row goes and Cum moves up ({wasAt.Y:F0} to {nowAt.Y:F0}), a click on it right after does nothing; a moment later it works ({cums - before})",
                wasAt != Vector2.Zero && nowAt.Y < wasAt.Y - 10f && early && cums == before + 1);
        }
    }
}
