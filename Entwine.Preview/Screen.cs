using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;

namespace Entwine.Preview;

/// <summary> A pretend screen: an ImGui context with Dalamud's own fonts, a size, a mouse, and a way to save what was drawn as a picture. </summary>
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

    public Screen(int width, int height, string fontFolder, float scale = 1f)
    {
        Width = width;
        Height = height;
        raster = new Raster(width, height);

        var context = ImGui.CreateContext();
        ImGui.SetCurrentContext(context);
        Drop(context);
        var io = ImGui.GetIO();
        io.Handle->IniFilename = null;
        io.DisplaySize = new Vector2(width, height);
        io.DeltaTime = 1f / 60f;

        // As Dalamud's own renderer says of itself: a list with more corners than its numbers reach goes on in a new part.
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;

        Entwine.Windows.Theme.ScaleSource = () => scale;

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

    /// <summary> The plugin's own pictures, for every screen alike, under numbers no font has. </summary>
    public static readonly Dictionary<nint, Texture> Pictures = new();

    private static readonly Dictionary<string, nint> pictureIds = new(StringComparer.Ordinal);

    /// <summary> One of the plugin's pictures as a texture, as Dalamud gives it in the game; null where the plugin has none by that name. </summary>
    public static ImTextureID? Picture(string name)
    {
        if (!pictureIds.TryGetValue(name, out var number))
        {
            using var stream = typeof(Changelog).Assembly.GetManifestResourceStream(Changelog.PictureResource(name));
            if (stream == null || Png.Load(stream) is not { } read)
                return null;

            var pixels = (uint*)NativeMemory.Alloc((nuint)read.Rgba.Length);
            Marshal.Copy(read.Rgba, 0, (nint)pixels, read.Rgba.Length);
            pictureIds[name] = number = 1000 + pictureIds.Count;
            Pictures[number] = new Texture { Width = read.Width, Height = read.Height, Pixels = pixels };
        }

        ImTextureID id = default;
        *(nint*)&id = number;
        return id;
    }

    private static readonly Queue<ImGuiContextPtr> Alive = new();

    /// <summary> Frees the screens from before the last few: each holds its own fonts, and hundreds of them took 17 GB. </summary>
    private static void Drop(ImGuiContextPtr newest)
    {
        Alive.Enqueue(newest);
        while (Alive.Count > 4)
            ImGui.DestroyContext(Alive.Dequeue());
        ImGui.SetCurrentContext(newest);
    }

    private static ImFontPtr AddFont(ImGuiIOPtr io, string file, float size, ushort[] ranges)
    {
        if (!File.Exists(file))
            throw new FileNotFoundException("A font Dalamud ships with was not found.", file);

        var kept = (ushort*)NativeMemory.Alloc((nuint)(ranges.Length * sizeof(ushort)));
        for (var i = 0; i < ranges.Length; i++)
            kept[i] = ranges[i];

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

    /// <summary> Where the mouse is, for things that look different under it. </summary>
    public void MoveMouse(Vector2 to) => ImGui.GetIO().AddMousePosEvent(to.X, to.Y);

    /// <summary> Holds the left mouse button down at a place. </summary>
    public void Press(Vector2 at)
    {
        var io = ImGui.GetIO();
        io.AddMousePosEvent(at.X, at.Y);
        io.AddMouseButtonEvent(0, true);
    }

    public void Release() => ImGui.GetIO().AddMouseButtonEvent(0, false);

    /// <summary> Presses or lets go of the middle mouse button. </summary>
    public void Middle(bool down) => ImGui.GetIO().AddMouseButtonEvent(2, down);

    /// <summary> Turns the mouse wheel with the mouse at a place. </summary>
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

    /// <summary> The last frame as numbers, to compare with another. </summary>
    public byte[] Picture()
    {
        raster.Backdrop(new Vector3(0.20f, 0.23f, 0.30f), new Vector3(0.11f, 0.12f, 0.16f));
        raster.Draw(ImGui.GetDrawData(), textures);
        return raster.ToRgba();
    }

    /// <summary> Saves the last frame over a soft backdrop that stands in for the game behind the windows. </summary>
    public void Save(string path)
    {
        raster.Backdrop(new Vector3(0.20f, 0.23f, 0.30f), new Vector3(0.11f, 0.12f, 0.16f));
        raster.Draw(ImGui.GetDrawData(), textures);
        Png.Save(path, Width, Height, raster.ToRgba());
    }

    /// <summary> Saves pieces of the last frame, each made bigger by a whole number, one under the other: to look closely at something small, such as the buttons of a title bar. </summary>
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
