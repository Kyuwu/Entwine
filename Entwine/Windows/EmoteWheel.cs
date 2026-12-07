using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary>
/// The emote wheel: a ring of slices at the mouse for one companion, "Come" and "Stay" and its pinned emotes and
/// poses (see <see cref="CompanionWheel"/>). Opened with /entwine wheel, which can sit in a macro on a hotbar, or with
/// the key chosen on the Companions tab: held, letting go over a slice picks it; tapped, it stays until a click. The
/// middle shows whose wheel it is, and a click there goes to the next companion that is out. Escape, a right click
/// or a click outside closes it. It reads the keys as ImGui sees them and takes nothing away from the game.
/// </summary>
internal sealed class EmoteWheel : Window
{
    private const float Outer = 112f, Inner = 36f, Margin = 18f;

    /// <summary> Let go sooner than this after the key opened the wheel, in seconds, and it stays open for a click. </summary>
    private const double TapWithin = 0.35;

    private readonly Plugin plugin;
    private Vector2 centre;
    private bool byKey;
    private bool keyWasDown;
    private double openedAt;
    private int target;
    private List<(CompanionConfig Config, string Name, bool Picked)> choices = new();
    private List<WheelEntry> entries = new();

    /// <summary> For the offline preview: the slice to show as pointed at, instead of the one under the mouse. </summary>
    internal int? PretendHover = null;

    public EmoteWheel(Plugin plugin)
        : base("Entwine wheel###entwine-wheel")
    {
        this.plugin = plugin;
        Flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings
                | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoNav;
        PositionCondition = ImGuiCond.Always;
        SizeCondition = ImGuiCond.Always;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        IsOpen = false;
    }

    private static float S => Theme.Scale;

    private static float Span => 2f * (Outer + Margin) * S;

    /// <summary> /entwine wheel: opens it at the mouse, or closes it when it is open. False when no companion is out. </summary>
    public bool Flip()
    {
        if (IsOpen)
        {
            IsOpen = false;
            return true;
        }

        return Open(ImGui.GetMousePos(), false);
    }

    /// <summary> Opens it here, for the picked companion, or the one it was last used for, or the first one out. False when none is out. </summary>
    public bool Open(Vector2 at, bool fromKey)
    {
        var service = plugin.Companions;
        choices = service.WheelChoices();
        var names = choices.ConvertAll(choice => (choice.Name, choice.Picked));
        target = CompanionWheel.Target(names, service.WheelLast);
        if (target < 0)
            return false;

        // Wholly on screen.
        var viewport = ImGui.GetMainViewport();
        var half = Span * 0.5f;
        centre = new Vector2(Math.Clamp(at.X, viewport.WorkPos.X + half, MathF.Max(viewport.WorkPos.X + half, viewport.WorkPos.X + viewport.WorkSize.X - half)),
            Math.Clamp(at.Y, viewport.WorkPos.Y + half, MathF.Max(viewport.WorkPos.Y + half, viewport.WorkPos.Y + viewport.WorkSize.Y - half)));
        entries = CompanionWheel.Entries(choices[target].Config, service.Emotes);
        byKey = fromKey;
        openedAt = ImGui.GetTime();
        IsOpen = true;
        return true;
    }

    /// <summary> For the offline preview, which has no mouse or clock until it draws: opens it with its middle here, pointing at a slice. </summary>
    internal void PretendOpen(Vector2 at, int hover, int target = -1)
    {
        var service = plugin.Companions;
        choices = service.WheelChoices();
        this.target = target >= 0 ? target : CompanionWheel.Target(choices.ConvertAll(choice => (choice.Name, choice.Picked)), service.WheelLast);
        entries = this.target >= 0 ? CompanionWheel.Entries(choices[this.target].Config, service.Emotes) : [];
        centre = at;
        PretendHover = hover;
        IsOpen = true;
    }

    /// <summary> Every frame, before the windows: the wheel's key, if one is chosen. </summary>
    public void PollKey()
    {
        var key = plugin.Configuration.WheelKey;
        var down = key != 0 && Down(key) && !plugin.Acts.Typing();
        if (down && !keyWasDown && !IsOpen && plugin.Configuration.Companions is { Count: > 0 })
            Open(ImGui.GetMousePos(), true);
        keyWasDown = down;
    }

    /// <summary> Whether the chosen key is held, as ImGui sees the keyboard and mouse. </summary>
    private static bool Down(int key)
    {
        var io = ImGui.GetIO();
        return key switch
        {
            1 => io.KeyAlt && ImGui.IsKeyDown(ImGuiKey.Q),
            2 => io.KeyAlt && ImGui.IsKeyDown(ImGuiKey.E),
            3 => io.KeyCtrl && ImGui.IsKeyDown(ImGuiKey.Q),
            4 => io.KeyCtrl && ImGui.IsKeyDown(ImGuiKey.E),
            5 => ImGui.IsMouseDown((ImGuiMouseButton)3),
            6 => ImGui.IsMouseDown((ImGuiMouseButton)4),
            _ => false,
        };
    }

    public override void PreDraw()
    {
        Position = centre - new Vector2(Span * 0.5f);
        Size = new Vector2(Span);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
    }

    public override void PostDraw() => ImGui.PopStyleVar();

    public override void Draw()
    {
        if (choices.Count == 0 || target < 0 || target >= choices.Count || entries.Count == 0)
        {
            IsOpen = false;
            return;
        }

        var list = ImGui.GetWindowDrawList();
        var mouse = ImGui.GetMousePos();
        var count = entries.Count;
        var outer = Outer * S;
        var inner = Inner * S;
        var hover = PretendHover ?? CompanionWheel.SliceAt(mouse - centre, count, inner, outer);

        // The slices: a thick arc each, with a gap between, the one pointed at in pink.
        var width = MathF.Tau / count;
        var gap = MathF.Min(0.05f, width * 0.08f);
        var middle = (outer + inner) * 0.5f + 2f * S;
        for (var i = 0; i < count; i++)
        {
            var angle = CompanionWheel.AngleOf(i, count) - MathF.PI * 0.5f;
            var on = i == hover;
            var colour = on ? Theme.Pink : entries[i].Action == WheelAction.Emote ? Theme.Raised : Vector4.Lerp(Theme.Raised, Theme.Blue, 0.28f);
            list.PathArcTo(centre, middle, angle - width * 0.5f + gap, angle + width * 0.5f - gap, 24);
            list.PathStroke(Theme.U32(colour, on ? 0.95f : 0.93f), ImDrawFlags.None, outer - inner);

            // The word in the middle of the slice: on two lines when it does not fit on one, cut to what fits.
            var at = centre + CompanionWheel.OffsetOf(i, count, middle);
            var room = MathF.Max(MathF.Min(2f * middle * MathF.Sin(width * 0.5f) + 2f * S, outer - inner + 20f * S), 30f * S);
            var text = entries[i].Label;
            var space = text.IndexOf(' ');
            var lines = ImGui.CalcTextSize(text).X > room && space > 0 ? new[] { text[..space], text[(space + 1)..] } : new[] { text };
            var lineHeight = ImGui.GetTextLineHeight();
            for (var l = 0; l < lines.Length; l++)
            {
                var label = Ui.Fit(lines[l], room);
                var size = ImGui.CalcTextSize(label);
                var place = at - size * 0.5f + new Vector2(0f, (l - (lines.Length - 1) * 0.5f) * lineHeight * 0.95f);
                list.AddText(place + new Vector2(1f, 1f), Theme.U32(new Vector4(0f, 0f, 0f, 1f), 0.6f), label);
                list.AddText(place, Theme.U32(on ? Theme.Window : Theme.Text), label);
            }
        }

        // The middle: whose wheel it is, and a hint when there are more.
        var midHover = hover == CompanionWheel.Middle && choices.Count > 1;
        list.AddCircleFilled(centre, inner - 4f * S, Theme.U32(midHover ? Theme.RaisedHover : Theme.Card, 0.96f), 40);
        list.AddCircle(centre, inner - 4f * S, Theme.U32(Theme.Pink, midHover ? 1f : 0.7f), 40, (midHover ? 2.5f : 1.5f) * S);
        var name = Ui.Fit(choices[target].Name.Split(' ')[0], (inner - 8f) * 2f);
        var nameSize = ImGui.CalcTextSize(name);
        var line = ImGui.GetTextLineHeight();
        var top = centre - new Vector2(nameSize.X * 0.5f, choices.Count > 1 ? line * 0.85f : line * 0.5f);
        list.AddText(top, Theme.U32(Theme.Text), name);
        if (choices.Count > 1)
        {
            var more = midHover ? "next" : $"{target + 1}/{choices.Count}";
            var moreSize = ImGui.CalcTextSize(more);
            list.AddText(centre + new Vector2(-moreSize.X * 0.5f, line * 0.05f), Theme.U32(midHover ? Theme.Pink : Theme.Muted), more);
        }

        // The window covers the wheel, so its clicks are its own and do not reach the game.
        ImGui.SetCursorScreenPos(centre - new Vector2(Span * 0.5f));
        ImGui.InvisibleButton("##wheel", new Vector2(Span));
        if (PretendHover != null)
            return;

        Answer(hover);
    }

    /// <summary> What the keys and the mouse say this frame: a slice picked, the next companion, or closing. </summary>
    private void Answer(int hover)
    {
        if (ImGui.IsKeyPressed(ImGuiKey.Escape) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            IsOpen = false;
            return;
        }

        // Opened by the key: letting go over a slice picks it; a quick tap leaves it open for a click.
        if (byKey && !keyWasDown)
        {
            byKey = false;
            if (hover >= 0)
                Pick(hover);
            else if (ImGui.GetTime() - openedAt > TapWithin)
                IsOpen = false;
            return;
        }

        if (!ImGui.IsMouseReleased(ImGuiMouseButton.Left) || byKey)
            return;

        if (hover >= 0)
        {
            Pick(hover);
        }
        else if (hover == CompanionWheel.Middle && choices.Count > 1)
        {
            target = (target + 1) % choices.Count;
            plugin.Companions.WheelLast = choices[target].Name;
            entries = CompanionWheel.Entries(choices[target].Config, plugin.Companions.Emotes);
        }
        else if (hover == CompanionWheel.None)
        {
            IsOpen = false;
        }
    }

    private void Pick(int slice)
    {
        IsOpen = false;
        if (slice >= entries.Count)
            return;

        var config = choices[target].Config;
        var entry = entries[slice];
        var service = plugin.Companions;
        service.WheelLast = config.Name;
        FileLog.Write($"companions: wheel: {config.Name}: {entry.Label}");
        switch (entry.Action)
        {
            case WheelAction.Come:
                service.AskCome(config);
                break;
            case WheelAction.Stay:
                service.AskStay(config);
                break;
            default:
                service.AskPlay(config, entry.Emote);
                break;
        }
    }
}
