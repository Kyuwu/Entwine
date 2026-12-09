using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// What can be said about a look without looking at it: that it has every colour, that its text reads on every
/// surface it lies on (contrast as WCAG counts it, 4.5 to 1 for text), that changing the look takes its time and
/// never jumps, and that the intimate menu stays away without adult content.
/// </summary>
internal static class PaletteChecks
{
    /// <summary> The least contrast text may have against what it lies on. </summary>
    private const float Least = 4.5f;

    private static int passed;
    private static int failed;

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            passed++;
            return;
        }

        failed++;
        Console.WriteLine($"FAIL  look: {name}");
    }

    /// <summary> Returns how many of the checks failed. </summary>
    /// <param name="fonts"> Where Dalamud's fonts are, for the screen the menu is pressed on. </param>
    public static int Run(string fonts)
    {
        passed = failed = 0;
        Theme.Snap(true);

        foreach (var look in new[] { Palette.Entwine, Palette.Intimate })
        {
            var missing = 0;
            foreach (var tone in Enum.GetValues<Tone>())
            {
                if (look[tone].W <= 0f)
                    missing++;
            }

            Check($"{look.Name} has a colour for every one of the {Palette.Tones} tones", missing == 0);
        }

        Contrast(Palette.Intimate, strict: true);

        // The everyday look is as it was; its numbers are listed for comparison, not judged.
        Contrast(Palette.Entwine, strict: false);

        Fade();
        Gray();
        Menu();
        Presses(fonts);

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        Console.WriteLine($"looks and the intimate menu: {passed} passed, {failed} failed");
        return failed;
    }

    // ---- contrast ----

    private static void Contrast(Palette look, bool strict)
    {
        var lowest = float.MaxValue;
        var lowestName = string.Empty;
        var lowestSign = float.MaxValue;
        var lowestSignName = string.Empty;
        var pairs = 0;
        void Pair(string name, Vector4 ink, Vector4 on, float least = Least)
        {
            pairs++;
            var ratio = Ratio(ink, on);
            if (least >= Least && ratio < lowest)
                (lowest, lowestName) = (ratio, name);
            if (least < Least && ratio < lowestSign)
                (lowestSign, lowestSignName) = (ratio, name);
            if (strict)
                Check(FormattableString.Invariant($"{look.Name}: {name} is {ratio:0.00} to 1, under {least:0.0}"), ratio >= least);
        }

        Tone[] surfaces = [Tone.Window, Tone.Sidebar, Tone.Card, Tone.Raised, Tone.RaisedHover, Tone.Popup];

        // Words: the usual ones and the quiet ones on everything, pressed controls included.
        // The faint ones are for hints, small titles and what is switched off: text on the window, a card, the list
        // of pages and a menu; on a control they are only ever a sign or something that cannot be pressed, where 3 does.
        foreach (var surface in surfaces)
        {
            Pair($"Text on {surface}", look[Tone.Text], look[surface]);
            Pair($"Muted on {surface}", look[Tone.Muted], look[surface]);
            Pair($"Faint on {surface}", look[Tone.Faint], look[surface], surface is Tone.Raised or Tone.RaisedHover ? 3f : Least);
        }

        Pair("Text on Pressed", look[Tone.Text], look[Tone.Pressed]);
        Pair("Muted on Pressed", look[Tone.Muted], look[Tone.Pressed]);

        // Words in a colour: on the window, on a card, and on a control.
        foreach (var accent in new[] { Tone.Pink, Tone.PinkBright, Tone.Blue, Tone.Lilac, Tone.Good, Tone.Warn, Tone.Bad })
        {
            foreach (var surface in new[] { Tone.Window, Tone.Card, Tone.Raised })
                Pair($"{accent} on {surface}", look[accent], look[surface]);

            // A pill: the colour's own word on a wash of it over a card. A chip that is on: plain text on a stronger wash.
            Pair($"{accent} pill on Card", look[accent], Over(look[accent], 0.17f, look[Tone.Card]));
            Pair($"Text on a {accent} chip, on Card", look[Tone.Text], Over(look[accent], 0.42f, look[Tone.Card]));
            Pair($"Text on a {accent} chip, on Window", look[Tone.Text], Over(look[accent], 0.42f, look[Tone.Window]));
        }

        // The button to press, at rest, under the mouse and held; and the number on a slider's grab.
        Pair("OnAccent on the button to press", look[Tone.OnAccent], Vector4.Lerp(look[Tone.PinkDeep], look[Tone.Pink], 0.35f));
        Pair("OnAccent on the button to press, hovered", look[Tone.OnAccent], look[Tone.Pink]);
        Pair("OnAccent on a held button", look[Tone.OnAccent], look[Tone.PinkDeep]);
        Pair("Text on a slider's grab", look[Tone.Text], look[Tone.Grab]);

        // The intimate menu's own: the word on the beating disc, from its edge to its middle, in the colour of the
        // window; and the knob on a switch that is on (a shape, 3 to 1).
        foreach (var disc in new[] { Tone.PinkDeep, Tone.Pink, Tone.PinkBright })
            Pair($"Window on the climax disc ({disc})", look[Tone.Window] with { W = 1f }, look[disc]);
        Pair("Knob on a switch that is on", look[Tone.Knob], Over(look[Tone.Pink], 0.88f, look[Tone.Card]), 3f);

        Console.WriteLine(FormattableString.Invariant($"  {look.Name}: {pairs} pairs of ink and surface; lowest for text {lowest:0.00} to 1 ({lowestName}), lowest for signs {lowestSign:0.00} to 1 ({lowestSignName})"));
    }

    /// <summary> How bright a colour is to the eye, 0 to 1, as WCAG counts it. </summary>
    private static float Luminance(Vector4 colour)
    {
        static float Linear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        return 0.2126f * Linear(colour.X) + 0.7152f * Linear(colour.Y) + 0.0722f * Linear(colour.Z);
    }

    private static float Ratio(Vector4 a, Vector4 b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (MathF.Max(la, lb) + 0.05f) / (MathF.Min(la, lb) + 0.05f);
    }

    /// <summary> A colour laid over another, this much of it showing. </summary>
    private static Vector4 Over(Vector4 top, float share, Vector4 under) => Vector4.Lerp(under, top, share) with { W = 1f };

    // ---- the change from one look to the other ----

    private static void Fade()
    {
        static bool Near(Vector4 a, Vector4 b) => (a - b).Length() < 0.002f;

        Theme.Snap(Palette.Entwine);
        Check("at the start the everyday look is in use", ReferenceEquals(Theme.Look, Palette.Entwine) && Near(Theme.Full.Pink, Palette.Entwine[Tone.Pink]) && Theme.Glow == 0f);

        Theme.Use(Palette.Intimate);
        Check("choosing a look changes nothing at once", Near(Theme.Full.Window, Palette.Entwine[Tone.Window]) && Theme.Fade == 0f);

        // 0.3 seconds on, at sixty frames a second: half way, every colour between the two.
        for (var frame = 0; frame < 18; frame++)
            Theme.Tick(true, 1f / 60f);
        var half = Vector4.Lerp(Palette.Entwine[Tone.Window], Palette.Intimate[Tone.Window], 0.5f);
        Check("half way after 0.3 s", MathF.Abs(Theme.Fade - 0.5f) < 0.01f && Near(Theme.Full.Window, half));
        Check("the glow comes in with it", Theme.Glow > 0.4f && Theme.Glow < 0.6f);

        // Changing back half way starts from what is on the screen.
        var shown = Theme.Full.Card;
        Theme.Use(Palette.Entwine);
        Check("changing back half way does not jump", Near(Theme.Full.Card, shown));
        Theme.Tick(true, 1f / 60f);
        Check("...and moves on from there", (Theme.Full.Card - shown).Length() < 0.01f);
        for (var frame = 0; frame < 36; frame++)
            Theme.Tick(true, 1f / 60f);
        Check("back in the everyday look 0.6 s later", Theme.Fade == 1f && Theme.Full.Card == Palette.Entwine[Tone.Card]);

        // The whole way takes 0.6 seconds: not there a frame before, there at the end, whatever the frame rate.
        foreach (var fps in new[] { 30, 60, 144 })
        {
            Theme.Snap(Palette.Entwine);
            Theme.Use(Palette.Intimate);
            var frames = (int)MathF.Round(Theme.FadeTime * fps);
            for (var frame = 0; frame < frames - 2; frame++)
                Theme.Tick(true, 1f / fps);
            var early = Theme.Fade < 1f;
            for (var frame = 0; frame < 3; frame++)
                Theme.Tick(true, 1f / fps);
            Check(FormattableString.Invariant($"the change takes {Theme.FadeTime:0.0} s at {fps} frames a second"), early && Theme.Fade == 1f && Theme.Full.Pink == Palette.Intimate[Tone.Pink] && Theme.Glow == 1f);
        }

        // Words on the accent and the knob of a switch read all the way through the change, both ways, at every
        // frame: never less than the everyday look's own words on its own accent.
        foreach (var (from, to) in new[] { (Palette.Entwine, Palette.Intimate), (Palette.Intimate, Palette.Entwine) })
        {
            var floor = MathF.Min(Palette.Contrast(Palette.Entwine[Tone.OnAccent], Palette.Entwine[Tone.Pink]), Palette.Contrast(Palette.Intimate[Tone.OnAccent], Palette.Intimate[Tone.Pink]));
            var (worstWords, worstKnob) = (float.MaxValue, float.MaxValue);
            Theme.Snap(from);
            Theme.Use(to);
            for (var frame = 0; frame < 40; frame++)
            {
                Theme.Tick(true, 1f / 60f);
                worstWords = MathF.Min(worstWords, Palette.Contrast(Theme.Full.OnAccent, Theme.Full.Pink));
                worstKnob = MathF.Min(worstKnob, Palette.Contrast(Theme.Full.Knob, Theme.Full.Pink));
            }

            Check(FormattableString.Invariant($"from {from.Name} to {to.Name}: words on the accent read through the change (at worst {worstWords:0.00} to 1, the knob {worstKnob:0.00}; the looks themselves {floor:0.00})"),
                worstWords >= floor - 0.01f && worstKnob >= floor - 0.01f && Theme.Full.OnAccent == to[Tone.OnAccent]);
        }

        // A frame without time, or with a broken clock, leaves the look alone.
        Theme.Snap(Palette.Entwine);
        Theme.Use(Palette.Intimate);
        Theme.Tick(true, 0f);
        Theme.Tick(true, float.NaN);
        Theme.Tick(true, -1f);
        Check("a frame without time changes nothing", Theme.Fade == 0f && Near(Theme.Full.Pink, Palette.Entwine[Tone.Pink]));

        // One long frame gets there and no further.
        Theme.Tick(true, 5f);
        Check("one long frame ends the change", Theme.Fade == 1f && Theme.Full.Text == Palette.Intimate[Tone.Text]);

        // Choosing the look that is already in use starts nothing.
        Theme.Use(Palette.Intimate);
        Check("choosing the look in use starts nothing", Theme.Fade == 1f);

        Theme.Snap(Palette.Entwine);
        Check("a look at once", Theme.Fade == 1f && Theme.Full.Window == Palette.Entwine[Tone.Window] && ReferenceEquals(Theme.Look, Palette.Entwine));
    }

    // ---- gray while Entwine is off ----

    private static void Gray()
    {
        Theme.Snap(Palette.Intimate);
        Theme.Snap(false);
        var gold = Theme.Pink;
        Check("off, the intimate look is gray too", MathF.Abs(gold.X - gold.Y) < 0.001f && MathF.Abs(gold.Y - gold.Z) < 0.001f && Theme.Glow == 0f);
        Check("...and the main switch keeps its colour", MathF.Abs(Theme.MainSwitch.X - Theme.MainSwitch.Z) > 0.1f);
        Theme.Snap(true);
        Check("on, it has its colour and its glow", Theme.Pink == Palette.Intimate[Tone.Pink] && Theme.Glow == 1f);
        Theme.Snap(Palette.Entwine);
    }

    // ---- the menu ----

    private static void Menu()
    {
        var adult = true;
        var view = new IntimateView { Active = true, Partner = "Mira Sol" };
        var menu = new IntimateWindow(view, () => adult);
        Check("the menu shows while the mode is on", menu.DrawConditions());

        adult = false;
        Check("without adult content the menu does not draw", !menu.DrawConditions());

        (adult, view.Active) = (true, false);
        Check("while the mode is off the menu does not draw", !menu.DrawConditions());
    }

    private sealed class FontPop : IDisposable
    {
        public static readonly FontPop Instance = new();

        public void Dispose() => ImGui.PopFont();
    }

    /// <summary>
    /// The menu on a screen with a mouse, wired to the real state of the mode on a made-up clock as the plugin wires
    /// it: every press that means something reaches the flow once, and a button the flow would not take is deaf.
    /// </summary>
    private static void Presses(string fonts)
    {
        var screen = new Screen(400, 420, fonts);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };
        Theme.Snap(Palette.Intimate);

        var run = new IntimateRun().Begin();
        var view = run.View;
        var pins = 0;
        view.Pin = _ => pins++;
        var menu = new IntimateWindow(view, () => true);
        var size = Vector2.Zero;

        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    // As the plugin does before the windows are drawn.
                    lock (run.Gate)
                        run.Fill();

                    menu.PreDraw();
                    ImGui.SetNextWindowPos(new Vector2(24, 24));
                    ImGui.Begin(menu.WindowName, menu.Flags);
                    menu.Draw();
                    size = ImGui.GetWindowSize();
                    ImGui.End();
                    menu.PostDraw();
                });
            }
        }

        void Press(Vector2 at)
        {
            screen.Press(at);
            Frames(2);
            screen.Release();
            Frames(3);
            screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            Frames(1);
        }

        // What reached the flow since the last look, as letters: S, F, C, A.
        var seen = 0;
        string Reached()
        {
            var said = string.Empty;
            for (; seen < run.Reached.Count; seen++)
                said += run.Reached[seen] switch { IntimateButton.Slower => "S", IntimateButton.Faster => "F", IntimateButton.Climax => "C", _ => "A" };
            return said;
        }

        var flow = run.State.Flow;
        Frames(6);
        // Sync and Line up added a row at the bottom; the nudges under it show only while lined up.
        Check(FormattableString.Invariant($"the menu is compact: {size.X:0} by {size.Y:0}, within 340 by 340"), size.X > 200f && size.X <= 340f && size.Y > 150f && size.Y <= 340f);

        // Going at Normal: Slower and Faster each do their own thing, once.
        Press(menu.SlowerAt);
        Check("going: Slower reaches the flow once", Reached() == "S" && flow is { Step: 2, Rev: 1 });
        Press(menu.FasterAt);
        Press(menu.FasterAt);
        Check("going: Faster reaches the flow once a press", Reached() == "FF" && flow is { Step: 4, Rev: 3 });

        // At the fastest there is no faster, at the slowest no slower.
        Press(menu.FasterAt);
        Check("at the fastest pace Faster does nothing", Reached().Length == 0 && flow is { Step: 4, Rev: 3 });
        for (var k = 0; k < 4; k++)
            Press(menu.SlowerAt);
        Press(menu.SlowerAt);
        Check("at the slowest pace Slower does nothing", Reached() == "SSSS" && flow is { Step: 0, Rev: 7 });
        Press(menu.FasterAt);
        Reached();

        // Climax: the build-up begins. During it only Slower is pressed, and that holds back.
        Press(menu.MiddleAt);
        Check("going: Climax reaches the flow once, and the build-up begins", Reached() == "C" && flow.HasClimax && view.Stage == IntimateStage.BuildUp);
        run.Wait(2f);
        Press(menu.FasterAt);
        Press(menu.MiddleAt);
        Check("build-up: Faster and the ring are deaf", Reached().Length == 0 && flow.HasClimax && view.Stage == IntimateStage.BuildUp);
        Press(menu.SlowerAt);
        Check("build-up: Slower holds back: no climax, a step slower", Reached() == "S" && flow is { HasClimax: false, Step: 0 } && view is { Stage: IntimateStage.Going, LastMove: IntimateMove.HeldBack });

        // The climax: nothing is pressed.
        Press(menu.MiddleAt);
        run.To(IntimatePhase.Climax).Wait(1f);
        Reached();
        var rev = flow.Rev;
        Press(menu.SlowerAt);
        Press(menu.FasterAt);
        Press(menu.MiddleAt);
        Check("climax: nothing can be pressed", Reached().Length == 0 && flow.Rev == rev && view.Stage == IntimateStage.Climax);

        // Afterwards: nothing until Again is ready, then only Again.
        run.To(IntimatePhase.After).Wait(1f);
        Press(menu.SlowerAt);
        Press(menu.FasterAt);
        Press(menu.MiddleAt);
        Check("afterwards: before Again is ready nothing can be pressed", Reached().Length == 0 && flow.Rev == rev && view is { Stage: IntimateStage.After, MayAgain: false });
        run.Wait(Climax.AgainAfter);
        Press(menu.SlowerAt);
        Press(menu.FasterAt);
        Check("afterwards: Slower and Faster stay deaf", Reached().Length == 0 && flow.Rev == rev);
        Press(menu.MiddleAt);
        Check("afterwards: Again reaches the flow once, and it goes on", Reached() == "A" && !flow.HasClimax && view.Stage == IntimateStage.Going);

        // The ten seconds after Again: Climax is dim and deaf, the pace is not.
        run.Wait(2f);
        Press(menu.MiddleAt);
        Check("after Again: Climax is deaf for a while", Reached().Length == 0 && !flow.HasClimax && !view.MayClimax);
        Press(menu.FasterAt);
        Check("after Again: the pace can be set", Reached() == "F");
        run.Wait(Climax.RestAfterAgain);
        Press(menu.MiddleAt);
        Check("after Again: ten seconds on Climax is pressed again", Reached() == "C" && flow.HasClimax);
        Press(menu.SlowerAt);
        Reached();

        // Nothing loops, so there is a note to show: a press still shows first, for a few seconds, and then the note
        // is back. Without a note a press shows as long, and then what either of the two can do.
        view.Note = Entwine.Intimate.IntimateBridge.NoLoopNote;
        Frames(1);
        Check($"a note to show: the press of a moment ago comes first (\"{menu.StatusShown}\")", menu.StatusShown == "You held back.");
        Frames(300);
        Check($"...and five seconds on the note is back (\"{menu.StatusShown}\")", menu.StatusShown == Entwine.Intimate.IntimateBridge.NoLoopNote);
        Press(menu.FasterAt);
        Check($"...until the next press (\"{menu.StatusShown}\")", Reached() == "F" && menu.StatusShown == "You sped up.");
        view.Note = string.Empty;
        Frames(120);
        var pressed = menu.StatusShown;
        Frames(180);
        Check($"no note: the press shows for a few seconds (\"{pressed}\"), then what either can do (\"{menu.StatusShown}\")",
            pressed == "You sped up." && menu.StatusShown is "Either of you can set the pace." or "You set the pace.");

        // Pin: the view hears of it, and the menu can no longer be dragged; again, and it can.
        Press(menu.PinAt);
        Frames(1);
        Check("pin: pinned, told to the view, and not to be dragged", view.Pinned && pins == 1 && (menu.Flags & ImGuiWindowFlags.NoMove) != 0 && !menu.RespectCloseHotkey);
        Press(menu.PinAt);
        Frames(1);
        Check("pin again: let go", !view.Pinned && pins == 2 && (menu.Flags & ImGuiWindowFlags.NoMove) == 0 && menu.RespectCloseHotkey);

        // Close: the window is closed, nothing else was pressed on the way, and the mode goes on.
        rev = flow.Rev;
        Press(menu.CloseAt);
        Check("close: the menu closes, and the mode goes on", !menu.IsOpen && Reached().Length == 0 && flow.Rev == rev && run.State.Active);

        // A view filled by hand with values out of range, a build-up without a length, a time that is no number:
        // drawn all the same.
        var odd = new IntimateView { Active = true, Partner = "Mira Sol", Stage = IntimateStage.BuildUp, Pace = 99, StageLength = 0f, StageTime = float.NaN, MaySlower = true };
        var oddMenu = new IntimateWindow(odd, () => true) { WindowName = "Entwine intimate###odd" };
        void Odd()
        {
            for (var frame = 0; frame < 2; frame++)
            {
                screen.Frame(() =>
                {
                    oddMenu.PreDraw();
                    ImGui.SetNextWindowPos(new Vector2(24, 24));
                    ImGui.Begin(oddMenu.WindowName, oddMenu.Flags);
                    oddMenu.Draw();
                    ImGui.End();
                    oddMenu.PostDraw();
                });
            }
        }

        Odd();
        (odd.Stage, odd.Pace, odd.StageTime) = (IntimateStage.Climax, -5, float.PositiveInfinity);
        Odd();
        (odd.Stage, odd.Pace, odd.StageLength, odd.StageTime, odd.Partner, odd.PaceLabel) = (IntimateStage.After, 2, -1f, float.NegativeInfinity, string.Empty, string.Empty);
        Odd();
        (odd.Stage, odd.AgainIn, odd.ClimaxIn, odd.Note) = (IntimateStage.Going, float.NaN, float.NaN, new string('x', 400));
        Odd();
        Check("values out of range are drawn without a fault", true);
        Theme.Snap(Palette.Entwine);
    }
}
