using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;

namespace Entwine.Preview;

/// <summary> The words of the last frame, read back from the corners ImGui was given to draw: what really stands where, and how far it may show. </summary>
internal static unsafe class DrawnWords
{
    /// <summary> Words drawn in one go, or a sign. "Clip" is where they may show, "Window" the part of a window they belong to, and "Size" how large the letters are against the usual ones. </summary>
    internal readonly record struct Run(string Text, bool Sign, Vector2 Min, Vector2 Max, Vector4 Clip, string Window, float Size)
    {
        public Vector2 Middle => (Min + Max) * 0.5f;

        /// <summary> Something of it is to be seen at all. </summary>
        public bool Shows => MathF.Min(Max.X, Clip.Z) - MathF.Max(Min.X, Clip.X) > 0.5f && MathF.Min(Max.Y, Clip.W) - MathF.Max(Min.Y, Clip.Y) > 0.5f;

        /// <summary> Cut at its left or right, and cut at its top or bottom. </summary>
        public bool CutAcross => Min.X < Clip.X - 0.6f || Max.X > Clip.Z + 0.6f;

        public bool CutDown => Min.Y < Clip.Y - 0.6f || Max.Y > Clip.W + 0.6f;
    }

    /// <summary> A filled shape as it was drawn, by its outermost corners: the ground of a button, and much else. </summary>
    internal readonly record struct Ground(Vector2 Min, Vector2 Max, Vector4 Clip, string Window)
    {
        /// <summary> Cut at its left or right. The soft edge ImGui gives every shape, a pixel wide, does not count. </summary>
        public bool CutAcross => Min.X < Clip.X - 1.6f || Max.X > Clip.Z + 1.6f;

        /// <summary> These words stand on it. </summary>
        public bool Holds(in Run run) => run.Window == Window && run.Min.X >= Min.X - 0.5f && run.Max.X <= Max.X + 0.5f && run.Min.Y >= Min.Y - 0.5f && run.Max.Y <= Max.Y + 0.5f;

        public float Size => (Max.X - Min.X) * (Max.Y - Min.Y);
    }

    /// <summary> A letter's place in the font's picture, to know it by. </summary>
    private static Dictionary<(float U, float V), (ImFontGlyph Letter, bool Sign)> Letters(Screen screen)
    {
        var letters = new Dictionary<(float, float), (ImFontGlyph, bool)>();
        foreach (var (font, sign) in new[] { (screen.TextFont, false), (screen.IconFont, true) })
        {
            var glyphs = (RawVector*)&font.Handle->Glyphs;
            for (var i = 0; i < glyphs->Size; i++)
            {
                var letter = ((ImFontGlyph*)glyphs->Data)[i];
                if (letter.U1 > letter.U0)
                    letters.TryAdd((letter.U0, letter.V0), (letter, sign));
            }
        }

        return letters;
    }

    public static List<Run> Read(Screen screen)
    {
        var (runs, letters) = (new List<Run>(), Letters(screen));
        var data = ImGui.GetDrawData().Handle;
        if (data == null || data->Valid == 0)
            return runs;

        var text = new StringBuilder();
        for (var n = 0; n < data->CmdListsCount; n++)
        {
            var list = data->CmdLists[n];
            var window = System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)list->OwnerName) ?? string.Empty;
            var commands = (RawVector*)&list->CmdBuffer;
            var corners = (ImDrawVert*)((RawVector*)&list->VtxBuffer)->Data;
            var order = (ushort*)((RawVector*)&list->IdxBuffer)->Data;
            for (var c = 0; c < commands->Size; c++)
            {
                var command = (ImDrawCmd*)commands->Data + c;
                if (command->UserCallback != null)
                    continue;

                // Where the next letter would begin, how large they are, and on which line.
                var (pen, line, size, sign, min, max) = (0f, 0f, 0f, false, Vector2.Zero, Vector2.Zero);
                void End()
                {
                    if (text.Length > 0)
                        runs.Add(new Run(text.ToString(), sign, min, max, command->ClipRect, window, size));
                    text.Clear();
                }

                for (var i = 0u; i + 5 < command->ElemCount;)
                {
                    var (first, third) = (corners[command->VtxOffset + order[command->IdxOffset + i]], corners[command->VtxOffset + order[command->IdxOffset + i + 2]]);
                    if (third.Pos.X <= first.Pos.X || !letters.TryGetValue((first.Uv.X, first.Uv.Y), out var known) || known.Letter.U1 != third.Uv.X || known.Letter.V1 != third.Uv.Y || first.Col >> 24 < 8)
                    {
                        i += 3;
                        continue;
                    }

                    i += 6;
                    var letter = known.Letter;
                    var times = (third.Pos.Y - first.Pos.Y) / (letter.Y1 - letter.Y0);
                    var (from, at) = (first.Pos.X - letter.X0 * times, first.Pos.Y - letter.Y0 * times);
                    var gap = from - pen;
                    var blank = 0.24f * screen.TextFont.FontSize * times;
                    if (text.Length == 0 || known.Sign || sign || MathF.Abs(at - line) > 0.7f || MathF.Abs(times - size) > 0.02f || gap < -1f || gap > blank * 2.2f)
                    {
                        End();
                        (min, max) = (first.Pos, third.Pos);
                    }
                    else if (gap > blank * 0.6f)
                    {
                        text.Append(' ');
                    }

                    text.Append((char)letter.Codepoint);
                    (min, max) = (Vector2.Min(min, first.Pos), Vector2.Max(max, third.Pos));
                    (pen, line, size, sign) = (from + letter.AdvanceX * times, at, times, known.Sign);
                }

                End();
            }
        }

        return runs;
    }

    /// <summary> Every filled shape of the last frame that is large enough for a word.
    /// Each has corners of its own: where the numbers of the corners go on after all the ones before, the next one begins. </summary>
    public static List<Ground> Grounds()
    {
        var grounds = new List<Ground>();
        var data = ImGui.GetDrawData().Handle;
        if (data == null || data->Valid == 0)
            return grounds;

        for (var n = 0; n < data->CmdListsCount; n++)
        {
            var list = data->CmdLists[n];
            var window = System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)list->OwnerName) ?? string.Empty;
            var commands = (RawVector*)&list->CmdBuffer;
            var corners = (ImDrawVert*)((RawVector*)&list->VtxBuffer)->Data;
            var order = (ushort*)((RawVector*)&list->IdxBuffer)->Data;
            for (var c = 0; c < commands->Size; c++)
            {
                var command = (ImDrawCmd*)commands->Data + c;
                if (command->UserCallback != null)
                    continue;

                var (last, min, max) = (-1, new Vector2(float.MaxValue), new Vector2(float.MinValue));
                void End()
                {
                    if (max.X - min.X > 12f && max.Y - min.Y > 8f)
                        grounds.Add(new Ground(min, max, command->ClipRect, window));
                    (min, max) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
                }

                for (var i = 0u; i + 2 < command->ElemCount; i += 3)
                {
                    var from = order + command->IdxOffset + i;
                    if (Math.Min(from[0], Math.Min(from[1], from[2])) > last)
                        End();
                    for (var k = 0; k < 3; k++)
                    {
                        var at = corners[command->VtxOffset + from[k]].Pos;
                        (last, min, max) = (Math.Max(last, from[k]), Vector2.Min(min, at), Vector2.Max(max, at));
                    }
                }

                End();
            }
        }

        return grounds;
    }
}
