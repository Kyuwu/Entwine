using System;
using System.Numerics;
using Entwine.Companions;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// The pictures of what companions do since 0.15.2.0: the emote wheel, a look from a file, walking hand in hand,
/// what it does when petted, the pin by the emote picker, and the two rows under the list (paths and the wheel's key).
/// </summary>
internal static partial class Shots
{
    private static void CompanionMoreShots()
    {
        // The wheel for the one companion out: Come and Stay, then the ready-made poses and emotes; "Wave" pointed at.
        var one = CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));
        var wheel = new EmoteWheel(one.Plugin);
        var span = 2f * (112f + 18f);
        var at = new Vector2(30f, 30f);
        wheel.PretendOpen(at + new Vector2(span * 0.5f), 5);
        ShootTogether("companions-wheel", new Vector2(span + 60f, span + 60f), (wheel, at, new Vector2(span)));

        // Three out, the second picked: its wheel, with emotes pinned of the user's own, and "Come" pointed at.
        var three = CompanionGame(("Lina Faye", Following), ("Tali Moon", Following with { Targeted = true }), ("Mira Sol", Staying));
        var tali = three.Config.Companions![1];
        tali.Wheel = [EmoteBook.StandPlain, 52, 50, 16, 5, 11, 112, 105];
        var wheelThree = new EmoteWheel(three.Plugin);
        wheelThree.PretendOpen(at + new Vector2(span * 0.5f), 0);
        ShootTogether("companions-wheel-three", new Vector2(span + 60f, span + 60f), (wheelThree, at, new Vector2(span)));

        // The middle pointed at, with more than one out: the next one is a click away.
        wheelThree.PretendOpen(at + new Vector2(span * 0.5f), CompanionWheel.Middle);
        ShootTogether("companions-wheel-middle", new Vector2(span + 60f, span + 60f), (wheelThree, at, new Vector2(span)));

        // One's details with the new rows: a look from a file, hand in hand, leaning in with emotes, its emote pinned.
        var details = CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));
        var lina = details.Config.Companions![0];
        (lina.Look, lina.LookFile) = (CompanionLook.File, @"C:\Users\Aria\Downloads\Kiki beach day.mcdf");
        lina.HandInHand = true;
        lina.Reacts = CompanionReaction.LeanAndEmote;
        lina.Emote = 16;
        details.Config.WheelKey = 1;
        foreach (var width in Widths)
            Shoot($"companions-more-{width.X:F0}", CompanionsTab(details, lina), new Vector2(width.X, 1180));

        // A look file that could not be used, as its line says it, with the way to try again.
        var problem = CompanionGame(("Lina Faye", Following with { LookProblem = McdfProblems.Damaged }));
        var broken = problem.Config.Companions![0];
        (broken.Look, broken.LookFile) = (CompanionLook.File, @"C:\Users\Aria\Downloads\Kiki.mcdf");
        Shoot("companions-file-problem", CompanionsTab(problem, broken), new Vector2(470, 760));

        // The same in a wide window, and with large text.
        Shoot("companions-more-wide", CompanionsTab(details, lina), new Vector2(900, 760));
        Shoot("companions-more-big", CompanionsTab(details, lina), new Vector2(430, 1180) * 1.5f, 1.5f);

        // A companion that is not out, with an emote picked that is not on its wheel: the pin is off.
        var fresh = details.Config.Companions[1];
        fresh.Emote = 5;
        Shoot("companions-more-new", CompanionsTab(details, fresh), new Vector2(470, 1170));
    }
}
