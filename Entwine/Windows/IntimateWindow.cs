using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary>
/// The intimate menu: a small window beside the game for the two who are joined. Who the user is with, the pace as a
/// soft meter of five steps with Slower and Faster on either side of the one thing in its middle: the Climax button.
/// That button turns into a ring that counts down during the build-up, pulses during the climax, and is the way to
/// go Again after it. Under it, one line on what is going on. Everything it shows comes from an
/// <see cref="IntimateView"/>, and every press goes back through it; the window keeps nothing but how it eases.
/// Which buttons do something is the view's to say (MaySlower, MayFaster, MayClimax, MayAgain), never the stage's.
/// A button that waits (Again after the climax, Climax after Again) fills its ring as it gets ready.
/// At the bottom, for the one whose plug is in, a small row of the other's two sockets to pick between; for the one
/// entered, the name of the one in use. Under that, always, Sync and Line up (IntimateWindow.Tools.cs). Only with
/// adult content and the mode's own switch on.
/// </summary>
internal sealed partial class IntimateWindow : Window
{
    /// <summary> How wide the menu's contents are, before scaling. </summary>
    private const float Width = 300f;

    /// <summary> The round button in the middle: how far across, and the room kept round it for its glow. </summary>
    private const float Round = 92f, RoundRoom = 15f;

    /// <summary> The seconds of a countdown as text, made once. </summary>
    private static readonly string[] Seconds = BuildSeconds();

    private readonly IntimateView view;
    private readonly Func<bool> allowed;

    /// <summary> For the offline preview's checks: where the middle of each thing to press was drawn last. </summary>
    internal Vector2 SlowerAt, FasterAt, MiddleAt, PinAt, CloseAt;

    /// <summary> For the offline preview's checks: where the middle of each of the two sockets was drawn last, while the row shows. </summary>
    internal readonly Vector2[] SocketAt = new Vector2[2];

    // The meter as it is drawn, on its way to the pace: so a step fills in rather than jumps.
    private float shownSteps = -1f;

    // The line of status as it was last made, so the same moment does not make a new string every frame.
    private (IntimateStage Stage, IntimateBy By, IntimateMove Move, bool InStep, string Partner, bool MayAgain, string Note, bool Fresh, string Sockets, bool SocketsFresh, (string Note, bool Fresh, int Number) Tools, (string Note, bool Rising) Auto) statusFor;
    private string status = string.Empty;

    // What was pressed last as the menu last saw it, and how long ago that changed: a press shows in the line of
    // status for a while, also while there is a note to show.
    private (IntimateStage Stage, IntimateBy By, IntimateMove Move, int Pace) pressFor;
    private float pressAge = float.MaxValue;

    /// <summary> How long a press shows in the line of status, in seconds: then the note, or what either can do, takes its place again. </summary>
    private const float PressShows = 4f;

    /// <summary> For the offline preview's checks: the line of status as it was drawn last. </summary>
    internal string StatusShown => status;

    /// <param name="allowed"> Whether adult content and intimate mode's own switch are on. The menu never draws without them. </param>
    public IntimateWindow(IntimateView view, Func<bool> allowed)
        : base("Entwine intimate###entwine-intimate")
    {
        this.view = view;
        this.allowed = allowed;
        Flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.AlwaysAutoResize
                | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        DisableWindowSounds = true;
        IsOpen = true;
    }

    private static float S => Theme.Scale;

    private static string[] BuildSeconds()
    {
        var words = new string[61];
        for (var i = 0; i < words.Length; i++)
            words[i] = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return words;
    }

    /// <summary> The menu is there while the mode is on, and never without adult content and the mode's own switch. </summary>
    public override bool DrawConditions() => view.Active && allowed();

    public override void PreDraw()
    {
        // Pinned, it cannot be dragged away and Escape does not close it.
        Flags = view.Pinned ? Flags | ImGuiWindowFlags.NoMove : Flags & ~ImGuiWindowFlags.NoMove;
        RespectCloseHotkey = !view.Pinned;
        Theme.Push();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14f, 12f) * S);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar();
        Theme.Pop();
    }

    /// <summary> Closed with the window's own button or with Escape: the same as its close button. </summary>
    public override void OnClose() => view.Close?.Invoke();

    public override void Draw()
    {
        DrawHeader();
        Ui.GradientLine(0.75f);
        ImGui.Dummy(new Vector2(0f, 8f * S));
        DrawPace();
        DrawMiddle();
        DrawStatus();
        DrawTools(DrawSockets());
    }

    // ---- who ----

    /// <summary> The top: the mark, who the user is with, whether the other's screen follows, and pin and close. </summary>
    private void DrawHeader()
    {
        var line = ImGui.GetTextLineHeight();
        var height = line * 2f + 6f * S;
        var width = Width * S;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();

        var radius = 9f * S;
        var ringsWidth = radius * 2f * 1.62f;
        Ui.Rings(list, min + new Vector2(ringsWidth * 0.5f + 2f * S, height * 0.5f), radius, 2.5f * S);

        var frame = ImGui.GetFrameHeight();
        var controls = frame * 2f + 2f * S;
        var textX = min.X + ringsWidth + 13f * S;
        var room = min.X + width - controls - 8f * S - textX;

        const string with = "With";
        var withWidth = ImGui.CalcTextSize(with).X + 5f * S;
        list.AddText(new Vector2(textX, min.Y), Theme.U32(Theme.Muted), with);
        list.AddText(new Vector2(textX + withWidth, min.Y), Theme.U32(Theme.Text), Ui.Fit(view.Partner, MathF.Max(40f * S, room - withWidth)));

        // Under the name: whether both screens show the same, in a few words.
        var second = min.Y + line + 4f * S;
        list.AddCircleFilled(new Vector2(textX + 4f * S, second + line * 0.5f + 1f * S), 3f * S, Theme.U32(view.InStep ? Theme.Good : Theme.Faint), 12);
        list.AddText(new Vector2(textX + 13f * S, second), Theme.U32(Theme.Muted), view.InStep ? SharedPace : "Only on your screen");

        ImGui.SetCursorScreenPos(new Vector2(min.X + width - controls, min.Y + (height - frame) * 0.5f));
        PinAt = ImGui.GetCursorScreenPos() + new Vector2(frame * 0.5f);
        CloseAt = PinAt + new Vector2(frame + 2f * S, 0f);
        if (Ui.IconButton("pin", FontAwesomeIcon.Thumbtack, view.Pinned ? "Pinned: it stays here. Click to let it go." : "Pin: keeps the menu here.", view.Pinned ? Theme.Pink : null))
        {
            view.Pinned = !view.Pinned;
            view.Pin?.Invoke(view.Pinned);
        }

        ImGui.SameLine(0f, 2f * S);
        if (Ui.IconButton("close", FontAwesomeIcon.Times, "Hides the menu. /entwine intimate brings it back."))
            IsOpen = false;

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        ImGui.Dummy(new Vector2(0f, 1f * S));
    }

    /// <summary> Under the name while the partner's screen follows: the pace is the same on both. </summary>
    internal const string SharedPace = "Same pace on both screens";

    // ---- the pace ----

    /// <summary> The pace: its name, and five steps that fill from the slow end, rose, to the fast end, gold. </summary>
    private void DrawPace()
    {
        var width = Width * S;
        var line = ImGui.GetTextLineHeight();
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();

        var pace = Math.Clamp(view.Pace, 0, IntimateView.Paces - 1);
        var name = view.PaceLabel.Length > 0 ? view.PaceLabel : Deform.IntimatePace.Labels[pace];
        list.AddText(min, Theme.U32(Theme.Faint), "Pace");
        list.AddText(new Vector2(min.X + width - ImGui.CalcTextSize(name).X, min.Y), Theme.U32(Theme.Text), name);

        // The steps ease toward the pace; the first time they are simply there.
        var want = pace + 1f;
        var dt = ImGui.GetIO().DeltaTime;
        shownSteps = shownSteps < 0f || !float.IsFinite(shownSteps) ? want : shownSteps + (want - shownSteps) * (1f - MathF.Exp(-MathF.Max(0f, dt) * 14f));
        if (MathF.Abs(want - shownSteps) < 0.01f)
            shownSteps = want;

        // During the build-up and the climax the whole meter breathes with the ring below.
        var breath = view.Stage switch
        {
            IntimateStage.BuildUp => 0.82f + 0.18f * Beat(2.2f),
            IntimateStage.Climax => 0.8f + 0.2f * Beat(ClimaxBeat),
            _ => 1f,
        };

        // Resting, the pace picked is kept for when it goes on: its steps stay, quiet and without a glow.
        var going = view.Stage == IntimateStage.Going;
        var resting = view.Stage == IntimateStage.After;
        var top = min.Y + line + 7f * S;
        var high = 8f * S;
        var gap = 6f * S;
        var each = (width - gap * (IntimateView.Paces - 1)) / IntimateView.Paces;
        for (var i = 0; i < IntimateView.Paces; i++)
        {
            var from = new Vector2(MathF.Round(min.X + i * (each + gap)), top);
            var to = new Vector2(MathF.Round(min.X + i * (each + gap) + each), top + high);
            list.AddRectFilled(from, to, Theme.U32(Theme.Raised), high * 0.5f);

            var fill = Math.Clamp(shownSteps - i, 0f, 1f);
            if (fill <= 0f)
                continue;

            // 0 is the accent, 1 the second colour: the slow end is the soft one. While going, the steps before the
            // pace are quieter than the one it is at; in the build-up and the climax all of them are lit alike.
            var colour = Theme.Blend(1f - i / (float)(IntimateView.Paces - 1));
            var lead = resting ? 0.45f : going && i < pace ? 0.8f : 1f;
            list.AddRectFilled(from, new Vector2(from.X + MathF.Max(high, (to.X - from.X) * fill), to.Y), Theme.U32(colour, breath * lead), high * 0.5f);

            // The step the pace is at glows a little: that one is the pace, the ones before it only lead up to it.
            if (i == pace && fill >= 1f && !resting)
                Ui.Glow(list, from, to, high * 0.5f, colour, 0.8f, 3);
        }

        ImGui.Dummy(new Vector2(width, line + 7f * S + high));
    }

    // ---- the middle ----

    /// <summary> How fast the climax pulses, in beats a second. </summary>
    private const float ClimaxBeat = 1.5f;

    /// <summary> How long the stage has been going, in seconds; 0 when the view gives no proper number. </summary>
    private float StageTime => float.IsFinite(view.StageTime) && view.StageTime > 0f ? view.StageTime : 0f;

    /// <summary> A beat that follows the stage's own time, so it is the same on both screens: 0 to 1 and back, this many times a second. </summary>
    private float Beat(float perSecond) => 0.5f - 0.5f * MathF.Cos(StageTime * perSecond * MathF.Tau);

    /// <summary> Slower on the left, Faster on the right, and between them the round button that is the middle of the menu. </summary>
    private void DrawMiddle()
    {
        var width = Width * S;
        var across = Round * S;
        var rowHeight = across + RoundRoom * 2f * S;
        var min = ImGui.GetCursorScreenPos();
        var centre = new Vector2(MathF.Round(min.X + width * 0.5f), MathF.Round(min.Y + rowHeight * 0.5f));

        var stage = view.Stage;
        var pace = Math.Clamp(view.Pace, 0, IntimateView.Paces - 1);
        var sideWidth = MathF.Floor((width - across) * 0.5f - 14f * S);
        var sideHeight = 34f * S;

        // What can be pressed is the flow's to say: Slower also holds back during the build-up, and nothing else is
        // pressed until the climax is over.
        var canSlower = view.MaySlower;
        var canFaster = view.MayFaster;

        SlowerAt = new Vector2(min.X + sideWidth * 0.5f, centre.Y);
        FasterAt = new Vector2(min.X + width - sideWidth * 0.5f, centre.Y);
        MiddleAt = centre;

        ImGui.SetCursorScreenPos(new Vector2(min.X, centre.Y - sideHeight * 0.5f));
        if (SideButton("Slower", FontAwesomeIcon.Minus, new Vector2(sideWidth, sideHeight), canSlower,
                stage == IntimateStage.BuildUp ? "Holds back: no climax, and a step slower." : "A step slower, for both of you."))
            view.Slower?.Invoke();

        ImGui.SetCursorScreenPos(new Vector2(min.X + width - sideWidth, centre.Y - sideHeight * 0.5f));
        if (SideButton("Faster", FontAwesomeIcon.Plus, new Vector2(sideWidth, sideHeight), canFaster, "A step faster, for both of you."))
            view.Faster?.Invoke();

        ImGui.SetCursorScreenPos(centre - new Vector2(across * 0.5f));
        switch (stage)
        {
            case IntimateStage.BuildUp:
                DrawCountdown(centre, across * 0.5f);
                break;
            case IntimateStage.Climax:
                DrawClimax(centre, across * 0.5f);
                break;
            case IntimateStage.After:
                if (RoundButton("again", centre, across * 0.5f, FontAwesomeIcon.Redo, "Again", Theme.Blue, "Starts again, for both of you.", view.MayAgain, Ready(view.AgainIn, view.StageLength)))
                    view.Again?.Invoke();
                break;
            default:
                if (RoundButton("climax", centre, across * 0.5f, FontAwesomeIcon.Heart, "Climax", Theme.Pink, "A short while faster, then the climax, for both of you at once.", view.MayClimax, Ready(view.ClimaxIn, Deform.Climax.RestAfterAgain)))
                    view.Climax?.Invoke();
                break;
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, rowHeight));
    }

    /// <summary> How far a button that waits is on its way to being ready, 0 to 1: this many seconds left of this many. </summary>
    private static float Ready(float left, float of)
        => float.IsFinite(left) && float.IsFinite(of) && of > 0f ? Math.Clamp(1f - left / of, 0f, 1f) : 0f;

    /// <summary> One of the two buttons beside the middle: a rounded bar with a sign and a word. Dim and deaf when it has nothing to do. </summary>
    private static bool SideButton(string label, FontAwesomeIcon icon, Vector2 size, bool enabled, string tooltip)
    {
        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(label, size) && enabled;
        var hovered = enabled && ImGui.IsItemHovered();
        var held = enabled && ImGui.IsItemActive();

        var list = ImGui.GetWindowDrawList();
        var rounding = size.Y * 0.5f;
        var strength = enabled ? 1f : 0.4f;
        list.AddRectFilled(min, min + size, Theme.U32(held ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised, strength), rounding);
        if (hovered && !held)
            Ui.Glow(list, min, min + size, rounding, strength: 0.6f, reach: 3);

        var textSize = ImGui.CalcTextSize(label);
        var gap = 7f * S;
        var iconWidth = 10f * S;
        var x = MathF.Round(min.X + (size.X - textSize.X - iconWidth - gap) * 0.5f);
        var middle = min.Y + size.Y * 0.5f;
        var ink = held ? Theme.OnAccent : Theme.Text;
        Ui.IconAt(list, icon, new Vector2(x + iconWidth * 0.5f, middle), Theme.U32(held ? Theme.OnAccent : hovered ? Theme.Text : Theme.Muted, strength));
        list.AddText(new Vector2(x + iconWidth + gap, MathF.Round(middle - textSize.Y * 0.5f)), Theme.U32(ink, enabled ? 1f : 0.45f), label);

        if (enabled && ImGui.IsItemHovered())
            Ui.Tooltip(tooltip);
        return clicked;
    }

    /// <summary>
    /// The round button: a ring in a colour with a soft glow, a sign and a word in it. Dim, without its glow and deaf
    /// while it has nothing to do; then its ring fills in from the top as it gets ready (<paramref name="ready"/>, 0 to 1).
    /// </summary>
    private static bool RoundButton(string id, Vector2 centre, float radius, FontAwesomeIcon icon, string label, Vector4 colour, string tooltip, bool enabled = true, float ready = 0f)
    {
        var clicked = ImGui.InvisibleButton(id, new Vector2(radius * 2f)) && enabled;
        var hovered = enabled && ImGui.IsItemHovered();
        var held = enabled && ImGui.IsItemActive();
        var list = ImGui.GetWindowDrawList();
        var strength = enabled ? 1f : 0.4f;

        // The glow breathes slowly while it waits, and is all there under the mouse.
        var breath = 0.5f + 0.5f * MathF.Sin((float)(ImGui.GetTime() * Math.PI * 0.5));
        if (enabled)
            Ui.GlowCircle(list, centre, radius, colour, hovered ? 1.25f : 0.55f + 0.3f * breath, 7);

        var fill = held ? Vector4.Lerp(Theme.Raised, colour, 0.35f) : hovered ? Theme.RaisedHover : Theme.Raised;
        list.AddCircleFilled(centre, radius, Theme.U32(fill, enabled ? 1f : 0.6f), 64);
        list.AddCircle(centre, radius - 1f * S, Theme.U32(colour, strength), 64, 2f * S);
        if (!enabled && ready > 0.01f && ready < 1f)
        {
            list.PathArcTo(centre, radius - 1f * S, -MathF.PI * 0.5f, -MathF.PI * 0.5f + MathF.Tau * ready, 72);
            list.PathStroke(Theme.U32(colour, 0.9f), ImDrawFlags.None, 2f * S);
        }

        // A second, faint ring inside the first: a little depth, as on a locket.
        list.AddCircle(centre, radius - 6f * S, Theme.U32(colour, 0.22f * strength), 64, 1f * S);

        var textSize = ImGui.CalcTextSize(label);
        BigIcon(list, icon, centre - new Vector2(0f, 11f * S), 1.25f, Theme.U32(colour, strength));
        list.AddText(new Vector2(MathF.Round(centre.X - textSize.X * 0.5f), MathF.Round(centre.Y + 6f * S)), Theme.U32(Theme.Text, enabled ? 1f : 0.45f), label);

        if (hovered)
            Ui.Tooltip(tooltip);
        else if (!enabled && ImGui.IsItemHovered())
            Ui.Tooltip("Ready in a moment.");
        return clicked;
    }

    /// <summary> The build-up: a ring that runs out as the seconds go, and the seconds left in its middle. </summary>
    private void DrawCountdown(Vector2 centre, float radius)
    {
        ImGui.Dummy(new Vector2(radius * 2f));
        var list = ImGui.GetWindowDrawList();
        var length = float.IsFinite(view.StageLength) ? MathF.Max(0.1f, view.StageLength) : 0.1f;
        var left = Math.Clamp(1f - StageTime / length, 0f, 1f);
        var beat = Beat(2.2f);

        Ui.GlowCircle(list, centre, radius, Theme.Pink, 0.6f + 0.5f * beat, 7);
        list.AddCircleFilled(centre, radius, Theme.U32(Theme.Raised), 64);

        // The track, and on it what is left of the time, from the top round to the right.
        var ring = radius - 3f * S;
        list.AddCircle(centre, ring, Theme.U32(Theme.Line), 64, 4f * S);
        if (left > 0.002f)
        {
            list.PathArcTo(centre, ring, -MathF.PI * 0.5f, -MathF.PI * 0.5f + MathF.Tau * left, 72);
            list.PathStroke(Theme.U32(Theme.Pink), ImDrawFlags.None, 4f * S);
        }

        var count = (int)Math.Clamp(MathF.Ceiling(length - StageTime), 0f, Seconds.Length - 1);
        BigText(list, Seconds[count], centre - new Vector2(0f, 7f * S), 1.9f, Theme.U32(Theme.Text));

        var unit = count == 1 ? "second" : "seconds";
        var unitSize = ImGui.CalcTextSize(unit);
        list.AddText(new Vector2(MathF.Round(centre.X - unitSize.X * 0.5f), MathF.Round(centre.Y + 13f * S)), Theme.U32(Theme.Muted), unit);
    }

    /// <summary> The climax: the ring filled in the accent, beating, with soft rings going out from it. </summary>
    private void DrawClimax(Vector2 centre, float radius)
    {
        ImGui.Dummy(new Vector2(radius * 2f));
        var list = ImGui.GetWindowDrawList();
        var beat = Beat(ClimaxBeat);
        var time = StageTime;

        // The word and the heart on the disc are the colour of the window behind it: dark on a bright disc in every look.
        var ink = Theme.U32(Theme.Window with { W = 1f });

        // Rings that leave the middle one after another and fade as they go, within the room kept round it.
        const int rings = 3;
        for (var k = 0; k < rings; k++)
        {
            var phase = time * ClimaxBeat * 0.5f + k / (float)rings;
            phase -= MathF.Floor(phase);
            var colour = Vector4.Lerp(Theme.Pink, Theme.Blue, phase);
            list.AddCircle(centre, radius + phase * (RoundRoom - 1f) * S, Theme.U32(colour, 0.8f * (1f - phase)), 64, (3f - 2f * phase) * S);
        }

        // The disc: the deep accent at its edge, the accent itself for most of it, lighter in its middle with the beat.
        var disc = radius - 3f * S + 3f * S * beat;
        const int shades = 22;
        for (var k = 0; k < shades; k++)
        {
            var inward = k / (float)(shades - 1);
            var shade = inward < 0.25f
                ? Vector4.Lerp(Theme.PinkDeep, Theme.Pink, inward / 0.25f)
                : Vector4.Lerp(Theme.Pink, Theme.PinkBright, (inward - 0.25f) / 0.75f * (0.35f + 0.65f * beat));
            list.AddCircleFilled(centre, disc * (1f - inward * 0.9f), Theme.U32(shade), 64);
        }

        const string word = "Together";
        var size = ImGui.CalcTextSize(word);
        BigIcon(list, FontAwesomeIcon.Heart, centre - new Vector2(0f, 11f * S), 1.25f + 0.2f * beat, ink);
        list.AddText(new Vector2(MathF.Round(centre.X - size.X * 0.5f), MathF.Round(centre.Y + 6f * S)), ink, word);
    }

    /// <summary> Text larger than the rest, with its middle on a point. </summary>
    private static void BigText(ImDrawListPtr list, string text, Vector2 centre, float times, uint colour)
    {
        var size = ImGui.CalcTextSize(text) * times;
        list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * times, new Vector2(MathF.Round(centre.X - size.X * 0.5f), MathF.Round(centre.Y - size.Y * 0.5f)), colour, text);
    }

    /// <summary> An icon larger than the rest, with its middle on a point. </summary>
    private static void BigIcon(ImDrawListPtr list, FontAwesomeIcon icon, Vector2 centre, float times, uint colour)
    {
        using var font = Theme.PushIconFont?.Invoke();
        var glyph = icon.ToIconString();
        var size = ImGui.CalcTextSize(glyph) * times;
        list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * times, new Vector2(MathF.Round(centre.X - size.X * 0.5f), MathF.Round(centre.Y - size.Y * 0.5f)), colour, glyph);
    }

    // ---- what is going on ----

    /// <summary> One line in plain words, in the middle under the buttons. </summary>
    private void DrawStatus()
    {
        // A press, here or on the partner's screen, is news for a few seconds.
        var press = (view.Stage, view.LastBy, view.LastMove, view.Pace);
        var dt = ImGui.GetIO().DeltaTime;
        if (press != pressFor)
            (pressFor, pressAge) = (press, view.LastMove == IntimateMove.None ? float.MaxValue : 0f);
        else if (pressAge < PressShows && dt > 0f && float.IsFinite(dt))
            pressAge += dt;

        var fresh = pressAge < PressShows;
        var key = (view.Stage, view.LastBy, view.LastMove, view.InStep, view.Partner, view.MayAgain, view.Note, fresh, view.SocketNote, view.SocketNoteFresh, (view.ToolNote, view.ToolNoteFresh, view.PressNumber), (view.AutoNote, view.AutoRising));
        if (key != statusFor || status.Length == 0)
        {
            statusFor = key;
            status = StatusText(fresh);
        }

        var width = Width * S;
        var shown = Ui.Fit(status, width);
        var size = ImGui.CalcTextSize(shown);
        var min = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddText(new Vector2(MathF.Round(min.X + (width - size.X) * 0.5f), min.Y), Theme.U32(Theme.Muted), shown);
        ImGui.Dummy(new Vector2(width, size.Y));
    }

    /// <param name="fresh"> Something was pressed a moment ago: that comes before a note. </param>
    private string StatusText(bool fresh)
    {
        // While either can press something: a press for a socket out of reach a moment ago comes first, then a
        // press of Sync or Line up, here or on the partner's screen.
        var open = view.Stage is IntimateStage.Going or IntimateStage.After;
        if (open && view.SocketNoteFresh && view.SocketNote.Length > 0)
            return view.SocketNote;
        if (open && view.ToolNoteFresh && view.ToolNote.Length > 0)
            return view.ToolNote;

        // Why the line-up let go by itself, for a few seconds: after a pace press and a socket note, before any other note.
        var letGo = !view.ToolNoteFresh ? view.ToolNote : string.Empty;
        var them = FirstName(view.Partner);
        var theirs = view.LastBy == IntimateBy.Them && them.Length > 0;
        return view.Stage switch
        {
            IntimateStage.BuildUp => "Faster now. Slower holds back.",
            IntimateStage.Climax => view.InStep ? "Both of you, now." : "Now.",
            IntimateStage.After when letGo.Length > 0 => letGo,
            IntimateStage.After when !view.MayAgain => "Resting.",
            IntimateStage.After => view.InStep ? "Resting. Either of you can go again." : "Resting. Go again when you like.",

            // Going at a pace: a build-up rising toward the climax first; then a press of a moment ago, for a few
            // seconds; then what cannot work right now, the climax timer, or else what either of the two can do.
            _ when view.AutoRising && view.AutoNote.Length > 0 => view.AutoNote,
            _ when !fresh => view.SocketNote.Length > 0 ? view.SocketNote : letGo.Length > 0 ? letGo : view.Note.Length > 0 ? view.Note
                : view.AutoNote.Length > 0 ? view.AutoNote : Idle(),
            _ => view.LastMove switch
            {
                IntimateMove.Slower => theirs ? $"{them} slowed down." : "You slowed down.",
                IntimateMove.Faster => theirs ? $"{them} sped up." : "You sped up.",
                IntimateMove.HeldBack => theirs ? $"{them} held back." : "You held back.",
                IntimateMove.Again => theirs ? $"{them} started again." : "You started again.",
                _ => Idle(),
            },
        };
    }

    private string Idle() => view.InStep ? "Either of you can set the pace." : "You set the pace.";

    // ---- which socket ----

    /// <summary> What the row of sockets is called, beside it. </summary>
    private const string SocketsLabel = "Into";

    /// <summary> Under the row of sockets while the partner's Entwine is from before socket picks. </summary>
    internal const string SocketsHereOnlyWords = "Only on your screen: they need Entwine 1.0.";

    /// <summary>
    /// At the bottom: for the one whose plug is in, the other's two sockets as one small bar of two, the one picked
    /// (or else the one in use) lit; for the one entered, the name of the one in use. Nothing when there is nothing
    /// to pick between. True when it drew anything, and with it the faint line above.
    /// </summary>
    private bool DrawSockets()
    {
        if (!view.ShowSockets && view.SocketUsed.Length == 0)
            return false;

        // A faint line between the status and the row: the row is about the two bodies, not about the pace.
        var width = Width * S;
        var line = ImGui.GetTextLineHeight();
        var list = ImGui.GetWindowDrawList();
        var top = ImGui.GetCursorScreenPos() + new Vector2(0f, 6f * S);
        list.AddLine(top, top + new Vector2(width, 0f), Theme.U32(Theme.Line, 0.55f));
        ImGui.Dummy(new Vector2(width, 13f * S));
        var min = ImGui.GetCursorScreenPos();
        var height = ImGui.GetFrameHeight();
        var labelY = MathF.Round(min.Y + (height - line) * 0.5f);
        list.AddText(new Vector2(min.X, labelY), Theme.U32(Theme.Faint), SocketsLabel);

        if (!view.ShowSockets)
        {
            // The one entered sees which one is used, and nothing to press.
            var used = Ui.Fit(view.SocketUsed, width * 0.6f);
            list.AddText(new Vector2(min.X + width - ImGui.CalcTextSize(used).X, labelY), Theme.U32(Theme.Text), used);
            ImGui.Dummy(new Vector2(width, height));
            return true;
        }

        // Both the same width, wide enough for the longer name, and never more than the room beside the label.
        var labelWidth = ImGui.CalcTextSize(SocketsLabel).X + 16f * S;
        var each = MathF.Max(ImGui.CalcTextSize(view.SocketNames[0]).X, ImGui.CalcTextSize(view.SocketNames[1]).X) + 30f * S;
        each = MathF.Floor(Math.Clamp(each, 76f * S, (width - labelWidth) * 0.5f));
        var barMin = new Vector2(min.X + width - each * 2f, min.Y);
        var rounding = height * 0.5f;
        var enabled = view.MayPickSocket;
        var strength = enabled ? 1f : 0.45f;
        list.AddRectFilled(barMin, barMin + new Vector2(each * 2f, height), Theme.U32(Theme.Card, strength), rounding);

        var lit = view.SocketPicked >= 0 ? view.SocketPicked : view.SocketIn;
        var inset = 2f * S;
        for (var i = 0; i < 2; i++)
        {
            var from = new Vector2(barMin.X + each * i, barMin.Y);
            SocketAt[i] = from + new Vector2(each, height) * 0.5f;
            ImGui.SetCursorScreenPos(from);
            ImGui.PushID(i);
            var clicked = ImGui.InvisibleButton("socket", new Vector2(each, height)) && enabled;
            ImGui.PopID();
            var hovered = enabled && ImGui.IsItemHovered();
            var on = lit == i;
            var reach = view.SocketReach[i] || view.SocketIn == i;

            var boxMin = from + new Vector2(inset);
            var boxMax = from + new Vector2(each - inset, height - inset);
            var boxRounding = (height - inset * 2f) * 0.5f;
            if (on)
            {
                list.AddRectFilled(boxMin, boxMax, Theme.U32(Theme.Raised, strength), boxRounding);
                list.AddRect(boxMin, boxMax, Theme.U32(Theme.Pink, 0.85f * strength), boxRounding, ImDrawFlags.None, 1.2f * S);
                if (enabled)
                    Ui.Glow(list, boxMin, boxMax, boxRounding, Theme.Pink, 0.6f, 2);
            }
            else if (hovered)
            {
                list.AddRectFilled(boxMin, boxMax, Theme.U32(Theme.RaisedHover, 0.5f), boxRounding);
            }

            var name = Ui.Fit(view.SocketNames[i], each - 12f * S);
            var size = ImGui.CalcTextSize(name);
            var ink = on ? Theme.Text : reach ? Theme.Muted : Theme.Faint;
            list.AddText(new Vector2(MathF.Round(from.X + (each - size.X) * 0.5f), MathF.Round(from.Y + (height - size.Y) * 0.5f)), Theme.U32(ink, strength * (on || reach ? 1f : 0.6f)), name);

            if (hovered && !on)
                Ui.Tooltip(!reach ? "Out of reach right now." : view.SocketsHereOnly ? $"Goes over to this one.\n{SocketsHereOnlyWords}" : "Goes over to this one.");
            if (clicked && !on)
                view.PickSocket?.Invoke(i);
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));

        // A pick that does not reach the partner's screen: said under the row, so it never seems to be shared.
        if (view.SocketsHereOnly)
        {
            var words = Ui.Fit(SocketsHereOnlyWords, width);
            var at = ImGui.GetCursorScreenPos() + new Vector2(width - ImGui.CalcTextSize(words).X, 2f * S);
            list.AddText(at, Theme.U32(Theme.Faint), words);
            ImGui.Dummy(new Vector2(width, line + 2f * S));
        }

        return true;
    }

    /// <summary> The first of somebody's names: "Mira" of "Mira Sol". </summary>
    private static string FirstName(string name)
    {
        var cut = name.IndexOf(' ', StringComparison.Ordinal);
        return cut > 0 ? name[..cut] : name;
    }
}
