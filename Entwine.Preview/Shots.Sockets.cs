using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// The intimate menu's row of sockets: the menu without it and with it, for the one whose plug is in (in the one, the
/// other picked, the other out of reach, during the climax, in the mouth) and for the one entered, who sees the name and
/// has nothing to press. Each filled by the real state run on a made-up clock through the bridge, as the other pictures of the menu.
/// And the checks that go with them: that the row shows only where it is meant to, and that a press does what it says.
/// </summary>
internal static partial class Shots
{
    /// <summary> Both sockets on and in reach, the plug in the vagina. </summary>
    private static readonly PickSockets BothInReach = new("Vagina", "Anus", SocketPick.Vagina, true, true);

    /// <summary> Returns how many of the checks failed. </summary>
    private static int Sockets()
    {
        var passed = 0;
        var failed = 0;
        void Check(string name, bool ok)
        {
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  intimate sockets: {name}");
        }

        IntimateView Run(PickSockets sockets, bool gives, Action<IntimateRun> then, bool old = false)
        {
            var run = new IntimateRun { Sockets = sockets, Gives = gives, PartnerOld = old }.Begin();
            then(run);
            lock (run.Gate)
                run.Fill();
            return run.View;
        }

        var none = Run(default, true, _ => { });
        var giver = Run(BothInReach, true, _ => { });
        var picked = Run(BothInReach, true, run => run.PickSocket(SocketPick.Anus).Wait(2f));
        var going = Run(BothInReach, true, run => run.PickSocket(SocketPick.Anus).Wait(0.4f));
        var far = Run(BothInReach with { AnusInReach = false }, true, run => run.PickSocket(SocketPick.Anus).Wait(0.5f));
        var climax = Run(BothInReach, true, run => run.To(IntimatePhase.Climax).Wait(1f));
        var taker = Run(BothInReach with { In = SocketPick.Anus }, false, _ => { });
        var renamed = Run(new PickSockets("Front opening", "Back opening", SocketPick.Anus, true, true), true, _ => { });
        var older = Run(BothInReach, true, run => run.PickSocket(SocketPick.Anus).Wait(2f), old: true);

        // The anus picked and gone over to, then the plug in the mouth: no row, no line about it, a press does nothing;
        // back at the hips, the row is there again with the pick lit.
        var mouthPicks = -1;
        var mouthPress = PickResult.Taken;
        var mouthPick = SocketPick.None;
        var inMouth = new PickSockets("Vagina", "Anus", SocketPick.None, false, false, Elsewhere: true);
        var mouth = Run(BothInReach, true, run =>
        {
            run.PickSocket(SocketPick.Anus).Wait(2f);
            run.Sockets = inMouth;
            run.Wait(1f);
            mouthPicks = run.Picks.Count;
            lock (run.Gate)
                mouthPress = run.State.Pick(SocketPick.Vagina, run.Micros);
            run.PickSocket(SocketPick.Vagina);
            mouthPick = run.State.Socket.Pick;
        });
        var mouthEntered = Run(inMouth, false, _ => { });
        var back = Run(BothInReach, true, run =>
        {
            run.PickSocket(SocketPick.Anus).Wait(2f);
            run.Sockets = inMouth;
            run.Wait(1f);
            run.Sockets = BothInReach with { In = SocketPick.Anus };
            run.Wait(0.5f);
        });

        Check("the row shows for the one whose plug is in, and only when the body entered has both", giver.ShowSockets && !none.ShowSockets && none.SocketUsed.Length == 0);
        Check("the one entered sees the name of the one in use, and no row", !taker.ShowSockets && taker.SocketUsed == "Anus" && !taker.MayPickSocket);
        Check("a pick in reach is lit at once, and the plug is in it once it has gone over", going.SocketPicked == 1 && going.SocketIn == 0 && picked is { SocketPicked: 1, SocketIn: 1, SocketNote.Length: 0 });
        Check($"a pick out of reach changes nothing and says so (\"{far.SocketNote}\")", far is { SocketPicked: -1, SocketIn: 0, SocketNoteFresh: true, SocketNote: "Anus is out of reach." });
        Check("during the climax the row is there but does nothing", climax is { ShowSockets: true, MayPickSocket: false });
        Check($"with the plug in the mouth there is no row and no line about it, and a press does nothing ({mouthPress}); the pick stays ({mouthPick})",
            mouth is { ShowSockets: false, MayPickSocket: false, SocketNote.Length: 0, SocketUsed.Length: 0 } && mouthPress == PickResult.NotNow && mouthPicks == 1 && mouthPick == SocketPick.Anus
            && mouthEntered is { ShowSockets: false, SocketUsed.Length: 0 });
        Check("back out of the mouth and into the anus, the row is there again with the anus lit", back is { ShowSockets: true, MayPickSocket: true, SocketPicked: 1, SocketIn: 1, SocketNote.Length: 0 });

        var menuAt = new Vector2(24, 24);
        var tall = new Vector2(376, 412);
        void Alone(string file, IntimateView view, float scale = 1f)
            => Compose(file, tall * scale, scale, null, new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###{file}" }, menuAt * scale, Look: Palette.Intimate));

        Alone("intimate-menu-sockets-0-without", none);
        Alone("intimate-menu-sockets-1-giver", giver);
        Alone("intimate-menu-sockets-2-going-over", going);
        Alone("intimate-menu-sockets-3-picked", picked);
        Alone("intimate-menu-sockets-4-out-of-reach", far);
        Alone("intimate-menu-sockets-5-climax", climax);
        Alone("intimate-menu-sockets-6-entered", taker);
        Alone("intimate-menu-sockets-7-long-names", renamed);
        Alone("intimate-menu-sockets-8-large", giver, 1.5f);
        Alone("intimate-menu-sockets-10-in-the-mouth", mouth);
        Alone("intimate-menu-sockets-11-back-from-the-mouth", back);
        Compose("intimate-menu-sockets-12-older-partner", tall + new Vector2(0f, 30f), 1f, null,
            new Placed(new IntimateWindow(older, () => true) { WindowName = "Entwine intimate###intimate-menu-sockets-12-older-partner" }, menuAt, Look: Palette.Intimate));
        var olderSize = DrawOnce(new IntimateWindow(older, () => true) { WindowName = "Entwine intimate###sockets-older-size" }, menuAt, new Vector2(600, 900), 1f);
        var giverSize = DrawOnce(new IntimateWindow(giver, () => true) { WindowName = "Entwine intimate###sockets-giver-size" }, menuAt, new Vector2(600, 900), 1f);
        Check($"with a partner on 0.20.1.1 the menu says under the row that a pick is only on this screen, one line taller ({giverSize.Y:0} to {olderSize.Y:0} high, as wide)",
            older is { SocketsHereOnly: true, SocketPicked: 1 } && !giver.SocketsHereOnly && olderSize.X == giverSize.X && olderSize.Y > giverSize.Y && olderSize.Y < giverSize.Y + 30f);

        // The mouse on the other socket: it lights up a little, and says what a click does.
        hoverNext = menuAt + new Vector2(14f + 300f - 38f, 12f + 313f);
        Alone("intimate-menu-sockets-9-hover", giver);

        // All of them on one sheet, the menu without the row first.
        var views = new[] { none, giver, going, picked, far, climax, taker, renamed };
        var captions = new[] { "Without the row", "Giver, in the vagina", "Anus picked, going over", "Anus picked, in it", "Anus out of reach", "During the climax", "The one entered", "Renamed sockets" };
        var cell = new Vector2(360, 418);
        var sheet = new Placed[views.Length];
        for (var i = 0; i < views.Length; i++)
            sheet[i] = new Placed(new IntimateWindow(views[i], () => true) { WindowName = $"Entwine intimate###sockets-sheet-{i}" }, new Vector2(20 + (i % 4) * cell.X, 44 + (i / 4) * cell.Y), Look: Palette.Intimate);

        Compose("intimate-menu-sockets-all", new Vector2(20 + cell.X * 4, 24 + cell.Y * 2), 1f, list =>
        {
            for (var i = 0; i < views.Length; i++)
                list.AddText(new Vector2(22 + (i % 4) * cell.X, 20 + (i / 4) * cell.Y), 0xFFFFFFFF, captions[i]);
        }, sheet);

        Clicks(Check);
        Console.WriteLine($"intimate sockets, the menu: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary>
    /// The menu with the row on a screen with a mouse, wired to the real state on a made-up clock as the plugin wires
    /// it: a click on the other socket picks it once, a click on the one lit does nothing, one out of reach says so,
    /// and during the climax the row is deaf.
    /// </summary>
    private static void Clicks(Action<string, bool> check)
    {
        var screen = new Screen(400, 400, fonts);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };
        Theme.Snap(Palette.Intimate);

        var run = new IntimateRun { Sockets = BothInReach }.Begin();
        var menu = new IntimateWindow(run.View, () => true);
        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    run.Frame();
                    menu.PreDraw();
                    ImGui.SetNextWindowPos(new Vector2(24, 24));
                    ImGui.Begin(menu.WindowName, menu.Flags);
                    menu.Draw();
                    ImGui.End();
                    menu.PostDraw();
                });
            }
        }

        void Click(int socket)
        {
            screen.Press(menu.SocketAt[socket]);
            Frames(2);
            screen.Release();
            Frames(3);
            screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            Frames(1);
        }

        Frames(6);
        Click(0);
        var onLit = run.Picks.Count;
        Click(1);
        check("a click on the socket lit does nothing; a click on the other picks it, once", onLit == 0 && run.Picks.Count == 1 && run.Picks[0] == (SocketPick.Anus, PickResult.Taken) && run.State.Socket.Pick == SocketPick.Anus);

        run.Sockets = run.Sockets with { VaginaInReach = false, In = SocketPick.Anus };
        Frames(80);
        Click(0);
        check($"a click on one out of reach changes nothing, and the line under the buttons says so (\"{menu.StatusShown}\")",
            run.Picks.Count == 2 && run.Picks[1] == (SocketPick.Vagina, PickResult.OutOfReach) && run.State.Socket.Pick == SocketPick.Anus && menu.StatusShown == "Vagina is out of reach.");

        run.Sockets = run.Sockets with { VaginaInReach = true };
        run.To(IntimatePhase.Climax);
        Frames(6);
        Click(0);
        check("during the climax a click on the row does nothing", run.Picks.Count == 2 && run.State.Socket.Pick == SocketPick.Anus);
    }
}
