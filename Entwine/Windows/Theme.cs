using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace Entwine.Windows;

/// <summary>
/// The look of the Entwine window. The colours follow Lightless Sync's own palette, so the two sit next to each
/// other as one family: dark neutral surfaces, a purple accent, soft rounding.
/// </summary>
internal static class Theme
{
    // The accent and the signal colours.
    public static readonly Vector4 Purple = Rgb(0xAD, 0x8A, 0xF5);
    public static readonly Vector4 PurpleBright = Rgb(0xBE, 0x9E, 0xFF);
    public static readonly Vector4 PurpleDeep = Rgb(0x93, 0x75, 0xD1);
    public static readonly Vector4 Blue = Rgb(0xA6, 0xC2, 0xFF);
    public static readonly Vector4 PairBlue = Rgb(0x88, 0xA2, 0xDB);
    public static readonly Vector4 Yellow = Rgb(0xFF, 0xE9, 0x7A);
    public static readonly Vector4 Green = Rgb(0x7C, 0xD6, 0x8A);
    public static readonly Vector4 GreenDeep = Rgb(0x46, 0x8A, 0x50);
    public static readonly Vector4 Orange = Rgb(0xFF, 0xB3, 0x66);
    public static readonly Vector4 Grey = Rgb(0x8F, 0x8F, 0x8F);
    public static readonly Vector4 Red = Rgb(0xE6, 0x73, 0x73);

    // Surfaces.
    public static readonly Vector4 Button = Rgb(0x32, 0x32, 0x32);
    public static readonly Vector4 Surface = Rgb(23, 23, 23, 242);
    public static readonly Vector4 Card = Rgb(34, 34, 36, 235);
    public static readonly Vector4 CardBorder = Rgb(65, 65, 65);
    public static readonly Vector4 HeaderTop = Rgb(0x14, 0x0D, 0x26);
    public static readonly Vector4 HeaderBottom = Rgb(0x2A, 0x1C, 0x47);

    private static int colours;
    private static int vars;

    public static float Scale => ImGuiHelpers.GlobalScale;

    /// <summary> Puts the look in place for everything drawn until <see cref="Pop"/>. </summary>
    public static void Push()
    {
        if (colours > 0 || vars > 0)
            Pop();

        Colour(ImGuiCol.Text, Rgb(255, 255, 255));
        Colour(ImGuiCol.TextDisabled, Grey);
        Colour(ImGuiCol.WindowBg, Surface);
        Colour(ImGuiCol.ChildBg, Rgb(23, 23, 23, 66));
        Colour(ImGuiCol.PopupBg, Rgb(23, 23, 23, 250));
        Colour(ImGuiCol.Border, CardBorder);
        Colour(ImGuiCol.FrameBg, Rgb(40, 40, 40));
        Colour(ImGuiCol.FrameBgHovered, Rgb(58, 58, 58));
        Colour(ImGuiCol.FrameBgActive, Rgb(30, 30, 30));
        Colour(ImGuiCol.TitleBg, Rgb(24, 24, 24, 232));
        Colour(ImGuiCol.TitleBgActive, Rgb(30, 30, 30));
        Colour(ImGuiCol.TitleBgCollapsed, Rgb(27, 27, 27));
        Colour(ImGuiCol.ScrollbarBg, Rgb(0, 0, 0, 0));
        Colour(ImGuiCol.ScrollbarGrab, Rgb(62, 62, 62));
        Colour(ImGuiCol.ScrollbarGrabHovered, Rgb(70, 70, 70));
        Colour(ImGuiCol.ScrollbarGrabActive, Rgb(70, 70, 70));
        Colour(ImGuiCol.CheckMark, Purple);
        Colour(ImGuiCol.SliderGrab, PurpleDeep);
        Colour(ImGuiCol.SliderGrabActive, PurpleBright);
        Colour(ImGuiCol.Button, Button);
        Colour(ImGuiCol.ButtonHovered, PurpleDeep);
        Colour(ImGuiCol.ButtonActive, Purple);
        Colour(ImGuiCol.Header, Button);
        Colour(ImGuiCol.HeaderHovered, PurpleDeep);
        Colour(ImGuiCol.HeaderActive, Purple);
        Colour(ImGuiCol.Separator, Rgb(75, 75, 75, 121));
        Colour(ImGuiCol.SeparatorHovered, Purple);
        Colour(ImGuiCol.SeparatorActive, PurpleBright);
        Colour(ImGuiCol.ResizeGrip, Rgb(0, 0, 0, 0));
        Colour(ImGuiCol.ResizeGripHovered, Rgb(0, 0, 0, 0));
        Colour(ImGuiCol.ResizeGripActive, PurpleBright);
        Colour(ImGuiCol.Tab, Rgb(40, 40, 40));
        Colour(ImGuiCol.TabHovered, Purple);
        Colour(ImGuiCol.TabActive, PurpleDeep);
        Colour(ImGuiCol.TabUnfocused, Rgb(40, 40, 40));
        Colour(ImGuiCol.TabUnfocusedActive, PurpleDeep);
        Colour(ImGuiCol.PlotHistogram, PurpleDeep);
        Colour(ImGuiCol.TextSelectedBg, Purple with { W = 0.45f });
        Colour(ImGuiCol.NavHighlight, Purple with { W = 0.7f });

        var scale = Scale;
        Var(ImGuiStyleVar.WindowPadding, new Vector2(8f, 8f) * scale);
        Var(ImGuiStyleVar.FramePadding, new Vector2(6f, 4f) * scale);
        Var(ImGuiStyleVar.ItemSpacing, new Vector2(6f, 5f) * scale);
        Var(ImGuiStyleVar.ItemInnerSpacing, new Vector2(5f, 4f) * scale);
        Var(ImGuiStyleVar.IndentSpacing, 21f * scale);
        Var(ImGuiStyleVar.ScrollbarSize, 10f * scale);
        Var(ImGuiStyleVar.GrabMinSize, 14f * scale);
        Var(ImGuiStyleVar.WindowBorderSize, 1.5f);
        Var(ImGuiStyleVar.PopupBorderSize, 1.5f);
        Var(ImGuiStyleVar.FrameBorderSize, 0f);
        Var(ImGuiStyleVar.WindowRounding, 7f * scale);
        Var(ImGuiStyleVar.ChildRounding, 4f * scale);
        Var(ImGuiStyleVar.FrameRounding, 4f * scale);
        Var(ImGuiStyleVar.PopupRounding, 4f * scale);
        Var(ImGuiStyleVar.ScrollbarRounding, 4f * scale);
        Var(ImGuiStyleVar.GrabRounding, 4f * scale);
        Var(ImGuiStyleVar.TabRounding, 4f * scale);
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
