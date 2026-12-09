using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary>
/// Where things are on screen, for the guide to point at: the windows note the place of a switch or a panel under
/// a name while they draw it, and the guide draws its outline around whatever its step is about. Nothing is noted
/// while the guide is closed.
/// </summary>
internal static class GuideMarks
{
    private readonly record struct Mark(Vector2 Min, Vector2 Max, int Frame);

    private static readonly Dictionary<string, Mark> Marks = new(StringComparer.Ordinal);

    /// <summary> True while the guide is open. </summary>
    public static bool Active { get; set; }

    // A name the guide wants brought into view, and for how many more frames: a window just opened takes a few to
    // know how tall its contents are, and a scroll asked for before that falls short.
    private static string? scrollTo;
    private static int scrollFrames;

    /// <summary> Asks the window that draws this name to scroll to it, over its next few frames. </summary>
    public static void ScrollTo(string key) => (scrollTo, scrollFrames) = (key, 10);

    /// <summary> True for a few frames after the guide asked for this name to be brought into view: the window scrolls to where it is about to draw it. </summary>
    public static bool TakeScroll(string key)
    {
        if (!Active || scrollTo != key)
            return false;

        if (--scrollFrames <= 0)
            scrollTo = null;
        return true;
    }

    /// <summary> A row of the window being drawn, from where it began to the right edge and the bottom of the item drawn last. </summary>
    public static void Row(string key, Vector2 top)
    {
        if (Active)
            Rect(key, top, new Vector2(ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X, ImGui.GetItemRectMax().Y));
    }

    /// <summary> The item drawn last, under a name. </summary>
    public static void Item(string key)
    {
        if (Active)
            Rect(key, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    /// <summary> A place in the window being drawn, as much of it as that window shows. </summary>
    public static void Rect(string key, Vector2 min, Vector2 max)
    {
        if (!Active)
            return;

        var list = ImGui.GetWindowDrawList();
        Clipped(key, min, max, list.GetClipRectMin(), list.GetClipRectMax());
    }

    /// <summary> A place, as much of it as lies within what can be seen. Scrolled out of sight, it is not noted. </summary>
    public static void Clipped(string key, Vector2 min, Vector2 max, Vector2 seenMin, Vector2 seenMax)
    {
        if (!Active)
            return;

        var from = Vector2.Max(min, seenMin);
        var to = Vector2.Min(max, seenMax);
        if (to.X - from.X < 4f || to.Y - from.Y < 4f)
            return;

        Marks[key] = new Mark(from, to, ImGui.GetFrameCount());
    }

    /// <summary> Where a name was drawn this frame or the one before; false when it is not on screen. </summary>
    public static bool TryGet(string key, out Vector2 min, out Vector2 max)
    {
        if (Marks.TryGetValue(key, out var mark) && ImGui.GetFrameCount() - mark.Frame is >= 0 and <= 1)
        {
            (min, max) = (mark.Min, mark.Max);
            return true;
        }

        min = max = default;
        return false;
    }
}

/// <summary>
/// A short guide in eight steps: what Entwine does, pairing with a friend, holding hands, hugs, petting and placed hands,
/// and where the adult switch is, with a word on intimate mode once it is on. Each step opens the window it is about,
/// draws a glowing outline around the switch or panel it means, and ticks off what is done. It opens by itself the first
/// time a character is logged in, and from the settings or /entwine guide after that.
/// </summary>
internal sealed class GuideWindow : Window
{
    /// <summary> One thing a step checks: what it says once done, what it says until then. </summary>
    private readonly record struct Check(string Done, string Waiting, bool Ok);

    private sealed record Step(FontAwesomeIcon Icon, string Title, Func<string> Text, string[] Marks, Action? Go, Func<Check[]>? Checks, string Note = "", bool Menu = false);

    private const float Width = 410f;

    private readonly Plugin plugin;
    private readonly Step[] steps;

    private int step;
    private long shownAt;
    private bool placeNext;

    private static float S => Theme.Scale;

    /// <param name="showMain"> Opens the main window on a tab. </param>
    /// <param name="showSettings"> Opens the settings window on a page. </param>
    public GuideWindow(Plugin plugin, Action<MainWindow.Tab> showMain, Action<SettingsWindow.Page> showSettings)
        : base("Entwine guide##EntwineGuide", ImGuiWindowFlags.NoResize | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar)
    {
        this.plugin = plugin;

        // Nothing to pin, click through or blur behind: the guide leads the way and goes. Dalamud shows its window menu
        // while any of the three is allowed, so all three are off and the title bar keeps only the close button.
        AllowPinning = false;
        AllowClickthrough = false;
        AllowBackgroundBlur = false;

        // The Touch card is at the top of the Touch tab: the steps about it open that tab, scrolled to the top.
        void ShowTouch()
        {
            showMain(MainWindow.Tab.Touch);
            GuideMarks.ScrollTo("mine-touch");
        }

        steps =
        [
            new(FontAwesomeIcon.Heart, "Welcome to Entwine",
                () => "Characters that really touch: hands that hold, a hand on a shoulder, hugs. This takes a minute.",
                [], null, null,
                "It all runs on your computer. Nothing is sent until you turn on pairing."),

            new(FontAwesomeIcon.PuzzlePiece, "Pick your parts",
                () => "On My character, switch on what your character has. Only here to hold hands? Press Hands only.",
                ["mine-parts"], () => showMain(MainWindow.Tab.Mine), PartsChecks),

            new(FontAwesomeIcon.PowerOff, "Switch it on",
                () => "The switch at the top starts Entwine.",
                ["main-switch"], () => showMain(MainWindow.Tab.Scene), () =>
                [
                    new("Entwine is on", "Entwine is off", Config.Enabled),
                ]),

            new(FontAwesomeIcon.UserFriends, "Pair with a friend",
                () => "In Settings, Pairs, turn on pairing. Then stand near your friend, right-click them and pick Send Entwine Pair Request.",
                ["pairs-switch"], () => showSettings(SettingsWindow.Page.Pairs), PairedChecks,
                "They need Entwine with pairing on. What you share is locked: only you two can read it.", Menu: true),

            new(FontAwesomeIcon.HandHoldingHeart, "Hold hands and hug",
                () => "Hands that come close take hold by themselves. Reaching out rests a free hand on a shoulder or waist when you stand close, where the other allows. "
                      + "For hugs, switch Hug on. Both of you need it; then stand close, face to face.",
                ["touch-holding", "touch-reach", "touch-hug"], ShowTouch, HoldChecks,
                "Walk hand in hand, or make a ring of three or four. Companions join in."),

            new(FontAwesomeIcon.HandSparkles, "Pet and hold",
                PetText,
                ["touch-acts", "touch-places"], ShowTouch, PetChecks,
                "Only where the other person allows it. Yours are under Where others may touch me."),

            new(FontAwesomeIcon.HandPointer, "Place a hand",
                () => "Press the pointing-hand button on the Placed hand row, then drag a pink handle onto a blue ring on someone. The hand stays there until you lift it.",
                ["touch-place"], ShowTouch, PlacedChecks),

            new(FontAwesomeIcon.PepperHot, "One more thing... for grown-ups",
                AdultText,
                ["adult-switch"], () => showSettings(SettingsWindow.Page.General), () =>
                [
                    new("Adult content is on. Have fun, be nice", "Adult content is off: wholesome mode", Config.AdultContent),
                ],
                "Off is fine: hands, pets and hugs stay, and nothing adult goes to your pairs."),
        ];
    }

    private Configuration Config => plugin.Configuration;

    public int StepCount => steps.Length;

    /// <summary> For the offline preview's checks: the words of a step as it shows them right now. </summary>
    internal string StepText(int index) => steps[Math.Clamp(index, 0, steps.Length - 1)].Text();

    /// <summary> Opens the guide at its first step. </summary>
    public void Start()
    {
        if (!Config.GuideShown)
        {
            Config.GuideShown = true;
            Config.Save();
        }

        IsOpen = true;
        GuideMarks.Active = true;
        placeNext = true;
        Show(0);
    }

    /// <summary> Goes to a step, and opens the window that step is about. </summary>
    public void Show(int index)
    {
        step = Math.Clamp(index, 0, steps.Length - 1);
        shownAt = Environment.TickCount64;
        steps[step].Go?.Invoke();

        // Whatever window that opened would otherwise lie on top of the guide.
        BringToFront();
    }

    public override void OnOpen() => GuideMarks.Active = true;

    public override void OnClose() => GuideMarks.Active = false;

    public override void PreDraw()
    {
        // Dalamud may still hold a pin or click-through saved for this window from before; without the menu there would
        // be no way to undo it, and a guide that ignores the mouse cannot be followed.
        IsPinned = false;
        IsClickthrough = false;

        Theme.Push();
        if (!placeNext)
            return;

        // The first time it shows, in the middle of the screen, a little above.
        placeNext = false;
        var screen = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(new Vector2(screen.X * 0.5f, screen.Y * 0.42f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
    }

    public override void PostDraw() => Theme.Pop();

    public override void Draw()
    {
        var width = Width * S;
        var current = steps[step];
        var now = Environment.TickCount64;

        DrawProgress(width, now);
        ImGui.Dummy(new Vector2(0f, 2f * S));

        // A new step comes up out of nothing.
        var fresh = Math.Clamp((now - shownAt) / 220f, 0f, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, 0.2f + 0.8f * fresh * fresh * (3f - 2f * fresh));

        DrawTitle(current, width);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.TextUnformatted(current.Text());
        ImGui.PopTextWrapPos();

        if (current.Menu)
        {
            ImGui.Dummy(new Vector2(0f, 2f * S));
            DrawMenu(now);
        }

        if (current.Checks?.Invoke() is { Length: > 0 } checks)
        {
            ImGui.Dummy(new Vector2(0f, 2f * S));
            foreach (var check in checks)
                DrawCheck(check);
        }

        if (current.Note.Length > 0)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
            ImGui.TextColored(Theme.Faint, current.Note);
            ImGui.PopTextWrapPos();
        }

        // Where the step points, or a way to bring it on screen when it is not.
        // Things that sit right next to each other, as two rows of one card, get one outline and one number.
        var shown = 0;
        var boxes = new List<(Vector2 Min, Vector2 Max)>();
        for (var i = 0; i < current.Marks.Length; i++)
        {
            if (!GuideMarks.TryGet(current.Marks[i], out var min, out var max))
                continue;

            shown++;
            var joined = false;
            for (var b = 0; b < boxes.Count && !joined; b++)
            {
                var (bMin, bMax) = boxes[b];
                var near = 12f * S;
                if (min.X <= bMax.X + near && max.X >= bMin.X - near && min.Y <= bMax.Y + near && max.Y >= bMin.Y - near)
                {
                    boxes[b] = (Vector2.Min(bMin, min), Vector2.Max(bMax, max));
                    joined = true;
                }
            }

            if (!joined)
                boxes.Add((min, max));
        }

        foreach (var (min, max) in boxes)
            Highlight(min, max, step + 1, now);

        ImGui.PopStyleVar();
        DrawFooter(width, current, shown);
    }

    // ---- the parts of the window ----

    /// <summary> A dot for each step, from pink to blue, the steps behind filled in and the one on show glowing. </summary>
    private void DrawProgress(float width, long now)
    {
        var count = steps.Length;
        var radius = 6.5f * S;
        var height = 24f * S;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var gap = (width - radius * 2f) / (count - 1);
        Vector2 At(int i) => new(min.X + radius + gap * i, min.Y + height * 0.5f);

        // The thread they hang on, coloured as far as the user got.
        list.AddLine(At(0), At(count - 1), Theme.U32(Theme.Line), 2f * S);
        if (step > 0)
        {
            var end = Theme.U32(Theme.Blend(step / (count - 1f)));
            list.AddRectFilledMultiColor(At(0) - new Vector2(0f, 1f * S), At(step) + new Vector2(0f, 1f * S), Theme.U32(Theme.Pink), end, end, Theme.U32(Theme.Pink));
        }

        var pulse = 0.5f + 0.5f * MathF.Sin(now / 1000f * 3.2f);
        var jumpTo = -1;
        for (var i = 0; i < count; i++)
        {
            var centre = At(i);
            var colour = Theme.Blend(i / (count - 1f));
            var hit = radius + 4f * S;
            ImGui.SetCursorScreenPos(centre - new Vector2(hit, hit));
            if (ImGui.InvisibleButton($"##step{i}", new Vector2(hit, hit) * 2f))
                jumpTo = i;
            if (ImGui.IsItemHovered())
                Ui.Tooltip($"{i + 1}. {steps[i].Title}");

            if (i < step)
            {
                list.AddCircleFilled(centre, radius, Theme.U32(colour), 20);
            }
            else if (i == step)
            {
                list.AddCircle(centre, radius + 3f * S + 2.5f * S * pulse, Theme.U32(colour, 0.25f + 0.45f * (1f - pulse)), 28, 2f * S);
                list.AddCircleFilled(centre, radius, Theme.U32(colour), 20);
                list.AddCircleFilled(centre, radius * 0.42f, 0xFFFFFFFF, 12);
            }
            else
            {
                list.AddCircleFilled(centre, radius, Theme.U32(Theme.Card), 20);
                list.AddCircle(centre, radius, Theme.U32(Theme.Faint), 20, 1.5f * S);
            }
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        if (jumpTo >= 0 && jumpTo != step)
            Show(jumpTo);
    }

    /// <summary> The step's sign in a soft circle, which step it is, and its title. </summary>
    private void DrawTitle(Step current, float width)
    {
        var radius = 21f * S;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var centre = min + new Vector2(radius, radius);

        list.AddCircleFilled(centre, radius, Theme.U32(Theme.Pink, 0.13f), 40);
        list.AddCircleFilled(centre + new Vector2(radius * 0.35f, radius * 0.2f), radius * 0.72f, Theme.U32(Theme.Blue, 0.10f), 40);
        list.AddCircle(centre, radius, Theme.U32(Theme.Blend(step / (steps.Length - 1f)), 0.6f), 40, 1.5f * S);
        if (step == 0)
            Ui.Rings(list, centre, radius * 0.4f, 2.6f * S);
        else
            Ui.IconAt(list, current.Icon, centre, Theme.U32(Theme.Text));

        var line = ImGui.GetTextLineHeight();
        var textX = min.X + radius * 2f + 13f * S;
        var label = $"STEP {step + 1} OF {steps.Length}";
        list.AddText(new Vector2(textX, centre.Y - line - 1f * S), Theme.U32(Theme.Blend(step / (steps.Length - 1f))), label);
        list.AddText(new Vector2(textX, centre.Y + 1f * S), Theme.U32(Theme.Text), current.Title);

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, radius * 2f + 4f * S));
    }

    /// <summary> One thing the step checks: a tick once it is done, an empty ring until then. </summary>
    private static void DrawCheck(Check check)
    {
        var line = ImGui.GetTextLineHeight();
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var radius = 7f * S;
        var centre = new Vector2(min.X + radius + 1f * S, min.Y + line * 0.5f);
        if (check.Ok)
        {
            list.AddCircleFilled(centre, radius, Theme.U32(Theme.Good), 20);
            list.PathLineTo(centre + new Vector2(-3.2f, 0.2f) * S);
            list.PathLineTo(centre + new Vector2(-0.8f, 2.6f) * S);
            list.PathLineTo(centre + new Vector2(3.4f, -2.4f) * S);
            list.PathStroke(Theme.U32(Theme.Window with { W = 1f }), ImDrawFlags.None, 1.8f * S);
        }
        else
        {
            list.AddCircle(centre, radius - 0.5f * S, Theme.U32(Theme.Faint), 20, 1.5f * S);
        }

        ImGui.Dummy(new Vector2(radius * 2f + 2f * S, line));
        ImGui.SameLine(0f, 8f * S);
        ImGui.TextColored(check.Ok ? Theme.Text : Theme.Muted, check.Ok ? check.Done : check.Waiting);
    }

    /// <summary> What the game's menu looks like when a player is right-clicked, with Entwine's entry glowing. </summary>
    private static void DrawMenu(long now)
    {
        var line = ImGui.GetTextLineHeight();
        var row = line + 7f * S;
        var width = 262f * S;
        var min = ImGui.GetCursorScreenPos() + new Vector2(14f * S, 0f);
        var list = ImGui.GetWindowDrawList();
        string[] rows = ["Send Tell", "Invite to Party", "Send Entwine Pair Request"];
        var max = min + new Vector2(width, row * rows.Length + 8f * S);

        list.AddRectFilled(min, max, Theme.U32(new Vector4(0.10f, 0.09f, 0.13f, 1f)), 6f * S);
        list.AddRect(min, max, Theme.U32(Theme.Line), 6f * S);

        var pulse = 0.5f + 0.5f * MathF.Sin(now / 1000f * 3.2f);
        for (var i = 0; i < rows.Length; i++)
        {
            var top = min.Y + 4f * S + row * i;
            var mine = i == rows.Length - 1;
            var x = min.X + 12f * S;
            if (mine)
            {
                var from = new Vector2(min.X + 4f * S, top);
                var to = new Vector2(max.X - 4f * S, top + row);
                list.AddRectFilled(from, to, Theme.U32(Theme.Pink, 0.16f + 0.10f * pulse), 4f * S);
                list.AddRect(from, to, Theme.U32(Theme.Pink, 0.45f + 0.35f * pulse), 4f * S);

                // The E the game shows in front of the entry.
                var box = new Vector2(x, top + (row - line) * 0.5f);
                list.AddRectFilled(box, box + new Vector2(line, line), Theme.U32(Theme.Pink), 3f * S);
                var e = ImGui.CalcTextSize("E");
                list.AddText(box + (new Vector2(line, line) - e) * 0.5f, Theme.U32(Theme.OnAccent), "E");
                x += line + 7f * S;
            }

            list.AddText(new Vector2(x, top + (row - line) * 0.5f), Theme.U32(mine ? Theme.Text : Theme.Muted), rows[i]);
        }

        // And the mouse, on its way to it.
        var pointer = new Vector2(max.X - 30f * S + 3f * S * pulse, max.Y - row * 0.5f);
        Ui.IconAt(list, FontAwesomeIcon.MousePointer, pointer + new Vector2(6f * S, 8f * S), 0xFFFFFFFF);

        ImGui.Dummy(new Vector2(width + 14f * S, max.Y - min.Y + 4f * S));
    }

    /// <summary> Skip on the left; Back and Next, or Done, on the right. </summary>
    private void DrawFooter(float width, Step current, int shown)
    {
        ImGui.Dummy(new Vector2(0f, 2f * S));
        var start = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(start, start + new Vector2(width, 0f), Theme.U32(Theme.Line, 0.8f));
        ImGui.Dummy(new Vector2(width, 4f * S));

        var left = ImGui.GetCursorPosX();
        var last = step == steps.Length - 1;
        if (current.Marks.Length > 0 && shown == 0)
        {
            // What the step is about is not on screen: closed, scrolled away, or on another page.
            if (Ui.Button("Show me", FontAwesomeIcon.Eye, tooltip: "Opens what this step is about."))
                Show(step);
        }
        else if (!last)
        {
            if (Ui.Button("Skip the guide", tooltip: "Find it again in Settings, General."))
                IsOpen = false;
        }

        var next = last ? "Done" : "Next";
        var nextWidth = Ui.ButtonWidth(next, last ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowRight);
        var backWidth = step > 0 ? Ui.ButtonWidth("Back") + 6f * S : 0f;
        ImGui.SameLine(left + width - nextWidth - backWidth);
        if (step > 0)
        {
            if (Ui.Button("Back"))
                Show(step - 1);
            ImGui.SameLine(0f, 6f * S);
        }

        if (Ui.Button(next, last ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowRight, primary: true))
        {
            if (last)
                IsOpen = false;
            else
                Show(step + 1);
        }
    }

    /// <summary> A glowing outline around what a step is about, with the step's number at its corner. </summary>
    private static void Highlight(Vector2 min, Vector2 max, int number, long now)
    {
        var list = ImGui.GetForegroundDrawList();
        var pulse = 0.5f + 0.5f * MathF.Sin(now / 1000f * 3.2f);

        // In colour also while the windows are gray: it points at what to press, the main switch among them.
        var colour = Theme.Full.Blend(0.35f);
        var pad = (4f + 2f * pulse) * S;
        var rounding = 7f * S;

        // A soft glow outside, then the line itself.
        for (var k = 3; k >= 1; k--)
        {
            var spread = pad + k * 3f * S;
            list.AddRect(min - new Vector2(spread, spread), max + new Vector2(spread, spread), Theme.U32(colour, (0.07f + 0.05f * pulse) * (4 - k)), rounding + k * 3f * S, ImDrawFlags.None, 2f * S);
        }

        list.AddRect(min - new Vector2(pad, pad), max + new Vector2(pad, pad), Theme.U32(colour, 0.95f), rounding, ImDrawFlags.None, 2.2f * S);

        var badge = min - new Vector2(pad, pad);
        var radius = 9.5f * S;
        list.AddCircleFilled(badge, radius + 1.5f * S, Theme.U32(Theme.Window with { W = 1f }), 20);
        list.AddCircleFilled(badge, radius, Theme.U32(Theme.Full.Pink), 20);
        var text = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var size = ImGui.CalcTextSize(text);
        list.AddText(new Vector2(MathF.Round(badge.X - size.X * 0.5f), MathF.Round(badge.Y - size.Y * 0.5f)), Theme.U32(Theme.Full.OnAccent), text);
    }

    // ---- what the steps check ----

    private Check[] PartsChecks()
    {
        var name = plugin.Deformer.LocalName;
        if (name.Length == 0)
            return [new("", "Log in with a character", false)];

        var setup = Config.SavedSetup(name);
        var summary = setup == null ? "the ready-made parts" : Words.Summary(setup, Config.AdultContent);
        return [new($"Your parts: {summary}", "Every part is off", setup == null || summary != "every part is off")];
    }

    /// <summary> The user's own setup, or the one their character gets the first time when there is none yet: every place on. </summary>
    private CharacterSetup? Mine()
    {
        var name = plugin.Deformer.LocalName;
        return name.Length == 0 ? null : Config.SavedSetup(name) ?? CharacterSetup.CreateOpen(name);
    }

    private Check[] HoldChecks()
    {
        var setup = Mine();
        var holding = setup != null && setup.Holding && (setup.Hands ?? []).Exists(hand => hand.Enabled);
        return
        [
            new("Holding hands is on", "Holding hands is off", holding),
            new("Reaching out is on", "Reaching out is off", setup != null && (setup.Hands ?? []) is { Count: > 0 } hands && hands.TrueForAll(hand => hand.Touch)),
            new("Hugs are on", "Hugs are off", setup?.Hugs == true),
        ];
    }

    /// <summary> How to pet and hold, with the keys as they are set. Without a key, the fist button on the same row does it. </summary>
    private string PetText()
    {
        var names = ActInput.KeyNames;
        string Name(int key) => names[Math.Clamp(key, 0, names.Length - 1)];
        var how = Config.ActKey > 0 ? $"hold {Name(Config.ActKey)} and click someone"
            : Config.ActBothKey > 0 ? $"hold {Name(Config.ActBothKey)} and click someone"
            : "press the fist button on that row and click someone";
        var both = Config.ActKey > 0 && Config.ActBothKey > 0 && Config.ActBothKey != Config.ActKey ? $" {Name(Config.ActBothKey)} uses both hands." : string.Empty;
        return $"Switch on Pet and hold. Then {how} to pet them. Keep the mouse button down to hold, and drag to move your hand.{both}";
    }

    private const string AdultWhere = "You installed a plugin tagged NSFW. If you are 18 or over, the switch is right here. We won't tell anyone.";
    private const string AdultIntimate = AdultWhere + "\n\nOnce you are in, intimate mode starts by itself. You both set the pace, then finish together.";

    /// <summary> Where the adult switch is; with it on, and intimate mode with it, what that mode does. </summary>
    private string AdultText() => Config.AdultContent && Config.IntimateMode ? AdultIntimate : AdultWhere;

    private Check[] PetChecks()
    {
        var setup = Mine();
        var places = 0;
        foreach (var template in PartTemplates.Spots)
        {
            if (setup != null && (!template.Adult || Config.AdultContent) && PartTemplates.IsOffered(setup, template.Id))
                places++;
        }

        return
        [
            new("Pet and hold is on", "Pet and hold is off", Config.ActsEnabled),
            new($"Others may touch you: {Words.Count(places, "place")}", "Nobody may touch you yet", places > 0),
        ];
    }

    private Check[] PlacedChecks()
    {
        var setup = Mine();
        var placed = new Check(string.Empty, "No hand placed yet", false);
        foreach (var hand in setup?.Hands ?? [])
        {
            if (hand.PinTo.Length > 0 && (!hand.PinAdult || Config.AdultContent))
            {
                placed = new($"{hand.Name} on {hand.PinTo}'s {hand.PinSpot.ToLowerInvariant()}", string.Empty, true);
                break;
            }
        }

        // Switched off, a placed hand rests nowhere: the step says so first.
        return setup is { PlacedHands: false } ? [new("Placed hands are on", "Placed hands are off", false), placed] : [placed];
    }

    private Check[] PairedChecks()
    {
        var pairing = plugin.Pairing;
        string? first = null;
        var count = 0;
        foreach (var link in Config.Links ?? [])
        {
            if (pairing.Identity.Length == 0 || !link.IsFor(pairing.Identity))
                continue;

            first ??= link.Name;
            count++;
        }

        var who = count == 1 ? first : $"{first} and {Words.Count(count - 1, "other")}";
        return
        [
            new("Pairing is on", "Pairing is off", Config.PairingEnabled),
            new("Connected", "Not connected yet", Config.PairingEnabled && pairing.State == MailboxState.Reachable),
            new($"Paired with {who}", "No pair yet", count > 0),
        ];
    }
}
