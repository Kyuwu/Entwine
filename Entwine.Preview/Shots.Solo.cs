using System;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The menu of a round alone, full and as a strip: pictures of every stage, its words, its size and its buttons, and that those stay where they are as somebody comes in or goes. </summary>
internal static partial class Shots
{
    private static readonly SoloTouch StrokesSelf = new(SoloHand.Strokes, true, true);

    /// <summary> Returns how many of the checks failed. </summary>
    private static int SoloMenu()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"FAIL  solo menu: {name}");
        }

        SoloShots();
        foreach (var scale in new[] { 1f, 1.5f })
        {
            SoloWords(scale, Check);
        }

        SoloSwap(Check);
        SoloPlayed(Check);
        SoloKeptOut(Check);
        SoloCosts(Check);
        SoloRates(Check);
        SoloWithTheRest(Check);
        SoloLine(Check);
        SoloSmallThings(Check);
        SoloNobodyKeptOut(Check);
        SoloBodies(Check);
        SoloOverAndBack(Check);
        SoloStopped(Check);
        SoloPartnerOff(Check);
        Console.WriteLine($"solo menu: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> A round alone at a moment of the real flow, with a hand at it unless told otherwise. </summary>
    private static IntimateRun SoloRun(SoloTouch touch, bool loops = true, Action<IntimateRun>? then = null, float ring = 0f, bool filled = false)
    {
        var run = new IntimateRun { In = false, Touch = touch, OwnLoop = loops };
        run.Frame();
        run.State.Begin();
        run.Wait(0.5f);
        then?.Invoke(run);
        run.Frame();
        (run.View.Ring, run.View.Cum.Shows, run.View.Cum.MayCum, run.View.Cum.MayPushOut) = (ring, true, true, filled);
        return run;
    }

    private static void SoloShots()
    {
        var stages = new (string File, string Caption, IntimateView View)[]
        {
            ("1-start", "1  Just started", SoloRun(default, loops: false).View),
            ("2-hand", "2  Your hand", SoloRun(StrokesSelf, ring: 0.65f).View),
            ("3-full", "3  The ring is full", SoloRun(StrokesSelf, then: run => run.Press(IntimateButton.Faster).Wait(5f), ring: 1f).View),
            ("4-build-up", "4  Build-up", SoloRun(StrokesSelf, then: run => run.Press(IntimateButton.Climax).Wait(3f), ring: 1f).View),
            ("5-climax", "5  Climax", SoloRun(StrokesSelf, then: run => run.To(IntimatePhase.Climax).Wait(1f), ring: 1f).View),
            ("6-after", "6  Afterwards, filled", SoloRun(default, then: run => run.To(IntimatePhase.After).Wait(5f), filled: true).View),
        };

        var menuAt = new Vector2(24, 24);
        foreach (var (file, _, view) in stages)
        {
            Compose($"solo-full-{file}", new Vector2(376, 380), 1f, null,
                new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###solo-full-{file}" }, menuAt, Look: Palette.Intimate, Before: () => view.Compact = false));
            Compose($"solo-strip-{file}", new Vector2(460, 100), 1f, null,
                new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###solo-strip-{file}" }, menuAt, Look: Palette.Intimate, Before: () => view.Compact = true));
        }

        // The floating friend out and in the vagina: its row under the menu moves it to the anus or the mouth, and the one it is in takes it out.
        var friend = SoloRun(new SoloTouch(SoloHand.Friend, false, true), loops: false, ring: 0.4f).View;
        (friend.ShowFriend, friend.FriendIn[0], friend.FriendReach[0], friend.FriendReach[1], friend.FriendReach[2]) = (true, true, true, true, true);
        (friend.FriendCums, friend.FriendPullOut, friend.FriendDepth, friend.FriendAim) = (true, true, 0.8f, 1);
        Compose("solo-full-friend", new Vector2(376, 510), 1f, null,
            new Placed(new IntimateWindow(friend, () => true) { WindowName = "Entwine intimate###solo-full-friend" }, menuAt, Look: Palette.Intimate, Before: () => friend.Compact = false));

        // In a round with somebody, who has the vagina: two friends in the others, and hers off in their row.
        var both = Moment(_ => { });
        (both.ShowSockets, both.SocketNames[0], both.SocketNames[1], both.SocketIn, both.MayPickSocket, both.SocketReach[0], both.SocketReach[1]) = (true, "Vagina", "Anus", 0, true, true, true);
        (both.ShowFinish, both.MayFinish) = (true, true);
        (both.ShowFriend, both.FriendsOut, both.FriendTaken[0], both.FriendIn[1], both.FriendIn[2]) = (true, 3, true, true, true);
        (both.FriendReach[0], both.FriendReach[1], both.FriendReach[2], both.FriendCums) = (true, true, true, true);
        Compose("solo-full-friends-with", new Vector2(376, 600), 1f, null,
            new Placed(new IntimateWindow(both, () => true) { WindowName = "Entwine intimate###solo-full-friends-with" }, menuAt, Look: Palette.Intimate, Before: () => both.Compact = false));

        var cell = new Vector2(400, 340);
        var stripTop = 44 + cell.Y + 30;
        var sheet = new Placed[stages.Length * 2];
        for (var i = 0; i < stages.Length; i++)
        {
            var view = stages[i].View;
            sheet[i * 2] = new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###solo-sheet-full-{i}" }, new Vector2(20 + i * cell.X, 44), Look: Palette.Intimate, Before: () => view.Compact = false);
            sheet[i * 2 + 1] = new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###solo-sheet-strip-{i}" }, new Vector2(20 + i * cell.X, stripTop), Look: Palette.Intimate, Before: () => view.Compact = true);
        }

        Compose("solo-all-stages", new Vector2(20 + cell.X * stages.Length, stripTop + 90), 1f, list =>
        {
            for (var i = 0; i < stages.Length; i++)
                list.AddText(new Vector2(22 + i * cell.X, 20), 0xFFFFFFFF, stages[i].Caption);
        }, sheet);
    }

    private static void SoloWords(float scale, Action<string, bool> check)
    {
        var word = scale == 1f ? "usual size" : "1.5x";
        var run = SoloRun(StrokesSelf, ring: 0.4f);
        var leaves = 0;
        run.View.Leave = () => leaves++;
        var menu = new IntimateWindow(run.View, () => true) { WindowName = $"Entwine intimate###solo-words-{scale}" };
        using var rig = new ToolsRig(menu, new Vector2(800, 600) * scale, new Vector2(24, 24) * scale, null, scale, Palette.Intimate, () =>
        {
            lock (run.Gate)
                run.Fill();
        });

        rig.Frames(6);
        check($"{word}: the title is \"{menu.NameShown}\", under it \"{menu.PaceShown}\", and the line says \"{menu.StatusShown}\"",
            menu.NameShown == "Solo" && menu.PaceShown == "Pairs near see it too" && menu.StatusShown == "The pace moves your right hand.");
        check($"{word}: no role line, no Into, no Finish, no Sync, no Line up and no Cum button; Climax is the one button for it",
            menu.RoleShown.Length == 0 && menu.SocketAt.All(at => at == Vector2.Zero) && menu.FinishAt.All(at => at == Vector2.Zero) && menu.SyncAt == Vector2.Zero && menu.LineUpAt == Vector2.Zero
            && menu.CumAt == Vector2.Zero && menu.PushOutAt == Vector2.Zero && menu.ToolsWhyShown.Length == 0);
        var size = rig.Size / scale;
        check($"{word}: it is {size.X:F0} by {size.Y:F0}", size.X is > 320f and < 336f && size.Y is > 250f and < 300f);

        run.View.OnlyHere = true;
        rig.Frames(3);
        check($"{word}: with pairing off, or with the floating friend moving it, it says \"{menu.PaceShown}\"", menu.PaceShown == "Only on your screen");
        run.View.OnlyHere = false;

        run.View.Cum.MayPushOut = true;
        rig.Frames(4);
        check($"{word}: filled, Push out shows across the bottom ({rig.Size.Y / scale - size.Y:F0} more)", menu.PushOutAt != Vector2.Zero && menu.CumAt == Vector2.Zero);
        run.View.Cum.MayPushOut = false;
        rig.Frames(4);

        rig.Click(menu.FasterAt);
        rig.Click(menu.MiddleAt);
        rig.Frames(2);
        check($"{word}: Faster and Climax do what they say ({run.State.Flow.Step}, {run.View.Stage}: \"{menu.StatusShown}\")", run.State.Flow is { Step: 4, HasClimax: true } && run.View.Stage == IntimateStage.BuildUp);
        rig.Click(menu.SlowerAt);
        rig.Frames(2);
        check($"{word}: Slower holds back (\"{menu.StatusShown}\")", run.State.Flow is { Step: 3, HasClimax: false } && menu.StatusShown == "You held back.");

        rig.Click(menu.EndAt);
        rig.Frames(30);
        check($"{word}: the cross asks first (\"{menu.PaceShown}\")", menu.EndArmed && leaves == 0 && menu.PaceShown == IntimateWindow.EndSureSolo);
        rig.Click(menu.EndAt);
        check($"{word}: a second click ends it", leaves == 1);
    }

    /// <summary> Somebody comes in and goes again, with the window placed as the game places it. </summary>
    private static void SoloSwap(Action<string, bool> check)
    {
        var run = SoloRun(StrokesSelf);
        run.Sockets = BothInReach;
        var menu = new IntimateWindow(run.View, () => true) { WindowName = "Entwine intimate###solo-swap" };
        using var rig = new DeskRig(menu, new Vector2(300, 300), new Vector2(1000, 900));
        void Frames(int count)
        {
            for (var k = 0; k < count; k++)
            {
                run.Frame();
                rig.Frames(1);
            }
        }

        Frames(8);
        var (slower, middle, faster) = (menu.SlowerAt, menu.MiddleAt, menu.FasterAt);
        float Off() => MathF.Max(Vector2.Distance(slower, menu.SlowerAt), MathF.Max(Vector2.Distance(middle, menu.MiddleAt), Vector2.Distance(faster, menu.FasterAt)));
        run.In = true;
        Frames(120);
        var with = menu.NameShown == "Mira Sol" && menu.RoleShown.Length > 0 && menu.SocketAt[0] != Vector2.Zero;
        check($"somebody comes in: the menu is the one for two ({with}), and Slower, Climax and Faster are where they were ({Off():F1} px off)", with && Off() <= 1f);
        run.In = false;
        Frames((int)(60 * (IntimateWatch.EndAfter + 1f)));
        check($"they go: alone again (\"{menu.NameShown}\"), the buttons still there ({Off():F1} px off)", menu.NameShown == "Solo" && Off() <= 1f);
    }

    /// <summary> A round alone with the whole plugin: started, stroked, come, ended; and what keeps it from starting. </summary>
    private static void SoloPlayed(Action<string, bool> check)
    {
        ConditionFlag? busy = null;
        var condition = typeof(Plugin).GetProperty(nameof(Plugin.Condition), BindingFlags.NonPublic | BindingFlags.Static)!;
        var plainCondition = condition.GetValue(null);
        using var scene = new PlayedScene(together: false);
        condition.SetValue(null, Stand.Make<ICondition>((method, args) => method.Name == "get_Item" && args is { Length: 1 } && args[0] is ConditionFlag flag ? flag == busy : null));
        try
        {
            var (game, service, state) = (scene.Game, scene.Service, scene.State);
            var (view, mine) = (service.View, scene.Mine.Member);
            service.Pace = scene.Pace;
            game.Config.AdultContent = game.Config.IntimateMode = true;
            mine.Looping = true;
            scene.Each = service.Tick;
            scene.Run(1f);
            game.Command("intimate");
            scene.Frame();
            check($"the whole plugin: /entwine intimate has it on alone (\"{game.Chat.LastOrDefault()}\"; \"{scene.Log.LastOrDefault()}\"), with its menu and its look",
                state.Solo && service.Window.IsOpen && view is { Active: true, Solo: true, Partner: "" } && ReferenceEquals(Theme.Look, Palette.Intimate) && scene.Log.LastOrDefault() == "intimate mode: on, alone (started from the menu)");
            check("the whole plugin: nobody is told of it, and nothing said by somebody else is taken",
                !service.TryShare(out _) && !service.Hear(5, 1005, IntimateWire.Says.On, new IntimateShared(4, 1, false, 0), 50, true) && state.Flow.Step == 3);

            scene.Run(0.5f);
            view.Faster?.Invoke();
            view.Faster?.Invoke();
            scene.Run(2f);
            var emote = (view.Moves, scene.Pace.Written[^1].Speed);
            var here = (Together: scene.Brio.Member.Runtime.Climax, Status: service.Status);
            check($"the whole plugin: the pace moves the user's emote ({emote.Moves}, x{emote.Speed:F2}), nobody else is handed anything, and it is with nobody (\"{here.Status.With}\")",
                emote.Moves == SoloMoves.Emote && emote.Speed > 1.5f && here.Together.Equals(default(ClimaxBody)) && here.Status is { Running: true, With: "" });

            // The user's own hand, with Touch myself off as it comes.
            var shaft = mine.Runtime.Spots.Find(spot => spot.IsShaft)?.Setup.Name ?? "Penis";
            var asked = !game.Config.ActsOnSelf && game.Deformer.AskAct(mine, true, mine, shaft, ActKind.Hold, 77001, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            scene.Each = () =>
            {
                service.Tick();
                game.Deformer.HoldOn(mine, true, 77001, Vector2.Zero, Vector3.Zero);
            };
            scene.Run(4f);
            var hand = mine.Runtime.Hands.Find(limb => limb is { Standard: true, IsRight: true });
            var ring = view.Ring;
            check($"the whole plugin: a hold on oneself is let in a round alone ({asked}), strokes by itself ({state.Touch.Does}), the menu says so ({view.Moves}), the emote goes back to its own speed (x{scene.Pace.Written[^1].Speed:F2}) and the ring fills ({ring:F3})",
                asked && hand?.Act is { Phase: ActPhase.Held } && state.Touch is { Does: SoloHand.Strokes, Own: true, Penis: true } && view.Moves == SoloMoves.RightHand && MathF.Abs(scene.Pace.Written[^1].Speed - 1f) < 0.02f && ring > 0.01f
                && mine.Runtime.Tempo > 1.5f);

            view.Climax?.Invoke();
            var climax = scene.Until(() => state.Now.Phase == IntimatePhase.Climax, 10f);
            scene.Run(1.5f);
            var tempo = mine.Runtime.Tempo;
            check($"the whole plugin: Climax comes after {climax:F1} s, the user's body has it as the one who gives (pulse {mine.Runtime.Climax.PulseNumber}), the hand holds nearly still in the pulses (x{tempo:F2}), nobody else has any of it",
                mine.Runtime.Climax is { PulseNumber: >= 1, Gives: true, Level: > 0.9f } && tempo < 0.4f && scene.Brio.Member.Runtime.Climax.Equals(default(ClimaxBody)) && view.PaceLabel == "Coming");
            scene.Until(() => state.Now.Phase == IntimatePhase.After, 10f);
            scene.Run(0.3f);
            check($"the whole plugin: afterwards the ring is empty again ({view.Ring:F2}), and it goes on", view.Ring == 0f && state.Solo);

            var toasts = game.Plugin.Toasts.All.Count;
            service.EndRound();
            scene.Run(2f);
            check($"the whole plugin: the cross ends it with no toast, the hand comes off as Touch myself is off ({hand?.Act?.Phase.ToString() ?? "none"}), and the look is the everyday one",
                !state.Active && game.Plugin.Toasts.All.Count == toasts && hand?.Act == null && ReferenceEquals(Theme.Look, Palette.Entwine) && !mine.Runtime.Spots.Exists(spot => spot.IsShaft && !mine.Runtime.Setup.Spots!.Contains(spot.Setup)));
            scene.Each = service.Tick;

            game.Config.OffInDuty = false;
            busy = ConditionFlag.InCombat;
            scene.Frame();
            game.Command("intimate");
            scene.Frame();
            var refused = game.Chat.LastOrDefault();
            busy = null;
            scene.Frame();
            game.Command("intimate");
            scene.Run(1f);
            var started = state.Solo;
            busy = ConditionFlag.InCombat;
            scene.Frame();
            check($"the whole plugin: it cannot be started in a fight (\"{refused}\"), and one ends it at once (\"{scene.Log.LastOrDefault()}\")", refused == "[Entwine] Not in a fight." && started && !state.Active);
            busy = null;
            scene.Run(1f);

            game.Command("intimate");
            scene.Run(1f);
            started = state.Solo;
            typeof(IntimateService).GetMethod("OnZone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(service, [1u]);
            scene.Frame();
            check($"the whole plugin: a change of zone ends it (\"{scene.Log.LastOrDefault()}\")", started && !state.Active);

            // A body kept out of adult content that hugs the user.
            scene.Cleo.Member.Runtime.NoAdult = true;
            foreach (var name in new[] { "Aria Vale", "Cleo Wren" })
                game.Config.SetupFor(name).Hugs = true;
            game.Command("intimate");
            scene.Run(1f);
            started = state.Solo;
            scene.Cleo.Character.Place(new Vector3(0f, 0f, 0.34f), 180f, 1f);
            var ended = scene.Until(() => !state.Active, 6f);
            scene.Run(1f);
            game.Command("intimate");
            scene.Frame();
            check($"the whole plugin: a body kept out of it hugs the user: it ends {ended:F1} s after and cannot be started (\"{game.Chat.LastOrDefault()}\")",
                started && float.IsFinite(ended) && !state.Active && game.Chat.LastOrDefault() == "[Entwine] Not while a body that takes no part is with you.");
        }
        finally
        {
            condition.SetValue(null, plainCondition);
            Theme.Snap(Palette.Entwine);
        }
    }

    /// <summary> In the middle of a climax alone the user's look, or a switch, takes them out of it: over in that frame, with nothing left behind. </summary>
    private static void SoloKeptOut(Action<string, bool> check)
    {
        foreach (var (what, let) in new (string, Action<PlayedScene, bool>)[]
                 {
                     ("the user's look becomes one that takes no part", (scene, on) => scene.Mine.Member.Runtime.NoAdult = !on),
                     ("adult content goes off", (scene, on) => scene.Game.Config.AdultContent = on),
                     ("intimate mode goes off", (scene, on) => scene.Game.Config.IntimateMode = on),
                     ("Entwine goes off", (scene, on) => scene.Game.Config.Enabled = on),
                 })
        {
            using var scene = new PlayedScene(together: false);
            var (game, service, state, mine) = (scene.Game, scene.Service, scene.State, scene.Mine.Member);
            service.Pace = scene.Pace;
            game.Config.AdultContent = game.Config.IntimateMode = game.Config.CumEnabled = game.StepsCum = true;
            mine.Looping = true;
            scene.Each = service.Tick;
            scene.Run(1f);
            game.Command("intimate");
            scene.Run(0.5f);
            var shaft = mine.Runtime.Spots.Find(spot => spot.IsShaft)?.Setup.Name ?? "Penis";
            game.Deformer.AskAct(mine, true, mine, shaft, ActKind.Hold, 77002, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            scene.Each = () =>
            {
                service.Tick();
                game.Deformer.HoldOn(mine, true, 77002, Vector2.Zero, Vector3.Zero);
            };
            scene.Run(2f);
            service.View.Climax?.Invoke();
            scene.Until(() => state.Now.Phase == IntimatePhase.Climax, 10f);
            scene.Run(1.8f);
            var hand = mine.Runtime.Hands.Find(limb => limb is { Standard: true, IsRight: true });
            var views = new Entwine.Cum.CumPieceView[4096];
            var pieces = game.Plugin.Cum.Sim.Pieces(views);
            var on = state.Solo && hand?.Act is { Phase: ActPhase.Held } && mine.Runtime.Climax.Level > 0.5f && pieces > 0;

            let(scene, false);
            scene.Frame();
            var over = !state.Active && !state.Touch.Moves && (!mine.Runtime.NoAdult || scene.NobodyHanded);
            scene.Run(0.1f);
            var places = mine.Runtime.Spots.Count(spot => !mine.Runtime.Setup.Spots!.Contains(spot.Setup));
            scene.Run(2f);
            // With only the mode off, cum stays on: what was shot stays where it landed, as in any round.
            var intimateOnly = what.StartsWith("intimate mode", StringComparison.Ordinal);
            var left = string.Join(", ", new (string, bool)[]
            {
                ("a climax", !scene.NobodyHanded), ("a hold", hand?.Act != null), ("the look", !ReferenceEquals(Theme.Look, Palette.Entwine)), ("the menu", service.Window.IsOpen && service.Window.DrawConditions()),
                ("something of it on them or in the air", !(intimateOnly || game.Plugin.Cum.Sim.Pieces(views) == 0)), ("the speed", scene.Pace.GaveBack == 0), ("the hand's pace", mine.Runtime.Tempo != 1f), ("places", mine.Runtime.OwnPlaces),
            }.Where(one => one.Item2).Select(one => one.Item1));
            var answer = service.OpenMenu();
            scene.Run(0.5f);
            var refused = !state.Active && answer is IntimateService.MenuAsked.NotNow or IntimateService.MenuAsked.NotOn;

            let(scene, true);
            scene.Run(0.5f);
            var stays = !state.Active;
            game.Command("intimate");
            scene.Run(0.5f);
            check($"{what} in the middle of a climax ({on}, {pieces} pieces out): over in that frame ({over}), {places} private places left, left behind: {(left.Length > 0 ? left : "nothing")}, no start ({answer}); given back it stays off until asked ({stays}, {state.Solo})",
                on && over && places == 0 && left.Length == 0 && refused && stays && state.Solo);
        }

        // One that takes no part stands where a partner would, and then only near.
        using var near = new PlayedScene(together: false);
        near.Game.Config.AdultContent = near.Game.Config.IntimateMode = true;
        near.Mine.Member.Looping = true;
        near.Brio.Member.Runtime.NoAdult = true;
        near.Run(1f);
        near.Game.Command("intimate");
        near.Run(3f);
        var alone = near.State.Solo;
        near.Together();
        near.Frame();
        var gone = !near.State.Active;
        near.Game.Command("intimate");
        near.Run(3f);
        check($"one that takes no part, 1.5 m off: it goes on alone ({alone}); standing right there: over in that frame ({gone}), never a partner, and no start (\"{near.Game.Chat.LastOrDefault()}\")",
            alone && gone && !near.State.Active && near.State.Partner == null && !near.In);
    }

    /// <summary> What a round alone makes the frame allocate, beside the same scene with the mode waiting and beside a round with a partner. </summary>
    private static void SoloCosts(Action<string, bool> check)
    {
        static (float Bytes, float Micros) Cost(PlayedScene scene)
        {
            scene.Run(3f);
            var (before, began) = (GC.GetAllocatedBytesForCurrentThread(), Stopwatch.GetTimestamp());
            scene.Run(10f);
            return ((GC.GetAllocatedBytesForCurrentThread() - before) / 600f, (float)Stopwatch.GetElapsedTime(began).TotalMicroseconds / 600f);
        }

        static PlayedScene Ready(bool together)
        {
            var scene = new PlayedScene(together);
            (scene.Game.Config.AdultContent, scene.Game.Config.IntimateMode, scene.Mine.Member.Looping) = (true, true, true);
            scene.Service.Pace = scene.Pace;
            scene.Pace.Written.Capacity = 4000;
            scene.Each = scene.Service.Tick;
            scene.Run(1f);
            return scene;
        }

        using var waits = Ready(false);
        var waiting = Cost(waits);
        using var two = Ready(true);
        var pair = Cost(two);
        using var one = Ready(false);
        one.Game.Command("intimate");
        one.Run(0.5f);
        var shaft = one.Mine.Member.Runtime.Spots.Find(spot => spot.IsShaft)?.Setup.Name ?? "Penis";
        one.Game.Deformer.AskAct(one.Mine.Member, true, one.Mine.Member, shaft, ActKind.Hold, 77003, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
        one.Each = () =>
        {
            one.Service.Tick();
            one.Game.Deformer.HoldOn(one.Mine.Member, true, 77003, Vector2.Zero, Vector3.Zero);
        };
        var alone = Cost(one);
        var words = $"a frame alone with a hand at it: {alone.Bytes:F0} bytes and {alone.Micros:F0} us; waiting {waiting.Bytes:F0} and {waiting.Micros:F0}, with a partner {pair.Bytes:F0} and {pair.Micros:F0}";
        Console.WriteLine($"  {words}");
        check(words,
            one.State.Solo && two.State.Partner != null && !waits.State.Active && alone.Bytes < MathF.Max(waiting.Bytes, pair.Bytes) + 64f);
    }

    /// <summary> The same round alone at other frame rates, and one with a freeze of five seconds in the middle: the same times, and no jump. </summary>
    private static void SoloRates(Action<string, bool> check)
    {
        (float Climax, float Ring, float Tempo, float Speed, bool Ended) Play(int fps, bool freeze)
        {
            using var scene = new PlayedScene(together: false, fps: fps);
            var (game, state, mine) = (scene.Game, scene.State, scene.Mine.Member);
            scene.Service.Pace = scene.Pace;
            (game.Config.AdultContent, game.Config.IntimateMode, mine.Looping) = (true, true, true);
            scene.Each = scene.Service.Tick;
            scene.Run(1f);
            game.Command("intimate");
            scene.Run(0.5f);
            var shaft = mine.Runtime.Spots.Find(spot => spot.IsShaft)?.Setup.Name ?? "Penis";
            game.Deformer.AskAct(mine, true, mine, shaft, ActKind.Hold, 77004, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            scene.Each = () =>
            {
                scene.Service.Tick();
                game.Deformer.HoldOn(mine, true, 77004, Vector2.Zero, Vector3.Zero);
            };
            scene.Run(6f);
            scene.Service.View.Faster?.Invoke();
            scene.Run(3f);
            if (freeze)
            {
                // The game stood still: its clock went on, nothing was drawn, and the next frame says it took long.
                scene.Micros += 5_000_000;
                game.Frame(5f);
                scene.Frame();
            }

            var (ring, tempo) = (scene.Service.View.Ring, mine.Runtime.Tempo);
            scene.Service.View.Climax?.Invoke();
            var climax = scene.Until(() => state.Now.Phase == IntimatePhase.Climax, 12f);
            scene.Until(() => state.Now.Phase == IntimatePhase.After, 10f);
            scene.Service.EndRound();
            scene.Run(1.5f);
            return (climax, ring, tempo, scene.Pace.GaveBack, !state.Active && scene.NobodyHanded);
        }

        var usual = Play(60, false);
        foreach (var (fps, freeze) in new[] { (20, false), (30, false), (144, false), (60, true) })
        {
            var one = Play(fps, freeze);
            check($"at {fps} frames a second{(freeze ? " with a freeze of 5 s" : string.Empty)}: the climax comes {one.Climax:F1} s after the press ({usual.Climax:F1} at 60), the ring stands at {one.Ring:F3} ({usual.Ring:F3}), the hand goes x{one.Tempo:F2} ({usual.Tempo:F2}), and it ends clean ({one.Ended})",
                MathF.Abs(one.Climax - usual.Climax) < 0.2f && MathF.Abs(one.Ring - usual.Ring) < (freeze ? 0.06f : 0.01f) && MathF.Abs(one.Tempo - usual.Tempo) < 0.05f && one is { Ended: true, Speed: > 0 });
        }
    }

    /// <summary> A round alone beside the rest of the plugin: somebody comes close, hugs and kisses, and goes again, while a hand is at oneself; nothing lets go, doubles or jumps. </summary>
    private static void SoloWithTheRest(Action<string, bool> check)
    {
        using var scene = new PlayedScene(together: false, hugs: true);
        var (game, state) = (scene.Game, scene.State);
        var (mine, hers) = (scene.Mine.Member, scene.Brio.Member);
        scene.Service.Pace = scene.Pace;
        (game.Config.AdultContent, game.Config.IntimateMode, mine.Looping) = (true, true, true);
        foreach (var name in new[] { "Aria Vale", "Brio Two" })
            (game.Config.SetupFor(name).Kiss, game.Config.SetupFor(name).Holding) = (true, true);
        scene.Each = scene.Service.Tick;
        scene.Run(1f);
        game.Command("intimate");
        scene.Run(0.5f);
        var shaft = mine.Runtime.Spots.Find(spot => spot.IsShaft)?.Setup.Name ?? "Penis";
        game.Deformer.AskAct(mine, true, mine, shaft, ActKind.Hold, 77005, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
        var hand = mine.Runtime.Hands.Find(limb => limb is { Standard: true, IsRight: true })!;
        var watched = new[] { "j_te_r", "j_te_l", "j_kao" };
        var was = watched.Select(bone => scene.Mine.Character.Now(bone).Pos).ToArray();
        var (jump, jumpAt, lost, doubles, handed, hugged, kissed, swapped) = (0f, string.Empty, 0, 0, 0, 0f, 0f, 0);
        scene.Each = () =>
        {
            scene.Service.Tick();
            game.Deformer.HoldOn(mine, true, 77005, Vector2.Zero, Vector3.Zero);
            for (var k = 0; k < watched.Length; k++)
            {
                var now = scene.Mine.Character.Now(watched[k]).Pos;
                if (Vector3.Distance(now, was[k]) > jump)
                    (jump, jumpAt) = (Vector3.Distance(now, was[k]), $"{watched[k]} at {scene.Seconds:F1} s");
                was[k] = now;
            }

            lost += hand.Act is { Phase: not ActPhase.Return } ? 0 : 1;
            doubles += mine.Runtime.Hands.Exists(h => (h.Hugging ? 1 : 0) + (h.Partner != null ? 1 : 0) + (h.Act != null ? 1 : 0) > 1) ? 1 : 0;
            handed += hers.Runtime.Climax.Equals(default(ClimaxBody)) ? 0 : 1;
            swapped += state.Solo ? 0 : 1;
            (hugged, kissed) = (MathF.Max(hugged, mine.Runtime.HugWeight), MathF.Max(kissed, mine.Runtime.KissWeight));
        };
        scene.Run(3f);
        (jump, lost) = (0f, 0);
        for (var k = 1; k <= 60; k++)
        {
            scene.Brio.Character.Place(new Vector3(0.02f, 0f, 1.5f - 1.16f * k / 60f), 180f, 1f);
            scene.Frame();
        }

        scene.Run(4f);
        var close = $"hug {hugged:F2}, kiss {kissed:F2}";
        scene.Service.View.Climax?.Invoke();
        scene.Until(() => state.Now.Phase == IntimatePhase.After, 16f);
        for (var k = 1; k <= 60; k++)
        {
            scene.Brio.Character.Place(new Vector3(0.02f, 0f, 0.34f + 1.16f * k / 60f), 180f, 1f);
            scene.Frame();
        }

        scene.Run(3f);
        var words = $"alone with a hand at oneself, somebody comes and hugs and kisses ({close}), through a climax, and goes: the hand is off for {lost} frames, a hand does two things in {doubles}, "
                    + $"the other body is handed something in {handed}, not alone in {swapped}, the fastest hand or head {jump * 100f:F1} cm a frame ({jumpAt}), afterwards hug {mine.Runtime.HugWeight:F2}, kiss {mine.Runtime.KissWeight:F2}";
        Console.WriteLine($"  {words}");
        check(words, state.Solo && hugged > 0.9f && kissed > 0.9f && lost == 0 && doubles == 0 && handed == 0 && swapped == 0 && jump < 0.05f && mine.Runtime is { HugWeight: 0f, KissWeight: 0f });
    }

    /// <summary> The menu's line follows what the pace moves, with nothing pressed. </summary>
    private static void SoloLine(Action<string, bool> check)
    {
        var run = SoloRun(default, loops: false);
        var menu = new IntimateWindow(run.View, () => true) { WindowName = "Entwine intimate###solo-line" };
        using var rig = new ToolsRig(menu, new Vector2(800, 600), new Vector2(24, 24), null, 1f, Palette.Intimate, run.Frame);
        string Line(SoloTouch touch, bool loops)
        {
            (run.Touch, run.OwnLoop) = (touch, loops);
            rig.Frames(10);
            return menu.StatusShown;
        }

        var lines = new[] { Line(default, false), Line(default, true), Line(StrokesSelf, true), Line(StrokesSelf with { Right = false }, true), Line(default, true), Line(default, false) };
        check($"the menu's line goes along with what the pace moves ({string.Join(" / ", lines)})",
            lines.SequenceEqual(["Touch yourself, or play a looping emote.", "The pace moves your emote.", "The pace moves your right hand.", "The pace moves your left hand.", "The pace moves your emote.", "Touch yourself, or play a looping emote."]));
    }

    /// <summary> Small things round a round alone: what is told once, what is left of a partner, a key that was typed, and a pace that cannot be set. </summary>
    private static void SoloSmallThings(Action<string, bool> check)
    {
        PlayedScene Ready(bool together = false)
        {
            var scene = new PlayedScene(together);
            (scene.Game.Config.AdultContent, scene.Game.Config.IntimateMode, scene.Game.Config.CumEnabled, scene.Mine.Member.Looping) = (true, true, true, true);
            scene.Service.Pace = scene.Pace;
            scene.Each = scene.Service.Tick;
            scene.Run(1f);
            return scene;
        }

        // The user's character is drawn anew in the middle of a climax alone.
        using (var scene = Ready())
        {
            scene.Game.StepsCum = true;
            scene.Game.Command("intimate");
            scene.Run(0.5f);
            var (seen, told) = (0, 0);
            scene.Each = () =>
            {
                scene.Service.Tick();
                told += scene.Game.Plugin.Cum.NewsFor(ref seen, out _) ? 1 : 0;
            };
            scene.Run(0.1f);
            told = 0;
            scene.Service.View.Climax?.Invoke();
            scene.Until(() => scene.State.Now.Phase == IntimatePhase.Climax, 10f);
            scene.Run(1.5f);
            var before = told;
            scene.Mine.Member.Present = false;
            scene.Run(0.4f);
            scene.Mine.Member.Present = true;
            scene.Run(6f);
            check($"drawn anew in the middle of a climax alone, pairs are told once ({before} before, {told} in all), and the round goes on ({scene.State.Solo})", before == 1 && told == 1 && scene.State.Solo);
        }

        // Somebody's countdown, and their walking off, are nothing of the round that goes on alone.
        using (var scene = Ready())
        {
            var (service, state) = (scene.Service, scene.State);
            scene.Game.Command("intimate");
            scene.Run(0.5f);
            scene.Together();
            scene.Until(() => state.Partner != null, 5f);
            scene.Run(1f);
            service.Hear(5, 1005, IntimateWire.Says.On, new IntimateShared(0, 3, false, 0) with { RisingIn = 60_000 }, 0, true);
            scene.Run(0.5f);
            var counts = service.View.AutoNote;
            scene.Away();
            scene.Until(() => state.Solo, 20f);
            scene.Run(0.2f);
            var (after, written) = (service.View.AutoNote, scene.Pace.Written.Count);
            service.View.Faster?.Invoke();
            scene.Run(2f);
            var fast = scene.Pace.Written[^1].Speed;
            service.Moved("Brio Two");
            scene.Run(0.5f);
            var still = scene.Pace.Written[^1];
            check($"their countdown (\"{counts}\") ends with them (\"{after}\"), and as they walk off the pace keeps the user's emote (x{fast:F2}, then x{still.Speed:F2}, {still.Own.Paced})",
                counts.StartsWith("Building up", StringComparison.Ordinal) && after.Length == 0 && fast > 1.1f && MathF.Abs(still.Speed - fast) < 0.01f && still.Own.Paced && scene.Pace.Written.Count > written);

            scene.Pace.Works = false;
            scene.Run(0.2f);
            var note = service.View.Note;
            scene.Pace.Works = true;
            scene.Run(0.2f);
            check($"with an emote whose speed cannot be set the menu says so (\"{note}\"), else nothing (\"{service.View.Note}\")", note == IntimateBridge.NoSpeedNote && service.View.Note.Length == 0);

            service.EndRound();
            scene.Frame();
            check($"ended alone, the tab does not ask to pull out ({service.Status.Left})", !service.Status.Left && !state.Active);
        }

        // The menu's key, a plain letter: typed as the last of a chat line it does nothing.
        using (var scene = Ready())
        {
            var keyboard = new System.Collections.Generic.HashSet<int>();
            var (windowsKeys, typing) = (Hotkeys.KeyHeld, true);
            Hotkeys.KeyHeld = keyboard.Contains;
            try
            {
                (scene.Game.Config.KeyBinds ??= [])[Hotkeys.Menu] = new KeyChord { Key = (int)Dalamud.Bindings.ImGui.ImGuiKey.N };
                scene.Game.Plugin.Acts.Typing = () => typing;
                scene.Each = () =>
                {
                    scene.Service.Tick();
                    scene.Game.Plugin.Hotkeys.Tick();
                };
                keyboard.Add(0x4E);
                scene.Run(0.1f);
                typing = false;
                scene.Run(0.1f);
                var typed = scene.State.Active;
                keyboard.Clear();
                scene.Run(0.1f);
                keyboard.Add(0x4E);
                scene.Run(0.1f);
                check($"the menu's key still down as the chat closes was typed ({typed}); pressed after, it starts ({scene.State.Solo})", !typed && scene.State.Solo);
            }
            finally
            {
                Hotkeys.KeyHeld = windowsKeys;
            }
        }
    }

    /// <summary> Somebody who takes no part is there: no press of Cum, none a pair told of goes on, and no round of two either while they are in one's hands. </summary>
    private static void SoloNobodyKeptOut(Action<string, bool> check)
    {
        using (var scene = new PlayedScene(together: false))
        {
            var (game, cum) = (scene.Game, scene.Game.Plugin.Cum);
            (game.Config.AdultContent, game.Config.IntimateMode, game.Config.CumEnabled, game.StepsCum) = (true, true, true, true);
            scene.Cleo.Member.Runtime.NoAdult = true;
            scene.Run(0.5f);
            var shots = 0;
            void Hear(string line) => shots += line.StartsWith("cum: shot", StringComparison.Ordinal) ? 1 : 0;
            FileLog.Heard += Hear;

            // A press goes by the clock on the wall.
            void Live(Func<bool> until, float most)
            {
                for (var watch = Stopwatch.StartNew(); watch.Elapsed.TotalSeconds < most && !until(); System.Threading.Thread.Sleep(8))
                    scene.Frame();
            }

            try
            {
                var free = cum.Shoot();
                Live(() => shots >= 2, 6f);
                var before = shots;
                scene.Cleo.Character.Place(new Vector3(0.7f, 0f, 0f), 270f, 1f);
                Live(() => false, 2.5f);
                var after = shots;
                var with = cum.Shoot();
                Live(() => false, 1f);
                check($"Cum with nobody near (\"{free}\"): {before} of six are out as a Lalafell comes and {after - before} more follow; with one there: \"{with}\" ({shots - after} more)",
                    free == Entwine.Cum.CumService.Cumming && before >= 2 && after == before && with == "Not while a body that takes no part is with you." && shots == after);

                // Push out is held back as Cum is, and the menu's two buttons with them: Cum is dim and says why, Push out is gone.
                var push = cum.PushOut();
                var view = new CumView();
                cum.FillView(view);
                check($"with one there Push out says \"{push}\"; on the menu Cum shows ({view.Shows}) and can be pressed ({view.MayCum}), its hover: \"{view.WhyNot}\"; Push out shows ({view.MayPushOut})",
                    push == Entwine.Cum.CumService.KeptOutWords && view is { Shows: true, MayCum: false, MayPushOut: false } && view.WhyNot == Entwine.Cum.CumService.KeptOutWords);
            }
            finally
            {
                FileLog.Heard -= Hear;
            }
        }

        using (var scene = new PlayedScene())
        {
            var (game, state) = (scene.Game, scene.State);
            (game.Config.AdultContent, game.Config.IntimateMode) = (true, true);
            scene.Cleo.Member.Runtime.NoAdult = true;
            scene.Each = scene.Service.Tick;
            scene.Until(() => state.Partner != null, 5f);
            scene.Run(1f);
            var on = state.Partner != null;
            scene.Cleo.Character.Place(new Vector3(0.45f, 0f, 0.1f), 270f, 1f);
            var place = scene.Mine.Member.Runtime.Spots.Find(spot => !spot.Adult && spot.Setup.Name.Contains("shoulder", StringComparison.OrdinalIgnoreCase))?.Setup.Name ?? "Left shoulder";
            var near = 0f;
            for (var k = 0; k < 60; k++)
            {
                scene.Frame();
                near = state.Partner != null ? near + scene.Dt : near;
            }

            var toasts = game.Plugin.Toasts.All.Count;
            game.Deformer.AskAct(scene.Cleo.Member, true, scene.Mine.Member, place, ActKind.Hold, 77020, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            scene.Each = () =>
            {
                scene.Service.Tick();
                game.Deformer.HoldOn(scene.Cleo.Member, true, 77020, Vector2.Zero, Vector3.Zero);
            };
            scene.Run(3f);
            var words = game.Plugin.Toasts.All.Count > toasts ? game.Plugin.Toasts.All[^1].Message : string.Empty;
            scene.Run(1.5f);
            check($"a round for two ({on}), a Lalafell stands by ({near:F1} s) and then holds on to the user at {place}: it is over ({!state.Active}), nothing is in any more ({!scene.In}), with a toast (\"{words}\")",
                on && near > 0.9f && !state.Active && !scene.In && scene.NobodyHanded && words == "Not while a body that takes no part is with you.");
        }
    }

    /// <summary> Which bodies take no part in anything for adults: Lalafells, and the children of every race. </summary>
    private static void SoloBodies(Action<string, bool> check)
    {
        // Code, race and body type as the game has them: players' bodies, those of its grown-ups and old people, and those of its children.
        (int Code, byte Race, byte Type)[] part = [(101, 1, 1), (201, 1, 1), (301, 1, 1), (401, 1, 1), (501, 2, 1), (601, 2, 1), (701, 4, 1), (801, 4, 1), (901, 5, 1), (1001, 5, 1), (1301, 6, 1), (1401, 6, 1), (1501, 7, 1), (1601, 7, 1), (1701, 8, 1), (1801, 8, 1), (101, 1, 3)];
        (int Code, byte Race, byte Type)[] none = [(1101, 3, 1), (1201, 3, 1), (104, 1, 4), (204, 1, 4), (504, 2, 4), (604, 2, 4), (704, 4, 4), (804, 4, 4), (1304, 6, 4), (1404, 6, 4), (1704, 8, 4), (9104, 0, 4), (9204, 0, 4), (104, 1, 1), (101, 1, 4), (101, 3, 1), (1104, 3, 4)];
        var wrongIn = part.Where(b => Deformer.TakesNoPart(b.Code, b.Race, b.Type)).ToList();
        var wrongOut = none.Where(b => !Deformer.TakesNoPart(b.Code, b.Race, b.Type)).ToList();
        check($"every grown body takes part ({string.Join(", ", wrongIn)}), and no Lalafell and no child of any race does ({string.Join(", ", wrongOut)})", wrongIn.Count == 0 && wrongOut.Count == 0);

        // Lined up with the user, a body is drawn on their spot, however far off it stands.
        using var scene = new PlayedScene(together: false);
        (scene.Game.Config.AdultContent, scene.Game.Config.IntimateMode) = (true, true);
        scene.Brio.Member.Runtime.NoAdult = true;
        scene.Each = scene.Service.Tick;
        scene.Run(1f);
        scene.Game.Command("intimate");
        scene.Run(1f);
        var alone = scene.State.Solo;
        var tools = scene.Game.Plugin.Tools;
        var said = tools.Command("lineup Brio Two");
        var ended = scene.Until(() => !scene.State.Active, 3f);
        check($"alone, a body that takes no part is lined up with the user (\"{said}\"): it ends {ended:F1} s after, and cannot be started ({scene.Service.OpenMenu()})",
            alone && float.IsFinite(ended) && scene.Service.OpenMenu() == IntimateService.MenuAsked.NotNow);
    }

    /// <summary> Over to a partner and back, and elsewhere: what the other one shows, what the emotes play at, and what a change of zone ends. </summary>
    private static void SoloOverAndBack(Action<string, bool> check)
    {
        PlayedScene Ready()
        {
            var scene = new PlayedScene(together: false);
            (scene.Game.Config.AdultContent, scene.Game.Config.IntimateMode, scene.Mine.Member.Looping, scene.Brio.Member.Looping) = (true, true, true, true);
            scene.Service.Pace = scene.Pace;
            scene.Each = scene.Service.Tick;
            scene.Run(1f);
            scene.Game.Command("intimate");
            scene.Run(0.5f);
            return scene;
        }

        using (var scene = Ready())
        {
            // Somebody goes in during a climax alone: it goes over right after, and the end of it is the user's only.
            scene.Service.View.Climax?.Invoke();
            scene.Until(() => scene.State.Now.Phase == IntimatePhase.Climax, 10f);
            scene.Together();
            var (level, face, mine) = (0f, 0f, 0f);
            scene.Each = () =>
            {
                scene.Service.Tick();
                var theirs = scene.Brio.Member.Runtime.Climax;
                (level, face) = (MathF.Max(level, theirs.Level), MathF.Max(face, theirs.Face));
                mine = MathF.Max(mine, scene.State.Partner != null ? scene.Mine.Member.Runtime.Climax.Level : 0f);
            };
            scene.Until(() => scene.State.Partner != null, 12f);
            scene.Run(6f);
            var before = (level, face);
            scene.Service.View.Climax?.Invoke();
            scene.Run(5f);
            scene.Service.View.Climax?.Invoke();
            scene.Until(() => scene.State.Now.Phase == IntimatePhase.Climax, 20f);
            scene.Run(1.5f);
            var next = level;
            scene.Until(() => scene.State.Now.Phase == IntimatePhase.After, 10f);
            scene.Run(1.5f);
            var (end, breath) = (scene.Brio.Member.Runtime.Climax.Level, scene.Brio.Member.Runtime.Climax.Breath);
            check($"somebody who came in after a climax alone shows none of it (level {before.level:F2}, face {before.face:F2}; the user {mine:F2}), and all of the next, which is theirs too ({next:F2}), also as it ebbs ({end:F2}, breath {breath:F3})",
                before.level < 0.01f && before.face < 0.01f && mine > 0.3f && next > 0.9f && end > 0.2f);
        }

        using (var scene = Ready())
        {
            // A speed of the user's own for their emotes, and the pace on top of it; back at the game's as it becomes a round for two.
            scene.Game.Config.SetupFor("Aria Vale").AnimSpeed = 1.3f;
            scene.Mine.Member.Runtime.Setup.AnimSpeed = 1.3f;
            scene.Run(1f);
            var usual = scene.Pace.Written[^1].Speed;
            scene.Service.View.Faster?.Invoke();
            scene.Run(2f);
            var fast = scene.Pace.Written[^1].Speed / IntimatePace.Of(4);
            scene.Together();
            scene.Until(() => scene.State.Partner != null, 5f);
            scene.Run(2f);
            var two = scene.Pace.Written[^1].Speed;
            check($"the user's own emote speed of 130 % stays in a round alone (x{usual:F2} at Normal, x{fast:F2} on top of the pace), and gives way with somebody in it (x{two:F2})",
                MathF.Abs(usual - 1.3f) < 0.01f && MathF.Abs(fast - 1.3f) < 0.01f && MathF.Abs(two - 1f) < 0.01f);

            // Begun with a partner, both are at the pace from the first frame: two loops in step stay so.
            using (var straight = new PlayedScene(together: false))
            {
                (straight.Game.Config.AdultContent, straight.Game.Config.IntimateMode, straight.Mine.Member.Looping, straight.Brio.Member.Looping) = (true, true, true, true);
                straight.Service.Pace = straight.Pace;
                straight.Mine.Member.Runtime.Setup.AnimSpeed = straight.Game.Config.SetupFor("Aria Vale").AnimSpeed = 1.3f;
                straight.Each = straight.Service.Tick;
                straight.Run(1f);
                straight.Together();
                straight.Until(() => straight.State.Partner != null, 5f);
                straight.Run(0.5f);
                var speeds = straight.Pace.Written.Where(w => w.Partner.Paced).Select(w => w.Speed).ToList();
                check($"a round that begins with somebody has both emotes at the pace at once ({speeds.Count} frames, x{speeds.DefaultIfEmpty().Max():F2} at the most)", speeds.Count > 10 && speeds.Max() < 1.001f);
            }

            // Out of it at Fastest: the pace lets go at once, and going on alone brings no burst of speed.
            for (var k = 0; k < 4; k++)
                scene.Service.View.Faster?.Invoke();
            scene.Mine.Member.Runtime.Setup.AnimSpeed = scene.Game.Config.SetupFor("Aria Vale").AnimSpeed = 1f;
            scene.Run(2f);
            scene.Away();
            scene.Run(1f);
            var from = scene.Pace.Written.Count;
            scene.Until(() => scene.State.Solo, 20f);
            scene.Run(1.5f);
            var burst = scene.Pace.Written.Skip(from).Where(w => w.Own.Paced).Select(w => MathF.Abs(w.Speed - 1f)).DefaultIfEmpty().Max();
            check($"they draw out at Fastest, and it goes on alone: the emotes play on at the game's speed (at most {burst:F2} off)", scene.State.Solo && burst < 0.02f);

            typeof(IntimateService).GetMethod("OnZone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(scene.Service, [1u]);
            scene.Frame();
            scene.Game.Command("intimate");
            scene.Together();
            scene.Until(() => scene.State.Partner != null, 5f);
            var with = scene.State.Partner != null;
            typeof(IntimateService).GetMethod("OnZone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(scene.Service, [1u]);
            scene.Away();
            scene.Run(5f);
            check($"a round begun with Start and joined ({with}) does not go on alone in another zone ({!scene.State.Active})", with && !scene.State.Active);
        }
    }

    /// <summary> Who a round is with switches adult content off on their side: it is over here in the same frame, also in the middle of a climax. </summary>
    private static void SoloPartnerOff(Action<string, bool> check)
    {
        using var scene = new PlayedScene();
        (scene.Game.Config.AdultContent, scene.Game.Config.IntimateMode) = (true, true);
        scene.Service.Pace = scene.Pace;
        scene.Each = scene.Service.Tick;
        scene.Until(() => scene.State.Partner != null, 5f);
        scene.Service.View.Climax?.Invoke();
        scene.Until(() => scene.State.Now.Phase == IntimatePhase.Climax, 10f);
        scene.Run(1f);
        var on = scene.Brio.Member.Runtime.Climax.Level > 0.5f;
        scene.Brio.Member.Runtime.Setup.Adult = false;
        scene.Frame();
        var over = !scene.State.Active;
        scene.Run(2f);
        check($"in the middle of a climax for two ({on}) the other one switches adult content off: over in that frame ({over}), and nobody shows any more of it ({scene.NobodyHanded})", on && over && scene.NobodyHanded && !scene.State.Active);
    }

    /// <summary> Toys feel nothing of one that takes no part, and nothing on such a body; and nothing starts once an error has stopped the bones. </summary>
    private static void SoloStopped(Action<string, bool> check)
    {
        using var scene = new PlayedScene(together: false, hugs: true);
        (scene.Game.Config.AdultContent, scene.Game.Config.IntimateMode) = (true, true);
        scene.Each = scene.Service.Tick;
        scene.Brio.Character.Place(new Vector3(0f, 0f, 0.34f), 180f, 1f);
        scene.Run(3f);
        var read = typeof(Entwine.Toys.ToyService).GetMethod("ReadFeel", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Entwine.Toys.ToyFeel Feels() => (Entwine.Toys.ToyFeel)read.Invoke(scene.Game.Plugin.Toys, [1f / 60f])!;
        var grown = Feels().Hugged;
        scene.Brio.Member.Runtime.NoAdult = true;
        scene.Frame();
        var small = Feels();
        scene.Brio.Member.Runtime.NoAdult = false;
        scene.Mine.Member.Runtime.NoAdult = true;
        scene.Frame();
        var own = Feels();
        scene.Mine.Member.Runtime.NoAdult = false;
        check($"a toy feels a hug ({grown:F2}), but not one with a body that takes no part ({small.Hugged:F2}), nor anything as one ({own.Hugged:F2})", grown > 0.9f && small == Entwine.Toys.ToyFeel.Nothing && own == Entwine.Toys.ToyFeel.Nothing);

        scene.Brio.Character.Place(new Vector3(0f, 0f, 1.5f), 180f, 1f);
        scene.Run(3f);
        typeof(Deformer).GetProperty(nameof(Deformer.Fault))!.SetValue(scene.Game.Deformer, "made up");
        var answer = scene.Service.OpenMenu();
        scene.Run(0.1f);
        var words = scene.Service.NotNowWords;
        var off = !scene.State.Active;
        typeof(Deformer).GetProperty(nameof(Deformer.Fault))!.SetValue(scene.Game.Deformer, null);
        check($"once an error has stopped the bones nothing starts ({answer}, \"{words}\")", answer == IntimateService.MenuAsked.NotNow && off && words == "Entwine stopped after an error." && scene.Service.OpenMenu() == IntimateService.MenuAsked.Started);
    }
}
