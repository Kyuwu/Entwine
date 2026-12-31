using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary> The intimate menu: a small window beside the game for the two who are joined. </summary>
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
    internal Vector2 SlowerAt, FasterAt, MiddleAt, SoundsAt, StayAt, ShotAt, EndAt, PauseAt;

    /// <summary> For the offline preview's checks: the full menu's header, and the cross that ends the round, as they were drawn last. </summary>
    internal (Vector2 Min, Vector2 Max) HeaderRect, EndRect;

    /// <summary> For the offline preview's checks: the partner's name and the line under it as they were drawn last. </summary>
    internal string NameShown = "", PaceShown = "";

    /// <summary> For the offline preview's checks: the cross was waiting for its second click when the menu was last drawn. </summary>
    internal bool EndArmed { get; private set; }

    /// <summary> When the cross was first clicked: a second click within <see cref="EndWaits"/> seconds ends the round, but not one sooner than <see cref="Settle"/>, so a double click does nothing. </summary>
    private double endArmedAt = double.MinValue;

    /// <summary> How long the cross waits for its second click, in seconds. </summary>
    internal const double EndWaits = 3.0;

    /// <summary> What the cross says, what it says while it waits for the second click, and the line under the partner's name meanwhile. </summary>
    internal const string EndTip = "End this round for both of you.\nThe animation and the camera stop too. It asks once first.", EndSureTip = "Click again to end this round for both of you.", EndSure = "Click again to end for both";

    /// <summary> The same for a round alone. </summary>
    internal const string EndTipSolo = "End this round.\nThe animation and the camera stop too. It asks once first.", EndSureSolo = "Click again to end";

    /// <summary> The menu's title and the line under it once the round is over and the menu stays, and what its cross says then. </summary>
    internal const string OverName = "Round over", OverWords = "Starts again once something goes in", ShutTip = "Close the menu. The next round brings it back.";

    /// <summary> Start on the menu that stayed after a round: what it does, and what it says while it cannot. </summary>
    internal const string StartTip = "Starts on your own. With somebody it starts by itself once something goes in.", StartNotTip = "Not right now.";

    /// <summary> Who the round is with, and under it who sees the pace; or that it is over. </summary>
    private string WithWhom => view.Lingers ? OverName : view.Solo ? SoloName : view.Partner;
    private string PaceWords => view.Lingers ? OverWords : view.Solo ? view.OnlyHere ? SoloHere : SoloSeen : view.InStep ? SharedPace : OwnPace;

    /// <summary> The menu's title and the line under it in a round alone: what pairs see of it, or that nobody does. </summary>
    internal const string SoloName = "Solo", SoloSeen = "Pairs near see it too", SoloHere = "Only on your screen";

    /// <summary> For the offline preview's checks: where the middle of each of the row (vagina, anus, outside) was drawn last, while it shows. </summary>
    internal readonly Vector2[] SocketAt = new Vector2[IntimateView.Sockets];

    private float shownSteps = -1f;

    private (IntimateStage Stage, IntimateBy By, IntimateMove Move, bool InStep, string Partner, bool MayAgain, string Note, bool Fresh, string Sockets, bool SocketsFresh, (string Note, bool Fresh, int Number) Tools, (string Note, bool Rising) Auto, SoloMoves Moves) statusFor;
    private string status = string.Empty;

    private (IntimateStage Stage, IntimateBy By, IntimateMove Move, int Pace) pressFor;
    private float pressAge = float.MaxValue;

    /// <summary> How long a press shows in the line of status, in seconds: then the note, or what either can do, takes its place again. </summary>
    private const float PressShows = 4f;

    /// <summary> For the offline preview's checks: the line of status as it was drawn last. </summary>
    internal string StatusShown => status;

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

    /// <summary> The menu is there while the mode is on, or stays after a round, and never without adult content and the mode's own switch. </summary>
    public override bool DrawConditions() => (view.Active || view.Lingers) && allowed();

    public override void PreDraw()
    {
        // While the character is kept in place, or the keys are for the shot, Escape does not close the menu: the button that frees it stays in reach.
        RespectCloseHotkey = !view.Stay && !view.Shot;
        // A move of its own lasts one frame, then the spot it was given for its first use is put back.
        if (!givenKept)
            (given, givenKept) = ((Position, PositionCondition), true);
        if (placeTo is { } to)
            (Position, PositionCondition, placeTo, placed) = (to, ImGuiCond.Always, null, true);
        else if (placed)
            (Position, PositionCondition, placed) = (given.At, given.When, false);
        Theme.Push();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, (view.Compact && !view.Moments ? new Vector2(12f, 10f) : new Vector2(14f, 12f)) * S);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar();
        Theme.Pop();
    }

    /// <summary> Closed with Escape: it only hides. Show the menu on the Intimate tab, its key or /entwine intimate brings it back. </summary>
    public override void OnClose() => view.Close?.Invoke();

    public override void Draw()
    {
        var compact = view.Compact && !view.Moments;
        CompactShown = compact;
        if (view.Moments)
        {
            DrawMoments();
        }
        else if (compact)
        {
            DrawCompact();
        }
        else
        {
            DrawHeader();
            Ui.GradientLine(0.75f, Width * S);
            ImGui.Dummy(new Vector2(0f, 8f * S));
            DrawPace();
            DrawMiddle();
            DrawStatus();
            var sockets = DrawSockets();
            DrawFriend();
            if (view.Solo)
                NoTools();
            else
                DrawTools(sockets);
            DrawCumRow();
        }

        KeepOnScreen(compact);
    }

    /// <summary> The top: the mark, who the user is with and whether the other's screen follows, then compact, the speaker, stay in place, the shot and the cross that ends the round. </summary>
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

        // The five buttons on the right, a little smaller than usual, beside the name: the line under it runs under them.
        // Compact is first, away from the cross, and the cross keeps a little more room.
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 3f * S));
        var frame = ImGui.GetFrameHeight();
        var gap = 1f * S;
        var closeGap = 3f * S;
        var controls = frame * 5f + gap * 3f + closeGap;
        var textX = min.X + ringsWidth + 13f * S;
        var pause = view.MayPause ? frame + 4f * S : 0f;
        var room = min.X + width - controls - pause - 8f * S - textX;

        const string with = "With";
        var withWidth = view.Solo || view.Lingers ? 0f : ImGui.CalcTextSize(with).X + 5f * S;
        if (withWidth > 0f)
            list.AddText(new Vector2(textX, min.Y), Theme.U32(Theme.Muted), with);
        NameShown = Ui.Fit(WithWhom, MathF.Max(40f * S, room - withWidth));
        list.AddText(new Vector2(textX + withWidth, min.Y), Theme.U32(Theme.Text), NameShown);

        // The second line asks while the cross waits for its second click; nothing moves.
        var asks = EndAsks(ImGui.GetTime());
        var second = min.Y + line + 4f * S;
        list.AddCircleFilled(new Vector2(textX + 4f * S, second + line * 0.5f + 1f * S), 3f * S, Theme.U32(asks ? Theme.Bad : view.InStep ? Theme.Good : Theme.Faint), 12);
        PaceShown = Ui.Fit(asks ? view.Solo ? EndSureSolo : EndSure : PaceWords, min.X + width - textX - 13f * S);
        list.AddText(new Vector2(textX + 13f * S, second), Theme.U32(asks ? Theme.Bad : Theme.Muted), PaceShown);

        var buttonY = min.Y + MathF.Round((line - frame) * 0.5f);
        DrawPause(new Vector2(min.X + width - controls - pause, buttonY));
        ImGui.SetCursorScreenPos(new Vector2(min.X + width - controls, buttonY));
        var first = ImGui.GetCursorScreenPos() + new Vector2(frame * 0.5f);
        FormAt = new Vector2(MathF.Floor(first.X), MathF.Floor(first.Y));
        SoundsAt = first + new Vector2(frame + gap, 0f);
        StayAt = SoundsAt + new Vector2(frame + gap, 0f);
        if (Ui.IconButton("compact", FontAwesomeIcon.CompressAlt, CompactTip))
            SetCompact(true);

        ImGui.SameLine(0f, gap);
        if (Ui.IconButton("sounds", view.Sounds ? FontAwesomeIcon.VolumeUp : FontAwesomeIcon.VolumeMute, view.Sounds ? "Sounds are on. Click to switch them off." : "Sounds are off. Click to switch them on.", view.Sounds ? null : Theme.Faint))
        {
            view.Sounds = !view.Sounds;
            view.SetSounds?.Invoke(view.Sounds);
        }

        ImGui.SameLine(0f, gap);
        var cannotStay = view.StayNote.Length > 0 && !view.Stay;
        if (Ui.IconButton("stay", view.Stay ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen, cannotStay ? StayCannotTip + view.StayNote + "." : StayWords,
                view.Stay ? Theme.Pink : cannotStay || view.Lingers ? Theme.Faint : null) && !cannotStay && !view.Lingers)
        {
            view.Stay = !view.Stay;
            view.SetStay?.Invoke(view.Stay);
            view.KeepStay?.Invoke(view.Stay);
        }

        GuideMarks.Rect("menu-stay", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        ImGui.SameLine(0f, gap);
        DrawShot("shot");

        ImGui.SameLine(0f, closeGap);
        DrawEnd("end");

        ImGui.PopStyleVar();

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        HeaderRect = (min, min + new Vector2(width, height));
        ImGui.Dummy(new Vector2(0f, 1f * S));
        DrawRole(textX - min.X);
    }

    /// <summary> What the lock says now: while the shot is on it has the keys, whatever the lock is. </summary>
    private string StayWords => view.Shot ? view.Stay ? StayOnShotTip : StayShotTip : view.Stay ? StayOnTip : StayTip;

    /// <summary> What the pause sign says: one press is enough, as whoever wants out should not be asked first. </summary>
    internal const string PauseTip = "Pause this pair. The round ends, and nothing goes to them or comes from them until you resume.";

    /// <summary> The pause sign, a little away from the others, in a round with a real pair. </summary>
    private void DrawPause(Vector2 at)
    {
        PauseAt = Vector2.Zero;
        if (!view.MayPause)
            return;

        ImGui.SetCursorScreenPos(at);
        if (Ui.IconButton("pause-pair", FontAwesomeIcon.Pause, PauseTip))
            view.PausePair?.Invoke();
        PauseAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
    }

    /// <summary> The camera sign: a good shot of the two, and the usual camera again. </summary>
    private void DrawShot(string id)
    {
        var cannot = view.ShotNote.Length > 0 && !view.Shot;
        if (Ui.IconButton(id, FontAwesomeIcon.Video, cannot ? ShotCannotTip + view.ShotNote + "." : view.Shot ? ShotOnTip : ShotTip, view.Shot ? Theme.Pink : cannot ? Theme.Faint : null) && !cannot)
        {
            view.Shot = !view.Shot;
            view.SetShot?.Invoke(view.Shot);
        }

        ShotAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
    }

    /// <summary> For the offline preview's checks: the role line as it was drawn last; empty while none. </summary>
    internal string RoleShown = "";

    /// <summary> Under the header: who gives and who receives, from what is in right now. </summary>
    private void DrawRole(float indent)
    {
        RoleShown = string.Empty;
        if (view.RoleLine.Length == 0)
            return;

        var width = Width * S;
        var min = ImGui.GetCursorScreenPos();
        RoleShown = Ui.Fit(view.RoleLine, width - indent);
        ImGui.GetWindowDrawList().AddText(new Vector2(min.X + indent, min.Y), Theme.U32(Theme.Pink), RoleShown);
        ImGui.Dummy(new Vector2(width, ImGui.GetTextLineHeight() + 3f * S));
    }

    /// <summary> The cross: the first click asks, red, with the menu's second line saying so; a second one a moment later ends the round for both, as the Leave key does. </summary>
    private void DrawEnd(string id)
    {
        // No round to end: it closes the menu, at once.
        if (view.Lingers)
        {
            if (Ui.IconButton(id, FontAwesomeIcon.Times, ShutTip))
                view.Shut?.Invoke();
            EndRect = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            (EndAt, EndArmed, endArmedAt) = ((EndRect.Min + EndRect.Max) * 0.5f, false, double.MinValue);
            return;
        }

        var now = ImGui.GetTime();
        var armed = EndAsks(now);
        if (Ui.IconButton(id, FontAwesomeIcon.Times, view.Solo ? armed ? EndSureSolo : EndTipSolo : armed ? EndSureTip : EndTip, armed ? Theme.Bad : null))
        {
            if (!armed)
            {
                (endArmedAt, armed) = (now, true);
            }
            else if (now - endArmedAt >= Settle)
            {
                (endArmedAt, armed) = (double.MinValue, false);
                view.Leave?.Invoke();
            }
        }

        EndRect = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        EndAt = (EndRect.Min + EndRect.Max) * 0.5f;
        GuideMarks.Rect("menu-end", EndRect.Min, EndRect.Max);
        if (armed)
            ImGui.GetWindowDrawList().AddRect(EndRect.Min, EndRect.Max, Theme.U32(Theme.Bad), 6f * S, ImDrawFlags.None, 1.5f * S);
        EndArmed = armed;
    }

    /// <summary> Whether the cross was clicked once and waits for its second click. </summary>
    private bool EndAsks(double now) => now - endArmedAt < EndWaits;

    /// <summary> Under the name while the partner's screen follows: the pace is the same on both. </summary>
    internal const string SharedPace = "Same pace on both screens";

    /// <summary> Under the name while it does not. </summary>
    internal const string OwnPace = "Only on your screen";

    /// <summary> What the camera sign says: off, on, and where there can be no shot. </summary>
    internal const string ShotTip = "A good shot of it, from where it shows best.\nStops by itself with the animation or the round.";
    internal const string ShotOnTip = "Drag turns it round you, scroll goes nearer or further.\nYour keys as in group pose: move to look around, strafe to twist it, draw weapon to put it back.\nClick for the usual camera.";
    internal const string ShotCannotTip = "The shot is off until Entwine is loaded again: ";

    /// <summary> What the lock says: off, on, and where the character cannot be kept in place (the reason follows). </summary>
    internal const string StayTip = "Stay in place: walking, turning and jumping do nothing.\nKeep trying to move and you are free again.";
    internal const string StayOnTip = "Staying in place. Click to move freely again, or keep trying to move.";
    internal const string StayShotTip = "Your keys turn the shot while it is on.\nClick to stay in place after it too.";
    internal const string StayOnShotTip = "Staying in place. Your keys turn the shot while it is on.\nSwitch both off to move freely again.";
    internal const string StayCannotTip = "Stay in place is off until Entwine is loaded again: ";

    /// <summary> The pace: its name, and five steps that fill from the slow end, rose, to the fast end, gold. </summary>
    private void DrawPace()
    {
        var width = Width * S;
        var line = ImGui.GetTextLineHeight();
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();

        var name = PaceName;
        list.AddText(min, Theme.U32(Theme.Faint), "Pace");
        list.AddText(new Vector2(min.X + width - ImGui.CalcTextSize(name).X, min.Y), Theme.U32(Theme.Text), name);

        var high = 8f * S;
        DrawSteps(list, new Vector2(min.X, min.Y + line + 7f * S), width, high, 6f * S, 3);
        ImGui.Dummy(new Vector2(width, line + 7f * S + high));
    }

    /// <summary> What the pace is called right now: its name, or "Building up", "Together" or "Resting". </summary>
    private string PaceName => view.Lingers ? string.Empty : view.PaceLabel.Length > 0 ? view.PaceLabel : Deform.IntimatePace.Labels[Math.Clamp(view.Pace, 0, IntimateView.Paces - 1)];

    /// <summary> The pace's steps in a row, each <paramref name="high"/> high, filled from the slow end, rose, to the fast end, gold; the one picked glows. </summary>
    private void DrawSteps(ImDrawListPtr list, Vector2 min, float width, float high, float gap, int glowReach)
    {
        var pace = Math.Clamp(view.Pace, 0, IntimateView.Paces - 1);
        var want = view.Lingers ? 0f : pace + 1f;
        var dt = ImGui.GetIO().DeltaTime;
        shownSteps = shownSteps < 0f || !float.IsFinite(shownSteps) ? want : shownSteps + (want - shownSteps) * (1f - MathF.Exp(-MathF.Max(0f, dt) * 14f));
        if (MathF.Abs(want - shownSteps) < 0.01f)
            shownSteps = want;

        var breath = view.Stage switch
        {
            IntimateStage.BuildUp => 0.82f + 0.18f * Beat(2.2f),
            IntimateStage.Climax => 0.8f + 0.2f * Beat(ClimaxBeat),
            _ => 1f,
        };

        var going = view.Stage == IntimateStage.Going;
        var resting = view.Stage == IntimateStage.After;
        var top = min.Y;
        var each = (width - gap * (IntimateView.Paces - 1)) / IntimateView.Paces;
        for (var i = 0; i < IntimateView.Paces; i++)
        {
            var from = new Vector2(MathF.Round(min.X + i * (each + gap)), top);
            var to = new Vector2(MathF.Round(min.X + i * (each + gap) + each), top + high);
            list.AddRectFilled(from, to, Theme.U32(Theme.Raised), high * 0.5f);

            var fill = Math.Clamp(shownSteps - i, 0f, 1f);
            if (fill <= 0f)
                continue;

            var colour = Theme.Blend(1f - i / (float)(IntimateView.Paces - 1));
            var lead = resting ? 0.45f : going && i < pace ? 0.8f : 1f;
            list.AddRectFilled(from, new Vector2(from.X + MathF.Max(high, (to.X - from.X) * fill), to.Y), Theme.U32(colour, breath * lead), high * 0.5f);

            if (i == pace && fill >= 1f && !resting)
                Ui.Glow(list, from, to, high * 0.5f, colour, 0.8f, glowReach);
        }
    }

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

        var canSlower = view.MaySlower;
        var canFaster = view.MayFaster;

        SlowerAt = new Vector2(min.X + sideWidth * 0.5f, centre.Y);
        FasterAt = new Vector2(min.X + width - sideWidth * 0.5f, centre.Y);
        MiddleAt = centre;

        ImGui.SetCursorScreenPos(new Vector2(min.X, centre.Y - sideHeight * 0.5f));
        if (SideButton("Slower", FontAwesomeIcon.Minus, new Vector2(sideWidth, sideHeight), canSlower,
                SlowerTip))
            view.Slower?.Invoke();

        ImGui.SetCursorScreenPos(new Vector2(min.X + width - sideWidth, centre.Y - sideHeight * 0.5f));
        if (SideButton("Faster", FontAwesomeIcon.Plus, new Vector2(sideWidth, sideHeight), canFaster, FasterTip))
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
                if (RoundButton("again", centre, across * 0.5f, FontAwesomeIcon.Redo, "Again", Theme.Blue, AgainTip, view.MayAgain, Ready(view.AgainIn, view.StageLength)))
                    view.Again?.Invoke();
                break;
            case IntimateStage.Going when view.Lingers:
                if (RoundButton("start", centre, across * 0.5f, FontAwesomeIcon.Play, "Start", Theme.Pink, StartTip, view.MayStart))
                    view.Start?.Invoke();
                break;
            default:
                if (RoundButton("climax", centre, across * 0.5f, FontAwesomeIcon.Heart, "Climax", Theme.Pink, ClimaxTip, view.MayClimax, Ready(view.ClimaxIn, Deform.Climax.RestAfterAgain), view.Solo ? view.Ring : -1f))
                    view.Climax?.Invoke();
                break;
        }

        GuideMarks.Rect("menu-climax", centre - new Vector2(across * 0.5f), centre + new Vector2(across * 0.5f));
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, rowHeight));
    }

    /// <summary> What the buttons say under the mouse, with somebody and alone. </summary>
    private string SlowerTip => view.Stage == IntimateStage.BuildUp ? "Holds back: no climax, and a step slower." : view.Solo ? "A step slower." : "A step slower, for both of you.";
    private string FasterTip => view.Solo ? "A step faster." : "A step faster, for both of you.";
    private string ClimaxTip => view.Solo ? "A short while faster, then the climax." : "A short while faster, then the climax, for both of you at once.";
    private string AgainTip => view.Solo ? "Starts again slowly." : "Starts again slowly, for both of you.";

    /// <summary> How far a button that waits is on its way to being ready, 0 to 1: this many seconds left of this many. </summary>
    private static float Ready(float left, float of)
        => float.IsFinite(left) && float.IsFinite(of) && of > 0f ? Math.Clamp(1f - left / of, 0f, 1f) : 0f;

    /// <summary> One of the two buttons beside the middle: a rounded bar with a sign and a word. </summary>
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

    /// <summary> The round button: a ring in a colour with a soft glow, a sign and a word in it. In a round alone the ring fills from the top (<paramref name="ring"/>, 0 to 1; below 0 for the usual whole one),
    /// and glows more the fuller it is. </summary>
    private static bool RoundButton(string id, Vector2 centre, float radius, FontAwesomeIcon icon, string label, Vector4 colour, string tooltip, bool enabled = true, float ready = 0f, float ring = -1f)
    {
        var clicked = ImGui.InvisibleButton(id, new Vector2(radius * 2f)) && enabled;
        var hovered = enabled && ImGui.IsItemHovered();
        var held = enabled && ImGui.IsItemActive();
        var list = ImGui.GetWindowDrawList();
        var strength = enabled ? 1f : 0.4f;

        var breath = 0.5f + 0.5f * MathF.Sin((float)(ImGui.GetTime() * Math.PI * 0.5));
        var fills = ring >= 0f && enabled;
        if (enabled)
            Ui.GlowCircle(list, centre, radius, colour, hovered ? 1.25f : fills ? (0.25f + 0.55f * ring) * (0.75f + 0.25f * breath) + (ring >= 1f ? 0.35f * breath : 0f) : 0.55f + 0.3f * breath, 7);

        var fill = held ? Vector4.Lerp(Theme.Raised, colour, 0.35f) : hovered ? Theme.RaisedHover : Theme.Raised;
        list.AddCircleFilled(centre, radius, Theme.U32(fill, enabled ? 1f : 0.6f), 64);
        if (fills && ring < 1f)
        {
            list.AddCircle(centre, radius - 2f * S, Theme.U32(Theme.Line), 64, 4f * S);
            if (ring > 0.003f)
            {
                list.PathArcTo(centre, radius - 2f * S, -MathF.PI * 0.5f, -MathF.PI * 0.5f + MathF.Tau * ring, 72);
                list.PathStroke(Theme.U32(colour), ImDrawFlags.None, 4f * S);
            }
        }
        else
        {
            list.AddCircle(centre, radius - (fills ? 2f : 1f) * S, Theme.U32(colour, strength), 64, (fills ? 4f : 2f) * S);
        }

        if (!enabled && ready > 0.01f && ready < 1f)
        {
            list.PathArcTo(centre, radius - 1f * S, -MathF.PI * 0.5f, -MathF.PI * 0.5f + MathF.Tau * ready, 72);
            list.PathStroke(Theme.U32(colour, 0.9f), ImDrawFlags.None, 2f * S);
        }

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

        var ink = Theme.U32(Theme.Window with { W = 1f });

        const int rings = 3;
        for (var k = 0; k < rings; k++)
        {
            var phase = time * ClimaxBeat * 0.5f + k / (float)rings;
            phase -= MathF.Floor(phase);
            var colour = Vector4.Lerp(Theme.Pink, Theme.Blue, phase);
            list.AddCircle(centre, radius + phase * (RoundRoom - 1f) * S, Theme.U32(colour, 0.8f * (1f - phase)), 64, (3f - 2f * phase) * S);
        }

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

        var word = view.Solo ? Deform.IntimatePace.Coming : Deform.IntimatePace.Together;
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

    /// <summary> The line of status as it reads now: a press of a moment ago for a few seconds, else a note, else what either can do. </summary>
    private string Status()
    {
        if (view.Lingers)
            return string.Empty;

        var press = (view.Stage, view.LastBy, view.LastMove, view.Pace);
        var dt = ImGui.GetIO().DeltaTime;
        if (press != pressFor)
            (pressFor, pressAge) = (press, view.LastMove == IntimateMove.None ? float.MaxValue : 0f);
        else if (pressAge < PressShows && dt > 0f && float.IsFinite(dt))
            pressAge += dt;

        var fresh = pressAge < PressShows;
        var key = (view.Stage, view.LastBy, view.LastMove, view.InStep, view.Partner, view.MayAgain, view.Note, fresh, view.SocketNote, view.SocketNoteFresh, (view.ToolNote, view.ToolNoteFresh, view.PressNumber), (view.AutoNote, view.AutoRising), view.Moves);
        if (key != statusFor || status.Length == 0)
        {
            statusFor = key;
            status = StatusText(fresh);
        }

        return status;
    }

    /// <summary> One line in plain words, in the middle under the buttons. </summary>
    private void DrawStatus()
    {
        var width = Width * S;
        var shown = Ui.Fit(Status(), width);
        var size = ImGui.CalcTextSize(shown);
        var min = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddText(new Vector2(MathF.Round(min.X + (width - size.X) * 0.5f), MathF.Round(min.Y)), Theme.U32(Theme.Muted), shown);
        ImGui.Dummy(new Vector2(width, size.Y));
    }

    /// <summary> For the offline preview's checks: where the middle of Push out was drawn last; zero while it does not show. </summary>
    internal Vector2 PushOutAt;

    private string StatusText(bool fresh)
    {
        var open = view.Stage is IntimateStage.Going or IntimateStage.After;
        if (open && view.SocketNoteFresh && view.SocketNote.Length > 0)
            return view.SocketNote;
        if (open && view.ToolNoteFresh && view.ToolNote.Length > 0)
            return view.ToolNote;

        var letGo = !view.ToolNoteFresh ? view.ToolNote : string.Empty;
        var them = FirstName(view.Partner);
        var theirs = view.LastBy == IntimateBy.Them && them.Length > 0;
        return view.Stage switch
        {
            IntimateStage.BuildUp => "Faster now. Slower holds back.",
            IntimateStage.Climax => view.InStep ? "Both of you, now." : "Now.",
            IntimateStage.After when view.Solo => view.MayAgain ? "Resting. Go again when you like." : "Resting.",
            IntimateStage.After when letGo.Length > 0 => letGo,
            IntimateStage.After when !view.MayAgain => "Resting.",
            IntimateStage.After => view.InStep ? "Resting. Either of you can go again." : "Resting. Go again when you like.",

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

    private string Idle() => view.Solo ? IntimateView.SoloIdle(view.Moves) : view.InStep ? "Either of you can set the pace." : "You set the pace.";

    /// <summary> What the row of sockets is called, beside it. </summary>
    private const string SocketsLabel = "Into";

    /// <summary> Under the row of sockets while the partner's Entwine is from before socket picks. </summary>
    internal const string SocketsHereOnlyWords = "Only on your screen: they need Entwine 1.0.";

    /// <summary> Under them while the partner's Entwine is from before 1.8 and Outside or Pull out is picked. </summary>
    internal const string FinishHereOnlyWords = "Outside and Pull out: only on your screen (1.8).";

    private const string FinishLabel = "Finish";

    /// <summary> The two ways a climax ends, as the Finish row shows them, and what each says under the mouse. </summary>
    internal static readonly string[] FinishNames = ["Inside", "Pull out"];
    internal const string InsideTip = "The climax ends inside.", PullOutTip = "Comes out just before the climax: cum lands outside.";

    /// <summary> What the aim says under the mouse, and when the one picked cannot be reached as the two are. </summary>
    internal const string AimTip = "Where it lands. Click for the next place in reach.", AimFarTip = "Out of reach as you are now: it goes straight ahead.";

    /// <summary> For the offline preview's checks: where the middle of Inside, of Pull out and of the aim was drawn last; zero while they do not show. </summary>
    internal readonly Vector2[] FinishAt = new Vector2[2];

    /// <summary> Where the friend row's pills are, for the preview's checks: the vagina, the anus and the mouth. </summary>
    internal readonly Vector2[] FriendAt = new Vector2[3];

    private const string FriendLabel = "Friend", FriendFinishLabel = "Its finish";

    /// <summary> With a floating friend out: a button for each opening the body has on, lit where a friend goes. Pressing one sends a friend there, pressing it again takes that one
    /// out, and it floats round the user again. One that somebody else has is dim and takes none. The same setting as Where on their card. </summary>
    private void DrawFriend()
    {
        Array.Clear(FriendAt);
        if (!view.ShowFriend)
            return;

        Span<int> ids = stackalloc int[3];
        var count = 0;
        for (var i = 0; i < 3; i++)
        {
            if (view.FriendReach[i] || view.FriendIn[i])
                ids[count++] = i;
        }

        if (count == 0)
            return;

        var width = Width * S;
        var line = ImGui.GetTextLineHeight();
        var list = ImGui.GetWindowDrawList();
        var top = ImGui.GetCursorScreenPos() + new Vector2(0f, 6f * S);
        list.AddLine(top, top + new Vector2(width, 0f), Theme.U32(Theme.Line, 0.55f));
        ImGui.Dummy(new Vector2(width, 13f * S));
        var height = ImGui.GetFrameHeight();
        var min = ImGui.GetCursorScreenPos();
        list.AddText(new Vector2(min.X, MathF.Round(min.Y + (height - line) * 0.5f)), Theme.U32(Theme.Faint), FriendLabel);
        var (clicked, hovered) = DrawPills("friend", min, ImGui.CalcTextSize(FriendLabel).X + 16f * S, IntimateView.FriendNames, ids[..count], -1, true, view.FriendReach, -1, FriendAt, out _,
            view.FriendIn, view.FriendTaken);
        if (hovered >= 0)
            Ui.Tooltip(FriendTip(hovered));
        if (clicked >= 0 && (view.FriendIn[clicked] || !view.FriendTaken[clicked]))
            view.PickFriend?.Invoke(clicked);

        GuideMarks.Rect("menu-friend", min, min + new Vector2(width, height));
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        DrawFriendDepth(list, width, height, line, ImGui.CalcTextSize(FriendLabel).X + 16f * S);

        // One that cums: in the opening, or pulled out just before so it lands over it.
        if (!view.FriendCums)
            return;

        Span<int> both = [0, 1];
        Span<bool> reach = [true, true];
        var finish = ImGui.GetCursorScreenPos();

        // With somebody there is a Finish row for the two as well.
        var ends = view.Solo ? FinishLabel : FriendFinishLabel;
        list.AddText(new Vector2(finish.X, MathF.Round(finish.Y + (height - line) * 0.5f)), Theme.U32(Theme.Faint), ends);
        var pulled = view.FriendPullOut ? 1 : 0;
        var finishLabel = ImGui.CalcTextSize(ends).X + 12f * S;
        var (pick, over) = DrawPills("friend-finish", finish, finishLabel, FinishNames, both, pulled, true, reach, pulled, FriendFinishAt, out var finishBar);
        if (over >= 0)
            Ui.Tooltip(over == 1 ? "Your floating friend comes out just before the climax and cums over you." : "Your floating friend stays in and cums inside you.");
        if (pick >= 0 && pick != pulled)
            view.PickFriendFinish?.Invoke(pick == 1);

        // Its aim, as a pull-out's: it flies there, so every place is in reach.
        Span<bool> anywhere = [true, true, true, true, true];
        if (view.FriendPullOut)
            AimChip(list, new Vector2(finish.X + finishLabel, finish.Y), finishBar - 6f * S, height, "friend-aim", view.FriendAim, anywhere, true, view.PickFriendAim, ref FriendAimAt,
                "Where your floating friend cums: it flies there in time. Click for the next place.");

        GuideMarks.Rect("menu-friend-finish", finish, finish + new Vector2(width, height));
        ImGui.SetCursorScreenPos(finish);
        ImGui.Dummy(new Vector2(width, height));
    }

    /// <summary> What one of the friend row's buttons says under the mouse. </summary>
    private string FriendTip(int opening)
    {
        var (one, taken) = (view.FriendIn[opening], view.FriendTaken[opening]);
        if (taken)
            return one ? "Somebody is there right now. Your floating friend waits. Click: it stays round you." : "Somebody is there right now.";
        if (one)
            return "Takes this floating friend out: it floats round you again.";
        if (!view.FriendReach[opening])
            return "Not on your body right now.";

        var sent = (view.FriendIn[0] ? 1 : 0) + (view.FriendIn[1] ? 1 : 0) + (view.FriendIn[2] ? 1 : 0);
        return sent > 0 && sent >= view.FriendsOut ? "The floating friend you sent first moves here. Summon another on Companions to have one in each." : "A floating friend goes in here.";
    }

    /// <summary> Where the friend's Finish pills and its aim are, for the preview's checks. </summary>
    internal readonly Vector2[] FriendFinishAt = new Vector2[2];
    internal Vector2 FriendAimAt;

    private const string DepthLabel = "Depth";

    /// <summary> Where the friend's Depth slider runs, from its least to its most, for the preview's checks. </summary>
    internal Vector2 FriendDepthFrom, FriendDepthTo;

    /// <summary> How deep the floating friend goes: a slider in line with the pills above, its share beside it, set as it is dragged and saved once it is let go. </summary>
    private void DrawFriendDepth(ImDrawListPtr list, float width, float height, float line, float labelWidth)
    {
        var min = ImGui.GetCursorScreenPos();
        list.AddText(new Vector2(min.X, MathF.Round(min.Y + (height - line) * 0.5f)), Theme.U32(Theme.Faint), DepthLabel);
        var share = Math.Clamp(view.FriendDepth, Companions.OrbiterConfig.DepthLeast, Companions.OrbiterConfig.DepthMost);
        var room = ImGui.CalcTextSize("100 %").X;
        var (from, to) = (MathF.Round(min.X + labelWidth + 6f * S), MathF.Round(min.X + width - room - 10f * S));
        var middle = MathF.Round(min.Y + height * 0.5f);
        (FriendDepthFrom, FriendDepthTo) = (new Vector2(from, middle), new Vector2(to, middle));

        ImGui.SetCursorScreenPos(new Vector2(from - 6f * S, min.Y));
        ImGui.InvisibleButton("friend-depth", new Vector2(to - from + 12f * S, height));
        var (over, held) = (ImGui.IsItemHovered(), ImGui.IsItemActive());
        if (held && to > from)
        {
            var least = Companions.OrbiterConfig.DepthLeast;
            var picked = MathF.Round(Math.Clamp(least + (ImGui.GetIO().MousePos.X - from) / (to - from) * (1f - least), least, 1f) * 20f) / 20f;
            if (MathF.Abs(picked - share) > 1e-4f)
                view.SetFriendDepth?.Invoke(share = picked, false);
        }

        if (ImGui.IsItemDeactivated())
            view.SetFriendDepth?.Invoke(share, true);
        if (over || held)
            Ui.Tooltip("How deep your floating friend goes, as a share of how far it can.");

        var bar = 6f * S;
        var at = from + (to - from) * (share - Companions.OrbiterConfig.DepthLeast) / (1f - Companions.OrbiterConfig.DepthLeast);
        list.AddRectFilled(new Vector2(from, middle - bar * 0.5f), new Vector2(to, middle + bar * 0.5f), Theme.U32(Theme.Raised), bar * 0.5f);
        list.AddRectFilled(new Vector2(from, middle - bar * 0.5f), new Vector2(at, middle + bar * 0.5f), Theme.U32(Theme.Blend(0.15f)), bar * 0.5f);
        list.AddCircleFilled(new Vector2(at, middle), (held || over ? 7f : 6f) * S, Theme.U32(Theme.Text));
        var text = $"{share * 100f:F0} %";
        list.AddText(new Vector2(MathF.Round(min.X + width - ImGui.CalcTextSize(text).X), MathF.Round(min.Y + (height - line) * 0.5f)), Theme.U32(Theme.Text), text);

        GuideMarks.Rect("menu-friend-depth", min, min + new Vector2(width, height));
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
    }
    internal Vector2 AimAt;

    private static readonly string[] MouthName = ["Mouth"];

    /// <summary> Where that one is, for the preview's checks; nowhere while it does not show. </summary>
    internal readonly Vector2[] MouthAt = new Vector2[1];

    /// <summary> At the bottom: where it goes (the body's sockets, or outside) and how the climax ends, each as one small bar; the one picked (or else the one in use) lit. </summary>
    private bool DrawSockets()
    {
        Array.Clear(SocketAt);
        Array.Clear(MouthAt);
        FinishAt[0] = FinishAt[1] = AimAt = Vector2.Zero;
        if (view.Solo || (!view.ShowSockets && !view.ShowFinish && !view.InMouth))
            return false;

        var width = Width * S;
        var line = ImGui.GetTextLineHeight();
        var list = ImGui.GetWindowDrawList();
        var top = ImGui.GetCursorScreenPos() + new Vector2(0f, 6f * S);
        list.AddLine(top, top + new Vector2(width, 0f), Theme.U32(Theme.Line, 0.55f));
        ImGui.Dummy(new Vector2(width, 13f * S));
        var height = ImGui.GetFrameHeight();

        if (view.ShowSockets)
        {
            Span<int> ids = stackalloc int[IntimateView.Sockets];
            var count = 0;
            for (var i = 0; i < IntimateView.Sockets; i++)
            {
                if (view.SocketNames[i].Length > 0)
                    ids[count++] = i;
            }

            var min = ImGui.GetCursorScreenPos();
            list.AddText(new Vector2(min.X, MathF.Round(min.Y + (height - line) * 0.5f)), Theme.U32(Theme.Faint), SocketsLabel);
            var lit = view.SocketPicked >= 0 ? view.SocketPicked : view.SocketIn;
            var enabled = view.MayPickSocket;
            var (clicked, hovered) = DrawPills("socket", min, ImGui.CalcTextSize(SocketsLabel).X + 16f * S, view.SocketNames, ids[..count], lit, enabled, view.SocketReach, view.SocketIn, SocketAt, out _);
            if (hovered >= 0 && hovered != lit)
            {
                var reach = view.SocketReach[hovered] || view.SocketIn == hovered;
                Ui.Tooltip(!reach ? "Out of reach right now."
                    : hovered == 2 ? "Stays out and rubs along the outside."
                    : view.SocketsHereOnly ? $"Goes over to this one.\n{SocketsHereOnlyWords}" : "Goes over to this one.");
            }

            if (clicked >= 0 && clicked != lit)
                view.PickSocket?.Invoke(clicked);

            GuideMarks.Rect("menu-into", min, min + new Vector2(width, height));
            ImGui.SetCursorScreenPos(min);
            ImGui.Dummy(new Vector2(width, height));
        }
        else if (view.InMouth)
        {
            // The one place it is in, with nothing to pick.
            Span<int> ids = [0];
            Span<bool> reach = [false];
            var min = ImGui.GetCursorScreenPos();
            list.AddText(new Vector2(min.X, MathF.Round(min.Y + (height - line) * 0.5f)), Theme.U32(Theme.Faint), SocketsLabel);
            DrawPills("mouth", min, ImGui.CalcTextSize(SocketsLabel).X + 16f * S, MouthName, ids, 0, false, reach, 0, MouthAt, out _);
            ImGui.SetCursorScreenPos(min);
            ImGui.Dummy(new Vector2(width, height));
        }

        if (view.ShowFinish)
        {
            Span<int> ids = [0, 1];
            Span<bool> reach = [view.PullOutHeld.Length == 0, true];
            var min = ImGui.GetCursorScreenPos();
            list.AddText(new Vector2(min.X, MathF.Round(min.Y + (height - line) * 0.5f)), Theme.U32(Theme.Faint), FinishLabel);
            var labelWidth = ImGui.CalcTextSize(FinishLabel).X + 12f * S;
            var lit = view.PullOut ? 1 : 0;
            var (clicked, hovered) = DrawPills("finish", min, labelWidth, FinishNames, ids, lit, view.MayFinish, reach, lit, FinishAt, out var barFrom);
            if (hovered >= 0)
                Ui.Tooltip(hovered == 1 ? PullOutTip : view.PullOutHeld.Length > 0 ? view.PullOutHeld : InsideTip);
            if (clicked >= 0 && clicked != lit)
                view.PickFinish?.Invoke(clicked == 1);

            // The aim folds into the same row: one small chip between the label and the bar, there only with Pull out.
            if (view.PullOut)
                DrawAim(list, new Vector2(min.X + labelWidth, min.Y), barFrom - 6f * S, height);

            GuideMarks.Rect("menu-finish", min, min + new Vector2(width, height));
            ImGui.SetCursorScreenPos(min);
            ImGui.Dummy(new Vector2(width, height));
        }

        var hereOnly = view.SocketsHereOnly ? SocketsHereOnlyWords
            : view.FinishHereOnly && (view.PullOut || view.SocketPicked == 2) ? FinishHereOnlyWords : string.Empty;
        if (hereOnly.Length > 0)
        {
            var words = Ui.Fit(hereOnly, width);
            var at = ImGui.GetCursorScreenPos() + new Vector2(width - ImGui.CalcTextSize(words).X, 2f * S);
            list.AddText(at, Theme.U32(Theme.Faint), words);
            ImGui.Dummy(new Vector2(width, line + 2f * S));
        }

        return true;
    }

    /// <summary> One small bar of choices at the right of a row, the one lit drawn raised. Says which was clicked and which the mouse is on (-1 for none), by their numbers.
    /// Where more than one can be lit, "lits" says which are; those of "shut" are dim, as somebody else has them. </summary>
    private (int Clicked, int Hovered) DrawPills(string id, Vector2 min, float labelWidth, ReadOnlySpan<string> names, ReadOnlySpan<int> ids, int lit, bool enabled, ReadOnlySpan<bool> reach, int used,
        Span<Vector2> at, out float from, ReadOnlySpan<bool> lits = default, ReadOnlySpan<bool> shut = default)
    {
        var width = Width * S;
        var height = ImGui.GetFrameHeight();
        var list = ImGui.GetWindowDrawList();
        var count = ids.Length;
        var each = 0f;
        foreach (var i in ids)
            each = MathF.Max(each, ImGui.CalcTextSize(names[i]).X);
        each = MathF.Floor(Math.Clamp(each + (count > 2 ? 22f : 30f) * S, (count > 2 ? 60f : 76f) * S, (width - labelWidth) / MathF.Max(count, 1)));

        var barMin = new Vector2(min.X + width - each * count, min.Y);
        from = barMin.X;
        var strength = enabled ? 1f : 0.45f;
        list.AddRectFilled(barMin, barMin + new Vector2(each * count, height), Theme.U32(Theme.Card, strength), height * 0.5f);

        var inset = 2f * S;
        var (clicked, over) = (-1, -1);
        ImGui.PushID(id);
        for (var k = 0; k < count; k++)
        {
            var i = ids[k];
            var start = new Vector2(barMin.X + each * k, barMin.Y);
            at[i] = start + new Vector2(each, height) * 0.5f;
            ImGui.SetCursorScreenPos(start);
            ImGui.PushID(i);
            if (ImGui.InvisibleButton("pill", new Vector2(each, height)) && enabled)
                clicked = i;
            ImGui.PopID();
            var hovered = enabled && ImGui.IsItemHovered();
            if (hovered)
                over = i;

            var on = lit == i || (i < lits.Length && lits[i]);
            var closed = i < shut.Length && shut[i];
            var near = !closed && (reach[i] || used == i);
            var boxMin = start + new Vector2(inset);
            var boxMax = start + new Vector2(each - inset, height - inset);
            var boxRounding = (height - inset * 2f) * 0.5f;
            if (on)
            {
                list.AddRectFilled(boxMin, boxMax, Theme.U32(Theme.Raised, strength), boxRounding);
                list.AddRect(boxMin, boxMax, Theme.U32(Theme.Pink, (closed ? 0.35f : 0.85f) * strength), boxRounding, ImDrawFlags.None, 1.2f * S);
                if (enabled && !closed)
                    Ui.Glow(list, boxMin, boxMax, boxRounding, Theme.Pink, 0.6f, 2);
            }
            else if (hovered && !closed)
            {
                list.AddRectFilled(boxMin, boxMax, Theme.U32(Theme.RaisedHover, 0.5f), boxRounding);
            }

            var name = Ui.Fit(names[i], each - 12f * S);
            var size = ImGui.CalcTextSize(name);
            var ink = closed ? Theme.Faint : on ? Theme.Text : near ? Theme.Muted : Theme.Faint;
            list.AddText(new Vector2(MathF.Round(start.X + (each - size.X) * 0.5f), MathF.Round(start.Y + (height - size.Y) * 0.5f)), Theme.U32(ink, strength * (on || near ? 1f : 0.6f)), name);
        }

        ImGui.PopID();
        return (clicked, over);
    }

    /// <summary> The aim of a pull-out as one chip: a click goes on to the next place in reach, and round to straight ahead. </summary>
    private void DrawAim(ImDrawListPtr list, Vector2 min, float right, float height)
        => AimChip(list, min, right, height, "aim", view.Aim, view.AimReach, view.MayFinish, view.PickAim, ref AimAt, AimTip);

    /// <summary> A pull-out's aim as one chip, at the right of the space it has: which place, which are in reach, whether it may be changed now, what picks the next, where
    /// its middle is for the preview's checks, and what its tip says. </summary>
    private void AimChip(ImDrawListPtr list, Vector2 min, float right, float height, string id, int picked, ReadOnlySpan<bool> reach, bool may, Action<int>? pick, ref Vector2 middle, string tip)
    {
        var aim = Math.Clamp(picked, 0, reach.Length - 1);
        var name = Intimate.IntimateBridge.AimNames[aim];
        var inReach = reach[aim];
        var icon = ImGui.GetTextLineHeight() * 0.8f;
        var wide = MathF.Min(right - min.X, icon + ImGui.CalcTextSize(name).X + 20f * S);
        if (wide < icon + 14f * S)
            return;

        var from = new Vector2(right - wide, min.Y + 2f * S);
        var to = new Vector2(right, min.Y + height - 2f * S);
        middle = (from + to) * 0.5f;
        ImGui.SetCursorScreenPos(from);
        var clicked = ImGui.InvisibleButton(id, to - from) && may;
        var hovered = ImGui.IsItemHovered();
        var strength = may ? 1f : 0.45f;
        var rounding = (to.Y - from.Y) * 0.5f;
        list.AddRectFilled(from, to, Theme.U32(hovered && may ? Theme.RaisedHover : Theme.Card, strength), rounding);
        list.AddRect(from, to, Theme.U32(Theme.Line, strength), rounding, ImDrawFlags.None, S);
        var ink = inReach ? Theme.Text : Theme.Faint;
        Ui.IconAt(list, FontAwesomeIcon.Crosshairs, new Vector2(from.X + 9f * S + icon * 0.5f, (from.Y + to.Y) * 0.5f), Theme.U32(inReach ? Theme.Pink : Theme.Faint, strength), 0.8f);
        var words = Ui.Fit(name, wide - icon - 16f * S);
        list.AddText(new Vector2(MathF.Round(from.X + 13f * S + icon), MathF.Round((from.Y + to.Y - ImGui.GetTextLineHeight()) * 0.5f)), Theme.U32(ink, strength), words);
        if (hovered)
            Ui.Tooltip(inReach ? tip : AimFarTip);

        if (!clicked)
            return;

        for (var step = 1; step <= reach.Length; step++)
        {
            var next = (aim + step) % reach.Length;
            if (!reach[next])
                continue;

            if (next != aim)
                pick?.Invoke(next);
            return;
        }
    }

    /// <summary> The first of somebody's names: "Mira" of "Mira Sol". </summary>
    private static string FirstName(string name)
    {
        var cut = name.IndexOf(' ', StringComparison.Ordinal);
        return cut > 0 ? name[..cut] : name;
    }
}
