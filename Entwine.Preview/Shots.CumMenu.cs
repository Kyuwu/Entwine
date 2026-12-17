using System;
using System.Numerics;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The intimate menu's Cum bar beside Sync and Line up, and Push out on its line of status. </summary>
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
        var third = (readyMenu.CumAt.X - readyMenu.SyncAt.X) / 2f;
        ToolsCheck($"menu with cum: Sync, Line up and Cum in thirds, left to right (at {readyMenu.SyncAt.X:F0}, {readyMenu.LineUpAt.X:F0} and {readyMenu.CumAt.X:F0})",
            readyMenu.CumAt != Vector2.Zero && readyMenu.SyncAt.X < readyMenu.LineUpAt.X && readyMenu.LineUpAt.X < readyMenu.CumAt.X
            && MathF.Abs(readyMenu.LineUpAt.X - readyMenu.SyncAt.X - third) < 2f && MathF.Abs(readyMenu.SyncAt.Y - readyMenu.CumAt.Y) < 0.5f && readyMenu.PushOutAt == Vector2.Zero);

        var coming = Cum(true, true, run => run.Press(IntimateButton.Faster).To(IntimatePhase.Climax).Wait(1f));
        var comingMenu = new IntimateWindow(coming, () => true) { WindowName = "Entwine intimate###intimate-menu-coming" };
        Compose("intimate-menu-coming", size, 1f, null, new Placed(comingMenu, menuAt, Look: Palette.Intimate));
        ToolsCheck("menu while coming: the Cum bar is greyed, and Push out shows on the line of status once filled", comingMenu.CumAt != Vector2.Zero && comingMenu.PushOutAt != Vector2.Zero);

        var plain = ToolsMoment(_ => { });
        var plainMenu = new IntimateWindow(plain, () => true) { WindowName = "Entwine intimate###intimate-menu-no-cum" };
        DrawOnce(plainMenu, menuAt, size, 1f);
        ToolsCheck("menu without cum: Sync and Line up as halves, no Cum bar", plainMenu.CumAt == Vector2.Zero && plainMenu.LineUpAt.X - plainMenu.SyncAt.X > readyMenu.LineUpAt.X - readyMenu.SyncAt.X + 20f);

        using (var rig = new ToolsRig(readyMenu, new Vector2(400, 640), menuAt, null, 1f, Palette.Intimate))
        {
            rig.Frames(6);
            rig.Click(readyMenu.CumAt);
            ToolsCheck($"menu: Cum reaches what it does once ({cums})", cums == 1);
            (ready.Cum.Coming, ready.Cum.MayCum) = (true, false);
            rig.Frames(2);
            rig.Click(readyMenu.CumAt);
            ToolsCheck($"menu: greyed while coming, Cum does nothing ({cums})", cums == 1);
        }

        using (var rig = new ToolsRig(comingMenu, new Vector2(400, 640), menuAt, null, 1f, Palette.Intimate))
        {
            rig.Frames(6);
            rig.Click(comingMenu.PushOutAt);
            ToolsCheck($"menu: Push out reaches what it does once ({pushes})", pushes == 1);
        }
    }
}
