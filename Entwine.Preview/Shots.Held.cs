using System;
using System.Linq;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> Only these checks. </summary>
    public static int RunHeld()
    {
        scenePassed = sceneFailed = 0;
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        SceneHeld();
        Console.WriteLine($"held animation, whole plugin: {scenePassed} passed, {sceneFailed} failed");
        return sceneFailed;
    }

    /// <summary> Another plugin plays an animation on Aria and Brio (Entwine.Anim.Hold): what the pace, Sync, Line up and set speeds do then, in the whole plugin. </summary>
    private static void SceneHeld()
    {
        using var scene = new PlayedScene();
        scene.Game.Config.AdultContent = true;
        scene.Game.Config.IntimateMode = true;
        var (service, tools) = (scene.Service, scene.Game.Plugin.Tools);
        service.Pace = scene.Pace;
        HeldActor[] both = [new(0, 0x10000), new(5, 0x20000)];
        (scene.Mine.Member.Address, scene.Brio.Member.Address) = (both[0].Address, both[1].Address);

        var loops = new SyncChecks.Loops();
        loops.Add(both[0].Address, 1f);
        var hers = loops.Add(both[1].Address, 2f);
        tools.LoopGame = loops;

        // Aria's loop shows, Brio's is one the game knows nothing of, as an actor whose animation is forced.
        scene.Mine.Member.Looping = true;
        scene.Until(() => scene.State.Active, 5f);
        tools.HoldAnimation(both, true);
        service.View.Slower?.Invoke();
        service.View.Slower?.Invoke();
        var apart = 0f;
        for (var k = 0; k < 120; k++)
        {
            tools.HoldAnimation(both, true);
            scene.Frame();
            var wrote = scene.Pace.Written[^1];
            apart = MathF.Max(apart, MathF.Abs(wrote.Speed - tools.Held.Speed));
        }

        var last = scene.Pace.Written[^1];
        SceneCheck($"held, following: Slower twice has the other plugin's clock go at x{Sec(tools.Held.Speed)}, and both bodies at the same speed to within {apart:F4}",
            scene.State.Active && MathF.Abs(tools.Held.Speed - IntimatePace.Speeds[1]) < 0.02f && apart < 1e-5f && last.Own.Paced && last.Partner.Paced);
        SceneCheck($"held, following: the menu has nothing to complain of (\"{service.View.Note}\")", service.View.Note.Length == 0);

        var view = tools.ViewOf(tools.Who("Brio Two"));
        view.LineUp.Toggle?.Invoke();
        view.Sync?.Invoke();
        scene.Run(0.1f);
        view = tools.ViewOf(tools.Who("Brio Two"));
        SceneCheck($"held: Sync and Line up say why they rest (\"{view.SyncTip}\", \"{view.LineUp.WhyNot}\") and do nothing",
            hers.Writes == 0 && !view.MaySync && !view.LineUp.May && !view.LineUp.On && view.SyncTip == AnimHold.Words && view.LineUp.WhyNot == AnimHold.Words && !tools.LineUpShowing);

        tools.HoldAnimation(both, false);
        scene.Run(0.5f);
        last = scene.Pace.Written[^1];
        SceneCheck($"held, not following: neither body's speed is touched, the clock is told x{Sec(tools.Held.Speed)}, and the menu says \"{service.View.Note}\"",
            scene.State.Active && tools.Held.Speed == 1f && !last.Own.Paced && !last.Partner.Paced && service.View.Note == AnimHold.Words);

        var no = tools.LinkAnimation(0, 9, 0);
        var hand = tools.LinkAnimation(0, 5, 3);
        var yes = tools.LinkAnimation(0, 5, 1);
        scene.Frame();
        var (aria, brio) = (scene.Mine.Member.Runtime, scene.Brio.Member.Runtime);
        SceneCheck($"held: a link to somebody not held or to a hand says why not (\"{no}\", \"{hand}\"), one to the anus is handed to Aria's body",
            no.Length > 0 && hand.Length > 0 && yes.Length == 0 && ReferenceEquals(aria.AskIn, brio) && aria.AskAt == PartTemplates.Anus && brio.AskIn == null);

        scene.Game.Config.AdultContent = false;
        var off = tools.LinkAnimation(0, 5, 1);
        scene.Game.Config.AdultContent = true;
        SceneCheck($"held: no link with adult content off (\"{off}\")", off.Length > 0);

        tools.HoldAnimation([], false);
        scene.Run(1f);
        view = tools.ViewOf(tools.Who("Brio Two"));
        last = scene.Pace.Written[^1];
        SceneCheck($"let go: no link is left, Line up may be pressed again, and the pace is on Aria's own loop again (x{Sec(last.Speed)})",
            aria.AskIn == null && view.LineUp.May && last.Own.Paced && !last.Partner.Paced && MathF.Abs(last.Speed - IntimatePace.Speeds[1]) < 0.02f);

        view.LineUp.Toggle?.Invoke();
        scene.Run(0.2f);
        var on = tools.ViewOf(tools.Who("Brio Two")).LineUp.On;
        tools.HoldAnimation(both, true);
        scene.Run(0.1f);
        SceneCheck("held while lined up: Line up ends, as the other plugin places them", on && !tools.ViewOf(tools.Who("Brio Two")).LineUp.On);
        tools.HoldAnimation([], false);
    }
}
