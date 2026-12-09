using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace Entwine.Windows;

/// <summary>
/// Entwine's own look. Two colours that meet: pink stands for you, blue for the others, and where the two run
/// into each other something is linked. Everything else is a quiet dark surface for them to show on.
/// Which colours those are is the look in use (<see cref="Palette"/>): the everyday pink and blue, or the wine red
/// and gold of the intimate mode. <see cref="Use"/> changes it, and every colour here follows.
/// </summary>
internal static class Theme
{
    // ---- the look in use ----

    /// <summary> How long one look takes to turn into another, in seconds. </summary>
    public const float FadeTime = 0.6f;

    private static Palette target = Palette.Entwine;
    private static readonly Palette before = Copy(Palette.Entwine);
    private static readonly Palette shown = Copy(Palette.Entwine);
    private static float fade = 1f;

    /// <summary> The look in use, or the one the windows are on their way to. </summary>
    public static Palette Look => target;

    /// <summary> How far the windows are on their way to <see cref="Look"/>: 1 is there. </summary>
    public static float Fade => fade;

    /// <summary> How much the control that is on glows right now: 0 in the everyday look, and while Entwine is off. </summary>
    public static float Glow => shown.Glow * Life;

    /// <summary>
    /// Changes the look. The colours cross over in <see cref="FadeTime"/>, starting from whatever is shown right
    /// now, so changing back half way does not jump. This is the one place a look is chosen: every colour below
    /// reads what is shown, and no window needs to know.
    /// </summary>
    public static void Use(Palette look)
    {
        if (ReferenceEquals(look, target))
            return;

        before.CopyFrom(shown);
        target = look;
        fade = 0f;
    }

    /// <summary> A look at once, with nothing in between: as the plugin loads, and for a picture. </summary>
    public static void Snap(Palette look)
    {
        target = look;
        fade = 1f;
        shown.CopyFrom(look);
    }

    /// <summary> Once a frame: a step of the way from one look to the other, slow at both ends. </summary>
    private static void Cross(float dt)
    {
        if (fade >= 1f)
            return;

        fade = MathF.Min(1f, fade + dt / FadeTime);
        if (fade >= 1f || !float.IsFinite(fade))
        {
            fade = 1f;
            shown.CopyFrom(target);
            return;
        }

        shown.Mix(before, target, fade * fade * (3f - 2f * fade));
    }

    private static Palette Copy(Palette look)
    {
        var copy = new Palette("shown");
        copy.CopyFrom(look);
        return copy;
    }

    /// <summary>
    /// The colours as they are while Entwine is on. The window's own colours below start from these and go gray while
    /// the main switch is off; what has to keep its colour whatever the switch says (the main switch itself, toasts,
    /// the guide's outline) takes them from here.
    /// </summary>
    public static class Full
    {
        // You, the others, and the two together.
        public static Vector4 Pink => shown[Tone.Pink];
        public static Vector4 PinkBright => shown[Tone.PinkBright];
        public static Vector4 PinkDeep => shown[Tone.PinkDeep];
        public static Vector4 Blue => shown[Tone.Blue];
        public static Vector4 Lilac => shown[Tone.Lilac];

        // Signals.
        public static Vector4 Good => shown[Tone.Good];
        public static Vector4 Warn => shown[Tone.Warn];
        public static Vector4 Bad => shown[Tone.Bad];

        // Text.
        public static Vector4 Text => shown[Tone.Text];
        public static Vector4 Muted => shown[Tone.Muted];
        public static Vector4 Faint => shown[Tone.Faint];

        // Surfaces, from the back to the front.
        public static Vector4 Window => shown[Tone.Window];
        public static Vector4 Sidebar => shown[Tone.Sidebar];
        public static Vector4 Card => shown[Tone.Card];
        public static Vector4 Raised => shown[Tone.Raised];
        public static Vector4 RaisedHover => shown[Tone.RaisedHover];
        public static Vector4 Line => shown[Tone.Line];

        // What ImGui's own controls need besides those.
        public static Vector4 Popup => shown[Tone.Popup];
        public static Vector4 Pressed => shown[Tone.Pressed];
        public static Vector4 Title => shown[Tone.Title];
        public static Vector4 TitleActive => shown[Tone.TitleActive];
        public static Vector4 Scroll => shown[Tone.Scroll];
        public static Vector4 ScrollHover => shown[Tone.ScrollHover];
        public static Vector4 Grab => shown[Tone.Grab];
        public static Vector4 OnAccent => shown[Tone.OnAccent];
        public static Vector4 Knob => shown[Tone.Knob];

        /// <summary> A colour between pink and blue: 0 is pink, 1 is blue. </summary>
        public static Vector4 Blend(float t) => Vector4.Lerp(Pink, Blue, Math.Clamp(t, 0f, 1f));
    }

    // You, the others, and the two together.
    public static Vector4 Pink => Alive(Full.Pink);
    public static Vector4 PinkBright => Alive(Full.PinkBright);
    public static Vector4 PinkDeep => Alive(Full.PinkDeep);
    public static Vector4 Blue => Alive(Full.Blue);
    public static Vector4 Lilac => Alive(Full.Lilac);

    // Signals. A warning and a fault keep half their colour while Entwine is off: a real problem still reads as one.
    public static Vector4 Good => Alive(Full.Good);
    public static Vector4 Warn => Alive(Full.Warn, 0.5f);
    public static Vector4 Bad => Alive(Full.Bad, 0.5f);

    // Text.
    public static Vector4 Text => Alive(Full.Text);
    public static Vector4 Muted => Alive(Full.Muted);
    public static Vector4 Faint => Alive(Full.Faint);

    // Surfaces, from the back to the front.
    public static Vector4 Window => Alive(Full.Window);
    public static Vector4 Sidebar => Alive(Full.Sidebar);
    public static Vector4 Card => Alive(Full.Card);
    public static Vector4 Raised => Alive(Full.Raised);
    public static Vector4 RaisedHover => Alive(Full.RaisedHover);
    public static Vector4 Line => Alive(Full.Line);

    /// <summary> Words and icons on a fill of the main accent, such as the button to press. </summary>
    public static Vector4 OnAccent => Alive(Full.OnAccent);

    /// <summary> The knob of a switch that is on. </summary>
    public static Vector4 Knob => Alive(Full.Knob);

    /// <summary> The main switch's colour, on and off: the one thing that never goes gray. </summary>
    public static Vector4 MainSwitch => Vector4.Lerp(Full.Pink, Full.Blue, 0.15f);

    // ---- gray while off ----

    /// <summary>
    /// How much colour the windows have: 1 while Entwine is on, 0 while the main switch is off, and on the way between
    /// the two for a moment after it is flipped. Off, everything is gray, so a glance says that nothing is happening,
    /// and the one thing still in colour is the switch that changes it.
    /// </summary>
    public static float Life { get; private set; } = 1f;

    /// <summary> How long the colour takes to come or go, in seconds, near enough. </summary>
    private const float LifeTime = 0.5f;

    /// <summary> Once a frame: lets the colour come in or go out toward where the main switch is. </summary>
    public static void Tick(bool on, float dt)
    {
        var target = on ? 1f : 0f;
        if (!(dt > 0f) || !float.IsFinite(dt))
            return;

        Cross(dt);

        // Most of the way in the time given, then there.
        Life += (target - Life) * (1f - MathF.Exp(-dt * 3f / LifeTime));
        if (MathF.Abs(target - Life) < 0.004f || !float.IsFinite(Life))
            Life = target;
    }

    /// <summary> Colour or gray at once, with nothing in between: as the plugin loads, and for a picture. </summary>
    public static void Snap(bool on) => Life = on ? 1f : 0f;

    /// <summary>
    /// Full colour for one window that is a message rather than a look at what Entwine is doing, whatever the main
    /// switch says. Returns what to hand to <see cref="Rest"/> once that window is drawn.
    /// </summary>
    public static float Wake()
    {
        var was = Life;
        Life = 1f;
        return was;
    }

    /// <summary> Back to the colour the windows had before <see cref="Wake"/>. </summary>
    public static void Rest(float was) => Life = was;

    /// <summary>
    /// A colour as the windows show it now: itself while Entwine is on, a gray of the same lightness while it is off.
    /// <paramref name="keep"/> is the share of its colour it keeps even then.
    /// </summary>
    public static Vector4 Alive(Vector4 colour, float keep = 0f)
    {
        var share = keep + (1f - keep) * Life;
        if (share >= 1f)
            return colour;

        var gray = colour.X * 0.299f + colour.Y * 0.587f + colour.Z * 0.114f;
        return new Vector4(gray + (colour.X - gray) * share, gray + (colour.Y - gray) * share, gray + (colour.Z - gray) * share, colour.W);
    }

    /// <summary> Puts the icon font in place until the returned object is disposed. Set by whoever hosts the windows. </summary>
    public static Func<IDisposable>? PushIconFont;

    private static int colours;
    private static int vars;

    /// <summary> The room left and right of the words on a framed control, before scaling. </summary>
    private const float FramePadX = 9f;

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
        Colour(ImGuiCol.ChildBg, Alive(Rgb(0, 0, 0, 0)));
        Colour(ImGuiCol.PopupBg, Alive(Full.Popup));
        Colour(ImGuiCol.Border, Line);
        Colour(ImGuiCol.FrameBg, Raised);
        Colour(ImGuiCol.FrameBgHovered, RaisedHover);
        Colour(ImGuiCol.FrameBgActive, Alive(Full.Pressed));
        Colour(ImGuiCol.TitleBg, Alive(Full.Title));
        Colour(ImGuiCol.TitleBgActive, Alive(Full.TitleActive));
        Colour(ImGuiCol.TitleBgCollapsed, Alive(Full.Title));
        Colour(ImGuiCol.ScrollbarBg, Alive(Rgb(0, 0, 0, 0)));
        Colour(ImGuiCol.ScrollbarGrab, Alive(Full.Scroll));
        Colour(ImGuiCol.ScrollbarGrabHovered, Alive(Full.ScrollHover));
        Colour(ImGuiCol.ScrollbarGrabActive, PinkDeep);
        Colour(ImGuiCol.CheckMark, Pink);
        // Darker than the accent, so the white number a slider shows stays readable where it runs over the grab.
        Colour(ImGuiCol.SliderGrab, Alive(Full.Grab));
        Colour(ImGuiCol.SliderGrabActive, Pink);
        Colour(ImGuiCol.Button, Raised);
        Colour(ImGuiCol.ButtonHovered, RaisedHover);
        Colour(ImGuiCol.ButtonActive, PinkDeep);
        Colour(ImGuiCol.Header, Raised);
        Colour(ImGuiCol.HeaderHovered, RaisedHover);
        Colour(ImGuiCol.HeaderActive, Alive(Full.Pressed));
        Colour(ImGuiCol.Separator, Line);
        Colour(ImGuiCol.SeparatorHovered, Pink);
        Colour(ImGuiCol.SeparatorActive, PinkBright);
        Colour(ImGuiCol.ResizeGrip, Alive(Rgb(0, 0, 0, 0)));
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
        Var(ImGuiStyleVar.FramePadding, new Vector2(FramePadX, 5f) * scale);
        Var(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 7f) * scale);

        // Dalamud lines up its own title-bar buttons (the window menu, and a window's extra buttons) from the right
        // edge, ItemInnerSpacing.X apart, but leaves out the FramePadding.X that ImGui keeps right of the close
        // button. With the inner spacing any narrower than the frame padding, the first of them lands on the close
        // button. As wide as the frame padding, they sit just as they do in Dalamud's own windows.
        Var(ImGuiStyleVar.ItemInnerSpacing, new Vector2(FramePadX, 4f) * scale);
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
