using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The intimate menu's row of sockets: the menu without it and with it. </summary>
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

        IntimateView Run(PickSockets sockets, bool gives, Action<IntimateRun> then, bool old = false, bool before18 = false)
        {
            var run = new IntimateRun { Sockets = sockets, Gives = gives, PartnerOld = old, PartnerBefore18 = before18 }.Begin();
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
        var told = Run(BothInReach, false, run => run.PartnerPicks(SocketPick.Anus).Wait(0.5f));
        var toldLater = Run(BothInReach, false, run => run.PartnerPicks(SocketPick.Anus).Wait(3.5f));
        var takerPicks = Run(BothInReach with { In = SocketPick.Anus }, false, run => run.PickSocket(SocketPick.Vagina).Wait(0.4f));

        // 1.8: the plug is a penis, so the row has Outside and the menu a Finish row.
        var finishes = BothInReach with { Finishes = true };
        var finish = Run(finishes, true, _ => { });
        var pullOut = Run(finishes, true, run => run.PickFinish(true).Wait(0.5f));
        var aimed = Run(finishes, true, run => run.PickFinish(true).PickAim(FinishAim.Belly).Wait(0.5f));
        var outside = Run(finishes, true, run => run.PickSocket(SocketPick.Outside).Wait(2f));
        var oneSocket = Run(new PickSockets("Vagina", string.Empty, SocketPick.Vagina, true, false, Finishes: true), true, _ => { });
        var finishTaker = Run(finishes, false, run => run.PartnerFinishes(true, FinishAim.Face).Wait(0.5f));
        var finishOld = Run(finishes, true, run => run.PickFinish(true).Wait(0.5f), before18: true);

        var mouthPicks = -1;
        var mouthPress = PickResult.Taken;
        var mouthPick = SocketPick.None;
        var inMouth = new PickSockets("Vagina", "Anus", SocketPick.None, false, false, Elsewhere: true, Mouth: true);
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
        var onlyMouth = Run(new PickSockets(string.Empty, string.Empty, SocketPick.None, false, false, Elsewhere: true, Mouth: true, Finishes: true), false, _ => { });
        var back = Run(BothInReach, true, run =>
        {
            run.PickSocket(SocketPick.Anus).Wait(2f);
            run.Sockets = inMouth;
            run.Wait(1f);
            run.Sockets = BothInReach with { In = SocketPick.Anus };
            run.Wait(0.5f);
        });

        Check("the row shows for the one whose plug is in, and only when the body entered has both", giver.ShowSockets && !none.ShowSockets && none.SocketUsed.Length == 0);
        Check("the one entered sees the row too, with the one in use lit, and can press it", taker is { ShowSockets: true, SocketIn: 1, MayPickSocket: true, SocketUsed: "Anus" });
        Check($"a pick by the one entered is lit at once on their row ({takerPicks.SocketPicked})", takerPicks is { SocketPicked: 0, SocketIn: 1, SocketNote.Length: 0 });
        Check($"the role line says who gives (\"{giver.RoleLine}\", \"{taker.RoleLine}\")", giver.RoleLine == "Giver: you · Receiver: Mira" && taker.RoleLine == "Giver: Mira · Receiver: you" && none.RoleLine == "Giver: you · Receiver: Mira");
        Check($"the partner picks: the line under the buttons says so for 3 s (\"{told.SocketNote}\", then \"{toldLater.SocketNote}\")",
            told is { SocketNote: "Mira picked anus.", SocketNoteFresh: true, SocketPicked: 1 } && toldLater is { SocketNoteFresh: false, SocketPicked: 1 } && toldLater.SocketNote != "Mira picked anus.");
        Check("a pick in reach is lit at once, and the plug is in it once it has gone over", going.SocketPicked == 1 && going.SocketIn == 0 && picked is { SocketPicked: 1, SocketIn: 1, SocketNote.Length: 0 });
        Check($"a pick out of reach changes nothing and says so (\"{far.SocketNote}\")", far is { SocketPicked: -1, SocketIn: 0, SocketNoteFresh: true, SocketNote: "Anus is out of reach. Try another emote, or Adjust." });
        Check("during the climax the row is there but does nothing", climax is { ShowSockets: true, MayPickSocket: false });
        Check($"with the plug in the mouth there is no row and no line about it, and a press does nothing ({mouthPress}); the pick stays ({mouthPick})",
            mouth is { ShowSockets: false, MayPickSocket: false, SocketNote.Length: 0, SocketUsed.Length: 0 } && mouthPress == PickResult.NotNow && mouthPicks == 1 && mouthPick == SocketPick.Anus
            && mouthEntered is { ShowSockets: false, SocketUsed.Length: 0 });
        Check("in the mouth the menu knows that it is there, also of a body with nothing but a mouth, and out of it no more",
            mouth.InMouth && mouthEntered.InMouth && onlyMouth is { InMouth: true, ShowSockets: false, ShowFinish: true } && !back.InMouth && !giver.InMouth && !none.InMouth);
        Check("back out of the mouth and into the anus, the row is there again with the anus lit", back is { ShowSockets: true, MayPickSocket: true, SocketPicked: 1, SocketIn: 1, SocketNote.Length: 0 });

        Check($"any plug has Outside as a third pill; a penis has a Finish row too, Inside lit ({finish.SocketNames[2]}, pull out {finish.PullOut})",
            finish is { ShowSockets: true, ShowFinish: true, MayFinish: true, PullOut: false } && finish.SocketNames[2] == "Outside" && !giver.ShowFinish && giver.SocketNames[2] == "Outside");
        Check($"Pull out picked is lit at once, and its aim with it ({aimed.Aim})", pullOut is { PullOut: true, Aim: (int)FinishAim.Auto } && aimed is { PullOut: true, Aim: (int)FinishAim.Belly });
        Check($"Outside picked is lit, and the plug lies outside ({outside.SocketPicked}, in {outside.SocketIn})", outside is { SocketPicked: 2, SocketIn: 2, ShowSockets: true });
        Check($"a body with one socket has the row too, for Outside ({oneSocket.SocketNames[0]}, {oneSocket.SocketNames[1]}, {oneSocket.SocketNames[2]})", oneSocket is { ShowSockets: true, ShowFinish: true });
        Check($"the partner picks pull out: the line says so (\"{finishTaker.SocketNote}\")", finishTaker is { PullOut: true, Aim: (int)FinishAim.Face, SocketNoteFresh: true } && finishTaker.SocketNote.Contains("pull out"));
        Check("with a partner on 1.7 the menu says the finish is only on this screen", finishOld is { FinishHereOnly: true, PullOut: true } && !finish.FinishHereOnly);

        var menuAt = new Vector2(24, 24);
        var tall = new Vector2(376, 444);
        void Alone(string file, IntimateView view, float scale = 1f)
            => Compose(file, (file.Contains("finish") ? tall + new Vector2(0f, 40f) : tall) * scale, scale, null, new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###{file}" }, menuAt * scale, Look: Palette.Intimate));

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
        Alone("intimate-menu-sockets-10b-only-the-mouth", onlyMouth);
        Alone("intimate-menu-sockets-11-back-from-the-mouth", back);
        Alone("intimate-menu-sockets-13-partner-picked", told);
        Alone("intimate-menu-sockets-14-entered-picks", takerPicks);
        Alone("intimate-menu-finish-1-row", finish);
        Alone("intimate-menu-finish-2-pull-out", pullOut);
        Alone("intimate-menu-finish-3-aimed", aimed);
        Alone("intimate-menu-finish-4-outside", outside);
        Alone("intimate-menu-finish-5-one-socket", oneSocket);
        Alone("intimate-menu-finish-6-partner-picked", finishTaker);
        Alone("intimate-menu-finish-7-large", aimed, 1.5f);
        Compose("intimate-menu-finish-8-partner-on-1.7", tall + new Vector2(0f, 64f), 1f, null,
            new Placed(new IntimateWindow(finishOld, () => true) { WindowName = "Entwine intimate###intimate-menu-finish-8" }, menuAt, Look: Palette.Intimate));
        var finishSize = DrawOnce(new IntimateWindow(finish, () => true) { WindowName = "Entwine intimate###finish-size" }, menuAt, new Vector2(600, 900), 1f);
        var aimedSize = DrawOnce(new IntimateWindow(aimed, () => true) { WindowName = "Entwine intimate###aimed-size" }, menuAt, new Vector2(600, 900), 1f);
        Compose("intimate-menu-sockets-12-older-partner", tall + new Vector2(0f, 30f), 1f, null,
            new Placed(new IntimateWindow(older, () => true) { WindowName = "Entwine intimate###intimate-menu-sockets-12-older-partner" }, menuAt, Look: Palette.Intimate));
        var olderSize = DrawOnce(new IntimateWindow(older, () => true) { WindowName = "Entwine intimate###sockets-older-size" }, menuAt, new Vector2(600, 900), 1f);
        var giverSize = DrawOnce(new IntimateWindow(giver, () => true) { WindowName = "Entwine intimate###sockets-giver-size" }, menuAt, new Vector2(600, 900), 1f);
        Check($"with a partner on 0.20.1.1 the menu says under the row that a pick is only on this screen, one line taller ({giverSize.Y:0} to {olderSize.Y:0} high, as wide)",
            older is { SocketsHereOnly: true, SocketPicked: 1 } && !giver.SocketsHereOnly && olderSize.X == giverSize.X && olderSize.Y > giverSize.Y && olderSize.Y < giverSize.Y + 30f);

        Check($"the Finish row costs one row and no width, and the aim chip sits in it ({giverSize.X:0}x{giverSize.Y:0} without, {finishSize.X:0}x{finishSize.Y:0} with, {aimedSize.X:0}x{aimedSize.Y:0} pulled out)",
            finishSize.X == giverSize.X && aimedSize == finishSize && finishSize.Y > giverSize.Y && finishSize.Y < giverSize.Y + 40f);

        var hoverMenu = new IntimateWindow(giver, () => true) { WindowName = "Entwine intimate###sockets-hover-at" };
        DrawOnce(hoverMenu, menuAt, new Vector2(600, 900), 1f);
        hoverNext = hoverMenu.SocketAt[1];
        Alone("intimate-menu-sockets-9-hover", giver);

        var views = new[] { none, giver, going, picked, far, climax, taker, renamed };
        var captions = new[] { "Without the row", "Giver, in the vagina", "Anus picked, going over", "Anus picked, in it", "Anus out of reach", "During the climax", "The one entered", "Renamed sockets" };
        var cell = new Vector2(360, 450);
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

    /// <summary> The menu with the row on a screen with a mouse, wired to the real state on a made-up clock as the plugin wires it. </summary>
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
            run.Picks.Count == 2 && run.Picks[1] == (SocketPick.Vagina, PickResult.OutOfReach) && run.State.Socket.Pick == SocketPick.Anus && menu.StatusShown == "Vagina is out of reach. Try another emote, or Adjust.");

        run.Sockets = run.Sockets with { VaginaInReach = true };
        run.To(IntimatePhase.Climax);
        Frames(6);
        Click(0);
        check("during the climax a click on the row does nothing", run.Picks.Count == 2 && run.State.Socket.Pick == SocketPick.Anus);
    }
}
