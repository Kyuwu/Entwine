using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Dalamud.Bindings.ImGui;
using Entwine.Windows;

[assembly: SupportedOSPlatform("browser")]

namespace Entwine.WebPreview;

/// <summary> What the page's worker (web/site/live/worker.js) calls: the screen, its mouse and keys, and what to draw. </summary>
internal static unsafe partial class Program
{
    /// <summary> Dalamud draws its text at this size before the user's own scaling. </summary>
    private const float FontSize = 17f;

    private static Stage stage = null!;
    private static byte[] text = [], icons = [];
    private static ImFontPtr textFont, iconFont;
    private static float scale = 1f;
    private static bool narrow;

    private static byte[] vertices = new byte[1 << 18];
    private static uint[] indices = new uint[1 << 16];
    private static float[] commands = new float[1 << 10];

    public static void Main() { }

    /// <summary> Numbers for the page: "vertices", "indices" and "commands" of a frame, or a "texture". The memory is only good during the call. </summary>
    [JSImport("take", "stage")]
    private static partial void Take(string what, [JSMarshalAs<JSType.MemoryView>] Span<byte> numbers, int wide, int high);

    /// <summary> One picture on the page with windows of the plugin in it: ImGui's own state for it, and what is drawn there. </summary>
    private sealed class View
    {
        public required ImGuiContextPtr Context;

        /// <summary> Draws a frame; true when the stage at the top of the page should come into sight. </summary>
        public required Func<float, bool> Draw;
    }

    private static readonly Dictionary<string, View> views = new();
    private static Menu? menu;

    /// <summary> Takes Dalamud's two fonts, and how many pixels one of the windows' is. </summary>
    [JSExport]
    internal static void Start(byte[] textFile, byte[] iconFile, double pixels)
    {
        (text, icons) = (textFile, iconFile);
        Theme.ScaleSource = () => scale;
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(iconFont);
            return FontPop.Instance;
        };
        scale = (float)pixels;
    }

    /// <summary> Opens a picture: "stage", or a window on its own. All share the letters. </summary>
    [JSExport]
    internal static void Open(string name, double width, double height)
    {
        var first = views.Count == 0;
        var context = first ? ImGui.CreateContext() : ImGui.CreateContext(fonts);
        ImGui.SetCurrentContext(context);
        var io = ImGui.GetIO();
        io.Handle->IniFilename = null;
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset | ImGuiBackendFlags.HasMouseCursors;
        io.DisplaySize = new Vector2((float)width, (float)height);
        if (first)
        {
            fonts = io.Fonts;
            Fonts();
        }

        narrow = name == "stage" ? width / scale < 860 : narrow;
        stage ??= new Stage(narrow);
        views[name] = new View
        {
            Context = context,
            Draw = name switch
            {
                "stage" => dt =>
                {
                    stage.Step(dt);
                    stage.Draw(dt, scale, textFont);
                    return false;
                },
                "menu" => dt =>
                {
                    (menu ??= new Menu()).Draw(dt);
                    return false;
                },
                _ => dt => stage.DrawBeside(name, dt),
            },
        };
    }

    private sealed class FontPop : IDisposable
    {
        public static readonly FontPop Instance = new();

        public void Dispose() => ImGui.PopFont();
    }

    [JSExport]
    internal static void Resize(string name, double width, double height)
    {
        On(name);
        ImGui.GetIO().DisplaySize = new Vector2((float)width, (float)height);
    }

    /// <summary> The page is shown bigger or smaller, or on another screen: everything is drawn at that size. </summary>
    [JSExport]
    internal static void Scale(double pixels)
    {
        if (MathF.Abs((float)pixels - scale) < 0.01f)
            return;

        scale = (float)pixels;
        if (views.Count > 0)
            Fonts();
    }

    private static void On(string name) => ImGui.SetCurrentContext(views[name].Context);

    private static ImFontAtlasPtr fonts;

    /// <summary> Draws the letters at the size they show at, so they are sharp on any screen. </summary>
    private static void Fonts()
    {
        fonts.Clear();
        textFont = Font(fonts, text, [0x0020, 0x00FF, 0x2010, 0x2027, 0x2190, 0x2193, 0]);
        iconFont = Font(fonts, icons, [0xE000, 0xF8FF, 0]);
        fonts.Build();
        var pages = (Growing*)&fonts.Handle->Textures;
        for (var i = 0; i < pages->Size; i++)
        {
            byte* pixels = null;
            int wide = 0, high = 0, each = 0;
            ImGui.GetTexDataAsRGBA32(fonts, i, &pixels, &wide, &high, ref each);
            ImTextureID id = default;
            *(nint*)&id = i + 1;
            ImGui.SetTexID(fonts, i, id);
            Take("texture", new Span<byte>(pixels, wide * high * 4), wide, high);
        }
    }

    private static ImFontPtr Font(ImFontAtlasPtr atlas, byte[] file, ushort[] ranges)
    {
        // ImGui keeps both and frees the file itself.
        var kept = (ushort*)NativeMemory.Alloc((nuint)(ranges.Length * sizeof(ushort)));
        ranges.CopyTo(new Span<ushort>(kept, ranges.Length));
        var bytes = (byte*)ImGui.MemAlloc((nuint)file.Length);
        file.CopyTo(new Span<byte>(bytes, file.Length));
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
        return atlas.AddFontFromMemoryTTF(new ReadOnlySpan<byte>(bytes, file.Length), FontSize * scale, new ImFontConfigPtr(&config), kept);
    }

    /// <summary> ImGui's growing array as it lies in memory. </summary>
    private struct Growing
    {
#pragma warning disable CS0649 // filled by ImGui, read through a pointer
        public int Size;
        public int Capacity;
        public void* Data;
#pragma warning restore CS0649
    }

    /// <summary> One frame of a picture. Gives what the page needs to know: 1 the mouse is on something of the plugin's, 2 it wants the keys, 4 a window is open,
    /// 8 the stage should come into sight, and from 256 on the mouse's look. </summary>
    [JSExport]
    internal static int Frame(string name, double seconds)
    {
        On(name);
        var dt = Math.Clamp((float)seconds, 0.001f, 0.05f);
        var io = ImGui.GetIO();
        io.DeltaTime = dt;
        ImGui.NewFrame();
        ImGui.PushFont(textFont);
        var up = views[name].Draw(dt);
        ImGui.PopFont();
        var look = (int)ImGui.GetMouseCursor();
        ImGui.Render();
        Send(ImGui.GetDrawData().Handle);
        return (io.WantCaptureMouse ? 1 : 0) | (io.WantTextInput || io.WantCaptureKeyboard ? 2 : 0) | (name != "stage" || stage.WindowOpen ? 4 : 0) | (up ? 8 : 0) | (look + 1) << 8;
    }

    /// <summary> Hands a frame over in three pieces: every point, every triangle, and what to draw of them with which texture and where. </summary>
    private static void Send(ImDrawData* data)
    {
        var (points, corners, steps) = (0, 0, 0);
        for (var n = 0; n < data->CmdListsCount; n++)
        {
            var list = data->CmdLists[n];
            var from = (Growing*)&list->VtxBuffer;
            var order = (Growing*)&list->IdxBuffer;
            var does = (Growing*)&list->CmdBuffer;
            Room(ref vertices, (points + from->Size) * sizeof(ImDrawVert));
            new Span<byte>(from->Data, from->Size * sizeof(ImDrawVert)).CopyTo(vertices.AsSpan(points * sizeof(ImDrawVert)));
            Room(ref indices, corners + order->Size);
            Room(ref commands, (steps + does->Size) * 7);
            for (var c = 0; c < does->Size; c++)
            {
                var step = (ImDrawCmd*)does->Data + c;
                if (step->UserCallback != null || step->ElemCount == 0)
                    continue;

                var clip = step->ClipRect;
                var to = commands.AsSpan(steps++ * 7, 7);
                (to[0], to[1], to[2], to[3]) = (clip.X, clip.Y, clip.Z, clip.W);
                (to[4], to[5], to[6]) = ((float)*(nint*)&step->TextureId, corners, step->ElemCount);
                var first = (ushort*)order->Data + step->IdxOffset;
                for (var i = 0u; i < step->ElemCount; i++)
                    indices[corners++] = (uint)points + step->VtxOffset + first[i];
            }

            points += from->Size;
        }

        Take("vertices", vertices.AsSpan(0, points * sizeof(ImDrawVert)), 0, 0);
        Take("indices", MemoryMarshal.AsBytes(indices.AsSpan(0, corners)), 0, 0);
        Take("commands", MemoryMarshal.AsBytes(commands.AsSpan(0, steps * 7)), 0, 0);
    }

    private static void Room<T>(ref T[] array, int needed)
    {
        if (array.Length < needed)
            Array.Resize(ref array, Math.Max(needed, array.Length * 2));
    }

    // ---- the mouse and the keys -------------------------------------------------------------------------------------------------------------------------------

    [JSExport]
    internal static void Point(string name, double x, double y)
    {
        On(name);
        ImGui.GetIO().AddMousePosEvent((float)x, (float)y);
    }

    [JSExport]
    internal static void Button(string name, int button, bool down)
    {
        On(name);
        ImGui.GetIO().AddMouseButtonEvent(button, down);
    }

    [JSExport]
    internal static void Wheel(string name, double x, double y)
    {
        On(name);
        ImGui.GetIO().AddMouseWheelEvent((float)x, (float)y);
    }

    [JSExport]
    internal static void Zoom(double by) => stage.Zoom((float)by);

    private static readonly Dictionary<string, ImGuiKey> Keys = new()
    {
        ["Tab"] = ImGuiKey.Tab, ["ArrowLeft"] = ImGuiKey.LeftArrow, ["ArrowRight"] = ImGuiKey.RightArrow, ["ArrowUp"] = ImGuiKey.UpArrow, ["ArrowDown"] = ImGuiKey.DownArrow,
        ["PageUp"] = ImGuiKey.PageUp, ["PageDown"] = ImGuiKey.PageDown, ["Home"] = ImGuiKey.Home, ["End"] = ImGuiKey.End, ["Delete"] = ImGuiKey.Delete,
        ["Backspace"] = ImGuiKey.Backspace, ["Enter"] = ImGuiKey.Enter, ["Escape"] = ImGuiKey.Escape, [" "] = ImGuiKey.Space,
        ["a"] = ImGuiKey.A, ["c"] = ImGuiKey.C, ["v"] = ImGuiKey.V, ["x"] = ImGuiKey.X, ["y"] = ImGuiKey.Y, ["z"] = ImGuiKey.Z,
    };

    [JSExport]
    internal static void Key(string name, string key, bool down, bool ctrl, bool shift, bool alt)
    {
        On(name);
        var io = ImGui.GetIO();
        io.AddKeyEvent(ImGuiKey.ModCtrl, ctrl);
        io.AddKeyEvent(ImGuiKey.ModShift, shift);
        io.AddKeyEvent(ImGuiKey.ModAlt, alt);
        if (Keys.TryGetValue(key.Length == 1 ? key.ToLowerInvariant() : key, out var known))
            io.AddKeyEvent(known, down);
        if (down && !ctrl && key.Length == 1)
            io.AddInputCharacter(key[0]);
    }

    /// <summary> The page's own buttons: windows, and what the two do together. </summary>
    [JSExport]
    internal static void Ask(string what)
    {
        On("stage");
        if (what == "over")
            stage = new Stage(narrow);
        else
            stage.Ask(what);
    }

    /// <summary> For checks from outside the page. </summary>
    [JSExport]
    internal static string State() => stage.State();

    [JSExport]
    internal static double[] Shows(int who, string bone)
    {
        var at = stage.Shows(who, bone);
        return [at.X, at.Y];
    }
}
