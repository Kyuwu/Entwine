using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The intimate menu that shows what the moment needs: every moment of a round as a picture, and a click on everything in it. </summary>
internal static partial class Shots
{
    private static IntimateView AtMoment(Action<IntimateRun> then, bool friend = true)
    {
        var view = Moment(then);
        view.Moments = true;
        view.RoleLine = "Giver: Mira \u00b7 Receiver: you";
        (view.ShowSockets, view.SocketNames[0], view.SocketNames[1], view.SocketNames[2], view.SocketIn, view.MayPickSocket) = (true, "Vagina", "Anus", "Outside", 0, true);
        (view.SocketReach[0], view.SocketReach[1], view.SocketReach[2]) = (true, true, true);
        (view.ShowFinish, view.MayFinish, view.AimReach[1], view.AimReach[2], view.AimReach[3]) = (true, true, true, true, true);
        if (friend)
        {
            (view.ShowFriend, view.FriendsOut, view.FriendTaken[0], view.FriendIn[2], view.FriendDepth) = (true, 1, true, true, 0.8f);
            (view.FriendReach[0], view.FriendReach[1], view.FriendReach[2], view.FriendCums) = (true, true, true, true);
        }

        (view.Tools.SyncKeeps, view.Tools.SyncHolds) = (true, true);
        (view.Tools.MaySync, view.Tools.LineUp.May, view.Tools.LineUp.Partner, view.Cum.Shows, view.Cum.MayCum) = (true, true, "Mira Sol", true, true);
        return view;
    }

    /// <summary> It is in a mouth now, with the anus picked in the round before: as the bridge fills it. </summary>
    private static void ToMouth(IntimateView view, bool others, bool gives = false)
    {
        (view.InMouth, view.ShowSockets, view.MayPickSocket, view.SocketIn, view.SocketPicked) = (true, false, false, -1, others ? 1 : -1);
        (view.SocketNames[0], view.SocketNames[1], view.SocketNames[2]) = others ? ("Vagina", "Anus", string.Empty) : (string.Empty, string.Empty, string.Empty);
        Array.Clear(view.SocketReach);
        view.RoleLine = gives ? "Giver: you \u00b7 Receiver: Mira" : "Giver: Mira \u00b7 Receiver: you";
    }

    /// <summary> Who is in a mouth shows there, and nowhere else. </summary>
    private static void MouthShows(Func<Action<IntimateRun>, bool, IntimateView> made, Action<string, bool> check)
    {
        static string Said(IntimateWindow menu) => string.Join(", ", Enumerable.Range(0, 4).Where(i => menu.WhoShown[i] != null).Select(i => $"{i} {(menu.WhoShown[i]!.Length > 0 ? menu.WhoShown[i] : "-")}"));

        // From one of the others: that one was picked, and nobody is on the way there any more.
        var view = made(_ => { }, false);
        var picks = 0;
        view.PickSocket = _ => picks++;
        (view.RoleLine, view.SocketIn, view.SocketPicked) = ("Giver: Mira \u00b7 Receiver: you", 1, 1);
        using (var rig = new DeskRig(new IntimateWindow(view, () => true) { WindowName = "Entwine intimate###moments-mouth" }, new Vector2(200, 200), new Vector2(1000, 800)))
        {
            rig.Frames(20);
            var (before, size) = (Said(rig.Window), rig.Size);
            ToMouth(view, true);
            rig.Frames(20);
            var there = Said(rig.Window);
            check($"over to the mouth: it shows there and no longer at the anus ({before}; {there}), at the same size", before == "0 -, 1 Mira, 3 -" && there == "0 -, 1 -, 2 Mira, 3 -" && rig.Size == size);
            rig.Click(rig.Window.PlaceAt[2]);
            rig.Click(rig.Window.PlaceAt[0]);
            check("in the mouth nothing of the row can be picked", picks == 0);

            // Pulled out beside it: outside, and nowhere else.
            view.SocketIn = 2;
            rig.Frames(20);
            check($"pulled out of the mouth it is outside only ({Said(rig.Window)})", Said(rig.Window) == "0 -, 1 -, 2 -, 3 Mira");
            view.SocketIn = -1;

            // And back: the mouth keeps its place, with nobody there.
            (view.InMouth, view.ShowSockets, view.MayPickSocket, view.SocketIn, view.SocketPicked) = (false, true, true, 1, 1);
            (view.SocketNames[2], view.SocketReach[0], view.SocketReach[1], view.SocketReach[2]) = ("Outside", true, true, true);
            rig.Frames(20);
            check($"and back out of it ({Said(rig.Window)})", Said(rig.Window) == "0 -, 1 Mira, 2 -, 3 -" && rig.Size == size);
        }

        // Only the mouth, from the first moment on and for either of the two.
        foreach (var gives in new[] { false, true })
        {
            var only = made(_ => { }, false);
            ToMouth(only, true, gives);
            using var rig = new DeskRig(new IntimateWindow(only, () => true) { WindowName = $"Entwine intimate###moments-mouth-only-{gives}" }, new Vector2(200, 200), new Vector2(1000, 800));
            rig.Frames(20);
            check($"only the mouth, {(gives ? "hers" : "the user's own")}: its place is there, with who is in it ({Said(rig.Window)})", Said(rig.Window) == (gives ? "2 You" : "2 Mira"));
        }

        // With a floating friend out: the user's own mouth is one place, and no friend can be sent where somebody is.
        var friend = made(_ => { }, true);
        ToMouth(friend, true);
        (friend.FriendIn[2], friend.FriendTaken[0], friend.FriendTaken[2]) = (false, false, true);
        var sent = 0;
        friend.PickFriend = _ => sent++;
        using (var rig = new DeskRig(new IntimateWindow(friend, () => true) { WindowName = "Entwine intimate###moments-mouth-friend" }, new Vector2(200, 200), new Vector2(1000, 800)))
        {
            rig.Frames(20);
            var said = Said(rig.Window);
            rig.Click(rig.Window.PlaceAt[2]);
            check($"with a friend out her place in the user's mouth is one place, and takes no friend ({said})", said == "0 -, 1 -, 2 Mira" && sent == 0);
        }
    }

    /// <summary> Returns how many of the checks failed. </summary>
    private static int IntimateMoments()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"FAIL  new menu: {name}");
        }

        IntimateView Lead(float share) => AtMoment(run =>
        {
            run.Press(IntimateButton.Climax).Wait(0.02f);
            lock (run.Gate)
                run.Fill();
            run.Wait(share * run.View.StageLength);
        });
        IntimateView Pulse(float at) => AtMoment(run => run.To(IntimatePhase.Climax).Wait(at));
        var adjust = AtMoment(_ => { });
        (adjust.Tools.LineUp.On, adjust.Tools.NudgesOpen, adjust.Tools.LineUp.Both) = (true, true, true);
        var pull = Lead(0.7f);
        (pull.PullOut, pull.Aim) = (true, 2);
        var solo = SoloRun(StrokesSelf, ring: 0.8f).View;
        solo.Moments = true;
        var giver = AtMoment(_ => { });
        giver.RoleLine = "Giver: you \u00b7 Receiver: Mira";
        (giver.FriendTaken[0], giver.FriendIn[2], giver.FriendIn[1]) = (false, false, true);
        var after = AtMoment(run => run.To(IntimatePhase.After).Wait(1.6f));
        var again = AtMoment(run => run.To(IntimatePhase.After).Wait(6f));
        again.Cum.MayPushOut = true;
        IntimateView InMouth(bool others, bool gives = false, bool friend = false, IntimateStage stage = IntimateStage.Going)
        {
            var one = AtMoment(_ => { }, friend);
            one.Stage = stage;
            ToMouth(one, others, gives);
            return one;
        }

        var shot = AtMoment(_ => { });
        shot.Shot = true;
        var views = new List<(string Name, IntimateView View)>
        {
            ("going", AtMoment(_ => { })), ("adjust", adjust), ("shot", shot), ("giver", giver), ("solo", solo), ("plain", AtMoment(_ => { }, friend: false)),
            ("lead-pressed", Lead(0.02f)), ("lead", Lead(0.45f)), ("lead-pull-out", pull), ("lead-end", Lead(0.95f)),
            ("pulse-1", Pulse(Climax.PulseAt[0] + 0.25f)), ("pulse-2", Pulse(Climax.PulseAt[1] + 0.4f)), ("pulse-4", Pulse(Climax.PulseAt[3] + 0.3f)), ("pulse-6", Pulse(Climax.PulseAt[5] + 0.7f)),
            ("after", after), ("again", again),
            ("mouth", InMouth(true)), ("mouth-only", InMouth(false)), ("mouth-giver", InMouth(true, gives: true)), ("mouth-friend", InMouth(true, friend: true)), ("mouth-climax", InMouth(true, stage: IntimateStage.Climax)),
        };
        foreach (var (size, name) in new[] { (1f, "100"), (1.5f, "150") })
        {
            var placed = new Placed[views.Count];
            var cell = new Vector2(330, 290);
            for (var i = 0; i < views.Count; i++)
                placed[i] = new Placed(new IntimateWindow(views[i].View, () => true) { WindowName = $"Entwine intimate###moments-{name}-{i}" }, new Vector2(16 + i % 5 * cell.X, 16 + i / 5 * cell.Y) * size, Look: Palette.Intimate);
            Compose($"moments-{name}", new Vector2(5 * cell.X + 16, 4 * cell.Y + 16) * size, size, null, placed);

            // Adjust open under it, with each of the three that move picked; the last outside of an animation.
            var opened = new Placed[4];
            for (var i = 0; i < opened.Length; i++)
            {
                var at = i;
                var open = AtMoment(_ => { }, friend: false);
                Playing(open.Tools, "Mira Sol", at == 1 ? default : Nudged);
                (open.Tools.LineUp.InAnimation, open.Tools.LineUp.Who) = (at < 3, at < 3 ? (LineUpWho)at : LineUpWho.Them);
                opened[i] = new Placed(new IntimateWindow(open, () => true) { WindowName = $"Entwine intimate###moments-adjust-{name}-{i}" }, new Vector2(16 + i * cell.X, 16) * size, Look: Palette.Intimate);
            }

            Compose($"moments-adjust-{name}", new Vector2(4 * cell.X + 16, 400) * size, size, null, opened);
        }

        MouthShows(AtMoment, Check);

        // Every thing in it pressed, on the real flow where that decides.
        var picks = new List<string>();
        var view = AtMoment(_ => { });
        view.PickFinish = pulled => picks.Add($"finish {pulled}");
        view.PickFriendFinish = pulled => picks.Add($"friend finish {pulled}");
        view.PickFriend = i => picks.Add($"friend {i}");
        view.PickSocket = i => picks.Add($"socket {i}");
        view.Climax = () => picks.Add("climax");
        view.Slower = () => { picks.Add("slower"); view.Pace--; };
        view.Faster = () => { picks.Add("faster"); view.Pace++; };
        view.PickAim = i => picks.Add($"aim {i}");
        view.PickFriendAim = i => picks.Add($"friend aim {i}");
        view.Tools.LineUp.Toggle = () => { picks.Add("adjust"); view.Tools.LineUp.On = !view.Tools.LineUp.On; };
        view.Tools.SwitchSync = () => { picks.Add("sync"); view.Tools.SyncKeeps = !view.Tools.SyncKeeps; };
        view.Cum.Cum = () => picks.Add("cum");
        view.SetStay = on => picks.Add($"stay {on}");
        view.SetShot = on => picks.Add($"shot {on}");
        view.Leave = () => picks.Add("leave");
        using var rig = new DeskRig(new IntimateWindow(view, () => true) { WindowName = "Entwine intimate###moments-clicks" }, new Vector2(200, 200), new Vector2(1000, 800));
        rig.Frames(40);
        var menu = rig.Window;
        string Pressed(Vector2 at)
        {
            picks.Clear();
            rig.Click(at);
            return string.Join(", ", picks);
        }

        void Same(string what, string got, string wanted) => Check($"{what}: \"{got}\" for \"{wanted}\"", got == wanted);
        var (pace, whole) = (view.Pace, rig.Size);
        Same("the bar two steps on", Pressed(menu.PaceAt[pace + 2]), "faster, faster");
        Same("and at its slow end", Pressed(menu.PaceAt[0]), string.Join(", ", Enumerable.Repeat("slower", pace + 2)));
        Same("Climax ends inside", Pressed(menu.ActAt), "climax");
        Same("Pull out picks that first", Pressed(menu.PullAt), "finish True, friend finish True, climax");
        (view.PullOut, view.FriendPullOut) = (true, true);
        Same("Climax after a pull-out ends inside again", Pressed(menu.ActAt), "finish False, friend finish False, climax");
        (view.PullOut, view.FriendPullOut) = (false, false);
        Same("outside, where only the partner goes", Pressed(menu.PlaceAt[3]), "socket 2");
        Same("where she is, nothing", Pressed(menu.PlaceAt[0]), "");
        Same("the friend's place opens", Pressed(menu.PlaceAt[2]), "");
        Check("with its depth and a way out, in the same room", menu.TakeOutAt != Vector2.Zero && menu.FriendDepthTo.X > menu.FriendDepthFrom.X + 40f && rig.Size == whole);
        Same("the way back", Pressed(menu.BackAt), "");
        Check("shows the places again", menu.PlaceAt[2] != Vector2.Zero && menu.TakeOutAt == Vector2.Zero);
        Pressed(menu.PlaceAt[2]);
        Same("the way out", Pressed(menu.TakeOutAt), "friend 2");
        view.FriendIn[2] = false;
        Same("an empty place two could go to asks who", Pressed(menu.PlaceAt[1]), "");
        Same("her", Pressed(menu.HereAt), "socket 1");
        Pressed(menu.PlaceAt[1]);
        Same("or the friend", Pressed(menu.FriendHereAt), "friend 1");
        Same("Sync", Pressed(menu.SyncAt), "sync");
        Same("the drop beside the button", Pressed(menu.DropAt), "cum");
        Same("Stay", Pressed(menu.StayAt), "stay True");
        view.Stay = false;
        var (act, stay) = (menu.ActAt, menu.StayAt);
        var places = menu.PlaceAt[0];
        Same("Adjust goes on and opens under the rest", Pressed(menu.LineUpAt), "adjust");
        Check("and nothing above it moves", menu.NudgesShown && menu.ActAt == act && menu.PlaceAt[0] == places && menu.StayAt == stay && rig.Size.X == whole.X && rig.Size.Y > whole.Y + 60f);
        view.Tools.LineUp.Offset = new LineUpOffset(0.1f, 0f, 0f, 0f);
        Same("shut after moving it stays on", Pressed(menu.LineUpAt), "");
        Check("and the size is as it was", view.Tools.LineUp.On && !menu.NudgesShown && rig.Size == whole);
        Same("a click opens it again", Pressed(menu.LineUpAt), "");
        view.Tools.LineUp.Offset = LineUpOffset.Zero;
        Same("shut with nothing moved it is off", menu.NudgesShown ? Pressed(menu.LineUpAt) : "not open", "adjust");
        Check("and gone", !view.Tools.LineUp.On && !menu.NudgesShown && rig.Size == whole);
        var (shotAt, endAt) = (menu.ShotAt, menu.EndAt);
        Same("the camera sign beside the cross is a good shot", Pressed(menu.ShotAt), "shot True");
        rig.Frames(2);
        Check("nothing moved for that", menu.ShotAt == shotAt && menu.EndAt == endAt && rig.Size == whole);
        Same("and the usual camera again", Pressed(menu.ShotAt), "shot False");
        view.Solo = true;
        rig.Frames(2);
        Same("alone just the same", Pressed(menu.ShotAt) + Pressed(menu.ShotAt), "shot Trueshot False");
        view.Solo = false;
        rig.Frames(2);
        Check("with room between it and the cross, and nothing moved", menu.EndAt.X - menu.ShotAt.X > 20f && menu.EndAt.Y == menu.ShotAt.Y && rig.Size == whole);
        view.ShotNote = "the game was patched";
        Same("where it cannot be it does nothing", Pressed(menu.ShotAt), "");
        view.ShotNote = string.Empty;
        Same("the cross asks first", Pressed(menu.EndAt), "");
        rig.Frames(20);
        Same("and then ends it", Pressed(menu.EndAt), "leave");

        // The button never moves, whatever comes; and a second click right after the first does nothing.
        (view.Stage, view.StageTime, view.StageLength, view.MaySlower, view.PullOut) = (IntimateStage.BuildUp, 0.05f, 6f, true, true);
        rig.Frames(1);
        Same("a double click on Climax does not hold back", Pressed(menu.ActAt), "");
        Check($"in the lead-up it is Hold back at the same height ({menu.ActShown}, {menu.ActAt} for {act}, {menu.AimsAt[4]}, {menu.PlaceAt[0]}, {rig.Size} for {whole})", menu.ActShown == "Hold back" && menu.ActAt.Y == act.Y && menu.AimsAt[4] != Vector2.Zero && menu.PlaceAt[0] == Vector2.Zero && rig.Size == whole);
        rig.Frames(40);
        Same("later it holds back", Pressed(menu.ActAt), "slower");
        Same("where it lands", Pressed(menu.AimsAt[2]), "aim 2, friend aim 2");
        Same("not where it does not reach", Pressed(menu.AimsAt[4]), "");
        (view.Stage, view.StageTime, view.StageLength) = (IntimateStage.Climax, 1f, Climax.ClimaxFor);
        rig.Frames(40);
        Same("during it nothing can be pressed", Pressed(menu.ActAt) + Pressed(menu.PaceAt[0]), "");
        Check("and all is where it was", menu.PlaceAt[0] != Vector2.Zero && Pressed(menu.PlaceAt[1]) + Pressed(menu.SyncAt) + Pressed(menu.LineUpAt) == "" && menu.StayAt == stay && menu.ActAt.Y == act.Y && rig.Size == whole);

        // Whatever comes and goes in a round, its size stays: nothing in any more, a note, what can be let out, no Sync.
        (view.Stage, view.StageTime, view.StageLength, view.MayAgain) = (IntimateStage.After, 5f, 4f, true);
        (view.ShowSockets, view.ShowFinish, view.Tools.MaySync, view.Note, view.Cum.MayPushOut, view.Cum.MayCum) = (false, false, false, "No looping animation to slow.", true, false);
        Array.Fill(view.SocketNames, string.Empty);
        rig.Frames(30);
        Check($"nothing in any more, a note and something to let out: the same size ({rig.Size} for {whole}), and the note beside the name (\"{menu.NoteShown}\")", rig.Size == whole && menu.NoteShown.StartsWith("No looping", StringComparison.Ordinal) && menu.PushOutAt == menu.DropAt);

        // The liquid: by the pulses, never back, full at the end and empty when Again is ready.
        var (last, steady) = (IntimateWindow.LiquidAt(IntimateStage.BuildUp, 6f, 6f), true);
        var began = MathF.Abs(IntimateWindow.LiquidAt(IntimateStage.Climax, 0f, 7f) - last) < 1e-3f;
        for (var t = 0f; t < Climax.ClimaxFor; t += 0.02f)
        {
            var now = IntimateWindow.LiquidAt(IntimateStage.Climax, t, 7f);
            (steady, last) = (steady && now >= last - 1e-5f && now <= 1f, now);
        }

        Check($"the liquid goes on from the lead-up, only rises, and is full after the last pulse ({last:F3})", began && steady && last > 0.985f);
        Check("and runs out until Again is ready", IntimateWindow.LiquidAt(IntimateStage.After, 0f, 4f) == 1f && IntimateWindow.LiquidAt(IntimateStage.After, 4f, 4f) == 0f && IntimateWindow.LiquidAt(IntimateStage.Going, 3f, 0f) == 0f);
        var (beats, high) = (0, false);
        for (var t = 0f; t < 6f; t += 0.01f)
        {
            var beat = IntimateWindow.HeartAt(t, 6f);
            beats += beat > 0.4f && !high ? 1 : 0;
            high = beat > 0.4f || high && beat > 0.2f;
        }

        Check($"the heart beats faster to the end ({beats} beats in 6 s) and is no number out of bounds", beats is > 9 and < 18 && IntimateWindow.HeartAt(9f, 6f) is >= 0f and <= 1f && IntimateWindow.HeartAt(1f, 0f) == 0f);
        Console.WriteLine($"new menu: {passed} passed, {failed} failed");
        return failed;
    }
}
