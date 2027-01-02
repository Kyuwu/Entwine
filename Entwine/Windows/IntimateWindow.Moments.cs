using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The menu that shows what a moment of the round needs, with everything at one place for the whole round: the pace, the button, under it who is where (or, for a moment, where a pull-out lands), and three switches. </summary>
internal sealed partial class IntimateWindow
{
    /// <summary> How wide its contents are, and how high its button is, before scaling. </summary>
    private const float SlimWidth = 286f, ActHigh = 38f;

    /// <summary> How full the button is by the end of the lead-up: the pulses fill the rest. </summary>
    internal const float LeadFull = 0.26f;

    /// <summary> How far apart the points are that the liquid and its outline are drawn by, in pixels. </summary>
    private const float Slice = 2f;

    /// <summary> For the offline preview's checks: where things were drawn last, zero while they do not show. </summary>
    internal readonly Vector2[] PaceAt = new Vector2[IntimateView.Paces], PlaceAt = new Vector2[MostPlaces], AimsAt = new Vector2[5];
    internal Vector2 ActAt, PullAt, DropAt, TakeOutAt, HereAt, FriendHereAt, BackAt;
    internal string NoteShown = string.Empty, ActShown = string.Empty;

    /// <summary> For the preview's checks: who each place said is there when it was drawn last; null for a place that did not show. </summary>
    internal readonly string?[] WhoShown = new string?[MostPlaces];

    private const int MostPlaces = 4, MouthPlace = 2, OutsidePlace = 3;
    private static readonly string[] PlaceNames = ["Vagina", "Anus", "Mouth", "Outside"];

    /// <summary> The place that was clicked and shows what can be done there; -1 for none. </summary>
    private int placeOpen = -1;
    private float liquid;

    // What has shown once in a round keeps its place until the round is over: only then does nothing move.
    private readonly string[] keptNames = new string[IntimateView.Sockets];
    private bool pullKept, cumKept, pushKept, friendsKept, ownKept, mouthKept;
    private int rowsKept;
    private double drawnAt = double.MinValue;
    private float grown, syncTurn;
    private IntimateStage actStage;
    private double actSince = double.MinValue;

    /// <summary> How full the button is this long into a stage, 0 to 1: a little by the lead-up, the rest by the pulses, each by its strength, and empty again by the time Again is ready. </summary>
    internal static float LiquidAt(IntimateStage stage, float time, float length)
    {
        var part = length > 0f ? Math.Clamp(time / length, 0f, 1f) : 1f;
        switch (stage)
        {
            case IntimateStage.BuildUp:
                return LeadFull * MathF.Pow(part, 1.6f);
            case IntimateStage.After:
                return 1f - part * part * (3f - 2f * part);
            case IntimateStage.Climax:
                var (come, all) = (0f, 0f);
                for (var k = 0; k < Climax.Pulses; k++)
                {
                    all += Climax.PulseStrengths[k];
                    if (time > Climax.PulseAt[k])
                        come += Climax.PulseStrengths[k] * (1f - MathF.Exp((Climax.PulseAt[k] - time) * 6f));
                }

                return LeadFull + (1f - LeadFull) * come / all;
            default:
                return 0f;
        }
    }

    /// <summary> The heart of the lead-up: how hard it beats right now, 0 to 1. It goes from calm to racing, by the stage's own time, so it is the same on both screens. </summary>
    internal static float HeartAt(float time, float length)
    {
        if (length <= 0f || time < 0f)
            return 0f;

        const float calm = 1.1f, racing = 3.4f;
        var part = Math.Clamp(time / length, 0f, 1f);
        var beats = calm * time + (racing - calm) * time * time / (2f * length);
        return MathF.Exp(-5f * (beats - MathF.Floor(beats))) * (0.45f + 0.55f * part);
    }

    /// <summary> How hard the pulses so far still shake it this long into the climax. </summary>
    private static float ShakeAt(float time)
    {
        var shake = 0f;
        for (var k = 0; k < Climax.Pulses && time >= Climax.PulseAt[k]; k++)
            shake += Climax.PulseStrengths[k] * MathF.Exp((Climax.PulseAt[k] - time) * 5f);
        return shake;
    }

    /// <summary> How far the lead-up is, 0 to 1. </summary>
    private float LeadPart => view.StageLength > 0f ? Math.Clamp(StageTime / view.StageLength, 0f, 1f) : 1f;

    private void DrawMoments()
    {
        SoundsAt = StayAt = ShotAt = SyncAt = LineUpAt = FoldAt = CumAt = PushOutAt = EndAt = SlowerAt = FasterAt = AimAt = PullAt = DropAt = BackAt = TakeOutAt = HereAt = FriendHereAt = Vector2.Zero;
        FriendDepthFrom = FriendDepthTo = Vector2.Zero;
        Array.Clear(PaceAt);
        Array.Clear(PlaceAt);
        Array.Clear(AimsAt);
        Array.Fill(FullShown, -1f);
        RoleShown = ToolsWhyShown = string.Empty;
        NudgesShown = false;

        var now = ImGui.GetTime();
        if (view.Stage != actStage)
            (actStage, actSince, placeOpen) = (view.Stage, now, -1);

        if (now - drawnAt > 1.0)
        {
            (pullKept, cumKept, pushKept, friendsKept, ownKept, mouthKept, rowsKept, placeOpen, grown) = (false, false, false, false, false, false, 0, -1, 0f);
            Array.Fill(keptNames, string.Empty);
            Array.Clear(poured);
        }

        drawnAt = now;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        var width = SlimWidth * S;
        SlimHeader(width);
        SlimPace(width);
        SlimAct(width, now - actSince >= Settle);
        SlimLower(width);
        ImGui.PopStyleVar();
        FormAt = MiddleAt = ActAt;
    }

    /// <summary> Keeps the room of what was drawn at the cursor, and a gap under it. </summary>
    private static void Took(Vector2 min, float width, float height, float gap)
    {
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height + gap));
    }

    private static void Rule(float width)
    {
        var at = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(at, at + new Vector2(width, 0f), Theme.U32(Theme.Line, 0.55f));
        ImGui.Dummy(new Vector2(width, 8f * S));
    }

    // ---- who with, and the cross ----

    private void SlimHeader(float width)
    {
        var (min, line, list) = (ImGui.GetCursorScreenPos(), ImGui.GetTextLineHeight(), ImGui.GetWindowDrawList());
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 2f * S));
        var frame = ImGui.GetFrameHeight();
        var asks = EndAsks(ImGui.GetTime());
        var dot = view.Solo || view.Lingers ? 0f : 12f * S;
        if (dot > 0f)
            list.AddCircleFilled(new Vector2(min.X + 4f * S, min.Y + frame * 0.5f), 3f * S, Theme.U32(asks ? Theme.Bad : view.InStep ? Theme.Good : Theme.Faint), 12);
        NoteShown = asks ? string.Empty : SlimNote();
        // The shot, and a little more room before the cross; with a pair the pause sign before them.
        var turn = TurnWide(frame);
        var buttons = frame * 2f + 3f * S + turn + (view.MayPause ? frame + 6f * S : 0f);
        var free = width - buttons - dot - 6f * S;
        NameShown = Ui.Fit(asks ? view.Solo ? EndSureSolo : EndSure : WithWhom, NoteShown.Length > 0 ? MathF.Min(free, 96f * S) : free);
        PaceShown = PaceWords;
        list.AddText(new Vector2(min.X + dot, MathF.Round(min.Y + (frame - line) * 0.5f)), Theme.U32(asks ? Theme.Bad : view.Lingers ? Theme.Muted : Theme.Text), NameShown);
        if (NoteShown.Length > 0)
        {
            var after = dot + ImGui.CalcTextSize(NameShown).X + 9f * S;
            list.AddText(new Vector2(MathF.Round(min.X + after), MathF.Round(min.Y + (frame - line) * 0.5f)), Theme.U32(Theme.Faint), Ui.Fit(NoteShown, width - buttons - after - 6f * S));
        }

        ImGui.Dummy(new Vector2(width - buttons - 4f * S, frame));
        if (ImGui.IsItemHovered())
            Ui.Tooltip(NoteShown.Length > 0 ? NoteShown : PaceShown + ".");
        DrawPause(new Vector2(min.X + width - buttons, min.Y));
        ImGui.SetCursorScreenPos(new Vector2(min.X + width - frame * 2f - 3f * S - turn, min.Y));
        DrawShot("shot");
        DrawTurn(new Vector2(min.X + width - frame - turn, min.Y), frame);
        ImGui.SetCursorScreenPos(new Vector2(min.X + width - frame, min.Y));
        DrawEnd("end");
        ImGui.PopStyleVar();
        HeaderRect = (min, min + new Vector2(width, frame));
        Took(min, width, frame, 7f * S);
    }

    // ---- the pace ----

    /// <summary> The bar is the control: a click on a step goes there, and with the mouse on it the steps up to there show and are named. </summary>
    private void SlimPace(float width)
    {
        var (min, line, list) = (ImGui.GetCursorScreenPos(), ImGui.GetTextLineHeight(), ImGui.GetWindowDrawList());
        var room = MathF.Max(ImGui.CalcTextSize(IntimatePace.Labels[0]).X, ImGui.CalcTextSize("Closer").X) + 12f * S;
        var (bar, gap, high) = (width - room, 4f * S, 8f * S);
        var each = (bar - gap * (IntimateView.Paces - 1)) / IntimateView.Paces;
        var top = MathF.Round(min.Y + (line - high) * 0.5f + 1f * S);
        var going = view.Stage == IntimateStage.Going && !view.Lingers;
        var over = -1;
        for (var i = 0; i < IntimateView.Paces; i++)
        {
            var from = new Vector2(min.X + i * (each + gap), min.Y - 3f * S);
            var size = new Vector2(each + gap, line + 6f * S);
            PaceAt[i] = new Vector2(from.X + each * 0.5f, top + high * 0.5f);
            if (!going)
                continue;

            ImGui.SetCursorScreenPos(from);
            ImGui.PushID(i);
            var clicked = ImGui.InvisibleButton("pace", size);
            ImGui.PopID();
            if (ImGui.IsItemHovered())
                over = i;
            if (!clicked)
                continue;

            for (var k = view.Pace; k < i; k++)
                view.Faster?.Invoke();
            for (var k = view.Pace; k > i; k--)
                view.Slower?.Invoke();
        }

        if (view.Stage is IntimateStage.BuildUp or IntimateStage.Climax)
            RisingSteps(list, new Vector2(min.X, top), each, high, gap);
        else
            DrawSteps(list, new Vector2(min.X, top), bar, high, gap, 3);
        for (var i = 0; i <= over; i++)
        {
            var from = new Vector2(MathF.Round(min.X + i * (each + gap)), top);
            list.AddRect(from, from + new Vector2(MathF.Round(each), high), Theme.U32(Theme.Text, 0.55f), high * 0.5f, ImDrawFlags.None, S);
        }

        var word = over >= 0 ? IntimatePace.Labels[over]
            : view.Stage == IntimateStage.BuildUp ? LeadPart < 0.6f ? "Closer" : "Almost"
            : view.Stage == IntimateStage.Climax ? "Now"
            : view.Stage == IntimateStage.After ? string.Empty : PaceName;
        list.AddText(new Vector2(MathF.Round(min.X + width - ImGui.CalcTextSize(word).X), min.Y), Theme.U32(over >= 0 ? Theme.Muted : Theme.Text), word);
        GuideMarks.Rect("menu-pace", min, min + new Vector2(width, line));
        Took(min, width, line, 10f * S);
    }

    /// <summary> The lead-up in the bar: from the pace it began at to the very end, where the climax is, with the beat on its tip. </summary>
    private void RisingSteps(ImDrawListPtr list, Vector2 min, float each, float high, float gap)
    {
        var come = view.Stage == IntimateStage.Climax;
        var beat = come ? MathF.Min(ShakeAt(StageTime), 1f) : HeartAt(StageTime, view.StageLength);
        var from = Math.Clamp(view.Pace, 0, IntimateView.Paces - 1) + 1f;
        shownSteps = come ? IntimateView.Paces : from + (IntimateView.Paces - from) * LeadPart;
        for (var i = 0; i < IntimateView.Paces; i++)
        {
            var at = new Vector2(MathF.Round(min.X + i * (each + gap)), min.Y);
            list.AddRectFilled(at, at + new Vector2(MathF.Round(each), high), Theme.U32(Theme.Raised), high * 0.5f);
            var fill = Math.Clamp(shownSteps - i, 0f, 1f);
            if (fill <= 0f)
                continue;

            var colour = Theme.Blend(1f - i / (float)(IntimateView.Paces - 1));
            var to = at + new Vector2(MathF.Max(high, MathF.Round(each) * fill), high);
            list.AddRectFilled(at, to, Theme.U32(Vector4.Lerp(colour, Vector4.One, 0.35f * beat)), high * 0.5f);
            if (shownSteps - i <= 1f)
                Ui.Glow(list, at, to, high * 0.5f, colour, 0.5f + 0.5f * beat, 4);
        }
    }

    // ---- the one button ----

    /// <summary> Climax and Pull out both begin the lead-up. </summary>
    private bool MayPull => view.ShowFinish || view.ShowFriend && view.FriendCums && (view.FriendIn[0] || view.FriendIn[1] || view.FriendIn[2]);

    /// <summary> It ends pulled out, as was pressed. </summary>
    private bool Pulls => view.ShowFinish && view.PullOut || view.ShowFriend && view.FriendCums && view.FriendPullOut;

    private void SlimAct(float width, bool calm)
    {
        var (min, height, gap) = (ImGui.GetCursorScreenPos(), MathF.Round(ActHigh * S), 8f * S);
        var stage = view.Stage;
        var cum = view.Cum;
        pullKept |= MayPull;
        cumKept |= cum.Shows && !view.Solo;
        pushKept |= cum.Holds || cum.MayPushOut;
        var room = width - ((cumKept ? 1 : 0) + (pushKept ? 1 : 0)) * (height + gap);

        // Once pressed the button takes the whole row, and gives it back when it goes on: nothing under it moves for that.
        var full = !pullKept || stage != IntimateStage.Going;
        var dt = Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f);
        grown = full ? MathF.Min(1f, grown + dt * 5f) : MathF.Max(0f, grown - dt * 5f);
        var part = grown * grown * (3f - 2f * grown);
        var least = MathF.Round((room - gap) * 0.6f);
        var wide = MathF.Round(least + (room - least) * (pullKept ? part : 1f));
        var (word, may, tip) = stage switch
        {
            IntimateStage.Going when view.Lingers => ("Start", view.MayStart, view.MayStart ? StartTip : StartNotTip),
            IntimateStage.Going => ("Climax", view.MayClimax, !view.MayClimax ? "In a moment." : MayPull && view.PullOutHeld.Length > 0 ? view.PullOutHeld : MayPull ? "The lead-up begins, and it ends inside." : "The lead-up begins."),
            IntimateStage.BuildUp => ("Hold back", view.MaySlower, "Not yet: back to a slower pace."),
            IntimateStage.Climax => (PaceName, false, string.Empty),
            _ => view.MayAgain ? ("Again", true, "Goes on, slowly at first.") : (IntimatePace.Resting, false, string.Empty),
        };

        if (pullKept && part < 1f)
        {
            // It stays where it is, and the button goes over it.
            var from = new Vector2(min.X + least + gap, min.Y);
            var size = new Vector2(room - least - gap, height);
            var ready = stage == IntimateStage.Going && part <= 0f;
            var can = ready && MayPull && view.MayClimax;
            var pull = default(BarState);
            if (ready)
            {
                PullAt = from + size * 0.5f;
                ImGui.SetCursorScreenPos(from);
                pull = Bar("pull", size, can);
                if (pull.Hovered)
                    Ui.Tooltip(MayPull ? "The lead-up begins, and it comes out just before the climax." : "Nothing is in right now.");
            }

            ImGui.PushClipRect(new Vector2(min.X + wide + gap * part, min.Y), min + new Vector2(room, height), true);
            DrawBar(ImGui.GetWindowDrawList(), from, size, height * 0.5f, pull, view.FinishSettled, can);
            Centred("Pull out", from + size * 0.5f, Theme.U32(Theme.Text, (can ? 1f : 0.45f) * (1f - part)));
            ImGui.PopClipRect();
            if (pull.Clicked && calm)
                Begin(pull: true);
        }

        ActShown = word;
        ActAt = min + new Vector2(wide, height) * 0.5f;
        ImGui.SetCursorScreenPos(min);
        var press = Bar("act", new Vector2(wide, height), may);
        if (press.Hovered && tip.Length > 0)
            Ui.Tooltip(tip);
        DrawLiquid(min, new Vector2(wide, height), word, may, press);
        if (press.Clicked && calm)
        {
            if (view.Lingers)
                view.Start?.Invoke();
            else if (stage == IntimateStage.Going)
                Begin(pull: false);
            else if (stage == IntimateStage.BuildUp)
                view.Slower?.Invoke();
            else
                view.Again?.Invoke();
        }

        if (cumKept)
            SlimCum(new Vector2(min.X + room + gap, min.Y), height, calm);
        if (pushKept)
            SlimPush(new Vector2(min.X + width - height, min.Y), height, calm);
        GuideMarks.Rect("menu-climax", min, min + new Vector2(width, height));
        Took(min, width, height, 11f * S);
    }

    /// <summary> The round drop beside the button: just the user, right now, with no lead-up. </summary>
    private void SlimCum(Vector2 min, float size, bool calm)
    {
        var cum = view.Cum;
        var own = cum.Shows && !view.Solo;
        if (SlimRound("drop", min, size, FontAwesomeIcon.Tint, cum.Coming, own && cum.MayCum, cum.Coming ? "Coming now." : !own ? "Not right now." : cum.WhyNot.Length > 0 && !cum.MayCum ? cum.WhyNot : "Cum. " + CumView.Tip, out DropAt) && calm)
            cum.Cum?.Invoke();
        CumAt = DropAt;
    }

    /// <summary> Push out, at the end of the row for a whole round with a body that can hold something: lit while it goes out, dim while there is nothing to let out. </summary>
    private void SlimPush(Vector2 min, float size, bool calm)
    {
        var cum = view.Cum;
        var goes = view.OwnHolds[0].Is == HeldIs.Pushed || view.OwnHolds[1].Is == HeldIs.Pushed;
        if (SlimRound("push-out", min, size, FontAwesomeIcon.AngleDoubleDown, goes, cum.MayPushOut, cum.MayPushOut ? PushOutTip : cum.PushNot.Length > 0 ? cum.PushNot : "Nothing to push out.", out PushOutAt) && calm)
            cum.PushOut?.Invoke();
    }

    /// <summary> A round button beside the big one with only a sign on it. True when it was pressed. </summary>
    private static bool SlimRound(string id, Vector2 min, float size, FontAwesomeIcon icon, bool lit, bool may, string tip, out Vector2 middle)
    {
        middle = min + new Vector2(size * 0.5f);
        ImGui.SetCursorScreenPos(min);
        var press = Bar(id, new Vector2(size), may);
        var list = ImGui.GetWindowDrawList();
        DrawBar(list, min, new Vector2(size), size * 0.5f, press, lit, may);
        Ui.IconAt(list, icon, middle, Theme.U32(lit ? Theme.Pink : press.Hovered && may ? Theme.Text : Theme.Muted, may || lit ? 1f : 0.4f));
        if (press.Hovered)
            Ui.Tooltip(tip);
        return press.Clicked;
    }

    private void Begin(bool pull)
    {
        if (view.ShowFinish && view.PullOut != pull)
            view.PickFinish?.Invoke(pull);
        if (view.ShowFriend && view.FriendCums && view.FriendPullOut != pull)
            view.PickFriendFinish?.Invoke(pull);
        view.Climax?.Invoke();
    }

    private static void Centred(string word, Vector2 middle, uint ink)
    {
        var size = ImGui.CalcTextSize(word);
        ImGui.GetWindowDrawList().AddText(new Vector2(MathF.Round(middle.X - size.X * 0.5f), MathF.Round(middle.Y - size.Y * 0.5f)), ink, word);
    }

    /// <summary> The button with what is in it: each pulse swells through it from the left end to the right and leaves it fuller; afterwards it goes back out at the left end, where it came in. </summary>
    private void DrawLiquid(Vector2 min, Vector2 size, string word, bool may, BarState press)
    {
        var list = ImGui.GetWindowDrawList();
        var (stage, time, radius) = (view.Stage, StageTime, size.Y * 0.5f);
        var want = stage == IntimateStage.Going ? view.Solo ? LeadFull * Math.Clamp(view.Ring, 0f, 1f) : 0f : LiquidAt(stage, time, view.StageLength);
        if (stage == IntimateStage.BuildUp && view.Solo)
            want = MathF.Max(want, LeadFull * Math.Clamp(view.Ring, 0f, 1f));
        var dt = Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f);
        liquid = float.IsFinite(liquid) && stage != IntimateStage.Climax ? liquid + (want - liquid) * (1f - MathF.Exp(-dt * 9f)) : want;

        // Where the swellings are now, and how hard the last pulse still shakes it.
        Span<Vector2> waves = stackalloc Vector2[2];
        var (count, shake) = (0, stage == IntimateStage.Climax ? ShakeAt(time) : 0f);
        for (var k = 0; stage == IntimateStage.Climax && k < Climax.Pulses; k++)
        {
            var since = time - Climax.PulseAt[k];
            if (since < 0f)
                continue;
            if (since < Climax.PulseFor && count < waves.Length)
                waves[count++] = new Vector2(min.X + size.X * (1.35f * since / Climax.PulseFor - 0.25f), Climax.PulseStrengths[k]);
        }

        // The lead-up: its heart, and the ring that goes out as it was pressed and with every beat near the end.
        var lead = stage == IntimateStage.BuildUp;
        var beat = lead ? HeartAt(time, view.StageLength) : 0f;
        if (lead)
        {
            shake = beat;
            Ripple(list, min, size, time / 0.55f, 1f);
            if (LeadPart > 0.6f)
                Ripple(list, min, size, 1f - MathF.Min(1f, beat / (0.45f + 0.55f * LeadPart)), 0.5f);
        }

        var lit = stage is IntimateStage.Going or IntimateStage.BuildUp or IntimateStage.Climax;
        var ground = Vector4.Lerp(Theme.Raised, Theme.PinkDeep, press.Held ? 0.55f : press.Hovered && may ? 0.32f : lit ? 0.18f : 0f);
        if (lead)
            ground = Vector4.Lerp(ground, Theme.PinkDeep, 0.25f * LeadPart + 0.3f * beat + 0.5f * MathF.Max(0f, 1f - time / 0.35f));
        list.AddRectFilled(min, min + size, Theme.U32(ground), radius);
        var full = liquid > 0.004f;
        var front = min.X + size.X * liquid + (lead ? 9f * S * beat : stage == IntimateStage.After ? 2.5f * S * MathF.Sin(time * 2.6f) * MathF.Min(1f, liquid * 5f) : 0f);
        Pour(list, min, size, radius, full, front, liquid < 0.995f, shake, waves[..count], SwellOut, ground);

        // Its edge goes out with each swelling.
        var edge = Theme.U32(lit || full ? Theme.Pink : Theme.Line, may || full || stage == IntimateStage.Climax ? 1f : 0.55f);
        var thick = ((full ? 2f : 1.5f) + 1.5f * MathF.Min(shake, 1f)) * S;
        Outline(list, min, size, radius, edge, thick, waves[..count], SwellOut);

        if ((lead || stage == IntimateStage.Climax) && shake > 0.02f)
            Ui.Glow(list, min, min + size, radius, Theme.Pink, MathF.Min(shake, 1f), lead ? 2 + (int)(2f * LeadPart) : 3);

        // The word is dark where the liquid is behind it.
        var middle = min + size * 0.5f;
        if (lead)
        {
            middle.X += 9f * S;
            Ui.IconAt(list, FontAwesomeIcon.Heart, new Vector2(middle.X - ImGui.CalcTextSize(word).X * 0.5f - 13f * S, middle.Y), Theme.U32(Vector4.Lerp(Theme.Pink, Theme.PinkBright, beat)), 0.85f + 0.4f * beat);
        }

        Centred(word, middle, Theme.U32(Theme.Text, may || stage == IntimateStage.Climax ? 1f : 0.6f));
        if (!full)
            return;

        ImGui.PushClipRect(min, new Vector2(front + 6f * S, min.Y + size.Y), true);
        Centred(word, middle, Theme.U32(Theme.Window with { W = 1f }));
        ImGui.PopClipRect();
    }

    /// <summary> How far a swelling pushes the edge out, in pixels: of the one button, and of a place, which has others right beside it. </summary>
    private const float SwellOut = 5f, SwellOutPlace = 2.5f;

    /// <summary> What is in a button, from its left end to "front", with a round front that has an edge while there is room before it. The swellings light it up and push the button's ground out with it. </summary>
    private static void Pour(ImDrawListPtr list, Vector2 min, Vector2 size, float radius, bool full, float front, bool room, float shake, ReadOnlySpan<Vector2> waves, float push, Vector4 ground)
    {
        if (!full && waves.IsEmpty)
            return;

        var (cream, light) = (Vector4.Lerp(Theme.PinkBright, Theme.Text, 0.62f), Vector4.Lerp(Theme.PinkBright, Vector4.One, 0.92f));
        var dark = cream with { X = cream.X * 0.9f, Y = cream.Y * 0.8f, Z = cream.Z * 0.72f };
        var (wide, fine) = (MathF.Max(1f, Slice * S), MathF.Max(0.5f, 0.5f * S));
        var (tall, reach) = (size.Y * 0.5f, 7f * S * (1f + 0.6f * shake));
        var step = wide;
        for (var x = min.X; x < min.X + size.X; x += step)
        {
            // The small corners of a place need finer slices than the button's round ends, which have a thicker edge over them.
            step = radius < tall && (x < min.X + radius || x + wide > min.X + size.X - radius) ? fine : wide;
            var to = MathF.Min(x + step, min.X + size.X);
            var at = (x + to) * 0.5f;
            var end = MathF.Max(0f, MathF.Max(min.X + radius - at, at - (min.X + size.X - radius)));
            var (swell, shine) = Swell(waves, at, push);
            var half = tall - radius + MathF.Sqrt(MathF.Max(0f, radius * radius - end * end)) + (end > 0f ? 0f : swell);
            var (low, high) = (min.Y + tall - half, min.Y + tall + half);
            if (swell > 0.2f && end <= 0f)
                list.AddRectFilled(new Vector2(x, low), new Vector2(to, high), Theme.U32(ground));

            if (!full)
                continue;

            if (at > front)
            {
                // The front is round: in the middle it is ahead of the edges.
                var ahead = (at - front) / reach;
                if (ahead >= 1f)
                    continue;
                var cut = MathF.Asin(ahead) / MathF.PI * size.Y;
                (low, high) = (MathF.Max(low, min.Y + cut), MathF.Min(high, min.Y + size.Y - cut));
            }

            if (high - low < 0.5f)
                continue;
            var tone = Theme.U32(Vector4.Lerp(cream, light, shine));
            var foot = Theme.U32(Vector4.Lerp(dark, light, shine));
            list.AddRectFilledMultiColor(new Vector2(x, low), new Vector2(to, high), tone, tone, foot, foot);
        }

        if (!full || !room)
            return;

        // The edge of the liquid as one smooth line over the slices.
        for (var k = 0; k <= 16; k++)
        {
            var part = k / 16f;
            var x = front + reach * MathF.Sin(part * MathF.PI);
            var y = min.Y + size.Y * part;
            var end = MathF.Max(0f, MathF.Max(min.X + radius - x, x - (min.X + size.X - radius)));
            if (MathF.Abs(y - min.Y - tall) <= tall - radius + MathF.Sqrt(MathF.Max(0f, radius * radius - end * end)) + 0.5f)
                list.PathLineTo(new Vector2(x, y));
        }

        list.PathStroke(Theme.U32(light), ImDrawFlags.None, 2.4f * S);
    }

    /// <summary> The edge of a button, pushed out where a swelling is. </summary>
    private static void Outline(ImDrawListPtr list, Vector2 min, Vector2 size, float radius, uint ink, float thick, ReadOnlySpan<Vector2> waves, float push)
    {
        if (waves.IsEmpty)
        {
            list.AddRect(min, min + size, ink, radius, ImDrawFlags.None, thick);
            return;
        }

        var (max, step, turn) = (min + size, MathF.Max(1f, Slice * S), MathF.PI * 0.5f);
        for (var x = min.X + radius + step; x < max.X - radius - step; x += step * 1.5f)
            list.PathLineTo(new Vector2(x, min.Y - Swell(waves, x, push).Out));
        if (radius >= size.Y * 0.5f)
        {
            list.PathArcTo(new Vector2(max.X - radius, min.Y + radius), radius, -turn, turn, 14);
        }
        else
        {
            list.PathArcTo(new Vector2(max.X - radius, min.Y + radius), radius, -turn, 0f, 7);
            list.PathArcTo(new Vector2(max.X - radius, max.Y - radius), radius, 0f, turn, 7);
        }

        for (var x = max.X - radius - step; x > min.X + radius + step; x -= step * 1.5f)
            list.PathLineTo(new Vector2(x, max.Y + Swell(waves, x, push).Out));
        if (radius >= size.Y * 0.5f)
        {
            list.PathArcTo(min + new Vector2(radius), radius, turn, turn * 3f, 14);
        }
        else
        {
            list.PathArcTo(new Vector2(min.X + radius, max.Y - radius), radius, turn, turn * 2f, 7);
            list.PathArcTo(min + new Vector2(radius), radius, turn * 2f, turn * 3f, 7);
        }

        list.PathStroke(ink, ImDrawFlags.Closed, thick);
    }

    /// <summary> A ring that goes out from the button and is gone at 1. </summary>
    private static void Ripple(ImDrawListPtr list, Vector2 min, Vector2 size, float part, float strength)
    {
        if (part is < 0f or >= 1f)
            return;

        var reach = new Vector2(9f * S * (1f - (1f - part) * (1f - part)));
        list.AddRect(min - reach, min + size + reach, Theme.U32(Theme.Pink, strength * (1f - part)), size.Y * 0.5f + reach.X, ImDrawFlags.None, 1.6f * S);
    }

    /// <summary> How far the swellings push the edge out at a point along the button, and how much they light up what is in it. </summary>
    private static (float Out, float Shine) Swell(ReadOnlySpan<Vector2> waves, float x, float most)
    {
        var (push, shine) = (0f, 0f);
        foreach (var wave in waves)
        {
            var off = (x - wave.X) / (26f * S);
            var here = wave.Y * MathF.Exp(-off * off);
            (push, shine) = (push + most * S * here, shine + 0.8f * here);
        }

        return (push, MathF.Min(shine, 1f));
    }

    // ---- where a pull-out lands ----

    /// <summary> In the lead-up of a pull-out, in the room of the places. </summary>
    private void SlimAims(Vector2 min, float width, float high)
    {
        var height = MathF.Min(high, ImGui.GetFrameHeight() + 6f * S);
        min.Y = MathF.Round(min.Y + (high - height) * 0.5f);
        var two = view.ShowFinish && view.PullOut;
        var aim = two ? view.Aim : view.FriendAim;
        var each = width / AimsAt.Length;
        var list = ImGui.GetWindowDrawList();
        for (var i = 0; i < AimsAt.Length; i++)
        {
            var size = new Vector2(each - 4f * S, height);
            var from = new Vector2(min.X + i * each + 2f * S, min.Y);
            AimsAt[i] = from + size * 0.5f;
            var may = !two || view.AimReach[i] && view.MayFinish;
            ImGui.SetCursorScreenPos(from);
            ImGui.PushID(i);
            var press = Bar("aim", size, may);
            ImGui.PopID();
            if (press.Hovered)
                Ui.Tooltip(may ? i == 0 ? "It lands straight ahead." : "It lands there." : view.AimNot[i].Length > 0 ? view.AimNot[i] : "Out of reach as you are now.");
            DrawBar(list, from, size, height * 0.5f, press, i == aim, may);
            Centred(Intimate.IntimateBridge.AimNames[i], AimsAt[i], Theme.U32(Theme.Text, may ? 1f : 0.45f));
            if (!press.Clicked)
                continue;
            if (two)
                view.PickAim?.Invoke(i);
            if (view.ShowFriend && view.FriendCums)
                view.PickFriendAim?.Invoke(i);
        }
    }

    // ---- who is where, or Adjust ----

    private void SlimLower(float width)
    {
        if (Turned)
        {
            // In the room the places have, so nothing moves as it turns.
            Rule(width);
            Array.Clear(WhoShown);
            RecordRows(view.Record!, width, TilesHigh * Math.Max(rowsKept, 1) + 5f * S * Math.Max(rowsKept - 1, 0), RecordAt);
            NudgesShown = false;
            return;
        }

        SlimPlaces(width);
        SlimFoot(width);

        // The arrows open under everything else, so nothing above them moves; they stay open through a climax, dim.
        var line = view.Tools.LineUp;
        // Not while it films: the menu would grow, and maybe into the picture.
        NudgesShown = !view.Solo && line.On && view.Tools.NudgesOpen && view.Record is not { Filming: true };
        if (!NudgesShown)
            return;

        ImGui.Dummy(new Vector2(width, 11f * S));
        Rule(width);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 6f) * S);
        nudges.Draw(line, width);
        ImGui.PopStyleVar();
    }

    /// <summary> What the partner is in, or they are, is on the user's own body, so it is one row with the user's own places that friends go to. </summary>
    private bool OwnPlaces => view.RoleLine.EndsWith("Receiver: you", StringComparison.Ordinal);

    private void SlimPlaces(float width)
    {
        if (view.ShowSockets)
        {
            for (var i = 0; i < keptNames.Length; i++)
                keptNames[i] = view.SocketNames[i];
            ownKept = OwnPlaces;
        }

        // The mouth is there once it is in it, also when that is the only place, and stays for the round as the others do. With the other one's places beside it no more, once it is the other one who takes.
        if (view.InMouth)
        {
            if (ownKept != OwnPlaces)
                Array.Fill(keptNames, string.Empty);
            (mouthKept, ownKept) = (true, OwnPlaces);
        }

        friendsKept |= view.ShowFriend;
        var picks = mouthKept || Array.Exists(keptNames, name => name.Length > 0);
        var pulls = view.Stage == IntimateStage.BuildUp && Pulls;
        var apart = picks && friendsKept && !ownKept;
        Array.Clear(WhoShown);
        rowsKept = Math.Max(rowsKept, apart ? 2 : picks || friendsKept || pulls ? 1 : 0);
        if (rowsKept == 0)
            return;

        Rule(width);
        var min = ImGui.GetCursorScreenPos();
        var one = ImGui.GetTextLineHeight() * 2f + 8f * S;
        var high = one * rowsKept + 5f * S * (rowsKept - 1);
        if (pulls)
        {
            SlimAims(min, width, high);
        }
        else if (placeOpen >= 0 && view.Stage == IntimateStage.Going && PlaceOpened(min, width, one))
        {
            // What was clicked, in the same room.
        }
        else if (apart)
        {
            // The partner's places, then the user's own.
            PlaceRow(min, width, 0, true, false);
            PlaceRow(min + new Vector2(0f, one + 5f * S), width, 1, false, true);
        }
        else
        {
            PlaceRow(min, width, 0, picks, friendsKept);
        }

        Took(min, width, high, 10f * S);
    }

    /// <summary> How an opening's button shows what is held there: how full it is drawn, how full it was last to be, and when its last two swellings began. </summary>
    private struct Poured
    {
        public bool Seen;
        public float Shown, Last;
        public double First, Second;
    }

    /// <summary> The user's vagina and anus, then those of whoever they are with. </summary>
    private readonly Poured[] poured = new Poured[CumHeld.Openings * 2];

    /// <summary> For the preview's checks: how full each of those was drawn last, 0 to 1; -1 for one that did not show. </summary>
    internal readonly float[] FullShown = [-1f, -1f, -1f, -1f];

    /// <summary> More than this at once is a pulse, and swells through the button as through the one above it. As a share of a full one. </summary>
    private const float PulseLeast = 0.003f;

    /// <summary> What is held behind a place, in its button as the climax is in the one above: as full as the bar on Overview says, a swelling with each pulse, and moving while it runs out. Where it ends. </summary>
    private float PourPlace(ImDrawListPtr list, Vector2 min, Vector2 size, int which, in HeldNow now, Vector4 ground, uint edge)
    {
        ref var p = ref poured[which];
        var (time, want) = (ImGui.GetTime(), Math.Clamp(now.Loads / CumHeld.Room, 0f, 1f));
        if (!p.Seen)
            p = new Poured { Seen = true, Shown = want, Last = want, First = double.MinValue, Second = double.MinValue };
        if (want > p.Last + PulseLeast)
            (p.First, p.Second) = (time, p.First);
        p.Last = want;
        p.Shown += (want - p.Shown) * (1f - MathF.Exp(-Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f) * 9f));
        FullShown[which] = p.Shown;

        Span<Vector2> waves = stackalloc Vector2[2];
        var count = 0;
        foreach (var began in (ReadOnlySpan<double>)[p.First, p.Second])
        {
            if (time - began < Climax.PulseFor)
                waves[count++] = new Vector2(min.X + size.X * (1.35f * (float)(time - began) / Climax.PulseFor - 0.25f), 1f);
        }

        var full = p.Shown > 0.004f;
        var shake = time - p.First < 2.0 ? MathF.Exp((float)(p.First - time) * 5f) : 0f;
        var runs = now.Is is HeldIs.Drips or HeldIs.Pushed;
        var front = min.X + size.X * p.Shown + (runs ? 2.5f * S * MathF.Sin((float)(time % 1000.0) * 2.6f) * MathF.Min(1f, p.Shown * 5f) : 0f);
        // Just inside its thin edge, so its corners stay round.
        var inside = new Vector2(S);
        Pour(list, min + inside, size - inside * 2f, 7f * S, full, front, p.Shown < 0.995f, shake, waves[..count], SwellOutPlace, ground);
        if (full || count > 0)
            Outline(list, min, size, 8f * S, edge, (1.5f + shake) * S, waves[..count], SwellOutPlace);
        return full ? front + 6f * S : float.MinValue;
    }

    /// <summary> What a place says of what is held there, under the mouse. </summary>
    private static string HoldsWords(in HeldNow now)
    {
        var does = HeldWords.Does(now);
        return $"In here: {HeldWords.Of(now.Loads)}{(does.Length > 0 ? ", " : string.Empty)}{does}.{(now.Plug ? " The plug is in." : string.Empty)}";
    }

    /// <summary> Which of the partner's row a place is: the vagina, the anus and outside. The mouth is none of them: it shows who is there, and nobody is sent there by it. </summary>
    private static int SocketOf(int place) => place == OutsidePlace ? 2 : place < 2 ? place : -1;

    private void PlaceRow(Vector2 min, float width, int row, bool picks, bool friends)
    {
        Span<int> places = stackalloc int[MostPlaces];
        var count = 0;
        for (var i = 0; i < MostPlaces; i++)
        {
            var socket = SocketOf(i);
            if (picks && (socket >= 0 ? keptNames[socket].Length > 0 : mouthKept) || friends && i < 3 && (view.FriendReach[i] || view.FriendIn[i] || view.FriendTaken[i]))
                places[count++] = i;
        }

        if (count == 0)
            return;

        var (line, list) = (ImGui.GetTextLineHeight(), ImGui.GetWindowDrawList());
        var going = view.Stage == IntimateStage.Going;
        var height = line * 2f + 8f * S;
        var each = width / count;
        // The user's own body, or that of whoever they are with.
        var owns = !picks || ownKept;
        for (var c = 0; c < count; c++)
        {
            var place = places[c];
            var socket = picks ? SocketOf(place) : -1;
            var friend = friends && place < 3 && view.FriendIn[place];
            var taken = friends && place < 3 && view.FriendTaken[place];
            // Pulled out beside the mouth it is outside, as beside any other, where the row has that.
            var mine = socket >= 0 && view.SocketIn == socket || picks && place == MouthPlace && view.InMouth && !(view.SocketIn == 2 && keptNames[2].Length > 0);
            var coming = socket >= 0 && !mine && !view.InMouth && view.SocketPicked == socket;
            var who = mine || taken || coming ? picks && !ownKept ? "You" : ToolsView.FirstName(view.Partner) : friend ? "Friend" : string.Empty;
            // Resting after a climax it can come out, and from there go back in, unless it was pulled out for the climax. All else waits for Again.
            var opens = going || view.Stage == IntimateStage.After && (place == OutsidePlace || view.SocketPicked == 2 && !view.PullOut);
            var mayPick = opens && view.ShowSockets && socket >= 0 && !mine && view.MayPickSocket && view.SocketReach[socket];
            var maySend = going && view.ShowFriend && friends && place < 3 && !friend && !taken && !(mine && place == MouthPlace) && view.FriendReach[place];
            var may = mayPick || going && (friend || maySend);

            var from = new Vector2(min.X + c * each + 2f * S, min.Y);
            var size = new Vector2(each - 4f * S, height);
            var middle = from.X + size.X * 0.5f;
            if (row == 0 || PlaceAt[place] == Vector2.Zero)
                (PlaceAt[place], WhoShown[place]) = (from + size * 0.5f, who);
            ImGui.SetCursorScreenPos(from);
            ImGui.PushID(row * MostPlaces + place);
            var press = Bar("place", size, may);
            ImGui.PopID();
            var used = who.Length > 0;
            var now = place < CumHeld.Openings ? (owns ? view.OwnHolds : view.TheirHolds)[place] : default;
            var ground = press.Hovered && may ? Theme.RaisedHover : Theme.Raised;
            list.AddRectFilled(from, from + size, Theme.U32(ground, used || now.Loads > 0f ? 1f : 0.5f), 8f * S);
            if (used)
                list.AddRect(from, from + size, Theme.U32(Theme.Pink, going ? 0.55f : 0.25f), 8f * S, ImDrawFlags.None, S);
            var wet = place < CumHeld.Openings ? PourPlace(list, from, size, place + (owns ? 0 : CumHeld.Openings), now, ground, Theme.U32(Theme.Pink, 0.7f)) : float.MinValue;
            var holds = now.Loads > 0f ? HoldsWords(now) : string.Empty;
            if (press.Hovered && view.Lingers && !may)
                Ui.Tooltip(holds.Length > 0 ? holds : "Nobody is here.");
            else if (press.Hovered && holds.Length > 0 && !(going || mayPick))
                Ui.Tooltip(holds);
            else if (press.Hovered && (going || mayPick))
                Ui.Tooltip((holds.Length > 0 ? holds + "\n" : string.Empty) + (!going ? place == OutsidePlace ? "Pulls out and rests outside." : "Goes back in here."
                    : friend ? "Your floating friend is here. Click for how deep, or to take it out."
                    : mine || taken ? $"{who} {(who == "You" ? "are" : "is")} here."
                    : mayPick && maySend ? "Click to choose who goes here."
                    : mayPick ? place == OutsidePlace ? "Stays out and slides along the skin." : "Goes over to here."
                    : maySend ? "A floating friend goes in here."
                    : "Out of reach right now."));
            if (press.Clicked)
            {
                if (going && (friend || mayPick && maySend))
                    placeOpen = place;
                else if (mayPick)
                    view.PickSocket?.Invoke(socket);
                else
                    view.PickFriend?.Invoke(place);
            }

            var (nameAt, whoAt) = (used ? new Vector2(middle, from.Y + 4f * S + line * 0.5f) : from + size * 0.5f, new Vector2(middle, from.Y + 4f * S + line * 1.5f));
            var fits = used ? Ui.Fit(who, size.X - 6f * S) : string.Empty;
            var waits = coming ? 0.35f + 0.45f * (0.5f - 0.5f * MathF.Cos((float)ImGui.GetTime() * 5f)) : going ? 1f : 0.6f;
            Centred(PlaceNames[place], nameAt, Theme.U32(used ? Theme.Muted : Theme.Faint, may || used ? 1f : 0.6f));
            if (used)
                Centred(fits, whoAt, Theme.U32(Theme.Pink, waits));
            if (wet <= from.X)
                continue;

            // The words are dark where the liquid is behind them.
            ImGui.PushClipRect(from, new Vector2(wet, from.Y + size.Y), true);
            Centred(PlaceNames[place], nameAt, Theme.U32(Theme.Window with { W = 1f }));
            if (used)
                Centred(fits, whoAt, Theme.U32(Theme.Window with { W = coming ? waits : 1f }));
            ImGui.PopClipRect();
        }

        GuideMarks.Rect(picks ? "menu-into" : "menu-friend", min, min + new Vector2(width, height));
    }

    /// <summary> What can be done at the place that was clicked, in the room of the row: how deep the friend goes there, or who is to go. False once there is nothing to do any more. </summary>
    private bool PlaceOpened(Vector2 min, float width, float height)
    {
        var place = placeOpen;
        var socket = SocketOf(place);
        if (place >= 3 || !view.ShowFriend || !view.FriendIn[place] && (view.FriendTaken[place] || socket >= 0 && view.SocketIn == socket))
        {
            placeOpen = -1;
            return false;
        }

        var (line, list) = (ImGui.GetTextLineHeight(), ImGui.GetWindowDrawList());
        list.AddRectFilled(min, min + new Vector2(width, height), Theme.U32(Theme.Raised, 0.6f), 8f * S);
        BackAt = new Vector2(min.X + 13f * S, min.Y + height * 0.5f);
        ImGui.SetCursorScreenPos(min);
        var back = Bar("place-back", new Vector2(26f * S, height), true);
        Ui.IconAt(list, FontAwesomeIcon.ChevronLeft, BackAt, Theme.U32(back.Hovered ? Theme.Text : Theme.Muted), 0.8f);
        if (back.Hovered)
            Ui.Tooltip("Back to the places.");
        if (back.Clicked)
            placeOpen = -1;

        var (left, room) = (min.X + 30f * S, width - 38f * S);
        var first = MathF.Round(min.Y + 3f * S);
        if (view.FriendIn[place])
        {
            list.AddText(new Vector2(left, first), Theme.U32(Theme.Muted), PlaceNames[place]);
            const string take = "Take out";
            Link("take-out", new Vector2(left + room - ImGui.CalcTextSize(take).X, first), take, true, "It floats round you again.", out TakeOutAt);
            if (linkPressed)
            {
                view.PickFriend?.Invoke(place);
                placeOpen = -1;
            }

            ImGui.SetCursorScreenPos(new Vector2(left, first + line - 1f * S));
            DrawFriendDepth(list, room, line + 6f * S, line, ImGui.CalcTextSize(DepthLabel).X + 6f * S);
            return true;
        }

        // Empty, and there are two who could go.
        list.AddText(new Vector2(left, first), Theme.U32(Theme.Muted), PlaceNames[place]);
        var second = first + line + 2f * S;
        var wide = Link("place-them", new Vector2(left, second), Ui.Fit(ToolsView.FirstName(view.Partner), room * 0.5f), true, "Goes over to here.", out HereAt);
        if (linkPressed && socket >= 0)
        {
            view.PickSocket?.Invoke(socket);
            placeOpen = -1;
        }

        Link("place-friend", new Vector2(left + 22f * S + wide, second), "Friend", true, "A floating friend goes in here.", out FriendHereAt);
        if (linkPressed)
        {
            view.PickFriend?.Invoke(place);
            placeOpen = -1;
        }

        return true;
    }

    // ---- the switches at the bottom ----

    private bool linkPressed;

    /// <summary> A word that can be pressed; <see cref="linkPressed"/> says whether it was. How wide it is. </summary>
    private float Link(string id, Vector2 at, string word, bool lit, string tip, out Vector2 middle, bool may = true)
    {
        var size = ImGui.CalcTextSize(word);
        ImGui.SetCursorScreenPos(at - new Vector2(4f, 3f) * S);
        var press = Bar(id, size + new Vector2(8f, 6f) * S, may);
        (linkPressed, middle) = (press.Clicked, at + size * 0.5f);
        if (press.Hovered && tip.Length > 0)
            Ui.Tooltip(tip);
        ImGui.GetWindowDrawList().AddText(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), Theme.U32(lit ? Theme.Pink : press.Hovered && may ? Theme.Text : Theme.Muted, may ? 1f : 0.45f), word);
        return size.X;
    }

    /// <summary> One of the switches: its sign and its name, lit while it is on, dim while it cannot be pressed, and always at its place. True when it was pressed. </summary>
    private static bool Switch(string id, Vector2 at, float width, FontAwesomeIcon icon, string word, bool lit, bool may, string tip, out Vector2 middle, float turn = 0f)
    {
        var size = new Vector2(width, ImGui.GetFrameHeight());
        middle = at + size * 0.5f;
        ImGui.SetCursorScreenPos(at);
        var press = Bar(id, size, may);
        var list = ImGui.GetWindowDrawList();
        DrawBar(list, at, size, size.Y * 0.5f, press, lit, may);
        var strength = may ? 1f : 0.45f;
        var text = ImGui.CalcTextSize(word).X;
        var sign = 13f * S;
        var x = MathF.Round(middle.X - (sign + 6f * S + text) * 0.5f);
        Ui.IconTurned(list, icon, new Vector2(x + sign * 0.5f, middle.Y), Theme.U32(lit ? Theme.Pink : press.Hovered && may ? Theme.Text : Theme.Muted, strength), 0.85f, turn);
        list.AddText(new Vector2(x + sign + 6f * S, MathF.Round(middle.Y - ImGui.GetTextLineHeight() * 0.5f)), Theme.U32(Theme.Text, strength), word);
        if (press.Hovered && tip.Length > 0)
            Ui.Tooltip(tip);
        return press.Clicked;
    }

    private void SlimFoot(float width)
    {
        var (tools, line) = (view.Tools, view.Tools.LineUp);
        var (min, gap) = (ImGui.GetCursorScreenPos(), 6f * S);
        var going = view.Stage == IntimateStage.Going && !view.Lingers;
        var each = MathF.Floor((width - gap * 2f) / 3f);
        if (!view.Solo)
        {
            // On from the start; while it really keeps the two together its sign turns.
            var turns = tools.SyncKeeps && tools.SyncHolds;
            syncTurn = turns ? (syncTurn + Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f) * 1.9f) % MathF.Tau : syncTurn;
            var why = tools.SyncHolds ? "Sync is on: it keeps the two of you in step." : tools.SyncKeeps ? tools.MaySync ? "Sync is on." : "Sync is on. " + tools.SyncTip : tools.SyncTip.Length > 0 ? tools.SyncTip : ToolsView.SyncWords;
            if (Switch("sync", min, each, FontAwesomeIcon.SyncAlt, "Sync", tools.SyncKeeps && !view.Lingers, going, why, out SyncAt, syncTurn))
                tools.SwitchSync?.Invoke();
            if (Switch("adjust", min + new Vector2(each + gap, 0f), each, FontAwesomeIcon.ArrowsAlt, "Adjust", line.On, going && (line.May || line.On) || view.Lingers && line.On, !line.On ? line.ButtonTip() : !tools.NudgesOpen ? "Adjust is on. Opens its arrows." : line.InAnimation || line.AtReal ? "Shuts the arrows." : "Shuts the arrows. You stay as you are now; Reset puts you back.", out LineUpAt))
                tools.OpenAdjust();
        }

        var cannot = view.StayNote.Length > 0 && !view.Stay;
        if (Switch("stay", new Vector2(min.X + width - each, min.Y), each, view.Stay ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen, "Stay", view.Stay, !cannot && !view.Lingers, cannot ? StayCannotTip + view.StayNote + "." : StayWords, out StayAt))
        {
            view.Stay = !view.Stay;
            view.SetStay?.Invoke(view.Stay);
            view.KeepStay?.Invoke(view.Stay);
        }

        GuideMarks.Rect("menu-stay", new Vector2(min.X + width - each, min.Y), min + new Vector2(width, ImGui.GetFrameHeight()));
        Took(min, width, ImGui.GetFrameHeight(), 0f);
    }

    /// <summary> What stands beside the name, where it moves nothing, and only what has to be said: never what anybody can see. </summary>
    private string SlimNote()
    {
        var letGo = !view.ToolNoteFresh ? view.ToolNote : string.Empty;
        return view.Stage is IntimateStage.Climax || view.Lingers ? string.Empty
            : view.SocketNoteFresh && view.SocketNote.Length > 0 ? view.SocketNote
            : view.ToolNoteFresh && view.ToolNote.Length > 0 ? view.ToolNote
            : view.AutoRising && view.AutoNote.Length > 0 ? view.AutoNote
            : view.SocketNote.Length > 0 ? view.SocketNote
            : letGo.Length > 0 ? letGo
            : view.Note.Length > 0 ? view.Note
            : view.FinishSettled ? view.PullOutHeld
            : view.AutoNote.Length > 0 ? view.AutoNote
            : view.SocketsHereOnly && view.SocketPicked >= 0 ? SocketsHereOnlyWords
            : view.FinishHereOnly && (view.Stage == IntimateStage.BuildUp && view.ShowFinish && view.PullOut || view.SocketPicked == 2) ? FinishHereOnlyWords
            : view.Solo && view.Moves == SoloMoves.Nothing ? IntimateView.SoloIdle(view.Moves) : string.Empty;
    }
}
