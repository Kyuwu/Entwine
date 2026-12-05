using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Entwine.Windows;

/// <summary> What a toast is about; it picks the accent colour. </summary>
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
    public Vector4 Colour { get; init; } = Theme.Full.Raised;
    public required Action OnClick { get; init; }
}

/// <summary> One toast: a title, a line of text, and buttons if it asks something. </summary>
internal sealed class Toast
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public ToastKind Kind { get; set; } = ToastKind.Info;
    public TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(6);
    public List<ToastAction> Actions { get; set; } = new();

    /// <summary> Called once when the toast runs out unanswered; not when it is answered or taken away by code. </summary>
    public Action? RanOut { get; set; }

    internal DateTime CreatedAt = DateTime.UtcNow;
    internal float Shown;
    internal bool Leaving;
    internal bool Answered;
    internal float Y;
    internal float TargetY;
    internal bool Placed;
}

/// <summary>
/// Entwine's own toasts, drawn the way Lightless draws its notifications: they slide in from the right edge of the
/// screen and stack under each other, with an accent border, a title with a coloured line under it, a bar on the
/// screen-side edge that empties as the time runs out, and full-width buttons along the bottom.
/// </summary>
internal sealed class ToastWindow : Window
{
    private const float Width = 350f;
    private const float OffsetY = 50f;
    private const float EdgePadding = 6f;
    private const float Spacing = 8f;
    private const float MinHeight = 60f;
    private const float MaxHeight = 250f;
    private const float SlideDistance = 100f;
    private const float AnimationSpeed = 10f;
    private const float OutSpeed = 0.7f;
    private const float PadX = 12f;
    private const float PadY = 10f;
    private const float TitleGap = 8f;
    private const float Rounding = 7f;
    private const float BorderAlpha = 0.55f;
    private const float ButtonGap = 6f;
    private const float BottomPad = 2f;
    private const float BarWidth = 3f;
    private const int MaxShown = 5;

    private readonly List<Toast> toasts = new();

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

    /// <summary> The toasts on screen, newest last. </summary>
    public IReadOnlyList<Toast> Shown => toasts;

    /// <summary> Shows a toast, or updates the one already shown under the same id. </summary>
    public Toast Show(Toast toast)
    {
        var existing = toasts.Find(t => t.Id == toast.Id);
        if (existing != null)
        {
            existing.Title = toast.Title;
            existing.Message = toast.Message;
            existing.Kind = toast.Kind;
            existing.Duration = toast.Duration;
            existing.Actions = toast.Actions;
            existing.RanOut = toast.RanOut;
            existing.CreatedAt = DateTime.UtcNow;
            existing.Leaving = false;
            existing.Answered = false;
            IsOpen = true;
            return existing;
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

    /// <summary> Takes every toast away at once, as the plugin unloads. </summary>
    public void Clear() => toasts.Clear();

    public override void PreDraw()
    {
        var viewport = ImGui.GetMainViewport();
        Position = new Vector2(viewport.WorkPos.X + viewport.WorkSize.X - Width * S - EdgePadding, viewport.WorkPos.Y + OffsetY * S);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
    }

    public override void PostDraw() => ImGui.PopStyleVar();

    public override void Draw()
    {
        Update(ImGui.GetIO().DeltaTime);
        if (toasts.Count == 0)
        {
            IsOpen = false;
            return;
        }

        var top = ImGui.GetCursorPosY();
        foreach (var toast in toasts)
        {
            ImGui.SetCursorPosY(top + toast.Y);
            DrawToast(toast);
        }
    }

    private void Update(float dt)
    {
        // At most five at once: the oldest makes room.
        while (toasts.FindAll(t => !t.Leaving).Count > MaxShown)
            toasts.Find(t => !t.Leaving)!.Leaving = true;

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

    private void DrawToast(Toast toast)
    {
        var alpha = toast.Shown;
        if (alpha <= 0f)
            return;

        var cursor = ImGui.GetCursorPos();
        ImGui.SetCursorPos(cursor + new Vector2((1f - alpha) * SlideDistance * S, 0f));
        var size = new Vector2(Width * S, Height(toast));

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.BeginChild($"toast_{toast.Id}", size, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoBackground))
            DrawContent(toast, alpha);
        ImGui.EndChild();
        ImGui.PopStyleVar();
    }

    private void DrawContent(Toast toast, float alpha)
    {
        var list = ImGui.GetWindowDrawList();
        var pos = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        var accent = Accent(toast.Kind);
        var hovered = ImGui.IsMouseHoveringRect(pos, pos + size);

        // Dark, faintly tinted by the accent; a little lighter under the mouse.
        var background = new Vector4(30f / 255f + accent.X * 0.04f, 30f / 255f + accent.Y * 0.04f, 30f / 255f + accent.Z * 0.04f, 0.95f * alpha);
        if (hovered)
            background = new Vector4(background.X * 1.1f, background.Y * 1.1f, background.Z * 1.1f, MathF.Min(background.W, 0.98f));

        // Rounded on the side away from the screen edge, square against it.
        const ImDrawFlags corners = ImDrawFlags.RoundCornersLeft;
        list.AddRectFilled(pos, pos + size, ImGui.GetColorU32(background), Rounding * S, corners);

        // The time left: a bar on the screen-side edge that empties from the top.
        var bar = BarWidth * S;
        var left = MathF.Min(1f, (float)((DateTime.UtcNow - toast.CreatedAt).TotalSeconds / toast.Duration.TotalSeconds));
        var barX = pos.X + size.X - bar;
        list.AddRectFilled(new Vector2(barX, pos.Y), new Vector2(barX + bar, pos.Y + size.Y), Theme.U32(accent, 0.3f * alpha));
        if (left < 1f)
            list.AddRectFilled(new Vector2(barX, pos.Y + size.Y * left), new Vector2(barX + bar, pos.Y + size.Y), Theme.U32(accent, alpha));

        list.AddRect(pos, pos + size, Theme.U32(accent, BorderAlpha * alpha), Rounding * S, corners, S);

        var width = ContentWidth();
        ImGui.SetCursorPos(new Vector2(PadX, PadY) * S);
        var titleHeight = Wrapped(toast.Title, width, new Vector4(1f, 1f, 1f, alpha));

        var lineY = pos.Y + PadY * S + titleHeight + 2f * S;
        list.AddRectFilled(new Vector2(pos.X + PadX * S, lineY), new Vector2(pos.X + PadX * S + width, lineY + 2f * S), Theme.U32(accent, alpha));

        if (toast.Message.Length > 0)
        {
            ImGui.SetCursorPos(new Vector2(PadX * S, PadY * S + titleHeight + TitleGap * S));
            Wrapped(toast.Message, width, new Vector4(0.9f, 0.9f, 0.9f, alpha));
        }

        if (toast.Actions.Count > 0)
            DrawActions(toast, size.Y, width, alpha);
    }

    private static void DrawActions(Toast toast, float height, float width, float alpha)
    {
        var frame = ImGui.GetFrameHeight();
        var gap = ButtonGap * S;
        var buttonWidth = (width - gap * (toast.Actions.Count - 1)) / toast.Actions.Count;
        var y = height - PadY * S - frame;
        for (var i = 0; i < toast.Actions.Count; i++)
        {
            ImGui.SetCursorPos(new Vector2(PadX * S + i * (buttonWidth + gap), y));
            var action = toast.Actions[i];
            if (Button(action, $"{toast.Id}_{i}", buttonWidth, alpha) && !toast.Leaving)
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

    private static bool Button(ToastAction action, string id, float width, float alpha)
    {
        var frame = ImGui.GetFrameHeight();
        var pressed = ImGui.InvisibleButton($"##btn_{id}", new Vector2(width, frame));
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();

        var colour = action.Colour with { W = action.Colour.W * alpha };
        if (ImGui.IsItemActive())
            colour = new Vector4(colour.X * 0.9f, colour.Y * 0.9f, colour.Z * 0.9f, colour.W);
        else if (ImGui.IsItemHovered())
            colour = new Vector4(MathF.Min(1f, colour.X * 1.1f), MathF.Min(1f, colour.Y * 1.1f), MathF.Min(1f, colour.Z * 1.1f), colour.W);

        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, max, ImGui.GetColorU32(colour), Rounding * S * 0.5f);

        var white = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, alpha));
        var textSize = ImGui.CalcTextSize(action.Label);
        var iconText = action.Icon == FontAwesomeIcon.None ? string.Empty : action.Icon.ToIconString();
        Vector2 iconSize;
        using (Theme.PushIconFont?.Invoke())
            iconSize = iconText.Length > 0 ? ImGui.CalcTextSize(iconText) : Vector2.Zero;

        var space = iconText.Length > 0 ? 3f * S : 0f;
        var total = iconSize.X + space + textSize.X;
        var at = min + new Vector2((max.X - min.X - total) * 0.5f, 0f);
        if (iconText.Length > 0)
        {
            using (Theme.PushIconFont?.Invoke())
                list.AddText(at + new Vector2(0f, (frame - iconSize.Y) * 0.5f), white, iconText);
        }

        list.AddText(at + new Vector2(iconSize.X + space, (frame - textSize.Y) * 0.5f), white, action.Label);
        return pressed;
    }

    private static float Wrapped(string text, float width, Vector4 colour)
    {
        var start = ImGui.GetCursorPosY();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.PushStyleColor(ImGuiCol.Text, colour);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();
        return ImGui.GetCursorPosY() - start;
    }

    private static float ContentWidth() => Width * S - 2f * PadX * S;

    private static float Height(Toast toast)
    {
        var width = ContentWidth();
        var height = PadY * S + ImGui.CalcTextSize(toast.Title, false, width).Y + TitleGap * S;
        if (toast.Message.Length > 0)
            height += 4f * S + ImGui.CalcTextSize(toast.Message, false, width).Y;

        height += toast.Actions.Count > 0 ? 8f * S + ImGui.GetFrameHeight() + PadY * S : BottomPad * S;
        return Math.Clamp(height, MinHeight * S, MaxHeight * S);
    }

    private static Vector4 Accent(ToastKind kind) => kind switch
    {
        // Always in colour: a toast means what it says whether or not the main switch is on.
        ToastKind.Request => Theme.Full.Blue,
        ToastKind.Success => Theme.Full.Good,
        ToastKind.Warning => Theme.Full.Warn,
        _ => Theme.Full.Pink,
    };
}
