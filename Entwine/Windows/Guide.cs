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
/// A short guide in eight steps: what Entwine does, how to get paired with a friend, and where the adult switch is. Each step opens the
/// window it is about, draws a glowing outline around the switch or panel it means, and ticks off what is done.
/// It opens by itself the first time a character is logged in, and from the settings or /entwine guide after that.
/// </summary>
internal sealed class GuideWindow : Window
{
    /// <summary> One thing a step checks: what it says once done, what it says until then. </summary>
    private readonly record struct Check(string Done, string Waiting, bool Ok);

    private sealed record Step(FontAwesomeIcon Icon, string Title, string Text, string[] Marks, Action? Go, Func<Check[]>? Checks, string Note = "", bool Menu = false);

    private const float Width = 410f;

    private readonly Plugin plugin;
    private readonly Action<MainWindow.Tab> showMain;
    private readonly Action<SettingsWindow.Page> showSettings;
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
        this.showMain = showMain;
        this.showSettings = showSettings;
        steps =
        [
            new(FontAwesomeIcon.Heart, "Welcome to Entwine",
                "Characters that really touch: hands that hold, a hand on a shoulder, hugs. This guide gets you paired with a friend in a minute.",
                [], null, null,
                "Everything is worked out on your own computer. Nothing goes anywhere until you switch pairing on."),

            new(FontAwesomeIcon.PuzzlePiece, "Pick your parts",
                "On the My character tab, switch on what your character has. Only here to hold hands? Press Hands only.",
                ["mine-parts"], () => showMain(MainWindow.Tab.Mine), PartsChecks),

            new(FontAwesomeIcon.PowerOff, "Switch it on",
                "The switch at the top starts Entwine. Hands, on the Scene tab, lets hands take hold when two come close.",
                ["main-switch", "hands-chip"], () => showMain(MainWindow.Tab.Scene), () =>
                [
                    new("Entwine is on", "Entwine is off", Config.Enabled),
                    new("Hands is on", "Hands is off", Config.HandsEnabled),
                ]),

            new(FontAwesomeIcon.UserFriends, "Turn on pairing",
                "In the settings, on the Pairs page, switch pairing on. What you share is locked, so only you and your pair can read it.",
                ["pairs-switch"], () => showSettings(SettingsWindow.Page.Pairs), () =>
                [
                    new("Pairing is on", "Pairing is off", Config.PairingEnabled),
                    new("Connected", "Not connected yet", Config.PairingEnabled && plugin.Pairing.State == MailboxState.Reachable),
                ]),

            new(FontAwesomeIcon.UserPlus, "Send a pair request",
                "Stand near your friend, right-click their character and choose Send Entwine Pair Request. They press Accept, and you are paired.",
                ["pairs-pairwith"], () => showSettings(SettingsWindow.Page.Pairs), PairedChecks,
                "Your friend needs Entwine with pairing on too. Once paired, what they chose for their character comes to you by itself: no need to set them up yourself.", Menu: true),

            new(FontAwesomeIcon.Link, "Play together",
                "When your pair is near, each of you sees the parts the other chose. The top of the window says when a change is sent or arrives.",
                ["header-status", "pairs-list"], () =>
                {
                    showSettings(SettingsWindow.Page.Pairs);
                    showMain(MainWindow.Tab.Scene);
                }, NearbyChecks),

            new(FontAwesomeIcon.HandHoldingHeart, "Touch and hugs",
                "On the Touch card, pick where others may touch you, and switch hugs on if you like. A hand does one thing at a time: a grab or slap of your own first, then a hand you placed, then a hug, then holding hands, then reaching out.",
                ["mine-touch"], () => showMain(MainWindow.Tab.Mine), TouchChecks,
                "Hugs need both of you to switch them on. Find this guide again in Settings, General, or type /entwine guide."),

            new(FontAwesomeIcon.PepperHot, "One more thing... for grown-ups",
                "You did install a plugin tagged NSFW. If you are 18 or over and know exactly why, the switch is right here. We will not tell anyone.",
                ["adult-switch"], () => showSettings(SettingsWindow.Page.General), () =>
                [
                    new("Adult content is on. Have fun, be nice", "Adult content is off: wholesome mode", Config.AdultContent),
                ],
                "Leaving it off is perfectly fine: hands, head pats and hugs stay, and nothing adult ever goes to your pairs."),
        ];
    }

    private Configuration Config => plugin.Configuration;

    /// <summary> The step on show, from 0. </summary>
    public int StepNow => step;

    public int StepCount => steps.Length;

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
        ImGui.TextUnformatted(current.Text);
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
        var shown = 0;
        for (var i = 0; i < current.Marks.Length; i++)
        {
            if (!GuideMarks.TryGet(current.Marks[i], out var min, out var max))
                continue;

            Highlight(min, max, step + 1, now);
            shown++;
        }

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
                list.AddText(box + (new Vector2(line, line) - e) * 0.5f, 0xFFFFFFFF, "E");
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
            if (Ui.Button("Show me", FontAwesomeIcon.Eye, tooltip: "Opens the window this step is about."))
                Show(step);
        }
        else if (!last)
        {
            if (Ui.Button("Skip the guide", tooltip: "Find it again in the settings, on the General page."))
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
        list.AddText(new Vector2(MathF.Round(badge.X - size.X * 0.5f), MathF.Round(badge.Y - size.Y * 0.5f)), 0xFFFFFFFF, text);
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

    private Check[] TouchChecks()
    {
        var name = plugin.Deformer.LocalName;
        var setup = name.Length > 0 ? Config.SavedSetup(name) : null;
        var places = 0;
        foreach (var template in PartTemplates.Spots)
        {
            if (setup != null && (!template.Adult || Config.AdultContent) && PartTemplates.IsOn(setup, template.Id))
                places++;
        }

        return
        [
            new($"Others may touch you: {Words.Count(places, "place")}", "Nobody may touch you yet", places > 0),
            new("Hugs are on", "Hugs are off", setup?.Hugs == true),
        ];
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
            new("Friends can send you requests", "Pair requests are off", Config.PairingEnabled && Config.AcceptPairRequests),
            new($"Paired with {who}", "No pair yet", count > 0),
        ];
    }

    private Check[] NearbyChecks()
    {
        var pairing = plugin.Pairing;
        foreach (var link in Config.Links ?? [])
        {
            if (Config.PairingEnabled && pairing.IsHere(link))
                return [new($"{link.Name} is nearby", string.Empty, true)];
        }

        return [new(string.Empty, "No pair nearby right now", false)];
    }
}
