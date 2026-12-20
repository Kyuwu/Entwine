using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The intimate menu as one slim strip, beside the full menu, in every stage; its sizes, its clicks, and the switch between the two. </summary>
internal static partial class Shots
{
    private static int compactPassed, compactFailed;

    private static void CompactCheck(string name, bool ok)
    {
        if (ok)
        {
            compactPassed++;
            return;
        }

        compactFailed++;
        Console.WriteLine($"FAIL  compact menu: {name}");
    }

    /// <summary> Returns how many of the checks failed. </summary>
    private static int IntimateCompact()
    {
        (compactPassed, compactFailed) = (0, 0);
        CompactShots();
        CompactSizes(1f);
        CompactSizes(1.5f);
        CompactClicks(1f);
        CompactClicks(1.5f);
        FullMenuEnd(1f);
        FullMenuEnd(1.5f);
        CompactPushOutAppears(1f);
        CompactPushOutAppears(1.5f);
        CompactPinned(1f);
        CompactPinned(1.5f);
        CompactStays();
        CompactFirstUse();
        foreach (var pinned in new[] { false, true })
            CompactSwitchAtEdge(pinned);
        CompactSetting();
        Console.WriteLine($"compact intimate menu: {compactPassed} passed, {compactFailed} failed");
        return compactFailed;
    }

    /// <summary> The menu with Cum beside it, at a moment of the real flow. </summary>
    private static IntimateView CompactMoment(Action<IntimateRun>? then, bool coming = false, bool filled = false, bool cum = true)
    {
        var view = ToolsMoment(_ => { }, then);
        (view.Cum.Shows, view.Cum.Coming, view.Cum.MayCum, view.Cum.MayPushOut) = (cum, coming, cum && !coming, filled);
        return view;
    }

    /// <summary> The stages the pictures show: at a pace, the build-up, the climax, afterwards, and afterwards with Push out. </summary>
    private static (string File, string Caption, IntimateView View)[] CompactStages() =>
    [
        ("1-pace", "1  At a pace", CompactMoment(run => run.Press(IntimateButton.Faster))),
        ("2-build-up", "2  Build-up", CompactMoment(run => run.Press(IntimateButton.Faster).Wait(1f).Press(IntimateButton.Climax).Wait(3f))),
        ("3-climax", "3  Climax", CompactMoment(run => run.Press(IntimateButton.Faster).To(IntimatePhase.Climax).Wait(1f), coming: true)),
        ("4-after", "4  Afterwards", CompactMoment(run => run.To(IntimatePhase.After).Wait(1.5f))),
        ("5-push-out", "5  Afterwards, Push out", CompactMoment(run => run.To(IntimatePhase.After).Wait(Climax.AgainAfter + 0.5f), filled: true)),
    ];

    private static void CompactShots()
    {
        var stages = CompactStages();
        var menuAt = new Vector2(24, 24);
        foreach (var (file, _, view) in stages)
        {
            Compose($"intimate-full-{file}", new Vector2(376, 500), 1f, null,
                new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###full-{file}" }, menuAt, Look: Palette.Intimate, Before: () => view.Compact = false));
            Compose($"intimate-compact-{file}", new Vector2(420, 100), 1f, null,
                new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###compact-{file}" }, menuAt, Look: Palette.Intimate, Before: () => view.Compact = true));
        }

        var cell = new Vector2(400, 470);
        var stripTop = 44 + cell.Y + 30;
        var sheet = new Placed[stages.Length * 2];
        for (var i = 0; i < stages.Length; i++)
        {
            var view = stages[i].View;
            sheet[i * 2] = new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###compact-sheet-full-{i}" }, new Vector2(20 + i * cell.X, 44), Look: Palette.Intimate, Before: () => view.Compact = false);
            sheet[i * 2 + 1] = new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###compact-sheet-strip-{i}" }, new Vector2(20 + i * cell.X, stripTop), Look: Palette.Intimate, Before: () => view.Compact = true);
        }

        Compose("intimate-compact-all-stages", new Vector2(20 + cell.X * stages.Length, stripTop + 90), 1f, list =>
        {
            for (var i = 0; i < stages.Length; i++)
            {
                list.AddText(new Vector2(22 + i * cell.X, 20), 0xFFFFFFFF, stages[i].Caption);
                list.AddText(new Vector2(22 + i * cell.X, stripTop - 22), 0xFFFFFFFF, "Compact");
            }
        }, sheet);

        var plain = CompactMoment(_ => { }, cum: false);
        plain.Compact = true;
        Compose("intimate-compact-no-cum", new Vector2(420, 100), 1f, null, new Placed(new IntimateWindow(plain, () => true) { WindowName = "Entwine intimate###compact-no-cum" }, menuAt, Look: Palette.Intimate));

        var waiting = CompactMoment(run => run.To(IntimatePhase.After).Wait(Climax.AgainAfter + 0.5f).Press(IntimateButton.Again).Wait(3f));
        waiting.Compact = true;
        Compose("intimate-compact-climax-waits", new Vector2(420, 100), 1f, null, new Placed(new IntimateWindow(waiting, () => true) { WindowName = "Entwine intimate###compact-waits" }, menuAt, Look: Palette.Intimate));

        var everyday = stages[0].View;
        Compose("intimate-compact-everyday-look", new Vector2(420, 100), 1f, null,
            new Placed(new IntimateWindow(everyday, () => true) { WindowName = "Entwine intimate###compact-everyday" }, menuAt, Look: Palette.Entwine, Before: () => everyday.Compact = true));

        var pinned = CompactMoment(run => run.Press(IntimateButton.Faster), filled: true);
        (pinned.Stay, pinned.Compact) = (true, true);
        Compose("intimate-compact-stay", new Vector2(460, 100), 1f, null, new Placed(new IntimateWindow(pinned, () => true) { WindowName = "Entwine intimate###compact-pinned" }, menuAt, Look: Palette.Intimate));

        var pushing = stages[4].View;
        Compose("intimate-compact-large", new Vector2(620, 140), 1.5f, null,
            new Placed(new IntimateWindow(pushing, () => true) { WindowName = "Entwine intimate###compact-large" }, menuAt * 1.5f, Look: Palette.Intimate, Before: () => pushing.Compact = true));
        Compose("intimate-full-large-with-compact-button", new Vector2(376, 500) * 1.5f, 1.5f, null,
            new Placed(new IntimateWindow(pushing, () => true) { WindowName = "Entwine intimate###full-large" }, menuAt * 1.5f, Look: Palette.Intimate, Before: () => pushing.Compact = false));

        // Hovered: the pace says the line of status, the full menu's button says what it does.
        var pace = stages[0].View;
        var hovered = new IntimateWindow(pace, () => true) { WindowName = "Entwine intimate###compact-hover-pace" };
        pace.Compact = true;
        DrawOnce(hovered, menuAt, new Vector2(420, 160), 1f);
        hoverNext = (hovered.StripPace.Min + hovered.StripPace.Max) * 0.5f;
        Compose("intimate-compact-hover-pace", new Vector2(420, 160), 1f, null, new Placed(hovered, menuAt, Look: Palette.Intimate, Before: () => pace.Compact = true));
        hoverNext = hovered.FormAt;
        Compose("intimate-compact-hover-full", new Vector2(420, 160), 1f, null, new Placed(hovered, menuAt, Look: Palette.Intimate, Before: () => pace.Compact = true));

        var header = new IntimateWindow(pace, () => true) { WindowName = "Entwine intimate###full-hover-compact" };
        pace.Compact = false;
        DrawOnce(header, menuAt, new Vector2(376, 500), 1f);
        hoverNext = header.FormAt;
        Compose("intimate-full-hover-compact", new Vector2(376, 500), 1f, null, new Placed(header, menuAt, Look: Palette.Intimate, Before: () => pace.Compact = false));
        pace.Compact = false;
    }

    /// <summary> How large the strip is at a scale, and that all of it is inside the window and every word fits. </summary>
    private static void CompactSizes(float scale)
    {
        var at = new Vector2(24, 24) * scale;
        var word = scale == 1f ? "usual size" : FormattableString.Invariant($"{scale:0.#}x");
        foreach (var (file, _, view) in CompactStages())
        {
            var full = new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###size-full-{file}-{scale}" };
            view.Compact = false;
            var fullSize = DrawOnce(full, at, new Vector2(600, 800) * scale, scale);

            var strip = new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###size-strip-{file}-{scale}" };
            view.Compact = true;
            float paceNeed = 0f, pillNeed = 0f, countNeed = 0f;
            Vector2 size;
            using (var rig = new ToolsRig(strip, new Vector2(800, 300) * scale, at, null, scale, Palette.Intimate, () =>
                   {
                       foreach (var label in IntimatePace.Labels)
                           paceNeed = MathF.Max(paceNeed, ImGui.CalcTextSize(label).X);
                       foreach (var label in new[] { IntimatePace.Rising, IntimatePace.Together, IntimatePace.Resting })
                           paceNeed = MathF.Max(paceNeed, ImGui.CalcTextSize(label).X);
                       pillNeed = ImGui.CalcTextSize(IntimatePace.Together).X + 20f * Theme.Scale;
                       countNeed = ImGui.CalcTextSize("60 seconds").X;
                   }))
            {
                rig.Frames(6);
                size = rig.Size;
            }

            var (min, max) = strip.Strip;
            var clip = new Vector2(12f, 10f) * scale * 0.5f;
            var inside = min.X >= at.X + clip.X * 2f - 0.5f && min.Y >= at.Y + clip.Y * 2f - 0.5f && max.X <= at.X + size.X - clip.X && max.Y <= at.Y + size.Y - clip.Y;
            // At most 460 wide since End joined the strip (400 before it).
            CompactCheck(FormattableString.Invariant($"{file}, {word}: the strip is {size.X:0} by {size.Y:0}, the full menu {fullSize.X:0} by {fullSize.Y:0}; slim (at most {64 * scale:0} high, at most {460 * scale:0} wide) and less than a third as high"),
                strip.CompactShown && size.Y <= 64f * scale && size.Y >= 36f * scale && size.X <= 460f * scale && size.X >= 200f * scale && size.Y * 3f < fullSize.Y);
            CompactCheck(FormattableString.Invariant($"{file}, {word}: nothing is cut off: the strip ({min.X:0},{min.Y:0} to {max.X:0},{max.Y:0}) is inside what the window shows ({at.X + clip.X:0},{at.Y + clip.Y:0} to {at.X + size.X - clip.X:0},{at.Y + size.Y - clip.Y:0})"), inside);

            var paceWidth = strip.StripPace.Max.X - strip.StripPace.Min.X;
            var pillWidth = strip.StripClimax.Max.X - strip.StripClimax.Min.X;
            var dotRoom = IntimateWindow.PaceDotRoom * scale;
            CompactCheck(FormattableString.Invariant($"{file}, {word}: every name of the pace fits with its dot ({paceNeed + dotRoom:0} in {paceWidth:0}), and Together and \"60 seconds\" fit Climax ({pillNeed:0} and {countNeed:0} in {pillWidth:0})"),
                paceNeed + dotRoom <= paceWidth && pillNeed + 16f * scale <= pillWidth && countNeed + 16f * scale <= pillWidth);

            var shows = strip.StripClip;
            var signs = 4 + (view.Cum.Shows ? 1 : 0) + (view.Cum.MayPushOut ? 1 : 0);
            var signsIn = strip.StripIconCount == signs;
            for (var i = 0; i < strip.StripIconCount; i++)
                signsIn &= Within(strip.StripIcons[i], shows);
            CompactCheck(FormattableString.Invariant($"{file}, {word}: as drawn, the pace's dot and name ({Rect(strip.StripPaceText)}), the words in Climax ({Rect(strip.StripLabel)}) and all {strip.StripIconCount} of {signs} signs are inside what the window shows ({Rect(shows)})"),
                Within(strip.StripPaceText, shows) && Within(strip.StripLabel, shows) && signsIn);
            CompactCheck($"{file}, {word}: the pace's name stays over its own part, and the words stay inside the Climax pill",
                Within(strip.StripPaceText, strip.StripPace) && Within(strip.StripLabel, strip.StripClimax));

            var row = new[] { strip.SlowerAt, (strip.StripPace.Min + strip.StripPace.Max) * 0.5f, strip.FasterAt, strip.MiddleAt, strip.FormAt, strip.EndAt };
            var inOrder = true;
            for (var i = 1; i < row.Length; i++)
                inOrder &= row[i].X > row[i - 1].X && MathF.Abs(row[i].Y - row[0].Y) < 1f;
            var after = view.Cum.MayPushOut ? strip.PushOutAt : strip.CumAt;
            inOrder &= strip.CumAt.X > strip.EndAt.X && after.X >= strip.CumAt.X;
            CompactCheck($"{file}, {word}: one row, left to right: Slower, the pace, Faster, Climax, the full menu's button, the cross, Cum{(view.Cum.MayPushOut ? " and Push out" : string.Empty)}", inOrder);
            CompactCheck($"{file}, {word}: End is inside what the window shows ({Rect(strip.EndRect)})", Within(strip.EndRect, shows) && Within(strip.EndRect, strip.Strip));
            CompactCheck($"{file}, {word}: none of the rest is drawn: no speaker, lock, Sync, Line up or sockets",
                strip.SoundsAt == Vector2.Zero && strip.StayAt == Vector2.Zero && strip.SyncAt == Vector2.Zero && strip.LineUpAt == Vector2.Zero
                && strip.SocketAt[0] == Vector2.Zero && !strip.NudgesShown && (view.Cum.MayPushOut ? strip.PushOutAt != Vector2.Zero : strip.PushOutAt == Vector2.Zero));
            view.Compact = false;
        }
    }

    /// <summary> Every button of the strip, clicked where it is drawn, wired to the real flow on a made-up clock. </summary>
    private static void CompactClicks(float scale)
    {
        var word = scale == 1f ? "usual size" : FormattableString.Invariant($"{scale:0.#}x");
        var run = new IntimateRun().Begin();
        var view = run.View;
        view.Compact = true;
        var (cums, pushes, told) = (0, 0, new System.Collections.Generic.List<bool>());
        (view.Cum.Shows, view.Cum.MayCum, view.Cum.MayPushOut) = (true, true, true);
        view.Cum.Cum = () => cums++;
        view.Cum.PushOut = () => pushes++;
        view.SetCompact = told.Add;

        var menu = new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###compact-clicks-{scale}" };
        using var rig = new ToolsRig(menu, new Vector2(800, 600) * scale, new Vector2(24, 24) * scale, null, scale, Palette.Intimate, () =>
        {
            lock (run.Gate)
                run.Fill();
        });

        var seen = 0;
        string Reached()
        {
            var said = string.Empty;
            for (; seen < run.Reached.Count; seen++)
                said += run.Reached[seen] switch { IntimateButton.Slower => "S", IntimateButton.Faster => "F", IntimateButton.Climax => "C", _ => "A" };
            return said;
        }

        var flow = run.State.Flow;
        rig.Frames(6);
        rig.Click(menu.SlowerAt);
        CompactCheck($"{word}: Slower reaches the flow once", Reached() == "S" && flow.Step == 2);
        rig.Click(menu.FasterAt);
        rig.Click(menu.FasterAt);
        CompactCheck($"{word}: Faster reaches the flow once a press", Reached() == "FF" && flow.Step == 4);
        rig.Click((menu.StripPace.Min + menu.StripPace.Max) * 0.5f);
        rig.Click(new Vector2(menu.StripClimax.Min.X - 3f * scale, menu.MiddleAt.Y));
        CompactCheck($"{word}: the pace and the gap beside Climax are not buttons", Reached().Length == 0 && flow.Step == 4);

        rig.Click(menu.MiddleAt);
        CompactCheck($"{word}: Climax reaches the flow once, and the build-up begins", Reached() == "C" && view.Stage == IntimateStage.BuildUp);
        run.Wait(2f);
        rig.Click(menu.FasterAt);
        rig.Click(menu.MiddleAt);
        CompactCheck($"{word}: build-up: Faster and the countdown are deaf", Reached().Length == 0 && view.Stage == IntimateStage.BuildUp);
        rig.Click(menu.SlowerAt);
        CompactCheck($"{word}: build-up: Slower holds back", Reached() == "S" && view is { Stage: IntimateStage.Going, LastMove: IntimateMove.HeldBack });

        rig.Click(menu.MiddleAt);
        run.To(IntimatePhase.Climax).Wait(1f);
        Reached();
        var rev = flow.Rev;
        rig.Click(menu.SlowerAt);
        rig.Click(menu.FasterAt);
        rig.Click(menu.MiddleAt);
        CompactCheck($"{word}: climax: nothing of the pace can be pressed", Reached().Length == 0 && flow.Rev == rev && view.Stage == IntimateStage.Climax);

        run.To(IntimatePhase.After).Wait(1f);
        rig.Click(menu.MiddleAt);
        CompactCheck($"{word}: afterwards: Again is deaf until ready", Reached().Length == 0 && view is { Stage: IntimateStage.After, MayAgain: false });
        run.Wait(Climax.AgainAfter);
        rig.Click(menu.MiddleAt);
        CompactCheck($"{word}: afterwards: Again reaches the flow once", Reached() == "A" && view.Stage == IntimateStage.Going);

        rig.Click(menu.CumAt);
        CompactCheck($"{word}: Cum reaches what it does once ({cums})", cums == 1);
        (view.Cum.Coming, view.Cum.MayCum) = (true, false);
        rig.Frames(2);
        rig.Click(menu.CumAt);
        CompactCheck($"{word}: greyed while coming, Cum does nothing ({cums})", cums == 1);
        rig.Click(menu.PushOutAt);
        CompactCheck($"{word}: Push out reaches what it does once ({pushes})", pushes == 1);

        rig.Click(menu.FormAt);
        CompactCheck($"{word}: the strip's button after Climax opens the full menu, and says so to the view", !view.Compact && told.Count == 1 && !told[0] && !menu.CompactShown && menu.StayAt != Vector2.Zero);
        var step = menu.StayAt.X - menu.SoundsAt.X;
        CompactCheck(FormattableString.Invariant($"{word}: the full menu's header: compact, speaker, lock, cross, compact away from the cross and the cross {menu.EndAt.X - menu.StayAt.X - step:0.#} px further off than the rest"),
            menu.FormAt.X < menu.SoundsAt.X && menu.SoundsAt.X < menu.StayAt.X && menu.StayAt.X < menu.EndAt.X && menu.EndAt.X - menu.StayAt.X - step >= 2f * scale - 0.1f);
        rig.Click(menu.FormAt);
        CompactCheck($"{word}: the full menu's compact button goes back to the strip", view.Compact && told.Count == 2 && told[1] && menu.CompactShown && menu.StayAt == Vector2.Zero);

        // The cross on the strip: as on the full menu, it asks first, a double click does nothing, and a second click a moment later ends the round once.
        var ends = 0;
        view.Leave = () => ends++;
        rig.Frames(6);
        rig.Click(menu.EndAt);
        CompactCheck($"{word}: the strip's cross only asks at the first click, the round goes on", menu.EndArmed && ends == 0 && menu.CompactShown);
        rig.Click(menu.EndAt);
        CompactCheck($"{word}: ...a second click right after it, as a double click, does nothing", menu.EndArmed && ends == 0);
        rig.Frames(30);
        rig.Click(menu.EndAt);
        CompactCheck($"{word}: ...a second click a moment later ends the round, once", ends == 1 && !menu.EndArmed);
    }

    /// <summary> The cross on the full menu: asks before it ends, a double click does nothing, and the second click ends the round once. </summary>
    private static void FullMenuEnd(float scale)
    {
        var word = scale == 1f ? "usual size" : FormattableString.Invariant($"{scale:0.#}x");
        const string name = "Aerith Valentine";
        var run = new IntimateRun { PartnerName = name }.Begin();
        var view = run.View;
        view.Compact = false;
        var leaves = 0;
        view.Leave = () =>
        {
            leaves++;
            lock (run.Gate)
                run.State.Leave();
        };

        var menu = new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###full-end-{scale}" };
        using var rig = new ToolsRig(menu, new Vector2(800, 600) * scale, new Vector2(24, 24) * scale, null, scale, Palette.Intimate, () =>
        {
            lock (run.Gate)
                run.Fill();
        });

        rig.Frames(6);
        CompactCheck($"{word}: the cross is in the header, last on the first line", menu.EndAt != Vector2.Zero && menu.StayAt.X < menu.EndAt.X && MathF.Abs(menu.EndAt.Y - menu.StayAt.Y) < 1f && menu.EndRect.Max.X <= menu.HeaderRect.Max.X + 1f);
        CompactCheck($"{word}: the full menu shows the partner's name uncut ({menu.NameShown}) and the pace line uncut ({menu.PaceShown})",
            menu.NameShown == name && menu.PaceShown is IntimateWindow.SharedPace or IntimateWindow.OwnPace);

        rig.Click(menu.EndAt);
        CompactCheck($"{word}: the first click on the cross only asks, the round goes on", menu.EndArmed && menu.IsOpen && leaves == 0 && run.State.Active);
        rig.Click(menu.EndAt);
        CompactCheck($"{word}: a second click right after it, as a double click, does nothing", menu.EndArmed && leaves == 0 && run.State.Active);
        rig.Frames(30);
        CompactCheck($"{word}: ...and the line under the name asks, uncut ({menu.PaceShown})", menu.PaceShown == IntimateWindow.EndSure);
        rig.Click(menu.EndAt);
        CompactCheck($"{word}: a second click a moment later ends the round, once", leaves == 1 && !run.State.Active && !menu.EndArmed);

        var again = new IntimateRun().Begin();
        var leftAgain = 0;
        again.View.Leave = () => leftAgain++;
        var other = new IntimateWindow(again.View, () => true) { WindowName = $"Entwine intimate###full-end-wait-{scale}" };
        using (var second = new ToolsRig(other, new Vector2(800, 600) * scale, new Vector2(24, 24) * scale, null, scale, Palette.Intimate, () =>
               {
                   lock (again.Gate)
                       again.Fill();
               }))
        {
            second.Frames(6);
            second.Click(other.EndAt);
            second.Frames((int)(IntimateWindow.EndWaits * 60) + 10);
            CompactCheck($"{word}: the cross stops asking after {IntimateWindow.EndWaits:0} s", !other.EndArmed);
            second.Click(other.EndAt);
            CompactCheck($"{word}: ...and a click after that asks again, it does not end", other.EndArmed && leftAgain == 0);

            if (scale == 1f)
            {
                second.Frames((int)(IntimateWindow.EndWaits * 60) + 10);
                second.Screen.MoveMouse(other.EndAt);
                second.Frames(40);
                var file = System.IO.Path.Combine(output, "intimate-full-end-hover.png");
                second.Screen.Save(file);
                Console.WriteLine(file);
                second.Click(other.EndAt);
                second.Screen.MoveMouse(other.EndAt);
                second.Frames(10);
                file = System.IO.Path.Combine(output, "intimate-full-end-asks.png");
                second.Screen.Save(file);
                Console.WriteLine(file);
            }
        }

    }

    /// <summary> Whether a drawn place lies inside another, half a pixel either way, and is not empty. </summary>
    private static bool Within((Vector2 Min, Vector2 Max) inner, (Vector2 Min, Vector2 Max) outer)
        => inner.Max.X > inner.Min.X && inner.Max.Y > inner.Min.Y
           && inner.Min.X >= outer.Min.X - 0.5f && inner.Min.Y >= outer.Min.Y - 0.5f && inner.Max.X <= outer.Max.X + 0.5f && inner.Max.Y <= outer.Max.Y + 0.5f;

    private static string Rect((Vector2 Min, Vector2 Max) rect) => FormattableString.Invariant($"{rect.Min.X:0},{rect.Min.Y:0} to {rect.Max.X:0},{rect.Max.Y:0}");

    /// <summary> Push out (and Cum) show up between two frames: a click at the full menu's button still opens the full menu and lets nothing out. </summary>
    private static void CompactPushOutAppears(float scale)
    {
        var word = scale == 1f ? "usual size" : FormattableString.Invariant($"{scale:0.#}x");
        foreach (var cumFirst in new[] { true, false })
        {
            var view = CompactMoment(run => run.Press(IntimateButton.Faster), cum: cumFirst);
            var (cums, pushes) = (0, 0);
            (view.Compact, view.Cum.MayPushOut) = (true, false);
            view.Cum.Cum = () => cums++;
            view.Cum.PushOut = () => pushes++;
            var menu = new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###compact-push-appears-{scale}-{cumFirst}" };
            using var rig = new ToolsRig(menu, new Vector2(800, 300) * scale, new Vector2(24, 24) * scale, null, scale, Palette.Intimate);
            rig.Frames(6);
            var full = menu.FormAt;
            (view.Cum.Shows, view.Cum.MayCum, view.Cum.MayPushOut) = (true, true, true);
            rig.Click(full);
            var what = cumFirst ? "Push out shows up" : "Cum and Push out show up";
            CompactCheck(FormattableString.Invariant($"{word}: {what} between two frames; a click where the full menu's button was ({full.X:0},{full.Y:0}) opens the full menu and lets nothing out ({cums} cum, {pushes} push out)"),
                !view.Compact && cums == 0 && pushes == 0);
        }
    }

    /// <summary> Staying in place, the strip has a pink lock after the full menu's button that frees the character. </summary>
    private static void CompactPinned(float scale)
    {
        var word = scale == 1f ? "usual size" : FormattableString.Invariant($"{scale:0.#}x");
        var view = CompactMoment(run => run.Press(IntimateButton.Faster), filled: true);
        var told = new System.Collections.Generic.List<bool>();
        (view.Compact, view.Stay) = (true, true);
        view.SetStay = told.Add;
        var menu = new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###compact-pinned-{scale}" };
        using var rig = new ToolsRig(menu, new Vector2(800, 300) * scale, new Vector2(24, 24) * scale, null, scale, Palette.Intimate);
        rig.Frames(6);
        var full = menu.FormAt;
        var pinIn = menu.StripIconCount == 7;
        for (var i = 0; i < menu.StripIconCount; i++)
            pinIn &= Within(menu.StripIcons[i], menu.StripClip);
        CompactCheck($"{word}: staying in place, the strip shows the lock after the full menu's button and before Cum, inside the window; the window can be moved, and Escape does not close it",
            menu.StayAt != Vector2.Zero && menu.StayAt.X > menu.FormAt.X && menu.CumAt.X > menu.StayAt.X && pinIn && (menu.Flags & ImGuiWindowFlags.NoMove) == 0 && !menu.RespectCloseHotkey);
        rig.Click(menu.StayAt);
        CompactCheck($"{word}: the strip's lock frees the character and says so; the full menu's button stays put",
            !view.Stay && told.Count == 1 && !told[0] && menu.StayAt == Vector2.Zero && menu.FormAt == full && (menu.Flags & ImGuiWindowFlags.NoMove) == 0);
    }

    /// <summary> One window on a screen of its own, placed as the game places it: only where the window asks to go, after its PreDraw. A start is given to the window as the plugin gives one, for its first use. </summary>
    private sealed class DeskRig : IDisposable
    {
        private readonly Screen screen;

        public readonly IntimateWindow Window;

        /// <summary> Where the window was and how large, in the last frame. </summary>
        public Vector2 At, Size;

        public readonly Vector2 ScreenSize;

        public DeskRig(IntimateWindow menu, Vector2? start, Vector2 screenSize)
        {
            if (start is { } given)
                (menu.Position, menu.PositionCondition) = (given, ImGuiCond.FirstUseEver);
            screen = new Screen((int)screenSize.X, (int)screenSize.Y, fonts);
            var icons = screen;
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(icons.IconFont);
                return FontPop.Instance;
            };
            Theme.Snap(Palette.Intimate);
            (Window, ScreenSize) = (menu, screenSize);
        }

        public void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    Window.PreDraw();
                    if (Window.Position is { } asked)
                        ImGui.SetNextWindowPos(asked, Window.PositionCondition);
                    ImGui.Begin(Window.WindowName, Window.Flags);
                    Window.Draw();
                    (At, Size) = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
                    ImGui.End();
                    Window.PostDraw();
                });
            }
        }

        public void Click(Vector2 at)
        {
            screen.Press(at);
            Frames(2);
            screen.Release();
            Frames(3);
            screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            Frames(6);
        }

        /// <summary> The whole window is on the screen. </summary>
        public bool OnScreen => At.X >= -0.5f && At.Y >= -0.5f && At.X + Size.X <= ScreenSize.X + 0.5f && At.Y + Size.Y <= ScreenSize.Y + 0.5f;

        public string Where => FormattableString.Invariant($"{At.X:0},{At.Y:0} to {At.X + Size.X:0},{At.Y + Size.Y:0} on {ScreenSize.X:0} by {ScreenSize.Y:0}");

        public void Dispose() => Theme.Snap(Palette.Entwine);
    }

    /// <summary> Switching puts the new form's button under the one pressed, and keeps the window on the screen at its edges and when the strip grows. </summary>
    /// <summary> The full menu against the right edge with Push out to press: switching to the strip, a click where the full menu's buttons were a moment later lets nothing out. </summary>
    private static void CompactSwitchAtEdge(bool pinned)
    {
        var screen = new Vector2(1200, 900);
        var view = CompactMoment(run => run.Press(IntimateButton.Faster), filled: true);
        (view.Compact, view.Stay) = (false, pinned);
        var (cums, pushes) = (0, 0);
        view.Cum.Cum = () => cums++;
        view.Cum.PushOut = () => pushes++;
        var size = new Vector2(376, 0);
        using (var sizing = new DeskRig(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###edge-switch-size-{pinned}" }, new Vector2(100, 300), screen))
        {
            sizing.Frames(6);
            size = sizing.Size;
        }

        foreach (var which in new[] { "speaker", "lock", "close" })
        {
            view.Compact = false;
            using var rig = new DeskRig(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###edge-switch-{pinned}-{which}" }, new Vector2(screen.X - size.X, 300), screen);
            rig.Frames(6);
            var menu = rig.Window;
            var at = which == "speaker" ? menu.SoundsAt : which == "lock" ? menu.StayAt : menu.EndAt;
            rig.Click(menu.FormAt);
            rig.Frames(40);
            var before = (cums, pushes);
            rig.Click(at);
            CompactCheck(FormattableString.Invariant($"{(pinned ? "staying in place, " : "")}full menu against the right edge, switched to the strip: a click where its {which} was, about 0.7 s later, lets nothing out ({cums - before.cums} cum, {pushes - before.pushes} push out)"),
                cums == before.cums && pushes == before.pushes);
        }
    }

    private static void CompactStays()
    {
        var screen = new Vector2(1200, 900);
        IntimateWindow Menu(IntimateView view, string name) => new(view, () => true) { WindowName = $"Entwine intimate###compact-stays-{name}" };

        // In the middle: there and back, each button lands under the other, and the full menu comes back to its corner.
        var view = CompactMoment(run => run.Press(IntimateButton.Faster));
        view.Compact = false;
        Vector2 fullAt, fullSize, stripSize;
        using (var rig = new DeskRig(Menu(view, "middle"), new Vector2(500, 300), screen))
        {
            rig.Frames(6);
            (fullAt, fullSize) = (rig.At, rig.Size);
            var pressed = rig.Window.FormAt;
            rig.Click(pressed);
            var landed = rig.Window.FormAt;
            stripSize = rig.Size;
            CompactCheck(FormattableString.Invariant($"switching to the strip puts its full menu's button under the one pressed ({Vector2.Distance(pressed, landed):0.#} px away), strip {rig.Where}"),
                view.Compact && Vector2.Distance(pressed, landed) < 1f && rig.OnScreen && stripSize.Y < fullSize.Y / 3f);
            var back = rig.Window.FormAt;
            rig.Click(back);
            CompactCheck(FormattableString.Invariant($"...and back: the compact button lands under the one pressed ({Vector2.Distance(back, rig.Window.FormAt):0.#} px away), the full menu at its corner again ({fullAt.X:0},{fullAt.Y:0} then {rig.At.X:0},{rig.At.Y:0}) and its size ({fullSize.X:0} by {fullSize.Y:0} then {rig.Size.X:0} by {rig.Size.Y:0})"),
                !view.Compact && Vector2.Distance(back, rig.Window.FormAt) < 1f && Vector2.Distance(fullAt, rig.At) < 1f && rig.Size == fullSize);
        }

        // The full menu against the right edge, staying in place and with Cum and Push out: the strip is wider there, and stays on the screen.
        var right = CompactMoment(run => run.Press(IntimateButton.Faster), filled: true);
        (right.Compact, right.Stay) = (false, true);
        using (var rig = new DeskRig(Menu(right, "right"), new Vector2(screen.X - fullSize.X, 300), screen))
        {
            rig.Frames(6);
            var before = rig.Where;
            rig.Click(rig.Window.FormAt);
            var button = rig.Window.FormAt;
            CompactCheck(FormattableString.Invariant($"the full menu against the right edge ({before}): the strip stays on the screen ({rig.Where}) with its full menu's button and Push out on it"),
                right.Compact && rig.OnScreen && button.X < screen.X && rig.Window.PushOutAt.X < screen.X);
        }

        // The strip parked at the bottom: the full menu opens upward enough to be all on the screen.
        var bottom = CompactMoment(run => run.Press(IntimateButton.Faster));
        bottom.Compact = true;
        using (var rig = new DeskRig(Menu(bottom, "bottom"), new Vector2(400, screen.Y - stripSize.Y), screen))
        {
            rig.Frames(6);
            var before = rig.Where;
            rig.Click(rig.Window.FormAt);
            CompactCheck(FormattableString.Invariant($"the strip at the bottom edge ({before}): the full menu is all on the screen ({rig.Where})"),
                !bottom.Compact && rig.OnScreen && rig.Size.Y > stripSize.Y * 3f);
        }

        // The strip against the right edge: Push out (and Cum) come before Slower, the rest stays where it was, and a click a second later where the full menu's button was opens the full menu.
        foreach (var withCum in new[] { false, true })
        {
            var grows = CompactMoment(run => run.Press(IntimateButton.Faster), cum: false);
            grows.Compact = true;
            var (cums, pushes) = (0, 0);
            grows.Cum.Cum = () => cums++;
            grows.Cum.PushOut = () => pushes++;
            var what = withCum ? "Cum and Push out show up" : "Push out shows up";
            using var rig = new DeskRig(Menu(grows, $"grows-{withCum}"), new Vector2(screen.X - 60, 500), screen);
            rig.Frames(6);
            var before = rig.Where;
            var menu = rig.Window;
            var (slower, faster, climax, full) = (menu.SlowerAt, menu.FasterAt, menu.MiddleAt, menu.FormAt);
            (grows.Cum.Shows, grows.Cum.MayCum, grows.Cum.MayPushOut) = (withCum, withCum, true);
            rig.Frames(4);
            var still = Moved((slower, menu.SlowerAt), (faster, menu.FasterAt), (climax, menu.MiddleAt), (full, menu.FormAt));
            var half = (menu.Strip.Max.Y - menu.Strip.Min.Y) * 0.5f;
            var newest = withCum ? MathF.Max(menu.CumAt.X, menu.PushOutAt.X) : menu.PushOutAt.X;
            CompactCheck(FormattableString.Invariant($"the strip against the right edge ({before}): {what} before Slower ({rig.Where}); Slower, Faster, Climax and the full menu's button stay where they were ({still:0.#} px), the new ones where no button was"),
                rig.OnScreen && still < 0.5f && newest + half <= slower.X - half + 0.5f && rig.At.X + rig.Size.X >= screen.X - 0.5f);
            rig.Frames(56);
            rig.Click(full);
            CompactCheck(FormattableString.Invariant($"...a second later a click where the full menu's button was ({full.X:0},{full.Y:0}) opens the full menu and lets nothing out ({cums} cum, {pushes} push out)"),
                !grows.Compact && cums == 0 && pushes == 0 && rig.OnScreen);
        }

        // Against the right edge, Cum, then Push out, then each goes again: nothing else moves, Cum stays put while Push out comes and goes, and both work a moment later.
        var steps = CompactMoment(run => run.Press(IntimateButton.Faster), cum: false);
        steps.Compact = true;
        var (stepCums, stepPushes) = (0, 0);
        steps.Cum.Cum = () => stepCums++;
        steps.Cum.PushOut = () => stepPushes++;
        using (var rig = new DeskRig(Menu(steps, "steps"), new Vector2(screen.X - 60, 500), screen))
        {
            rig.Frames(6);
            var menu = rig.Window;
            var (slower, full) = (menu.SlowerAt, menu.FormAt);
            (steps.Cum.Shows, steps.Cum.MayCum) = (true, true);
            rig.Frames(4);
            var cumAt = menu.CumAt;
            var moved = Moved((slower, menu.SlowerAt), (full, menu.FormAt));
            steps.Cum.MayPushOut = true;
            rig.Frames(4);
            moved = MathF.Max(moved, Moved((slower, menu.SlowerAt), (full, menu.FormAt), (cumAt, menu.CumAt)));
            var pushIn = menu.PushOutAt.X < cumAt.X && rig.OnScreen;
            rig.Frames(60);
            rig.Click(menu.PushOutAt);
            rig.Click(menu.CumAt);
            var worked = (stepCums, stepPushes);
            steps.Cum.MayPushOut = false;
            rig.Frames(4);
            moved = MathF.Max(moved, Moved((slower, menu.SlowerAt), (full, menu.FormAt), (cumAt, menu.CumAt)));
            steps.Cum.Shows = false;
            rig.Frames(4);
            moved = MathF.Max(moved, Moved((slower, menu.SlowerAt), (full, menu.FormAt)));
            CompactCheck(FormattableString.Invariant($"against the right edge, Cum comes, then Push out before it, then each goes: the rest and Cum stay put ({moved:0.#} px at most), both work a second later ({worked.stepCums} cum, {worked.stepPushes} push out), and the strip ends at the edge again ({rig.Where})"),
                moved < 0.5f && pushIn && worked == (1, 1) && rig.OnScreen && rig.At.X + rig.Size.X >= screen.X - 0.5f && menu.CumAt == Vector2.Zero && menu.PushOutAt == Vector2.Zero);
        }

        // Freed on the strip, Cum slides to where the lock was: a click there a second later lets nothing out, two seconds later Cum works.
        var unpin = CompactMoment(run => run.Press(IntimateButton.Faster));
        (unpin.Compact, unpin.Stay) = (true, true);
        var unpinCums = 0;
        unpin.Cum.Cum = () => unpinCums++;
        using (var rig = new DeskRig(Menu(unpin, "unpin"), new Vector2(400, 500), screen))
        {
            rig.Frames(6);
            var menu = rig.Window;
            var pin = menu.StayAt;
            rig.Click(pin);
            var half = (menu.Strip.Max.Y - menu.Strip.Min.Y) * 0.5f;
            var over = MathF.Abs(menu.CumAt.X - pin.X) < half;
            rig.Frames(49);
            rig.Click(pin);
            var early = unpinCums;
            rig.Frames(60);
            rig.Click(menu.CumAt);
            CompactCheck(FormattableString.Invariant($"freed on the strip, Cum takes the lock's spot ({over}); a click there a second later lets nothing out ({early} cum), and later Cum works ({unpinCums})"),
                !unpin.Stay && over && early == 0 && unpinCums == 1);
        }

        Theme.Snap(Palette.Entwine);
    }

    /// <summary> The most any of the pairs, a spot before and after, lie apart. </summary>
    private static float Moved(params (Vector2 Was, Vector2 Now)[] pairs)
    {
        var most = 0f;
        foreach (var (was, now) in pairs)
            most = MathF.Max(most, Vector2.Distance(was, now));
        return most;
    }

    /// <summary> The menu as the plugin makes it, placed as the game places it: on first use at the spot the plugin gives, and back there after the strip and back. </summary>
    private static void CompactFirstUse()
    {
        var game = Populated();
        var menu = game.Plugin.Intimate.Window;
        var (asked, when) = (menu.Position, menu.PositionCondition);
        using var rig = new DeskRig(menu, null, new Vector2(1200, 900));
        rig.Frames(6);
        var first = rig.At;
        CompactCheck(FormattableString.Invariant($"on first use the menu opens at the spot the plugin gives ({asked?.X:0},{asked?.Y:0}, {when}): it is at {first.X:0},{first.Y:0}"),
            asked is { } spot && when == ImGuiCond.FirstUseEver && Vector2.Distance(spot, first) < 0.5f && !menu.CompactShown);
        rig.Click(menu.FormAt);
        var strip = rig.At;
        rig.Frames(30);
        var stays = Vector2.Distance(strip, rig.At) < 0.5f && menu.CompactShown;
        rig.Click(menu.FormAt);
        rig.Frames(30);
        CompactCheck(FormattableString.Invariant($"...switched to the strip it stays where it went ({stays}), and back the full menu is at its spot again ({rig.At.X:0},{rig.At.Y:0}), with the plugin's spot for first use kept ({menu.Position?.X:0},{menu.Position?.Y:0}, {menu.PositionCondition})"),
            stays && !menu.CompactShown && Vector2.Distance(first, rig.At) < 0.5f && menu.Position == asked && menu.PositionCondition == when);
        game.Plugin.Intimate.View.Compact = false;
    }

    /// <summary> The switch on the Intimate mode card, and the plugin keeping the menu and the setting the same. </summary>
    private static void CompactSetting()
    {
        var game = Populated();
        var config = game.Config;
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Intimate);
        Ui.AllMoreOpen = true;
        var rows = RowsOf(main, new Vector2(900, 2600)).ConvertAll(row => row.Label);
        CompactCheck($"under More on the Intimate tab there is the \"{IntimatePanel.CompactRow}\" switch, before the pace's rows, off as it comes",
            rows.Contains(IntimatePanel.CompactRow) && rows.IndexOf(IntimatePanel.CompactRow) < rows.IndexOf(IntimatePanel.RockRow) && !config.IntimateCompact && !new Configuration().IntimateCompact);
        Shoot("intimate-card-compact-switch", main, new Vector2(470, 760));
        Ui.AllMoreOpen = false;

        var service = game.Plugin.Intimate;
        config.IntimateCompact = true;
        service.Tick();
        CompactCheck("switched on in the settings, the menu is the strip", service.View.Compact);
        var written = config.Written;
        service.View.SetCompact?.Invoke(false);
        service.Tick();
        CompactCheck($"switched back on the menu, the setting follows and is saved ({config.Written - written} written)", !config.IntimateCompact && !service.View.Compact && (config.Written > written || config.HasUnsaved()));
    }
}
