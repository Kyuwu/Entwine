using System;
using Entwine.Deform;

namespace Entwine.Preview;

/// <summary> With a companion: one for adults stands still just outside until a place is picked in intimate mode's menu, and again whenever Outside is (Anims.OutHold). By the whole plugin. </summary>
internal static partial class Shots
{
    private static void AnimStandsOutside(string root)
    {
        using var scene = new AnimScene(root);

        // The checks from before are about other things and have it off (AnimScene): here it is on, as from the start.
        scene.Game.Config.AnimPauses = true;
        var (intimate, layer) = (scene.Game.Plugin.Intimate, scene.Layer);
        var view = intimate.View;
        intimate.Window.IsOpen = false;
        var plays = scene.Click(AnimJoined);
        scene.Run(0.1f);
        intimate.Draw();
        var at = layer.Clock;
        AnimCheck(FormattableString.Invariant($"outside: one for adults stands still as it begins ({at:F2} s in); intimate mode is on at once, its menu opens, Outside is lit and both places can be picked"),
            plays && layer is { Paused: true, OutGives: "Aria Vale" } && intimate.State is { Active: true, Paused: true } && intimate.Window.IsOpen && view is { ShowSockets: true, SocketIn: 2, MayPickSocket: true }
            && view.SocketReach[0] && view.SocketReach[1]);

        float In() => LinkEngine.IntimateLinkOf(scene.Aria.Member.Runtime) is { In: true, Outside: false } link ? link.Depth : 0f;
        var (deepest, low, high) = (0f, double.MaxValue, double.MinValue);
        scene.Each = () => (deepest, low, high) = (MathF.Max(deepest, In()), Math.Min(low, layer.Clock), Math.Max(high, layer.Clock));
        scene.Run(8f);
        scene.Each = null;
        intimate.Draw();
        AnimCheck(FormattableString.Invariant($"outside: eight seconds on it still stands there (between {low:F2} and {high:F2} s of it), nothing went in ({deepest * 100f:F1} cm), and the menu has nothing to complain of (\"{view.SocketNote}\")"),
            layer.Paused && intimate.State.Active && low > at - 0.02 && high < at + 0.1 && deepest < 0.01f && view.SocketNote.Length == 0);

        // A place is picked: on from there, slowly.
        view.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Vagina));
        var after = scene.Until(() => !layer.Paused, 10);
        var lets = after is >= 0 and <= 3 && layer.PausedOrStarts;
        var took = scene.Until(() => !layer.PausedOrStarts, 400);
        var early = layer.Clock - at;
        scene.Run(3f);
        intimate.Draw();
        AnimCheck(FormattableString.Invariant($"outside: a place picked, it lets go {after} frames later and is at its pace after {took / 60f:F1} s ({early:F2} s of it gone by then); three seconds later he is in ({In() * 100f:F1} cm) and the menu says nothing is out of reach (\"{view.SocketNote}\")"),
            lets && took is > 95 and < 125 && early is > 0.5 and < 1.3 && layer.Clock > at + 3.0 && In() > 0.01f && intimate.State is { Paused: false, Socket.Pick: SocketPick.Vagina } && view.SocketNote.Length == 0);

        // Outside is picked: back to that moment, and there it stands.
        view.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Outside));
        scene.Run(2.5f);
        AnimCheck(FormattableString.Invariant($"outside: Outside picked, it goes back to that moment and stands there ({layer.Clock:F2} s in), with him out again ({In() * 100f:F1} cm)"),
            layer.Paused && Math.Abs(layer.Clock - at) < 0.1 && In() < 0.01f && intimate.State.Paused);

        // The switch off in the middle of that: on it goes; and Outside stops nothing then.
        scene.Game.Config.AnimPauses = false;
        scene.Run(0.1f);
        var off = !layer.Paused;
        scene.Run(3f);
        var went = layer.Clock - at;
        view.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Vagina));
        scene.Run(1f);
        view.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Outside));
        scene.Run(2f);
        AnimCheck(FormattableString.Invariant($"outside: with its switch turned off it goes on at once ({went:F1} s of it in three), and Outside stops nothing any more"), off && went > 2.0 && !layer.Paused && !intimate.State.Paused);
        scene.Game.Config.AnimPauses = true;

        // With a place picked between the two already, the next one does not wait for one.
        view.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Vagina));
        scene.Run(2f);
        var picked = intimate.State is { Active: true, Socket.Pick: SocketPick.Vagina };
        scene.Service.Stop();
        scene.Run(0.2f);
        var stillOn = intimate.State is { Active: true, Socket.Pick: SocketPick.Vagina };
        plays = scene.Click(AnimJoined);
        var held = layer.Paused;
        scene.Run(2f);
        AnimCheck($"outside: begun again with a place picked between the two already, it does not wait for one (picked {picked}, the round still on {stillOn})", picked && stillOn && plays && !held && !layer.Paused && layer.MayPause);

        // The user leaves the round while it stands still: it goes on, and nothing holds it.
        view.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Outside));
        scene.Run(2f);
        var stood = layer.Paused;
        intimate.Leave();
        scene.Run(3f);
        AnimCheck($"outside: the user leaves intimate mode while it stands still, and it goes on (stood {stood})", stood && !layer.PausedOrStarts && !intimate.State.Active);
        scene.Service.Stop();
        scene.Run(1.5f);

        // Intimate mode off, or an everyday one: as it always was.
        scene.Game.Config.IntimateMode = false;
        plays = scene.Click(AnimJoined);
        var from = layer.Clock;
        scene.Run(2f);
        var asEver = plays && !layer.Paused && !layer.MayPause && layer.Clock > from + 1.5;
        scene.Service.Stop();
        scene.Run(1.5f);
        scene.Game.Config.IntimateMode = true;
        plays = scene.Click(AnimHug);
        scene.Run(1f);
        AnimCheck($"outside: with intimate mode off it plays from its first moment as it always did ({asEver}), and a hug never stands still", asEver && plays && !layer.Paused && !layer.MayPause && layer.OutGives.Length == 0);
    }
}
