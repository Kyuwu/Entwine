using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary> What a toast is about; it picks the accent colour and the sign in front of the title. </summary>
internal enum ToastKind
{
    Info,
    Success,
    Warning,
    Request,
}

/// <summary> A button along the bottom of a toast. </summary>
internal sealed class ToastAction
{
    public required string Label { get; init; }
    public FontAwesomeIcon Icon { get; init; } = FontAwesomeIcon.None;

    /// <summary> The one to press: filled with the accent, as the main button of a window is. </summary>
    public bool Primary { get; init; }

    public required Action OnClick { get; init; }
}

/// <summary> A tick under the text of a toast that asks something: one more thing the user may say with their answer. </summary>
internal sealed class ToastTick
{
    public required string Label { get; init; }

    /// <summary> What it does, for its tooltip. </summary>
    public required string Tip { get; init; }
    public bool On { get; set; }
}

/// <summary> One toast: a title, a line of text, and buttons if it asks something. </summary>
internal sealed class Toast
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public ToastKind Kind { get; set; } = ToastKind.Info;

    /// <summary> The sign in front of the title; none takes the one of its kind. </summary>
    public FontAwesomeIcon Icon { get; set; } = FontAwesomeIcon.None;

    public TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(6);
    public List<ToastAction> Actions { get; set; } = new();

    /// <summary> Called once when the toast runs out unanswered; not when it is answered or taken away by code. </summary>
    public Action? RanOut { get; set; }

    /// <summary> How much of something is here, 0 to 1, as a bar under the message. Such a toast makes no sound and never goes to the chat. Null for no bar. </summary>
    public float? Load { get; set; }

    /// <summary> A tick between the message and the buttons; null for none. </summary>
    public ToastTick? Tick { get; set; }

    /// <summary> How much is left of the time until what it says happens, 1 to 0, as a bar that runs down under the title. Null for a toast that only goes away by itself. </summary>
    public float? Left { get; set; }

    internal DateTime CreatedAt = DateTime.UtcNow;
    internal float Shown;
    internal bool Leaving;
    internal bool Answered;
    internal float Y;
    internal float TargetY;
    internal bool Placed;

    /// <summary> Its sound was played, or it has none to play. </summary>
    internal bool Rung;
}

/// <summary> Entwine's toasts. </summary>
internal sealed class ToastWindow : Window
{
    private const float Width = 350f;
    private const float EdgePadding = 6f;
    private const float Spacing = 8f;
    private const float MinHeight = 60f;
    private const float MaxHeight = 250f;
    private const float SlideDistance = 100f;
    private const float AnimationSpeed = 10f;
    private const float OutSpeed = 0.7f;
    private const float PadX = 14f;
    private const float PadY = 12f;
    private const float IconBox = 18f;
    private const float IconGap = 7f;
    private const float LineGap = 6f;
    private const float MessageGap = 7f;
    private const float ButtonsGap = 10f;
    private const float ButtonGap = 8f;
    private const float Rounding = 10f;
    private const float BarWidth = 3f;
    private const float BarInset = 9f;
    private const float LoadHeight = 4f;
    private const float LeftHeight = 3f;
    private const float TickGap = 9f;
    private const float TickBox = 19f;
    private const int MaxShown = 5;

    private readonly List<Toast> toasts = new();
    private float colourBefore = 1f;

    /// <summary> What the user chose for notifications: where each kind shows, its sound, the side, the height and the time. </summary>
    public Configuration Settings { get; init; } = Configuration.Defaults;

    /// <summary> Plays one of the game's chat sounds; null offline. </summary>
    public Action<int>? Ring { get; init; }

    /// <summary> Writes a line in the game's chat; null offline. </summary>
    public Action<string>? Print { get; init; }

    public ToastWindow()
        : base("Entwine Notifications##EntwineToasts")
    {
        Flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings
                | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBackground
                | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize;
        PositionCondition = ImGuiCond.Always;
        IsOpen = false;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
    }

    private static float S => Theme.Scale;

    /// <summary> For the offline preview's checks: the toasts as they are now, the ones on their way out included. </summary>
    internal IReadOnlyList<Toast> All => toasts;

    /// <summary> For the preview's checks only: while not null, every toast drawn adds where it is (with no label), and every button on it where it is and what it says. </summary>
    internal static List<(string Toast, string Label, Vector2 Min, Vector2 Max)>? Seen { get; set; }

    /// <summary> Shows a toast, or updates the one already shown under the same id. The user's settings say whether it is a pop-up, a line in chat or neither. </summary>
    public Toast Show(Toast toast)
    {
        var asks = toast.Actions.Count > 0 || toast.Load != null;
        toast.Rung |= toast.Load != null;
        if (!asks)
            toast.Duration *= Settings.NotesTime;

        var existing = toasts.Find(t => t.Id == toast.Id);
        if (existing != null)
        {
            existing.Title = toast.Title;
            existing.Message = toast.Message;
            existing.Kind = toast.Kind;
            existing.Icon = toast.Icon;
            existing.Duration = toast.Duration;
            existing.Actions = toast.Actions;
            existing.RanOut = toast.RanOut;
            existing.CreatedAt = DateTime.UtcNow;
            existing.Rung = toast.Rung || existing.Rung && !existing.Leaving && existing.Load == null;
            existing.Load = toast.Load;
            (existing.Tick, existing.Left) = (toast.Tick, toast.Left);
            existing.Leaving = false;
            existing.Answered = false;
            IsOpen = true;
            return existing;
        }

        // What asks something always shows: chat has no buttons.
        var note = Settings.NoteOf(toast.Kind);
        if (toast.Load == null && note.Where is NoteWhere.Both or NoteWhere.Chat)
            Print?.Invoke(toast.Message.Length > 0 ? $"[Entwine] {toast.Title}: {toast.Message}" : $"[Entwine] {toast.Title}");
        if (!asks && note.Where is NoteWhere.Chat or NoteWhere.Off)
        {
            if (note.Where == NoteWhere.Chat && note.Sound > 0)
                Ring?.Invoke(note.Sound);
            return toast;
        }

        toasts.Add(toast);
        IsOpen = true;
        return toast;
    }

    /// <summary> Shows a plain toast with no buttons. </summary>
    public void Say(string title, string message, ToastKind kind, TimeSpan shownFor)
        => Show(new Toast { Title = title, Message = message, Kind = kind, Duration = shownFor });

    /// <summary> Slides a toast away without counting it as run out. </summary>
    public void Dismiss(string id)
    {
        var toast = toasts.Find(t => t.Id == id);
        if (toast != null)
        {
            toast.Answered = true;
            toast.Leaving = true;
        }
    }

    public override void PreDraw()
    {
        var viewport = ImGui.GetMainViewport();
        var x = Settings.NotesLeft ? EdgePadding * S : viewport.WorkSize.X - Width * S - EdgePadding * S;
        var y = Math.Clamp(Settings.NotesDown * S, 0f, MathF.Max(0f, viewport.WorkSize.Y - MaxHeight * S));
        Position = viewport.WorkPos + new Vector2(x, y);

        colourBefore = Theme.Wake();
        Theme.Push();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar(2);
        Theme.Pop();
        Theme.Rest(colourBefore);
    }

    public override void Draw()
    {
        Update(ImGui.GetIO().DeltaTime);
        if (toasts.Count == 0)
        {
            IsOpen = false;
            return;
        }

        // By place: a button pressed on one may put up another, as Accept does when it cannot pair.
        var top = ImGui.GetCursorPosY();
        for (var i = 0; i < toasts.Count; i++)
        {
            ImGui.SetCursorPosY(top + toasts[i].Y);
            DrawToast(toasts[i]);
        }
    }

    private void Update(float dt)
    {
        while (toasts.FindAll(t => !t.Leaving).Count > MaxShown)
            toasts.Find(t => !t.Leaving)!.Leaving = true;

        RingNew();

        var y = 0f;
        foreach (var toast in toasts)
        {
            toast.TargetY = y;
            if (!toast.Placed)
            {
                toast.Y = y;
                toast.Placed = true;
            }

            y += Height(toast) + Spacing * S;
        }

        for (var i = toasts.Count - 1; i >= 0; i--)
        {
            var toast = toasts[i];
            var diff = toast.TargetY - toast.Y;
            toast.Y = MathF.Abs(diff) < 0.5f ? toast.TargetY : toast.Y + diff * MathF.Min(1f, dt * AnimationSpeed);

            if (toast.Leaving)
            {
                toast.Shown = MathF.Max(0f, toast.Shown - dt * AnimationSpeed * OutSpeed);
                if (toast.Shown <= 0.01f)
                    toasts.RemoveAt(i);
                continue;
            }

            toast.Shown = MathF.Min(1f, toast.Shown + dt * AnimationSpeed);
            if (DateTime.UtcNow - toast.CreatedAt > toast.Duration)
            {
                toast.Leaving = true;
                if (!toast.Answered)
                    toast.RanOut?.Invoke();
            }
        }
    }

    /// <summary> The sound of what is new on screen: as it is first drawn, so nothing sounds while Entwine is hidden. Several at once are one sound, a question's before any other. </summary>
    private void RingNew()
    {
        var (sound, question) = (0, false);
        foreach (var toast in toasts)
        {
            if (toast.Rung)
                continue;

            toast.Rung = true;
            var its = Settings.NoteOf(toast.Kind).Sound;
            if (toast.Leaving || its == 0 || (sound > 0 && (question || toast.Kind != ToastKind.Request)))
                continue;

            (sound, question) = (its, toast.Kind == ToastKind.Request);
        }

        if (sound > 0)
            Ring?.Invoke(sound);
    }

    private void DrawToast(Toast toast)
    {
        var shown = toast.Shown;
        if (shown <= 0f)
            return;

        var eased = 1f - (1f - shown) * (1f - shown) * (1f - shown);
        var cursor = ImGui.GetCursorPos();
        ImGui.SetCursorPos(cursor + new Vector2((1f - eased) * SlideDistance * S * (Settings.NotesLeft ? -1f : 1f), 0f));
        var size = new Vector2(Width * S, Height(toast));

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.BeginChild($"toast_{toast.Id}", size, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, shown);
            DrawContent(toast);
            ImGui.PopStyleVar();
        }

        ImGui.EndChild();
        ImGui.PopStyleVar();
    }

    private void DrawContent(Toast toast)
    {
        var list = ImGui.GetWindowDrawList();
        var pos = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        var accent = Accent(toast.Kind);
        var hovered = ImGui.IsMouseHoveringRect(pos, pos + size);
        Seen?.Add((toast.Id, string.Empty, pos, pos + size));

        var surface = hovered ? Vector4.Lerp(Theme.Full.Window, Theme.Full.Card, 0.6f) with { W = Theme.Full.Window.W } : Theme.Full.Window;
        list.AddRectFilled(pos, pos + size, Theme.U32(surface), Rounding * S);
        list.AddRect(pos, pos + size, Theme.U32(hovered ? Theme.Full.RaisedHover : Theme.Full.Line), Rounding * S, ImDrawFlags.None, 1f);

        var barTop = pos.Y + BarInset * S;
        var barBottom = pos.Y + size.Y - BarInset * S;
        var barMin = new Vector2(pos.X + 1f, barTop);
        var barMax = new Vector2(pos.X + 1f + BarWidth * S, barBottom);
        var gone = toast.Left is { } still ? 1f - Math.Clamp(still, 0f, 1f) : Math.Clamp((float)((DateTime.UtcNow - toast.CreatedAt).TotalSeconds / toast.Duration.TotalSeconds), 0f, 1f);
        list.AddRectFilled(barMin, barMax, Theme.U32(accent, 0.22f), 2f * S);
        if (gone < 1f)
            list.AddRectFilled(barMin with { Y = barTop + (barBottom - barTop) * gone }, barMax, Theme.U32(accent), 2f * S);

        var width = ContentWidth();
        var line = ImGui.GetTextLineHeight();
        var titleX = PadX * S + (IconBox + IconGap) * S;
        Ui.IconAt(list, IconOf(toast), pos + new Vector2(PadX * S + IconBox * S * 0.5f, PadY * S + line * 0.5f), Theme.U32(accent));
        ImGui.SetCursorPos(new Vector2(titleX, PadY * S));
        var titleHeight = Wrapped(toast.Title, TitleWidth(), Theme.Full.Text);

        var lineY = pos.Y + PadY * S + titleHeight + LineGap * S;
        var from = Theme.U32(accent, 0.9f);
        var to = Theme.U32(accent, 0.12f);
        if (toast.Left is { } left)
            Ui.LoadBar(list, new Vector2(pos.X + PadX * S, lineY), new Vector2(width, LeftHeight * S), left, Theme.Full.Blue, Theme.Full.Pink);
        else
            list.AddRectFilledMultiColor(new Vector2(pos.X + PadX * S, lineY), new Vector2(pos.X + PadX * S + width, lineY + 2f * S), from, to, to, from);

        if (toast.Message.Length > 0)
        {
            ImGui.SetCursorPos(new Vector2(PadX * S, PadY * S + titleHeight + (LineGap + 2f + MessageGap) * S));
            Wrapped(toast.Message, width, Theme.Full.Muted);
        }

        if (toast.Load is { } load)
        {
            var bar = new Vector2(pos.X + PadX * S, pos.Y + size.Y - (PadY + LoadHeight) * S);
            Ui.LoadBar(list, bar, new Vector2(width, LoadHeight * S), load, Theme.Full.Blue, Theme.Full.Pink);
        }

        if (toast.Tick is { } tick)
            DrawTick(toast, tick, size.Y, width);
        if (toast.Actions.Count > 0)
            DrawActions(toast, size.Y, width);
        else if (Settings.NotesClickCloses && ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            toast.Leaving = toast.Answered = true;
    }

    /// <summary> The tick with its words, right above the buttons; a click on either flips it. It never sets the toast going by itself. </summary>
    private static void DrawTick(Toast toast, ToastTick tick, float height, float width)
    {
        var line = ImGui.GetTextLineHeight();
        ImGui.SetCursorPos(new Vector2(PadX * S, height - PadY * S - ImGui.GetFrameHeight() - ButtonsGap * S - line));
        var min = ImGui.GetCursorScreenPos();
        var words = Ui.Fit(tick.Label, width - TickBox * S);
        if (ImGui.InvisibleButton($"{tick.Label}##{toast.Id}_tick", new Vector2(TickBox * S + ImGui.CalcTextSize(words).X, line)) && !toast.Leaving)
            tick.On = !tick.On;
        Search.Named(tick.Label, tick.Tip);
        Seen?.Add((toast.Id, tick.Label, ImGui.GetItemRectMin(), ImGui.GetItemRectMax()));
        var hovered = ImGui.IsItemHovered();
        var list = ImGui.GetWindowDrawList();
        MainWindow.Mark(list, min + new Vector2(6f * S, line * 0.5f), box: true, tick.On, S);
        list.AddText(min + new Vector2(TickBox * S, 0f), Theme.U32(tick.On || hovered ? Theme.Full.Text : Theme.Full.Muted), words);
        if (hovered)
            Ui.Tooltip(tick.Tip);
    }

    private static void DrawActions(Toast toast, float height, float width)
    {
        var gap = ButtonGap * S;
        var buttonWidth = (width - gap * (toast.Actions.Count - 1)) / toast.Actions.Count;
        var y = height - PadY * S - ImGui.GetFrameHeight();
        for (var i = 0; i < toast.Actions.Count; i++)
        {
            ImGui.SetCursorPos(new Vector2(PadX * S + i * (buttonWidth + gap), y));
            var action = toast.Actions[i];
            var icon = action.Icon == FontAwesomeIcon.None ? (FontAwesomeIcon?)null : action.Icon;
            var pressed = Ui.Button($"{action.Label}##{toast.Id}_{i}", icon, action.Primary, buttonWidth);
            Seen?.Add((toast.Id, action.Label, ImGui.GetItemRectMin(), ImGui.GetItemRectMax()));
            if (pressed && !toast.Leaving)
            {
                toast.Answered = true;
                toast.Leaving = true;
                try
                {
                    action.OnClick();
                }
                catch (Exception e)
                {
                    Plugin.Log.Error(e, "A toast's button failed.");
                }
            }
        }
    }

    private static float Wrapped(string text, float width, Vector4 colour)
    {
        var start = ImGui.GetCursorPosY();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.PushStyleColor(ImGuiCol.Text, colour);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();

        return ImGui.GetCursorPosY() - start - ImGui.GetStyle().ItemSpacing.Y;
    }

    private static float ContentWidth() => Width * S - 2f * PadX * S;

    private static float TitleWidth() => ContentWidth() - (IconBox + IconGap) * S;

    /// <summary> How high a toast is: the same steps as it is drawn. </summary>
    private static float Height(Toast toast)
    {
        var height = PadY * S + MathF.Max(ImGui.GetTextLineHeight(), ImGui.CalcTextSize(toast.Title, false, TitleWidth()).Y) + (LineGap + 2f) * S;
        if (toast.Message.Length > 0)
            height += MessageGap * S + ImGui.CalcTextSize(toast.Message, false, ContentWidth()).Y;

        if (toast.Tick != null)
            height += TickGap * S + ImGui.GetTextLineHeight();

        if (toast.Actions.Count > 0)
            height += ButtonsGap * S + ImGui.GetFrameHeight();

        if (toast.Load != null)
            height += (ButtonsGap + LoadHeight) * S;

        height += PadY * S;
        return Math.Clamp(height, MinHeight * S, MaxHeight * S);
    }

    private static Vector4 Accent(ToastKind kind) => kind switch
    {
        ToastKind.Request => Theme.Full.Blue,
        ToastKind.Success => Theme.Full.Good,
        ToastKind.Warning => Theme.Full.Warn,
        _ => Theme.Full.Pink,
    };

    private static FontAwesomeIcon IconOf(Toast toast) => toast.Icon != FontAwesomeIcon.None ? toast.Icon : toast.Kind switch
    {
        ToastKind.Request => FontAwesomeIcon.UserFriends,
        ToastKind.Success => FontAwesomeIcon.CheckCircle,
        ToastKind.Warning => FontAwesomeIcon.ExclamationTriangle,
        _ => FontAwesomeIcon.InfoCircle,
    };
}
