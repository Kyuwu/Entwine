using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace Entwine.Windows;

/// <summary>
/// Entwine's own look. Two colours that meet: pink stands for you, blue for the others, and where the two run
/// into each other something is linked. Everything else is a quiet dark surface for them to show on.
/// </summary>
internal static class Theme
{
    // You, the others, and the two together.
    public static readonly Vector4 Pink = Rgb(0xFF, 0x7E, 0xB6);
    public static readonly Vector4 PinkBright = Rgb(0xFF, 0xA3, 0xCC);
    public static readonly Vector4 PinkDeep = Rgb(0xD9, 0x4F, 0x8F);
    public static readonly Vector4 Blue = Rgb(0x6C, 0xC6, 0xFF);
    public static readonly Vector4 BlueBright = Rgb(0x9A, 0xD9, 0xFF);
    public static readonly Vector4 BlueDeep = Rgb(0x3A, 0x94, 0xD6);
    public static readonly Vector4 Lilac = Rgb(0xB9, 0xA4, 0xFF);

    // Signals.
    public static readonly Vector4 Good = Rgb(0x6E, 0xE7, 0xB0);
    public static readonly Vector4 Warn = Rgb(0xFF, 0xCB, 0x6B);
    public static readonly Vector4 Bad = Rgb(0xFF, 0x6B, 0x81);

    // Text.
    public static readonly Vector4 Text = Rgb(0xF4, 0xF2, 0xFA);
    public static readonly Vector4 Muted = Rgb(0xA3, 0x9F, 0xBA);
    public static readonly Vector4 Faint = Rgb(0x6F, 0x6B, 0x87);

    // Surfaces, from the back to the front.
    public static readonly Vector4 Window = Rgb(0x14, 0x12, 0x1C, 247);
    public static readonly Vector4 Sidebar = Rgb(0x10, 0x0F, 0x17, 255);
    public static readonly Vector4 Card = Rgb(0x1D, 0x1B, 0x29);
    public static readonly Vector4 Raised = Rgb(0x29, 0x26, 0x3A);
    public static readonly Vector4 RaisedHover = Rgb(0x35, 0x31, 0x4B);
    public static readonly Vector4 Line = Rgb(0x34, 0x31, 0x48);

    /// <summary> Puts the icon font in place until the returned object is disposed. Set by whoever hosts the windows. </summary>
    public static Func<IDisposable>? PushIconFont;

    private static int colours;
    private static int vars;

    /// <summary> Where the size of everything comes from: Dalamud's own setting, unless whoever hosts the windows says otherwise. </summary>
    public static Func<float> ScaleSource = static () => ImGuiHelpers.GlobalScale;

    public static float Scale
    {
        get
        {
            var scale = ScaleSource();
            return scale > 0f ? scale : 1f;
        }
    }

    public static uint U32(Vector4 colour) => ImGui.GetColorU32(colour);

    public static uint U32(Vector4 colour, float alpha) => ImGui.GetColorU32(colour with { W = colour.W * alpha });

    /// <summary> A colour between pink and blue: 0 is pink, 1 is blue. </summary>
    public static Vector4 Blend(float t) => Vector4.Lerp(Pink, Blue, Math.Clamp(t, 0f, 1f));

    /// <summary> Puts the look in place for everything drawn until <see cref="Pop"/>. </summary>
    public static void Push()
    {
        if (colours > 0 || vars > 0)
            Pop();

        Colour(ImGuiCol.Text, Text);
        Colour(ImGuiCol.TextDisabled, Muted);
        Colour(ImGuiCol.WindowBg, Window);
        Colour(ImGuiCol.ChildBg, Rgb(0, 0, 0, 0));
        Colour(ImGuiCol.PopupBg, Rgb(0x19, 0x17, 0x24, 252));
        Colour(ImGuiCol.Border, Line);
        Colour(ImGuiCol.FrameBg, Raised);
        Colour(ImGuiCol.FrameBgHovered, RaisedHover);
        Colour(ImGuiCol.FrameBgActive, Rgb(0x40, 0x3B, 0x5A));
        Colour(ImGuiCol.TitleBg, Rgb(0x10, 0x0F, 0x17));
        Colour(ImGuiCol.TitleBgActive, Rgb(0x1B, 0x18, 0x28));
        Colour(ImGuiCol.TitleBgCollapsed, Rgb(0x10, 0x0F, 0x17));
        Colour(ImGuiCol.ScrollbarBg, Rgb(0, 0, 0, 0));
        Colour(ImGuiCol.ScrollbarGrab, Rgb(0x3A, 0x36, 0x52));
        Colour(ImGuiCol.ScrollbarGrabHovered, Rgb(0x4A, 0x45, 0x68));
        Colour(ImGuiCol.ScrollbarGrabActive, PinkDeep);
        Colour(ImGuiCol.CheckMark, Pink);
        // Darker than the accent, so the white number a slider shows stays readable where it runs over the grab.
        Colour(ImGuiCol.SliderGrab, PinkDeep);
        Colour(ImGuiCol.SliderGrabActive, Pink);
        Colour(ImGuiCol.Button, Raised);
        Colour(ImGuiCol.ButtonHovered, RaisedHover);
        Colour(ImGuiCol.ButtonActive, PinkDeep);
        Colour(ImGuiCol.Header, Raised);
        Colour(ImGuiCol.HeaderHovered, RaisedHover);
        Colour(ImGuiCol.HeaderActive, Rgb(0x40, 0x3B, 0x5A));
        Colour(ImGuiCol.Separator, Line);
        Colour(ImGuiCol.SeparatorHovered, Pink);
        Colour(ImGuiCol.SeparatorActive, PinkBright);
        Colour(ImGuiCol.ResizeGrip, Rgb(0, 0, 0, 0));
        Colour(ImGuiCol.ResizeGripHovered, Pink with { W = 0.5f });
        Colour(ImGuiCol.ResizeGripActive, Pink);
        Colour(ImGuiCol.Tab, Raised);
        Colour(ImGuiCol.TabHovered, RaisedHover);
        Colour(ImGuiCol.TabActive, PinkDeep);
        Colour(ImGuiCol.TabUnfocused, Raised);
        Colour(ImGuiCol.TabUnfocusedActive, PinkDeep);
        Colour(ImGuiCol.PlotHistogram, Pink);
        Colour(ImGuiCol.TableBorderLight, Line);
        Colour(ImGuiCol.TableBorderStrong, Line);
        Colour(ImGuiCol.TextSelectedBg, Pink with { W = 0.35f });
        Colour(ImGuiCol.NavHighlight, Blue with { W = 0.8f });

        var scale = Scale;
        Var(ImGuiStyleVar.WindowPadding, new Vector2(12f, 12f) * scale);
        Var(ImGuiStyleVar.FramePadding, new Vector2(9f, 5f) * scale);
        Var(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 7f) * scale);
        Var(ImGuiStyleVar.ItemInnerSpacing, new Vector2(6f, 4f) * scale);
        Var(ImGuiStyleVar.IndentSpacing, 20f * scale);
        Var(ImGuiStyleVar.ScrollbarSize, 10f * scale);
        Var(ImGuiStyleVar.GrabMinSize, 9f * scale);
        Var(ImGuiStyleVar.WindowBorderSize, 1f);
        Var(ImGuiStyleVar.PopupBorderSize, 1f);
        Var(ImGuiStyleVar.ChildBorderSize, 0f);
        Var(ImGuiStyleVar.FrameBorderSize, 0f);
        Var(ImGuiStyleVar.WindowRounding, 10f * scale);
        Var(ImGuiStyleVar.ChildRounding, 8f * scale);
        Var(ImGuiStyleVar.FrameRounding, 6f * scale);
        Var(ImGuiStyleVar.PopupRounding, 8f * scale);
        Var(ImGuiStyleVar.ScrollbarRounding, 6f * scale);
        Var(ImGuiStyleVar.GrabRounding, 6f * scale);
        Var(ImGuiStyleVar.TabRounding, 6f * scale);
    }

    public static void Pop()
    {
        if (vars > 0)
            ImGui.PopStyleVar(vars);
        if (colours > 0)
            ImGui.PopStyleColor(colours);

        vars = 0;
        colours = 0;
    }

    private static void Colour(ImGuiCol target, Vector4 value)
    {
        ImGui.PushStyleColor(target, value);
        colours++;
    }

    private static void Var(ImGuiStyleVar target, float value)
    {
        ImGui.PushStyleVar(target, value);
        vars++;
    }

    private static void Var(ImGuiStyleVar target, Vector2 value)
    {
        ImGui.PushStyleVar(target, value);
        vars++;
    }

    private static Vector4 Rgb(int r, int g, int b, int a = 255) => new(r / 255f, g / 255f, b / 255f, a / 255f);
}
