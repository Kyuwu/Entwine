using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Adjust on top of an animation of the tab, in the whole plugin: the arrows, what they do to the two, what is kept, and that nobody leaps. </summary>
internal static partial class Shots
{
    private const string LinaNamed = "Lina Faye";

    /// <summary> Where the hips and a hand of the user and of the other one are, by how far in its round the animation is: two scenes that are the same are so at the same moment. </summary>
    private static Dictionary<int, Vector3[]> ApartWatched(AnimScene scene, Body other, float seconds)
    {
        var seen = new Dictionary<int, Vector3[]>();
        for (var k = 0; k < seconds * 60f; k++)
        {
            scene.Frame();
            seen[(int)Math.Round(scene.Layer.Clock * 60.0) % (int)Math.Round(scene.Layer.Round * 60.0)] = [scene.Hips(scene.Aria), scene.Aria.Character.WorldNow("j_te_l"), scene.Hips(other), other.Character.WorldNow("j_te_l")];
        }

        return seen;
    }

    /// <summary> How far the user is from where they are without it, and the other one from there set off by this much as the user sees it; the most of all moments both have. </summary>
    private static (float User, float Other, int Moments) ApartOff(Dictionary<int, Vector3[]> with, Dictionary<int, Vector3[]> without, Vector3 spot, float yaw, LineUpOffset set)
    {
        var (user, other, moments) = (0f, 0f, 0);
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * MathF.PI / 180f);
        foreach (var (moment, now) in with)
        {
            if (!without.TryGetValue(moment, out var was))
                continue;
            moments++;
            for (var i = 0; i < 2; i++)
            {
                var goes = spot + Vector3.Transform(set.Local + Vector3.Transform(Vector3.Transform(was[2 + i] - spot, Quaternion.Conjugate(facing)), set.Turning), facing);
                (user, other) = (MathF.Max(user, Vector3.Distance(now[i], was[i])), MathF.Max(other, Vector3.Distance(now[2 + i], goes)));
            }
        }

        return (user, other, moments);
    }

    private static void AnimSetApart(string root)
    {
        ApartArrows(root);
        ApartMe(root);
        ApartKept(root);
        ApartEnters(root);
        ApartPosed(root);
    }

    private static void ApartArrows(string root)
    {
        using var scene = new AnimScene(root, kept: "apart") { Heels = 0.08f, TheirHeels = 0.03f };
        using var plain = new AnimScene(root, kept: "apart") { Heels = 0.08f, TheirHeels = 0.03f };
        var tools = scene.Game.Plugin.Tools;
        LineUpView View() => tools.ViewOf(tools.Who(LinaNamed)).LineUp;
        plain.Click(AnimHug);
        plain.Run(1f);
        var without = ApartWatched(plain, plain.Lina, 2.1f);

        scene.Click(AnimHug);
        scene.Run(1f);
        var closed = View() is { On: false, May: true, InAnimation: true };
        View().Toggle?.Invoke();
        var note = tools.ViewOf(tools.Who(LinaNamed)).ToolNote;
        var opened = ApartWatched(scene, scene.Lina, 2.1f);
        var view = View();
        var still = ApartOff(opened, without, scene.At, scene.Yaw, default);
        AnimCheck(FormattableString.Invariant($"apart: Adjust opens the arrows while it plays, on nothing (\"{note}\", \"{view.Reach()}\"), and nobody moves by it ({MathF.Max(still.User, still.Other) * 1000f:F2} mm)"),
            closed && view is { On: true, May: true, InAnimation: true, Exact: false, AtReal: true, MoveMe: false } && view.Offset == LineUpOffset.Zero && note == "Adjust is on." && view.Reach() == "Only your screen" && still is { User: < 1e-4f, Other: < 1e-4f, Moments: > 100 });
        AnimCheck($"apart: Line up stays off and says why (\"{view.LineUpTip()}\"), also as a command (\"{tools.Command("lineup")}\", \"{tools.Command("lineup reset")}\"), and with a companion who moves is to choose",
            view.LineUpTip() == AnimLayer.Words && tools.Command("lineup") == AnimLayer.Words && tools.Command("lineup reset") == AnimLayer.Words && view.Mover != null && View().Offset == LineUpOffset.Zero && !tools.LineUpShowing);

        // Five clicks ahead, one with Shift up, one with Shift round.
        for (var k = 0; k < 5; k++)
            view.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Small);
        view.Nudge!(LineUpAxis.Up, 1, LineUpStep.Big);
        view.Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big);
        var set = new LineUpOffset(0.05f, 0f, 0.05f, 15f);
        scene.Run(0.9f);
        var moved = ApartOff(ApartWatched(scene, scene.Lina, 2.1f), without, scene.At, scene.Yaw, set);
        AnimCheck(FormattableString.Invariant($"apart: 5 cm ahead, 5 up and 15 degrees round, in high shoes: her hips and hand are just that far off at every moment ({moved.Other * 1000f:F2} mm out), the user moves by nothing ({moved.User * 1000f:F2} mm), and it goes on"),
            View().Offset.Near(set) && moved is { User: < 1e-4f, Other: < 1e-3f, Moments: > 100 } && scene.Playing == AnimHug);
        AnimCheck($"apart: her own place is where it was, on the user's spot, and where the game has the user is never written", MathF.Abs(scene.Lina.Character.WorldNow("n_root").X - scene.At.X) < 1e-4f && MathF.Abs(scene.Lina.Character.WorldNow("n_root").Z - scene.At.Z) < 1e-4f && scene.Aria.Editor.DrawnAtCount == 0);

        // Pressed again, and by a command.
        View().Toggle?.Invoke();
        scene.Run(0.3f);
        var (folded, quiet) = (View(), tools.ViewOf(tools.Who(LinaNamed)).ToolNote);
        var stays = folded is { On: false, May: true } && folded.Offset.Near(set) && quiet.Length == 0;
        var said = tools.Command("adjust");
        AnimCheck($"apart: pressed again the arrows fold and what was set stays; the command opens them (\"{said}\")", stays && View().On && said == "Adjust is on with Lina, on top of the animation." && tools.Command("adjust") == "Adjust is off with Lina. What you set stays.");

        // Somebody else beside them.
        scene.Comes("Tali Moon", 6, scene.At + new Vector3(0.1f, 0f, 0f));
        scene.Run(0.2f);
        AnimCheck($"apart: with anybody else Adjust stays off meanwhile (\"{tools.ViewOf(tools.Who("Tali Moon")).LineUp.WhyNot}\")",
            tools.ViewOf(tools.Who("Tali Moon")).LineUp is { May: false, InAnimation: false, WhyNot: AnimLayer.Words });
        said = tools.Command("adjust reset");
        scene.Run(1f);
        var back = ApartOff(ApartWatched(scene, scene.Lina, 1f), without, scene.At, scene.Yaw, default);
        AnimCheck(FormattableString.Invariant($"apart: Reset has her where the animation does (\"{said}\", {back.Other * 1000f:F2} mm out), also with the arrows folded, and says so when she is (\"{tools.Command("adjust reset")}\")"),
            back is { User: < 1e-3f, Other: < 1e-3f, Moments: > 30 } && View().AtReal && said == "You are both as the animation has you again." && tools.Command("adjust reset") == "The animation has you both that way already.");
    }

    /// <summary> With a companion the user moves themselves as well, by the buttons as they are: both 6 cm up, one after the other, and that is there the next time. </summary>
    private static void ApartMe(string root)
    {
        using var scene = new AnimScene(root, kept: "apart") { Heels = 0.08f, TheirHeels = 0.03f };
        using var plain = new AnimScene(root, kept: "apart") { Heels = 0.08f, TheirHeels = 0.03f };
        var (tools, config) = (scene.Game.Plugin.Tools, scene.Game.Config);
        LineUpView View() => tools.ViewOf(tools.Who(LinaNamed)).LineUp;
        plain.Click(AnimHug);
        plain.Run(1f);
        var without = ApartWatched(plain, plain.Lina, 2.1f);

        // How far each of the two is from where they are without it, in the world, turned about the spot of the animation.
        (float User, float Other, int Moments) Off(Dictionary<int, Vector3[]> with, LineUpOffset user, LineUpOffset other)
        {
            var (one, two, moments) = (0f, 0f, 0);
            var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, scene.Yaw * MathF.PI / 180f);
            Vector3 Goes(Vector3 was, LineUpOffset by) => scene.At + Vector3.Transform(by.Local + Vector3.Transform(Vector3.Transform(was - scene.At, Quaternion.Conjugate(facing)), by.Turning), facing);
            foreach (var (moment, now) in with)
            {
                if (!without.TryGetValue(moment, out var was))
                    continue;
                moments++;
                for (var i = 0; i < 2; i++)
                    (one, two) = (MathF.Max(one, Vector3.Distance(now[i], Goes(was[i], user))), MathF.Max(two, Vector3.Distance(now[2 + i], Goes(was[2 + i], other))));
            }

            return (one, two, moments);
        }

        scene.Click(AnimHug);
        scene.Run(1f);
        View().Toggle!();
        var up = new LineUpOffset(0f, 0f, 0.06f, 0f);
        for (var k = 0; k < 6; k++)
            View().Nudge!(LineUpAxis.Up, 1, LineUpStep.Small);
        scene.Run(0.9f);
        var her = Off(ApartWatched(scene, scene.Lina, 2.1f), default, up);
        View().Mover!(LineUpWho.Me);
        var chosen = View();
        var (moveMe, below) = (chosen.MoveMe, chosen.Offset);
        for (var k = 0; k < 6; k++)
            View().Nudge!(LineUpAxis.Up, 1, LineUpStep.Small);
        scene.Run(0.9f);
        var both = Off(ApartWatched(scene, scene.Lina, 2.1f), up, up);
        var view = View();
        AnimCheck(FormattableString.Invariant($"apart, both: she goes 6 cm up ({her.Other * 1000f:F2} mm out, the user {her.User * 1000f:F2}), then the arrows move the user, who did not move yet ({below}), and 6 cm up both are at every moment ({both.User * 1000f:F2} and {both.Other * 1000f:F2} mm out); level again, and Reset has something to do ({!view.AtReal})"),
            her is { User: < 1e-3f, Other: < 1e-3f, Moments: > 100 } && moveMe && below.Near(LineUpOffset.Zero) && both is { User: < 1e-3f, Other: < 1e-3f, Moments: > 100 } && view is { MoveMe: true, AtReal: false } && view.Offset.Near(up));
        AnimCheck($"apart, both: the words say so (\"{view.ButtonTip()}\", \"{view.MoverTip(LineUpWho.Me)}\"), and where the game has the user is never written", view.MoverTip(LineUpWho.Me).EndsWith(" Only on your screen.", StringComparison.Ordinal) && scene.Aria.Editor.DrawnAtCount == 0 && scene.Playing == AnimHug);

        // Aside and round as well: she stays, whatever the user does.
        View().Nudge!(LineUpAxis.Right, 1, LineUpStep.Small);
        View().Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big);
        scene.Run(0.9f);
        var own = scene.Layer.Apart.Host;
        var aside = Off(ApartWatched(scene, scene.Lina, 2.1f), own, up);
        AnimCheck(FormattableString.Invariant($"apart, both: the user a step aside and 15 degrees round ({own}): they are just there ({aside.User * 1000f:F2} mm out), and she has not moved ({aside.Other * 1000f:F2} mm)"), aside is { User: < 1.5e-3f, Other: < 1e-3f } && MathF.Abs(own.Turn - 15f) < 0.1f);

        // Kept, and there again from the first moment; with the parts swapped the user stays there.
        scene.Run(1.2f);
        var kept = config.AnimApart is [{ } one] ? one : null;
        scene.Service.Stop();
        scene.Run(3f);
        var home = scene.Untouched;
        scene.Click(AnimHug);
        var first = scene.Layer.Apart.Host;
        scene.Run(1f);
        var again = Off(ApartWatched(scene, scene.Lina, 2.1f), own, up);
        AnimCheck(FormattableString.Invariant($"apart, both: over, both are as the game has them ({home}); the next time both are there from the first moment ({again.User * 1000f:F2} and {again.Other * 1000f:F2} mm out)"),
            home && kept != null && kept.Me().Near(own) && first.Near(own) && again is { User: < 2e-3f, Other: < 2e-3f, Moments: > 100 });

        // Both, a step up as one and back: the two stay as they are to each other. Then Reset, with Both picked, for everything.
        View().Mover!(LineUpWho.Both);
        var (apartWas, hostWas) = (scene.Layer.Apart.Kept, scene.Layer.Apart.Host);
        View().Nudge!(LineUpAxis.Up, 1, LineUpStep.Big);
        scene.Run(0.9f);
        var asOne = Off(ApartWatched(scene, scene.Lina, 2.1f), hostWas with { Up = hostWas.Up + 0.05f }, up with { Up = up.Up + 0.05f });
        AnimCheck(FormattableString.Invariant($"apart, both: Both picked and 5 cm up, the two go as one ({asOne.User * 1000f:F2} and {asOne.Other * 1000f:F2} mm out), and the row says it (\"{View().Story()}\")"), asOne is { User: < 2e-3f, Other: < 2e-3f } && scene.Layer.Apart.Kept == apartWas && View().Offset.Near(new LineUpOffset(0f, 0f, 0.05f, 0f)) && View().Story().Contains("both 5 cm up", StringComparison.Ordinal));
        View().Reset!();
        scene.Run(1f);
        var back = Off(ApartWatched(scene, scene.Lina, 2.1f), default, default);
        scene.Run(1.2f);
        AnimCheck(FormattableString.Invariant($"apart, both: Reset has both where the animation does ({back.User * 1000f:F2} and {back.Other * 1000f:F2} mm out), and nothing of it is kept"), back is { User: < 1e-3f, Other: < 1e-3f } && View().AtReal && config.AnimApart is null or { Count: 0 });
    }

    private static void ApartKept(string root)
    {
        using var scene = new AnimScene(root, kept: "apart");
        var (tools, config) = (scene.Game.Plugin.Tools, scene.Game.Config);
        LineUpView View() => tools.ViewOf(tools.Who(LinaNamed)).LineUp;
        var saves = 0;
        config.Saved += () => saves++;
        scene.Click(AnimHug);
        scene.Run(1f);
        View().Toggle?.Invoke();
        saves = 0;
        for (var k = 0; k < 6; k++)
        {
            View().Nudge!(LineUpAxis.Right, -1, LineUpStep.Small);
            scene.Run(0.25f);
        }

        var early = saves;
        scene.Run(1.2f);
        var hug = scene.Service.Now!.Id;
        var set = new LineUpOffset(0f, -0.06f, 0f, 0f);
        bool Kept(int count, LineUpOffset at) => config.AnimApart is { } kept && kept.Count == count && (count == 0 || kept[^1].Id == hug && kept[^1].Offset().Near(at));
        AnimCheck($"apart: six nudges are written down once, a moment after the last ({early}, then {saves})", early == 0 && saves == 1 && Kept(1, set));

        // The parts swapped, another animation in its place, and that one again: nobody leaps, and each has its own.
        var (most, last) = (0f, Array.Empty<Vector3>());
        scene.Each = () =>
        {
            var now = scene.Goes(scene.Aria, scene.Lina);
            for (var i = 0; i < last.Length; i++)
                most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
            last = now;
        };
        var (user, hers) = (scene.OffSpot(scene.Aria), scene.OffSpot(scene.Lina));
        scene.Service.Swap();
        // Made to measure anew on a worker, which gets its time also on a busy computer.
        scene.Until(static () => false, 60);
        scene.Run(1.2f);
        var (swapped, after) = (View().Offset, scene.OffSpot(scene.Lina));
        AnimCheck(FormattableString.Invariant($"apart: with the parts swapped the second is as far from the first, so for the user she is now {swapped.Right * 100f:F0} cm to the right ({(hers - user).X * 100f:F1} cm before, {(after - scene.OffSpot(scene.Aria)).X * 100f:F1} after), and nobody leaps ({most * 1000f:F0} mm in a frame)"),
            swapped.Near(set.Inverse()) && MathF.Abs((hers - user).X - 0.06f) < 0.005f && MathF.Abs((after - scene.OffSpot(scene.Aria)).X + 0.06f) < 0.005f && most < 0.13f && Kept(1, set));
        scene.Service.Swap();
        scene.Until(static () => false, 60);
        scene.Run(1f);

        View().Nudge!(LineUpAxis.Up, 1, LineUpStep.Small);
        most = 0f;
        scene.Click(AnimBench);
        scene.Run(1f);
        var other = View();
        AnimCheck(FormattableString.Invariant($"apart: another animation has its own, with the arrows still open; what was set a moment before is kept, and nobody leaps ({most * 1000f:F0} mm in a frame)"),
            other is { On: true, AtReal: true } && Kept(1, set with { Up = 0.01f }) && scene.Playing == AnimBench && most < 0.13f);

        most = 0f;
        scene.Click(AnimHug);
        var first = View().Offset;
        scene.Run(1f);
        AnimCheck(FormattableString.Invariant($"apart: that one again: she is there from the first moment ({first}), and nobody leaps ({most * 1000f:F0} mm in a frame)"), first.Near(set with { Up = 0.01f }) && MathF.Abs(scene.OffSpot(scene.Lina).X - 0.06f) < 0.005f && most < 0.13f);

        most = 0f;
        View().Toggle!();
        View().Toggle!();
        scene.Service.Stop();
        scene.Run(3f);
        var (home, over) = (scene.Untouched, View());
        AnimCheck($"apart: over right after Adjust was pressed: nothing goes on saying that it is on (\"{tools.ViewOf(tools.Who(LinaNamed)).ToolNote}\")", tools.ViewOf(tools.Who(LinaNamed)).ToolNote.Length == 0);
        AnimCheck(FormattableString.Invariant($"apart: over: both are as the game has them, nobody leaps ({most * 1000f:F0} mm in a frame), and Adjust is what it always was"), home && most < 0.16f && over is { On: false, May: true, InAnimation: false } && Kept(1, set with { Up = 0.01f }));

        // Without the arrows ever opened it counts as well; and taken back it is no longer kept.
        scene.Click(AnimHug);
        scene.Run(1f);
        var counts = View() is { On: false } quiet && quiet.Offset.Near(set with { Up = 0.01f }) && MathF.Abs(scene.OffSpot(scene.Lina).X - 0.06f) < 0.005f;
        View().Reset!();
        scene.Service.Stop();
        scene.Run(0.2f);
        AnimCheck("apart: the next time it counts with the arrows folded, and Reset takes it out of the settings, also right before Stop", counts && Kept(0, default));
        scene.Each = null;

        // Drawn anew as a larger body: made to measure anew, and as far apart as before.
        scene.Click(AnimHug);
        View().Place!(new LineUpOffset(0.1f, 0f, 0f, 0f), true);
        scene.Run(1f);
        PairScene.Wears(scene.Lina, AnimBones(801, false), 801, scene.At, scene.Yaw, 1.1f);
        scene.Run(2f);
        AnimCheck(FormattableString.Invariant($"apart: she is drawn anew, a tenth larger, and stands as far off ({scene.OffSpot(scene.Lina).Z - 0.15f:F2} m)"), View().Offset.Near(new LineUpOffset(0.1f, 0f, 0f, 0f)) && MathF.Abs(scene.OffSpot(scene.Lina).Z - 0.25f) < 0.045f && scene.Playing == AnimHug);
    }

    /// <summary> What goes into what goes by where she is now, as if the animation were made so. </summary>
    private static void ApartEnters(string root)
    {
        using var scene = new AnimScene(root, kept: "apart");
        var tools = scene.Game.Plugin.Tools;
        scene.Game.Plugin.Intimate.Pace = new NotedPace();
        scene.Click(AnimJoined);
        var joined = scene.Until(() => scene.Game.Plugin.Intimate.State.Active, 400) >= 0;
        scene.Run(1f);
        float Deep()
        {
            var (sum, count) = (0f, 0);
            for (var k = 0; k < 60; k++, count++)
            {
                scene.Frame();
                sum += LinkEngine.IntimateLinkOf(scene.Aria.Member.Runtime).Depth;
            }

            return sum / count;
        }

        var before = Deep();
        var view = tools.ViewOf(tools.Who(LinaNamed)).LineUp;
        view.Toggle?.Invoke();
        view.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Small);
        view.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Small);
        scene.Run(1f);
        var after = Deep();
        AnimCheck(FormattableString.Invariant($"apart: two centimetres away in one that joins the two: it goes in less deep by as much ({before:F3}, then {after:F3})"), joined && after < before && view.May);
    }

    /// <summary> In group pose, where outside of an animation a companion stands still for posing tools: nobody's place is moved by this, so it goes on there. </summary>
    private static void ApartPosed(string root)
    {
        using var scene = new AnimScene(root, kept: "apart");
        var tools = scene.Game.Plugin.Tools;
        scene.Click(AnimHug);
        scene.Run(1f);
        scene.Game.GPosing = true;
        scene.Aria.Member.GameTime = 0f;
        scene.Run(0.5f);
        var (user, hers) = (scene.OffSpot(scene.Aria), scene.OffSpot(scene.Lina));
        var view = tools.ViewOf(tools.Who(LinaNamed)).LineUp;
        view.Toggle?.Invoke();
        view.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Big);
        scene.Run(1f);
        AnimCheck(FormattableString.Invariant($"apart: in group pose, with everything held still, she goes the 10 cm all the same ({scene.OffSpot(scene.Lina).Z - hers.Z:F3} m)"),
            view.May && MathF.Abs(scene.OffSpot(scene.Lina).Z - hers.Z - 0.1f) < 1e-3f && Vector3.Distance(scene.OffSpot(scene.Aria), user) < 1e-4f && scene.Playing == AnimHug);
        scene.Game.GPosing = false;
    }
}
