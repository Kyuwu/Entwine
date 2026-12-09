using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;

namespace Entwine.Preview;

/// <summary>
/// A pretend screen: an ImGui context with Dalamud's own fonts, a size, a mouse, and a way to save what was
/// drawn as a picture.
/// </summary>
internal sealed unsafe class Screen
{
    /// <summary> Dalamud draws its text at this size before the user's own scaling. </summary>
    public const float FontSize = 17f;

    public readonly int Width;
    public readonly int Height;
    public readonly ImFontPtr TextFont;
    public readonly ImFontPtr IconFont;

    private readonly Dictionary<nint, Texture> textures = new();
    private readonly Raster raster;

    private struct RawVector
    {
#pragma warning disable CS0649 // filled by ImGui, read through a pointer
        public int Size;
        public int Capacity;
        public void* Data;
#pragma warning restore CS0649
    }

    /// <param name="scale"> The size people set for Dalamud's windows: 1 is the usual, 1.5 is large. </param>
    public Screen(int width, int height, string fontFolder, float scale = 1f)
    {
        Width = width;
        Height = height;
        raster = new Raster(width, height);

        ImGui.SetCurrentContext(ImGui.CreateContext());
        var io = ImGui.GetIO();
        io.Handle->IniFilename = null;
        io.DisplaySize = new Vector2(width, height);
        io.DeltaTime = 1f / 60f;

        // Dalamud scales its fonts and tells plugins by how much; the windows scale everything else themselves.
        Entwine.Windows.Theme.ScaleSource = () => scale;

        // Western letters, punctuation and the few signs a window may use.
        TextFont = AddFont(io, Path.Combine(fontFolder, "NotoSansCJKjp-Medium.otf"), FontSize * scale, [0x0020, 0x00FF, 0x2010, 0x2027, 0x2190, 0x2193, 0]);
        IconFont = AddFont(io, Path.Combine(fontFolder, "FontAwesomeFreeSolid.otf"), FontSize * scale, [0xE000, 0xF8FF, 0]);
        io.Fonts.Build();

        var atlasTextures = (RawVector*)&io.Fonts.Handle->Textures;
        for (var i = 0; i < atlasTextures->Size; i++)
        {
            byte* pixels = null;
            int texWidth = 0, texHeight = 0, bytesPerPixel = 0;
            ImGui.GetTexDataAsRGBA32(io.Fonts, i, &pixels, &texWidth, &texHeight, ref bytesPerPixel);

            ImTextureID id = default;
            *(nint*)&id = i + 1;
            ImGui.SetTexID(io.Fonts, i, id);
            textures[i + 1] = new Texture { Width = texWidth, Height = texHeight, Pixels = (uint*)pixels };
        }
    }

    private static ImFontPtr AddFont(ImGuiIOPtr io, string file, float size, ushort[] ranges)
    {
        if (!File.Exists(file))
            throw new FileNotFoundException("A font Dalamud ships with was not found.", file);

        // The atlas reads the ranges when it is built, so they have to outlive this call.
        var kept = (ushort*)NativeMemory.Alloc((nuint)(ranges.Length * sizeof(ushort)));
        for (var i = 0; i < ranges.Length; i++)
            kept[i] = ranges[i];

        // The values ImGui's own constructor gives a font, which the plain struct does not have.
        var config = new ImFontConfig
        {
            FontDataOwnedByAtlas = 1,
            OversampleH = 2,
            OversampleV = 2,
            GlyphMaxAdvanceX = float.MaxValue,
            RasterizerMultiply = 1f,
            RasterizerGamma = 1.4f,
            EllipsisChar = ushort.MaxValue,
        };

        return ImGui.AddFontFromFileTTF(io.Fonts, file, size, new ImFontConfigPtr(&config), kept);
    }

    /// <summary> Where the mouse is, for things that look different under it. Off the screen by default. </summary>
    public void MoveMouse(Vector2 to) => ImGui.GetIO().AddMousePosEvent(to.X, to.Y);

    /// <summary> Holds the left mouse button down at a place. The frame after, let it go with <see cref="Release"/>. </summary>
    public void Press(Vector2 at)
    {
        var io = ImGui.GetIO();
        io.AddMousePosEvent(at.X, at.Y);
        io.AddMouseButtonEvent(0, true);
    }

    public void Release() => ImGui.GetIO().AddMouseButtonEvent(0, false);

    /// <summary> Turns the mouse wheel with the mouse at a place. Negative scrolls down. </summary>
    public void Wheel(Vector2 at, float amount)
    {
        var io = ImGui.GetIO();
        io.AddMousePosEvent(at.X, at.Y);
        io.AddMouseWheelEvent(0f, amount);
    }

    public void Frame(Action draw)
    {
        ImGui.GetIO().DeltaTime = 1f / 60f;
        ImGui.NewFrame();
        ImGui.PushFont(TextFont);
        draw();
        ImGui.PopFont();
        ImGui.Render();
    }

    /// <summary> Saves the last frame over a soft backdrop that stands in for the game behind the windows. </summary>
    public void Save(string path)
    {
        raster.Backdrop(new Vector3(0.20f, 0.23f, 0.30f), new Vector3(0.11f, 0.12f, 0.16f));
        raster.Draw(ImGui.GetDrawData(), textures);
        Png.Save(path, Width, Height, raster.ToRgba());
    }

    /// <summary>
    /// Saves pieces of the last frame, each made bigger by a whole number, one under the other: to look closely at
    /// something small, such as the buttons of a title bar. Call after <see cref="Save"/>, which draws the frame.
    /// </summary>
    public void SaveCrops(string path, int zoom, params (Vector2 Min, Vector2 Max)[] pieces)
    {
        var whole = raster.ToRgba();
        const int gap = 6;
        var width = 0;
        var height = 0;
        foreach (var (min, max) in pieces)
        {
            width = Math.Max(width, (int)(max.X - min.X) * zoom);
            height += (int)(max.Y - min.Y) * zoom + gap;
        }

        var rgba = new byte[width * height * 4];
        for (var i = 0; i < rgba.Length; i += 4)
            (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = ((byte)18, (byte)18, (byte)22, (byte)255);

        var top = 0;
        foreach (var (min, max) in pieces)
        {
            var (x0, y0) = ((int)min.X, (int)min.Y);
            var (w, h) = ((int)(max.X - min.X), (int)(max.Y - min.Y));
            for (var y = 0; y < h * zoom; y++)
            {
                for (var x = 0; x < w * zoom; x++)
                {
                    var (sx, sy) = (x0 + x / zoom, y0 + y / zoom);
                    if (sx < 0 || sy < 0 || sx >= Width || sy >= Height)
                        continue;

                    Array.Copy(whole, (sy * Width + sx) * 4, rgba, ((top + y) * width + x) * 4, 4);
                }
            }

            top += h * zoom + gap;
        }

        Png.Save(path, width, height, rgba);
    }
}
