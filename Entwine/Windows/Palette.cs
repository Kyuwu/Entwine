using System;
using System.Numerics;

namespace Entwine.Windows;

/// <summary>
/// What a colour is for. The first five carry the names of the first look, pink and blue, and are roles rather than
/// hues: "Pink" is the main accent (you, what is on, what to press), "Blue" the second one (the others, what is
/// linked), whatever colours a look gives them.
/// </summary>
internal enum Tone
{
    // You, the others, and the two together.
    Pink,
    PinkBright,
    PinkDeep,
    Blue,
    Lilac,

    // Signals.
    Good,
    Warn,
    Bad,

    // Text.
    Text,
    Muted,
    Faint,

    // Surfaces, from the back to the front.
    Window,
    Sidebar,
    Card,
    Raised,
    RaisedHover,
    Line,

    // What ImGui's own controls need besides those.
    Popup,
    Pressed,
    Title,
    TitleActive,
    Scroll,
    ScrollHover,

    /// <summary> A slider's grab: dark enough for the number that runs over it. </summary>
    Grab,

    /// <summary> Words and icons on a fill of the main accent, such as the button to press. </summary>
    OnAccent,

    /// <summary> The knob of a switch that is on. </summary>
    Knob,
}

/// <summary>
/// One whole look: a colour for every <see cref="Tone"/>, and how much the control that is on glows. The windows never
/// read a palette; they read <see cref="Theme"/>, which shows one of these or, for a moment, a mix of two.
/// </summary>
internal sealed class Palette
{
    public static readonly int Tones = Enum.GetValues<Tone>().Length;

    private readonly Vector4[] tones = new Vector4[Tones];

    public Palette(string name) => Name = name;

    public string Name { get; }

    /// <summary> How strong the soft halo round the control that is on is: 0 is none, 1 is all of it. </summary>
    public float Glow { get; set; }

    public Vector4 this[Tone tone]
    {
        get => tones[(int)tone];
        set => tones[(int)tone] = value;
    }

    /// <summary> Takes on every colour of another. </summary>
    public void CopyFrom(Palette other)
    {
        Array.Copy(other.tones, tones, tones.Length);
        Glow = other.Glow;
    }

    /// <summary>
    /// Becomes the look that lies between two others: 0 is the first, 1 the second. Words on the accent and the knob
    /// of a switch are never mixed, as a mix of light and dark ink would sink into the accent behind it: each is the
    /// one of the two looks' own that stands out more against the accent as it is at that moment.
    /// </summary>
    public void Mix(Palette from, Palette to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        for (var i = 0; i < tones.Length; i++)
            tones[i] = Vector4.Lerp(from.tones[i], to.tones[i], t);
        Glow = from.Glow + (to.Glow - from.Glow) * t;

        var accent = this[Tone.Pink];
        foreach (var ink in Inks)
            this[ink] = Contrast(from[ink], accent) >= Contrast(to[ink], accent) ? from[ink] : to[ink];
    }

    /// <summary> What is drawn on the accent itself, and so is never mixed. </summary>
    private static readonly Tone[] Inks = [Tone.OnAccent, Tone.Knob];

    /// <summary> How far apart two colours are to the eye, from 1 (the same) to 21 (black on white), as WCAG counts it. </summary>
    public static float Contrast(Vector4 a, Vector4 b)
    {
        static float Linear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        static float Luminance(Vector4 v) => 0.2126f * Linear(v.X) + 0.7152f * Linear(v.Y) + 0.0722f * Linear(v.Z);
        var (la, lb) = (Luminance(a), Luminance(b));
        return (MathF.Max(la, lb) + 0.05f) / (MathF.Min(la, lb) + 0.05f);
    }

    /// <summary> Entwine's everyday look: pink for you, blue for the others, on a quiet dark surface. </summary>
    public static readonly Palette Entwine = new("Entwine")
    {
        [Tone.Pink] = Rgb(0xFF, 0x7E, 0xB6),
        [Tone.PinkBright] = Rgb(0xFF, 0xA3, 0xCC),
        [Tone.PinkDeep] = Rgb(0xD9, 0x4F, 0x8F),
        [Tone.Blue] = Rgb(0x6C, 0xC6, 0xFF),
        [Tone.Lilac] = Rgb(0xB9, 0xA4, 0xFF),

        [Tone.Good] = Rgb(0x6E, 0xE7, 0xB0),
        [Tone.Warn] = Rgb(0xFF, 0xCB, 0x6B),
        [Tone.Bad] = Rgb(0xFF, 0x6B, 0x81),

        [Tone.Text] = Rgb(0xF4, 0xF2, 0xFA),
        [Tone.Muted] = Rgb(0xA3, 0x9F, 0xBA),
        [Tone.Faint] = Rgb(0x6F, 0x6B, 0x87),

        [Tone.Window] = Rgb(0x14, 0x12, 0x1C, 247),
        [Tone.Sidebar] = Rgb(0x10, 0x0F, 0x17),
        [Tone.Card] = Rgb(0x1D, 0x1B, 0x29),
        [Tone.Raised] = Rgb(0x29, 0x26, 0x3A),
        [Tone.RaisedHover] = Rgb(0x35, 0x31, 0x4B),
        [Tone.Line] = Rgb(0x34, 0x31, 0x48),

        [Tone.Popup] = Rgb(0x19, 0x17, 0x24, 252),
        [Tone.Pressed] = Rgb(0x40, 0x3B, 0x5A),
        [Tone.Title] = Rgb(0x10, 0x0F, 0x17),
        [Tone.TitleActive] = Rgb(0x1B, 0x18, 0x28),
        [Tone.Scroll] = Rgb(0x3A, 0x36, 0x52),
        [Tone.ScrollHover] = Rgb(0x4A, 0x45, 0x68),

        [Tone.Grab] = Rgb(0xD9, 0x4F, 0x8F),
        [Tone.OnAccent] = Rgb(0xFF, 0xFF, 0xFF),
        [Tone.Knob] = Rgb(0xFF, 0xFF, 0xFF),
        Glow = 0f,
    };

    /// <summary>
    /// The look while two are intimate: deep wine red surfaces, warm gold where pink is, soft rose where blue is,
    /// orchid where lilac is, ivory text, and a gentle glow on the control that is on. Calm rather than bright; every text reads on every
    /// surface (the preview checks the contrast of each pair).
    /// </summary>
    public static readonly Palette Intimate = new("Intimate")
    {
        [Tone.Pink] = Rgb(0xE2, 0xBC, 0x7A),
        [Tone.PinkBright] = Rgb(0xF3, 0xD9, 0xA4),
        [Tone.PinkDeep] = Rgb(0xB9, 0x8A, 0x45),
        [Tone.Blue] = Rgb(0xF0, 0xA6, 0xB4),
        [Tone.Lilac] = Rgb(0xD8, 0xA2, 0xCF),

        [Tone.Good] = Rgb(0x9E, 0xD9, 0xA8),
        [Tone.Warn] = Rgb(0xF5, 0xA0, 0x5A),
        [Tone.Bad] = Rgb(0xFF, 0x7A, 0x70),

        [Tone.Text] = Rgb(0xF8, 0xED, 0xE4),
        [Tone.Muted] = Rgb(0xC9, 0xA9, 0xAA),
        [Tone.Faint] = Rgb(0x9C, 0x7C, 0x84),

        [Tone.Window] = Rgb(0x24, 0x0B, 0x13, 247),
        [Tone.Sidebar] = Rgb(0x1C, 0x08, 0x0E),
        [Tone.Card] = Rgb(0x31, 0x11, 0x1B),
        [Tone.Raised] = Rgb(0x43, 0x1A, 0x26),
        [Tone.RaisedHover] = Rgb(0x54, 0x23, 0x30),
        [Tone.Line] = Rgb(0x5A, 0x2C, 0x38),

        [Tone.Popup] = Rgb(0x2A, 0x0E, 0x17, 252),
        [Tone.Pressed] = Rgb(0x65, 0x2A, 0x3A),
        [Tone.Title] = Rgb(0x1C, 0x08, 0x0E),
        [Tone.TitleActive] = Rgb(0x2C, 0x0E, 0x18),
        [Tone.Scroll] = Rgb(0x5C, 0x2B, 0x39),
        [Tone.ScrollHover] = Rgb(0x70, 0x38, 0x4A),

        [Tone.Grab] = Rgb(0x96, 0x58, 0x2E),
        [Tone.OnAccent] = Rgb(0x2A, 0x0C, 0x14),
        [Tone.Knob] = Rgb(0x2A, 0x0C, 0x14),
        Glow = 1f,
    };

    private static Vector4 Rgb(int r, int g, int b, int a = 255) => new(r / 255f, g / 255f, b / 255f, a / 255f);
}
